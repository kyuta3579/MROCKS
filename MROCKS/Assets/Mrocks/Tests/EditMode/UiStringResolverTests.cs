namespace Mrocks.Tests.EditMode
{
    using System.Collections.Generic;
    using NUnit.Framework;
    using Mrocks.App.Localization;

    /// <summary>
    /// フォールバック規則（<see cref="UiStringResolver"/>）。設計 05 §6 / §9.2 の T-7・T-8。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>偽のテーブルを渡して全分岐を固定する。</b><see cref="UiStringTable"/> は 70 キーすべてが
    /// 埋まっている（T-2）ので、本物の表では<b>フォールバックの分岐に入れない</b>。
    /// 純関数として切り出してあるのはこのため。
    /// </para>
    /// <para>
    /// <b>絶対に返さないもの</b>を固定する: キー名（生 ID）と <c>null</c>。
    /// 呼び出し側は <c>string.IsNullOrEmpty</c> を書かなくてよい、という契約が
    /// ここで守られていることを保証する。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Localization")]
    public sealed class UiStringResolverTests
    {
        private static readonly IReadOnlyList<string> JaTable = new[] { "" };
        private static readonly IReadOnlyList<string> EnTable = new[] { "Red" };

        [SetUp]
        public void SetUp()
        {
            UiStrings.Language = UiLanguage.En;
        }

        [TearDown]
        public void TearDown()
        {
            UiStrings.Language = UiLanguage.En;
        }

        // ------------------------------------------------------------------
        // T-7 日本語が空 → 英語
        // ------------------------------------------------------------------

        /// <summary>T-7: <see cref="UiLanguage.Ja"/> を要求して ja が空なら en を返す。</summary>
        /// <remarks>
        /// <b>これは VRC.Quest.Functional.13 の要件そのもの</b>（「未対応言語は英語で読込」）。
        /// 日本語の訳が 1 つでも欠けたときに、空欄ではなく英語が出ることを保証する。
        /// </remarks>
        [Test]
        public void Fallback_ReturnsEnglish_WhenJapaneseMissing()
        {
            string resolved = UiStringResolver.Resolve(
                UiLanguage.Ja,
                (UiStringId)0,
                JaTable,
                EnTable);

            Assert.AreEqual("Red", resolved, "ja が空なら en へフォールバックする");
        }

        /// <summary>T-7 の対照: ja が埋まっていれば ja を返す（英語に落とさない）。</summary>
        [Test]
        public void Fallback_ReturnsJapanese_WhenJapanesePresent()
        {
            string resolved = UiStringResolver.Resolve(
                UiLanguage.Ja,
                (UiStringId)0,
                new[] { "赤" },
                EnTable);

            Assert.AreEqual("赤", resolved);
        }

        /// <summary>ja が <c>null</c> でも en を返す（表の穴を null で表現した場合）。</summary>
        [Test]
        public void Fallback_TreatsNullJapaneseAsMissing()
        {
            string resolved = UiStringResolver.Resolve(
                UiLanguage.Ja,
                (UiStringId)0,
                new string[] { null },
                EnTable);

            Assert.AreEqual("Red", resolved);
        }

        // ------------------------------------------------------------------
        // T-8 未知の ID
        // ------------------------------------------------------------------

        /// <summary>T-8: テーブル長以上の ID は空文字（<b>例外を投げない</b>）。</summary>
        /// <remarks>
        /// <b>例外にしない理由:</b>enum に値を足して表を足し忘れた場合、本番では
        /// 「その文言だけ出ない」で済ませたい。例外にすると<b>パネル構築全体が止まり、
        /// 他の文言も出なくなる</b>。
        /// </remarks>
        [Test]
        public void UnknownId_ReturnsEmpty()
        {
            var outOfRange = (UiStringId)999;

            Assert.AreEqual(
                string.Empty,
                UiStringResolver.Resolve(UiLanguage.En, outOfRange, JaTable, EnTable));

            Assert.AreEqual(
                string.Empty,
                UiStringResolver.Resolve(UiLanguage.Ja, outOfRange, JaTable, EnTable));
        }

        /// <summary>負の ID も空文字（<c>(UiStringId)(-1)</c> での配列参照を防ぐ）。</summary>
        [Test]
        public void NegativeId_ReturnsEmpty()
        {
            Assert.AreEqual(
                string.Empty,
                UiStringResolver.Resolve(UiLanguage.En, (UiStringId)(-1), JaTable, EnTable));
        }

        /// <summary>英語の表も短い場合は空文字（英語は最終フォールバック先なので、そこが空なら出すものが無い）。</summary>
        [Test]
        public void EnglishMissing_ReturnsEmpty_NotKeyName()
        {
            string resolved = UiStringResolver.Resolve(
                UiLanguage.En,
                (UiStringId)0,
                new[] { "赤" },
                new[] { "" });

            Assert.AreEqual(string.Empty, resolved, "キー名を返してはいけない");
        }

        // ------------------------------------------------------------------
        // 実テーブル経由（UiStrings）
        // ------------------------------------------------------------------

        /// <summary>
        /// <see cref="UiStrings.Get(UiStringId)"/> は全キーで非空（<b>生キー名を返さない</b>）。
        /// </summary>
        /// <remarks>
        /// <b>キー名そのものを返していないかも見る。</b>フォールバックの実装を誤って
        /// <c>id.ToString()</c> を返すと「Startup_NewWorld」が UI に出る。
        /// それは空文字より悪い（英語話者にも日本語話者にも意味不明）。
        /// </remarks>
        [Test]
        public void UiStrings_Get_NeverReturnsNullOrKeyName()
        {
            foreach (UiLanguage language in new[] { UiLanguage.Ja, UiLanguage.En })
            {
                UiStrings.Language = language;

                foreach (UiStringId id in System.Enum.GetValues(typeof(UiStringId)))
                {
                    string text = UiStrings.Get(id);

                    Assert.IsFalse(string.IsNullOrEmpty(text), $"{language} の {id} が空");
                    Assert.AreNotEqual(id.ToString(), text, $"{id} が生キー名を返した");
                }
            }

            UiStrings.Language = UiLanguage.En;
        }

        /// <summary><see cref="UiStrings.GetColorName"/> が 9 色すべてで非空（範囲外は空文字）。</summary>
        [Test]
        public void GetColorName_CoversAllColors()
        {
            foreach (UiLanguage language in new[] { UiLanguage.Ja, UiLanguage.En })
            {
                UiStrings.Language = language;

                foreach (Mrocks.Core.Model.BlockColorId color in System.Enum.GetValues(typeof(Mrocks.Core.Model.BlockColorId)))
                {
                    Assert.IsFalse(
                        string.IsNullOrEmpty(UiStrings.GetColorName(color)),
                        $"{language} の {color} の色名が空");
                }
            }

            UiStrings.Language = UiLanguage.En;

            Assert.AreEqual(
                string.Empty,
                UiStrings.GetColorName((Mrocks.Core.Model.BlockColorId)99),
                "範囲外の色は空文字（緑へ丸めない）");
        }

        /// <summary><see cref="UiStrings.Format"/> が <see cref="System.Globalization.CultureInfo.InvariantCulture"/> で数値を埋める。</summary>
        /// <remarks>
        /// <b>小数点がロケールで変わるのを防ぐ。</b><c>de-DE</c> では <c>0.5</c> が <c>0,5</c> になる。
        /// 保存データや診断の数値が言語切替で変わるのは望ましくない。
        /// </remarks>
        [Test]
        public void Format_UsesInvariantCulture()
        {
            UiStrings.Language = UiLanguage.En;

            string text = UiStrings.Format(UiStringId.Toast_YawAligned, 12.5f);

            StringAssert.Contains("12.5", text, "小数点が InvariantCulture で埋まっていない");
        }
    }
}
