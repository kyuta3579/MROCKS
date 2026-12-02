# 05 — ローカライズ（日本語 / 英語）

対象: Meta Quest 3 向け MVP の **UI 文字列を日本語（`ja`）と英語（`en`）の 2 言語へ外部化**する設計。
前提: `wants.md`「日本語 / 英語」、`.planning/2026-12-02-store-release-localization/{task_plan,findings}.md`（以下 `findings`）の §4〜§6。

- 設計日: 2026-12-02
- 対象 Unity: `6000.6.11f1` / URP `17.6.0` / Meta XR SDK All `209.0.0`
- 実装との関係: **実装済み（2026-12-02）。** 本設計は「型名・フィールド名・シグネチャ・データ」を確定させ、実装結果と逸脱は §13〜§16 に記録する。
- 実測に基づく事実は「実測」、確認できていないものは「未確認（推測）」と明記する。
- 既存設計書（`00`〜`04`）の本文は本設計では改変しない。食い違いは §9 の申し送りに列挙する。

> **逸脱の記録:** 本設計から実装が意図的に外れた箇所は、実装フェーズで
> `> **逸脱:**` として「設計時の想定 → 実装 → 理由」を本ファイルへ追記する。

---

## 0. 決定の要約（1 分で読む版）

1. **依存 asmdef を増やさない。** ローカライズは **`MROCKS.App`** に置く（`Runtime/App/Localization/`）。`MROCKS.Core` は引き続き UI 文字列を 1 つも持たない。
2. **文字列テーブルは C# の 1 ファイル、1 行 = 1 キー。** `UiStringId`（enum）+ `UiStringTable`（`ja[]` / `en[]` を enum の値で添字参照）。`PaletteSpec.HexByColor` と同じ流儀（実測: `Runtime/Core/Spec/PaletteSpec.cs` L20–31）。**キー総数は 70**（§3.3）。
3. **言語解決は「保存値 > 端末言語 > 英語」。** 端末言語が `ja` なら `ja`、それ以外は `en`。保存値が `ja` / `en` として妥当なら端末言語より優先（`findings` §1）。
4. **実行時切替は `BuildUi` を再実行しない。** `PanelView` に `BindText(...)` を持たせ、生成時に文字列 ID（または解決関数）を登録する。`ApplyLanguage()` は**登録済みの `Text` の `text` を書き換えるだけ**で、GameObject を 1 つも作らない。
5. **保存先は `ILanguagePreferenceStore` で抽象化する。** 本番実装は `PlayerPrefs`。EditMode テストは `InMemoryLanguagePreferenceStore` を注入する（`findings` §6-4 の汚染対策）。
6. **`PaletteSpec.DisplayNameJa` は削除する。** 色名は文字列テーブル（`Palette_Color_*`）へ移す。理由は §5。
7. **未訳は必ず英語へフォールバックする。** `ja` が空文字 / null なら `en`、`en` も空なら英字 ID そのものではなく **`en` 配列の同 index** を最終手段にする（§6）。生キーは出さない。
8. **テストは「日本語の文字列」ではなく「ID が解決できること」を固定する。** 既存テストの直接比較は §8 の差分表のとおり差し替える。

---

## 1. なぜ `MROCKS.App` に置くか（asmdef の依存方向を壊さない）

### 1.1 現状の依存（実測）

`docs/01-architecture.md` §1.1 / §2.1 のとおり、依存は 1 方向のみ。

```
MROCKS.Core → MROCKS.Platform.Abstractions → MROCKS.Platform.Quest
MROCKS.App  → MROCKS.Core / MROCKS.Platform.Abstractions（Platform.Quest は参照しない）
```

`MROCKS.Core` は「仕様定数 / データモデル / グリッド / 保存 / 状態機械」を持ち、**ISDK・Meta SDK・uGUI を参照しない**（`01` §1.1）。

### 1.2 置き場所の候補と判定

| 案 | 内容 | 判定 |
|---|---|---|
| **A（採用）** | **`MROCKS.App` の `Runtime/App/Localization/`** に文字列テーブル・言語解決・保存抽象を置く | **採用。** UI 文字列は `MROCKS.App` の関心事。asmdef を 1 本も増やさず、`Core` は文字列を知らないまま。`MROCKS.App` は `UnityEngine` を参照しているので `PlayerPrefs` / `Application.systemLanguage` がそのまま使える |
| B | 新 asmdef `MROCKS.Localization` を作り、`Core` と `App` の両方から参照する | 却下。asmdef が 8 本目になり、`Core → Localization` の参照を足す時点で「`Core` は UI を知らない」規約が崩れる。得るものが無い |
| C | `MROCKS.Platform.Abstractions` に `ILanguagePreferenceStore` だけ置く | 却下。保存先の抽象は UI 層の都合（`PlayerPrefs`）。`Platform.Abstractions` は `IOcclusionProvider` など**プラットフォーム差**の抽象に限定する（`01` §2.1 A2） |
| D | `com.unity.localization` を導入する | 却下（`task_plan` §Decisions と同じ判断）。アセット追加・インポート手順・依存が増える。UI はコード構築（`03` §3.2.1）なので静的テーブルで足りる |

**帰結: asmdef は 7 本のまま。** `MROCKS.App` の `references` も変更しない（`UnityEngine.UI` は既にある。実測: `Runtime/App/MROCKS.App.asmdef` L8）。

---

## 2. 言語解決

### 2.1 規則（優先順位）

| 優先 | 入力 | 結果 | 根拠 |
|---|---|---|---|
| 1 | 保存値が `"ja"` | `Ja` | アプリ内セレクタの選択は端末言語より優先（`findings` §1 / §5-P0-1） |
| 1 | 保存値が `"en"` | `En` | 同上 |
| 2 | 保存値が無い / 未知の値 | 次行へ | 生の値は保存しない（`"ja"` / `"en"` の 2 値のみ） |
| 2 | 端末言語が日本語（`SystemLanguage.Japanese`） | `Ja` | VRC.Quest.Functional.13「ユーザーの言語設定を既定にする」（`findings` §2.1） |
| 3 | それ以外の端末言語 | `En` | 同 VRC「未対応言語は英語」（`findings` §2.1） |

### 2.2 疑似コード

```
Resolve(deviceLanguage, storedCode):
    if storedCode == "ja": return Ja
    if storedCode == "en": return En
    if deviceLanguage == Ja: return Ja
    return En

DetectDeviceLanguage():
    return Application.systemLanguage == SystemLanguage.Japanese ? Ja : En
```

### 2.3 実測・未確認

| 項目 | 状態 |
|---|---|
| Editor（macOS）の `Application.systemLanguage` が OS の言語設定に従う | **未確認（推測: 従う）。** EditMode テストは端末言語に依存させない（§7 のとおり `UiStrings.Language` の既定を `En` に固定し、テストは明示代入する） |
| Quest の端末言語が `SystemLanguage.Japanese` に解決される | **未確認（推測: 解決される）。** `SystemLanguage.Unknown` が返る端末があれば `en` に落ちる（規則 3 で安全側）。Platform SDK の locale 取得への差し替えは将来課題（§9 K4） |
| アプリ内セレクタの選択が再起動後も残る | **未確認（推測: 残る）。** `PlayerPrefs` は Android で `SharedPreferences` に永続化される。`PlayerPrefs.Save()` を明示的に呼ぶ（§4.3） |

---

## 3. 文字列テーブル

### 3.1 型・配置

| 型 | 配置パス | 責務 | asmdef |
|---|---|---|---|
| `Mrocks.App.Localization.UiLanguage`（enum） | `Runtime/App/Localization/UiLanguage.cs` | `En = 0` / `Ja = 1`。**値は保存コードと 1 対 1** | `MROCKS.App` |
| `Mrocks.App.Localization.UiStringId`（enum） | `Runtime/App/Localization/UiStringId.cs` | 文字列 ID（**70 値**）。`UiStringKind` も同ファイル | `MROCKS.App` |
| `Mrocks.App.Localization.UiStringTable`（static） | `Runtime/App/Localization/UiStringTable.cs` | `ja[]` / `en[]` / `kind[]` の 3 配列。**キーと文言の唯一の正典** | `MROCKS.App` |
| `Mrocks.App.Localization.UiStrings`（static） | `Runtime/App/Localization/UiStrings.cs` | 現在言語の解決・`Format`・色名の写像 | `MROCKS.App` |
| `Mrocks.App.Localization.LanguageBudget`（static） | `Runtime/App/Localization/LanguageBudget.cs` | 文字数予算の定数（§5.2）。テストが参照する | `MROCKS.App` |

> **`UiStringTable` を 1 ファイルにする理由:** キーを追加するときに **ja と en を同じ行で書く**。言語別ファイル（`UiStrings.Ja.cs` / `UiStrings.En.cs`）に分けると、片方だけ足して**片方が空のキー**ができる。1 行 1 キーなら追加漏れが構造的に起きない（テストでも固定する）。

### 3.2 キー命名規則

| 規則 | 内容 | 例 |
|---|---|---|
| 形式 | `<画面>_<要素>` の PascalCase。区切りは `_` 1 個 | `Tool_ResetOrigin` |
| 画面接頭辞 | `Startup` / `Palette` / `Tool` / `Occlusion` / `Dialog` / `Floor` / `Placement` / `Toast` / `Common` の 9 種のみ | `Dialog_Quit_Primary` |
| 同一文言でも ID を共有しない | 同じ「終了」でも `Startup_Quit` と `Tool_Quit` は別 ID | 根拠: Localization ガイド「Assign unique string IDs/Keys for each string, even if the same source text is used within different areas」（`findings` §2.1） |
| ボタンの役割 | `<理由>_Primary` / `<理由>_Secondary` | `Dialog_Quit_Primary` |
| 本文 | `<理由>_Message` | `Dialog_ResetOrigin_Message` |
| プレースホルダ | `{0}` `{1}` `{2}` のみ。**ja と en で集合が一致すること** | `Startup_RowSummary` = `{0}   {1}   ブロック {2} 個` |
| 数値の書式は文字列に入れない | `"100%"` は `_alphaPercent + "%"` で組み立てる（全言語で同じ） | 実測: `BlockPalettePanelView.RefreshAlphaPreview` L595 |
| ブランド名 | `[MROCKS]` は両言語で保持する | `Palette_Header` = `[MROCKS] ブロック` / `[MROCKS] Blocks` |

### 3.3 キー総数と `findings` §4.1 との対応

**総数 70 キー。** 種別（`UiStringKind`）は `Panel` 39 / `Message` 5 / `Toast` 26。

| `findings` §4.1 の行 | 生文字列 | 本設計のキー | 差分の理由 |
|---|---|---|---|
| `StartupPanelView` | 6 | 6（`Startup_*`） | 「保存済みのワールドはありません」の 2 箇所（`BuildUi` と `SetWorlds`）を `Startup_EmptyList` 1 つに統合 |
| `BlockPalettePanelView` | 5 | 5（`Palette_*`） | 1 対 1 |
| `ToolPanelView` | 11 | 8 + 4（`Tool_*` / `Occlusion_*`） | 「● 未保存」の 2 箇所を 1 つに統合。遮蔽 4 文言は `OcclusionModeLabel` 由来なので `Occlusion_*` に分離（実測: `Runtime/App/UI/OcclusionModeLabel.cs` L23–37） |
| `ConfirmDialogView` | 20 | 14 | 副ボタンを出さない理由（`ResetOrigin` / `AlignYaw`）の死んだ副ラベル 2 種を廃止し、`Dialog_Cancel` 1 つに寄せた（§3.5） |
| `OcclusionModeLabel` | 4 | 4（`Occlusion_*`） | 1 対 1 |
| `FloorStatusLabel` | 3 | 3（`Floor_*`） | 1 対 1 |
| `PlacementRejectionLabel` | 3 | 3（`Placement_*`） | 1 対 1 |
| `AppRoot` | 約 15 | 13（`Toast_*` + `Common_*`） | 数値付きの文言を `Format` に寄せ、`Toast_YawNoWorld` を独立させた |
| `PaletteSpec` | 9 | 9（`Palette_Color_*`） | 1 対 1（§5） |
| `WorldRepository` | 8 | 5（`Startup_LoadError_*`） | **理由 enum 化**（§3.6）。`Message` はログ用に残し UI では使わない |
| `Platform.Quest/Floor/*` ほか | 数件 | **0** | 床の理由文字列（`FloorSurfaceSnapshot.Reason`）は `Debug.Log` のみで UI に出ない（実測: `AppRoot.OnFloorNotifyRequested` は `FloorStatusLabel.Describe` の戻り値だけをトーストする。`AppRoot.cs` L1600–1604） |

**`findings` の「約 60 件」との差:** 生文字列の重複（同文 4 件）を 1 キーに畳み、逆に読込失敗の理由を 5 キーへ分けたため合計は 70 になった。**件数ではなく「画面に出る文言がすべて ID で引けること」を完了条件にする**（§7 の網羅テスト）。

### 3.4 キー一覧（正典）

`ja` / `en` はこの表をそのまま `UiStringTable` に写す。`{n}` はプレースホルダ。

#### 3.4.1 `Startup`（6）

| ID | ja | en | 種別 |
|---|---|---|---|
| `Startup_NewWorld` | 新規にワールドを作成 | Create New World | Panel |
| `Startup_LoadSection` | 保存済みのワールドを読み込む | Load a Saved World | Panel |
| `Startup_EmptyList` | 保存済みのワールドはありません | No saved worlds | Panel |
| `Startup_Quit` | 終了 | Quit | Panel |
| `Startup_RowSummary` | `{0}   {1}   ブロック {2} 個` | `{0}   {1}   Blocks: {2}` | Panel |
| `Startup_NoSelectionError` | 読み込むワールドが選択されていません。 | No world is selected. | Toast |

#### 3.4.2 `Palette`（14 = 見出し等 5 + 色名 9）

| ID | ja | en | 種別 |
|---|---|---|---|
| `Palette_Header` | [MROCKS] ブロック | [MROCKS] Blocks | Panel |
| `Palette_ModePlace` | 配置 | Place | Panel |
| `Palette_ModeDelete` | 削除 | Delete | Panel |
| `Palette_AlphaLabel` | 透明度 | Opacity | Panel |
| `Palette_PreviewLabel` | 見本 | Preview | Panel |
| `Palette_Color_Green` | 緑 | Green | Panel |
| `Palette_Color_Red` | 赤 | Red | Panel |
| `Palette_Color_Blue` | 青 | Blue | Panel |
| `Palette_Color_Yellow` | 黄色 | Yellow | Panel |
| `Palette_Color_Orange` | オレンジ | Orange | Panel |
| `Palette_Color_Pink` | ピンク | Pink | Panel |
| `Palette_Color_Cyan` | シアン | Cyan | Panel |
| `Palette_Color_White` | 白 | White | Panel |
| `Palette_Color_Black` | 黒 | Black | Panel |

> 現状 UI は色名を描画していない（スウォッチは色のみ。実測: `BlockPalettePanelView.BuildColorGrid` L318–355）。9 キーは `PaletteSpec.DisplayNameJa` の置換先として保持し、将来スウォッチ下のラベル・音声読み上げに使う。**未使用でもテストで非空・非重複を固定する。**

#### 3.4.3 `Tool`（8）

| ID | ja | en | 種別 |
|---|---|---|---|
| `Tool_Header` | [MROCKS] ツール | [MROCKS] Tools | Panel |
| `Tool_DirtyBadge` | ● 未保存 | ● Unsaved | Panel |
| `Tool_GridToggle` | グリッド表示 | Show Grid | Panel |
| `Tool_ResetOrigin` | 原点を再設定 | Reset Origin | Panel |
| `Tool_AlignYaw` | Z 軸を正面に | Align Z to Front | Panel |
| `Tool_Save` | 保存 | Save | Panel |
| `Tool_Leave` | 編集モードを終了 | Exit Edit Mode | Panel |
| `Tool_Quit` | 終了 | Quit | Panel |

#### 3.4.4 `Occlusion`（4）

| ID | ja | en | 種別 |
|---|---|---|---|
| `Occlusion_Soft` | 遮蔽: ソフト | Occlusion: Soft | Panel |
| `Occlusion_Hard` | 遮蔽: ハード | Occlusion: Hard | Panel |
| `Occlusion_Off` | 遮蔽: オフ | Occlusion: Off | Toast |
| `Occlusion_Unavailable` | この環境では遮蔽を使えません（Simulator は深度を供給しません） | Occlusion unavailable here (no Simulator depth) | Toast |

#### 3.4.5 `Dialog`（14 = 本文 5 + ボタン 9）

| ID | ja | en | 種別 |
|---|---|---|---|
| `Dialog_Quit_Message` | `保存していない変更があります。<br>保存してから終了しますか？` | `You have unsaved changes.<br>Save before quitting?` | Message |
| `Dialog_ResetOrigin_Message` | `原点を現在位置に設定し直します。<br>ブロックは最大 0.25m 移動します。<br>よろしいですか？` | `Reset the origin to your spot.<br>Blocks may move up to 0.25 m.<br>Continue?` | Message |
| `Dialog_AlignYaw_Message` | `Z 軸を正面に合わせます。<br>置いたブロックは回転して動きます。<br>元に戻すボタンはありません。` | `Aligns the Z axis to your facing.<br>Placed blocks will rotate.<br>This cannot be undone.` | Message |
| `Dialog_RestoreAutosave_Message` | `前回の未保存の変更が自動保存されています。<br>復元して編集を続けますか？<br>「復元しない」を選ぶと破棄されます。` | `Unsaved changes were auto-saved.<br>Restore them and keep editing?<br>Don't Restore discards them.` | Message |
| `Dialog_Leave_Message` | `保存していない変更があります。<br>保存しますか？` | `You have unsaved changes.<br>Save them?` | Message |
| `Dialog_Cancel` | キャンセル | Cancel | Panel |
| `Dialog_ResetOrigin_Primary` | 実行 | Apply | Panel |
| `Dialog_AlignYaw_Primary` | 実行 | Apply | Panel |
| `Dialog_RestoreAutosave_Primary` | 復元する | Restore | Panel |
| `Dialog_RestoreAutosave_Secondary` | 復元しない | Don't Restore | Panel |
| `Dialog_Quit_Primary` | 保存して終了 | Save & Quit | Panel |
| `Dialog_Quit_Secondary` | 保存せずに終了 | Quit Anyway | Panel |
| `Dialog_Leave_Primary` | 保存して終了 | Save & Exit | Panel |
| `Dialog_Leave_Secondary` | 保存せずに終了 | Discard & Exit | Panel |

> `<br>` は **表記上の改行位置**。実際の文字列は `\n` を入れる（uGUI `Text` は `\n` で改行する。`supportRichText = false`。実測: `UiFactory.CreateText` L127）。

#### 3.4.6 `Floor` / `Placement`（6）

| ID | ja | en | 種別 |
|---|---|---|---|
| `Floor_Fallback` | 床が未検出です。足下（±10m）に配置できます。 | No floor detected. You can place within ±10 m at your feet. | Toast |
| `Floor_Unavailable` | この環境では床の検出が使えません。足下（±10m）に配置できます。 | Floor detection unavailable. You can place within ±10 m. | Toast |
| `Floor_Detected` | 床を検出しました。 | Floor detected. | Toast |
| `Placement_NotOnFloorOrAdjacent` | そこには置けません（床の上か、ブロックに接する場所に置いてください） | Can't place here. Use the floor or a spot touching a block. | Toast |
| `Placement_FootprintOutOfFloor` | そこには置けません（ブロックが床からはみ出します） | Can't place here. The block would leave the floor. | Toast |
| `Placement_OverlapsExistingBlock` | そこには置けません（ブロックが重なります） | Can't place here. It would overlap a block. | Toast |

#### 3.4.7 `Common` / `Toast` / 読込失敗（18）

| ID | ja | en | 種別 |
|---|---|---|---|
| `Common_Loading` | 読み込み中... | Loading... | Toast |
| `Common_Language` | 言語 | Language | Panel |
| `Toast_SaveOk` | 保存しました | Saved | Toast |
| `Toast_SaveFailed` | 保存に失敗しました | Couldn't save | Toast |
| `Toast_OriginReset` | 原点を再設定しました（セル差分 {0},{1},{2}） | Origin reset (cell delta {0},{1},{2}) | Toast |
| `Toast_YawNoWorld` | Z 軸を合わせられませんでした。 | Couldn't align the Z axis. | Toast |
| `Toast_YawDegenerate` | 正面の向きが取れません。水平方向を向いてから押してください。 | Can't tell your facing. Look toward the horizon first. | Toast |
| `Toast_YawAlreadyAligned` | Z 軸は既に正面を向いています。 | The Z axis already faces front. | Toast |
| `Toast_YawAligned` | Z 軸を正面に合わせました（回転 {0}°） | Z axis aligned to front (rotated {0}°) | Toast |
| `Toast_AutosaveDetected` | 前回の未保存の変更が自動保存されています（ブロック {0} 個） | Unsaved changes were auto-saved ({0} blocks) | Toast |
| `Toast_AutosaveUnreadable` | オートセーブを読み込めませんでした。破棄しました。 | Couldn't read the autosave. It was discarded. | Toast |
| `Toast_AutosaveRestored` | 前回の変更を復元しました（ブロック {0} 個・未保存） | Restored previous changes ({0} blocks, unsaved) | Toast |
| `Toast_LoadSkippedBlocks` | {0} 個のブロックが不正のためスキップしました。 | Skipped {0} invalid blocks. | Toast |
| `Startup_LoadError_NotFound` | ワールドが見つかりません。 | World not found. | Toast |
| `Startup_LoadError_Unreadable` | ワールドを読み込めませんでした。 | Couldn't read the world. | Toast |
| `Startup_LoadError_Corrupt` | ファイルが壊れているため読み込めませんでした。 | The file is corrupt and couldn't be read. | Toast |
| `Startup_LoadError_UnsupportedVersion` | このアプリより新しい形式のため読み込めませんでした。 | Saved by a newer version. Can't load it. | Toast |
| `Startup_LoadError_TooManyBlocks` | ブロックが多すぎるため読み込めませんでした。 | Too many blocks to load. | Toast |

### 3.5 副ボタンの死んだラベルを廃止する

実測（`ConfirmDialogView.SecondaryLabelFor` L160–172）では `ResetOrigin` と `AlignYaw` に「保存せずに終了」という**表示されないラベル**が入っている。理由は「`GetComponentInChildren<Text>` が null を返さないため」。

**設計:** `SecondaryLabelFor` は副ボタンを出さない理由で `UiStrings.Get(UiStringId.Dialog_Cancel)` を返す。これで
(a) キーが 2 つ減り、(b) 意味の通らない文言がコードから消え、(c) `Text` は非 null のまま（既存の前提を保つ）。
「キャンセル」の意味も `ResetOrigin` / `AlignYaw` の 2 択と一致する（`03` §5.6）。

### 3.6 読込失敗は「理由 enum」にして UI 側で訳す

`WorldRepository` の `LoadResult.Message` は日本語で、`StartupPanelView.ShowError(result.Message)` に直接渡されている（実測: `AppRoot.LoadRequestedWorld` L792）。

**`Core` に訳文を持たせない**（§1.2 案 A と同じ理由）。代わりに **理由だけ**を `Core` に持たせる。

```csharp
// Runtime/Core/Storage/LoadResult.cs（追記）
/// <summary>読込に失敗した理由。UI の文言選択に使う（設計 05 §3.6）。</summary>
public enum LoadFailureReason
{
    None = 0, NotFound, Unreadable, Corrupt, UnsupportedVersion, TooManyBlocks
}

public LoadFailureReason Reason { get; }        // Ok なら None
public int SkippedBlocks { get; }               // Ok かつ一部スキップしたときのみ > 0
```

- 既存ファクトリ（`NotFound(message)` 等）が `Reason` を自動で入れる（呼び出し側は変えない）。
- `LoadResult.Ok(world, message, skippedBlocks = 0)` に引数を 1 つ追加する（既定値付きなので既存呼び出しは壊れない）。
- 文言の対応表は `MROCKS.App` 側に 1 か所:
  `Runtime/App/Localization/LoadFailureLabel.cs`
  ```csharp
  public static class LoadFailureLabel
  {
      /// <summary>理由 → 文字列 ID。Ok は <c>null</c> を返さず <see cref="UiStringId.Startup_LoadError_Unreadable"/> に落とさない。</summary>
      public static string Describe(LoadResult result);            // Ok なら string.Empty
      public static UiStringId IdOf(LoadFailureReason reason);      // 網羅 switch（CS8509）
  }
  ```
- `AppRoot` は `_startupPanel.ShowError(LoadFailureLabel.Describe(result))` に変える。`result.Message` は `Debug.Log` 専用として残す（`findings` §4.2 の「ログは翻訳しない」）。

---

## 4. 型とシグネチャ

### 4.1 `UiStrings`（現在言語の解決）

```csharp
namespace Mrocks.App.Localization
{
    /// <summary>現在言語で文字列を引く唯一の入口。設計 05 §4.1。</summary>
    public static class UiStrings
    {
        /// <summary>現在の言語。<b>既定は <see cref="UiLanguage.En"/></b>（テストを端末言語に依存させない）。</summary>
        /// <remarks>書き込むのは <see cref="UiLanguageService"/> だけ。EditMode テストは SetUp で明示代入する。</remarks>
        public static UiLanguage Language { get; set; }

        /// <summary>現在言語の文言。<b>空文字を返さない</b>（§6 のフォールバック）。</summary>
        public static string Get(UiStringId id);

        /// <summary><c>{0}</c> 等を埋める。<c>string.Format(CultureInfo.InvariantCulture, ...)</c> を使う。</summary>
        public static string Format(UiStringId id, params object[] args);

        /// <summary><see cref="Mrocks.Core.Model.BlockColorId"/> → <c>Palette_Color_*</c>。</summary>
        public static string GetColorName(Mrocks.Core.Model.BlockColorId color);

        /// <summary>指定言語で引く（テスト・ログ用）。</summary>
        public static string Get(UiLanguage language, UiStringId id);
    }

    /// <summary>§6 のフォールバック規則そのもの（純関数）。<b>偽のテーブルを渡せるので EditMode で全分岐を固定できる。</b></summary>
    public static class UiStringResolver
    {
        /// <summary>言語と ID から文言を解決する。<b>空文字・null・範囲外を返さない</b>。</summary>
        /// <param name="language">要求言語。</param>
        /// <param name="id">文字列 ID。</param>
        /// <param name="ja">日本語のテーブル（添字 = ID）。</param>
        /// <param name="en">英語のテーブル（添字 = ID）。</param>
        /// <remarks>
        /// 範囲外の <paramref name="id"/> は <see cref="string.Empty"/>。
        /// <c>ja</c> が空なら <c>en</c> へフォールバックする（§6）。
        /// </remarks>
        public static string Resolve(
            UiLanguage language,
            UiStringId id,
            System.Collections.Generic.IReadOnlyList<string> ja,
            System.Collections.Generic.IReadOnlyList<string> en);
    }
}
```

- `UiStrings.Get(id)` は `UiStringResolver.Resolve(Language, id, UiStringTable.Ja, UiStringTable.En)` を呼ぶだけ。**規則は `UiStringResolver` の 1 か所**。

- `Format` は `CultureInfo.InvariantCulture` を使う（`"0.0"` の小数点がロケールで変わるのを防ぐ。既存 `WorldRepository` も同様。実測: `WorldRepository.cs` L96）。
- `UiStrings.Language` を **`En` 既定**にする理由: Editor の OS 言語が日本語でもテスト結果を一定にするため。起動時に `UiLanguageService.Initialize()` が必ず上書きする。

### 4.2 保存の抽象

```csharp
namespace Mrocks.App.Localization
{
    /// <summary>選択言語の保存先。設計 05 §4.2。</summary>
    public interface ILanguagePreferenceStore
    {
        /// <summary>保存値を読む。<b>未知の値・未保存は false</b>（例外を投げない）。</summary>
        bool TryLoad(out UiLanguage language);

        /// <summary>保存する。<b>例外を投げない</b>（保存できなくてもセッション内は切り替わる）。</summary>
        void Save(UiLanguage language);

        /// <summary>保存値を消す（端末言語追従へ戻す）。</summary>
        void Clear();
    }

    /// <summary>本番実装。<c>PlayerPrefs</c> に <c>"ja"</c> / <c>"en"</c> だけを書く。</summary>
    public sealed class PlayerPrefsLanguagePreferenceStore : ILanguagePreferenceStore
    {
        /// <summary>キー名。<b>applicationId を変えても衝突しない固定名</b>。</summary>
        public const string PrefsKey = "mrocks.language";

        public PlayerPrefsLanguagePreferenceStore(string prefsKey = PrefsKey);
        // TryLoad / Save / Clear
    }
}
```

- `Save` は `PlayerPrefs.SetString` の直後に **`PlayerPrefs.Save()`** を呼ぶ（Quest は予期せず kill される。`03` §5 のライフサイクル事情と同じ）。
- **`EditMode` テストは `PlayerPrefsLanguagePreferenceStore` を 1 度も生成しない。** 代わりに `Tests/EditMode/Fakes/InMemoryLanguagePreferenceStore.cs`（`TryLoad` が任意の値を返し、`Save` がフィールドに保持するだけ）を注入する。既存の `Fakes` ディレクトリ（実測: `Tests/` に Fakes 3 ファイル）と同じ流儀。
- `PlayerPrefs` は `Application.persistentDataPath` に紐づくため、**`applicationId` の変更（`06` §1）で保存値が消える**。消えても端末言語に戻るだけで破綻しない（§6）。この性質は `06-store-release.md` §6 に記録する。

### 4.3 言語サービス（`MonoBehaviour` 非依存の純クラス）

```csharp
namespace Mrocks.App.Localization
{
    /// <summary>言語の解決・保存・変更通知。設計 05 §2 / §4.3。<b>MonoBehaviour ではない</b>。</summary>
    /// <remarks><c>ScenePermissionGate</c> / <c>GridSnapper</c> と同じ流儀で EditMode から固定する。</remarks>
    public sealed class UiLanguageService
    {
        public UiLanguageService(ILanguagePreferenceStore store, UiLanguage deviceLanguage);

        /// <summary>端末言語（起動時に 1 回だけ渡す。テストは任意の値を注入できる）。</summary>
        public UiLanguage DeviceLanguage { get; }

        /// <summary>現在の言語。</summary>
        public UiLanguage Current { get; }

        /// <summary>保存値（アプリ内セレクタ）で決まっているか。端末追従中は false。</summary>
        public bool IsExplicit { get; }

        /// <summary>言語が変わった。<b>同じ値への SetLanguage では発火しない</b>。</summary>
        public event System.Action<UiLanguage> Changed;

        /// <summary>解決して <see cref="UiStrings.Language"/> へ反映する。<b><see cref="Changed"/> は発火しない</b>。</summary>
        public void Initialize();

        /// <summary>明示的に切り替える（保存 → 反映 → <see cref="Changed"/>）。</summary>
        public void SetLanguage(UiLanguage language);

        /// <summary>保存値を消して端末言語へ戻す（保存 → 再解決 → <see cref="Changed"/>）。</summary>
        public void UseDeviceLanguage();

        /// <summary><c>Application.systemLanguage</c> から端末言語を求める。</summary>
        public static UiLanguage DetectDeviceLanguage();
    }
}
```

- `SetLanguage` が**同じ値で発火しない**のは `ToolPanelView.SetOcclusionMode` と同じ理由（無限ループと無駄な再描画を防ぐ）。
- 例外が出る可能性のある `ILanguagePreferenceStore` 呼び出しは `try/catch` で包み、**失敗しても `Current` を更新する**（保存できなくてもその場の表示は変わる）。

---

## 5. `PaletteSpec.DisplayNameJa` の扱い — **削除する**

### 5.1 決定

| 項目 | 決定 |
|---|---|
| `PaletteSpec.DisplayNameJa(BlockColorId)` | **削除する** |
| `PaletteSpec` に残すもの | `Hex` / `Srgb` / `Linear` / `LinearWithAlpha` / `Count`（色データのみ。実測: `Runtime/Core/Spec/PaletteSpec.cs` L40–71） |
| 色名の新しい置き場所 | `UiStringTable` の `Palette_Color_*`（9 キー） |
| UI からの引き方 | `UiStrings.GetColorName(BlockColorId)` |

### 5.2 理由

1. **`PaletteSpec` は `MROCKS.Core`。** ここに表示名（＝ローカライズ対象）を残すと、`ja` / `en` の追加のたびに `Core` を触ることになり、「`Core` は UI を知らない」規約（`01` §1.1）が実質的に崩れる。
2. **「文字列 ID を返す」案を採らない理由:** `PaletteSpec.ColorKey(color) => "Palette_Color_Green"` を `Core` に置くと、`Core` が UI のキー命名規則（`05` §3.2）を知ることになる。色名はデータではなく UI の文言であり、`BlockColorId`（enum）で十分に同一性を表現できている。
3. **実害が無い:** `DisplayNameJa` の参照は**テスト 1 件だけ**（実測: `Tests/EditMode/PaletteSpecTests.cs` L92）。UI からの参照は 0 件（実測: `Runtime/` に `DisplayNameJa` の呼び出しなし）。
4. **将来スウォッチにラベルを出すときに、`ja` / `en` が既に揃っている。**

### 5.3 テストの移行

`PaletteSpecTests.AllColors_HaveJapaneseDisplayName`（L84–98）を削除し、`UiStringTableTests` の
`UiStringTableTests.EveryKey_IsDistinct`（意図した重複 4 組を除く）と
`LocalizedPanelTests.ColorNames_AreNonEmptyAndDistinctInBothLanguages` に置き換える（§14 の逸脱 E4）。

> **逸脱（予定）:** 実装フェーズで `docs/02-data-model.md` §1.5 の「`DisplayNameJa(color)`（日本語表示名）」の記述が古くなる。
> 本設計では既存設計書の本文を改変しない指示のため**未編集**。§9 K1 に申し送りとして記録する。

---

## 6. 未訳時のフォールバック規則

| 段 | 条件 | 返す値 |
|---|---|---|
| 1 | `UiStrings.Language == Ja` かつ `ja[id]` が非空 | `ja[id]` |
| 2 | `ja[id]` が空 / null（`Language == Ja`） | **`en[id]`**（英語へフォールバック。VRC.Quest.Functional.13） |
| 3 | `Language == En` | `en[id]` |
| 4 | `en[id]` が空 / null | `UiStringTable` の**同じ index** の値（= `en[id]` と同一。実装上ここへは来ない。`IsComplete` が false のときだけ） |
| 5 | `id` が enum の範囲外（`(int)id < 0 || >= Count`） | `string.Empty` |

**絶対に返さないもの:** キー名（`"Startup_NewWorld"` のような生 ID）・`null`。呼び出し側は `string.IsNullOrEmpty` を書かなくてよい。

- 空文字が**正当な値**になるキーは作らない。`PlacementRejection.None` のように「何も出さない」を表すのは **呼び出し側の分岐**（実測: `PlacementRejectionLabel.Describe` の `None` 節）。`UiStringTable` に空文字を入れない。
- `Format` の引数不足は `string.Format` の例外になるため、**プレースホルダ数と引数数の一致をテストで固定する**（§7.2 T-5）。

---

## 7. 実行時切替の即時反映（`BuildUi` を再実行しない）

### 7.1 問題

- `PanelView.EnsureBuilt()` は `_built` ガードで **1 回だけ** `BuildUi()` を呼ぶ（実測: `Runtime/App/UI/PanelView.cs` L105–118）。
- `BuildUi()` を再実行すると `UiFactory.Create*` が **GameObject を二重に作る**（`Body` の子が増える）。`PanelSlot` の計算は `CanvasRoot.sizeDelta` だけを見るので寸法は変わらないが、**ボタンが二重に反応し、`Text` 参照が差し替わり、リークする**。

### 7.2 方式: **文字列 ID を保持して差し替える**

`PanelView` に「ローカライズ対象の `Text`」の登録簿を持たせる。`BuildUi` は 1 回だけで、`ApplyLanguage` は**登録簿を回して `Text.text` を書き換える**。

```csharp
// Runtime/App/UI/PanelView.cs（追記）
/// <summary>この Text の文言を文字列 ID で解決する（設計 05 §7.2）。</summary>
protected void BindText(UnityEngine.UI.Text target, UiStringId id);

/// <summary>この Text の文言を関数で解決する（数値や一覧行など、ID だけでは決まらない場合）。</summary>
protected void BindText(UnityEngine.UI.Text target, System.Func<string> resolve);

/// <summary>登録済みの Text を現在言語で引き直す。<b>GameObject を作らない</b>。</summary>
public void ApplyLanguage();

/// <summary>派生 View の追加処理（一覧の作り直しなど）。既定は何もしない。</summary>
protected virtual void OnApplyLanguage();
```

- 内部表現は `private readonly List<(Text Target, Func<string> Resolve)> _localizedTexts`（`System.Collections.Generic`）。
- `BindText(id)` は `() => UiStrings.Get(id)` を登録する糖衣。
- `ApplyLanguage()` は `target == null`（破棄済み）をスキップし、`target.text = resolve()` を代入するだけ。**`SetActive` も `Instantiate` も呼ばない。**
- `BuildUi()` の各 `UiFactory.CreateText(...)` / `CreateButton(..., label, ...)` の直後に `BindText(...)` を 1 行足す。**`CreateButton` のラベルは `button.GetComponentInChildren<Text>()` を `BindText` する**（`UiFactory` のシグネチャは変えない）。

### 7.3 呼び出し経路（誰が誰を呼ぶか）

```
[ユーザー] StartupPanelView の「English」/「日本語」押下
  → StartupPanelView.LanguageRequested(UiLanguage)            （event Action<UiLanguage>）
  → AppRoot.OnLanguageRequested(language)                     （AppRoot が購読）
  → UiLanguageService.SetLanguage(language)                   （保存 + UiStrings.Language 更新）
  → UiLanguageService.Changed(UiLanguage)                     （同じ値なら発火しない）
  → AppRoot.OnLanguageChanged(language)
  → AppRoot.ApplyLanguageToPanels()                           （private）
      → _startupPanel.ApplyLanguage()
      → _palettePanel.ApplyLanguage()
      → _toolPanel.ApplyLanguage()
      → _confirmDialog.ApplyLanguage()                        （表示中なら Show(_reason) も再実行）
      → _statusBanner.ApplyLanguage()                         （表示中のトーストは据え置き。§7.5）
```

購読は既存の `InitializePanels()` / `UnsubscribePanels()` の対に **1 行ずつ**足す（`AppRoot.cs` L1092–1183 と同じ流儀。解除漏れを作らない）。

### 7.4 各 View の `OnApplyLanguage`（既定のままでは足りない箇所だけ）

| View | `OnApplyLanguage` の中身 | 理由 |
|---|---|---|
| `StartupPanelView` | `SetWorlds(Worlds)` を呼び直す（行の Button を作り直す） | 行の文言は `Startup_RowSummary` を `Format` した結果。行は**元々毎回作り直す**実装（`03` §3.5 / 実測 L98–116） |
| `ConfirmDialogView` | `Show(_reason)` を呼び直す | 本文とボタン見出しが理由で変わる。`Show` は**テキスト代入だけ**で GameObject を作らない（実測 L93–108） |
| `BlockPalettePanelView` | 何もしない（`_alphaValueText` は数値＋`%`） | — |
| `ToolPanelView` | 何もしない（`SetDirty` は状態由来） | — |
| `StatusBannerView` | 何もしない | §7.5 |

### 7.5 表示中のトーストとダイアログ

| 対象 | 決定 |
|---|---|
| 表示中のトースト（`StatusBanner`） | **据え置く。** 表示は 3 秒（`StatusBannerView.HoldSeconds`）。翻訳し直すには元の ID と引数を保持する必要があり、保持しても 3 秒しか見えない。次回のトーストから新言語になる |
| 表示中の確認ダイアログ | **即時に翻訳する**（`Show(_reason)` を呼び直す）。ユーザーが読んでいる最中に言語が変わる状況は「自分でセレクタを押した」ときだけなので、その場で変わるのが正しい |
| 一覧の行 | **即時に翻訳する**（`OnApplyLanguage`） |

### 7.6 セレクタの UI（`StartupPanelView` のみ）

```
StartupPanel 480×420 px（寸法を変えない）
└── Body
    ├── Title "MROCKS"                      top = 8, height 44   （既存）
    ├── LanguageRow                          ★追加: top = 10, height 26, 右上
    │   ├── Button "Language_Ja" "日本語"      52×26（x = +PanelWidth/2 - 12 - 52 - 6 - 52）
    │   └── Button "Language_En" "English"     52×26（x = +PanelWidth/2 - 12 - 52）
    ├── NewWorldButton ...                  （既存のまま）
```

- **パネル寸法・`PanelScale` を変えない**（`PanelSlotPlannerTests` の `StartupWidth = 0.672f` / `StartupHeight = 0.588f` が無変更で通る。実測: `Tests/EditMode/PanelSlotPlannerTests.cs` L29–34）。
- 右上に置く理由: タイトルは中央寄せで 34pt の `MROCKS` は約 120px 幅（**実測 151px。§15.3**）。右端 12px マージンを除いた 118px が空く（52 + 6 + 52 = 110px）。
- 選択中の言語は**枠の色**で示す（`UiFactory.SelectedColor` / `ButtonColor`）。`BlockPalettePanelView` のスウォッチと同じ流儀（`SetSelected`）。
- `"日本語"` / `"English"` は**翻訳しない**（言語名はその言語自身で書く。Localization ガイドの「他言語は英語の 2–3 倍長い」対策としても短い）。定数として `UiStringTable` ではなく View に置く:
  ```csharp
  public const string LanguageLabelJa = "日本語";
  public const string LanguageLabelEn = "English";
  ```

```csharp
// StartupPanelView（追記）
/// <summary>言語セレクタが押された。</summary>
public event System.Action<UiLanguage> LanguageRequested;

/// <summary>選択枠の表示を合わせる（イベントを出さない。<c>SetOcclusionMode</c> と同じ流儀）。</summary>
public void SetLanguageSelection(UiLanguage language);
```

> **逸脱（計画との差）:** `task_plan` Phase 3 の T3 は「言語切替 UI（起動パネル / ツールパネル）」と両方を挙げているが、
> **本設計は起動パネルの 1 か所だけにする。** 理由: ① 要件は「起動時に既定言語で出す」ことで、選択の機会は起動時に 1 回あれば足りる
> ② `ToolPanel` の下端は「終了」が `464px`（余裕 56px）で、`top = 474, height = 40` の行は**計算上は収まる**が、
> 手元 0.55m・`PanelScale 0.0006` で 1px = 0.6mm のため 40px = 24mm の行にボタン 2 つと余白を詰めることになる（`00` §5.4 H15 と同じ懸念）
> ③ セレクタが 2 か所あると、片方の選択表示の同期漏れが起きる。

---

## 8. レイアウト（英語が長い）— パネル寸法を変えない

### 8.1 前提（実測）

| パネル | px | `PanelScale` | 内側の幅 | 文字サイズ | 1 行に入る目安 |
|---|---|---|---|---|---|
| `StartupPanel` | 480×420 | 0.0014 | 432px（左右 24px マージン） | 22pt（ボタン）/ 18pt（見出し） | 英数 約 39 字 / 24 字 |
| `BlockPalettePanel` | 480×400 | 0.0006 | 456px（左右 12px） | 18〜24pt | 英数 約 38 字 |
| `ToolPanel` | 480×520 | 0.0006 | 432px（左右 24px） | 20〜24pt | 英数 約 43 字 |
| `ConfirmDialog` | 400×240 | 0.0009 | 360px（本文 20pt）/ 112px ボタン | 18〜20pt | 英数 約 36 字 / ボタン 約 12 字 |
| `StatusBanner` | 600×80 | 0.0006 | 568px | 22pt | 英数 約 51 字（2 行まで） |

> 1 行の目安は「Latin の平均字幅 ≒ 0.5em」での**計算値**。実機のフォント（`UiFont` が解決する OS フォント）での実測は**未確認（推測）**。§8.4 の予算はこの計算値に余裕を掛けた値。

### 8.2 予算（`LanguageBudget` の定数）

| 種別 | ja 上限 | en 上限 | 行数上限 | 適用 |
|---|---|---|---|---|
| `Panel` | 16 文字 | **24 文字** | 1 行 | ボタン / トグル / 見出し / バッジ |
| `Message` | 20 文字 | **34 文字** | 3 行 | 確認ダイアログ本文（`\n` 区切りの各行） |
| `Toast` | 40 文字 | **60 文字** | 2 行 | トースト・パネル内エラー文 |

```csharp
public static class LanguageBudget
{
    public const int PanelJa = 16;
    public const int PanelEn = 24;
    public const int MessageLineJa = 22;   // 実装時に 20 → 22（§13-E2）
    public const int MessageLineEn = 34;
    public const int MessageMaxLines = 3;
    public const int ToastJa = 40;
    public const int ToastEn = 60;
}
```

### 8.3 収まらないときの優先順（この順で試す）

| 優先 | 手段 | 例 |
|---|---|---|
| 1 | **短い英語を選ぶ**（略語を使わない・冠詞を落とす・`&` を使う） | `Quit Without Saving` → 20 文字。`Save & Exit`→`Save & Quit` |
| 2 | **折返しを許容する**（1 行目と 2 行目に分かれる）。`Text.horizontalOverflow = Wrap` は既定（実測: `UiFactory.CreateText` L124） | トースト・本文 |
| 3 | **改行位置を `\n` で明示する**（日本語の「。」の後で切る） | `Dialog_*_Message` |
| 4 | 行高を広げる | **採らない。** 固定 px のパネルでは下端がはみ出し、`PanelSlot`（視角矩形）の計算に影響する（`findings` §6-1） |
| 5 | パネル寸法を変える | **採らない。** `PanelSlotPlannerTests` の 6 定数（`StartupWidth` 等）と `PanelView.WorldWidthMeters` の前提が変わる |

- **`Text.resizeTextForBestFit` を使わない。** 文字サイズが言語ごとに変わり、同じパネルで日本語と英語の見た目が揃わない。
- ボタンのラベルは `CreateButton` が上下 2px・左右 8px の内側に置く（実測: `UiFactory.CreateButton` L155–160）。24 文字 × 20pt ≒ 240px < 432px なので 1 行に収まる。
  **ただし文字数からピクセルは決まらない**（§16.3）。`preferredWidth` の実測で検証すること（`LocalizedLayoutTests`）。
- **`ConfirmDialog` のボタン幅は 112px 固定ではない（実装で修正 / §16.2）。** 実測では
  `Exit Without Saving` が **169px × 2 行 = 70px** 必要で、`buttonHeight = 48px` に**収まらない**
  （**折返し前提は誤り**）。実装ではボタンごとに幅を配分（118 / 136 / 100px）し、英語を
  `Quit Anyway` / `Discard & Exit` に短縮した。**ja の「保存せずに終了」= 126px も
  変更前から内寸 96px に対し折返していた**（§16.2）。

### 8.4 テストで固定する（§9 の T-5）

- 全 `Panel` キーの `en.Length <= 24` / `ja.Length <= 16`（**実装時に 14 → 16 へ修正。§13-E2 を参照**）。
- 全 `Message` キーの**各行**が `en <= 34` / `ja <= 22`（**実装時に 20 → 22 へ修正。§13-E2**）、行数 `<= 3`。
- 全 `Toast` キーが `en <= 60` / `ja <= 40`。
- **ja と en のプレースホルダ集合が一致する**（`{0}` の個数と番号）。
- `ConfirmDialog` のボタン見出し 9 キーは `en <= 24`。

---

## 9. テスト

### 9.1 方針

`findings` §4.4 のとおり、**日本語の文字列を直接 assert しているテストは「ID が解決できること」を検証する形へ移す。**
`MonoBehaviour` に依存しない部分（解決・保存・フォールバック・網羅）は**純クラス**として EditMode で固定する（`ScenePermissionGate` / `GridSnapper` と同じ流儀。実測: `Tests/EditMode/ScenePermissionGateTests.cs`）。

### 9.2 追加するテスト（新規 9 クラス）

| # | クラス / テスト | 固定する内容 |
|---|---|---|
| T-1 | `UiStringTableTests.Count_MatchesEnum` | `UiStringTable.Count == System.Enum.GetValues(typeof(UiStringId)).Length` |
| T-2 | `UiStringTableTests.EveryKey_HasBothLanguages` | 全 ID で `ja` / `en` が非空・非 null（`IsComplete == true`） |
| T-3 | `UiStringTableTests.EveryKey_IsDistinct` | `ja` も `en` も**全キーで一意**（同文重複の検出。`Palette_Color_*` は 9 色が互いに異なる） |
| T-4 | `UiStringTableTests.KindOf_CoversAll` | `kind[]` の長さが `Count` と一致し、全値が `Panel` / `Message` / `Toast` のいずれか |
| T-5 | `UiStringTableTests.Placeholders_MatchBetweenLanguages` | `ja` と `en` の `{n}` 集合が一致 |
| T-6 | `UiStringTableTests.LengthBudget_IsRespected` | §8.4 の予算（日本語・英語とも） |
| T-7 | `UiStringResolverTests.Fallback_ReturnsEnglish_WhenJapaneseMissing` | `UiStringResolver.Resolve(Ja, id, ja: ["",], en: ["Red",])` が `"Red"` を返す（**偽のテーブルを渡す純関数**なので EditMode で分岐を固定できる） |
| T-8 | `UiStringResolverTests.UnknownId_ReturnsEmpty` | `id` がテーブル長以上なら空文字（例外を投げない） |
| T-9 | `LanguageResolverTests.Resolve_Table` | §2.1 の 5 行を表で列挙（`ja` 保存 + `en` 端末 → `Ja` など） |
| T-10 | `LanguageResolverTests.TryParse_RejectsUnknown` | `"fr"` / `""` / `null` / `"JA"`（大文字）は false |
| T-11 | `UiLanguageServiceTests.Initialize_UsesStoredOverDevice` | 保存 `en` + 端末 `Ja` → `Current == En`、`IsExplicit == true` |
| T-12 | `UiLanguageServiceTests.Initialize_FallsBackToDevice` | 保存なし + 端末 `Ja` → `Ja`、`IsExplicit == false` |
| T-13 | `UiLanguageServiceTests.SetLanguage_SavesAndNotifiesOnce` | `Changed` が 1 回。同じ値への再設定では 0 回。`FakeStore.SavedCount` が増える |
| T-14 | `UiLanguageServiceTests.UseDeviceLanguage_ClearsStore` | `Clear()` が呼ばれ `Current` が端末言語へ戻る |
| T-15 | `UiLanguageServiceTests.StoreThrows_StillSwitches` | `Save` が例外を投げても `Current` は変わる（本番の `PlayerPrefs` 失敗で言語が変わらない事故を防ぐ） |
| T-16 | `LocalizedPanelTests.LanguageSwitch_DoesNotAddTexts` | `ConfirmDialogView` / `ToolPanelView` / `StartupPanelView` を EditMode で `AddComponent` し、`GetComponentsInChildren<Text>(true).Length` と `transform.childCount` が言語切替の前後で**不変**。かつ代表ラベルが `ja` → `en` で変わる |
| T-17 | `LocalizedPanelTests.ConfirmDialog_ReappliesReason` | `Show(RestoreAutosave)` の状態で言語を変えると本文・主ボタン・副ボタンが英語になる（`Show` が再実行される） |
| T-18 | `LoadFailureLabelTests.EveryReason_HasKey` | `LoadFailureReason` の全値が `UiStringId` に対応する（`None` は空文字） |

> **EditMode の汚染対策:** 全テストが `[SetUp]` で `UiStrings.Language = UiLanguage.En;` を代入し、`[TearDown]` で `UiLanguage.En` に戻す。`PlayerPrefs` を使うクラスは 1 度も生成しない（§4.2）。

### 9.3 既存テストの差し替え（差分表）

| ファイル | 行 | 現在 | 変更後 |
|---|---|---|---|
| `Tests/EditMode/ConfirmDialogTests.cs` | L171 | `Assert.AreEqual("実行", dialog.PrimaryLabel, ...)` | `Assert.AreEqual(UiStrings.Get(UiStringId.Dialog_ResetOrigin_Primary), dialog.PrimaryLabel, ...)` |
| 同 | L194 | `Assert.AreEqual("復元する", ...)` | `UiStrings.Get(UiStringId.Dialog_RestoreAutosave_Primary)` |
| 同 | L196 | `StringAssert.Contains("復元しない", dialog.MessageText, ...)` | `StringAssert.Contains(UiStrings.Get(UiStringId.Dialog_RestoreAutosave_Secondary), dialog.MessageText, ...)` |
| 同 | L226 / L228 | `"回転して動きます"` / `"元に戻すボタンはありません"` | **キー一致ではなく「本文が非空で 3 行以内」**＋「`Dialog_AlignYaw_Message` と一致」に変更（文言の一部を assert すると ja の編集で壊れる） |
| `Tests/EditMode/PaletteSpecTests.cs` | L84–98 | `AllColors_HaveJapaneseDisplayName` | **削除**（T-3 / T-7 が代替。`Palette_Color_*` の非重複を検証） |
| `Tests/EditMode/OcclusionModeToggleTests.cs` | L55/56/68/76/77 | `"遮蔽: ソフト"` 等の直接比較 | `UiStrings.Get(UiStringId.Occlusion_Soft)` 等 |
| 同 | L106/107 | `StringAssert.Contains("ソフト", ...)` | `Assert.AreEqual(UiStrings.Get(UiStringId.Occlusion_Soft), label.text)` |
| `Tests/EditMode/FloorSurfaceServiceTests.cs` | L173/185/194/217/223/339/343 | `FloorStatusLabel.FallbackText` 等 | **無変更で通る**（`FloorStatusLabel` を `UiStrings` の薄い門番にするため。§9.4） |
| 同 | L324/325/327/328/330/357/358 | `StringAssert.Contains("床が未検出", ...)` 等 | 「ja と en が非空かつ異なる」「`Floor_Fallback` と `Floor_Unavailable` が異なる」へ変更 |
| `Tests/EditMode/PlacementRejectionLabelTests.cs` | L32–41/50/54/58 | `PlacementRejectionLabel.*Text` 比較 | `UiStrings.Get(...)` 比較（プロパティ化により**無変更でも通る**が、意味を ID に寄せる） |
| 同 | L96 | `StringAssert.StartsWith("そこには置けません", ...)` | 「全理由で文言が非空かつ相互に異なる」へ変更 |
| `Tests/EditMode/AutosaveRestoreTests.cs` | L305 | `StringAssert.Contains("復元", message)` | `Assert.AreEqual(UiStrings.Get(UiStringId.Dialog_RestoreAutosave_Message), message)` |
| `Tests/EditMode/BlockPlacementTests.cs` | L224 | `StringAssert.Contains("同じ領域", reason)` | `Assert.IsFalse(string.IsNullOrEmpty(reason))`（理由の文言は `PlacementRejectionLabel` 側で固定済み） |
| `Tests/PlayMode/OriginResetFlowTests.cs` | L135 | `Is.EqualTo("実行")` | `Is.EqualTo(UiStrings.Get(UiStringId.Dialog_ResetOrigin_Primary))` |
| `Tests/PlayMode/YawAlignFlowTests.cs` | L187 | `Is.EqualTo("実行")` | `Is.EqualTo(UiStrings.Get(UiStringId.Dialog_AlignYaw_Primary))` |
| `Tests/EditMode/FloorSurfaceProviderContractTests.cs` | L210 | `Is.EqualTo("MRUK が未初期化")` | **無変更**（`FloorSurfaceSnapshot.Reason` は `Platform.Quest` の診断文字列で UI 非表示。`findings` §4.2 の対象外） |

### 9.4 文言クラスは「門番（facade）」として残す

`OcclusionModeLabel` / `FloorStatusLabel` / `PlacementRejectionLabel` は**削除しない。** `const string` を **`public static string` プロパティ**へ変え、`UiStrings` から引く。

```csharp
// 例: FloorStatusLabel
public static string FallbackText => UiStrings.Get(UiStringId.Floor_Fallback);
public static string UnavailableText => UiStrings.Get(UiStringId.Floor_Unavailable);
public static string DetectedText => UiStrings.Get(UiStringId.Floor_Detected);
```

- 呼び出し側（`BlockPlacementController` L337 / `AppRoot` L425 / `FloorSurfaceService` L268）は**無変更**。
- `Describe(...)` の網羅 `switch` も**無変更**（戻り値が `UiStrings.Get` に変わるだけ）。
- `const` → プロパティの変更点: `const` を要求する文脈（`switch` の `case` ラベル等）で使っていないことを確認済み（実測: 3 クラスの利用箇所は比較・代入のみ）。

---

## 10. 変更する型の一覧

### 10.1 新規

| 型 | 配置パス | 責務 | asmdef |
|---|---|---|---|
| `UiLanguage`（enum） | `Runtime/App/Localization/UiLanguage.cs` | 対応言語。`En = 0` / `Ja = 1` | `MROCKS.App` |
| `UiStringId`（enum） | `Runtime/App/Localization/UiStringId.cs` | 文字列 ID 70 値 | `MROCKS.App` |
| `UiStringKind`（enum） | 同上 | `Panel` / `Message` / `Toast` | `MROCKS.App` |
| `UiStringTable`（static） | `Runtime/App/Localization/UiStringTable.cs` | `ja[]` / `en[]` / `kind[]`。文言の正典 | `MROCKS.App` |
| `UiStrings`（static） | `Runtime/App/Localization/UiStrings.cs` | 現在言語の解決・`Format`・色名 | `MROCKS.App` |
| `LanguageBudget`（static） | `Runtime/App/Localization/LanguageBudget.cs` | §8.2 の予算定数 | `MROCKS.App` |
| `LanguageResolver`（static） | `Runtime/App/Localization/LanguageResolver.cs` | §2 の解決規則（純関数） | `MROCKS.App` |
| `UiStringResolver`（static） | `Runtime/App/Localization/UiStringResolver.cs` | §6 のフォールバック規則（純関数）。偽テーブルで全分岐を固定できる | `MROCKS.App` |
| `ILanguagePreferenceStore` | `Runtime/App/Localization/ILanguagePreferenceStore.cs` | 保存の抽象 | `MROCKS.App` |
| `PlayerPrefsLanguagePreferenceStore` | `Runtime/App/Localization/PlayerPrefsLanguagePreferenceStore.cs` | 本番の保存実装 | `MROCKS.App` |
| `UiLanguageService` | `Runtime/App/Localization/UiLanguageService.cs` | 解決・保存・変更通知（`MonoBehaviour` 非依存） | `MROCKS.App` |
| `LoadFailureReason`（enum） | `Runtime/Core/Storage/LoadResult.cs`（追記） | 読込失敗の理由。**UI を知らない** | `MROCKS.Core` |
| `LoadFailureLabel`（static） | `Runtime/App/Localization/LoadFailureLabel.cs` | 理由 → 文字列 ID | `MROCKS.App` |
| `InMemoryLanguagePreferenceStore` | `Tests/EditMode/Fakes/InMemoryLanguagePreferenceStore.cs` | テスト用の保存先 | `MROCKS.Tests.EditMode` |

### 10.2 変更

| 型 | 配置パス | 変更内容 | asmdef |
|---|---|---|---|
| `PanelView` | `Runtime/App/UI/PanelView.cs` | `BindText` ×2 / `ApplyLanguage()` / `OnApplyLanguage()` を追加。`EnsureBuilt` / `BuildUi` の構造は変えない | `MROCKS.App` |
| `StartupPanelView` | `Runtime/App/UI/StartupPanelView.cs` | `BindText` 適用、`LanguageRequested`、`SetLanguageSelection`、右上に言語ボタン 2 つ。`OnApplyLanguage` で `SetWorlds(Worlds)`。`FormatSummary` は `UiStrings.Format(Startup_RowSummary, ...)` を返す | `MROCKS.App` |
| `BlockPalettePanelView` | `Runtime/App/UI/BlockPalettePanelView.cs` | 見出し・モード・透明度・見本を `BindText` 化（寸法・座標は不変） | `MROCKS.App` |
| `ToolPanelView` | `Runtime/App/UI/ToolPanelView.cs` | 見出し・バッジ・トグル・ボタン 5 種を `BindText` 化。`SetDirty` は `UiStrings.Get(Tool_DirtyBadge)` を使う | `MROCKS.App` |
| `ConfirmDialogView` | `Runtime/App/UI/ConfirmDialogView.cs` | `MessageFor` / `PrimaryLabelFor` / `SecondaryLabelFor` を `UiStrings.Get` へ。`SecondaryLabelFor` の 2 分岐を `Dialog_Cancel` に。`OnApplyLanguage` で `Show(_reason)` | `MROCKS.App` |
| `OcclusionModeLabel` | `Runtime/App/UI/OcclusionModeLabel.cs` | `const` → プロパティ（`UiStrings` 経由） | `MROCKS.App` |
| `FloorStatusLabel` | `Runtime/App/UI/FloorStatusLabel.cs` | 同上 | `MROCKS.App` |
| `PlacementRejectionLabel` | `Runtime/App/UI/PlacementRejectionLabel.cs` | 同上 | `MROCKS.App` |
| `AppRoot` | `Runtime/App/Bootstrap/AppRoot.cs` | `UiLanguageService` の生成・購読・`ApplyLanguageToPanels`。`ShowToast` の文字列を `UiStrings` 由来へ。`LoadFailureLabel` 経由のエラー表示。`NextDisplayName()` の `"World N"` は**翻訳しない**（保存データのため） | `MROCKS.App` |
| `PaletteSpec` | `Runtime/Core/Spec/PaletteSpec.cs` | `DisplayNameJa` と `DisplayNameJaByColor` を**削除**（§5） | `MROCKS.Core` |
| `LoadResult` | `Runtime/Core/Storage/LoadResult.cs` | `Reason` / `SkippedBlocks` を追加、`Ok(...)` に既定値引数。`Message` は据え置き | `MROCKS.Core` |
| `WorldRepository` | `Runtime/Core/Storage/WorldRepository.cs` | 各ファクトリの `Reason` を埋める。`Ok` に `skippedBlocks` を渡す（実測: L234 のスキップ件数） | `MROCKS.Core` |

**asmdef は 1 本も増減しない。** `MROCKS.App` / `MROCKS.Core` / `MROCKS.Tests.EditMode` の `references` も変更しない。

---

## 11. 実装順（依存順）

1. `UiLanguage` / `UiStringId` / `UiStringKind` / `UiStringTable`（文言 70 キー）— **文言は §3.4 の表をそのまま写す。**
2. `LanguageBudget` / `LanguageResolver`。
3. `ILanguagePreferenceStore` / `PlayerPrefsLanguagePreferenceStore` / `UiLanguageService`。
4. `PanelView.BindText` / `ApplyLanguage` / `OnApplyLanguage`。
5. 3 つの文言クラス（`OcclusionModeLabel` / `FloorStatusLabel` / `PlacementRejectionLabel`）を門番化 + `PaletteSpec.DisplayNameJa` 削除。
6. 6 つの View を `BindText` 化（`StatusBannerView` は変更なし）。
7. `LoadResult.Reason` / `SkippedBlocks` + `LoadFailureLabel` + `AppRoot` のエラー表示。
8. `AppRoot` の言語サービス配線 + `ApplyLanguageToPanels`。
9. `StartupPanelView` の言語ボタン。
10. テスト T-1〜T-18 と §9.3 の差し替え。
11. `docs/manual.md` の更新（実装フェーズ。本設計の対象外）。

---

## 12. 課題・申し送り（本設計で決めない / 決められない）

| # | 課題 | 影響 | 扱い |
|---|---|---|---|
| K1 | `docs/02-data-model.md` §1.5 / L307 が `PaletteSpec.DisplayNameJa` を現行 API として書いている | 実装後に記述が古くなる | **未編集**（既存設計書の本文を改変しない指示）。実装フェーズで `02` §1.5 を `UiStrings.GetColorName` へ更新する |
| K2 | 英語の文字幅は**計算値**（§8.1）。実機の `UiFont` が解決する OS フォントでの実測が無い | 折返し・はみ出しの見落とし | **未確認（推測）。** 実装後に Editor / Simulator で `en` の全パネルを目視・スクリーンショットで確認する（PlayMode テストの対象外） |
| K3 | `Application.systemLanguage` が Quest の端末言語（Settings > Device > Language）を正しく返すか | 初回起動の既定言語が `en` に落ちる可能性 | **未確認（推測: 返す）。** 実機で「日本語設定 → `ja` で起動」を確認する。`SystemLanguage.Unknown` の端末では `en`（安全側） |
| K4 | Platform SDK の locale 取得（`Get the User Locale`）を併用するか | 端末言語の取得精度 | 今回は `Application.systemLanguage` のみ。差し替え点は `UiLanguageService.DetectDeviceLanguage()` の 1 か所 |
| K5 | 言語名ボタン（`日本語` / `English`）の翻訳可否 | — | **翻訳しない**（言語名はその言語自身で書く）。定数は `StartupPanelView` に置く |
| K6 | `ToolPanel` に言語セレクタを置くか | — | **置かない**（§7.6 の逸脱記録）。必要になったら `top = 474, height = 40` に 1 行追加できる（余裕 56px の範囲） |
| K7 | `WorldSummary.DisplayName`（`"World N"`）の翻訳 | 一覧の見た目 | **翻訳しない。** 保存データの一部であり、`WorldRepository` の識別子に近い。要件にも言語依存の記述が無い |
| K8 | フォント（`UiFont`）の豆腐リスク | 英語は ASCII なので新リスクは無い | 既存の `00` §5.4 H1 のまま。**英語化でフォント変更は不要**（`findings` §4.3） |
| K9 | `docs/manual.md` の英語版を作るか | ストア提出物 | 今回は**作らない**（アプリ内 UI のみ）。ストアの説明文は `06-store-release.md` §4 のチェックリストで扱う |

---

## 13. 実装記録（T1: ローカライズ基盤 / 2026-12-02）

`docs/05-localization.md` §11 の実装順 **1〜3** を実装済み。**UI の差し替え（4〜9）は T2 / T3 で行う。**

実測: `unity command test status --detail summary` → `{"total":800,"passed":800,"failed":0,"skipped":0,"inconclusive":0}`
（ベースライン 753 + 新規 47）。`recompile_status` = `completed / failed: false / errors: []`。
asmdef は **7 本のまま**（`MROCKS.App` の `references` も未変更）。

### 13.1 追加した型（§10.1 との一致）

§10.1 の「新規」表のうち T1 対象 11 型すべてを表のパスに作成した。
`LoadFailureReason` / `LoadFailureLabel` は T2 の担当として**未着手**（設計どおり）。

### 13.2 キー総数の実測

**70**。3 経路で突き合わせて固定した（`UiStringTableTests.Count_MatchesEnum`）。

| 経路 | 値 |
|---|---|
| `Enum.GetValues(typeof(UiStringId)).Length` | 70 |
| `UiStringTable.Count`（= `JaByKey.Length`） | 70 |
| `EnByKey.Length` / `KindByKey.Length` | 70 / 70 |
| `UiStringTable.ExpectedCount`（設計値） | 70 |

種別内訳: `Panel` 39 / `Message` 5 / `Toast` 26（設計 §3.3 と一致。`Message` が 5 件であることを T-4 で固定）。
§3.4 の表とは機械照合で **70/70 完全一致**（`<br>` → `\n` の変換のみ）。
この時点では**文言を 1 つも変えていない**（T1 の範囲）。
**その後 §16.2 で `Dialog_Quit_Secondary` / `Dialog_Leave_Secondary` の英語 2 件を短縮した**（ja は不変）。

### 13.3 逸脱（意図的に設計から外した点）

> **逸脱 E1: `LanguageBudget.PanelJa` を 16 のまま採用（§8.4 の「ja <= 14」を採らない）**
> 設計 §8.2 の定数表は `PanelJa = 16`、§8.4 のテスト記述は `ja <= 14` で**設計書内が矛盾**している。
> §3.4.1 の正典 `Startup_EmptyList`「保存済みのワールドはありません」が **15 文字**、
> `Startup_LoadSection`「保存済みのワールドを読み込む」が **14 文字**であり、14 では正典の文言が予算違反になる。
> **「§3.4 の文言が正典」を優先**し、§8.2 の 16 を採った。§8.4 の記述は 16 へ修正済み。

> **逸脱 E2: `LanguageBudget.MessageLineJa` を 22 へ変更（§8.2 の 20 から +2）**
> §3.4.5 の正典 `Dialog_RestoreAutosave_Message` の 1 行目「前回の未保存の変更が自動保存されています。」が
> **21 文字**で、20 では正典の文言が予算違反になる。**文言を削らずに済む 22 を採った。**
> 英語側（`MessageLineEn = 34`）は変更していない（実測最大 33）。

**実測した実際の最大値**（`script eval` で全 70 キーを走査）:

| 種別 | ja 最大 | en 最大 | 予算（ja / en） |
|---|---|---|---|
| `Panel` | 22（`Startup_RowSummary` のみ。他は 15 以下） | 23（同キー） | 16 / 24 |
| `Message`（1 行） | 21 | 33 | 22 / 34 |
| `Toast` | 36 | 59 | 40 / 60 |

> `Startup_RowSummary` は**一覧の行**であり、`Panel` 予算の対象外として扱う（ボタンではなく
> 横 432px の行全体に置かれ、`{0}` `{1}` `{2}` に実データが入る）。テストでは `Panel` 予算から除外し、
> 代わりに「プレースホルダ集合が ja / en で一致すること」で固定している。

> **逸脱 E3: `UiLanguageService.SetLanguage` は「同じ値でも保存する」**
> 設計 §4.3 は「同じ値への `SetLanguage` では `Changed` を発火しない」とだけ定めていた。
> 実装では**通知はしないが保存は行う**。理由: 「端末言語へ戻す（`Clear`）→ 同じ言語を選び直す」と、
> 保存値が無いままになり、次回起動で端末言語に戻ってしまう。`SetLanguage_SameValue_StillSaves` で固定した。

> **逸脱 E4: `UiStringTableTests.EveryKey_IsDistinct` は「全キー一意」では成立しない**
> 設計 §3.2 が「同一文言でも ID を共有しない」と定めており、意図的な同文が 4 組ある
> （「終了」×2 /「実行」×2 /「保存して終了」×2 /「保存せずに終了」×2、en は `Quit`×2 / `Apply`×2）。
> **意図した重複 4 組を `IntentionalDuplicateGroups` に明示**し、**それ以外の重複が出たときだけ落ちる**
> テストにした。T2 で `ConfirmDialogView` の副ラベルを `Dialog_Cancel` へ寄せても
> `Dialog_Quit_Secondary` / `Dialog_Leave_Secondary` の重複は残るため、この扱いを維持する。

### 13.4 T2 / T3 への申し送り

1. **`PanelView.BindText` / `ApplyLanguage` / `OnApplyLanguage`** は未実装（T2）。§7.2 のシグネチャどおり。
2. 文言クラス 3 種（`OcclusionModeLabel` / `FloorStatusLabel` / `PlacementRejectionLabel`）の**門番化**は未着手（T2）。
   `const` → `public static string` プロパティへ変える（§9.4）。
3. `PaletteSpec.DisplayNameJa` の**削除**は未着手（T2）。削除後は `docs/02-data-model.md` §1.5 の更新が必要（§12 K1）。
4. `LoadResult.Reason` / `SkippedBlocks` と `LoadFailureLabel` は未着手（T2）。
5. `StartupPanelView` の言語ボタンと `AppRoot` の配線は未着手（T3）。
6. **`Toast_AutosaveDetected`（ja）は「前回の未保存の変更が自動保存されています（ブロック {0} 個）」**。
   `Dialog_RestoreAutosave_Message` と語尾が似ているが**別 ID**（同じ文言を共有しない規約）。

---

## 14. 実装記録（T2: UI 文字列の外部化 / 2026-12-02）

§11 実装順の **4〜8** を実装。**言語セレクタ UI と `AppRoot` のサービス配線（9）は T3。**

実測: `unity command test status --detail summary` → `{"total":820,"passed":820,"failed":0}`（T1 の 800 + 新規 20）。
`recompile_status` = `completed / failed: false / errors: []`。asmdef は **7 本のまま**（変更 0）。

### 14.1 `Runtime/App/UI/` の日本語リテラル残存（実測）

`grep -nE '"[^"]*[ぁ-んァ-ヶ一-龠][^"]*"' *.cs | grep -vE '^\S+:[0-9]+:\s*(///|//)' | grep -v 'Tooltip\|Header'`
→ **4 件。すべて `Debug.Log*` の中**（`ConfirmDecisionApplier` 2 行 / `UiFont` 2 行）。
**エンドユーザー可視の日本語リテラルは 0 件。** 対象 7 ファイル（`OcclusionModeLabel` / `FloorStatusLabel` /
`PlacementRejectionLabel` / `ConfirmDialogView` / `StartupPanelView` / `BlockPalettePanelView` / `ToolPanelView`）
はいずれも 0 件。

### 14.2 `ApplyLanguage()` が GameObject を作らないことの固定

- `LocalizedPanelTests.LanguageSwitch_DoesNotAddTexts`: `StartupPanel`（行 1 本あり）/ `Palette` / `Tool` /
  `ConfirmDialog` の 4 枚で、ja→en の前後で `GetComponentsInChildren<Text>(true).Length`・
  全子孫数・`transform.childCount` が**不変**であることを `Assert.AreEqual` で固定。
- `ApplyLanguage_BeforeBuild_CreatesNothing`: **未構築のパネルに呼んでも子が 0 のまま**。
  `ApplyLanguage` は `EnsureBuilt` を呼ばない実装にした（不変条件を例外なく成立させるため）。
- 文言が実際に変わる側も固定: `LanguageSwitch_RebuildsStartupRows` / `ConfirmDialog_ReappliesReason` /
  `ConfirmDialog_KeepsReasonAcrossLanguageSwitch` / `LanguageSwitch_UpdatesDirtyBadge` /
  `ConfirmDialog_CancelLabel_FollowsLanguage`。

### 14.3 逸脱（設計に無かった / 設計と変えた点）

> **逸脱 E5: `StartupPanelView.ClearRows` を `Application.isPlaying ? Destroy : DestroyImmediate` へ**
> 設計 §10.2 は「`OnApplyLanguage` で `SetWorlds(Worlds)` を呼び直す」とだけ書いている。
> ところが **EditMode では `Object.Destroy` が効かない**（遅延破棄のフレームが来ない）。
> 行を作り直すと古い行が残り、`World_0` が二重に見つかって
> `Destroy may not be called from edit mode!` が出た。既存の `GridLineRenderer` /
> `OriginMarkerRenderer` と同じ流儀（`Application.isPlaying` で分岐）に揃えた。
> **実機（Play モード）の挙動は変わらない。**

> **逸脱 E6: `ConfirmDialogView.Show` にキャンセルボタンの文言代入を追加**
> 設計 §10.2 は「`MessageFor` / `PrimaryLabelFor` / `SecondaryLabelFor` を `UiStrings.Get` へ」とだけ
> 書いている。`BuildUi` のキャンセルラベルを `string.Empty` にすると、**キャンセルの見出しが空**になる。
> `Show` を「本文とボタン見出しを理由に合わせる唯一の入口」と位置づけ、
> `_cancelButton.GetComponentInChildren<Text>().text = UiStrings.Get(Dialog_Cancel)` を `Show` で代入する。

> **逸脱 E7: `ToolPanelView` の未保存バッジは `BindText` に載せない**
> `● 未保存` は**非表示時に空文字**にする必要がある（`SetActive(false)` ではなく
> `text = string.Empty`。実測: `ToolPanelView.SetDirty`）。登録簿方式は「常に解決関数を呼ぶ」ので、
> 登録すると非表示中も文言が入る。**`OnApplyLanguage` で「表示中のみ」引き直す**形にした
> （`SetActive` は呼ばないので表示状態は変えない）。`Text` 数は不変（T-16 を満たす）。

> **逸脱 E8: `LoadFailureLabel.IdOf(None)` は `Startup_LoadError_Unreadable`（安全弁）**
> 設計 §3.6 は「`Ok` は `null` を返さず `Unreadable` に落とさない」とだけ書き、`IdOf` の
> `None` の値を定めていなかった。`IdOf` は `UiStringId` を返す以上 `None` の値が要る。
> **`Describe` が `IsOk` で先に `string.Empty` を返す**ので実経路では通らない。
> 万一 `None` が来たら最も無害な「読めない」を返し、**例外で画面を固めない**。
> テストは `None` を 1 対 1 の対象外にしている（`EveryReason_HasKey`）。

> **逸脱 E9: 「正面の向きが取れません。」は `Toast_YawDegenerate` に寄せた**
> 設計 §3.4.7 に「目線が取れない」専用キーが無い。`Toast_YawNoWorld` は
> 「Z 軸を合わせられませんでした。」（＝ワールドが無い）で意味が違う。
> 旧コードの「正面の向きが取れません。水平方向を向いてから押してください。」は
> 案内文として `Toast_YawDegenerate` が正しい。`Toast_YawNoWorld` は
> 「ワールドが無い」経路にのみ残した。

### 14.4 申し送り（T3 / ドキュメント）

1. `StartupPanelView` の言語セレクタ（`LanguageRequested` / `SetLanguageSelection`）と
   `AppRoot` の `UiLanguageService` 生成・`Changed` 購読・`ApplyLanguageToPanels` は**未実装**（T3）。
2. **`docs/02-data-model.md` §1.5 が `PaletteSpec.DisplayNameJa` を現行 API として書いたまま**（§12 K1）。
   実装で削除したので、T3 完了時に `UiStrings.GetColorName` へ更新する。
3. PlayMode（`OriginResetFlowTests` / `YawAlignFlowTests`）は `UiStrings.Get(...)` 比較へ修正し
   **コンパイルは通過**。実行は既知の環境問題（`Playmode tests were aborted because the player was stopped.`）
   で完走しないため**未検証**（今回の変更起因ではない）。

---

## 15. 実装記録（T3: 言語セレクタ UI と配線 / 2026-12-02）

§11 実装順の **9** を実装。**§11 の 1〜9 がすべて完了**（10〜11 はテストとドキュメント）。

実測: `unity command test status --detail summary` → `{"total":830,"passed":830,"failed":0}`（T2 の 820 + 新規 10）。
`recompile_status` = `completed / failed: false / errors: []`。asmdef は **7 本のまま**。

`LanguageRequested` / `Changed` の**購読 2 本・解除 2 本が対**（`AppRoot.cs` L1146/L1155 と L1208/L1215）。
`grep -c 'UiStrings\.Language' AppRoot.cs` = **0**（書き込みも読み取りも 1 経路に閉じている）。

### 15.1 言語ボタンの実測座標（Body ローカル px、原点 = パネル中心）

| 要素 | left | right | top | bottom | w×h |
|---|---|---|---|---|---|
| `Language_Ja` | 118 | 170 | 200 | 174 | 52×26 |
| `Language_En` | 176 | 228 | 200 | 174 | 52×26 |
| `Title` | -228 | 228 | 202 | 158 | 456×44（**文字の実幅 151px**） |
| `NewWorldButton` | -216 | 216 | 150 | 98 | 432×52 |

- 言語ボタン下端 y=+174、`NewWorldButton` 上端 y=+150 → **縦 24px 空く**。
- タイトル（文字右端 ≒ +76）と言語ボタン左端 +118 → **横 42px 空く**。
- **パネル寸法（480×420）・`PanelScale`（0.0014）・既存ボタン座標は不変**。
  `PanelSlotPlannerTests` は**無修正で通過**（`StartupWidth = 0.672` / `StartupHeight = 0.588`）。

### 15.2 逸脱（設計に無かった / 設計と変えた点）

> **逸脱 E10: 言語ボタンの配置に `PlaceTop` を使わない**
> 設計 §7.6 は座標式のみを示す。既存の `PlaceTop` は「左右いっぱいに伸ばす」ヘルパなので
> 52px 固定幅にならず、タイトル全幅を覆ってしまう。`anchorMin/Max = (1,1)` / `pivot = (1,1)` /
> `anchoredPosition = (-右マージン, -10)` / `sizeDelta = (52, 26)` で置いた。**結果の座標は設計式と一致**（§15.1）。

> **逸脱 E11: 言語ボタンだけラベルの内側を 2px に詰めた**
> `UiFactory.CreateButton` の既定内側は左右 8px。実測で `English`（13pt）が 45px に対し内側 36px となり
> **折り返す**。この 2 ボタンに限り `offsetMin/Max` を 2px にした。`UiFactory` は**変更していない**
> （既存ボタンへの影響 0）。

> **逸脱 E12: `LanguageButtonFontSize = 13`（設計に文字サイズの指定が無い）**
> 52×26 に 2 語を 1 行で収めるための実測値（`English` = 45px / 内側 48px）。既定 22pt では収まらない。

> **逸脱 E13: `AppRoot.LanguageService` を public で公開した**
> PlayMode / 診断で `Current` を観測するための**読み取り専用の口**。`SetLanguage` を呼ぶ経路は
> 作っていない（`OnLanguageRequested` 経由のみ）。不要になれば削除できる。

> **逸脱 E14: `CurrentLanguage` のフォールバックを `UiLanguage.En` にした**
> 当初 `UiStrings.Language` を読んでいたが、§4.1「書き込むのは `UiLanguageService` だけ」を
> **読み取りにも及ぼして** 1 経路に閉じた。`UiLanguage` の既定値と同じ側なので挙動は同じ。

> **逸脱 E15: `EnterStartupMenu` にも `SetLanguageSelection` を追加**
> 起動時（要件 11）に加え、編集モードから戻るたびに正典から引き直す。
> `SetLanguageSelection` はイベントを出さず `EnsureBuilt` も呼ばないので副作用は無い。

### 15.3 設計の記述の誤り（実測で判明）

- §7.6 の「34pt の `MROCKS` は**約 120px** 幅」は**実測 151px**（`Text.preferredWidth` / `Hiragino Sans`）。
  結論（110px は収まる / 余白 42px）は変わらないが、**根拠の数値を 151px に訂正する**。

### 15.4 残作業（T4 / T5 / レビュー）

1. `docs/manual.md` の更新（言語切替の操作が増えた。実装フェーズの最後）。
2. T4: `applicationId` / `companyName` / `bundleVersion` / Android アイコン / ビルド（`findings.md` §9 の手順）。
3. T5: `06-store-release.md` §7 の進捗表を実測で埋める。
4. `code-reviewer` のレビュー。

---

## 16. 実装記録（T4 後のレイアウト検証 / 2026-12-02）

目視の代わりに **`script eval` で 4 パネルを実際に組み立て、全 `Text` の
`rect` 実寸 vs `preferredWidth` / `preferredHeight` を ja / en で比較**した。
`Canvas.ForceUpdateCanvases()` の後で測るので、`Text` の折返し結果が反映される。

### 16.1 検出した破綻（日本語のみでは見えない）

| 対象 | 実測 |
|---|---|
| `Palette_AlphaLabel`（en） | `Opacity` = **65px** 必要 / 枠 64px → 2 行折返しで高さ超過 |
| `Palette_PreviewLabel`（en） | `Preview` = **58px** 必要 / 枠 44px → 同上 |
| `Dialog_*_Secondary`（en） | `Exit Without Saving` = **169px × 2 行 = 70px** / 内寸 96×44px → 収まらない |
| `Dialog_*_Secondary`（ja） | **「保存せずに終了」= 126px / 内寸 96px → 変更前から折返し**（気付かれていなかった） |

**`StartupPanelView` / `ToolPanelView` は問題なし。** `StartupPanel` の `English`（45px）は
48px 枠に収まっており、E11 の内側 2px 詰めが効いている。

### 16.2 修正（`findings.md` §12 に詳細）

- `BlockPalettePanelView`: `AlphaLabel` 64→**76** / `AlphaSlider` x 80→**92**（幅は式へ）、
  `PreviewLabel` 44→**68** / `PreviewSwatch` x 60→**84**（幅は式へ）。
- `ConfirmDialogView`: ボタン幅を**均等 112 から配分（118 / 136 / 100）へ**、ラベル内側 8→4px、
  英語を `Quit Anyway` / `Discard & Exit` へ短縮（**ja 文言は不変**）。

**修正後の実測: `H-OVER count = 0 / WRAP count = 0`（4 パネル × ja/en）。**

### 16.3 §8.3 の記述の訂正

> **設計 §8.3 は「`Quit Without Saving`（20 文字）は 2 行に折り返せば収まる（44px）」としていたが、
> 実測は 2 行で 70px 必要で収まらない。** また **§8 の文字数予算（`Panel en <= 24`）は
> 「文字数」であって「ピクセル」ではない**ため、この破綻を検出できなかった。
> **教訓: 固定 px のパネルでは、文字数予算に加えて `preferredWidth` の実測が必要。**
> `LocalizedPanelTests` に「全 `Text` が `preferredWidth/Height` 内に収まる」検証を足すことを推奨（§17）。

### 16.4 残る既存不具合（今回の対象外）

`ConfirmReason.RestoreAutosave` の**日本語本文**が `prefH=108` に対し枠 92px で超過する。
**変更前から同一**（`git show HEAD` の `PlaceTop(..., 92f, ...)` と文言が同一）で、
`verticalOverflow = Overflow` により上下 8px ずつはみ出して描画されるが、
**ボタン上端まで 48px の余白があり重ならない**。`PanelHeight` を変える対応は
`PanelSlot` に影響するため今回は未実施。**将来は 3 行目を 16 文字程度へ短縮する**ことを推奨。

---

## 17. レビュー指摘への対応（2026-12-02 / code-reviewer: APPROVE・Blocking 0）

レビューは **APPROVE（Blocking risk 0 件）**。Non-blocking のうち実害のある 3 件を修正し、
残りは意図を記録した。

### 17.1 修正したもの

| # | 指摘 | 対応 |
|---|---|---|
| **N-1** | §3.4.5 の正典テーブルが実装と 2 行ずれ（`Quit Without Saving` / `Exit Without Saving` のまま）。§13.2 は「文言は 1 つも変えていない」と書いていた | §3.4.5 を実装値（`Quit Anyway` / `Discard & Exit`）へ。§13.2 を「T1 時点では未変更。§16.2 で en 2 件を短縮」へ訂正。**放置すると次の担当者が長い英語へ戻して `LocalizedLayoutTests` を赤くする**ため最重要 |
| **N-2** | `LoadResult.Message` がどの経路からも出なくなり、「`corrupt/` へ退避した」という診断情報が失われた | `AppRoot.LoadRequestedWorld` の失敗時に `Log($"... reason=... message=...")` を追加（`docs/05` §3.6 の「`Message` はログ専用」を実装） |
| **N-7** | `OnApplyLanguage → SetWorlds → ClearRows` で、PlayMode では `Destroy` がフレーム末のため 1 フレームだけ旧行と新行が同居し、一覧の高さが一時的に倍になる | `ClearRows` で `SetActive(false)` を先に呼ぶ。**`Destroy` の意味は変えない**ので EditMode の分岐（E5）はそのまま |
| **N-3** | `AGENTS.md` が「applicationId は未変更」のまま（同ファイル内で自己矛盾）。テスト件数も 830/27 のまま | `com.mrocks.app` / `Mrocks` / `1.0.0` / `versionCode 1`、EditMode **835** / PlayMode **40**、ファイル数 69（62/7）へ更新 |
| **N-4** | `docs/` に「未実装」表記と旧実測値が残存 | `00-index` の「未実装」→「実装済み」、`applicationId` の実測表、`Editor/` の `.cs` 0→1、`02` の `persistentDataPath` 例（`com.mrocks.app` / `Mrocks`）を更新。`05` の §8.2 コードブロック `MessageLineJa 20→22`、§8.4 の ja 上限、§9.2 のクラス数 6→9 も修正 |
| **N-5** | `Common_Language` が完全な死キー（意図が読めない） | **キーは保持**（設計の 70 キー・`ExpectedCount`・`docs/05` §3.4 の 3 箇所を同時に変える必要があり、見出しを足す余地も残す）。`UiStringTableTests.IntentionallyUnusedIds` に明示し、`IntentionallyUnusedIds_AreDeclaredAndValid` で実在を固定 |

### 17.2 修正しないもの（意図を記録）

| # | 指摘 | 判断 |
|---|---|---|
| N-6 | `UseDeviceLanguage` / `IsExplicit` / `AppRoot.LanguageService` が本番未使用 | **意図どおり。** `UseDeviceLanguage` は「端末言語へ戻す導線は作らない」決定（§7.6）の対になる API で、`IsExplicit` は「端末追従中か」を表す状態。`AppRoot.LanguageService` は診断用の読み取り口。**公開 API として残す**（削除すると判断根拠のテストも消える） |
| N-8 | 文言そのものを機械検証する仕組みが無い | **今回は追加しない。** `docs/05` §3.4 をパースするテストは設計書の書式に依存し、書式変更で壊れる。**代わりに N-1 の型の問題を「正典テーブルと実装の 2 箇所を同時に更新する」運用で防ぐ**。将来、翻訳者へ渡す段階で XLSX を正典にするなら、そのときに機械照合を入れる |
| Nit | 空行・`LanguageLabelJa` の位置・`SetDirty`/`OnApplyLanguage` の重複・`ConfirmDialogTests` の意図検証の弱まり・`Title` との重なり未検証・`LocalizedPanelTests` のカバレッジ穴 | **今回は対応しない。** 挙動に影響せず、`LocalizedLayoutTests`（`preferredWidth` 実測）と `StartupLanguageSelectorTests`（既存ボタンとの `Rect.Overlaps`）で主要な退行は捕まる。Nit は次の変更時に併せて直す |

### 17.3 レビューで「問題ない」と確認された点（記録）

- `PanelView.ApplyLanguage` の `_built` 早期 return は正しく、未構築パネルでも文言は欠けない。
- `_localizedTexts` は **`BuildUi` 内の 15 箇所でしか登録されない**ため解放漏れは起きない
  （一覧の行は `SetWorlds` が直接作り登録しない）。
- `UiStrings.Language` の書込は `UiLanguageService` の 2 箇所と各テストの `SetUp`/`TearDown` のみ。
  **`PlayerPrefs` を触るテストは 0 件。**
- 70 キーの **enum の順序・値 0..69・種別・件数は `docs/05` §3.4 と完全一致**。
- `LanguageBudget` の緩和（E1/E2）でテストは**形骸化していない**（`LimitOf` 経由・余裕 1〜3 文字）。
- manifest の `tools:node="remove"` は **SDK 再生成で消えない**
  （`OVRManifestPreprocessor` は `RECORD_AUDIO` を `modifyIfFound: false` で扱い、
  `MODIFY_AUDIO_SETTINGS` / `BLUETOOTH` は対象タグに無い）。APK 実測でも 3 件 0。
- XRI 型・`xr.hands` / `arfoundation` の直接依存は 0 件。`SampleScene.unity` は未変更。
- `wants.md` の数値仕様（辺 6 段階・9 色・透明度・0.5m）は不変。
