namespace Mrocks.Tests.EditMode
{
    using System;
    using System.Collections.Generic;
    using NUnit.Framework;
    using Mrocks.App.Localization;
    using Mrocks.App.UI;
    using Mrocks.Core.Grid;

    /// <summary>
    /// <see cref="PlacementRejectionLabel"/> の文言。設計 03 §1.6.6.6 / 設計 04 T22-3。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>全値を列挙して固定する。</b><see cref="PlacementRejection"/> に値を足したとき、
    /// 文言が無いまま既定（空文字）へ黙って落ちるのを防ぐ
    /// （<c>ConfirmReason</c> の <c>EnumCounts_*</c> と同じ二段構え）。
    /// </para>
    /// <para>
    /// <b>日本語の文字列そのものは assert しない（設計 05 §9.3）。</b>文言は
    /// <see cref="UiStringTable"/>（<c>Placement_*</c>）が正典で、ここでは
    /// 「ID が同じ文言を返すこと」「全理由が非空かつ相互に異なること」を固定する。
    /// 文言を直すたびにテストが落ちるのを避ける。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Placement")]
    public sealed class PlacementRejectionLabelTests
    {
        [SetUp]
        public void SetUp()
        {
            // 端末言語で結果が変わらないよう英語へ固定する（設計 05 §9.2）。
            UiStrings.Language = UiLanguage.En;
        }

        [TearDown]
        public void TearDown()
        {
            UiStrings.Language = UiLanguage.En;
        }

        /// <summary><see cref="PlacementRejection.None"/> は空文字（置けたときに鳴らさない）。</summary>
        [Test]
        public void Describe_None_IsEmpty()
        {
            Assert.AreEqual(string.Empty, PlacementRejectionLabel.Describe(PlacementRejection.None));
        }

        /// <summary>設計 03 §1.6.6.6 の文言表と一致する（プロパティと <c>Describe</c> が同じ ID を指す）。</summary>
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

        /// <summary>文言は <see cref="UiStringId"/> から引く（設計 05 §9.4 の門番化）。</summary>
        [Test]
        public void Describe_UsesTheStringTable()
        {
            Assert.AreEqual(
                UiStrings.Get(UiStringId.Placement_NotOnFloorOrAdjacent),
                PlacementRejectionLabel.Describe(PlacementRejection.NotOnFloorOrAdjacent));

            Assert.AreEqual(
                UiStrings.Get(UiStringId.Placement_FootprintOutOfFloor),
                PlacementRejectionLabel.Describe(PlacementRejection.FootprintOutOfFloor));

            Assert.AreEqual(
                UiStrings.Get(UiStringId.Placement_OverlapsExistingBlock),
                PlacementRejectionLabel.Describe(PlacementRejection.OverlapsExistingBlock));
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

        /// <summary>
        /// 文言が全理由で非空かつ<b>相互に異なる</b>（どれが起きたか区別できる）。
        /// </summary>
        /// <remarks>
        /// 以前は「そこには置けません」という<b>日本語の接頭辞</b>を assert していた。
        /// 接頭辞は言語ごとに変わる（en は <c>Can't place here.</c>）ので、
        /// <b>言語に依存しない性質</b>（非空・相異）へ置き換えた（設計 05 §9.3）。
        /// </remarks>
        [Test]
        public void Describe_AllRejections_AreDistinct()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (PlacementRejection rejection in Enum.GetValues(typeof(PlacementRejection)))
            {
                if (rejection == PlacementRejection.None) continue;

                string message = PlacementRejectionLabel.Describe(rejection);

                Assert.IsFalse(string.IsNullOrEmpty(message), $"{rejection}: 文言が空");
                Assert.IsTrue(seen.Add(message), $"{rejection}: 文言 '{message}' が他の理由と重複している");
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
