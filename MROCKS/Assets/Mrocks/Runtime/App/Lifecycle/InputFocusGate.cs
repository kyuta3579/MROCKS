namespace Mrocks.App.Lifecycle
{
    using UnityEngine;
    using Mrocks.App.Bootstrap;
    using Mrocks.App.Interaction;
    using Mrocks.Core.Session;
    using Mrocks.Platform;

    /// <summary>
    /// フォーカス喪失で入力とレイ表示を一括停止する。設計 03 §2.3 / §3.7。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>要件の根拠:</b>Quest はフォーカス喪失時に追跡コントローラー / ハンドの描画停止と入力無視が
    /// 必須（VRC.Quest.Input.4 = 設計 W10）。Universal Menu を開いたまま裏でブロックが置かれると、
    /// ユーザーは何が起きたか分からない。
    /// </para>
    /// <para>
    /// <b>ダイアログは出さない。</b>Universal Menu を開いただけで「未保存です」と出るのは煩わしい
    /// （設計 03 §5.3 の W-4）。ここは入力停止だけを行う。復旧ファイルは
    /// <see cref="UnsavedChangesWatcher"/> が同じ <c>InputFocusLost</c> で書く。
    /// </para>
    /// <para>
    /// <b><c>OVRManager</c> を直接触らない。</b><see cref="IAppLifecycleSource"/> 越しに受けることで、
    /// visionOS 実装を追加してもこのクラスは無変更で済む（設計 03 §2.3 の設計判断）。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(ExecutionOrder)]
    public sealed class InputFocusGate : MonoBehaviour
    {
        /// <summary>設計 01 §8 の実行順。<see cref="BlockRayRouter"/>（-400）の後。</summary>
        public const int ExecutionOrder = -350;

        [SerializeField, Oculus.Interaction.Interface(typeof(IAppLifecycleSource)),
         Tooltip("フォーカス / 中断の供給元。Quest では QuestAppLifecycleSource")]
        private Object _lifecycleSource;

        [SerializeField, Tooltip("入力の受付を切り替えるルーター（右手レイ）")]
        private BlockRayRouter _router;

        [SerializeField, Tooltip("ブロック配置。入力停止中はプレビューも消す")]
        private BlockPlacementController _placement;

        [SerializeField, Tooltip("手 / コントローラーの見た目。フォーカス喪失中は隠す")]
        private GameObject[] _inputVisualRoots = new GameObject[0];

        [SerializeField, Tooltip("フォーカス喪失で見た目を隠すか")]
        private bool _hideVisualsOnFocusLost = true;

        [Header("配置を許可する状態（設計 01 §3.1）")]
        [SerializeField, Tooltip("状態機械。編集モード以外では配置を止める。未設定なら常に許可")]
        private AppRoot _appRoot;

        private IAppLifecycleSource _source;

        /// <summary>編集モードでないときに <see cref="BlockPlacementController.IsEnabled"/> を立ててよいか。</summary>
        /// <remarks>
        /// <b>レビュー N-1 の修正。</b>以前は「ゲートが開いた = 配置も有効」だったため、
        /// 起動メニューや確認ダイアログ表示中にフォーカスが往復する（Universal Menu を開いて閉じる）と
        /// 背面でブロックが置けた。<see cref="AppRoot"/> と同じ判断（状態機械を見る）をここにも入れる。
        /// 判定本体は <see cref="PlacementGate"/>（純ロジック）にあり、EditMode で固定してある。
        /// </remarks>
        private bool AllowsPlacement
        {
            get
            {
                if (_placement == null) return false;
                if (_appRoot == null || _appRoot.StateMachine == null) return true;

                return PlacementGate.ShouldEnablePlacement(
                    _appRoot.StateMachine.State, _appRoot.StateMachine.IsConfirming, isGateOpen: true);
            }
        }
        private bool _isGateOpen = true;

        /// <summary>入力が通っているか（フォーカスあり）。</summary>
        public bool IsGateOpen => _isGateOpen;

        /// <summary>ゲートが閉じた累計回数（テスト・診断用）。</summary>
        public int CloseCount { get; private set; }

        /// <summary>ゲートが開いた累計回数（テスト・診断用）。</summary>
        public int OpenCount { get; private set; }

        // ------------------------------------------------------------------
        // Unity ライフサイクル
        // ------------------------------------------------------------------

        private void Awake()
        {
            _source = _lifecycleSource as IAppLifecycleSource;

            if (_source == null)
            {
                Debug.LogWarning(
                    "[MROCKS] InputFocusGate: IAppLifecycleSource が未設定です。" +
                    "フォーカス連動の入力停止は働きません。シーンに QuestAppLifecycleSource を置いて配線してください。");
            }

            if (_router == null) _router = FindAnyObjectByType<BlockRayRouter>();
            if (_placement == null) _placement = FindAnyObjectByType<BlockPlacementController>();
            if (_appRoot == null) _appRoot = FindAnyObjectByType<AppRoot>();
        }

        private void OnEnable()
        {
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        // ------------------------------------------------------------------
        // 公開 API
        // ------------------------------------------------------------------

        /// <summary>ゲートを明示的に開閉する（ダイアログ表示中にも使う）。</summary>
        public void SetGateOpen(bool isOpen)
        {
            if (_isGateOpen == isOpen) return;

            _isGateOpen = isOpen;

            if (isOpen) OpenCount++;
            else CloseCount++;

            if (_router != null) _router.SetInputEnabled(isOpen);

            // 配置は「ゲートが開いている」だけでは許可しない（レビュー N-1）。
            // 起動メニューや確認ダイアログ表示中にフォーカスが戻ると、背面でブロックが置けてしまう。
            if (_placement != null) _placement.IsEnabled = isOpen && AllowsPlacement;

            SetVisualsActive(isOpen);
        }

        /// <summary>
        /// 状態機械の遷移に合わせて配置の可否を更新する（<see cref="AllowsPlacement"/> の変化を反映）。
        /// </summary>
        /// <remarks>
        /// <see cref="AppRoot"/> が状態を変えた直後に呼ぶ。ゲートは開けたまま、
        /// 配置だけを止める/再開する。
        /// </remarks>
        public void RefreshPlacementPermission()
        {
            if (_placement == null) return;

            bool allowed = PlacementGate.ShouldEnablePlacement(
                _appRoot != null && _appRoot.StateMachine != null
                    ? _appRoot.StateMachine.State
                    : AppState.WorldEditing,
                _appRoot != null && _appRoot.StateMachine != null && _appRoot.StateMachine.IsConfirming,
                _isGateOpen);

            if (_placement.IsEnabled != allowed) _placement.IsEnabled = allowed;
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        private void Subscribe()
        {
            if (_source == null) return;

            _source.InputFocusLost += OnFocusLost;
            _source.InputFocusAcquired += OnFocusAcquired;
            _source.Paused += OnFocusLost;
            _source.Resumed += OnFocusAcquired;
        }

        private void Unsubscribe()
        {
            if (_source == null) return;

            _source.InputFocusLost -= OnFocusLost;
            _source.InputFocusAcquired -= OnFocusAcquired;
            _source.Paused -= OnFocusLost;
            _source.Resumed -= OnFocusAcquired;
        }

        private void OnFocusLost()
        {
            SetGateOpen(false);
        }

        private void OnFocusAcquired()
        {
            SetGateOpen(true);
        }

        private void SetVisualsActive(bool active)
        {
            // ゲートが開いたときは必ず戻す（隠したまま起動したら操作できない）。
            if (!_hideVisualsOnFocusLost && !active) return;

            for (int i = 0; i < _inputVisualRoots.Length; i++)
            {
                GameObject root = _inputVisualRoots[i];
                if (root == null) continue;

                if (root.activeSelf != active) root.SetActive(active);
            }
        }

        /// <summary>テスト用。実際の購読処理を走らせる（EditMode では <c>OnEnable</c> が来ない）。</summary>
        internal void SimulateEnableForTest() => OnEnable();

        /// <summary>テスト用。</summary>
        internal void SimulateDisableForTest() => OnDisable();
    }
}
