namespace Mrocks.Tests.EditMode
{
    using System;
    using NUnit.Framework;
    using Mrocks.Platform;

    /// <summary>
    /// <see cref="IOcclusionProvider"/> の契約。設計 03 §7 の I7 / I8、設計 01 §5.2 の 4 項目。
    /// </summary>
    /// <remarks>
    /// <b>Quest 実装を直接テストしない理由:</b><see cref="Meta.XR.EnvironmentDepth.EnvironmentDepthManager.IsSupported"/>
    /// は <c>static</c> で実行環境（Simulator / 実機 / CI）に依存する。契約は provider 非依存なので、
    /// フェイクに対して固定し、Quest 実装は PlayMode のスモークテスト（例外が出ないこと）に留める
    /// （設計 04 T5 の「単体テスト方針」）。
    /// </remarks>
    [TestFixture]
    [Category("Platform")]
    public sealed class OcclusionProviderContractTests
    {
        private FakeOcclusionProvider _sut;

        [SetUp]
        public void SetUp()
        {
            _sut = new FakeOcclusionProvider();
        }

        // ------------------------------------------------------------------
        // I7: 非対応環境でも例外を投げない
        // ------------------------------------------------------------------

        [Test]
        public void TryEnable_ReturnsFalse_WhenUnsupported_WithoutThrowing()
        {
            _sut.Supported = false;

            bool result = false;
            Assert.DoesNotThrow(() => result = _sut.TryEnable(OcclusionMode.Soft));
            Assert.That(result, Is.False);
            Assert.That(_sut.IsRunning, Is.False);
            Assert.That(_sut.Mode, Is.EqualTo(OcclusionMode.Off));
        }

        [Test]
        public void TryEnable_Unsupported_DoesNotChangeMode()
        {
            _sut.Supported = false;

            _sut.TryEnable(OcclusionMode.Hard);

            Assert.That(_sut.Mode, Is.EqualTo(OcclusionMode.Off), "失敗した要求でモードが変わってはいけない");
        }

        [Test]
        public void Disable_IsSafe_WhenUnsupported()
        {
            _sut.Supported = false;

            Assert.DoesNotThrow(() => _sut.Disable());
            Assert.That(_sut.IsRunning, Is.False);
            Assert.That(_sut.Mode, Is.EqualTo(OcclusionMode.Off));
        }

        [Test]
        public void Disable_Twice_IsSafe()
        {
            Assert.DoesNotThrow(() =>
            {
                _sut.Disable();
                _sut.Disable();
            });
        }

        // ------------------------------------------------------------------
        // I8: RunningChanged は値が変わったときだけ
        // ------------------------------------------------------------------

        [Test]
        public void RunningChanged_DoesNotFireForSameValueTwice()
        {
            _sut.SimulateDepthAvailable();
            _sut.SimulateDepthAvailable();
            _sut.SimulateDepthAvailable();

            Assert.That(_sut.RunningChangedCount, Is.EqualTo(1));
            Assert.That(_sut.LastRunningValue, Is.True);
        }

        [Test]
        public void RunningChanged_FiresOnEachTransition()
        {
            _sut.SimulateDepthAvailable();
            _sut.SimulateDepthLost();
            _sut.SimulateDepthAvailable();

            Assert.That(_sut.RunningChangedCount, Is.EqualTo(3));
        }

        [Test]
        public void RunningChanged_IsNotFiredByFailedTryEnable()
        {
            _sut.Supported = false;

            _sut.TryEnable(OcclusionMode.Soft);

            Assert.That(_sut.RunningChangedCount, Is.Zero);
        }

        // ------------------------------------------------------------------
        // Mode は成功後のみ
        // ------------------------------------------------------------------

        [Test]
        public void Mode_UpdatesOnlyOnSuccess()
        {
            _sut.Supported = false;
            _sut.TryEnable(OcclusionMode.Soft);
            Assert.That(_sut.Mode, Is.EqualTo(OcclusionMode.Off));

            _sut.Supported = true;
            Assert.That(_sut.TryEnable(OcclusionMode.Soft), Is.True);
            Assert.That(_sut.Mode, Is.EqualTo(OcclusionMode.Soft));
        }

        [Test]
        public void Mode_Hard_IsAccepted()
        {
            Assert.That(_sut.TryEnable(OcclusionMode.Hard), Is.True);
            Assert.That(_sut.Mode, Is.EqualTo(OcclusionMode.Hard));
        }

        [Test]
        public void TryEnable_Off_DisablesInstead()
        {
            _sut.TryEnable(OcclusionMode.Soft);
            _sut.SimulateDepthAvailable();

            Assert.That(_sut.TryEnable(OcclusionMode.Off), Is.True);
            Assert.That(_sut.Mode, Is.EqualTo(OcclusionMode.Off));
            Assert.That(_sut.IsRunning, Is.False);
        }

        [Test]
        public void TryEnable_RecordsRequestedMode()
        {
            _sut.TryEnable(OcclusionMode.Soft);
            Assert.That(_sut.LastRequestedMode, Is.EqualTo(OcclusionMode.Soft));

            _sut.TryEnable(OcclusionMode.Hard);
            Assert.That(_sut.LastRequestedMode, Is.EqualTo(OcclusionMode.Hard));
        }
    }
}
