namespace Mrocks.Tests.PlayMode
{
    using System.Collections;
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.TestTools;
    using Mrocks.App.Interaction;
    using Mrocks.App.World;
    using Mrocks.Core.Contracts;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using Mrocks.Core.Session;

    /// <summary>
    /// フェイクのレイを注入して「1 回トリガー → ブロック 1 個」を固定する。設計 04 §3.3。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>シーンのレイに依存しない。</b><c>IsdkBlockRaySource</c> は実際の
    /// <c>RayInteractor</c> / <c>ISelector</c>（コントローラー / ハンド）を必要とし、
    /// Simulator の入力注入は自動化できない（設計 04 §3.4）。そこで
    /// <see cref="BlockRaySelector"/> を直接組み立て、フェイクの <see cref="IBlockRaySource"/> を渡す。
    /// </para>
    /// <para>
    /// <b><see cref="BlockRayRouter.SetSources"/> は使わない。</b>あれは
    /// <c>MonoBehaviour[]</c>（シリアライズされた参照配列）しか受け取れないため、
    /// 純 C# のフェイクを入れられない。テスト容易性のために選択ロジックは
    /// <see cref="BlockRaySelector"/> へ切り出してある（設計 04 §3.3 の「差し替え可能な設計」）。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Smoke")]
    public sealed class PlacementPlayModeTests
    {
        /// <summary>テスト用のレイ供給元。</summary>
        private sealed class StubRaySource : IBlockRaySource
        {
            public Ray CurrentRay = new Ray(new Vector3(0f, 1.5f, 0f), new Vector3(0f, -0.4f, 1f).normalized);
            public bool Available = true;
            public bool OverUi;
            public int PendingTriggers;

            public bool IsAvailable => Available;
            public Ray Ray => CurrentRay;
            public bool IsOverUI => OverUi;
            public string SourceId => "test-stub";

            public bool ConsumeTrigger()
            {
                if (PendingTriggers <= 0) return false;
                PendingTriggers--;
                return true;
            }
        }

        private GameObject _root;
        private WorldSession _session;
        private WorldRenderer _renderer;
        private StubRaySource _source;
        private BlockRaySelector _selector;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("PlacementTestRoot");
            _session = new WorldSession();
            _session.BeginNew(new WorldData
            {
                Id = "test-world",
                Frame = GridFrame.Default,
                Blocks = new System.Collections.Generic.List<BlockData>()
            });

            _renderer = _root.AddComponent<WorldRenderer>();

            _source = new StubRaySource();
            _selector = new BlockRaySelector(new IBlockRaySource[] { _source }, System.Array.Empty<IBlockRaySource>());
            _selector.SetInputEnabled(true);
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
        }

        // ------------------------------------------------------------------
        // 配置
        // ------------------------------------------------------------------

        [UnityTest]
        public IEnumerator Placement_AddsOneBlock()
        {
            yield return null;

            // 選択が確定するまで Tick する（初回 Tick で「動いた」扱いになる）。
            _selector.Tick(Time.deltaTime);
            Assert.That(_selector.ActivePrimary, Is.SameAs(_source), "フェイクのレイが選ばれていません。");

            // トリガー 1 回。
            _source.PendingTriggers = 1;
            Assert.That(_selector.TryConsumePlacementTrigger(out IBlockRaySource triggered), Is.True);
            Assert.That(triggered, Is.SameAs(_source));

            // 配置（BlockPlacementController.TryPlace と同じ経路）。
            PlacementProbe probe = PlacementProbe.Miss;
            PlacementTarget target = BlockPlacementPlanner.Resolve(
                _source.Ray, probe, _session.World.Frame);

            if (target.HasPlacement)
            {
                var block = new BlockData(
                    target.Cell,
                    new Int3(BlockSpecCells, BlockSpecCells, BlockSpecCells),
                    BlockColorId.Green,
                    100);

                Assert.That(_session.TryAddBlock(block, out string reason), Is.True, reason);
            }
            else
            {
                // 床平面と交差しない向きなら、空中配置（Air）が使われるはず。
                Assert.That(target.Kind, Is.EqualTo(PlacementTargetKind.Air),
                    "レイが床にも空中にも当たらないのは設計違反（設計 03 §1.6 手順 4c）。");

                var block = new BlockData(
                    target.Cell,
                    new Int3(BlockSpecCells, BlockSpecCells, BlockSpecCells),
                    BlockColorId.Green,
                    100);

                Assert.That(_session.TryAddBlock(block, out string reason), Is.True, reason);
            }

            Assert.That(_session.World.BlockCount, Is.EqualTo(1), "トリガー 1 回でブロックは 1 個。");

            _renderer.Render(_session.World);
            yield return null;

            Assert.That(_renderer.DrawnCount, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator Placement_ConsumesTriggerOnce()
        {
            yield return null;

            _selector.Tick(Time.deltaTime);

            _source.PendingTriggers = 1;

            Assert.That(_selector.TryConsumePlacementTrigger(out _), Is.True);
            Assert.That(_selector.TryConsumePlacementTrigger(out _), Is.False,
                "同じフレームで 2 回消費できてはいけない（設計 I1）。");
        }

        [UnityTest]
        public IEnumerator Placement_OverUi_DoesNotPlace()
        {
            yield return null;

            _selector.Tick(Time.deltaTime);

            _source.OverUi = true;
            _source.PendingTriggers = 1;

            Assert.That(_selector.TryConsumePlacementTrigger(out _), Is.False,
                "UI 上では配置しない（設計 I2）。");
            Assert.That(_session.World.BlockCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator InputDisabled_SuppressesTrigger()
        {
            yield return null;

            _selector.Tick(Time.deltaTime);
            _selector.SetInputEnabled(false);

            _source.PendingTriggers = 1;

            Assert.That(_selector.ActivePrimary, Is.Null, "入力停止中はレイを選ばない（設計 I6）。");
            Assert.That(_selector.TryConsumePlacementTrigger(out _), Is.False);
        }

        private const int BlockSpecCells = 1;
    }
}
