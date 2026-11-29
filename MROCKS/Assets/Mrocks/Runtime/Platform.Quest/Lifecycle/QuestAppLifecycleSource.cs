namespace Mrocks.Platform.Quest.Lifecycle
{
    using UnityEngine;

    /// <summary>
    /// <c>OVRManager</c> の static イベントと Unity のライフサイクルを
    /// <see cref="IAppLifecycleSource"/> に変換する。設計 03 §2.2 / §6.6。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b><c>OVRManager</c> を触るのはこの asmdef（<c>MROCKS.Platform.Quest</c>）の中だけ。</b>
    /// <c>MROCKS.App</c> の asmdef は <c>Oculus.VR</c> を参照しないため、
    /// <c>InputFocusGate</c> / <c>UnsavedChangesWatcher</c> は interface 越しに受け取る。
    /// </para>
    /// <para>
    /// <b><c>OVRManager</c> のイベントは <c>static</c>。</b>購読解除を忘れると Editor のドメインリロードを
    /// またいでリークし、破棄済み <see cref="MonoBehaviour"/> へのコールバックで
    /// <c>MissingReferenceException</c> になる。<see cref="OnDisable"/> と <see cref="OnDestroy"/> の
    /// 両方で解除する（どちらか一方が呼ばれない経路があるため）。
    /// </para>
    /// <para>
    /// <b>イベントの対応（設計 03 §6.6 の実測表）:</b>
    /// </para>
    /// <list type="table">
    /// <item><term>Universal Menu を開く</term><description><c>InputFocusLost</c> のみ（pause しない）</description></item>
    /// <item><term>Universal Menu で「再開」</term><description><c>InputFocusAcquired</c></description></item>
    /// <item><term>HMD を外す</term><description><c>HMDUnmounted</c> → <c>InputFocusLost</c> → <c>OnApplicationPause(true)</c></description></item>
    /// <item><term>電源ボタンで画面オフ</term><description><c>OnApplicationPause(true)</c> → <c>InputFocusLost</c></description></item>
    /// </list>
    /// <para>
    /// <c>HeadsetRemoved</c> は <c>HMDUnmounted</c> だけに割り当てる（<c>HMDLost</c> は
    /// 「HMD そのものが切断された」で意味が違う）。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class QuestAppLifecycleSource : MonoBehaviour, IAppLifecycleSource
    {
        [SerializeField, Tooltip("OVRManager のイベントを購読するか。Editor で検証するときだけ切る")]
        private bool _subscribeOvrManagerEvents = true;

        [SerializeField, Tooltip("購読のたびにログを出す（診断用）")]
        private bool _logEvents;

        private bool _subscribed;
        private bool _isPaused;

        /// <inheritdoc />
        public bool HasInputFocus
        {
            get
            {
                if (!_subscribeOvrManagerEvents) return !_isPaused;
                return OVRManager.hasInputFocus;
            }
        }

        /// <inheritdoc />
        public bool IsPaused => _isPaused;

        /// <inheritdoc />
        public event System.Action InputFocusLost;

        /// <inheritdoc />
        public event System.Action InputFocusAcquired;

        /// <inheritdoc />
        public event System.Action Paused;

        /// <inheritdoc />
        public event System.Action Resumed;

        /// <inheritdoc />
        public event System.Action HeadsetRemoved;

        /// <summary><c>OVRManager</c> の static イベントを購読中か（テスト・診断用）。</summary>
        public bool IsSubscribed => _subscribed;

        // ------------------------------------------------------------------
        // Unity ライフサイクル
        // ------------------------------------------------------------------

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

        /// <summary>
        /// <c>OnApplicationPause</c>。Quest 実機では HMD を外した後 / 電源オフで来る。
        /// </summary>
        private void OnApplicationPause(bool pauseStatus)
        {
            _isPaused = pauseStatus;

            if (pauseStatus)
            {
                Log($"OnApplicationPause(true)");
                Paused?.Invoke();
                return;
            }

            Log($"OnApplicationPause(false)");
            Resumed?.Invoke();
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        private void Subscribe()
        {
            if (!_subscribeOvrManagerEvents || _subscribed) return;

            OVRManager.InputFocusLost += OnInputFocusLost;
            OVRManager.InputFocusAcquired += OnInputFocusAcquired;
            OVRManager.HMDMounted += OnHmdMounted;
            OVRManager.HMDUnmounted += OnHmdUnmounted;

            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed) return;

            // static イベントなので、解除漏れはドメインリロードを越えて残る。
            OVRManager.InputFocusLost -= OnInputFocusLost;
            OVRManager.InputFocusAcquired -= OnInputFocusAcquired;
            OVRManager.HMDMounted -= OnHmdMounted;
            OVRManager.HMDUnmounted -= OnHmdUnmounted;

            _subscribed = false;
        }

        private void OnInputFocusLost()
        {
            Log("InputFocusLost");
            InputFocusLost?.Invoke();
        }

        private void OnInputFocusAcquired()
        {
            Log("InputFocusAcquired");
            InputFocusAcquired?.Invoke();
        }

        private void OnHmdUnmounted()
        {
            Log("HMDUnmounted");
            HeadsetRemoved?.Invoke();
        }

        private void OnHmdMounted()
        {
            Log("HMDMounted");
            // 装着は「フォーカスを取り戻した」と同じ扱いにする（再開側のゲート解除に使う）。
            InputFocusAcquired?.Invoke();
        }

        private void Log(string message)
        {
            if (!_logEvents) return;
            Debug.Log($"[MROCKS] QuestAppLifecycleSource: {message}");
        }

#if UNITY_EDITOR
        /// <summary>
        /// テスト用。実際の <c>OnEnable</c> 本体を走らせる（EditMode では呼ばれないため）。
        /// </summary>
        internal void SimulateEnableForTest() => OnEnable();

        /// <summary>テスト用。実際の <c>OnDisable</c> 本体を走らせる。</summary>
        internal void SimulateDisableForTest() => OnDisable();

        /// <summary>テスト用。<c>OnApplicationPause</c> 本体を走らせる。</summary>
        internal void SimulatePauseForTest(bool pauseStatus) => OnApplicationPause(pauseStatus);

        /// <summary>テスト用。イベントを直接発火して購読側の経路を検証する。</summary>
        internal void RaiseInputFocusLostForTest() => OnInputFocusLost();

        /// <summary>テスト用。</summary>
        internal void RaiseInputFocusAcquiredForTest() => OnInputFocusAcquired();

        /// <summary>テスト用。</summary>
        internal void RaiseHeadsetRemovedForTest() => OnHmdUnmounted();
#endif
    }
}
