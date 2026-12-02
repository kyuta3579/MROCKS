namespace Mrocks.App.UI
{
    using System;
    using UnityEngine;
    using UnityEngine.UI;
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
        /// </remarks>
        public static string PrimaryLabelFor(ConfirmReason reason)
        {
            return reason switch
            {
                ConfirmReason.ResetOrigin => "実行",
                ConfirmReason.AlignYaw => "実行",
                ConfirmReason.RestoreAutosave => "復元する",
                ConfirmReason.QuitApplication => "保存して終了",
                ConfirmReason.LeaveWorldEditing => "保存して終了"
            };
        }

        /// <summary>副ボタンの見出し（<c>ResetOrigin</c> では出さない）。</summary>
        /// <remarks>
        /// ここも既定ラベル相当（三項演算子の false 側）を書かない。
        /// 新しい理由が黙って「保存せずに終了」になるのを避ける（FIX-A）。
        /// </remarks>
        public static string SecondaryLabelFor(ConfirmReason reason)
        {
            return reason switch
            {
                ConfirmReason.RestoreAutosave => "復元しない",
                ConfirmReason.ResetOrigin => "保存せずに終了",
                // 副ボタンは出さない（HasSecondaryButton == false）が、網羅のため値を置く。
                // GetComponentInChildren で取得されるので null にしない。
                ConfirmReason.AlignYaw => "保存せずに終了",
                ConfirmReason.QuitApplication => "保存せずに終了",
                ConfirmReason.LeaveWorldEditing => "保存せずに終了"
            };
        }

        /// <summary>理由ごとの文言。設計 03 §5.6 の表。</summary>
        /// <remarks>
        /// <b>既定ラベルを書かない（レビュー指摘 FIX-A）。</b>理由を増やしたら
        /// CS8509 でコンパイルが止まる（新しい確認の文言を書き忘れたまま出荷しない）。
        /// </remarks>
        public static string MessageFor(ConfirmReason reason)
        {
            return reason switch
            {
                ConfirmReason.QuitApplication =>
                    "保存していない変更があります。\n保存してから終了しますか？",

                ConfirmReason.ResetOrigin =>
                    "原点を現在位置に設定し直します。\nブロックは最大 0.25m 移動します。よろしいですか？",

                // 「セル座標は変わりません」だけだと「何も動かない」と誤解される。
                // 実際には Origin からの距離に比例して動く（5m 先を 90° で約 7.07m）。
                // 3 行 = 72px に収める（ConfirmDialogView のメッセージ欄の上限）。
                ConfirmReason.AlignYaw =>
                    "Z 軸を正面に合わせます。\n置いたブロックは回転して動きます。\n" +
                    "元に戻すボタンはありません。",

                // 「保存済みを読み込むと反映できます」のような嘘を書かない。
                // オートセーブは worlds/ とは別ファイルで、復元はこのボタンでしか起きない。
                ConfirmReason.RestoreAutosave =>
                    "前回の未保存の変更が自動保存されています。\n復元して編集を続けますか？\n" +
                    "「復元しない」を選ぶと破棄されます。",

                ConfirmReason.LeaveWorldEditing =>
                    "保存していない変更があります。\n保存しますか？"
            };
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

            const float buttonWidth = 112f;
            const float buttonHeight = 48f;
            const float gap = 8f;
            float totalWidth = buttonWidth * 3f + gap * 2f;
            float left = (PanelWidth - totalWidth) * 0.5f;

            _primaryButton = UiFactory.CreateButton(Body, "PrimaryButton", "保存して終了", 18, UiFactory.SelectedColor);
            PlaceBottom(_primaryButton.GetComponent<RectTransform>(), left, 24f, buttonWidth, buttonHeight);

            _secondaryButton = UiFactory.CreateButton(Body, "SecondaryButton", "保存せずに終了", 18);
            PlaceBottom(_secondaryButton.GetComponent<RectTransform>(), left + buttonWidth + gap, 24f, buttonWidth, buttonHeight);

            _cancelButton = UiFactory.CreateButton(Body, "CancelButton", "キャンセル", 18);
            PlaceBottom(_cancelButton.GetComponent<RectTransform>(), left + (buttonWidth + gap) * 2f, 24f, buttonWidth, buttonHeight);

            _primaryButton.onClick.AddListener(() => PrimaryRequested?.Invoke());
            _secondaryButton.onClick.AddListener(() => SecondaryRequested?.Invoke());
            _cancelButton.onClick.AddListener(() => CancelRequested?.Invoke());

            Show(ConfirmReason.LeaveWorldEditing);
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
