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
        TransparentOutline = 1,

        /// <summary>
        /// プレビューの輪郭。<b>加算合成</b>の URP Unlit（<c>Blend One One</c>）で、
        /// 元の色を明るくした色を重ねて「発光して見える」ようにする。
        /// </summary>
        /// <remarks>
        /// <b><c>OcclusionUnlit</c> はブレンド方式がシェーダに固定されている</b>
        /// （<c>Blend SrcAlpha OneMinusSrcAlpha</c>）ので加算にできない。また URP Unlit には
        /// <c>_EmissionColor</c> が無い。したがって「加算合成 + 明るい色」で発光を表現する。
        /// 環境遮蔽は受けない（プレビューは壁越しでも位置が分かった方が操作しやすい）。
        /// </remarks>
        PreviewOutline = 2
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
                new Color(r, g, b, PreviewOutlineAlpha));
        }

        /// <summary>透明度（%）を 0..1 へ。範囲外はクランプ。</summary>
        public static float AlphaFromPercent(int alphaPercent)
            => Mathf.Clamp(alphaPercent, BlockSpec.MinAlphaPercent, BlockSpec.MaxAlphaPercent)
             / (float)BlockSpec.MaxAlphaPercent;
    }
}
