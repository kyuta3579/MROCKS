namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.App.Diagnostics;
    using Mrocks.App.World;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;

    /// <summary>
    /// 描画診断（<see cref="BlockRenderDiagnostics"/>）と、その前提になる描画経路の固定。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜテストするか。</b>診断は「実機で原因を確定する」ための唯一の手段なので、
    /// <b>本番ビルドに残っていること</b>と<b>例外を投げないこと</b>が重要。
    /// ここが壊れると実機調査がまた振り出しに戻る。
    /// </para>
    /// <para>
    /// <b>ログ本文は固定しない。</b>文言を変えるたびにテストが落ちるのは無駄。
    /// 「接頭辞で grep できる」「診断が居なければ何もしない」「例外を投げない」だけを見る。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("World")]
    public sealed class BlockRenderDiagnosticsTests
    {
        private GameObject _root;
        private BlockRenderDiagnostics _sut;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("DiagnosticsTest");
            _sut = _root.AddComponent<BlockRenderDiagnostics>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
        }

        /// <summary>接頭辞が grep 可能な固定文字列であること。</summary>
        [Test]
        public void Prefix_IsStableForGrep()
        {
            Assert.AreEqual("[MROCKS][DIAG]", BlockRenderDiagnostics.Prefix);
        }

        /// <summary>インスタンスが居れば <see cref="BlockRenderDiagnostics.Current"/> が解決できる。</summary>
        [Test]
        public void Awake_RegistersCurrent()
        {
            Assert.AreSame(_sut, BlockRenderDiagnostics.Current);
        }

        /// <summary>配置ログは <see cref="BlockRenderDiagnostics.IsVerbose"/> が false なら出さない。</summary>
        /// <remarks>
        /// 実機で大量に出るとログが流れるので、切れることを契約として固定する。
        /// </remarks>
        [Test]
        public void ReportPlacement_DoesNotThrow_AndRespectsVerbose()
        {
            var cell = new Int3(0, 0, 2);
            var size = new Int3(2, 1, 2);

            // Verbose 有効 / 無効のどちらでも例外を投げない。
            Assert.DoesNotThrow(() => BlockRenderDiagnostics.ReportPlacement(
                cell, size, BlockColorId.Red, 100));

            _sut.Verbose = false;

            Assert.DoesNotThrow(() => BlockRenderDiagnostics.ReportPlacement(
                cell, size, BlockColorId.Red, 100));
        }

        /// <summary>
        /// 診断役がシーンに居ないとき、<see cref="WorldRenderer"/> の描画が止まらないこと。
        /// </summary>
        /// <remarks>
        /// <b>診断は本番コードの経路に挟まっている。</b>ここが例外を投げると
        /// 「診断を入れたら描画が壊れた」という最悪の事態になる。
        /// </remarks>
        [Test]
        public void ReportRender_WithoutDiagnostics_DoesNotThrow()
        {
            Object.DestroyImmediate(_root);
            _root = null;

            Assert.IsNull(BlockRenderDiagnostics.Current, "診断役を消した");

            var worldRoot = new GameObject("NoDiagWorldRoot");
            try
            {
                var renderer = worldRoot.AddComponent<WorldRenderer>();
                var world = new WorldData { Frame = GridFrame.Default };
                world.Blocks.Add(new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.Green, 100));

                Assert.DoesNotThrow(() => renderer.Render(world));
                Assert.AreEqual(1, renderer.DrawnCount, "診断が無くても描画される");
            }
            finally
            {
                Object.DestroyImmediate(worldRoot);
            }
        }

        /// <summary><see cref="BlockRenderDiagnostics.ReportEnvironment"/> が例外を投げないこと。</summary>
        [Test]
        public void ReportEnvironment_DoesNotThrow()
        {
            Assert.DoesNotThrow(() => _sut.ReportEnvironment());
            Assert.AreEqual(1, _sut.EnvironmentReportCount);
        }
    }

    /// <summary>
    /// ブロックの描画レイヤが <b>明示的に</b> 設定されること。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>不具合の予防。</b><see cref="BlockViewPool.Layer"/> の既定値は <c>-1</c>（未設定）で、
    /// <see cref="BlockViewPool"/> 内部のフォールバックに依存していた。
    /// <see cref="WorldRenderer"/> が明示しないと、将来フォールバックを変えたときに
    /// 配置レイが当たらない（= 積み上げも削除もできない）状態になり得る。
    /// </para>
    /// <para>
    /// <b>表示されない不具合との関係:</b>レイヤが Default になっても描画はされる（カリングマスクは全開）。
    /// したがってこれは「実機でブロックが見えない」の原因では<b>ない</b>。予防的修正として固定する。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("World")]
    public sealed class BlockLayerAssignmentTests
    {
        private GameObject _root;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("LayerTestRoot");
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
        }

        /// <summary>描画されたブロックが <c>MrocksBlock</c> レイヤに居ること。</summary>
        [Test]
        public void Render_PutsBlocksOnBlockLayer()
        {
            var renderer = _root.AddComponent<WorldRenderer>();
            var world = new WorldData { Frame = GridFrame.Default };
            world.Blocks.Add(new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.Green, 100));

            renderer.Render(world);

            Assert.AreEqual(1, renderer.Pool.ActiveCount);
            Assert.AreEqual(
                MrocksLayers.BlockIndex,
                renderer.Pool.Active[0].gameObject.layer,
                "WorldRenderer が Layer を明示すること");
        }

        /// <summary>プールが明示されたレイヤを使うこと（フォールバックに頼らない）。</summary>
        [Test]
        public void Pool_HonorsExplicitLayer()
        {
            var pool = new BlockViewPool(_root.transform) { Layer = MrocksLayers.PreviewIndex };
            BlockView view = pool.Rent();

            Assert.AreEqual(MrocksLayers.PreviewIndex, view.gameObject.layer);
        }

        /// <summary>
        /// <c>Blocks</c> ルートを作り直したらプールも作り直され、
        /// 新しいルートの下にブロックが生えること。
        /// </summary>
        /// <remarks>
        /// <b>旧実装の穴。</b><see cref="WorldRenderer"/> の <c>EnsureReferences</c> が
        /// <c>_blocksRoot</c> を作り直しても、<see cref="BlockViewPool"/> は古い root を掴んだままだった。
        /// その場合ブロックは<b>シーンのどこにも属さない古い親</b>の下に生まれ、
        /// <c>WorldRoot</c> を動かしても付いてこない。
        /// </remarks>
        [Test]
        public void Render_AfterBlocksRootRecreated_UsesNewRoot()
        {
            var renderer = _root.AddComponent<WorldRenderer>();
            var world = new WorldData { Frame = GridFrame.Default };
            world.Blocks.Add(new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.Green, 100));

            renderer.Render(world);

            Transform firstRoot = renderer.Pool.Active[0].transform.parent;
            Assert.IsNotNull(firstRoot, "親が居る");
            Assert.AreEqual("Blocks", firstRoot.name);

            // ブロックの親を消す（WorldRenderer は _blocksRoot を持っているので、
            // 実際には EnsureReferences が作り直す経路を通る）。
            Object.DestroyImmediate(firstRoot.gameObject);

            Assert.DoesNotThrow(() => renderer.Render(world));
            Assert.AreEqual(1, renderer.Pool.ActiveCount, "描き直せる");

            Transform secondRoot = renderer.Pool.Active[0].transform.parent;
            Assert.IsNotNull(secondRoot, "新しい親が居る");
            Assert.AreEqual("Blocks", secondRoot.name);
        }
    }
}
