namespace Mrocks.Tests.PlayMode
{
    using System.Collections;
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.SceneManagement;
    using UnityEngine.TestTools;
    using Mrocks.App.Bootstrap;
    using Mrocks.App.UI;
    using Mrocks.Core.Model;
    using Mrocks.Core.Session;

    /// <summary>
    /// 「保存せずに終了」で破棄したら、そのワールドのオートセーブも消えること（レビュー指摘 FIX-D）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>EditMode の <see cref="Mrocks.Tests.EditMode.DiscardAutosaveCleanupTests"/> との違い:</b>
    /// あちらは削除ロジック（<c>AutosaveCleanup</c>）を固定する。こちらは
    /// <b>実シーンの <see cref="AppRoot"/> が <c>DiscardApproved</c> で実際にそれを呼ぶか</b>
    /// まで見る。<c>AppRoot.OnDiscardApproved</c> から 1 行抜けても、
    /// ロジックのテストは通ってしまう（B-1 と同じ「配線の穴」）。
    /// </para>
    /// <para>
    /// <b>再現する筋:</b>ブロックを置く →（オートセーブが書かれた状態を作る）→
    /// 「保存せずに終了」→ 起動メニューで「復元しますか？」が出ないこと。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Smoke")]
    public sealed class DiscardAutosaveFlowTests
    {
        private const string SceneName = "SampleScene";
        private const int WarmupFrames = 20;

        private AppRoot _appRoot;

        [OneTimeSetUp]
        public void LoadSceneOnce()
        {
            Scene current = SceneManager.GetActiveScene();
            if (current.name == SceneName && current.isLoaded) return;

            SceneManager.LoadScene(SceneName, LoadSceneMode.Single);
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            LogAssert.ignoreFailingMessages = true;

            for (int i = 0; i < WarmupFrames; i++) yield return null;

            _appRoot = Object.FindAnyObjectByType<AppRoot>();
            Assert.That(_appRoot, Is.Not.Null, "AppRoot がシーンにありません。");

            yield return ReturnToStartupMenu();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return ReturnToStartupMenu();
            _appRoot = null;
        }

        /// <summary>
        /// <b>「保存せずに終了」でオートセーブが消える。</b>
        /// </summary>
        [UnityTest]
        public IEnumerator DiscardViaDialog_DeletesAutosave()
        {
            _appRoot.RequestNewWorld();
            yield return null;

            WorldSession session = _appRoot.Session;
            Assert.That(session, Is.Not.Null);
            Assert.That(session.World, Is.Not.Null);

            Assert.That(session.TryAddBlock(
                    new BlockData(new Int3(1, 0, 1), new Int3(1, 1, 1), BlockColorId.Orange, 80), out string reason),
                Is.True, reason);
            Assert.That(session.IsDirty, Is.True, "前提: 未保存");

            // UnsavedChangesWatcher と同じ経路でオートセーブを書く（時刻依存を避けて直接呼ぶ）。
            string worldId = session.World.Id;
            Assert.That(_appRoot.Repository.SaveAutosave(session.World, out string autosaveError),
                Is.True, autosaveError);

            string autosavePath = _appRoot.Repository.GetAutosavePath(worldId);
            Assert.That(System.IO.File.Exists(autosavePath), Is.True, "前提: オートセーブがある");

            // 「保存せずに終了」を選ぶ（実 UI の onClick 経由）。
            _appRoot.RequestLeaveWorld();
            yield return null;

            var dialog = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
            Assert.That(dialog, Is.Not.Null);
            Assert.That(dialog.Reason, Is.EqualTo(ConfirmReason.LeaveWorldEditing));

            dialog.InvokeSecondary();
            yield return null;

            Assert.That(_appRoot.StateMachine.State, Is.EqualTo(AppState.StartupMenu), "起動メニューへ戻る");

            Assert.That(System.IO.File.Exists(autosavePath), Is.False,
                "破棄したワールドのオートセーブが残っています。" +
                "次回起動で「復元しますか？」と再提示され、捨てた変更が戻ってきます。");

            Assert.That(_appRoot.Repository.TryLoadAutosave(worldId, out _), Is.False);
        }

        /// <summary>
        /// <b>他のワールドのオートセーブは残る。</b>破棄したワールドだけが対象。
        /// </summary>
        [UnityTest]
        public IEnumerator Discard_DoesNotDeleteOtherWorldsAutosave()
        {
            _appRoot.RequestNewWorld();
            yield return null;

            WorldSession session = _appRoot.Session;
            Assert.That(session, Is.Not.Null);

            string doomedId = session.World.Id;
            const string otherId = "playmode-other-world";

            Assert.That(session.TryAddBlock(
                new BlockData(new Int3(1, 0, 1), new Int3(1, 1, 1), BlockColorId.Cyan, 60), out string reason),
                Is.True, reason);

            Assert.That(_appRoot.Repository.SaveAutosave(session.World, out string e1), Is.True, e1);

            var other = new WorldData
            {
                Id = otherId,
                DisplayName = "Other",
                Frame = session.World.Frame,
                Blocks = new System.Collections.Generic.List<BlockData>
                {
                    new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.White, 100)
                }
            };

            Assert.That(_appRoot.Repository.SaveAutosave(other, out string e2), Is.True, e2);

            string otherPath = _appRoot.Repository.GetAutosavePath(otherId);

            try
            {
                _appRoot.RequestLeaveWorld();
                yield return null;

                var dialog = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
                dialog.InvokeSecondary();
                yield return null;

                Assert.That(System.IO.File.Exists(_appRoot.Repository.GetAutosavePath(doomedId)), Is.False,
                    "破棄したワールドのオートセーブは消える");

                Assert.That(System.IO.File.Exists(otherPath), Is.True,
                    "別のワールドのオートセーブは巻き添えにしない");
            }
            finally
            {
                _appRoot.Repository.DeleteAutosave(otherId, out _);
            }
        }

        // ------------------------------------------------------------------
        // 補助
        // ------------------------------------------------------------------

        private IEnumerator ReturnToStartupMenu()
        {
            if (_appRoot == null || _appRoot.StateMachine == null) yield break;

            if (_appRoot.StateMachine.IsConfirming)
            {
                var open = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
                if (open != null)
                {
                    if (open.Reason == ConfirmReason.RestoreAutosave ||
                        open.Reason == ConfirmReason.LeaveWorldEditing)
                    {
                        open.InvokeSecondary();
                    }
                    else
                    {
                        open.CancelButton.onClick.Invoke();
                    }
                }

                yield return null;
            }

            if (_appRoot.StateMachine.State != AppState.WorldEditing) yield break;

            _appRoot.RequestLeaveWorld();
            yield return null;

            if (_appRoot.StateMachine.IsConfirming)
            {
                var dialog = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
                dialog.InvokeSecondary();
                yield return null;
            }
        }
    }
}
