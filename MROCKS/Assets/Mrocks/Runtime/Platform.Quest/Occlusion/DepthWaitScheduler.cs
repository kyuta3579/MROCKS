namespace Mrocks.Platform.Quest.Occlusion
{
    /// <summary>深度到着待ちの 1 フレーム分の判定結果。</summary>
    public enum DepthWaitStep
    {
        /// <summary>まだ深度が届いていない。次に判定する時刻まで待つ。</summary>
        Pending = 0,

        /// <summary>深度が届いた。<b>遮蔽を有効にしてよい。</b></summary>
        Ready = 1,

        /// <summary>深度はまだだが、タイムアウトを初めて超えた。<b>警告を 1 回だけ出す。</b></summary>
        StillWaitingAfterTimeout = 2
    }

    /// <summary>
    /// 「深度テクスチャが届くまで待つ」の<b>待ち方だけ</b>を決める純ロジック。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ純クラスに切り出すか:</b>コルーチンは EditMode で回しにくい。しかし
    /// ここで守りたい契約は<b>時間の扱い</b>だけ:
    /// </para>
    /// <list type="bullet">
    /// <item><description><b>タイムアウトしても諦めない。</b>深度は後から届くことがある（実機で確定）。
    /// タイムアウトは「警告を 1 回出す合図」に格下げし、待機は続ける。</description></item>
    /// <item><description><b>ポーリングを間引く。</b>0.1 秒 → 0.5 秒 → 2 秒。数分待つ前提でも
    /// 毎フレームの負荷にしない。</description></item>
    /// </list>
    /// <para>
    /// <b>以前の実装（<c>findings.md</c> §26 の原因）:</b>5 秒で <c>Mode = Off</c> にして
    /// <c>SetRunning(false)</c> していた。<c>Mode</c> は「受け付けた要求値」を表す契約なので、
    /// 深度が遅れて届いても<b>要求値が消える</b>のは誤り。要求値は保持し続ける。
    /// </para>
    /// </remarks>
    public sealed class DepthWaitScheduler
    {
        /// <summary>通常のポーリング間隔（秒）。</summary>
        public const float InitialIntervalSeconds = 0.1f;

        /// <summary>2 段目のポーリング間隔（秒）。</summary>
        public const float MediumIntervalSeconds = 0.5f;

        /// <summary>3 段目（最も粗い）ポーリング間隔（秒）。負荷を落とす。</summary>
        public const float SlowIntervalSeconds = 2f;

        /// <summary>2 段目へ移るまでの秒数。</summary>
        public const float MediumAfterSeconds = 10f;

        /// <summary>3 段目へ移るまでの秒数。</summary>
        public const float SlowAfterSeconds = 30f;

        private readonly float _timeoutSeconds;
        private float _startedAt;
        private float _nextPollAt;
        private bool _timeoutReported;

        /// <summary>コンストラクタ。</summary>
        /// <param name="startedAt">待機を開始した時刻（<c>Time.realtimeSinceStartup</c>）。</param>
        /// <param name="timeoutSeconds">「まだ届かない」警告を出すまでの秒数。</param>
        public DepthWaitScheduler(float startedAt, float timeoutSeconds)
        {
            _startedAt = startedAt;
            _timeoutSeconds = timeoutSeconds > 0f ? timeoutSeconds : 0f;
            _nextPollAt = startedAt;
        }

        /// <summary>待機を開始した時刻。</summary>
        public float StartedAt => _startedAt;

        /// <summary>「まだ届かない」警告を出したか（<b>1 回だけ</b>）。</summary>
        public bool TimeoutReported => _timeoutReported;

        /// <summary>次に判定する時刻。</summary>
        public float NextPollAt => _nextPollAt;

        /// <summary>
        /// 指定時刻が次の判定時刻に達しているか。<c>false</c> なら判定を飛ばしてよい。
        /// </summary>
        public bool IsDue(float now) => now >= _nextPollAt;

        /// <summary>
        /// 1 回分の判定を進める。
        /// </summary>
        /// <param name="isDepthAvailable">その時点の <c>IsDepthAvailable</c>。</param>
        /// <param name="now">現在時刻（<c>Time.realtimeSinceStartup</c>）。</param>
        /// <returns>判定結果。<b><see cref="DepthWaitStep.Pending"/> でも待機は継続する。</b></returns>
        /// <remarks>
        /// <b>深度の到着が最優先。</b>タイムアウト判定より先に見る。時刻が飛んで
        /// タイムアウトと到着が同じ判定に重なっても、遮蔽を有効にできる方を選ぶ。
        /// </remarks>
        public DepthWaitStep Step(bool isDepthAvailable, float now)
        {
            if (isDepthAvailable) return DepthWaitStep.Ready;

            bool timedOut = _timeoutSeconds > 0f && now - _startedAt >= _timeoutSeconds;

            _nextPollAt = now + GetInterval(now);

            if (!timedOut) return DepthWaitStep.Pending;

            if (_timeoutReported) return DepthWaitStep.Pending;

            _timeoutReported = true;
            return DepthWaitStep.StillWaitingAfterTimeout;
        }

        /// <summary>現在時刻でのポーリング間隔を返す。</summary>
        /// <remarks>
        /// <b>待機時間に応じて 0.1 → 0.5 → 2 秒へ間引く。</b>タイムアウト（警告の合図）とは
        /// 独立している。タイムアウトを 5 秒にしても、待ち続けるほど間隔は延びる。
        /// </remarks>
        public float GetInterval(float now)
        {
            float elapsed = now - _startedAt;

            if (elapsed >= SlowAfterSeconds) return SlowIntervalSeconds;
            if (elapsed >= MediumAfterSeconds) return MediumIntervalSeconds;
            return InitialIntervalSeconds;
        }

        /// <summary>
        /// 待機をやり直す（深度が一度来て失われた後など）。
        /// </summary>
        public void Restart(float now)
        {
            _startedAt = now;
            _nextPollAt = now;
            _timeoutReported = false;
        }
    }
}
