namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using Mrocks.Core.Model;
    using Mrocks.Core.Storage;

    /// <summary>
    /// <see cref="BlockData.IsValid"/> の境界。設計 02 §7 の D4–D6・D8。
    /// </summary>
    [TestFixture]
    [Category("Spec")]
    public sealed class BlockDataTests
    {
        private static BlockData Valid()
            => new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.Green, 100);

        [Test]
        public void DefaultBlock_IsValid()
        {
            Assert.IsTrue(new BlockData().IsValid(), "既定値は有効");
            Assert.IsTrue(Valid().IsValid());
        }

        /// <summary>D5: サイズ 0 は無効。</summary>
        [Test]
        public void Size_Zero_Is_Invalid()
        {
            var block = Valid();
            block.SizeCells = new Int3(0, 1, 1);
            Assert.IsFalse(block.IsValid(), "D5: X が 0 は無効");

            block = Valid();
            block.SizeCells = new Int3(1, 0, 1);
            Assert.IsFalse(block.IsValid(), "D5: Y が 0 は無効");

            block = Valid();
            block.SizeCells = new Int3(1, 1, 0);
            Assert.IsFalse(block.IsValid(), "D5: Z が 0 は無効");
        }

        /// <summary>D5: サイズ 7 は無効。</summary>
        [Test]
        public void Size_Seven_Is_Invalid()
        {
            var block = Valid();
            block.SizeCells = new Int3(7, 1, 1);
            Assert.IsFalse(block.IsValid(), "D5: X が 7 は無効");

            block = Valid();
            block.SizeCells = new Int3(1, 7, 1);
            Assert.IsFalse(block.IsValid(), "D5: Y が 7 は無効");

            block = Valid();
            block.SizeCells = new Int3(1, 1, 7);
            Assert.IsFalse(block.IsValid(), "D5: Z が 7 は無効");
        }

        /// <summary>D5: 6 は有効（上限を含む）。</summary>
        [Test]
        public void Size_Six_Is_Valid()
        {
            var block = Valid();
            block.SizeCells = new Int3(6, 6, 6);
            Assert.IsTrue(block.IsValid(), "D5: 6 セルは有効");
        }

        /// <summary>D4: 透明度 -1 は無効。</summary>
        [Test]
        public void Alpha_Negative_Is_Invalid()
        {
            var block = Valid();
            block.AlphaPercent = -1;
            Assert.IsFalse(block.IsValid(), "D4: -1 は無効");
        }

        /// <summary>D4: 透明度 101 は無効。</summary>
        [Test]
        public void Alpha_101_Is_Invalid()
        {
            var block = Valid();
            block.AlphaPercent = 101;
            Assert.IsFalse(block.IsValid(), "D4: 101 は無効");
        }

        /// <summary>D4: 0 と 100 は有効。</summary>
        [Test]
        public void Alpha_Bounds_Are_Valid()
        {
            var block = Valid();
            block.AlphaPercent = 0;
            Assert.IsTrue(block.IsValid(), "D4: 0 は有効");
            Assert.AreEqual(0f, block.Alpha01, 1e-6f);

            block.AlphaPercent = 100;
            Assert.IsTrue(block.IsValid(), "D4: 100 は有効");
            Assert.AreEqual(1f, block.Alpha01, 1e-6f);
        }

        /// <summary>D6: <c>cell.Y = -1</c> は無効。</summary>
        [Test]
        public void Cell_NegativeY_Is_Invalid()
        {
            var block = Valid();
            block.Cell = new Int3(0, -1, 0);
            Assert.IsFalse(block.IsValid(), "D6: Y=-1 は無効");

            block.Cell = new Int3(0, 0, 0);
            Assert.IsTrue(block.IsValid(), "D6: Y=0 は有効（床）");

            // X/Z は負でもよい（原点より後ろ・左右にも置ける）。
            block.Cell = new Int3(-3, 0, -7);
            Assert.IsTrue(block.IsValid(), "X/Z の負値は有効");
        }

        /// <summary>D8: 未定義の色（enum の範囲外）は無効。</summary>
        [Test]
        public void UndefinedColor_Is_Invalid()
        {
            var block = Valid();
            block.Color = (BlockColorId)999;
            Assert.IsFalse(block.IsValid(), "D8: 未定義の enum 値は無効");

            block.Color = (BlockColorId)(-1);
            Assert.IsFalse(block.IsValid(), "D8: 負の enum 値は無効");
        }

        /// <summary>D8（文字列経路）: 未知の color 文字列はパースに失敗する。</summary>
        [Test]
        public void UnknownColorString_FailsToParse()
        {
            Assert.IsFalse(WorldFileMapper.TryParseColor("Magenta", out _), "D8: 未知の色名");
            Assert.IsFalse(WorldFileMapper.TryParseColor(string.Empty, out _), "D8: 空文字");
            Assert.IsFalse(WorldFileMapper.TryParseColor(null, out _), "D8: null");
            Assert.IsFalse(WorldFileMapper.TryParseColor("99", out _), "D8: 範囲外の数値文字列");

            Assert.IsTrue(WorldFileMapper.TryParseColor("Green", out var green), "既知の色名");
            Assert.AreEqual(BlockColorId.Green, green);

            // 数値文字列として定義済みの値は通る（JsonUtility は文字列で書き出すので実害はない）。
            Assert.IsTrue(WorldFileMapper.TryParseColor("8", out var black), "定義済みの数値文字列");
            Assert.AreEqual(BlockColorId.Black, black);
        }

        [Test]
        public void Clone_IsIndependent()
        {
            var original = new BlockData(new Int3(1, 0, 2), new Int3(2, 1, 1), BlockColorId.Red, 40);
            var clone = original.Clone();

            clone.Cell = new Int3(9, 0, 9);
            clone.AlphaPercent = 10;

            Assert.AreEqual(new Int3(1, 0, 2), original.Cell, "clone の変更は元へ影響しない");
            Assert.AreEqual(40, original.AlphaPercent);
        }

        [Test]
        public void Int3_Equality_And_Operators()
        {
            var a = new Int3(1, 2, 3);
            var b = new Int3(1, 2, 3);
            var c = new Int3(4, 5, 6);

            Assert.AreEqual(a, b, "値が同じなら等しい");
            Assert.IsTrue(a.Equals((object)b));
            Assert.AreEqual(a.GetHashCode(), b.GetHashCode(), "等しい値は同じハッシュ");
            Assert.AreNotEqual(a, c);
            Assert.IsTrue(a != c);

            Assert.AreEqual(new Int3(5, 7, 9), a + c, "+ 演算子");
            Assert.AreEqual(new Int3(-3, -3, -3), a - c, "- 演算子");
        }
    }
}
