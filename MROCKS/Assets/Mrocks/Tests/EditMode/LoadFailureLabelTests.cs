namespace Mrocks.Tests.EditMode
{
    using System;
    using System.Collections.Generic;
    using NUnit.Framework;
    using Mrocks.App.Localization;
    using Mrocks.Core.Model;
    using Mrocks.Core.Storage;

    /// <summary>
    /// <see cref="LoadFailureLabel"/> の対応表。設計 05 §3.6 / §9.2 の T-18。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>何を固定するか:</b>「読込失敗の理由 → UI 文言」が<b>全理由で引ける</b>こと、
    /// 成功（<see cref="LoadFailureReason.None"/>）が空文字になること、
    /// <b>失敗理由どうしが同じ文言に潰れない</b>こと。
    /// </para>
    /// <para>
    /// <b>日本語の文言そのものは assert しない。</b>文言の正典は <see cref="UiStringTable"/> で、
    /// ここは「ID が解決できること」（設計 05 §9.1）だけを見る。
    /// </para>
    /// <para>
    /// <b><see cref="UiStrings.Language"/> を英語へ固定する理由:</b>端末言語（macOS の日本語設定など）で
    /// 結果が変わるのを防ぐ。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Localization")]
    public sealed class LoadFailureLabelTests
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
        // Describe（成功は空文字）
        // ------------------------------------------------------------------

        /// <summary><see cref="LoadStatus.Ok"/> なら <see cref="string.Empty"/>（エラー欄を出さない）。</summary>
        /// <remarks>
        /// <b>「失敗していない」を空文字で表す。</b><see cref="UiStringTable"/> は空文字を持てないので、
        /// 「何も出さない」は呼び出し側（ここ）の分岐で作る
        /// （<c>PlacementRejectionLabel.Describe(None)</c> と同じ扱い）。
        /// </remarks>
        [Test]
        public void Describe_Ok_IsEmpty()
        {
            LoadResult result = LoadResult.Ok(new WorldData(), "読み込みました");

            Assert.IsTrue(result.IsOk);
            Assert.AreEqual(LoadFailureReason.None, result.Reason);
            Assert.AreEqual(string.Empty, LoadFailureLabel.Describe(result), "成功時にエラー文を出さない");
        }

        /// <summary>失敗 5 種はすべて非空の文言を返す。</summary>
        [Test]
        public void Describe_EveryFailure_IsNonEmpty()
        {
            foreach (LoadResult result in AllFailures())
            {
                Assert.IsFalse(result.IsOk, $"{result.Status} は失敗のはず");

                string message = LoadFailureLabel.Describe(result);
                Assert.IsFalse(
                    string.IsNullOrEmpty(message),
                    $"{result.Reason} の文言が空（LoadFailureLabel.IdOf を更新してください）");
            }
        }

        /// <summary>
        /// <b>5 つの失敗理由が互いに異なる文言になる</b>（原因ごとに次の行動が違う）。
        /// </summary>
        /// <remarks>
        /// 全部同じ「読み込めませんでした」に潰れると、ユーザーは
        /// 「待てば直るのか / ファイルが壊れているのか」を区別できない。
        /// </remarks>
        [Test]
        public void Describe_EveryFailure_IsDistinct()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (LoadResult result in AllFailures())
            {
                string message = LoadFailureLabel.Describe(result);
                Assert.IsTrue(seen.Add(message), $"{result.Reason}: 文言 '{message}' が他の理由と重複している");
            }

            Assert.AreEqual(5, seen.Count, "失敗理由は 5 種");
        }

        /// <summary>
        /// <b><see cref="LoadResult.Message"/> は UI に出さない</b>（設計 05 §3.6）。
        /// </summary>
        /// <remarks>
        /// <c>Message</c> は日本語のログ用文字列。そのまま UI へ流すと、
        /// 英語に切り替えても日本語が出る（旧 <c>AppRoot</c> の経路）。
        /// </remarks>
        [Test]
        public void Describe_DoesNotReturnTheLogMessage()
        {
            const string logMessage = "ワールド 'w-1' が見つかりません。";
            LoadResult result = LoadResult.NotFound(logMessage);

            string described = LoadFailureLabel.Describe(result);

            Assert.AreNotEqual(logMessage, described, "ログ用の Message を UI へ流さない");
            Assert.AreEqual(UiStrings.Get(UiStringId.Startup_LoadError_NotFound), described);
        }

        // ------------------------------------------------------------------
        // IdOf（理由 → ID）
        // ------------------------------------------------------------------

        /// <summary>T-18: <see cref="LoadFailureReason"/> の全値が <see cref="UiStringId"/> に対応する。</summary>
        [Test]
        public void EveryReason_HasKey()
        {
            foreach (LoadFailureReason reason in Enum.GetValues(typeof(LoadFailureReason)))
            {
                UiStringId id = LoadFailureLabel.IdOf(reason);

                Assert.IsTrue(
                    Enum.IsDefined(typeof(UiStringId), id),
                    $"{reason} に対応する UiStringId がありません");

                // 空でないこと（None は例外として「読めない」を返す設計。§LoadFailureLabel の remarks）。
                Assert.IsFalse(
                    string.IsNullOrEmpty(UiStrings.Get(id)),
                    $"{reason} → {id} の文言が空");
            }
        }

        /// <summary>失敗理由と ID の対応が 1 対 1（同じ ID へ潰れていない）。</summary>
        /// <remarks>
        /// <b><see cref="LoadFailureReason.None"/> は対象外。</b>成功なので対応する「エラー文」を持たず、
        /// <see cref="LoadFailureLabel.IdOf"/> は呼び出しの誤りに対する安全弁として
        /// <c>Unreadable</c> を返す（<see cref="LoadFailureLabel.Describe"/> が先に空文字で弾く）。
        /// </remarks>
        [Test]
        public void IdOf_IsOneToOne()
        {
            var seen = new Dictionary<UiStringId, LoadFailureReason>();

            foreach (LoadFailureReason reason in Enum.GetValues(typeof(LoadFailureReason)))
            {
                if (reason == LoadFailureReason.None) continue;

                UiStringId id = LoadFailureLabel.IdOf(reason);

                if (seen.TryGetValue(id, out LoadFailureReason other))
                {
                    Assert.Fail($"{reason} と {other} が同じ ID（{id}）を指している");
                }

                seen.Add(id, reason);
            }

            Assert.AreEqual(5, seen.Count, "失敗理由は 5 種");
        }

        /// <summary>失敗理由の enum は 5 種（増やしたら文言も足す）。</summary>
        [Test]
        public void EnumCount_MatchesTheExpectedTable()
        {
            // None を除いた失敗理由は 5 種（LoadStatus の Ok 以外と同じ数）。
            Assert.AreEqual(6, Enum.GetValues(typeof(LoadFailureReason)).Length);
        }

        // ------------------------------------------------------------------
        // LoadResult の新しいプロパティ
        // ------------------------------------------------------------------

        /// <summary><see cref="LoadResult.Ok"/> の既定では <c>SkippedBlocks == 0</c>（既存呼び出しを壊さない）。</summary>
        [Test]
        public void Ok_DefaultsToNoSkippedBlocks()
        {
            LoadResult result = LoadResult.Ok(new WorldData());

            Assert.AreEqual(0, result.SkippedBlocks);
        }

        /// <summary>スキップ件数を渡すとそのまま保持する（UI がトーストで使う）。</summary>
        [Test]
        public void Ok_KeepsSkippedBlocks()
        {
            LoadResult result = LoadResult.Ok(new WorldData(), string.Empty, skippedBlocks: 3);

            Assert.IsTrue(result.IsOk, "スキップがあっても読込は成功");
            Assert.AreEqual(3, result.SkippedBlocks);
        }

        /// <summary>失敗結果は <c>SkippedBlocks == 0</c>（読めていないので数えられない）。</summary>
        [Test]
        public void Failures_HaveNoSkippedBlocks()
        {
            foreach (LoadResult result in AllFailures())
            {
                Assert.AreEqual(0, result.SkippedBlocks, $"{result.Reason}: 失敗にスキップ件数は無い");
            }
        }

        // ------------------------------------------------------------------
        // 補助
        // ------------------------------------------------------------------

        /// <summary>失敗 5 種を列挙する（JSON 不正 / 非対応 / 上限超過の経路）。</summary>
        private static IEnumerable<LoadResult> AllFailures()
        {
            yield return LoadResult.NotFound("not found");
            yield return LoadResult.Unreadable("unreadable");
            yield return LoadResult.Corrupt("corrupt", "/tmp/x.broken.json");
            yield return LoadResult.UnsupportedVersion("newer schema");
            yield return LoadResult.TooManyBlocks("too many");
        }
    }
}
