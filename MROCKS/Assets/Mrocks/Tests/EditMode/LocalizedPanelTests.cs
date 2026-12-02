namespace Mrocks.Tests.EditMode
{
    using System;
    using System.Collections.Generic;
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.UI;
    using Mrocks.App.Localization;
    using Mrocks.App.UI;
    using Mrocks.Core.Model;
    using Mrocks.Core.Session;
    using Mrocks.Core.Spec;
    using Mrocks.Core.Storage;

    /// <summary>
    /// 言語切替がパネルへ即時反映されること。設計 05 §7 / §9.2 の T-16 / T-17。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>何を固定するか:</b>
    /// </para>
    /// <list type="number">
    /// <item><description>
    /// <see cref="PanelView.ApplyLanguage"/> が <b>GameObject を 1 つも作らない</b>
    /// （<c>BuildUi</c> を再実行しない）。<c>Text</c> の数と <c>transform.childCount</c> が不変。
    /// </description></item>
    /// <item><description>代表的なラベルが <c>ja</c> → <c>en</c> で変わる（反映されている）。</description></item>
    /// <item><description>
    /// <see cref="ConfirmDialogView"/> は表示中の理由で <c>Show</c> を呼び直し、本文とボタン見出しが
    /// 新言語になる（設計 05 §7.4 / T-17）。
    /// </description></item>
    /// </list>
    /// <para>
    /// <b>なぜこれが重要か:</b><see cref="PanelView.EnsureBuilt"/> は <c>_built</c> ガードで
    /// <c>BuildUi</c> を 1 回しか呼ばない。再実行すると <c>UiFactory.Create*</c> が
    /// GameObject を二重に作り、<b>ボタンが二重に反応し、<c>Text</c> 参照が差し替わりリークする</b>
    /// （設計 05 §7.1）。この事故を数の不変で固定する。
    /// </para>
    /// <para>
    /// <b>EditMode の汚染対策:</b>全テストが <c>[SetUp]</c> で <see cref="UiStrings.Language"/> を
    /// <see cref="UiLanguage.En"/> に代入し、<c>[TearDown]</c> で戻す。
    /// <c>PlayerPrefs</c> は 1 度も触らない（設計 05 §4.2）。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Localization")]
    public sealed class LocalizedPanelTests
    {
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

                // パネルは OnDestroy で世界の資源を片付ける。EditMode では即時破棄
                // （PlayMode で走っても壊れないよう Application.isPlaying で分ける）。
                if (Application.isPlaying) UnityEngine.Object.Destroy(_roots[i]);
                else UnityEngine.Object.DestroyImmediate(_roots[i]);
            }

            _roots.Clear();
            UiStrings.Language = UiLanguage.En;
        }

        private T Create<T>(string name) where T : Component
        {
            var root = new GameObject(name);
            _roots.Add(root);
            return root.AddComponent<T>();
        }

        private static int TextCount(GameObject root)
            => root.GetComponentsInChildren<Text>(includeInactive: true).Length;

        private static int ChildCount(GameObject root)
            => CountChildren(root.transform);

        private static int CountChildren(Transform parent)
        {
            int total = parent.childCount;

            for (int i = 0; i < parent.childCount; i++)
            {
                total += CountChildren(parent.GetChild(i));
            }

            return total;
        }

        /// <summary>指定言語での文言（テストの期待値）。</summary>
        private static string InLanguage(UiLanguage language, UiStringId id)
            => UiStrings.Get(language, id);

        // ------------------------------------------------------------------
        // T-16: GameObject を増やさない
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>T-16: 言語切替で <c>Text</c> も GameObject も増えない。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>数の不変が「<c>BuildUi</c> を再実行していない」ことの証明になる。</b>
        /// 再実行すれば <c>Body</c> の子がもう一組でき、<c>Text</c> の数も <c>childCount</c> も増える。
        /// </para>
        /// <para>
        /// <b><see cref="StartupPanelView"/> には 1 件のワールドを渡す。</b>「空一覧」だと行が 0 本で
        /// 作り直しの経路を通らない。行を作っておくと、<see cref="StartupPanelView.OnApplyLanguage"/>
        /// が行を作り直しても<b>本数が変わらない</b>ことまで固定できる。
        /// </para>
        /// </remarks>
        [Test]
        public void LanguageSwitch_DoesNotAddTexts()
        {
            var startup = Create<StartupPanelView>("StartupLocalization");
            var palette = Create<BlockPalettePanelView>("PaletteLocalization");
            var tool = Create<ToolPanelView>("ToolLocalization");
            var dialog = Create<ConfirmDialogView>("DialogLocalization");

            // 各パネルを組み立てる（非アクティブ配置なので Awake が走らない。公開 API で促す）。
            startup.SetWorlds(new List<WorldSummary>
            {
                new WorldSummary("w-1", "World 1", "2026-11-28T17:30:00Z", 12)
            });
            Assert.Greater(palette.ModeToggleCount, 0, "パレットを組み立てる");
            Assert.IsNotNull(tool.GridToggle, "ツールパネルを組み立てる");
            dialog.Show(ConfirmReason.LeaveWorldEditing);

            var panels = new PanelView[] { startup, palette, tool, dialog };

            int[] textsBefore = new int[panels.Length];
            int[] childrenBefore = new int[panels.Length];
            int[] directChildrenBefore = new int[panels.Length];

            for (int i = 0; i < panels.Length; i++)
            {
                textsBefore[i] = TextCount(panels[i].gameObject);
                childrenBefore[i] = ChildCount(panels[i].gameObject);
                directChildrenBefore[i] = panels[i].transform.childCount;
                Assert.Greater(textsBefore[i], 0, $"{panels[i].GetType().Name}: 前提として Text がある");
            }

            Assert.AreEqual(1, startup.RowCount, "前提: 行が 1 本ある（作り直しの経路を通す）");

            UiStrings.Language = UiLanguage.Ja;
            for (int i = 0; i < panels.Length; i++) panels[i].ApplyLanguage();

            UiStrings.Language = UiLanguage.En;
            for (int i = 0; i < panels.Length; i++) panels[i].ApplyLanguage();

            for (int i = 0; i < panels.Length; i++)
            {
                string name = panels[i].GetType().Name;

                Assert.AreEqual(
                    textsBefore[i],
                    TextCount(panels[i].gameObject),
                    $"{name}: 言語切替で Text が増減した（BuildUi を再実行している）");
                Assert.AreEqual(
                    childrenBefore[i],
                    ChildCount(panels[i].gameObject),
                    $"{name}: 言語切替で GameObject が増減した（BuildUi を再実行している）");
                Assert.AreEqual(
                    directChildrenBefore[i],
                    panels[i].transform.childCount,
                    $"{name}: 言語切替で直下の子が増減した（受入条件 2 の transform.childCount）");
            }

            Assert.AreEqual(1, startup.RowCount, "行を作り直しても本数は変わらない");
        }

        /// <summary>T-16 の後半: 代表ラベルが実際に切り替わる（反映されている）。</summary>
        [Test]
        public void LanguageSwitch_ChangesVisibleLabels()
        {
            var palette = Create<BlockPalettePanelView>("PaletteLabels");
            Assert.Greater(palette.ModeToggleCount, 0, "パネルを組み立てる");

            Text header = FindText(palette.gameObject, "Header");
            Text alphaLabel = FindText(palette.gameObject, "AlphaLabel");

            Assert.IsNotNull(header);
            Assert.IsNotNull(alphaLabel);

            Assert.AreEqual(InLanguage(UiLanguage.En, UiStringId.Palette_Header), header.text);

            UiStrings.Language = UiLanguage.Ja;
            palette.ApplyLanguage();

            Assert.AreEqual(InLanguage(UiLanguage.Ja, UiStringId.Palette_Header), header.text);
            Assert.AreEqual(InLanguage(UiLanguage.Ja, UiStringId.Palette_AlphaLabel), alphaLabel.text);

            UiStrings.Language = UiLanguage.En;
            palette.ApplyLanguage();

            Assert.AreEqual(InLanguage(UiLanguage.En, UiStringId.Palette_Header), header.text);
        }

        /// <summary>ボタンのラベルも切り替わる（<c>CreateButton</c> の子 <c>Text</c> を登録している）。</summary>
        [Test]
        public void LanguageSwitch_ChangesButtonLabels()
        {
            var tool = Create<ToolPanelView>("ToolLabels");
            Assert.IsNotNull(tool.GridToggle, "パネルを組み立てる");

            Transform save = FindDeep(tool.gameObject.transform, "SaveButton");
            Assert.IsNotNull(save, "SaveButton が無い");

            Text saveLabel = save.GetComponentInChildren<Text>();
            Assert.IsNotNull(saveLabel);

            Assert.AreEqual(InLanguage(UiLanguage.En, UiStringId.Tool_Save), saveLabel.text);

            UiStrings.Language = UiLanguage.Ja;
            tool.ApplyLanguage();

            Assert.AreEqual(InLanguage(UiLanguage.Ja, UiStringId.Tool_Save), saveLabel.text);
        }

        /// <summary>
        /// 一覧の行（<c>Startup_RowSummary</c>）は <c>StartupPanelView.OnApplyLanguage</c> が作り直す。
        /// </summary>
        /// <remarks>
        /// 行の文言は <see cref="UiStrings.Format"/> の結果で、行ごとに値が違うので登録簿では追随できない。
        /// 行は元々毎回作り直す実装なので、作り直しても<b>行数は変わらない</b>ことを併せて固定する。
        /// </remarks>
        [Test]
        public void LanguageSwitch_RebuildsStartupRows()
        {
            var startup = Create<StartupPanelView>("StartupRows");
            var worlds = new List<WorldSummary>
            {
                new WorldSummary("w-1", "World 1", "2026-11-28T17:30:00Z", 12)
            };

            startup.SetWorlds(worlds);
            Assert.AreEqual(1, startup.RowCount, "前提: 1 行");

            UiStrings.Language = UiLanguage.Ja;
            startup.ApplyLanguage();

            Assert.AreEqual(1, startup.RowCount, "言語切替で行が増減しない");

            // 行の文言が ja で組み直されている（en の書式ではなく ja の書式）。
            Transform row = FindDeep(startup.gameObject.transform, "World_0");
            Assert.IsNotNull(row, "World_0 が無い");

            Text rowLabel = row.GetComponentInChildren<Text>();
            Assert.IsNotNull(rowLabel);
            Assert.AreEqual(StartupPanelView.FormatSummary(worlds[0]), rowLabel.text, "現在言語で組み直されている");
        }

        /// <summary>未保存バッジの文言も言語切替に追随する（表示中のみ）。</summary>
        [Test]
        public void LanguageSwitch_UpdatesDirtyBadge()
        {
            var tool = Create<ToolPanelView>("ToolDirtyBadge");
            Assert.IsNotNull(tool.GridToggle, "パネルを組み立てる");

            tool.SetDirty(true);

            Transform badge = FindDeep(tool.gameObject.transform, "DirtyBadge");
            Assert.IsNotNull(badge, "DirtyBadge が無い");

            Text label = badge.GetComponent<Text>();
            Assert.AreEqual(UiStrings.Get(UiStringId.Tool_DirtyBadge), label.text);

            UiStrings.Language = UiLanguage.Ja;
            tool.ApplyLanguage();

            Assert.AreEqual(UiStrings.Get(UiLanguage.Ja, UiStringId.Tool_DirtyBadge), label.text);
            Assert.IsTrue(badge.gameObject.activeSelf, "表示状態は変えない");
        }

        // ------------------------------------------------------------------
        // T-17: ConfirmDialog は理由ごとに出し直す
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>T-17: <c>Show(RestoreAutosave)</c> の状態で言語を変えると本文・主・副が新言語になる。</b>
        /// </summary>
        [Test]
        public void ConfirmDialog_ReappliesReason()
        {
            var dialog = Create<ConfirmDialogView>("DialogRestore");
            dialog.Show(ConfirmReason.RestoreAutosave);

            UiStrings.Language = UiLanguage.Ja;
            dialog.ApplyLanguage();

            Assert.AreEqual(InLanguage(UiLanguage.Ja, UiStringId.Dialog_RestoreAutosave_Message), dialog.MessageText);
            Assert.AreEqual(InLanguage(UiLanguage.Ja, UiStringId.Dialog_RestoreAutosave_Primary), dialog.PrimaryLabel);
            Assert.IsTrue(dialog.IsSecondaryVisible);

            Text secondaryLabel = dialog.SecondaryButton.GetComponentInChildren<Text>();
            Assert.AreEqual(
                InLanguage(UiLanguage.Ja, UiStringId.Dialog_RestoreAutosave_Secondary),
                secondaryLabel.text);

            UiStrings.Language = UiLanguage.En;
            dialog.ApplyLanguage();

            Assert.AreEqual(InLanguage(UiLanguage.En, UiStringId.Dialog_RestoreAutosave_Message), dialog.MessageText);
            Assert.AreEqual(InLanguage(UiLanguage.En, UiStringId.Dialog_RestoreAutosave_Primary), dialog.PrimaryLabel);
        }

        /// <summary>言語を変えても表示中の理由は保たれる（<c>Show</c> を呼び直すので <c>_reason</c> を見る）。</summary>
        [Test]
        public void ConfirmDialog_KeepsReasonAcrossLanguageSwitch()
        {
            var dialog = Create<ConfirmDialogView>("DialogReason");
            dialog.Show(ConfirmReason.AlignYaw);

            UiStrings.Language = UiLanguage.Ja;
            dialog.ApplyLanguage();

            Assert.AreEqual(ConfirmReason.AlignYaw, dialog.Reason);
            Assert.IsFalse(dialog.IsSecondaryVisible, "AlignYaw は 2 択のまま");
            Assert.AreEqual(InLanguage(UiLanguage.Ja, UiStringId.Dialog_AlignYaw_Primary), dialog.PrimaryLabel);
        }

        /// <summary>
        /// 副ボタンを出さない理由でも <c>Text</c> は非 null（<c>Dialog_Cancel</c> を返す。<c>ConfirmDialogTests</c> の前提）。
        /// </summary>
        [Test]
        public void ConfirmDialog_HiddenSecondary_StillHasText()
        {
            var dialog = Create<ConfirmDialogView>("DialogHiddenSecondary");
            dialog.Show(ConfirmReason.ResetOrigin);

            Text secondaryLabel = dialog.SecondaryButton.GetComponentInChildren<Text>();

            Assert.IsNotNull(secondaryLabel, "非表示でも Text は残す（null にしない）");
            Assert.AreEqual(
                UiStrings.Get(UiStringId.Dialog_Cancel),
                secondaryLabel.text,
                "表示されない副ラベルは Dialog_Cancel を指す（設計 05 §3.5）");
        }

        // ------------------------------------------------------------------
        // 色名（PaletteSpec.DisplayNameJa の置換先）
        // ------------------------------------------------------------------

        /// <summary>
        /// <see cref="UiStrings.GetColorName"/> が 9 色すべてで非空・相互に異なる（設計 05 §5 / §3.4.2）。
        /// </summary>
        /// <remarks>
        /// <b><c>PaletteSpec.DisplayNameJa</c> を削除した置換先の検証。</b>色名は UI 文言なので
        /// <see cref="UiStringTable"/> の <c>Palette_Color_*</c> が正典。両言語で
        /// 「空が無い」「重複が無い」を固定する（日本語の文字列そのものは assert しない）。
        /// </remarks>
        [Test]
        public void ColorNames_AreNonEmptyAndDistinctInBothLanguages()
        {
            foreach (UiLanguage language in new[] { UiLanguage.Ja, UiLanguage.En })
            {
                UiStrings.Language = language;

                var seen = new HashSet<string>(StringComparer.Ordinal);

                foreach (BlockColorId color in Enum.GetValues(typeof(BlockColorId)))
                {
                    string name = UiStrings.GetColorName(color);

                    Assert.IsFalse(string.IsNullOrEmpty(name), $"{language} / {color}: 色名が空");
                    Assert.IsTrue(seen.Add(name), $"{language} / {color}: 色名 '{name}' が重複");
                }

                Assert.AreEqual(BlockSpec.ColorCount, seen.Count, $"{language}: 色名は 9 種");
            }
        }

        /// <summary>言語切替でキャンセルの見出しも追随する（<c>Show</c> が代入する唯一の入口）。</summary>
        [Test]
        public void ConfirmDialog_CancelLabel_FollowsLanguage()
        {
            var dialog = Create<ConfirmDialogView>("DialogCancel");
            dialog.Show(ConfirmReason.LeaveWorldEditing);

            Text cancel = dialog.CancelButton.GetComponentInChildren<Text>();
            Assert.AreEqual(UiStrings.Get(UiStringId.Dialog_Cancel), cancel.text);

            UiStrings.Language = UiLanguage.Ja;
            dialog.ApplyLanguage();

            Assert.AreEqual(UiStrings.Get(UiLanguage.Ja, UiStringId.Dialog_Cancel), cancel.text);
        }

        /// <summary>
        /// <b>未構築のパネルへ <see cref="PanelView.ApplyLanguage"/> を呼んでも GameObject を作らない。</b>
        /// </summary>
        /// <remarks>
        /// <b>受入条件 2 の「増えない」を最も厳しい条件で固定する。</b>未構築で
        /// <c>EnsureBuilt</c> を呼ぶ実装だと、言語切替のたびにパネルが組み上がってしまう
        /// （<c>ApplyLanguage</c> が副作用で UI を作る）。ここでは<b>呼ぶ前後で子が 0 のまま</b>
        /// であることを見る。
        /// </remarks>
        [Test]
        public void ApplyLanguage_BeforeBuild_CreatesNothing()
        {
            var root = new GameObject("UnbuiltPanel");
            _roots.Add(root);
            var panel = root.AddComponent<ToolPanelView>();

            int childrenBefore = root.transform.childCount;
            Assert.AreEqual(0, childrenBefore, "前提: まだ組み立てていない");

            panel.ApplyLanguage();

            Assert.AreEqual(childrenBefore, root.transform.childCount, "未構築のパネルを組み立てない");
        }

        // ------------------------------------------------------------------
        // 補助
        // ------------------------------------------------------------------

        /// <summary>指定名の <see cref="Text"/> を探す（非アクティブも含む）。</summary>
        private static Text FindText(GameObject root, string name)
        {
            Transform found = FindDeep(root.transform, name);
            return found != null ? found.GetComponent<Text>() : null;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == name) return all[i];
            }

            return null;
        }
    }
}
