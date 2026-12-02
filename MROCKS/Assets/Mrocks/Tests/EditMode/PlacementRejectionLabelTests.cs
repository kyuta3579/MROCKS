namespace Mrocks.Tests.EditMode
{
    using System;
    using NUnit.Framework;
    using Mrocks.App.UI;
    using Mrocks.Core.Grid;

    /// <summary>
    /// <see cref="PlacementRejectionLabel"/> の文言。設計 03 §1.6.6.6 / 設計 04 T22-3。
    /// </summary>
    /// <remarks>
    /// <b>全値を列挙して固定する。</b><see cref="PlacementRejection"/> に値を足したとき、
    /// 文言が無いまま既定（空文字）へ黙って落ちるのを防ぐ
    /// （<c>ConfirmReason</c> の <c>EnumCounts_*</c> と同じ二段構え）。
    /// </remarks>
    [TestFixture]
    [Category("Placement")]
    public sealed class PlacementRejectionLabelTests
    {
        /// <summary><see cref="PlacementRejection.None"/> は空文字（置けたときに鳴らさない）。</summary>
        [Test]
        public void Describe_None_IsEmpty()
        {
            Assert.AreEqual(string.Empty, PlacementRejectionLabel.Describe(PlacementRejection.None));
        }

        /// <summary>設計 03 §1.6.6.6 の文言表と一致する。</summary>
        [Test]
        public void Describe_MatchesTheDesignTable()
        {
            Assert.AreEqual(
                PlacementRejectionLabel.NotOnFloorOrAdjacentText,
                PlacementRejectionLabel.Describe(PlacementRejection.NotOnFloorOrAdjacent));

            Assert.AreEqual(
                PlacementRejectionLabel.FootprintOutOfFloorText,
                PlacementRejectionLabel.Describe(PlacementRejection.FootprintOutOfFloor));

            Assert.AreEqual(
                PlacementRejectionLabel.OverlapsExistingBlockText,
                PlacementRejectionLabel.Describe(PlacementRejection.OverlapsExistingBlock));
        }

        /// <summary>文言そのもの（設計 03 §1.6.6.6 の表の文字列）。</summary>
        [Test]
        public void Describe_UsesTheDocumentedWording()
        {
            Assert.AreEqual(
                "そこには置けません（床の上か、ブロックに接する場所に置いてください）",
                PlacementRejectionLabel.Describe(PlacementRejection.NotOnFloorOrAdjacent));

            Assert.AreEqual(
                "そこには置けません（ブロックが重なります）",
                PlacementRejectionLabel.Describe(PlacementRejection.OverlapsExistingBlock));

            Assert.AreEqual(
                "そこには置けません（ブロックが床からはみ出します）",
                PlacementRejectionLabel.Describe(PlacementRejection.FootprintOutOfFloor));
        }

        /// <summary>
        /// <b>全値が網羅されている</b>（<c>None</c> 以外は空文字でない）。
        /// </summary>
        /// <remarks>
        /// enum を足して文言を書き忘れると、このテストが<b>値の名前を名指しして</b>落ちる。
        /// <c>Runtime/App/csc.rsp</c> の <c>CS8509</c> は <c>switch</c> 式にしか効かないため、
        /// <c>switch</c> 文で書いている <see cref="PlacementRejectionLabel"/> ではここが網羅の担保になる。
        /// </remarks>
        [Test]
        public void Describe_CoversEveryEnumValue()
        {
            foreach (PlacementRejection rejection in Enum.GetValues(typeof(PlacementRejection)))
            {
                string message = PlacementRejectionLabel.Describe(rejection);

                if (rejection == PlacementRejection.None)
                {
                    Assert.AreEqual(string.Empty, message, "置けたときは黙る");
                    continue;
                }

                Assert.IsFalse(
                    string.IsNullOrEmpty(message),
                    $"{rejection} の文言がありません（PlacementRejectionLabel.Describe を更新してください）");
            }
        }

        /// <summary>文言が「そこには置けません」で始まる（同じ操作の結果だと分かる）。</summary>
        [Test]
        public void Describe_AllRejections_ShareThePrefix()
        {
            foreach (PlacementRejection rejection in Enum.GetValues(typeof(PlacementRejection)))
            {
                if (rejection == PlacementRejection.None) continue;

                StringAssert.StartsWith("そこには置けません", PlacementRejectionLabel.Describe(rejection));
            }
        }

        /// <summary>列挙値の個数（enum を足したらここも直す）。</summary>
        [Test]
        public void EnumCount_MatchesTheExpectedTable()
        {
            Assert.AreEqual(4, Enum.GetValues(typeof(PlacementRejection)).Length);
        }
    }
}
