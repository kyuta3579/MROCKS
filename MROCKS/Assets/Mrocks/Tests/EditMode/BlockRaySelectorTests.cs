namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.App.Interaction;
    using Mrocks.Tests.EditMode.Fakes;

    /// <summary>
    /// 複数レイの調停（設計 03 §1.5）とトリガーの消費セマンティクス（設計 03 §1.3）。
    /// </summary>
    [TestFixture]
    [Category("Interaction")]
    public sealed class BlockRaySelectorTests
    {
        private FakeBlockRaySource _right;
        private FakeBlockRaySource _left;
        private BlockRaySelector _sut;

        [SetUp]
        public void SetUp()
        {
            _right = new FakeBlockRaySource("right-controller", Vector3.zero, Vector3.forward);
            _left = new FakeBlockRaySource("left-controller", Vector3.zero, Vector3.forward);

            _sut = new BlockRaySelector(
                new Mrocks.Core.Contracts.IBlockRaySource[] { _right },
                new Mrocks.Core.Contracts.IBlockRaySource[] { _left });
        }

        // ------------------------------------------------------------------
        // 選択規則
        // ------------------------------------------------------------------

        /// <summary>規則 1: 動いている方を選ぶ。</summary>
        [Test]
        public void Tick_SelectsSourceThatMoved()
        {
            _sut.Tick(0f);
            Assert.AreEqual(_right, _sut.ActivePrimary, "初回は右手が選ばれる");

            // 左手を動かしても ActivePrimary（右手）は変わらない。
            _left.AimAt(Vector3.right);
            _sut.Tick(0.1f);
            Assert.AreEqual(_right, _sut.ActivePrimary, "左手は ActivePrimary に入らない");
            Assert.AreEqual(_left, _sut.ActiveSecondary, "左手は ActiveSecondary");
        }

        /// <summary>規則 1: 2 本のうち直近に動いた方が選ばれる。</summary>
        [Test]
        public void Tick_SelectsMostRecentlyMoved()
        {
            var controller = new FakeBlockRaySource("right-controller", Vector3.zero, Vector3.forward);
            var hand = new FakeBlockRaySource("right-hand", Vector3.zero, Vector3.forward);

            var sut = new BlockRaySelector(
                new Mrocks.Core.Contracts.IBlockRaySource[] { controller, hand },
                System.Array.Empty<Mrocks.Core.Contracts.IBlockRaySource>());

            sut.Tick(0f);
            Assert.AreEqual(controller, sut.ActivePrimary, "初回は配列の先頭（コントローラー）");

            // ハンドだけを動かす。
            hand.AimAt(Vector3.right);
            sut.Tick(0.1f);
            Assert.AreEqual(hand, sut.ActivePrimary, "直近に動いた方へ切り替わる");

            // コントローラーを動かす。
            controller.AimAt(Vector3.left);
            sut.Tick(0.1f);
            Assert.AreEqual(controller, sut.ActivePrimary, "動かした方へ戻る");
        }

        /// <summary>規則 2: どちらも動かないなら前回を維持する。</summary>
        [Test]
        public void Tick_KeepsPreviousSelection_WhenNobodyMoves()
        {
            var controller = new FakeBlockRaySource("right-controller", Vector3.zero, Vector3.forward);
            var hand = new FakeBlockRaySource("right-hand", Vector3.zero, Vector3.forward);

            var sut = new BlockRaySelector(
                new Mrocks.Core.Contracts.IBlockRaySource[] { controller, hand },
                System.Array.Empty<Mrocks.Core.Contracts.IBlockRaySource>());

            // ハンドに切り替える。
            sut.Tick(0f);
            hand.AimAt(Vector3.right);
            sut.Tick(0.1f);
            Assert.AreEqual(hand, sut.ActivePrimary);

            // 時間窓（0.3 秒）を越えて誰も動かない。
            sut.Tick(1.0f);
            sut.Tick(1.0f);

            Assert.AreEqual(hand, sut.ActivePrimary, "動きが止まっても前回の選択を維持する");
            Assert.IsNotNull(sut.ActivePrimary, "時間窓を過ぎただけで null にしない");
        }

        /// <summary>規則 3: どれも使えないなら null。</summary>
        [Test]
        public void Tick_ReturnsNull_WhenNoSourceIsAvailable()
        {
            _sut.Tick(0f);
            Assert.IsNotNull(_sut.ActivePrimary);

            _right.IsAvailable = false;
            _sut.Tick(0.1f);

            Assert.IsNull(_sut.ActivePrimary, "右手が無効なら null");
            Assert.AreEqual(_left, _sut.ActiveSecondary, "左手は生きているので残る");
        }

        [Test]
        public void Tick_ReturnsNull_WhenEitherListIsEmpty()
        {
            var empty = new BlockRaySelector(
                System.Array.Empty<Mrocks.Core.Contracts.IBlockRaySource>(),
                System.Array.Empty<Mrocks.Core.Contracts.IBlockRaySource>());

            Assert.DoesNotThrow(() => empty.Tick(0.016f));
            Assert.IsNull(empty.ActivePrimary);
            Assert.IsNull(empty.ActiveSecondary);
        }

        [Test]
        public void Constructor_NullArrays_AreTreatedAsEmpty()
        {
            var sut = new BlockRaySelector(null, null);

            Assert.DoesNotThrow(() => sut.Tick(0.016f));
            Assert.IsNull(sut.ActivePrimary);
        }

        /// <summary>使用不可から復帰したら再び選ばれる（動き出しを待たない）。</summary>
        [Test]
        public void Tick_Recovers_WhenSourceBecomesAvailableAgain()
        {
            _sut.Tick(0f);
            _right.IsAvailable = false;
            _sut.Tick(0.1f);
            Assert.IsNull(_sut.ActivePrimary);

            _right.IsAvailable = true;
            _sut.Tick(0.1f);

            Assert.AreEqual(_right, _sut.ActivePrimary, "復帰直後から配置できる");
        }

        // ------------------------------------------------------------------
        // 入力の有効 / 無効
        // ------------------------------------------------------------------

        [Test]
        public void SetInputEnabled_False_ClearsSelection()
        {
            _sut.Tick(0f);
            Assert.IsNotNull(_sut.ActivePrimary);

            _sut.SetInputEnabled(false);
            _sut.Tick(0.1f);

            Assert.IsNull(_sut.ActivePrimary, "フォーカス喪失中は配置できない");
            Assert.IsNull(_sut.ActiveSecondary);
            Assert.IsFalse(_sut.IsInputEnabled);
        }

        [Test]
        public void SetInputEnabled_True_RestoresSelection()
        {
            _sut.Tick(0f);
            _sut.SetInputEnabled(false);
            _sut.Tick(0.1f);

            _sut.SetInputEnabled(true);
            _sut.Tick(0.1f);

            Assert.IsTrue(_sut.IsInputEnabled);
            Assert.AreEqual(_right, _sut.ActivePrimary);
        }

        // ------------------------------------------------------------------
        // トリガーの消費セマンティクス（設計 03 §1.3）
        // ------------------------------------------------------------------

        /// <summary>
        /// 合格条件 6: <c>ConsumeTrigger()</c> を 2 回連続で呼ぶと 2 回目は false。
        /// </summary>
        [Test]
        public void FakeSource_ConsumeTrigger_IsConsumedOnce()
        {
            var source = new FakeBlockRaySource("right-hand");
            source.Press();

            Assert.IsTrue(source.ConsumeTrigger(), "1 回目は true");
            Assert.IsFalse(source.ConsumeTrigger(), "2 回目は false（消費済み）");
            Assert.IsFalse(source.ConsumeTrigger(), "3 回目も false");
            Assert.AreEqual(3, source.ConsumeTriggerCallCount);
            Assert.AreEqual(0, source.RemainingTriggerCount);
        }

        [Test]
        public void TryConsumePlacementTrigger_ReturnsTrueOncePerPress()
        {
            _sut.Tick(0f);
            _right.Press();

            Assert.IsTrue(_sut.TryConsumePlacementTrigger(out var source1), "押したフレームで true");
            Assert.AreEqual(_right, source1);

            Assert.IsFalse(_sut.TryConsumePlacementTrigger(out _), "同じフレームの 2 回目は false");

            _right.Press();
            Assert.IsTrue(_sut.TryConsumePlacementTrigger(out _), "次に押せばまた true");
        }

        [Test]
        public void TryConsumePlacementTrigger_ReturnsFalse_WhenNothingPressed()
        {
            _sut.Tick(0f);

            Assert.IsFalse(_sut.TryConsumePlacementTrigger(out var source));
            Assert.IsNull(source);
        }

        [Test]
        public void TryConsumePlacementTrigger_ReturnsFalse_WhenNoActiveSource()
        {
            _right.IsAvailable = false;
            _sut.Tick(0f);
            _right.Press();

            Assert.IsFalse(_sut.TryConsumePlacementTrigger(out var source));
            Assert.IsNull(source);
        }

        /// <summary>UI 上では配置しない（設計 03 §1.6 手順 3）。</summary>
        [Test]
        public void TryConsumePlacementTrigger_ReturnsFalse_WhenOverUI()
        {
            _sut.Tick(0f);
            _right.IsOverUI = true;
            _right.Press();

            Assert.IsFalse(_sut.TryConsumePlacementTrigger(out var source), "UI 操作を優先する");
            Assert.IsNull(source);
        }

        /// <summary>
        /// UI 上で押したトリガーは捨てる。残すと「UI を外れた後に遅れて配置」される。
        /// </summary>
        [Test]
        public void TryConsumePlacementTrigger_DiscardsTriggerPressedOverUI()
        {
            _sut.Tick(0f);
            _right.IsOverUI = true;
            _right.Press();

            Assert.IsFalse(_sut.TryConsumePlacementTrigger(out _));

            // UI から外れても、さっきのトリガーは残っていない。
            _right.IsOverUI = false;
            _sut.Tick(0.1f);

            Assert.IsFalse(_sut.TryConsumePlacementTrigger(out _), "UI 上の押下が遅れて配置されない");
            Assert.AreEqual(0, _right.RemainingTriggerCount);
        }

        /// <summary>UI 上でも、右手のトリガーは ActivePrimary から消費される（左手は配置に使わない）。</summary>
        [Test]
        public void TryConsumePlacementTrigger_IgnoresSecondaryTrigger()
        {
            _sut.Tick(0f);
            _left.Press();

            Assert.IsFalse(_sut.TryConsumePlacementTrigger(out _), "左手では配置しない");
            Assert.AreEqual(1, _left.RemainingTriggerCount, "左手のトリガーは消費しない（UI 用に残す）");
        }

        [Test]
        public void TryConsumePlacementTrigger_ReturnsFalse_WhenInputDisabled()
        {
            _sut.Tick(0f);
            _sut.SetInputEnabled(false);
            _sut.Tick(0.1f);
            _right.Press();

            Assert.IsFalse(_sut.TryConsumePlacementTrigger(out _));
        }

        // ------------------------------------------------------------------
        // TriggerLatch（消費セマンティクスの最小単位）
        // ------------------------------------------------------------------

        [Test]
        public void TriggerLatch_Consume_IsOnceOnly()
        {
            var latch = new TriggerLatch();

            Assert.IsFalse(latch.Consume(), "何も押していなければ false");

            latch.Set();
            Assert.IsTrue(latch.Consume());
            Assert.IsFalse(latch.Consume(), "2 回目は false");
        }

        [Test]
        public void TriggerLatch_Clear_DropsPendingTrigger()
        {
            var latch = new TriggerLatch();
            latch.Set();
            latch.Clear();

            Assert.IsFalse(latch.Consume(), "レイが無効になったら押下を捨てる");
        }
    }
}
