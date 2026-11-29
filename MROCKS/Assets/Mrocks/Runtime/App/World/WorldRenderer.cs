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

            // 手順 2/3: Frame を採用し、グリッド線と原点マーカーを合わせる。
            GridFrame frame = world.Frame;
            if (_gridLines != null) _gridLines.Rebuild(frame);
            if (_originMarker != null) _originMarker.Rebuild(frame);

            // 手順 4: ブロックを配置する（不正はスキップして続行）。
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
        public void RefreshFrame(GridFrame frame)
        {
            EnsureReferences();
            if (_gridLines != null) _gridLines.Rebuild(frame);
            if (_originMarker != null) _originMarker.Rebuild(frame);
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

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
