namespace Mrocks.App.Localization
{
    using System.Collections.Generic;

    /// <summary>
    /// 言語と ID から文言を解決する純関数（設計 05 §6）。<b>表を引数で受け取る</b>ので、
    /// 偽のテーブルを渡して全分岐を EditMode で固定できる。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>規則をここ 1 か所に閉じ込める理由:</b><see cref="UiStrings"/> は現在言語を渡すだけ、
    /// <see cref="UiLanguageService"/> は言語を決めるだけにしてある。フォールバックの判断が
    /// 2 か所に散ると「日本語が空のときだけ英語」という規則が片方で崩れる。
    /// </para>
    /// <para>
    /// <b>絶対に返さないもの:</b>キー名（<c>"Startup_NewWorld"</c> のような生 ID）と <c>null</c>。
    /// 呼び出し側に <c>string.IsNullOrEmpty</c> を書かせないための契約。
    /// 範囲外の ID だけは <see cref="string.Empty"/> を返す（例外は投げない）。
    /// </para>
    /// </remarks>
    public static class UiStringResolver
    {
        /// <summary>言語と ID から文言を解決する。<b>空文字・null・範囲外を返さない</b>（範囲外のみ空文字）。</summary>
        /// <param name="language">要求言語。</param>
        /// <param name="id">文字列 ID。</param>
        /// <param name="ja">日本語のテーブル（添字 = ID）。</param>
        /// <param name="en">英語のテーブル（添字 = ID）。</param>
        /// <remarks>
        /// <b>日本語が空なら英語へフォールバックする</b>（VRC.Quest.Functional.13 の「未対応言語は英語」）。
        /// 英語が空のときは空文字を返す（英語は最終フォールバック先なので、そこが空なら出すものが無い）。
        /// 表が短い（偽テーブル）場合も範囲外として扱い、例外にしない。
        /// </remarks>
        public static string Resolve(
            UiLanguage language,
            UiStringId id,
            IReadOnlyList<string> ja,
            IReadOnlyList<string> en)
        {
            int index = (int)id;
            if (index < 0) return string.Empty;

            string jaText = index < (ja?.Count ?? 0) ? ja[index] : null;
            string enText = index < (en?.Count ?? 0) ? en[index] : null;

            if (language == UiLanguage.Ja)
            {
                return !string.IsNullOrEmpty(jaText) ? jaText : enText ?? string.Empty;
            }

            return !string.IsNullOrEmpty(enText) ? enText : string.Empty;
        }
    }
}
