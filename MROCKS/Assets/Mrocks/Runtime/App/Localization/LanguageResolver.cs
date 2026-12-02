namespace Mrocks.App.Localization
{
    /// <summary>
    /// 言語の決定規則（設計 05 §2.1）と、保存コード（<c>"ja"</c> / <c>"en"</c>）の変換。純関数のみ。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>優先順位:</b>保存値（アプリ内セレクタ）→ 端末言語 → 英語。
    /// 保存値が壊れていても端末言語へ落ちるだけで、起動不能にはならない。
    /// </para>
    /// <para>
    /// <b>保存コードを enum の <c>ToString()</c> に依存させない理由:</b>enum 名を
    /// <c>Japanese</c> へ変えただけで保存済みの選択が読めなくなる。<see cref="TryParse"/> /
    /// <see cref="CodeOf"/> の 2 関数だけが対応を知る。
    /// </para>
    /// <para>
    /// <b><see cref="TryParse"/> は大文字小文字を区別する。</b>保存する値は自分で書いた
    /// <see cref="CodeOf"/> の出力だけなので、<c>"JA"</c> が来たら「外部が書いた壊れた値」である。
    /// 寛容に受けると、将来 <c>"ja-JP"</c> のようなロケール文字列を保存する変更と衝突する。
    /// </para>
    /// </remarks>
    public static class LanguageResolver
    {
        /// <summary>日本語の保存コード。</summary>
        public const string CodeJa = "ja";

        /// <summary>英語の保存コード。</summary>
        public const string CodeEn = "en";

        /// <summary>言語を解決する（設計 05 §2.2 の疑似コード）。</summary>
        /// <param name="deviceLanguage">端末言語の候補（<see cref="UiLanguageService.DetectDeviceLanguage"/> の結果）。</param>
        /// <param name="storedCode">保存済みのコード。無ければ <c>null</c> / 空文字。</param>
        /// <remarks>
        /// <b>未知の保存値は「保存なし」と同じ扱い</b>にする（例外にしない）。
        /// 保存値を読めないだけでアプリが起動しない、という失敗を作らないため。
        /// </remarks>
        public static UiLanguage Resolve(UiLanguage deviceLanguage, string storedCode)
        {
            return TryParse(storedCode, out var stored) ? stored : deviceLanguage;
        }

        /// <summary>保存コードを言語へ変換する。<b>未知の値・<c>null</c>・大文字は false</b>。</summary>
        public static bool TryParse(string code, out UiLanguage language)
        {
            switch (code)
            {
                case CodeJa:
                    language = UiLanguage.Ja;
                    return true;
                case CodeEn:
                    language = UiLanguage.En;
                    return true;
                default:
                    language = UiLanguage.En; // 呼び出し側が out を読んでも既定言語になる（未初期化値にしない）
                    return false;
            }
        }

        /// <summary>言語を保存コードへ変換する。</summary>
        /// <remarks>
        /// <b>既定ラベルを書かない</b>（<c>-warnaserror:CS8509</c>）。言語を増やしたら
        /// 保存コードの追加を忘れてコンパイルが止まる。
        /// </remarks>
        public static string CodeOf(UiLanguage language)
        {
            return language switch
            {
                UiLanguage.Ja => CodeJa,
                UiLanguage.En => CodeEn
            };
        }
    }
}
