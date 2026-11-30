namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using Mrocks.App.Lifecycle;

    /// <summary>
    /// 復旧用オートセーブのスロットル判定。設計 03 §5.5、設計 03 §7 の I11 / I12。
    /// </summary>
    /// <remarks>
    /// <b>なぜ純ロジックだけをテストするか:</b><see cref="UnsavedChangesWatcher"/> は
    /// <see cref="UnityEngine.MonoBehaviour"/> で、EditMode では <c>OnApplicationPause</c> が来ない。
    /// 「書くべきか」の判断を <see cref="AutosaveThrottle"/> へ切り出してあるので、
    /// I11（未保存なら書く）/ I12（未保存でないなら書かない）はここで固定できる。
    /// 実際のファイル生成は PlayMode / 手動検証で確認する。
    /// </remarks>
    [TestFixture]
    [Category("Lifecycle")]
    public sealed class UnsavedChangesTests
    {
        private AutosaveThrottle _sut;

        [SetUp]
        public void SetUp()
        {
            _sut = new AutosaveThrottle(5f);
        }

        // ------------------------------------------------------------------
        // I11: 未保存なら書く
        // ------------------------------------------------------------------

        [Test]
        public void ShouldWrite_True_WhenDirty_AndNeverWritten()
        {
            Assert.That(_sut.ShouldWrite(isDirty: true, nowSeconds: 0f), Is.True);
        }

        [Test]
        public void ShouldWrite_True_AfterIntervalElapsed()
        {
            _sut.MarkWritten(10f);

            Assert.That(_sut.ShouldWrite(isDirty: true, nowSeconds: 15f), Is.True);
        }

        // ------------------------------------------------------------------
        // I12: 未保存でなければ書かない
        // ------------------------------------------------------------------

        [Test]
        public void ShouldWrite_False_WhenNotDirty_EvenIfNeverWritten()
        {
            Assert.That(_sut.ShouldWrite(isDirty: false, nowSeconds: 0f), Is.False);
        }

        [Test]
        public void ShouldWrite_False_WhenNotDirty_EvenAfterInterval()
        {
            _sut.MarkWritten(0f);

            Assert.That(_sut.ShouldWrite(isDirty: false, nowSeconds: 100f), Is.False);
        }

        // ------------------------------------------------------------------
        // スロットル
        // ------------------------------------------------------------------

        [Test]
        public void ShouldWrite_False_WithinInterval()
        {
            _sut.MarkWritten(10f);

            Assert.That(_sut.ShouldWrite(isDirty: true, nowSeconds: 14.9f), Is.False);
        }

        [Test]
        public void ShouldWrite_True_ExactlyAtInterval()
        {
            _sut.MarkWritten(10f);

            Assert.That(_sut.ShouldWrite(isDirty: true, nowSeconds: 15f), Is.True);
        }

        [Test]
        public void DefaultInterval_IsFiveSeconds()
        {
            Assert.That(AutosaveThrottle.DefaultIntervalSeconds, Is.EqualTo(5f));
            Assert.That(new AutosaveThrottle().IntervalSeconds, Is.EqualTo(5f));
        }

        [Test]
        public void NegativeInterval_IsTreatedAsZero()
        {
            var sut = new AutosaveThrottle(-3f);

            Assert.That(sut.IntervalSeconds, Is.Zero);
            Assert.That(sut.ShouldWrite(isDirty: true, nowSeconds: 0f), Is.True);
        }

        [Test]
        public void Reset_MakesNextWritePass()
        {
            _sut.MarkWritten(10f);
            Assert.That(_sut.ShouldWrite(isDirty: true, nowSeconds: 10.1f), Is.False);

            _sut.Reset();

            Assert.That(_sut.HasNeverWritten, Is.True);
            Assert.That(_sut.ShouldWrite(isDirty: true, nowSeconds: 10.1f), Is.True);
        }

        [Test]
        public void MarkWritten_RecordsTime()
        {
            _sut.MarkWritten(42f);

            Assert.That(_sut.LastWrittenAt, Is.EqualTo(42f));
            Assert.That(_sut.HasNeverWritten, Is.False);
        }
    }
}
