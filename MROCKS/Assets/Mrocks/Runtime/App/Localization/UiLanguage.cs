namespace Mrocks.App.Localization
{
    /// <summary>
    /// アプリが提供する表示言語。設計 05 §2。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b><see cref="En"/> を 0 にする理由:</b><c>default(UiLanguage)</c>（＝未初期化）が
    /// 英語になる。設計 05 §2.1 規則 3「未対応の端末言語は英語」と同じ側へ倒しておくと、
    /// 初期化前に文字列を引いても<b>生キーや空文字ではなく英語</b>が出る。
    /// </para>
    /// <para>
    /// <b>保存文字列（<c>"ja"</c> / <c>"en"</c>）との対応は <see cref="LanguageResolver"/> だけが知る。</b>
    /// ここに <c>ToString()</c> 依存の変換を置くと、enum 名の変更が保存データを壊す。
    /// </para>
    /// </remarks>
    public enum UiLanguage
    {
        /// <summary>英語。未対応言語のフォールバック先でもある。</summary>
        En = 0,

        /// <summary>日本語。</summary>
        Ja = 1
    }
}
