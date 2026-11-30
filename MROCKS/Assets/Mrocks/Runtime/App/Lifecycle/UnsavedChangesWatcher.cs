namespace Mrocks.App.Lifecycle
{
    using UnityEngine;
    using Mrocks.Core.Session;
    using Mrocks.Core.Storage;
    using Mrocks.Platform;

    /// <summary>
    /// 未保存変更の保護。ダイアログは出さず、<b>復旧用オートセーブだけ</b>を書く。設計 03 §5.5。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜダイアログを出さないか:</b>OS からの中断（<c>OnApplicationPause</c>）中は UI を操作できない。
    /// <c>wants.md</c> の「保存せずに終了 / モード離脱しようとしたら警告」は、
    /// <b>アプリ内の明示操作（離脱・終了ボタン）ではダイアログ</b>（<c>AppStateMachine</c> →
    /// <see cref="UI.ConfirmDialogView"/>）、<b>OS からの暗黙の中断では復旧ファイル</b>の二段構えで満たす
    /// （設計 03 §5.4）。
    /// </para>
    /// <para>
    /// <b>契機（設計 03 §5.3 の W-3 / W-5 / W-4 / W-6 すべて）:</b>
    /// </para>
    /// <list type="table">
    /// <item><term>W-3</term><description><c>OnApplicationPause(true)</c> / <c>IAppLifecycleSource.Paused</c></description></item>
    /// <item><term>W-5</term><description><c>IAppLifecycleSource.HeadsetRemoved</c>（HMD 脱着。pause より先に来る）</description></item>
    /// <item><term>W-4</term><description><c>IAppLifecycleSource.InputFocusLost</c>（Universal Menu。pause しない）</description></item>
    /// <item><term>W-6</term><description><c>OnApplicationQuit</c>（Quest ではほぼ来ない。来たら書く）</description></item>
    /// </list>
    /// <para>
    /// <b>スロットルは 5 秒。</b>判定は <see cref="AutosaveThrottle"/>（純ロジック）に切り出してあり、
    /// I11 / I12 を EditMode で固定できる。
    /// </para>
    /// <para>
    /// <b><c>IAppLifecycleSource</c> を直接触らない。</b><c>OVRManager</c> は <c>Oculus.VR</c> の型で、
    /// <c>MROCKS.App</c> の asmdef は参照しない（設計 01 §1.1）。interface 越しに受ける。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(ExecutionOrder)]
    public sealed class UnsavedChangesWatcher : MonoBehaviour
    {
        /// <summary>設計 01 §8 の実行順。他の初期化が終わった後の 100。</summary>
        public const int ExecutionOrder = 100;

        [SerializeField, Oculus.Interaction.Interface(typeof(IAppLifecycleSource)),
         Tooltip("フォーカス / 中断の供給元。Quest では QuestAppLifecycleSource")]
        private Object _lifecycleSource;

        [SerializeField, Tooltip("オートセーブの最短間隔(秒)")]
        private float _autosaveThrottleSeconds = AutosaveThrottle.DefaultIntervalSeconds;

        [SerializeField, Tooltip("オートセーブの結果をログに出す")]
        private bool _logAutosave = true;

        private IAppLifecycleSource _source;
        private AutosaveThrottle _throttle;

        /// <summary>編集中のセッション。<c>AppRoot</c> が差し替える。</summary>
        public WorldSession Session { get; set; }

        /// <summary>保存先。<c>AppRoot</c> が差し替える。</summary>
        public WorldRepository Repository { get; set; }

        /// <summary>最後にオートセーブを書いた理由（診断用）。</summary>
        public string LastReason { get; private set; } = string.Empty;

        /// <summary>オートセーブが成功した累計回数（診断用）。</summary>
        public int WrittenCount { get; private set; }

        /// <summary>オートセーブを試みたがスロットルで見送った累計回数。</summary>
        public int ThrottledCount { get; private set; }

        /// <summary>スロットル（テストから状態を確認できるように公開）。</summary>
        public AutosaveThrottle Throttle => _throttle ??= new AutosaveThrottle(_autosaveThrottleSeconds);

        // ------------------------------------------------------------------
        // Unity ライフサイクル
        // ------------------------------------------------------------------

        private void Awake()
        {
            _throttle = new AutosaveThrottle(_autosaveThrottleSeconds);
            _source = _lifecycleSource as IAppLifecycleSource;

            if (_source == null)
            {
                // IAppLifecycleSource が無くても OnApplicationPause 系は自前で受けるので止まらない。
                Debug.LogWarning(
                    "[MROCKS] UnsavedChangesWatcher: IAppLifecycleSource が未設定です。" +
                    "OnApplicationPause / OnApplicationQuit だけで動作します（HMD 脱着とフォーカス喪失は拾えません）。");
            }
        }

        private void OnEnable()
        {
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();
        }

        /// <summary>OS からの中断。設計 W-3。</summary>
        private void OnApplicationPause(bool pauseStatus)
        {
            if (!pauseStatus) return;
            TryAutosave("OnApplicationPause");
        }

        /// <summary>
        /// アプリ終了。設計 W-6。Quest ではほぼ来ない（設計 E10）が、来たら書く。
        /// </summary>
        private void OnApplicationQuit()
        {
            TryAutosave("OnApplicationQuit");

            // 終了後は購読解除できないので、明示的に外す（static イベントのリークを避ける）。
            Unsubscribe();
        }

        // ------------------------------------------------------------------
        // 公開 API
        // ------------------------------------------------------------------

        /// <summary>
        /// セッションを差し替える（ワールドを切り替えたらスロットルをリセットする）。
        /// </summary>
        public void SetSession(WorldSession session, WorldRepository repository)
        {
            Session = session;
            Repository = repository;
            Throttle.Reset();
        }

        /// <summary>
        /// 復旧用オートセーブを書く。書いたら <c>true</c>。
        /// スロットルで見送った場合と未保存でない場合は <c>false</c>（設計 I12）。
        /// </summary>
        public bool TryAutosave(string reason)
        {
            if (Session?.World == null || Repository == null) return false;

            float now = Time.realtimeSinceStartup;

            if (!Throttle.ShouldWrite(Session.IsDirty, now))
            {
                if (Session.IsDirty) ThrottledCount++;
                return false;
            }

            bool ok = Repository.SaveAutosave(Session.World, out string error);
            Throttle.MarkWritten(now);
            LastReason = reason ?? string.Empty;

            if (ok)
            {
                WrittenCount++;

                if (_logAutosave)
                {
                    Debug.Log($"[MROCKS] 復旧用オートセーブを書き出しました（{reason}）。" +
                              $"blocks={Session.World.BlockCount}");
                }

                return true;
            }

            Debug.LogWarning($"[MROCKS] オートセーブに失敗しました（{reason}）: {error}");
            return false;
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        private void Subscribe()
        {
            if (_source == null) return;

            _source.Paused += OnPaused;
            _source.HeadsetRemoved += OnHeadsetRemoved;
            _source.InputFocusLost += OnInputFocusLost;
        }

        private void Unsubscribe()
        {
            if (_source == null) return;

            _source.Paused -= OnPaused;
            _source.HeadsetRemoved -= OnHeadsetRemoved;
            _source.InputFocusLost -= OnInputFocusLost;
        }

        private void OnPaused() => TryAutosave("Paused");

        private void OnHeadsetRemoved() => TryAutosave("HeadsetRemoved");

        /// <summary>
        /// Universal Menu を開いた（pause しない）。設計 03 §5.4 のとおり、
        /// ここで書かないとホームボタン → 「終了」で変更が失われる。
        /// </summary>
        private void OnInputFocusLost() => TryAutosave("InputFocusLost");

        /// <summary>テスト用。実際の <c>OnEnable</c> / <c>OnApplicationPause</c> 本体を走らせる。</summary>
        internal void SimulateEnableForTest() => OnEnable();

        /// <summary>テスト用。</summary>
        internal void SimulateDisableForTest() => OnDisable();

        /// <summary>テスト用。</summary>
        internal void SimulatePauseForTest(bool paused) => OnApplicationPause(paused);

        /// <summary>テスト用。購読中の供給元を差し替える。</summary>
        internal void InjectLifecycleForTest(IAppLifecycleSource source)
        {
            Unsubscribe();
            _source = source;
            Subscribe();
        }
    }
}
