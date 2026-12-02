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

        /// <summary>
        /// 持ち手プレビューは<b>原寸の 1/10</b>（ユーザー決定 2026-11-29）。
        /// </summary>
        /// <remarks>
        /// 原寸だと 3.0m のブロックが眼前 30cm を塞ぐ。比率を保ったまま縮小するので、
        /// 選択中の寸法は <c>3.0 * 0.1 = 0.3m</c> のように読み取れる。
        /// </remarks>
        [Test]
        public void HandPreview_ScaleIsOneTenthOfFullSize()
        {
            var source = new FakeBlockRaySource("right-hand", new Vector3(0f, 1.5f, 0f), Vector3.forward);

            _sut.Show(source, _frame, Spec(3), false);

            Assert.AreEqual(
                new Vector3(1.5f, 1.5f, 1.5f) * BlockPreviewVisual.HandPreviewScale,
                _sut.HandPreview.localScale,
                "size(3 セル = 1.5m) * 0.1 = 0.15m");

            Assert.AreEqual(0.1f, BlockPreviewVisual.HandPreviewScale, 1e-6f, "1/10 固定");
        }

        /// <summary>最小サイズ（0.5m）は 5cm になる（ユーザー承認済み）。</summary>
        [Test]
        public void HandPreview_MinimumSizeIsFiveCentimeters()
        {
            var source = new FakeBlockRaySource("right-hand", new Vector3(0f, 1.5f, 0f), Vector3.forward);

            _sut.Show(source, _frame, Spec(1), false);

            Assert.AreEqual(
                new Vector3(0.05f, 0.05f, 0.05f),
                _sut.HandPreview.localScale,
                "0.5m * 0.1 = 5cm");
        }

        /// <summary>
        /// <b>配置プレビューは原寸</b>（持ち手だけが 1/10）。持ち手との差で「実際の大きさ」が分かる。
        /// </summary>
        [Test]
        public void PlacementPreview_StaysFullSize()
        {
            var source = new FakeBlockRaySource("right-hand", new Vector3(0f, 1.5f, 0f), Vector3.forward);

            _sut.Show(source, _frame, Spec(3), showPlacement: true, placementCell: new Int3(0, 0, 2));

            Assert.AreEqual(new Vector3(1.5f, 1.5f, 1.5f), _sut.PlacementPreview.localScale, "原寸");

            Vector3 hand = _sut.HandPreview.localScale;
            Vector3 placement = _sut.PlacementPreview.localScale;
            Assert.AreEqual(
                BlockPreviewVisual.HandPreviewScale,
                hand.x / placement.x,
                1e-5f,
                "持ち手は配置プレビューの 1/10");
        }

        /// <summary>輪郭は本体より <see cref="BlockPreviewVisual.PlacementOutlineScale"/> 倍。</summary>
        [Test]
        public void PlacementOutline_IsSlightlyLargerThanBody()
        {
            var source = new FakeBlockRaySource("right-hand", new Vector3(0f, 1.5f, 0f), Vector3.forward);

            _sut.Show(source, _frame, Spec(2), showPlacement: true, placementCell: new Int3(1, 0, 1));

            Assert.IsNotNull(_sut.PlacementOutline, "輪郭を出す");
            Assert.AreEqual(
                _sut.PlacementPreview.localScale * BlockPreviewVisual.PlacementOutlineScale,
                _sut.PlacementOutline.localScale,
                "輪郭は 1.04 倍");
            Assert.Greater(BlockPreviewVisual.PlacementOutlineScale, 1f);
        }

        /// <summary>
        /// <b>配置プレビューの本体はパレットの透明度そのまま</b>（固定値を使わない）。
        /// </summary>
        /// <remarks>
        /// 透明度 100% なら本番と同じ見た目で確認できる。0% なら
        /// <see cref="Mrocks.App.World.BlockAppearanceResolver"/> が輪郭のみに倒す。
        /// </remarks>
        [TestCase(100)]
        [TestCase(50)]
        [TestCase(0)]
        public void PlacementPreview_UsesSpecAlpha(int alphaPercent)
        {
            var source = new FakeBlockRaySource("right-hand", new Vector3(0f, 1.5f, 0f), Vector3.forward);
            var spec = new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.Blue, alphaPercent);

            _sut.Show(source, _frame, spec, showPlacement: true, placementCell: new Int3(0, 0, 2));

            float appliedAlpha = ReadAppliedAlpha(_sut.PlacementPreview);

            Mrocks.App.World.BlockAppearance expected =
                Mrocks.App.World.BlockAppearanceResolver.Resolve(BlockColorId.Blue, spec.Alpha01);

            Assert.AreEqual(expected.Color.a, appliedAlpha, 1e-4f,
                $"透明度 {alphaPercent}% がそのまま反映されること");
            Assert.AreEqual(spec.Alpha01, alphaPercent == 0 ? 0f : appliedAlpha, 1e-4f);
        }

        /// <summary>透明度を変えると追従する（前フレームの値が残らない）。</summary>
        [Test]
        public void PlacementPreview_AlphaChangeIsApplied()
        {
            var source = new FakeBlockRaySource("right-hand", new Vector3(0f, 1.5f, 0f), Vector3.forward);

            _sut.Show(source, _frame, Spec(1, BlockColorId.Green, 100), showPlacement: true, placementCell: Int3.Zero);
            float opaqueAlpha = ReadAppliedAlpha(_sut.PlacementPreview);

            _sut.Show(source, _frame, Spec(1, BlockColorId.Green, 20), showPlacement: true, placementCell: Int3.Zero);
            float faintAlpha = ReadAppliedAlpha(_sut.PlacementPreview);

            Assert.AreEqual(1f, opaqueAlpha, 1e-4f, "100% は不透明");
            Assert.AreEqual(0.2f, faintAlpha, 1e-4f, "20% に追随");
        }

        /// <summary>
        /// 輪郭は<b>加算合成の発光マテリアル</b>で、色は元の色から作る（固定の白ではない）。
        /// </summary>
        [Test]
        public void Outline_UsesAdditiveGlowOfTheBlockColor()
        {
            var source = new FakeBlockRaySource("right-hand", new Vector3(0f, 1.5f, 0f), Vector3.forward);

            _sut.Show(source, _frame, Spec(1, BlockColorId.Red, 100), showPlacement: true, placementCell: Int3.Zero);

            Transform outline = _sut.PlacementOutline;
            Assert.IsNotNull(outline);

            Mrocks.App.World.BlockAppearance expected =
                Mrocks.App.World.BlockAppearanceResolver.ResolvePreviewOutline(BlockColorId.Red);

            Assert.AreEqual(
                Mrocks.App.World.BlockSurfaceKind.PreviewOutline,
                expected.Kind,
                "加算合成のプレビュー用マテリアル");

            Color linear = Mrocks.Core.Spec.PaletteSpec.Linear(BlockColorId.Red);
            Color actual = ReadAppliedColor(outline);

            Assert.AreEqual(expected.Color.a, actual.a, 1e-3f);
            Assert.Greater(actual.r, linear.r, "元の色より明るい（発光）");
            Assert.Greater(actual.r, actual.g, "赤は赤のまま（白に固定していない）");
            Assert.Greater(actual.r, actual.b);
        }

        /// <summary>黒でも発光が見える（下限を足している）。</summary>
        [Test]
        public void Outline_BlackStillGlows()
        {
            Mrocks.App.World.BlockAppearance glow =
                Mrocks.App.World.BlockAppearanceResolver.ResolvePreviewOutline(BlockColorId.Black);

            Assert.Greater(glow.Color.r, 0.02f, "真っ黒だと加算しても見えない");
            Assert.AreEqual(glow.Color.r, glow.Color.g, 1e-3f, "黒は無彩色のまま");
            Assert.AreEqual(glow.Color.r, glow.Color.b, 1e-3f);
        }

        /// <summary>
        /// 小さな持ち手プレビューでも輪郭が見える（帯の最低幅を確保する）。
        /// </summary>
        /// <remarks>
        /// 5cm の箱を 1.04 倍すると帯は 1mm。実機では 1 ピクセル未満で消える。
        /// <see cref="BlockPreviewVisual.HandOutlineMinBandMeters"/> を確保するため倍率を上げる。
        /// </remarks>
        [Test]
        public void HandOutline_KeepsMinimumBandOnTinyBlocks()
        {
            var source = new FakeBlockRaySource("right-hand", new Vector3(0f, 1.5f, 0f), Vector3.forward);

            _sut.Show(source, _frame, Spec(1), showPlacement: true, placementCell: Int3.Zero);

            Transform body = _sut.HandPreview;
            Transform outline = _sut.HandOutline;

            Assert.IsNotNull(outline, "持ち手にも輪郭を出す（1/10 で色と存在が分かるように）");
            Assert.AreEqual(
                0.05f,
                body.localScale.x,
                1e-5f,
                "持ち手の本体は 5cm");

            float band = (outline.localScale.x - body.localScale.x) * 0.5f;
            Assert.GreaterOrEqual(
                band,
                BlockPreviewVisual.HandOutlineMinBandMeters - 1e-6f,
                $"輪郭の帯が細すぎる（{band * 1000f:0.00}mm）");
        }

        /// <summary>大きいブロックでは 1.04 倍のまま（必要以上に太らせない）。</summary>
        [Test]
        public void HandOutline_UsesDefaultScaleForLargeBlocks()
        {
            var source = new FakeBlockRaySource("right-hand", new Vector3(0f, 1.5f, 0f), Vector3.forward);

            _sut.Show(source, _frame, Spec(6), false);

            Transform body = _sut.HandPreview;
            Transform outline = _sut.HandOutline;

            Assert.AreEqual(
                body.localScale * BlockPreviewVisual.PlacementOutlineScale,
                outline.localScale,
                "3.0m の 1/10 = 0.3m なら 1.04 倍で十分");
        }

        // ------------------------------------------------------------------
        // ヘルパー
        // ------------------------------------------------------------------

        /// <summary>ビューに適用された色（マテリアル）を読む。</summary>
        /// <remarks>
        /// <b>色は <see cref="MaterialPropertyBlock"/> ではなくマテリアルが持つ。</b>
        /// SRP Batcher 有効時は PropertyBlock による <c>UnityPerMaterial</c> の上書きが
        /// 無効になるため（全ブロックが白くなった不具合の原因）。
        /// </remarks>
        private static Color ReadAppliedColor(Transform view)
        {
            var renderer = view.GetComponent<MeshRenderer>();
            Assert.IsNotNull(renderer, $"{view.name}: MeshRenderer が無い");

            Material material = renderer.sharedMaterial;
            Assert.IsNotNull(material, $"{view.name}: マテリアルが無い");

            // 自前シェーダは本体・輪郭とも _BaseColor（URP の慣習）。
            string property = material.shader != null
                              && material.shader.name == Mrocks.App.World.BlockMaterials.LitShaderName
                ? Mrocks.App.World.BlockViewPool.LitColorProperty
                : Mrocks.App.World.BlockViewPool.UnlitColorProperty;

            return material.GetColor(property);
        }

        /// <summary>ビューに適用された α を読む（本体・輪郭のどちらにも使う）。</summary>
        private static float ReadAppliedAlpha(Transform view) => ReadAppliedColor(view).a;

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

        // ------------------------------------------------------------------
        // T22-6: 既定経路も床を見る
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>床を渡すと、床の外を指した既定経路では配置プレビューを出さない</b>（設計 04 T22-6）。
        /// </summary>
        /// <remarks>
        /// 床の外（遠く）のフォールバック床を渡すと、レイと床平面の交点はその外側になるので
        /// <see cref="Mrocks.App.Interaction.PlacementTargetKind.NotPlaceable"/> になり、
        /// 配置プレビューは出ない（持ち手だけが残る）。
        /// </remarks>
        [Test]
        public void Show_WithFloorOutside_DoesNotShowPlacementPreview()
        {
            // 正面 (+Z) を向いたレイは床平面と交差しない…ので、下向きに変える。
            var source = new FakeBlockRaySource(
                "right-hand", new Vector3(0f, 1.5f, 0f), new Vector3(0f, -1f, 1f).normalized);

            Mrocks.Core.Grid.FloorRegion farFloor =
                Mrocks.Core.Grid.FloorRegion.Fallback(new Vector3(100f, 0f, 100f));

            _sut.Show(source, _frame, Spec(), showPlacementPreview: true, floor: farFloor);

            Assert.IsTrue(_sut.IsHandVisible, "持ち手は常に出す");
            Assert.IsFalse(_sut.IsPlacementVisible, "床の外なので配置プレビューは出さない");
        }

        /// <summary><b>床の内側を指せば既定経路でも配置プレビューが出る</b>（対照実験）。</summary>
        [Test]
        public void Show_WithFloorInside_ShowsPlacementPreview()
        {
            var source = new FakeBlockRaySource(
                "right-hand", new Vector3(0f, 1.5f, 0f), new Vector3(0f, -1f, 1f).normalized);

            Mrocks.Core.Grid.FloorRegion nearFloor =
                Mrocks.Core.Grid.FloorRegion.Fallback(Vector3.zero);

            _sut.Show(source, _frame, Spec(), showPlacementPreview: true, floor: nearFloor);

            Assert.IsTrue(_sut.IsPlacementVisible, "足下のフォールバック床の内側なので出る");
            Assert.AreEqual(
                _frame.CellCenterToWorld(new Int3(0, 0, 3), new Int3(1, 1, 1)),
                _sut.PlacementPreview.position,
                "交点 (0,0,1.5) → セル (0,0,3) の中心 = (0.25, 0.25, 1.75)");
        }
    }
}
