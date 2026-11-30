namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.App.World;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>
    /// 色 × 透明度ごとのマテリアルキャッシュ（ユーザー決定 2026-11-29 / 不具合修正 2026-11-29）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ <see cref="MaterialPropertyBlock"/> をやめたか。</b>SRP Batcher 有効時
    /// （<c>GraphicsSettings.useScriptableRenderPipelineBatching == true</c>・実測）は
    /// PropertyBlock による <c>UnityPerMaterial</c> プロパティの上書きが無効になる。
    /// 実機で全ブロックが白くなった（色の指定が効かない）不具合の原因。
    /// </para>
    /// <para>
    /// <b>キーに <c>float</c> を使わない。</b>透明度は 0..100 の整数で持つ
    /// （<see cref="BlockAppearance.AlphaPercent"/>）。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("World")]
    public sealed class BlockMaterialCacheTests
    {
        private BlockMaterialCache _sut;

        [SetUp]
        public void SetUp()
        {
            _sut = new BlockMaterialCache();
        }

        [TearDown]
        public void TearDown()
        {
            _sut.Dispose();
        }

        private static BlockAppearance Lit(BlockColorId color, int alphaPercent)
            => BlockAppearanceResolver.Resolve(color, alphaPercent);

        // ------------------------------------------------------------------
        // 同一性
        // ------------------------------------------------------------------

        /// <summary>同じ色・同じ透明度なら同じインスタンスを返す（マテリアルを増やさない）。</summary>
        [Test]
        public void Get_SameColorAndAlpha_ReturnsSameInstance()
        {
            Material first = _sut.Get(Lit(BlockColorId.Red, 100));
            Material second = _sut.Get(Lit(BlockColorId.Red, 100));

            Assert.AreSame(first, second, "同一キーは同一マテリアル");
            Assert.AreEqual(1, _sut.Count);
        }

        /// <summary>色が違えば別のインスタンス。</summary>
        [Test]
        public void Get_DifferentColor_ReturnsDifferentInstance()
        {
            Material red = _sut.Get(Lit(BlockColorId.Red, 100));
            Material blue = _sut.Get(Lit(BlockColorId.Blue, 100));

            Assert.AreNotSame(red, blue);
            Assert.AreEqual(2, _sut.Count);
        }

        /// <summary>透明度が違えば別のインスタンス。</summary>
        [Test]
        public void Get_DifferentAlpha_ReturnsDifferentInstance()
        {
            Material opaque = _sut.Get(Lit(BlockColorId.Red, 100));
            Material faint = _sut.Get(Lit(BlockColorId.Red, 40));

            Assert.AreNotSame(opaque, faint);
            Assert.AreEqual(2, _sut.Count);
        }

        /// <summary>マテリアル種別が違えば別のインスタンス。</summary>
        [Test]
        public void Get_DifferentKind_ReturnsDifferentInstance()
        {
            BlockAppearance lit = BlockAppearanceResolver.Resolve(BlockColorId.Green, 100);
            BlockAppearance outline = BlockAppearanceResolver.Resolve(BlockColorId.Green, 0);

            Assert.AreEqual(BlockSurfaceKind.Lit, lit.Kind);
            Assert.AreEqual(BlockSurfaceKind.TransparentOutline, outline.Kind);

            Assert.AreNotSame(_sut.Get(lit), _sut.Get(outline));
        }

        /// <summary>9 色 × 3 段階でも「色 × 段階」の数だけしか作らない。</summary>
        [Test]
        public void Get_LazyGeneration_CreatesOnlyUsedCombinations()
        {
            for (int i = 0; i < BlockSpec.ColorCount; i++)
            {
                _sut.Get(Lit((BlockColorId)i, 100));
            }

            Assert.AreEqual(BlockSpec.ColorCount, _sut.Count, "9 色ぶんだけ");
        }

        /// <summary>同じ組み合わせを繰り返しても増えない（20000 ブロックを模擬）。</summary>
        [Test]
        public void Get_ManyRequests_SameCombination_DoesNotGrow()
        {
            for (int i = 0; i < 200; i++)
            {
                _sut.Get(Lit(BlockColorId.Green, 100));
                _sut.Get(Lit(BlockColorId.Red, 50));
            }

            Assert.AreEqual(2, _sut.Count);
        }

        // ------------------------------------------------------------------
        // 生成されたマテリアルの中身
        // ------------------------------------------------------------------

        /// <summary>本体のマテリアルは自前シェーダで、色が設定されている。</summary>
        [Test]
        public void Get_LitMaterial_UsesNewShaderAndHoldsColor()
        {
            BlockAppearance appearance = Lit(BlockColorId.Red, 100);
            Material material = _sut.Get(appearance);

            Assert.AreEqual(BlockMaterials.LitShaderName, material.shader.name);

            // シェーダ側は half4 なので、比較には許容誤差を入れる。
            Color expected = appearance.Color;
            Color actual = material.GetColor(BlockViewPool.LitColorProperty);
            Assert.AreEqual(expected.r, actual.r, 1e-3f, "色はマテリアルが持つ（PropertyBlock ではない）");
            Assert.AreEqual(expected.g, actual.g, 1e-3f);
            Assert.AreEqual(expected.b, actual.b, 1e-3f);
            Assert.AreEqual(expected.a, actual.a, 1e-3f);

            Assert.AreEqual(HideFlags.HideAndDontSave, material.hideFlags);
        }

        /// <summary>輪郭のマテリアルは α ブレンド用のシェーダ。</summary>
        [Test]
        public void Get_OutlineMaterial_UsesOutlineShader()
        {
            BlockAppearance appearance = BlockAppearanceResolver.Resolve(BlockColorId.Cyan, 0);
            Material material = _sut.Get(appearance);

            Assert.AreEqual(BlockMaterials.UnlitShaderName, material.shader.name);
            Assert.AreEqual(
                BlockAppearanceResolver.OutlineAlpha,
                material.GetColor(BlockViewPool.UnlitColorProperty).a,
                1e-4f);
        }

        /// <summary>プレビューの輪郭は加算合成の専用シェーダ。</summary>
        [Test]
        public void Get_PreviewOutline_UsesGlowShader()
        {
            BlockAppearance appearance = BlockAppearanceResolver.ResolvePreviewOutline(BlockColorId.Yellow);
            Material material = _sut.Get(appearance);

            Assert.AreEqual(BlockMaterials.PreviewGlowShaderName, material.shader.name);
        }

        /// <summary><see cref="BlockMaterialCache.Dispose"/> の後に再度取得しても壊れない。</summary>
        [Test]
        public void Get_AfterDispose_Recreates()
        {
            Material first = _sut.Get(Lit(BlockColorId.White, 100));
            _sut.Dispose();
            Assert.AreEqual(0, _sut.Count);

            Material second = _sut.Get(Lit(BlockColorId.White, 100));
            Assert.IsNotNull(second);
            Assert.AreNotSame(first, second);
        }
    }
}
