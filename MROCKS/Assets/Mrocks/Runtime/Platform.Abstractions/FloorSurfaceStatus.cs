namespace Mrocks.Platform
{
    /// <summary>床の状態。設計 01 §5.8.2。</summary>
    /// <remarks>
    /// <b>値を詰めない。</b>診断ログ・トーストの文言選択に使う名前が出る（<c>PlacementRejection</c> と同じ理由）。
    /// </remarks>
    public enum FloorSurfaceStatus
    {
        /// <summary>MRUK から床を取得できた。</summary>
        Detected = 0,

        /// <summary>
        /// 取得できなかったので足下平面（±10m の正方形）を使っている。<b>配置は許可する</b>
        /// （設計 03 §1.6.4 / ユーザー決定 2026-11-30）。
        /// </summary>
        Fallback = 1,

        /// <summary>
        /// この端末では床検出そのものが使えない（<c>IsSupported == false</c>）。
        /// <see cref="Fallback"/> と同じ床を使うが、トーストの文言が違う
        /// （「未検出」ではなく「非対応」）。
        /// </summary>
        Unavailable = 2
    }
}
