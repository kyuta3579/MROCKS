namespace Mrocks.App.UI
{
    using UnityEngine;
    using UnityEngine.UI;

    /// <summary>
    /// uGUI の要素をコードで組み立てる小さな工場。設計 03 §3.2〜§3.5 の各パネルが使う。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜコードで組むか:</b>パネル 5 種の中身（色スウォッチ 9 個、サイズ 3 軸 × 6 段階 = 18 個 の
    /// トグル、ワールド一覧の可変行数）は<b>仕様値から生成する</b>必要がある。プレハブに手で並べると
    /// <see cref="Mrocks.Core.Spec.BlockSpec"/> を変えたときに UI だけ追随せず、設計 03 §3.3 の
    /// 「リテラルを書かない」規約に反する。土台（<c>PointableCanvas</c> / <c>PokeInteractable</c> /
    /// <c>RayInteractable</c> / 板ポリゴン）は既存プレハブ <c>EmptyUIBackplateWithCanvas</c> の
    /// インスタンスをそのまま使い、<b>中身だけ</b>をここで作る。
    /// </para>
    /// <para>
    /// <b>レイアウトは LayoutGroup を使わず、アンカー + <c>anchoredPosition</c> で明示的に置く。</b>
    /// LayoutGroup は再構築のタイミングが読みにくく、PlayMode テストで「1 フレーム後にしか
    /// 正しい位置にならない」問題を生む。パネル寸法は固定（設計 03 §3.2）なので手計算で足りる。
    /// </para>
    /// <para>すべて <c>Layer 5 (UI)</c> に置く。配置レイの <c>IsOverUI</c> 判定がこの層を見る。</para>
    /// </remarks>
    public static class UiFactory
    {
        /// <summary>UI のレイヤ番号（<c>UnityEngine.LayerMask.NameToLayer("UI")</c> と一致）。</summary>
        public const int UiLayer = 5;

        /// <summary>パネル背景の色。</summary>
        /// <remarks>
        /// <b>不透明に近い濃色にする理由:</b>パススルー越しの実空間は明るさが一定しない。
        /// α を下げると背景に溶けて文字が読めなくなる（Simulator では背景が黒なので特に顕著）。
        /// </remarks>
        public static readonly Color PanelColor = new Color(0.13f, 0.15f, 0.20f, 0.97f);

        /// <summary>パネル上部のアクセント帯の色。</summary>
        public static readonly Color AccentColor = new Color(0.20f, 0.62f, 0.90f, 1f);

        /// <summary>ボタンの通常色。</summary>
        public static readonly Color ButtonColor = new Color(0.20f, 0.24f, 0.34f, 1f);

        /// <summary>選択中のボタン / トグルの色。</summary>
        public static readonly Color SelectedColor = new Color(0.20f, 0.62f, 0.90f, 1f);

        /// <summary>本文の色。</summary>
        public static readonly Color TextColor = new Color(0.94f, 0.95f, 0.97f, 1f);

        /// <summary>補助テキストの色。</summary>
        public static readonly Color MutedTextColor = new Color(0.62f, 0.66f, 0.72f, 1f);

        /// <summary>エラー表示の色。</summary>
        public static readonly Color ErrorColor = new Color(1f, 0.38f, 0.38f, 1f);

        /// <summary>空の <see cref="RectTransform"/> を作る。</summary>
        public static RectTransform CreateRect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = UiLayer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, worldPositionStays: false);
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
            rect.localPosition = Vector3.zero;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(100f, 30f);
            return rect;
        }

        /// <summary>親いっぱいに広がる <see cref="RectTransform"/> を作る。</summary>
        public static RectTransform CreateStretch(Transform parent, string name, float inset = 0f)
        {
            RectTransform rect = CreateRect(parent, name);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
            return rect;
        }

        /// <summary>上端を基準に、上から <paramref name="top"/> px 下げた位置へ置く。</summary>
        public static RectTransform PlaceTop(RectTransform rect, float top, float height, float left = 12f, float right = 12f)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(left, 0f);
            rect.offsetMax = new Vector2(-right, 0f);
            rect.anchoredPosition = new Vector2((left - right) * 0.5f, -top);
            rect.sizeDelta = new Vector2(-(left + right), height);
            return rect;
        }

        /// <summary>背景画像を持つ要素を作る。</summary>
        public static Image CreatePanel(Transform parent, string name, Color color)
        {
            RectTransform rect = CreateRect(parent, name);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = true;
            return image;
        }

        /// <summary>テキストを作る（フォントは <see cref="UiFont"/> で解決する）。</summary>
        public static Text CreateText(
            Transform parent,
            string name,
            string content,
            int fontSize = 22,
            TextAnchor anchor = TextAnchor.MiddleLeft,
            Color? color = null)
        {
            RectTransform rect = CreateRect(parent, name);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = UiFont.Get();
            text.fontSize = fontSize;
            text.alignment = anchor;
            text.color = color ?? TextColor;
            text.text = content;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.supportRichText = false;
            return text;
        }

        /// <summary>
        /// ラベル付きボタンを作る。押下は <c>button.onClick</c> で受ける。
        /// </summary>
        public static Button CreateButton(
            Transform parent,
            string name,
            string label,
            int fontSize = 22,
            Color? background = null)
        {
            Image image = CreatePanel(parent, name, background ?? ButtonColor);

            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;

            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f, 1f);
            colors.pressedColor = new Color(0.75f, 0.78f, 0.85f, 1f);
            colors.selectedColor = new Color(1.1f, 1.1f, 1.1f, 1f);
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;

            Text text = CreateText(image.transform, "Label", label, fontSize, TextAnchor.MiddleCenter);
            RectTransform textRect = text.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(8f, 2f);
            textRect.offsetMax = new Vector2(-8f, -2f);

            return button;
        }

        /// <summary>
        /// トグルを作る（背景 + チェック + ラベル）。<c>onValueChanged</c> で受ける。
        /// </summary>
        public static Toggle CreateToggle(Transform parent, string name, string label, int fontSize = 20)
        {
            RectTransform root = CreateRect(parent, name);
            var toggle = root.gameObject.AddComponent<Toggle>();

            Image background = CreatePanel(root, "Background", ButtonColor);
            RectTransform bgRect = background.rectTransform;
            bgRect.anchorMin = new Vector2(0f, 0.5f);
            bgRect.anchorMax = new Vector2(0f, 0.5f);
            bgRect.pivot = new Vector2(0f, 0.5f);
            bgRect.anchoredPosition = new Vector2(2f, 0f);
            bgRect.sizeDelta = new Vector2(26f, 26f);

            Image check = CreatePanel(background.transform, "Checkmark", SelectedColor);
            RectTransform checkRect = check.rectTransform;
            checkRect.anchorMin = new Vector2(0.5f, 0.5f);
            checkRect.anchorMax = new Vector2(0.5f, 0.5f);
            checkRect.sizeDelta = new Vector2(16f, 16f);

            Text text = CreateText(root, "Label", label, fontSize, TextAnchor.MiddleLeft);
            RectTransform textRect = text.rectTransform;
            textRect.anchorMin = new Vector2(0f, 0f);
            textRect.anchorMax = new Vector2(1f, 1f);
            textRect.offsetMin = new Vector2(36f, 0f);
            textRect.offsetMax = Vector2.zero;

            toggle.targetGraphic = background;
            toggle.graphic = check;
            toggle.isOn = false;

            return toggle;
        }

        /// <summary>
        /// 数値スライダーを作る。<c>wholeNumbers = true</c> で整数刻み。
        /// </summary>
        public static Slider CreateSlider(Transform parent, string name, float min, float max)
        {
            RectTransform root = CreateRect(parent, name);
            var slider = root.gameObject.AddComponent<Slider>();

            Image background = CreatePanel(root, "Background", new Color(0.16f, 0.18f, 0.24f, 1f));
            RectTransform bgRect = background.rectTransform;
            bgRect.anchorMin = new Vector2(0f, 0.5f);
            bgRect.anchorMax = new Vector2(1f, 0.5f);
            bgRect.offsetMin = new Vector2(0f, -6f);
            bgRect.offsetMax = new Vector2(0f, 6f);

            RectTransform fillArea = CreateRect(root, "Fill Area");
            fillArea.anchorMin = new Vector2(0f, 0.5f);
            fillArea.anchorMax = new Vector2(1f, 0.5f);
            fillArea.offsetMin = new Vector2(0f, -6f);
            fillArea.offsetMax = new Vector2(0f, 6f);

            Image fill = CreatePanel(fillArea, "Fill", SelectedColor);
            RectTransform fillRect = fill.rectTransform;
            fillRect.anchorMin = new Vector2(0f, 0f);
            fillRect.anchorMax = new Vector2(0f, 1f);
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;

            RectTransform handleArea = CreateRect(root, "Handle Slide Area");
            handleArea.anchorMin = new Vector2(0f, 0.5f);
            handleArea.anchorMax = new Vector2(1f, 0.5f);
            handleArea.offsetMin = new Vector2(0f, -14f);
            handleArea.offsetMax = new Vector2(0f, 14f);

            Image handle = CreatePanel(handleArea, "Handle", Color.white);
            RectTransform handleRect = handle.rectTransform;
            handleRect.anchorMin = new Vector2(0f, 0f);
            handleRect.anchorMax = new Vector2(0f, 1f);
            handleRect.sizeDelta = new Vector2(20f, 0f);

            slider.fillRect = fillRect;
            slider.handleRect = handleRect;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = true;
            slider.value = max;

            return slider;
        }

        /// <summary>
        /// <see cref="ScrollRect"/> 付きの縦スクロール領域を作る。中身は <paramref name="content"/> に入れる。
        /// </summary>
        /// <param name="viewportSize">表示領域の大きさ（px）。</param>
        /// <param name="content">中身を入れる RectTransform（縦に伸ばす）。</param>
        public static ScrollRect CreateScroll(Transform parent, string name, Vector2 viewportSize, out RectTransform content)
        {
            RectTransform root = CreateRect(parent, name);
            root.sizeDelta = viewportSize;

            var scroll = root.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;

            Image viewportImage = CreatePanel(root, "Viewport", new Color(0.05f, 0.06f, 0.08f, 0.85f));
            RectTransform viewport = viewportImage.rectTransform;
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(2f, 2f);
            viewport.offsetMax = new Vector2(-2f, -2f);
            viewportImage.gameObject.AddComponent<RectMask2D>();

            content = CreateRect(viewport, "Content");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, 0f);

            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.spacing = 4f;
            layout.padding = new RectOffset(4, 4, 4, 4);
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;
            layout.childControlHeight = true;
            layout.childControlWidth = true;

            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

            scroll.viewport = viewport;
            scroll.content = content;

            return scroll;
        }

        /// <summary>選択状態を色で表す（選択中のスウォッチ / トグル）。</summary>
        public static void SetSelected(Image image, bool selected)
        {
            if (image == null) return;

            var block = image.gameObject.GetComponent<Button>();
            if (block != null) block.interactable = true;

            image.color = selected ? SelectedColor : ButtonColor;
        }

        /// <summary>RectTransform を固定サイズにする（LayoutGroup の子として並べるとき用）。</summary>
        public static void SetFixedSize(RectTransform rect, float width, float height)
        {
            rect.sizeDelta = new Vector2(width, height);
        }
    }
}
