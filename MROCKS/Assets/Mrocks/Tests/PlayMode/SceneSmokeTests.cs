namespace Mrocks.Tests.PlayMode
{
    using System.Collections;
    using System.Collections.Generic;
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.SceneManagement;
    using UnityEngine.TestTools;
    using Mrocks.App.Bootstrap;
    using Mrocks.App.UI;
    using Mrocks.Core.Session;
    using Mrocks.Core.Spec;

    /// <summary>
    /// シーンを読み込んで数フレーム回す最小のスモークテスト。設計 04 §3.3。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>PlayMode を最小にする理由（設計 04 §3.1）:</b>Simulator の挙動が実機と異なり
    /// （depth 無し・トラッキングの立ち上がりが遅い）、PlayMode テストは不安定になりやすい。
    /// ロジックは EditMode で厚く固め、ここでは「壊れていないこと」だけを見る。
    /// </para>
    /// <para>
    /// <b><c>LogAssert</c> を切る理由:</b>このプロジェクトには既知の許容エラーがある。
    /// <list type="bullet">
    /// <item><description>Environment Depth の 2 件（Simulator では depth が無い = 設計 W5 の正常系）</description></item>
    /// <item><description>ISDK がシーン破棄時に出す <c>MissingReferenceException</c>
    /// （<c>FromOVRHandDataSource.OnDisable</c>。テストランナーがシーンを差し替えるときにだけ出る。
    /// 通常の Play Mode では出ない）</description></item>
    /// </list>
    /// <c>LogAssert.ignoreFailingMessages = true</c> にして、代わりに
    /// <see cref="Application.logMessageReceived"/> で<b>自前の関心のある例外だけ</b>を拾う。
    /// これにより Phase 1 で潰した追跡変換（<c>TrackingToWorld</c> 系）の NRE（毎フレーム 1963 件）
    /// の回帰は検出したまま、既知の許容エラーで落ちない。
    /// </para>
    /// <para>
    /// <b>シーンは 1 回だけ読み込む。</b>テストごとに <c>LoadScene(Single)</c> すると、
    /// 前のシーンの ISDK オブジェクトが破棄される瞬間に例外が出て、次のテストの SetUp に
    /// 汚染される。<see cref="OneTimeSetUp"/> で 1 回だけ読み、以降は使い回す。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Smoke")]
    public sealed class SceneSmokeTests
    {
        /// <summary>シーン名（<c>EditorBuildSettings</c> に登録済み）。</summary>
        public const string SceneName = "SampleScene";

        /// <summary>シーン読み込み後に待つフレーム数。トラッキングの立ち上がりを待つ。</summary>
        public const int WarmupFrames = 25;

        private static readonly List<string> Errors = new List<string>();
        private static bool _loaded;
        private static bool _captureLogs;

        /// <summary>許容する既知のエラー（設計 W5 / テストランナーのシーン破棄）。</summary>
        /// <remarks>
        /// <b>追跡変換（<c>TrackingToWorld</c> 系）の型名をここに入れない（レビュー N-6）。</b>
        /// ここは<b>メッセージ</b>の部分一致で捨てるので、入れると Phase 1 の NRE を
        /// 丸ごと握り潰す。スタック側の除外（<see cref="IgnorableExceptionSources"/>）で
        /// シーン破棄経路だけを名指しする。
        /// </remarks>
        private static readonly string[] KnownErrors =
        {
            "Environment Depth",
            "Meta Quest: Occlusion",
            "FromOVRHandDataSource"
        };

        /// <summary>
        /// 既知エラーのうち「例外の発生元スタックに含まれていたら無視する」もの。
        /// </summary>
        /// <remarks>
        /// <b>追跡変換（<c>TrackingToWorld</c> 系）の型名はここに入れない（レビュー N-6）。</b>
        /// Phase 1 の NRE（毎フレーム 1963 件）のスタックにも同じ型が現れるため、
        /// フィルタに残すと<b>回帰を握り潰す</b>。ISDK のシーン破棄経路
        /// （<c>FromOVRHandDataSource.OnDisable</c>）だけを名指しで除外する。
        /// <para>
        /// <b>文言を型名で書かない理由:</b>この定数に型名の文字列が 1 つでも残っていると、
        /// <c>grep</c> で「除外リストに戻した」のか「コメントだけ」なのか区別できない。
        /// 名指しの除外はスタック側の 1 本（<c>FromOVRHandDataSource.OnDisable</c>）だけにする。
        /// </para>
        /// </remarks>
        private static readonly string[] IgnorableExceptionSources =
        {
            "FromOVRHandDataSource.OnDisable"
        };

        [OneTimeSetUp]
        public void LoadSceneOnce()
        {
            // シーンは 1 回だけ読む。SceneManager.LoadScene は「フレーム末」に実行されるため、
            // 実際の Awake はこの OneTimeSetUp ではなく最初の [UnitySetUp] の中で走る
            // （実測: 最初のテストだけが SDK のエラーログを拾って落ちた）。
            // そのためログの抑止は [UnitySetUp] 側で行う。
            Scene current = SceneManager.GetActiveScene();
            if (current.name == SceneName && current.isLoaded)
            {
                _loaded = true;
                return;
            }

            SceneManager.LoadScene(SceneName, LoadSceneMode.Single);
            _loaded = true;
        }

        [OneTimeTearDown]
        public void RestoreLogAssert()
        {
            _loaded = false;
            LogAssert.ignoreFailingMessages = false;
        }

        [SetUp]
        public void SetUp()
        {
            Errors.Clear();
        }

        [UnitySetUp]
        public IEnumerator WaitForScene()
        {
            // 最初の [UnitySetUp] でシーンの Awake が走る（LoadScene はフレーム末実行）。
            // ここで LogAssert を切り、SDK の既知エラーで落ちないようにする。
            LogAssert.ignoreFailingMessages = true;

            _captureLogs = true;
            Application.logMessageReceived += OnLog;

            for (int i = 0; i < WarmupFrames; i++) yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            _captureLogs = false;
            Application.logMessageReceived -= OnLog;
        }

        private static void OnLog(string condition, string stackTrace, LogType type)
        {
            if (!_captureLogs) return;
            if (type != LogType.Exception && type != LogType.Error) return;

            // 既知のエラーは捨てる。
            for (int i = 0; i < KnownErrors.Length; i++)
            {
                if (condition.Contains(KnownErrors[i])) return;
            }

            // ISDK のシーン破棄経路の例外は捨てる（テストランナー特有）。
            for (int i = 0; i < IgnorableExceptionSources.Length; i++)
            {
                if (stackTrace.Contains(IgnorableExceptionSources[i])) return;
            }

            Errors.Add(condition + "\n" + stackTrace);
        }

        // ------------------------------------------------------------------
        // 1) 例外が出ない（Phase 1 の回帰）
        // ------------------------------------------------------------------

        [UnityTest]
        public IEnumerator Scene_Loads_WithoutExceptions()
        {
            // 数フレーム追加で回して、毎フレーム系の NRE を確実に踏む。
            for (int i = 0; i < 10; i++) yield return null;

            Assert.That(Errors, Is.Empty,
                "シーンで例外が出ました:\n" + string.Join("\n---\n", Errors));
        }

        [UnityTest]
        public IEnumerator RigRef_OvrCameraRig_IsNotNull()
        {
            var rigRefs = Object.FindObjectsByType<Oculus.Interaction.Input.OVRCameraRigRef>(
                FindObjectsInactive.Include);

            Assert.That(rigRefs, Is.Not.Empty, "OVRCameraRigRef がシーンにありません。");

            foreach (var rigRef in rigRefs)
            {
                Assert.That(rigRef.CameraRig, Is.Not.Null,
                    $"{rigRef.name}: _ovrCameraRig が null です（Phase 1 のバグが再発）。" +
                    "TrackingToWorld 系の変換が毎フレーム NRE を出します。");
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator QuestRigAutoWiring_RepairsNullRigRef()
        {
            var wiring = Object.FindAnyObjectByType<Mrocks.Platform.Quest.Rig.QuestRigAutoWiring>(
                FindObjectsInactive.Include);

            Assert.That(wiring, Is.Not.Null,
                "QuestRigAutoWiring がシーンにありません（設計 01 §4.4 の再発防止）。");

            yield return null;

            // シーンが正しく配線済みなら修復は走らない（DidRepair == false が正常）。
            // 走った場合は警告ログが出ているので、ここでは「壊れていない」ことだけ見る。
            var rigRefs = Object.FindObjectsByType<Oculus.Interaction.Input.OVRCameraRigRef>(
                FindObjectsInactive.Include);

            foreach (var rigRef in rigRefs) Assert.That(rigRef.CameraRig, Is.Not.Null);
        }

        // ------------------------------------------------------------------
        // 2) 状態機械と起動パネル
        // ------------------------------------------------------------------

        [UnityTest]
        public IEnumerator AppState_StartsAt_StartupMenu()
        {
            AppRoot appRoot = Object.FindAnyObjectByType<AppRoot>();

            Assert.That(appRoot, Is.Not.Null, "AppRoot がシーンにありません。");

            for (int i = 0; i < 10; i++) yield return null;

            Assert.That(appRoot.StateMachine, Is.Not.Null);
            Assert.That(appRoot.StateMachine.State, Is.EqualTo(AppState.StartupMenu),
                "起動直後は StartupMenu であること（設計 01 §3.2）。");
            Assert.That(appRoot.IsInitialized, Is.True, "保存ディレクトリが作れていません。");
        }

        [UnityTest]
        public IEnumerator StartupPanel_IsInFrontOfCamera()
        {
            var panel = Object.FindAnyObjectByType<StartupPanelView>(FindObjectsInactive.Include);

            Assert.That(panel, Is.Not.Null, "StartupPanelView がシーンにありません。");

            for (int i = 0; i < 10; i++) yield return null;

            GameObject eyeObject = GameObject.Find("/OVRCameraRig/TrackingSpace/CenterEyeAnchor");
            Assert.That(eyeObject, Is.Not.Null, "CenterEyeAnchor が見つかりません。");
            Transform eye = eyeObject.transform;

            Assert.That(panel.gameObject.activeSelf, Is.True, "StartupMenu では起動パネルを表示すること。");

            float distance = Vector3.Distance(panel.transform.position, eye.position);
            Assert.That(distance, Is.InRange(1.0f, 2.5f),
                $"起動パネルは目の前 1.0–2.5m に置くこと（実測 {distance:0.00}m）。");

            float angle = PanelPlacement.AngleFromView(panel.transform, eye);
            Assert.That(angle, Is.LessThan(30f),
                $"起動パネルは正面 ±30° に置くこと（実測 {angle:0.0}°）。");

            // 文字が描画されること（フォント解決の回帰検出）。
            var texts = panel.GetComponentsInChildren<UnityEngine.UI.Text>(true);
            Assert.That(texts, Is.Not.Empty, "StartupPanel にテキストがありません。");

            foreach (var text in texts)
            {
                Assert.That(text.font, Is.Not.Null,
                    $"{text.name}: font が null です（文字が描画されません）。");
            }
        }

        [UnityTest]
        public IEnumerator OcclusionProvider_Enable_DoesNotThrow()
        {
            AppRoot appRoot = Object.FindAnyObjectByType<AppRoot>();
            Assert.That(appRoot, Is.Not.Null);

            for (int i = 0; i < 10; i++) yield return null;

            Assert.That(appRoot.OcclusionProvider, Is.Not.Null,
                "IOcclusionProvider が配線されていません（設計 01 §5.7）。");

            // 戻り値は環境依存（Simulator では false が正常）なので検証しない。
            Assert.DoesNotThrow(() => appRoot.TryEnableOcclusion());

            yield return null;
        }

        [UnityTest]
        public IEnumerator ConfirmDialog_IsHidden_AtStartup()
        {
            var dialog = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
            Assert.That(dialog, Is.Not.Null, "ConfirmDialogView がシーンにありません。");

            for (int i = 0; i < 10; i++) yield return null;

            Assert.That(dialog.IsVisible, Is.False, "起動直後に確認ダイアログを出さないこと。");
        }

        // ------------------------------------------------------------------
        // パネルの重なり回避（設計 03 §3.8、Phase 21 / T23-4・T23-5）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>起動時の復元確認が、起動パネルと重ならない位置に出ること。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>設計 03 §3.8.1 の実害 1 の回帰。</b>旧実装は <c>PlaceInFront(_confirmDialog, 0.7f)</c>
        /// の固定配置で、1.5m 先の起動パネル（0.672m 幅）の<b>中央を覆っていた</b>。
        /// ここでは <c>AppRoot.OnConfirmRequested</c> が <see cref="PanelSlotPlanner"/> を通す経路を
        /// <b>実シーンで</b>通し、<see cref="PanelSlot.Overlaps"/> で重ならないことを確かめる。
        /// </para>
        /// <para>
        /// <b><c>RequestRestoreAutosave</c> を直接叩く理由:</b>オートセーブの有無はユーザーの
        /// 保存ディレクトリに依存する。テストで「オートセーブがある状態」を作ると、
        /// 他テストのファイルを壊す恐れがある。復元確認は<b>起動メニューでだけ</b>開ける
        /// 確認なので、状態機械の窓口から開くのが実経路と同じ。
        /// </para>
        /// <para>
        /// <b>後始末を必ずする。</b>PlayMode は 1 シーンを使い回すので、確認を開いたままにすると
        /// 後続のテストが <c>ConfirmDialog</c> を見つけて落ちる（Phase 7 で実測済み）。
        /// </para>
        /// </remarks>
        [UnityTest]
        public IEnumerator RestoreAutosaveDialog_DoesNotOverlapStartupPanel()
        {
            var appRoot = Object.FindAnyObjectByType<AppRoot>();
            var dialog = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
            var startup = Object.FindAnyObjectByType<StartupPanelView>(FindObjectsInactive.Include);

            Assert.That(appRoot, Is.Not.Null);
            Assert.That(dialog, Is.Not.Null, "ConfirmDialogView がシーンにありません。");
            Assert.That(startup, Is.Not.Null, "StartupPanelView がシーンにありません。");

            for (int i = 0; i < 10; i++) yield return null;

            // 起動メニューへ戻して前提を揃える（前のテストが編集モードのまま終わる可能性がある）。
            yield return ReturnToStartupMenu(appRoot);

            Assert.That(appRoot.StateMachine.State, Is.EqualTo(AppState.StartupMenu), "前提: 起動メニュー");
            Assert.That(startup.IsVisible, Is.True, "前提: 起動パネルが表示中");

            // 実 UI 経路: 状態機械 → ConfirmRequested → AppRoot.OnConfirmRequested。
            Assert.That(appRoot.StateMachine.RequestRestoreAutosave("test-world-not-on-disk"),
                Is.True, "前提: 起動メニューで復元確認を開ける");
            yield return null;

            Assert.That(dialog.IsVisible, Is.True, "確認ダイアログが出ていない");
            Assert.That(dialog.Reason, Is.EqualTo(ConfirmReason.RestoreAutosave));

            GameObject eyeObject = GameObject.Find("/OVRCameraRig/TrackingSpace/CenterEyeAnchor");
            Assert.That(eyeObject, Is.Not.Null, "CenterEyeAnchor が見つかりません。");
            Transform eye = eyeObject.transform;

            PanelSlot startupSlot = PanelSlot.Create(
                startup.name, eye.position, eye.forward, startup.transform.position,
                startup.WorldWidthMeters, startup.WorldHeightMeters);

            PanelSlot dialogSlot = PanelSlot.Create(
                dialog.name, eye.position, eye.forward, dialog.transform.position,
                dialog.WorldWidthMeters, dialog.WorldHeightMeters);

            Assert.That(startupSlot.HalfYawDegrees, Is.GreaterThan(5f),
                $"起動パネルの視角が小さすぎます（幅 {startup.WorldWidthMeters:0.00}m）。" +
                "WorldWidthMeters が実寸を返していない可能性があります。");

            Assert.That(dialogSlot.DistanceMeters, Is.GreaterThan(0f), "確認ダイアログが目の前に無い");

            Assert.That(dialogSlot.Overlaps(startupSlot), Is.False,
                $"復元確認（{dialogSlot.CenterYawDegrees:0.0}° ± {dialogSlot.HalfYawDegrees:0.0}° / " +
                $"{dialogSlot.DistanceMeters:0.00}m）が起動パネル" +
                $"（{startupSlot.CenterYawDegrees:0.0}° ± {startupSlot.HalfYawDegrees:0.0}° / " +
                $"{startupSlot.DistanceMeters:0.00}m）と重なっています。" +
                "AppRoot.OnConfirmRequested が PlacePanelAvoidingOverlap を経由していません。");

            // 後始末: 確認を閉じて起動メニューへ戻す（PlayMode は 1 シーンを使い回す）。
            dialog.CancelButton.onClick.Invoke();
            yield return null;

            Assert.That(dialog.IsVisible, Is.False, "後始末: 確認ダイアログが閉じていない");
        }

        /// <summary>
        /// 起動メニューへ戻す（後始末用）。<b>開いている確認は閉じる。</b>
        /// </summary>
        /// <remarks>
        /// <b>PlayMode は 1 シーンを使い回す。</b>確認ダイアログや編集モードを残したまま次のテストへ
        /// 進むと、後続の <c>ConfirmDialog_IsHidden_AtStartup</c> などが「起動直後にダイアログが
        /// 開いている」で落ちる（Phase 7 で実測済み）。
        /// </remarks>
        private static IEnumerator ReturnToStartupMenu(AppRoot appRoot)
        {
            if (appRoot == null || appRoot.StateMachine == null) yield break;

            if (appRoot.StateMachine.IsConfirming)
            {
                var open = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
                if (open != null) open.CancelButton.onClick.Invoke();

                yield return null;
            }

            if (appRoot.StateMachine.State == AppState.WorldEditing)
            {
                appRoot.RequestLeaveWorld();
                yield return null;

                var leave = Object.FindAnyObjectByType<ConfirmDialogView>(FindObjectsInactive.Include);
                if (leave != null && leave.IsVisible && leave.Reason == ConfirmReason.LeaveWorldEditing)
                {
                    // 「保存せずに終了」= 副ボタン（変更を破棄して起動メニューへ）。
                    leave.InvokeSecondary();
                }

                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator PlatformImplementations_AreResolved()
        {
            AppRoot appRoot = Object.FindAnyObjectByType<AppRoot>();
            Assert.That(appRoot, Is.Not.Null);

            yield return null;

            Assert.That(appRoot.OcclusionProvider, Is.Not.Null, "IOcclusionProvider 未配線");
            Assert.That(appRoot.Lifecycle, Is.Not.Null, "IAppLifecycleSource 未配線");

            // Phase 19（T21-7）: 床の供給元と配信役も同じ流儀で解決されていること。
            Assert.That(appRoot.FloorProvider, Is.Not.Null,
                "IFloorSurfaceProvider 未配線（設計 01 §5.8.6）。AppRoot の _floorSurfaceProviderSource を確認。");

            Assert.That(appRoot.FloorService, Is.Not.Null, "FloorSurfaceService 未配線");
            Assert.That(appRoot.FloorService.Floor, Is.Not.Null, "起動直後でも床は非 null（I44）");
            Assert.That(appRoot.FloorService.Floor.IsValid, Is.True, "公開する床は常に有効（I44）");

            // グリッドへ床が渡っていること（未検出でもフォールバック床が渡る）。
            var worldRenderer = Object.FindAnyObjectByType<Mrocks.App.World.WorldRenderer>(
                FindObjectsInactive.Include);
            Assert.That(worldRenderer, Is.Not.Null, "WorldRenderer がシーンにありません。");
            Assert.That(worldRenderer.Floor, Is.Not.Null, "WorldRenderer が床を受け取っていません。");

            var platformInfo = Object.FindAnyObjectByType<Mrocks.Platform.Quest.QuestPlatformInfo>(
                FindObjectsInactive.Include);

            Assert.That(platformInfo, Is.Not.Null);
            Assert.That(platformInfo.PlatformId, Is.EqualTo("quest"));
            Assert.That(platformInfo.IsEditor, Is.True, "Editor で動いているなら IsEditor は true");
        }

        // ------------------------------------------------------------------
        // 3) wants.md の明示禁止事項（レビュー N-7）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b><c>RemoveHands == false</c> であること。</b><c>wants.md</c> は
        /// 「現実の手を表示する仕組みを取る。CG の手やボーンでのオクルージョンは採用しない」と明示する。
        /// <c>RemoveHands = true</c> は「深度から手を除去して CG の手で置き換える」機能そのもので、
        /// これを有効にすると要件違反になる（設計 W3）。
        /// </summary>
        [UnityTest]
        public IEnumerator EnvironmentDepthManager_RemoveHands_IsFalse()
        {
            for (int i = 0; i < 10; i++) yield return null;

            var managers = Object.FindObjectsByType<Meta.XR.EnvironmentDepth.EnvironmentDepthManager>(
                FindObjectsInactive.Include);

            Assert.That(managers, Is.Not.Empty,
                "EnvironmentDepthManager がシーンにありません（設計 01 §5.3 の遮蔽の土台）。");

            foreach (var manager in managers)
            {
                Assert.That(manager.RemoveHands, Is.False,
                    $"{manager.name}: RemoveHands が true です。wants.md が禁じる「深度から手を消して" +
                    "CG の手で置き換える」方式になります。");
            }
        }

        /// <summary>
        /// <b><c>AROcclusionManager</c> / <c>ARShaderOcclusion</c> を使っていないこと。</b>
        /// 遮蔽は Meta SDK の <c>EnvironmentDepthManager</c> に一本化する（設計 01 §5.3）。
        /// AR Foundation 側の遮蔽を併用すると二重管理になり、どちらが効いているか分からなくなる。
        /// </summary>
        [UnityTest]
        public IEnumerator Scene_DoesNotUse_AROcclusionManager()
        {
            for (int i = 0; i < 10; i++) yield return null;

            // 型参照は推移依存（Unity.XR.ARFoundation）を直接使わない方針なので、
            // 型名の一致で探す（asmdef に ARFoundation を足さない）。
            var all = Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include);

            foreach (var behaviour in all)
            {
                if (behaviour == null) continue;

                string typeName = behaviour.GetType().Name;
                Assert.That(typeName, Is.Not.EqualTo("AROcclusionManager"),
                    $"{behaviour.name}: AROcclusionManager がシーンにあります。" +
                    "遮蔽は Meta SDK の EnvironmentDepthManager に一本化してください。");

                Assert.That(typeName, Is.Not.EqualTo("ARShaderOcclusion"),
                    $"{behaviour.name}: ARShaderOcclusion がシーンにあります。");
            }
        }

        // ------------------------------------------------------------------
        // 4) 配置モードと削除モード（ユーザー決定 2026-11-29）
        // ------------------------------------------------------------------

        /// <summary>
        /// パレットに「配置 / 削除」のモードトグルが 2 つあり、既定が「配置」であること。
        /// </summary>
        /// <remarks>
        /// <b>B-2 の回帰。</b>トリガーは常に配置。削除はパレットで明示的に選ぶ
        /// （旧実装は「ブロックに当たったら必ず削除」で積み上げ不能だった）。
        /// </remarks>
        [UnityTest]
        public IEnumerator Palette_HasPlacementModeToggle_DefaultingToPlace()
        {
            var palette = Object.FindAnyObjectByType<Mrocks.App.UI.BlockPalettePanelView>(
                FindObjectsInactive.Include);

            Assert.That(palette, Is.Not.Null, "BlockPalettePanelView がシーンにありません。");

            for (int i = 0; i < 10; i++) yield return null;

            // 非アクティブでも遅延構築される API を使う（Awake が走っていない可能性がある）。
            palette.SetPlacementMode(Mrocks.App.Interaction.PlacementMode.Place);

            Assert.That(palette.ModeToggleCount, Is.EqualTo(2), "「配置」「削除」の 2 択");

            var modeToggles = new List<UnityEngine.UI.Toggle>();
            for (int i = 0; i < palette.ModeToggleCount; i++) modeToggles.Add(palette.GetModeToggle(i));

            int active = 0;
            foreach (var toggle in modeToggles) if (toggle.isOn) active++;

            Assert.That(active, Is.EqualTo(1), "ちょうど 1 つが選択されている（ToggleGroup）");
            Assert.That(palette.GetModeToggle((int)Mrocks.App.Interaction.PlacementMode.Place).isOn, Is.True);
        }

        /// <summary>配置コントローラのモードがパレットから反映されること。</summary>
        [UnityTest]
        public IEnumerator PaletteMode_IsApplied_ToPlacementController()
        {
            AppRoot appRoot = Object.FindAnyObjectByType<AppRoot>();
            var palette = Object.FindAnyObjectByType<Mrocks.App.UI.BlockPalettePanelView>(
                FindObjectsInactive.Include);
            var placement = Object.FindAnyObjectByType<Mrocks.App.Interaction.BlockPlacementController>(
                FindObjectsInactive.Include);

            Assert.That(appRoot, Is.Not.Null);
            Assert.That(palette, Is.Not.Null);
            Assert.That(placement, Is.Not.Null);

            for (int i = 0; i < 10; i++) yield return null;

            // 削除モードへ切り替える（UI の発火経路を通す）。
            UnityEngine.UI.Toggle deleteToggle =
                palette.GetModeToggle((int)Mrocks.App.Interaction.PlacementMode.Delete);

            Assert.That(deleteToggle, Is.Not.Null);
            deleteToggle.isOn = true;

            yield return null;

            Assert.That(placement.Mode, Is.EqualTo(Mrocks.App.Interaction.PlacementMode.Delete),
                "パレットの選択が配置コントローラへ流れる");

            // 後続テストへ影響しないよう戻す。
            palette.GetModeToggle((int)Mrocks.App.Interaction.PlacementMode.Place).isOn = true;
            yield return null;

            Assert.That(placement.Mode, Is.EqualTo(Mrocks.App.Interaction.PlacementMode.Place));
        }

        /// <summary>
        /// グリッドは床のみ（縦面なし）で、<b>床が無いときは ±10m の矩形</b>に広がること。
        /// ユーザー決定 2026-11-29/30。設計 03 §1.6.5.6。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>実機指摘の回帰（`findings.md` §19.1 / §23）。</b>旧実装は縦面 2 枚（高さ 3m）が
        /// ユーザーの目の前と真横を横切っていて「グリッドが小さい」と見えていた。
        /// さらに ±5m では実際の操作位置から遠すぎたため ±10m へ広げた。
        /// メッシュの bounds で<b>高さ 0・広さ 20m</b> を固定する。
        /// </para>
        /// <para>
        /// <b>Phase 19 で 2 本に分割した（設計 03 §1.6.5.6）。</b>シーンに MRUK が居るため床が
        /// 検出されるとクリップされ、162 本にならない。ここでは
        /// <see cref="Mrocks.App.World.WorldRenderer.SetFloor"/> に <c>null</c> を渡して
        /// 「床が無い」状態を明示的に作り、<b>矩形の仕様</b>だけを固定する
        /// （MRUK の有無に依存させない）。ポリゴン版は次テストが担う。
        /// </para>
        /// </remarks>
        [UnityTest]
        public IEnumerator GridRoot_Mesh_IsFloorOnly_WhenFloorUnavailable()
        {
            var grid = Object.FindAnyObjectByType<Mrocks.App.World.GridLineRenderer>(
                FindObjectsInactive.Include);
            var renderer = Object.FindAnyObjectByType<Mrocks.App.World.WorldRenderer>(
                FindObjectsInactive.Include);

            Assert.That(grid, Is.Not.Null, "GridLineRenderer がシーンにありません。");
            Assert.That(renderer, Is.Not.Null, "WorldRenderer がシーンにありません。");

            for (int i = 0; i < 10; i++) yield return null;

            // 床が無い（未検出）状態を明示する。Scene に MRUK が居ても矩形の仕様は変わらない。
            renderer.SetFloor(null);
            yield return null;

            Assert.That(grid.LineCount, Is.EqualTo(Mrocks.App.World.GridLineSpec.TotalLineCount));
            Assert.That(grid.LineCount, Is.EqualTo(162), "±10m を 0.25m 刻みで 81 本 × 2 方向");

            var filter = grid.GetComponent<MeshFilter>();
            Assert.That(filter, Is.Not.Null);
            Assert.That(filter.sharedMesh, Is.Not.Null, "メッシュが作られていません。");

            Bounds bounds = filter.sharedMesh.bounds;

            // 主線（0.5m の倍数）だけでも ±10m の範囲を覆う。
            Assert.That(bounds.size.x, Is.EqualTo(20f).Within(1e-2f), $"bounds.x = {bounds.size.x}");
            Assert.That(bounds.size.z, Is.EqualTo(20f).Within(1e-2f), $"bounds.z = {bounds.size.z}");

            // 板ポリゴンは床から 1mm 浮く（Z ファイティング回避）。高さはそれだけ。
            Assert.That(bounds.size.y, Is.EqualTo(0f).Within(1e-2f),
                $"グリッドに高さがある（縦面が残っている）: {bounds.size}");

            // 全頂点がほぼ床上にあること（bounds だけでなく実データで確認）。
            foreach (Vector3 v in filter.sharedMesh.vertices)
            {
                Assert.That(v.y, Is.EqualTo(0f).Within(1e-2f), $"Y が床から離れている頂点: {v}");
            }

            // 後続テストへ影響しないよう、service が持っている床へ戻す（PlayMode は 1 シーンを使い回す）。
            RestoreFloorFromService();
            yield return null;
        }

        /// <summary>
        /// <b>床ポリゴンを渡すとグリッドがその内側にクリップされる</b>（設計 03 §1.6.5 / 不変条件 I41）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>MRUK の検出結果に依存させない。</b>Simulator の Prefab データソースは部屋を返すが、
        /// その形は環境依存なので、ここでは<b>既知の矩形（±4m × ±3m）を注入</b>して
        /// 「ポリゴンの内側だけに線が引かれる」ことだけを固定する。
        /// </para>
        /// <para>
        /// <b>後続テストへの影響を残さない。</b>最後に <c>SetFloor(null)</c> で矩形へ戻す
        /// （PlayMode は 1 シーンを使い回すため）。
        /// </para>
        /// </remarks>
        [UnityTest]
        public IEnumerator GridRoot_Mesh_IsClipped_InsideFloorPolygon()
        {
            var grid = Object.FindAnyObjectByType<Mrocks.App.World.GridLineRenderer>(
                FindObjectsInactive.Include);
            var renderer = Object.FindAnyObjectByType<Mrocks.App.World.WorldRenderer>(
                FindObjectsInactive.Include);

            Assert.That(grid, Is.Not.Null, "GridLineRenderer がシーンにありません。");
            Assert.That(renderer, Is.Not.Null, "WorldRenderer がシーンにありません。");

            for (int i = 0; i < 10; i++) yield return null;

            // 原点を 0 に固定した既知の矩形。yaw 0 なのでワールド = フレームローカル。
            var frame = new Mrocks.Core.Grid.GridFrame
            {
                Origin = Vector3.zero,
                YawDegrees = 0f
            };

            var boundary = new List<Vector2>
            {
                new Vector2(-4f, -3f), new Vector2(4f, -3f),
                new Vector2(4f, 3f), new Vector2(-4f, 3f)
            };

            var floor = Mrocks.Core.Grid.FloorRegion.Create(0f, boundary);

            grid.Rebuild(frame, floor.BoundaryXZ);
            yield return null;

            Assert.That(grid.LineCount, Is.GreaterThan(0), "ポリゴン内に線が引かれている");
            Assert.That(grid.LineCount, Is.LessThan(Mrocks.App.World.GridLineSpec.TotalLineCount),
                "矩形より少ない本数（クリップされている）");

            var filter = grid.GetComponent<MeshFilter>();
            Assert.That(filter, Is.Not.Null);
            Assert.That(filter.sharedMesh, Is.Not.Null, "メッシュが作られていません。");

            Bounds bounds = filter.sharedMesh.bounds;
            Assert.That(bounds.size.x, Is.LessThanOrEqualTo(8f + 1e-2f), $"bounds.x = {bounds.size.x}");
            Assert.That(bounds.size.z, Is.LessThanOrEqualTo(6f + 1e-2f), $"bounds.z = {bounds.size.z}");
            Assert.That(bounds.size.y, Is.EqualTo(0f).Within(1e-2f), "床のみ（縦面なし）");

            // ★全頂点がポリゴンの内側（境界含む）にあること。Transform が原点・yaw を表すので
            //   ローカル座標をワールドへ戻してから判定する。
            //
            //   ★許容値が要る理由: グリッドは「幅を持つ板ポリゴン」なので、線の中心がポリゴンの
            //   境界ちょうど（z = -3 など）にあるとき、板の半分（主線で 3mm）が外側へはみ出す。
            //   クリップは線の中心線に対して行う仕様なので、判定は板の半幅だけ広げた矩形で行う。
            float tolerance = GridSpec.DisplayMajorLineWidthMeters * 0.5f + 1e-3f;
            Rect allowed = floor.BoundsXZ;
            allowed.xMin -= tolerance;
            allowed.xMax += tolerance;
            allowed.yMin -= tolerance;
            allowed.yMax += tolerance;

            foreach (Vector3 v in filter.sharedMesh.vertices)
            {
                Vector3 world = frame.LocalToWorld(new Vector3(v.x, 0f, v.z));

                Assert.That(
                    allowed.Contains(new Vector2(world.x, world.z)),
                    Is.True,
                    $"ポリゴンの外に線が出ている: world=({world.x:0.###}, {world.z:0.###})");
            }

            // 後続テストへ影響しないよう、service が持っている床（MRUK の検出結果 or フォールバック）へ戻す。
            // ★ここで SetFloor(null) のままにすると、以降のテスト（PlatformImplementations_AreResolved）が
            //   「WorldRenderer が床を受け取っていない」で落ちる（PlayMode は 1 シーンを使い回す）。
            RestoreFloorFromService();
            yield return null;
        }

        /// <summary>
        /// <b>Phase 23（I47）: 新規ワールドの原点の高さは、検出した床の高さと一致する。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>これが今回の不具合の検出器</b>（「ブロックを置ける床面が実際の床より下で、
        /// 最初のブロックが沈む」。<c>findings.md</c> §30）。修正前は
        /// <c>AppRoot.GetHeadPosition</c> が y を 0 に落とし、<c>GridFrame.AtFeet</c> も
        /// y を捨てていたので、床が y=0 に無い部屋では原点が現実の床と合わなかった。
        /// </para>
        /// <para>
        /// <b>Simulator でも意味を持つテスト:</b> Simulator の床（MRUK の Prefab データソース）が
        /// y = 0 にあるなら両辺が 0 で一致し、「<c>GetHeadPosition</c> が床の高さを渡す」経路が
        /// 生きていることを確認できる。床が y ≠ 0 なら<b>その値がそのまま原点に入る</b>ことを確認できる。
        /// <b>どちらでも落ちない</b>のがこのテストの要件（環境依存で落とさない）。
        /// </para>
        /// <para>
        /// <b>許容値 1mm は <see cref="Mrocks.Core.Grid.GridFrame.HeightEpsilonMeters"/></b>
        /// （設計 02 §2.1.2 (g) の食い違い検出と同じ桁）。
        /// </para>
        /// </remarks>
        [UnityTest]
        public IEnumerator Frame_OriginY_MatchesDetectedFloorHeight()
        {
            AppRoot appRoot = Object.FindAnyObjectByType<AppRoot>();
            Assert.That(appRoot, Is.Not.Null, "AppRoot がシーンにありません。");

            for (int i = 0; i < 10; i++) yield return null;

            appRoot.RequestNewWorld();
            yield return null;

            Assert.That(appRoot.StateMachine.State, Is.EqualTo(AppState.WorldEditing), "編集モードへ入る");
            Assert.That(appRoot.Session, Is.Not.Null, "セッションが作られていない");

            // 起動直後の床（MRUK の検出結果 or フォールバック）。
            appRoot.RefreshFloor();
            yield return null;

            var service = Object.FindAnyObjectByType<Mrocks.App.World.FloorSurfaceService>(
                FindObjectsInactive.Include);
            Assert.That(service, Is.Not.Null, "FloorSurfaceService がシーンにありません。");
            Assert.That(service.Floor, Is.Not.Null, "床は null にならない（I44）");

            float expected = service.Floor.HeightMeters;
            float actual = appRoot.Session.World.Frame.Origin.y;

            Assert.That(actual, Is.EqualTo(expected).Within(Mrocks.Core.Grid.GridFrame.HeightEpsilonMeters),
                $"I47: 原点の高さ {actual:0.####}m が検出した床の高さ {expected:0.####}m と一致しない");

            // 原点の高さがそのまま「最初のブロックの底面」になる（沈まない）。
            Vector3 firstBlockMin =
                appRoot.Session.World.Frame.CellMinToWorld(Mrocks.Core.Model.Int3.Zero);
            Assert.That(firstBlockMin.y, Is.EqualTo(expected).Within(
                    Mrocks.Core.Grid.GridFrame.HeightEpsilonMeters),
                "最初のブロックの底面が現実の床に来る（沈まない）");

            yield return ReturnToStartupMenu(appRoot);
        }

        /// <summary>
        /// <see cref="Mrocks.App.World.FloorSurfaceService"/> が持っている床を <see cref="Mrocks.App.World.WorldRenderer"/> へ戻す。
        /// </summary>
        /// <remarks>
        /// <b>矩形（<c>null</c>）で戻してはいけない。</b>PlayMode は 1 シーンを使い回すので、
        /// 後続テストが「WorldRenderer が床を受け取っていない」で落ちる（実測で踏んだ）。
        /// </remarks>
        private static void RestoreFloorFromService()
        {
            var renderer = Object.FindAnyObjectByType<Mrocks.App.World.WorldRenderer>(
                FindObjectsInactive.Include);
            var service = Object.FindAnyObjectByType<Mrocks.App.World.FloorSurfaceService>(
                FindObjectsInactive.Include);

            if (renderer != null && service != null) renderer.SetFloor(service.Floor);
        }
    }
}
