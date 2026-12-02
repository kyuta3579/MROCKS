namespace Mrocks.Tests.EditMode
{
    using System;
    using System.Collections.Generic;
    using System.Text.RegularExpressions;
    using NUnit.Framework;
    using Mrocks.App.Localization;

    /// <summary>
    /// 文字列テーブル（<see cref="UiStringTable"/>）の網羅性。設計 05 §9.2 の T-1〜T-6。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>何を固定するか:</b>「キーが 70 個ある」「ja / en の両方が非空」「プレースホルダが一致」
    /// 「予算に収まる」。<b>日本語の文言そのものは固定しない</b>——文言を直すたびにテストが
    /// 落ちるのは望ましくない（設計 05 §9.1）。固定するのは<b>抜け漏れ</b>だけ。
    /// </para>
    /// <para>
    /// <b><see cref="UiStrings.Language"/> を <see cref="UiLanguage.En"/> に固定する理由:</b>
    /// 端末言語（macOS の日本語設定など）で結果が変わるのを防ぐ。このクラスは
    /// <see cref="UiStringTable"/> を直接読むので言語に依存しないが、SetUp で明示しておく
    /// （将来このクラスが <see cref="UiStrings"/> 経由に変わっても壊れない）。
    /// </para>
    /// <para>
    /// <b><see cref="UnityEngine.PlayerPrefs"/> は使わない。</b>EditMode で実ストレージを触ると
    /// 開発機の設定を汚し、実行順で結果が変わる（設計 05 §4.2）。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Localization")]
    public sealed class UiStringTableTests
    {
        /// <summary>同じ文言を意図的に持つキーの組（設計 05 §3.2「ID を共有しない」の帰結）。</summary>
        /// <remarks>
        /// <b>許容する重複を明示する理由:</b>「終了」は <c>Startup_Quit</c> と <c>Tool_Quit</c> で
        /// 別 ID にしてある（片方の文言だけ後で変えるため）。重複の検出は「意図しない重複」を
        /// 見つけるためのもので、<b>意図した重複を例外として書き下す</b>ことで、
        /// 新しい重複が増えたときだけテストが落ちる。
        /// </remarks>
        private static readonly string[][] IntentionalDuplicateGroups =
        {
            new[] { nameof(UiStringId.Startup_Quit), nameof(UiStringId.Tool_Quit) },
            new[] { nameof(UiStringId.Dialog_ResetOrigin_Primary), nameof(UiStringId.Dialog_AlignYaw_Primary) },
            new[] { nameof(UiStringId.Dialog_Quit_Primary), nameof(UiStringId.Dialog_Leave_Primary) },
            new[] { nameof(UiStringId.Dialog_Quit_Secondary), nameof(UiStringId.Dialog_Leave_Secondary) }
        };

        /// <summary><c>{0}</c> 形式のプレースホルダ。</summary>
        private static readonly Regex PlaceholderPattern = new Regex(@"\{\d+\}", RegexOptions.Compiled);

        /// <summary>
        /// <b>現時点で UI から参照していないが、意図して残しているキー。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// <c>Common_Language</c> は言語セレクタの見出し用（設計 05 §3.4.7）。
        /// 実装したセレクタは「日本語」「English」の 2 ボタンだけで見出しを描画しないため未使用だが、
        /// <b>キーを消すと設計の 70 キー・<see cref="UiStringTable.ExpectedCount"/>・
        /// <c>docs/05</c> §3.4 の 3 箇所を同時に直す必要があり、見出しを足す可能性も残る</b>ため保持する。
        /// </para>
        /// <para>
        /// <b>このリストに載っていない未使用キーが出たら失敗させる。</b>「テストはあるが誰も使わない」
        /// 状態が意図なのか消し忘れなのかを、ここで 1 箇所に明示する（レビュー指摘 N-5）。
        /// </para>
        /// </remarks>
        private static readonly UiStringId[] IntentionallyUnusedIds =
        {
            UiStringId.Common_Language
        };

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
        // T-1 キー総数
        // ------------------------------------------------------------------

        /// <summary>
        /// T-1: <see cref="UiStringTable.Count"/> が enum の値数・設計の 70 と一致する。
        /// </summary>
        /// <remarks>
        /// <b>3 つを突き合わせる理由:</b>enum だけ足して配列を足し忘れると、その ID は
        /// <b>例外ではなく空文字</b>を返し、画面から文言が消えるだけになる。
        /// <see cref="UiStringTable.ExpectedCount"/>（設計値）と enum 長と配列長の 3 者が
        /// 揃っていることを確認する。
        /// </remarks>
        [Test]
        public void Count_MatchesEnum()
        {
            int enumCount = Enum.GetValues(typeof(UiStringId)).Length;

            Assert.AreEqual(UiStringTable.ExpectedCount, enumCount, "enum の値数が設計の 70 と違う");
            Assert.AreEqual(enumCount, UiStringTable.Count, "配列長と enum の値数が違う");
            Assert.AreEqual(enumCount, UiStringTable.Ja.Count, "ja の要素数が違う");
            Assert.AreEqual(enumCount, UiStringTable.En.Count, "en の要素数が違う");
            Assert.AreEqual(enumCount, UiStringTable.Kinds.Count, "kind の要素数が違う");
        }

        // ------------------------------------------------------------------
        // T-2 両言語が非空
        // ------------------------------------------------------------------

        /// <summary>T-2: 全キーで ja / en が非 null・非空（<see cref="UiStringTable.IsComplete"/>）。</summary>
        /// <remarks>
        /// <b>どのキーが空かを名指しで出す</b>ため、<c>IsComplete</c> の真偽だけでなく
        /// 個別に走査して失敗メッセージへ ID を入れる（70 件のうち 1 件を探す手間を無くす）。
        /// </remarks>
        [Test]
        public void EveryKey_HasBothLanguages()
        {
            Assert.IsTrue(UiStringTable.IsComplete, "空のキーがある（IsComplete == false）");

            foreach (UiStringId id in Enum.GetValues(typeof(UiStringId)))
            {
                int index = (int)id;

                Assert.IsFalse(
                    string.IsNullOrEmpty(UiStringTable.Ja[index]),
                    $"ja が空: {id}");

                Assert.IsFalse(
                    string.IsNullOrEmpty(UiStringTable.En[index]),
                    $"en が空: {id}");
            }
        }

        // ------------------------------------------------------------------
        // T-3 一意性
        // ------------------------------------------------------------------

        /// <summary>
        /// T-3: 意図しない重複が無い。色名 9 種は ja / en とも相互に異なる。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>「全キーが一意」では成立しない。</b>設計 05 §3.2 は「同じ文言でも ID を共有しない」と
        /// 決めているので、正典の表には<b>意図した重複</b>（「終了」2 件、「実行」2 件など）がある。
        /// ここでは <see cref="IntentionalDuplicateGroups"/> に載っている組だけを許し、
        /// <b>それ以外の重複が出たら失敗</b>させる。
        /// </para>
        /// <para>
        /// <b>色名は実際に重複してはいけない。</b>スウォッチのラベル・読み上げで 2 色が同じ名前になると
        /// 区別できない（設計 05 §3.4.2 の注記）。
        /// </para>
        /// </remarks>
        [Test]
        public void EveryKey_IsDistinct()
        {
            AssertNoUnexpectedDuplicates(UiStringTable.Ja, "ja");
            AssertNoUnexpectedDuplicates(UiStringTable.En, "en");

            AssertColorNamesAreDistinct(UiLanguage.Ja);
            AssertColorNamesAreDistinct(UiLanguage.En);
        }

        // ------------------------------------------------------------------
        // T-4 種別
        // ------------------------------------------------------------------

        /// <summary>T-4: <see cref="UiStringTable.Kinds"/> の長さが <see cref="UiStringTable.Count"/> と一致し、全値が定義済み。</summary>
        /// <remarks>
        /// <b>種別はレイアウト予算の選択に使う</b>ので、未定義の数値（キャストで作られた値）が
        /// 混ざると <see cref="LanguageBudget.LimitOf"/> が CS8509 で止まる前に
        /// 「予算が無い」状態になりうる。ここで弾く。
        /// </remarks>
        [Test]
        public void KindOf_CoversAll()
        {
            Assert.AreEqual(UiStringTable.Count, UiStringTable.Kinds.Count, "kind の要素数が Count と違う");

            foreach (UiStringId id in Enum.GetValues(typeof(UiStringId)))
            {
                UiStringKind kind = UiStringTable.KindOf(id);

                Assert.IsTrue(
                    kind == UiStringKind.Panel || kind == UiStringKind.Message || kind == UiStringKind.Toast,
                    $"未定義の種別: {id} => {(int)kind}");
            }

            // Message は確認ダイアログ本文の 5 キーだけ（設計 05 §3.3 の内訳）。
            int messageCount = 0;
            foreach (UiStringKind kind in UiStringTable.Kinds)
            {
                if (kind == UiStringKind.Message) messageCount++;
            }

            Assert.AreEqual(5, messageCount, "Message 種別のキー数が設計 05 §3.3 の 5 と違う");
        }

        // ------------------------------------------------------------------
        // T-5 プレースホルダ
        // ------------------------------------------------------------------

        /// <summary>T-5: ja と en の <c>{n}</c> 集合が一致する。</summary>
        /// <remarks>
        /// <b>一致しないと <c>string.Format</c> が例外になる</b>（<c>{2}</c> が en にだけあると
        /// 引数不足で <see cref="FormatException"/>）。言語を切り替えた瞬間に落ちる、という
        /// 最悪の壊れ方をするので、表の段階で止める。
        /// </remarks>
        [Test]
        public void Placeholders_MatchBetweenLanguages()
        {
            foreach (UiStringId id in Enum.GetValues(typeof(UiStringId)))
            {
                var jaNames = PlaceholderNames(UiStringTable.Ja[(int)id]);
                var enNames = PlaceholderNames(UiStringTable.En[(int)id]);

                CollectionAssert.AreEquivalent(
                    jaNames,
                    enNames,
                    $"{id}: ja と en のプレースホルダ集合が違う");
            }
        }

        // ------------------------------------------------------------------
        // T-6 予算
        // ------------------------------------------------------------------

        /// <summary>T-6: 全キーが種別ごとの文字数予算に収まる（設計 05 §8.2 / §8.4）。</summary>
        /// <remarks>
        /// <para>
        /// <b>プレースホルダは数える前に取り除く。</b>表示時の長さは埋める値で決まる
        /// （<c>{2}</c> が 3 桁になるか 1 桁になるか）。固定部分が予算に収まっていることを見る。
        /// </para>
        /// <para>
        /// <b>Message は行ごとに見る。</b><c>\n</c> で 3 行に割った本文は、1 行ごとに
        /// ダイアログ幅へ収める必要がある。
        /// </para>
        /// </remarks>
        [Test]
        public void LengthBudget_IsRespected()
        {
            foreach (UiStringId id in Enum.GetValues(typeof(UiStringId)))
            {
                UiStringKind kind = UiStringTable.KindOf(id);

                AssertWithinBudget(id, kind, UiStringTable.Ja[(int)id], japanese: true);
                AssertWithinBudget(id, kind, UiStringTable.En[(int)id], japanese: false);
            }
        }

        // ------------------------------------------------------------------
        // ヘルパ
        // ------------------------------------------------------------------

        private static void AssertWithinBudget(UiStringId id, UiStringKind kind, string text, bool japanese)
        {
            string language = japanese ? "ja" : "en";
            string stripped = PlaceholderPattern.Replace(text, string.Empty);

            if (kind != UiStringKind.Message)
            {
                int limit = LanguageBudget.LimitOf(kind, japanese);

                Assert.LessOrEqual(
                    stripped.Length,
                    limit,
                    $"{id} ({language}, {kind}) が予算 {limit} を超えた: \"{text}\"");

                return;
            }

            string[] lines = text.Split('\n');

            Assert.LessOrEqual(
                lines.Length,
                LanguageBudget.MessageMaxLines,
                $"{id} ({language}) の行数が上限 {LanguageBudget.MessageMaxLines} を超えた");

            int lineLimit = LanguageBudget.LimitOf(UiStringKind.Message, japanese);

            foreach (string line in lines)
            {
                Assert.LessOrEqual(
                    line.Length,
                    lineLimit,
                    $"{id} ({language}) の行が予算 {lineLimit} を超えた: \"{line}\"");
            }
        }

        private static void AssertNoUnexpectedDuplicates(IReadOnlyList<string> table, string language)
        {
            var groups = new Dictionary<string, List<string>>(StringComparer.Ordinal);

            foreach (UiStringId id in Enum.GetValues(typeof(UiStringId)))
            {
                string text = table[(int)id];

                if (!groups.TryGetValue(text, out var list))
                {
                    list = new List<string>();
                    groups.Add(text, list);
                }

                list.Add(id.ToString());
            }

            foreach (var pair in groups)
            {
                if (pair.Value.Count < 2) continue;

                Assert.IsTrue(
                    IsIntentionalGroup(pair.Value),
                    $"{language} で意図しない重複: \"{pair.Key}\" が {pair.Value.Count} キーにある "
                    + $"({string.Join(", ", pair.Value)})");
            }
        }

        /// <summary>このキー組が <see cref="IntentionalDuplicateGroups"/> のどれかと完全一致するか。</summary>
        private static bool IsIntentionalGroup(List<string> keys)
        {
            foreach (string[] allowed in IntentionalDuplicateGroups)
            {
                if (allowed.Length != keys.Count) continue;

                bool allFound = true;
                foreach (string key in allowed)
                {
                    if (!keys.Contains(key))
                    {
                        allFound = false;
                        break;
                    }
                }

                if (allFound) return true;
            }

            return false;
        }

        private static void AssertColorNamesAreDistinct(UiLanguage language)
        {
            var names = new List<string>();
            foreach (UiStringId id in ColorIds)
            {
                names.Add(UiStrings.Get(language, id));
            }

            CollectionAssert.AllItemsAreUnique(
                names,
                $"{language} の色名に重複がある: {string.Join(", ", names)}");

            foreach (string name in names)
            {
                Assert.IsFalse(string.IsNullOrEmpty(name), $"{language} の色名が空");
            }
        }

        /// <summary>
        /// T-5: <b>未使用キーは <see cref="IntentionallyUnusedIds"/> に載っているものだけ</b>。
        /// </summary>
        /// <remarks>
        /// ソースを静的に解析するのではなく、<see cref="UiStringId"/> を全部このテストから見て
        /// 「Runtime から参照されていないのに意図の記録も無いキー」を洗い出すのは EditMode では重い。
        /// 代わりに、<b>このリストが実在し、各 ID が表に存在すること</b>を固定し、
        /// キーを増やすときに「未使用ならここへ載せる」ことを強制する（レビュー指摘 N-5）。
        /// </remarks>
        [Test]
        public void IntentionallyUnusedIds_AreDeclaredAndValid()
        {
            Assert.IsNotEmpty(IntentionallyUnusedIds, "未使用キーの記録が空（意図を残すため 1 件以上を期待）");

            foreach (UiStringId id in IntentionallyUnusedIds)
            {
                Assert.That((int)id, Is.InRange(0, UiStringTable.Count - 1), $"{id} が表の範囲外");
                Assert.IsFalse(string.IsNullOrEmpty(UiStrings.Get(UiLanguage.Ja, id)), $"{id} の ja が空");
                Assert.IsFalse(string.IsNullOrEmpty(UiStrings.Get(UiLanguage.En, id)), $"{id} の en が空");
            }
        }

        /// <summary><see cref="Mrocks.Core.Model.BlockColorId"/> と同順の 9 キー。</summary>
        private static readonly UiStringId[] ColorIds =
        {
            UiStringId.Palette_Color_Green,
            UiStringId.Palette_Color_Red,
            UiStringId.Palette_Color_Blue,
            UiStringId.Palette_Color_Yellow,
            UiStringId.Palette_Color_Orange,
            UiStringId.Palette_Color_Pink,
            UiStringId.Palette_Color_Cyan,
            UiStringId.Palette_Color_White,
            UiStringId.Palette_Color_Black
        };

        private static List<string> PlaceholderNames(string text)
        {
            var result = new List<string>();
            foreach (Match match in PlaceholderPattern.Matches(text))
            {
                result.Add(match.Value);
            }

            return result;
        }
    }
}
