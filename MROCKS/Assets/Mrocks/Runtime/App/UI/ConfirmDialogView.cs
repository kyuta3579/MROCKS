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
    /// <b>「原点を再設定」だけは 2 択</b>（実行 / キャンセル）。設計 03 §5.6 の文言表に従い
    /// <see cref="ConfirmReason"/> ごとにボタンの見出しを変える。<c>ResetOrigin</c> では
    /// 「保存して続行」「破棄して続行」を隠し、「実行」を出す。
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

        /// <summary>「保存して続行」（<c>ResetOrigin</c> では「実行」）。</summary>
        public event Action SaveRequested;

        /// <summary>「破棄して続行」（<c>ResetOrigin</c> では出さない）。</summary>
        public event Action DiscardRequested;

        /// <summary>「キャンセル」。</summary>
        public event Action CancelRequested;

        private Text _message;
        private Button _saveButton;
        private Button _discardButton;
        private Button _cancelButton;
        private ConfirmReason _reason = ConfirmReason.LeaveWorldEditing;

        /// <summary>現在の表示理由。</summary>
        public ConfirmReason Reason => _reason;

        /// <summary>メッセージ本文（テスト用）。</summary>
        public string MessageText => _message != null ? _message.text : string.Empty;

        /// <summary>「破棄して続行」が見えているか（テスト用）。</summary>
        public bool IsDiscardVisible => _discardButton != null && _discardButton.gameObject.activeSelf;

        /// <summary>
        /// 理由に応じた文言とボタン構成へ切り替える。<c>AppRoot</c> が
        /// <see cref="AppStateMachine.ConfirmRequested"/> で呼ぶ。
        /// </summary>
        public void Show(ConfirmReason reason)
        {
            EnsureBuilt();
            _reason = reason;

            bool isReset = reason == ConfirmReason.ResetOrigin;

            _message.text = MessageFor(reason);
            _saveButton.GetComponentInChildren<Text>().text = isReset ? "実行" : "保存して終了";
            _discardButton.GetComponentInChildren<Text>().text = "保存せずに終了";

            _discardButton.gameObject.SetActive(!isReset);
            _cancelButton.gameObject.SetActive(true);
        }

        /// <summary>理由ごとの文言。設計 03 §5.6 の表。</summary>
        public static string MessageFor(ConfirmReason reason)
        {
            switch (reason)
            {
                case ConfirmReason.QuitApplication:
                    return "保存していない変更があります。\n保存してから終了しますか？";

                case ConfirmReason.ResetOrigin:
                    return "原点を現在位置に設定し直します。\nブロックは最大 0.25m 移動します。よろしいですか？";

                case ConfirmReason.LeaveWorldEditing:
                default:
                    return "保存していない変更があります。\n保存しますか？";
            }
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

            _saveButton = UiFactory.CreateButton(Body, "SaveButton", "保存して終了", 18, UiFactory.SelectedColor);
            PlaceBottom(_saveButton.GetComponent<RectTransform>(), left, 24f, buttonWidth, buttonHeight);

            _discardButton = UiFactory.CreateButton(Body, "DiscardButton", "保存せずに終了", 18);
            PlaceBottom(_discardButton.GetComponent<RectTransform>(), left + buttonWidth + gap, 24f, buttonWidth, buttonHeight);

            _cancelButton = UiFactory.CreateButton(Body, "CancelButton", "キャンセル", 18);
            PlaceBottom(_cancelButton.GetComponent<RectTransform>(), left + (buttonWidth + gap) * 2f, 24f, buttonWidth, buttonHeight);

            _saveButton.onClick.AddListener(() => SaveRequested?.Invoke());
            _discardButton.onClick.AddListener(() => DiscardRequested?.Invoke());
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
