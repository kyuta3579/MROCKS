namespace Mrocks.App.Lifecycle
{
    /// <summary>
    /// 復旧用オートセーブのスロットル判定（純ロジック）。設計 03 §5.5。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ純ロジックに切り出すか:</b><see cref="UnsavedChangesWatcher"/> は
    /// <see cref="UnityEngine.MonoBehaviour"/> なので EditMode で
    /// <c>OnApplicationPause</c> を発火させられない。判定（書くべきか）だけをここへ出し、
    /// I11（未保存なら書く）/ I12（未保存でないなら書かない）を EditMode で固定する。
    /// </para>
    /// <para>
    /// <b>スロットル 5 秒。</b>Universal Menu の開閉連打や、HMD 脱着 → pause の連続で
    /// 同じ内容を何度も書かないため。ブロック 20000 個でも数百 KB なので 1 回のコストは軽いが、
    /// 書き込み中に pause が重なると I/O を待たされるので間隔を空ける。
    /// </para>
    /// </remarks>
    public sealed class AutosaveThrottle
    {
        /// <summary>既定の最短間隔（秒）。設計 03 §5.4。</summary>
        public const float DefaultIntervalSeconds = 5f;

        private readonly float _intervalSeconds;

        /// <summary>直近に書いた時刻。まだ書いていなければ <see cref="float.NegativeInfinity"/>。</summary>
        private float _lastTime = float.NegativeInfinity;

        /// <summary>コンストラクタ。</summary>
        /// <param name="intervalSeconds">最短間隔（秒）。負値は 0 として扱う。</param>
        public AutosaveThrottle(float intervalSeconds = DefaultIntervalSeconds)
        {
            _intervalSeconds = intervalSeconds < 0f ? 0f : intervalSeconds;
        }

        /// <summary>最短間隔（秒）。</summary>
        public float IntervalSeconds => _intervalSeconds;

        /// <summary>最後に <see cref="MarkWritten"/> を呼んだ時刻。</summary>
        public float LastWrittenAt => _lastTime;

        /// <summary>まだ一度も書いていないか。</summary>
        public bool HasNeverWritten => float.IsNegativeInfinity(_lastTime);

        /// <summary>
        /// いま書いてよいか。<b>未保存でなければ常に <c>false</c></b>（I12）。
        /// </summary>
        /// <param name="isDirty">編集中ワールドが未保存か。</param>
        /// <param name="nowSeconds">現在時刻（<c>Time.realtimeSinceStartup</c> 相当）。</param>
        public bool ShouldWrite(bool isDirty, float nowSeconds)
        {
            if (!isDirty) return false;
            if (HasNeverWritten) return true;

            return nowSeconds - _lastTime >= _intervalSeconds;
        }

        /// <summary>書いたことを記録する。</summary>
        public void MarkWritten(float nowSeconds) => _lastTime = nowSeconds;

        /// <summary>履歴を捨てる（ワールドを切り替えたとき）。次の要求は必ず通る。</summary>
        public void Reset() => _lastTime = float.NegativeInfinity;
    }
}
