namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.App.Interaction;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using Mrocks.Tests.EditMode.Fakes;

    /// <summary>
    /// 2 段階プレビュー（設計 03 §1.7）。持ち手は常時、配置はグリッド上を指したときだけ。
    /// </summary>
    [TestFixture]
    [Category("Placement")]
    public sealed class BlockPreviewVisualTests
    {
        private GameObject _root;
        private BlockPreviewVisual _sut;
        private GridFrame _frame;

        [SetUp]
        public void SetUp()
        {
            _frame = GridFrame.Default;

            _root = new GameObject("PreviewTest");
            _sut = _root.AddComponent<BlockPreviewVisual>();

            // Awake は AddComponent で同期的に走る（EditMode でも呼ばれる）。
            // 走らない環境でも同じ本体を明示的に呼べるよう、状態だけ確認する。
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
        }

        private static BlockData Spec(int cells = 1, BlockColorId color = BlockColorId.Green, int alpha = 100)
            => new BlockData(Int3.Zero, new Int3(cells, cells, cells), color, alpha);

        /// <summary>持ち手プレビューは <c>origin + forward * 0.30m</c> に出る（設計 03 §1.7）。</summary>
        [Test]
        public void HandPreview_SitsAtThirtyCentimetersAlongRay()
        {
            var source = new FakeBlockRaySource("right-hand", new Vector3(0f, 1.5f, 0f), Vector3.forward);

            _sut.Show(source, _frame, Spec(), false);

            Assert.IsTrue(_sut.IsHandVisible, "持ち手プレビューは常に出す");
            Assert.AreEqual(
                new Vector3(0f, 1.5f, BlockPreviewVisual.HandOffsetMeters),
                _sut.HandPreview.position,
                "origin + forward * 0.30m");
        }

        /// <summary>レイがグリッドを指していない（配置先なし）ときは持ち手だけ。</summary>
        [Test]
        public void PlacementPreview_IsHidden_WhenNoPlacement()
        {
            var source = new FakeBlockRaySource("right-hand", new Vector3(0f, 1.5f, 0f), Vector3.forward);

            _sut.Show(source, _frame, Spec(), false);

            Assert.IsTrue(_sut.IsHandVisible, "右手にブロックがあることが分かる");
            Assert.IsFalse(_sut.IsPlacementVisible, "配置先が無ければ配置プレビューは出さない");
        }

        /// <summary>配置先セルを渡すと、その中心に配置プレビューが出る。</summary>
        [Test]
        public void PlacementPreview_SitsAtCellCenter()
        {
            var source = new FakeBlockRaySource("right-hand", new Vector3(0f, 1.5f, 0f), Vector3.forward);
            var cell = new Int3(2, 0, 3);

            _sut.Show(source, _frame, Spec(2), showPlacement: true, placementCell: cell);

            Assert.IsTrue(_sut.IsHandVisible, "両方出す");
            Assert.IsTrue(_sut.IsPlacementVisible);
            Assert.AreEqual(
                _frame.CellCenterToWorld(cell, new Int3(2, 2, 2)),
                _sut.PlacementPreview.position,
                "Frame.CellCenterToWorld(snapCell, size)");
        }

        /// <summary>配置プレビューは持ち手より薄い（α 0.35 vs 0.5・設計 03 §1.7）。</summary>
        [Test]
        public void PlacementPreview_IsMoreTransparentThanHandPreview()
        {
            Assert.Less(BlockPreviewVisual.PlacementAlpha, BlockPreviewVisual.HandAlpha);
            Assert.AreEqual(0.35f, BlockPreviewVisual.PlacementAlpha, 1e-4f);
            Assert.AreEqual(0.5f, BlockPreviewVisual.HandAlpha, 1e-4f);
        }

        /// <summary>セルを指定した版で配置先を動かすと位置が追随する（0.5m 刻み）。</summary>
        [Test]
        public void PlacementPreview_FollowsCell()
        {
            var source = new FakeBlockRaySource("right-hand", new Vector3(0f, 1.5f, 0f), Vector3.forward);

            _sut.Show(source, _frame, Spec(), showPlacement: true, placementCell: new Int3(0, 0, 0));
            Vector3 first = _sut.PlacementPreview.position;

            _sut.SetPlacementCell(_frame, new Int3(2, 0, 0), Spec());
            Vector3 second = _sut.PlacementPreview.position;

            Assert.AreEqual(1.0f, second.x - first.x, 1e-4f, "2 セル = 2 * 0.5m = 1.0m 動く");
            Assert.AreEqual(0f, second.y - first.y, 1e-4f);
        }

        /// <summary>未初期化のレイ（原点 0）では何も出さない（Phase 4-A の懸念 2）。</summary>
        [Test]
        public void Show_WithUninitializedRay_HidesEverything()
        {
            var source = new FakeBlockRaySource("right-hand", Vector3.zero, Vector3.forward);

            _sut.Show(source, _frame, Spec(), showPlacement: true, placementCell: Int3.Zero);

            Assert.IsFalse(_sut.IsHandVisible);
            Assert.IsFalse(_sut.IsPlacementVisible);
        }

        /// <summary>null を渡しても例外を出さない。</summary>
        [Test]
        public void Show_WithNullSource_DoesNotThrow()
        {
            Assert.DoesNotThrow(() => _sut.Show(null, _frame, Spec(), showPlacement: true, placementCell: Int3.Zero));
            Assert.IsFalse(_sut.IsHandVisible);
        }

        /// <summary>null の spec でも例外を出さない。</summary>
        [Test]
        public void Show_WithNullSpec_DoesNotThrow()
        {
            var source = new FakeBlockRaySource("right-hand", new Vector3(0f, 1.5f, 0f), Vector3.forward);

            Assert.DoesNotThrow(() => _sut.Show(source, _frame, null, showPlacement: true, placementCell: Int3.Zero));
        }

        /// <summary><see cref="BlockPreviewVisual.Hide"/> で両方消える。</summary>
        [Test]
        public void Hide_HidesBoth()
        {
            var source = new FakeBlockRaySource("right-hand", new Vector3(0f, 1.5f, 0f), Vector3.forward);
            _sut.Show(source, _frame, Spec(), showPlacement: true, placementCell: new Int3(0, 0, 2));

            _sut.Hide();

            Assert.IsFalse(_sut.IsHandVisible);
            Assert.IsFalse(_sut.IsPlacementVisible);
        }

        /// <summary>プレビューは <c>MrocksPreview</c> レイヤに置く（配置レイが自分に当たらない）。</summary>
        [Test]
        public void Preview_IsNotOnBlockLayer()
        {
            var source = new FakeBlockRaySource("right-hand", new Vector3(0f, 1.5f, 0f), Vector3.forward);
            _sut.Show(source, _frame, Spec(), false);

            int layer = _sut.HandPreview.gameObject.layer;

            Assert.AreEqual(Mrocks.App.World.MrocksLayers.PreviewIndex, layer);
            Assert.AreNotEqual(Mrocks.App.World.MrocksLayers.BlockIndex, layer,
                "MrocksBlock に置くと自分のプレビューへ吸着する");
        }

        /// <summary>サイズは <c>size * 0.5</c>（1m Cube プレハブ）。</summary>
        [Test]
        public void HandPreview_ScaleFollowsSpec()
        {
            var source = new FakeBlockRaySource("right-hand", new Vector3(0f, 1.5f, 0f), Vector3.forward);

            _sut.Show(source, _frame, Spec(3), false);

            Assert.AreEqual(new Vector3(1.5f, 1.5f, 1.5f), _sut.HandPreview.localScale, "3 セル = 1.5m");
        }
    }
}
