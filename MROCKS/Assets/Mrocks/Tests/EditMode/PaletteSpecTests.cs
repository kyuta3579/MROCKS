namespace Mrocks.Tests.EditMode
{
    using System;
    using System.Collections.Generic;
    using NUnit.Framework;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;
    using UnityEngine;

    /// <summary>
    /// 9 色パレットの hex を固定する（FIX-6）。設計 02 §1.5 の表が正典。
    /// </summary>
    /// <remarks>
    /// <see cref="BlockSpecTests.ColorCount_Matches_Enum_Length"/> は色数しか見ないため、
    /// hex の打ち間違いが <see cref="Color.magenta"/> フォールバックに化けて無音で通る。
    /// ここでは「パース成功」「フォールバックしていない」「9 色が互いに異なる」を固定する。
    /// </remarks>
    [TestFixture]
    [Category("Spec")]
    public sealed class PaletteSpecTests
    {
        private static BlockColorId[] AllColors()
        {
            var values = (BlockColorId[])Enum.GetValues(typeof(BlockColorId));
            Array.Sort(values);
            return values;
        }

        /// <summary>9 色すべての hex が <see cref="ColorUtility.TryParseHtmlString"/> でパースできる。</summary>
        [Test]
        public void AllColors_HaveParseableHex()
        {
            var colors = AllColors();
            Assert.AreEqual(BlockSpec.ColorCount, colors.Length, "前提: 9 色ある");

            foreach (var color in colors)
            {
                string hex = PaletteSpec.Hex(color);
                Assert.IsFalse(string.IsNullOrEmpty(hex), $"{color}: hex が空");

                Assert.IsTrue(
                    ColorUtility.TryParseHtmlString(hex, out var parsed),
                    $"{color}: hex '{hex}' をパースできない");
                Assert.AreEqual(parsed, PaletteSpec.Srgb(color), $"{color}: Srgb とパース結果が一致する");
            }
        }

        /// <summary>9 色すべてが <see cref="Color.magenta"/>（フォールバック値）ではない。</summary>
        [Test]
        public void NoColor_FallsBackToMagenta()
        {
            foreach (var color in AllColors())
            {
                Assert.AreNotEqual(Color.magenta, PaletteSpec.Srgb(color), $"{color}: マゼンタへフォールバックしている");
            }
        }

        /// <summary>9 色が互いに異なる（hex 文字列としても色としても distinct）。</summary>
        [Test]
        public void AllColors_AreDistinct()
        {
            var hexes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var rgbs = new List<Color>();

            foreach (var color in AllColors())
            {
                string hex = PaletteSpec.Hex(color);
                Assert.IsTrue(hexes.Add(hex), $"hex '{hex}' が重複している（{color}）");

                var rgb = PaletteSpec.Srgb(color);
                foreach (var other in rgbs)
                {
                    float distance = Mathf.Abs(rgb.r - other.r) + Mathf.Abs(rgb.g - other.g) + Mathf.Abs(rgb.b - other.b);
                    Assert.Greater(distance, 1e-3f, $"{color}: 既出の色と区別できない");
                }

                rgbs.Add(rgb);
            }

            Assert.AreEqual(BlockSpec.ColorCount, hexes.Count, "distinct な hex は 9 色");
            Assert.AreEqual(BlockSpec.ColorCount, rgbs.Count, "distinct な色は 9 色");
        }

        /// <summary>日本語の表示名が 9 色ぶん揃っていて空でない。</summary>
        [Test]
        public void AllColors_HaveJapaneseDisplayName()
        {
            var names = new HashSet<string>(StringComparer.Ordinal);

            foreach (var color in AllColors())
            {
                string name = PaletteSpec.DisplayNameJa(color);
                Assert.IsFalse(string.IsNullOrEmpty(name), $"{color}: 表示名が空");
                Assert.IsTrue(names.Add(name), $"{color}: 表示名 '{name}' が重複している");
            }

            Assert.AreEqual(BlockSpec.ColorCount, names.Count);
        }

        /// <summary>不透明度 0% は完全透明、100% は不透明。範囲外はクランプ。</summary>
        [Test]
        public void LinearWithAlpha_ClampsAndScales()
        {
            Assert.AreEqual(0f, PaletteSpec.LinearWithAlpha(BlockColorId.Green, BlockSpec.MinAlphaPercent).a, 1e-6f);
            Assert.AreEqual(1f, PaletteSpec.LinearWithAlpha(BlockColorId.Green, BlockSpec.MaxAlphaPercent).a, 1e-6f);
            Assert.AreEqual(1f, PaletteSpec.LinearWithAlpha(BlockColorId.Green, 250).a, 1e-6f, "上限超えはクランプ");
            Assert.AreEqual(0f, PaletteSpec.LinearWithAlpha(BlockColorId.Green, -50).a, 1e-6f, "下限未満はクランプ");
        }
    }
}
