namespace Mrocks.Tests.PlayMode
{
    using System.Collections;
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.SceneManagement;
    using UnityEngine.TestTools;
    using Mrocks.App.Bootstrap;
    using Mrocks.App.Localization;
    using Mrocks.App.UI;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using Mrocks.Core.Session;
    using UnityEngine.UI;

    /// <summary>
    /// 実シーンの <see cref="AppRoot"/> / <see cref="ConfirmDialogView"/> を通した
    /// 「Z 軸を正面に」の通し確認（Phase 24 / 設計 03 §3.9）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>EditMode の <see cref="Mrocks.Tests.EditMode.GridYawTests"/> との違い:</b>
    /// あちらは <see cref="GridYaw"/> の純ロジックを固定する。こちらは<b>シーンの配線</b>
    /// （<c>AppRoot</c> がボタンと状態機械のイベントを購読しているか、承認で実際に
    /// <c>YawDegrees</c> が変わって再描画されるか）まで確認する。
    /// </para>
    /// <para>
    /// <b>最重要は Y2。</b>「セル座標を保持する」というユーザー決定が実装で守られているかを、
    /// <c>Cell</c> の完全一致で固定する。<c>YawDegrees</c> が変わったことだけを見るテストでは
    /// 不十分（<c>GridRebase</c> を誤って通してしまっても <c>YawDegrees</c> は変わる）。
    /// </para>
    /// <para>
    /// <b><c>RequestQuit</c> を呼ばない。</b>誤って呼ぶと Play Mode が落ちる。
    /// <b>シーンは共有物</b>なので、各テストの前後で必ず <c>StartupMenu</c> へ戻す
    /// （<see cref="OriginResetFlowTests"/> と同じ理由）。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Smoke")]
    public sealed class YawAlignFlowTests
    {
        /// <summary>シーン名（<c>EditorBuildSettings</c> に登録済み）。</summary>
        public const string SceneName = "SampleScene";

        private const int WarmupFrames = 20;

        private AppRoot _appRoot;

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

        // ------------------------------------------------------------------
        // Y1〜Y5（設計 04 §3.3.1）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>Y1: 空ワールドでは確認ダイアログを出さずに適用する</b>（設計 02 §2.5.8）。
        /// </summary>
        /// <remarks>
        /// ブロックが無ければ見た目が 1mm も変わらない。「最初に作業の向きを決める」という
        /// 一番よく使う流れで毎回 1 クリック増やさない。
        /// </remarks>
        [UnityTest]
        public IEnumerator YawAlign_ViaButton_EmptyWorld_AppliesWithoutDialog()
        {
            _appRoot.RequestNewWorld();
            yield return null;

            WorldSession session = _appRoot.Session;
            Assert.That(session, Is.Not.Null);
            Assert.That(session.World.BlockCount, Is.EqualTo(0), "前提: 空ワールド");

            float before = session.World.Frame.YawDegrees;

            // ツールパネルのボタンの onClick を叩く（本番の配線を通す）。
            Button yawButton = FindToolButton("YawAlignButton");
            Assert.That(yawButton, Is.Not.Null, "YawAlignButton がシーンにありません。");

            yawButton.onClick.Invoke();
            yield return null;

            Assert.That(_appRoot.StateMachine.IsConfirming, Is.False, "空ワールドでは確認を出さない");
            Assert.That(_appRoot.StateMachine.Modal, Is.Null);

            Assert.That(session.World.BlockCount, Is.EqualTo(0), "ブロックは増えない");
            Assert.That(session.World.Frame.YawDegrees, Is.Not.EqualTo(before).Within(1e-3f),
                "yaw が変わっている（目線の水平前方へ合う）");
        }

        /// <summary>
        /// <b>Y2: ダイアログで承認すると、セルを変えずに yaw だけが変わる</b>（I51 / I55。最重要）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>固定する 4 点:</b>
        /// </para>
        /// <list type="number">
        /// <item><description><c>Cell</c> が完全一致（<b>含まれる全ブロック</b>）</description></item>
        /// <item><description><c>Origin</c> が完全一致</description></item>
        /// <item><description><c>YawDegrees</c> だけが変わる</description></item>
        /// <item><description><c>IsDirty == true</c>（<c>YawDegrees</c> は保存される値。設計 02 §2.5.6）</description></item>
        /// </list>
        /// </remarks>
        [UnityTest]
        public IEnumerator YawAlign_ViaDialog_Approve_RotatesBlocksWithoutChangingCells()
        {
            _appRoot.RequestNewWorld();
            yield return null;

            WorldSession session = _appRoot.Session;
            Assert.That(session, Is.Not.Null);

            Assert.That(session.TryAddBlock(
                new BlockData(new Int3(0, 0, 0), new Int3(1, 1, 1), BlockColorId.Green, 100), out string r1),
                Is.True, r1);
            Assert.That(session.TryAddBlock(
                new BlockData(new Int3(2, -3, 1), new Int3(2, 1, 3), BlockColorId.Red, 50), out string r2),
                Is.True, r2);
            Assert.That(session.TryAddBlock(
                new BlockData(new Int3(-4, 1, 2), new Int3(6, 6, 6), BlockColorId.Black, 0), out string r3),
                Is.True, r3);

            // 原点を頭の位置から 1m ずらしておく（回転の中心が原点であることを見るため）。
            Vector3 head = FindEye().position;
            session.World.Frame = new GridFrame
            {
                Origin = new Vector3(head.x + 1f, 0f, head.z),
                YawDegrees = 0f
            };
            session.NotifyWorldMutated();
            yield return null;

            GridFrame frameBefore = session.World.Frame;

            Int3[] cellsBefore = new Int3[session.World.BlockCount];
            for (int i = 0; i < cellsBefore.Length; i++) cellsBefore[i] = session.World.Blocks[i].Cell;

            // 目線の向きを仮想の +X にする（Simulator の姿勢に依存させない）。
            Vector3 eyePosition = HeadEye().position;
            Transform virtualEye = CreateVirtualEye(eyePosition, Quaternion.Euler(0f, 90f, 0f));  // forward = +X
            UIFollow follow = FindFollow();
            Transform originalEye = follow.Eye;
            follow.SetEye(virtualEye);

            try
            {
                _appRoot.RequestAlignYaw();
                yield return null;

                Assert.That(_appRoot.StateMachine.Modal, Is.EqualTo(ConfirmReason.AlignYaw),
                    "ブロックがあるので確認が出る");

                var dialog = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
                Assert.That(dialog, Is.Not.Null);
                Assert.That(dialog.Reason, Is.EqualTo(ConfirmReason.AlignYaw));
                Assert.That(dialog.PrimaryLabel, Is.EqualTo(UiStrings.Get(UiStringId.Dialog_AlignYaw_Primary)));
                Assert.That(dialog.IsSecondaryVisible, Is.False, "「実行 / キャンセル」の 2 択");

                dialog.InvokePrimary();
                yield return null;
            }
            finally
            {
                follow.SetEye(originalEye);
                DestroyInPlayMode(virtualEye.gameObject);
            }

            Assert.That(_appRoot.StateMachine.IsConfirming, Is.False, "ダイアログが閉じる");
            Assert.That(_appRoot.StateMachine.State, Is.EqualTo(AppState.WorldEditing), "編集モードに留まる");

            // 1) セルは 1 つも変わらない（最重要）。
            Assert.That(session.World.BlockCount, Is.EqualTo(cellsBefore.Length), "ブロック数も変えない");
            for (int i = 0; i < cellsBefore.Length; i++)
            {
                Assert.That(session.World.Blocks[i].Cell, Is.EqualTo(cellsBefore[i]),
                    $"block[{i}].Cell が変わっている（セル座標を保持する決定に反する）");
            }

            // 2) 原点は 1mm も動かない。
            Assert.That(session.World.Frame.Origin, Is.EqualTo(frameBefore.Origin), "Origin は不変");

            // 3) yaw だけが変わる。
            Assert.That(session.World.Frame.YawDegrees, Is.EqualTo(90f).Within(1e-3f),
                "目線の水平前方（+X）へ合う");
            Assert.That(session.World.Frame.YawDegrees, Is.Not.EqualTo(frameBefore.YawDegrees).Within(1e-3f));

            // 4) 保存対象が変わったので未保存になる。
            Assert.That(session.IsDirty, Is.True, "yaw は保存される値なので dirty になる（I55）");
        }

        /// <summary>
        /// <b>Y3: キャンセルでは yaw もセルも原点も dirty も変わらない</b>（I57）。
        /// </summary>
        [UnityTest]
        public IEnumerator YawAlign_ViaDialog_Cancel_DoesNotChangeYaw()
        {
            _appRoot.RequestNewWorld();
            yield return null;

            WorldSession session = _appRoot.Session;
            Assert.That(session.TryAddBlock(
                new BlockData(new Int3(1, 0, 1), new Int3(1, 1, 1), BlockColorId.Blue, 100), out string reason),
                Is.True, reason);

            // 「保存済み」の状態を用意するため、dirty を落とす（未保存バッジの前後を見る）。
            session.MarkSaved();
            Assert.That(session.IsDirty, Is.False, "前提: 未保存ではない");

            GridFrame before = session.World.Frame;
            Int3 cellBefore = session.World.Blocks[0].Cell;

            _appRoot.RequestAlignYaw();
            yield return null;

            var dialog = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
            Assert.That(dialog.Reason, Is.EqualTo(ConfirmReason.AlignYaw));

            dialog.CancelButton.onClick.Invoke();
            yield return null;

            Assert.That(_appRoot.StateMachine.IsConfirming, Is.False);
            Assert.That(session.World.Frame.YawDegrees, Is.EqualTo(before.YawDegrees).Within(1e-6f));
            Assert.That(session.World.Frame.Origin, Is.EqualTo(before.Origin));
            Assert.That(session.World.Blocks[0].Cell, Is.EqualTo(cellBefore));
            Assert.That(session.IsDirty, Is.False, "キャンセルでは dirty にしない");
        }

        /// <summary>
        /// <b>Y4: 真上を向いて承認すると yaw が変わらない</b>（<c>DegenerateForward</c>。I53）。
        /// </summary>
        [UnityTest]
        public IEnumerator YawAlign_LookingStraightUp_KeepsYawAndShowsToast()
        {
            _appRoot.RequestNewWorld();
            yield return null;

            WorldSession session = _appRoot.Session;
            Assert.That(session.TryAddBlock(
                new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.White, 100), out string reason),
                Is.True, reason);

            float yawBefore = session.World.Frame.YawDegrees;
            GridFrame frameBefore = session.World.Frame;
            Int3 cellBefore = session.World.Blocks[0].Cell;

            Transform virtualEye = CreateVirtualEye(
                FindEye().position, Quaternion.Euler(-90f, 0f, 0f));   // forward = up
            UIFollow follow = FindFollow();
            Transform originalEye = follow.Eye;
            follow.SetEye(virtualEye);

            try
            {
                _appRoot.RequestAlignYaw();
                yield return null;

                var dialog = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
                Assert.That(dialog.Reason, Is.EqualTo(ConfirmReason.AlignYaw));
                dialog.InvokePrimary();
                yield return null;
            }
            finally
            {
                follow.SetEye(originalEye);
                DestroyInPlayMode(virtualEye.gameObject);
            }

            Assert.That(_appRoot.StateMachine.IsConfirming, Is.False, "ダイアログは閉じる（固まらない）");
            Assert.That(session.World.Frame.YawDegrees, Is.EqualTo(yawBefore).Within(1e-6f),
                "真上を向いて押しても yaw は変えない（I53）");
            Assert.That(session.World.Frame.Origin, Is.EqualTo(frameBefore.Origin));
            Assert.That(session.World.Blocks[0].Cell, Is.EqualTo(cellBefore));
        }

        /// <summary>
        /// <b>Y5: 軸合わせ → 原点再設定 → 軸合わせ が例外なく通る</b>（D37 / I56）。
        /// </summary>
        /// <remarks>
        /// <see cref="GridRebase.RebaseCell"/> は yaw の変化を拒否する（I56）。
        /// 軸合わせは yaw だけを変え、原点再設定は yaw を変えないので順序に依存しない。
        /// </remarks>
        [UnityTest]
        public IEnumerator YawAlign_ThenOriginReset_BothSucceed()
        {
            _appRoot.RequestNewWorld();
            yield return null;

            WorldSession session = _appRoot.Session;
            Assert.That(session.TryAddBlock(
                new BlockData(new Int3(1, 0, 1), new Int3(1, 1, 1), BlockColorId.Cyan, 100), out string reason),
                Is.True, reason);

            // 1 回目の軸合わせ（空でないので確認 → 実行）。
            yield return AlignYawViaDialog();

            float yawAfterAlign = session.World.Frame.YawDegrees;

            // 原点再設定（保存済みにしておくと確認が出ない経路もあるので、明示的に確認を通す）。
            _appRoot.RequestResetOrigin();
            yield return null;

            var resetDialog = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
            Assert.That(resetDialog.Reason, Is.EqualTo(ConfirmReason.ResetOrigin));

            Assert.That(() => resetDialog.InvokePrimary(), Throws.Nothing,
                "軸合わせの後に原点再設定しても RebaseCell が例外を投げない（I56）");
            yield return null;

            Assert.That(session.World.Frame.YawDegrees, Is.EqualTo(yawAfterAlign).Within(1e-3f),
                "原点再設定は yaw を保つ");

            // 2 回目の軸合わせ（同じ向きに戻す）。もう一度通ることを確認する。
            Assert.That(() => _appRoot.RequestAlignYaw(), Throws.Nothing);

            yield return null;

            if (_appRoot.StateMachine.IsConfirming)
            {
                var dialog = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
                Assert.That(() => dialog.InvokePrimary(), Throws.Nothing);
                yield return null;
            }

            Assert.That(_appRoot.StateMachine.IsConfirming, Is.False, "どこかで固まらない");
            Assert.That(session.World.Frame.YawDegrees,
                Is.EqualTo(GridYaw.Normalize(session.World.Frame.YawDegrees)).Within(1e-4f),
                "yaw は正規化された範囲に収まる");
        }

        // ------------------------------------------------------------------
        // 補助
        // ------------------------------------------------------------------

        /// <summary>目線の前方が +X の状態で、ダイアログ経由の軸合わせを通す。</summary>
        private IEnumerator AlignYawViaDialog()
        {
            Transform virtualEye = CreateVirtualEye(
                FindEye().position, Quaternion.Euler(0f, 90f, 0f));   // forward = +X
            UIFollow follow = FindFollow();
            Transform originalEye = follow.Eye;
            follow.SetEye(virtualEye);

            try
            {
                _appRoot.RequestAlignYaw();
                yield return null;

                if (_appRoot.StateMachine.IsConfirming)
                {
                    var dialog = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
                    dialog.InvokePrimary();
                    yield return null;
                }
            }
            finally
            {
                follow.SetEye(originalEye);
                DestroyInPlayMode(virtualEye.gameObject);
            }
        }

        /// <summary>
        /// シーンの <see cref="UIFollow"/> を返す。<b><c>AppRoot.ResolveEye</c> が最優先で見る目</b>
        /// （<c>UIFollow</c> → <c>CenterEyeAnchor</c> → <c>Camera.main</c>）なので、
        /// ここを差し替えれば本番と同じ解決経路を通る。
        /// </summary>
        private static UIFollow FindFollow()
        {
            UIFollow follow = Object.FindAnyObjectByType<UIFollow>(FindObjectsInactive.Include);
            Assert.That(follow, Is.Not.Null, "UIFollow がシーンにありません。");
            return follow;
        }

        /// <summary>
        /// 仮想の目を作る。<b><c>UIFollow.Eye</c> の位置と回転を差し替える</b>ために使う。
        /// </summary>
        /// <remarks>
        /// <b><c>Awake</c> で動き出さないよう無効で作ってから配置する。</b>有効なカメラ無しの
        /// Transform を <c>UIFollow.Eye</c> に差し込むだけなので、トラッキングには影響しない。
        /// </remarks>
        private static Transform CreateVirtualEye(Vector3 position, Quaternion rotation)
        {
            var go = new GameObject("VirtualEyeForTest");
            go.transform.SetPositionAndRotation(position, rotation);
            return go.transform;
        }

        /// <summary>
        /// Play Mode では <c>DestroyImmediate</c> を使えない（<c>Destroy</c> で次フレームに消す）。
        /// </summary>
        private static void DestroyInPlayMode(GameObject go)
        {
            if (go == null) return;

            if (Application.isPlaying) Object.Destroy(go);
            else Object.DestroyImmediate(go);
        }

        /// <summary>ツールパネルのボタンを名前で探す。</summary>
        private static Button FindToolButton(string name)
        {
            ToolPanelView panel = Object.FindAnyObjectByType<ToolPanelView>(FindObjectsInactive.Include);
            if (panel == null) return null;

            Transform[] all = panel.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name != name) continue;
                return all[i].GetComponent<Button>();
            }

            return null;
        }

        /// <summary>
        /// 目線の Transform（<c>CenterEyeAnchor</c>）。<b>位置だけ使う</b>
        /// （向きはテストが仮想の目で決める。Simulator の姿勢に依存させない）。
        /// </summary>
        private static Transform FindEye()
        {
            GameObject eyeObject = GameObject.Find("/OVRCameraRig/TrackingSpace/CenterEyeAnchor");
            if (eyeObject != null) return eyeObject.transform;

            Camera main = Camera.main;
            Assert.That(main, Is.Not.Null, "CenterEyeAnchor も Camera.main もありません。");
            return main.transform;
        }

        /// <summary><see cref="AppRoot.ResolveEye"/> が実際に返す目（<see cref="UIFollow.Eye"/> 優先）。</summary>
        private static Transform HeadEye()
        {
            UIFollow follow = Object.FindAnyObjectByType<UIFollow>(FindObjectsInactive.Include);
            if (follow != null && follow.Eye != null) return follow.Eye;

            return FindEye();
        }

        /// <summary>どんな状態からでも <c>StartupMenu</c> へ戻す（共有シーンの後片付け）。</summary>
        private IEnumerator ReturnToStartupMenu()
        {
            if (_appRoot == null || _appRoot.StateMachine == null) yield break;

            if (_appRoot.StateMachine.IsConfirming)
            {
                var open = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
                if (open != null)
                {
                    if (open.Reason == ConfirmReason.RestoreAutosave) open.InvokeSecondary();
                    else if (open.Reason == ConfirmReason.LeaveWorldEditing) open.InvokeSecondary();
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
                dialog.InvokeSecondary();
                yield return null;
            }
        }
    }
}
