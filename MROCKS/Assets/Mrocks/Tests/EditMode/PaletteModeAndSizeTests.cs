namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.UI;
    using Mrocks.App.Interaction;
    using Mrocks.App.UI;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>
    /// パレットの 3 軸独立サイズと「配置 / 削除」モードトグル（ユーザー決定 2026-11-29）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>3 軸独立:</b><c>wants.md</c> は「直方体」なので立方体に限らない。旧実装は
    /// <c>ToUniformCells</c> で 3 軸の最大値を 1 辺に潰していたため、X=1/Y=3/Z=1 を選ぶと
    /// 1.5m 立方になっていた（ユーザー指摘）。
    /// </para>
    /// <para>
    /// <b>モードトグル:</b>トリガーは常に配置、削除は明示選択（レビュー B-2）。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Placement")]
    public sealed class PaletteModeAndSizeTests
    {
        private GameObject _root;
        private BlockPalettePanelView _palette;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("PaletteTest");
            _palette = _root.AddComponent<BlockPalettePanelView>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
        }

        // ------------------------------------------------------------------
        // 3 軸独立
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>X=1, Y=3, Z=1 がそのまま <see cref="Int3"/> で通る</b>（最大値へ潰さない）。
        /// </summary>
        [Test]
        public void Palette_KeepsIndependentAxes()
        {
            _palette.SetSelection(BlockColorId.Green, new Int3(1, 3, 1), 100);

            Assert.AreEqual(new Int3(1, 3, 1), _palette.SizeCells);
        }

        /// <summary>Y 軸のトグルを押すと <c>BlockSizeChanged</c> が <c>(1,3,1)</c> を流す。</summary>
        [Test]
        public void Palette_YAxisToggle_RaisesSizeWithIndependentAxes()
        {
            _palette.SetSelection(BlockColorId.Green, new Int3(1, 1, 1), 100);

            Int3? reported = null;
            _palette.BlockSizeChanged += size => reported = size;

            Assert.AreEqual(BlockSpec.MaxCellsPerAxis, _palette.ToggleCountPerAxis, "6 段階");

            // Y 行（軸 1）の 3 セル目（1.5m = cells 3）を押す。軸ごとに 6 個のトグル。
            Toggle yThree = _palette.GetAxisToggle(axis: 1, index: 2);

            Assert.IsNotNull(yThree, "Y 軸の 3 セル目のトグルがある");
            Assert.IsFalse(yThree.isOn, "前提: まだ選ばれていない（Y=1）");

            yThree.isOn = true;

            Assert.IsNotNull(reported, "BlockSizeChanged が発火する");
            Assert.AreEqual(new Int3(1, 3, 1), reported.Value, "3 軸そのまま（最大値へ潰さない）");
            Assert.AreEqual(new Int3(1, 3, 1), _palette.SizeCells, "X/Z は 1 のまま");
        }

        /// <summary>範囲外はクランプする（0 や 7 を通さない）。</summary>
        [Test]
        public void Palette_ClampsOutOfRangeAxes()
        {
            _palette.SetSelection(BlockColorId.Green, new Int3(0, 7, 99), 100);

            Assert.AreEqual(
                new Int3(BlockSpec.MinCellsPerAxis, BlockSpec.MaxCellsPerAxis, BlockSpec.MaxCellsPerAxis),
                _palette.SizeCells);
        }

        // ------------------------------------------------------------------
        // モードトグル
        // ------------------------------------------------------------------

        /// <summary>「配置 / 削除」の 2 択がある。既定は配置。</summary>
        [Test]
        public void Palette_HasModeToggle_DefaultingToPlace()
        {
            Assert.AreEqual(2, _palette.ModeToggleCount, "配置 / 削除 の 2 つ");
            Assert.AreEqual(PlacementMode.Place, _palette.SelectedPlacementMode, "既定は配置（安全側）");
            Assert.IsTrue(_palette.GetModeToggle(0).isOn, "「配置」が選択済みで描画される");
        }

        /// <summary>「削除」を押すと <c>PlacementModeChanged(Delete)</c> が流れる。</summary>
        [Test]
        public void Palette_DeleteToggle_RaisesModeChanged()
        {
            PlacementMode? reported = null;
            _palette.PlacementModeChanged += mode => reported = mode;

            Toggle delete = _palette.GetModeToggle((int)PlacementMode.Delete);
            Assert.IsNotNull(delete);

            delete.isOn = true;

            Assert.AreEqual(PlacementMode.Delete, _palette.SelectedPlacementMode);
            Assert.AreEqual(PlacementMode.Delete, reported, "イベントで外へ流す");
        }

        /// <summary>モードを UI 発火なしで設定できる（<c>AppRoot</c> の初期同期用）。</summary>
        [Test]
        public void Palette_SetPlacementMode_DoesNotRaiseEvent()
        {
            int raised = 0;
            _palette.PlacementModeChanged += _ => raised++;

            _palette.SetPlacementMode(PlacementMode.Delete);

            Assert.AreEqual(PlacementMode.Delete, _palette.SelectedPlacementMode);
            Assert.AreEqual(0, raised, "同期でイベントを発火しない");
            Assert.IsTrue(_palette.GetModeToggle((int)PlacementMode.Delete).isOn);
        }

        // ------------------------------------------------------------------
        // 配置コントローラ側の Int3
        // ------------------------------------------------------------------

        /// <summary>
        /// <see cref="BlockPlacementController.CurrentSizeCells"/> は <see cref="Int3"/>。
        /// <c>X=1, Y=3, Z=1</c> を選ぶと <see cref="BlockData.SizeCells"/> も <c>(1,3,1)</c>。
        /// </summary>
        [Test]
        public void PlacementController_CurrentSpec_KeepsIndependentAxes()
        {
            var controllerRoot = new GameObject("PlacementTest");
            try
            {
                var controller = controllerRoot.AddComponent<BlockPlacementController>();

                controller.CurrentSizeCells = new Int3(1, 3, 1);

                Assert.AreEqual(new Int3(1, 3, 1), controller.CurrentSizeCells);
                Assert.AreEqual(new Int3(1, 3, 1), controller.CurrentSpec.SizeCells,
                    "プレビュー / 配置にそのまま使う");
            }
            finally
            {
                Object.DestroyImmediate(controllerRoot);
            }
        }

        /// <summary>プレビューのスケールが <c>(0.5, 1.5, 0.5)</c> になる（1 セル = 0.5m）。</summary>
        [Test]
        public void Preview_ScaleForIndependentAxes_IsHalfMeterPerCell()
        {
            Vector3 scale = Core.Grid.GridFrame.ScaleFor(new Int3(1, 3, 1));

            Assert.AreEqual(0.5f, scale.x, 1e-5f);
            Assert.AreEqual(1.5f, scale.y, 1e-5f);
            Assert.AreEqual(0.5f, scale.z, 1e-5f);
        }

        /// <summary>配置コントローラのモードは既定で配置（削除しない）。</summary>
        [Test]
        public void PlacementController_DefaultMode_IsPlace()
        {
            var controllerRoot = new GameObject("PlacementTest");
            try
            {
                var controller = controllerRoot.AddComponent<BlockPlacementController>();
                Assert.AreEqual(PlacementMode.Place, controller.Mode);
            }
            finally
            {
                Object.DestroyImmediate(controllerRoot);
            }
        }

    }
}
