namespace Mrocks.Platform.Quest.Occlusion
{
    /// <summary>
    /// <c>USE_SCENE</c>（<c>com.oculus.permission.USE_SCENE</c>）権限の状態。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>「未確認」を初期状態として持つ理由:</b>起動直後は「許可されている」とも
    /// 「拒否された」とも決まっていない。いきなり <c>Denied</c> から始めると
    /// 一度も要求しないまま遮蔽を諦めてしまう。
    /// </para>
    /// <para>
    /// <b><c>Requesting</c> は「要求を出して結果待ち」</b>。Android の権限ダイアログは
    /// 非同期なので、<see cref="ScenePermissionGate"/> が許可されたかどうかをポーリングで判定する。
    /// </para>
    /// </remarks>
    public enum ScenePermissionState
    {
        /// <summary>まだ確認していない（要求もしていない）。</summary>
        Unknown = 0,

        /// <summary>要求を出して結果待ち（ダイアログ表示中）。</summary>
        Requesting = 1,

        /// <summary>許可済み。</summary>
        Granted = 2,

        /// <summary>拒否された / タイムアウトした。<b>以後は再要求しない</b>。</summary>
        Denied = 3
    }

    /// <summary>権限ポーリング 1 回分の結果。</summary>
    public enum ScenePermissionPollResult
    {
        /// <summary>まだ分からない（ダイアログ操作待ち）。</summary>
        Pending = 0,

        /// <summary>許可された。</summary>
        Granted = 1,

        /// <summary>拒否された / タイムアウトした。</summary>
        Denied = 2
    }

    /// <summary>
    /// <c>USE_SCENE</c> 権限の状態機械。<b><see cref="UnityEngine.MonoBehaviour"/> に依存しない。</b>
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ純クラスに切り出すか:</b>権限の要求は「1 回だけ」「拒否されたら以後要求しない」
    /// 「要求中は重ねて要求しない」という<b>状態の契約</b>を持つ。コルーチンの中に書くと
    /// EditMode テストで回せず、毎フレーム要求する退行（ダイアログが延々と出る）を検出できない。
    /// 状態だけをここへ出し、<c>EnvironmentDepthOcclusionProvider</c> は
    /// 「<see cref="ShouldRequest"/> が true のとき 1 回だけ Android に要求する」だけを行う。
    /// </para>
    /// <para>
    /// <b>「拒否」は再要求の禁止であって、永久の諦めではない。</b>実機では権限ダイアログが
    /// タイムアウト後も開いたままで、ユーザーが後から「許可」を押せる。また設定画面から
    /// 許可することもできる。<b><see cref="Poll"/> はいつでも <c>Granted</c> を優先して返す</b>
    /// （<c>Denied</c> からの復帰を許す）。ここを塞ぐと「許可したのに遮蔽が効かない」になる。
    /// </para>
    /// <para>
    /// <b>背景（実機で確定した原因・<c>findings.md</c> §26）:</b>Quest 3 実機では
    /// <c>USE_SCENE</c> が <c>granted=false</c> のままだった。Meta XR SDK の
    /// <c>EnvironmentDepthManager.OnEnable</c> は権限が無いと <c>SetDepthEnabled</c> を
    /// 呼ばないため、深度が永遠に届かない。<b>アプリ側から要求しない限り遮蔽は動かない。</b>
    /// </para>
    /// </remarks>
    public sealed class ScenePermissionGate
    {
        /// <summary>権限ダイアログの結果を確認する間隔（秒）。</summary>
        public const float PollIntervalSeconds = 0.5f;

        /// <summary>要求を諦めるまでの秒数。<b>これ以降は再要求しない。</b></summary>
        public const float RequestTimeoutSeconds = 30f;

        /// <summary>現在の状態。</summary>
        public ScenePermissionState State { get; private set; } = ScenePermissionState.Unknown;

        /// <summary>要求を開始した時刻（<see cref="UnityEngine.Time.realtimeSinceStartup"/> 基準）。</summary>
        public float RequestStartedAt { get; private set; }

        /// <summary>要求を諦める時刻。</summary>
        public float RequestDeadline => RequestStartedAt + RequestTimeoutSeconds;

        /// <summary>
        /// これから要求してよいか。<b><see cref="ScenePermissionState.Unknown"/> のときだけ true。</b>
        /// </summary>
        /// <remarks>
        /// 二重要求の防止はここ 1 箇所で担保する。要求中・拒否済み・許可済みはどれも false。
        /// </remarks>
        public bool ShouldRequest => State == ScenePermissionState.Unknown;

        /// <summary>許可済みか。</summary>
        public bool IsGranted => State == ScenePermissionState.Granted;

        /// <summary>拒否済み（またはタイムアウト）か。<b>この状態からは要求しない。</b></summary>
        public bool IsDenied => State == ScenePermissionState.Denied;

        /// <summary>要求中（結果待ち）か。</summary>
        public bool IsWaiting => State == ScenePermissionState.Requesting;

        /// <summary>
        /// 要求を開始する。<b><see cref="ShouldRequest"/> が true のときだけ成功する。</b>
        /// </summary>
        /// <param name="now">現在時刻（<c>Time.realtimeSinceStartup</c>）。</param>
        /// <returns>このクライアントが実際に Android へ要求を出すべきなら <c>true</c>。</returns>
        public bool BeginRequest(float now)
        {
            if (!ShouldRequest) return false;

            State = ScenePermissionState.Requesting;
            RequestStartedAt = now;
            return true;
        }

        /// <summary>
        /// ポーリング 1 回分を反映する。
        /// </summary>
        /// <param name="isGranted">その時点で権限が許可されているか。</param>
        /// <param name="now">現在時刻（<c>Time.realtimeSinceStartup</c>）。</param>
        /// <returns>判定結果。<see cref="ScenePermissionPollResult.Pending"/> なら待ち続ける。</returns>
        /// <remarks>
        /// <b>許可が最優先。</b>タイムアウト時刻を過ぎていても、その瞬間に許可されていれば
        /// <see cref="ScenePermissionPollResult.Granted"/> を返す（ユーザーがダイアログを
        /// ゆっくり操作した場合を取りこぼさない）。
        /// </remarks>
        public ScenePermissionPollResult Poll(bool isGranted, float now)
        {
            if (isGranted)
            {
                MarkGranted();
                return ScenePermissionPollResult.Granted;
            }

            if (State == ScenePermissionState.Denied) return ScenePermissionPollResult.Denied;
            if (State != ScenePermissionState.Requesting) return ScenePermissionPollResult.Pending;

            if (now - RequestStartedAt >= RequestTimeoutSeconds)
            {
                MarkDenied();
                return ScenePermissionPollResult.Denied;
            }

            return ScenePermissionPollResult.Pending;
        }

        /// <summary>許可済みとして記録する（要求を経由せず確認できた場合に使う）。</summary>
        public void MarkGranted() => State = ScenePermissionState.Granted;

        /// <summary>拒否として記録する。<b>以後 <see cref="ShouldRequest"/> は false のまま。</b></summary>
        public void MarkDenied() => State = ScenePermissionState.Denied;

        /// <summary>初期状態へ戻す（テスト / 「設定から許可された」ことをやり直したい場合のみ）。</summary>
        public void Reset() => State = ScenePermissionState.Unknown;
    }
}
