namespace Mrocks.Platform.Quest.Occlusion
{
    using System.Collections;
    using UnityEngine;
    using Meta.XR.EnvironmentDepth;

    /// <summary>
    /// Meta XR SDK の <see cref="EnvironmentDepthManager"/> を <see cref="IOcclusionProvider"/> に適合させる。
    /// 設計 01 §5.3 / 03 §4.2。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>シーン既存の <see cref="EnvironmentDepthManager"/> をそのまま使う。</b>作り直さない
    /// （<c>_occlusionShadersMode: 2</c> = SoftOcclusion 設定済み）。
    /// </para>
    /// <para>
    /// <b><see cref="TryEnable"/> の手順（設計 01 §5.3。順序を守ること）:</b>
    /// </para>
    /// <list type="number">
    /// <item><description><see cref="EnvironmentDepthManager"/> が未設定なら <c>LogError</c> して <c>false</c>。</description></item>
    /// <item><description><see cref="EnvironmentDepthManager.IsSupported"/> が <c>false</c> なら
    /// <b>警告を 1 回だけ</b>出して <c>false</c>。<b>例外を投げない</b>。
    /// <c>enabled = true</c> にはしない（SDK が <c>Debug.LogError</c> を出す。設計 P5）。</description></item>
    /// <item><description>対応環境: <c>enabled = true</c> にし、コルーチンで <c>IsDepthAvailable</c> を待つ
    /// （最大 <see cref="_depthWaitTimeoutSeconds"/> 秒。<b>待つ間もアプリは通常動作する</b>）。</description></item>
    /// <item><description>受信開始で <c>OcclusionShadersMode = SoftOcclusion</c>。マテリアルが
    /// <c>SOFT_OCCLUSION</c> キーワードに対応している必要がある（<c>EnvironmentDepth/OcclusionLit</c>）。</description></item>
    /// <item><description><b><c>RemoveHands = false</c> を明示代入する。</b><c>true</c> は「深度から手を除去して
    /// CG の手で置き換える」機能で、<c>wants.md</c> が禁じる方式そのもの（設計 W3）。
    /// Inspector で誤って <c>true</c> にされても起動時に戻す。</description></item>
    /// </list>
    /// <para>
    /// <b>非対応環境（macOS の Meta XR Simulator = 設計 W5）は正常系。</b>
    /// 遮蔽が無いこと以外はフル機能で動く。ログは 1 回だけにしてログ汚染を避ける。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class EnvironmentDepthOcclusionProvider : MonoBehaviour, IOcclusionProvider
    {
        /// <summary>遮蔽に使うシーンの <see cref="EnvironmentDepthManager"/>。</summary>
        [SerializeField, Tooltip("シーン既存の EnvironmentDepthManager。未設定ならシーン内から探す")]
        private EnvironmentDepthManager _depthManager;

        [SerializeField, Tooltip("深度受信待ちのタイムアウト秒")]
        private float _depthWaitTimeoutSeconds = 5f;

        [SerializeField, Tooltip("非対応環境で警告を 1 回だけ出す")]
        private bool _logUnsupportedOnce = true;

        /// <summary>深度受信待ちのポーリング間隔（秒）。</summary>
        private const float PollIntervalSeconds = 0.1f;

        private bool _isRunning;
        private Coroutine _waitCoroutine;
        private bool _loggedUnsupported;

        /// <inheritdoc />
        public bool IsSupported => EnvironmentDepthManager.IsSupported;

        /// <inheritdoc />
        public bool IsRunning => _isRunning;

        /// <inheritdoc />
        public OcclusionMode Mode { get; private set; } = OcclusionMode.Off;

        /// <inheritdoc />
        public event System.Action<bool> RunningChanged;

        /// <summary>遮蔽に使う深度マネージャ（診断用）。</summary>
        public EnvironmentDepthManager DepthManager => _depthManager;

        /// <summary>このコンポーネントが <see cref="EnvironmentDepthManager"/> を有効化したか。</summary>
        public bool DidEnableDepthManager { get; private set; }

        // ------------------------------------------------------------------
        // Unity ライフサイクル
        // ------------------------------------------------------------------

        private void Awake()
        {
            if (_depthManager == null)
            {
#if UNITY_2023_1_OR_NEWER
                _depthManager = FindAnyObjectByType<EnvironmentDepthManager>(FindObjectsInactive.Include);
#else
                _depthManager = FindObjectOfType<EnvironmentDepthManager>(true);
#endif
            }

            // Inspector の値を信用しない（設計 W3 / 設計 P6）。
            if (_depthManager != null) _depthManager.RemoveHands = false;
        }

        private void OnDisable()
        {
            StopWait();
        }

        // ------------------------------------------------------------------
        // IOcclusionProvider
        // ------------------------------------------------------------------

        /// <inheritdoc />
        public bool TryEnable(OcclusionMode mode)
        {
            if (_depthManager == null)
            {
                Debug.LogError(
                    "[MROCKS] EnvironmentDepthOcclusionProvider: EnvironmentDepthManager が未設定です。" +
                    "シーンの EnvironmentDepthManager を割り当ててください。");
                return false;
            }

            if (!EnvironmentDepthManager.IsSupported)
            {
                if (_logUnsupportedOnce && !_loggedUnsupported)
                {
                    _loggedUnsupported = true;
                    Debug.LogWarning(
                        "[MROCKS] この実行環境では Environment Depth が供給されません。" +
                        "遮蔽なしで動作します（Meta XR Simulator の macOS では正常）。" +
                        "遮蔽の確認は Quest 3 実機で行ってください。");
                }

                // P5: IsSupported チェックより前に enabled = true にしてはいけない。
                if (_depthManager.enabled) _depthManager.enabled = false;
                return false;
            }

            if (mode == OcclusionMode.Off)
            {
                Disable();
                return true;
            }

            // RemoveHands = false を SDK へも伝える（深度から手を消さない = 現実の手で遮蔽される）。
            _depthManager.RemoveHands = false;

            if (!_depthManager.enabled)
            {
                _depthManager.enabled = true;
                DidEnableDepthManager = true;
            }

            // 深度テクスチャは非同期に届く。届いたらモードを確定する（設計 01 §5.3 手順 4〜5）。
            if (_depthManager.IsDepthAvailable)
            {
                ApplyShadersMode(mode);
                return true;
            }

            StopWait();
            _waitCoroutine = StartCoroutine(WaitForDepthRoutine(mode));
            return true;
        }

        /// <inheritdoc />
        public void Disable()
        {
            StopWait();

            Mode = OcclusionMode.Off;

            if (_depthManager != null)
            {
                _depthManager.OcclusionShadersMode = OcclusionShadersMode.None;
                if (_depthManager.enabled) _depthManager.enabled = false;
            }

            SetRunning(false);
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        private void ApplyShadersMode(OcclusionMode mode)
        {
            _depthManager.OcclusionShadersMode = mode == OcclusionMode.Hard
                ? OcclusionShadersMode.HardOcclusion
                : OcclusionShadersMode.SoftOcclusion;

            Mode = mode;
            SetRunning(true);
        }

        private IEnumerator WaitForDepthRoutine(OcclusionMode mode)
        {
            float deadline = Time.realtimeSinceStartup + Mathf.Max(0f, _depthWaitTimeoutSeconds);

            while (Time.realtimeSinceStartup < deadline)
            {
                if (_depthManager == null)
                {
                    yield break;
                }

                if (_depthManager.IsDepthAvailable)
                {
                    ApplyShadersMode(mode);
                    _waitCoroutine = null;
                    yield break;
                }

                yield return new WaitForSecondsRealtime(PollIntervalSeconds);
            }

            // タイムアウト。遮蔽は効かないがアプリは動き続ける（設計 01 §5.5）。
            Mode = OcclusionMode.Off;
            SetRunning(false);
            Debug.LogWarning(
                $"[MROCKS] Environment Depth の受信が {_depthWaitTimeoutSeconds:0.#} 秒以内に始まりませんでした。" +
                "遮蔽なしで動作を続けます。");

            _waitCoroutine = null;
        }

        private void StopWait()
        {
            if (_waitCoroutine == null) return;

            StopCoroutine(_waitCoroutine);
            _waitCoroutine = null;
        }

        /// <summary>同じ値で <see cref="RunningChanged"/> を 2 回発火しない（設計 I8）。</summary>
        private void SetRunning(bool value)
        {
            if (_isRunning == value) return;

            _isRunning = value;
            RunningChanged?.Invoke(value);
        }

#if UNITY_EDITOR
        /// <summary>
        /// Editor / テストからの差し替え。シーンに <see cref="EnvironmentDepthManager"/> が無い
        /// EditMode テストで契約を検証するために使う（本番コードからは呼ばない）。
        /// </summary>
        internal void InjectDepthManagerForTest(EnvironmentDepthManager depthManager)
        {
            _depthManager = depthManager;
        }
#endif
    }
}
