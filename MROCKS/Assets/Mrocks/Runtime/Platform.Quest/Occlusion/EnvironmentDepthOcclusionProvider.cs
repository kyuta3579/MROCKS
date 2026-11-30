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
    /// <b><c>USE_SCENE</c> 権限を実行時に要求する（実機で確定した原因。<c>findings.md</c> §26）。</b>
    /// Meta XR SDK の <c>EnvironmentDepthManager.OnEnable</c> は
    /// <c>Permission.HasUserAuthorizedPermission("com.oculus.permission.USE_SCENE")</c> が
    /// <c>false</c> だと <c>provider.SetDepthEnabled(true, ...)</c> を呼ばず、
    /// <b>深度が永遠に届かない</b>。Quest 3 実機は初期状態でこの権限が <c>granted=false</c> だった。
    /// したがって <see cref="TryEnable"/> の<b>先頭（<see cref="IsSupported"/> チェックの後）</b>で
    /// 権限を確認し、無ければ <c>OVRPermissionsRequester.Request</c> で要求する。
    /// 要求は非同期（Android のダイアログ）なので、許可されるまでポーリングする。
    /// 状態機械は <see cref="ScenePermissionGate"/> に切り出してあり、<b>二重要求しない</b>。
    /// </para>
    /// <para>
    /// <b>深度到着の待機は諦めない（<c>findings.md</c> §26 原因の後半）。</b>
    /// 以前は 5 秒で <c>Mode = Off</c> にしていたが、深度は後から届く。
    /// タイムアウトは「まだ届かない」警告を 1 回出す合図に格下げし、待機は継続する
    /// （間引きは <see cref="DepthWaitScheduler"/>）。<b><see cref="Mode"/> は要求値を保持し続ける。</b>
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
    /// <item><description><b><c>USE_SCENE</c> 権限を確認する。</b>無ければ要求してコルーチンで待ち、
    /// 許可されたら <see cref="TryEnable"/> をやり直す。<b>拒否 / タイムアウトでは警告 1 回で諦める
    /// （以後要求しない）</b>。</description></item>
    /// <item><description>対応環境: 要求された <see cref="OcclusionMode"/> に対応する
    /// <c>OcclusionShadersMode</c>（<c>Soft</c> → <c>SoftOcclusion</c> / <c>Hard</c> → <c>HardOcclusion</c>）を
    /// <b>設定してから</b> <c>enabled = true</c> にしてコルーチンで <c>IsDepthAvailable</c> を待つ。
    /// <b>待つ間もアプリは通常動作し、待機は打ち切らない</b>。</description></item>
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

        [SerializeField, Tooltip("深度受信待ちのタイムアウト秒。超えても待機は続ける（警告を 1 回出すだけ）")]
        private float _depthWaitTimeoutSeconds = 5f;

        [SerializeField, Tooltip("非対応環境で警告を 1 回だけ出す")]
        private bool _logUnsupportedOnce = true;

        /// <summary><c>USE_SCENE</c> 権限の状態機械（要求中 / 許可 / 拒否をここで管理する）。</summary>
        private readonly ScenePermissionGate _permissionGate = new ScenePermissionGate();

        private Coroutine _permissionCoroutine;
        private OcclusionMode _pendingPermissionMode = OcclusionMode.Off;
        private bool _loggedPermissionDenied;

        /// <summary>深度到着待ちの「待ち方」（間引き・タイムアウト警告）を決める純ロジック。</summary>
        private DepthWaitScheduler _waitScheduler;

        private bool _isRunning;
        private Coroutine _waitCoroutine;
        private bool _loggedUnsupported;
        private bool _loggedStillWaiting;
        private bool _occlusionValueApplied;

        /// <inheritdoc />
        public bool IsSupported => EnvironmentDepthManager.IsSupported;

        /// <inheritdoc />
        public bool IsRunning => _isRunning;

        /// <inheritdoc />
        /// <remarks>
        /// <b>要求値であり「効いている」保証ではない</b>（<see cref="IsRunning"/> が後者）。
        /// 深度が遅れて届いても、この値は<b>要求されたまま保持する</b>
        /// （タイムアウトで <c>Off</c> に戻す旧実装の誤り。<c>findings.md</c> §26）。
        /// </remarks>
        public OcclusionMode Mode { get; private set; } = OcclusionMode.Off;

        /// <inheritdoc />
        public event System.Action<bool> RunningChanged;

        /// <summary>遮蔽に使う深度マネージャ（診断用）。</summary>
        public EnvironmentDepthManager DepthManager => _depthManager;

        /// <summary>このコンポーネントが <see cref="EnvironmentDepthManager"/> を有効化したか。</summary>
        public bool DidEnableDepthManager { get; private set; }

        /// <summary><c>USE_SCENE</c> 権限の現在の状態（診断用）。</summary>
        public ScenePermissionState ScenePermission => _permissionGate.State;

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
            StopPermissionWait();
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

            // (A) 権限チェック。**IsSupported の後・深度有効化の前**。
            // 権限が無いまま enabled = true にすると SDK は SetDepthEnabled を呼ばないので、
            // 何も起きないまま「深度待ち」に入ってしまう（実機で起きていた状態）。
            if (!TryEnsureScenePermission(mode))
            {
                SetOcclusionEnabled(false);
                return false;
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

            // 要求は受け付けた。**Mode は要求値として保持する**（深度が遅れても Off にしない）。
            Mode = mode;

            // 深度テクスチャは非同期に届く。届いたら遮蔽を ON にする（設計 01 §5.3 手順 4〜5）。
            if (_depthManager.IsDepthAvailable)
            {
                ApplyOcclusion(mode);
                return true;
            }

            // まだ届いていない。**この間は遮蔽を掛けない**（不可視にならない）。
            SetOcclusionEnabled(false);

            // (B) 待機は打ち切らない。深度は後から届く（実機で確定）。
            BeginDepthWait(mode);
            return true;
        }

        /// <inheritdoc />
        public void Disable()
        {
            StopWait();
            StopPermissionWait();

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
        // USE_SCENE 権限
        // ------------------------------------------------------------------

        /// <summary><c>USE_SCENE</c> が許可されているか。</summary>
        /// <remarks>
        /// <b>Editor では常に <c>true</c></b>（<c>OVRPermissionsRequester.IsPermissionGranted</c> が
        /// <c>#if UNITY_ANDROID &amp;&amp; !UNITY_EDITOR</c> でガードされている）。
        /// したがって Editor / Simulator では権限経路に入らない。
        /// </remarks>
        private static bool IsScenePermissionGranted()
            => OVRPermissionsRequester.IsPermissionGranted(OVRPermissionsRequester.Permission.Scene);

        /// <summary>Android に <c>USE_SCENE</c> を要求する（Editor では SDK 自身が何もしない）。</summary>
        private static void RequestScenePermission()
        {
            // SDK 側で ShouldRequestPermission（許可済みなら送らない）が掛かるので二重送信にならない。
            // さらに ScenePermissionGate が「未確認のときだけ」ここへ来させる。
            OVRPermissionsRequester.Request(new[] { OVRPermissionsRequester.Permission.Scene });
        }

        /// <summary>
        /// 権限を確保できたら <c>true</c>。要求中なら <c>false</c>（コルーチンが許可後に再試行する）。
        /// </summary>
        private bool TryEnsureScenePermission(OcclusionMode mode)
        {
            if (IsScenePermissionGranted())
            {
                _permissionGate.MarkGranted();
                return true;
            }

            _pendingPermissionMode = mode;

            // 許可待ちの段階では **Mode を確定しない**。TryEnable の戻り値は false
            // （＝まだ適用されていない）であり、契約 I7「失敗した要求でモードが変わってはいけない」
            // に合わせる。許可されたらコルーチンが TryEnable(_pendingPermissionMode) をやり直す。

            if (_permissionGate.ShouldRequest)
            {
                _permissionGate.BeginRequest(Time.realtimeSinceStartup);

                Debug.Log(
                    "[MROCKS] 環境深度には USE_SCENE 権限が必要です。" +
                    "ヘッドセット内のダイアログで許可してください（未許可だと遮蔽は動きません）。");

                RequestScenePermission();
            }

            // **拒否済みでも観測は続ける。**設定画面から許可された場合に拾うため。
            // Disable() で一度止まっていても、ここで必ず再開する（止まったまま許可されても
            // 気づけない状態を作らない）。
            if (_permissionCoroutine == null)
            {
                _permissionCoroutine = StartCoroutine(WaitForScenePermissionRoutine());
            }

            if (_permissionGate.IsDenied)
            {
                // **要求はしない**（毎フレーム要求するとダイアログが点滅する）。警告も 1 回だけ。
                LogPermissionDeniedOnce();
            }

            return false;
        }

        /// <summary>
        /// 権限ダイアログの結果を待ち、許可されたら <see cref="TryEnable"/> をやり直す。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>タイムアウトしても終了しない。</b>ダイアログはユーザーが答えるまで画面に残るので、
        /// こちらが先に諦めて <c>Denied</c> を確定すると「許可したのに効かない」状態になる。
        /// 実機で確認: 30 秒後に警告を出した時点でダイアログはまだ開いていた。
        /// タイムアウトは<b>警告を 1 回出す合図</b>にし、観測は続ける。
        /// </para>
        /// <para>
        /// <b>再要求はしない。待つだけ。</b>毎フレーム <c>Request</c> を投げると
        /// ダイアログが点滅し続ける（実機でしか気づけない最悪の退行）。
        /// </para>
        /// </remarks>
        private IEnumerator WaitForScenePermissionRoutine()
        {
            while (true)
            {
                float interval = _permissionGate.IsDenied
                    ? DepthWaitScheduler.SlowIntervalSeconds
                    : ScenePermissionGate.PollIntervalSeconds;

                yield return new WaitForSecondsRealtime(interval);

                float now = Time.realtimeSinceStartup;
                ScenePermissionPollResult result = _permissionGate.Poll(IsScenePermissionGranted(), now);

                if (result == ScenePermissionPollResult.Granted)
                {
                    _permissionCoroutine = null;
                    _loggedPermissionDenied = false;

                    Debug.Log("[MROCKS] USE_SCENE 権限が許可されました。環境深度の有効化をやり直します。");

                    // 許可されたので、同じ要求値でもう一度有効化を試みる（深度待ちに入る）。
                    TryEnable(_pendingPermissionMode);
                    yield break;
                }

                if (result == ScenePermissionPollResult.Denied)
                {
                    // 警告は 1 回だけ。**待機は続ける**（設定画面からの許可を拾うため）。
                    LogPermissionDeniedOnce();
                }
            }
        }

        private void LogPermissionDeniedOnce()
        {
            if (_loggedPermissionDenied) return;
            _loggedPermissionDenied = true;

            Debug.LogWarning(
                "[MROCKS] USE_SCENE 権限がまだ許可されていません。" +
                "許可されるまで待ち続けます（要求は 1 回だけ。ダイアログが残っていれば「許可」を押してください）。" +
                "この間は遮蔽なしで動作しますが、他の機能は動きます。" +
                "設定 > プライバシー から許可した場合も、このセッション中に自動で有効になります。");
        }

        private void StopPermissionWait()
        {
            if (_permissionCoroutine == null) return;

            StopCoroutine(_permissionCoroutine);
            _permissionCoroutine = null;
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
                occlusionEnabledValue: OcclusionEnabledValue,
                scenePermissionState: _permissionGate.State.ToString());
        }

        /// <summary>深度が受信できたので遮蔽を有効にする。</summary>
        /// <remarks>
        /// <b>受信開始を 1 回だけログに出す。</b>実機で「<c>_EnvironmentDepthTexture</c> が
        /// 非 null になったか」を確認する唯一の観測点なので、診断ログ（起動時 1 回）では
        /// 遅れて届いた深度を取りこぼす。ここが実機検証の判定材料になる。
        /// </remarks>
        private void ApplyOcclusion(OcclusionMode mode)
        {
            bool wasRunning = _isRunning;

            Mode = mode;
            SetOcclusionEnabled(true);
            SetRunning(true);

            if (!wasRunning)
            {
                Debug.Log(
                    $"[MROCKS] 環境深度を受信しました。遮蔽を有効にします（mode={mode} / " +
                    $"permission={_permissionGate.State}）。");
            }
        }

        /// <summary>深度到着待ちを開始する（コルーチンで回す）。</summary>
        private void BeginDepthWait(OcclusionMode mode)
        {
            _loggedStillWaiting = false;

            StopWait();
            _waitScheduler = new DepthWaitScheduler(Time.realtimeSinceStartup, _depthWaitTimeoutSeconds);
            _waitCoroutine = StartCoroutine(WaitForDepthRoutine());
        }

        /// <summary>
        /// 深度到着待ち。<b>終了しない（深度が届くまで待ち続ける）。</b>
        /// </summary>
        /// <remarks>
        /// <b>タイムアウトで <c>Mode = Off</c> にしてはいけない。</b>深度は後から届くことがあり、
        /// <see cref="Mode"/> は「受け付けた要求値」を表す契約だから（<c>findings.md</c> §26）。
        /// タイムアウトは「まだ届かない」警告を 1 回出すだけ。
        /// </remarks>
        private IEnumerator WaitForDepthRoutine()
        {
            while (true)
            {
                if (_depthManager == null)
                {
                    _waitCoroutine = null;
                    yield break;
                }

                float now = Time.realtimeSinceStartup;

                if (_waitScheduler == null || _waitScheduler.IsDue(now))
                {
                    if (StepDepthWait(_depthManager.IsDepthAvailable, now))
                    {
                        _waitCoroutine = null;
                        yield break;
                    }
                }

                // 次の判定時刻まで待つ（0.1 → 0.5 → 2 秒と間引く）。
                float delay = _waitScheduler != null
                    ? _waitScheduler.NextPollAt - Time.realtimeSinceStartup
                    : DepthWaitScheduler.InitialIntervalSeconds;

                yield return new WaitForSecondsRealtime(Mathf.Max(0.02f, delay));
            }
        }

        /// <summary>
        /// 深度待ちの判定を 1 回進める。<b>戻り値が <c>true</c> なら待機を終えてよい。</b>
        /// </summary>
        /// <remarks>
        /// <b>コルーチンから切り離してある理由:</b>EditMode ではコルーチンが進まないので、
        /// 「タイムアウトしても <see cref="Mode"/> が要求値のまま」「遅れて届いたら遮蔽が有効になる」
        /// という契約をテストで固定できない。判定だけをここへ出し、
        /// <see cref="WaitForDepthRoutine"/> は「待つ」だけを担う。
        /// </remarks>
        private bool StepDepthWait(bool isDepthAvailable, float now)
        {
            if (_waitScheduler == null) return true;

            switch (_waitScheduler.Step(isDepthAvailable, now))
            {
                case DepthWaitStep.Ready:
                    ApplyOcclusion(Mode);
                    return true;

                case DepthWaitStep.StillWaitingAfterTimeout:
                    LogStillWaitingOnce();
                    return false;

                case DepthWaitStep.Pending:
                default:
                    // **諦めない。**タイムアウト後も待機を続ける。
                    return false;
            }
        }

        private void LogStillWaitingOnce()
        {
            if (_loggedStillWaiting) return;
            _loggedStillWaiting = true;

            Debug.LogWarning(
                $"[MROCKS] Environment Depth が {_depthWaitTimeoutSeconds:0.#} 秒以内に届きませんでした。" +
                "待機は続けます（USE_SCENE 権限と実機の深度供給を確認してください）。");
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

        /// <summary>
        /// テスト用: 深度待ちの状態を（コルーチンを起動せずに）作る。
        /// </summary>
        /// <param name="mode">要求モード。<see cref="Mode"/> にも入る。</param>
        /// <param name="now">待機開始時刻。</param>
        internal void PrepareDepthWaitForTest(OcclusionMode mode, float now)
        {
            Mode = mode;
            _loggedStillWaiting = false;
            _waitScheduler = new DepthWaitScheduler(now, _depthWaitTimeoutSeconds);
        }

        /// <summary>テスト用: 深度待ちの判定を 1 回進める（<c>true</c> で待機終了）。</summary>
        internal bool StepDepthWaitForTest(bool isDepthAvailable, float now)
            => StepDepthWait(isDepthAvailable, now);

        /// <summary>テスト用: 権限状態機械を直接読む。</summary>
        internal ScenePermissionGate PermissionGateForTest => _permissionGate;

        /// <summary>テスト用: 権限待ちのタイムアウト秒を差し替える。</summary>
        internal void SetDepthWaitTimeoutForTest(float seconds) => _depthWaitTimeoutSeconds = seconds;
#endif
    }
}
