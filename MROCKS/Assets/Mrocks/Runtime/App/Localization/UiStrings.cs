namespace Mrocks.App.Localization
{
    using System.Globalization;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>
    /// 現在言語で UI 文字列を引く唯一の入口（設計 05 §4.1）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b><see cref="Language"/> の既定は <see cref="UiLanguage.En"/>。</b>EditMode テストを
    /// 端末言語（macOS の日本語設定など）に依存させないため。起動時は
    /// <see cref="UiLanguageService.Initialize"/> が必ず上書きする。
    /// </para>
    /// <para>
    /// <b>書き込むのは <see cref="UiLanguageService"/> だけ。</b><c>PanelView</c> などは読むだけ。
    /// 書き込みが散ると「言語を変えたのに一部のパネルだけ前の言語」という状態が作れてしまう。
    /// </para>
    /// <para>
    /// <b>文言の追加は <see cref="UiStringTable"/> と <see cref="UiStringId"/> の 2 か所だけ。</b>
    /// ここにリテラルを書かない。
    /// </para>
    /// </remarks>
    public static class UiStrings
    {
        /// <summary>現在の言語。<b>既定は英語</b>（テストを端末言語に依存させない）。</summary>
        public static UiLanguage Language { get; set; } = UiLanguage.En;

        /// <summary>現在言語の文言。<b>空文字を返さない</b>（§6 のフォールバック）。</summary>
        public static string Get(UiStringId id)
            => UiStringResolver.Resolve(Language, id, UiStringTable.Ja, UiStringTable.En);

        /// <summary>指定言語の文言（テスト・ログ用）。</summary>
        public static string Get(UiLanguage language, UiStringId id)
            => UiStringResolver.Resolve(language, id, UiStringTable.Ja, UiStringTable.En);

        /// <summary><c>{0}</c> 等を埋める。</summary>
        /// <remarks>
        /// <b><see cref="CultureInfo.InvariantCulture"/> を必ず使う。</b>ロケールによって
        /// 小数点や桁区切りが変わり、同じ数値でも表示が変わるのを防ぐ（既存の
        /// <c>WorldRepository</c> と同じ方針）。
        /// </remarks>
        public static string Format(UiStringId id, params object[] args)
            => string.Format(CultureInfo.InvariantCulture, Get(id), args);

        /// <summary><see cref="BlockColorId"/> → <c>Palette_Color_*</c> の文言。</summary>
        /// <remarks>
        /// <b>色名はデータではなく UI の文言。</b><see cref="PaletteSpec"/> に日本語名を置くと
        /// <c>MROCKS.Core</c> が表示言語を知ることになる（設計 05 §5）。範囲外は空文字
        /// （<see cref="PaletteSpec.Hex"/> が緑へ丸めるのとは非対称だが、文言は「出すものが無い」が正しい）。
        /// </remarks>
        public static string GetColorName(BlockColorId color)
        {
            int index = (int)color;
            if (index < 0 || index >= PaletteSpec.Count) return string.Empty;

            return color switch
            {
                BlockColorId.Green => Get(UiStringId.Palette_Color_Green),
                BlockColorId.Red => Get(UiStringId.Palette_Color_Red),
                BlockColorId.Blue => Get(UiStringId.Palette_Color_Blue),
                BlockColorId.Yellow => Get(UiStringId.Palette_Color_Yellow),
                BlockColorId.Orange => Get(UiStringId.Palette_Color_Orange),
                BlockColorId.Pink => Get(UiStringId.Palette_Color_Pink),
                BlockColorId.Cyan => Get(UiStringId.Palette_Color_Cyan),
                BlockColorId.White => Get(UiStringId.Palette_Color_White),
                BlockColorId.Black => Get(UiStringId.Palette_Color_Black)
            };
        }
    }
}
