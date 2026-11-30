namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.TestTools;
    using System.Text.RegularExpressions;
    using Mrocks.App.Interaction;
    using Mrocks.Tests.EditMode.Fakes;

    /// <summary>
    /// <see cref="IsdkBlockRaySource"/> の購読とトリガーの消費セマンティクス（設計 03 §1.4）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>RayInteractor</c> は組み立てず、<see cref="Oculus.Interaction.ISelector"/> だけを差し込む。
    /// レイの値と可用性（<c>RayInteractor.isActiveAndEnabled</c>）は PlayMode（Phase 6）で確認する。
    /// </para>
    /// <para>
    /// EditMode では <c>Awake</c> / <c>OnEnable</c> / <c>OnDisable</c> が自動で呼ばれないため、
    /// 本体を直接走らせる差し替え口（<c>Simulate*ForTest</c>）を使う。テストのために
    /// <c>[ExecuteAlways]</c> を付けて実行時の挙動を変えることはしない。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Interaction")]
    public sealed class IsdkBlockRaySourceTests
    {
        private GameObject _go;
        private IsdkBlockRaySource _sut;
        private FakeSelector _selector;

        [SetUp]
        public void SetUp()
        {
            _selector = new FakeSelector();

            _go = new GameObject("IsdkBlockRaySourceTests");
            _sut = _go.AddComponent<IsdkBlockRaySource>();

            // EditMode では Awake / OnEnable が自動で呼ばれないので明示的に走らせる。
            // RayInteractor / Selector が未設定なので警告が 2 件出る（想定内 = 警告の存在そのものを固定する）。
            LogAssert.Expect(LogType.Warning, new Regex("\\[MROCKS\\] IsdkBlockRaySource.*_rayInteractor"));
            LogAssert.Expect(LogType.Warning, new Regex("\\[MROCKS\\] IsdkBlockRaySource.*_selectorSource"));
            _sut.SimulateAwakeAndEnableForTest();
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
        }

        // ------------------------------------------------------------------
        // 購読（合格条件 5）
        // ------------------------------------------------------------------

        /// <summary>合格条件 5: <c>WhenSelected</c> と <c>WhenUnselected</c> の両方を購読する。</summary>
        [Test]
        public void InjectSelector_SubscribesBothEvents()
        {
            _sut.InjectSelectorForTest(_selector);

            Assert.IsTrue(_sut.IsSubscribedForTest);
            Assert.AreEqual(1, _selector.SelectedSubscriberCount);
            Assert.AreEqual(1, _selector.UnselectedSubscriberCount, "WhenUnselected も購読する");
        }

        /// <summary>合格条件 5: <c>OnDisable</c> で両方の購読が解除される。</summary>
        [Test]
        public void OnDisable_UnsubscribesBothEvents()
        {
            _sut.InjectSelectorForTest(_selector);
            Assert.AreEqual(1, _selector.SelectedSubscriberCount);

            _sut.SimulateDisableForTest();

            Assert.AreEqual(0, _selector.SelectedSubscriberCount, "WhenSelected を解除する");
            Assert.AreEqual(0, _selector.UnselectedSubscriberCount, "WhenUnselected を解除する");
            Assert.IsFalse(_sut.IsSubscribedForTest);
        }

        [Test]
        public void OnDisable_ClearsPendingTrigger()
        {
            _sut.InjectSelectorForTest(_selector);
            _selector.Press();
            Assert.IsTrue(_sut.ConsumeTrigger(), "有効なうちは消費できる");

            _selector.Press();
            _sut.SimulateDisableForTest();
            _sut.SimulateEnableForTest();

            Assert.IsFalse(_sut.ConsumeTrigger(), "無効化で保留中の押下を捨てる");
        }

        [Test]
        public void ReEnable_ResubscribesExactlyOnce()
        {
            _sut.InjectSelectorForTest(_selector);

            _sut.SimulateDisableForTest();
            _sut.SimulateEnableForTest();

            Assert.AreEqual(1, _selector.SelectedSubscriberCount, "二重購読しない");
            Assert.AreEqual(1, _selector.UnselectedSubscriberCount);
        }

        // ------------------------------------------------------------------
        // 消費セマンティクス（合格条件 6）
        // ------------------------------------------------------------------

        /// <summary>
        /// 合格条件 6: <see cref="IsdkBlockRaySource.ConsumeTrigger"/> を 2 回連続で呼ぶと 2 回目は false。
        /// </summary>
        [Test]
        public void ConsumeTrigger_TwiceInARow_SecondIsFalse()
        {
            _sut.InjectSelectorForTest(_selector);
            _selector.Press();

            Assert.IsTrue(_sut.ConsumeTrigger(), "押した直後は true");
            Assert.IsFalse(_sut.ConsumeTrigger(), "2 回目は false（消費済み）");
            Assert.IsFalse(_sut.ConsumeTrigger(), "3 回目も false");
        }

        [Test]
        public void ConsumeTrigger_WithoutPress_IsFalse()
        {
            _sut.InjectSelectorForTest(_selector);

            Assert.IsFalse(_sut.ConsumeTrigger());
        }

        /// <summary>押しっぱなしで連射しない（WhenSelected の後に WhenUnselected が来る契約）。</summary>
        [Test]
        public void ConsumeTrigger_DoesNotRepeatWhileHeld()
        {
            _sut.InjectSelectorForTest(_selector);

            _selector.Press();
            Assert.IsTrue(_sut.ConsumeTrigger());

            // 押したまま（WhenUnselected は未受信）でも、次の WhenSelected まで発火しない。
            Assert.IsFalse(_sut.ConsumeTrigger());

            // 離して押し直すと 1 回だけ発火する。
            _selector.Release();
            _selector.Press();
            Assert.IsTrue(_sut.ConsumeTrigger());
            Assert.IsFalse(_sut.ConsumeTrigger());
        }

        [Test]
        public void ConsumeTrigger_MultiplePressesWithoutConsume_CountsAsOne()
        {
            _sut.InjectSelectorForTest(_selector);

            _selector.Press();
            _selector.Release();
            _selector.Press();
            _selector.Release();
            _selector.Press();

            Assert.IsTrue(_sut.ConsumeTrigger(), "1 回目");
            Assert.IsFalse(_sut.ConsumeTrigger(), "まとめて 1 回（ラッチ）");
        }

        // ------------------------------------------------------------------
        // 未設定時の安全性
        // ------------------------------------------------------------------

        /// <summary>Selector 未設定でも例外を投げず、トリガーは常に false。</summary>
        [Test]
        public void WithoutSelector_DoesNotThrow_AndNeverTriggers()
        {
            Assert.IsFalse(_sut.ConsumeTrigger());
            Assert.DoesNotThrow(() => _sut.SimulateDisableForTest());
            Assert.DoesNotThrow(() => _sut.SimulateEnableForTest());
            Assert.IsFalse(_sut.ConsumeTrigger());
        }

        /// <summary>RayInteractor 未設定でも <c>Ray</c> が例外を投げない（可用性は false）。</summary>
        [Test]
        public void Ray_IsSafe_WhenInteractorIsMissing()
        {
            Assert.IsFalse(_sut.IsAvailable);
            Assert.DoesNotThrow(() => { var _ = _sut.Ray; });
            Assert.DoesNotThrow(() => { var _ = _sut.IsOverUI; });
        }

        [Test]
        public void SourceId_IsExposed()
        {
            Assert.IsFalse(string.IsNullOrEmpty(_sut.SourceId), "ログ用の識別子が空でない");
        }
    }
}
