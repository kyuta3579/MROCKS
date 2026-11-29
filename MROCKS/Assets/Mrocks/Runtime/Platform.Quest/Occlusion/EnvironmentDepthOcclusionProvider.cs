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
    /// <b>シーン既存の <see cref="EnvironmentDepthManager"/> をそのまま使う。</b>作り直さない。
    /// </para>
    /// <para>
    /// <b><c>OcclusionShadersMode = None</c> を維持する（ユーザー決定 2026-11-29）。</b>
    /// SDK のグローバルキーワード（<c>SOFT_OCCLUSION</c> / <c>HARD_OCCLUSION</c>）には頼らない。
    /// 理由: <see cref="EnvironmentDepthManager.TryFetchDepthTexture"/> は
    /// <c>SetOcclusionShaderKeywords</c> を <c>PreprocessDepthTexture</c> より先に呼ぶため、
    /// 初回フレームは「キーワード有効・前処理テクスチャ未生成」という不整合になる。
    /// SDK の遮蔽シェーダはその状態で遮蔽値 0 を返し、<c>output *= 0</c> で
    /// <b>ブロックが完全に不可視</b>になる（実機の不具合の直接原因）。
    /// </para>
    /// <para>
    /// 代わりに自前のグローバル float <see cref="OcclusionGlobals.OcclusionEnabledProperty"/>
    /// （<c>_OcclusionEnabled</c>）で遮蔽を ON/OFF する。MROCKS のシェーダ
    /// （<c>MROCKS/BlockOccluded</c> / <c>MROCKS/BlockOutline</c>）は
    /// これが 1 のときだけ遮蔽を適用し、0 なら素通しする。
    /// </para>
    /// <para>
    /// <b>深度が準備できるまで 0 を入れておく。</b>これにより「深度未準備の間だけブロックが
    /// 消える」状態が原理的に起きない。準備完了後に 1 へ切り替えると遮蔽が有効になる。
    /// </para>
    /// <para>
    /// <b><see cref="TryEnable"/> の手順（順序を守ること）:</b>
    /// </para>
    /// <list type="number">
    /// <item><description><see cref="EnvironmentDepthManager"/> が未設定なら <c>LogError</c> して <c>false</c>。</description></item>
    /// <item><description><see cref="EnvironmentDepthManager.IsSupported"/> が <c>false</c> なら
    /// <b>警告を 1 回だけ</b>出して <c>false</c>。<b>例外を投げない</b>。
    /// <c>enabled = true</c> にはしない（SDK が <c>Debug.LogError</c> を出す。設計 P5）。</description></item>
    /// <item><description>対応環境: <c>OcclusionShadersMode = None</c> を明示し、<c>enabled = true</c> にして
    /// コルーチンで <c>IsDepthAvailable</c> を待つ（最大 <see cref="_depthWaitTimeoutSeconds"/> 秒）。
    /// <b>待つ間もアプリは通常動作する</b>。</description></item>
    /// <item><description>受信開始で <c>_OcclusionEnabled = 1</c>。</description></item>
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
        private bool _occlusionValueApplied;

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

        /// <summary>現在グローバルに設定されている <c>_OcclusionEnabled</c> の値（診断用）。</summary>
        public float OcclusionEnabledValue { get; private set; }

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

            if (_depthManager != null)
            {
                // Inspector の値を信用しない（設計 W3 / 設計 P6）。
                _depthManager.RemoveHands = false;

                // SDK のグローバルキーワードに頼らない（自前の _OcclusionEnabled で制御する）。
                _depthManager.OcclusionShadersMode = OcclusionShadersMode.None;
            }

            // 前のセッションの値が残っていても「遮蔽なし」から始める（深度未準備で不可視にしない）。
            SetOcclusionEnabled(false);
        }

        private void OnDisable()
        {
            StopWait();
            SetOcclusionEnabled(false);
        }

        private void OnDestroy()
        {
            SetOcclusionEnabled(false);
        }

        private void LateUpdate()
        {
            // 深度は失われることがある（ヘッドセットのスリープ復帰など）。
            // SDK は内部的に IsDepthAvailable を false に戻すので、それに追随する。
            if (!_isRunning) return;

            bool available = _depthManager != null && _depthManager.enabled && _depthManager.IsDepthAvailable;
            SetOcclusionEnabled(available);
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

                SetOcclusionEnabled(false);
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
                SetOcclusionEnabled(false);
                return false;
            }

            if (mode == OcclusionMode.Off)
            {
                Disable();
                return true;
            }

            // RemoveHands = false を SDK へも伝える（深度から手を消さない = 現実の手で遮蔽される）。
            _depthManager.RemoveHands = false;

            // SDK のキーワードには頼らない（_OcclusionEnabled で制御する）。
            // None のままでも _EnvironmentDepthTexture / 再投影行列 / ZBufferParams は供給される。
            _depthManager.OcclusionShadersMode = OcclusionShadersMode.None;

            if (!_depthManager.enabled)
            {
                _depthManager.enabled = true;
                DidEnableDepthManager = true;
            }

            // 深度テクスチャは非同期に届く。届いたら遮蔽を ON にする（設計 01 §5.3 手順 4〜5）。
            if (_depthManager.IsDepthAvailable)
            {
                ApplyOcclusion(mode);
                return true;
            }

            // まだ届いていない。**この間は遮蔽を掛けない**（不可視にならない）。
            SetOcclusionEnabled(false);

            StopWait();
            _waitCoroutine = StartCoroutine(WaitForDepthRoutine(mode));
            return true;
        }

        /// <inheritdoc />
        public void Disable()
        {
            StopWait();

            Mode = OcclusionMode.Off;
            SetOcclusionEnabled(false);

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

        /// <summary>深度が受信できたので遮蔽を有効にする。</summary>
        private void ApplyOcclusion(OcclusionMode mode)
        {
            Mode = mode;
            SetOcclusionEnabled(true);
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
                    ApplyOcclusion(mode);
                    _waitCoroutine = null;
                    yield break;
                }

                yield return new WaitForSecondsRealtime(PollIntervalSeconds);
            }

            // タイムアウト。遮蔽は効かないがアプリは動き続ける（設計 01 §5.5）。
            Mode = OcclusionMode.Off;
            SetOcclusionEnabled(false);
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

        /// <summary>
        /// 自前シェーダの遮蔽フラグを設定する。<b>同じ値なら何もしない</b>
        /// （毎フレームのグローバル設定を避ける）。
        /// </summary>
        /// <remarks>
        /// <b>制御するのはこのクラスだけ。</b>MROCKS のシェーダは
        /// <see cref="OcclusionGlobals.OcclusionEnabledProperty"/> が 1 のときだけ遮蔽を掛ける。
        /// 0 のときは素通しするので、深度未準備でもブロックは必ず見える。
        /// </remarks>
        private void SetOcclusionEnabled(bool enabled)
        {
            float value = enabled ? 1f : 0f;

            // 初回は必ず書き込む（Unity の既定 0 に依存せず、グローバル値を明示的に確定させる）。
            if (_occlusionValueApplied && Mathf.Approximately(OcclusionEnabledValue, value)) return;

            _occlusionValueApplied = true;
            OcclusionEnabledValue = value;
            Shader.SetGlobalFloat(OcclusionGlobals.OcclusionEnabledProperty, value);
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

        /// <summary>
        /// テスト用: 深度受信済みの状態を直接作る（<see cref="EnvironmentDepthManager"/> の
        /// <c>IsDepthAvailable</c> は setter が無いため、遮蔽フラグだけを進める）。
        /// </summary>
        internal void ApplyOcclusionForTest(OcclusionMode mode) => ApplyOcclusion(mode);

        /// <summary>テスト用: 遮蔽を切る。</summary>
        internal void ClearOcclusionForTest() => SetOcclusionEnabled(false);
#endif
    }
}
