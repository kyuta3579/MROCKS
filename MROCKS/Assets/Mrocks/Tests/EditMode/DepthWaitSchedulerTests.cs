namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.Platform;
    using Mrocks.Platform.Quest.Occlusion;

    /// <summary>
    /// 深度到着待ちの<b>待ち方</b>（<see cref="DepthWaitScheduler"/>）と、
    /// タイムアウト後も諦めないこと（実機で確定した原因・<c>findings.md</c> §26）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>直したバグ:</b><c>WaitForDepthRoutine</c> は 5 秒で <c>Mode = Off</c> /
    /// <c>SetRunning(false)</c> にして終了していた。深度は後から届くことがあり、
    /// <c>Mode</c> は「受け付けた要求値」を表す契約なので、要求値が消えるのは誤り。
    /// </para>
    /// <para>
    /// <b>コルーチンを回さずに固定する理由:</b>EditMode ではコルーチンが進まない。
    /// 時間の扱い（間引き / タイムアウト / 到着優先）を純クラスへ出し、ここで直接叩く。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Platform")]
    public sealed class DepthWaitSchedulerTests
    {
        private const float Timeout = 5f;

        /// <summary>深度が届いたら即 <c>Ready</c>。<b>タイムアウトより優先する。</b></summary>
        [Test]
        public void Step_ReturnsReady_WhenDepthAvailable()
        {
            var sut = new DepthWaitScheduler(startedAt: 0f, timeoutSeconds: Timeout);

            Assert.AreEqual(DepthWaitStep.Ready, sut.Step(isDepthAvailable: true, now: 0.1f));
        }

        /// <summary>
        /// <b>タイムアウト後でも深度が届けば <c>Ready</c>。</b>
        /// これが「タイムアウトで諦めない」の核。
        /// </summary>
        [Test]
        public void Step_ReturnsReady_EvenAfterTimeout()
        {
            var sut = new DepthWaitScheduler(startedAt: 0f, timeoutSeconds: Timeout);

            Assert.AreEqual(DepthWaitStep.Pending, sut.Step(false, now: 1f));
            Assert.AreEqual(
                DepthWaitStep.StillWaitingAfterTimeout,
                sut.Step(false, now: Timeout + 1f),
                "タイムアウトは警告の合図");

            Assert.AreEqual(
                DepthWaitStep.Ready,
                sut.Step(isDepthAvailable: true, now: 600f),
                "10 分後に深度が届いても遮蔽を有効にできること");
        }

        /// <summary>期限内は <c>Pending</c> のまま。</summary>
        [Test]
        public void Step_StaysPending_BeforeTimeout()
        {
            var sut = new DepthWaitScheduler(startedAt: 0f, timeoutSeconds: Timeout);

            for (float t = 0f; t < Timeout; t += 0.5f)
            {
                Assert.AreEqual(DepthWaitStep.Pending, sut.Step(false, now: t));
            }
        }

        /// <summary>
        /// タイムアウトの警告は<b>1 回だけ</b>。以降は <c>Pending</c> を返し続ける（待機は継続）。
        /// </summary>
        [Test]
        public void Step_ReportsTimeoutOnlyOnce()
        {
            var sut = new DepthWaitScheduler(startedAt: 0f, timeoutSeconds: Timeout);

            Assert.AreEqual(DepthWaitStep.StillWaitingAfterTimeout, sut.Step(false, now: Timeout));
            Assert.IsTrue(sut.TimeoutReported);

            Assert.AreEqual(DepthWaitStep.Pending, sut.Step(false, now: Timeout + 1f), "2 回目は黙る");
            Assert.AreEqual(DepthWaitStep.Pending, sut.Step(false, now: Timeout + 600f));
        }

        /// <summary>
        /// ポーリング間隔は段階的に延びる（0.1 → 0.5 → 2 秒）。
        /// 何分も待つ前提なので、毎フレームの負荷にしない。
        /// </summary>
        [Test]
        public void GetInterval_WidensOverTime()
        {
            var sut = new DepthWaitScheduler(startedAt: 0f, timeoutSeconds: Timeout);

            Assert.AreEqual(DepthWaitScheduler.InitialIntervalSeconds, sut.GetInterval(now: 0f));
            Assert.AreEqual(0.1f, sut.GetInterval(now: 0f), 1e-4f);

            Assert.AreEqual(
                DepthWaitScheduler.MediumIntervalSeconds,
                sut.GetInterval(now: DepthWaitScheduler.MediumAfterSeconds),
                1e-4f);

            Assert.AreEqual(
                DepthWaitScheduler.SlowIntervalSeconds,
                sut.GetInterval(now: DepthWaitScheduler.SlowAfterSeconds),
                1e-4f,
                "長時間待つほど間引く（毎フレームの負荷にしない）");
        }

        /// <summary>判定は「次の判定時刻」に達するまで飛ばせる（<see cref="DepthWaitScheduler.IsDue"/>）。</summary>
        [Test]
        public void IsDue_OnlyAfterNextPollAt()
        {
            var sut = new DepthWaitScheduler(startedAt: 0f, timeoutSeconds: Timeout);

            Assert.IsTrue(sut.IsDue(now: 0f), "開始直後は判定する");

            sut.Step(false, now: 0f);
            Assert.IsFalse(sut.IsDue(now: 0.05f));
            Assert.IsTrue(sut.IsDue(now: DepthWaitScheduler.InitialIntervalSeconds));
        }

        /// <summary>時間が飛んでも（スリープ復帰）タイムアウト判定は壊れない。</summary>
        [Test]
        public void Step_HandlesLargeTimeJump()
        {
            var sut = new DepthWaitScheduler(startedAt: 0f, timeoutSeconds: Timeout);

            Assert.AreEqual(DepthWaitStep.StillWaitingAfterTimeout, sut.Step(false, now: 100000f));
            Assert.AreEqual(DepthWaitStep.Pending, sut.Step(false, now: 100000.1f));
        }

        /// <summary>タイムアウト 0 秒（無効）なら警告は出さずに待ち続ける。</summary>
        [Test]
        public void Step_ZeroTimeout_NeverReportsTimeout()
        {
            var sut = new DepthWaitScheduler(startedAt: 0f, timeoutSeconds: 0f);

            for (float t = 0f; t < 100f; t += 10f)
            {
                Assert.AreEqual(DepthWaitStep.Pending, sut.Step(false, now: t));
            }

            Assert.IsFalse(sut.TimeoutReported);
        }

        /// <summary><see cref="DepthWaitScheduler.Restart"/> で警告済みフラグが戻る。</summary>
        [Test]
        public void Restart_ClearsTimeoutReport()
        {
            var sut = new DepthWaitScheduler(startedAt: 0f, timeoutSeconds: Timeout);
            sut.Step(false, now: Timeout);
            Assert.IsTrue(sut.TimeoutReported);

            sut.Restart(now: 100f);

            Assert.IsFalse(sut.TimeoutReported);
            Assert.AreEqual(100f, sut.StartedAt);
            Assert.AreEqual(DepthWaitStep.Pending, sut.Step(false, now: 100f));
        }
    }

    /// <summary>
    /// <see cref="EnvironmentDepthOcclusionProvider"/> が
    /// <b>タイムアウトで要求値を捨てない</b>こと、<b>遅れて届いた深度で遮蔽を有効にする</b>こと。
    /// </summary>
    /// <remarks>
    /// <b>コルーチンは使わない。</b>判定の本体（<c>StepDepthWait</c>）を直接進める。
    /// コルーチンは「待つ」だけの薄いループなので、契約はここで固定できる。
    /// </remarks>
    [TestFixture]
    [Category("Platform")]
    public sealed class EnvironmentDepthProviderWaitPolicyTests
    {
        private GameObject _root;
        private EnvironmentDepthOcclusionProvider _sut;
        private float _originalOcclusionFlag;

        [SetUp]
        public void SetUp()
        {
            _originalOcclusionFlag = Shader.GetGlobalFloat(OcclusionGlobals.OcclusionEnabledProperty);

            _root = new GameObject("DepthWaitPolicyTest");
            _sut = _root.AddComponent<EnvironmentDepthOcclusionProvider>();
            _sut.SetDepthWaitTimeoutForTest(5f);
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);

            Shader.SetGlobalFloat(OcclusionGlobals.OcclusionEnabledProperty, _originalOcclusionFlag);
        }

        /// <summary>
        /// <b>タイムアウトしても <see cref="IOcclusionProvider.Mode"/> は要求値のまま。</b>
        /// 旧実装はここで <c>Off</c> にしていた（<c>findings.md</c> §26）。
        /// </summary>
        [Test]
        public void Timeout_DoesNotResetModeToOff()
        {
            _sut.PrepareDepthWaitForTest(OcclusionMode.Soft, now: 0f);

            Assert.IsFalse(_sut.StepDepthWaitForTest(false, now: 100f), "待機は終了しない");
            Assert.AreEqual(OcclusionMode.Soft, _sut.Mode, "要求値を捨ててはいけない");

            Assert.IsFalse(_sut.StepDepthWaitForTest(false, now: 600f), "1 分後も待つ");
            Assert.AreEqual(OcclusionMode.Soft, _sut.Mode);
        }

        /// <summary>Hard でも同じ（要求値が保持される）。</summary>
        [Test]
        public void Timeout_KeepsHardRequest()
        {
            _sut.PrepareDepthWaitForTest(OcclusionMode.Hard, now: 0f);

            _sut.StepDepthWaitForTest(false, now: 1000f);

            Assert.AreEqual(OcclusionMode.Hard, _sut.Mode);
        }

        /// <summary>
        /// <b>遅れて深度が届いたら遮蔽を有効にする</b>（<c>SetOcclusionEnabled(true)</c> と
        /// <c>SetRunning(true)</c> 相当）。
        /// </summary>
        [Test]
        public void LateDepth_EnablesOcclusion_AfterTimeout()
        {
            _sut.PrepareDepthWaitForTest(OcclusionMode.Soft, now: 0f);

            Assert.IsFalse(_sut.StepDepthWaitForTest(false, now: 60f), "まだ届いていない");
            Assert.AreEqual(0f, _sut.OcclusionEnabledValue, "深度未準備では遮蔽しない");
            Assert.IsFalse(_sut.IsRunning);

            bool finished = _sut.StepDepthWaitForTest(true, now: 120f);

            Assert.IsTrue(finished, "深度が届いたら待機を終える");
            Assert.AreEqual(1f, _sut.OcclusionEnabledValue, "_OcclusionEnabled を 1 にする");
            Assert.AreEqual(
                1f,
                Shader.GetGlobalFloat(OcclusionGlobals.OcclusionEnabledProperty),
                "シェーダのグローバルにも書く");
            Assert.IsTrue(_sut.IsRunning, "RunningChanged(true) が出る状態になる");
            Assert.AreEqual(OcclusionMode.Soft, _sut.Mode);
        }

        /// <summary>深度が即座に届いていれば、タイムアウトを待たずに有効化する。</summary>
        [Test]
        public void ImmediateDepth_EnablesOcclusion()
        {
            _sut.PrepareDepthWaitForTest(OcclusionMode.Hard, now: 0f);

            Assert.IsTrue(_sut.StepDepthWaitForTest(true, now: 0.1f));

            Assert.IsTrue(_sut.IsRunning);
            Assert.AreEqual(OcclusionMode.Hard, _sut.Mode);
        }

        /// <summary><see cref="IOcclusionProvider.RunningChanged"/> は 1 回だけ発火する（設計 I8）。</summary>
        [Test]
        public void LateDepth_RaisesRunningChangedOnce()
        {
            _sut.PrepareDepthWaitForTest(OcclusionMode.Soft, now: 0f);

            int raised = 0;
            bool last = false;
            _sut.RunningChanged += value =>
            {
                raised++;
                last = value;
            };

            _sut.StepDepthWaitForTest(true, now: 10f);
            _sut.StepDepthWaitForTest(true, now: 11f);

            Assert.AreEqual(1, raised);
            Assert.IsTrue(last);
        }

        /// <summary><c>Disable</c> は要求値を <c>Off</c> に戻し、遮蔽を切る（明示操作は別）。</summary>
        [Test]
        public void Disable_ResetsModeAndFlag()
        {
            _sut.PrepareDepthWaitForTest(OcclusionMode.Soft, now: 0f);
            _sut.StepDepthWaitForTest(true, now: 1f);
            Assert.AreEqual(1f, _sut.OcclusionEnabledValue);

            _sut.Disable();

            Assert.AreEqual(OcclusionMode.Off, _sut.Mode);
            Assert.AreEqual(0f, _sut.OcclusionEnabledValue);
            Assert.IsFalse(_sut.IsRunning);
        }

        // ------------------------------------------------------------------
        // 診断（実機 1 行で「権限が原因か」を切り分ける）
        // ------------------------------------------------------------------

        /// <summary>
        /// 診断スナップショットに <c>USE_SCENE</c> 権限の状態が載ること。
        /// </summary>
        /// <remarks>
        /// <b>これが無いと実機調査が振り出しに戻る。</b>「<c>depthAvailable=False</c>」の理由が
        /// 権限なのか環境なのかを 1 行から判断できるようにする（<c>findings.md</c> §26）。
        /// </remarks>
        [Test]
        public void DescribeOcclusion_ReportsPermissionState()
        {
            OcclusionDiagnosticsSnapshot snapshot = _sut.DescribeOcclusion();

            Assert.AreEqual(
                ScenePermissionState.Unknown.ToString(),
                snapshot.ScenePermissionState,
                "Awake 直後はまだ確認していない");
        }

        /// <summary>拒否を記録するとスナップショットに <c>Denied</c> が出る。</summary>
        [Test]
        public void DescribeOcclusion_ReflectsDenied()
        {
            _sut.PermissionGateForTest.MarkDenied();

            Assert.AreEqual("Denied", _sut.DescribeOcclusion().ScenePermissionState);
        }

        /// <summary>
        /// <b>Editor では権限が常に許可されている</b>ので、<see cref="IOcclusionProvider.TryEnable"/> が
        /// 権限経路で止まらないこと（Editor でテストが回らなくなる退行を防ぐ）。
        /// </summary>
        [Test]
        public void EditorPermission_IsAlwaysGranted()
        {
            Assert.IsTrue(
                OVRPermissionsRequester.IsPermissionGranted(OVRPermissionsRequester.Permission.Scene),
                "Editor では IsPermissionGranted が true を返す（SDK が #if でガードしている）");
        }
    }
}
