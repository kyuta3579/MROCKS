namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.App.World;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>
    /// <see cref="WorldRenderer"/> の再構築手順（設計 02 §6）と、色 / 透明度のマテリアル決定（設計 03 §4.3）。
    /// </summary>
    [TestFixture]
    [Category("World")]
    public sealed class WorldRendererTests
    {
        private GameObject _root;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("WorldRootTest");
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
        }

        // ------------------------------------------------------------------
        // 手順 2/4/5: 座標変換とスキップ
        // ------------------------------------------------------------------

        /// <summary>ブロックの中心は <c>Frame.CellCenterToWorld</c>、スケールは <c>size * 0.5</c>。</summary>
        [Test]
        public void Plan_UsesCellCenterAndHalfCellScale()
        {
            var world = new WorldData { Frame = new GridFrame { Origin = Vector3.zero, YawDegrees = 0f } };
            world.Blocks.Add(new BlockData(new Int3(0, 0, 0), new Int3(2, 1, 2), BlockColorId.Green, 100));

            WorldRenderPlanner.Plan plan = WorldRenderPlanner.Build(world);

            Assert.AreEqual(1, plan.Items.Count);
            BlockDrawItem item = plan.Items[0];

            Assert.AreEqual(new Vector3(0.5f, 0.25f, 0.5f), item.Center, "中心 = (cell + size/2) * 0.5");
            Assert.AreEqual(new Vector3(1f, 0.5f, 1f), item.Scale, "1m Cube に size * 0.5 を掛ける");
            Assert.AreEqual(0f, item.Rotation.eulerAngles.y, 1e-3f, "yaw = 0");
        }

        /// <summary>yaw は Transform の回転として表現される。</summary>
        [Test]
        public void Plan_AppliesYawToRotation()
        {
            var world = new WorldData { Frame = new GridFrame { Origin = Vector3.zero, YawDegrees = 90f } };
            world.Blocks.Add(new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.Green, 100));

            WorldRenderPlanner.Plan plan = WorldRenderPlanner.Build(world);

            Assert.AreEqual(90f, plan.Items[0].Rotation.eulerAngles.y, 1e-3f);
        }

        /// <summary>原点が動くと全ブロックが同じだけ動く（設計 02 §5.4）。</summary>
        [Test]
        public void Plan_AppliesFrameOrigin()
        {
            var world = new WorldData { Frame = new GridFrame { Origin = new Vector3(2f, 0f, -1f), YawDegrees = 0f } };
            world.Blocks.Add(new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.Green, 100));

            WorldRenderPlanner.Plan plan = WorldRenderPlanner.Build(world);

            Assert.AreEqual(new Vector3(2.25f, 0.25f, -0.75f), plan.Items[0].Center);
        }

        /// <summary>仕様外のブロックはスキップし、ワールド全体は捨てない（設計 02 §6）。</summary>
        [Test]
        public void Plan_SkipsInvalidBlocks_ButKeepsOthers()
        {
            var world = new WorldData();
            world.Blocks.Add(new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.Green, 100));
            world.Blocks.Add(new BlockData(new Int3(0, 0, 1), new Int3(7, 1, 1), BlockColorId.Red, 100));  // size 7 = 不正
            world.Blocks.Add(null);
            world.Blocks.Add(new BlockData(new Int3(0, 0, 2), new Int3(1, 1, 1), BlockColorId.Green, 101)); // α 101 = 不正
            world.Blocks.Add(new BlockData(new Int3(1, 0, 0), new Int3(1, 1, 1), BlockColorId.Blue, 100));

            WorldRenderPlanner.Plan plan = WorldRenderPlanner.Build(world);

            Assert.AreEqual(2, plan.Items.Count, "有効な 2 個だけ描く");
            Assert.AreEqual(new[] { 1, 2, 3 }, plan.SkippedIndices.ToArray(), "スキップした添字を残す");
            Assert.AreEqual(0, plan.Items[0].SourceIndex, "添字は詰めない（削除の特定に使う）");
            Assert.AreEqual(4, plan.Items[1].SourceIndex);
        }

        /// <summary>null のワールドでも例外を出さない。</summary>
        [Test]
        public void Plan_HandlesNullWorld()
        {
            WorldRenderPlanner.Plan plan = WorldRenderPlanner.Build(null);

            Assert.AreEqual(0, plan.Items.Count);
            Assert.AreEqual(0, plan.SkippedIndices.Count);
        }

        // ------------------------------------------------------------------
        // 色 / 透明度 → マテリアル（設計 03 §4.3）
        // ------------------------------------------------------------------

        /// <summary>不透明ブロックは Lit（遮蔽あり・<see cref="BlockMaterials.LitShaderName"/>）。</summary>
        [Test]
        public void Appearance_Opaque_UsesLit()
        {
            BlockAppearance appearance = BlockAppearanceResolver.Resolve(BlockColorId.Green, 100);

            Assert.AreEqual(BlockSurfaceKind.Lit, appearance.Kind);
            Assert.AreEqual(1f, appearance.Color.a, 1e-4f);
            Assert.AreEqual(BlockColorId.Green, appearance.ColorId);
            Assert.AreEqual(100, appearance.AlphaPercent);
            StringAssert.Contains("BlockOccluded", BlockMaterials.LitShaderName);
        }

        /// <summary>
        /// Lit は乗算済みブレンド（<c>One OneMinusSrcAlpha</c>）なので、
        /// 半透明では RGB も α 倍する（そうしないと加算されて白飛びする）。
        /// </summary>
        [Test]
        public void Appearance_SemiTransparent_PremultipliesRgb()
        {
            BlockAppearance appearance = BlockAppearanceResolver.Resolve(BlockColorId.Green, 40);

            Assert.AreEqual(BlockSurfaceKind.Lit, appearance.Kind);
            Assert.AreEqual(0.4f, appearance.Color.a, 1e-4f);
            Assert.AreEqual(40, appearance.AlphaPercent, "マテリアルのキーは % の整数");

            Color linear = PaletteSpec.Linear(BlockColorId.Green);
            Assert.AreEqual(linear.r * 0.4f, appearance.Color.r, 1e-4f, "RGB も α 倍");
            Assert.AreEqual(linear.g * 0.4f, appearance.Color.g, 1e-4f);
        }

        /// <summary>0..1 の透明度も同じ結果になる（% に丸めてから解決する）。</summary>
        [Test]
        public void Appearance_Alpha01Overload_RoundsToPercent()
        {
            BlockAppearance fromPercent = BlockAppearanceResolver.Resolve(BlockColorId.Green, 40);
            BlockAppearance fromFloat = BlockAppearanceResolver.Resolve(BlockColorId.Green, 0.4f);

            Assert.AreEqual(fromPercent.AlphaPercent, fromFloat.AlphaPercent);
            Assert.AreEqual(fromPercent.Color.a, fromFloat.Color.a, 1e-4f);
        }

        /// <summary>透明度 0% は輪郭だけ（α 0.15）で「そこにある」ことを示す。</summary>
        [Test]
        public void Appearance_ZeroAlpha_UsesOutline()
        {
            BlockAppearance appearance = BlockAppearanceResolver.Resolve(BlockColorId.Black, 0);

            Assert.AreEqual(BlockSurfaceKind.TransparentOutline, appearance.Kind);
            Assert.AreEqual(BlockAppearanceResolver.OutlineAlpha, appearance.Color.a, 1e-4f);
            StringAssert.Contains("BlockOutline", BlockMaterials.UnlitShaderName);
        }

        /// <summary>透明度の範囲外はクランプする。</summary>
        [Test]
        public void Appearance_ClampsAlpha()
        {
            Assert.AreEqual(1f, BlockAppearanceResolver.Resolve(BlockColorId.Green, 500).Color.a, 1e-4f);
            Assert.AreEqual(
                BlockSurfaceKind.TransparentOutline,
                BlockAppearanceResolver.Resolve(BlockColorId.Green, -20).Kind);
        }

        /// <summary>9 色すべてで例外を出さない。</summary>
        [Test]
        public void Appearance_HandlesAllNineColors()
        {
            for (int i = 0; i < BlockSpec.ColorCount; i++)
            {
                var color = (BlockColorId)i;
                BlockAppearance appearance = BlockAppearanceResolver.Resolve(color, 70);

                Assert.AreEqual(BlockSurfaceKind.Lit, appearance.Kind, color.ToString());
                Assert.AreEqual(0.7f, appearance.Color.a, 1e-4f, color.ToString());
            }
        }

        /// <summary>透明度 %→0..1 の変換。</summary>
        [Test]
        public void AlphaFromPercent_ConvertsAndClamps()
        {
            Assert.AreEqual(1f, BlockAppearanceResolver.AlphaFromPercent(100), 1e-4f);
            Assert.AreEqual(0.5f, BlockAppearanceResolver.AlphaFromPercent(50), 1e-4f);
            Assert.AreEqual(0f, BlockAppearanceResolver.AlphaFromPercent(0), 1e-4f);
            Assert.AreEqual(1f, BlockAppearanceResolver.AlphaFromPercent(200), 1e-4f, "範囲外はクランプ");
        }

        // ------------------------------------------------------------------
        // シェーダ名（実測値・推測しない）
        // ------------------------------------------------------------------

        /// <summary>シェーダ名は実測値。存在しない名前を書いていないこと。</summary>
        [Test]
        public void BlockMaterials_ShaderNamesExist()
        {
            Assert.IsNotNull(Shader.Find(BlockMaterials.LitShaderName), BlockMaterials.LitShaderName);
            Assert.IsNotNull(Shader.Find(BlockMaterials.UnlitShaderName), BlockMaterials.UnlitShaderName);
            Assert.IsNotNull(Shader.Find(BlockMaterials.GridShaderName), BlockMaterials.GridShaderName);
        }

        /// <summary>
        /// 色プロパティ名も実測値。自前シェーダは両方 <c>_BaseColor</c>（URP の慣習）。
        /// </summary>
        [Test]
        public void BlockMaterials_ColorPropertiesMatchShaders()
        {
            Shader lit = Shader.Find(BlockMaterials.LitShaderName);
            var litMaterial = new Material(lit);

            Shader unlit = Shader.Find(BlockMaterials.UnlitShaderName);
            var unlitMaterial = new Material(unlit);

            try
            {
                Assert.IsTrue(litMaterial.HasProperty(BlockViewPool.LitColorProperty), "_BaseColor");
                Assert.AreEqual("_BaseColor", BlockViewPool.LitColorProperty);

                Assert.IsTrue(unlitMaterial.HasProperty(BlockViewPool.UnlitColorProperty), "_BaseColor");
                Assert.AreEqual("_BaseColor", BlockViewPool.UnlitColorProperty);

                // 遮蔽は自前のグローバル float で制御する（SDK のキーワードではない）。
                Assert.IsFalse(litMaterial.HasProperty("_OcclusionEnabled"),
                    "_OcclusionEnabled は UnityPerMaterial の外（グローバル）に置くこと");
            }
            finally
            {
                Object.DestroyImmediate(litMaterial);
                Object.DestroyImmediate(unlitMaterial);
            }
        }

        // ------------------------------------------------------------------
        // プール
        // ------------------------------------------------------------------

        /// <summary>借りて返しても台数が増えない（プールとして機能する）。</summary>
        [Test]
        public void BlockViewPool_ReusesInstances()
        {
            var pool = new BlockViewPool(_root.transform);
            var frame = new GridFrame();

            pool.Apply(pool.Rent(), new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.Green, 100), frame);
            pool.Apply(pool.Rent(), new BlockData(new Int3(1, 0, 0), new Int3(1, 1, 1), BlockColorId.Red, 100), frame);
            Assert.AreEqual(2, pool.ActiveCount);

            pool.ReturnAll();
            Assert.AreEqual(0, pool.ActiveCount);
            Assert.AreEqual(2, pool.IdleCount, "2 個がプールへ戻る");

            pool.Apply(pool.Rent(), new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.Blue, 100), frame);
            Assert.AreEqual(1, pool.ActiveCount);
            Assert.AreEqual(1, pool.IdleCount, "新規生成せず 1 個を再利用した");
            Assert.AreEqual(2, _root.transform.childCount, "GameObject は 2 個のまま");
        }

        /// <summary>プールが作っていないビューを返しても壊れない（二重返却の吸収）。</summary>
        [Test]
        public void BlockViewPool_ReturnIgnoresForeignView()
        {
            var pool = new BlockViewPool(_root.transform);
            BlockView rented = pool.Rent();

            Assert.DoesNotThrow(() => pool.Return(null));
            Assert.DoesNotThrow(() => pool.Return(rented));
            Assert.DoesNotThrow(() => pool.Return(rented), "二重返却");

            Assert.AreEqual(0, pool.ActiveCount);
            Assert.AreEqual(1, pool.IdleCount, "二重に積まない");
        }

        /// <summary>借りたビューは <c>MrocksBlock</c> レイヤに置かれる（配置レイのヒット対象）。</summary>
        [Test]
        public void BlockViewPool_SetsBlockLayer()
        {
            var pool = new BlockViewPool(_root.transform);
            BlockView view = pool.Rent();

            Assert.AreEqual(MrocksLayers.BlockIndex, view.gameObject.layer, "配置レイのヒット対象にする");
            Assert.IsNotNull(view.GetComponent<Collider>(), "削除のための当たり判定を持つ");
        }

        // ------------------------------------------------------------------
        // マテリアルアセット
        // ------------------------------------------------------------------

        /// <summary>
        /// 作成したマテリアルが実在し、期待するシェーダを指していること
        /// （<see cref="WorldRenderer"/> はアセットではないが、T7-4 の成果物の固定）。
        /// </summary>
        [Test]
        public void MaterialAssets_ExistWithExpectedShaders()
        {
            AssertMaterial("Assets/Mrocks/Materials/BlockLit.mat", BlockMaterials.LitShaderName);
            AssertMaterial("Assets/Mrocks/Materials/BlockOutline.mat", BlockMaterials.UnlitShaderName);
            AssertMaterial("Assets/Mrocks/Materials/GridLine.mat", BlockMaterials.GridShaderName);
        }

        private static void AssertMaterial(string path, string expectedShader)
        {
#if UNITY_EDITOR
            var material = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(path);
            Assert.IsNotNull(material, $"{path} がありません");
            Assert.AreEqual(expectedShader, material.shader.name, $"{path} のシェーダ");
#else
            Assert.Ignore("AssetDatabase は Editor のみ");
#endif
        }
    }
}
