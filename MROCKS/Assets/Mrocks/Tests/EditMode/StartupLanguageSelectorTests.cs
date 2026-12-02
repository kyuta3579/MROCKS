namespace Mrocks.Tests.EditMode
{
    using System.Collections.Generic;
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.UI;
    using Mrocks.App.Localization;
    using Mrocks.App.UI;
    using Mrocks.Core.Storage;

    /// <summary>
    /// 起動パネルの言語セレクタ（設計 05 §7.6 / §7.3）。T3 の受入条件 1〜4 を固定する。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>何を固定するか:</b>
    /// </para>
    /// <list type="number">
    /// <item><description>
    /// 「日本語」/「English」の 2 ボタンが存在し、押すと <see cref="StartupPanelView.LanguageRequested"/> が
    /// <b>1 回だけ</b>発火する（受入条件 2）。
    /// </description></item>
    /// <item><description>
    /// <see cref="StartupPanelView.SetLanguageSelection"/> が枠の色を切り替え、
    /// <b>イベントを出さない</b>（受入条件 3）。
    /// </description></item>
    /// <item><description>
    /// パネル寸法が不変（480×420）。<c>PanelSlotPlannerTests</c> の
    /// <c>StartupWidth = 0.672</c> / <c>StartupHeight = 0.588</c> を壊さない（受入条件 4）。
    /// </description></item>
    /// <item><description>
    /// 言語ボタンが既存ボタン（新規作成 / 終了）と<b>重ならない</b>。
    /// </description></item>
    /// </list>
    /// <para>
    /// <b>なぜ <see cref="StartupPanelView"/> を直接組み立てるか:</b><c>AppRoot</c> はシーン依存で、
    /// EditMode では組み立てられない（<c>AttachToScene</c> が要る）。View の契約（イベントと色）と
    /// <see cref="UiLanguageService"/> の契約を別々に固定すれば、配線の正しさは
    /// <c>grep</c> と PlayMode で確認できる。
    /// </para>
    /// <para>
    /// <b><c>PlayerPrefs</c> は 1 度も触らない。</b><see cref="StartupPanelView"/> は言語を保存しないので
    /// ここでも不要（保存は <see cref="UiLanguageService"/> の責務。<c>UiLanguageServiceTests</c> が固定済み）。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Localization")]
    public sealed class StartupLanguageSelectorTests
    {
        /// <summary>パネル幅（設計 03 §3.2）。<c>PanelSlotPlannerTests</c> の <c>StartupWidth</c> の元。</summary>
        private const float ExpectedPanelWidth = 480f;

        /// <summary>パネル高さ（設計 03 §3.2）。<c>PanelSlotPlannerTests</c> の <c>StartupHeight</c> の元。</summary>
        private const float ExpectedPanelHeight = 420f;

        private readonly List<GameObject> _roots = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            // PanelView は UiStrings を読んで組むので、テストの期待値も英語に固定する
            // （端末言語に依存させない。LocalizedPanelTests と同じ流儀）。
            UiStrings.Language = UiLanguage.En;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _roots.Count; i++)
            {
                if (_roots[i] == null) continue;

                if (Application.isPlaying) Object.Destroy(_roots[i]);
                else Object.DestroyImmediate(_roots[i]);
            }

            _roots.Clear();
            UiStrings.Language = UiLanguage.En;
        }

        private StartupPanelView CreatePanel(string name = "StartupLanguage")
        {
            var root = new GameObject(name);
            _roots.Add(root);
            return root.AddComponent<StartupPanelView>();
        }

        // ------------------------------------------------------------------
        // 受入条件 1 / 2: 2 ボタンと 1 回だけの発火
        // ------------------------------------------------------------------

        /// <summary>言語ボタンが 2 つ存在し、ラベルが翻訳されない定数と一致する。</summary>
        /// <remarks>
        /// <b>ラベルを <see cref="UiStrings"/> に載せない理由:</b>言語名はその言語自身で書く
        /// （設計 05 §7.6 / §12 K5）。翻訳表を引いていたら、英語表示で「日本語」が
        /// <c>Japanese</c> に化ける。ここでは両言語で同じラベルであることを固定する。
        /// </remarks>
        [Test]
        public void LanguageButtons_Exist_WithUntranslatedLabels()
        {
            var panel = CreatePanel();
            panel.SetWorlds(new List<WorldSummary>());

            Assert.IsNotNull(panel.LanguageJaButton, "「日本語」ボタンが無い");
            Assert.IsNotNull(panel.LanguageEnButton, "「English」ボタンが無い");
            Assert.AreNotSame(panel.LanguageJaButton, panel.LanguageEnButton, "2 つは別のボタン");

            Assert.AreEqual("日本語", StartupPanelView.LanguageLabelJa);
            Assert.AreEqual("English", StartupPanelView.LanguageLabelEn);

            foreach (UiLanguage language in new[] { UiLanguage.En, UiLanguage.Ja })
            {
                UiStrings.Language = language;
                panel.ApplyLanguage();

                Assert.AreEqual(
                    StartupPanelView.LanguageLabelJa,
                    panel.LanguageJaButton.GetComponentInChildren<Text>().text,
                    $"{language}: 「日本語」ボタンのラベルは翻訳しない");
                Assert.AreEqual(
                    StartupPanelView.LanguageLabelEn,
                    panel.LanguageEnButton.GetComponentInChildren<Text>().text,
                    $"{language}: 「English」ボタンのラベルは翻訳しない");
            }
        }

        /// <summary>
        /// <b>受入条件 2: 押すと <see cref="StartupPanelView.LanguageRequested"/> が 1 回だけ発火する。</b>
        /// </summary>
        /// <remarks>
        /// <b><c>onClick.Invoke()</c> を使う理由:</b>実機のポーク / レイは最終的に <c>onClick</c> を呼ぶ。
        /// ここで見たいのは「リスナーが 1 本だけ登録されていること」なので、ボタンの入口を直接叩く。
        /// 2 回発火すると <c>AppRoot</c> の <c>SetLanguage</c> が 2 回走り、保存も 2 回になる。
        /// </remarks>
        [Test]
        public void LanguageButtons_RaiseRequest_Once()
        {
            var panel = CreatePanel();
            panel.SetWorlds(new List<WorldSummary>());

            var received = new List<UiLanguage>();
            panel.LanguageRequested += received.Add;

            panel.LanguageJaButton.onClick.Invoke();
            CollectionAssert.AreEqual(
                new[] { UiLanguage.Ja }, received, "「日本語」で 1 回だけ Ja が飛ぶ");

            received.Clear();
            panel.LanguageEnButton.onClick.Invoke();
            CollectionAssert.AreEqual(
                new[] { UiLanguage.En }, received, "「English」で 1 回だけ En が飛ぶ");

            received.Clear();
            panel.LanguageJaButton.onClick.Invoke();
            panel.LanguageEnButton.onClick.Invoke();
            CollectionAssert.AreEqual(
                new[] { UiLanguage.Ja, UiLanguage.En }, received,
                "交互に押すと押した順に 1 回ずつ飛ぶ（リスナーの二重登録が無い）");
        }

        /// <summary>
        /// 組み立ては 1 回だけ（<c>Language_Ja</c> / <c>Language_En</c> が二重にできない）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>数で固定する理由:</b><see cref="PanelView.EnsureBuilt"/> の <c>_built</c> ガードが
        /// 壊れると <c>BuildUi</c> が再実行され、言語ボタンと <c>onClick</c> リスナーが積み上がる。
        /// 色や文言は「最後の 1 本」しか見えないので、色の assert だけでは見逃すことがある。
        /// </para>
        /// <para>
        /// <b>ランタイムリスナー数を数えない理由:</b><c>UnityEvent</c> は登録数を公開しない。
        /// 二重登録は「押下 1 回で 2 回発火する」として
        /// <see cref="LanguageButtons_RaiseRequest_Once"/> が捕まえる。ここでは
        /// <b>そもそも組み立てが 1 回だけ</b>であることを GameObject の名前で固定する。
        /// </para>
        /// </remarks>
        [Test]
        public void LanguageButtons_AreBuiltOnlyOnce()
        {
            var panel = CreatePanel();
            panel.SetWorlds(new List<WorldSummary>());

            // 公開 API を何度呼んでも組み立ては 1 回だけ（ApplyLanguage と同じ不変条件）。
            panel.ApplyLanguage();
            panel.SetWorlds(new List<WorldSummary>());
            panel.SetLanguageSelection(UiLanguage.Ja);
            panel.ApplyLanguage();

            Assert.AreEqual(1, CountNamed(panel, "Language_Ja"), "「日本語」ボタンが二重にできている");
            Assert.AreEqual(1, CountNamed(panel, "Language_En"), "「English」ボタンが二重にできている");
        }

        // ------------------------------------------------------------------
        // 受入条件 3: 選択枠とイベントを出さないこと
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>受入条件 3: <see cref="StartupPanelView.SetLanguageSelection"/> が枠の色を切り替える。</b>
        /// </summary>
        /// <remarks>
        /// 選択中は <see cref="UiFactory.SelectedColor"/>、そうでない側は
        /// <see cref="UiFactory.ButtonColor"/>（<c>BlockPalettePanelView</c> のスウォッチと同じ流儀）。
        /// </remarks>
        [Test]
        public void SetLanguageSelection_ColorsTheSelectedButton()
        {
            var panel = CreatePanel();
            panel.SetWorlds(new List<WorldSummary>());

            panel.SetLanguageSelection(UiLanguage.Ja);

            Assert.AreEqual(UiFactory.SelectedColor, panel.LanguageJaButton.image.color, "Ja が選択色");
            Assert.AreEqual(UiFactory.ButtonColor, panel.LanguageEnButton.image.color, "En は通常色");
            Assert.AreEqual(UiLanguage.Ja, panel.SelectedLanguage);

            panel.SetLanguageSelection(UiLanguage.En);

            Assert.AreEqual(UiFactory.ButtonColor, panel.LanguageJaButton.image.color, "Ja は通常色");
            Assert.AreEqual(UiFactory.SelectedColor, panel.LanguageEnButton.image.color, "En が選択色");
            Assert.AreEqual(UiLanguage.En, panel.SelectedLanguage);
        }

        /// <summary>
        /// <b>受入条件 3: <see cref="StartupPanelView.SetLanguageSelection"/> はイベントを出さない。</b>
        /// </summary>
        /// <remarks>
        /// <b>無限ループの遮断。</b>出してしまうと「<c>AppRoot</c> が反映 → View が通知 →
        /// <c>AppRoot</c> が <c>SetLanguage</c> → 反映…」になる（<c>SetOcclusionMode</c> と同じ理由）。
        /// </remarks>
        [Test]
        public void SetLanguageSelection_DoesNotRaiseEvent()
        {
            var panel = CreatePanel();
            panel.SetWorlds(new List<WorldSummary>());

            int count = 0;
            panel.LanguageRequested += _ => count++;

            panel.SetLanguageSelection(UiLanguage.Ja);
            panel.SetLanguageSelection(UiLanguage.En);
            panel.SetLanguageSelection(UiLanguage.Ja);

            Assert.AreEqual(0, count, "SetLanguageSelection は LanguageRequested を発火しない");
        }

        /// <summary>
        /// <b>未構築のパネルへ <see cref="StartupPanelView.SetLanguageSelection"/> を呼んでも組み立てない。</b>
        /// </summary>
        /// <remarks>
        /// <see cref="PanelView.ApplyLanguage"/> と同じ不変条件（言語の反映経路が副作用で UI を作らない）。
        /// 選択は内部に残り、次の <c>BuildUi</c> が反映する。
        /// </remarks>
        [Test]
        public void SetLanguageSelection_BeforeBuild_CreatesNothing()
        {
            var panel = CreatePanel("UnbuiltStartupLanguage");

            int childrenBefore = panel.transform.childCount;
            Assert.AreEqual(0, childrenBefore, "前提: まだ組み立てていない");

            panel.SetLanguageSelection(UiLanguage.Ja);

            Assert.AreEqual(childrenBefore, panel.transform.childCount, "未構築のパネルを組み立てない");
            Assert.AreEqual(UiLanguage.Ja, panel.SelectedLanguage, "選択は保持する");
        }

        /// <summary>組み立て後も選択枠は保たれる（<c>BuildUi</c> が上書きしない）。</summary>
        [Test]
        public void LanguageSelection_SurvivesBuild()
        {
            var panel = CreatePanel();
            panel.SetLanguageSelection(UiLanguage.Ja);

            // ここで初めて組み立てる（SetLanguageSelection は組まない）。
            panel.SetWorlds(new List<WorldSummary>());

            Assert.AreEqual(UiLanguage.Ja, panel.SelectedLanguage);
            Assert.AreEqual(UiFactory.SelectedColor, panel.LanguageJaButton.image.color, "Ja が選択色のまま");
            Assert.AreEqual(UiFactory.ButtonColor, panel.LanguageEnButton.image.color, "En は通常色のまま");
        }

        // ------------------------------------------------------------------
        // 受入条件 4: 寸法と配置
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>受入条件 4: パネル寸法を変えない。</b>
        /// </summary>
        /// <remarks>
        /// <b>480×420 は <c>PanelSlotPlannerTests</c> の <c>StartupWidth = 0.672f</c> /
        /// <c>StartupHeight = 0.588f</c> の前提。</b>ここが動くとパネルの重なり回避
        /// （<c>PanelSlot</c> の視角矩形）が全体的に狂う。
        /// </remarks>
        [Test]
        public void PanelSize_IsUnchanged()
        {
            Assert.AreEqual(ExpectedPanelWidth, StartupPanelView.PanelWidth);
            Assert.AreEqual(ExpectedPanelHeight, StartupPanelView.PanelHeight);

            var panel = CreatePanel();
            panel.SetWorlds(new List<WorldSummary>());

            // 実際に組み上がった CanvasRoot の寸法でも確かめる（定数だけ書き換わる事故の検出）。
            Assert.AreEqual(0.672f, panel.WorldWidthMeters, 0.0005f, "480px × 0.0014");
            Assert.AreEqual(0.588f, panel.WorldHeightMeters, 0.0005f, "420px × 0.0014");
        }

        /// <summary>
        /// <b>言語ボタンが既存のボタンと重ならない。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// 言語ボタンは右上（<c>top = 10, height = 26</c>）。既存の「新規にワールドを作成」は
        /// <c>top = 60</c> から始まるので、縦には重ならない。
        /// タイトル（<c>top = 8, height = 44</c>）とは<b>縦に重なる</b>のが設計どおりで、
        /// 横に分ける（タイトルは中央寄せで右端 x = 76px、言語ボタンは右端 x = 170px まで）。
        /// ここでは<b>矩形の交差</b>で確かめる。
        /// </para>
        /// <para>
        /// <b>比較は <c>Body</c> ローカルの px で行う。</b>このパネルはスケール 0.0014 なので、
        /// ワールド座標で比べても比は同じだが、境界の意図（何 px 空けるか）が読めない。
        /// </para>
        /// </remarks>
        [Test]
        public void LanguageButtons_DoNotOverlapExistingButtons()
        {
            var panel = CreatePanel();
            panel.SetWorlds(new List<WorldSummary>());

            RectTransform body = FindBody(panel);

            Rect ja = LocalRect(panel.LanguageJaButton, body);
            Rect en = LocalRect(panel.LanguageEnButton, body);

            // 2 つの言語ボタンは互いに重ならない（6px 空ける）。
            Assert.IsFalse(ja.Overlaps(en), $"「日本語」と「English」が重なる: {ja} / {en}");
            Assert.AreEqual(6f, en.xMin - ja.xMax, 0.01f, "間隔は 6px（設計 05 §7.6）");

            // 右上にあり、パネルの外へ出ない。
            Assert.AreEqual(480f / 2f - 12f, en.xMax, 0.01f, "「English」の右端は右マージン 12px");
            Assert.AreEqual(52f, ja.width, 0.01f, "幅は 52px");
            Assert.AreEqual(26f, ja.height, 0.01f, "高さは 26px");
            Assert.AreEqual(420f / 2f - 10f, ja.yMax, 0.01f, "上端は top = 10px");

            // 既存ボタン（新規作成 / 終了）とは縦に離れている。
            Button quit = FindButton(panel, "QuitButton");
            Assert.IsNotNull(panel.NewWorldButton, "NewWorldButton が無い");
            Assert.IsNotNull(quit, "QuitButton が無い");

            Rect newWorld = LocalRect(panel.NewWorldButton, body);
            Rect quitRect = LocalRect(quit, body);

            Assert.IsFalse(ja.Overlaps(newWorld), $"「日本語」が新規作成ボタンと重なる: {ja} / {newWorld}");
            Assert.IsFalse(en.Overlaps(newWorld), $"「English」が新規作成ボタンと重なる: {en} / {newWorld}");
            Assert.IsFalse(ja.Overlaps(quitRect), $"「日本語」が終了ボタンと重なる: {ja} / {quitRect}");
            Assert.IsFalse(en.Overlaps(quitRect), $"「English」が終了ボタンと重なる: {en} / {quitRect}");

            Assert.Greater(ja.yMin, newWorld.yMax, "言語ボタンは新規作成より上（y は上向き）");
        }

        /// <summary>言語ボタンのラベルがボタン内で折り返さない（52px に収まる）。</summary>
        /// <remarks>
        /// <b>13pt を選んだ根拠を固定する。</b>実測（<c>Hiragino Sans</c>）で
        /// <c>English</c> は 45px、<c>日本語</c> は 39px。既定の内側（左右 8px = 36px）では
        /// 折り返すため、この 2 ボタンだけ内側を詰めている。折り返すと 26px の高さから
        /// 文字がはみ出し、隣のボタンに重なる。
        /// </remarks>
        [Test]
        public void LanguageButtonLabels_FitInOneLine()
        {
            var panel = CreatePanel();
            panel.SetWorlds(new List<WorldSummary>());

            AssertLabelsFit(panel.LanguageJaButton, "日本語");
            AssertLabelsFit(panel.LanguageEnButton, "English");
        }

        // ------------------------------------------------------------------
        // 補助
        // ------------------------------------------------------------------

        private static void AssertLabelsFit(Button button, string expected)
        {
            Assert.IsNotNull(button, $"ボタン（{expected}）が無い");

            Text label = button.GetComponentInChildren<Text>();
            Assert.IsNotNull(label, $"{expected}: ラベルが無い");
            Assert.AreEqual(expected, label.text);
            Assert.IsNotNull(label.font, $"{expected}: font が null");

            // preferredWidth は折り返し前の 1 行幅。ラベルの内側（ボタン幅 - 左右の内側）に収まること。
            RectTransform labelRect = label.rectTransform;
            float innerWidth = labelRect.rect.width;

            Assert.Greater(innerWidth, 0f, $"{expected}: ラベルの幅が 0（レイアウト未確定）");
            Assert.LessOrEqual(
                label.preferredWidth, innerWidth,
                $"{expected}: 1 行幅 {label.preferredWidth}px が内側 {innerWidth}px を超える（折り返す）");
        }

        /// <summary>ボタンの <c>Body</c> ローカル矩形（px）。</summary>
        /// <remarks>
        /// <b>4 隅を変換して min/max を取る理由:</b><see cref="RectTransform.rect"/> は
        /// ピボット基準のローカル矩形なので、<c>position</c>（＝ピボット位置）から中心を
        /// 計算すると、ピボットが中央でない要素（このパネルの左下以外は <c>PlaceTop</c> が
        /// ピボット <c>(0.5, 1)</c>、言語ボタンが <c>(1, 1)</c>）で 26px ずれる。
        /// </remarks>
        private static Rect LocalRect(Button button, RectTransform body)
        {
            Assert.IsNotNull(button, "ボタンが null");

            var rect = button.GetComponent<RectTransform>();
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);

            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);

            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 local = body.InverseTransformPoint(corners[i]);
                min = Vector2.Min(min, local);
                max = Vector2.Max(max, local);
            }

            return new Rect(min.x, min.y, max.x - min.x, max.y - min.y);
        }

        /// <summary>パネルの <c>Body</c>（パネル寸法いっぱいの領域）。</summary>
        private static RectTransform FindBody(StartupPanelView panel)
        {
            Transform[] all = panel.GetComponentsInChildren<Transform>(includeInactive: true);

            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == "Body") return all[i] as RectTransform;
            }

            Assert.Fail("Body が見つからない（PanelView.PrepareCanvas の構造が変わった）");
            return null;
        }

        private static int CountNamed(StartupPanelView panel, string name)
        {
            Transform[] all = panel.GetComponentsInChildren<Transform>(includeInactive: true);

            int count = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == name) count++;
            }

            return count;
        }

        private static Button FindButton(StartupPanelView panel, string name)
        {
            Transform[] all = panel.GetComponentsInChildren<Transform>(includeInactive: true);

            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name != name) continue;
                return all[i].GetComponent<Button>();
            }

            return null;
        }
    }
}
