namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using Mrocks.Platform.Quest.Occlusion;

    /// <summary>
    /// <c>USE_SCENE</c> 権限の状態機械（<see cref="ScenePermissionGate"/>）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜテストするか（実機で確定した原因・<c>findings.md</c> §26）:</b>
    /// Quest 3 実機で <c>com.oculus.permission.USE_SCENE</c> が <c>granted=false</c> のままだった。
    /// Meta XR SDK はこの権限が無いと <c>SetDepthEnabled</c> を呼ばないため、深度が届かず遮蔽が動かない。
    /// 修正の要は「実行時に要求する」ことと、<b>「毎フレーム要求しない」</b>こと。
    /// 後者が壊れるとヘッドセット内にダイアログが延々と出続ける（実機でしか気づけない最悪の退行）。
    /// </para>
    /// <para>
    /// 状態機械を <see cref="UnityEngine.MonoBehaviour"/> から切り離したので、
    /// コルーチンを回さずに EditMode で固定できる。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Platform")]
    public sealed class ScenePermissionGateTests
    {
        private ScenePermissionGate _sut;

        [SetUp]
        public void SetUp()
        {
            _sut = new ScenePermissionGate();
        }

        // ------------------------------------------------------------------
        // 初期状態
        // ------------------------------------------------------------------

        /// <summary>初期状態は「未確認」。<b>いきなり拒否から始めない</b>（要求する機会を失わない）。</summary>
        [Test]
        public void InitialState_IsUnknown_AndRequestsOnce()
        {
            Assert.AreEqual(ScenePermissionState.Unknown, _sut.State);
            Assert.IsTrue(_sut.ShouldRequest, "未確認なら要求してよい");
            Assert.IsFalse(_sut.IsGranted);
            Assert.IsFalse(_sut.IsDenied);
            Assert.IsFalse(_sut.IsWaiting);
        }

        // ------------------------------------------------------------------
        // 未確認 → 要求中
        // ------------------------------------------------------------------

        /// <summary>要求を開始すると「要求中」になり、<b>2 回目は要求できない</b>。</summary>
        [Test]
        public void BeginRequest_MovesToRequesting_AndRefusesSecondRequest()
        {
            Assert.IsTrue(_sut.BeginRequest(now: 100f));
            Assert.AreEqual(ScenePermissionState.Requesting, _sut.State);
            Assert.IsTrue(_sut.IsWaiting);
            Assert.IsFalse(_sut.ShouldRequest, "要求中に重ねて要求してはいけない");

            Assert.IsFalse(_sut.BeginRequest(now: 100.5f), "二重要求は拒否する");
            Assert.AreEqual(100f, _sut.RequestStartedAt, "開始時刻を上書きしない");
        }

        /// <summary>タイムアウト時刻は「開始 + 30 秒」。</summary>
        [Test]
        public void RequestDeadline_IsStartPlusTimeout()
        {
            _sut.BeginRequest(now: 10f);

            Assert.AreEqual(10f + ScenePermissionGate.RequestTimeoutSeconds, _sut.RequestDeadline, 1e-4f);
            Assert.AreEqual(30f, ScenePermissionGate.RequestTimeoutSeconds, "実機で操作する時間を確保する");
        }

        // ------------------------------------------------------------------
        // 要求中 → 許可
        // ------------------------------------------------------------------

        /// <summary>許可されたら <c>Granted</c>。<b>以後は要求しない。</b></summary>
        [Test]
        public void Poll_Granted_MovesToGranted_AndStopsRequesting()
        {
            _sut.BeginRequest(now: 0f);

            Assert.AreEqual(ScenePermissionPollResult.Pending, _sut.Poll(isGranted: false, now: 0.5f));

            Assert.AreEqual(ScenePermissionPollResult.Granted, _sut.Poll(isGranted: true, now: 1f));
            Assert.AreEqual(ScenePermissionState.Granted, _sut.State);
            Assert.IsTrue(_sut.IsGranted);
            Assert.IsFalse(_sut.ShouldRequest, "許可済みなら要求しない");
            Assert.IsFalse(_sut.IsDenied);
        }

        /// <summary>
        /// <b>タイムアウトを過ぎていても、その瞬間に許可されていれば許可を優先する。</b>
        /// ユーザーがダイアログをゆっくり操作した場合を取りこぼさない。
        /// </summary>
        [Test]
        public void Poll_GrantedAfterDeadline_StillCountsAsGranted()
        {
            _sut.BeginRequest(now: 0f);

            ScenePermissionPollResult result = _sut.Poll(
                isGranted: true,
                now: ScenePermissionGate.RequestTimeoutSeconds + 60f);

            Assert.AreEqual(ScenePermissionPollResult.Granted, result);
            Assert.IsTrue(_sut.IsGranted);
        }

        // ------------------------------------------------------------------
        // 要求中 → 拒否 / タイムアウト
        // ------------------------------------------------------------------

        /// <summary>タイムアウトすると <c>Denied</c>。<b>以後は永久に要求しない。</b></summary>
        [Test]
        public void Poll_TimesOut_MovesToDenied_AndNeverRequestsAgain()
        {
            _sut.BeginRequest(now: 0f);

            Assert.AreEqual(
                ScenePermissionPollResult.Pending,
                _sut.Poll(isGranted: false, now: ScenePermissionGate.RequestTimeoutSeconds - 0.5f),
                "期限前は待つ");

            Assert.AreEqual(
                ScenePermissionPollResult.Denied,
                _sut.Poll(isGranted: false, now: ScenePermissionGate.RequestTimeoutSeconds),
                "期限に達したら諦める");

            Assert.AreEqual(ScenePermissionState.Denied, _sut.State);
            Assert.IsTrue(_sut.IsDenied);
            Assert.IsFalse(_sut.ShouldRequest, "拒否済みなら二度と要求しない（ダイアログの無限表示を防ぐ）");
            Assert.IsFalse(_sut.BeginRequest(now: 100f), "拒否後の要求も拒否する");
            Assert.AreEqual(ScenePermissionState.Denied, _sut.State);
        }

        /// <summary>
        /// 一度拒否（タイムアウト）された後、<b>許可されないままポーリングしても状態は <c>Denied</c></b>。
        /// </summary>
        /// <remarks>
        /// <b>これは Android の実際の挙動に合わせている</b>: 拒否された権限は
        /// アプリから再度ダイアログを出せない（ユーザーが設定画面で許可するまで）。
        /// 毎フレーム <c>Request</c> を投げるとダイアログが点滅し続ける。
        /// </remarks>
        [Test]
        public void Denied_StaysDenied_WhilePollsReportNotGranted()
        {
            _sut.BeginRequest(now: 0f);
            _sut.Poll(isGranted: false, now: ScenePermissionGate.RequestTimeoutSeconds);
            Assert.AreEqual(ScenePermissionState.Denied, _sut.State);

            Assert.AreEqual(ScenePermissionPollResult.Denied, _sut.Poll(isGranted: false, now: 999f));
            Assert.IsFalse(_sut.ShouldRequest);
        }

        /// <summary>
        /// <b>拒否後でも、設定画面から許可されれば <c>Granted</c> へ復帰する。</b>
        /// </summary>
        /// <remarks>
        /// <b>ここを塞ぐと「許可したのに効かない」になる。</b>実機ではダイアログのタイムアウト後も
        /// ダイアログが開いたままで、ユーザーが後から「許可」を押せる。
        /// provider のポーリングコルーチンは <c>Denied</c> 後も止めずに観測を続ける。
        /// </remarks>
        [Test]
        public void Denied_RecoversToGranted_WhenLaterPolledAsGranted()
        {
            _sut.BeginRequest(now: 0f);
            _sut.Poll(isGranted: false, now: ScenePermissionGate.RequestTimeoutSeconds);
            Assert.AreEqual(ScenePermissionState.Denied, _sut.State);

            Assert.AreEqual(ScenePermissionPollResult.Granted, _sut.Poll(isGranted: true, now: 999f));
            Assert.IsTrue(_sut.IsGranted);
            Assert.IsFalse(_sut.IsDenied);
            Assert.IsFalse(_sut.ShouldRequest, "許可済みなので要求しない");
        }

        /// <summary>明示的に拒否を記録できる（<c>PermissionDenied</c> コールバック相当）。</summary>
        /// <remarks>
        /// <b>「拒否」は「再要求しない」の意味であって「永久に諦める」ではない。</b>
        /// 設定画面から許可された場合に <see cref="Poll"/> が <c>Granted</c> へ戻せる。
        /// </remarks>
        [Test]
        public void MarkDenied_StopsFurtherRequests()
        {
            _sut.MarkDenied();

            Assert.IsTrue(_sut.IsDenied);
            Assert.IsFalse(_sut.ShouldRequest);
            Assert.IsFalse(_sut.BeginRequest(now: 0f));
        }

        /// <summary>要求を経由せず許可を確認できた場合（Editor では常に許可扱い）。</summary>
        [Test]
        public void MarkGranted_SkipsRequest()
        {
            _sut.MarkGranted();

            Assert.IsTrue(_sut.IsGranted);
            Assert.IsFalse(_sut.ShouldRequest);
        }

        /// <summary><see cref="ScenePermissionGate.Reset"/> でやり直せる（設定変更後の再試行用）。</summary>
        [Test]
        public void Reset_ReturnsToUnknown()
        {
            _sut.MarkDenied();
            _sut.Reset();

            Assert.AreEqual(ScenePermissionState.Unknown, _sut.State);
            Assert.IsTrue(_sut.ShouldRequest);
        }

        /// <summary>
        /// <b>どの状態遷移でも「要求は高々 1 回」</b>であること。
        /// ポーリングを何度回しても <see cref="ScenePermissionGate.BeginRequest"/> が
        /// 2 回目以降 <c>false</c> を返すことを網羅的に固定する。
        /// </summary>
        [Test]
        public void BeginRequest_SucceedsAtMostOnce_AcrossAllPaths()
        {
            int accepted = 0;

            for (int i = 0; i < 20; i++)
            {
                if (_sut.BeginRequest(now: i * 0.5f)) accepted++;
                _sut.Poll(isGranted: false, now: i * 0.5f);
            }

            Assert.AreEqual(1, accepted, "要求中に毎フレーム要求するとダイアログが延々と出る");
        }
    }
}
