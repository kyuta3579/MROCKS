namespace Mrocks.Tests.EditMode
{
    using System;
    using System.Collections.Generic;
    using NUnit.Framework;
    using Mrocks.App.UI;
    using Mrocks.Core.Session;

    /// <summary>
    /// 「確認理由 × 押されたボタン」の対応表と、その適用（レビュー指摘 FIX-B）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>何を固定するか:</b>
    /// </para>
    /// <list type="number">
    /// <item><description>全 <see cref="ConfirmReason"/> × 全 <see cref="ConfirmButton"/> の組み合わせの決定</description></item>
    /// <item><description><see cref="ConfirmReason.RestoreAutosave"/> の UI → 状態機械の経路
    /// （<see cref="ConfirmDecisionApplier"/> 経由）で承認 / 拒否が 1 回ずつ発火すること</description></item>
    /// <item><description>「新しい理由 / 決定が黙って既定値に落ちない」こと（対応表の網羅）</description></item>
    /// </list>
    /// <para>
    /// <b>なぜ必要か:</b><see cref="Mrocks.Tests.EditMode.AutosaveRestoreTests"/> は
    /// <c>ApproveRestoreAutosave</c> を直接呼ぶので、<b>本番経路（Applier）を通らない</b>。
    /// B-1（原点再設定の「実行」が UI から実行できない）は、まさにこの層の空白で入った。
    /// <see cref="ConfirmDialogView"/> が押されたボタンを流し、
    /// <see cref="ConfirmResponsePlanner"/> が決定を返し、
    /// <see cref="ConfirmDecisionApplier"/> が状態機械を叩く —— この 3 段をつないで固定する。
    /// </para>
    /// <para>
    /// <b>enum を増やしたとき:</b><c>MROCKS.App</c> asmdef の <c>csc.rsp</c> が
    /// CS8509 をエラーへ昇格しているので、対応表を書き忘れると<b>コンパイルが通らない</b>。
    /// このテストはその保険の 2 段目（実行時の決定値の固定）を担う。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("State")]
    public sealed class ConfirmResponseMatrixTests
    {
        /// <summary>全 <see cref="ConfirmReason"/>。増やしたらここも足す（テスト側の取りこぼし検出）。</summary>
        private static readonly ConfirmReason[] AllReasons =
        {
            ConfirmReason.LeaveWorldEditing,
            ConfirmReason.QuitApplication,
            ConfirmReason.ResetOrigin,
            ConfirmReason.RestoreAutosave,
            ConfirmReason.AlignYaw
        };

        /// <summary>全 <see cref="ConfirmButton"/>。</summary>
        private static readonly ConfirmButton[] AllButtons =
        {
            ConfirmButton.Primary,
            ConfirmButton.Secondary,
            ConfirmButton.Cancel
        };

        // ------------------------------------------------------------------
        // 対応表の網羅（FIX-B 後半）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>enum に値が増えていないこと。</b>増えたらこのテストが落ちるので、
        /// 「対応表に足したか」を人の記憶に頼らず確認できる。
        /// </summary>
        /// <remarks>
        /// <c>MROCKS.App</c> asmdef の CS8509 昇格でコンパイルは止まるが、
        /// <b>テスト側の期待値（下の表）</b>は自動では増えない。件数を固定しておく。
        /// </remarks>
        [Test]
        public void EnumCounts_MatchTheExpectedTable()
        {
            Assert.AreEqual(5, Enum.GetValues(typeof(ConfirmReason)).Length,
                "ConfirmReason が増えました。ConfirmResponsePlanner.Resolve / ConfirmDialogView の" +
                "文言・ボタン構成・この表へ追加してください。");

            Assert.AreEqual(3, Enum.GetValues(typeof(ConfirmButton)).Length);

            Assert.AreEqual(8, Enum.GetValues(typeof(ConfirmDecisionKind)).Length,
                "ConfirmDecisionKind が増えました。ConfirmDecisionApplier.Execute へ追加してください。");
        }

        /// <summary>
        /// <b>全 4 理由 × 全 3 ボタン = 12 通りの決定を 1 つの表で固定する。</b>
        /// </summary>
        [Test]
        public void Planner_Resolve_CoversEveryReasonAndButton()
        {
            // 行 = ConfirmReason、列 = Primary / Secondary / Cancel。
            var expected = new Dictionary<ConfirmReason, ConfirmDecisionKind[]>
            {
                [ConfirmReason.LeaveWorldEditing] = new[]
                {
                    ConfirmDecisionKind.SaveAndContinue,
                    ConfirmDecisionKind.DiscardAndContinue,
                    ConfirmDecisionKind.Cancel
                },
                [ConfirmReason.QuitApplication] = new[]
                {
                    ConfirmDecisionKind.SaveAndContinue,
                    ConfirmDecisionKind.DiscardAndContinue,
                    ConfirmDecisionKind.Cancel
                },
                [ConfirmReason.ResetOrigin] = new[]
                {
                    ConfirmDecisionKind.ApproveResetOrigin,
                    // 副ボタンは出さないが、出ても承認しない。
                    ConfirmDecisionKind.None,
                    ConfirmDecisionKind.Cancel
                },
                [ConfirmReason.AlignYaw] = new[]
                {
                    ConfirmDecisionKind.ApproveAlignYaw,
                    // 副ボタンは出さないが、出ても承認しない（不変条件 I57）。
                    ConfirmDecisionKind.None,
                    ConfirmDecisionKind.Cancel
                },
                [ConfirmReason.RestoreAutosave] = new[]
                {
                    ConfirmDecisionKind.ApproveRestoreAutosave,
                    ConfirmDecisionKind.DeclineRestoreAutosave,
                    ConfirmDecisionKind.Cancel
                }
            };

            Assert.AreEqual(AllReasons.Length, expected.Count, "表に全理由があること");

            foreach (ConfirmReason reason in AllReasons)
            {
                Assert.IsTrue(expected.ContainsKey(reason), $"reason={reason} が表にありません");

                for (int i = 0; i < AllButtons.Length; i++)
                {
                    ConfirmButton button = AllButtons[i];

                    Assert.AreEqual(
                        expected[reason][i],
                        ConfirmResponsePlanner.Resolve(reason, button),
                        $"reason={reason} button={button}");
                }
            }
        }

        /// <summary>
        /// <b>キャンセルは理由を問わずキャンセル。</b>
        /// ダイアログが閉じない事故（B-1 の症状）を防ぐ。
        /// </summary>
        [Test]
        public void Planner_Cancel_NeverResolvesAsSaveOrDiscard()
        {
            foreach (ConfirmReason reason in AllReasons)
            {
                ConfirmDecisionKind kind = ConfirmResponsePlanner.Resolve(reason, ConfirmButton.Cancel);

                Assert.AreEqual(ConfirmDecisionKind.Cancel, kind, $"reason={reason}");
            }
        }

        /// <summary>
        /// <b><see cref="ConfirmReason.ResetOrigin"/> / <see cref="ConfirmReason.RestoreAutosave"/> /
        /// <see cref="ConfirmReason.AlignYaw"/> は保存 / 破棄に落ちない。</b>
        /// </summary>
        /// <remarks>
        /// どれも「保存」の概念が無い。ここが <c>SaveAndContinue</c> になった瞬間、
        /// 状態機械が <c>Warn</c> を出して無視し、ダイアログが開いたまま固まる（B-1 そのもの）。
        /// </remarks>
        [Test]
        public void Planner_NonSaveReasons_NeverUseSaveOrDiscard()
        {
            var nonSaveReasons = new[]
            {
                ConfirmReason.ResetOrigin,
                ConfirmReason.RestoreAutosave,
                ConfirmReason.AlignYaw
            };

            foreach (ConfirmReason reason in nonSaveReasons)
            {
                foreach (ConfirmButton button in AllButtons)
                {
                    ConfirmDecisionKind kind = ConfirmResponsePlanner.Resolve(reason, button);

                    Assert.AreNotEqual(ConfirmDecisionKind.SaveAndContinue, kind,
                        $"reason={reason} button={button}");
                    Assert.AreNotEqual(ConfirmDecisionKind.DiscardAndContinue, kind,
                        $"reason={reason} button={button}");
                }
            }
        }

        // ------------------------------------------------------------------
        // RestoreAutosave の Applier 経由（FIX-B 前半）
        // ------------------------------------------------------------------

        private AppStateMachine _machine;
        private readonly List<string> _approved = new List<string>();
        private readonly List<string> _declined = new List<string>();

        [SetUp]
        public void SetUp()
        {
            _machine = new AppStateMachine();
            _machine.NotifyInitialized(true);

            _approved.Clear();
            _declined.Clear();

            _machine.RestoreAutosaveApproved += id => _approved.Add(id);
            _machine.RestoreAutosaveDeclined += id => _declined.Add(id);
        }

        /// <summary>
        /// <b>「復元する」→ <c>RestoreAutosaveApproved</c> が 1 回だけ発火する。</b>
        /// </summary>
        /// <remarks>
        /// <b>本番経路で通す。</b><c>AppRoot.ApplyConfirmDecision</c> が呼ぶのと同じ
        /// <see cref="ConfirmDecisionApplier.Apply"/> を使う。状態機械の承認メソッドを
        /// 直接叩くと、対応表の誤り（B-1 の型の事故）を検出できない。
        /// </remarks>
        [Test]
        public void RestoreAutosave_PrimaryViaApplier_ApprovesOnce()
        {
            Assert.IsTrue(_machine.RequestRestoreAutosave("w-1"), "確認が開く");
            Assert.AreEqual(ConfirmReason.RestoreAutosave, _machine.Modal);

            ConfirmDecisionKind kind =
                ConfirmDecisionApplier.Apply(_machine, ConfirmReason.RestoreAutosave, ConfirmButton.Primary);

            Assert.AreEqual(ConfirmDecisionKind.ApproveRestoreAutosave, kind);
            Assert.AreEqual(1, _approved.Count, "RestoreAutosaveApproved が 1 回だけ");
            Assert.AreEqual("w-1", _approved[0], "対象 ID が渡る");
            Assert.AreEqual(0, _declined.Count);

            Assert.IsFalse(_machine.IsConfirming, "ダイアログが閉じる（固まらない）");
            Assert.IsNull(_machine.PendingAutosaveWorldId, "対象 ID は消費される");
            Assert.AreEqual(AppState.StartupMenu, _machine.State, "状態は背面（起動メニュー）のまま");
        }

        /// <summary>
        /// <b>「復元しない」→ <c>RestoreAutosaveDeclined</c> が 1 回だけ発火する。</b>
        /// </summary>
        /// <remarks>
        /// <b>キャンセルにしない。</b>「復元しない」はファイルを消す意思表示なので、
        /// 何もしないキャンセルとは別物（対応表のコメント参照）。
        /// </remarks>
        [Test]
        public void RestoreAutosave_SecondaryViaApplier_DeclinesOnce()
        {
            Assert.IsTrue(_machine.RequestRestoreAutosave("w-2"));

            ConfirmDecisionKind kind =
                ConfirmDecisionApplier.Apply(_machine, ConfirmReason.RestoreAutosave, ConfirmButton.Secondary);

            Assert.AreEqual(ConfirmDecisionKind.DeclineRestoreAutosave, kind);
            Assert.AreEqual(1, _declined.Count, "RestoreAutosaveDeclined が 1 回だけ");
            Assert.AreEqual("w-2", _declined[0]);
            Assert.AreEqual(0, _approved.Count, "承認は発火しない");

            Assert.IsFalse(_machine.IsConfirming);
            Assert.AreEqual(AppState.StartupMenu, _machine.State);
        }

        /// <summary>
        /// <b>キャンセルはどちらのイベントも発火しない（＝ファイルを消さない）。</b>
        /// </summary>
        [Test]
        public void RestoreAutosave_CancelViaApplier_FiresNeitherEvent()
        {
            Assert.IsTrue(_machine.RequestRestoreAutosave("w-3"));

            ConfirmDecisionKind kind =
                ConfirmDecisionApplier.Apply(_machine, ConfirmReason.RestoreAutosave, ConfirmButton.Cancel);

            Assert.AreEqual(ConfirmDecisionKind.Cancel, kind);
            Assert.IsFalse(_machine.IsConfirming);
            Assert.AreEqual(0, _approved.Count);
            Assert.AreEqual(0, _declined.Count, "キャンセルでオートセーブを消さない");
            Assert.IsNull(_machine.PendingAutosaveWorldId, "対象 ID は捨てる");
        }

        /// <summary>
        /// <b>Applier 経由の決定は、対応表の決定と必ず一致する。</b>
        /// </summary>
        /// <remarks>
        /// 将来 <see cref="ConfirmDecisionApplier.Execute"/> を書き換えて
        /// 対応表と食い違っても（例: 決定を無視して常にキャンセル）、ここで落ちる。
        /// </remarks>
        [Test]
        public void Applier_ReturnsTheSameKindAsThePlanner()
        {
            foreach (ConfirmReason reason in AllReasons)
            {
                foreach (ConfirmButton button in AllButtons)
                {
                    // 理由ごとに「確認を開ける」状態を作る。
                    var machine = new AppStateMachine();
                    machine.NotifyInitialized(true);

                    if (reason == ConfirmReason.RestoreAutosave)
                    {
                        machine.RequestRestoreAutosave("w-x");
                    }
                    else
                    {
                        machine.RequestNewWorld();
                        if (reason == ConfirmReason.ResetOrigin) machine.RequestResetOrigin();
                        else if (reason == ConfirmReason.AlignYaw) machine.RequestAlignYaw();
                        else if (reason == ConfirmReason.LeaveWorldEditing) machine.RequestLeaveWorld(isDirty: true);
                        else if (reason == ConfirmReason.QuitApplication) machine.RequestQuit(isDirty: true);
                    }

                    Assert.IsTrue(machine.IsConfirming, $"reason={reason}: 確認を開けていない");

                    ConfirmDecisionKind planned = ConfirmResponsePlanner.Resolve(reason, button);
                    ConfirmDecisionKind applied = ConfirmDecisionApplier.Apply(machine, reason, button);

                    Assert.AreEqual(planned, applied, $"reason={reason} button={button}");
                    Assert.IsFalse(machine.IsConfirming,
                        $"reason={reason} button={button}: ダイアログが閉じていない（固まる）");
                }
            }
        }
    }
}
