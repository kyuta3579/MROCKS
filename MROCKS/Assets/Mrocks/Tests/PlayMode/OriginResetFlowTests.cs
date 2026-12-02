namespace Mrocks.Tests.PlayMode
{
    using System.Collections;
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.SceneManagement;
    using UnityEngine.TestTools;
    using Mrocks.App.Bootstrap;
    using Mrocks.App.Interaction;
    using Mrocks.App.Localization;
    using Mrocks.App.UI;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using Mrocks.Core.Session;

    /// <summary>
    /// 実シーンの <see cref="AppRoot"/> / <see cref="ConfirmDialogView"/> を通した
    /// 「原点再設定」の通し確認（レビュー B-1 の回帰）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>EditMode の <see cref="Mrocks.Tests.EditMode.ConfirmDialogTests"/> との違い:</b>
    /// あちらは「対応表 → 状態機械」を固定する。こちらは<b>シーンの配線</b>
    /// （<c>AppRoot</c> がダイアログのイベントを購読しているか、状態機械のイベントを
    /// 拾って実際にブロックを動かすか）まで確認する。B-1 は「UI 経由で実際に動くか」が本質。
    /// </para>
    /// <para>
    /// <b><c>RequestQuit</c> を呼ばない。</b>誤って呼ぶと Play Mode が落ちる（<c>AppRoot</c> が
    /// <c>EditorApplication.isPlaying = false</c> を実行する）。
    /// </para>
    /// <para>
    /// <b>シーンは共有物。</b>このフィクスチャは状態（編集モード・ブロック）を変えるので、
    /// 各テストの前後で<b>必ず <c>StartupMenu</c> へ戻す</b>。戻さないと
    /// <see cref="SceneSmokeTests"/> の「起動直後は StartupMenu」が落ちる（実測）。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Smoke")]
    public sealed class OriginResetFlowTests
    {
        /// <summary>シーン名（<c>EditorBuildSettings</c> に登録済み）。</summary>
        public const string SceneName = "SampleScene";

        /// <summary>シーン読み込み後の待ちフレーム数。</summary>
        private const int WarmupFrames = 20;

        private AppRoot _appRoot;

        /// <summary>
        /// シーンを 1 回だけ読む（<see cref="SceneSmokeTests"/> と同じ理由）。
        /// </summary>
        [OneTimeSetUp]
        public void LoadSceneOnce()
        {
            Scene current = SceneManager.GetActiveScene();
            if (current.name == SceneName && current.isLoaded) return;

            SceneManager.LoadScene(SceneName, LoadSceneMode.Single);
        }

        [OneTimeTearDown]
        public void RestoreLogAssert()
        {
            LogAssert.ignoreFailingMessages = false;
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // 既知の SDK エラー（Depth 非対応・シーン破棄経路）で落ちないようにする。
            // LoadScene はフレーム末実行なので、UnitySetUp 側で切る必要がある。
            LogAssert.ignoreFailingMessages = true;

            for (int i = 0; i < WarmupFrames; i++) yield return null;

            _appRoot = Object.FindAnyObjectByType<AppRoot>();
            Assert.That(_appRoot, Is.Not.Null, "AppRoot がシーンにありません。");

            // 前のテストの状態を引き継がない（このフィクスチャは編集モードへ入る）。
            yield return ReturnToStartupMenu();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            // 共有シーンを汚さない。SceneSmokeTests が「StartupMenu から始まる」前提を持つ。
            yield return ReturnToStartupMenu();
            _appRoot = null;
        }

        /// <summary>
        /// 「原点を再設定」→ ダイアログ「実行」→ <c>OriginResetApproved</c> が 1 回 →
        /// ブロックのセルが delta だけ動く。
        /// </summary>
        [UnityTest]
        public IEnumerator ResetOrigin_ViaDialog_Approve_MovesBlocksOnce()
        {
            _appRoot.RequestNewWorld();
            yield return null;

            Assert.That(_appRoot.StateMachine.State, Is.EqualTo(AppState.WorldEditing), "編集モードへ入る");

            WorldSession session = _appRoot.Session;
            Assert.That(session, Is.Not.Null);

            // ブロックを 1 個置く。
            var block = new BlockData(new Int3(2, 0, 2), new Int3(1, 1, 1), BlockColorId.Green, 100);
            Assert.That(session.TryAddBlock(block, out string reason), Is.True, reason);

            // 原点を頭の位置から 1m ずらしておく（再設定で delta が出るようにする）。
            // CenterEyeAnchor はトラッキングで毎フレーム上書きされるため、頭を動かすのではなく
            // ワールド側の原点をずらす（AppRoot.GetHeadPosition はトラッキング位置を返す）。
            Vector3 head = FindEye().position;
            session.World.Frame = new GridFrame
            {
                Origin = new Vector3(head.x + 1.0f, 0f, head.z),
                YawDegrees = session.World.Frame.YawDegrees
            };
            session.NotifyWorldMutated();
            yield return null;

            Int3 before = session.World.Blocks[0].Cell;
            GridFrame frameBefore = session.World.Frame;

            int approved = 0;
            _appRoot.StateMachine.OriginResetApproved += () => approved++;

            _appRoot.RequestResetOrigin();
            yield return null;

            Assert.That(_appRoot.StateMachine.Modal, Is.EqualTo(ConfirmReason.ResetOrigin), "確認が出る");

            var dialog = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
            Assert.That(dialog, Is.Not.Null, "ConfirmDialogView がシーンにありません。");
            Assert.That(dialog.Reason, Is.EqualTo(ConfirmReason.ResetOrigin));
            Assert.That(dialog.PrimaryLabel, Is.EqualTo(UiStrings.Get(UiStringId.Dialog_ResetOrigin_Primary)),
                "「実行」ボタンが出ている");

            // 実 UI の onClick を叩く（B-1 の本質: 押しても固まらないこと）。
            dialog.InvokePrimary();
            yield return null;

            Assert.That(_appRoot.StateMachine.IsConfirming, Is.False, "ダイアログが閉じる（固まらない）");
            Assert.That(approved, Is.EqualTo(1), "OriginResetApproved が 1 回だけ");

            Int3 after = session.World.Blocks[0].Cell;
            GridFrame frameAfter = session.World.Frame;

            var delta = new Int3(after.X - before.X, after.Y - before.Y, after.Z - before.Z);
            Int3 expected = GridRebase.CellDelta(
                frameBefore.Origin, frameAfter.Origin, frameBefore.YawDegrees);

            Assert.That(delta, Is.EqualTo(expected),
                $"ブロックは新しい原点に対して delta だけ動く（before={before} after={after} expected={expected}）");
            Assert.That(delta, Is.Not.EqualTo(Int3.Zero), "原点を 1m 動かしたので差分が出るはず");
        }

        /// <summary>ダイアログのキャンセルではブロックが動かない。</summary>
        [UnityTest]
        public IEnumerator ResetOrigin_ViaDialog_Cancel_DoesNotMoveBlocks()
        {
            _appRoot.RequestNewWorld();
            yield return null;

            WorldSession session = _appRoot.Session;
            Assert.That(session, Is.Not.Null);

            var block = new BlockData(new Int3(2, 0, 2), new Int3(1, 1, 1), BlockColorId.Red, 100);
            Assert.That(session.TryAddBlock(block, out string reason), Is.True, reason);

            Int3 before = session.World.Blocks[0].Cell;

            _appRoot.RequestResetOrigin();
            yield return null;

            var dialog = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
            dialog.CancelButton.onClick.Invoke();
            yield return null;

            Assert.That(_appRoot.StateMachine.IsConfirming, Is.False);
            Assert.That(session.World.Blocks[0].Cell, Is.EqualTo(before), "キャンセルでは動かない");
        }

        /// <summary>
        /// 編集モードを抜けて起動メニューへ戻ったとき、旧セッションの購読が残らない（レビュー N-4）。
        /// </summary>
        [UnityTest]
        public IEnumerator LeavingWorldEditing_ClearsSession_AndUnsubscribes()
        {
            _appRoot.RequestNewWorld();
            yield return null;

            WorldSession old = _appRoot.Session;
            Assert.That(old, Is.Not.Null);

            Assert.That(old.TryAddBlock(
                new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.Blue, 100), out _), Is.True);
            Assert.That(old.IsDirty, Is.True, "前提: 未保存");

            // 未保存なので確認が出る。「保存せずに終了」を選ぶ。
            _appRoot.RequestLeaveWorld();
            yield return null;

            var dialog = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
            Assert.That(dialog.Reason, Is.EqualTo(ConfirmReason.LeaveWorldEditing));

            dialog.InvokeSecondary();
            yield return null;

            Assert.That(_appRoot.StateMachine.State, Is.EqualTo(AppState.StartupMenu));
            Assert.That(_appRoot.Session, Is.Null, "起動メニューではセッションを手放す（N-4）");

            var placement = Object.FindAnyObjectByType<BlockPlacementController>(FindObjectsInactive.Include);
            Assert.That(placement.Session, Is.Null, "配置コントローラも旧セッションを参照しない");
        }

        // ------------------------------------------------------------------
        // 補助
        // ------------------------------------------------------------------

        /// <summary>
        /// どんな状態からでも <see cref="AppState.StartupMenu"/> へ戻す（共有シーンの後片付け）。
        /// </summary>
        private IEnumerator ReturnToStartupMenu()
        {
            if (_appRoot == null || _appRoot.StateMachine == null) yield break;

            // 開いている確認（起動時の復元確認など）を閉じる。
            if (_appRoot.StateMachine.IsConfirming)
            {
                var open = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
                if (open != null)
                {
                    if (open.Reason == ConfirmReason.RestoreAutosave) open.InvokeSecondary();  // 復元しない
                    else if (open.Reason == ConfirmReason.LeaveWorldEditing) open.InvokeSecondary();  // 破棄
                    else open.CancelButton.onClick.Invoke();
                }

                yield return null;
            }

            if (_appRoot.StateMachine.State != AppState.WorldEditing) yield break;

            _appRoot.RequestLeaveWorld();
            yield return null;

            if (_appRoot.StateMachine.IsConfirming)
            {
                var dialog = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
                dialog.InvokeSecondary();   // 保存せずに終了
                yield return null;
            }
        }

        private static Transform FindEye()
        {
            GameObject eyeObject = GameObject.Find("/OVRCameraRig/TrackingSpace/CenterEyeAnchor");

            if (eyeObject != null) return eyeObject.transform;

            Camera main = Camera.main;
            Assert.That(main, Is.Not.Null, "CenterEyeAnchor も Camera.main もありません。");
            return main.transform;
        }
    }
}
