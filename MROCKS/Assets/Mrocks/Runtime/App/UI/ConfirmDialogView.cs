namespace Mrocks.App.UI
{
    using System;
    using UnityEngine;
    using UnityEngine.UI;
    using Mrocks.App.Localization;
    using Mrocks.Core.Session;

    /// <summary>
    /// 確認ダイアログ（保存して続行 / 破棄して続行 / キャンセル）。設計 03 §3.2 / §5.6。
    /// </summary>
    /// <remarks>
    /// <para>構成（設計 03 §3.2）:</para>
    /// <code>
    /// 400x240 px
    /// ├── Message
    /// ├── "保存して続行"   [Button]
    /// ├── "破棄して続行"   [Button]
    /// └── "キャンセル"     [Button]
    /// </code>
    /// <para>
    /// <b>モーダルはオーバーレイ</b>（設計 01 §3.1）。表示中も背面の状態は <see cref="AppStateMachine.State"/>
    /// に保持され、閉じれば自動的に元へ戻る。背面パネルの <c>PointableCanvas</c> は
    /// <c>AppRoot</c> が入力停止する（設計 03 §3.7）。
    /// </para>
    /// <para>
    /// <b>「原点を再設定」「オートセーブの復元」は 2 択</b>（主ボタン / 副ボタン / キャンセル）。
    /// 設計 03 §5.6 の文言表に従い <see cref="ConfirmReason"/> ごとにボタンの見出しを変える。
    /// </para>
    /// <para>
    /// <b>この View は状態機械を知らない。</b>押されたのが「主ボタン / 副ボタン / キャンセル」の
    /// どれかだけを event で通知する。それが保存なのか原点再設定なのかは
    /// <see cref="ConfirmReason"/> と <c>Mrocks.App.UI.ConfirmResponsePlanner</c> を見て
    /// <c>AppRoot</c> が決める。<c>ResetOrigin</c> で「実行」を押したときに
    /// <c>ResolveConfirm</c>（保存 / 破棄用）を呼んでダイアログが固まる事故を防ぐ。
    /// </para>
    /// <para>
    /// <b>文言はここに集約する。</b>呼び出し側（<c>AppRoot</c>）は理由だけを渡す。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class ConfirmDialogView : PanelView
    {
        /// <summary>パネルの幅（px）。設計 03 §3.2。</summary>
        public const float PanelWidth = 400f;

        /// <summary>パネルの高さ（px）。設計 03 §3.2。</summary>
        public const float PanelHeight = 240f;

        /// <summary>目の前 0.7m に強制配置するので 1px = 0.9mm（視角 29°）。</summary>
        protected override float PanelScale => 0.0009f;

        /// <summary>主ボタンが押された。意味は <see cref="Reason"/> で決まる。</summary>
        public event Action PrimaryRequested;

        /// <summary>副ボタンが押された。意味は <see cref="Reason"/> で決まる。</summary>
        public event Action SecondaryRequested;

        /// <summary>「キャンセル」。</summary>
        public event Action CancelRequested;

        private Text _message;
        private Button _primaryButton;
        private Button _secondaryButton;
        private Button _cancelButton;
        private ConfirmReason _reason = ConfirmReason.LeaveWorldEditing;

        /// <summary>現在の表示理由。</summary>
        public ConfirmReason Reason => _reason;

        /// <summary>メッセージ本文（テスト用）。</summary>
        public string MessageText => _message != null ? _message.text : string.Empty;

        /// <summary>主ボタンの見出し（テスト用）。</summary>
        public string PrimaryLabel
            => _primaryButton != null ? _primaryButton.GetComponentInChildren<Text>().text : string.Empty;

        /// <summary>主ボタン（テスト用・<see cref="InvokePrimary"/> 経由で押す）。</summary>
        public Button PrimaryButton => _primaryButton;

        /// <summary>副ボタン（テスト用）。</summary>
        public Button SecondaryButton => _secondaryButton;

        /// <summary>キャンセルボタン（テスト用）。</summary>
        public Button CancelButton => _cancelButton;

        /// <summary>副ボタンが見えているか（テスト用）。</summary>
        public bool IsSecondaryVisible => _secondaryButton != null && _secondaryButton.gameObject.activeSelf;

        /// <summary>
        /// 理由に応じた文言とボタン構成へ切り替える。<c>AppRoot</c> が
        /// <see cref="AppStateMachine.ConfirmRequested"/> で呼ぶ。
        /// </summary>
        public void Show(ConfirmReason reason)
        {
            EnsureBuilt();
            _reason = reason;

            _message.text = MessageFor(reason);
            _primaryButton.GetComponentInChildren<Text>().text = PrimaryLabelFor(reason);
            _secondaryButton.GetComponentInChildren<Text>().text = SecondaryLabelFor(reason);

            // キャンセルは理由に依らず同じ文言（設計 05 §3.4.5 の Dialog_Cancel）。
            // ここで代入するのは、Show が「本文とボタン見出しを理由に合わせる唯一の入口」だから
            // （BuildUi で固定すると言語切替に追随しない）。
            _cancelButton.GetComponentInChildren<Text>().text = UiStrings.Get(UiStringId.Dialog_Cancel);

            // ResetOrigin と AlignYaw は「実行 / キャンセル」の 2 択。RestoreAutosave は
            // 「復元する / 復元しない」の 2 択で、どちらもユーザーの意思を必要とする。
            // Leave / Quit は 3 択。ここも網羅 switch で書く（`reason != ResetOrigin` の否定形は
            // 「新しい理由が黙って副ボタン付きになる」既定値になる。FIX-A）。
            _secondaryButton.gameObject.SetActive(HasSecondaryButton(reason));
            _cancelButton.gameObject.SetActive(true);
        }

        /// <summary>主ボタンを押す（実 UI と同じ経路。<c>onClick</c> を叩く）。</summary>
        public void InvokePrimary()
        {
            EnsureBuilt();
            _primaryButton.onClick.Invoke();
        }

        /// <summary>副ボタンを押す（実 UI と同じ経路）。</summary>
        public void InvokeSecondary()
        {
            EnsureBuilt();
            _secondaryButton.onClick.Invoke();
        }

        /// <summary>副ボタンを出すか。<c>ResetOrigin</c> と <c>AlignYaw</c> が「実行 / キャンセル」の 2 択。</summary>
        private static bool HasSecondaryButton(ConfirmReason reason)
        {
            return reason switch
            {
                ConfirmReason.ResetOrigin => false,
                ConfirmReason.AlignYaw => false,
                ConfirmReason.RestoreAutosave => true,
                ConfirmReason.QuitApplication => true,
                ConfirmReason.LeaveWorldEditing => true
            };
        }

        /// <summary>主ボタンの見出し。設計 03 §5.6 の文言表。</summary>
        /// <remarks>
        /// <b>既定ラベルを書かない（レビュー指摘 FIX-A）。</b><see cref="ConfirmReason"/> を
        /// 増やしたら CS8509（switch 式が全値を扱っていない）でコンパイルが止まる。
        /// 以前は既定ラベルがあり、新しい理由が黙って「保存して終了」になった。
        /// <para>
        /// <b>文言は <see cref="UiStrings"/> から引く（設計 05 §10.2）。</b>ここは
        /// 「理由 → 文字列 ID」の対応表であり、<b>呼ぶたびに現在言語の文言が返る</b>。
        /// </para>
        /// </remarks>
        public static string PrimaryLabelFor(ConfirmReason reason)
        {
            return UiStrings.Get(reason switch
            {
                ConfirmReason.ResetOrigin => UiStringId.Dialog_ResetOrigin_Primary,
                ConfirmReason.AlignYaw => UiStringId.Dialog_AlignYaw_Primary,
                ConfirmReason.RestoreAutosave => UiStringId.Dialog_RestoreAutosave_Primary,
                ConfirmReason.QuitApplication => UiStringId.Dialog_Quit_Primary,
                ConfirmReason.LeaveWorldEditing => UiStringId.Dialog_Leave_Primary
            });
        }

        /// <summary>副ボタンの見出し（<c>ResetOrigin</c> では出さない）。</summary>
        /// <remarks>
        /// <para>
        /// ここも既定ラベル相当（三項演算子の false 側）を書かない。
        /// 新しい理由が黙って「保存せずに終了」になるのを避ける（FIX-A）。
        /// </para>
        /// <para>
        /// <b>副ボタンを出さない理由（<c>ResetOrigin</c> / <c>AlignYaw</c>）は
        /// <see cref="UiStringId.Dialog_Cancel"/> を返す（設計 05 §3.5）。</b>
        /// 以前は表示されない「保存せずに終了」を持っていたが、意味が通らないうえ、
        /// キーを 2 つ無駄に消費していた。表示はされないが
        /// <c>GetComponentInChildren&lt;Text&gt;</c> が非 null を返す前提は保つ必要がある
        /// （<c>ConfirmDialogTests</c> が副ラベルを読む）ので、<b>空文字にはしない</b>。
        /// </para>
        /// </remarks>
        public static string SecondaryLabelFor(ConfirmReason reason)
        {
            return UiStrings.Get(reason switch
            {
                ConfirmReason.RestoreAutosave => UiStringId.Dialog_RestoreAutosave_Secondary,

                // 副ボタンを出さない 2 値。意味は「実行 / キャンセル」の 2 択なので Cancel。
                ConfirmReason.ResetOrigin => UiStringId.Dialog_Cancel,
                ConfirmReason.AlignYaw => UiStringId.Dialog_Cancel,

                ConfirmReason.QuitApplication => UiStringId.Dialog_Quit_Secondary,
                ConfirmReason.LeaveWorldEditing => UiStringId.Dialog_Leave_Secondary
            });
        }

        /// <summary>理由ごとの文言。設計 03 §5.6 の表。</summary>
        /// <remarks>
        /// <b>既定ラベルを書かない（レビュー指摘 FIX-A）。</b>理由を増やしたら
        /// CS8509 でコンパイルが止まる（新しい確認の文言を書き忘れたまま出荷しない）。
        /// <para>
        /// <b>本文は <see cref="UiStrings"/> の <c>Dialog_*_Message</c>（設計 05 §3.4.5）。</b>
        /// 改行は <c>\n</c>（<c>UiFactory.CreateText</c> は <c>supportRichText = false</c> で
        /// <c>&lt;br&gt;</c> を使えない）。
        /// </para>
        /// </remarks>
        public static string MessageFor(ConfirmReason reason)
        {
            return UiStrings.Get(reason switch
            {
                ConfirmReason.QuitApplication => UiStringId.Dialog_Quit_Message,
                ConfirmReason.ResetOrigin => UiStringId.Dialog_ResetOrigin_Message,

                // 「セル座標は変わりません」だけだと「何も動かない」と誤解される。
                // 実際には Origin からの距離に比例して動く（5m 先を 90° で約 7.07m）。
                // 3 行 = 72px に収める（ConfirmDialogView のメッセージ欄の上限）。
                ConfirmReason.AlignYaw => UiStringId.Dialog_AlignYaw_Message,

                // 「保存済みを読み込むと反映できます」のような嘘を書かない。
                // オートセーブは worlds/ とは別ファイルで、復元はこのボタンでしか起きない。
                ConfirmReason.RestoreAutosave => UiStringId.Dialog_RestoreAutosave_Message,

                ConfirmReason.LeaveWorldEditing => UiStringId.Dialog_Leave_Message
            });
        }

        /// <summary>
        /// 言語切替後の追加処理。<b>現在の理由で <see cref="Show"/> を呼び直す</b>（設計 05 §7.4）。
        /// </summary>
        /// <remarks>
        /// <b><see cref="Show"/> は <c>text</c> の代入だけを行う</b>（GameObject を作らない）ので、
        /// 表示中のダイアログでも安全に呼べる。本文とボタン見出しは<b>理由で決まる</b>ため、
        /// <see cref="PanelView.BindText(Text, UiStringId)"/> の登録簿では追随できない。
        /// </remarks>
        protected override void OnApplyLanguage()
        {
            Show(_reason);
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

            _message = UiFactory.CreateText(
                Body, "Message", string.Empty, 20, TextAnchor.MiddleCenter);
            PlaceTop(_message.rectTransform, 20f, 92f, 20f, 20f);

            const float buttonHeight = 48f;
            const float gap = 8f;

            // 3 ボタンの幅は**均等にしない**（実測にもとづく）。
            // 均等 112px（内寸 96px）では、日本語「保存せずに終了」= 126px / 英語
            // "Discard & Exit" = 121px が 1 行に収まらず、`horizontalOverflow = Wrap` で
            // 2 行目がボタン枠（48px）からはみ出していた。3 ボタンを均等に 126px 以上へ
            // 広げると 3 * 142 + 16 = 442 > 400 で**パネル幅を超える**ため、
            // 「必要な幅はラベルごとに違う」ことを座標に反映する。
            //   primary  118 - 8 = 110 >= ja「保存して終了」108 / en "Save & Quit" 103
            //   secondary 136 - 8 = 128 >= ja「保存せずに終了」126 / en "Discard & Exit" 121
            //   cancel    100 - 8 =  92 >= ja「キャンセル」90
            // 合計 370 + 間隔 16 = 386 → 左右マージン 15px ずつ（実測）。
            float totalWidth = PrimaryButtonWidth + SecondaryButtonWidth + CancelButtonWidth + gap * 2f;
            float left = (PanelWidth - totalWidth) * 0.5f;

            _primaryButton = UiFactory.CreateButton(Body, "PrimaryButton", string.Empty, 18, UiFactory.SelectedColor);
            PlaceBottom(_primaryButton.GetComponent<RectTransform>(), left, 24f, PrimaryButtonWidth, buttonHeight);
            NarrowLabel(_primaryButton);

            _secondaryButton = UiFactory.CreateButton(Body, "SecondaryButton", string.Empty, 18);
            PlaceBottom(
                _secondaryButton.GetComponent<RectTransform>(),
                left + PrimaryButtonWidth + gap,
                24f,
                SecondaryButtonWidth,
                buttonHeight);
            NarrowLabel(_secondaryButton);

            _cancelButton = UiFactory.CreateButton(Body, "CancelButton", string.Empty, 18);
            PlaceBottom(
                _cancelButton.GetComponent<RectTransform>(),
                left + PrimaryButtonWidth + SecondaryButtonWidth + gap * 2f,
                24f,
                CancelButtonWidth,
                buttonHeight);
            NarrowLabel(_cancelButton);

            _primaryButton.onClick.AddListener(() => PrimaryRequested?.Invoke());
            _secondaryButton.onClick.AddListener(() => SecondaryRequested?.Invoke());
            _cancelButton.onClick.AddListener(() => CancelRequested?.Invoke());

            Show(ConfirmReason.LeaveWorldEditing);
        }

        /// <summary>主ボタンの幅（px）。内寸 = 幅 - 8（<see cref="ButtonLabelPadding"/> の左右）。</summary>
        private const float PrimaryButtonWidth = 118f;

        /// <summary>副ボタンの幅（px）。</summary>
        private const float SecondaryButtonWidth = 136f;

        /// <summary>キャンセルボタンの幅（px）。</summary>
        private const float CancelButtonWidth = 100f;

        /// <summary>
        /// ボタン見出しの左右内側（px）。<see cref="UiFactory.CreateButton"/> の既定は 8px。
        /// </summary>
        /// <remarks>
        /// <b>8 → 4 へ詰めた理由（実測）:</b> パネル幅 400px に 3 ボタン + 間隔 16px を置くと、
        /// 左右マージン 12px を残した場合に使える幅は 376px（1 ボタン平均 120px）。
        /// 既定の内側 8px では内寸 104px となり、日本語「保存せずに終了」126px /
        /// 英語 "Discard &amp; Exit" 121px が<b>折り返す</b>。左右 4px に詰めて
        /// 幅 136px の副ボタンで内寸 128px を確保する。
        /// <b><see cref="UiFactory"/> は変更していない</b>（他のボタンへの影響 0。言語ボタンと同じ流儀 = 設計 05 §15.2 逸脱 E11）。
        /// </remarks>
        private const float ButtonLabelPadding = 4f;

        /// <summary>
        /// ボタン見出しの左右内側を <see cref="ButtonLabelPadding"/> に詰める。
        /// </summary>
        /// <remarks>
        /// 上下は <see cref="UiFactory.CreateButton"/> の既定（2px）のまま。
        /// 1 か所（<c>BuildUi</c>）から 3 ボタンすべてに適用する。
        /// </remarks>
        private static void NarrowLabel(Button button)
        {
            Text label = button.GetComponentInChildren<Text>();
            if (label == null) return;

            RectTransform rect = label.rectTransform;
            rect.offsetMin = new Vector2(ButtonLabelPadding, 2f);
            rect.offsetMax = new Vector2(-ButtonLabelPadding, -2f);
        }

        /// <summary>パネル下端から <paramref name="bottom"/> px 上に、左から <paramref name="left"/> px の位置で置く。</summary>
        private static void PlaceBottom(RectTransform rect, float left, float bottom, float width, float height)
        {
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 0f);
            rect.pivot = new Vector2(0f, 0f);
            rect.anchoredPosition = new Vector2(left, bottom);
            rect.sizeDelta = new Vector2(width, height);
        }
    }
}
