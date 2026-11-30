namespace Mrocks.Tests.EditMode
{
    using System.IO;
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.TestTools;
    using Mrocks.App.World;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;

    /// <summary>
    /// 実機でブロックが 1 個も描かれなかった不具合（2026-11-29・<c>findings.md</c> §22）の回帰テスト。
    /// </summary>
    /// <remarks>
    /// <para><b>確定した原因（実機ログ）:</b></para>
    /// <list type="number">
    /// <item><description>
    /// <c>Shader.Find("Universal Render Pipeline/Unlit")</c> が<b>実機ビルドで <c>null</c></b>。
    /// URP の Unlit はどこからも参照されず <c>m_AlwaysIncludedShaders</c> にも無いため
    /// ビルドから除外されている（エディタは全シェーダを検索できるので再現しない）。
    /// </description></item>
    /// <item><description>
    /// フォールバック先も同じシェーダだったので <c>null</c> のまま。
    /// </description></item>
    /// <item><description>
    /// <c>new Material(null)</c> が <c>ArgumentNullException</c> を投げ、
    /// <see cref="WorldRenderer.Render"/> の<b>ブロック描画ループに到達しなかった</b>。
    /// データには入る（配置ログは出る）のに GameObject が 1 つも作られない状態。
    /// </description></item>
    /// </list>
    /// <para>
    /// <b>このテストが固定すること:</b>
    /// (1) シェーダが見つからなくても <see cref="BlockMaterials.Create"/> は例外を投げず <c>null</c> を返す、
    /// (2) グリッド線の再生成が失敗してもブロックは描かれる、
    /// (3) 代替シェーダは <c>Resources/</c> 配下に実在し、ビルドに必ず含まれる。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("World")]
    public sealed class ShaderResolutionRegressionTests
    {
        private GameObject _root;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("ShaderResolutionTestRoot");
            BlockMaterials.ShaderResolverForTest = null;
            BlockMaterials.ResetMissingShaderReports();
        }

        [TearDown]
        public void TearDown()
        {
            BlockMaterials.ShaderResolverForTest = null;
            BlockMaterials.ResetMissingShaderReports();

            if (_root != null) Object.DestroyImmediate(_root);
        }

        // ------------------------------------------------------------------
        // (E-1) Create は null を返してよい（例外を投げない）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>シェーダが 1 つも見つからなくても例外を投げず <c>null</c> を返す。</b>
        /// これが無いと <c>new Material(null)</c> で <see cref="System.ArgumentNullException"/> になり、
        /// <see cref="WorldRenderer.Render"/> 全体が止まる（実機で起きたこと）。
        /// </summary>
        [Test]
        public void Create_NoShaderAvailable_ReturnsNullInsteadOfThrowing()
        {
            // 実機のビルド除外を模擬する（すべての名前で見つからない）。
            BlockMaterials.ShaderResolverForTest = _ => null;

            LogAssert.Expect(
                LogType.Error,
                new System.Text.RegularExpressions.Regex(@"\[MROCKS\] シェーダ '.*' も代替 '.*' も見つかりません"));

            Material material = null;

            Assert.DoesNotThrow(
                () => material = BlockMaterials.Create(
                    "存在しないシェーダ",
                    "_BaseColor",
                    Color.red,
                    "Missing"),
                "new Material(null) を呼ぶと ArgumentNullException になる");

            Assert.IsNull(material, "シェーダが無ければマテリアルも作れない（描画側がスキップする）");
        }

        /// <summary>指定名が無くても代替（<c>Resources/</c> の自前シェーダ）で作れる。</summary>
        [Test]
        public void Create_UnknownShader_FallsBackToResourcesShader()
        {
            LogAssert.Expect(
                LogType.Error,
                new System.Text.RegularExpressions.Regex(@"\[MROCKS\] シェーダ '存在しないシェーダ' が見つかりません"));

            Material material = BlockMaterials.Create(
                "存在しないシェーダ", "_BaseColor", Color.red, "Fallback");

            try
            {
                Assert.IsNotNull(material, "代替シェーダで作れること");
                Assert.IsNotNull(material.shader);
                Assert.AreEqual(BlockMaterials.FallbackShaderName, material.shader.name);
                Assert.AreEqual(Color.red, material.GetColor("_BaseColor"), "色はマテリアルが持つ");
            }
            finally
            {
                Object.DestroyImmediate(material);
            }
        }

        /// <summary>
        /// <b>同じ失敗を 2 回報告しない</b>（ブロック 1 個ごとに通る経路なのでログが埋まる）。
        /// </summary>
        [Test]
        public void Create_MissingShader_ReportsOnce()
        {
            BlockMaterials.ShaderResolverForTest = _ => null;

            LogAssert.Expect(
                LogType.Error,
                new System.Text.RegularExpressions.Regex(@"も代替 '.*' も見つかりません"));

            BlockMaterials.Create("A", "_BaseColor", Color.red, "1");
            BlockMaterials.Create("A", "_BaseColor", Color.blue, "2");
            BlockMaterials.Create("A", "_BaseColor", Color.green, "3");

            Assert.AreEqual(1, BlockMaterials.MissingShaderReportCount, "同じ名前は 1 回だけ報告する");
        }

        /// <summary><c>CreatePreviewGlow</c> も同じ契約（例外を投げず <c>null</c>）。</summary>
        [Test]
        public void CreatePreviewGlow_NoShaderAvailable_ReturnsNullInsteadOfThrowing()
        {
            BlockMaterials.ShaderResolverForTest = _ => null;

            // PreviewGlow が無い → 代替（MROCKS/Unlit）も無い → 2 段で報告される。
            LogAssert.Expect(
                LogType.Error,
                new System.Text.RegularExpressions.Regex(@"\[MROCKS\] シェーダ 'MROCKS/PreviewGlow' が見つかりません"));
            LogAssert.Expect(
                LogType.Error,
                new System.Text.RegularExpressions.Regex(@"も代替 '.*' も見つかりません"));

            Material material = null;

            Assert.DoesNotThrow(
                () => material = BlockMaterials.CreatePreviewGlow(Color.yellow));
            Assert.IsNull(material);
        }

        /// <summary>
        /// <c>CreateFor</c>（見た目の入口）もシェーダが無ければ <c>null</c>。
        /// </summary>
        [Test]
        public void CreateFor_NoShaderAvailable_ReturnsNull()
        {
            BlockMaterials.ShaderResolverForTest = _ => null;

            LogAssert.Expect(
                LogType.Error,
                new System.Text.RegularExpressions.Regex(@"も代替 '.*' も見つかりません"));

            Material lit = null;
            Assert.DoesNotThrow(() => lit = BlockMaterials.CreateFor(
                BlockAppearanceResolver.Resolve(BlockColorId.Red, 100)));
            Assert.IsNull(lit);

            // キャッシュは null を<b>覚えない</b>（後で解決できれば再試行する）。
            // 同じシェーダ名なのでログは増えない（1 回だけ報告する契約）。
            var cache = new BlockMaterialCache();
            try
            {
                Assert.IsNull(cache.Get(BlockAppearanceResolver.Resolve(BlockColorId.Blue, 100)));
                Assert.AreEqual(0, cache.Count, "失敗したキーはキャッシュしない");
            }
            finally
            {
                cache.Dispose();
            }
        }

        /// <summary>
        /// マテリアルを作れないとき、<see cref="BlockViewPool.ApplyAppearance"/> は
        /// <b>例外を投げず、レンダラを無効にして先へ進む</b>。
        /// </summary>
        [Test]
        public void BlockViewPool_NoMaterial_DisablesRendererInsteadOfThrowing()
        {
            BlockMaterials.ShaderResolverForTest = _ => null;

            LogAssert.Expect(
                LogType.Error,
                new System.Text.RegularExpressions.Regex(@"も代替 '.*' も見つかりません"));

            var pool = new BlockViewPool(_root.transform);
            BlockView view = pool.Rent();

            Assert.DoesNotThrow(() => pool.ApplyAppearance(view, BlockColorId.Red, 100));
            Assert.IsFalse(view.Renderer.enabled, "描けないので描画を切り、例外にはしない");

            // シェーダが解決できるようになれば描画が戻る（使い捨てにしない）。
            // キャッシュは null を覚えていないので、次回は作り直す。
            BlockMaterials.ShaderResolverForTest = null;

            var shader = Shader.Find(BlockMaterials.LitShaderName);
            Assert.IsNotNull(shader, "Resources/ のシェーダは必ず見つかる");

            pool.ApplyAppearance(view, BlockColorId.Red, 100);

            Assert.IsTrue(view.Renderer.enabled, "マテリアルが作れれば描画が戻る");
            Assert.IsNotNull(view.Renderer.sharedMaterial);
        }

        // ------------------------------------------------------------------
        // (E-2) グリッドの失敗がブロック描画を巻き添えにしない
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>グリッド線の再生成が例外を投げても、ブロックは描かれる。</b>
        /// これが今回の不具合そのもの（<c>Rebuild</c> の例外で <c>Render</c> が中断していた）。
        /// </summary>
        [Test]
        public void Render_GridRebuildThrows_StillDrawsBlocks()
        {
            WorldRenderer renderer = CreateRenderer(out GridLineRenderer grid);
            grid.RebuildFailureForTest = new System.InvalidOperationException("グリッド線の失敗（模擬）");

            LogAssert.Expect(
                LogType.Error,
                new System.Text.RegularExpressions.Regex(@"グリッド線の再生成に失敗しました"));

            var world = new WorldData { Frame = GridFrame.Default };
            world.Blocks.Add(new BlockData(new Int3(0, 0, 2), new Int3(2, 1, 2), BlockColorId.Red, 100));
            world.Blocks.Add(new BlockData(new Int3(3, 0, 2), new Int3(1, 1, 1), BlockColorId.Blue, 100));

            Assert.DoesNotThrow(() => renderer.Render(world), "グリッドの失敗を外へ出さない");

            Assert.AreEqual(2, renderer.DrawnCount, "★ブロックは 2 個とも描かれる");

            for (int i = 0; i < renderer.Pool.ActiveCount; i++)
            {
                BlockView view = renderer.Pool.Active[i];
                Assert.IsNotNull(view, $"block[{i}] のビューが無い");
                Assert.IsTrue(view.gameObject.activeInHierarchy, $"block[{i}] が active");
                Assert.IsNotNull(view.Renderer, $"block[{i}] の Renderer が無い");
                Assert.IsNotNull(view.Renderer.sharedMaterial, $"block[{i}] にマテリアルが付く");
            }
        }

        /// <summary>
        /// <b>シェーダが 1 つも見つからない状況でも <see cref="WorldRenderer.Render"/> は完走し、
        /// GameObject は作られる。</b>実機の「ビルドから除外されたシェーダ」を丸ごと模擬する。
        /// </summary>
        /// <remarks>
        /// <b>実機で起きたのは「例外で <c>Render</c> が中断 → GameObject が 0 個」。</b>
        /// ここではマテリアルが作れなくても「ブロックの GameObject は存在する」ことを固定する
        /// （データ・Transform は正しく、見た目だけが無い状態）。
        /// </remarks>
        [Test]
        public void Render_AllShadersMissing_StillCreatesBlockGameObjects()
        {
            BlockMaterials.ShaderResolverForTest = _ => null;

            // ブロック（Lit）とグリッド線（Unlit）で別々のシェーダ名なので 2 回報告される。
            LogAssert.Expect(
                LogType.Error,
                new System.Text.RegularExpressions.Regex(@"\[MROCKS\] シェーダ 'MROCKS/BlockOccluded'.*も代替"));
            LogAssert.Expect(
                LogType.Error,
                new System.Text.RegularExpressions.Regex(@"\[MROCKS\] シェーダ 'MROCKS/Unlit'.*も代替"));

            WorldRenderer renderer = CreateRenderer(out _);

            var world = new WorldData { Frame = GridFrame.Default };
            world.Blocks.Add(new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.Green, 100));

            Assert.DoesNotThrow(() => renderer.Render(world), "例外を外へ出さない");

            Assert.AreEqual(1, renderer.DrawnCount, "データとしては描画対象");
            Assert.AreEqual(1, renderer.Pool.ActiveCount, "GameObject は作られる（実機では 0 個だった）");

            BlockView view = renderer.Pool.Active[0];
            Assert.IsNotNull(view, "ブロックのビューが作られていない");
            Assert.IsTrue(view.gameObject.activeInHierarchy);
            Assert.IsFalse(view.Renderer.enabled, "描けないのでレンダラは無効");
        }

        /// <summary>原点マーカーの失敗も隔離される。</summary>
        [Test]
        public void Render_OriginMarkerThrows_StillDrawsBlocks()
        {
            WorldRenderer renderer = CreateRenderer(out _);

            // 参照は明示注入してあるので、先に作った原点マーカーを壊してから描く。
            var marker = _root.GetComponentInChildren<OriginMarkerRenderer>();
            Assert.IsNotNull(marker, "テスト用の原点マーカーが無い");
            marker.RebuildFailureForTest = new System.InvalidOperationException("原点マーカーの失敗（模擬）");

            LogAssert.Expect(
                LogType.Error,
                new System.Text.RegularExpressions.Regex(@"原点マーカーの再生成に失敗しました"));

            var world = new WorldData { Frame = GridFrame.Default };
            world.Blocks.Add(new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.Green, 100));

            Assert.DoesNotThrow(() => renderer.Render(world));
            Assert.AreEqual(1, renderer.DrawnCount, "原点マーカーが描けなくてもブロックは描く");
        }

        // ------------------------------------------------------------------
        // (E-3) 代替シェーダは Resources/ 配下に実在する
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>代替シェーダは <c>Resources/</c> 配下に実在する。</b>
        /// <c>Resources/</c> 配下は Player ビルドに必ず含まれるので、実機でも <c>null</c> にならない。
        /// </summary>
        [Test]
        public void FallbackShader_IsUnderResourcesFolder()
        {
#if UNITY_EDITOR
            string[] guids = UnityEditor.AssetDatabase.FindAssets(
                "t:Shader", new[] { "Assets/Mrocks/Resources" });

            Assert.That(guids, Is.Not.Empty, "Resources/ 配下にシェーダが無い");

            bool found = false;
            foreach (string guid in guids)
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                var shader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(path);
                if (shader == null) continue;
                if (shader.name != BlockMaterials.FallbackShaderName) continue;

                found = true;
                StringAssert.StartsWith("Assets/Mrocks/Resources/", path,
                    "Resources/ 配下でなければビルドに含まれない");
            }

            Assert.IsTrue(found,
                $"'{BlockMaterials.FallbackShaderName}' が Assets/Mrocks/Resources/ に無い" +
                "（ビルドから除外されて実機で null になる）");
#else
            Assert.Ignore("AssetDatabase は Editor のみ");
#endif
        }

        /// <summary><see cref="BlockMaterials.GridShaderName"/> も Resources/ 配下（URP Unlit を指さない）。</summary>
        [Test]
        public void GridShader_IsOwnResourcesShader_NotUrpUnlit()
        {
            Assert.AreEqual(BlockMaterials.FallbackShaderName, BlockMaterials.GridShaderName,
                "グリッド線も代替と同じ『必ずビルドに含まれる』シェーダを使う");

            StringAssert.DoesNotContain("Universal Render Pipeline", BlockMaterials.GridShaderName,
                "URP Unlit は実機ビルドから除外される（実機 2026-11-29）");
            StringAssert.DoesNotContain("Universal Render Pipeline", BlockMaterials.FallbackShaderName,
                "代替までビルド外だと両方 null になる");

            Assert.IsNotNull(Shader.Find(BlockMaterials.GridShaderName),
                $"{BlockMaterials.GridShaderName} が見つからない");
        }

        /// <summary>
        /// <b>Runtime 配下に <c>Universal Render Pipeline/Unlit</c> への参照が残っていない。</b>
        /// 再発防止（ソース走査）。<c>BlockRenderDiagnostics</c> は対照値用に URP/Lit を使うので除く。
        /// </summary>
        [Test]
        public void Runtime_DoesNotReferenceUrpUnlit()
        {
            string runtimeRoot = Path.Combine(Application.dataPath, "Mrocks", "Runtime");
            Assert.IsTrue(Directory.Exists(runtimeRoot), runtimeRoot);

            var offenders = new System.Collections.Generic.List<string>();

            foreach (string file in Directory.GetFiles(runtimeRoot, "*.cs", SearchOption.AllDirectories))
            {
                string text = File.ReadAllText(file);
                if (text.Contains("Universal Render Pipeline/Unlit"))
                {
                    offenders.Add(file.Substring(Application.dataPath.Length + 1));
                }
            }

            CollectionAssert.IsEmpty(offenders,
                "実機ビルドから除外される URP Unlit を参照している: " + string.Join(", ", offenders));
        }

        /// <summary>
        /// 自前シェーダが<b>両眼対応</b>のマクロを持つ（<c>UNITY_VERTEX_OUTPUT_STEREO</c> /
        /// <c>UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX</c>）。片眼しか描かれない事故を防ぐ。
        /// </summary>
        [Test]
        public void UnlitShader_HasStereoMacros()
        {
            string path = Path.Combine(Application.dataPath, "Mrocks", "Resources", "MrocksUnlit.shader");
            Assert.IsTrue(File.Exists(path), $"{path} が無い");

            string source = File.ReadAllText(path);

            StringAssert.Contains("UNITY_VERTEX_OUTPUT_STEREO", source, "両眼出力の宣言が無い");
            StringAssert.Contains("UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX", source, "両眼のピクセル側が無い");
            StringAssert.Contains("UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO", source, "頂点側の初期化が無い");
            StringAssert.Contains("_BaseColor", source, "BlockMaterials が設定する色プロパティが無い");
            StringAssert.Contains("Cull Off", source, "グリッド線は両面から見える必要がある");
        }

        /// <summary>
        /// 自前シェーダが <c>m_AlwaysIncludedShaders</c> に入っている（保険）。
        /// </summary>
        [Test]
        public void ResourcesShaders_AreAlwaysIncluded()
        {
#if UNITY_EDITOR
            var gs = UnityEditor.AssetDatabase.LoadAssetAtPath<Object>(
                "ProjectSettings/GraphicsSettings.asset");
            Assert.IsNotNull(gs, "GraphicsSettings.asset が読めない");

            var so = new UnityEditor.SerializedObject(gs);
            UnityEditor.SerializedProperty arr = so.FindProperty("m_AlwaysIncludedShaders");
            Assert.IsNotNull(arr);

            var included = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; i < arr.arraySize; i++)
            {
                var shader = arr.GetArrayElementAtIndex(i).objectReferenceValue as Shader;
                if (shader != null) included.Add(shader.name);
            }

            string[] required =
            {
                "MROCKS/BlockOccluded",
                "MROCKS/BlockOutline",
                "MROCKS/PreviewGlow",
                "MROCKS/Unlit"
            };

            foreach (string name in required)
            {
                Assert.IsTrue(included.Contains(name),
                    $"{name} が m_AlwaysIncludedShaders に無い（ビルドで剥がれる恐れ）");
            }
#else
            Assert.Ignore("AssetDatabase は Editor のみ");
#endif
        }

        // ------------------------------------------------------------------
        // 補助
        // ------------------------------------------------------------------

        private WorldRenderer CreateRenderer(out GridLineRenderer grid)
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
    }
}
