namespace Mrocks.App.UI
{
    using UnityEngine;

    /// <summary>
    /// uGUI（レガシー <see cref="UnityEngine.UI.Text"/>）用のフォント供給。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ TMP ではなくレガシー Text か:</b>このプロジェクトには <c>TMP_Settings</c> アセットも
    /// TMP のフォールバックフォントも存在しない（実測: <c>TMP_Settings.instance == null</c>、
    /// <c>Assets/TextMesh Pro/</c> 未生成）。<c>TextMeshProUGUI</c> を置くと TMP が
    /// 「Settings asset not found」で描画を止める。TMP Essentials の生成はアセットの追加を伴い、
    /// MVP のスコープ外なので、<b>uGUI 標準の <see cref="UnityEngine.UI.Text"/> を使う</b>。
    /// </para>
    /// <para>
    /// <b>日本語を出すために OS フォントを動的生成する。</b><see cref="Font.CreateDynamicFontFromOSFont(string[], int)"/>
    /// が返すフォントはアセットではないためプレハブへは保存できない（実行時に必ず差し替える）。
    /// </para>
    /// <para>
    /// <b>失敗をキャッシュしない。</b><see cref="Font.CreateDynamicFontFromOSFont(string[], int)"/> は
    /// シーンの読み込み直後などフォントの準備が整う前に <c>null</c> を返すことがある（Editor で実測）。
    /// 一度 <c>null</c> を掴んだままにすると全パネルの文字が永久に消えるため、<b>null のときは
    /// キャッシュせず次回リトライする</b>。フォールバックは組み込みフォント →
    /// ロード済みフォントのいずれか。
    /// </para>
    /// </remarks>
    public static class UiFont
    {
        /// <summary>uGUI の <c>Text.fontSize</c> と揃える既定サイズ。</summary>
        public const int DefaultSize = 24;

        /// <summary>OS フォントの候補。先頭から順に探す（見つかったものを使う）。</summary>
        private static readonly string[] CandidateNames =
        {
            "Hiragino Sans",        // macOS（Editor）
            "HiraginoSans-W3",
            "Noto Sans CJK JP",     // Linux / Android 系
            "Noto Sans JP",
            "Droid Sans Fallback",  // Android の日本語フォールバック
            "sans-serif",
            "Arial"
        };

        private static Font _cached;

        /// <summary>解決を試みた累計回数（診断用）。</summary>
        public static int ResolveCount { get; private set; }

        /// <summary>
        /// 表示用フォント。解決できるまで毎回試す（<c>null</c> はキャッシュしない）。
        /// </summary>
        public static Font Get()
        {
            if (_cached != null) return _cached;

            ResolveCount++;

            try
            {
                _cached = Font.CreateDynamicFontFromOSFont(CandidateNames, DefaultSize);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[MROCKS] OS フォントを作れませんでした: {e.Message}");
                _cached = null;
            }

            if (_cached != null) return _cached;

            _cached = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_cached != null) return _cached;

            // 最後の手段: 既にロード済みのフォントを 1 つ借りる（Inter / System 等が常にある）。
            Font[] loaded = Resources.FindObjectsOfTypeAll<Font>();
            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] == null) continue;
                _cached = loaded[i];
                break;
            }

            if (_cached == null)
            {
                Debug.LogError("[MROCKS] 表示用フォントを解決できませんでした。UI の文字が描画されません。");
            }

            return _cached;
        }

        /// <summary>
        /// <paramref name="texts"/> の <c>font</c> を <see cref="Get"/> のフォントへ差し替える。
        /// null 要素は無視する。
        /// </summary>
        public static void ApplyTo(params UnityEngine.UI.Text[] texts)
        {
            Font font = Get();
            if (font == null) return;

            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i] == null) continue;
                texts[i].font = font;
            }
        }
    }
}
