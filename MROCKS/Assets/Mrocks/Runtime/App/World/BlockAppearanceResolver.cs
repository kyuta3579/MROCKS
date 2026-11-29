namespace Mrocks.App.World
{
    using UnityEngine;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>ブロックの見た目の種類。</summary>
    /// <remarks>
    /// <b>SDK の遮蔽シェーダ（<c>OcclusionLit</c> / <c>OcclusionUnlit</c>）は使わない。</b>
    /// 詳細は <see cref="BlockMaterials"/> を参照。遮蔽は自前の
    /// <c>MROCKS/BlockOccluded</c> / <c>MROCKS/BlockOutline</c> が
    /// グローバル float <c>_OcclusionEnabled</c> で制御する。
    /// </remarks>
    public enum BlockSurfaceKind
    {
        /// <summary><c>MROCKS/BlockOccluded</c> で描く（ライティング + 環境遮蔽）。</summary>
        Lit = 0,

        /// <summary>
        /// <c>MROCKS/BlockOutline</c> で輪郭だけ描く。
        /// 透明度 0% のブロックが「そこにある」と分かるようにするため（設計 03 §4.3）。
        /// </summary>
        TransparentOutline = 1,

        /// <summary>
        /// プレビューの輪郭。<b>加算合成</b>の URP Unlit（<c>Blend One One</c>）で、
        /// 元の色を明るくした色を重ねて「発光して見える」ようにする。
        /// </summary>
        /// <remarks>
        /// 環境遮蔽は受けない（プレビューは壁越しでも位置が分かった方が操作しやすい）。
        /// </remarks>
        PreviewOutline = 2
    }

    /// <summary>1 個のブロックの見た目（マテリアル種別 + 色 + 透明度）。</summary>
    /// <remarks>
    /// <para>
    /// <b>透明度を <c>int</c>（%）で持つ。</b>マテリアルは「色 × 透明度」ごとに 1 個を
    /// 使い回すため（<see cref="BlockMaterialCache"/>）、<b>キーに float を使わない</b>。
    /// 浮動小数の一致比較は環境でぶれる。
    /// </para>
    /// <para>
    /// <see cref="AlphaPercent"/> は <see cref="BlockSurfaceKind.Lit"/> のときだけ意味を持つ。
    /// 輪郭系はマテリアルの色が色だけで決まるため、キャッシュは 0 として扱う。
    /// </para>
    /// </remarks>
    public readonly struct BlockAppearance
    {
        public BlockAppearance(BlockSurfaceKind kind, Color color, BlockColorId colorId, int alphaPercent)
        {
            Kind = kind;
            Color = color;
            ColorId = colorId;
            AlphaPercent = alphaPercent;
        }

        /// <summary>どのマテリアルで描くか。</summary>
        public BlockSurfaceKind Kind { get; }

        /// <summary>
        /// マテリアルへ渡す色。<b>既にブレンド方式に合わせて変換済み</b>
        /// （<see cref="BlockAppearanceResolver"/> の remarks を参照）。
        /// </summary>
        public Color Color { get; }

        /// <summary>パレットの色 ID。マテリアルキャッシュのキー。</summary>
        public BlockColorId ColorId { get; }

        /// <summary>透明度（%）。<see cref="BlockSurfaceKind.Lit"/> のときだけ意味を持つ。</summary>
        public int AlphaPercent { get; }
    }

    /// <summary>
    /// <see cref="BlockColorId"/> + 透明度 → マテリアル種別と色。設計 03 §4.3。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b><c>MROCKS/BlockOccluded</c> は乗算済みブレンド</b>（<c>Blend One OneMinusSrcAlpha</c>、
    /// SDK の <c>OcclusionLit</c> と同じ）。素の <c>_BaseColor.rgb</c> を渡すと
    /// RGB が加算されて明るく飛ぶため、<b>RGB も α 倍する</b>。
    /// </para>
    /// <para>
    /// <b><c>MROCKS/BlockOutline</c> は通常の α ブレンド</b>（<c>Blend SrcAlpha OneMinusSrcAlpha</c>）。
    /// こちらは α を掛けない。
    /// </para>
    /// <para>透明度 0% は「見えない」ではなく「輪郭だけ見える」に倒す（設計 03 §4.3 の表）。</para>
    /// </remarks>
    public static class BlockAppearanceResolver
    {
        /// <summary>透明度 0% のブロックに使う輪郭の α。設計 03 §4.3。</summary>
        public const float OutlineAlpha = 0.15f;

        /// <summary>
        /// プレビューの輪郭を「発光して見える」ようにするときの色の倍率。
        /// </summary>
        /// <remarks>
        /// URP Unlit には <c>_EmissionColor</c> が無い（実測: <c>Unlit.shader</c> の Properties に
        /// <c>_BaseColor</c> / <c>_BaseMap</c> / <c>_Cutoff</c> しか無い）。
        /// そこで<b>加算合成（<c>Blend SrcAlpha One</c>）の Unlit</b> で描き、
        /// 色を明るくした値と α の積を加算して「光って見える」状態を作る。
        /// </remarks>
        public const float PreviewGlowMultiplier = 1.5f;

        /// <summary>
        /// プレビューの輪郭色に足す下限（リニア）。黒ブロックでも発光が見えるようにする。
        /// </summary>
        /// <remarks>
        /// 黒（<c>#1A1A1A</c>）のリニア値は約 0.01 なので、1.5 倍しても加算では見えない。
        /// 一定量を足して「暗い灰色の発光」にする。<b>白に固定しない</b>ので、
        /// 色の識別（緑は緑、赤は赤）は保たれる。
        /// </remarks>
        public const float PreviewGlowFloor = 0.05f;

        /// <summary>プレビューの輪郭の加算量（0..1）。透明度 100% でも輪郭が見えるよう固定値。</summary>
        public const float PreviewOutlineAlpha = 0.55f;

        /// <summary>色と透明度（%）から見た目を決める。</summary>
        /// <param name="color">パレットの色。</param>
        /// <param name="alphaPercent">0..100。範囲外はクランプ。</param>
        public static BlockAppearance Resolve(BlockColorId color, int alphaPercent)
        {
            int percent = Mathf.Clamp(alphaPercent, BlockSpec.MinAlphaPercent, BlockSpec.MaxAlphaPercent);
            Color linear = PaletteSpec.Linear(color);

            if (percent <= 0)
            {
                linear.a = OutlineAlpha;
                return new BlockAppearance(BlockSurfaceKind.TransparentOutline, linear, color, 0);
            }

            // 乗算済みブレンド（One OneMinusSrcAlpha）に合わせて RGB も α 倍する。
            float alpha = percent / (float)BlockSpec.MaxAlphaPercent;
            return new BlockAppearance(
                BlockSurfaceKind.Lit,
                new Color(linear.r * alpha, linear.g * alpha, linear.b * alpha, alpha),
                color,
                percent);
        }

        /// <summary>
        /// 色と透明度（0..1）から見た目を決める。透明度は 0..100% に丸めて
        /// <see cref="Resolve(BlockColorId, int)"/> へ渡す（マテリアルのキーを整数に保つ）。
        /// </summary>
        public static BlockAppearance Resolve(BlockColorId color, float alpha01)
            => Resolve(color, Mathf.RoundToInt(Mathf.Clamp01(alpha01) * BlockSpec.MaxAlphaPercent));

        /// <summary>
        /// プレビューの輪郭（発光）の見た目を決める。<b>透明度は使わない</b>。
        /// </summary>
        /// <param name="color">ブロックの色。ここから発光色を作る（固定色にしない）。</param>
        /// <remarks>
        /// 戻り値の <see cref="BlockAppearance.Color"/> は<b>加算合成の入力</b>なので、
        /// α がそのまま「どれだけ足すか」になる。RGB は α を掛けずに渡す
        /// （<c>Blend SrcAlpha One</c> が α を掛ける）。
        /// </remarks>
        public static BlockAppearance ResolvePreviewOutline(BlockColorId color)
        {
            Color linear = PaletteSpec.Linear(color);

            float r = linear.r * PreviewGlowMultiplier + PreviewGlowFloor;
            float g = linear.g * PreviewGlowMultiplier + PreviewGlowFloor;
            float b = linear.b * PreviewGlowMultiplier + PreviewGlowFloor;

            return new BlockAppearance(
                BlockSurfaceKind.PreviewOutline,
                new Color(r, g, b, PreviewOutlineAlpha),
                color,
                0);
        }

        /// <summary>透明度（%）を 0..1 へ。範囲外はクランプ。</summary>
        public static float AlphaFromPercent(int alphaPercent)
            => Mathf.Clamp(alphaPercent, BlockSpec.MinAlphaPercent, BlockSpec.MaxAlphaPercent)
             / (float)BlockSpec.MaxAlphaPercent;
    }
}
