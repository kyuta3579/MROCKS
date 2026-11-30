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

        [UnityTest]
        public IEnumerator PlatformImplementations_AreResolved()
        {
            AppRoot appRoot = Object.FindAnyObjectByType<AppRoot>();
            Assert.That(appRoot, Is.Not.Null);

            yield return null;

            Assert.That(appRoot.OcclusionProvider, Is.Not.Null, "IOcclusionProvider 未配線");
            Assert.That(appRoot.Lifecycle, Is.Not.Null, "IAppLifecycleSource 未配線");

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
        /// グリッドは床のみ（縦面なし）で、±10m に広がること。ユーザー決定 2026-11-29/30。
        /// </summary>
        /// <remarks>
        /// <b>実機指摘の回帰（`findings.md` §19.1 / §23）。</b>旧実装は縦面 2 枚（高さ 3m）が
        /// ユーザーの目の前と真横を横切っていて「グリッドが小さい」と見えていた。
        /// さらに ±5m では実際の操作位置から遠すぎたため ±10m へ広げた。
        /// メッシュの bounds で<b>高さ 0・広さ 20m</b> を固定する。
        /// </remarks>
        [UnityTest]
        public IEnumerator GridRoot_Mesh_IsFloorOnlyAndTwentyMetersWide()
        {
            var grid = Object.FindAnyObjectByType<Mrocks.App.World.GridLineRenderer>(
                FindObjectsInactive.Include);

            Assert.That(grid, Is.Not.Null, "GridLineRenderer がシーンにありません。");

            for (int i = 0; i < 10; i++) yield return null;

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
        }
    }
}
