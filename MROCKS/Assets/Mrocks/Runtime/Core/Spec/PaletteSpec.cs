namespace Mrocks.Core.Spec
{
    using Mrocks.Core.Model;
    using UnityEngine;

    /// <summary>
    /// 9 色のパレット。設計 02 §1.5 の表が正典。
    /// 並び順は <see cref="BlockColorId"/> の値と一致させる（テスト D3 で固定）。
    /// </summary>
    /// <remarks>
    /// Linear 値はハードコードしない。sRGB の hex から実行時に <see cref="Color.linear"/> を求める。
    /// 数値を焼き込むと sRGB/Linear の取り違えが起きるため（設計 02 §1.5 の実装指示）。
    /// </remarks>
    public static class PaletteSpec
    {
        /// <summary>色数。<see cref="BlockSpec.ColorCount"/> と一致する。</summary>
        public const int Count = BlockSpec.ColorCount;

        /// <summary>sRGB の hex 文字列。添字 = <see cref="BlockColorId"/> の値。</summary>
        private static readonly string[] HexByColor =
        {
            "#2ECC40", // Green  緑
            "#E03C3C", // Red    赤
            "#2D6BFF", // Blue   青
            "#FFD200", // Yellow 黄
            "#FF8A1E", // Orange オレンジ
            "#FF5FA2", // Pink   ピンク
            "#29D9D5", // Cyan   シアン
            "#F2F2F2", // White  白
            "#1A1A1A"  // Black  黒
        };

        /// <summary>日本語の表示名。添字 = <see cref="BlockColorId"/> の値。</summary>
        private static readonly string[] DisplayNameJaByColor =
        {
            "緑", "赤", "青", "黄色", "オレンジ", "ピンク", "シアン", "白", "黒"
        };

        /// <summary>hex 文字列（sRGB）。範囲外は緑を返す。</summary>
        public static string Hex(BlockColorId color)
            => HexByColor[Index(color)];

        /// <summary>表示名（日本語）。範囲外は空文字。</summary>
        public static string DisplayNameJa(BlockColorId color)
        {
            int i = (int)color;
            return i >= 0 && i < DisplayNameJaByColor.Length ? DisplayNameJaByColor[i] : string.Empty;
        }

        /// <summary>sRGB の色。パースに失敗した場合はマゼンタ（目立たせる）。</summary>
        public static Color Srgb(BlockColorId color)
            => ColorUtility.TryParseHtmlString(Hex(color), out var srgb) ? srgb : Color.magenta;

        /// <summary>リニア空間の色。マテリアルの <c>_BaseColor</c> に渡すのはこちら。</summary>
        public static Color Linear(BlockColorId color)
            => Srgb(color).linear;

        /// <summary>透明度を掛けたリニア色（UI・プレビュー用）。</summary>
        /// <param name="alphaPercent">0..100。範囲外はクランプ。</param>
        public static Color LinearWithAlpha(BlockColorId color, int alphaPercent)
        {
            var c = Linear(color);
            c.a = Mathf.Clamp(alphaPercent, BlockSpec.MinAlphaPercent, BlockSpec.MaxAlphaPercent) / 100f;
            return c;
        }

        private static int Index(BlockColorId color)
        {
            int i = (int)color;
            return i >= 0 && i < HexByColor.Length ? i : 0;
        }
    }
}
