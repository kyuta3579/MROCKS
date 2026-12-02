namespace Mrocks.App.UI
{
    using System;
    using System.Collections.Generic;
    using UnityEngine;
    using UnityEngine.UI;
    using Mrocks.App.Localization;
    using Mrocks.Core.Storage;

    /// <summary>
    /// 起動ウィンドウ（新規作成 / 保存済みを読み込む / 終了）。設計 03 §3.5。
    /// </summary>
    /// <remarks>
    /// <para>構成（設計 03 §3.5）:</para>
    /// <code>
    /// 480x420 px
    /// ├── Title "MROCKS"
    /// ├── "新規にワールドを作成"  [Button]
    /// ├── "保存済みのワールドを読み込む"  [Section]
    /// │   └── ScrollRect > 一覧（WorldSummary ごとに Button）
    /// ├── "終了"  [Button]
    /// └── ErrorText （パネル内。StatusBanner とは別）
    /// </code>
    /// <para>
    /// <b>一覧は <see cref="SetWorlds"/> で作り直す。</b>ワールド数は可変なので、
    /// 行の Button を毎回生成し直す（古い行は <see cref="UnityEngine.Object.Destroy"/>）。
    /// 一覧が空のときは <c>新規作成</c> を強調し、「保存済みのワールドはありません」と出す。
    /// </para>
    /// <para>
    /// <b>この View は状態を持たない。</b>押下は <see cref="Func{TResult}"/> / <see cref="Action"/> で
    /// 外へ投げ、判断は <c>AppRoot</c>（ひいては <c>AppStateMachine</c>）が行う。
    /// </para>
    /// <para>
    /// <b>文言は <see cref="UiStrings"/> 経由（設計 05 §7.2）。</b>固定の見出し・ボタンは
    /// <see cref="PanelView.BindText(Text, UiStringId)"/> で登録し、一覧の行は
    /// <see cref="UiStrings.Format(UiStringId, object[])"/> で組む。言語を切り替えたら
    /// <see cref="PanelView.ApplyLanguage"/> が登録簿を引き直し、<see cref="OnApplyLanguage"/> が
    /// 行を作り直す（<b><c>BuildUi</c> は再実行しない</b>）。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class StartupPanelView : PanelView
    {
        /// <summary>パネルの幅（px）。設計 03 §3.2。</summary>
        public const float PanelWidth = 480f;

        /// <summary>パネルの高さ（px）。設計 03 §3.2。</summary>
        public const float PanelHeight = 420f;

        /// <summary>1.5m 先に置くので 1px = 1.4mm（480px × 1.4mm = 0.67m 幅、視角 25°）。</summary>
        protected override float PanelScale => 0.0014f;

        /// <summary>「日本語」ボタンのラベル。<b>翻訳しない</b>（言語名はその言語自身で書く）。設計 05 §7.6 / §12 K5。</summary>
        public const string LanguageLabelJa = "日本語";

        /// <summary>「English」ボタンのラベル。<b>翻訳しない</b>（<see cref="LanguageLabelJa"/> と同じ理由）。</summary>
        public const string LanguageLabelEn = "English";

        /// <summary>言語ボタンの幅（px）。設計 05 §7.6。</summary>
        /// <remarks>
        /// <b>52 + 6 + 52 = 110px に収める。</b>タイトルは <c>TextAlignment.MiddleCenter</c> で、
        /// 34pt の <c>MROCKS</c> の実測幅は <b>151px</b>（<c>Text.preferredWidth</c> /
        /// フォント <c>Hiragino Sans</c>）。文字の右端はパネル中心から約 76px なので、
        /// 右マージン 12px を除いた <c>240 - 76 - 12 = 152px</c> が空く。110px は収まり、
        /// 「日本語」ボタンの左端 118px とタイトルの文字右端 76px の間に 42px の余白が残る。
        /// </remarks>
        private const float LanguageButtonWidth = 52f;

        /// <summary>言語ボタンの高さ（px）。設計 05 §7.6。</summary>
        private const float LanguageButtonHeight = 26f;

        /// <summary>言語ボタンの上端（px）。設計 05 §7.6。</summary>
        private const float LanguageButtonTop = 10f;

        /// <summary>言語ボタンの間隔（px）。設計 05 §7.6。</summary>
        private const float LanguageButtonGap = 6f;

        /// <summary>言語ボタンの右端マージン（px）。設計 05 §7.6。</summary>
        private const float LanguageRowRightMargin = 12f;

        /// <summary>「English」ボタンの右端からの距離（px）。</summary>
        private const float LanguageRightOffsetEn = LanguageRowRightMargin;

        /// <summary>「日本語」ボタンの右端からの距離（px）。設計 05 §7.6 の <c>x = PanelWidth/2 - 12 - 52 - 6 - 52</c>。</summary>
        /// <remarks>
        /// <b>右端基準で数える理由:</b>英語のラベルが長くなっても右端が動かず、パネルの外へはみ出さない。
        /// 設計の式（中心基準）と同値であることは <c>StartupLanguageSelectorTests</c> で固定する。
        /// </remarks>
        private const float LanguageRightOffsetJa =
            LanguageRowRightMargin + LanguageButtonWidth + LanguageButtonGap;

        /// <summary>言語ボタンの文字サイズ（pt）。</summary>
        /// <remarks>
        /// <b>13pt を選ぶ理由:</b>52px 幅のボタンは内側が 48px（左右 2px の内側）しかない。
        /// 実測（<c>Hiragino Sans</c>）で <c>English</c> は 45px、<c>日本語</c> は 39px なので 1 行に収まる。
        /// 既定の <see cref="UiFactory.CreateButton"/> の内側（左右 8px = 36px）では折り返すため、
        /// <b>この 2 ボタンだけラベルの内側を詰める</b>（パネル寸法と既存ボタンには触らない）。
        /// </remarks>
        private const int LanguageButtonFontSize = 13;

        /// <summary>「新規にワールドを作成」が押された。</summary>
        public event Action NewWorldRequested;

        /// <summary>一覧の行が押された（引数はワールド ID）。</summary>
        public event Action<string> LoadWorldRequested;

        /// <summary>「終了」が押された。</summary>
        public event Action QuitRequested;

        /// <summary>言語セレクタが押された（設計 05 §7.3）。</summary>
        /// <remarks>
        /// <b>この View は言語を切り替えない。</b>保存と <see cref="UiStrings.Language"/> の更新は
        /// <see cref="UiLanguageService"/> だけが行う（設計 05 §4.1）。View は「押された言語」を
        /// 外へ投げ、<c>AppRoot</c> が <see cref="UiLanguageService.SetLanguage"/> を呼ぶ。
        /// </remarks>
        public event Action<UiLanguage> LanguageRequested;

        private readonly List<GameObject> _rows = new List<GameObject>();

        private Text _errorText;
        private Text _emptyListText;
        private RectTransform _listContent;
        private Button _newWorldButton;
        private Button _languageJaButton;
        private Button _languageEnButton;

        /// <summary>選択枠が示している言語（既定は <see cref="UiLanguage.En"/>）。</summary>
        /// <remarks>
        /// <b>既定を英語にする理由:</b><see cref="UiLanguage"/> の既定値
        /// （<c>default(UiLanguage)</c> = <see cref="UiLanguage.En"/>）と揃える。
        /// <c>AppRoot</c> が表示前に現在言語で上書きする。
        /// </remarks>
        private UiLanguage _selectedLanguage = UiLanguage.En;

        /// <summary>直近に <see cref="SetWorlds"/> で設定された一覧。</summary>
        public IReadOnlyList<WorldSummary> Worlds { get; private set; } = Array.Empty<WorldSummary>();

        /// <summary>現在表示しているエラー文（無ければ空）。</summary>
        public string ErrorMessage => _errorText != null ? _errorText.text : string.Empty;

        /// <summary>一覧に並んでいる行の数（テスト用）。</summary>
        public int RowCount => _rows.Count;

        /// <summary>「新規にワールドを作成」ボタン（テスト用）。</summary>
        public Button NewWorldButton => _newWorldButton;

        /// <summary>「日本語」ボタン（テスト用）。</summary>
        public Button LanguageJaButton => _languageJaButton;

        /// <summary>「English」ボタン（テスト用）。</summary>
        public Button LanguageEnButton => _languageEnButton;

        /// <summary>選択枠が示している言語（テスト用）。</summary>
        public UiLanguage SelectedLanguage => _selectedLanguage;

        /// <summary>
        /// 選択枠の表示を <paramref name="language"/> に合わせる。<b>イベントを出さない</b>（設計 05 §7.6）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b><see cref="ToolPanelView.SetOcclusionMode"/> と同じ流儀。</b>外から状態を反映する入口で、
        /// ユーザー操作ではないので <see cref="LanguageRequested"/> を発火しない。
        /// 発火すると「<c>AppRoot</c> が反映 → View が通知 → <c>AppRoot</c> が反映」のループになる。
        /// </para>
        /// <para>
        /// <b>選択中の言語は枠の色で示す</b>（<see cref="UiFactory.SelectedColor"/> /
        /// <see cref="UiFactory.ButtonColor"/>）。<c>BlockPalettePanelView</c> のスウォッチと同じ流儀。
        /// </para>
        /// <para>
        /// <b><see cref="PanelView.EnsureBuilt"/> を呼ばない。</b>未構築のパネルをこの呼び出しで
        /// 組み立てない（<see cref="PanelView.ApplyLanguage"/> と同じ不変条件）。選択は
        /// <see cref="_selectedLanguage"/> に残り、次の <see cref="BuildUi"/> が反映する。
        /// </para>
        /// </remarks>
        public void SetLanguageSelection(UiLanguage language)
        {
            _selectedLanguage = language;
            RefreshLanguageSelection();
        }

        /// <summary>
        /// 保存済みワールドの一覧を差し替える。<c>AppRoot</c> が <c>StartupMenu</c> 進入時に呼ぶ。
        /// </summary>
        public void SetWorlds(IReadOnlyList<WorldSummary> worlds)
        {
            EnsureBuilt();
            Worlds = worlds ?? Array.Empty<WorldSummary>();

            ClearRows();

            if (Worlds.Count == 0)
            {
                if (_emptyListText != null)
                {
                    _emptyListText.gameObject.SetActive(true);
                    _emptyListText.text = UiStrings.Get(UiStringId.Startup_EmptyList);
                }

                if (_newWorldButton != null) _newWorldButton.image.color = UiFactory.SelectedColor;
                return;
            }

            if (_emptyListText != null) _emptyListText.gameObject.SetActive(false);
            if (_newWorldButton != null) _newWorldButton.image.color = UiFactory.ButtonColor;

            for (int i = 0; i < Worlds.Count; i++)
            {
                WorldSummary summary = Worlds[i];
                Button row = UiFactory.CreateButton(
                    _listContent, "World_" + i, FormatSummary(summary), 18);

                RectTransform rect = row.GetComponent<RectTransform>();
                UiFactory.SetFixedSize(rect, 0f, 46f);

                var element = row.gameObject.AddComponent<LayoutElement>();
                element.minHeight = 46f;
                element.preferredHeight = 46f;

                string worldId = summary.Id;
                row.onClick.AddListener(() => LoadWorldRequested?.Invoke(worldId));

                _rows.Add(row.gameObject);
            }
        }

        /// <summary>パネル内にエラーを出す。空文字で消す。</summary>
        public void ShowError(string message)
        {
            EnsureBuilt();
            if (_errorText == null) return;

            _errorText.text = message ?? string.Empty;
            _errorText.gameObject.SetActive(!string.IsNullOrEmpty(message));
        }

        /// <summary>一覧 1 行の文言。<c>World 1   2026-11-28 17:30   ブロック 12 個</c></summary>
        /// <remarks>
        /// <b>名前と日時は翻訳しない。</b>名前は保存データ（<c>WorldSummary.DisplayName</c>）で、
        /// 日時は <see cref="FormatStamp"/> が組み立てる固定書式。変わるのは
        /// <see cref="UiStringId.Startup_RowSummary"/> の枠組み（「ブロック N 個」の部分）だけ。
        /// </remarks>
        public static string FormatSummary(WorldSummary summary)
        {
            string name = string.IsNullOrEmpty(summary.DisplayName) ? summary.Id : summary.DisplayName;
            string stamp = FormatStamp(summary.ModifiedUtc);
            return UiStrings.Format(UiStringId.Startup_RowSummary, name, stamp, summary.BlockCount);
        }

        /// <summary>
        /// ISO-8601 UTC（<c>2026-11-28T17:30:00Z</c>）を <c>2026-11-28 17:30</c> へ。
        /// 形式が違う場合はそのまま返す（表示が消えるよりよい）。
        /// </summary>
        public static string FormatStamp(string iso8601)
        {
            if (string.IsNullOrEmpty(iso8601)) return "-";
            if (iso8601.Length < 16) return iso8601;

            // "yyyy-MM-ddTHH:mm..." → "yyyy-MM-dd HH:mm"
            return iso8601.Substring(0, 10) + " " + iso8601.Substring(11, 5);
        }

        // ------------------------------------------------------------------
        // 組み立て
        // ------------------------------------------------------------------

        /// <inheritdoc />
        protected override void BuildUi()
        {
            SetCanvasSize(PanelWidth, PanelHeight);
            EnsureUiCollider();

            // 背景（板ポリゴンは土台側で非表示にしているので、自前の板を敷く）。
            Image background = UiFactory.CreatePanel(Body, "Backdrop", UiFactory.PanelColor);
            RectTransform bgRect = background.rectTransform;
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;

            // タイトル。
            Text title = UiFactory.CreateText(Body, "Title", "MROCKS", 34, TextAnchor.MiddleCenter);
            PlaceTop(title.rectTransform, 8f, 44f);

            // 言語セレクタ（設計 05 §7.6）。右上に 52×26 のボタンを 2 つ。
            // ラベルは翻訳しない（言語名はその言語自身で書く）ので BindText に載せない。
            // 並びは設計の図のとおり「日本語」が左、「English」が右。
            _languageJaButton = CreateLanguageButton(
                "Language_Ja", LanguageLabelJa, LanguageRightOffsetJa, UiLanguage.Ja);
            _languageEnButton = CreateLanguageButton(
                "Language_En", LanguageLabelEn, LanguageRightOffsetEn, UiLanguage.En);

            // 組み立て時点の選択枠を反映する（AppRoot が表示前に現在言語で上書きする）。
            RefreshLanguageSelection();

            // 新規作成。
            _newWorldButton = UiFactory.CreateButton(Body, "NewWorldButton", string.Empty, 22);
            BindText(_newWorldButton.GetComponentInChildren<Text>(), UiStringId.Startup_NewWorld);
            PlaceTop(_newWorldButton.GetComponent<RectTransform>(), 60f, 52f, 24f, 24f);
            _newWorldButton.onClick.AddListener(() => NewWorldRequested?.Invoke());

            // 一覧の見出し。
            Text listLabel = UiFactory.CreateText(
                Body, "ListLabel", string.Empty, 18, TextAnchor.MiddleLeft, UiFactory.MutedTextColor);
            BindText(listLabel, UiStringId.Startup_LoadSection);
            PlaceTop(listLabel.rectTransform, 120f, 24f, 24f, 24f);

            // 一覧（ScrollRect）。
            ScrollRect scroll = UiFactory.CreateScroll(
                Body, "WorldList", new Vector2(PanelWidth - 48f, 190f), out _listContent);

            var scrollRect = scroll.GetComponent<RectTransform>();
            scrollRect.anchorMin = new Vector2(0.5f, 1f);
            scrollRect.anchorMax = new Vector2(0.5f, 1f);
            scrollRect.pivot = new Vector2(0.5f, 1f);
            scrollRect.anchoredPosition = new Vector2(0f, -148f);
            scrollRect.sizeDelta = new Vector2(PanelWidth - 48f, 190f);

            // 「保存済みはありません」のプレースホルダ。Scroll の中に置く。
            // 文言は SetWorlds が書く（一覧が空のときだけ出す）。
            _emptyListText = UiFactory.CreateText(
                _listContent, "EmptyLabel", string.Empty, 16,
                TextAnchor.MiddleCenter, UiFactory.MutedTextColor);
            BindText(_emptyListText, UiStringId.Startup_EmptyList);
            var emptyElement = _emptyListText.gameObject.AddComponent<LayoutElement>();
            emptyElement.minHeight = 40f;

            // エラー表示。文言は ShowError が外から受ける（翻訳済みの文字列）。
            _errorText = UiFactory.CreateText(
                Body, "ErrorText", string.Empty, 16, TextAnchor.MiddleLeft, UiFactory.ErrorColor);
            PlaceTop(_errorText.rectTransform, 344f, 34f, 24f, 24f);
            _errorText.gameObject.SetActive(false);

            // 終了。
            Button quit = UiFactory.CreateButton(Body, "QuitButton", string.Empty, 20, UiFactory.ButtonColor);
            BindText(quit.GetComponentInChildren<Text>(), UiStringId.Startup_Quit);
            PlaceTop(quit.GetComponent<RectTransform>(), 378f, 34f, 24f, 24f);
            quit.onClick.AddListener(() => QuitRequested?.Invoke());
        }

        /// <summary>
        /// 言語切替後の追加処理。<b>一覧の行を作り直す</b>（設計 05 §7.4）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>行は登録簿で追随できない。</b>行の文言は <see cref="UiStrings.Format"/> の結果で、
        /// 行ごとに値（名前・日時・個数）が違う。行は<b>元々毎回作り直す実装</b>なので、
        /// <see cref="SetWorlds"/> を呼び直すのが最も安全（<c>Text</c> の差し替えより確実）。
        /// </para>
        /// <para>
        /// <b>行の <c>Button</c> は増えない。</b><see cref="SetWorlds"/> は
        /// <see cref="ClearRows"/> で古い行を破棄してから作り直す。
        /// </para>
        /// </remarks>
        protected override void OnApplyLanguage()
        {
            SetWorlds(Worlds);
        }

        private void ClearRows()
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i] == null) continue;

                // 先に非アクティブにする。Destroy はフレーム末まで効かないので、
                // そのまま作り直すと 1 フレームだけ旧行と新行が同居し、
                // VerticalLayoutGroup の高さが一時的に倍になる（レビュー指摘 N-7）。
                _rows[i].SetActive(false);

                // EditMode（テスト）では Destroy が効かない（遅延破棄のフレームが来ないため、
                // オブジェクトが残って「古い行」が検索で見つかる）。既存の
                // GridLineRenderer / OriginMarkerRenderer と同じ流儀で分ける。
                if (Application.isPlaying) Destroy(_rows[i]);
                else DestroyImmediate(_rows[i]);
            }

            _rows.Clear();
        }

        // ------------------------------------------------------------------
        // 言語セレクタ（設計 05 §7.6）
        // ------------------------------------------------------------------

        /// <summary>
        /// 言語ボタンを 1 つ作る。押下は <see cref="LanguageRequested"/> へ 1 回だけ流す。
        /// </summary>
        /// <param name="name">GameObject 名（<c>Language_Ja</c> / <c>Language_En</c>）。</param>
        /// <param name="label">ラベル。<b>翻訳しない</b>ので <see cref="BindText(Text, UiStringId)"/> に載せない。</param>
        /// <param name="rightOffset">パネル右端からボタン右端までの距離（px）。</param>
        /// <param name="language">押されたときに通知する言語。</param>
        private Button CreateLanguageButton(string name, string label, float rightOffset, UiLanguage language)
        {
            Button button = UiFactory.CreateButton(Body, name, label, LanguageButtonFontSize);

            // ラベルの内側を詰める（既定は左右 8px = 36px で「English」が折り返す）。
            Text labelText = button.GetComponentInChildren<Text>();
            if (labelText != null)
            {
                RectTransform labelRect = labelText.rectTransform;
                labelRect.offsetMin = new Vector2(2f, 2f);
                labelRect.offsetMax = new Vector2(-2f, -2f);
            }

            // 右上を基準に固定サイズで置く。PlaceTop は左右いっぱいに伸ばすので使わない
            // （使うと 52px 幅にならず、タイトルの上に重なる）。
            RectTransform rect = button.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-rightOffset, -LanguageButtonTop);
            rect.sizeDelta = new Vector2(LanguageButtonWidth, LanguageButtonHeight);

            button.onClick.AddListener(() => LanguageRequested?.Invoke(language));
            return button;
        }

        /// <summary>
        /// 選択枠の色を現在の <see cref="_selectedLanguage"/> に合わせる。<b>イベントを出さない。</b>
        /// </summary>
        private void RefreshLanguageSelection()
        {
            SetLanguageButtonColor(_languageJaButton, _selectedLanguage == UiLanguage.Ja);
            SetLanguageButtonColor(_languageEnButton, _selectedLanguage == UiLanguage.En);
        }

        /// <summary>言語ボタンの枠の色を選択状態に合わせる（スウォッチと同じ流儀）。</summary>
        private static void SetLanguageButtonColor(Button button, bool selected)
        {
            if (button == null) return;

            button.image.color = selected ? UiFactory.SelectedColor : UiFactory.ButtonColor;
        }
    }
}
