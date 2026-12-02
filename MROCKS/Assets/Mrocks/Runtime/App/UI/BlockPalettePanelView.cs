namespace Mrocks.App.UI
{
    using System;
    using System.Collections.Generic;
    using UnityEngine;
    using UnityEngine.UI;
    using Mrocks.App.Interaction;
    using Mrocks.App.Localization;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>
    /// ブロックの色・サイズ・透明度を選ぶパレット。設計 03 §3.3。
    /// </summary>
    /// <remarks>
    /// <para>構成（設計 03 §3.3）:</para>
    /// <code>
    /// 480x400 px
    /// ├── Header "[MROCKS] ブロック"
    /// ├── ModeGroup (配置 / 削除)   ← トリガーの意味
    /// ├── ColorGrid (3x3)          ← BlockColorId 順
    /// ├── SizeRows (X / Y / Z)     ← 6 段階の Toggle
    /// ├── AlphaRow                 ← Slider 0..100
    /// └── PreviewSwatch
    /// </code>
    /// <para>
    /// <b>選択肢は <see cref="BlockSpec"/> から生成し、リテラルを書かない</b>（設計 03 §3.3）。
    /// 色数は <see cref="BlockSpec.ColorCount"/>、サイズ段階は
    /// <see cref="BlockSpec.MinCellsPerAxis"/>..<see cref="BlockSpec.MaxCellsPerAxis"/>、
    /// 透明度は <see cref="BlockSpec.MinAlphaPercent"/>..<see cref="BlockSpec.MaxAlphaPercent"/>。
    /// </para>
    /// <para>
    /// <b>サイズは X/Y/Z の 3 軸を独立に持つ。</b><c>wants.md</c> は「直方体」なので立方体に限らない。
    /// この View は <see cref="SizeCells"/>（<see cref="Int3"/>）を保持し、
    /// <see cref="BlockSizeChanged"/> でそのまま外へ通知する（<c>AppRoot</c> が
    /// <c>BlockPlacementController.CurrentSizeCells</c>（<see cref="Int3"/>）へ流す）。
    /// 3 軸の最大値へ潰す旧 <c>ToUniformCells</c> はユーザー決定（2026-11-29）で削除した。
    /// </para>
    /// <para>
    /// <b>Toggle は <see cref="ToggleGroup"/> で 3 グループ。</b>1 軸につき 1 つだけ選ばれる。
    /// スライダーは <c>wholeNumbers</c> で 1% 刻み（設計 03 §3.3 の「0..100, step 1」）。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class BlockPalettePanelView : PanelView
    {
        /// <summary>パネルの幅（px）。設計 03 §3.2。</summary>
        public const float PanelWidth = 480f;

        /// <summary>パネルの高さ（px）。設計 03 §3.2。モードトグル 1 行ぶん 40px を足した。</summary>
        public const float PanelHeight = 400f;

        /// <summary>手元 0.55m に置くので 1px = 0.6mm。</summary>
        protected override float PanelScale => 0.0006f;

        /// <summary>色が変わった。</summary>
        public event Action<BlockColorId> ColorChanged;

        /// <summary>サイズ（セル数、3 軸）が変わった。</summary>
        public event Action<Int3> BlockSizeChanged;

        /// <summary>透明度（%）が変わった。</summary>
        public event Action<int> AlphaChanged;

        /// <summary>配置 / 削除のモードが変わった（ユーザー決定 2026-11-29）。</summary>
        public event Action<PlacementMode> PlacementModeChanged;

        private readonly List<Image> _swatches = new List<Image>(BlockSpec.ColorCount);

        /// <summary>モードトグル（配置 / 削除）。順序は <see cref="PlacementMode"/> の値と同じ。</summary>
        private readonly List<Toggle> _modeToggles = new List<Toggle>(2);

        /// <summary>軸ごとのトグル。</summary>
        private readonly List<Toggle>[] _axisToggles =
        {
            new List<Toggle>(BlockSpec.MaxCellsPerAxis),
            new List<Toggle>(BlockSpec.MaxCellsPerAxis),
            new List<Toggle>(BlockSpec.MaxCellsPerAxis)
        };

        private Text _alphaValueText;
        private Image _previewSwatch;
        private Slider _alphaSlider;

        private BlockColorId _selectedColor = BlockColorId.Green;
        private Int3 _sizeCells = new Int3(
            BlockSpec.MinCellsPerAxis, BlockSpec.MinCellsPerAxis, BlockSpec.MinCellsPerAxis);
        private int _alphaPercent = BlockSpec.MaxAlphaPercent;
        private PlacementMode _placementMode = PlacementMode.Place;

        /// <summary>選択中の色。</summary>
        public BlockColorId SelectedColor => _selectedColor;

        /// <summary>選択中のサイズ（セル数、3 軸）。</summary>
        public Int3 SizeCells => _sizeCells;

        /// <summary>選択中の透明度（%）。</summary>
        public int AlphaPercent => _alphaPercent;

        /// <summary>選択中のトリガーの意味（配置 / 削除）。</summary>
        public PlacementMode SelectedPlacementMode => _placementMode;

        /// <summary>色スウォッチの数（テスト用）。<see cref="BlockSpec.ColorCount"/> と一致する。</summary>
        public int SwatchCount => _swatches.Count;

        /// <summary>1 軸ぶんのトグル数（テスト用）。6 段階と一致する。</summary>
        public int ToggleCountPerAxis
        {
            get
            {
                EnsureBuilt();
                return _axisToggles[0].Count;
            }
        }

        /// <summary>
        /// 軸（0=X / 1=Y / 2=Z）の <paramref name="index"/> 番目のトグル（テスト用）。
        /// </summary>
        public Toggle GetAxisToggle(int axis, int index)
        {
            EnsureBuilt();

            if (axis < 0 || axis >= _axisToggles.Length) return null;

            List<Toggle> toggles = _axisToggles[axis];
            return index >= 0 && index < toggles.Count ? toggles[index] : null;
        }

        /// <summary>透明度スライダー（テスト用）。</summary>
        public Slider AlphaSlider => _alphaSlider;

        /// <summary>モードトグルの数（テスト用）。「配置」「削除」の 2 個。</summary>
        /// <remarks>非アクティブで置かれたパネルは <c>Awake</c> が走らないので、ここで構築を促す。</remarks>
        public int ModeToggleCount
        {
            get
            {
                EnsureBuilt();
                return _modeToggles.Count;
            }
        }

        /// <summary>モードトグルのひとつ（テスト用）。</summary>
        public Toggle GetModeToggle(int index)
        {
            EnsureBuilt();
            return index >= 0 && index < _modeToggles.Count ? _modeToggles[index] : null;
        }

        /// <summary>色グリッドの 1 マスの大きさ（px）。</summary>
        private const float SwatchSize = 40f;

        /// <summary>色グリッドの間隔（px）。</summary>
        private const float SwatchGap = 6f;

        /// <summary>色グリッドの列数（3×3 で 9 色）。</summary>
        private const int ColorColumns = 3;

        /// <summary>サイズ行の高さ（px）。</summary>
        private const float SizeRowHeight = 26f;

        /// <summary>サイズ行の間隔（px）。</summary>
        private const float SizeRowGap = 5f;

        /// <summary>モードトグルの上端（px）。ヘッダーの下。</summary>
        private const float ModesTop = 44f;

        /// <summary>モードトグルの高さ（px）。</summary>
        private const float ModesHeight = 30f;

        /// <summary>色グリッドの上端（px）。ヘッダーの下。</summary>
        private const float ColorGridTop = ModesTop + ModesHeight + 8f;

        /// <summary>色グリッドの高さ（px）。</summary>
        private const float ColorGridHeight = ColorColumns * SwatchSize + (ColorColumns - 1) * SwatchGap;

        /// <summary>サイズ行の上端（px）。</summary>
        private const float SizeRowsTop = ColorGridTop + ColorGridHeight + 10f;

        /// <summary>サイズ行の高さ（px）。</summary>
        private const float SizeRowsHeight = 3f * SizeRowHeight + 2f * SizeRowGap;

        /// <summary>透明度行の上端（px）。</summary>
        private const float AlphaRowTop = SizeRowsTop + SizeRowsHeight + 10f;

        /// <summary>見本の上端（px）。</summary>
        private const float PreviewTop = AlphaRowTop + SizeRowHeight + 8f;

        /// <summary>
        /// 透明度ラベルの幅（px）。
        /// </summary>
        /// <remarks>
        /// <b>64 → 76 へ広げた理由（実測）:</b> 旧値 <c>64</c> は日本語「透明度」（18pt / 54px）を
        /// 前提にしていた。英語 <c>Opacity</c> は <b>18pt で 65px</b> あり 1px 足りず、
        /// <c>horizontalOverflow = Wrap</c> で 2 行（43px）へ折り返してラベル枠 26px を超えていた。
        /// 余裕を見て 76px とする（日本語 54px / 英語 65px のどちらも 1 行）。
        /// </remarks>
        private const float AlphaLabelWidth = 76f;

        /// <summary>
        /// 透明度スライダーの左端（px）。<c>12 + <see cref="AlphaLabelWidth"/></c> の直後から始める。
        /// </summary>
        /// <remarks>
        /// <b>80 → 92 へ動かした理由:</b> ラベルを 64 → 76 に広げたので、
        /// 旧値 <c>80</c> ではスライダーがラベルに 4px 食い込む。ラベル右端（12 + 76 = 88）に
        /// 4px の間隔を足した 92 を開始位置にする。
        /// </remarks>
        private const float AlphaSliderLeft = 92f;

        /// <summary>透明度の数値表示（<c>100%</c>）の幅（px）。</summary>
        private const float AlphaValueWidth = 56f;

        /// <summary>透明度の数値表示の右マージン（px）。</summary>
        private const float AlphaValueRight = 12f;

        /// <summary>透明度の数値表示の左端（px）。右寄せで固定する。</summary>
        private const float AlphaValueLeft = PanelWidth - AlphaValueWidth - AlphaValueRight;

        /// <summary>
        /// 透明度スライダーの幅（px）。<b>数値表示の左端を越えない</b>よう 4px 空ける。
        /// </summary>
        /// <remarks>
        /// 旧式は <c>PanelWidth - 80 - 72</c>（= 328px）と**数値表示の実座標と無関係な数字**だった。
        /// 開始位置（<see cref="AlphaSliderLeft"/>）と数値表示の左端（<see cref="AlphaValueLeft"/>）から
        /// 導く式へ直し、<b>右端が数値表示に食い込まないことを式で保証する</b>。
        /// </remarks>
        private const float AlphaSliderWidth = AlphaValueLeft - AlphaSliderLeft - 4f;

        /// <summary>
        /// 見本ラベルの幅（px）。
        /// </summary>
        /// <remarks>
        /// <b>44 → 68 へ広げた理由（実測）:</b> 旧値 <c>44</c> は日本語「見本」（16pt / 32px）を
        /// 前提にしていた。英語 <c>Preview</c> は <b>16pt で 58px</b> あり、
        /// 2 行（38px）へ折り返してラベル枠 26px を超えていた。
        /// </remarks>
        private const float PreviewLabelWidth = 68f;

        /// <summary>
        /// 見本スウォッチの左端（px）。<c>12 + <see cref="PreviewLabelWidth"/></c> の直後から始める。
        /// </summary>
        /// <remarks><b>60 → 84 へ動かした理由:</b> ラベルを 44 → 68 に広げたため（右端 80 + 間隔 4）。</remarks>
        private const float PreviewSwatchLeft = 84f;

        /// <summary>見本スウォッチの右マージン（px）。</summary>
        private const float PreviewSwatchRight = 12f;

        /// <summary>見本スウォッチの幅（px）。旧式の <c>PanelWidth - 60 - 12</c> を開始位置から導く。</summary>
        private const float PreviewSwatchWidth = PanelWidth - PreviewSwatchLeft - PreviewSwatchRight;

        // ------------------------------------------------------------------
        // 公開 API（外部から状態を流し込む）
        // ------------------------------------------------------------------

        /// <summary>選択状態をまとめて設定する（UI は発火しない）。</summary>
        public void SetSelection(BlockColorId color, Int3 sizeCells, int alphaPercent)
        {
            EnsureBuilt();
            _selectedColor = color;
            _sizeCells = ClampCells(sizeCells);
            _alphaPercent = Mathf.Clamp(
                alphaPercent, BlockSpec.MinAlphaPercent, BlockSpec.MaxAlphaPercent);

            RefreshColorSelection();
            RefreshSizeSelection();
            RefreshAlpha();

            if (_alphaSlider != null) _alphaSlider.SetValueWithoutNotify(_alphaPercent);
        }

        /// <summary>トリガーの意味（配置 / 削除）を UI 発火なしで設定する。</summary>
        public void SetPlacementMode(PlacementMode mode)
        {
            EnsureBuilt();
            _placementMode = mode;
            RefreshModeSelection();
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
            BindText(header, UiStringId.Palette_Header);
            PlaceTop(header.rectTransform, 6f, 34f);

            BuildModeToggles();
            BuildColorGrid();
            BuildSizeRows();
            BuildAlphaRow();
            BuildPreview();

            SetSelection(_selectedColor, _sizeCells, _alphaPercent);
            RefreshModeSelection();
        }

        /// <summary>
        /// 「配置 / 削除」のモードトグル（ユーザー決定 2026-11-29）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>トリガーの意味をここで決める。</b>Minecraft の中核操作（積み上げ）と誤削除の回避を
        /// 両立させるには「配置は常に配置、削除は明示的に選ぶ」しかない（レビュー B-2）。
        /// </para>
        /// <para>
        /// <b>削除を選んだことが分かるよう色を変える。</b>危険な操作なので
        /// <see cref="UiFactory.ErrorColor"/> を選択色に使う（うっかり削除を減らす）。
        /// </para>
        /// </remarks>
        private void BuildModeToggles()
        {
            // PlacementMode の値（Place=0 / Delete=1）の順に並べる。
            // 文言は UiStringId で登録する（設計 05 §7.2。const 配列に文字列を持たない）。
            UiStringId[] labelIds =
            {
                UiStringId.Palette_ModePlace,
                UiStringId.Palette_ModeDelete
            };

            const float gap = 8f;
            float width = (PanelWidth - 24f - gap) * 0.5f;

            var groupGo = new GameObject("ModeGroup", typeof(RectTransform));
            groupGo.layer = UiFactory.UiLayer;
            var groupRect = (RectTransform)groupGo.transform;
            groupRect.SetParent(Body, false);
            groupRect.anchorMin = new Vector2(0f, 1f);
            groupRect.anchorMax = new Vector2(0f, 1f);
            groupRect.pivot = new Vector2(0f, 1f);
            groupRect.anchoredPosition = new Vector2(12f, -ModesTop);
            groupRect.sizeDelta = new Vector2(PanelWidth - 24f, ModesHeight);

            var toggleGroup = groupGo.AddComponent<ToggleGroup>();
            toggleGroup.allowSwitchOff = false;

            for (int i = 0; i < labelIds.Length; i++)
            {
                var mode = (PlacementMode)i;

                Image image = UiFactory.CreatePanel(groupRect, "Mode_" + mode, UiFactory.ButtonColor);
                RectTransform rect = image.rectTransform;
                rect.anchorMin = new Vector2(0f, 0f);
                rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0f, 0.5f);
                rect.anchoredPosition = new Vector2(i * (width + gap), 0f);
                rect.sizeDelta = new Vector2(width, 0f);

                Text caption = UiFactory.CreateText(
                    image.transform, "Label", string.Empty, 18, TextAnchor.MiddleCenter);
                BindText(caption, labelIds[i]);

                RectTransform captionRect = caption.rectTransform;
                captionRect.anchorMin = Vector2.zero;
                captionRect.anchorMax = Vector2.one;
                captionRect.offsetMin = Vector2.zero;
                captionRect.offsetMax = Vector2.zero;

                var toggle = image.gameObject.AddComponent<Toggle>();
                toggle.targetGraphic = image;
                toggle.graphic = null;   // 背景色で選択を表す（サイズのトグルと同じ流儀）。
                toggle.group = toggleGroup;
                toggle.isOn = false;

                PlacementMode captured = mode;
                toggle.onValueChanged.AddListener(isOn =>
                {
                    if (!isOn) return;
                    OnModePressed(captured);
                });

                _modeToggles.Add(toggle);
            }
        }

        /// <summary>9 色のスウォッチを 3×3 に並べる（<see cref="BlockColorId"/> 順）。</summary>
        private void BuildColorGrid()
        {
            float gridWidth = ColorColumns * SwatchSize + (ColorColumns - 1) * SwatchGap;
            float left = (PanelWidth - gridWidth) * 0.5f;

            for (int i = 0; i < BlockSpec.ColorCount; i++)
            {
                var color = (BlockColorId)i;
                int column = i % ColorColumns;
                int row = i / ColorColumns;

                Image image = UiFactory.CreatePanel(Body, "Swatch_" + color, UiFactory.ButtonColor);
                RectTransform rect = image.rectTransform;
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0f, 1f);
                rect.anchoredPosition = new Vector2(
                    left + column * (SwatchSize + SwatchGap),
                    -(ColorGridTop + row * (SwatchSize + SwatchGap)));
                rect.sizeDelta = new Vector2(SwatchSize, SwatchSize);

                var button = image.gameObject.AddComponent<Button>();
                button.targetGraphic = image;

                // 中身の色見本（枠を残して色だけ見せる）。
                Image fill = UiFactory.CreatePanel(image.transform, "Fill", PaletteSpec.Srgb(color));
                RectTransform fillRect = fill.rectTransform;
                fillRect.anchorMin = Vector2.zero;
                fillRect.anchorMax = Vector2.one;
                fillRect.offsetMin = new Vector2(4f, 4f);
                fillRect.offsetMax = new Vector2(-4f, -4f);
                fill.raycastTarget = false;

                BlockColorId captured = color;
                button.onClick.AddListener(() => OnColorPressed(captured));

                _swatches.Add(image);
            }
        }

        /// <summary>X / Y / Z の 3 行 × 6 段階のトグルを並べる。</summary>
        private void BuildSizeRows()
        {
            string[] axisNames = { "X", "Y", "Z" };
            const float labelWidth = 24f;

            float available = PanelWidth - 24f - labelWidth - 8f;
            int steps = BlockSpec.MaxCellsPerAxis - BlockSpec.MinCellsPerAxis + 1;
            float toggleWidth = (available - (steps - 1) * 4f) / steps;

            for (int axis = 0; axis < 3; axis++)
            {
                float rowTop = SizeRowsTop + axis * (SizeRowHeight + SizeRowGap);

                Text label = UiFactory.CreateText(
                    Body, "Axis" + axisNames[axis] + "Label", axisNames[axis], 18, TextAnchor.MiddleCenter);
                RectTransform labelRect = label.rectTransform;
                labelRect.anchorMin = new Vector2(0f, 1f);
                labelRect.anchorMax = new Vector2(0f, 1f);
                labelRect.pivot = new Vector2(0f, 1f);
                labelRect.anchoredPosition = new Vector2(12f, -rowTop);
                labelRect.sizeDelta = new Vector2(labelWidth, SizeRowHeight);

                var groupGo = new GameObject("Axis" + axisNames[axis] + "Group", typeof(RectTransform));
                groupGo.layer = UiFactory.UiLayer;
                var groupRect = (RectTransform)groupGo.transform;
                groupRect.SetParent(Body, false);
                groupRect.anchorMin = new Vector2(0f, 1f);
                groupRect.anchorMax = new Vector2(0f, 1f);
                groupRect.pivot = new Vector2(0f, 1f);
                groupRect.anchoredPosition = new Vector2(12f + labelWidth + 8f, -rowTop);
                groupRect.sizeDelta = new Vector2(available, SizeRowHeight);

                var toggleGroup = groupGo.AddComponent<ToggleGroup>();
                toggleGroup.allowSwitchOff = false;

                for (int step = 0; step < steps; step++)
                {
                    int cells = BlockSpec.MinCellsPerAxis + step;
                    float meters = BlockSpec.CellsToMeters(cells);

                    // Button と Toggle を同じ GameObject に載せると Selectable が二重になるので、
                    // ここは Toggle だけを使う（選択状態の色も Toggle の graphic で表す）。
                    Image image = UiFactory.CreatePanel(groupRect, "Size_" + cells, UiFactory.ButtonColor);
                    RectTransform rect = image.rectTransform;
                    rect.anchorMin = new Vector2(0f, 0.5f);
                    rect.anchorMax = new Vector2(0f, 0.5f);
                    rect.pivot = new Vector2(0f, 0.5f);
                    rect.anchoredPosition = new Vector2(step * (toggleWidth + 4f), 0f);
                    rect.sizeDelta = new Vector2(toggleWidth, SizeRowHeight - 1f);

                    Text caption = UiFactory.CreateText(
                        image.transform, "Label", meters.ToString("0.0"), 15, TextAnchor.MiddleCenter);
                    RectTransform captionRect = caption.rectTransform;
                    captionRect.anchorMin = Vector2.zero;
                    captionRect.anchorMax = Vector2.one;
                    captionRect.offsetMin = Vector2.zero;
                    captionRect.offsetMax = Vector2.zero;

                    var toggle = image.gameObject.AddComponent<Toggle>();
                    toggle.targetGraphic = image;

                    // Toggle の checkmark は使わない（背景色で選択を表す）。graphic = null で
                    // Toggle は targetGraphic の色だけを切り替える。
                    toggle.graphic = null;
                    toggle.group = toggleGroup;
                    toggle.isOn = false;

                    int capturedAxis = axis;
                    int capturedCells = cells;
                    toggle.onValueChanged.AddListener(isOn =>
                    {
                        if (!isOn) return;
                        OnSizePressed(capturedAxis, capturedCells);
                    });

                    _axisToggles[axis].Add(toggle);
                }
            }
        }

        /// <summary>透明度のスライダー行。</summary>
        private void BuildAlphaRow()
        {
            float top = AlphaRowTop;

            Text label = UiFactory.CreateText(Body, "AlphaLabel", string.Empty, 18, TextAnchor.MiddleLeft);
            BindText(label, UiStringId.Palette_AlphaLabel);
            label.rectTransform.anchorMin = new Vector2(0f, 1f);
            label.rectTransform.anchorMax = new Vector2(0f, 1f);
            label.rectTransform.pivot = new Vector2(0f, 1f);
            label.rectTransform.anchoredPosition = new Vector2(12f, -top);
            label.rectTransform.sizeDelta = new Vector2(AlphaLabelWidth, SizeRowHeight);

            _alphaSlider = UiFactory.CreateSlider(
                Body, "AlphaSlider", BlockSpec.MinAlphaPercent, BlockSpec.MaxAlphaPercent);
            RectTransform sliderRect = _alphaSlider.GetComponent<RectTransform>();
            sliderRect.anchorMin = new Vector2(0f, 1f);
            sliderRect.anchorMax = new Vector2(0f, 1f);
            sliderRect.pivot = new Vector2(0f, 1f);
            sliderRect.anchoredPosition = new Vector2(AlphaSliderLeft, -top - 2f);
            sliderRect.sizeDelta = new Vector2(AlphaSliderWidth, SizeRowHeight - 4f);

            _alphaSlider.value = _alphaPercent;
            _alphaSlider.onValueChanged.AddListener(value =>
            {
                _alphaPercent = Mathf.RoundToInt(value);
                RefreshAlphaPreview();
                AlphaChanged?.Invoke(_alphaPercent);
            });

            _alphaValueText = UiFactory.CreateText(Body, "AlphaValue", "100%", 18, TextAnchor.MiddleRight);
            _alphaValueText.rectTransform.anchorMin = new Vector2(0f, 1f);
            _alphaValueText.rectTransform.anchorMax = new Vector2(0f, 1f);
            _alphaValueText.rectTransform.pivot = new Vector2(0f, 1f);
            _alphaValueText.rectTransform.anchoredPosition = new Vector2(AlphaValueLeft, -top);
            _alphaValueText.rectTransform.sizeDelta = new Vector2(AlphaValueWidth, SizeRowHeight);
        }

        /// <summary>選択中の色 × 透明度の見本。</summary>
        private void BuildPreview()
        {
            Text label = UiFactory.CreateText(
                Body, "PreviewLabel", string.Empty, 16, TextAnchor.MiddleLeft, UiFactory.MutedTextColor);
            BindText(label, UiStringId.Palette_PreviewLabel);
            label.rectTransform.anchorMin = new Vector2(0f, 1f);
            label.rectTransform.anchorMax = new Vector2(0f, 1f);
            label.rectTransform.pivot = new Vector2(0f, 1f);
            label.rectTransform.anchoredPosition = new Vector2(12f, -PreviewTop);
            label.rectTransform.sizeDelta = new Vector2(PreviewLabelWidth, 26f);

            _previewSwatch = UiFactory.CreatePanel(Body, "PreviewSwatch", UiFactory.ButtonColor);
            RectTransform rect = _previewSwatch.rectTransform;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(PreviewSwatchLeft, -PreviewTop);
            rect.sizeDelta = new Vector2(PreviewSwatchWidth, 26f);
        }

        // ------------------------------------------------------------------
        // 押下ハンドラ
        // ------------------------------------------------------------------

        private void OnColorPressed(BlockColorId color)
        {
            _selectedColor = color;
            RefreshColorSelection();
            ColorChanged?.Invoke(color);
        }

        private void OnSizePressed(int axis, int cells)
        {
            switch (axis)
            {
                case 0: _sizeCells.X = cells; break;
                case 1: _sizeCells.Y = cells; break;
                default: _sizeCells.Z = cells; break;
            }

            RefreshSizeSelection();
            BlockSizeChanged?.Invoke(_sizeCells);
        }

        private void OnModePressed(PlacementMode mode)
        {
            _placementMode = mode;
            RefreshModeSelection();
            PlacementModeChanged?.Invoke(mode);
        }

        // ------------------------------------------------------------------
        // 表示更新
        // ------------------------------------------------------------------

        private void RefreshColorSelection()
        {
            for (int i = 0; i < _swatches.Count; i++)
            {
                // 枠の色で選択を表す（中身の Fill は常に色そのもの）。
                _swatches[i].color = i == (int)_selectedColor ? UiFactory.SelectedColor : UiFactory.ButtonColor;
            }

            RefreshAlphaPreview();
        }

        private void RefreshSizeSelection()
        {
            SetAxisToggles(0, _sizeCells.X);
            SetAxisToggles(1, _sizeCells.Y);
            SetAxisToggles(2, _sizeCells.Z);
        }

        private void RefreshModeSelection()
        {
            for (int i = 0; i < _modeToggles.Count; i++)
            {
                var mode = (PlacementMode)i;
                bool on = mode == _placementMode;

                _modeToggles[i].SetIsOnWithoutNotify(on);

                if (_modeToggles[i].targetGraphic is Image image)
                {
                    // 削除は危険操作なので、選ばれている間は警告色（うっかり削除を減らす）。
                    image.color = !on
                        ? UiFactory.ButtonColor
                        : mode == PlacementMode.Delete ? UiFactory.ErrorColor : UiFactory.SelectedColor;
                }
            }
        }

        private void SetAxisToggles(int axis, int cells)
        {
            List<Toggle> toggles = _axisToggles[axis];

            for (int i = 0; i < toggles.Count; i++)
            {
                int toggleCells = BlockSpec.MinCellsPerAxis + i;
                bool on = toggleCells == cells;

                toggles[i].SetIsOnWithoutNotify(on);

                // Toggle.graphic を使っていないので、背景 Image の色で選択を表す。
                if (toggles[i].targetGraphic is Image image)
                {
                    image.color = on ? UiFactory.SelectedColor : UiFactory.ButtonColor;
                }
            }
        }

        private void RefreshAlpha()
        {
            if (_alphaSlider != null) _alphaSlider.SetValueWithoutNotify(_alphaPercent);
            RefreshAlphaPreview();
        }

        private void RefreshAlphaPreview()
        {
            if (_alphaValueText != null) _alphaValueText.text = _alphaPercent + "%";

            if (_previewSwatch == null) return;

            Color color = PaletteSpec.Srgb(_selectedColor);
            color.a = Mathf.Clamp01(_alphaPercent / 100f);

            // α 0% でも選んだ色が分かるよう、最低限の不透明度を残す（設計 03 §4.3 の輪郭と同じ考え方）。
            color.a = Mathf.Max(color.a, 0.15f);
            _previewSwatch.color = color;
        }

        private static Int3 ClampCells(Int3 cells)
        {
            return new Int3(
                Mathf.Clamp(cells.X, BlockSpec.MinCellsPerAxis, BlockSpec.MaxCellsPerAxis),
                Mathf.Clamp(cells.Y, BlockSpec.MinCellsPerAxis, BlockSpec.MaxCellsPerAxis),
                Mathf.Clamp(cells.Z, BlockSpec.MinCellsPerAxis, BlockSpec.MaxCellsPerAxis));
        }
    }
}
