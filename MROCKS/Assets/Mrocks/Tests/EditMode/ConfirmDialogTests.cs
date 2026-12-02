namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.TestTools;
    using Mrocks.App.Localization;
    using Mrocks.App.UI;
    using Mrocks.Core.Session;

    /// <summary>
    /// 確認ダイアログ → 状態機械の振り分け（レビュー B-1 の回帰）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>何を固定するか:</b><c>ConfirmReason.ResetOrigin</c> の「実行」で
    /// <see cref="AppStateMachine.ApproveResetOrigin"/> が呼ばれ、
    /// <see cref="AppStateMachine.OriginResetApproved"/> が 1 回だけ発火すること。
    /// </para>
    /// <para>
    /// <b>なぜ必要か:</b>旧実装は「理由を問わず <c>ResolveConfirm(save: true, ...)</c>」だった。
    /// <c>ResetOrigin</c> では状態機械が警告して無視するため、<b>「実行」を押しても何も起きず
    /// ダイアログが開いたまま固まった</b>。テストが無かったので素通りした。
    /// </para>
    /// <para>
    /// <b><see cref="ConfirmDialogView"/> は状態機械を知らない。</b>このテストは
    /// 「View が出すイベント」と「対応表が返す決定」を別々に固定し、最後に
    /// <see cref="ConfirmDecisionApplier"/>（<c>AppRoot.ApplyConfirmDecision</c> が呼ぶ<b>本番と同じ実装</b>）で
    /// つないだ結果を検証する。<c>MonoBehaviour</c> の <c>AppRoot</c> を EditMode で動かすと
    /// <c>Awake</c> が不完全になるため、副作用の無い部分だけを切り出してある。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("State")]
    public sealed class ConfirmDialogTests
    {
        private AppStateMachine _machine;
        private int _approvedCount;

        [SetUp]
        public void SetUp()
        {
            // 端末言語（macOS の日本語設定など）で結果が変わらないよう英語へ固定する（設計 05 §9.2）。
            UiStrings.Language = UiLanguage.En;

            _machine = new AppStateMachine();
            _machine.NotifyInitialized(true);
            _machine.RequestNewWorld();

            _approvedCount = 0;
            _machine.OriginResetApproved += () => _approvedCount++;
        }

        [TearDown]
        public void TearDown()
        {
            UiStrings.Language = UiLanguage.En;
        }

        // ------------------------------------------------------------------
        // ConfirmResponsePlanner（対応表）
        // ------------------------------------------------------------------

        /// <summary>ResetOrigin の主ボタンは「原点再設定の承認」。</summary>
        [Test]
        public void Planner_ResetOrigin_Primary_ApprovesResetOrigin()
        {
            Assert.AreEqual(
                ConfirmDecisionKind.ApproveResetOrigin,
                ConfirmResponsePlanner.Resolve(ConfirmReason.ResetOrigin, ConfirmButton.Primary));
        }

        /// <summary>ResetOrigin では ResolveConfirm（保存 / 破棄）を使わない。</summary>
        [Test]
        public void Planner_ResetOrigin_NeverUsesResolveConfirm()
        {
            foreach (ConfirmButton button in new[]
                     { ConfirmButton.Primary, ConfirmButton.Secondary, ConfirmButton.Cancel })
            {
                ConfirmDecisionKind kind = ConfirmResponsePlanner.Resolve(ConfirmReason.ResetOrigin, button);

                Assert.AreNotEqual(ConfirmDecisionKind.SaveAndContinue, kind, $"button={button}");
                Assert.AreNotEqual(ConfirmDecisionKind.DiscardAndContinue, kind, $"button={button}");
            }
        }

        /// <summary>Leave / Quit は従来どおり保存 / 破棄。</summary>
        [Test]
        public void Planner_LeaveAndQuit_KeepSaveAndDiscard()
        {
            Assert.AreEqual(
                ConfirmDecisionKind.SaveAndContinue,
                ConfirmResponsePlanner.Resolve(ConfirmReason.LeaveWorldEditing, ConfirmButton.Primary));

            Assert.AreEqual(
                ConfirmDecisionKind.DiscardAndContinue,
                ConfirmResponsePlanner.Resolve(ConfirmReason.LeaveWorldEditing, ConfirmButton.Secondary));

            Assert.AreEqual(
                ConfirmDecisionKind.SaveAndContinue,
                ConfirmResponsePlanner.Resolve(ConfirmReason.QuitApplication, ConfirmButton.Primary));
        }

        /// <summary>キャンセルは理由を問わずキャンセル。</summary>
        [Test]
        public void Planner_Cancel_IsAlwaysCancel()
        {
            foreach (ConfirmReason reason in new[]
                     {
                         ConfirmReason.LeaveWorldEditing, ConfirmReason.QuitApplication,
                         ConfirmReason.ResetOrigin, ConfirmReason.RestoreAutosave,
                         ConfirmReason.AlignYaw
                     })
            {
                Assert.AreEqual(
                    ConfirmDecisionKind.Cancel,
                    ConfirmResponsePlanner.Resolve(reason, ConfirmButton.Cancel),
                    $"reason={reason}");
            }
        }

        // ------------------------------------------------------------------
        // ConfirmDecisionApplier（AppRoot と同じ振り分け = 本番経路）
        // ------------------------------------------------------------------

        /// <summary>
        /// 「再設定 → ダイアログの実行 → 承認が 1 回発火」。
        /// これが B-1 の回帰の本体。
        /// </summary>
        [Test]
        public void ResetOrigin_ApproveButton_FiresApprovedOnce()
        {
            _machine.RequestResetOrigin();
            Assert.AreEqual(ConfirmReason.ResetOrigin, _machine.Modal, "確認が開く");

            ConfirmDecisionApplier.Apply(_machine, ConfirmReason.ResetOrigin, ConfirmButton.Primary);

            Assert.IsFalse(_machine.IsConfirming, "ダイアログが閉じる（固まらない）");
            Assert.AreEqual(1, _approvedCount, "OriginResetApproved が 1 回");
            Assert.AreEqual(AppState.WorldEditing, _machine.State, "編集モードに留まる");
        }

        /// <summary>キャンセルでは承認されない。</summary>
        [Test]
        public void ResetOrigin_Cancel_DoesNotFireApproved()
        {
            _machine.RequestResetOrigin();

            ConfirmDecisionApplier.Apply(_machine, ConfirmReason.ResetOrigin, ConfirmButton.Cancel);

            Assert.IsFalse(_machine.IsConfirming);
            Assert.AreEqual(0, _approvedCount);
        }

        // ------------------------------------------------------------------
        // ConfirmDialogView（UI 側の配線）
        // ------------------------------------------------------------------

        /// <summary>
        /// <c>ConfirmDialogView</c> の主ボタンを実 UI 経由（<c>onClick</c>）で押すと
        /// <see cref="ConfirmDialogView.PrimaryRequested"/> が 1 回発火し、
        /// <see cref="ConfirmDialogView.Reason"/> が <c>ResetOrigin</c> になっている。
        /// </summary>
        /// <remarks>
        /// <b>ダイアログは状態機械を知らない。</b>「主ボタンが押された」ことだけを流し、
        /// 意味の解釈は呼び出し側（<c>AppRoot</c>）が <see cref="ConfirmResponsePlanner"/> で行う。
        /// この分離が B-1 の再発防止そのもの。
        /// </remarks>
        [Test]
        public void Dialog_PrimaryButton_RaisesPrimaryRequested_WithoutKnowingTheMachine()
        {
            var root = new GameObject("DialogTest");
            try
            {
                var dialog = root.AddComponent<ConfirmDialogView>();

                int primary = 0;
                dialog.PrimaryRequested += () => primary++;

                dialog.Show(ConfirmReason.ResetOrigin);

                Assert.AreEqual(
                    UiStrings.Get(UiStringId.Dialog_ResetOrigin_Primary),
                    dialog.PrimaryLabel,
                    "ResetOrigin の主ボタンは「実行」");
                Assert.AreEqual(ConfirmReason.ResetOrigin, dialog.Reason);

                dialog.InvokePrimary();

                Assert.AreEqual(1, primary, "PrimaryRequested が 1 回");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary><c>RestoreAutosave</c> は「復元する / 復元しない」の 2 択。</summary>
        [Test]
        public void Dialog_RestoreAutosave_ShowsRestoreLabels()
        {
            var root = new GameObject("DialogTest");
            try
            {
                var dialog = root.AddComponent<ConfirmDialogView>();
                dialog.Show(ConfirmReason.RestoreAutosave);

                Assert.AreEqual(UiStrings.Get(UiStringId.Dialog_RestoreAutosave_Primary), dialog.PrimaryLabel);
                Assert.IsTrue(dialog.IsSecondaryVisible, "「復元しない」を出す");
                StringAssert.Contains(
                    UiStrings.Get(UiStringId.Dialog_RestoreAutosave_Secondary),
                    dialog.MessageText,
                    "破棄されることを文言で伝える（無言で消さない）");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// <b><c>AlignYaw</c> は「実行 / キャンセル」の 2 択で、ブロックが回ることを文言で伝える。</b>
        /// </summary>
        /// <remarks>
        /// <b>「セル座標は変わりません」だけだと「何も動かない」と誤解される。</b>
        /// 実際には <c>Origin</c> からの距離に比例して動く（5m 先を 90° で約 7.07m）。
        /// 不変条件 I57。
        /// </remarks>
        [Test]
        public void Dialog_AlignYaw_ShowsExecuteWithNoSecondary()
        {
            var root = new GameObject("DialogTest");
            try
            {
                var dialog = root.AddComponent<ConfirmDialogView>();
                dialog.Show(ConfirmReason.AlignYaw);

                Assert.AreEqual(UiStrings.Get(UiStringId.Dialog_AlignYaw_Primary), dialog.PrimaryLabel);
                Assert.AreEqual(ConfirmReason.AlignYaw, dialog.Reason);
                Assert.IsFalse(dialog.IsSecondaryVisible, "「実行 / キャンセル」の 2 択");

                // 文言の一部ではなく、本文そのものを固定する（ja の編集でテストが壊れないように）。
                Assert.AreEqual(UiStrings.Get(UiStringId.Dialog_AlignYaw_Message), dialog.MessageText,
                    "データは変わらないが見た目は動くこと・取り消せないことを伝える（無言で動かさない）");

                int lines = dialog.MessageText.Split('\n').Length;
                Assert.LessOrEqual(lines, 3, "本文は 3 行以内（設計 05 §8.4）");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// <b>軸合わせのキャンセルでは承認が発火しない</b>（不変条件 I57）。
        /// </summary>
        [Test]
        public void AlignYaw_Cancel_DoesNotFireApproved()
        {
            int approved = 0;
            _machine.YawAlignApproved += () => approved++;

            _machine.RequestAlignYaw();
            Assert.AreEqual(ConfirmReason.AlignYaw, _machine.Modal, "確認が開く");

            ConfirmDecisionApplier.Apply(_machine, ConfirmReason.AlignYaw, ConfirmButton.Cancel);

            Assert.IsFalse(_machine.IsConfirming);
            Assert.AreEqual(0, approved, "キャンセルで yaw を変えない");
            Assert.AreEqual(AppState.WorldEditing, _machine.State, "編集モードに留まる");
        }

        /// <summary><see cref="AppStateMachine.ResolveConfirm"/> は <c>AlignYaw</c> でも拒否される。</summary>
        [Test]
        public void Machine_ResolveConfirm_OnAlignYaw_IsStillRejected()
        {
            _machine.RequestAlignYaw();

            LogAssert.Expect(LogType.Warning,
                new System.Text.RegularExpressions.Regex(
                    "\\[MROCKS\\] AppStateMachine: ResolveConfirm.*"));

            _machine.ResolveConfirm(save: true, discard: false);

            Assert.AreEqual(ConfirmReason.AlignYaw, _machine.Modal, "確認は開いたまま");
        }

        /// <summary>Leave の主ボタンは従来の文言のまま。</summary>
        [Test]
        public void Dialog_Leave_KeepsSaveLabel()
        {
            var root = new GameObject("DialogTest");
            try
            {
                var dialog = root.AddComponent<ConfirmDialogView>();
                dialog.Show(ConfirmReason.LeaveWorldEditing);

                Assert.AreEqual(UiStrings.Get(UiStringId.Dialog_Leave_Primary), dialog.PrimaryLabel);
                Assert.IsTrue(dialog.IsSecondaryVisible);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// <c>ResetOrigin</c> では <see cref="AppStateMachine.ResolveConfirm"/> が無視される（前提の確認）。
        /// だからこそ <see cref="ConfirmResponsePlanner"/> で振り分ける必要がある。
        /// </summary>
        [Test]
        public void Machine_ResolveConfirm_OnResetOrigin_IsStillRejected()
        {
            _machine.RequestResetOrigin();

            LogAssert.Expect(LogType.Warning,
                new System.Text.RegularExpressions.Regex(
                    "\\[MROCKS\\] AppStateMachine: ResolveConfirm.*"));

            _machine.ResolveConfirm(save: true, discard: false);

            Assert.AreEqual(ConfirmReason.ResetOrigin, _machine.Modal, "確認は開いたまま（旧実装の固まり）");
            Assert.AreEqual(0, _approvedCount);
        }
    }
}
