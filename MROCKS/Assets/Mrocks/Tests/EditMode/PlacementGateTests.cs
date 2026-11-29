namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using Mrocks.App.Lifecycle;
    using Mrocks.Core.Session;

    /// <summary>
    /// 入力フォーカスと配置許可の関係（レビュー N-1 の回帰）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>壊れていた挙動:</b><c>InputFocusGate.SetGateOpen(true)</c> が無条件に
    /// <c>BlockPlacementController.IsEnabled = true</c> にしていた。起動メニューで
    /// Universal Menu を開いて閉じる（フォーカスが往復する）だけで配置が有効になり、
    /// <b>背後でブロックが置けた</b>。
    /// </para>
    /// <para>
    /// <b>なぜ純ロジックで固定するか:</b><see cref="InputFocusGate"/> は <c>MonoBehaviour</c> で、
    /// EditMode ではフォーカスイベントが来ない。判定は
    /// <see cref="PlacementGate.ShouldEnablePlacement"/> に切り出してあるので、
    /// 状態 × モーダル × ゲートの全組み合わせをここで固定できる。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Lifecycle")]
    public sealed class PlacementGateTests
    {
        /// <summary>編集モード + ゲート開でだけ配置を許可する。</summary>
        [Test]
        public void AllowsPlacement_OnlyInWorldEditing_WithGateOpen()
        {
            Assert.IsTrue(PlacementGate.ShouldEnablePlacement(
                AppState.WorldEditing, isConfirming: false, isGateOpen: true));
        }

        /// <summary>
        /// <b>起動メニューでフォーカスが戻っても配置しない</b>（N-1 の本体）。
        /// </summary>
        [Test]
        public void StartupMenu_WithGateOpen_DoesNotAllowPlacement()
        {
            Assert.IsFalse(PlacementGate.ShouldEnablePlacement(
                AppState.StartupMenu, isConfirming: false, isGateOpen: true),
                "起動メニューで Universal Menu を閉じても配置できてはいけない");
        }

        /// <summary>確認ダイアログ表示中は編集モードでも配置しない。</summary>
        [Test]
        public void Confirming_BlocksPlacement_EvenInWorldEditing()
        {
            Assert.IsFalse(PlacementGate.ShouldEnablePlacement(
                AppState.WorldEditing, isConfirming: true, isGateOpen: true),
                "ダイアログの背後でブロックが置けてはいけない");
        }

        /// <summary>ゲートが閉じていれば配置しない（従来どおり）。</summary>
        [Test]
        public void GateClosed_BlocksPlacement_EvenInWorldEditing()
        {
            Assert.IsFalse(PlacementGate.ShouldEnablePlacement(
                AppState.WorldEditing, isConfirming: false, isGateOpen: false));
        }

        /// <summary>保存中 / 起動直後 / 終了中は配置しない。</summary>
        [Test]
        public void NonEditingStates_BlockPlacement()
        {
            foreach (AppState state in new[]
                     { AppState.Boot, AppState.WorldLoading, AppState.Saving, AppState.Quitting })
            {
                Assert.IsFalse(PlacementGate.ShouldEnablePlacement(
                    state, isConfirming: false, isGateOpen: true), $"{state} では配置しない");
            }
        }

        /// <summary>全組み合わせを表で確認する（ゲート閉は常に false）。</summary>
        [Test]
        public void GateClosed_IsAlwaysFalse_RegardlessOfState()
        {
            foreach (AppState state in System.Enum.GetValues(typeof(AppState)))
            {
                Assert.IsFalse(PlacementGate.ShouldEnablePlacement(
                    state, isConfirming: false, isGateOpen: false), $"{state}");
                Assert.IsFalse(PlacementGate.ShouldEnablePlacement(
                    state, isConfirming: true, isGateOpen: false), $"{state} + モーダル");
            }
        }
    }
}
