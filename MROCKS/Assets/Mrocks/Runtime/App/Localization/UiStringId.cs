namespace Mrocks.App.Localization
{
    /// <summary>
    /// UI 文字列の種別。レイアウト予算（<see cref="LanguageBudget"/>）の選択にだけ使う。設計 05 §3.3 / §8.2。
    /// </summary>
    /// <remarks>
    /// <b>種別を持つ理由:</b>「ボタン 1 行に収まる文字数」と「トースト 2 行に収まる文字数」は違う。
    /// 種別ごとに予算を分けておくと、<b>英語化で長くなったキーだけ</b>をテストで名指しできる。
    /// 種別は表示位置の分類であり、文言そのものの性質ではない。
    /// </remarks>
    public enum UiStringKind
    {
        /// <summary>パネル内の見出し・ボタン・トグル・バッジ。1 行に収める。</summary>
        Panel = 0,

        /// <summary>確認ダイアログの本文。<c>\n</c> 区切りの各行に予算を掛ける。</summary>
        Message = 1,

        /// <summary>トースト・パネル内エラー文。折返しを許容する。</summary>
        Toast = 2
    }

    /// <summary>
    /// UI 文字列の ID。設計 05 §3.4 のキー一覧が正典で、<b>並び順もこの宣言順と一致させる</b>。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ enum か:</b><see cref="UiStringTable"/> の配列を <c>(int)id</c> で直接引くため、
    /// キーの追加漏れが<b>コンパイル時</b>に分かる（文字列キーだと実行時まで気づけない）。
    /// 文字列 ID を保存データへ書き出さないので、値の並べ替えはセーブ互換性に影響しない。
    /// </para>
    /// <para>
    /// <b>同じ文言でも ID を共有しない</b>（設計 05 §3.2）。「終了」は <see cref="Startup_Quit"/> と
    /// <see cref="Tool_Quit"/> で別 ID にしてある。将来どちらか一方の文言だけを変えるため。
    /// </para>
    /// <para>
    /// <b>追加は末尾だけ。</b>途中に挿入すると <see cref="UiStringTable"/> の配列添字がずれ、
    /// <b>別のキーの文言が出る</b>（テストでは検出できない種類の事故）。
    /// </para>
    /// </remarks>
    public enum UiStringId
    {
        // --- Startup（6）設計 05 §3.4.1 ---------------------------------

        /// <summary>起動パネル: 新規作成ボタン。</summary>
        Startup_NewWorld = 0,

        /// <summary>起動パネル: 保存済み一覧の見出し。</summary>
        Startup_LoadSection = 1,

        /// <summary>起動パネル: 保存済みが 0 件のときの案内。</summary>
        Startup_EmptyList = 2,

        /// <summary>起動パネル: 終了ボタン。</summary>
        Startup_Quit = 3,

        /// <summary>起動パネル: 一覧 1 行の要約（<c>{0}</c> 名前 / <c>{1}</c> 日時 / <c>{2}</c> 個数）。</summary>
        Startup_RowSummary = 4,

        /// <summary>起動パネル: 未選択のまま読み込もうとしたときのエラー。</summary>
        Startup_NoSelectionError = 5,

        // --- Palette（14）設計 05 §3.4.2 --------------------------------

        /// <summary>パレット: 見出し。</summary>
        Palette_Header = 6,

        /// <summary>パレット: 配置モード。</summary>
        Palette_ModePlace = 7,

        /// <summary>パレット: 削除モード。</summary>
        Palette_ModeDelete = 8,

        /// <summary>パレット: 透明度の見出し。</summary>
        Palette_AlphaLabel = 9,

        /// <summary>パレット: 見本の見出し。</summary>
        Palette_PreviewLabel = 10,

        /// <summary>色名: 緑。以下 9 色は <c>BlockColorId</c> と同順（設計 05 §5）。</summary>
        Palette_Color_Green = 11,

        /// <summary>色名: 赤。</summary>
        Palette_Color_Red = 12,

        /// <summary>色名: 青。</summary>
        Palette_Color_Blue = 13,

        /// <summary>色名: 黄色。</summary>
        Palette_Color_Yellow = 14,

        /// <summary>色名: オレンジ。</summary>
        Palette_Color_Orange = 15,

        /// <summary>色名: ピンク。</summary>
        Palette_Color_Pink = 16,

        /// <summary>色名: シアン。</summary>
        Palette_Color_Cyan = 17,

        /// <summary>色名: 白。</summary>
        Palette_Color_White = 18,

        /// <summary>色名: 黒。</summary>
        Palette_Color_Black = 19,

        // --- Tool（8）設計 05 §3.4.3 -----------------------------------

        /// <summary>ツールパネル: 見出し。</summary>
        Tool_Header = 20,

        /// <summary>ツールパネル: 未保存バッジ。</summary>
        Tool_DirtyBadge = 21,

        /// <summary>ツールパネル: グリッド表示のトグル。</summary>
        Tool_GridToggle = 22,

        /// <summary>ツールパネル: 原点を再設定。</summary>
        Tool_ResetOrigin = 23,

        /// <summary>ツールパネル: Z 軸を正面に。</summary>
        Tool_AlignYaw = 24,

        /// <summary>ツールパネル: 保存。</summary>
        Tool_Save = 25,

        /// <summary>ツールパネル: 編集モードを終了。</summary>
        Tool_Leave = 26,

        /// <summary>ツールパネル: 終了（<see cref="Startup_Quit"/> とは別 ID）。</summary>
        Tool_Quit = 27,

        // --- Occlusion（4）設計 05 §3.4.4 ------------------------------

        /// <summary>遮蔽: ソフト。</summary>
        Occlusion_Soft = 28,

        /// <summary>遮蔽: ハード。</summary>
        Occlusion_Hard = 29,

        /// <summary>遮蔽: オフ。</summary>
        Occlusion_Off = 30,

        /// <summary>遮蔽を使えない環境（Simulator など）での案内。</summary>
        Occlusion_Unavailable = 31,

        // --- Dialog（14）設計 05 §3.4.5 --------------------------------

        /// <summary>確認: 終了（本文）。</summary>
        Dialog_Quit_Message = 32,

        /// <summary>確認: 原点再設定（本文）。</summary>
        Dialog_ResetOrigin_Message = 33,

        /// <summary>確認: Z 軸合わせ（本文）。</summary>
        Dialog_AlignYaw_Message = 34,

        /// <summary>確認: オートセーブ復元（本文）。</summary>
        Dialog_RestoreAutosave_Message = 35,

        /// <summary>確認: 編集モード離脱（本文）。</summary>
        Dialog_Leave_Message = 36,

        /// <summary>確認: キャンセル。副ボタンを出さない理由もこの文言を使う（設計 05 §3.5）。</summary>
        Dialog_Cancel = 37,

        /// <summary>確認: 原点再設定の主ボタン。</summary>
        Dialog_ResetOrigin_Primary = 38,

        /// <summary>確認: Z 軸合わせの主ボタン。</summary>
        Dialog_AlignYaw_Primary = 39,

        /// <summary>確認: 復元の主ボタン。</summary>
        Dialog_RestoreAutosave_Primary = 40,

        /// <summary>確認: 復元の副ボタン。</summary>
        Dialog_RestoreAutosave_Secondary = 41,

        /// <summary>確認: 終了の主ボタン。</summary>
        Dialog_Quit_Primary = 42,

        /// <summary>確認: 終了の副ボタン。</summary>
        Dialog_Quit_Secondary = 43,

        /// <summary>確認: 離脱の主ボタン。</summary>
        Dialog_Leave_Primary = 44,

        /// <summary>確認: 離脱の副ボタン。</summary>
        Dialog_Leave_Secondary = 45,

        // --- Floor / Placement（6）設計 05 §3.4.6 ----------------------

        /// <summary>床: 未検出の案内。</summary>
        Floor_Fallback = 46,

        /// <summary>床: 検出機能そのものが使えない案内。</summary>
        Floor_Unavailable = 47,

        /// <summary>床: 検出した。</summary>
        Floor_Detected = 48,

        /// <summary>配置拒否: 床の上でもブロックに接してもいない。</summary>
        Placement_NotOnFloorOrAdjacent = 49,

        /// <summary>配置拒否: 床からはみ出す。</summary>
        Placement_FootprintOutOfFloor = 50,

        /// <summary>配置拒否: 既存ブロックと重なる。</summary>
        Placement_OverlapsExistingBlock = 51,

        // --- Common / Toast / 読込失敗（18）設計 05 §3.4.7 -------------

        /// <summary>共通: 読み込み中。</summary>
        Common_Loading = 52,

        /// <summary>共通: 言語（セレクタの見出し）。</summary>
        Common_Language = 53,

        /// <summary>トースト: 保存した。</summary>
        Toast_SaveOk = 54,

        /// <summary>トースト: 保存に失敗。</summary>
        Toast_SaveFailed = 55,

        /// <summary>トースト: 原点再設定（<c>{0}{1}{2}</c> セル差分）。</summary>
        Toast_OriginReset = 56,

        /// <summary>トースト: ワールドが無くて Z 軸を合わせられない。</summary>
        Toast_YawNoWorld = 57,

        /// <summary>トースト: 正面が取れない（退化ベクトル）。</summary>
        Toast_YawDegenerate = 58,

        /// <summary>トースト: 既に正面を向いている。</summary>
        Toast_YawAlreadyAligned = 59,

        /// <summary>トースト: Z 軸を合わせた（<c>{0}</c> 回転角）。</summary>
        Toast_YawAligned = 60,

        /// <summary>トースト: オートセーブを検出（<c>{0}</c> ブロック数）。</summary>
        Toast_AutosaveDetected = 61,

        /// <summary>トースト: オートセーブが読めず破棄した。</summary>
        Toast_AutosaveUnreadable = 62,

        /// <summary>トースト: オートセーブを復元（<c>{0}</c> ブロック数）。</summary>
        Toast_AutosaveRestored = 63,

        /// <summary>トースト: 不正ブロックをスキップ（<c>{0}</c> 件数）。</summary>
        Toast_LoadSkippedBlocks = 64,

        /// <summary>読込失敗: 見つからない。</summary>
        Startup_LoadError_NotFound = 65,

        /// <summary>読込失敗: 読めない。</summary>
        Startup_LoadError_Unreadable = 66,

        /// <summary>読込失敗: 壊れている。</summary>
        Startup_LoadError_Corrupt = 67,

        /// <summary>読込失敗: アプリより新しい形式。</summary>
        Startup_LoadError_UnsupportedVersion = 68,

        /// <summary>読込失敗: ブロックが多すぎる。</summary>
        Startup_LoadError_TooManyBlocks = 69
    }
}
