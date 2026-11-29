namespace Mrocks.Core.Model
{
    /// <summary>
    /// 9 色。順序は UI の並び順でもある。設計 02 §1.2。
    /// 追加・並べ替えをすると保存済み JSON の <c>color</c> 文字列と対応が変わるので、
    /// 変更時は <see cref="Spec.PaletteSpec"/> と保存移行を同時に確認すること。
    /// </summary>
    public enum BlockColorId
    {
        Green = 0,
        Red = 1,
        Blue = 2,
        Yellow = 3,
        Orange = 4,
        Pink = 5,
        Cyan = 6,
        White = 7,
        Black = 8
    }
}
