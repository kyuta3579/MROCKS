namespace Mrocks.App.UI
{
    using System;
    using System.Collections.Generic;
    using Mrocks.App.Localization;
    using Mrocks.Platform;
    using UnityEngine;
    using UnityEngine.UI;

    /// <summary>
    /// 編集モードのツールパネル（グリッド表示 / 遮蔽モード / 原点再設定 / Z 軸を正面に / 保存 / 離脱 / 終了）。
    /// 設計 03 §3.4。
    /// </summary>
    /// <remarks>
    /// <para>構成（設計 03 §3.4 + 遮蔽モードのメニュー切り替え + Phase 24 の軸合わせ）:</para>
    /// <code>
    /// 480x520 px
    /// ├── "グリッド表示"      [Toggle] → グリッド線の ON/OFF
    /// ├── "遮蔽: ソフト"      [Toggle] ┐ 2 択（ToggleGroup ではない。押下で明示的に切り替える）
    /// ├── "遮蔽: ハード"      [Toggle] ┘ → OcclusionModeChanged
    /// ├── "原点を再設定"      [Button] → 確認ダイアログ経由（破壊的）
    /// ├── "Z 軸を正面に"      [Button] → 確認ダイアログ経由（空ワールドなら即適用）★Phase 24
    /// ├── "保存"              [Button]
    /// ├── "編集モードを終了"  [Button]
    /// └── "終了"              [Button]
    /// </code>
    /// <para>
    /// <b>この View は何も判断しない。</b>押下はすべて event で外へ投げ、判断は <c>AppRoot</c> と
    /// <c>AppStateMachine</c> が行う（未保存ならダイアログ、など）。
    /// </para>
    /// <para>
    /// <b>「原点を再設定」は破壊的なので必ず確認を挟む</b>（設計 03 §3.4）。そのためこの View は
    /// <see cref="OriginResetRequested"/> を投げるだけで、実際の再配置は <c>AppRoot</c> が
    /// <see cref="Mrocks.Core.Grid.GridRebase.RebaseWorld"/> で行う。
    /// </para>
    /// <para>
    /// <b>「Z 軸を正面に」も確認を挟むが、View はブロック数を知らない</b>（設計 02 §2.5.8）。
    /// 空ワールドなら確認しない判断は <c>AppRoot</c> が行う。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class ToolPanelView : PanelView
    {
        /// <summary>パネルの幅（px）。設計 03 §3.2。</summary>
        public const float PanelWidth = 480f;

        /// <summary>パネルの高さ（px）。設計 03 §3.2。</summary>
        public const float PanelHeight = 520f;

        /// <summary>手元 0.55m に置くので 1px = 0.6mm。</summary>
        protected override float PanelScale => 0.0006f;

        /// <summary>グリッド表示のトグルが変わった。</summary>
        public event Action<bool> GridVisibilityChanged;

        /// <summary>遮蔽モード（SOFT / HARD）が変わった。</summary>
        /// <remarks>
        /// <b>View は判断しない。</b>実際の切り替えは <c>AppRoot.SetOcclusionMode</c> が
        /// <see cref="IOcclusionProvider.TryEnable"/> を呼んで行い、成否をトーストで伝える。
        /// </remarks>
        public event Action<OcclusionMode> OcclusionModeChanged;

        /// <summary>「原点を再設定」が押された。</summary>
        public event Action OriginResetRequested;

        /// <summary>
        /// 「Z 軸を正面に」が押された。<b>確認は呼び出し側（AppRoot）が挟む</b>。
        /// </summary>
        /// <remarks>
        /// <b>View はブロック数を知らない。</b>「空ワールドなら確認しない」判断は
        /// <c>AppRoot</c>（<c>_session.World.BlockCount</c> を持つ）が行う。
        /// <see cref="OriginResetRequested"/> と同じ流儀（View は要求だけ投げる）。
        /// </remarks>
        public event Action YawAlignRequested;

        /// <summary>「保存」が押された。</summary>
        public event Action SaveRequested;

        /// <summary>「編集モードを終了」が押された。</summary>
        public event Action LeaveRequested;

        /// <summary>「終了」が押された。</summary>
        public event Action QuitRequested;

        private Toggle _gridToggle;
        private Text _dirtyBadge;

        /// <summary>
        /// 遮蔽モードのトグル。<b>順序は [0]=Soft / [1]=Hard</b>（UI はこの 2 択のみ。Off はコードからのみ）。
        /// </summary>
        private readonly List<Toggle> _occlusionToggles = new List<Toggle>(2);

        private OcclusionMode _occlusionMode = OcclusionMode.Soft;

        /// <summary>グリッド表示のトグル（テスト用）。</summary>
        /// <remarks>非アクティブで置かれたパネルは <c>Awake</c> が走らないので、ここで構築を促す。</remarks>
        public Toggle GridToggle
        {
            get
            {
                EnsureBuilt();
                return _gridToggle;
            }
        }

        /// <summary>遮蔽モードのトグル数（テスト用）。常に 2（SOFT / HARD）。</summary>
        public int OcclusionToggleCount
        {
            get
            {
                EnsureBuilt();
                return _occlusionToggles.Count;
            }
        }

        /// <summary>
        /// 遮蔽モードのトグル（テスト用）。<paramref name="index"/> は 0=Soft / 1=Hard。
        /// </summary>
        public Toggle GetOcclusionToggle(int index)
        {
            EnsureBuilt();
            return index >= 0 && index < _occlusionToggles.Count ? _occlusionToggles[index] : null;
        }

        /// <summary>選択中の遮蔽モード（UI の見た目）。</summary>
        /// <remarks>
        /// <b>これは要求値ではなく「トグルの状態」。</b>実際に遮蔽が効いているかは
        /// <c>AppRoot.OcclusionEnableResult</c> を見る（Simulator では表示が Hard でも効かない）。
        /// </remarks>
        public OcclusionMode SelectedOcclusionMode
        {
            get
            {
                EnsureBuilt();
                return _occlusionMode;
            }
        }

        /// <summary>
        /// 未保存バッジの表示を切り替える（設計 03 §5.2 の <c>DirtyChanged</c>）。
        /// </summary>
        public void SetDirty(bool isDirty)
        {
            EnsureBuilt();
            if (_dirtyBadge == null) return;

            _dirtyBadge.gameObject.SetActive(isDirty);

            // 文言は現在言語で引く（設計 05 §7.2）。バッジは BindText で登録していない
            // （表示 / 非表示が状態由来なので、空文字との切り替えをここで行う）。
            _dirtyBadge.text = isDirty ? UiStrings.Get(UiStringId.Tool_DirtyBadge) : string.Empty;
        }

        /// <summary>グリッド表示のトグル状態を UI 発火なしで設定する。</summary>
        public void SetGridVisible(bool visible)
        {
            EnsureBuilt();
            if (_gridToggle != null) _gridToggle.SetIsOnWithoutNotify(visible);
        }

        /// <summary>
        /// 遮蔽モードの表示を UI 発火なしで設定する（<c>AppRoot</c> からの同期用）。
        /// </summary>
        /// <remarks>
        /// <b><see cref="Toggle.SetIsOnWithoutNotify"/> を使う理由:</b>これを
        /// <c>isOn = ...</c> で書くと <c>onValueChanged</c> が走り、
        /// <see cref="OcclusionModeChanged"/> → <c>AppRoot.SetOcclusionMode</c> →
        /// 再びこのメソッド、の無限ループになる（<see cref="SetGridVisible"/> と同じ流儀）。
        /// </remarks>
        public void SetOcclusionMode(OcclusionMode mode)
        {
            EnsureBuilt();

            // UI は SOFT / HARD の 2 択。Off は表現できないので、表示上は現在値を保つ
            // （Off はコードからのみ。トグルに嘘のチェックを付けない）。
            if (mode == OcclusionMode.Off) return;

            _occlusionMode = mode;

            for (int i = 0; i < _occlusionToggles.Count; i++)
            {
                // Toggle.graphic（チェックマーク）が選択状態を表す。<see cref="Toggle.SetIsOnWithoutNotify"/>
                // もチェックマークの更新は行う（通知だけを止める）。
                _occlusionToggles[i].SetIsOnWithoutNotify((OcclusionMode)(i + 1) == mode);
            }
        }

        /// <summary>
        /// 言語切替後の追加処理。<b>未保存バッジの文言を引き直す</b>（設計 05 §7.4）。
        /// </summary>
        /// <remarks>
        /// <b>バッジは <see cref="PanelView.BindText(Text, UiStringId)"/> に登録していない。</b>
        /// 表示 / 非表示が <see cref="SetDirty"/> の状態由来で、非表示のときは空文字にする必要があるため、
        /// 登録簿の「常に同じ解決関数を呼ぶ」方式に載せられない。ここで<b>同じ状態のまま</b>
        /// 文言だけを現在言語へ更新する（<c>SetActive</c> は呼ばない＝表示状態を変えない）。
        /// </remarks>
        protected override void OnApplyLanguage()
        {
            if (_dirtyBadge == null) return;
            if (!_dirtyBadge.gameObject.activeSelf) return;

            _dirtyBadge.text = UiStrings.Get(UiStringId.Tool_DirtyBadge);
        }

        // ------------------------------------------------------------------
        // 組み立て
        // ------------------------------------------------------------------

        /// <inheritdoc />
        protected override void BuildUi()
        {
            SetCanvasSize(PanelWidth, PanelHeight);
            EnsureUiCollider();

            Image background = UiFactory.CreatePanel(Body, "Backdrop", UiFactory.PanelColor);
            RectTransform bgRect = background.rectTransform;
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;

            Text header = UiFactory.CreateText(Body, "Header", string.Empty, 24, TextAnchor.MiddleLeft);
            BindText(header, UiStringId.Tool_Header);
            PlaceTop(header.rectTransform, 6f, 34f);

            _dirtyBadge = UiFactory.CreateText(
                Body, "DirtyBadge", string.Empty, 18, TextAnchor.MiddleRight, UiFactory.ErrorColor);
            PlaceTop(_dirtyBadge.rectTransform, 6f, 34f);
            _dirtyBadge.gameObject.SetActive(false);

            const float buttonHeight = 52f;
            const float gap = 10f;
            float top = 52f;

            // グリッド表示トグル。
            _gridToggle = UiFactory.CreateToggle(Body, "GridToggle", string.Empty);
            BindText(_gridToggle.GetComponentInChildren<Text>(), UiStringId.Tool_GridToggle);
            RectTransform toggleRect = _gridToggle.GetComponent<RectTransform>();
            PlaceTop(toggleRect, top, buttonHeight, 24f, 24f);
            _gridToggle.isOn = true;
            _gridToggle.onValueChanged.AddListener(isOn => GridVisibilityChanged?.Invoke(isOn));

            top += buttonHeight + gap;

            // 遮蔽モード（SOFT / HARD）の 2 択。グリッド表示の直下に置く。
            // 以降のボタンはこのぶん下へずれるが、パネル高 520px に収まる（Phase 24 の軸合わせ込みで
            // 終了ボタン下端 464px / 余裕 56px。設計 03 §3.4 の表）。
            const float occlusionHeight = 40f;
            RectTransform occlusionRow = UiFactory.CreateRect(Body, "OcclusionRow");
            PlaceTop(occlusionRow, top, occlusionHeight, 24f, 24f);
            BuildOcclusionToggles(occlusionRow);

            top += occlusionHeight + gap;

            Button reset = UiFactory.CreateButton(Body, "ResetOriginButton", string.Empty, 20);
            BindText(reset.GetComponentInChildren<Text>(), UiStringId.Tool_ResetOrigin);
            PlaceTop(reset.GetComponent<RectTransform>(), top, buttonHeight, 24f, 24f);
            reset.onClick.AddListener(() => OriginResetRequested?.Invoke());

            top += buttonHeight + gap;

            // ★Phase 24: Z 軸を正面に（「原点を再設定」の直後 = 同じ「座標系を操作する」機能の隣）。
            // 既存ボタンの相対順序（原点 → 保存 → 離脱 → 終了）は変えない。
            Button yawAlign = UiFactory.CreateButton(Body, "YawAlignButton", string.Empty, 20);
            BindText(yawAlign.GetComponentInChildren<Text>(), UiStringId.Tool_AlignYaw);
            PlaceTop(yawAlign.GetComponent<RectTransform>(), top, buttonHeight, 24f, 24f);
            yawAlign.onClick.AddListener(() => YawAlignRequested?.Invoke());

            top += buttonHeight + gap;

            Button save = UiFactory.CreateButton(Body, "SaveButton", string.Empty, 22, UiFactory.SelectedColor);
            BindText(save.GetComponentInChildren<Text>(), UiStringId.Tool_Save);
            PlaceTop(save.GetComponent<RectTransform>(), top, buttonHeight, 24f, 24f);
            save.onClick.AddListener(() => SaveRequested?.Invoke());

            top += buttonHeight + gap;

            Button leave = UiFactory.CreateButton(Body, "LeaveButton", string.Empty, 20);
            BindText(leave.GetComponentInChildren<Text>(), UiStringId.Tool_Leave);
            PlaceTop(leave.GetComponent<RectTransform>(), top, buttonHeight, 24f, 24f);
            leave.onClick.AddListener(() => LeaveRequested?.Invoke());

            top += buttonHeight + gap;

            Button quit = UiFactory.CreateButton(Body, "QuitButton", string.Empty, 20, UiFactory.ButtonColor);
            BindText(quit.GetComponentInChildren<Text>(), UiStringId.Tool_Quit);
            PlaceTop(quit.GetComponent<RectTransform>(), top, buttonHeight, 24f, 24f);
            quit.onClick.AddListener(() => QuitRequested?.Invoke());

            // 既定は SOFT（シーン / AppRoot と同じ）。表示だけ合わせる（イベントは出さない）。
            SetOcclusionMode(_occlusionMode);
        }

        /// <summary>
        /// 遮蔽モードの 2 択トグルを <paramref name="row"/> に横並びで作る。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b><see cref="ToggleGroup"/> を使わない理由:</b>グループは「他を自動で OFF にする」ため、
        /// 押下時に <c>onValueChanged(false)</c> が<b>もう一方</b>にも飛ぶ。その経路を
        /// <see cref="OcclusionModeChanged"/> に繋ぐと、押していない方の通知が混ざって
        /// どちらが最新か分からなくなる。<c>isOn = false</c> の通知は無視し、
        /// 選択の反映は <see cref="SetOcclusionMode"/> に一本化する。
        /// </para>
        /// <para>
        /// <b>「押した方を選択済みにする」は Checkmark で表す</b>（<see cref="UiFactory.CreateToggle"/> が
        /// チェック画像を持つ）ので、背景色は既定のままにする。
        /// </para>
        /// </remarks>
        private void BuildOcclusionToggles(RectTransform row)
        {
            const float gap = 10f;
            float width = (PanelWidth - 48f - gap) * 0.5f;

            // インデックス 0 = <see cref="OcclusionMode.Soft"/> / 1 = <see cref="OcclusionMode.Hard"/>。
            OcclusionMode[] modes = { OcclusionMode.Soft, OcclusionMode.Hard };
            UiStringId[] labelIds =
            {
                UiStringId.Occlusion_Soft,
                UiStringId.Occlusion_Hard
            };

            for (int i = 0; i < modes.Length; i++)
            {
                Toggle toggle = UiFactory.CreateToggle(row, "Occlusion_" + modes[i], string.Empty, 18);
                BindText(toggle.GetComponentInChildren<Text>(), labelIds[i]);

                RectTransform rect = toggle.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0f, 0f);
                rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0f, 0.5f);
                rect.anchoredPosition = new Vector2(i * (width + gap), 0f);
                rect.sizeDelta = new Vector2(width, 0f);

                OcclusionMode captured = modes[i];
                toggle.onValueChanged.AddListener(isOn =>
                {
                    // グループではないので「OFF になった」通知は選択解除の意味を持たない。
                    // 押された = isOn が true のときだけ外へ流す（2 択の片方が必ず選ばれたまま）。
                    if (!isOn) return;

                    _occlusionMode = captured;
                    OcclusionModeChanged?.Invoke(captured);
                });

                _occlusionToggles.Add(toggle);
            }
        }
    }
}
