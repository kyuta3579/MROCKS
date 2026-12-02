namespace Mrocks.App.World
{
    using System.Collections.Generic;
    using UnityEngine;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>
    /// <see cref="WorldData"/> からシーンを組み立てる。設計 02 §6 の手順をそのまま実装する。
    /// </summary>
    /// <remarks>
    /// <para>手順（設計 02 §6）:</para>
    /// <list type="number">
    /// <item><description>既存の子をすべて <see cref="BlockViewPool"/> へ返却する</description></item>
    /// <item><description><c>world.Frame</c> を採用する</description></item>
    /// <item><description>グリッド線を Frame に合わせて再生成する</description></item>
    /// <item><description>各ブロックを配置する（不正ならログしてスキップ・ワールド全体は捨てない）</description></item>
    /// <item><description>原点マーカー（床の十字）を <c>Frame.Origin</c> に置く</description></item>
    /// </list>
    /// <para>
    /// 判定と座標変換は <see cref="WorldRenderPlanner"/>（純ロジック）へ追い出してある。
    /// このクラスは「プールと子 Transform への反映」だけを行う。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class WorldRenderer : MonoBehaviour
    {
        /// <summary>設計 01 §8 の実行順。入力（-400）より後、View（0）より前。</summary>
        public const int ExecutionOrder = -300;

        [SerializeField, Tooltip("ブロックの親。未設定なら自分の子 'Blocks' を作る")]
        private Transform _blocksRoot;

        [SerializeField, Tooltip("グリッド線。未設定ならシーン内から探す")]
        private GridLineRenderer _gridLines;

        [SerializeField, Tooltip("原点マーカー。未設定ならシーン内から探す")]
        private OriginMarkerRenderer _originMarker;

        [SerializeField, Tooltip("1m Cube のプレハブ。未設定なら実行時に立方体を作る")]
        private GameObject _blockPrefab;

        [SerializeField, Tooltip("不正なブロックをスキップしたときに警告ログを出すか")]
        private bool _logSkippedBlocks = true;

        private BlockViewPool _pool;
        private WorldData _world;

        /// <summary>直近の <see cref="Render"/> で採用した床（グリッドのクリップに使う）。null なら矩形。</summary>
        /// <remarks>
        /// <b>WorldRenderer は床を「知らない」ままにする。</b>呼び出し元（<c>AppRoot</c>）が
        /// <c>FloorSurfaceService</c> から受け取って <see cref="SetFloor"/> で渡す。
        /// ここで <see cref="Mrocks.Platform.IFloorSurfaceProvider"/> を引くと、
        /// 描画層がプラットフォーム層を知ることになる（設計 01 §1.1 の依存方向）。
        /// </remarks>
        private FloorRegion _floor;

        /// <summary><see cref="_pool"/> を作ったときの親。<see cref="_blocksRoot"/> が
        /// 差し替わったらプールも作り直すための記録（子は古い親の下に残るため）。</summary>
        private Transform _poolRoot;

        /// <summary>現在描画しているワールド。未描画なら null。</summary>
        public WorldData World => _world;

        /// <summary>現在の座標系。<see cref="Render"/> 前は既定値。</summary>
        public GridFrame Frame => _world?.Frame ?? GridFrame.Default;

        /// <summary>描画中のブロック数（不正でスキップしたものを除く）。</summary>
        public int DrawnCount => _pool?.ActiveCount ?? 0;

        /// <summary>直近の <see cref="Render"/> でスキップしたブロック数。</summary>
        public int SkippedCount { get; private set; }

        /// <summary>直近の <see cref="Render"/> でスキップしたブロックの添字。</summary>
        public IReadOnlyList<int> SkippedIndices { get; private set; } = System.Array.Empty<int>();

        /// <summary>ブロックを借りるプール（テスト・削除処理用）。</summary>
        public BlockViewPool Pool => _pool;

        // ------------------------------------------------------------------
        // Unity ライフサイクル
        // ------------------------------------------------------------------

        private void Awake()
        {
            EnsureReferences();
        }

        private void Start()
        {
            // まだワールドが無い段階でもグリッド線と原点マーカーを出す（T7 の可視化）。
            // ワールドを読み込むと Render が同じ Frame で組み直す。
            if (_world == null) RefreshFrame(GridFrame.Default);
        }

        private void OnDestroy()
        {
            // 借りたビューは自分の子なので、Destroy に任せる（プール側の参照だけ切る）。
            // マテリアルは HideAndDontSave なので明示的に破棄する。
            _pool?.Materials?.Dispose();
            _pool = null;
            _poolRoot = null;
        }

        // ------------------------------------------------------------------
        // 公開 API
        // ------------------------------------------------------------------

        /// <summary>設計 02 §6 の手順でワールドを組み立て直す。</summary>
        /// <param name="world">描画するワールド。null なら全部消す。</param>
        /// <remarks>
        /// <para>
        /// <b>ブロックを先に描き、グリッド線・原点マーカーは後で・例外を隔離して描く。</b>
        /// 実機 2026-11-29: グリッド線のマテリアル生成が例外を投げ、
        /// この <see cref="Render"/> がブロックのループに到達せず <b>1 個も描かれなかった</b>
        /// （<c>findings.md</c> §22）。グリッドは「配置の目安」であって主役ではないので、
        /// 失敗してもブロックだけは必ず描く。
        /// </para>
        /// <para>
        /// 設計 02 §6 の番号（1〜5）は保ったまま、<b>4 → 2/3 → 5 の順に実行する</b>。
        /// 番号と実行順が違うのは意図的（ブロックが最優先であることを構造で示す）。
        /// </para>
        /// </remarks>
        public void Render(WorldData world)
        {
            EnsureReferences();

            _world = world;

            // 手順 1: 既存の子をすべて返却する。
            _pool.ReturnAll();

            if (world == null)
            {
                SkippedCount = 0;
                SkippedIndices = System.Array.Empty<int>();
                return;
            }

            // 手順 4（先に実行）: ブロックを配置する（不正はスキップして続行）。
            WorldRenderPlanner.Plan plan = WorldRenderPlanner.Build(world);

            for (int i = 0; i < plan.Items.Count; i++)
            {
                BlockDrawItem item = plan.Items[i];

                BlockView view = _pool.Rent();
                view.SourceIndex = item.SourceIndex;

                Transform t = view.transform;
                t.position = item.Center;
                t.rotation = item.Rotation;
                t.localScale = item.Scale;

                _pool.ApplyAppearance(view, item.Appearance);
            }

            SkippedCount = plan.SkippedIndices.Count;
            SkippedIndices = plan.SkippedIndices;

            if (_logSkippedBlocks && SkippedCount > 0)
            {
                Debug.LogWarning(
                    $"[MROCKS] {nameof(WorldRenderer)}({name}) : 仕様外のブロック {SkippedCount} 個をスキップしました。" +
                    $" indices=[{string.Join(",", plan.SkippedIndices)}]");
            }

            // 実機で「描画されない」を確定するための診断（シーンに診断役が居なければ何もしない）。
            Mrocks.App.Diagnostics.BlockRenderDiagnostics.ReportRender(this, world);

            // 手順 2/3/5: Frame を採用し、グリッド線と原点マーカーを合わせる。
            // ★ここで何が起きてもブロックの描画結果は変えない（例外を外へ出さない）。
            ApplyFrameDecorations(world.Frame, _floor);
        }

        /// <summary>
        /// グリッドをクリップする床を設定する（<c>AppRoot</c> が <c>FloorSurfaceService</c> から受け取って呼ぶ）。
        /// </summary>
        /// <param name="floor">床。<c>null</c> なら矩形のグリッドへ戻す。</param>
        /// <remarks>
        /// <para>
        /// <b>その場でグリッドを作り直す。</b>床はセッションを持たない（「部屋の事実」）ので、
        /// ワールドの有無と独立に反映する必要がある（設計 01 §5.8.1 / 設計 02 §2.4.1）。
        /// </para>
        /// <para>
        /// <b>失敗しても例外を外へ出さない。</b>グリッドは「配置の目安」であり、
        /// ここで投げると床が届いた瞬間にブロック描画が止まる（`findings.md` §22 の再発防止）。
        /// </para>
        /// </remarks>
        public void SetFloor(FloorRegion floor)
        {
            _floor = floor?.IsValid == true ? floor : null;

            EnsureReferences();
            if (_world != null) ApplyFrameDecorations(_world.Frame, _floor);
            else if (_gridLines != null) RebuildGrid(GridFrame.Default, _floor);
        }

        /// <summary>直近に <see cref="SetFloor"/> / <see cref="Render"/> で採用した床。null なら矩形。</summary>
        public FloorRegion Floor => _floor;

        /// <summary>
        /// グリッド線・原点マーカーを Frame に合わせる。<b>失敗しても例外を外へ出さない</b>。
        /// </summary>
        /// <remarks>
        /// <see cref="GridLineRenderer.Rebuild(GridFrame, IReadOnlyList{Vector2})"/> と
        /// <see cref="OriginMarkerRenderer.Rebuild"/> は
        /// マテリアルを作れない場合に例外を投げない設計に変えてあるが、
        /// <b>将来どちらかが投げてもブロック描画を巻き添えにしない</b>ための二重の防御。
        /// <b>この隔離は絶対に外さない</b>（実機 2026-11-29 の不具合 <c>findings.md</c> §22 の再発防止）。
        /// </remarks>
        private void ApplyFrameDecorations(GridFrame frame, FloorRegion floor = null)
        {
            RebuildGrid(frame, floor);

            if (_originMarker != null)
            {
                try
                {
                    _originMarker.Rebuild(frame);
                }
                catch (System.Exception e)
                {
                    Debug.LogError(
                        $"[MROCKS] {nameof(WorldRenderer)} : 原点マーカーの再生成に失敗しました。" +
                        " ブロックの描画は継続します。\n" + e);
                }
            }
        }

        /// <summary>グリッド線を Frame と床に合わせる。<b>例外を外へ出さない。</b></summary>
        private void RebuildGrid(GridFrame frame, FloorRegion floor)
        {
            if (_gridLines == null) return;

            try
            {
                // 床が無ければ矩形（既存の挙動）。床があればポリゴンでクリップされる。
                if (floor != null && floor.IsValid)
                {
                    _gridLines.Rebuild(frame, floor.BoundaryXZ);
                }
                else
                {
                    _gridLines.Rebuild(frame);
                }
            }
            catch (System.Exception e)
            {
                Debug.LogError(
                    $"[MROCKS] {nameof(WorldRenderer)} : グリッド線の再生成に失敗しました。" +
                    " ブロックの描画は継続します。\n" + e);
            }
        }

        /// <summary>
        /// ブロック 1 個の寸法を差し替える（UI の「現在のブロック」プレビューが参照する）。
        /// </summary>
        /// <remarks>
        /// 配置済みブロックを変更する API ではない（MVP に編集機能は無い）。命名は
        /// 設計 04 T7 の表現に合わせた。
        /// </remarks>
        public void SetBlockSpec(BlockData spec)
        {
            CurrentSpec = spec?.Clone();
        }

        /// <summary>直近に <see cref="SetBlockSpec"/> で設定された寸法（未設定なら null）。</summary>
        public BlockData CurrentSpec { get; private set; }

        /// <summary>グリッド線の表示を切り替える（UI のトグルから呼ぶ）。</summary>
        public void SetGridVisible(bool visible)
        {
            EnsureReferences();
            if (_gridLines != null) _gridLines.SetVisible(visible);
        }

        /// <summary>グリッド線が表示中か。</summary>
        public bool IsGridVisible => _gridLines != null && _gridLines.IsVisible;

        /// <summary>グリッド線・原点マーカーを Frame に合わせ直す（原点再設定の直後に呼ぶ）。</summary>
        /// <remarks>
        /// <b>床ポリゴンは変わらない前提。</b>原点が動くだけなので
        /// <see cref="GridLineRenderer"/> はメッシュを作り直さず Transform だけ動かす（不変条件 I41）。
        /// </remarks>
        public void RefreshFrame(GridFrame frame)
        {
            EnsureReferences();
            ApplyFrameDecorations(frame, _floor);
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        /// <summary>
        /// 参照を直接差し込む（<b>テスト専用</b>）。<see cref="Awake"/> のシーン探索に依存させない。
        /// </summary>
        internal void InjectReferencesForTest(
            GridLineRenderer gridLines,
            OriginMarkerRenderer originMarker,
            Transform blocksRoot)
        {
            _gridLines = gridLines;
            _originMarker = originMarker;
            _blocksRoot = blocksRoot;
        }

        private void EnsureReferences()
        {
            bool rootCreated = false;

            if (_blocksRoot == null)
            {
                var root = new GameObject("Blocks");
                root.transform.SetParent(transform, worldPositionStays: false);
                _blocksRoot = root.transform;
                rootCreated = true;
            }

            // 親が差し替わったらプールも作り直す。
            // 借りていたビューは古い親の子として残るので、先に返却して片付ける
            // （プールごと捨てるとプールのマテリアルが孤児になる）。
            if (_pool != null && (_poolRoot != _blocksRoot || rootCreated))
            {
                _pool.Materials.Dispose();
                _pool = null;
                _poolRoot = null;
            }

            if (_pool == null)
            {
                _pool = new BlockViewPool(_blocksRoot, _blockPrefab)
                {
                    // レイヤを明示する。既定値（-1）だと BlockViewPool.Create の
                    // フォールバックに依存するため、ここで確定させる。
                    Layer = MrocksLayers.BlockIndex
                };
                _poolRoot = _blocksRoot;
            }
            else if (_blockPrefab != null && _pool.Prefab != _blockPrefab)
            {
                _pool.Prefab = _blockPrefab;
            }

#if UNITY_2023_1_OR_NEWER
            if (_gridLines == null) _gridLines = FindAnyObjectByType<GridLineRenderer>(FindObjectsInactive.Include);
            if (_originMarker == null) _originMarker = FindAnyObjectByType<OriginMarkerRenderer>(FindObjectsInactive.Include);
#else
            if (_gridLines == null) _gridLines = FindObjectOfType<GridLineRenderer>(includeInactive: true);
            if (_originMarker == null) _originMarker = FindObjectOfType<OriginMarkerRenderer>(includeInactive: true);
#endif

            if (_blockPrefab == null && _pool.Prefab != null) _blockPrefab = _pool.Prefab;
        }
    }
}
