namespace Mrocks.Tests.EditMode
{
    using System;
    using System.Collections.Generic;
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.App.Bootstrap;
    using Mrocks.App.World;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using Mrocks.Core.Session;
    using Mrocks.Platform;

    /// <summary>
    /// 原点再設定の承認経路が<b>床を取り直す</b>ことの固定（レビュー指摘 N-2）。
    /// 設計 03 §1.6.4 の「<c>RefreshNow</c> を呼ぶ契機 ② 原点再設定の承認直後」。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ <see cref="OriginResetApplier"/> を主役にするか:</b> <see cref="AppRoot"/> は
    /// <see cref="MonoBehaviour"/> で、EditMode では <c>Awake</c> / <c>Start</c> が走らず
    /// 状態機械の購読（<c>OriginResetApproved</c>）も張られない。修正の本体は
    /// 「<b>ブロックを動かした後に床を取り直す</b>」という<b>順序</b>なので、順序を
    /// 純ロジック（<see cref="OriginResetApplier"/>）へ出して固定する
    /// （<c>ConfirmDecisionApplier</c> / <c>AutosaveCleanup</c> と同じ流儀）。
    /// </para>
    /// <para>
    /// <b><see cref="AppRoot.InvokeOriginResetApprovedForTest"/> も通す理由:</b> 順序を外へ出したときに
    /// <b>本番がその順序を使い忘れる</b>のが典型的な抜け方（レビュー B-1 と同じ「本番経路に穴」）。
    /// <c>AppRoot</c> の承認ハンドラを実際に呼び、床サービスへ取り直しが届くことまで見る。
    /// </para>
    /// <para>
    /// <b>PlayMode に置かない理由:</b> PlayMode の全件は完走しない既知の環境問題がある
    /// （<c>progress.md</c>）。ここは EditMode で完結させ、PlayMode の通し
    /// （<c>OriginResetFlowTests</c>）は補助的な位置づけに留める。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("World")]
    public sealed class OriginResetFloorRefreshTests
    {
        private static readonly GridFrame Frame = GridFrame.Default;

        private GameObject _root;
        private GameObject _floorRoot;
        private FloorSurfaceService _floorService;
        private FakeFloorSurfaceProvider _provider;
        private AppRoot _appRoot;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("OriginResetFloorRefreshTest");

            _floorRoot = new GameObject("FloorSurfaceServiceTest");
            _floorService = _floorRoot.AddComponent<FloorSurfaceService>();
            _provider = new FakeFloorSurfaceProvider();
            _floorService.SetProvider(_provider, null);

            _appRoot = _root.AddComponent<AppRoot>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) UnityEngine.Object.DestroyImmediate(_root);
            if (_floorRoot != null) UnityEngine.Object.DestroyImmediate(_floorRoot);
        }

        // ------------------------------------------------------------------
        // 順序（純ロジック）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>床の取り直しはブロックの再配置より後</b>に 1 回だけ要求される。
        /// </summary>
        /// <remarks>
        /// 先に床を配信すると「まだ動いていないブロック」と「新しい原点で評価した床」が食い違う。
        /// 再配置の副作用と床の取り直しが<b>この順で 1 回ずつ</b>呼ばれることを記録で見る。
        /// </remarks>
        [Test]
        public void Apply_RefreshesFloor_AfterRebase_ExactlyOnce()
        {
            WorldData world = WorldWithOneBlock();
            var calls = new List<string>();

            Int3 delta = OriginResetApplier.Apply(
                world,
                new Vector3(1f, 0f, 0f),
                afterRebase: d =>
                {
                    // 再配置が終わった時点で原点は既に更新済み（＝ブロックも動いた後）。
                    Assert.That(world.Frame.Origin.x, Is.EqualTo(1f).Within(1e-4f), "原点は更新済み");
                    Assert.That(d, Is.EqualTo(new Int3(-2, 0, 0)), "差分は afterRebase に渡る");
                    calls.Add("rebase");
                },
                refreshFloor: () => calls.Add("floor"));

            Assert.That(calls, Is.EqualTo(new[] { "rebase", "floor" }),
                "再配置 → 床の取り直しの順に 1 回ずつ");
            Assert.That(delta, Is.EqualTo(new Int3(-2, 0, 0)),
                "原点を +1m 動かしたので、ブロックは -2 セル動く");
        }

        /// <summary><c>world == null</c> なら何も呼ばない（例外も投げない。I34 と同じ方針）。</summary>
        [Test]
        public void Apply_NullWorld_DoesNothing()
        {
            bool rebased = false;
            bool floored = false;

            Int3 delta = Int3.Zero;
            Assert.DoesNotThrow(() => delta = OriginResetApplier.Apply(
                null,
                Vector3.one,
                afterRebase: _ => rebased = true,
                refreshFloor: () => floored = true));

            Assert.That(delta, Is.EqualTo(Int3.Zero));
            Assert.IsFalse(rebased, "再配置の後処理を呼ばない");
            Assert.IsFalse(floored, "床の取り直しも呼ばない");
        }

        // ------------------------------------------------------------------
        // 本番経路（AppRoot.OnOriginResetApproved）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>承認ハンドラが床サービスへ取り直しを要求する</b>（設計 03 §1.6.4 の契機 ②）。
        /// </summary>
        /// <remarks>
        /// <c>RefreshFloor</c> は <see cref="FloorSurfaceService.RefreshNow"/> を呼ぶだけなので、
        /// provider の <see cref="FakeFloorSurfaceProvider.RefreshCount"/> が観測点になる。
        /// </remarks>
        [Test]
        public void OnOriginResetApproved_RequestsFloorRefresh()
        {
            PreparedSession(new Vector3(1f, 0f, 0f));
            _appRoot.SetFloorServiceForTest(_floorService);

            Assert.That(_provider.RefreshCount, Is.Zero, "前提: まだ取り直していない");

            _appRoot.InvokeOriginResetApprovedForTest();

            Assert.That(_provider.RefreshCount, Is.EqualTo(1), "床を取り直す（契機 ②）");
        }

        /// <summary>
        /// <b>床の取り直しはブロックの再配置より後</b>（本番経路でも同じ順序）。
        /// </summary>
        /// <remarks>
        /// 取り直しの時点（provider の <c>Refresh</c> の中）でブロックのセルが
        /// <b>再量子化済みの最終値</b>になっていることを観測する。先に床を配信すると、
        /// ここで「動く前のセル」が見える。
        /// </remarks>
        [Test]
        public void OnOriginResetApproved_RefreshesFloor_AfterBlocksMoved()
        {
            WorldSession session = PreparedSession(new Vector3(1f, 0f, 0f));

            Int3 before = session.World.Blocks[0].Cell;

            Int3? cellAtRefresh = null;
            var recorder = new RecordingProvider(() =>
                cellAtRefresh = session.World.Blocks[0].Cell);

            _floorService.SetProvider(recorder, null);
            _appRoot.SetFloorServiceForTest(_floorService);

            _appRoot.InvokeOriginResetApprovedForTest();

            Int3 after = session.World.Blocks[0].Cell;

            Assert.That(cellAtRefresh, Is.Not.Null, "床を取り直した（契機 ②）");
            Assert.That(after, Is.Not.EqualTo(before), "前提: 原点を 1m 動かしたのでブロックは動く");
            Assert.That(cellAtRefresh.Value, Is.EqualTo(after),
                "取り直しの時点でブロックは再配置済み（床が先に走っていない）");
        }

        /// <summary>
        /// <b>床サービスが未配線でも承認は落ちない</b>（provider が無い環境と同じ経路）。
        /// </summary>
        [Test]
        public void OnOriginResetApproved_WithoutFloorService_DoesNotThrow()
        {
            PreparedSession(new Vector3(1f, 0f, 0f));

            Assert.DoesNotThrow(
                () => _appRoot.InvokeOriginResetApprovedForTest(),
                "床が無くてもアプリはフル機能で動く（ユーザー決定 2026-11-30）");
        }

        // ------------------------------------------------------------------
        // 補助
        // ------------------------------------------------------------------

        /// <summary>ブロック 1 個・原点 (0,0,0) のワールド。</summary>
        private static WorldData WorldWithOneBlock()
        {
            var world = new WorldData { Id = "test", DisplayName = "Test", Frame = Frame };
            world.Blocks.Add(
                new BlockData(new Int3(2, 0, 0), new Int3(1, 1, 1), BlockColorId.Green, 100));
            return world;
        }

        /// <summary>ブロック 1 個のセッションを差し込み、原点を <paramref name="origin"/> にした状態を作る。</summary>
        private WorldSession PreparedSession(Vector3 origin)
        {
            var world = new WorldData
            {
                Id = "test",
                DisplayName = "Test",
                Frame = new GridFrame { Origin = origin, YawDegrees = 0f }
            };

            world.Blocks.Add(
                new BlockData(new Int3(2, 0, 0), new Int3(1, 1, 1), BlockColorId.Green, 100));

            var session = new WorldSession();
            session.BeginNew(world);

            _appRoot.InjectForTest(session, null);

            return session;
        }

        /// <summary>
        /// <b><see cref="Refresh"/> が呼ばれた瞬間</b>にコールバックを差し込める provider。
        /// </summary>
        /// <remarks>
        /// <see cref="FakeFloorSurfaceProvider"/> は呼び出し<b>回数</b>しか公開しないので、
        /// 「その時点でブロックが動いていたか」（＝順序）を観測できない。順序が今回の修正の本体なので、
        /// ここだけ薄いラッパを用意する。
        /// </remarks>
        private sealed class RecordingProvider : IFloorSurfaceProvider
        {
            private readonly Action _onRefresh;

            public RecordingProvider(Action onRefresh) => _onRefresh = onRefresh;

            public bool IsSupported => true;

            public FloorSurfaceSnapshot Current { get; private set; }
                = FloorSurfaceSnapshot.Fallback(Vector3.zero, "記録用の初期状態");

            public event Action<FloorSurfaceSnapshot> Changed;

            public void Refresh()
            {
                _onRefresh?.Invoke();

                // 状態は変えない（指紋が同じなので Changed は発火しない）。
                FloorSurfaceSnapshot next = FloorSurfaceSnapshot.Fallback(Vector3.zero, "記録用");
                FloorSurfaceSnapshot previous = Current;
                Current = next;

                if (next.Fingerprint == previous.Fingerprint) return;

                Changed?.Invoke(next);
            }
        }
    }
}
