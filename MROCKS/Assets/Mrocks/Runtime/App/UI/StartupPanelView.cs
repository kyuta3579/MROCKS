namespace Mrocks.App.UI
{
    using System;
    using System.Collections.Generic;
    using UnityEngine;
    using UnityEngine.UI;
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

        /// <summary>「新規にワールドを作成」が押された。</summary>
        public event Action NewWorldRequested;

        /// <summary>一覧の行が押された（引数はワールド ID）。</summary>
        public event Action<string> LoadWorldRequested;

        /// <summary>「終了」が押された。</summary>
        public event Action QuitRequested;

        private readonly List<GameObject> _rows = new List<GameObject>();

        private Text _errorText;
        private Text _emptyListText;
        private RectTransform _listContent;
        private Button _newWorldButton;

        /// <summary>直近に <see cref="SetWorlds"/> で設定された一覧。</summary>
        public IReadOnlyList<WorldSummary> Worlds { get; private set; } = Array.Empty<WorldSummary>();

        /// <summary>現在表示しているエラー文（無ければ空）。</summary>
        public string ErrorMessage => _errorText != null ? _errorText.text : string.Empty;

        /// <summary>一覧に並んでいる行の数（テスト用）。</summary>
        public int RowCount => _rows.Count;

        /// <summary>「新規にワールドを作成」ボタン（テスト用）。</summary>
        public Button NewWorldButton => _newWorldButton;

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
                    _emptyListText.text = "保存済みのワールドはありません";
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
        public static string FormatSummary(WorldSummary summary)
        {
            string name = string.IsNullOrEmpty(summary.DisplayName) ? summary.Id : summary.DisplayName;
            string stamp = FormatStamp(summary.ModifiedUtc);
            return $"{name}   {stamp}   ブロック {summary.BlockCount} 個";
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

            // 新規作成。
            _newWorldButton = UiFactory.CreateButton(Body, "NewWorldButton", "新規にワールドを作成", 22);
            PlaceTop(_newWorldButton.GetComponent<RectTransform>(), 60f, 52f, 24f, 24f);
            _newWorldButton.onClick.AddListener(() => NewWorldRequested?.Invoke());

            // 一覧の見出し。
            Text listLabel = UiFactory.CreateText(
                Body, "ListLabel", "保存済みのワールドを読み込む", 18, TextAnchor.MiddleLeft, UiFactory.MutedTextColor);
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
            _emptyListText = UiFactory.CreateText(
                _listContent, "EmptyLabel", "保存済みのワールドはありません", 16,
                TextAnchor.MiddleCenter, UiFactory.MutedTextColor);
            var emptyElement = _emptyListText.gameObject.AddComponent<LayoutElement>();
            emptyElement.minHeight = 40f;

            // エラー表示。
            _errorText = UiFactory.CreateText(
                Body, "ErrorText", string.Empty, 16, TextAnchor.MiddleLeft, UiFactory.ErrorColor);
            PlaceTop(_errorText.rectTransform, 344f, 34f, 24f, 24f);
            _errorText.gameObject.SetActive(false);

            // 終了。
            Button quit = UiFactory.CreateButton(Body, "QuitButton", "終了", 20, UiFactory.ButtonColor);
            PlaceTop(quit.GetComponent<RectTransform>(), 378f, 34f, 24f, 24f);
            quit.onClick.AddListener(() => QuitRequested?.Invoke());
        }

        private void ClearRows()
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i] != null) Destroy(_rows[i]);
            }

            _rows.Clear();
        }
    }
}
