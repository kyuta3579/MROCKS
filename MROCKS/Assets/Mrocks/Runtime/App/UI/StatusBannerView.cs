namespace Mrocks.App.UI
{
    using UnityEngine;
    using UnityEngine.UI;

    /// <summary>
    /// トースト（3 秒でフェード）。設計 03 §3.2 / 01 §3.4。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 常駐パネル。状態遷移の成否（「保存しました」「保存に失敗しました」「自動保存を書き出しました」）を
    /// 短く伝える。確認を要する情報（未保存の警告）は <see cref="ConfirmDialogView"/> が担当し、
    /// こちらは<b>読まなくても困らない通知だけ</b>に使う。
    /// </para>
    /// <para>
    /// 600×80 px × 0.0005 = 0.30×0.04 m。視界下 15° に追従させる（設計 01 §3.4）が、MVP では
    /// 目線の少し下に固定で置く（追従は <c>AppRoot</c> が <see cref="UIFollow"/> で行う）。
    /// </para>
    /// <para>
    /// <b>フェードは CanvasGroup の α で行う。</b>テキストと背景の α を個別に触ると
    /// 描画順の都合で片方だけ残る。<c>unscaledDeltaTime</c> で進めるので
    /// <c>Time.timeScale == 0</c> でも消える。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class StatusBannerView : PanelView
    {
        /// <summary>パネルの幅（px）。設計 03 §3.2。</summary>
        public const float PanelWidth = 600f;

        /// <summary>パネルの高さ（px）。設計 03 §3.2。</summary>
        public const float PanelHeight = 80f;

        /// <summary>視界下 1.2m なので 1px = 0.6mm。</summary>
        protected override float PanelScale => 0.0006f;

        /// <summary>表示し続ける時間（秒）。設計 01 §3.4 の「3 秒でフェード」。</summary>
        public const float HoldSeconds = 3f;

        /// <summary>フェードにかける時間（秒）。</summary>
        public const float FadeSeconds = 0.35f;

        private Text _text;
        private CanvasGroup _canvasGroup;
        private float _shownAt = float.NegativeInfinity;
        private bool _isFading;

        /// <summary>現在の文言。</summary>
        public string Message => _text != null ? _text.text : string.Empty;

        /// <summary>表示中か（フェード中も含む）。</summary>
        public bool IsShowing => _canvasGroup != null && _canvasGroup.alpha > 0.001f;

        /// <summary>
        /// トーストを出す。既に表示中なら文言を差し替えてタイマーをリセットする。
        /// </summary>
        public void ShowToast(string message)
        {
            EnsureBuilt();
            if (_text == null) return;

            _text.text = message ?? string.Empty;
            _shownAt = Time.unscaledTime;
            _isFading = false;

            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = 1f;
                _canvasGroup.blocksRaycasts = false;
            }

            if (!gameObject.activeSelf) SetVisible(true);
        }

        /// <summary>即座に隠す。</summary>
        public void HideToast()
        {
            if (_canvasGroup != null) _canvasGroup.alpha = 0f;
            _isFading = false;

            if (gameObject.activeSelf) SetVisible(false);
        }

        // ------------------------------------------------------------------
        // 組み立て
        // ------------------------------------------------------------------

        /// <inheritdoc />
        protected override void BuildUi()
        {
            SetCanvasSize(PanelWidth, PanelHeight);
            EnsureUiCollider();

            _canvasGroup = GetComponent<CanvasGroup>();
            if (_canvasGroup == null) _canvasGroup = gameObject.AddComponent<CanvasGroup>();
            _canvasGroup.blocksRaycasts = false;
            _canvasGroup.interactable = false;

            Image background = UiFactory.CreatePanel(Body, "Backdrop", UiFactory.PanelColor);
            background.raycastTarget = false;
            RectTransform bgRect = background.rectTransform;
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;

            _text = UiFactory.CreateText(Body, "Message", string.Empty, 22, TextAnchor.MiddleCenter);
            RectTransform textRect = _text.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(16f, 4f);
            textRect.offsetMax = new Vector2(-16f, -4f);

            _canvasGroup.alpha = 0f;
        }

        // ------------------------------------------------------------------
        // フェード
        // ------------------------------------------------------------------

        private void Update()
        {
            if (_canvasGroup == null) return;
            if (_canvasGroup.alpha <= 0f && !_isFading) return;

            float elapsed = Time.unscaledTime - _shownAt;

            if (elapsed < HoldSeconds)
            {
                _canvasGroup.alpha = 1f;
                return;
            }

            _isFading = true;

            float fadeProgress = (elapsed - HoldSeconds) / FadeSeconds;
            _canvasGroup.alpha = Mathf.Clamp01(1f - fadeProgress);

            if (_canvasGroup.alpha > 0f) return;

            // 消えきったら非アクティブへ（毎フレームの Update を止める）。
            _isFading = false;
            SetVisible(false);
        }
    }
}
