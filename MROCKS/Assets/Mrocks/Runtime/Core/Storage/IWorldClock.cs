namespace Mrocks.Platform
{
    using System;

    /// <summary>
    /// 保存タイムスタンプの供給元。テストで時刻を固定するために抽象化する（設計 02 §1.3 / §3.9）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>アセンブリ配置について（設計からの逸脱）:</b> 設計書は <c>Platform.Abstractions</c> 配下としているが、
    /// <see cref="Mrocks.Core.Storage.WorldRepository"/> が保存時刻の刻印にこの型を使う。
    /// 依存の向きは <c>Core → Platform.Abstractions</c> の一方向のみ（設計 01 §1.1）なので、
    /// Abstractions に置くと循環参照になる。よって**ファイルは Core 側に置き、名前空間だけ設計どおり
    /// <c>Mrocks.Platform</c> を維持**する（全アセンブリが Core を参照するため、利用側の using は変わらない）。
    /// </para>
    /// </remarks>
    public interface IWorldClock
    {
        /// <summary>現在時刻（UTC）。</summary>
        DateTime UtcNow { get; }

        /// <summary>
        /// ISO-8601 UTC 文字列（<c>yyyy-MM-ddTHH:mm:ssZ</c>）。保存 DTO へそのまま入る。
        /// </summary>
        string UtcNowIso8601();
    }

    /// <summary>
    /// <see cref="DateTime.UtcNow"/> を使う既定実装。
    /// </summary>
    public sealed class SystemWorldClock : IWorldClock
    {
        /// <summary>共有インスタンス（状態を持たないので使い回してよい）。</summary>
        public static readonly SystemWorldClock Instance = new SystemWorldClock();

        /// <summary>
        /// <c>DateTime.UtcNow</c> の書式。秒精度に丸める（設計 02 §3.2 のファイル名・ID と桁を揃える）。
        /// </summary>
        /// <remarks>
        /// <c>T</c> と <c>Z</c> は ISO-8601 のリテラルなのでシングルクォートで囲む。
        /// .NET のカスタム書式では非クォートの <c>T</c> / <c>Z</c> は書式指定子として解釈され得るため、
        /// 「意図せず別の書式へ化ける」のを防ぐ（FIX-9）。
        /// この定数はファイル名のタイムスタンプ書式（<see cref="Mrocks.Core.Storage.WorldRepository"/>）とは別物。
        /// </remarks>
        public const string Iso8601Format = "yyyy-MM-dd'T'HH:mm:ss'Z'";

        public DateTime UtcNow => DateTime.UtcNow;

        public string UtcNowIso8601()
            => UtcNow.ToString(Iso8601Format, System.Globalization.CultureInfo.InvariantCulture);
    }
}
