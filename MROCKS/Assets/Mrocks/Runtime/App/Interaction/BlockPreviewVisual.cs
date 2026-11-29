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
    /// <c>rayOrigin + forward * 0.30m</c>、α 0.5。レイがグリッドを指していなくても出す
    /// （「右手にブロックがある」状態を常に保つ）。
    /// </description>
    /// </item>
    /// <item>
    /// <term>配置プレビュー</term>
    /// <description>
    /// <c>Frame.CellCenterToWorld(snapCell, size)</c>、α 0.35 + わずかに大きい輪郭。
    /// グリッド上を指したときだけ出す。
    /// </description>
    /// </item>
    /// </list>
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

        /// <summary>持ち手プレビューの透明度。設計 03 §1.7。</summary>
        public const float HandAlpha = 0.5f;

        /// <summary>配置プレビューの透明度。設計 03 §1.7。</summary>
        public const float PlacementAlpha = 0.35f;

        /// <summary>配置プレビューの輪郭を本体より少しだけ大きくする倍率。</summary>
        public const float PlacementOutlineScale = 1.04f;

        [SerializeField, Tooltip("1m Cube のプレハブ。未設定なら実行時に立方体を作る")]
        private GameObject _cubePrefab;

        [SerializeField, Tooltip("持ち手プレビューを出すか")]
        private bool _showHandPreview = true;

        private BlockView _handView;
        private BlockView _placementView;
        private BlockViewPool _pool;

        /// <summary>持ち手プレビューが出ているか。</summary>
        public bool IsHandVisible => _handView != null && _handView.gameObject.activeSelf;

        /// <summary>配置プレビューが出ているか。</summary>
        public bool IsPlacementVisible => _placementView != null && _placementView.gameObject.activeSelf;

        /// <summary>持ち手プレビューの Transform（テスト・診断用）。</summary>
        public Transform HandPreview => _handView != null ? _handView.transform : null;

        /// <summary>配置プレビューの Transform（テスト・診断用）。</summary>
        public Transform PlacementPreview => _placementView != null ? _placementView.transform : null;

        private void Awake()
        {
            EnsureViews();
            Hide();
        }

        private void OnDestroy()
        {
            _pool = null;
            _handView = null;
            _placementView = null;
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
        /// <remarks>
        /// <b>配置先セルを渡さない版。</b><paramref name="showPlacementPreview"/> が true なら、
        /// このコンポーネントがレイから配置先を求める（コライダーのヒット情報が無いので
        /// 床平面 → 空中のフォールバックだけを使う）。
        /// コライダーのヒットを反映したい場合は
        /// <see cref="Show(in IBlockRaySource, GridFrame, BlockData, bool, Int3)"/> を使う。
        /// </remarks>
        public void Show(in IBlockRaySource source, GridFrame frame, BlockData spec, bool showPlacementPreview)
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

            PlacementTarget target = BlockPlacementPlanner.Resolve(source.Ray, PlacementProbe.Miss, frame);
            Show(source, frame, spec, showPlacement: target.HasPlacement, placementCell: target.Cell);
        }

        /// <summary>プレビューを更新する（配置先セル付きの完全版）。</summary>
        /// <param name="source">配置に使うレイの供給元。</param>
        /// <param name="frame">ワールドの座標系。</param>
        /// <param name="spec">配置するブロックの寸法・色。</param>
        /// <param name="showPlacement">配置プレビューを出すか。</param>
        /// <param name="placementCell">配置先の最小コーナーセル。<paramref name="showPlacement"/> が true のときだけ使う。</param>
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
            SetActiveSafe(_placementView, false);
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

            if (_handView == null)
            {
                _handView = _pool.Rent();
                _handView.name = "HandPreview";
                _handView.SourceIndex = -2;
            }

            if (_placementView == null)
            {
                _placementView = _pool.Rent();
                _placementView.name = "PlacementPreview";
                _placementView.SourceIndex = -1;
            }
        }

        private void ShowHand(Ray ray, BlockData spec)
        {
            if (!_showHandPreview || _handView == null)
            {
                SetActiveSafe(_handView, false);
                return;
            }

            Transform t = _handView.transform;
            t.position = ray.origin + ray.direction * HandOffsetMeters;
            t.rotation = Quaternion.identity;
            t.localScale = GridFrame.ScaleFor(spec.SizeCells);

            _pool.ApplyAppearance(_handView, spec.Color, HandAlpha);

            SetActiveSafe(_handView, true);
        }

        private void ShowPlacement(GridFrame frame, BlockData spec, bool showPlacement, Int3 placementCell)
        {
            if (!showPlacement || _placementView == null || spec == null)
            {
                SetActiveSafe(_placementView, false);
                return;
            }

            Transform t = _placementView.transform;
            t.position = frame.CellCenterToWorld(placementCell, spec.SizeCells);
            t.rotation = Quaternion.Euler(0f, frame.YawDegrees, 0f);
            t.localScale = GridFrame.ScaleFor(spec.SizeCells) * PlacementOutlineScale;

            _pool.ApplyAppearance(_placementView, spec.Color, PlacementAlpha);

            SetActiveSafe(_placementView, true);
        }

        private static void SetActiveSafe(BlockView view, bool active)
        {
            if (view == null) return;
            if (view.gameObject.activeSelf != active) view.gameObject.SetActive(active);
        }
    }
}
