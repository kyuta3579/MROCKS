namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using Mrocks.App.Localization;

    /// <summary>
    /// 言語の決定規則（<see cref="LanguageResolver"/>）。設計 05 §2.1 / §9.2 の T-9・T-10。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>優先順位を表で列挙する。</b>「保存値 &gt; 端末言語 &gt; 英語」は 3 段あり、
    /// 組み合わせは 2（端末言語）× 3（保存値の状態）= 6 通り。個別の <c>[Test]</c> に
    /// 分けると規則を 1 つ変えたときにどれが落ちるか分かりにくいので、
    /// <see cref="TestCase"/> で表として並べる。
    /// </para>
    /// <para>
    /// <b>端末言語は引数で渡す。</b><c>Application.systemLanguage</c> を読むと
    /// テストが開発機の言語設定に依存する（設計 05 §2.3 の「未確認（推測）」を固定しない）。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Localization")]
    public sealed class LanguageResolverTests
    {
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
        // T-9 解決表（設計 05 §2.1 の 5 行）
        // ------------------------------------------------------------------

        /// <summary>T-9: §2.1 の 5 行を表で固定する。</summary>
        /// <remarks>
        /// <b>行 1・2（保存値が優先）:</b>アプリ内セレクタの選択は端末言語より強い。
        /// ここが逆になると「英語を選んだのに端末が日本語だから日本語で起動」という
        /// 理解不能な挙動になる。
        /// <b>行 3（未知の保存値）:</b>端末言語へ落ちる（例外にしない）。
        /// <b>行 4・5（端末言語）:</b>日本語だけ <see cref="UiLanguage.Ja"/>、他は英語。
        /// </remarks>
        [TestCase(UiLanguage.Ja, "ja", UiLanguage.Ja, TestName = "Resolve_StoredJa_OverridesDeviceJa")]
        [TestCase(UiLanguage.En, "ja", UiLanguage.Ja, TestName = "Resolve_StoredJa_OverridesDeviceEn")]
        [TestCase(UiLanguage.Ja, "en", UiLanguage.En, TestName = "Resolve_StoredEn_OverridesDeviceJa")]
        [TestCase(UiLanguage.En, "en", UiLanguage.En, TestName = "Resolve_StoredEn_OverridesDeviceEn")]
        [TestCase(UiLanguage.Ja, "fr", UiLanguage.Ja, TestName = "Resolve_UnknownStored_FallsBackToDeviceJa")]
        [TestCase(UiLanguage.En, "fr", UiLanguage.En, TestName = "Resolve_UnknownStored_FallsBackToDeviceEn")]
        [TestCase(UiLanguage.Ja, "", UiLanguage.Ja, TestName = "Resolve_EmptyStored_UsesDeviceJa")]
        [TestCase(UiLanguage.En, "", UiLanguage.En, TestName = "Resolve_EmptyStored_UsesDeviceEn")]
        [TestCase(UiLanguage.Ja, null, UiLanguage.Ja, TestName = "Resolve_NullStored_UsesDeviceJa")]
        [TestCase(UiLanguage.En, null, UiLanguage.En, TestName = "Resolve_NullStored_UsesDeviceEn")]
        public void Resolve_Table(UiLanguage deviceLanguage, string storedCode, UiLanguage expected)
        {
            Assert.AreEqual(expected, LanguageResolver.Resolve(deviceLanguage, storedCode));
        }

        // ------------------------------------------------------------------
        // T-10 保存コードの変換
        // ------------------------------------------------------------------

        /// <summary>T-10: <see cref="LanguageResolver.TryParse"/> は未知の値・大文字・空・<c>null</c> を拒否する。</summary>
        /// <remarks>
        /// <b>大文字を拒否する理由:</b>保存するのは <see cref="LanguageResolver.CodeOf"/> の出力だけ。
        /// <c>"JA"</c> は外部が書いた壊れた値であり、寛容に受けると将来 <c>"ja-JP"</c> を
        /// 保存する変更と衝突する（設計 05 §4.2 の方針）。
        /// </remarks>
        [TestCase("ja", true, UiLanguage.Ja)]
        [TestCase("en", true, UiLanguage.En)]
        [TestCase("fr", false, UiLanguage.En)]
        [TestCase("", false, UiLanguage.En)]
        [TestCase(null, false, UiLanguage.En)]
        [TestCase("JA", false, UiLanguage.En)]
        [TestCase("EN", false, UiLanguage.En)]
        [TestCase("ja-JP", false, UiLanguage.En)]
        [TestCase(" ja", false, UiLanguage.En)]
        public void TryParse_RejectsUnknown(string code, bool expectedSuccess, UiLanguage expectedLanguage)
        {
            bool success = LanguageResolver.TryParse(code, out var language);

            Assert.AreEqual(expectedSuccess, success, $"TryParse(\"{code}\") の成否");
            Assert.AreEqual(expectedLanguage, language, $"TryParse(\"{code}\") の out 値");
        }

        /// <summary>
        /// <see cref="LanguageResolver.CodeOf"/> と <see cref="LanguageResolver.TryParse"/> が往復する。
        /// </summary>
        /// <remarks>
        /// <b>往復を固定する理由:</b>保存と読込で変換が食い違うと「選んだのに次回起動で戻る」。
        /// 片方だけ直したときに気づけるようにする。
        /// </remarks>
        [Test]
        public void CodeOf_RoundTrips()
        {
            foreach (UiLanguage language in System.Enum.GetValues(typeof(UiLanguage)))
            {
                string code = LanguageResolver.CodeOf(language);

                Assert.IsTrue(LanguageResolver.TryParse(code, out var parsed), $"{language} のコード \"{code}\" が読めない");
                Assert.AreEqual(language, parsed);
            }
        }

        /// <summary>保存コードが設計 05 §2.1 の <c>"ja"</c> / <c>"en"</c> である。</summary>
        [Test]
        public void Codes_AreDesignValues()
        {
            Assert.AreEqual("ja", LanguageResolver.CodeOf(UiLanguage.Ja));
            Assert.AreEqual("en", LanguageResolver.CodeOf(UiLanguage.En));
            Assert.AreEqual("ja", LanguageResolver.CodeJa);
            Assert.AreEqual("en", LanguageResolver.CodeEn);
        }
    }
}
