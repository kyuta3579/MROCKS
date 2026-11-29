namespace Mrocks.Tests.EditMode
{
    using System.Collections.Generic;
    using System.Text.RegularExpressions;
    using NUnit.Framework;
    using UnityEngine.TestTools;
    using Mrocks.Core.Session;

    /// <summary>
    /// 画面・モード遷移の状態機械。設計 01 §3.2 の遷移表を 1 行 1 テストで固定する。
    /// </summary>
    [TestFixture]
    [Category("State")]
    public sealed class AppStateMachineTests
    {
        /// <summary>遷移の記録（<c>from → to</c> を順に溜める）。</summary>
        private List<(AppState From, AppState To)> _transitions;

        private AppStateMachine _sut;

        [SetUp]
        public void SetUp()
        {
            _transitions = new List<(AppState, AppState)>();
            _sut = new AppStateMachine();
            _sut.StateChanged += (from, to) => _transitions.Add((from, to));
        }

        /// <summary>起動直後（<see cref="AppState.StartupMenu"/>）まで進めた状態機械。</summary>
        private AppStateMachine NewAtStartupMenu()
        {
            AppStateMachine machine = NewMachine();
            machine.NotifyInitialized(true);
            return machine;
        }

        private AppStateMachine NewMachine()
        {
            var machine = new AppStateMachine();
            machine.StateChanged += (from, to) => _transitions.Add((from, to));
            return machine;
        }

        /// <summary>編集モードまで進める（未保存の変更なし）。</summary>
        private AppStateMachine NewAtWorldEditing()
        {
            AppStateMachine machine = NewAtStartupMenu();
            machine.RequestNewWorld();
            return machine;
        }

        private void ExpectWarning(string methodName)
        {
            LogAssert.Expect(UnityEngine.LogType.Warning,
                new Regex("\\[MROCKS\\] AppStateMachine: " + methodName + ".*"));
        }

        // ------------------------------------------------------------------
        // Boot → StartupMenu
        // ------------------------------------------------------------------

        [Test]
        public void Boot_To_StartupMenu_WhenInitialized()
        {
            Assert.AreEqual(AppState.Boot, _sut.State, "初期状態は Boot");
            Assert.IsNull(_sut.Modal, "確認ダイアログは出ていない");

            _sut.NotifyInitialized(true);

            Assert.AreEqual(AppState.StartupMenu, _sut.State);
            Assert.AreEqual(1, _transitions.Count);
            Assert.AreEqual((AppState.Boot, AppState.StartupMenu), _transitions[0]);
        }

        [Test]
        public void Boot_StaysOnBoot_WhenInitializationFails()
        {
            _sut.NotifyInitialized(false);

            Assert.AreEqual(AppState.Boot, _sut.State, "失敗時は Boot に留まる（ループしない）");
            Assert.AreEqual(0, _transitions.Count, "遷移しない");
        }

        // ------------------------------------------------------------------
        // StartupMenu → WorldEditing / WorldLoading
        // ------------------------------------------------------------------

        [Test]
        public void NewWorld_GoesTo_WorldEditing_NotDirty()
        {
            AppStateMachine machine = NewAtStartupMenu();
            _transitions.Clear();

            machine.RequestNewWorld();

            Assert.AreEqual(AppState.WorldEditing, machine.State);
            Assert.IsNull(machine.Modal, "新規作成では確認ダイアログを出さない");
            Assert.AreEqual((AppState.StartupMenu, AppState.WorldEditing), _transitions[0]);

            // 「未保存でない」ので離脱はダイアログ無しで通る（遷移表 LeavePressed / IsDirty == false）。
            _transitions.Clear();
            machine.RequestLeaveWorld(isDirty: false);

            Assert.AreEqual(AppState.StartupMenu, machine.State);
            Assert.IsNull(machine.Modal);
            Assert.AreEqual(0, CountConfirmRequests(machine), "確認ダイアログは開かない");
        }

        [Test]
        public void LoadWorld_GoesTo_WorldLoading()
        {
            AppStateMachine machine = NewAtStartupMenu();
            _transitions.Clear();

            machine.RequestLoadWorld("w-20261128-000000");

            Assert.AreEqual(AppState.WorldLoading, machine.State);
            Assert.AreEqual("w-20261128-000000", machine.RequestedWorldId);
            Assert.AreEqual((AppState.StartupMenu, AppState.WorldLoading), _transitions[0]);
        }

        [Test]
        public void LoadFinished_Success_GoesTo_WorldEditing()
        {
            AppStateMachine machine = NewAtStartupMenu();
            machine.RequestLoadWorld("w-20261128-000000");
            _transitions.Clear();

            machine.NotifyLoadFinished(true);

            Assert.AreEqual(AppState.WorldEditing, machine.State);
            Assert.AreEqual((AppState.WorldLoading, AppState.WorldEditing), _transitions[0]);
        }

        [Test]
        public void LoadFinished_Failure_ReturnsTo_StartupMenu()
        {
            AppStateMachine machine = NewAtStartupMenu();
            machine.RequestLoadWorld("w-20261128-000000");
            _transitions.Clear();

            machine.NotifyLoadFinished(false);

            Assert.AreEqual(AppState.StartupMenu, machine.State, "読込失敗は起動メニューへ戻る");
            Assert.IsNull(machine.RequestedWorldId, "失敗した要求は捨てる");
            Assert.AreEqual((AppState.WorldLoading, AppState.StartupMenu), _transitions[0]);
        }

        // ------------------------------------------------------------------
        // 離脱（LeavePressed）
        // ------------------------------------------------------------------

        [Test]
        public void Leave_WhenClean_GoesTo_StartupMenu_WithoutDialog()
        {
            AppStateMachine machine = NewAtWorldEditing();
            int confirmRequests = 0;
            machine.ConfirmRequested += _ => confirmRequests++;

            machine.RequestLeaveWorld(isDirty: false);

            Assert.AreEqual(AppState.StartupMenu, machine.State);
            Assert.IsFalse(machine.IsConfirming, "警告は出さない");
            Assert.AreEqual(0, confirmRequests);
        }

        [Test]
        public void Leave_WhenDirty_OpensConfirmDialog()
        {
            AppStateMachine machine = NewAtWorldEditing();
            ConfirmReason? requested = null;
            machine.ConfirmRequested += reason => requested = reason;

            machine.RequestLeaveWorld(isDirty: true);

            Assert.AreEqual(ConfirmReason.LeaveWorldEditing, machine.Modal, "未保存なら警告を出す");
            Assert.AreEqual(ConfirmReason.LeaveWorldEditing, requested);
            Assert.AreEqual(AppState.WorldEditing, machine.State, "背面の状態は保持する（オーバーレイ）");
            Assert.AreEqual(PendingAction.None, machine.Pending, "回答待ちの間は遷移先未確定");
        }

        // ------------------------------------------------------------------
        // 終了（QuitPressed）
        // ------------------------------------------------------------------

        [Test]
        public void Quit_WhenDirty_OpensConfirmDialog()
        {
            AppStateMachine machine = NewAtWorldEditing();
            ConfirmReason? requested = null;
            machine.ConfirmRequested += reason => requested = reason;

            machine.RequestQuit(isDirty: true);

            Assert.AreEqual(ConfirmReason.QuitApplication, machine.Modal);
            Assert.AreEqual(ConfirmReason.QuitApplication, requested);
            Assert.AreEqual(AppState.WorldEditing, machine.State);
            Assert.AreEqual(PendingAction.None, machine.Pending);
        }

        [Test]
        public void Quit_WhenClean_GoesTo_Quitting_AndRequestsQuit()
        {
            AppStateMachine machine = NewAtWorldEditing();
            int quitRequests = 0;
            machine.QuitRequested += () => quitRequests++;
            _transitions.Clear();

            machine.RequestQuit(isDirty: false);

            Assert.AreEqual(AppState.Quitting, machine.State);
            Assert.AreEqual(1, quitRequests);
            Assert.AreEqual((AppState.WorldEditing, AppState.Quitting), _transitions[0]);
        }

        /// <summary>I13: 確認ダイアログ表示中の QuitPressed は無視する。</summary>
        [Test]
        public void RequestQuit_WhileConfirming_IsIgnored()
        {
            AppStateMachine machine = NewAtWorldEditing();
            machine.RequestQuit(isDirty: true);
            Assert.AreEqual(ConfirmReason.QuitApplication, machine.Modal);

            int quitRequests = 0;
            machine.QuitRequested += () => quitRequests++;

            ExpectWarning(nameof(AppStateMachine.RequestQuit));
            machine.RequestQuit(isDirty: true);

            Assert.AreEqual(ConfirmReason.QuitApplication, machine.Modal, "回答待ちのまま");
            Assert.AreEqual(AppState.WorldEditing, machine.State);
            Assert.AreEqual(0, quitRequests, "終了しない");
        }

        /// <summary>確認ダイアログ表示中の LeavePressed も無視する（遷移表の Confirming 行）。</summary>
        [Test]
        public void RequestLeaveWorld_WhileConfirming_IsIgnored()
        {
            AppStateMachine machine = NewAtWorldEditing();
            machine.RequestQuit(isDirty: true);
            Assert.AreEqual(ConfirmReason.QuitApplication, machine.Modal);

            ExpectWarning(nameof(AppStateMachine.RequestLeaveWorld));
            machine.RequestLeaveWorld(isDirty: false);

            Assert.AreEqual(ConfirmReason.QuitApplication, machine.Modal, "別の確認に差し替わらない");
            Assert.AreEqual(AppState.WorldEditing, machine.State, "離脱しない");
        }

        // ------------------------------------------------------------------
        // 確認ダイアログの回答
        // ------------------------------------------------------------------

        [Test]
        public void Confirm_SaveAndContinue_SavesThenLeaves()
        {
            AppStateMachine machine = NewAtWorldEditing();
            machine.RequestLeaveWorld(isDirty: true);
            _transitions.Clear();

            int closed = 0;
            int discardApproved = 0;
            machine.ConfirmClosed += () => closed++;
            machine.DiscardApproved += () => discardApproved++;

            machine.ResolveConfirm(save: true, discard: false);

            Assert.IsFalse(machine.IsConfirming, "ダイアログは閉じる");
            Assert.AreEqual(PendingAction.GoToStartupMenu, machine.Pending, "遷移先を保持する");
            Assert.AreEqual(AppState.Saving, machine.State, "まず保存に入る");
            Assert.AreEqual((AppState.WorldEditing, AppState.Saving), _transitions[0]);
            Assert.AreEqual(1, closed);
            Assert.AreEqual(0, discardApproved, "保存するので破棄はしない");

            machine.NotifySaveFinished(true);

            Assert.AreEqual(AppState.StartupMenu, machine.State, "保存後に元の遷移先へ進む");
            Assert.AreEqual(PendingAction.None, machine.Pending, "遷移先は消費済み");
            Assert.AreEqual((AppState.Saving, AppState.StartupMenu), _transitions[1]);
        }

        [Test]
        public void Confirm_SaveAndContinue_Quit_GoesToQuitting_AfterSave()
        {
            AppStateMachine machine = NewAtWorldEditing();
            machine.RequestQuit(isDirty: true);

            int quitRequests = 0;
            machine.QuitRequested += () => quitRequests++;

            machine.ResolveConfirm(save: true, discard: false);
            Assert.AreEqual(AppState.Saving, machine.State);

            machine.NotifySaveFinished(true);

            Assert.AreEqual(AppState.Quitting, machine.State);
            Assert.AreEqual(1, quitRequests);
            Assert.AreEqual(PendingAction.None, machine.Pending);
        }

        [Test]
        public void Confirm_SaveFailure_StaysInWorldEditing_AndDropsPending()
        {
            AppStateMachine machine = NewAtWorldEditing();
            machine.RequestLeaveWorld(isDirty: true);
            machine.ResolveConfirm(save: true, discard: false);

            machine.NotifySaveFinished(false);

            Assert.AreEqual(AppState.WorldEditing, machine.State, "保存に失敗したら離脱しない");
            Assert.AreEqual(PendingAction.None, machine.Pending, "要求された遷移を捨てる");
        }

        [Test]
        public void Confirm_DiscardAndContinue_DoesNotSave()
        {
            AppStateMachine machine = NewAtWorldEditing();
            machine.RequestLeaveWorld(isDirty: true);
            _transitions.Clear();

            int discardApproved = 0;
            machine.DiscardApproved += () => discardApproved++;

            machine.ResolveConfirm(save: false, discard: true);

            Assert.IsFalse(machine.IsConfirming);
            Assert.AreEqual(1, discardApproved, "変更の破棄を通知する");
            Assert.AreEqual(AppState.StartupMenu, machine.State);
            Assert.AreEqual(1, _transitions.Count, "Saving を経由しない");
            Assert.AreEqual((AppState.WorldEditing, AppState.StartupMenu), _transitions[0]);
        }

        [Test]
        public void Confirm_DiscardAndContinue_Quit()
        {
            AppStateMachine machine = NewAtWorldEditing();
            machine.RequestQuit(isDirty: true);

            int quitRequests = 0;
            machine.QuitRequested += () => quitRequests++;

            machine.ResolveConfirm(save: false, discard: true);

            Assert.AreEqual(AppState.Quitting, machine.State);
            Assert.AreEqual(1, quitRequests);
        }

        [Test]
        public void Confirm_Cancel_ReturnsToPreviousState()
        {
            AppStateMachine machine = NewAtWorldEditing();
            machine.RequestLeaveWorld(isDirty: true);

            int closed = 0;
            machine.ConfirmClosed += () => closed++;
            _transitions.Clear();

            machine.CancelConfirm();

            Assert.IsFalse(machine.IsConfirming);
            Assert.IsNull(machine.Modal);
            Assert.AreEqual(AppState.WorldEditing, machine.State, "元の状態へ戻る");
            Assert.AreEqual(PendingAction.None, machine.Pending);
            Assert.AreEqual(1, closed);
            Assert.AreEqual(0, _transitions.Count, "状態は変わらない");
        }

        /// <summary><c>save == false &amp;&amp; discard == false</c> は Cancel と同じ。</summary>
        [Test]
        public void Confirm_NeitherSaveNorDiscard_IsCancel()
        {
            AppStateMachine machine = NewAtWorldEditing();
            machine.RequestLeaveWorld(isDirty: true);

            int discardApproved = 0;
            machine.DiscardApproved += () => discardApproved++;

            machine.ResolveConfirm(save: false, discard: false);

            Assert.IsFalse(machine.IsConfirming);
            Assert.AreEqual(AppState.WorldEditing, machine.State);
            Assert.AreEqual(PendingAction.None, machine.Pending);
            Assert.AreEqual(0, discardApproved);
        }

        [Test]
        public void Quit_FromStartupMenu_GoesTo_Quitting()
        {
            // 遷移表 3.2 の「起動ウィンドウの終了」。未保存の変更は存在しないので確認を挟まない。
            AppStateMachine machine = NewAtStartupMenu();

            int quitRequests = 0;
            machine.QuitRequested += () => quitRequests++;
            _transitions.Clear();

            machine.RequestQuit(isDirty: false);

            Assert.AreEqual(AppState.Quitting, machine.State);
            Assert.AreEqual(1, quitRequests);
            Assert.IsFalse(machine.IsConfirming, "起動メニューからは警告しない");
            Assert.AreEqual((AppState.StartupMenu, AppState.Quitting), _transitions[0]);
        }

        /// <summary>
        /// 遷移表 3.2 の「LoadWorldPressed / ファイル無し・破損 → StartupMenu に留まりエラー表示」。
        /// ファイルの存在確認は呼び出し側（App）の guard なので、状態機械は失敗通知で同じ状態へ戻る。
        /// </summary>
        [Test]
        public void LoadWorld_Failure_StaysInStartupMenu()
        {
            AppStateMachine machine = NewAtStartupMenu();

            // guard 失敗 = RequestLoadWorld を呼ばず、その場に留まる。
            Assert.AreEqual(AppState.StartupMenu, machine.State);
            Assert.IsNull(machine.RequestedWorldId);

            // あるいは読み込みに入ってから失敗する経路でも StartupMenu に戻る。
            _transitions.Clear();
            machine.RequestLoadWorld("w-broken");
            machine.NotifyLoadFinished(false);

            Assert.AreEqual(AppState.StartupMenu, machine.State);
            Assert.AreEqual(2, _transitions.Count, "StartupMenu → WorldLoading → StartupMenu の往復");
            Assert.AreEqual((AppState.StartupMenu, AppState.WorldLoading), _transitions[0]);
            Assert.AreEqual((AppState.WorldLoading, AppState.StartupMenu), _transitions[1]);
        }

        /// <summary>
        /// 遷移表 3.2 の「SavePressed → Saving → 成功/失敗 → WorldEditing」。両方の結果で編集モードへ戻る。
        /// </summary>
        [Test]
        public void Saving_ReturnsToWorldEditing_OnBothResults()
        {
            AppStateMachine machine = NewAtWorldEditing();

            machine.RequestSave();
            machine.NotifySaveFinished(true);
            Assert.AreEqual(AppState.WorldEditing, machine.State, "成功");

            machine.RequestSave();
            machine.NotifySaveFinished(false);
            Assert.AreEqual(AppState.WorldEditing, machine.State, "失敗しても編集モードへ戻る");
        }

        // ------------------------------------------------------------------
        // 保存（SavePressed）
        // ------------------------------------------------------------------

        [Test]
        public void Save_GoesTo_Saving_ThenBackTo_WorldEditing()
        {
            AppStateMachine machine = NewAtWorldEditing();
            _transitions.Clear();

            machine.RequestSave();
            Assert.AreEqual(AppState.Saving, machine.State);

            machine.NotifySaveFinished(true);

            Assert.AreEqual(AppState.WorldEditing, machine.State);
            Assert.AreEqual((AppState.WorldEditing, AppState.Saving), _transitions[0]);
            Assert.AreEqual((AppState.Saving, AppState.WorldEditing), _transitions[1]);
            Assert.AreEqual(PendingAction.None, machine.Pending);
        }

        [Test]
        public void SaveFailure_ReturnsToWorldEditing()
        {
            AppStateMachine machine = NewAtWorldEditing();
            machine.RequestSave();

            machine.NotifySaveFinished(false);

            Assert.AreEqual(AppState.WorldEditing, machine.State);
        }

        // ------------------------------------------------------------------
        // 原点再設定
        // ------------------------------------------------------------------

        [Test]
        public void ResetOrigin_OpensConfirm_ThenAppliesOnApprove()
        {
            AppStateMachine machine = NewAtWorldEditing();
            ConfirmReason? requested = null;
            machine.ConfirmRequested += reason => requested = reason;

            machine.RequestResetOrigin();

            Assert.AreEqual(ConfirmReason.ResetOrigin, machine.Modal);
            Assert.AreEqual(ConfirmReason.ResetOrigin, requested);
            Assert.AreEqual(AppState.WorldEditing, machine.State, "背面の状態は保持");

            int approved = 0;
            machine.OriginResetApproved += () => approved++;

            machine.ApproveResetOrigin();

            Assert.IsFalse(machine.IsConfirming);
            Assert.AreEqual(1, approved, "原点再設定を通知する（再配置は購読側）");
            Assert.AreEqual(AppState.WorldEditing, machine.State, "編集モードに留まる");
        }

        [Test]
        public void ResetOrigin_Cancel_DoesNotApply()
        {
            AppStateMachine machine = NewAtWorldEditing();
            machine.RequestResetOrigin();

            int approved = 0;
            machine.OriginResetApproved += () => approved++;

            machine.CancelConfirm();

            Assert.IsFalse(machine.IsConfirming);
            Assert.AreEqual(0, approved);
            Assert.AreEqual(AppState.WorldEditing, machine.State);
        }

        [Test]
        public void ResolveConfirm_OnResetOrigin_IsIgnored()
        {
            AppStateMachine machine = NewAtWorldEditing();
            machine.RequestResetOrigin();

            ExpectWarning(nameof(AppStateMachine.ResolveConfirm));
            machine.ResolveConfirm(save: true, discard: false);

            Assert.AreEqual(ConfirmReason.ResetOrigin, machine.Modal, "確認は開いたまま");
            Assert.AreEqual(AppState.WorldEditing, machine.State);
        }

        [Test]
        public void ApproveResetOrigin_WithoutDialog_IsIgnored()
        {
            AppStateMachine machine = NewAtWorldEditing();

            int approved = 0;
            machine.OriginResetApproved += () => approved++;

            ExpectWarning(nameof(AppStateMachine.ApproveResetOrigin));
            machine.ApproveResetOrigin();

            Assert.AreEqual(0, approved);
        }

        // ------------------------------------------------------------------
        // 不正な遷移は例外を投げず無視する
        // ------------------------------------------------------------------

        [Test]
        public void InvalidTransition_IsIgnored_WithoutThrowing()
        {
            ExpectWarning(nameof(AppStateMachine.RequestSave));
            Assert.DoesNotThrow(() => _sut.RequestSave());

            Assert.AreEqual(AppState.Boot, _sut.State, "Boot では保存できない");
            Assert.AreEqual(0, _transitions.Count);
        }

        [Test]
        public void InvalidTransition_NewWorldOutsideStartupMenu_IsIgnored()
        {
            AppStateMachine machine = NewAtWorldEditing();

            ExpectWarning(nameof(AppStateMachine.RequestNewWorld));
            machine.RequestNewWorld();

            Assert.AreEqual(AppState.WorldEditing, machine.State);
        }

        [Test]
        public void InvalidTransition_NotifySaveFinished_OutsideSaving_IsIgnored()
        {
            AppStateMachine machine = NewAtWorldEditing();

            ExpectWarning(nameof(AppStateMachine.NotifySaveFinished));
            machine.NotifySaveFinished(true);

            Assert.AreEqual(AppState.WorldEditing, machine.State);
        }

        [Test]
        public void InvalidTransition_NotifyLoadFinished_OutsideWorldLoading_IsIgnored()
        {
            AppStateMachine machine = NewAtStartupMenu();

            ExpectWarning(nameof(AppStateMachine.NotifyLoadFinished));
            machine.NotifyLoadFinished(true);

            Assert.AreEqual(AppState.StartupMenu, machine.State);
        }

        [Test]
        public void RequestLoadWorld_WithEmptyId_IsIgnored()
        {
            AppStateMachine machine = NewAtStartupMenu();

            ExpectWarning(nameof(AppStateMachine.RequestLoadWorld));
            machine.RequestLoadWorld(string.Empty);

            Assert.AreEqual(AppState.StartupMenu, machine.State);
        }

        [Test]
        public void RequestQuit_FromBoot_IsIgnored()
        {
            ExpectWarning(nameof(AppStateMachine.RequestQuit));
            _sut.RequestQuit(isDirty: false);

            Assert.AreEqual(AppState.Boot, _sut.State);
        }

        [Test]
        public void CancelConfirm_WithoutDialog_IsIgnored()
        {
            ExpectWarning(nameof(AppStateMachine.CancelConfirm));
            Assert.DoesNotThrow(() => _sut.CancelConfirm());

            Assert.AreEqual(AppState.Boot, _sut.State);
        }

        /// <summary>UI の二度押しで保存が二重に走らないこと（Saving 中の SavePressed は無視）。</summary>
        [Test]
        public void RequestSave_WhileSaving_IsIgnored()
        {
            AppStateMachine machine = NewAtWorldEditing();
            machine.RequestSave();

            ExpectWarning(nameof(AppStateMachine.RequestSave));
            machine.RequestSave();

            Assert.AreEqual(AppState.Saving, machine.State);
        }

        // ------------------------------------------------------------------
        // 補助
        // ------------------------------------------------------------------

        private static int CountConfirmRequests(AppStateMachine machine)
        {
            int count = 0;
            machine.ConfirmRequested += _ => count++;
            return count;
        }
    }
}
