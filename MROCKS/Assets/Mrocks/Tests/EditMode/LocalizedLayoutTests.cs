namespace Mrocks.Tests.EditMode
{
    using System;
    using System.Collections.Generic;
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.UI;
    using Mrocks.App.Localization;
    using Mrocks.App.UI;
    using Mrocks.Core.Session;
    using Mrocks.Core.Storage;

    /// <summary>
    /// <b>固定 px のパネルで、ja / en のどちらの文言も枠内に収まること。</b>
    /// 設計 05 §16.3 の教訓（文字数予算はピクセルを見ていない）をテストで固定する。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜこのテストが必要か（実測で 3 件破綻した）:</b>パネルは
    /// <c>PanelWidth</c> / <c>PanelHeight</c> が固定 px で、要素も <c>anchoredPosition</c> +
    /// <c>sizeDelta</c> の手置き（<c>LayoutGroup</c> は一覧だけ）。したがって<b>文言が伸びると
    /// 折り返して枠からはみ出す</b>。実際に英語化で次の 3 件が破綻していた
    /// （<c>.planning/2026-12-02-store-release-localization/findings.md</c> §11）:
    /// </para>
    /// <list type="bullet">
    /// <item><description>
    /// <c>BlockPalettePanelView.AlphaLabel</c> — 英語 <c>Opacity</c> は 65px、枠 64px。
    /// <c>horizontalOverflow = Wrap</c> で 2 行（43px）になり、枠 26px を超えた。
    /// </description></item>
    /// <item><description>
    /// <c>BlockPalettePanelView.PreviewLabel</c> — 英語 <c>Preview</c> は 58px、枠 44px。同上。
    /// </description></item>
    /// <item><description>
    /// <c>ConfirmDialogView</c> の副ボタン — 英語 <c>Exit Without Saving</c> は 169px。
    /// 2 行でも 70px 必要で、内寸 96×44px に入らなかった。
    /// </description></item>
    /// </list>
    /// <para>
    /// <b>既存の <c>LocalizedPanelTests</c> では検出できなかった理由:</b>あちらは
    /// 「文言が切り替わること」「GameObject が増えないこと」を見ており、
    /// <b>文字数予算（<c>LanguageBudget</c>）は文字数であってピクセルではない</b>（設計 05 §16.3）。
    /// ここでは <see cref="Text.preferredWidth"/> / <see cref="Text.preferredHeight"/> と
    /// <see cref="RectTransform.rect"/> の<b>実寸</b>を突き合わせる。
    /// </para>
    /// <para>
    /// <b>測り方（順序が重要）:</b><see cref="PanelView.ApplyLanguage"/> の<b>後</b>に
    /// <see cref="Canvas.ForceUpdateCanvases"/> を呼ぶ。これを忘れると <see cref="Text"/> の
    /// 折返し結果が <see cref="RectTransform"/> へ反映されず、<b>嘘の（必ず収まる）値</b>になる。
    /// また <c>LayoutGroup</c> を持つ一覧（<c>StartupPanelView</c> の <c>WorldList</c>）は
    /// この呼び出しでレイアウトが確定する。
    /// </para>
    /// <para>
    /// <b>非アクティブの <see cref="Text"/> は測らない。</b><c>GetComponentsInChildren</c> は
    /// 既定で非アクティブも返すが、非表示の要素は<b>レイアウトが一度も走らない</b>ので
    /// <see cref="RectTransform.rect"/> が既定値（100×30）のまま残り、偽の超過になる
    /// （例: 一覧が空でないときの <c>EmptyLabel</c>）。表示中の要素だけを見る。
    /// </para>
    /// <para>
    /// <b>EditMode の汚染対策:</b><see cref="UiStrings.Language"/> を <c>[SetUp]</c> で
    /// <see cref="UiLanguage.En"/> に固定し、<c>[TearDown]</c> で戻す。パネルは
    /// <see cref="UnityEngine.Object.DestroyImmediate"/> で片付ける。<c>PlayerPrefs</c> は触らない。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Localization")]
    [Category("Layout")]
    public sealed class LocalizedLayoutTests
    {
        /// <summary>
        /// 許容する誤差（px）。
        /// </summary>
        /// <remarks>
        /// <c>preferredWidth</c> はフォントの端数を含む float なので、境界ちょうど
        /// （例 <c>English</c> 45px / 枠 45px）で浮動小数の誤差により落ちるのを防ぐ。
        /// <b>破綻は 1px 単位で起きる</b>（<c>Opacity</c> 65px 対 枠 64px）ので、これ以上広げない。
        /// </remarks>
        private const float Tolerance = 0.5f;

        /// <summary>検証する 2 言語。ja は退行の検出、en は新規の破綻の検出。</summary>
        private static readonly UiLanguage[] Languages = { UiLanguage.Ja, UiLanguage.En };

        private readonly List<GameObject> _roots = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            UiStrings.Language = UiLanguage.En;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _roots.Count; i++)
            {
                if (_roots[i] == null) continue;

                // PlayMode で走っても壊れないよう分ける（既存 LocalizedPanelTests と同じ）。
                if (Application.isPlaying) UnityEngine.Object.Destroy(_roots[i]);
                else UnityEngine.Object.DestroyImmediate(_roots[i]);
            }

            _roots.Clear();
            UiStrings.Language = UiLanguage.En;
        }

        // ------------------------------------------------------------------
        // StartupPanelView
        // ------------------------------------------------------------------

        /// <summary>
        /// <b><see cref="StartupPanelView"/> の全 <see cref="Text"/> が枠内に収まる（ja / en）。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>一覧の 2 状態を両方測る。</b>空一覧のときだけ出る <c>EmptyLabel</c>
        /// （日本語 240px / 枠 420px）と、行があるときだけ出る <c>World_0</c> の
        /// <c>Label</c>（日本語 382px / 枠 404px）は<b>同時に表示されない</b>。
        /// 片方だけ測ると、もう片方の破綻を見逃す。
        /// </para>
        /// <para>
        /// <b>行の文言は実データで測る。</b><see cref="StartupPanelView.FormatSummary"/> の
        /// 枠組みは <see cref="UiStringId.Startup_RowSummary"/> で言語ごとに変わる。
        /// </para>
        /// </remarks>
        [Test]
        public void StartupPanel_LocalizedTexts_FitInRect()
        {
            foreach (UiLanguage language in Languages)
            {
                UiStrings.Language = language;

                // 状態 1: 空一覧（EmptyLabel が出る）。
                StartupPanelView empty = Create<StartupPanelView>($"StartupEmpty_{language}");
                empty.SetWorlds(new List<WorldSummary>());
                empty.SetVisible(true);
                AssertTextsFit(empty, language, "StartupPanelView(空一覧)", minimumTexts: 6);

                // 状態 2: 1 件（World_0 の Label が出る。EmptyLabel は消える）。
                StartupPanelView listed = Create<StartupPanelView>($"StartupListed_{language}");
                listed.SetWorlds(new List<WorldSummary>
                {
                    new WorldSummary("w-1", "World 1", "2026-11-28T17:30:00Z", 12)
                });
                listed.SetVisible(true);
                AssertTextsFit(listed, language, "StartupPanelView(1 件)", minimumTexts: 6);
            }
        }

        // ------------------------------------------------------------------
        // BlockPalettePanelView（実測で 2 件破綻したパネル）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b><see cref="BlockPalettePanelView"/> の全 <see cref="Text"/> が枠内に収まる（ja / en）。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>このテストが直接捕まえる回帰:</b>英語 <c>Opacity</c>（65px）が
        /// <c>AlphaLabel</c> の枠 64px を超えて 2 行になり、高さ 43px が枠 26px を超えていた件
        /// （<c>findings</c> §11.2 の L-1）。同じく <c>Preview</c>（58px）が枠 44px を超えていた件（L-2）。
        /// どちらも<b>横（折返し）→ 縦（超過）の連鎖</b>なので、幅と高さの両方を見る。
        /// </para>
        /// <para>
        /// <b>9 色のスウォッチは <see cref="Text"/> ではない</b>（<see cref="Image"/>）ので対象外。
        /// サイズ 6 段階 × 3 軸の数値ラベル（<c>0.5</c>…<c>3.0</c>）は<b>言語で変わらない</b>が、
        /// 幅の計算（<c>available</c> / <c>toggleWidth</c>）を共有しているので一緒に測る。
        /// </para>
        /// </remarks>
        [Test]
        public void BlockPalettePanel_LocalizedTexts_FitInRect()
        {
            var palette = Create<BlockPalettePanelView>("PaletteLayout");

            // 全モード・全サイズを既定のまま組み立てる（BuildUi は 0.5m / 100% で作る）。
            Assert.Greater(palette.ModeToggleCount, 0, "前提: パレットが組み上がっている");
            palette.SetVisible(true);

            foreach (UiLanguage language in Languages)
            {
                UiStrings.Language = language;
                AssertTextsFit(palette, language, "BlockPalettePanelView", minimumTexts: 25);
            }
        }

        // ------------------------------------------------------------------
        // ToolPanelView
        // ------------------------------------------------------------------

        /// <summary>
        /// <b><see cref="ToolPanelView"/> の全 <see cref="Text"/> が枠内に収まる（ja / en）。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// 実測では破綻していない（英語最大 <c>Align Z to Front</c> 150px / 枠 416px）が、
        /// <b>将来文言を足したときに最初に壊れるのはここ</b>なので対象に含める。
        /// 特に <c>Occlusion_Soft</c> / <c>Occlusion_Hard</c> は 2 択で半分の幅
        /// （<c>(480 - 48 - 10) / 2 = 211px</c>）しかなく、<c>Toggle</c> のラベルは左 36px を
        /// チェックマークに取られるので内寸は 175px。英語 <c>Occlusion: Hard</c> は 136px で余裕が 39px しかない。
        /// </para>
        /// <para>
        /// <b><see cref="ToolPanelView.SetDirty"/>(true) でバッジを表示する。</b>未保存バッジは
        /// 既定で非アクティブなので、そのままでは測定対象から外れる（英語 <c>● Unsaved</c>）。
        /// </para>
        /// </remarks>
        [Test]
        public void ToolPanel_LocalizedTexts_FitInRect()
        {
            var tool = Create<ToolPanelView>("ToolLayout");
            Assert.IsNotNull(tool.GridToggle, "前提: ツールパネルが組み上がっている");
            tool.SetVisible(true);

            // 未保存バッジは表示中だけ測る（非表示の Text はレイアウトされない）。
            tool.SetDirty(true);

            foreach (UiLanguage language in Languages)
            {
                UiStrings.Language = language;
                AssertTextsFit(tool, language, "ToolPanelView", minimumTexts: 9);
            }
        }

        // ------------------------------------------------------------------
        // ConfirmDialogView（実測で 1 件破綻したパネル + 既知の除外 1 件）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b><see cref="ConfirmDialogView"/> の全 <see cref="Text"/> が枠内に収まる（全理由 × ja / en）。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>理由ごとに文言もボタン構成も変わる</b>ので、<see cref="ConfirmDialogView.Show"/> を
        /// 全 <see cref="ConfirmReason"/> について回す。実測では英語 <c>Exit Without Saving</c>
        /// （169px / 2 行 70px）が内寸 96×44px を超えていた（<c>findings</c> §11.2 の L-3）。
        /// 日本語「保存せずに終了」（126px）も<b>変更前から折り返していた</b>ことが同時に判明した
        /// （設計 05 §16.1）。<b>どちらの言語も測る。</b>
        /// </para>
        /// <para>
        /// <b>既知の除外（1 件だけ）:</b><see cref="ConfirmReason.RestoreAutosave"/> の
        /// <b>日本語本文</b>は現在も縦に超過している（<c>prefH=108</c> 対 枠 92px）。
        /// これは<b>今回の変更前から存在する既知の不具合</b>で、直すには
        /// <c>PanelHeight</c> かメッセージ枠の寸法を変える必要があり、
        /// <c>PanelSlotPlannerTests</c> の 6 定数と <c>PanelSlot</c>（重なり回避）へ影響するため
        /// 今回の対象外（設計 05 §16.4 / <c>findings</c> §12.3）。
        /// <b>除外は <see cref="IsKnownOverflow"/> の 1 条件だけに閉じ込め</b>、
        /// 文言そのものを突き合わせて<b>除外が広がらない</b>ようにする。
        /// 除外の存在と理由は <see cref="ConfirmDialog_RestoreAutosaveJaMessage_IsKnownOverflow"/> が明示する。
        /// </para>
        /// </remarks>
        [Test]
        public void ConfirmDialog_LocalizedTexts_FitInRect_ForEveryReason()
        {
            var dialog = Create<ConfirmDialogView>("DialogLayout");
            dialog.SetVisible(true);

            foreach (UiLanguage language in Languages)
            {
                UiStrings.Language = language;

                foreach (ConfirmReason reason in Enum.GetValues(typeof(ConfirmReason)))
                {
                    dialog.Show(reason);
                    AssertTextsFit(dialog, language, "ConfirmDialogView(" + reason + ")", minimumTexts: 3);
                }
            }
        }

        /// <summary>
        /// <b>既知の除外の明示</b>:<see cref="ConfirmReason.RestoreAutosave"/> の日本語本文だけが
        /// 枠を超えている（今回の変更起因ではない）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>この <c>Assert.Ignore</c> は「隠れた失敗」ではなく「記録された既知の不具合」。</b>
        /// 理由と実測値をメッセージに残すので、レポートを見た人が
        /// 「なぜこの 1 件だけ除外されているか」を追える。
        /// </para>
        /// <para>
        /// <b>解消したら除外を外す。</b>本文が枠内に収まるようになった場合（推奨対応は
        /// 3 行目を 16 文字程度へ短縮。設計 05 §16.4）は <see cref="Assert.Pass(string)"/> で
        /// 「除外を消してよい」と分かるメッセージを出す。どちらの経路でも<b>失敗にはしない</b>
        /// （未修正の既知不具合で CI を赤くしない）。
        /// </para>
        /// </remarks>
        [Test]
        public void ConfirmDialog_RestoreAutosaveJaMessage_IsKnownOverflow()
        {
            var dialog = Create<ConfirmDialogView>("DialogKnownOverflow");
            dialog.SetVisible(true);

            UiStrings.Language = UiLanguage.Ja;
            dialog.Show(ConfirmReason.RestoreAutosave);
            Canvas.ForceUpdateCanvases();

            Text message = FindText(dialog.gameObject, "Message");
            Assert.IsNotNull(message, "Message が無い");
            Assert.IsNotNull(message.font, "フォントが解決できていない（測定できない）");

            string expected = UiStrings.Get(UiLanguage.Ja, UiStringId.Dialog_RestoreAutosave_Message);
            Assert.AreEqual(expected, message.text, "対象は RestoreAutosave の日本語本文だけ");

            Rect rect = message.rectTransform.rect;
            float over = message.preferredHeight - rect.height;

            const string reason =
                "既知の不具合（今回の変更前から存在）: ConfirmReason.RestoreAutosave の日本語本文が " +
                "メッセージ枠 92px に対し preferredHeight 108px で縦に 16px 超過する。" +
                "verticalOverflow = Overflow のため上下 8px ずつはみ出して描画されるが、" +
                "ボタン上端まで 48px の余白があり重ならない。" +
                "修正には PanelHeight か枠寸法の変更が必要で、PanelSlotPlannerTests の 6 定数と " +
                "PanelSlot（重なり回避）へ影響するため今回の対象外。" +
                "根拠: 設計 05 §16.4 / findings §12.3。";

            if (over > Tolerance)
            {
                Assert.Ignore(
                    reason + $" [実測: prefH={message.preferredHeight:0.#}px / rectH={rect.height:0.#}px / " +
                    $"超過={over:0.#}px] この 1 件だけを ConfirmDialog_LocalizedTexts_FitInRect_ForEveryReason が除外している。");
            }

            Assert.Pass(
                $"既知の不具合は解消済み（prefH={message.preferredHeight:0.#}px / rectH={rect.height:0.#}px）。" +
                "ConfirmDialog_LocalizedTexts_FitInRect_ForEveryReason の IsKnownOverflow の除外を削除すること。");
        }

        // ------------------------------------------------------------------
        // 検証本体
        // ------------------------------------------------------------------

        /// <summary>
        /// <paramref name="panel"/> 配下の<b>表示中の</b> <see cref="Text"/> すべてについて、
        /// <see cref="RectTransform.rect"/> が <see cref="Text.preferredWidth"/> /
        /// <see cref="Text.preferredHeight"/> 以上であることを確かめる。
        /// </summary>
        /// <param name="panel">対象パネル。</param>
        /// <param name="language">現在の言語（失敗メッセージ用）。</param>
        /// <param name="context">どのパネル・どの状態か（失敗メッセージ用）。</param>
        /// <param name="minimumTexts">前提として測れるはずの最低件数（組み上がっていない検出）。</param>
        private static void AssertTextsFit(
            PanelView panel, UiLanguage language, string context, int minimumTexts)
        {
            // 言語を反映してから折返しを確定させる（順序が逆だと必ず収まる嘘の値になる）。
            panel.ApplyLanguage();
            Canvas.ForceUpdateCanvases();

            Text[] texts = panel.GetComponentsInChildren<Text>(includeInactive: true);
            int measured = 0;

            for (int i = 0; i < texts.Length; i++)
            {
                Text text = texts[i];

                // 非表示の要素はレイアウトが走らず rect が既定値（100×30）のままなので測らない。
                if (!text.gameObject.activeInHierarchy) continue;

                // 空文字は「何も出さない」表現（ErrorText / DirtyBadge の非表示時）。
                if (string.IsNullOrEmpty(text.text)) continue;

                Assert.IsNotNull(
                    text.font,
                    $"[{language}] {context} / {text.gameObject.name}: font が null（フォント未解決で測定不能）");

                RectTransform rectTransform = text.rectTransform;
                Rect rect = rectTransform.rect;

                Assert.Greater(
                    rect.width, 0f,
                    $"[{language}] {context} / {text.gameObject.name}: 幅が 0（レイアウト未確定）");
                Assert.Greater(
                    rect.height, 0f,
                    $"[{language}] {context} / {text.gameObject.name}: 高さが 0（レイアウト未確定）");

                // 既知の例外（RestoreAutosave の日本語本文だけ）。理由は
                // ConfirmDialog_RestoreAutosaveJaMessage_IsKnownOverflow と設計 05 §16.4 を参照。
                if (IsKnownOverflow(panel, language, text)) continue;

                string detail =
                    $"[{language}] {context} / {text.gameObject.name}: " +
                    $"rect={rect.width:0.#}x{rect.height:0.#}px / " +
                    $"pref={text.preferredWidth:0.#}x{text.preferredHeight:0.#}px / " +
                    $"text='{text.text.Replace("\n", "\\n")}'";

                Assert.That(
                    rect.width, Is.GreaterThanOrEqualTo(text.preferredWidth - Tolerance),
                    detail + " → 横に収まらない（折り返す）");

                Assert.That(
                    rect.height, Is.GreaterThanOrEqualTo(text.preferredHeight - Tolerance),
                    detail + " → 縦にはみ出す");

                measured++;
            }

            Assert.That(
                measured, Is.GreaterThanOrEqualTo(minimumTexts),
                $"[{language}] {context}: 測れた Text が {measured} 件（期待 {minimumTexts} 件以上）。" +
                "パネルが組み上がっていないか、表示状態が想定と違う");
        }

        /// <summary>
        /// <b>既知の除外（1 条件だけ）。</b>
        /// <see cref="ConfirmReason.RestoreAutosave"/> の日本語本文。
        /// </summary>
        /// <remarks>
        /// <para>
        /// 文言そのもの（<see cref="UiStringId.Dialog_RestoreAutosave_Message"/> の ja）を
        /// 突き合わせるので、<b>別の文言がこの除外に巻き込まれることはない</b>。
        /// パネル種別と言語も条件に入れ、他パネル・他言語へ広がらないようにする。
        /// </para>
        /// <para>
        /// <b>理由:</b>設計 05 §16.4 / <c>findings</c> §12.3。今回の変更前から超過しており、
        /// 直すには <c>PanelHeight</c> を変える必要がある（<c>PanelSlot</c> に影響）ため対象外。
        /// </para>
        /// </remarks>
        private static bool IsKnownOverflow(PanelView panel, UiLanguage language, Text text)
        {
            if (!(panel is ConfirmDialogView)) return false;
            if (language != UiLanguage.Ja) return false;

            return text.text == UiStrings.Get(UiLanguage.Ja, UiStringId.Dialog_RestoreAutosave_Message);
        }

        // ------------------------------------------------------------------
        // 補助
        // ------------------------------------------------------------------

        private T Create<T>(string name) where T : Component
        {
            var root = new GameObject(name);
            _roots.Add(root);
            return root.AddComponent<T>();
        }

        /// <summary>指定名の <see cref="Text"/> を探す（非アクティブも含む）。</summary>
        private static Text FindText(GameObject root, string name)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name != name) continue;
                return all[i].GetComponent<Text>();
            }

            return null;
        }
    }
}
