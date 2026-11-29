namespace Mrocks.App.World
{
    using UnityEngine;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>ブロックの見た目の種類。</summary>
    public enum BlockSurfaceKind
    {
        /// <summary><c>EnvironmentDepth/OcclusionLit</c> で描く（環境遮蔽を受ける）。</summary>
        Lit = 0,

        /// <summary>
        /// <c>EnvironmentDepth/URP/OcclusionUnlit</c> で輪郭だけ描く。
        /// 透明度 0% のブロックが「そこにある」と分かるようにするため（設計 03 §4.3）。
        /// </summary>
        TransparentOutline = 1
    }

    /// <summary>1 個のブロックの見た目（マテリアル種別 + 色）。</summary>
    public readonly struct BlockAppearance
    {
        public BlockAppearance(BlockSurfaceKind kind, Color color)
        {
            Kind = kind;
            Color = color;
        }

        /// <summary>どのマテリアルで描くか。</summary>
        public BlockSurfaceKind Kind { get; }

        /// <summary>
        /// マテリアルへ渡す色。<b>既にブレンド方式に合わせて変換済み</b>
        /// （<see cref="BlockAppearanceResolver"/> の remarks を参照）。
        /// </summary>
        public Color Color { get; }
    }

    /// <summary>
    /// <see cref="BlockColorId"/> + 透明度 → マテリアル種別と色。設計 03 §4.3。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b><c>OcclusionLit</c> は乗算済みブレンド</b>（<c>Blend One OneMinusSrcAlpha</c>、
    /// <c>Shaders/EnvironmentDepth/OcclusionLit.shader</c> L39）。素の <c>_Color.rgb</c> を渡すと
    /// RGB が加算されて明るく飛ぶため、<b>RGB も α 倍する</b>。
    /// </para>
    /// <para>
    /// <b><c>OcclusionUnlit</c> は通常の α ブレンド</b>（<c>Blend SrcAlpha OneMinusSrcAlpha</c>、
    /// <c>URP/OcclusionUnlit.shader</c> L38）。こちらは α を掛けない。
    /// </para>
    /// <para>透明度 0% は「見えない」ではなく「輪郭だけ見える」に倒す（設計 03 §4.3 の表）。</para>
    /// </remarks>
    public static class BlockAppearanceResolver
    {
        /// <summary>透明度 0% のブロックに使う輪郭の α。設計 03 §4.3。</summary>
        public const float OutlineAlpha = 0.15f;

        /// <summary>色と透明度から見た目を決める。透明度は 0..1 にクランプする。</summary>
        public static BlockAppearance Resolve(BlockColorId color, float alpha01)
        {
            float alpha = Mathf.Clamp01(alpha01);
            Color linear = PaletteSpec.Linear(color);

            if (alpha <= 0f)
            {
                linear.a = OutlineAlpha;
                return new BlockAppearance(BlockSurfaceKind.TransparentOutline, linear);
            }

            // 乗算済みブレンド（One OneMinusSrcAlpha）に合わせて RGB も α 倍する。
            return new BlockAppearance(
                BlockSurfaceKind.Lit,
                new Color(linear.r * alpha, linear.g * alpha, linear.b * alpha, alpha));
        }

        /// <summary>透明度（%）を 0..1 へ。範囲外はクランプ。</summary>
        public static float AlphaFromPercent(int alphaPercent)
            => Mathf.Clamp(alphaPercent, BlockSpec.MinAlphaPercent, BlockSpec.MaxAlphaPercent)
             / (float)BlockSpec.MaxAlphaPercent;
    }
}
