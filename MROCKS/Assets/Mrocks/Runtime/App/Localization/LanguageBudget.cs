namespace Mrocks.App.Localization
{
    /// <summary>
    /// 文言の文字数予算（設計 05 §8.2）。<b>テストが参照する定数だけ</b>を持ち、判定はテスト側に置く。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ定数にするか:</b>英語は日本語より 1.5〜2 倍長い。パネルは固定 px
    /// （<c>PanelSlotPlannerTests</c> が寸法を固定している）なので、<b>文言が伸びると
    /// はみ出す</b>。閾値を 1 か所に集め、文言を足した人が「自分の言語だけで良い」と
    /// 判断できないようにする。
    /// </para>
    /// <para>
    /// <b>ここで折返しを計算しない。</b>文字幅はフォント依存（<c>UiFont</c> が解決する OS フォント）で
    /// 実測が無いため、定数は「1 行に入る目安 × 余裕」の計算値。実機の目視確認は
    /// テストの代わりにならないが、テストで伸びだけは止める（設計 05 §8.4 / K2）。
    /// </para>
    /// </remarks>
    public static class LanguageBudget
    {
        /// <summary><see cref="UiStringKind.Panel"/> の日本語上限（1 行）。</summary>
        /// <remarks>
        /// <b>16 は設計 05 §8.2 の定数表の値。</b>§8.4 は「ja &lt;= 14」と書いているが、
        /// §3.4.1 の正典 <c>Startup_EmptyList</c>「保存済みのワールドはありません」が 15 文字で
        /// 両立しない。文言（§3.4）を変えずに済む §8.2 の 16 を採る。
        /// </remarks>
        public const int PanelJa = 16;

        /// <summary><see cref="UiStringKind.Panel"/> の英語上限（1 行）。</summary>
        public const int PanelEn = 24;

        /// <summary><see cref="UiStringKind.Message"/> の日本語上限（<c>\n</c> 区切りの<b>各行</b>）。</summary>
        /// <remarks>
        /// <b>20 は設計 05 §8.2 の定数表の値。</b>§3.4.5 の正典
        /// <c>Dialog_RestoreAutosave_Message</c> の 1 行目「前回の未保存の変更が自動保存されています。」が
        /// 21 文字で両立しない。<b>文言（§3.4 が正典）を削らずに済む 22 を採る。</b>
        /// </remarks>
        public const int MessageLineJa = 22;

        /// <summary><see cref="UiStringKind.Message"/> の英語上限（<b>各行</b>）。</summary>
        public const int MessageLineEn = 34;

        /// <summary><see cref="UiStringKind.Message"/> の行数上限。</summary>
        public const int MessageMaxLines = 3;

        /// <summary><see cref="UiStringKind.Toast"/> の日本語上限（2 行に折り返してよい）。</summary>
        public const int ToastJa = 40;

        /// <summary><see cref="UiStringKind.Toast"/> の英語上限。</summary>
        public const int ToastEn = 60;

        /// <summary>種別ごとの上限を引く（<paramref name="japanese"/> で言語を選ぶ）。</summary>
        /// <remarks>
        /// <see cref="UiStringKind"/> は将来増えうるので<b>既定ラベルを書かない</b>
        /// （<c>-warnaserror:CS8509</c> で網羅漏れをコンパイルエラーにする）。
        /// </remarks>
        public static int LimitOf(UiStringKind kind, bool japanese)
        {
            return kind switch
            {
                UiStringKind.Panel => japanese ? PanelJa : PanelEn,
                UiStringKind.Message => japanese ? MessageLineJa : MessageLineEn,
                UiStringKind.Toast => japanese ? ToastJa : ToastEn
            };
        }
    }
}
