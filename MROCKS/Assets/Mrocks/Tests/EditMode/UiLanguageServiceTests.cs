namespace Mrocks.Tests.EditMode
{
    using System;
    using System.Collections.Generic;
    using NUnit.Framework;
    using Mrocks.App.Localization;
    using Mrocks.Tests.EditMode.Fakes;

    /// <summary>
    /// 言語サービス（<see cref="UiLanguageService"/>）。設計 05 §4.3 / §9.2 の T-11〜T-15。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b><see cref="PlayerPrefsLanguagePreferenceStore"/> を 1 度も生成しない。</b>
    /// <c>PlayerPrefs</c> は端末の実ストレージ（Android では applicationId 配下の
    /// SharedPreferences）に触るため、EditMode で使うと開発機の設定を汚し、
    /// <b>テストの実行順で結果が変わる</b>。<see cref="InMemoryLanguagePreferenceStore"/> を注入する。
    /// </para>
    /// <para>
    /// <b>端末言語を注入する理由:</b><see cref="UiLanguageService.DetectDeviceLanguage"/> は
    /// <c>Application.systemLanguage</c>（＝開発機の言語設定）を読む。ここを実呼び出しすると
    /// 日本語設定の macOS でだけ落ちるテストになる。判断は「与えられた端末言語をどう使うか」だけ。
    /// </para>
    /// <para>
    /// <b><see cref="UiStrings.Language"/> を毎回戻す。</b>全体で 1 つの <c>static</c> なので、
    /// 戻し忘れると同じ実行セッションの他のテスト（UI 文言を比較するもの）が汚染される。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Localization")]
    public sealed class UiLanguageServiceTests
    {
        private InMemoryLanguagePreferenceStore _store;

        [SetUp]
        public void SetUp()
        {
            UiStrings.Language = UiLanguage.En;
            _store = new InMemoryLanguagePreferenceStore();
        }

        [TearDown]
        public void TearDown()
        {
            UiStrings.Language = UiLanguage.En;
        }

        // ------------------------------------------------------------------
        // T-11 / T-12 初期化
        // ------------------------------------------------------------------

        /// <summary>T-11: 保存値が端末言語より優先される（<see cref="UiLanguageService.IsExplicit"/> が true）。</summary>
        /// <remarks>
        /// <b>端末を <see cref="UiLanguage.Ja"/>、保存を <see cref="UiLanguage.En"/> にする。</b>
        /// 逆向き（端末 en / 保存 ja）だと「端末言語をそのまま使った」実装でも通ってしまう。
        /// </remarks>
        [Test]
        public void Initialize_UsesStoredOverDevice()
        {
            _store.Stored = UiLanguage.En;
            var sut = new UiLanguageService(_store, UiLanguage.Ja);

            sut.Initialize();

            Assert.AreEqual(UiLanguage.En, sut.Current, "保存値が端末言語より優先される");
            Assert.AreEqual(UiLanguage.Ja, sut.DeviceLanguage, "端末言語は保持する");
            Assert.IsTrue(sut.IsExplicit, "保存値で決まっている");
            Assert.AreEqual(UiLanguage.En, UiStrings.Language, "UiStrings へ反映される");
        }

        /// <summary>T-12: 保存値が無ければ端末言語（<see cref="UiLanguageService.IsExplicit"/> が false）。</summary>
        [Test]
        public void Initialize_FallsBackToDevice()
        {
            var sut = new UiLanguageService(_store, UiLanguage.Ja);

            sut.Initialize();

            Assert.AreEqual(UiLanguage.Ja, sut.Current, "端末言語が使われる");
            Assert.IsFalse(sut.IsExplicit, "端末追従中");
            Assert.AreEqual(UiLanguage.Ja, UiStrings.Language);
        }

        /// <summary><see cref="UiLanguageService.Initialize"/> は <see cref="UiLanguageService.Changed"/> を発火しない。</summary>
        /// <remarks>
        /// <b>起動時は購読者がまだパネルを組み終えていない。</b>ここで通知すると、
        /// 差し替える先の無い通知が 1 回出る（将来「通知の回数」を数えるテストを書いたときに
        /// 混乱の元になる）。初期化は <see cref="UiLanguageService.Initialize"/> の戻り値
        /// （<see cref="UiLanguageService.Current"/>）で読む。
        /// </remarks>
        [Test]
        public void Initialize_DoesNotNotify()
        {
            _store.Stored = UiLanguage.En;
            var sut = new UiLanguageService(_store, UiLanguage.Ja);
            int count = 0;
            sut.Changed += _ => count++;

            sut.Initialize();

            Assert.AreEqual(0, count, "初期化では通知しない");
        }

        /// <summary>保存先が例外を投げても初期化は完走し、端末言語へ落ちる。</summary>
        /// <remarks>
        /// <b>保存先の故障でアプリが起動しない、という失敗を作らない。</b>
        /// </remarks>
        [Test]
        public void Initialize_StoreThrows_FallsBackToDevice()
        {
            _store.ThrowOnLoad = true;
            var sut = new UiLanguageService(_store, UiLanguage.Ja);

            Assert.DoesNotThrow(() => sut.Initialize());
            Assert.AreEqual(UiLanguage.Ja, sut.Current);
            Assert.IsFalse(sut.IsExplicit);
        }

        // ------------------------------------------------------------------
        // T-13 切替と通知
        // ------------------------------------------------------------------

        /// <summary>T-13: <see cref="UiLanguageService.SetLanguage"/> は保存し、1 回だけ通知する。同じ値なら通知しない。</summary>
        /// <remarks>
        /// <b>同じ値で通知しない理由:</b>購読側（<c>AppRoot</c>）は全パネルの文言を差し替える。
        /// 同じ値で発火すると無駄な再描画になり、購読側がまた切り替えを呼ぶと無限ループになる
        /// （<c>ToolPanelView.SetOcclusionMode</c> と同じ方針）。
        /// </remarks>
        [Test]
        public void SetLanguage_SavesAndNotifiesOnce()
        {
            var sut = new UiLanguageService(_store, UiLanguage.En);
            sut.Initialize();

            var notified = new List<UiLanguage>();
            sut.Changed += language => notified.Add(language);

            sut.SetLanguage(UiLanguage.Ja);

            Assert.AreEqual(UiLanguage.Ja, sut.Current);
            Assert.AreEqual(UiLanguage.Ja, UiStrings.Language, "UiStrings へ反映される");
            Assert.IsTrue(sut.IsExplicit);
            Assert.AreEqual(1, _store.SaveCount, "保存される");
            Assert.AreEqual(UiLanguage.Ja, _store.LastSaved);
            CollectionAssert.AreEqual(new[] { UiLanguage.Ja }, notified, "1 回だけ通知する");

            // 同じ値への再設定: 通知は増えない。
            sut.SetLanguage(UiLanguage.Ja);

            CollectionAssert.AreEqual(new[] { UiLanguage.Ja }, notified, "同じ値では通知しない");
            Assert.AreEqual(UiLanguage.Ja, sut.Current);
        }

        /// <summary>同じ値への再設定でも保存は行う（保存値が無い状態から選び直した場合のため）。</summary>
        /// <remarks>
        /// <b>「端末言語へ戻す」→「同じ言語を選ぶ」</b>と、通知は 0 回だが保存値は必要。
        /// 保存まで省くと、次回起動で端末言語に戻ってしまう。
        /// </remarks>
        [Test]
        public void SetLanguage_SameValue_StillSaves()
        {
            var sut = new UiLanguageService(_store, UiLanguage.Ja);
            sut.Initialize();

            sut.SetLanguage(UiLanguage.Ja);

            Assert.AreEqual(1, _store.SaveCount, "同じ値でも保存する");
            Assert.IsTrue(sut.IsExplicit, "明示選択の状態になる");
        }

        // ------------------------------------------------------------------
        // T-14 端末言語へ戻す
        // ------------------------------------------------------------------

        /// <summary>T-14: <see cref="UiLanguageService.UseDeviceLanguage"/> は保存値を消し、端末言語へ戻す。</summary>
        [Test]
        public void UseDeviceLanguage_ClearsStore()
        {
            _store.Stored = UiLanguage.En;
            var sut = new UiLanguageService(_store, UiLanguage.Ja);
            sut.Initialize();

            var notified = new List<UiLanguage>();
            sut.Changed += language => notified.Add(language);

            sut.UseDeviceLanguage();

            Assert.AreEqual(1, _store.ClearCount, "保存値を消す");
            Assert.IsNull(_store.Stored, "保存値が残っていない");
            Assert.AreEqual(UiLanguage.Ja, sut.Current, "端末言語へ戻る");
            Assert.AreEqual(UiLanguage.Ja, UiStrings.Language);
            Assert.IsFalse(sut.IsExplicit, "端末追従中に戻る");
            CollectionAssert.AreEqual(new[] { UiLanguage.Ja }, notified, "1 回だけ通知する");
        }

        // ------------------------------------------------------------------
        // T-15 保存の失敗
        // ------------------------------------------------------------------

        /// <summary>T-15: <see cref="ILanguagePreferenceStore.Save"/> が例外を投げても <see cref="UiLanguageService.Current"/> は変わる。</summary>
        /// <remarks>
        /// <b>本番の <c>PlayerPrefs</c> が失敗する可能性がある</b>（ストレージ不足・権限など）。
        /// そこで「言語が変わりません」となるのは最悪の挙動——ユーザーは何度も押し直す。
        /// 保存できなくてもその場の表示は変える。
        /// </remarks>
        [Test]
        public void StoreThrows_StillSwitches()
        {
            var sut = new UiLanguageService(_store, UiLanguage.En);
            sut.Initialize();

            _store.ThrowOnSave = true;

            var notified = new List<UiLanguage>();
            sut.Changed += language => notified.Add(language);

            Assert.DoesNotThrow(() => sut.SetLanguage(UiLanguage.Ja), "保存の失敗を外へ出さない");

            Assert.AreEqual(UiLanguage.Ja, sut.Current, "保存できなくても切り替わる");
            Assert.AreEqual(UiLanguage.Ja, UiStrings.Language);
            CollectionAssert.AreEqual(new[] { UiLanguage.Ja }, notified, "切替は通知される");
        }

        /// <summary><see cref="UiLanguageService.UseDeviceLanguage"/> の保存削除が失敗しても端末言語へ戻る。</summary>
        [Test]
        public void ClearThrows_StillSwitchesToDevice()
        {
            // Clear は例外を投げない契約だが、壊れた実装が注入されても表示は戻す。
            var throwing = new ThrowingClearStore();
            var sut = new UiLanguageService(throwing, UiLanguage.Ja);
            sut.Initialize();

            Assert.DoesNotThrow(() => sut.UseDeviceLanguage());
            Assert.AreEqual(UiLanguage.Ja, sut.Current);
        }

        // ------------------------------------------------------------------
        // コンストラクタ
        // ------------------------------------------------------------------

        /// <summary>保存先が <c>null</c> なら生成時に落とす（初期化前の <c>NullReferenceException</c> を作らない）。</summary>
        [Test]
        public void Constructor_RejectsNullStore()
        {
            Assert.Throws<ArgumentNullException>(() => new UiLanguageService(null, UiLanguage.En));
        }

        // ------------------------------------------------------------------
        // 保存コードの往復（本番実装と同じ変換を通す）
        // ------------------------------------------------------------------

        /// <summary>保存した言語が、新しいサービスで読み戻せる（再起動の再現）。</summary>
        /// <remarks>
        /// <b>「次回起動で戻る」退行を防ぐ。</b><see cref="UiLanguageService.SetLanguage"/> で書いた値が
        /// 次の <see cref="UiLanguageService"/> の <see cref="UiLanguageService.Initialize"/> で
        /// 読めることを、同じストアを共有して確認する。
        /// </remarks>
        [Test]
        public void SavedLanguage_SurvivesRestart()
        {
            var first = new UiLanguageService(_store, UiLanguage.Ja);
            first.Initialize();
            first.SetLanguage(UiLanguage.En);

            var second = new UiLanguageService(_store, UiLanguage.Ja);
            second.Initialize();

            Assert.AreEqual(UiLanguage.En, second.Current, "選択が再起動後も残る");
            Assert.IsTrue(second.IsExplicit);
        }

        /// <summary><c>Clear</c> が例外を投げるストア。</summary>
        private sealed class ThrowingClearStore : ILanguagePreferenceStore
        {
            public bool TryLoad(out UiLanguage language)
            {
                language = UiLanguage.En;
                return true;
            }

            public void Save(UiLanguage language)
            {
            }

            public void Clear() => throw new InvalidOperationException("削除に失敗した（テスト用）");
        }
    }
}
