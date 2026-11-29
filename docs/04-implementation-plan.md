# 04 — 実装計画 / テスト戦略 / `unity` CLI コマンド集

> **本書の状態:** Phase 8（設計書同期）で実装結果に合わせて更新済み。**T0〜T12 はすべて完了**（T12-3 の設計書更新は本作業）。
> 設計時の想定と実装が違う箇所は `> **逸脱:**` として理由付きで明記する。実測のテスト数は §3 に記載。

---

## 1. 前提と守るべき制約

| 制約 | 出所 | 現状 |
|---|---|---|
| ブランチは `ai-master` とそこから切ったもののみ。`master` へマージしない | ユーザー明示 | 遵守 |
| Unity プロジェクトは `MROCKS/`。編集は `unity` CLI を積極的に使う | ユーザー明示 / `AGENTS.md` | 遵守 |
| 実機確認はしない。**Meta XR Simulator** を使う（ただし depth は供給されない） | ユーザー明示 / W5 | 遵守。depth 依存の項目は `01` §10 に「実機確認」として分離 |
| XRI 型は使わない。`Oculus.Interaction.*` を使う | `AGENTS.md` | 遵守（`MROCKS.*` に `Unity.XR.Interaction.Toolkit` 参照 0 件） |
| `com.unity.xr.hands` / `arfoundation` / `compositionlayers` / `test-framework` を manifest に直接足さない | `AGENTS.md` | 遵守（`Packages/manifest.json` に該当なし） |
| オクルージョンはプラットフォーム別、インタラクションは共通。CG 手での遮蔽は禁止 | `wants.md` / `AGENTS.md` | 遵守（`Platform.Abstractions` / `Platform.Quest` で分離。`RemoveHands = false` 固定） |
| `Assets/Plugins/Android/AndroidManifest.xml` は手で書き換えない | `AGENTS.md` | 遵守 |
| SDK 自動生成アセット（`Assets/Resources/MetaXRAcoustic*.asset` 等）を消さない | `AGENTS.md` | 遵守 |

**設計担当からの申し送り（実績）:** `docs/00-index.md` §5 の課題のうち Q1（原点再設定 = 案 A）/ Q2（削除）/
Q9（右手表示 = 2 段階）は **2026-11-29 のユーザー決定で解決**した。Q3〜Q8 / Q10 は設計時の暫定回答のまま実装している。

---

## 2. タスク分割（依存順）

フェーズは `task_plan.md` の Phase 3〜7 と対応させる。**T0 は Phase 3 の前に必ず通す**（既存状態の固定）。

### T0 — 基準状態の固定（0.5 日）

**目的:** 「今の状態」を記録し、以降の変更で壊れたことを検出できるようにする。

| # | タスク | 成果物 | 検証 |
|---|---|---|---|
| T0-1 | シーン・設定のスナップショット取得 | 作業ログ（`findings.md` 追記） | 下記コマンドの出力を保存 |
| T0-2 | `OVRCameraRigRef._ovrCameraRig` の修復 | シーン変更 | Play Mode で NRE 0 件 |
| T0-3 | `EnvironmentDepthManager` の設定を固定 | 変更なし（確認のみ） | `_occlusionShadersMode: 2`, `_removeHands: 0` |
| T0-4 | `AROcclusionFeature`（Android）が `m_enabled: 1` であることを確認 | 変更なし | `OpenXR Package Settings.asset` |
| T0-5 | シーンに `AROcclusionManager` / `ARShaderOcclusion` が無いことを確認 | 変更なし | `gameobject find --type AROcclusionManager` が空 |
| T0-6 | `OVRManager._trackingOriginType: 1`（FloorLevel）を確認 | 変更なし | `component get_fields` |
| T0-7 | `PointableCanvasModule` の exclusive 設定を確認 | 必要なら変更 | `component get_fields` |
| T0-8 | デモ残骸（`Sphere` ルート）の削除可否を判断 | 削除推奨 | `gameobject delete` |

```bash
# T0-1 スナップショット
unity command editor status
unity command scene get_hierarchy --format json
unity command component get_fields \
  --target "/EnvironmentDepthManager" --component EnvironmentDepthManager
unity command component get_fields \
  --target "/[BuildingBlock] OVRComprehensiveInteractionRig" \
  --component OVRCameraRigRef
unity command component get_fields \
  --target "/OVRCameraRig" --component OVRManager \
  --field _trackingOriginType --detail value
unity command build get_settings
unity command settings.player get

# T0-2 修復（01-architecture.md §4.2 の script eval）
unity command script eval --code '...'

# T0-5 二重管理チェック
unity command gameobject find --type AROcclusionManager
unity command gameobject find --type ARShaderOcclusion

# T0-8 デモ残骸の削除
unity command gameobject delete --target "/Sphere"
```

**完了条件:** Play Mode を 10 秒動かして `console get --level error` が空。

---

### T1 — asmdef と骨組み（1 日）

**依存:** T0

| # | タスク | 成果物 |
|---|---|---|
| T1-1 | ディレクトリ作成（`Assets/Mrocks/{Runtime,Editor,Tests,UI,Materials,Prefabs}`） | フォルダ |
| T1-2 | asmdef 7 本を作成（`01-architecture.md` §2.2 の JSON。A5 `MROCKS.Editor` は最小構成でよい） | `*.asmdef` × 7 |
| T1-3 | 空の namespace / クラスを 1 つずつ置いてコンパイルを通す | `BlockSpec.cs` のみ実装 |
| T1-4 | テスト asmdef 2 本を作成し、`test list` で 1 件検出させる | `MROCKS.Tests.EditMode` / `.PlayMode` |
| T1-5 | `TutorialInfo` を `MROCKS.Editor` から参照できることを確認（`ReadmeEditor.cs` が `Assembly-CSharp-Editor` から移動するか、asmdef 無しのまま残す） | 判断ログ |

> **注意（T1-5）:** `Assets/TutorialInfo/Editor/ReadmeEditor.cs` は現在 asmdef が無いため `Assembly-CSharp-Editor` に入っている。`MROCKS.Editor` を作っても影響しない（互いに独立）。**`TutorialInfo` は触らない**（テンプレート同梱物）。`MROCKS.*` の asmdef は `Assets/Mrocks/` 配下にのみ置くことで、`TutorialInfo` のアセンブリ分離を変えない。

```bash
# asmdef はテキストなので write で作成（pipeline に asmdef 専用コマンドは無い）
# 作成後、コンパイルを待つ
unity command script recompile
unity command script recompile_status
unity command test list --mode editor
```

**完了条件:** `test list` が 1 件以上を返し、`console status` の `groundTruth.compilationFailed == false`。

---

### T2 — Core の純ロジック（2 日）

**依存:** T1

| # | タスク | ファイル | 単体テスト |
|---|---|---|---|
| T2-1 | `BlockSpec` / `GridSpec` | `Core/Spec/BlockSpec.cs`, `GridSpec.cs` | D1–D3 |
| T2-2 | `BlockEdgeMeters` / `BlockColorId` / `Int3` | `Core/Model/` | D3, `Int3` 等価性 |
| T2-3 | `BlockData` + `IsValid()` | `Core/Model/BlockData.cs` | D4–D6, D8 |
| T2-4 | `WorldData` | `Core/Model/WorldData.cs` | — |
| T2-5 | `GridFrame`（`AtFeet`, `WorldToLocal`, `CellMinToWorld`, `CellCenterToWorld`） | `Core/Grid/GridFrame.cs` | 往復変換 |
| T2-6 | `GridSnapper.SnapMinCell` | `Core/Grid/GridSnapper.cs` | §`02` 例 1・例 2 |
| T2-7 | `GridRebase.RebaseCell` / `CellDelta` | `Core/Grid/GridRebase.cs` | §`02` 例 3・例 4・例 5, D11–D14 |
| T2-8 | `PaletteSpec`（9 色テーブル） | `Core/Spec/PaletteSpec.cs` | 件数一致 |

**完了条件:** EditMode テストがすべて通る（T3 と同時に整備してよい）。

---

### T3 — 保存（2 日）

**依存:** T2

| # | タスク | ファイル | テスト |
|---|---|---|---|
| T3-1 | `WorldFileModel`（DTO） | `Core/Storage/WorldFileModel.cs` | — |
| T3-2 | `WorldData` ↔ `WorldFileModel` の変換 + 構造検証 + mm 変換 | `Core/Storage/WorldFileMapper.cs` | D7 / D8 / D9 |
| T3-3 | `WorldMigration.Migrate`（v1 のみ、`out skippedBlocks`） | `Core/Storage/WorldMigration.cs` | D9 |
| T3-4 | `WorldRepository`（List / Load / Save / SaveAutosave / TryLoadAutosave / Delete / **DeleteAutosave**） | `Core/Storage/WorldRepository.cs` | D10, D15 |
| T3-5 | 原子的書き込み（`File.Replace` + **`.bak` 退避フォールバック** + 差し替え口） | `WorldRepository` 内 | D20, D21 |
| T3-6 | `IWorldClock` と `SystemWorldClock` | **`Core/Storage/IWorldClock.cs`**（★設計では `Platform.Abstractions/`） | — |

> **逸脱（T3-6）:** `IWorldClock` は `Platform.Abstractions/` ではなく **`Core/Storage/`** に置いた。
> 名前空間は `Mrocks.Platform` のまま。理由は `WorldRepository`（Core）が使うため、Abstractions に置くと
> Core→Abstractions の逆依存になる（`01` §1.1.1）。

**テスト用の `persistentDataPath`:** `Path.Combine(Path.GetTempPath(), "mrocks-tests", Guid.NewGuid().ToString("N"))`。`[TearDown]` で削除。

**完了条件（達成済み）:** JSON 往復テストが通り、生成された実ファイルを目視で確認できる（§`02` §3.3 の例と同じ構造）。

---

### T4 — 状態機械とセッション（1.5 日）

**依存:** T2, T3

| # | タスク | ファイル | テスト |
|---|---|---|---|
| T4-1 | `AppStateMachine`（遷移表 `01` §3.2 を全実装） | `Core/Session/AppStateMachine.cs` | 全遷移 |
| T4-2 | `WorldSession`（`IsDirty` 指紋方式） | `Core/Session/WorldSession.cs` | D7 系 + 指紋 |
| T4-3 | `TryAddBlock`（重複判定 + 上限） | `WorldSession` | I5 |
| T4-4 | 遷移の網羅テスト（`StartupMenu` → `WorldEditing` → `Confirming` → …） | テスト | — |

**完了条件:** 状態機械のテストで「未保存で離脱 → `Confirming`」が検証できる。

---

### T5 — プラットフォーム抽象と Quest 実装（1.5 日）

**依存:** T1

| # | タスク | ファイル | テスト |
|---|---|---|---|
| T5-1 | `IOcclusionProvider` / `OcclusionMode` / `IAppLifecycleSource` / `IPlatformInfo` | `Platform.Abstractions/`（**4 ファイル**） | — |
| T5-2 | `EnvironmentDepthOcclusionProvider` | `Platform.Quest/Occlusion/` | I7, I8（フェイクで） |
| T5-3 | `QuestAppLifecycleSource`（`OVRManager` の static イベントを購読） | `Platform.Quest/Lifecycle/` | — |
| T5-4 | `QuestRigAutoWiring` | `Platform.Quest/Rig/` | T0-2 の再発防止 |
| T5-5 | `QuestPlatformInfo` | `Platform.Quest/` | — |
| T5-6 | `IOcclusionProvider` の契約テスト用フェイク | `Tests/EditMode/Fakes/FakeOcclusionProvider.cs` | I7, I8 |

> **逸脱（T5-1）:** 設計時は `IWorldClock` もここに含めていたが、T3-6 のとおり Core へ移した。`Platform.Abstractions` の実体は 4 ファイル。

**`EnvironmentDepthOcclusionProvider` の単体テスト方針:** `EnvironmentDepthManager` は `MonoBehaviour` で `IsSupported` が static なので、EditMode から直接叩くと環境依存になる。**`IOcclusionProvider` の契約テストはフェイク実装（`FakeOcclusionProvider`）に対して行い、Quest 実装は PlayMode のスモークテスト（例外が出ないこと）に留める。**

**完了条件（達成済み）:** `TryEnable` が Simulator で `false` を返し、`console get --level error` が空。

---

### T6 — 入力抽象と配置（2.5 日）

**依存:** T2, T4

| # | タスク | ファイル | テスト |
|---|---|---|---|
| T6-1 | `IBlockRaySource` | `Core/Contracts/IBlockRaySource.cs` | — |
| T6-2 | `ISelector` の API 確認（`WhenSelected` のシグネチャ） | 調査ログ（`findings.md`） | — |
| T6-3 | `IsdkBlockRaySource` + `TriggerLatch` | `App/Interaction/` | I1, I2, I6 |
| T6-4 | `BlockRaySelector`（選択規則・純ロジック）+ `BlockRayRouter`（薄いラッパー） | `App/Interaction/` | I3, I4, I15 |
| T6-5 | `BlockPlacementController` + `BlockPlacementPlanner`（判定・純ロジック） | `App/Interaction/` | I17〜I20 |
| T6-6 | `BlockPreviewVisual`（持ち手プレビュー + 配置プレビューの 2 段階。`03` §1.7） | `App/Interaction/` | — |
| T6-7 | シーンに `IsdkBlockRaySource` × 2（右手コントローラー / 右手ハンド）を配置し、`RayInteractor` と `Selector` を配線 | シーン（プレハブインスタンスに**追加コンポーネント**として） | PlayMode で配置できる |
| T6-8 | 配置用レイヤ（`MrocksBlock` / `MrocksPreview`）を `TagManager.asset` に追加 | 設定（レイヤ 8 / 9） | — |

> **逸脱（T6-4 / T6-5）:** 設計時は選択規則と配置判定を `MonoBehaviour` の中に直接書く前提だったが、
> **純ロジック（`BlockRaySelector` / `BlockPlacementPlanner`）に切り出した**。理由: `MonoBehaviour` を起こさずに
> 規則を EditMode で固定できる（配置の実経路の PlayMode テストが薄いことの補償。`03` IU3）。

**配線の実体（`OVRComprehensiveInteractionRig` 配下を探す）:**

```bash
# 右手コントローラーの RayInteractor を探す
unity command gameobject find --name "ControllerRayInteractor"
unity command gameobject find --name "HandRayInteractor"
unity command gameobject find --name "Selector"
```

`HandRayInteractor` / `ControllerRayInteractor` の GameObject 名で見つけ、`GetComponent<RayInteractor>()` でコンポーネントを取得する。**型名で `find --type HandRayInteractor` は使わない**（型が存在しない）。

**実装済みの配線（`SampleScene.unity` 実測）:** `IsdkBlockRaySource` は `OVRComprehensiveInteractionRig` の
**プレハブインスタンスに `m_AddedComponents` として 2 つ追加**されている（`_sourceId: right-controller` / `right-hand`）。
`BlockRayRouter._primarySources` にこの 2 つが入り、`_secondarySources` は空。

**完了条件（達成済み）:** Simulator で右手レイがグリッド上に出て、トリガーでブロックが 1 個増える（ログで確認）。

---

### T7 — 表示（ブロック / グリッド）（2 日）

**依存:** T6

| # | タスク | ファイル |
|---|---|---|
| T7-1 | `BlockViewPool`（1m Cube プレハブのプール）+ `BlockView` + `BlockMaterials` | `App/World/` |
| T7-2 | `WorldRenderPlanner`（純ロジック）+ `WorldRenderer`（`WorldData` → シーン構築、`02` §6） | `App/World/` |
| T7-3 | `GridLineSpec`（98 本の線分）+ `GridMeshBuilder` + `GridLineRenderer`（ON/OFF） | `App/World/` |
| T7-4 | `BlockAppearanceResolver`（色 × 透明度 → マテリアル種別 + 色） | `App/World/` |
| T7-5 | `OriginMarkerRenderer`（原点の十字） | `App/World/` |
| T7-6 | `.mat` アセット 3 つ（`BlockLit` / `BlockOutline` / `GridLine`） | `Materials/` |

**グリッド線の仕様（`wants.md`「0.5m 刻みの線を、xyzそれぞれで表示」）:**

`GridSpec` の値（X/Z: ±10 セル = ±5.0m、Y: 0..6 セル = 0..3.0m）に従い、**描画する面を 3 枚に限定**する。全空間に格子を張ると線が数百本になり、Quest 3 のモバイル GPU では無駄。

| 面 | 位置 | 線の内容 | 本数 |
|---|---|---|---|
| 床グリッド | `Y = 0` 平面 | **X 軸方向**の線: `Z = -5.0..+5.0` を 0.5m 刻み（21 本）<br>**Z 軸方向**の線: `X = -5.0..+5.0` を 0.5m 刻み（21 本） | 42 |
| 縦面 1 | `Z = 0` 平面 | **X 軸方向**の線: `Y = 0..3.0` を 0.5m 刻み（7 本）<br>**Y 軸方向**の線: `X = -5.0..+5.0` を 0.5m 刻み（21 本） | 28 |
| 縦面 2 | `X = 0` 平面 | **Z 軸方向**の線: `Y = 0..3.0` を 0.5m 刻み（7 本）<br>**Y 軸方向**の線: `Z = -5.0..+5.0` を 0.5m 刻み（21 本） | 28 |

これで **X / Y / Z の 3 軸すべての方向の線**が表示され、`wants.md` の「xyzそれぞれで表示」を満たす。合計 98 本。`LineRenderer` を 98 個置かず、**1 メッシュに全線を結合**して 1 ドローコールで描く（`MeshFilter` + `MeshRenderer`、`MeshTopology.Lines`）。

**本数はリテラルで書かない。** `GridLineSpec` が `GridSpec` の定数から `2 * DisplayHalfCellsZ + 1` などで算出する
（`GridLineRendererTests.GridLineSpec_LineCounts_AreDerivedFromGridSpec` で固定）。

- 線の太さは `MeshTopology.Lines` では 1px 固定（プラットフォーム依存）。視認性が不足する場合は細い板ポリゴン（幅 0.005m）に切り替える。**この判断は実機で行う**（`01` §10 H2）。
- マテリアルは URP Unlit（遮蔽なし）。`_BaseColor` は `#FFFFFF` α 0.25。
- **ON/OFF は `Renderer.enabled` を切り替える（`gameObject.SetActive` ではない）。**
  `SetActive(false)` にするとこの GameObject 自体が `GameObject.Find` / `FindAnyObjectByType` から消え、
  UI のトグルや `WorldRenderer.SetGridVisible` がグリッドへ再アクセスできなくなる（実測で踏んだ）。
  **`OriginMarker` が `GridRoot` の子**なので、`GridRoot` を `SetActive(false)` にすると原点十字まで消える。

> **逸脱（T7-3 / T7-4）:** 設計時の「`GridLineRenderer.gameObject.SetActive(bool)`」は上記の理由で `Renderer.enabled` に変更。
> またマテリアルは `.mat` アセットをシーンから参照するのではなく、**`Shader.Find` で実行時生成**する
> （`.mat` はシェーダ名の期待値を固定するテストにだけ使う。§`01` §7.2）。

**完了条件（達成済み）:** グリッドの ON/OFF が UI から切り替わり、OFF で描画負荷が下がる（`diagnostics get_performance`）。

---

### T8 — UI（3 日）

**依存:** T4, T7

| # | タスク | ファイル |
|---|---|---|
| T8-1 | ~~`MrocksPanel.prefab`~~ → **`PanelView`（土台）+ `UiFactory` + `UiFont`** をコードで構築 | `App/UI/` |
| T8-2 | `StartupPanelView` + ワールド一覧 `ScrollRect` | `App/UI/` |
| T8-3 | `BlockPalettePanelView`（**配置/削除モード** + 9 色 + サイズ 3 軸 + 透明度） | `App/UI/` |
| T8-4 | `ToolPanelView`（グリッド / 原点 / 保存 / 離脱 / 終了 + 未保存バッジ） | `App/UI/` |
| T8-5 | `ConfirmDialogView` + **`ConfirmResponse` / `ConfirmDecisionApplier`** | `App/UI/` |
| T8-6 | `StatusBannerView` | `App/UI/` |
| T8-7 | `PanelPlacement`（`NeedsRepositionByPosition` 含む） | `App/UI/` |
| T8-8 | `UIContainer` の `_throwWhenUnselected` を `0` に変更 | シーン（変更済み L2312） |
| T8-9 | `UIFollow`（起動パネルの再配置 + バナー追従） | `App/UI/` |

> **逸脱（T8-1）:** プレハブに手で並べず、**コードで構築**する（`PanelView.EnsureBuilt` → `BuildUi`）。
> 理由: 要素数が `BlockSpec` と実行時データ（ワールド一覧の行数）に依存する。詳細は `03` §3.2.1。
> **逸脱（テキスト）:** TextMeshPro ではなく **レガシー uGUI `Text`**。`TMP_Settings` が存在せず、
> TMP Importer ダイアログで Editor が止まるため（`03` §3.2.2）。

**UI の実装方針:** uGUI（`Canvas` + `Button` + `Toggle` + `Slider`）を使う。**UI Toolkit は使わない**（`PointableCanvas` が uGUI 前提）。

**完了条件（達成済み）:** Simulator で全パネルが表示され、Ray と Poke の両方でボタンが押せる。

---

### T9 — ライフサイクル / 未保存警告（1.5 日）

**依存:** T3, T4, T8

| # | タスク | ファイル | テスト |
|---|---|---|---|
| T9-1 | `UnsavedChangesWatcher` + `AutosaveThrottle`（純ロジック） | `App/Lifecycle/` | I11, I12 |
| T9-2 | `InputFocusGate` + `PlacementGate`（純ロジック） | `App/Lifecycle/` | I6, I16 |
| T9-3 | **復旧オートセーブの復元導線（W-7）** — `ConfirmReason.RestoreAutosave` + `AppRoot.PromptRestoreAutosaveIfAny` + `WorldSession.BeginRestored` | `App/Bootstrap/` / `Core/Session/` | W7-1〜W7-7 |
| T9-4 | `Confirming` 中の入力停止（`AppRoot.OnConfirmRequested`） | `App/Bootstrap/` | I13 |
| T9-5 | **破棄時のオートセーブ削除（FIX-D）** — `AutosaveCleanup` + `DiscardApproved` | `App/Lifecycle/` | W7-4 |

> **逸脱（T9-3 / T9-5）:** 設計時は W-7 を「`StatusBanner` にボタンを出す」だけの想定だったが、
> **`ConfirmReason.RestoreAutosave` の確認ダイアログ**として実装した（ユーザー決定 2026-11-29）。
> また「破棄した変更のオートセーブが残り、起動時に再提示される」穴（レビュー FIX-D）を塞ぐため
> `AutosaveCleanup` を追加した。詳細は `03` §5.3。

**完了条件（達成済み）:** Play Mode で「配置 → 離脱」するとダイアログが出る。`Application.persistentDataPath` に autosave が生成される。

---

### T10 — 配線と統合（1.5 日）

**依存:** T5–T9

| # | タスク | 実装結果 |
|---|---|---|
| T10-1 | `MrocksRoot` 配下にすべてのコンポーネントを配置 | 完了（`Support` / `UI` の入れ物を追加。`WorldRoot` / `GridRoot` はシーン root） |
| T10-2 | `AppRoot` に `EnvironmentDepthOcclusionProvider` と `QuestAppLifecycleSource` を **interface として**参照させる | 完了（**`PlatformServices` は作らなかった**。`01` §5.7） |
| T10-3 | `ExecutionOrder` を `01` §8 のとおり設定 | **一部のみ**（`WorldRenderer` / `BlockPreviewVisual` に属性が付いていない。`01` §8 の不一致参照） |
| T10-4 | シーンを `SampleScene` に保存 | 完了 |
| T10-5 | ビルドプロファイル `Meta Quest` でビルドが通ることを確認 | 完了（`mrocks.apk` 生成済み） |

```bash
unity command build run --profile-name "Meta Quest" --confirm
unity command build status
```

**完了条件（達成済み）:** `Build completed with a result of 'Succeeded'`。

---

### T11 — テスト仕上げ（1.5 日）

**依存:** T2–T10

| # | タスク | 実装結果 |
|---|---|---|
| T11-1 | EditMode の全テストを通す | 完了（**339 件 / 全通過**） |
| T11-2 | PlayMode のスモークテストを通す | 完了（**21 件 / 全通過**） |
| T11-3 | `console get --level error` が空 | **既知の Depth 警告 2 件のみ**（macOS は depth 非供給。設計上の正常系） |
| T11-4 | `capture game_view` でスクリーンショットを取得し、目視確認 | 完了 |

---

### T12 — レビューと片付け（1 日）

| # | タスク | 実装結果 |
|---|---|---|
| T12-1 | `code-reviewer` にレビューを依頼 | 3 回実施（Phase 3 / 4-5 / 再レビュー） |
| T12-2 | Blocking 指摘を解消 | 完了（B-1 原点再設定 / B-2 積み上げ / B-1`WriteAtomic` データ消失 の 3 件を解消） |
| T12-3 | `docs/00-index.md` §5 の課題を更新 | **本作業（Phase 8）で実施** |
| T12-4 | `pwf_check` で全フェーズ完了を確認 | Phase 8 の完了時 |

**実装中に追加された設計外のタスク（記録）:**

| 追加 | 理由 |
|---|---|
| `csc.rsp`（`-warnaserror:CS8509`） | enum 追加をコンパイルエラーにする唯一の手段（`01` §2.2.1） |
| `ConfirmResponse` / `ConfirmDecisionApplier` | B-1（ダイアログが固まる）の再発防止（`01` §3.7） |
| `AutosaveCleanup` | FIX-D（破棄後のオートセーブ再提示） |
| `PlacementGate` | N-1（フォーカス往復で背面配置が復活） |
| `BeginRestored` | W-7（復元直後の `IsDirty`） |

---

### 依存グラフ（要約）

```
T0 ─┬─> T1 ─┬─> T2 ─┬─> T3 ─┬─> T4 ─┬─> T6 ──> T7 ──> T8 ─┬─> T9 ─┐
     │       │       │       │       │                     │       ├─> T10 ─> T11 ─> T12
     │       │       │       │       └─> T5 ───────────────┘       │
     │       │       │       └─> (T3 は T2 に依存)                  │
     │       │       └─> (T2 は T1 に依存)                          │
     └───────┴──────────────────────────────────────────────────────┘
```

**並列化可能:** T5 は T2–T4 と独立に進められる（`IOcclusionProvider` のインターフェースは T1 で確定）。T7 のマテリアル作成は T8 と並列可。

**総工数の目安:** 19〜20 人日。

---

## 3. テスト戦略

### 3.1 方針

| 層 | 対象 | ツール | 実行 |
|---|---|---|---|
| **EditMode（主）** | 数値仕様、スナップ、原点再配置、JSON 往復、状態機械、`IsDirty` | NUnit + `[Test]` | `unity command test run --mode editor` |
| **EditMode（契約）** | `IOcclusionProvider` の契約（フェイクで） | NUnit | 同上 |
| **PlayMode（最小）** | 例外 0 件、シーン配線、配置が 1 個増える、UI が押せる | NUnit + `[UnityTest]` | `unity command test run --mode playmode --async-tests` |
| **手動（Simulator）** | 見た目、遮蔽（不可）、操作感 | `capture game_view` | Phase 6 |

**PlayMode を最小にする理由:** Simulator の挙動が実機と異なり（depth 無し）、PlayMode テストが不安定になりやすい。**ロジックは EditMode で厚く、PlayMode は「壊れていないこと」の確認に絞る。**

### 3.2 EditMode テスト一覧（実測: **339 件 / 25 クラス**）

`MROCKS.Tests.EditMode` に置く。**`grep -c "\[Test\]"` の実測値**（`[TestCase]` は使っていない）。

| クラス | 件数 | 主な検証（D / I 番号は `02` §7 / `03` §7） |
|---|---|---|
| `WorldRepositoryTests` | **32** | D7 / D9 / D10 / D15 / D20 / D21。原子的書き込みの全失敗経路（`Save_ReplaceAndPromoteBothFail_OldFileSurvives` / `Save_UnrecoverableFailure_KeepsTmpAsLastCopy`）、`Save_Failure_DoesNotStampTimestamps`、`NewWorldId_*`、`Paths_AreUnderRootDirectory` |
| `AppStateMachineTests` | **36** | `01` §3.2 の遷移表 1 行 1 テスト + 不正遷移の無視 + `ResetOrigin` の拒否 |
| `BlockPlacementTests` | **24** | `Resolve` のフォールバック / **`Resolve_BlockTopFace_PlacesOneCellAbove`（積み上げ）** / `FacingNormal` 反転 / **`Resolve_DeleteMode_*`** / `TriggerOverUI_DoesNotAddBlock` |
| `BlockRaySelectorTests` | **19** | I3 / I4 / I15。移動のみで選択、`TryConsumePlacementTrigger` の消費セマンティクス、UI 上で捨てる（I14） |
| `WorldSessionTests` | **17** | 指紋方式、D18（参照共有しない）、`BeginRestored` 系は `AutosaveRestoreTests` 側 |
| `WorldRendererTests` | **17** | `WorldRenderPlanner` のスキップ規則、`BlockAppearanceResolver` の**乗算済み RGB**、`BlockViewPool`、`MaterialAssets_ExistWithExpectedShaders` |
| `GridRebaseTests` | **16** | D11 / D12 / D13 / D14 / D16 / D17。`SnapEpsilon` の共有、`RebaseWorld` |
| `WorldFileMapperTests` | **16** | D7 / D8 / D9、mm 往復、構造検証 |
| `GridLineRendererTests` | **14** | `GridLineSpec` の本数（42 / 28 / 28 = 98）が `GridSpec` 由来であること、`SetVisible` でメッシュ再生成しない、`Rebuild` が Frame に追従 |
| `AutosaveRestoreTests` | **13** | W7（`RequestRestoreAutosave` / `Approve` / `Decline` / `BeginRestored` / 文言の虚偽禁止） |
| `PanelPlacementTests` | **13** | 距離 / yOffset / 水平維持 / 60° 判定 / `NeedsRepositionByPosition` |
| `GridSnapperTests` | **12** | `02` §5.6 の例 1・例 2 + D17（yaw 90 で 1 セル手前に落ちない） |
| `BlockDataTests` | **12** | D4 / D5 / D6 / D8 + `Clone_IsIndependent` + `Int3` 等価 |
| `IsdkBlockRaySourceTests` | **11** | I1 / I6。購読・解除・トリガー消費（`TriggerLatch`） |
| `BlockPreviewVisualTests` | **11** | 持ち手 30cm / 配置プレビューのセル追従 / `MrocksPreview` レイヤ / 非表示規則 |
| `OcclusionProviderContractTests` | **11** | I7 / I8（`FakeOcclusionProvider`） |
| `ConfirmDialogTests` | **10** | `ConfirmResponsePlanner` の ResetOrigin 経路 / 文言 / `Machine_ResolveConfirm_OnResetOrigin_IsStillRejected` |
| `UnsavedChangesTests` | **10** | I11 / I12 / W7-3（`AutosaveThrottle`） |
| `PaletteModeAndSizeTests` | **9** | **配置/削除モードトグル** / **3 軸独立** / クランプ |
| `ConfirmResponseMatrixTests` | **8** | 理由 × ボタンの全組み合わせ + **enum 件数の固定** + Applier 経由の本番経路 |
| `BlockSpecTests` | **8** | D1 / D2 / D3 / D16（`SnapEpsilon` が十分小さい） |
| `DiscardAutosaveCleanupTests` | **7** | W7-4（対象 1 件だけ削除・他は残る・保存済みファイルは消さない） |
| `PlacementGateTests` | **6** | I16（状態 × モーダル × ゲートの全組み合わせ） |
| `PaletteSpecTests` | **5** | 9 色の hex が parse 可能 / 重複なし / 日本語名あり |
| `ConfirmDecisionCentralizationTests` | **2** | **ソース走査**: `Runtime/` で状態機械の確認メソッドを直接呼ぶのは `ConfirmDecisionApplier` だけ |

**合計: 32+36+24+19+17+17+16+16+14+13+13+12+12+11+11+11+10+10+9+8+8+7+6+5+2 = 339 件 / 25 クラス。**

**Fakes（テストではない）:** `FakeOcclusionProvider` / `FakeBlockRaySource` / `FakeSelector` / `FakeWorldClock`（`WorldRepositoryTests.cs` 内）。

> **`ConfirmDecisionCentralizationTests` の性質（重要）:** `Runtime/` 配下の `.cs` を**テキストとして読み**、
> `.ApproveResetOrigin(` などの直接呼び出しが `ConfirmDecisionApplier` 以外に無いことを検証する。
> 「public メソッドを誰も直接呼んでいない」は型では表現できないため。コメント行は除外する。
> **新しい間接呼び出しを足すとこのテストが落ちる**（意図的）。

> **`ConfirmResponseMatrixTests.EnumCounts_MatchTheExpectedTable` は enum 件数をハードコードで固定している。**
> enum を足す正当な変更のときは**このテストも直す必要がある**（`csc.rsp` の CS8509 と二段構え）。

### 3.3 PlayMode テスト一覧（実測: **21 件 / 4 クラス**）

`MROCKS.Tests.PlayMode` に置く。`SampleScene` をロードして数フレーム回す。

| クラス | 件数 | テスト |
|---|---|---|
| `SceneSmokeTests` | **12** | `Scene_Loads_WithoutExceptions` / `RigRef_OvrCameraRig_IsNotNull` / `QuestRigAutoWiring_RepairsNullRigRef` / `AppState_StartsAt_StartupMenu` / `StartupPanel_IsInFrontOfCamera` / `OcclusionProvider_Enable_DoesNotThrow` / `ConfirmDialog_IsHidden_AtStartup` / `PlatformImplementations_AreResolved` / `EnvironmentDepthManager_RemoveHands_IsFalse` / `Scene_DoesNotUse_AROcclusionManager` / `Palette_HasPlacementModeToggle_DefaultingToPlace` / `PaletteMode_IsApplied_ToPlacementController` |
| `PlacementPlayModeTests` | **4** | `Placement_AddsOneBlock` / `Placement_ConsumesTriggerOnce` / `Placement_OverUi_DoesNotPlace` / `InputDisabled_SuppressesTrigger` |
| `OriginResetFlowTests` | **3** | `ResetOrigin_ViaDialog_Approve_MovesBlocksOnce` / `ResetOrigin_ViaDialog_Cancel_DoesNotMoveBlocks` / `LeavingWorldEditing_ClearsSession_AndUnsubscribes` |
| `DiscardAutosaveFlowTests` | **2** | `DiscardViaDialog_DeletesAutosave` / `Discard_DoesNotDeleteOtherWorldsAutosave` |

**合計: 12+4+3+2 = 21 件 / 4 クラス。**

**レイの直接注入（テスト容易性の設計要件）:** `IsdkBlockRaySource` は `RayInteractor` を参照するが、テストでは
`RayInteractor` を無効化して `IBlockRaySource` のフェイクに差し替えられる必要がある。
→ **`BlockRayRouter` を `MonoBehaviour[]`（実行時に `IBlockRaySource` へキャスト）で受ける**設計にした
（`BlockRayRouter.SetSources`）。シーンでは `IsdkBlockRaySource` を配列に入れる。

> **この設計の代償:** `RayInteractor` → `ISelector` → `IsdkBlockRaySource` の**実配線は PlayMode で通っていない**
> （`03` IU3）。`IsdkBlockRaySourceTests` はフェイクの `ISelector` を注入して購読とトリガー消費だけを固定する。

### 3.4 テストで**やらない**こと（意図的）

| やらないこと | 理由 |
|---|---|
| 遮蔽の見た目の検証 | depth が Simulator で供給されない（W5）。実機が必要（`01` §10 H4） |
| `EnvironmentDepthManager.IsSupported` の値の検証 | 環境依存。契約は「false でも壊れない」こと |
| 実際のピンチ/トリガーの検出（ISDK 経由） | Simulator の入力注入は手動確認に回す（自動化は将来） |
| `OVRCameraRig` のトラッキング値 | Simulator 依存 |
| 日本語フォントの描画結果 | OS フォント依存。実機でしか判定できない（H1） |
| `OpenXR Package Settings.asset` の `m_enabled` | アセットを直接読むテストは未実装（`01` §5.4 の残る穴） |

### 3.5 手動検証チェックリスト（Phase 6 / Simulator）

| # | 確認項目 | 方法 | 合格条件 | 結果 |
|---|---|---|---|---|
| M1 | 起動時に例外が出ない | `console get --level error` | 0 件 | **既知の Depth 警告 2 件のみ** |
| M2 | 起動パネルが目の前に出る | `capture game_view` | パネルが見える | 合格 |
| M3 | 新規作成で編集モードに入る | ログ | `AppState.WorldEditing` | 合格 |
| M4 | 右手レイでブロックが置ける | `capture game_view` + ログ | ブロックが増える | 合格（フェイク注入） |
| M5 | 色・サイズ・透明度が反映される | `capture game_view` | 見た目が変わる | 合格 |
| M6 | グリッドの ON/OFF | `capture game_view` | 線が消える | 合格 |
| M7 | 原点再設定でブロックが動く | ログ（delta） | `delta != 0` かつ相対配置維持 | 合格 |
| M8 | 保存 → 再起動 → 読込で復元 | `ls` + ログ | ブロック数一致 | 合格 |
| M9 | 未保存で離脱 → ダイアログ | `capture game_view` | ダイアログ表示 | 合格 |
| M10 | ビルドが成功する | `build status` | `Succeeded` | 合格 |
| M11 | 遮蔽が「無い」ことに起因するエラーが無い | `console get --level error` | 0 件 | 既知の 2 件のみ |
| **M12** | **オートセーブ復元の確認ダイアログが出る** | PlayMode + `capture` | 起動時に 1 回だけ | 合格（EditMode でも固定） |
| **M13** | **配置 / 削除モードの切り替え** | `capture game_view` | 削除モードで既存ブロックが消える | 合格（`Resolve_DeleteMode_*`） |

**Simulator では判定できない項目は `01-architecture.md` §10（H1〜H8）に分離した。**

---

## 4. `unity` CLI コマンド集（コピーして使う）

### 4.1 前提

```bash
# Editor が起動しているか
unity pipeline editors
unity command editor status
```

失敗する場合は `接続可能な Pipeline サーバーを持つ Unity Editor インスタンスが見つかりません`。**先に Unity Editor を起動する。**

複数プロジェクトを開いている場合のみ:

```bash
unity command --project-path MROCKS editor status
```

### 4.2 コンパイルとテスト

```bash
# コンパイル
unity command script recompile
unity command script recompile_status
unity command console status          # groundTruth.compilationFailed を確認

# テスト一覧（何件あるか）
unity command test list --mode editor
unity command test list --mode playmode

# EditMode（同期。終わったら結果が返る）
unity command test run --mode editor

# カテゴリで絞る
unity command test run --mode editor --filter-type category --filter Grid
unity command test run --mode editor --filter-type category --filter Storage

# 名前で絞る
unity command test run --mode editor --filter-type TestName --filter Rebase

# PlayMode（--async-tests 必須）
unity command test run --mode playmode --async-tests
unity command test status --detail failures

# 全モード
unity command test run --mode all --async-tests
unity command test status --detail summary
```

**終了コード:** 0 = 全通過 / 2 = 引数不正 or 該当 0 件 / 6 = 失敗 / 14 = タイムアウト。
**注意:** `--mode playmode` / `--mode all` は `--async-tests` が無いと `InvalidUsage`（2）で落ちる。

### 4.3 Play Mode とログ

```bash
unity command editor.playmode start
# 数秒動かす（別コマンドを叩くと時間が進む）
unity command console get --level error --tail 200
unity command console get --level warn --tail 50
unity command editor.playmode stop
```

`console get` の `groundTruth.consoleErrors` と `counts.error` が食い違う場合は、バッファ取得前のログが欠けている。`console clear` してから再現させると確実。

### 4.4 スクリーンショット

```bash
# インライン（base64）で返る。小さい解像度で確認
unity command capture game_view --max-resolution 512

# ファイルに保存（結果はパスのみ）
unity command capture game_view --output-path Screenshots/m6-grid-off.png
```

`--output-path` が `Assets/` 配下ならアセットとしてインポートされ `.meta` が付く。**`Screenshots/` は `Assets/` の外なので `.meta` は付かない**（プロジェクトを汚さない）。`.gitignore` の確認は不要（プロジェクト外）。

### 4.5 シーン・オブジェクト操作

```bash
# 階層を見る
unity command scene get_hierarchy --format json

# 名前で探す
unity command gameobject find --name "EnvironmentDepthManager"
unity command gameobject find --type OVRCameraRig
unity command gameobject find --name "HandRayInteractor"

# コンポーネントの値を読む（1 フィールドだけなら detail=value が軽い）
unity command component get_fields \
  --target "/EnvironmentDepthManager" \
  --component EnvironmentDepthManager \
  --field _removeHands --detail value

# 値を書く（Undo 可能・Play Mode 中は不可）
unity command component set_field \
  --target "/EnvironmentDepthManager" \
  --component EnvironmentDepthManager \
  --field _occlusionShadersMode \
  --value "SoftOcclusion"

# 保存
unity command scene save
```

**制約:** `gameobject` / `component` の書き込み系は **Play Mode 中はブロックされる**。必ず `editor.playmode stop` してから。

### 4.6 シーン配線（既存バグ修正とリグ配線）

```bash
# 現状確認
unity command component get_fields \
  --target "/[BuildingBlock] OVRComprehensiveInteractionRig" \
  --component OVRCameraRigRef

# 修復（推奨: script eval。01-architecture.md §4.2 参照）
unity command script eval --code '
var rig = GameObject.Find("/[BuildingBlock] OVRComprehensiveInteractionRig");
var rigRef = rig.GetComponentInChildren<Oculus.Interaction.Input.OVRCameraRigRef>(true);
var ovrRig = Object.FindAnyObjectByType<OVRCameraRig>();
rigRef.InjectInteractionOVRCameraRig(ovrRig);
UnityEditor.EditorUtility.SetDirty(rigRef);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(rigRef.gameObject.scene);
UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
return "wired";
'
```

> `OVRCameraRigRef` の名前空間は **`Oculus.Interaction.Input`**（`Library/PackageCache/com.meta.xr.sdk.interaction.ovr@4e70c9a29106/Runtime/Scripts/Input/OVRCameraRigRef.cs` L26 で確認済み）。`COMPILATION_ERROR` が返る場合は `--auto-import` を付けて再実行する。

### 4.7 ビルド

```bash
# 設定確認
unity command build list_profiles
unity command build get_settings
unity command settings.player get

# ドライラン（設定検証のみ）
unity command build run --profile-name "Meta Quest" --dry-run

# 本番ビルド（非同期）
unity command build run --profile-name "Meta Quest" --confirm
unity command build status
```

`build status` は `queued` → `building` → `completed`。**`Succeeded` の文字列で判断する**（`build status` 自体は失敗しても exit 0 なので、必ずレポート本文を見る）。

### 4.8 `script eval` の使いどころ

| 用途 | 例 |
|---|---|
| 環境の実測 | `return Application.persistentDataPath;` |
| `IsSupported` の確認 | `return Meta.XR.EnvironmentDepth.EnvironmentDepthManager.IsSupported;` |
| シーン配線の修復 | §4.6 |
| テストデータの生成 | `WorldRepository` を叩いてサンプル JSON を作る |

`script eval` は毎回小さなアセンブリをロードし、**アンロードされない**（ドキュメント記載）。多用すると Editor のメモリが増える。**繰り返し実行するものはテストに落とす。**

---

## 5. 実装時の注意（落とし穴リスト）

| # | 落とし穴 | 回避策 |
|---|---|---|
| P1 | `HandRayInteractor` を型として書いてコンパイルエラー | 実体は `Oculus.Interaction.RayInteractor`。名前は GameObject 名 |
| P2 | `RayInteractor.CollisionInfo` で UI 判定しようとする | `RayInteractable` にしか反応しない。`Physics.Raycast` を UI レイヤに使う |
| P3 | `Mathf.Round` でスナップ・再配置を丸める | banker's rounding で非対称。`Mathf.Floor` ベースの式を使う |
| P4 | `(int)` キャストでセル計算 | 0 方向切り捨て。`Mathf.FloorToInt` を使う |
| P5 | `EnvironmentDepthManager.enabled = true` を `IsSupported` チェック前に実行 | `Debug.LogError` が出る（`EnvironmentDepthManager.cs` L164） |
| P6 | `RemoveHands = true` にする | `wants.md` の禁止事項。false 固定 |
| P7 | `AROcclusionManager` をシーンに追加する | 二重管理。追加禁止 |
| P8 | `AROcclusionFeature` を無効化する | `EnvironmentDepthManager` が動かなくなる |
| P9 | `applicationId` を変える | `persistentDataPath` が変わりセーブが読めなくなる |
| P10 | `OVRManager._trackingOriginType` を EyeLevel に戻す | 原点の前提（床 y=0）が壊れる |
| P11 | `manifest.json` に `com.unity.test-framework` を足す | 推移依存。asmdef の `precompiledReferences` で解決する |
| P12 | `Assets/Plugins/Android/AndroidManifest.xml` を編集する | Meta SDK が生成・管理。触らない |
| P13 | Play Mode 中に `component set_field` を叩く | ブロックされる。先に stop |
| P14 | テストで `Application.persistentDataPath` を使う | 実データを壊す。`WorldRepository` にパスを注入する |
| P15 | テストで `LogAssert` を設定せずにログを期待 | 予期しないログでテストが落ちる。`LogAssert.Expect` を明示 |
| P16 | `PointableCanvasModule` を複数シーンに置く | 入力競合（W9）。1 つだけ |
| **P17** | `csc.rsp` にコメントを書く | **CS2007: Unrecognized option** になる。理由は `.cs` の XML doc に書く（`01` §2.2.1） |
| **P18** | `#pragma warning error CS8509` で enum 追加を検出しようとする | **CS1634**。`csc.rsp` の `-warnaserror:CS8509` を使う |
| **P19** | `PanelView` の `Awake` で自分を非アクティブにする | 初回 `SetVisible(true)` 直後に `Awake` が走って再び隠れる。表示制御は `AppRoot` だけが行う |
| **P20** | UI パネルに `BoxCollider` を付け忘れる | `IsOverUI` が永久に false になり、UI 上でトリガーを引いてもブロックが置ける（`03` §3.2.3） |
| **P21** | `Canvas.worldCamera` に**無効なカメラ**を入れる | World Space Canvas が描画されない（Play Mode で実測）。`PanelView.EnsureWorldCamera` が有効なカメラだけを選ぶ |
| **P22** | `TMP_Settings` が無い状態で `TextMeshProUGUI` を置く | TMP Importer ダイアログで Editor が止まる。レガシー `Text` を使う（`03` §3.2.2） |
| **P23** | `GridRoot` を `SetActive(false)` で非表示にする | `OriginMarker` が子なので原点十字まで消える。`Renderer.enabled` を切り替える |
| **P24** | `WorldSession.TryAddBlock` にプレビュー用インスタンスをそのまま渡す | 参照共有で配置済みブロックが後から書き換わる。`Clone()` しているので呼び出し側は気にしなくてよいが、**`World.Blocks` を直接触らない**こと |

---

## 6. 完了定義（Definition of Done）

| 条件 | 検証 | 状態 |
|---|---|---|
| `unity command test run --mode editor` が exit 0 | 339 件 | **達成** |
| `unity command test run --mode playmode --async-tests` + `test status` が exit 0 | 21 件 | **達成** |
| Play Mode で `console get --level error` が空 | M1 | **既知の Depth 警告 2 件のみ**（設計上の正常系。`03` §4.4） |
| `unity command build run --profile-name "Meta Quest" --confirm` が `Succeeded` | M10 | **達成** |
| `docs/` の 5 ファイルが実装と矛盾しない | レビュー | **本作業（Phase 8）で更新** |
| `docs/00-index.md` §5 の課題が「解消」または「意図的な未対応」として更新済み | レビュー | **達成**（Q1 / Q2 / Q9 を解決済みに） |
| `code-reviewer` の Blocking 指摘が 0 | T12 | **達成**（Approve with fixes） |
| `master` へマージしていない | `git log` | **達成** |

### 6.1 未達（意図的に残す）

| 項目 | 理由 | 追跡先 |
|---|---|---|
| 遮蔽の見た目の検証 | macOS の Simulator は depth 非供給 | `01` §10 H4 |
| 日本語フォントの実機描画 | OS フォント依存 | `01` §10 H1 |
| 半透明ブロックの描画順 | 実機の深度テクスチャが要る | `01` §10 H3 |
| `OpenXR Package Settings.asset` の `m_enabled` を読むテスト | 未実装 | `01` §5.4 |
| `RayInteractor` → `ISelector` の実配線を PlayMode で通す | フェイク注入で代替中 | `03` IU3 |
