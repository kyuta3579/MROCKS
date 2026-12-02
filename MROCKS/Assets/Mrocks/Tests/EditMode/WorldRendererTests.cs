namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.TestTools;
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

        // ------------------------------------------------------------------
        // T21-6: 床の配線（グリッドのクリップ）と例外隔離
        // ------------------------------------------------------------------

        /// <summary>
        /// <see cref="WorldRenderer.SetFloor"/> に床を渡すとグリッドがクリップされ、
        /// <b>ブロック描画は変わらない</b>。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>床はワールドの有無と独立に反映される</b>（「部屋の事実」と「ワールドの事実」を混ぜない。
        /// 設計 01 §5.8.1）。
        /// </para>
        /// <para>
        /// <b>ここでグリッドが投げてもブロックは描かれる</b>ことも同時に固定する
        /// （<c>findings.md</c> §22 の再発防止）。
        /// </para>
        /// </remarks>
        [Test]
        public void SetFloor_ClippedGrid_KeepsBlocksDrawable()
        {
            var renderer = CreateRendererWithGrid(out GridLineRenderer grid);

            var world = new WorldData { Frame = GridFrame.Default };
            world.Blocks.Add(new BlockData(new Int3(0, 0, 2), new Int3(2, 1, 2), BlockColorId.Red, 100));

            renderer.Render(world);

            Assert.AreEqual(GridLineSpec.TotalLineCount, grid.LineCount, "床が無ければ矩形で 162 本");
            int buildsAfterRectangle = grid.BuildCount;

            var floor = FloorRegion.Create(0f, new System.Collections.Generic.List<Vector2>
            {
                new Vector2(-4f, -3f), new Vector2(4f, -3f),
                new Vector2(4f, 3f), new Vector2(-4f, 3f)
            });

            renderer.SetFloor(floor);

            Assert.AreEqual(floor, renderer.Floor, "WorldRenderer が床を保持する");
            Assert.AreEqual(buildsAfterRectangle + 1, grid.BuildCount, "床が届いたらメッシュを作り直す");
            Assert.Less(grid.LineCount, GridLineSpec.TotalLineCount, "矩形より少ない本数にクリップされる");
            Assert.AreEqual(1, renderer.DrawnCount, "★ブロックの描画は変わらない");

            // 例外隔離: グリッドの失敗で床の反映が止まらない。
            grid.RebuildFailureForTest = new System.InvalidOperationException("グリッド線の失敗（模擬）");
            LogAssert.Expect(
                LogType.Error,
                new System.Text.RegularExpressions.Regex(@"グリッド線の再生成に失敗しました"));

            Assert.DoesNotThrow(() => renderer.SetFloor(FloorRegion.Fallback(Vector3.zero)));

            grid.RebuildFailureForTest = null;
            Assert.AreEqual(1, renderer.DrawnCount, "グリッド失敗でもブロックは描かれたまま");
        }

        /// <summary>
        /// <b>床が変わらない再設定ではメッシュを作り直さない</b>（不変条件 I41）。
        /// </summary>
        /// <remarks>
        /// 原点再設定で毎回 162 本を再生成しないための固定。床は現実に固定なので、
        /// <see cref="WorldRenderer.RefreshFrame"/> を呼んでもポリゴンの指紋は変わらない。
        /// </remarks>
        [Test]
        public void RefreshFrame_WithSameFloor_DoesNotRebuildGridMesh()
        {
            var renderer = CreateRendererWithGrid(out GridLineRenderer grid);

            var floor = FloorRegion.Create(0f, new System.Collections.Generic.List<Vector2>
            {
                new Vector2(-4f, -3f), new Vector2(4f, -3f),
                new Vector2(4f, 3f), new Vector2(-4f, 3f)
            });

            renderer.SetFloor(floor);
            int builds = grid.BuildCount;

            for (int i = 1; i <= 3; i++)
            {
                renderer.RefreshFrame(new GridFrame { Origin = new Vector3(i, 0f, -i), YawDegrees = 0f });
            }

            Assert.AreEqual(builds, grid.BuildCount, "原点だけの変更ではメッシュを作り直さない");
            Assert.AreEqual(new Vector3(3f, 0f, -3f), grid.Frame.Origin, "Transform は追従する");

            // 床を外せば矩形へ戻す（作り直す）。
            renderer.SetFloor(null);
            Assert.AreEqual(builds + 1, grid.BuildCount, "床が無くなったら矩形へ戻す");
            Assert.AreEqual(GridLineSpec.TotalLineCount, grid.LineCount);
        }

        /// <summary>
        /// <b>yaw を変えて再描画するとブロックの Transform が動く</b>（設計 02 §2.5.5 / D35）。
        /// </summary>
        /// <remarks>
        /// <b>「セル座標を保持する」の見た目の側面。</b>データ（<c>Cell</c>）は変わらないが、
        /// 座標系が回るのでブロックは回転して動く。位置が <c>CellCenterToWorld</c> と一致し、
        /// 回転が新しい yaw になることを固定する。
        /// </remarks>
        [Test]
        public void Render_WithChangedYaw_MovesBlockTransforms()
        {
            var renderer = CreateRendererWithGrid(out _);

            var world = new WorldData { Frame = new GridFrame { Origin = new Vector3(1f, 0f, 2f), YawDegrees = 0f } };
            world.Blocks.Add(new BlockData(new Int3(2, 0, 1), new Int3(1, 1, 1), BlockColorId.Green, 100));

            renderer.Render(world);
            Assert.AreEqual(1, renderer.DrawnCount);

            Transform block = renderer.Pool.Active[0].transform;
            Assert.IsNotNull(block, "ブロックが 1 個描かれている");

            Vector3 before = block.position;
            float yawBefore = block.rotation.eulerAngles.y;

            // 同じセルのまま yaw だけ 90° 回す。
            world.Frame = new GridFrame { Origin = world.Frame.Origin, YawDegrees = 90f };
            renderer.Render(world);

            Assert.AreEqual(1, renderer.DrawnCount);
            Assert.AreEqual(90f, block.rotation.eulerAngles.y, 1e-2f, "回転が追随する");
            Assert.AreNotEqual(before, block.position, "見た目ではブロックが動く");

            Assert.AreEqual(
                world.Frame.CellCenterToWorld(world.Blocks[0].Cell, world.Blocks[0].SizeCells),
                block.position,
                "位置は新しい yaw の CellCenterToWorld と一致する");

            Assert.AreNotEqual(yawBefore, block.rotation.eulerAngles.y);
        }

        /// <summary>グリッド線付きの <see cref="WorldRenderer"/> を作る（T21-6 用）。</summary>
        private WorldRenderer CreateRendererWithGrid(out GridLineRenderer grid)
        {
            var gridGo = new GameObject("GridLines", typeof(MeshFilter), typeof(MeshRenderer));
            gridGo.transform.SetParent(_root.transform, worldPositionStays: false);
            grid = gridGo.AddComponent<GridLineRenderer>();

            var originGo = new GameObject("OriginMarker", typeof(MeshFilter), typeof(MeshRenderer));
            originGo.transform.SetParent(_root.transform, worldPositionStays: false);
            var origin = originGo.AddComponent<OriginMarkerRenderer>();

            var rendererGo = new GameObject("WorldRenderer");
            rendererGo.transform.SetParent(_root.transform, worldPositionStays: false);

            WorldRenderer renderer = rendererGo.AddComponent<WorldRenderer>();

            // Awake のシーン探索に依存させない（テストの決定性のため明示注入）。
            renderer.InjectReferencesForTest(grid, origin, null);

            return renderer;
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
