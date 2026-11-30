namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.App.Interaction;
    using Mrocks.App.World;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>
    /// 削除モードのポインタ・輪郭ハイライト（ユーザー要望 2026-11-30）。
    /// </summary>
    /// <remarks>
    /// <b>解く問題:</b>削除モードで「何が消えるか」が分からない。
    /// 表示の有無は <see cref="DeleteHighlightPlanner"/>（純ロジック）が決めるので、
    /// GameObject 無しで「配置モードでは出さない／モードを抜けたら消える／位置と大きさが正しい」を固定できる。
    /// </remarks>
    [TestFixture]
    [Category("Placement")]
    public sealed class DeleteHighlightTests
    {
        private GameObject _root;
        private DeleteHighlightVisual _sut;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("DeleteHighlightTest");
            _sut = _root.AddComponent<DeleteHighlightVisual>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
        }

        private static WorldData World(params BlockData[] blocks)
        {
            var world = new WorldData { Frame = GridFrame.Default };
            world.Blocks.AddRange(blocks);
            return world;
        }

        private static BlockData Block(Int3 cell, Int3 size) => new BlockData(cell, size, BlockColorId.Green, 100);

        private static PlacementTarget Deletion(int index, Vector3 point)
            => new PlacementTarget(PlacementTargetKind.ExistingBlock, point, Int3.Zero, index);

        private static readonly Ray UsableRay = new Ray(new Vector3(0f, 1.5f, 0f), Vector3.forward);

        /// <summary><see cref="Vector3"/> の比較（NUnit の <c>AreEqual</c> は Vector3 を受けると
        /// 数値オーバーロードへ落ちるため、コンポーネントごとに比べる）。</summary>
        private static void AssertVector(Vector3 expected, Vector3 actual, string message = null)
        {
            Assert.AreEqual(expected.x, actual.x, 1e-5f, $"x {message}");
            Assert.AreEqual(expected.y, actual.y, 1e-5f, $"y {message}");
            Assert.AreEqual(expected.z, actual.z, 1e-5f, $"z {message}");
        }

        // ------------------------------------------------------------------
        // モード連動（受け入れ条件 7 の中核）
        // ------------------------------------------------------------------

        /// <summary><b>配置モードではポインタも輪郭も出さない。</b></summary>
        [Test]
        public void Resolve_PlaceMode_HidesEverything()
        {
            WorldData world = World(Block(new Int3(1, 0, 2), new Int3(1, 1, 1)));
            PlacementTarget target = Deletion(0, new Vector3(0.5f, 0.5f, 1.5f));

            DeleteHighlightState state = DeleteHighlightPlanner.Resolve(
                PlacementMode.Place, target, GridFrame.Default, world, UsableRay, hasUsableRay: true);

            Assert.IsFalse(state.ShowPointer, "配置モードではポインタを出さない");
            Assert.IsFalse(state.ShowOutline, "配置モードでは輪郭を出さない");
        }

        /// <summary><b>削除モードを抜けると即座に消える</b>（モードを引数で受け取るので遅延しない）。</summary>
        [Test]
        public void Resolve_DeleteModeThenPlace_HidesImmediately()
        {
            WorldData world = World(Block(new Int3(0, 0, 2), new Int3(2, 1, 1)));
            PlacementTarget target = Deletion(0, new Vector3(1f, 0.5f, 3f));

            DeleteHighlightState delete = DeleteHighlightPlanner.Resolve(
                PlacementMode.Delete, target, GridFrame.Default, world, UsableRay, hasUsableRay: true);

            Assert.IsTrue(delete.ShowPointer);
            Assert.IsTrue(delete.ShowOutline);

            DeleteHighlightState place = DeleteHighlightPlanner.Resolve(
                PlacementMode.Place, target, GridFrame.Default, world, UsableRay, hasUsableRay: true);

            Assert.IsFalse(place.ShowPointer);
            Assert.IsFalse(place.ShowOutline);
        }

        /// <summary>
        /// <see cref="DeleteHighlightVisual.Apply"/> に <see cref="DeleteHighlightState.Hidden"/> を渡すと
        /// 実際に非表示になる（消し忘れの回帰）。
        /// </summary>
        [Test]
        public void Apply_Hidden_DeactivatesPointerAndOutline()
        {
            WorldData world = World(Block(new Int3(0, 0, 2), new Int3(1, 1, 1)));
            PlacementTarget target = Deletion(0, new Vector3(0f, 0.25f, 1.25f));

            DeleteHighlightState shown = DeleteHighlightPlanner.Resolve(
                PlacementMode.Delete, target, GridFrame.Default, world, UsableRay, hasUsableRay: true);

            _sut.Apply(shown);
            Assert.IsTrue(_sut.IsPointerVisible, "削除モードではポインタが出る");
            Assert.IsTrue(_sut.IsOutlineVisible, "削除モードでは輪郭が出る");

            _sut.Apply(DeleteHighlightState.Hidden);
            Assert.IsFalse(_sut.IsPointerVisible, "モードを抜けたらポインタが消える");
            Assert.IsFalse(_sut.IsOutlineVisible, "モードを抜けたら輪郭が消える");
        }

        // ------------------------------------------------------------------
        // ポインタ
        // ------------------------------------------------------------------

        /// <summary>削除モードではレイの当たった点にポインタを出す。</summary>
        [Test]
        public void Resolve_DeleteMode_ShowsPointerAtHitPoint()
        {
            WorldData world = World(Block(new Int3(0, 0, 2), new Int3(1, 1, 1)));
            var hit = new Vector3(0.25f, 0.5f, 1.0f);

            DeleteHighlightState state = DeleteHighlightPlanner.Resolve(
                PlacementMode.Delete, Deletion(0, hit), GridFrame.Default, world, UsableRay, hasUsableRay: true);

            Assert.IsTrue(state.ShowPointer);
            AssertVector(hit, state.PointerPosition);
        }

        /// <summary>
        /// 何も当たっていなくてもポインタは出す（空間を指していることが分かる）。
        /// 位置はレイに沿ったフォールバック距離。
        /// </summary>
        [Test]
        public void Resolve_DeleteModeWithoutTarget_StillShowsPointer()
        {
            DeleteHighlightState state = DeleteHighlightPlanner.Resolve(
                PlacementMode.Delete,
                PlacementTarget.None,
                GridFrame.Default,
                World(),
                UsableRay,
                hasUsableRay: true);

            Assert.IsTrue(state.ShowPointer, "何も無くても『どこを指しているか』は見せる");
            Assert.IsFalse(state.ShowOutline, "対象が無ければ輪郭は出さない");

            AssertVector(
                UsableRay.origin + UsableRay.direction * DeleteHighlightPlanner.PointerFallbackDistanceMeters,
                state.PointerPosition);
        }

        /// <summary>レイが未初期化なら何も出さない。</summary>
        [Test]
        public void Resolve_UnusableRay_HidesPointer()
        {
            DeleteHighlightState state = DeleteHighlightPlanner.Resolve(
                PlacementMode.Delete, PlacementTarget.None, GridFrame.Default, World(), default,
                hasUsableRay: false);

            Assert.IsFalse(state.ShowPointer);
            Assert.IsFalse(state.ShowOutline);
        }

        /// <summary>ポインタは 1〜2cm の範囲（要件）。</summary>
        [Test]
        public void PointerDiameter_IsOneToTwoCentimeters()
        {
            Assert.GreaterOrEqual(DeleteHighlightVisual.PointerDiameterMeters, 0.01f);
            Assert.LessOrEqual(DeleteHighlightVisual.PointerDiameterMeters, 0.02f);
        }

        /// <summary>ポインタは実際にその直径で表示される。</summary>
        [Test]
        public void Apply_Pointer_UsesConfiguredDiameter()
        {
            DeleteHighlightState state = DeleteHighlightPlanner.Resolve(
                PlacementMode.Delete, PlacementTarget.None, GridFrame.Default, World(), UsableRay, true);

            _sut.Apply(state);

            AssertVector(Vector3.one * DeleteHighlightVisual.PointerDiameterMeters, _sut.Pointer.localScale);
        }

        // ------------------------------------------------------------------
        // 輪郭
        // ------------------------------------------------------------------

        /// <summary>輪郭は削除対象のセル中心に、<see cref="DeleteHighlightPlanner.OutlineScale"/> 倍で出る。</summary>
        [Test]
        public void Resolve_DeleteMode_PlacesOutlineOverTargetBlock()
        {
            var size = new Int3(2, 1, 1);   // 1.0m × 0.5m × 0.5m
            var cell = new Int3(1, 0, 2);
            WorldData world = World(Block(cell, size));

            DeleteHighlightState state = DeleteHighlightPlanner.Resolve(
                PlacementMode.Delete, Deletion(0, new Vector3(1f, 0.5f, 1.5f)),
                GridFrame.Default, world, UsableRay, hasUsableRay: true);

            Assert.IsTrue(state.ShowOutline);
            AssertVector(
                GridFrame.Default.CellCenterToWorld(cell, size),
                state.OutlineCenter,
                "対象ブロックの中心");

            Vector3 bodyScale = GridFrame.ScaleFor(size);
            AssertVector(
                bodyScale * DeleteHighlightPlanner.OutlineScale,
                state.OutlineScale,
                "1.05 倍");
            Assert.Greater(DeleteHighlightPlanner.OutlineScale, 1f, "本体より大きい");
        }

        /// <summary>原点・yaw が動いたら輪郭も追従する。</summary>
        [Test]
        public void Resolve_FollowsFrame()
        {
            var frame = new GridFrame { Origin = new Vector3(4f, 0f, -3f), YawDegrees = 90f };
            var size = new Int3(1, 1, 1);
            var cell = new Int3(0, 0, 2);
            WorldData world = World(Block(cell, size));
            world.Frame = frame;

            DeleteHighlightState state = DeleteHighlightPlanner.Resolve(
                PlacementMode.Delete, Deletion(0, frame.Origin), frame, world, UsableRay, hasUsableRay: true);

            AssertVector(
                frame.CellCenterToWorld(cell, size),
                state.OutlineCenter);
            Assert.AreEqual(
                Quaternion.Euler(0f, 90f, 0f),
                state.OutlineRotation,
                "ブロック本体と同じ向き");
        }

        /// <summary>削除対象の添字が範囲外でも例外を出さない（防御）。</summary>
        [TestCase(-1)]
        [TestCase(5)]
        public void Resolve_InvalidIndex_DoesNotThrowAndHidesOutline(int index)
        {
            WorldData world = World(Block(Int3.Zero, new Int3(1, 1, 1)));

            DeleteHighlightState state = default;
            Assert.DoesNotThrow(() => state = DeleteHighlightPlanner.Resolve(
                PlacementMode.Delete,
                Deletion(index, Vector3.zero),
                GridFrame.Default,
                world,
                UsableRay,
                hasUsableRay: true));

            Assert.IsFalse(state.ShowOutline, "対象が引けなければ輪郭は出さない");
        }

        /// <summary>world が null でも例外を出さない。</summary>
        [Test]
        public void Resolve_NullWorld_DoesNotThrow()
        {
            DeleteHighlightState state = default;
            Assert.DoesNotThrow(() => state = DeleteHighlightPlanner.Resolve(
                PlacementMode.Delete, Deletion(0, Vector3.zero), GridFrame.Default, null, UsableRay, true));

            Assert.IsFalse(state.ShowOutline);
        }

        /// <summary>輪郭は対象より必ず大きい（本体に埋もれない）。</summary>
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(6)]
        public void OutlineScaleFor_IsAlwaysLargerThanBody(int cells)
        {
            Vector3 body = GridFrame.ScaleFor(new Int3(cells, cells, cells));
            Vector3 outline = DeleteHighlightPlanner.OutlineScaleFor(body);

            Assert.Greater(outline.x, body.x);
            Assert.Greater(outline.y, body.y);
            Assert.Greater(outline.z, body.z);

            // 帯が最低幅を確保している。
            float band = (outline.x - body.x) * 0.5f;
            Assert.GreaterOrEqual(band, DeleteHighlightPlanner.OutlineMinBandMeters - 1e-6f);
        }

        // ------------------------------------------------------------------
        // シェーダ（受け入れ条件 6）
        // ------------------------------------------------------------------

        /// <summary>
        /// ポインタ・輪郭は <b><c>Resources/</c> 配下のシェーダ</b>で描く。
        /// URP 標準の Unlit はビルドから除外されるため使わない（`findings.md` §22）。
        /// </summary>
        /// <remarks>
        /// <b>ポインタは <c>MROCKS/Unlit</c>（<c>Cull Off</c>）を使う。</b>
        /// <c>MROCKS/PreviewGlow</c> は <c>Cull Front</c> なので球では奥半球だけが描かれ、
        /// 対象ブロックの内側で深度に負けて<b>ポインタが見えなくなる</b>（実測）。
        /// </remarks>
        [Test]
        public void Pointer_UsesResourcesUnlitShader_NotPreviewGlow()
        {
            var state = DeleteHighlightPlanner.Resolve(
                PlacementMode.Delete, PlacementTarget.None, GridFrame.Default, World(), UsableRay, true);

            _sut.Apply(state);

            Assert.AreEqual(BlockMaterials.GridShaderName, _sut.ShaderName,
                "MROCKS/Unlit（Cull Off・Resources 配下）");
            Assert.AreNotEqual(
                BlockMaterials.PreviewGlowShaderName,
                _sut.ShaderName,
                "PreviewGlow は Cull Front なので球の手前半球が消える");
            Assert.AreNotEqual("Universal Render Pipeline/Unlit", _sut.ShaderName);

            var renderer = _sut.Pointer.GetComponent<MeshRenderer>();
            Assert.IsNotNull(renderer);
            Assert.IsNotNull(renderer.sharedMaterial);
            Assert.AreEqual("MROCKS/Unlit", renderer.sharedMaterial.shader.name);

            Color applied = renderer.sharedMaterial.GetColor(BlockViewPool.UnlitColorProperty);
            Assert.Greater(applied.r, applied.g, "赤系");
            Assert.Greater(applied.r, applied.b);
        }

        /// <summary>輪郭は赤で描かれる（ブロックの色に依らない）。</summary>
        [Test]
        public void Apply_Outline_UsesRedGlow()
        {
            WorldData world = World(Block(new Int3(0, 0, 2), new Int3(1, 1, 1)));
            world.Blocks[0].Color = BlockColorId.Blue;

            DeleteHighlightState state = DeleteHighlightPlanner.Resolve(
                PlacementMode.Delete, Deletion(0, Vector3.zero),
                GridFrame.Default, world, UsableRay, hasUsableRay: true);

            _sut.Apply(state);

            var renderer = _sut.Outline.GetComponent<MeshRenderer>();
            Assert.IsNotNull(renderer);
            Assert.IsNotNull(renderer.sharedMaterial);

            Color applied = renderer.sharedMaterial.GetColor(BlockViewPool.UnlitColorProperty);
            Color expected = BlockAppearanceResolver.ResolvePreviewOutline(BlockColorId.Red).Color;

            Assert.AreEqual(expected.r, applied.r, 1e-4f);
            Assert.AreEqual(expected.a, applied.a, 1e-4f);
            Assert.Greater(applied.r, applied.g, "赤系（緑・青より強い）");
            Assert.Greater(applied.r, applied.b);
        }
    }
}
