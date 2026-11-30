namespace Mrocks.Platform
{
    /// <summary>
    /// 実行中のプラットフォーム情報。設計 01 §5.1。
    /// </summary>
    /// <remarks>
    /// <para>
    /// ログ・診断・<see cref="Mrocks.Core.Storage"/> のメタ情報に「どのビルドか」を残すためだけに使う。
    /// <b>ゲームロジックはこの値で分岐してはならない</b>（分岐は asmdef の <c>includePlatforms</c> と
    /// <see cref="IOcclusionProvider"/> 等の interface 差し替えで行う。設計 01 §5.6）。
    /// </para>
    /// <para>
    /// プラットフォーム define（<c>UNITY_ANDROID</c> / <c>UNITY_VISIONOS</c>）と
    /// <c>UNITY_EDITOR</c> は<b>別物</b>として扱う。Editor 上で Simulator を動かしているときは
    /// 「Quest 実装が Editor で走っている」状態であり、<c>PlatformId</c> が <c>quest</c> でも
    /// 実機ではない。<see cref="IsEditor"/> を併記して区別する。
    /// </para>
    /// </remarks>
    public interface IPlatformInfo
    {
        /// <summary>プラットフォーム識別子。<c>quest</c> / <c>visionos</c> / <c>unknown</c> など。</summary>
        string PlatformId { get; }

        /// <summary>表示用の名前（診断ログ用）。</summary>
        string DisplayName { get; }

        /// <summary><c>UNITY_EDITOR</c> で動いているか。</summary>
        bool IsEditor { get; }
    }
}
