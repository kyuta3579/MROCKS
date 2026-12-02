namespace Mrocks.App.Localization
{
    using System.Collections.Generic;

    /// <summary>
    /// UI 文字列の正典（日本語 / 英語）。設計 05 §3.4 のキー表をそのまま持つ。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>1 行 = 1 キーで ja と en を並べる理由:</b>言語別ファイルに分けると、
    /// 片方だけ足して<b>片方が空のキー</b>ができる。同じ行に書けば追加漏れが構造的に起きない
    /// （<see cref="UiStringTableTests"/> の T-2 で固定する）。
    /// </para>
    /// <para>
    /// <b>添字 = <see cref="UiStringId"/> の値。</b>したがって enum への追加は<b>末尾だけ</b>にする。
    /// 途中に挿入すると、コンパイルは通るのに<b>別のキーの文言が出る</b>
    /// （<see cref="Count"/> と enum 長の一致を見る T-1 でも検出できない）。
    /// </para>
    /// <para>
    /// <b>空文字を入れない。</b>「何も出さない」を表すのは呼び出し側の分岐（<see cref="UiStringId"/> に
    /// 空文字専用のキーを作らない）。<see cref="UiStringResolver"/> は空を見つけると英語へ、
    /// 英語も空なら空文字を返す（キー名は絶対に返さない）。
    /// </para>
    /// </remarks>
    public static class UiStringTable
    {
        /// <summary>設計 05 §3.3 が定めるキー総数。<b>enum の値数と一致しなければならない</b>（T-1）。</summary>
        public const int ExpectedCount = 70;

        /// <summary>キー総数（= <see cref="Ja"/> の長さ）。</summary>
        public static int Count => JaByKey.Length;

        /// <summary>日本語の文言。添字 = <see cref="UiStringId"/> の値。</summary>
        public static IReadOnlyList<string> Ja => JaByKey;

        /// <summary>英語の文言。添字 = <see cref="UiStringId"/> の値。</summary>
        public static IReadOnlyList<string> En => EnByKey;

        /// <summary>種別（レイアウト予算の選択に使う）。添字 = <see cref="UiStringId"/> の値。</summary>
        public static IReadOnlyList<UiStringKind> Kinds => KindByKey;

        /// <summary>全キーに ja / en の両方が入っているか（空文字・欠落が無いか）。</summary>
        /// <remarks>
        /// 実行時には使わない（<see cref="UiStringResolver"/> が個別にフォールバックする）。
        /// <b>表の健全性をテストから 1 行で確認するため</b>に公開している。
        /// </remarks>
        public static bool IsComplete
        {
            get
            {
                if (JaByKey.Length != EnByKey.Length) return false;

                for (int i = 0; i < JaByKey.Length; i++)
                {
                    if (string.IsNullOrEmpty(JaByKey[i])) return false;
                    if (string.IsNullOrEmpty(EnByKey[i])) return false;
                }

                return true;
            }
        }

        /// <summary>キーの種別。範囲外は <see cref="UiStringKind.Panel"/>。</summary>
        /// <remarks>種別はレイアウト予算のためだけに使うので、範囲外でも例外にしない。</remarks>
        public static UiStringKind KindOf(UiStringId id)
        {
            int index = (int)id;
            return index >= 0 && index < KindByKey.Length ? KindByKey[index] : UiStringKind.Panel;
        }

        // ------------------------------------------------------------------
        // 文言（設計 05 §3.4 の表が正典）
        //
        // {0} {1} {2} はプレースホルダ。ja と en で集合を一致させる（T-5）。
        // 改行は \n（uGUI の Text は supportRichText = false なので <br> は使えない）。
        // ------------------------------------------------------------------

        private static readonly string[] JaByKey =
        {
            // --- Startup（§3.4.1）---
            "新規にワールドを作成",
            "保存済みのワールドを読み込む",
            "保存済みのワールドはありません",
            "終了",
            "{0}   {1}   ブロック {2} 個",
            "読み込むワールドが選択されていません。",

            // --- Palette（§3.4.2）---
            "[MROCKS] ブロック",
            "配置",
            "削除",
            "透明度",
            "見本",
            "緑",
            "赤",
            "青",
            "黄色",
            "オレンジ",
            "ピンク",
            "シアン",
            "白",
            "黒",

            // --- Tool（§3.4.3）---
            "[MROCKS] ツール",
            "● 未保存",
            "グリッド表示",
            "原点を再設定",
            "Z 軸を正面に",
            "保存",
            "編集モードを終了",
            "終了",

            // --- Occlusion（§3.4.4）---
            "遮蔽: ソフト",
            "遮蔽: ハード",
            "遮蔽: オフ",
            "この環境では遮蔽を使えません（Simulator は深度を供給しません）",

            // --- Dialog（§3.4.5）---
            "保存していない変更があります。\n保存してから終了しますか？",
            "原点を現在位置に設定し直します。\nブロックは最大 0.25m 移動します。\nよろしいですか？",
            "Z 軸を正面に合わせます。\n置いたブロックは回転して動きます。\n元に戻すボタンはありません。",
            "前回の未保存の変更が自動保存されています。\n復元して編集を続けますか？\n「復元しない」を選ぶと破棄されます。",
            "保存していない変更があります。\n保存しますか？",
            "キャンセル",
            "実行",
            "実行",
            "復元する",
            "復元しない",
            "保存して終了",
            "保存せずに終了",
            "保存して終了",
            "保存せずに終了",

            // --- Floor / Placement（§3.4.6）---
            "床が未検出です。足下（±10m）に配置できます。",
            "この環境では床の検出が使えません。足下（±10m）に配置できます。",
            "床を検出しました。",
            "そこには置けません（床の上か、ブロックに接する場所に置いてください）",
            "そこには置けません（ブロックが床からはみ出します）",
            "そこには置けません（ブロックが重なります）",

            // --- Common / Toast / 読込失敗（§3.4.7）---
            "読み込み中...",
            "言語",
            "保存しました",
            "保存に失敗しました",
            "原点を再設定しました（セル差分 {0},{1},{2}）",
            "Z 軸を合わせられませんでした。",
            "正面の向きが取れません。水平方向を向いてから押してください。",
            "Z 軸は既に正面を向いています。",
            "Z 軸を正面に合わせました（回転 {0}°）",
            "前回の未保存の変更が自動保存されています（ブロック {0} 個）",
            "オートセーブを読み込めませんでした。破棄しました。",
            "前回の変更を復元しました（ブロック {0} 個・未保存）",
            "{0} 個のブロックが不正のためスキップしました。",
            "ワールドが見つかりません。",
            "ワールドを読み込めませんでした。",
            "ファイルが壊れているため読み込めませんでした。",
            "このアプリより新しい形式のため読み込めませんでした。",
            "ブロックが多すぎるため読み込めませんでした。"
        };

        private static readonly string[] EnByKey =
        {
            // --- Startup ---
            "Create New World",
            "Load a Saved World",
            "No saved worlds",
            "Quit",
            "{0}   {1}   Blocks: {2}",
            "No world is selected.",

            // --- Palette ---
            "[MROCKS] Blocks",
            "Place",
            "Delete",
            "Opacity",
            "Preview",
            "Green",
            "Red",
            "Blue",
            "Yellow",
            "Orange",
            "Pink",
            "Cyan",
            "White",
            "Black",

            // --- Tool ---
            "[MROCKS] Tools",
            "● Unsaved",
            "Show Grid",
            "Reset Origin",
            "Align Z to Front",
            "Save",
            "Exit Edit Mode",
            "Quit",

            // --- Occlusion ---
            "Occlusion: Soft",
            "Occlusion: Hard",
            "Occlusion: Off",
            "Occlusion unavailable here (no Simulator depth)",

            // --- Dialog ---
            "You have unsaved changes.\nSave before quitting?",
            "Reset the origin to your spot.\nBlocks may move up to 0.25 m.\nContinue?",
            "Aligns the Z axis to your facing.\nPlaced blocks will rotate.\nThis cannot be undone.",
            "Unsaved changes were auto-saved.\nRestore them and keep editing?\nDon't Restore discards them.",
            "You have unsaved changes.\nSave them?",
            "Cancel",
            "Apply",
            "Apply",
            "Restore",
            "Don't Restore",
            "Save & Quit",
            "Quit Anyway",
            "Save & Exit",
            "Discard & Exit",

            // --- Floor / Placement ---
            "No floor detected. You can place within ±10 m at your feet.",
            "Floor detection unavailable. You can place within ±10 m.",
            "Floor detected.",
            "Can't place here. Use the floor or a spot touching a block.",
            "Can't place here. The block would leave the floor.",
            "Can't place here. It would overlap a block.",

            // --- Common / Toast / 読込失敗 ---
            "Loading...",
            "Language",
            "Saved",
            "Couldn't save",
            "Origin reset (cell delta {0},{1},{2})",
            "Couldn't align the Z axis.",
            "Can't tell your facing. Look toward the horizon first.",
            "The Z axis already faces front.",
            "Z axis aligned to front (rotated {0}°)",
            "Unsaved changes were auto-saved ({0} blocks)",
            "Couldn't read the autosave. It was discarded.",
            "Restored previous changes ({0} blocks, unsaved)",
            "Skipped {0} invalid blocks.",
            "World not found.",
            "Couldn't read the world.",
            "The file is corrupt and couldn't be read.",
            "Saved by a newer version. Can't load it.",
            "Too many blocks to load."
        };

        private static readonly UiStringKind[] KindByKey =
        {
            // --- Startup ---
            UiStringKind.Panel,   // Startup_NewWorld
            UiStringKind.Panel,   // Startup_LoadSection
            UiStringKind.Panel,   // Startup_EmptyList
            UiStringKind.Panel,   // Startup_Quit
            UiStringKind.Panel,   // Startup_RowSummary
            UiStringKind.Toast,   // Startup_NoSelectionError

            // --- Palette（見出し等 5 + 色名 9）---
            UiStringKind.Panel,   // Palette_Header
            UiStringKind.Panel,   // Palette_ModePlace
            UiStringKind.Panel,   // Palette_ModeDelete
            UiStringKind.Panel,   // Palette_AlphaLabel
            UiStringKind.Panel,   // Palette_PreviewLabel
            UiStringKind.Panel,   // Palette_Color_Green
            UiStringKind.Panel,   // Palette_Color_Red
            UiStringKind.Panel,   // Palette_Color_Blue
            UiStringKind.Panel,   // Palette_Color_Yellow
            UiStringKind.Panel,   // Palette_Color_Orange
            UiStringKind.Panel,   // Palette_Color_Pink
            UiStringKind.Panel,   // Palette_Color_Cyan
            UiStringKind.Panel,   // Palette_Color_White
            UiStringKind.Panel,   // Palette_Color_Black

            // --- Tool ---
            UiStringKind.Panel,   // Tool_Header
            UiStringKind.Panel,   // Tool_DirtyBadge
            UiStringKind.Panel,   // Tool_GridToggle
            UiStringKind.Panel,   // Tool_ResetOrigin
            UiStringKind.Panel,   // Tool_AlignYaw
            UiStringKind.Panel,   // Tool_Save
            UiStringKind.Panel,   // Tool_Leave
            UiStringKind.Panel,   // Tool_Quit

            // --- Occlusion ---
            UiStringKind.Panel,   // Occlusion_Soft
            UiStringKind.Panel,   // Occlusion_Hard
            UiStringKind.Toast,   // Occlusion_Off
            UiStringKind.Toast,   // Occlusion_Unavailable

            // --- Dialog（本文 5 + ボタン 9）---
            UiStringKind.Message, // Dialog_Quit_Message
            UiStringKind.Message, // Dialog_ResetOrigin_Message
            UiStringKind.Message, // Dialog_AlignYaw_Message
            UiStringKind.Message, // Dialog_RestoreAutosave_Message
            UiStringKind.Message, // Dialog_Leave_Message
            UiStringKind.Panel,   // Dialog_Cancel
            UiStringKind.Panel,   // Dialog_ResetOrigin_Primary
            UiStringKind.Panel,   // Dialog_AlignYaw_Primary
            UiStringKind.Panel,   // Dialog_RestoreAutosave_Primary
            UiStringKind.Panel,   // Dialog_RestoreAutosave_Secondary
            UiStringKind.Panel,   // Dialog_Quit_Primary
            UiStringKind.Panel,   // Dialog_Quit_Secondary
            UiStringKind.Panel,   // Dialog_Leave_Primary
            UiStringKind.Panel,   // Dialog_Leave_Secondary

            // --- Floor / Placement ---
            UiStringKind.Toast,   // Floor_Fallback
            UiStringKind.Toast,   // Floor_Unavailable
            UiStringKind.Toast,   // Floor_Detected
            UiStringKind.Toast,   // Placement_NotOnFloorOrAdjacent
            UiStringKind.Toast,   // Placement_FootprintOutOfFloor
            UiStringKind.Toast,   // Placement_OverlapsExistingBlock

            // --- Common / Toast / 読込失敗 ---
            UiStringKind.Toast,   // Common_Loading
            UiStringKind.Panel,   // Common_Language
            UiStringKind.Toast,   // Toast_SaveOk
            UiStringKind.Toast,   // Toast_SaveFailed
            UiStringKind.Toast,   // Toast_OriginReset
            UiStringKind.Toast,   // Toast_YawNoWorld
            UiStringKind.Toast,   // Toast_YawDegenerate
            UiStringKind.Toast,   // Toast_YawAlreadyAligned
            UiStringKind.Toast,   // Toast_YawAligned
            UiStringKind.Toast,   // Toast_AutosaveDetected
            UiStringKind.Toast,   // Toast_AutosaveUnreadable
            UiStringKind.Toast,   // Toast_AutosaveRestored
            UiStringKind.Toast,   // Toast_LoadSkippedBlocks
            UiStringKind.Toast,   // Startup_LoadError_NotFound
            UiStringKind.Toast,   // Startup_LoadError_Unreadable
            UiStringKind.Toast,   // Startup_LoadError_Corrupt
            UiStringKind.Toast,   // Startup_LoadError_UnsupportedVersion
            UiStringKind.Toast    // Startup_LoadError_TooManyBlocks
        };
    }
}
