namespace Mrocks.Tests.EditMode
{
    using System;
    using NUnit.Framework;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;
    using UnityEngine;

    /// <summary>
    /// 数値仕様の唯一の正典を固定する。設計 02 §7 の D1–D3。
    /// </summary>
    [TestFixture]
    [Category("Spec")]
    public sealed class BlockSpecTests
    {
        /// <summary>D1: <c>BlockSpec.CellSizeMeters == 0.5f</c>。</summary>
        [Test]
        public void CellSize_Is_0_5m()
        {
            Assert.AreEqual(0.5f, BlockSpec.CellSizeMeters, "D1: セルサイズは 0.5m");
            Assert.AreEqual(BlockSpec.CellSizeMeters, GridSpec.CellSizeMeters, "GridSpec も同じ値を共有する");
        }

        /// <summary>D2: <c>MinCellsPerAxis == 1</c>, <c>MaxCellsPerAxis == 6</c>。</summary>
        [Test]
        public void MinCells_Is_1_And_MaxCells_Is_6()
        {
            Assert.AreEqual(1, BlockSpec.MinCellsPerAxis, "D2: 最小 1 セル (0.5m)");
            Assert.AreEqual(6, BlockSpec.MaxCellsPerAxis, "D2: 最大 6 セル (3.0m)");
        }

        /// <summary>D3: 色数 9 が enum の要素数と一致する。</summary>
        [Test]
        public void ColorCount_Matches_Enum_Length()
        {
            Assert.AreEqual(9, BlockSpec.ColorCount, "D3: ColorCount は 9");
            Assert.AreEqual(9, Enum.GetValues(typeof(BlockColorId)).Length, "D3: BlockColorId は 9 要素");
            Assert.AreEqual(BlockSpec.ColorCount, PaletteSpec.Count, "PaletteSpec も 9 色");
        }

        /// <summary>辺として認められるのは 0.5/1.0/1.5/2.0/2.5/3.0 の 6 値のみ。</summary>
        [Test]
        public void IsValidEdgeMeters_Accepts_Only_Six_Values()
        {
            foreach (var edge in BlockEdgeMetersExtensions.All)
            {
                Assert.IsTrue(BlockSpec.IsValidEdgeMeters(edge.ToMeters()), $"{edge} は有効");
            }

            Assert.AreEqual(6, BlockEdgeMetersExtensions.Count, "辺の段階は 6");

            Assert.IsFalse(BlockSpec.IsValidEdgeMeters(0.25f), "0.25m は仕様外");
            Assert.IsFalse(BlockSpec.IsValidEdgeMeters(0f), "0m は仕様外");
            Assert.IsFalse(BlockSpec.IsValidEdgeMeters(3.5f), "3.5m は仕様外");
            Assert.IsFalse(BlockSpec.IsValidEdgeMeters(-0.5f), "負値は仕様外");
        }

        /// <summary>辺 enum とセル数の対応（1 セル = 0.5m）。</summary>
        [Test]
        public void Edge_ToCells_And_ToMeters_AreConsistent()
        {
            for (int cells = 1; cells <= 6; cells++)
            {
                Assert.IsTrue(BlockEdgeMetersExtensions.TryFromCells(cells, out var edge), $"{cells} セルは有効");
                Assert.AreEqual(cells, edge.ToCells(), "セル数の往復");
                Assert.AreEqual(cells * 0.5f, edge.ToMeters(), 1e-6f, "物理長");
            }

            Assert.IsFalse(BlockEdgeMetersExtensions.TryFromCells(0, out _), "0 セルは無効");
            Assert.IsFalse(BlockEdgeMetersExtensions.TryFromCells(7, out _), "7 セルは無効");
        }

        /// <summary>
        /// <b>回帰 (FIX-7):</b> 辺の段階数は <see cref="BlockSpec"/> から導出され、値が 2 か所に無い。
        /// </summary>
        [Test]
        public void Edge_Count_IsDerivedFromBlockSpec()
        {
            Assert.AreEqual(
                BlockSpec.MaxCellsPerAxis - BlockSpec.MinCellsPerAxis + 1,
                BlockEdgeMetersExtensions.Count,
                "FIX-7: Count は BlockSpec から導出する");

            Assert.AreEqual(Enum.GetValues(typeof(BlockEdgeMeters)).Length, BlockEdgeMetersExtensions.Count,
                "enum の要素数とも一致する");

            Assert.AreEqual(BlockSpec.MinCellsPerAxis, BlockEdgeMeters.M05.ToCells(),
                "FIX-7: ToCells は MinCellsPerAxis 起点");
            Assert.AreEqual(BlockSpec.MaxCellsPerAxis, BlockEdgeMeters.M30.ToCells());
        }

        /// <summary>
        /// <b>回帰 (FIX-8):</b> メートル表現とミリメートル整数表現のセルサイズが整合する。
        /// </summary>
        [Test]
        public void CellSizeMeters_And_CellSizeMillimeters_AreConsistent()
        {
            Assert.AreEqual(
                GridSpec.CellSizeMillimeters,
                Mathf.RoundToInt(BlockSpec.CellSizeMeters * 1000f),
                "FIX-8: 0.5m = 500mm");
        }

        /// <summary>
        /// <b>回帰 (FIX-3):</b> <see cref="GridSpec.SnapEpsilonCells"/> は共有定数として妥当な範囲にある。
        /// </summary>
        [Test]
        public void GridSpec_SnapEpsilon_IsSmallEnough()
        {
            Assert.Greater(GridSpec.SnapEpsilonCells, 0f, "正の許容値");
            Assert.Less(GridSpec.SnapEpsilonCells, 1e-2f, "セル単位で 1% 未満（実害が無い大きさ）");
        }
    }
}
