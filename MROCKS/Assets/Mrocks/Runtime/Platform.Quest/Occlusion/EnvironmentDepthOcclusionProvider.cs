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
    /// <b><c>OcclusionShadersMode</c> は SDK の標準経路（<c>SoftOcclusion</c>）に戻した
    /// （ユーザー決定 2026-11-29・再）。</b>ユーザーの実機証言:
    /// 「以前の SOFT 版でも、配置前のプレビューのブロックは正しく表示できていて、
    /// かつ SOFT なオクルージョンも実現できていた」。
    /// プレビューと配置済みは<b>同じシェーダ</b>を通るので、
    /// 「SOFT のシェーダが原因でブロックが見えない」という前回の結論（<c>findings.md</c> §20）は
    /// <b>誤りだった可能性が高い</b>（§21）。
    /// </para>
    /// <para>
    /// <b><c>_OcclusionEnabled</c> の役割を「キーワード制御」から「深度準備ラッチ」へ狭めた。</b>
    /// SDK が <c>SOFT_OCCLUSION</c> / <c>HARD_OCCLUSION</c> を管理するので、こちらは
    /// <b>「深度テクスチャを受信済みか」だけ</b>を表す。MROCKS のシェーダ
    /// （<c>MROCKS/BlockOccluded</c> / <c>MROCKS/BlockOutline</c>）は
    /// 「SDK のキーワードが立っている」かつ「この値が 1」のときだけ遮蔽を適用する。
    /// 二重制御ではなく、<b>キーワード = 遮蔽の種類 / この値 = 準備完了</b>という分担。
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
    /// <item><description>対応環境: 要求された <see cref="OcclusionMode"/> に対応する
    /// <c>OcclusionShadersMode</c>（<c>Soft</c> → <c>SoftOcclusion</c> / <c>Hard</c> → <c>HardOcclusion</c>）を
    /// <b>設定してから</b> <c>enabled = true</c> にしてコルーチンで <c>IsDepthAvailable</c> を待つ
    /// （最大 <see cref="_depthWaitTimeoutSeconds"/> 秒）。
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
    public sealed class EnvironmentDepthOcclusionProvider : MonoBehaviour, IOcclusionProvider,
        IOcclusionDiagnosticsSource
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
        /// <remarks>
        /// <b>意味は「深度テクスチャを受信済みか」</b>（遮蔽の種類ではない）。
        /// </remarks>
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

                // OcclusionShadersMode はここで上書きしない。
                // シーンの値（SoftOcclusion = 2）をそのまま尊重し、実際の要求値は
                // TryEnable が決める（SDK の標準経路。ユーザー決定 2026-11-29・再）。
                // 深度未準備の間は SDK 自身がキーワードを立てないので、
                // ここで None を入れる必要はない。安全弁は _OcclusionEnabled 側にある。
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

            // SDK の標準経路に戻す（ユーザー決定 2026-11-29・再）。
            // IsDepthAvailable == true なら setter がその場でキーワードを切り替える。
            // まだ false なら何も起きず、深度到着時に SDK 自身が
            // TryFetchDepthTexture の中で _occlusionShadersMode を見てキーワードを立てる。
            _depthManager.OcclusionShadersMode = ToShadersMode(mode);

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

        /// <summary>
        /// 要求モード → SDK の遮蔽モード。<b>enum の値を int でキャストしない</b>
        /// （<see cref="OcclusionMode"/> の並びと SDK 側の並びは一致を保証しない）。
        /// </summary>
        internal static OcclusionShadersMode ToShadersMode(OcclusionMode mode)
        {
            switch (mode)
            {
                case OcclusionMode.Soft:
                    return OcclusionShadersMode.SoftOcclusion;

                case OcclusionMode.Hard:
                    return OcclusionShadersMode.HardOcclusion;

                case OcclusionMode.Off:
                default:
                    return OcclusionShadersMode.None;
            }
        }

        /// <summary>遮蔽の内部状態を診断用に返す（実機ログの 1 行を作るため）。</summary>
        /// <remarks>
        /// <b>例外を投げない。</b>診断が原因でアプリが止まっては本末転倒なので、
        /// 参照が欠けていても「未設定」として値を返す。
        /// </remarks>
        public OcclusionDiagnosticsSnapshot DescribeOcclusion()
        {
            bool assigned = _depthManager != null;

            return new OcclusionDiagnosticsSnapshot(
                supported: EnvironmentDepthManager.IsSupported,
                managerAssigned: assigned,
                managerEnabled: assigned && _depthManager.enabled,
                depthAvailable: assigned && _depthManager.IsDepthAvailable,
                shadersMode: assigned ? _depthManager.OcclusionShadersMode.ToString() : "n/a",
                removeHands: assigned && _depthManager.RemoveHands,
                isRunning: _isRunning,
                requestedMode: Mode.ToString(),
                occlusionEnabledValue: OcclusionEnabledValue);
        }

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
        /// 自前シェーダの「深度準備済み」フラグを設定する。<b>同じ値なら何もしない</b>
        /// （毎フレームのグローバル設定を避ける）。
        /// </summary>
        /// <remarks>
        /// <b>制御するのはこのクラスだけ。</b>意味は「深度テクスチャを受信済みか」であり、
        /// 遮蔽の種類（SOFT / HARD）は SDK のグローバルキーワードが決める（二重制御ではない）。
        /// MROCKS のシェーダは<b>両方が揃ったとき</b>だけ遮蔽を掛けるので、
        /// 深度未準備でもブロックは必ず見える。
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
