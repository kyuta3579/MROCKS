namespace Mrocks.App.Interaction
{
    using UnityEngine;
    using Mrocks.App.World;
    using Mrocks.Core.Contracts;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;

    /// <summary>
    /// 2 段階プレビュー（右手の持ち手 + グリッド上の配置位置）。設計 03 §1.7。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>wants.md</c> の「配置する直方体を設定すると、ユーザーの右手位置にそのブロックが表示され」を
    /// 直接満たすために、<b>右手に常時「持ち手プレビュー」を出す</b>。設計 03 §1.7 の 2 段階表示:
    /// </para>
    /// <list type="table">
    /// <item>
    /// <term>持ち手プレビュー</term>
    /// <description>
    /// <c>rayOrigin + forward * 0.30m</c>、<c>ScaleFor(size) * </c><see cref="HandPreviewScale"/>
    /// （= 原寸の 1/10）、本体 α 0.5 + 発光する輪郭。
    /// レイがグリッドを指していなくても出す（「右手にブロックがある」状態を常に保つ）。
    /// </description>
    /// </item>
    /// <item>
    /// <term>配置プレビュー</term>
    /// <description>
    /// <c>Frame.CellCenterToWorld(snapCell, size)</c>。<b>原寸</b>で、
    /// <b>本体はパレットで設定した透明度そのまま</b>（<c>spec.Alpha01</c>）。
    /// 輪郭は 1.04 倍で発光させ、「プレビューであること」を示す。
    /// </description>
    /// </item>
    /// </list>
    /// <para>
    /// <b>どちらのプレビューにも発光する輪郭を重ねる。</b>本体が不透明（透明度 100%）でも
    /// 輪郭が見えるので「これはプレビューだ」と分かる。輪郭の色は元の色から作るため、
    /// 何色のブロックを選んでいるかは保たれる（<see cref="BlockAppearanceResolver.ResolvePreviewOutline"/>）。
    /// </para>
    /// <para>
    /// どちらか一方でも「右手にブロックがある」と分かることが要件。したがって
    /// <see cref="Hide"/> は「レイが使えない / UI 上のとき」だけ呼ぶ。
    /// </para>
    /// <para>
    /// 位置決めは呼び出し元（<see cref="BlockPlacementController"/>）が決めたセルを渡す。
    /// このコンポーネントは「見た目」だけを持ち、レイキャストもスナップもしない。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class BlockPreviewVisual : MonoBehaviour
    {
        /// <summary>設計 01 §8。入力（-400）の後、配置（-200）より前。</summary>
        public const int ExecutionOrder = -250;

        /// <summary>持ち手プレビューを置く距離（m）。設計 03 §1.7。</summary>
        public const float HandOffsetMeters = 0.30f;

        /// <summary>
        /// 持ち手プレビューのスケール倍率（原寸の 1/10）。ユーザー決定 2026-11-29。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>原寸だと 3.0m のブロックが手元（眼前 30cm）を塞ぎ、何も見えなくなる。</b>
        /// 比率を保ったまま 1/10 に縮小し、選択中の寸法が分かるようにする。
        /// </para>
        /// <para>
        /// 0.5m のブロックは 5cm になるが、これは<b>ユーザー承認済みの仕様</b>。
        /// 配置プレビューが原寸なので、実際の大きさはそちらで確認できる。
        /// </para>
        /// <para>
        /// <b>ここ 1 か所だけで定義する。</b>テストもこの定数を参照する。
        /// </para>
        /// </remarks>
        public const float HandPreviewScale = 0.1f;

        /// <summary>持ち手プレビュー本体の透明度。設計 03 §1.7。</summary>
        public const float HandAlpha = 0.5f;

        /// <summary>プレビューの輪郭を本体より少しだけ大きくする倍率。</summary>
        public const float PlacementOutlineScale = 1.04f;

        /// <summary>
        /// 持ち手プレビューの輪郭の最小太さ（m）。
        /// </summary>
        /// <remarks>
        /// 持ち手プレビューは原寸の 1/10 なので、0.5m のブロックは 5cm になる。
        /// <see cref="PlacementOutlineScale"/>（1.04 倍）だけだと輪郭の帯は 1mm = 1 ピクセル未満で
        /// 見えなくなる。小さなブロックでも「輪郭が出ている」と分かるよう最低 3mm を確保する。
        /// </remarks>
        public const float HandOutlineMinBandMeters = 0.003f;

        [SerializeField, Tooltip("1m Cube のプレハブ。未設定なら実行時に立方体を作る")]
        private GameObject _cubePrefab;

        [SerializeField, Tooltip("床の配信役（配置可否の判定に使う）。未設定ならシーン内から探す")]
        private Mrocks.App.World.FloorSurfaceService _floorService;

        [SerializeField, Tooltip("持ち手プレビューを出すか")]
        private bool _showHandPreview = true;

        private BlockView _handView;
        private BlockView _handOutline;
        private BlockView _placementView;
        private BlockView _placementOutline;
        private BlockViewPool _pool;

        /// <summary>持ち手プレビュー（本体）が出ているか。</summary>
        public bool IsHandVisible => _handView != null && _handView.gameObject.activeSelf;

        /// <summary>配置プレビュー（本体）が出ているか。</summary>
        public bool IsPlacementVisible => _placementView != null && _placementView.gameObject.activeSelf;

        /// <summary>持ち手プレビューの Transform（テスト・診断用）。<b>本体</b>を返す。</summary>
        public Transform HandPreview => _handView != null ? _handView.transform : null;

        /// <summary>配置プレビューの Transform（テスト・診断用）。<b>本体</b>を返す。</summary>
        public Transform PlacementPreview => _placementView != null ? _placementView.transform : null;

        /// <summary>配置プレビューの輪郭（発光）の Transform（テスト・診断用）。</summary>
        public Transform PlacementOutline => _placementOutline != null ? _placementOutline.transform : null;

        /// <summary>持ち手プレビューの輪郭（発光）の Transform（テスト・診断用）。</summary>
        public Transform HandOutline => _handOutline != null ? _handOutline.transform : null;

        private void Awake()
        {
            EnsureViews();
            Hide();
        }

        private void OnDestroy()
        {
            // マテリアルは HideAndDontSave なので明示的に破棄する。
            _pool?.Materials?.Dispose();
            _pool = null;
            _handView = null;
            _handOutline = null;
            _placementView = null;
            _placementOutline = null;
        }

        // ------------------------------------------------------------------
        // 公開 API
        // ------------------------------------------------------------------

        /// <summary>
        /// プレビューを更新する。設計 03 §1.6 の手順 5〜7 から毎フレーム呼ぶ。
        /// </summary>
        /// <param name="source">配置に使うレイの供給元。</param>
        /// <param name="frame">ワールドの座標系。</param>
        /// <param name="spec">配置するブロックの寸法・色。</param>
        /// <param name="showPlacementPreview">配置プレビューを出すか（= 配置先セルが決まっているか）。</param>
        /// <param name="floor">
        /// 現在の床。渡すと「置けない場所」では配置プレビューを出さない
        /// （設計 04 T22-6）。<c>null</c> なら床判定をスキップする（後方互換）。
        /// </param>
        /// <remarks>
        /// <b>配置先セルを渡さない版。</b><paramref name="showPlacementPreview"/> が true なら、
        /// このコンポーネントがレイから配置先を求める（コライダーのヒット情報が無いので
        /// 床平面フォールバックだけを使う）。
        /// コライダーのヒットを反映したい場合は
        /// <see cref="Show(in IBlockRaySource, GridFrame, BlockData, bool, Int3)"/> を使う。
        /// </remarks>
        public void Show(
            in IBlockRaySource source,
            GridFrame frame,
            BlockData spec,
            bool showPlacementPreview,
            FloorRegion floor = null)
        {
            if (!showPlacementPreview)
            {
                Show(source, frame, spec, showPlacement: false, Int3.Zero);
                return;
            }

            if (source == null || spec == null)
            {
                Hide();
                return;
            }

            // 既定経路でも床を渡す（設計 04 T22-6）。呼び出し元が床を持っていない場合、
            // シーンの FloorSurfaceService から引く。無ければ判定をスキップする（従来どおり）。
            FloorRegion resolvedFloor = floor ?? ResolveFloor();

            PlacementTarget target = BlockPlacementPlanner.Resolve(
                source.Ray, PlacementProbe.Miss, frame,
                PlacementMode.Place, resolvedFloor, null, spec.SizeCells);

            Show(source, frame, spec, showPlacement: target.HasPlacement, placementCell: target.Cell);
        }

        /// <summary>シーンの <see cref="Mrocks.App.World.FloorSurfaceService"/> から床を引く（無ければ null）。</summary>
        private FloorRegion ResolveFloor()
        {
            if (_floorService == null) _floorService = FindAnyObjectByType<Mrocks.App.World.FloorSurfaceService>();
            return _floorService != null ? _floorService.Floor : null;
        }

        /// <summary>プレビューを更新する（配置先セル付きの完全版）。</summary>
        /// <param name="source">配置に使うレイの供給元。</param>
        /// <param name="frame">ワールドの座標系。</param>
        /// <param name="spec">配置するブロックの寸法・色。</param>
        /// <param name="showPlacement">配置プレビューを出すか。</param>
        /// <param name="placementCell">配置先の最小コーナーセル。<paramref name="showPlacement"/> が true のときだけ使う。</param>
        /// <remarks>
        /// <b>この版は判定しない。</b>配置可否は呼び出し元（<see cref="BlockPlacementController"/>）が
        /// <see cref="BlockPlacementPlanner.Resolve"/> で済ませており、ここは「決まったセルを描く」だけ。
        /// 自分で決めたい場合は <see cref="Show(in IBlockRaySource, GridFrame, BlockData, bool, FloorRegion)"/>
        /// （床を渡す既定経路）を使う（設計 04 T22-6）。
        /// </remarks>
        public void Show(
            in IBlockRaySource source,
            GridFrame frame,
            BlockData spec,
            bool showPlacement,
            Int3 placementCell)
        {
            if (source == null || spec == null)
            {
                Hide();
                return;
            }

            Ray ray = source.Ray;
            if (!BlockPlacementPlanner.IsRayUsable(ray))
            {
                Hide();
                return;
            }

            EnsureViews();

            ShowHand(ray, spec);
            ShowPlacement(frame, spec, showPlacement, placementCell);
        }

        /// <summary>
        /// 配置プレビューだけ位置を更新する（トリガーで配置した直後など、
        /// 持ち手を触らずに配置枠だけ動かしたい場合）。
        /// </summary>
        public void SetPlacementCell(GridFrame frame, Int3 cell, BlockData spec, bool visible = true)
        {
            EnsureViews();
            ShowPlacement(frame, spec, visible, cell);
        }

        /// <summary>両方のプレビューを隠す。前提が崩れたときに呼ぶ。</summary>
        public void Hide()
        {
            SetActiveSafe(_handView, false);
            SetActiveSafe(_handOutline, false);
            SetActiveSafe(_placementView, false);
            SetActiveSafe(_placementOutline, false);
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        private void EnsureViews()
        {
            _pool ??= new BlockViewPool(transform, _cubePrefab)
            {
                // プレビューはレイのヒット対象外にする（自分のプレビューに吸着させない）。
                Layer = MrocksLayers.PreviewIndex
            };

            _handView ??= RentPreview("HandPreview", -2);
            _handOutline ??= RentPreview("HandPreviewOutline", -3);
            _placementView ??= RentPreview("PlacementPreview", -1);
            _placementOutline ??= RentPreview("PlacementPreviewOutline", -4);
        }

        private BlockView RentPreview(string name, int sourceIndex)
        {
            BlockView view = _pool.Rent();
            view.name = name;
            view.SourceIndex = sourceIndex;
            return view;
        }

        private void ShowHand(Ray ray, BlockData spec)
        {
            if (!_showHandPreview || _handView == null)
            {
                SetActiveSafe(_handView, false);
                SetActiveSafe(_handOutline, false);
                return;
            }

            Transform t = _handView.transform;
            t.position = ray.origin + ray.direction * HandOffsetMeters;
            t.rotation = Quaternion.identity;
            t.localScale = GridFrame.ScaleFor(spec.SizeCells) * HandPreviewScale;

            // 本体は設計 03 §1.7 の α 0.5。原寸の 1/10 なので、5cm の箱でも
            // 輪郭（発光）で「どこに何の色のブロックがあるか」が分かるようにする。
            _pool.ApplyAppearance(_handView, spec.Color, HandAlpha);
            SetActiveSafe(_handView, true);

            Vector3 outlineScale = OutlineScaleFor(t.localScale);
            ShowOutline(_handOutline, t.position, t.rotation, outlineScale, spec);
        }

        private void ShowPlacement(GridFrame frame, BlockData spec, bool showPlacement, Int3 placementCell)
        {
            if (!showPlacement || _placementView == null || spec == null)
            {
                SetActiveSafe(_placementView, false);
                SetActiveSafe(_placementOutline, false);
                return;
            }

            Transform t = _placementView.transform;
            t.position = frame.CellCenterToWorld(placementCell, spec.SizeCells);
            t.rotation = Quaternion.Euler(0f, frame.YawDegrees, 0f);
            t.localScale = GridFrame.ScaleFor(spec.SizeCells);

            // 本体は設定された透明度そのまま（ユーザー決定 2026-11-29）。
            // 透明度 100% なら「本番と同じ見た目」で確認できる。0% なら Resolver が
            // 輪郭のみ（TransparentOutline）へ倒す。
            _pool.ApplyAppearance(_placementView, spec.Color, spec.Alpha01);
            SetActiveSafe(_placementView, true);

            Vector3 outlineScale = OutlineScaleFor(t.localScale);
            ShowOutline(_placementOutline, t.position, t.rotation, outlineScale, spec);
        }

        /// <summary>
        /// 輪郭のスケールを決める。<see cref="PlacementOutlineScale"/> 倍したときの帯が
        /// <see cref="HandOutlineMinBandMeters"/> より細ければ、帯が最低幅になるまで広げる。
        /// </summary>
        /// <remarks>
        /// 帯の太さは片側 <c>(scale - 1) / 2 * 辺</c>。5cm の箱を 1.04 倍すると 1mm しか出ないので、
        /// 小さいブロックでは倍率を上げる（例: 5cm・3mm なら 1.12 倍）。
        /// </remarks>
        private static Vector3 OutlineScaleFor(Vector3 bodyScale)
        {
            float minSide = Mathf.Min(bodyScale.x, Mathf.Min(bodyScale.y, bodyScale.z));
            if (minSide <= 0f) return bodyScale * PlacementOutlineScale;

            // 1.04 倍で足りる太さ（片側）か。
            float band = (PlacementOutlineScale - 1f) * 0.5f * minSide;
            if (band >= HandOutlineMinBandMeters) return bodyScale * PlacementOutlineScale;

            float required = 1f + 2f * HandOutlineMinBandMeters / minSide;
            return bodyScale * required;
        }

        /// <summary>輪郭（発光）を、渡された<b>輪郭スケール</b>で重ねる。</summary>
        /// <param name="outline">輪郭のビュー。</param>
        /// <param name="position">本体と同じ位置。</param>
        /// <param name="rotation">本体と同じ回転。</param>
        /// <param name="outlineScale">
        /// <b>輪郭の最終スケール</b>（<see cref="OutlineScaleFor"/> の戻り値）。
        /// ここでさらに倍率を掛けない（二重に掛けると 1.04 * 1.04 になる）。
        /// </param>
        /// <param name="spec">色の取得元。</param>
        private void ShowOutline(
            BlockView outline,
            Vector3 position,
            Quaternion rotation,
            Vector3 outlineScale,
            BlockData spec)
        {
            if (outline == null)
            {
                return;
            }

            Transform o = outline.transform;
            o.position = position;
            o.rotation = rotation;
            o.localScale = outlineScale;

            // 発光色は元の色から作る（固定の白にすると「何色のブロックか」が分からなくなる）。
            _pool.ApplyAppearance(outline, BlockAppearanceResolver.ResolvePreviewOutline(spec.Color));
            SetActiveSafe(outline, true);
        }

        private static void SetActiveSafe(BlockView view, bool active)
        {
            if (view == null) return;
            if (view.gameObject.activeSelf != active) view.gameObject.SetActive(active);
        }
    }
}
