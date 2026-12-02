namespace Mrocks.Tests.EditMode
{
    using System.Collections.Generic;
    using System.IO;
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.TestTools;
    using Mrocks.App.Localization;
    using Mrocks.App.UI;
    using Mrocks.Core.Model;
    using Mrocks.Core.Session;
    using Mrocks.Core.Storage;
    using Mrocks.Platform;

    /// <summary>
    /// 復旧用オートセーブの復元導線（レビュー N-3 の回帰）。設計 03 §5.3 の W-7。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>何を固定するか:</b>
    /// </para>
    /// <list type="number">
    /// <item><description>起動時にオートセーブがあれば <see cref="ConfirmReason.RestoreAutosave"/> の確認が開く</description></item>
    /// <item><description>承認すると <c>RestoreAutosaveApproved</c> が対象 ID つきで 1 回発火する</description></item>
    /// <item><description>拒否すると <c>RestoreAutosaveDeclined</c> が発火し、ファイルが消える</description></item>
    /// <item><description>復元したセッションは <c>IsDirty == true</c> で始まる（黙って失われない）</description></item>
    /// </list>
    /// <para>
    /// <b>旧実装の問題:</b><c>TryNotifyAutosave</c> は呼び出し 0 件で、起動時に
    /// 「保存済みを読み込むと反映できます」と出すだけだった。しかも <c>LoadRequestedWorld</c> は
    /// <c>worlds/*.json</c> しか読まないので<b>その案内は嘘</b>だった（レビュー N-3）。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Lifecycle")]
    public sealed class AutosaveRestoreTests
    {
        private string _root;
        private WorldRepository _repository;
        private AppStateMachine _machine;

        [SetUp]
        public void SetUp()
        {
            // 端末言語で結果が変わらないよう英語へ固定する（設計 05 §9.2）。
            UiStrings.Language = UiLanguage.En;

            _root = Path.Combine(
                Path.GetTempPath(), "MROCKS-autosave-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);

            _repository = new WorldRepository(_root, SystemWorldClock.Instance);
            Assert.IsTrue(_repository.EnsureDirectories(out string error), error);

            _machine = new AppStateMachine();
            _machine.NotifyInitialized(true);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
            UiStrings.Language = UiLanguage.En;
        }

        private WorldData MakeWorld(string id, params Int3[] cells)
        {
            var world = new WorldData
            {
                Id = id,
                DisplayName = "Restore Target",
                Frame = Core.Grid.GridFrame.Default,
                Blocks = new List<BlockData>()
            };

            for (int i = 0; i < cells.Length; i++)
            {
                world.Blocks.Add(new BlockData(cells[i], new Int3(1, 1, 1), BlockColorId.Cyan, 70));
            }

            return world;
        }

        // ------------------------------------------------------------------
        // 確認の開き方
        // ------------------------------------------------------------------

        /// <summary>起動時にオートセーブがあれば復元の確認が開く。</summary>
        [Test]
        public void RequestRestoreAutosave_OpensConfirm_OnStartupMenu()
        {
            Assert.IsTrue(_repository.SaveAutosave(MakeWorld("w-1", Int3.Zero), out string error), error);

            ConfirmReason? requested = null;
            _machine.ConfirmRequested += reason => requested = reason;

            bool opened = _machine.RequestRestoreAutosave("w-1");

            Assert.IsTrue(opened);
            Assert.IsTrue(_machine.IsConfirming);
            Assert.AreEqual(ConfirmReason.RestoreAutosave, _machine.Modal);
            Assert.AreEqual(ConfirmReason.RestoreAutosave, requested, "ダイアログを出す通知が飛ぶ");
            Assert.AreEqual("w-1", _machine.PendingAutosaveWorldId);
            Assert.AreEqual(AppState.StartupMenu, _machine.State, "背面は起動メニュー");
        }

        /// <summary>空 ID や編集モードでは開かない（誤爆しない）。</summary>
        [Test]
        public void RequestRestoreAutosave_IsRejected_WhenInvalid()
        {
            LogAssert.Expect(LogType.Warning,
                new System.Text.RegularExpressions.Regex(
                    "\\[MROCKS\\] AppStateMachine: RequestRestoreAutosave.*"));

            Assert.IsFalse(_machine.RequestRestoreAutosave(string.Empty));
            Assert.IsFalse(_machine.IsConfirming);

            _machine.RequestNewWorld();
            Assert.AreEqual(AppState.WorldEditing, _machine.State);

            LogAssert.Expect(LogType.Warning,
                new System.Text.RegularExpressions.Regex(
                    "\\[MROCKS\\] AppStateMachine: RequestRestoreAutosave.*"));

            Assert.IsFalse(_machine.RequestRestoreAutosave("w-1"), "編集モードでは開かない");
        }

        /// <summary>
        /// <c>RestoreAutosave</c> には <c>ResolveConfirm</c>（保存 / 破棄）を使えない。
        /// </summary>
        [Test]
        public void ResolveConfirm_OnRestoreAutosave_IsRejected()
        {
            _machine.RequestRestoreAutosave("w-1");

            LogAssert.Expect(LogType.Warning,
                new System.Text.RegularExpressions.Regex(
                    "\\[MROCKS\\] AppStateMachine: ResolveConfirm.*"));

            _machine.ResolveConfirm(save: true, discard: false);

            Assert.AreEqual(ConfirmReason.RestoreAutosave, _machine.Modal, "確認は開いたまま");
        }

        // ------------------------------------------------------------------
        // 承認 → 詳細
        // ------------------------------------------------------------------

        /// <summary>承認すると対象 ID つきで 1 回だけ発火し、編集モードへ進める。</summary>
        [Test]
        public void ApproveRestoreAutosave_FiresOnce_WithWorldId()
        {
            _repository.SaveAutosave(MakeWorld("w-1", Int3.Zero), out _);
            _machine.RequestRestoreAutosave("w-1");

            var notified = new List<string>();
            _machine.RestoreAutosaveApproved += id => notified.Add(id);

            _machine.ApproveRestoreAutosave();

            Assert.AreEqual(1, notified.Count, "1 回だけ");
            Assert.AreEqual("w-1", notified[0], "対象 ID が渡る");
            Assert.IsFalse(_machine.IsConfirming);
            Assert.IsNull(_machine.PendingAutosaveWorldId, "消費される");

            _machine.EnterEditingWithRestoredWorld();
            Assert.AreEqual(AppState.WorldEditing, _machine.State);
        }

        /// <summary>承認ではオートセーブを消さない（消すのは <c>AppRoot</c> の責務）。</summary>
        [Test]
        public void Approve_DoesNotDeleteAutosave_Itself()
        {
            string path = _repository.GetAutosavePath("w-1");
            _repository.SaveAutosave(MakeWorld("w-1", Int3.Zero), out _);
            _machine.RequestRestoreAutosave("w-1");

            _machine.ApproveRestoreAutosave();

            Assert.IsTrue(File.Exists(path), "状態機械はファイルを触らない（購読側が消す）");
        }

        /// <summary>拒否すると発火し、購読側がファイルを消せる。</summary>
        [Test]
        public void DeclineRestoreAutosave_FiresAndAllowsDeletion()
        {
            string path = _repository.GetAutosavePath("w-1");
            _repository.SaveAutosave(MakeWorld("w-1", Int3.Zero), out _);
            _machine.RequestRestoreAutosave("w-1");

            var declined = new List<string>();
            _machine.RestoreAutosaveDeclined += id =>
            {
                declined.Add(id);
                _repository.DeleteAutosave(id, out _);
            };

            _machine.DeclineRestoreAutosave();

            Assert.AreEqual(1, declined.Count);
            Assert.AreEqual("w-1", declined[0]);
            Assert.IsFalse(File.Exists(path), "「復元しない」でファイルが消える（次回も聞かれない）");
            Assert.AreEqual(AppState.StartupMenu, _machine.State, "起動メニューに留まる");
        }

        /// <summary>承認済みの確認に対して拒否を呼んでも何も起きない。</summary>
        [Test]
        public void Decline_WithoutDialog_IsIgnored()
        {
            int declined = 0;
            _machine.RestoreAutosaveDeclined += _ => declined++;

            LogAssert.Expect(LogType.Warning,
                new System.Text.RegularExpressions.Regex(
                    "\\[MROCKS\\] AppStateMachine: DeclineRestoreAutosave.*"));

            _machine.DeclineRestoreAutosave();

            Assert.AreEqual(0, declined);
        }

        // ------------------------------------------------------------------
        // 復元したセッションの未保存フラグ
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>復元したセッションは未保存で始まる。</b>そうでないと終了時の警告が出ず、
        /// 復元した内容が黙って消える。
        /// </summary>
        [Test]
        public void BeginRestored_StartsDirty()
        {
            WorldData autosaved = MakeWorld("w-1", Int3.Zero, new Int3(1, 0, 0));

            var session = new WorldSession();
            session.BeginRestored(autosaved);

            Assert.AreEqual(2, session.World.BlockCount, "ブロックが復元される");
            Assert.IsTrue(session.IsDirty, "未保存の変更として扱う");
            Assert.IsFalse(session.IsNew, "新規扱いにはしない");
        }

        /// <summary>復元後もブロックを足せる（セッションとして成立している）。</summary>
        [Test]
        public void BeginRestored_AllowsFurtherEditing()
        {
            var session = new WorldSession();
            session.BeginRestored(MakeWorld("w-1", Int3.Zero));

            Assert.IsTrue(session.TryAddBlock(
                new BlockData(new Int3(2, 0, 0), new Int3(1, 1, 1), BlockColorId.Red, 100), out string reason), reason);

            Assert.AreEqual(2, session.World.BlockCount);
            Assert.IsTrue(session.IsDirty);
        }

        /// <summary>保存すれば未保存ではなくなる（復元の dirty が永久に残らない）。</summary>
        [Test]
        public void BeginRestored_MarkSaved_ClearsDirty()
        {
            var session = new WorldSession();
            session.BeginRestored(MakeWorld("w-1", Int3.Zero));

            Assert.IsTrue(session.IsDirty, "前提");

            session.MarkSaved();

            Assert.IsFalse(session.IsDirty);
        }

        /// <summary>ブロック 0 個の復元は未保存にしない（保存すべき内容が無い）。</summary>
        [Test]
        public void BeginRestored_EmptyWorld_IsNotDirty()
        {
            var session = new WorldSession();
            session.BeginRestored(MakeWorld("w-empty"));

            Assert.AreEqual(0, session.World.BlockCount);
            Assert.IsFalse(session.IsDirty, "空なら差が無い");
        }

        // ------------------------------------------------------------------
        // 保存成功でオートセーブが消える（既存挙動の維持）
        // ------------------------------------------------------------------

        /// <summary>「保存」が成功したらオートセーブを消す（次回起動で覚えのない通知を出さない）。</summary>
        [Test]
        public void Save_ThenDeleteAutosave_LeavesNoRestorePrompt()
        {
            WorldData world = MakeWorld("w-1", Int3.Zero);
            _repository.SaveAutosave(world, out _);

            string path = _repository.GetAutosavePath("w-1");
            Assert.IsTrue(File.Exists(path), "前提: オートセーブがある");

            Assert.IsTrue(_repository.Save(world, out string error), error);
            Assert.IsTrue(_repository.DeleteAutosave("w-1", out error), error);

            Assert.IsFalse(File.Exists(path), "保存後は復元の通知が出ない");
            Assert.IsFalse(_repository.TryLoadAutosave("w-1", out _));
        }

        /// <summary>復元の文言に「保存済みを読み込むと反映」という嘘を書かない。</summary>
        [Test]
        public void RestoreMessage_DoesNotClaimLoadingSavedWorldAppliesAutosave()
        {
            string message = ConfirmDialogView.MessageFor(ConfirmReason.RestoreAutosave);

            Assert.AreEqual(UiStrings.Get(UiStringId.Dialog_RestoreAutosave_Message), message);
            StringAssert.DoesNotContain("読み込むと反映", message);
        }
    }
}
