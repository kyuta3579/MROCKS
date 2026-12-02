namespace Mrocks.App.Bootstrap
{
    using UnityEngine;
    using System.Collections.Generic;
    using Mrocks.App.Interaction;
    using Mrocks.App.Lifecycle;
    using Mrocks.App.Localization;
    using Mrocks.App.UI;
    using Mrocks.App.World;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using Mrocks.Core.Session;
    using Mrocks.Core.Spec;
    using Mrocks.Core.Storage;
    using Mrocks.Platform;

    /// <summary>
    /// アプリの唯一のエントリポイント。<see cref="AppStateMachine"/> を駆動し、
    /// 画面の表示切替・ワールドの生成 / 読込 / 保存・入力の有効化を一手に握る。設計 01 §3 / §8。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>DI コンテナを使わない。</b>ISDK の流儀に合わせ、シリアライズ参照 + 素のフィールド注入で束ねる
    /// （設計 01 §5.7）。壊れたら Inspector で即座に分かることを優先する。
    /// </para>
    /// <para>
    /// <b>プラットフォーム実装を知らない。</b><see cref="IOcclusionProvider"/> /
    /// <see cref="IAppLifecycleSource"/> を <see cref="UnityEngine.Object"/> +
    /// <see cref="Oculus.Interaction.InterfaceAttribute"/> で受け取り、実行時に interface へキャストする。
    /// これにより <c>MROCKS.App</c> の asmdef に <c>MROCKS.Platform.Quest</c> を足さずに済む（設計 01 §1.1 / §5.7）。
    /// </para>
    /// <para>
    /// <b>状態機械は副作用を持たない。</b>このクラスが event を購読して実際の処理を行う
    /// （ブロックの生成 / 保存 / 画面の表示）。遷移の判断はすべて <see cref="AppStateMachine"/> 側にある。
    /// </para>
    /// <para>
    /// <b>実行順:</b><see cref="ExecutionOrder"/>（-450）。リグの自動配線（-1000）と
    /// PlatformServices（-500）の後、<see cref="BlockRayRouter"/>（-400）の前（設計 01 §8）。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(ExecutionOrder)]
    public sealed class AppRoot : MonoBehaviour
    {
        /// <summary>設計 01 §8 の実行順。</summary>
        public const int ExecutionOrder = -450;

        // ------------------------------------------------------------------
        // プラットフォーム実装（interface 越しに受ける）
        // ------------------------------------------------------------------

        [Header("プラットフォーム実装（interface 越し）")]
        [SerializeField, Oculus.Interaction.Interface(typeof(IOcclusionProvider)),
         Tooltip("遮蔽の供給元。Quest では EnvironmentDepthOcclusionProvider")]
        private Object _occlusionProviderSource;

        [SerializeField, Oculus.Interaction.Interface(typeof(IAppLifecycleSource)),
         Tooltip("フォーカス / 中断の供給元。Quest では QuestAppLifecycleSource")]
        private Object _lifecycleSource;

        [SerializeField, Oculus.Interaction.Interface(typeof(IFloorSurfaceProvider)),
         Tooltip("床の供給元。Quest では MrukFloorSurfaceProvider")]
        private Object _floorSurfaceProviderSource;

        // ------------------------------------------------------------------
        // シーン参照
        // ------------------------------------------------------------------

        [Header("シーン参照")]
        [SerializeField, Tooltip("右手レイのルーター")]
        private BlockRayRouter _router;

        [SerializeField, Tooltip("ブロック配置")]
        private BlockPlacementController _placement;

        [SerializeField, Tooltip("ワールドの描画")]
        private WorldRenderer _worldRenderer;

        [SerializeField, Tooltip("起動ウィンドウ")]
        private StartupPanelView _startupPanel;

        [SerializeField, Tooltip("ブロックパレット")]
        private BlockPalettePanelView _palettePanel;

        [SerializeField, Tooltip("ツールパネル")]
        private ToolPanelView _toolPanel;

        [SerializeField, Tooltip("確認ダイアログ")]
        private ConfirmDialogView _confirmDialog;

        [SerializeField, Tooltip("トースト")]
        private StatusBannerView _statusBanner;

        [SerializeField, Tooltip("パネルの追従役。未設定ならシーン内から探す")]
        private UIFollow _uiFollow;

        [SerializeField, Tooltip("復旧用オートセーブ。セッションを自動で同期する")]
        private UnsavedChangesWatcher _unsavedChangesWatcher;

        [SerializeField, Tooltip("グリッドの床合わせと配置可否への配信。未設定ならシーン内から探す")]
        private FloorSurfaceService _floorService;

        [SerializeField, Tooltip("フォーカス連動の入力停止")]
        private InputFocusGate _inputFocusGate;

        [Header("挙動")]
        [SerializeField, Tooltip("起動時に遮蔽を有効化するか")]
        private bool _enableOcclusionOnStart = true;

        [SerializeField, Tooltip("起動時の遮蔽モード")]
        private OcclusionMode _occlusionMode = OcclusionMode.Soft;

        [SerializeField, Tooltip("操作ログを出すか")]
        private bool _logOperations = true;

        [SerializeField, Tooltip("StartupPanel を置く距離(m)")]
        private float _startupPanelDistance = PanelPlacement.DefaultDistance;

        private WorldRepository _repository;
        private WorldSession _session;
        private AppStateMachine _stateMachine;
        private IOcclusionProvider _occlusionProvider;
        private IAppLifecycleSource _lifecycle;
        private IFloorSurfaceProvider _floorProvider;

        /// <summary>言語の解決・保存・変更通知（設計 05 §4.3 / §7.3）。</summary>
        /// <remarks>
        /// <para>
        /// <b>現在言語を書き換えてよい唯一の経路。</b>パネルは <see cref="UiStrings"/> を読むだけで、
        /// ここ（<see cref="OnLanguageRequested"/> → <see cref="UiLanguageService.SetLanguage"/>）を
        /// 通してのみ言語が変わる（設計 05 §4.1）。<b>このクラスから <c>UiStrings</c> へ代入しない。</b>
        /// </para>
        /// <para>
        /// <b>テスト用の差し替え口を作らない。</b>EditMode は <see cref="StartupPanelView"/> と
        /// <see cref="UiLanguageService"/> を直接組み立てて検証する（<c>AppRoot</c> はシーン依存）。
        /// </para>
        /// </remarks>
        private UiLanguageService _languageService;

        /// <summary><see cref="SetSession"/> で購読したセッション（解除先を間違えないため保持）。</summary>
        private WorldSession _dirtySubscribedSession;

        /// <summary>起動時のオートセーブ復元の通知を 1 回だけ出すためのフラグ。</summary>
        private bool _autosavePromptShown;

        /// <summary>起動時の初期化に成功したか（保存ディレクトリが作れたか）。</summary>
        public bool IsInitialized { get; private set; }

        /// <summary>状態機械。テスト / 診断用。</summary>
        public AppStateMachine StateMachine => _stateMachine;

        /// <summary>編集中のセッション（未開始なら null）。</summary>
        public WorldSession Session => _session;

        /// <summary>保存先。</summary>
        public WorldRepository Repository => _repository;

        /// <summary>遮蔽の供給元（未設定なら null）。</summary>
        public IOcclusionProvider OcclusionProvider => _occlusionProvider;

        /// <summary>ライフサイクルの供給元（未設定なら null）。</summary>
        public IAppLifecycleSource Lifecycle => _lifecycle;

        /// <summary>床の供給元（未設定なら null）。</summary>
        /// <remarks>
        /// <b>未設定でも正常系。</b>床が無ければ足下平面（±10m）で全機能が動く
        /// （ユーザー決定 2026-11-30 / 設計 03 §1.6.4）。<c>IOcclusionProvider</c> と同じ扱い。
        /// </remarks>
        public IFloorSurfaceProvider FloorProvider => _floorProvider;

        /// <summary>床の配信役（未設定なら null）。</summary>
        public FloorSurfaceService FloorService => _floorService;

        /// <summary>言語サービス（<see cref="Awake"/> で生成済み）。</summary>
        /// <remarks>
        /// <b>診断 / PlayMode テスト用に公開する。</b>ここから <c>SetLanguage</c> を呼ぶ経路は作らない
        /// （UI の <see cref="StartupPanelView.LanguageRequested"/> が唯一の入口）。
        /// </remarks>
        public UiLanguageService LanguageService => _languageService;

        /// <summary>遮蔽の <see cref="IOcclusionProvider.TryEnable"/> の結果（未要求なら null）。</summary>
        /// <remarks>
        /// <b>「要求値」と「実際に効いているか」は別。</b>Simulator は深度を供給しないので、
        /// <see cref="OcclusionMode"/> が <see cref="OcclusionMode.Hard"/> でもここは <c>false</c> になる。
        /// </remarks>
        public bool? OcclusionEnableResult { get; private set; }

        /// <summary>現在の遮蔽モードの要求値（UI の 2 択と対になる）。</summary>
        /// <remarks>
        /// <b>要求値であり、実際に遮蔽が効いている保証ではない。</b>成否は
        /// <see cref="OcclusionEnableResult"/> を見る（設計 03 §4.4）。
        /// </remarks>
        public OcclusionMode OcclusionMode => _occlusionMode;

        // ------------------------------------------------------------------
        // Unity ライフサイクル
        // ------------------------------------------------------------------

        private void Awake()
        {
            ResolveReferences();

            _occlusionProvider = _occlusionProviderSource as IOcclusionProvider;
            _lifecycle = _lifecycleSource as IAppLifecycleSource;
            _floorProvider = _floorSurfaceProviderSource as IFloorSurfaceProvider;

            if (_occlusionProvider == null)
            {
                Debug.LogWarning(
                    "[MROCKS] AppRoot: IOcclusionProvider が未設定です。遮蔽なしで動作します。" +
                    "シーンに EnvironmentDepthOcclusionProvider を置き、AppRoot から参照してください。");
            }

            if (_lifecycle == null)
            {
                Debug.LogWarning(
                    "[MROCKS] AppRoot: IAppLifecycleSource が未設定です。" +
                    "シーンに QuestAppLifecycleSource を置き、AppRoot から参照してください。");
            }

            if (_floorProvider == null)
            {
                // 床が無くても動く（足下 ±10m で配置可能）。LogError にはしない（IOcclusionProvider と同じ）。
                Debug.LogWarning(
                    "[MROCKS] AppRoot: IFloorSurfaceProvider が未設定です。" +
                    "足下（±10m）のフォールバック床で動作します。" +
                    "シーンに MrukFloorSurfaceProvider を置き、AppRoot から参照してください。");
            }

            // 1) 保存先。Application.persistentDataPath は Android / Editor で別パスだが、
            //    どちらも「アプリ専用の永続領域」なので同じコードでよい（設計 02 §3.1）。
            _repository = new WorldRepository(Application.persistentDataPath, SystemWorldClock.Instance);
            IsInitialized = _repository.EnsureDirectories(out string error);

            if (!IsInitialized)
            {
                Debug.LogError($"[MROCKS] 保存ディレクトリを作れませんでした: {error}");
            }

            // 2) 状態機械。Boot から始まる。
            _stateMachine = new AppStateMachine();
            SubscribeStateMachine();

            // 2.5) 床を配線する（グリッドのクリップと配置可否へ配信）。
            //      service 自身の Awake（-420）は AppRoot（-450）より後なので、
            //      provider の受け渡しはここで済ませる（service 側は既に設定済みなら触らない）。
            WireFloor();

            // 2.8) 言語。パネルの BuildUi より前に現在言語を確定させる（設計 05 §7.3）。
            //      AppRoot（-450）は PanelView（0）より先に Awake を走らせるので、
            //      ここで初期化すれば最初の BuildUi が正しい言語で組まれる。
            _languageService = new UiLanguageService(
                new PlayerPrefsLanguagePreferenceStore(),
                UiLanguageService.DetectDeviceLanguage());

            // Initialize は Changed を発火しない（設計 05 §4.3）。初期表示は
            // InitializePanels の SetLanguageSelection で枠を合わせる。
            _languageService.Initialize();

            // 3) UI・入力の初期状態。全部隠しておく（Boot 中は何も見せない）。
            InitializePanels();
        }

        private void Start()
        {
            // 設計 01 §8: すべての Awake が終わってから Boot を完了させる。
            _stateMachine.NotifyInitialized(IsInitialized);

            // 遮蔽の有効化。非対応環境（macOS の Simulator）では false が返る = 正常系。
            if (_enableOcclusionOnStart) TryEnableOcclusion();

            // 床の初回取得（設計 01 §8 / 03 §1.6.4 の「① AppRoot.Start」）。
            // MrukFloorSurfaceProvider（-500）の Start より後なので、MRUK は既に初期化済み。
            RefreshFloor();
        }

        /// <summary>床を今すぐ取り直してグリッドへ反映する（起動時・原点再設定の直後）。</summary>
        /// <remarks>
        /// <b>例外を外へ出さない。</b><see cref="FloorSurfaceService.RefreshNow"/> は provider の
        /// 契約（例外を投げない）に守られているが、配信の受け手（<see cref="WorldRenderer"/>）が
        /// 万一投げても起動を止めない。
        /// </remarks>
        public void RefreshFloor()
        {
            if (_floorService == null) return;

            try
            {
                _floorService.RefreshNow();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[MROCKS] 床の取得に失敗しました。足下（±10m）で継続します: {e.Message}");
            }
        }

        private void OnDestroy()
        {
            UnsubscribeStateMachine();
            UnsubscribePanels();
            UnwireFloor();
        }

        // ------------------------------------------------------------------
        // 公開 API（UI から呼ばれる）
        // ------------------------------------------------------------------

        /// <summary>新規ワールドを作る（<c>StartupPanel</c> の「新規にワールドを作成」）。</summary>
        /// <remarks>
        /// <b>セッションの生成はここで行う。</b>状態機械は「遷移する」としか言わないので、
        /// 遷移の<b>前に</b>空ワールドを作って <see cref="WorldSession.BeginNew"/> し、
        /// <see cref="AppState.WorldEditing"/> の進入時点で <c>session.World</c> が存在する状態にする。
        /// 順序を逆にすると <c>OnStateChanged</c> が空のセッションを見てプレビューが出ない。
        /// </remarks>
        public void RequestNewWorld()
        {
            if (!IsInitialized || _stateMachine == null) return;
            if (_stateMachine.State != AppState.StartupMenu) return;

            CreateNewWorld();
            _stateMachine.RequestNewWorld();
        }

        /// <summary>保存済みワールドを読み込む（<c>StartupPanel</c> の一覧）。</summary>
        /// <remarks>
        /// 読込は同期なので、<see cref="AppStateMachine.RequestLoadWorld"/> →
        /// <see cref="LoadRequestedWorld"/> → <see cref="AppStateMachine.NotifyLoadFinished"/>
        /// を 1 回の呼び出しで完結させる。<c>WorldLoading</c> は 1 フレームも見えない。
        /// </remarks>
        public void RequestLoadWorld(string worldId)
        {
            if (!IsInitialized || _stateMachine == null) return;
            if (_stateMachine.State != AppState.StartupMenu) return;

            _stateMachine.RequestLoadWorld(worldId);

            if (_stateMachine.State == AppState.WorldLoading) LoadRequestedWorld();
        }

        /// <summary>保存する（<c>ToolPanel</c> の「保存」）。</summary>
        /// <remarks>
        /// 書込みは同期なので <see cref="AppStateMachine.RequestSave"/> →
        /// <see cref="SaveCurrentWorld"/> → <see cref="AppStateMachine.NotifySaveFinished"/>
        /// を 1 回で完結させる。<c>Saving</c> 状態は観測上ほぼ見えない。
        /// </remarks>
        public void RequestSave()
        {
            if (_stateMachine == null) return;

            _stateMachine.RequestSave();
            if (_stateMachine.State == AppState.Saving) SaveCurrentWorld();
        }

        /// <summary>編集モードを抜ける（<c>ToolPanel</c> の「編集モードを終了」）。</summary>
        public void RequestLeaveWorld()
        {
            if (_stateMachine == null) return;
            _stateMachine.RequestLeaveWorld(IsDirty);
        }

        /// <summary>アプリを終了する（<c>ToolPanel</c> / <c>StartupPanel</c> の「終了」）。</summary>
        public void RequestQuit()
        {
            if (_stateMachine == null) return;
            _stateMachine.RequestQuit(IsDirty);
        }

        /// <summary>原点を再設定する（<c>ToolPanel</c> の「原点を再設定」）。確認を挟む。</summary>
        public void RequestResetOrigin()
        {
            if (_stateMachine == null) return;
            _stateMachine.RequestResetOrigin();
        }

        /// <summary>
        /// 「Z 軸を正面に」を要求する（<c>ToolPanel</c> のボタン）。Phase 24 / 設計 03 §3.9。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>ブロックが無ければ確認せずに適用する</b>（設計 02 §2.5.8）。見た目が 1mm も変わらず、
        /// 「最初に作業の向きを決める」という一番よく使う流れで毎回 1 クリック増えるのを避ける。
        /// 判断は <c>BlockCount</c> を知っているこのクラスだけが行う
        /// （<see cref="ToolPanelView"/> も <see cref="AppStateMachine"/> も <c>WorldSession</c> を持たない）。
        /// </para>
        /// <para>
        /// <b>ブロックが 1 個以上なら確認を挟む。</b>影響が大きく（5m 先を 90° 回すと約 7.07m 動く）、
        /// 元に戻すボタンが無いため。
        /// </para>
        /// </remarks>
        public void RequestAlignYaw()
        {
            if (_stateMachine == null) return;

            int blockCount = _session?.World?.BlockCount ?? 0;
            if (blockCount == 0)
            {
                ApplyYawAlign();
                return;
            }

            // WorldEditing でなければ状態機械が警告して無視する（既存の RequestResetOrigin と同じ）。
            _stateMachine.RequestAlignYaw();
        }

        /// <summary>グリッド線の表示を切り替える（<c>ToolPanel</c> のトグル）。</summary>
        public void SetGridVisible(bool visible)
        {
            if (_worldRenderer != null) _worldRenderer.SetGridVisible(visible);
            if (_toolPanel != null) _toolPanel.SetGridVisible(visible);
        }

        /// <summary>
        /// 遮蔽モードを切り替える（<c>ToolPanel</c> の SOFT / HARD トグル）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>失敗しても例外を投げない。</b><see cref="IOcclusionProvider.TryEnable"/> は非対応環境で
        /// <c>false</c> を返すだけ（設計 01 §5.2 の契約 I7）。Simulator では深度が無いので常に
        /// <c>false</c> になるが、それは正常系であり、アプリは遮蔽なしで動き続ける。
        /// </para>
        /// <para>
        /// <b>要求値は成否に関わらず更新する。</b>「Hard を選んだのにトグルが Soft に戻る」と
        /// ユーザーの操作が無かったことになり、実機で深度が届いた瞬間にどちらで動くのかも
        /// 分からなくなる。要求は保持し、効いていないことはトーストで伝える。
        /// </para>
        /// <para>
        /// <b><see cref="OcclusionMode.Off"/> は <see cref="IOcclusionProvider.Disable"/> 経由。</b>
        /// <c>TryEnable(Off)</c> でも Quest 実装は <c>Disable()</c> を呼ぶが、provider が null の
        /// ときに切れないと困るので、こちらで分岐して明示的に切る。UI に Off は無い（コードからのみ）。
        /// </para>
        /// </remarks>
        public void SetOcclusionMode(OcclusionMode mode)
        {
            _occlusionMode = mode;

            bool applied;
            if (mode == OcclusionMode.Off)
            {
                _occlusionProvider?.Disable();
                applied = true;
            }
            else if (_occlusionProvider != null)
            {
                applied = _occlusionProvider.TryEnable(mode);
            }
            else
            {
                // provider が無い = 遮蔽の手段が無い。要求値だけ保持して「使えない」と伝える。
                applied = false;
            }

            OcclusionEnableResult = applied;

            // トーストの前にトグルを合わせる（見た目と文言が食い違う瞬間を作らない）。
            // SetIsOnWithoutNotify なので OcclusionModeChanged は再発火しない。
            if (_toolPanel != null) _toolPanel.SetOcclusionMode(mode);

            ShowToast(OcclusionModeLabel.Describe(mode, applied));

            Log(applied
                ? $"遮蔽モードを切り替えました（mode={mode}）"
                : $"遮蔽モードを要求しましたが、この環境では使えません（mode={mode}）。遮蔽なしで動作します。");
        }

        /// <summary>未保存か。セッションが無ければ <c>false</c>。</summary>
        public bool IsDirty => _session != null && _session.IsDirty;

        /// <summary>
        /// 起動時に復旧ファイルがあればトーストで知らせる。
        /// <b>自動では復元しない</b>（設計 03 §5.3 の W-7。ユーザーの明示操作にする）。
        /// </summary>
        /// <remarks>
        /// <b>失敗しても何も言わない。</b>オートセーブは「あると嬉しい」控えなので、
        /// 読めないことをユーザーへ報告する価値が無い（破損は次回の保存で上書きされる）。
        /// </remarks>
        public bool TryNotifyAutosave(string worldId)
        {
            if (_repository == null || string.IsNullOrEmpty(worldId)) return false;
            if (!_repository.TryLoadAutosave(worldId, out WorldData autosaved)) return false;

            // 「保存済みを読み込むと反映できます」は嘘だった（LoadRequestedWorld は worlds/*.json しか読まない）。
            // 実際の復元導線は起動時の確認ダイアログ 1 本にした（レビュー N-3）。
            ShowToast(UiStrings.Format(UiStringId.Toast_AutosaveDetected, autosaved.BlockCount));
            return true;
        }

        // ------------------------------------------------------------------
        // 状態機械の購読
        // ------------------------------------------------------------------

        private void SubscribeStateMachine()
        {
            _stateMachine.StateChanged += OnStateChanged;
            _stateMachine.ConfirmRequested += OnConfirmRequested;
            _stateMachine.ConfirmClosed += OnConfirmClosed;
            _stateMachine.QuitRequested += OnQuitRequested;
            _stateMachine.OriginResetApproved += OnOriginResetApproved;
            _stateMachine.YawAlignApproved += OnYawAlignApproved;
            _stateMachine.DiscardApproved += OnDiscardApproved;
            _stateMachine.RestoreAutosaveApproved += OnRestoreAutosaveApproved;
            _stateMachine.RestoreAutosaveDeclined += OnRestoreAutosaveDeclined;
        }

        private void UnsubscribeStateMachine()
        {
            if (_stateMachine == null) return;

            _stateMachine.StateChanged -= OnStateChanged;
            _stateMachine.ConfirmRequested -= OnConfirmRequested;
            _stateMachine.ConfirmClosed -= OnConfirmClosed;
            _stateMachine.QuitRequested -= OnQuitRequested;
            _stateMachine.OriginResetApproved -= OnOriginResetApproved;
            _stateMachine.YawAlignApproved -= OnYawAlignApproved;
            _stateMachine.DiscardApproved -= OnDiscardApproved;
            _stateMachine.RestoreAutosaveApproved -= OnRestoreAutosaveApproved;
            _stateMachine.RestoreAutosaveDeclined -= OnRestoreAutosaveDeclined;
        }

        private void OnStateChanged(AppState from, AppState to)
        {
            Log($"状態: {from} → {to}");

            // 一時状態（WorldLoading / Saving）は前後の定常状態と同じパネルを出す。
            switch (to)
            {
                case AppState.Boot:
                    ShowAllPanels(false);
                    break;

                case AppState.StartupMenu:
                    EnterStartupMenu(from);
                    break;

                case AppState.WorldLoading:
                    // 読込は同期。パネルは StartupMenu のまま（失敗したらそこへ戻る）。
                    ShowLoadingBanner();
                    break;

                case AppState.WorldEditing:
                    EnterWorldEditing();
                    break;

                case AppState.Saving:
                    // パネルは編集モードのまま。結果は StatusBanner で知らせる。
                    if (_placement != null) _placement.IsEnabled = false;
                    break;

                case AppState.Quitting:
                    ShowAllPanels(false);
                    break;
            }

            // 状態が変わったら、フォーカスゲート側の配置許可も追従させる（レビュー N-1）。
            // ゲートは開けたまま配置だけを止める/再開する。
            if (_inputFocusGate != null) _inputFocusGate.RefreshPlacementPermission();
        }

        // ------------------------------------------------------------------
        // 各状態の進入
        // ------------------------------------------------------------------

        private void EnterStartupMenu(AppState from)
        {
            // 編集モードから戻ってきたなら、編集していたワールドを手放す。
            if (from == AppState.WorldEditing || from == AppState.Saving)
            {
                // 旧セッションの購読を必ず外す（レビュー N-4）。SetSession(null, ...) で
                // UnsavedChangesWatcher 側も旧セッションを手放す。
                SetSession(null, _repository);

                if (_worldRenderer != null) _worldRenderer.Render(null);
            }

            // ★手元パネルを先に隠す。順序が逆だと、編集モードから戻った直後の
            //   PlacePanelAvoidingOverlap が「まだ表示中の ToolPanel」を避けて起動パネルを
            //   横へずらしてしまい、直後に ToolPanel が消えて不自然な位置に残る
            //   （設計 03 §3.8.6 の「起動時は他にパネルが無い」を順序でも保証する）。
            if (_palettePanel != null) _palettePanel.SetVisible(false);
            if (_toolPanel != null) _toolPanel.SetVisible(false);

            if (_startupPanel != null)
            {
                // 言語の選択枠を表示前に合わせる（設計 05 §7.3 / T3 要件 11）。
                // 編集モード中に言語が挟まる経路は今は無いが、表示のたびに正典から引く。
                _startupPanel.SetLanguageSelection(CurrentLanguage);

                // 非アクティブから戻すと Awake → BuildUi が走るので、中身の差し替えはその後。
                _startupPanel.SetVisible(true);
                _startupPanel.SetWorlds(ListWorlds());
                _startupPanel.ShowError(string.Empty);

                // 経路を PlacePanelAvoidingOverlap に一本化しておく（設計 03 §3.8.6）。
                // ここで重なり相手が居るのは「復元確認が開いたまま起動メニューへ戻った」場合だけ。
                PlacePanelAvoidingOverlap(_startupPanel, _startupPanelDistance);
            }

            // 起動メニューでは入力（レイ）を止めない。UI だけを操作できる状態にする。
            // ただしブロック配置は止める（ワールドが無いのでプレビューも出ない）。
            if (_placement != null) _placement.IsEnabled = false;
            if (_router != null) _router.SetInputEnabled(true);

            if (_worldRenderer != null) _worldRenderer.SetGridVisible(false);

            // 復旧ファイルがあれば「復元しますか？」を出す（設計 03 §5.3 の W-7。自動復元はしない）。
            PromptRestoreAutosaveIfAny();
        }

        /// <summary>
        /// 起動時にオートセーブがあれば <see cref="ConfirmReason.RestoreAutosave"/> の確認を出す。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>1 回だけ出す。</b>編集モードから戻るたびに聞き直すと、ユーザーが「復元しない」を
        /// 選んだ直後にまた同じ問いが出る。起動時の 1 回に限る。
        /// </para>
        /// <para>
        /// <b>複数件あれば最新 1 件を提示する。</b>ワールドは 1 つしか開けないので、
        /// 候補を並べても選びようがない。他は次回以降に残る（「復元しない」で消えるのも 1 件だけ）。
        /// </para>
        /// </remarks>
        private void PromptRestoreAutosaveIfAny()
        {
            if (_autosavePromptShown || _repository == null || _stateMachine == null) return;

            string autosaveWorldId = FindLatestAutosaveWorldId();
            if (string.IsNullOrEmpty(autosaveWorldId)) return;

            // 状態機械が受け付けない（Boot のまま / 確認中）なら、ここでは何もしない。
            // フラグは立てないので、次に StartupMenu へ入ったときに再試行される。
            _autosavePromptShown = _stateMachine.RequestRestoreAutosave(autosaveWorldId);
        }

        /// <summary>オートセーブのうち最も新しい 1 件のワールド ID。無ければ null。</summary>
        private string FindLatestAutosaveWorldId()
        {
            if (_repository == null) return null;

            string directory = _repository.AutosaveDirectory;
            if (!System.IO.Directory.Exists(directory)) return null;

            string[] files;
            try
            {
                files = System.IO.Directory.GetFiles(directory, "*" + AutosaveExtension);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[MROCKS] オートセーブの一覧を読めませんでした: {e.Message}");
                return null;
            }

            if (files.Length == 0) return null;

            string latest = null;
            System.DateTime latestTime = System.DateTime.MinValue;

            for (int i = 0; i < files.Length; i++)
            {
                System.DateTime written;
                try
                {
                    written = System.IO.File.GetLastWriteTimeUtc(files[i]);
                }
                catch (System.Exception)
                {
                    continue;
                }

                if (latest != null && written <= latestTime) continue;

                string name = System.IO.Path.GetFileName(files[i]);
                latest = name.Substring(0, name.Length - AutosaveExtension.Length);
                latestTime = written;
            }

            return latest;
        }

        /// <summary>オートセーブの拡張子。<see cref="WorldRepository"/> と一致させる。</summary>
        private const string AutosaveExtension = ".autosave.json";

        private void EnterWorldEditing()
        {
            if (_startupPanel != null) _startupPanel.SetVisible(false);
            if (_palettePanel != null) _palettePanel.SetVisible(true);
            if (_toolPanel != null) _toolPanel.SetVisible(true);

            // 編集モードでは配置を有効化し、レイを通す。
            // フォーカスが落ちている（Universal Menu 中など）なら通さない（レビュー N-1）。
            if (_placement != null) _placement.IsEnabled = IsInputGateOpen;
            if (_router != null) _router.SetInputEnabled(IsInputGateOpen);

            // グリッドは既定で出す（設計 01 §3.4 の「グリッド表示」トグルの初期値）。
            SetGridVisible(true);
            ApplyPaletteToPlacement();

            // 遮蔽モードのトグルをシリアライズ値に合わせる（表示だけ。イベントは出ない）。
            if (_toolPanel != null) _toolPanel.SetOcclusionMode(_occlusionMode);

            if (_uiFollow != null && _uiFollow.Eye != null)
            {
                // パレットは右手前、ツールは左手前に置く（設計 01 §3.4）。
                PlaceHandsPanels(_uiFollow.Eye);
            }

            if (_worldRenderer != null && _session?.World != null) _worldRenderer.Render(_session.World);
        }

        /// <summary>
        /// パレット / ツールパネルを両手の前に置く。手の Transform を型参照できないので、
        /// 目線を基準に「右手側」「左手側」へずらす（UI を掴んで動かせることは維持）。
        /// </summary>
        /// <remarks>
        /// <b>距離 0.45m / 左右 0.30m / 下 0.22m。</b>手元に寄せすぎると視界が埋まり、
        /// 遠すぎると読めない。0.45m は Quest の快適な近距離（0.35–0.75m）の中間で、
        /// パネル幅 0.29m × 2 + 間隔 0.6m が視界 90° に収まる。
        /// </remarks>
        private void PlaceHandsPanels(Transform eye)
        {
            Vector3 forward = PanelPlacement.HorizontalForward(eye.forward);
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            Vector3 basePos = eye.position + forward * 0.45f - Vector3.up * 0.22f;

            if (_palettePanel != null)
            {
                _palettePanel.transform.position = basePos + right * 0.30f;
                _palettePanel.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            }

            if (_toolPanel != null)
            {
                _toolPanel.transform.position = basePos - right * 0.30f;
                _toolPanel.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            }
        }

        // ------------------------------------------------------------------
        // 確認ダイアログ
        // ------------------------------------------------------------------

        private void OnConfirmRequested(ConfirmReason reason)
        {
            if (_palettePanel != null) _palettePanel.SetVisible(false);

            if (_confirmDialog != null)
            {
                // 非アクティブから戻すと Awake → BuildUi が走るので、Show はその後。
                _confirmDialog.SetVisible(true);
                _confirmDialog.Show(reason);

                // 0.7m 固定をやめ、表示中のパネルと重ならない位置を選ぶ（設計 03 §3.8.6）。
                // 起動直後は StartupPanel、編集モードでは ToolPanel が残っている。
                PlacePanelAvoidingOverlap(_confirmDialog, 0.7f);
            }

            // 背面の入力とレイを止める（ダイアログ自身は操作できる）。
            if (_router != null) _router.SetInputEnabled(false);
            if (_placement != null) _placement.IsEnabled = false;
        }

        private void OnConfirmClosed()
        {
            if (_confirmDialog != null) _confirmDialog.SetVisible(false);

            // 背面が編集モードなら戻す。
            if (_stateMachine != null && _stateMachine.State == AppState.WorldEditing)
            {
                if (_palettePanel != null) _palettePanel.SetVisible(true);
                if (_router != null) _router.SetInputEnabled(IsInputGateOpen);
                if (_placement != null) _placement.IsEnabled = IsInputGateOpen;
            }
            else if (_stateMachine != null && _stateMachine.State == AppState.StartupMenu)
            {
                // 起動メニューが背面（オートセーブの復元確認・終了確認）。UI 操作は通す。
                if (_router != null) _router.SetInputEnabled(true);
                if (_placement != null) _placement.IsEnabled = false;
            }
        }

        // ------------------------------------------------------------------
        // 状態機械の副作用
        // ------------------------------------------------------------------

        /// <summary>新規ワールドの生成。<c>WorldEditing</c> へ入る直前に呼ばれる。</summary>
        /// <remarks>
        /// <b>原点の高さは <see cref="GetHeadPosition"/> が返す「検出した床の高さ」</b>を使う。
        /// <see cref="GridFrame.AtFeet"/>（y=0）ではなく <see cref="GridFrame.AtFeetOnFloor"/> を通すのは、
        /// 「現実の床を原点にする」経路をコードで 1 つに限定するため（不変条件 I46 / I47）。
        /// </remarks>
        private void CreateNewWorld()
        {
            Vector3 head = GetHeadPosition();
            string id = _repository.NewWorldId();

            var world = new WorldData
            {
                Id = id,
                DisplayName = NextDisplayName(),
                Frame = GridFrame.AtFeetOnFloor(head, head.y),
                Blocks = new System.Collections.Generic.List<BlockData>(),
                CreatedUtc = string.Empty,
                ModifiedUtc = string.Empty
            };

            var session = new WorldSession();
            session.BeginNew(world);

            SetSession(session, _repository);
            Log($"新規ワールドを作成しました: id={id} origin={world.Frame.Origin}");
        }

        /// <summary>保存済みワールドの読込。<c>NotifyLoadFinished</c> を呼ぶ。</summary>
        private void LoadRequestedWorld()
        {
            string worldId = _stateMachine.RequestedWorldId;

            if (string.IsNullOrEmpty(worldId))
            {
                _startupPanel?.ShowError(UiStrings.Get(UiStringId.Startup_NoSelectionError));
                _stateMachine.NotifyLoadFinished(false);
                return;
            }

            LoadResult result = _repository.Load(worldId);

            if (!result.IsOk)
            {
                // Message は日本語のログ用文字列。UI へは理由から訳した文言を出す（設計 05 §3.6）。
                _startupPanel?.ShowError(LoadFailureLabel.Describe(result));

                // 退避先（corrupt/ へ移動した等）は翻訳対象外の診断情報なので、UI ではなくログへ出す。
                // ここを落とすと「ファイルが壊れている」しか伝わらず、自分のワールドが
                // corrupt/ へ移動されたことをユーザーもサポートも知れない（レビュー指摘 N-2）。
                Log($"ワールドを読み込めませんでした: id={worldId} reason={result.Reason} message={result.Message}");

                _stateMachine.NotifyLoadFinished(false);
                return;
            }

            var session = new WorldSession();
            session.BeginLoaded(result.World);

            SetSession(session, _repository);
            _startupPanel?.ShowError(string.Empty);
            Log($"ワールドを読み込みました: id={worldId} blocks={result.World.BlockCount} skipped={result.SkippedBlocks}");

            // 一部のブロックが不正で読み飛ばされたことを伝える（設計 05 §3.6）。
            // Message はログ用の日本語なので UI には出さない。
            if (result.SkippedBlocks > 0)
            {
                ShowToast(UiStrings.Format(UiStringId.Toast_LoadSkippedBlocks, result.SkippedBlocks));
            }

            _stateMachine.NotifyLoadFinished(true);
        }

        private void SaveCurrentWorld()
        {
            if (_session?.World == null)
            {
                _stateMachine.NotifySaveFinished(false);
                return;
            }

            bool ok = _repository.Save(_session.World, out string error);

            if (ok)
            {
                _session.MarkSaved();
                _repository.DeleteAutosave(_session.World.Id, out _);
                ShowToast(UiStrings.Get(UiStringId.Toast_SaveOk));
                Log($"ワールドを保存しました: id={_session.World.Id} blocks={_session.World.BlockCount}");
            }
            else
            {
                ShowToast(UiStrings.Get(UiStringId.Toast_SaveFailed));
                Debug.LogError($"[MROCKS] 保存に失敗しました: {error}");
            }

            _stateMachine.NotifySaveFinished(ok);
        }

        private void OnQuitRequested()
        {
            Log("終了要求を受け取りました。");

            // 終了前に復旧用オートセーブを書く（書けるなら）。
            _unsavedChangesWatcher?.TryAutosave("Quit");

#if UNITY_EDITOR
            // Editor で Application.Quit を呼んでも Play Mode は止まらない。
            // テスト / 検証で「終了した」ことを観測できるようログだけ出す。
            Debug.Log("[MROCKS] Application.Quit() を呼びます（Editor では Play Mode を手動で止めてください）。");
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>
        /// 原点再設定が承認された。<b>ブロックの再配置 → 再描画 → 床の取り直し</b>の順で行う。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>順序は <see cref="OriginResetApplier"/> が持つ（レビュー指摘 N-2）。</b>以前は
        /// <c>GridRebase</c> と再描画だけを行い、<b>床を取り直していなかった</b>。設計 03 §1.6.4 は
        /// 「② 原点再設定の承認直後」に <c>RefreshNow</c> を呼ぶと定めており、provider が無い環境では
        /// フォールバック正方形が<b>旧足下のまま</b>残っていた（足下が 10m 以上動くと配置可能範囲がずれる）。
        /// </para>
        /// <para>
        /// <b>床の取り直しは既存の処理がすべて終わった後（末尾）。</b>床の配信はグリッドと配置可否を
        /// 作り直す契機なので、再配置より先に走らせると「まだ動いていないブロック」と
        /// 「新しい原点で評価した床」が食い違う。
        /// </para>
        /// <para>
        /// <b>トースト・ログ・dirty バッジは従来どおり</b>（再配置の直後・床の取り直しの前）。
        /// 既存の挙動を変えないため、順序も据え置く。
        /// </para>
        /// </remarks>
        private void OnOriginResetApproved()
        {
            if (_session?.World == null) return;

            Vector3 head = GetHeadPosition();

            // 順序（再配置 → 再描画 → 床の取り直し）は OriginResetApplier が持つ。
            // EditMode では AppRoot（MonoBehaviour）の Awake が走らず、この private メソッドを
            // 直接叩けないので、順序の検証だけを純ロジック側で固定できるようにしてある
            // （ConfirmDecisionApplier / AutosaveCleanup と同じ流儀。レビュー指摘 N-2）。
            OriginResetApplier.Apply(
                _session.World,
                head,
                afterRebase: delta =>
                {
                    // 案 A: ブロックを現実空間に固定し、セル座標を再量子化する（設計 02 §5）。
                    _session.NotifyWorldMutated();

                    if (_worldRenderer != null)
                    {
                        _worldRenderer.Render(_session.World);
                        _worldRenderer.RefreshFrame(_session.World.Frame);
                    }

                    ShowToast(UiStrings.Format(
                        UiStringId.Toast_OriginReset, delta.X, delta.Y, delta.Z));
                    Log($"原点を再設定しました: origin={_session.World.Frame.Origin} delta={delta}");
                    UpdateDirtyBadge();
                },
                refreshFloor: RefreshFloor);
        }

        /// <summary>
        /// 「Z 軸を正面に」が承認された（設計 03 §3.9.1）。yaw を適用し、副作用を順に行う。
        /// </summary>
        /// <remarks>
        /// <b><see cref="OnOriginResetApproved"/> と分担を揃える:</b> 状態機械は「承認された」としか
        /// 言わず、判断（<see cref="GridYaw.AlignWorld"/>）と副作用（dirty・再描画・トースト）はここ。
        /// </remarks>
        private void OnYawAlignApproved() => ApplyYawAlign();

        /// <summary>
        /// 目線の水平前方へワールド軸を合わせる。設計 02 §2.5.4 / 設計 03 §3.9.1 の手順 1〜5。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>順序:</b> <c>NotifyWorldMutated</c> → <c>Render</c> → <c>UpdateDirtyBadge</c> → トースト。
        /// <c>UpdateDirtyBadge</c> が <c>DirtyChanged</c> 経由で走るので、先に dirty を確定させて
        /// <b>バッジと描画が同じ状態を見る</b>ようにする。
        /// </para>
        /// <para>
        /// <b><c>Render</c> だけ呼び <c>RefreshFrame</c> は呼ばない。</b><c>Render</c> は内部で
        /// <c>ApplyFrameDecorations</c> を呼ぶので、重ねると <see cref="GridLineRenderer.Rebuild"/> が
        /// 2 回走る（<see cref="OnOriginResetApproved"/> の重複は新規経路では真似しない）。
        /// </para>
        /// <para>
        /// <b>適用されなかったときに world も dirty も触らない。</b><c>AlreadyAligned</c> は
        /// <c>GridYaw.AlignWorld</c> が書かずに <c>false</c> を返すので、ここで
        /// <c>NotifyWorldMutated</c> を呼ばなければ未保存にならない（設計 02 §2.5.6）。
        /// </para>
        /// <para>
        /// <b>例外を外へ出さない。</b><c>GridYaw.AlignWorld</c> は <c>world == null</c> でも投げない。
        /// </para>
        /// </remarks>
        private void ApplyYawAlign()
        {
            Transform eye = ResolveEye();
            if (eye == null)
            {
                // 目線が取れない = 正面が分からない。DegenerateForward と同じ案内にする
                // （「水平方向を向いてから押してください」はこの場合も正しい）。
                ShowToast(UiStrings.Get(UiStringId.Toast_YawDegenerate));
                return;
            }

            if (_session?.World == null) return;

            float previousYaw = _session.World.Frame.YawDegrees;

            bool applied = GridYaw.AlignWorld(
                _session.World, eye.forward, out YawAlignOutcome outcome, out float yaw);

            if (!applied)
            {
                switch (outcome)
                {
                    case YawAlignOutcome.DegenerateForward:
                        ShowToast(UiStrings.Get(UiStringId.Toast_YawDegenerate));
                        break;

                    case YawAlignOutcome.AlreadyAligned:
                        ShowToast(UiStrings.Get(UiStringId.Toast_YawAlreadyAligned));
                        break;

                    case YawAlignOutcome.NoWorld:
                        Log("Z 軸を合わせられませんでした。ワールドがありません。");
                        break;

                    default:
                        ShowToast(UiStrings.Get(UiStringId.Toast_YawNoWorld));
                        break;
                }

                return;
            }

            // 1) 指紋を再計算（YawDegrees は保存される値なので dirty にする。設計 02 §2.5.6）。
            _session.NotifyWorldMutated();

            // 2) 全描画を作り直す（ブロック・グリッド・原点マーカー）。
            if (_worldRenderer != null) _worldRenderer.Render(_session.World);

            // 3) バッジ。
            UpdateDirtyBadge();

            // 4) 結果を数値で返す（「思ったより回った / 回らなかった」を確認できるように）。
            float delta = GridYaw.DeltaDegrees(previousYaw, yaw);
            ShowToast(UiStrings.Format(
                UiStringId.Toast_YawAligned,
                delta.ToString("+0.0;-0.0;0.0", System.Globalization.CultureInfo.InvariantCulture)));

            Log($"Z 軸を正面に合わせました: yaw {previousYaw:0.0}° → {yaw:0.0}° " +
                $"origin={_session.World.Frame.Origin} blocks={_session.World.BlockCount}");
        }

        /// <summary>
        /// オートセーブの復元が承認された。読込 → 編集モードへ。
        /// </summary>
        /// <remarks>
        /// <b><see cref="WorldSession.BeginLoaded"/> ではなく <c>BeginLoaded</c> + 未保存扱い。</b>
        /// オートセーブは「保存されていない変更」なので、<see cref="WorldSession.IsDirty"/> が
        /// <c>false</c> のままだと終了時に警告が出ず、変更が黙って消える。読込後に
        /// <c>NotifyWorldMutated</c> 相当の状態を作るため、保存済みスナップショットを空にして
        /// dirty を立てる（<see cref="WorldSession.BeginRestored"/>）。
        /// </remarks>
        private void OnRestoreAutosaveApproved(string worldId)
        {
            if (_repository == null || string.IsNullOrEmpty(worldId))
            {
                Log("オートセーブの復元要求が空でした。");
                return;
            }

            if (!_repository.TryLoadAutosave(worldId, out WorldData restored))
            {
                ShowToast(UiStrings.Get(UiStringId.Toast_AutosaveUnreadable));
                _repository.DeleteAutosave(worldId, out _);
                return;
            }

            SetSession(new WorldSession(), _repository);
            _session.BeginRestored(restored);

            // 復元した内容は「まだ保存していない」。復元したオートセーブはもう不要。
            _repository.DeleteAutosave(worldId, out _);

            if (_worldRenderer != null) _worldRenderer.Render(_session.World);

            Log($"オートセーブを復元しました: id={worldId} blocks={restored.BlockCount}");

            // 状態機械を編集モードへ進める（セッションは既に用意済み）。
            _stateMachine.EnterEditingWithRestoredWorld();
            ShowToast(UiStrings.Format(UiStringId.Toast_AutosaveRestored, restored.BlockCount));
        }

        /// <summary>オートセーブの復元を拒否した。ファイルを消して二度と聞かない。</summary>
        private void OnRestoreAutosaveDeclined(string worldId)
        {
            if (_repository == null || string.IsNullOrEmpty(worldId)) return;

            if (_repository.DeleteAutosave(worldId, out string error))
            {
                Log($"オートセーブを破棄しました: id={worldId}");
            }
            else
            {
                Debug.LogWarning($"[MROCKS] オートセーブを削除できませんでした: id={worldId} {error}");
            }
        }

        /// <summary>
        /// 「保存せずに終了」が確定した。メモリ上の変更を捨て、<b>そのワールドの復旧用オートセーブも消す</b>。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>なぜオートセーブも消すか（レビュー指摘 FIX-D）:</b>消さないと、
        /// 「編集 → オートセーブが書かれる → 保存せずに終了 → 起動メニュー」の後で
        /// <c>PromptRestoreAutosaveIfAny</c> が<b>いま破棄した変更</b>を
        /// 「復元しますか？」と提示する。ユーザーは捨てたつもりなのに戻ってくる。
        /// </para>
        /// <para>
        /// <b>消すのは「いま破棄したワールド」のオートセーブだけ。</b>他のワールドの
        /// オートセーブを巻き添えにすると、別の作業中の内容が黙って失われる。
        /// 対象は <see cref="WorldSession.World"/> の <c>Id</c> に限る（<see cref="WorldRepository.DeleteAutosave"/>）。
        /// </para>
        /// </remarks>
        private void OnDiscardApproved()
        {
            string worldId = _session?.World?.Id;

            _session?.DiscardChanges();

            // DiscardChanges は IsDirty を false にするので、以後の TryAutosave は書かない。
            // したがって「消した直後に書き戻される」ことはない。
            bool autosaveDeleted = AutosaveCleanup.TryDeleteForWorld(
                worldId, _repository, out string autosaveError);

            if (!autosaveDeleted)
            {
                Debug.LogWarning(
                    $"[MROCKS] 破棄したワールドのオートセーブを削除できませんでした: " +
                    $"id={worldId} {autosaveError}");
            }
            else if (!string.IsNullOrEmpty(worldId) && _repository != null)
            {
                Log($"破棄したワールドのオートセーブを削除しました: id={worldId}");
            }

            if (_worldRenderer != null) _worldRenderer.Render(_session?.World);
            UpdateDirtyBadge();
            Log("変更を破棄しました。");
        }

        // ------------------------------------------------------------------
        // UI の配線
        // ------------------------------------------------------------------

        private void InitializePanels()
        {
            ShowAllPanels(false);

            // 言語の変更通知（設計 05 §7.3）。パネルと同じく InitializePanels / UnsubscribePanels で対にする。
            if (_languageService != null) _languageService.Changed += OnLanguageChanged;

            if (_startupPanel != null)
            {
                _startupPanel.NewWorldRequested += OnNewWorldPressed;
                _startupPanel.LoadWorldRequested += OnLoadWorldPressed;
                _startupPanel.QuitRequested += RequestQuit;

                // 言語セレクタ（設計 05 §7.3）。表示前に現在言語の枠を合わせる。
                _startupPanel.LanguageRequested += OnLanguageRequested;
                _startupPanel.SetLanguageSelection(CurrentLanguage);
            }

            if (_palettePanel != null)
            {
                _palettePanel.ColorChanged += OnPaletteColorChanged;
                _palettePanel.BlockSizeChanged += OnPaletteSizeChanged;
                _palettePanel.AlphaChanged += OnPaletteAlphaChanged;
                _palettePanel.PlacementModeChanged += OnPalettePlacementModeChanged;
            }

            if (_toolPanel != null)
            {
                _toolPanel.GridVisibilityChanged += SetGridVisible;
                _toolPanel.OcclusionModeChanged += SetOcclusionMode;
                _toolPanel.OriginResetRequested += RequestResetOrigin;
                _toolPanel.YawAlignRequested += RequestAlignYaw;
                _toolPanel.SaveRequested += RequestSave;
                _toolPanel.LeaveRequested += RequestLeaveWorld;
                _toolPanel.QuitRequested += RequestQuit;
            }

            if (_confirmDialog != null)
            {
                _confirmDialog.PrimaryRequested += OnConfirmPrimary;
                _confirmDialog.SecondaryRequested += OnConfirmSecondary;
                _confirmDialog.CancelRequested += OnConfirmCancel;
            }

            if (_uiFollow != null)
            {
                _uiFollow.SetTargets(_startupPanel, _statusBanner);
            }

            // パレットの初期値を配置コントローラへ流す（プレビューの色・サイズを合わせる）。
            if (_palettePanel != null && _placement != null)
            {
                ApplyPaletteToPlacement();
            }
        }

        /// <summary>
        /// パネルのイベント購読を解除する。<b><see cref="InitializePanels"/> と対で保守する。</b>
        /// </summary>
        /// <remarks>
        /// <b>解除漏れはパネルの寿命と購読の寿命を食い違わせる。</b>本番ではパネルも
        /// <c>AppRoot</c> もシーンと共に死ぬので目立たないが、テストがシーンを再構築するとき
        /// （ドメインリロード無効時など）に、破棄済みの <c>AppRoot</c> へイベントが飛ぶ。
        /// </remarks>
        private void UnsubscribePanels()
        {
            // 言語の変更通知を先に外す（_languageService はパネルより寿命が長い）。
            if (_languageService != null) _languageService.Changed -= OnLanguageChanged;

            if (_startupPanel != null)
            {
                _startupPanel.NewWorldRequested -= OnNewWorldPressed;
                _startupPanel.LoadWorldRequested -= OnLoadWorldPressed;
                _startupPanel.QuitRequested -= RequestQuit;
                _startupPanel.LanguageRequested -= OnLanguageRequested;
            }

            if (_palettePanel != null)
            {
                _palettePanel.ColorChanged -= OnPaletteColorChanged;
                _palettePanel.BlockSizeChanged -= OnPaletteSizeChanged;
                _palettePanel.AlphaChanged -= OnPaletteAlphaChanged;
                _palettePanel.PlacementModeChanged -= OnPalettePlacementModeChanged;
            }

            if (_toolPanel != null)
            {
                _toolPanel.GridVisibilityChanged -= SetGridVisible;
                _toolPanel.OcclusionModeChanged -= SetOcclusionMode;
                _toolPanel.OriginResetRequested -= RequestResetOrigin;
                _toolPanel.YawAlignRequested -= RequestAlignYaw;
                _toolPanel.SaveRequested -= RequestSave;
                _toolPanel.LeaveRequested -= RequestLeaveWorld;
                _toolPanel.QuitRequested -= RequestQuit;
            }

            if (_confirmDialog != null)
            {
                _confirmDialog.PrimaryRequested -= OnConfirmPrimary;
                _confirmDialog.SecondaryRequested -= OnConfirmSecondary;
                _confirmDialog.CancelRequested -= OnConfirmCancel;
            }
        }

        // ------------------------------------------------------------------
        // 言語の切り替え（設計 05 §7.3）
        // ------------------------------------------------------------------

        /// <summary>現在の言語（正典は <see cref="UiLanguageService"/>）。</summary>
        /// <remarks>
        /// <b>サービスが無いときは <see cref="UiLanguage.En"/>。</b><c>AppRoot</c> の初期化が
        /// 済んでいない経路でも <c>null</c> を返さない（<see cref="UiLanguage"/> の既定値と同じ側）。
        /// <b><c>UiStrings</c> から読み直さない</b>のは、書き込み経路を 1 つに保つため
        /// （設計 05 §4.1「書き込むのは <see cref="UiLanguageService"/> だけ」）。
        /// </remarks>
        private UiLanguage CurrentLanguage => _languageService != null ? _languageService.Current : UiLanguage.En;

        /// <summary>
        /// 言語セレクタが押された。<b>ここで初めて言語を変える</b>（設計 05 §7.3 の 2 段目）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>切り替えの入口を 1 つに保つ。</b><see cref="StartupPanelView.LanguageRequested"/> は
        /// 「押された」ことを伝えるだけで、現在言語も保存値も触らない。実際の反映は
        /// <see cref="UiLanguageService.SetLanguage"/> が一手に行う（設計 05 §4.1）。
        /// </para>
        /// <para>
        /// <b>保存に失敗しても切り替わる。</b><see cref="UiLanguageService.SetLanguage"/> が
        /// 例外を握るので、ここで <c>try/catch</c> を書かない（設計 05 §4.3）。
        /// </para>
        /// </remarks>
        private void OnLanguageRequested(UiLanguage language)
        {
            if (_languageService == null) return;

            _languageService.SetLanguage(language);
            Log($"言語を切り替えました: {language}");
        }

        /// <summary>
        /// 言語が変わった。<b>表示中の全パネルの文言を新しい言語へ差し替える</b>（設計 05 §7.3 の 4 段目）。
        /// </summary>
        /// <remarks>
        /// <b>同じ値への <c>SetLanguage</c> では呼ばれない</b>（<see cref="UiLanguageService"/> が
        /// 発火を抑える）。ここで <c>SetVisible</c> も <c>BuildUi</c> も呼ばない。
        /// </remarks>
        private void OnLanguageChanged(UiLanguage language)
        {
            ApplyLanguageToPanels();
            Log($"表示言語を反映しました: {language}");
        }

        /// <summary>
        /// 全パネルへ現在言語を配信する。設計 05 §7.3 の順序をそのまま辿る。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b><see cref="PanelView.ApplyLanguage"/> は GameObject を作らない。</b>
        /// 登録簿の <c>Text</c> を引き直し、必要な View だけ <c>OnApplyLanguage</c> で
        /// 行や本文を作り直す（設計 05 §7.2）。
        /// </para>
        /// <para>
        /// <b>null ガードを省かない。</b>シーンには未設定のパネルがありうる
        /// （<c>InitializePanels</c> と同じ扱い）。ツールパネルが無くても起動パネルは翻訳される。
        /// </para>
        /// <para>
        /// <b>選択枠も合わせる。</b>言語は <see cref="UiLanguageService"/> から来るので、
        /// <c>SetLanguageSelection</c> に同じ値を渡すだけでよい（イベントは出ない）。
        /// </para>
        /// </remarks>
        private void ApplyLanguageToPanels()
        {
            if (_startupPanel != null) _startupPanel.ApplyLanguage();
            if (_palettePanel != null) _palettePanel.ApplyLanguage();
            if (_toolPanel != null) _toolPanel.ApplyLanguage();
            if (_confirmDialog != null) _confirmDialog.ApplyLanguage();
            if (_statusBanner != null) _statusBanner.ApplyLanguage();

            if (_startupPanel != null) _startupPanel.SetLanguageSelection(CurrentLanguage);
        }

        private void ShowAllPanels(bool visible)
        {
            if (_startupPanel != null) _startupPanel.SetVisible(visible);
            if (_palettePanel != null) _palettePanel.SetVisible(visible);
            if (_toolPanel != null) _toolPanel.SetVisible(visible);
            if (_confirmDialog != null) _confirmDialog.SetVisible(visible);

            // StatusBanner は常駐なので消さない（フェードに任せる）。
        }

        // ------------------------------------------------------------------
        // UI イベント
        // ------------------------------------------------------------------

        private void OnNewWorldPressed()
        {
            RequestNewWorld();
        }

        private void OnLoadWorldPressed(string worldId)
        {
            RequestLoadWorld(worldId);
        }

        private void OnPaletteColorChanged(BlockColorId color)
        {
            if (_placement != null) _placement.CurrentColor = color;
        }

        private void OnPaletteSizeChanged(Int3 sizeCells)
        {
            // 3 軸独立（ユーザー決定 2026-11-29）。最大値へ潰さない。
            if (_placement != null) _placement.CurrentSizeCells = sizeCells;
        }

        private void OnPaletteAlphaChanged(int alphaPercent)
        {
            if (_placement != null) _placement.CurrentAlphaPercent = alphaPercent;
        }

        private void OnPalettePlacementModeChanged(PlacementMode mode)
        {
            if (_placement != null) _placement.Mode = mode;
        }

        /// <summary>
        /// 確認ダイアログの「主ボタン」。意味は <see cref="ConfirmDialogView.Reason"/> で決まる。
        /// </summary>
        /// <remarks>
        /// <b>ここで <see cref="AppStateMachine.ResolveConfirm"/> を無条件に呼ばない。</b>
        /// <c>ResetOrigin</c> の「実行」で呼ぶと状態機械が警告して無視し、ダイアログが開いたまま
        /// 固まる（レビュー B-1 の実障害）。対応表 <see cref="ConfirmResponsePlanner"/> を通して
        /// 理由ごとの承認メソッドへ振り分ける。
        /// </remarks>
        private void OnConfirmPrimary()
        {
            ApplyConfirmDecision(ConfirmButton.Primary);
        }

        private void OnConfirmSecondary()
        {
            ApplyConfirmDecision(ConfirmButton.Secondary);
        }

        private void ApplyConfirmDecision(ConfirmButton button)
        {
            if (_stateMachine == null) return;

            ConfirmReason? modal = _stateMachine.Modal;
            if (!modal.HasValue) return;

            // 振り分けは AppRoot と同じ実装（ConfirmDecisionApplier）を共有する。
            // ここだけ別実装にすると、テストが本番を通らない（B-1 の再発を許す）。
            ConfirmDecisionKind kind = ConfirmDecisionApplier.Apply(_stateMachine, modal.Value, button);

            // 「保存して続行」だけは状態機械の外（ファイル書き込み）が残る。
            if (kind == ConfirmDecisionKind.SaveAndContinue && _stateMachine.State == AppState.Saving)
            {
                SaveCurrentWorld();
            }
        }

        private void OnConfirmCancel()
        {
            // 状態機械の操作は ConfirmDecisionApplier に一本化する（レビュー指摘 FIX-C）。
            // ここで状態機械のキャンセルメソッドを直接叩くと、将来キャンセルに
            // 理由依存の後処理を足したときこの経路だけが抜ける
            // （B-1 と同じ「本番経路に穴」の作り方）。
            ApplyConfirmDecision(ConfirmButton.Cancel);
        }

        // ------------------------------------------------------------------
        // 補助
        // ------------------------------------------------------------------

        private void ApplyPaletteToPlacement()
        {
            if (_palettePanel == null || _placement == null) return;

            _placement.CurrentColor = _palettePanel.SelectedColor;
            _placement.CurrentSizeCells = _palettePanel.SizeCells;
            _placement.CurrentAlphaPercent = _palettePanel.AlphaPercent;
            _placement.Mode = _palettePanel.SelectedPlacementMode;
        }

        /// <summary>
        /// セッションを差し替え、<see cref="WorldSession.DirtyChanged"/> の購読を<b>旧セッションから</b>解除する。
        /// </summary>
        /// <remarks>
        /// <b>旧セッションから外す（レビュー N-4）。</b>以前は新しいセッションへ <c>-=</c> していたため、
        /// 旧セッションの購読が残り、<c>DiscardChanges</c> などで破棄済みのセッションが
        /// バッジを更新し続けた。<see cref="UnsavedChangesWatcher.SetSession"/> も
        /// <c>null</c> を受けて旧セッションを手放せる。
        /// </remarks>
        private void SetSession(WorldSession session, WorldRepository repository)
        {
            if (_dirtySubscribedSession != null)
            {
                _dirtySubscribedSession.DirtyChanged -= UpdateDirtyBadge;
                _dirtySubscribedSession = null;
            }

            _session = session;

            if (_placement != null) _placement.Session = session;
            if (_unsavedChangesWatcher != null) _unsavedChangesWatcher.SetSession(session, repository);

            if (session != null)
            {
                session.DirtyChanged += UpdateDirtyBadge;
                _dirtySubscribedSession = session;
            }

            ApplyPaletteToPlacement();
            UpdateDirtyBadge();
        }

        private void UpdateDirtyBadge()
        {
            if (_toolPanel != null) _toolPanel.SetDirty(IsDirty);
        }

        private WorldSummary[] ListWorlds()
        {
            if (_repository == null) return System.Array.Empty<WorldSummary>();

            var worlds = _repository.ListWorlds(out string[] warnings);

            if (warnings != null && warnings.Length > 0)
            {
                for (int i = 0; i < warnings.Length; i++) Debug.LogWarning("[MROCKS] " + warnings[i]);
            }

            var result = new WorldSummary[worlds.Count];
            for (int i = 0; i < worlds.Count; i++) result[i] = worlds[i];
            return result;
        }

        /// <summary>既存のワールド数から <c>World N</c> を決める。設計 02 §3.2。</summary>
        private string NextDisplayName()
        {
            int count = _repository?.ListWorlds(out _).Count ?? 0;
            return "World " + (count + 1);
        }

        /// <summary>
        /// 頭（<c>CenterEyeAnchor</c>）の位置。<b>y は「検出した床の高さ」</b>を入れる。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>なぜ <c>position.y</c>（頭の高さ）を返さないか:</b> 原点は「ユーザーが立つ
        /// <b>床</b>の点」なので、頭の高さではなく床の高さを使う（<c>wants.md</c>）。
        /// </para>
        /// <para>
        /// <b>なぜ <c>y = 0</c> に落とさないか:</b> tracking space の y=0 は
        /// <c>OVRManager._trackingOriginType = FloorLevel</c> による<b>起動時の基準</b>であり、
        /// MRUK が返す床アンカーの y と一致する保証が無い。以前はここで 0 に落としていたため、
        /// 床が y=0 に無い部屋でブロックの置ける面が現実の床より下になり、最初のブロックが沈んだ
        /// （<c>findings.md</c> §30 / 不変条件 I47）。
        /// </para>
        /// <para>
        /// <b>床が未検出なら 0。</b><see cref="FloorSurfaceService.Floor"/> は必ず非 null
        /// （未検出なら <c>FloorRegion.Fallback</c> で <c>HeightMeters == 0</c>）なので、
        /// フォールバック時は従来どおり tracking space の床を使う。
        /// </para>
        /// <para>
        /// <b>目の解決は <see cref="ResolveEye"/> に寄せる。</b>同じ 3 段構え（<c>UIFollow</c> →
        /// <c>CenterEyeAnchor</c> → <c>Camera.main</c>）を 2 か所に書くと、片方だけ直したときに
        /// 「パネルは出るが原点が動かない」のような食い違いが生まれる。
        /// </para>
        /// </remarks>
        private Vector3 GetHeadPosition()
        {
            Transform eye = ResolveEye();
            if (eye == null) return Vector3.zero;

            Vector3 position = eye.position;

            // 床の高さ（検出値）。service が未配線・未検出なら 0（tracking space の床）。
            float floorHeight = _floorService?.Floor?.HeightMeters ?? 0f;

            return new Vector3(position.x, floorHeight, position.z);
        }

        // 「目の前へ置く」だけのヘルパは削除した。パネルを出す経路は
        // PlacePanelAvoidingOverlap（重なり回避を含む）に一本化している。
        // 片方だけ残すと、新しいパネルを出したときに「そちらは重なってもよい」と
        // 誤読される余地を作る（設計 03 §3.8.6 / 不変条件 I35）。

        /// <summary>
        /// 表示中のパネルと重ならない位置へ置く。設計 03 §3.8。
        /// </summary>
        /// <param name="panel">置くパネル。</param>
        /// <param name="preferredDistance">希望距離（m）。</param>
        /// <param name="preferredYawOffsetDegrees">希望の水平オフセット（度）。</param>
        /// <remarks>
        /// <para>
        /// <b>「新しく出すとき」だけ呼ぶ。</b><see cref="UIFollow"/> の追従（0.5 秒ごと）からは
        /// 呼ばない。追従に重なり回避を入れると、首を振るたびにパネルが左右へ飛ぶ（不変条件 I39）。
        /// </para>
        /// <para>
        /// <b>フォールバックでも必ず置く。</b>どの候補も重なるときは希望位置に置き、警告を 1 回だけ出す。
        /// 「重なるが読める」＞「出ない」（<c>wants.md</c> は確認を<b>表示する</b>ことを求める）。
        /// </para>
        /// <para>
        /// <b>パネル自身は <see cref="CollectOccupiedSlots"/> から除く。</b>除かないと、
        /// 既に置いてある自分の位置と必ず重なって常にフォールバックする。
        /// </para>
        /// </remarks>
        private void PlacePanelAvoidingOverlap(
            PanelView panel,
            float preferredDistance,
            float preferredYawOffsetDegrees = 0f)
        {
            Transform eye = ResolveEye();
            if (eye == null || panel == null) return;

            IReadOnlyList<PanelSlot> occupied = CollectOccupiedSlots(panel);

            PanelSlotPlanner.Result result = PanelSlotPlanner.Resolve(
                eye.position,
                eye.forward,
                panel.WorldWidthMeters,
                panel.WorldHeightMeters,
                preferredDistance,
                preferredYawOffsetDegrees,
                occupied);

            panel.transform.position = result.Chosen.Position;
            panel.transform.rotation = result.Chosen.Rotation;

            if (result.FallbackUsed && _logOperations)
            {
                Debug.LogWarning(
                    $"[MROCKS] パネル '{panel.name}' を重ならない位置に置けませんでした。" +
                    $" '{result.OverlappedWith}' と重なります。");
            }
        }

        /// <summary>表示中のパネルの視角矩形を集める（置こうとしているパネル自身は除く）。</summary>
        /// <remarks>
        /// <b><see cref="StatusBanner"/> は含めない（不変条件 I38）。</b>トーストは視界下に短時間出る
        /// もので、確認ダイアログと重なって当然。含めると、トーストのせいで確認が左右へ飛ぶ。
        /// 設計 03 §3.8.8 の通り「偶然の上下角で外れる」に頼らず<b>明示的に除外</b>する。
        /// </remarks>
        private IReadOnlyList<PanelSlot> CollectOccupiedSlots(PanelView exclude)
        {
            var slots = new List<PanelSlot>(4);

            Transform eye = ResolveEye();
            if (eye == null) return slots;

            void Add(PanelView p)
            {
                if (p == null || p == exclude || !p.IsVisible) return;

                slots.Add(PanelSlot.Create(
                    p.name,
                    eye.position,
                    eye.forward,
                    p.transform.position,
                    p.WorldWidthMeters,
                    p.WorldHeightMeters));
            }

            Add(_startupPanel);
            Add(_palettePanel);
            Add(_toolPanel);
            Add(_confirmDialog);

            return slots;
        }

        /// <summary>
        /// 目（<c>CenterEyeAnchor</c>）を解決する。<b>見つからなければ <c>null</c></b>（例外は投げない）。
        /// </summary>
        /// <remarks>
        /// <b>3 段構え:</b><see cref="UIFollow"/>（シーンで配線済み）→ <c>CenterEyeAnchor</c>（Quest の
        /// 固定構成。設計 01 §6）→ <see cref="Camera.main"/>。パネル配置は目が無いと成立しないので、
        /// 呼び出し側は <c>null</c> を必ず確認する。
        /// </remarks>
        private Transform ResolveEye()
        {
            Transform eye = _uiFollow != null ? _uiFollow.Eye : null;

            if (eye == null)
            {
                GameObject anchor = GameObject.Find("/OVRCameraRig/TrackingSpace/CenterEyeAnchor");
                if (anchor != null) eye = anchor.transform;
            }

            if (eye == null && Camera.main != null) eye = Camera.main.transform;

            return eye;
        }

        private void ShowToast(string message)
        {
            if (_statusBanner == null)
            {
                Log(message);
                return;
            }

            _statusBanner.SetVisible(true);
            _statusBanner.ShowToast(message);
        }

        private void ShowLoadingBanner()
        {
            ShowToast(UiStrings.Get(UiStringId.Common_Loading));
        }

        private void ResolveReferences()
        {
            if (_router == null) _router = FindAnyObjectByType<BlockRayRouter>();
            if (_placement == null) _placement = FindAnyObjectByType<BlockPlacementController>();
            if (_worldRenderer == null) _worldRenderer = FindAnyObjectByType<WorldRenderer>();
            if (_uiFollow == null) _uiFollow = FindAnyObjectByType<UIFollow>();
            if (_unsavedChangesWatcher == null) _unsavedChangesWatcher = FindAnyObjectByType<UnsavedChangesWatcher>();
            if (_inputFocusGate == null) _inputFocusGate = FindAnyObjectByType<InputFocusGate>();
            if (_floorService == null) _floorService = FindAnyObjectByType<FloorSurfaceService>();
        }

        /// <summary>
        /// 床を配線する。<b>床が無くても例外を投げない</b>（足下 ±10m で動く）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>service が居ない場合は何もしない。</b><see cref="WorldRenderer.SetFloor"/> を
        /// 直接呼ぶ経路は作らない（床の唯一の入口を service に保つ）。
        /// </para>
        /// <para>
        /// <b>service の購読はここで張る。</b><c>AppRoot</c>（-450）が <c>FloorSurfaceService</c>（-420）より
        /// 先に <c>Awake</c> を走らせるので、ここで <c>SetProvider</c> を呼べば
        /// 起動直後の床が <see cref="WorldRenderer"/> に届く（設計 03 §1.6.7 の流れ）。
        /// <b>取り直しは <see cref="RefreshFloor"/>（<c>Start</c>・原点再設定の直後）が行う。</b>
        /// </para>
        /// <para>
        /// <b>Phase 19 の範囲ではトーストを出さない。</b>文言（<c>FloorStatusLabel</c>）は用意してあるが、
        /// 起動直後のパネル配置（Phase 21）と競合しないよう、購読だけ張って保留する。
        /// </para>
        /// </remarks>
        private void WireFloor()
        {
            if (_floorService == null) _floorService = FindAnyObjectByType<FloorSurfaceService>();
            if (_floorService == null) return;

            _floorService.FloorChanged += OnFloorChanged;
            _floorService.NotifyRequested += OnFloorNotifyRequested;

            // provider を service へ渡す（未設定なら service 側のフォールバックが働く）。
            if (_floorProvider != null) _floorService.SetProvider(_floorProvider, null);

            // 購読より前に配信済みの床を取りこぼさない（Awake の順序で先に配信され得る）。
            // イベントに頼らず「今の床」を 1 回だけ流す。
            if (_worldRenderer != null && _floorService.Floor != null)
            {
                _worldRenderer.SetFloor(_floorService.Floor);
            }
        }

        /// <summary>床の購読を解除する（破棄された <see cref="MonoBehaviour"/> を呼ばないため）。</summary>
        private void UnwireFloor()
        {
            if (_floorService == null) return;

            _floorService.FloorChanged -= OnFloorChanged;
            _floorService.NotifyRequested -= OnFloorNotifyRequested;
            _floorService = null;
        }

        /// <summary>
        /// 床が変わった。<b>グリッドへ渡す</b>（配置可否へは Phase 20 で配線する）。
        /// </summary>
        /// <remarks>
        /// <b>例外を外へ出さない。</b>床はグリッドの見た目を変えるだけの情報で、
        /// ここで投げると入力やパネルまで道連れになる。
        /// </remarks>
        private void OnFloorChanged(FloorRegion floor)
        {
            try
            {
                if (_worldRenderer != null) _worldRenderer.SetFloor(floor);
            }
            catch (System.Exception e)
            {
                Debug.LogError(
                    $"[MROCKS] AppRoot : 床の反映に失敗しました（グリッドは矩形のままになります）。\n" + e);
            }

            Log($"床を反映しました: {floor}");
        }

        /// <summary>床の状態のトースト要求。</summary>
        private void OnFloorNotifyRequested(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            ShowToast(message);
        }

        private void Log(string message)
        {
            if (!_logOperations) return;
            Debug.Log("[MROCKS] " + message);
        }

        /// <summary>
        /// 遮蔽を有効化する。非対応環境では <c>false</c> が返る（正常系。設計 01 §5.5）。
        /// </summary>
        /// <remarks>テストから明示的に呼べるよう公開している。</remarks>
        public bool TryEnableOcclusion()
        {
            if (_occlusionProvider == null)
            {
                OcclusionEnableResult = null;
                return false;
            }

            bool result = _occlusionProvider.TryEnable(_occlusionMode);
            OcclusionEnableResult = result;

            Log(result
                ? $"遮蔽を有効化しました（mode={_occlusionMode}）"
                : $"遮蔽は利用できません（mode={_occlusionMode}）。遮蔽なしで動作します。");

            return result;
        }

        /// <summary>テスト / 実行時の注入。生成済みのセッションとリポジトリを差し替える。</summary>
        public void InjectForTest(WorldSession session, WorldRepository repository)
        {
            if (repository != null) _repository = repository;

            SetSession(session, _repository);
        }

#if UNITY_EDITOR
        /// <summary>
        /// テスト用: 原点再設定の承認経路をそのまま走らせる（レビュー指摘 N-2）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>なぜ <c>internal</c> で口を開けるか:</b><see cref="OnOriginResetApproved"/> は private で、
        /// <see cref="AppRoot"/> は <see cref="MonoBehaviour"/> なので EditMode では <c>Awake</c> /
        /// <c>Start</c> が走らず、購読（<c>_stateMachine.OriginResetApproved</c>）も張られない。
        /// 状態機械のイベントを経由すると「テスト用の別経路」を呼ぶことになり、本番との差が出る。
        /// <b>本番と同じこのメソッドを呼ぶ</b>（<c>ConfirmDecisionApplier</c> と同じ流儀）。
        /// </para>
        /// <para>
        /// 呼ぶ前に <see cref="InjectForTest"/> でセッションを差し込み、
        /// <see cref="FloorService"/> を配線しておくこと（どちらも null チェックで守られている）。
        /// </para>
        /// </remarks>
        internal void InvokeOriginResetApprovedForTest() => OnOriginResetApproved();

        /// <summary>
        /// テスト用: 「Z 軸を正面に」の承認経路をそのまま走らせる（Phase 24）。
        /// </summary>
        /// <remarks>
        /// <see cref="InvokeOriginResetApprovedForTest"/> と同じ理由で <c>internal</c> にしている。
        /// 本番と同じ <see cref="ApplyYawAlign"/> を呼ぶ（テスト用の別実装を作らない）。
        /// </remarks>
        internal void InvokeYawAlignApprovedForTest() => OnYawAlignApproved();

        /// <summary>テスト用: yaw 適用の本体を直接叩く（<see cref="RequestAlignYaw"/> の空ワールド経路）。</summary>
        internal void ApplyYawAlignForTest() => ApplyYawAlign();

        /// <summary>テスト用: 床の配信役を差し込む（シーンを組み立てずに <see cref="RefreshFloor"/> を観測する）。</summary>
        internal void SetFloorServiceForTest(FloorSurfaceService service) => _floorService = service;
#endif

        /// <summary>入力のゲートが開いているか（フォーカスあり）。</summary>
        /// <remarks>
        /// <b><see cref="InputFocusGate"/> が未設定なら「開いている」。</b>ゲートが無い環境
        /// （テスト・別シーン）で入力を止めてしまうと何も操作できなくなる。
        /// </remarks>
        private bool IsInputGateOpen => _inputFocusGate == null || _inputFocusGate.IsGateOpen;
    }
}
