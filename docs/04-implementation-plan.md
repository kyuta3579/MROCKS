# 04 — 実装計画 / テスト戦略 / `unity` CLI コマンド集

> **本書の状態:** Phase 8（設計書同期）で実装結果に合わせて更新済み。**Phase 10〜15（2026-11-30）の変更を反映済み。**
> **T0〜T12 はすべて完了**（T12-3 の設計書更新は本作業）。実測のテスト数は §3 に記載（EditMode **477** / PlayMode **27**）。
> **2026-12-01 追加（Phase 17 設計）:** §2.1 に **T20〜T24**（床検出 / グリッドのクリップ / 配置制限 / パネルの重なり回避）と
> その依存グラフ、§3.2 に新規テストクラス、§5 に P36〜P43 の落とし穴。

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
| T5-1 | `IOcclusionProvider` / `OcclusionMode` / `IAppLifecycleSource` / `IPlatformInfo` / **`OcclusionGlobals`** / **`OcclusionDiagnostics`** | `Platform.Abstractions/`（**6 ファイル**） | — |
| T5-2 | `EnvironmentDepthOcclusionProvider` | `Platform.Quest/Occlusion/` | I7, I8（フェイクで） |
| T5-3 | `QuestAppLifecycleSource`（`OVRManager` の static イベントを購読） | `Platform.Quest/Lifecycle/` | — |
| T5-4 | `QuestRigAutoWiring` | `Platform.Quest/Rig/` | T0-2 の再発防止 |
| T5-5 | `QuestPlatformInfo` | `Platform.Quest/` | — |
| T5-6 | `IOcclusionProvider` の契約テスト用フェイク | `Tests/EditMode/Fakes/FakeOcclusionProvider.cs` | I7, I8 |

> **逸脱（T5-1）:** 設計時は `IWorldClock` もここに含めていたが、T3-6 のとおり Core へ移した。Phase 14–15 で `OcclusionGlobals`（`"_OcclusionEnabled"` の定数）と `OcclusionDiagnostics`（診断 DTO / `IOcclusionDiagnosticsSource`）を追加し、**`Platform.Abstractions` の実体は 6 ファイル**。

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
| T7-1 | `BlockViewPool`（1m Cube プレハブのプール）+ `BlockView` + `BlockMaterials` + **`BlockMaterialCache`** | `App/World/` |
| T7-2 | `WorldRenderPlanner`（純ロジック）+ `WorldRenderer`（`WorldData` → シーン構築、`02` §6。**グリッド失敗を try/catch で隔離**） | `App/World/` |
| T7-3 | `GridLineSpec`（**162 本**の線分）+ `GridMeshBuilder`（`Create` / **`CreateRibbon`**）+ `GridLineRenderer`（ON/OFF・**主線/補助線の 2 ドローコール**） | `App/World/` |
| T7-4 | `BlockAppearanceResolver`（色 × 透明度 → マテリアル種別 + 色） | `App/World/` |
| T7-5 | `OriginMarkerRenderer`（原点の十字） | `App/World/` |
| T7-6 | **自前シェーダ 4 本**（`Resources/`）: `MrocksBlockOccluded` / `MrocksBlockOutline` / `MrocksPreviewGlow` / `MrocksUnlit` | `Resources/` |
| **T7-7** | **`DeleteHighlightPlanner` + `DeleteHighlightVisual`**（削除モードの赤球ポインタ + 赤い加算輪郭） | `App/Interaction/` |

**グリッド線の仕様（実装後・2026-11-30 時点）:**

**配置の刻み（0.5m）と、目安の線の刻み（0.25m）は別物。** 線は「置ける場所」ではなく「距離の目安」。

| 項目 | 値 |
|---|---|
| 線の刻み | **0.25m**（`GridSpec.DisplayLineStepMeters`） |
| 範囲 | **X/Z ±10.0m**（`DisplayHalfStepsX/Z = 40`） |
| 総本数 | **162 本**（主線 82 + 補助線 80。**床のみ**） |
| 縦面 | **廃止**（`BuildPlaneZ` / `BuildPlaneX` は存在しない） |
| 主線 | 0.5m の倍数。**α 0.55 / 幅 6mm** |
| 補助線 | 0.25m で 0.5m の倍数でない位置。**α 0.12 / 幅 2.5mm** |
| 床からの浮かせ | **1mm** |
| 描画方式 | **板ポリゴンが既定**（`GridMeshBuilder.CreateRibbon`。`MeshTopology.Lines` は `_useLineTopology` で切替可能な旧方式） |
| マテリアル | `MROCKS/Unlit`、主線・補助線で**別マテリアル（2 ドローコール）** |
| ON/OFF | `Renderer.enabled`（`SetActive` ではない） |

**本数はリテラルで書かない。** `GridLineSpec` が `GridSpec` の定数から `2 * DisplayHalfStepsZ + 1 = 81` などで算出する
（`GridLineRendererTests.GridLineSpec_LineCounts_AreDerivedFromGridSpec` / `..._Total_IsOneHundredSixtyTwo` で固定）。

**ON/OFF は `Renderer.enabled` を切り替える（`gameObject.SetActive` ではない）。**
`SetActive(false)` にするとこの GameObject 自体が `GameObject.Find` / `FindAnyObjectByType` から消え、
UI のトグルや `WorldRenderer.SetGridVisible` がグリッドへ再アクセスできなくなる（実測で踏んだ）。
**`OriginMarker` が `GridRoot` の子**なので、`GridRoot` を `SetActive(false)` にすると原点十字まで消える。

**補助線は子 GameObject（`GridLinesMinor`）に置く。** 主線と同じ GameObject に 2 つ目の `MeshRenderer` は付けられない。
**`GridLineRenderer` コンポーネントは子に付けない**（`FindAnyObjectByType` が 2 個見つける）。
`GridLineRendererTests.GridLineRenderer_MinorChild_HasNoGridLineRendererComponent` で固定。

> **逸脱（T7-3 / T7-4・重要）:** 設計時は「1 メッシュ 1 ドローコールの `MeshTopology.Lines`」だったが、実装は次の 3 点で変えた。
> 1. **板ポリゴン（`CreateRibbon`）が既定。** `MeshTopology.Lines` は 1px 固定で、±10m まで広げると 0.25m 間隔が遠方で潰れてモアレになる（`findings.md` §23）。
> 2. **主線と補助線を別メッシュ・別マテリアルに**（2 ドローコール）。全線が同じ太さ・濃さだと 0.25m の細かさがノイズに見え、0.5m の配置単位が読めない。
> 3. **縦面を廃止**（床のみ）。原点が足下なので `Z=0` / `X=0` の縦面が視界を壁のように塞いでいた（`findings.md` §19.1）。
>
> またマテリアルは `.mat` アセットをシーンから参照するのではなく、**`Shader.Find` で実行時生成**する
> （`.mat` はシェーダ名の期待値を固定するテストにだけ使う。§`01` §7.2）。

**T7-6 のシェーダ（自前 4 本・すべて `Assets/Mrocks/Resources/` 配下 + `m_AlwaysIncludedShaders` 登録済み）:**

| 用途 | シェーダ名 | ファイル |
|---|---|---|
| ブロック本体 | `MROCKS/BlockOccluded` | `MrocksBlockOccluded.shader` |
| 透明度 0% の輪郭 | `MROCKS/BlockOutline` | `MrocksBlockOutline.shader` |
| プレビュー輪郭（加算合成） | `MROCKS/PreviewGlow` | `MrocksPreviewGlow.shader` |
| グリッド・原点マーカー・代替 | `MROCKS/Unlit` | `MrocksUnlit.shader` |

> **SDK の `EnvironmentDepth/OcclusionLit` / `EnvironmentDepth/URP/OcclusionUnlit` と URP 標準の
> `Universal Render Pipeline/Unlit` は使わない。** URP 標準 Unlit はビルドから除外され `Shader.Find` が実機で `null` を返し、
> `new Material(null)` の例外が `WorldRenderer.Render` を中断して**ブロックが描画されない**不具合になった（`findings.md` §22）。
> `Resources/` 配下は常にビルドに含まれる。詳細は `01` §7.2。

**完了条件（達成済み）:** グリッドの ON/OFF が UI から切り替わり、OFF で描画負荷が下がる（`diagnostics get_performance`）。
実機で 0.25m 刻みと 0.5m 主線が読み分けられることを確認済み。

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
| T11-1 | EditMode の全テストを通す | 完了（**477 件 / 全通過**） |
| T11-2 | PlayMode のスモークテストを通す | 完了（**27 件 / 全通過**） |
| T11-3 | `console get --level error` が空 | **既知の Depth 警告 2 件のみ**（macOS は depth 非供給。設計上の正常系） |
| T11-4 | `capture game_view` でスクリーンショットを取得し、目視確認 | 完了 |

---

### T12 — レビューと片付け（1 日）

| # | タスク | 実装結果 |
|---|---|---|
| T12-1 | `code-reviewer` にレビューを依頼 | 3 回実施（Phase 3 / 4-5 / 再レビュー） |
| T12-2 | Blocking 指摘を解消 | 完了（B-1 原点再設定 / B-2 積み上げ / B-1`WriteAtomic` データ消失 の 3 件を解消） |
| T12-3 | `docs/00-index.md` §5 の課題を更新 | 完了（Phase 8 / **Phase 10〜15 は本作業で反映**） |
| T12-4 | `pwf_check` で全フェーズ完了を確認 | 完了 |

**Phase 10〜15 で実装したもの（T13〜T18 相当・記録）:**

| # | 内容 | 追加された型 / ファイル |
|---|---|---|
| T13 | 持ち手プレビューを原寸の 1/10、配置プレビューを設定透明度 + 発光輪郭に | `BlockPreviewVisual.HandPreviewScale` / `HandOutlineMinBandMeters` / `BlockAppearanceResolver.ResolvePreviewOutline` |
| T14 | グリッドを 0.25m 刻み・±10m・162 本・主線/補助線・板ポリゴンに | `GridSpec` / `GridLineSpec` / `GridMeshBuilder.CreateRibbon` / `GridLineRenderer` |
| T15 | ブロック非描画の診断と真因修正（シェーダのビルド除外） | `BlockRenderDiagnostics` / `BlockMaterialCache` / `Resources/` の 4 シェーダ / `BlockMaterials` の null 契約 / `WorldRenderer` の隔離 |
| T16 | 削除モードの視覚フィードバック | `DeleteHighlightPlanner` / `DeleteHighlightVisual` |
| T17 | CG の手の非表示 | `HandVisualVisibility` |
| T18 | 遮蔽 SOFT / HARD のメニュー切り替え | `ToolPanelView.OcclusionModeChanged` / `OcclusionModeLabel` / `AppRoot.SetOcclusionMode` |
| T19 | `USE_SCENE` 権限の実行時要求 + 深度待ちの継続 | `ScenePermissionGate` / `DepthWaitScheduler` / `OcclusionGlobals` / `OcclusionDiagnostics` |

---

## 2.1 Phase 17（2026-12-01）— 床検出グリッド / 配置制限 / パネル重なりの設計

**この設計で追加するタスク（T20〜T24）。上流から下流へ、依存の向きに並べる。**
**すべて `docs/` の設計のみ。実装は Phase 18 / 19（`task_plan.md`）で行う。**

### T20 — 床の抽象化と Quest 実装（1.5 日）

**依存:** T5（`Platform.Abstractions` の流儀）/ T2（`Core/Grid`）

| # | タスク | ファイル | 検証 |
|---|---|---|---|
| T20-1 | `FloorRegion`（ワールド座標の多角形・`ContainsXZ` / `ContainsCellFootprint` / `CountFootprintCornersInside` / `Fallback`） | `Core/Grid/FloorRegion.cs`（新規） | **EditMode** `FloorRegionTests`（D22〜D24） |
| T20-2 | `PlacementReachability` + `PlacementRejection` | `Core/Grid/PlacementReachability.cs`（新規） | **EditMode** `PlacementReachabilityTests`（D25 / I31〜I34） |
| T20-3 | `IFloorSurfaceProvider` / `FloorSurfaceSnapshot` / `FloorSurfaceStatus` | `Platform.Abstractions/`（3 ファイル新規） | **EditMode** 契約テスト（`FakeFloorSurfaceProvider`） |
| T20-4 | `MrukFloorGeometryMapper`（MRUK 非依存の純関数） | `Platform.Quest/Floor/`（新規） | **EditMode** `MrukFloorGeometryMapperTests` |
| T20-5 | `MrukFloorSelectionPlanner`（MRUK 非依存の判定順） | `Platform.Quest/Floor/`（新規） | **EditMode** `MrukFloorSelectionPlannerTests` |
| T20-6 | `MrukFloorSurfaceProvider`（MRUK 依存・薄い層）。`EnableWorldLock = false` を `Start` で書く | `Platform.Quest/Floor/`（新規） | **PlayMode** `FloorProvider_SmokeTests`（例外 0 件） |
| T20-7 | `MROCKS.Platform.Quest` の asmdef に `meta.xr.mrutilitykit` を追加。`MROCKS.Tests.EditMode` にも追加 | `*.asmdef` × 2 | `script recompile` + `test list` |
| T20-8 | シーンに `MRUK.prefab` をインスタンス化（値を書き換えない） | `SampleScene.unity` | Play Mode で `MRUK.Instance != null` |

**完了条件:** EditMode の `FloorRegionTests` / `PlacementReachabilityTests` / `MrukFloor*Tests` が全通過。
PlayMode で `MRUK` があっても例外 0 件（`console get --level error`）。

> **`meta.xr.mrutilitykit` を `manifest.json` に足さない。** 推移依存（`packages-lock.json` の depth 1）であり、
> `AGENTS.md` の「推移依存に直接バージョン指定しない」に従う（`01` §2.2 の注記）。

### T21 — グリッドのポリゴンクリップ（1.5 日）

**依存:** T20-1（`FloorRegion`）/ T7（`GridLineSpec` / `GridMeshBuilder`）

| # | タスク | ファイル | 検証 |
|---|---|---|---|
| T21-1 | `GridLineClipper.BuildClippedSegments` / `ClipScanLine` | `App/World/GridLineClipper.cs`（新規） | **EditMode** `GridLineClipperTests`（I42 / I43） |
| T21-2 | `FloorPolygonFingerprint`（FNV-1a の指紋） | `App/World/GridLineClipper.cs` 内（新規・internal） | **EditMode** |
| T21-3 | `GridLineRenderer.Rebuild(GridFrame, IReadOnlyList<Vector2>)` を追加し、**指紋が変わったときだけ**メッシュを作り直す | `App/World/GridLineRenderer.cs` | **EditMode** `GridLineRendererTests` に 2 件追加（I41） |
| T21-4 | `FloorSurfaceService`（provider 保持 + `Changed` 購読 + トースト理由） | `App/World/FloorSurfaceService.cs`（新規） | **EditMode** `FloorSurfaceServiceTests` |
| T21-5 | `FloorStatusLabel`（文言の集約） | `App/UI/FloorStatusLabel.cs`（新規） | **EditMode** |
| T21-6 | `WorldRenderer.Render` から `GridLineRenderer.Rebuild(frame, floor)` を呼ぶ（`ApplyFrameDecorations` の隔離は維持） | `App/World/WorldRenderer.cs` | **EditMode** `WorldRendererTests`（既存 18 件 + 2 件） |
| T21-7 | `AppRoot` に `IFloorSurfaceProvider` のシリアライズ参照と `FloorProvider` プロパティを足し、`Start` で `RefreshNow()` | `App/Bootstrap/AppRoot.cs` | **PlayMode** `SceneSmokeTests.PlatformImplementations_AreResolved` を拡張 |

**完了条件:** EditMode で「狭い床 → 0 本」「凸でない床 → 内側の区間だけ」「原点再設定 → メッシュを作り直さない」が通る。

### T22 — 配置可否の組み込み（1 日）

**依存:** T20-2（`PlacementReachability`）/ T21-4（`FloorSurfaceService`）

| # | タスク | ファイル | 検証 |
|---|---|---|---|
| T22-1 | `PlacementTargetKind.NotPlaceable` を追加（`Air` は残すが生成しない） / `PlacementTarget` に `Rejection` を追加（**オプション引数**） | `App/Interaction/BlockPlacementPlanner.cs` | **EditMode** `BlockPlacementTests` の書き換え（§`03` §1.6.6.5） |
| T22-2 | `Resolve` に `floor` / `blocks` を足し、セル確定後に `PlacementReachability` を呼ぶ | 同上 | **EditMode**（`floor == null` の後方互換を固定） |
| T22-3 | `PlacementRejectionLabel`（文言の集約） | `App/UI/PlacementRejectionLabel.cs`（新規） | **EditMode** |
| T22-4 | `BlockPlacementController` の `Air` 分岐を削除し、`IsBlockedByRule` のプレビュー抑止 + トリガー時トーストを追加 | `App/Interaction/BlockPlacementController.cs` | **PlayMode** `PlacementPlayModeTests` の書き換え |
| T22-5 | `BlockPlacementController` に `Floor` / `Blocks` の供給口（`FloorSurfaceService` / `WorldSession` から） | 同上 | **PlayMode** |
| T22-6 | `BlockPreviewVisual.Show(...)` の既定経路が `floor` を渡すようにする | `App/Interaction/BlockPreviewVisual.cs` | **EditMode** `BlockPreviewVisualTests`（21 件の回帰） |

**完了目標:** 「空中に置ける」経路がゼロになる（`Air` を生成するコードが 0 件）。**`grep -rn "PlacementTargetKind.Air" Runtime/` が 0 件**（enum 定義を除く）。

### T23 — パネルの重なり回避（1 日）

**依存:** T8（`PanelView` / `PanelPlacement`）

| # | タスク | ファイル | 検証 |
|---|---|---|---|
| T23-1 | `PanelSlot`（視角矩形 + `Overlaps`） | `App/UI/PanelSlot.cs`（新規） | **EditMode** `PanelSlotTests`（8 件） |
| T23-2 | `PanelSlotPlanner`（候補生成順 + 選択規則 + フォールバック） | `App/UI/PanelSlotPlanner.cs`（新規） | **EditMode** `PanelSlotPlannerTests`（12 件） |
| T23-3 | `PanelView.WorldWidthMeters` / `WorldHeightMeters` | `App/UI/PanelView.cs` | **EditMode** `PanelSlotTests` |
| T23-4 | `AppRoot.PlacePanelAvoidingOverlap` / `CollectOccupiedSlots` / `ResolveEye` | `App/Bootstrap/AppRoot.cs` | **PlayMode** `SceneSmokeTests.RestoreAutosaveDialog_DoesNotOverlapStartupPanel` |
| T23-5 | `OnConfirmRequested` の `PlaceInFront(_confirmDialog, 0.7f)` を `PlacePanelAvoidingOverlap` に置き換える | 同上 | 同上 |

**完了条件:** 起動時に `StartupPanel` と復元確認、編集モードで `ToolPanel` と終了確認が出る場面で、
`PanelSlot.Overlaps` が false になる（PlayMode で 2 件）。

> **`UIFollow` には触らない**（I39）。`StatusBanner` も対象外（I38）。**`PanelPlacementTests` の 13 件は 1 件も変えない。**

### T24 — 統合と検証（1 日）

| # | タスク | 検証 |
|---|---|---|
| T24-1 | `unity command test run --mode editor` が exit 0 | 新規テスト + 既存の回帰 |
| T24-2 | `unity command test run --mode playmode --async-tests` + `test status` が exit 0 | — |
| T24-3 | Play Mode で `console get --level error` が既知の Depth 2 件のみ | — |
| T24-4 | `capture game_view` で「床に沿ったグリッド」「床の外に出ない線」「重ならないパネル」を目視 | Simulator（`MRUK` の Prefab データソース） |
| T24-5 | `unity command build run --profile-name "Meta Quest" --confirm` が `Succeeded` | `meta.xr.mrutilitykit` の参照追加後もビルドが通ること |
| T24-6 | `code-reviewer` にレビューを依頼 | Phase 20 |

**完了条件:** §6 の DoD を満たす。

### T25 — 不具合修正「床面が実際の床より下でブロックが沈む」（Phase 23・2026-12-01）

**依存:** T2（`GridFrame` / `GridSnapper` / `GridRebase`）/ T20-1（`FloorRegion`）/ T21-4（`FloorSurfaceService`）

**症状:** 「ブロックを置ける床面が実際の床より下になっていて、最初のブロックが沈む」（`findings.md` §30）。
**原因:** `FloorRegion.HeightMeters` は取得されていたが、`GridFrame.Origin.y` をはじめ配置・描画の
どこからも使われていなかった。4 か所が独立に `y = 0` をハードコードしていた。
**設計:** `docs/02` §2.1.2 / §5.3、`docs/03` §1.6.8。

**変更するファイル（依存順。上が先）:**

| # | ファイル | 変更 | 理由 | 検証 |
|---|---|---|---|---|
| **T25-1** | `Runtime/Core/Grid/GridFrame.cs` | `HeightEpsilonMeters = 1e-3f` を追加 / `AtFeetOnFloor(Vector3 head, float floorHeightMeters, float yawDegrees = 0f)` を追加 / `SanitizeHeight` を private static で追加 / XML doc を「y = 検出した床の高さ」に更新。**`AtFeet` は変更しない** | 原点の高さを入れる唯一の入口を作る。既存 `AtFeet` の契約（y=0）はテストが固定しているので残す | **EditMode** `GridFrameHeightTests`（新規 3 件） |
| **T25-2** | `Runtime/Core/Grid/GridRebase.cs` | `RebaseWorld` の `Vector3 normalizedOrigin = new Vector3(newOrigin.x, 0f, newOrigin.z);` を **`Sanitize(newOrigin)`（y を保持。非有限値だけ oldFrame.Origin.y へ落とす）** に変更。XML doc の「y は 0 に落とす」を削除。`CellDelta` / `Quantize` は**変更しない** | 原点再設定で床の高さを反映する（階段を上れる）。`CellDelta` は既に 3 軸対応 | **EditMode** `GridRebaseTests`（2 件追加 + 1 件書き換え） |
| **T25-3** | `Runtime/App/Bootstrap/AppRoot.cs` | ① `GetHeadPosition()` の `return new Vector3(position.x, 0f, position.z);` を **`new Vector3(position.x, floorHeight, position.z)`**（`floorHeight = _floorService?.Floor?.HeightMeters ?? 0f`）に変更 ② 目線の解決を `ResolveEye()` に寄せる ③ `CreateNewWorld` の `GridFrame.AtFeet(head)` を **`GridFrame.AtFeetOnFloor(head, head.y)`** に変更 ④ XML doc を更新 | 本番経路に床の高さを流す。**`Origin` を書くのはこの 2 か所だけ**（I46） | **PlayMode** `SceneSmokeTests` に 1 件追加 / **EditMode** 既存の `OriginResetFloorRefreshTests` 5 件が無変更で通ること |
| **T25-4** | `Runtime/Core/Model/BlockData.cs`（**`H12` 解決済み・採用**） | `IsValid()` から `&& Cell.Y >= 0` を外す（案 (ii)） | 階段を上って原点を再設定すると `Cell.Y < 0` が出る。外さないと `GridRebase` のクランプでワールドが壊れる（§`02` §5.6 例 7）。**2026-12-01 ユーザー決定: 負の `Cell.Y` を許可する**（`Cell` は整数のまま・`SizeCells` は 1..6 のまま・保存形式も v1 のまま。「床より下に置けない」は配置時の `clampToFloor` が担う） | **EditMode** `BlockDataTests` の書き換え 1 件 + 追加 2 件 |
| **T25-5** | `docs/manual.md`（**コードではない**） | 「トラブル」に「ブロックが床から浮く / 沈む」→「原点を再設定してください」を 1 行 | `originMm.y != 0` を別の tracking space で開いたときの既知の制約（`DM10`） | レビュー |

> **触らないファイル（明示）:** `GridSnapper.cs`（`clampToFloor` の実装は変えない。I49）、
> `BlockPlacementPlanner.cs`（既に `frame.Origin.y` を使っている。I50）、
> `WorldRenderPlanner.cs` / `WorldRenderer.cs` / `GridLineRenderer.cs` / `OriginMarkerRenderer.cs`
> （`Origin` を足しているので自動追随）、`FloorRegion.cs`（`HeightMeters` は診断用のまま）、
> `FloorSurfaceService.cs`（`Origin` を書かない。I46）、`WorldFileMapper.cs` / `WorldFileModel.cs`
> （`originMm` は既に 3 成分）、`WorldSession.cs`（`Origin.y` を既にハッシュ）、
> `Resources/` のシェーダ 4 本、`AndroidManifest.xml`、オクルージョン関連、入力・レイ調停、パネル関連。

**完了条件:**
- `GridFrame.Origin.y` が新規ワールドで検出した床の高さになる（`script eval` で実測）。
- 原点再設定で `delta.Y != 0` が出る（床の高い場所へ移したとき）。
- 保存 → 読込で `originMm.y` が往復する（`originMm.y != 0` で）。
- **`grep -rn "0f, position.z\|newOrigin.x, 0f" Runtime/` が 0 件**（`y` を 0 に落とす箇所が消える）。
- **`grep -rn "position.x, 0f" Runtime/` が 2 件**（`FloorSurfaceService.FeetPosition` L324 / `MrukFloorSurfaceProvider.FeetPosition` L446。
  **フォールバック床の XZ を作る用途**なので**残してよい**が、コメントで「ここは `GridFrame` を作らない」と明記する。`AppRoot` L1239 は消える）。


**依存グラフ（T25）:**

```
T25-1（GridFrame.AtFeetOnFloor）
   ├─> T25-3（AppRoot.GetHeadPosition / CreateNewWorld）─> 統合検証
   └─> （テストのみ）
T25-2（GridRebase：y を保持）──> T25-3 ──> 統合検証
T25-4（BlockData.IsValid）── **H12 解決済み（2026-12-01・負の Cell.Y を許可）**。T25-2 と独立に実装できる
                              （T25-2 の「クランプで運用」は不要になった）
```

### T26 — 「Z 軸を HMD の向きに平行にするボタン」（Phase 24・2026-12-02）

**要求:** 「座標軸の向きについて、Z軸をHMDが向いている方向と平行にするボタンを追加してください。」
**設計:** `docs/02` §2.5、`docs/03` §3.4 / §3.9。
**前提（実測・`findings.md` §31.2）:** `GridFrame.YawDegrees` の仕組みは既に全部ある。
`WorldToLocal` / `LocalToWorld` / `CellMinToWorld` / `CellCenterToWorld` / `GridLineRenderer` /
`OriginMarkerRenderer` / `WorldRenderPlanner` / `BlockViewPool` / `BlockPreviewVisual` /
`DeleteHighlightPlanner` が**すべて `frame.YawDegrees` を見ている**。
`WorldFileMapper` も `yawDegrees` を往復する（**`schemaVersion = 1` のまま**）。
**MVP では 0 固定なだけ。**

**ユーザー決定（2026-12-02・変更不可）:**

| 論点 | 決定 |
|---|---|
| 既存ブロック | **セル座標を保持する**（`BlockData.Cell` を一切変えない。**見た目ではブロックが回転して動く**） |
| ボタンの場所 | **`ToolPanel`**（「原点を再設定」の隣） |

**変更するファイル（依存順。上が先）:**

| # | ファイル | 変更 | 理由 | 検証 |
|---|---|---|---|---|
| **T26-1** | `Runtime/Core/Grid/GridYaw.cs`（**新規**） | `MaxTiltFromHorizontalDegrees = 80f` / `SameYawEpsilonDegrees = 0.1f` / `MinimumHorizontalSqrMagnitude` / `TryFromForward` / `FromForward` / `Normalize` / `DeltaDegrees` / `IsSameYaw` / `AlignWorld` / `enum YawAlignOutcome` を `02` §2.5.2 のとおり実装 | 純ロジックを `MonoBehaviour` に埋めない（EditMode で固定する）。**`Blocks` を触らないことが「セル保持」の実装**（§2.5.5） | **EditMode** `GridYawTests`（新規・下記 §3.7） |
| **T26-2** | `Runtime/App/World/GridLineRenderer.cs` | `private float _builtYawDegrees;` を追加。`RebuildInternal` の作り直し条件に `yawChanged` を足す（**ポリゴンがあるときだけ**）。`_builtYawDegrees` は**作り直したときだけ**更新 | **`02` §2.5.7 のバグ。** 現状は床ポリゴンがあると yaw 変更でクリップ形状が古いまま残り、グリッドが現実の床からずれる | **EditMode** `GridLineRendererTests`（既存 1 件の書き換え + 新規 2 件） |
| **T26-3** | `Runtime/Core/Session/AppStateMachine.cs` | `ConfirmReason.AlignYaw` を追加 / `event Action YawAlignApproved` / `RequestAlignYaw()`（`CanRun(WorldEditing)`）/ `ApproveAlignYaw()`（`Modal == AlignYaw` を確認 → `CloseConfirm()` → 発火） | `ResetOrigin` と同型にする。`WorldSession` を持たない方針を崩さない | **EditMode** `ConfirmResponseMatrixTests.EnumCounts_MatchTheExpectedTable` を **4 → 5** に更新 |
| **T26-4** | `Runtime/App/UI/ConfirmResponse.cs` | `ConfirmDecisionKind.ApproveAlignYaw = 7` / `Resolve` に `AlignYaw` 節（`Primary → ApproveAlignYaw`、他は `None`） | 対応表を 1 か所に保つ（B-1 の再発防止） | **EditMode** `ConfirmResponseMatrixTests` の表に 1 行追加 |
| **T26-5** | `Runtime/App/UI/ConfirmDecisionApplier.cs` | `Execute` の switch に `ApproveAlignYaw => ApproveAlignYaw(machine)` + private メソッド | 同上 | 同上 |
| **T26-6** | `Runtime/App/UI/ConfirmDialogView.cs` | `HasSecondaryButton`（`false`）/ `PrimaryLabelFor`（`"実行"`）/ `SecondaryLabelFor`（未使用だが網羅のため `"保存せずに終了"`）/ `MessageFor`（`03` §5.6 の文言） | 網羅 switch を埋める（**書き忘れると CS8509 で止まる**） | **EditMode** `ConfirmDialogTests` に 2 件追加 |
| **T26-7** | `Runtime/App/UI/ToolPanelView.cs` | `event Action YawAlignRequested` / `BuildUi` に `"Z 軸を正面に"` ボタンを **`top = 226`** で追加（`03` §3.4 の `top` 表）。以降のボタンは `+62` シフト | ボタンを出す | **EditMode** `OcclusionModeToggleTests.Panel_KeepsExistingElements` に `"YawAlignButton"` を追加 |
| **T26-8** | `Runtime/App/Bootstrap/AppRoot.cs` | ① `_toolPanel.YawAlignRequested += RequestAlignYaw;`（**購読と解除の両方**）② `public void RequestAlignYaw()`（`BlockCount == 0` なら即適用、それ以外は状態機械へ）③ `_stateMachine.YawAlignApproved += OnYawAlignApproved;` ④ `ApplyYawAlign()`（`03` §3.9.1 の手順 1〜5） | 配線と副作用 | **PlayMode** `YawAlignFlowTests`（新規・下記 §3.3） |
| **T26-9** | `docs/manual.md`（**コードではない**） | §5 のツールパネル表に 1 行追加 + §5 に「Z 軸を正面に」の節（何が起きるか） | 利用者が「ブロックが回る」ことを事前に知れるようにする | レビュー |

> **触らないファイル（明示）:**
> `GridRebase.cs`（`RebaseCell` の yaw 拒否を**維持**。`RebaseWorld` も変えない。I56）、
> `GridFrame.cs`（`YawDegrees` フィールドは既にある。**doc コメントの「0 固定」を直すだけ**）、
> `WorldFileMapper.cs` / `WorldFileModel.cs`（`yawDegrees` は既に往復する。**v1 のまま**）、
> `WorldSession.cs`（`YawDegrees` は既に指紋に含まれる）、
> `WorldRenderPlanner.cs` / `WorldRenderer.cs` / `OriginMarkerRenderer.cs` / `BlockViewPool.cs` /
> `BlockPreviewVisual.cs` / `DeleteHighlightPlanner.cs`（**既に `frame.YawDegrees` を使っている**）、
> `GridLineClipper.cs`（**アルゴリズムは変えない**。I43）、
> `BlockRayRouter.cs` / `BlockRaySelector.cs` / `IsdkBlockRaySource.cs`（入力・レイ調停）、
> `PanelSlot.cs` / `PanelSlotPlanner.cs`（パネルの重なり回避）、
> `GridFrame.AtFeetOnFloor` / `GridSnapper`（床の高さ。Phase 23 で完成）、
> `Resources/` のシェーダ 4 本、`GraphicsSettings`、`AndroidManifest.xml`、オクルージョン関連一式。

**完了条件:**
- 向いている方向へ Z 軸が合う（`Quaternion.Euler(0, yaw, 0) * Vector3.forward ≈ 水平 forward`）。
- **`BlockData.Cell` が 1 つも変わらない**（前後で `Cell` の列を比較して完全一致）。
- `Frame.Origin` が 1mm も変わらない。
- 既に同じ向きなら `IsDirty` が変わらない（`NotifyWorldMutated` を呼ばない）。
- 真上・真下を向いて押しても `YawDegrees` が変わらない。
- **床が検出されている環境で yaw を変えても、グリッドが現実の床からずれない**（T26-2）。
- 保存 → 読込で `yawDegrees` が往復し、**次回も同じ向きで開ける**。
- 軸合わせ → 原点再設定 → 軸合わせ が**すべて成功する**（`RebaseCell` が例外を投げない）。

**依存グラフ（T26）:**

```
T26-1（GridYaw：純ロジック）──┬─> T26-8（AppRoot の配線と適用）──> 統合検証
                              └─> （テストのみ）
T26-3（ConfirmReason）─> T26-4（Planner）─> T26-5（Applier）
                      └─> T26-6（Dialog 文言）─> T26-7（ToolPanel ボタン）─> T26-8
T26-2（GridLineRenderer の yaw 再生成）──> 統合検証（T26-8 と独立に直せる・先に直す）
```

> **実装順序の推奨:** **T26-2 を最初に直す。** 現状の `GridLineRenderer` は
> 「yaw を変えてもクリップ形状を作り直さない」ので、T26-8 を先に入れると
> **「yaw を変えるとグリッドが床からずれる」不具合が一瞬だけ製品状態になる**。
> また T26-2 は他のタスクに依存しない（`02` §2.5.7）。

---

### 依存グラフ（T20〜T24）


```
T2（Core/Grid）──┬─> T20-1（FloorRegion）─┬─> T20-2（PlacementReachability）─> T22
                 │                        ├─> T21-1（GridLineClipper）──────> T21
                 │                        └─> T20-4/5（Quest の純関数）
                 │
T5（Abstractions）─> T20-3（IFloorSurfaceProvider）─> T20-6（MrukFloorSurfaceProvider）─> T21-4（FloorSurfaceService）
T7（GridLineSpec）──────────────────────────────────> T21-1

T8（PanelView/PanelPlacement）─> T23-1（PanelSlot）─> T23-2（PanelSlotPlanner）─> T23-4/5（AppRoot）

T20 ─┐
T21 ─┼─> T24（統合）
T22 ─┤
T23 ─┘
```

**並列化可能:** T20-1 / T20-3 / T20-4 / T20-5 は互いに独立（`Core` と `Platform` の別レイヤ）。
T23（パネル）は T20〜T22 と**完全に独立**して進められる（`FloorRegion` を参照しない）。

**T20〜T24 の総工数:** 6〜7 人日。

---

**実装中に追加された設計外のタスク（記録）:**

| 追加 | 理由 |
|---|---|
| `csc.rsp`（`-warnaserror:CS8509`） | enum 追加をコンパイルエラーにする唯一の手段（`01` §2.2.1） |
| `ConfirmResponse` / `ConfirmDecisionApplier` | B-1（ダイアログが固まる）の再発防止（`01` §3.7） |
| `AutosaveCleanup` | FIX-D（破棄後のオートセーブ再提示） |
| `PlacementGate` | N-1（フォーカス往復で背面配置が復活） |
| `BeginRestored` | W-7（復元直後の `IsDirty`） |
| `Resources/` の自前シェーダ 4 本 | シェーダのビルド除外で実機にブロックが描かれない（`findings.md` §22） |
| `BlockMaterialCache` | `MaterialPropertyBlock` が SRP Batcher で無効（全ブロックが白になる） |
| `BlockRenderDiagnostics` | 実機でしか再現しない不具合を実機ログ 1 回で確定するため |
| `ScenePermissionGate` / `DepthWaitScheduler` | `USE_SCENE` 権限が無く深度が永遠に届かない（`findings.md` §26） |
| `OcclusionGlobals` | シェーダ名・プロパティ名を App と Quest の両方から参照するが、依存を逆流させないため |

---

### 依存グラフ（要約・T0〜T12 の実績）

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

### 3.2 EditMode テスト一覧（実測: **477 件 / 35 クラス**）

`MROCKS.Tests.EditMode` に置く。**`grep -c "\[Test\]"` は 462 になるが、`[TestCase]` を 15 個使っているため総件数は 477。**
`unity command test list --mode editor` の件数を正とする。

| クラス | 件数 | 主な検証（D / I 番号は `02` §7 / `03` §7） |
|---|---|---|
| `AppStateMachineTests` | **36** | `01` §3.2 の遷移表 1 行 1 テスト + 不正遷移の無視 + `ResetOrigin` の拒否 |
| `WorldRepositoryTests` | **32** → **33**（Phase 23 で +1） | D7 / D9 / D10 / D15 / D20 / D21 / **D31**。原子的書き込みの全失敗経路（`Save_ReplaceAndPromoteBothFail_OldFileSurvives` / `Save_UnrecoverableFailure_KeepsTmpAsLastCopy`）、`Save_Failure_DoesNotStampTimestamps`、`NewWorldId_*`、`Paths_AreUnderRootDirectory`、**`OriginMmY_RoundTrip_IsExact`** |

| `GridLineRendererTests` | **32** | `GridSpec_DisplayLineStep_IsQuarterMeter` / `GridSpec_DisplayRange_IsTenMeters` / `GridLineSpec_Total_IsOneHundredSixtyTwo` / `MajorAndMinor_AddUpToTotal` / `ContainsNoVerticalLines` / `AllSegments_AreOnFloorPlane` / `DefaultsToRibbonTopology` / `UsesSeparateMaterialsForMajorAndMinor` / `SetVisible_DoesNotRebuildMesh` |
| `BlockPlacementTests` | **24** | `Resolve` のフォールバック / **`Resolve_BlockTopFace_PlacesOneCellAbove`（積み上げ）** / `FacingNormal` 反転 / **`Resolve_DeleteMode_*`** / `TriggerOverUI_DoesNotAddBlock` |
| `BlockPreviewVisualTests` | **21** | 持ち手 30cm / **原寸の 1/10** / 配置プレビューが**設定された透明度**を使う（`[TestCase(100/50/0)]`） / 発光輪郭 / `MrocksPreview` レイヤ / 非表示規則 |
| `BlockRaySelectorTests` | **19** | I3 / I4 / I15。移動のみで選択、`TryConsumePlacementTrigger` の消費セマンティクス、UI 上で捨てる（I14） |
| `WorldRendererTests` | **18** | `WorldRenderPlanner` のスキップ規則、`BlockAppearanceResolver` の**乗算済み RGB**、`BlockViewPool`、グリッド失敗の隔離 |
| `DepthWaitSchedulerTests` | **18** | ポーリング間隔 0.1 → 0.5 → 2 秒、**タイムアウトしても `Mode` を `Off` にしない**、遅れて届いたら遮蔽が有効になる（`EnvironmentDepthProviderWaitPolicyTests` を含む） |
| `DeleteHighlightTests` | **18** | 赤球ポインタの位置・直径 2cm / 赤い輪郭 1.05 倍 / `Place` モードでは必ず `Hidden` / 最小帯幅 4mm（`[TestCase]` 5 個を含む） |
| `WorldSessionTests` | **17** | 指紋方式、D18（参照共有しない）、`BeginRestored` 系は `AutosaveRestoreTests` 側 |
| `WorldFileMapperTests` | **16** → **17**（Phase 23 で +1） | D7 / D8 / D9、mm 往復、構造検証、**D31（`ToMillimeters_PreservesY`）** |

| `GridRebaseTests` | **16** → **19**（Phase 23 で +3、うち 1 件は改名） | D11 / D12 / **D13** / D14 / D16 / D17 / **D30**。`SnapEpsilon` の共有、`RebaseWorld`、**`Origin.y` を保持する（`RebaseWorld_KeepsOriginY` / `RebaseWorld_VerticalMove_ProducesDeltaY` / `RebaseWorld_NonFiniteY_FallsBackToOldY`）** |


| `ShaderResolutionRegressionTests` | **14** | **`Resources/` の 4 シェーダが解決できること** / シェーダ不在時に `Create` が `null` を返して**例外を投げない**こと / フォールバックが `MROCKS/Unlit` であること / `BlockMaterials` の定数が実ファイル名と一致すること |
| `PanelPlacementTests` | **13** | 距離 / yOffset / 水平維持 / 60° 判定 / `NeedsRepositionByPosition` |
| `AutosaveRestoreTests` | **13** | W7（`RequestRestoreAutosave` / `Approve` / `Decline` / `BeginRestored` / 文言の虚偽禁止） |
| `ScenePermissionGateTests` | **12** | I26。`Unknown → Requesting → Granted / Denied` / 二重要求しない / `Poll` が `Granted` を優先（`Denied` から復帰）/ 30 秒タイムアウト |
| `GridSnapperTests` | **12** → **14**（Phase 23 で +2） | `02` §5.6 の例 1・例 2 + D17（yaw 90 で 1 セル手前に落ちない）+ **D29（`Origin.y != 0` のクランプ）** |

| `BlockDataTests` | **12** | D4 / D5 / D6 / D8 + `Clone_IsIndependent` + `Int3` 等価 |
| `OcclusionProviderContractTests` | **11** | I7 / I8（`FakeOcclusionProvider`） |
| `IsdkBlockRaySourceTests` | **11** | I1 / I6。購読・解除・トリガー消費（`TriggerLatch`） |
| `UnsavedChangesTests` | **10** | I11 / I12 / W7-3（`AutosaveThrottle`） |
| `OcclusionModeToggleTests` | **10** | I23 / I24。SOFT / HARD の 2 択、`SetIsOnWithoutNotify` で再発火しない、**成否に関わらず要求値を保持** |
| `ConfirmDialogTests` | **10** | `ConfirmResponsePlanner` の ResetOrigin 経路 / 文言 / `Machine_ResolveConfirm_OnResetOrigin_IsStillRejected` |
| `BlockMaterialCacheTests` | **10** | 色 × 透明度（% の整数）× 種別でキャッシュ / **`null` をキャッシュしない** / `Dispose` |
| `PaletteModeAndSizeTests` | **9** | **配置/削除モードトグル** / **3 軸独立** / クランプ / 削除トグルの警告色 |
| `HandVisualVisibilityTests` | **9** | I29。既定で非表示 / `ForceOffVisibility` + 両系統の `SkinnedMeshRenderer` / `SetVisualsHidden(false)` で復帰 / `AreVisualsHidden` は設定値を返す |
| `ConfirmResponseMatrixTests` | **8** | 理由 × ボタンの全組み合わせ + **enum 件数の固定** + Applier 経由の本番経路 |
| `BlockSpecTests` | **8** | D1 / D2 / D3 / D16（`SnapEpsilon` が十分小さい） |
| `BlockRenderDiagnosticsTests` | **8** | 診断ログの書式（`[MROCKS][DIAG]`）/ `Verbose` で (B)(C) を切れる / 参照欠落でも例外を投げない（`BlockLayerAssignmentTests` を含む） |
| `DiscardAutosaveCleanupTests` | **7** | W7-4（対象 1 件だけ削除・他は残る・保存済みファイルは消さない） |
| `PlacementGateTests` | **6** | I16（状態 × モーダル × ゲートの全組み合わせ） |
| `OcclusionGlobalFlagTests` | **6** | I25。`_OcclusionEnabled` は「深度受信済み」のラッチで、`EnvironmentDepthOcclusionProvider` だけが書く |
| `PaletteSpecTests` | **5** | 9 色の hex が parse 可能 / 重複なし / 日本語名あり |
| `OcclusionShaderKeywordTests` | **4** | SDK の `SOFT_OCCLUSION` / `HARD_OCCLUSION` キーワード名と `OcclusionShadersMode` enum を**直接**検証（写し間違い防止） |
| `ConfirmDecisionCentralizationTests` | **2** | **ソース走査**: `Runtime/` で状態機械の確認メソッドを直接呼ぶのは `ConfirmDecisionApplier` だけ |
| **`GridFrameHeightTests`**（**新規・Phase 23**） | **5** | **D27 / D28 / I47**。`AtFeetOnFloor` が床の高さを入れる / XZ は頭 / 非有限値は 0 / `AtFeet` は y=0 のまま / `Default` は `(0,0,0)` |


**合計: 36+32+32+24+21+19+18+18+18+17+16+16+14+13+13+12+12+12+11+11+10+10+10+10+9+9+8+8+8+7+6+6+5+4+2 = 477 件 / 35 クラス。**

> **件数の数え方（重要）:** `[TestCase]` を 15 個使っているため、`grep -c "\[Test\]"` は **462** になる。
> 実際の実行件数は **477**。**`grep` の数字を docs に書かないこと。** `unity command test list --mode editor` で確認する。

**Fakes（テストではない）:** `FakeOcclusionProvider` / `FakeBlockRaySource` / `FakeSelector`（`Fakes/` 配下 3 本）+ `FakeWorldClock`（`WorldRepositoryTests.cs` 内）。

> **`ConfirmDecisionCentralizationTests` の性質（重要）:** `Runtime/` 配下の `.cs` を**テキストとして読み**、
> `.ApproveResetOrigin(` などの直接呼び出しが `ConfirmDecisionApplier` 以外に無いことを検証する。
> 「public メソッドを誰も直接呼んでいない」は型では表現できないため。コメント行は除外する。
> **新しい間接呼び出しを足すとこのテストが落ちる**（意図的）。

> **`ConfirmResponseMatrixTests.EnumCounts_MatchTheExpectedTable` は enum 件数をハードコードで固定している。**
> enum を足す正当な変更のときは**このテストも直す必要がある**（`csc.rsp` の CS8509 と二段構え）。

### 3.2.1 Phase 17（T20〜T24）で追加するテスト（2026-12-01 設計）

**既存の 477 件は変更しない（`BlockPlacementTests` の 1 件と `PlacementPlayModeTests` の 1 分岐を除く）。**

| クラス（新規） | 層 | 件数の目安 | 固定する内容 |
|---|---|---|---|
| `FloorRegionTests` | EditMode | 14 | D22〜D24 / I44。境界上は内側 / 3 点未満は無効 / 非有限値を捨てる / `Fallback` が ±10m / `BoundsXZ` が輪郭の外接矩形 / `CountFootprintCornersInside` が 0〜4 を正しく返す |
| `PlacementReachabilityTests` | EditMode | 18 | D25 / I31〜I34。床の内側 / 面で接する 6 方向 / 辺・頂点だけは拒否 / はみ出し / 重なり / `floor == null` は全拒否 |
| **`GridFrameHeightTests`**（Phase 23・新規） | EditMode | 5 | **D27 / D28 / I47**。`AtFeetOnFloor` が床の高さを入れる / XZ は頭 / 非有限値は 0 / `AtFeet` は y=0 のまま / `Default` は `(0,0,0)`。**詳細は §3.6 (a)** |

| `GridLineClipperTests` | EditMode | 16 | I42 / I43。凸ポリゴンで内側だけ / 凹ポリゴンで 2 区間 / 狭い床で 0 本 / 主線と補助線の区別 / 頂点を通る走査線 / 1mm 未満を捨てる |
| `GridLineRendererTests`（既存に追加） | EditMode | +2 | I41。ポリゴンが変わったら `BuildCount` が増える / 原点だけなら増えない |
| `FloorSurfaceServiceTests` | EditMode | 10 | I45。初回だけトースト / `Detected` 復帰で「検出しました」/ provider 未設定でもフォールバック |
| `MrukFloorGeometryMapperTests` | EditMode | 6 | `PlaneBoundary2D` → `FloorRegion` の変換（`Vector2[]` + `Transform` だけ） |
| `MrukFloorSelectionPlannerTests` | EditMode | 12 | 判定順 0〜5（MRUK 非依存）: 未初期化 / 部屋なし / 床なし / 2 点 / 複数床のうち足元を含むもの |
| `PanelSlotTests` | EditMode | 8 | 視角の計算 / `Overlaps` の境界 / 真後ろは重ならない / 幅 0 で例外なし |
| `PanelSlotPlannerTests` | EditMode | 12 | I35〜I37 / I40。Phase 1〜3 の順序 / フォールバック / 候補の順序 |
| `FloorProvider_SmokeTests` | PlayMode | 2 | `IsSupported == false` でも例外 0 件 / `EnableWorldLock` が false になっている |
| `SceneSmokeTests`（既存に追加） | PlayMode | +3 | `GridRoot_Mesh_IsFloorOnly_WhenFloorUnavailable` / `GridRoot_Mesh_IsClipped_InsideFloorPolygon` / `RestoreAutosaveDialog_DoesNotOverlapStartupPanel` |
| `SceneSmokeTests`（既存に追加・Phase 23） | PlayMode | +1 | **`Frame_OriginY_MatchesDetectedFloorHeight`**（I47 / §3.6 (a)） |


**合計見込み: EditMode 477 → 約 575 / PlayMode 27 → 約 32。** 実績は `unity command test list` で確認する
（`grep -c "\[Test\]"` の数字を書かない。`04` §3.2 の注記）。

**書き換える既存テスト（2 件）:**

| ファイル | テスト | 変更 |
|---|---|---|
| `Assets/Mrocks/Tests/EditMode/BlockPlacementTests.cs` | `Resolve_FallsBackToAir_WhenRayPointsUpward` | **`Resolve_NoHitNoFloorIntersection_ReturnsNone` に改名し、`Kind == None` を期待する**（`Air` 廃止・§`03` §1.6.6.5） |
| `Assets/Mrocks/Tests/PlayMode/PlacementPlayModeTests.cs` | `Placement_AddsOneBlock` の `else` 分岐（L122–133） | **`PlacementTargetKind.Air` の分岐を削除**し、`HasPlacement == false` なら `Assert.Fail` にする（テストは `FloorRegion.Fallback` を渡す） |

**変更しないが注意するテスト:**

| ファイル | 理由 |
|---|---|
| `Assets/Mrocks/Tests/EditMode/DeleteHighlightTests.cs` | `PlacementTarget` を直接組み立てている（L49）。**`PlacementRejection` はオプション引数**にするので変更不要 |
| `Assets/Mrocks/Tests/EditMode/PanelPlacementTests.cs` | `PanelPlacement` のシグネチャを変えないので 13 件とも無変更 |
| `Assets/Mrocks/Tests/EditMode/BlockPreviewVisualTests.cs` | 21 件。`Show(...)` のオーバーロードを変えない（`floor` が null でも従来どおり動く） |

### 3.6 Phase 23（T25）で追加・変更するテスト（2026-12-01 実測で確定）

**実測方法:** `grep -rn "AtFeet"` / `grep -rn "RebaseWorld"` / `grep -rn "Origin\.y"` /
`grep -rn "originMm"` を `MROCKS/Assets/Mrocks/Tests/` に実行した（下表の「実測」列）。
**`grep` の結果をそのまま書く。推測しない。**

#### (a) 追加するテスト（新規クラス 1 本 + 既存クラスへの追加）

| クラス | 層 | 件数 | ケース名 | 固定する内容 | 対応する D / I |
|---|---|---|---|---|---|
| **`GridFrameHeightTests`**（**新規ファイル**） | EditMode | 5 | `AtFeetOnFloor_UsesFloorHeight` | `AtFeetOnFloor(new Vector3(1.2f,1.47f,-0.7f), -0.18f)` → `Origin == (1.2, -0.18, -0.7)` | **D27** |
| 同上 | | | `AtFeetOnFloor_KeepsXZFromHead` | XZ は頭の位置、Y は床の高さ（`head.y` を使わない） | D27 |
| 同上 | | | `AtFeetOnFloor_NaN_FallsBackToZero` | `float.NaN` / `PositiveInfinity` → `Origin.y == 0`（例外を投げない） | D27 / I47 |
| 同上 | | | `AtFeet_StillDropsY` | 既存 `AtFeet` は `y = 0` のまま（**`GridSnapperTests.Frame_AtFeet_DropsY` と同じ内容を新設クラスでも固定**し、`AtFeet` を誤って書き換えたら 2 か所で落ちる） | **D28** |
| 同上 | | | `Default_IsZeroHeight` | `GridFrame.Default.Origin == Vector3.zero`（変えない） | D22 |
| `GridRebaseTests`（既存に追加） | EditMode | 2 | `RebaseWorld_KeepsOriginY` | `RebaseWorld(world, new Vector3(0.30f, -0.18f, 0f))` → `world.Frame.Origin.y == -0.18f`（`0` に落ちない） | **D30** / **I48** |
| 同上 | | | `RebaseWorld_VerticalMove_ProducesDeltaY` | 旧 `Origin.y = 0` / 新 `Origin.y = 1.5f` → `delta.Y == -3`、全ブロックのワールド位置は不変（§`02` §5.6 例 7） | D30 / I48 |
| 同上 | | | `RebaseWorld_NonFiniteY_FallsBackToOldY` | `newOrigin.y = NaN` → `Origin.y` は旧値（防御） | I48 |
| `GridSnapperTests`（既存に追加） | EditMode | 2 | `Snap_WithRaisedFloor_ClampsToFrameZero` | `frame.Origin.y = 0.80f`、hit `y = 0.70f` → `cell.Y == 0`（フレームローカル 0 にクランプ） | **D29** / **I49** |
| 同上 | | | `Snap_BelowRaisedFloor_IsClampedToZero` | `frame.Origin.y = -0.18f`、hit `y = -0.20f` → `cell.Y == 0` | D29 / I49 |
| `BlockPlacementTests`（既存に追加） | EditMode | 1 | `Resolve_FloorPlane_UsesFrameOriginY` | `frame.Origin.y = 0.80f`、`probe = Miss`、下向きレイ → `Point.y ≈ 0.80f`（`0f` ではない） | **I50** |
| `WorldRepositoryTests`（既存に追加） | EditMode | 1 | `OriginMmY_RoundTrip_IsExact` | `Origin = (0.5f, -0.183f, -1.0f)` → 保存 → 読込で `y == -0.183f`（`-183mm`） | **D31** |
| `WorldFileMapperTests`（既存に追加） | EditMode | 1 | `ToMillimeters_PreservesY` | `ToMillimeters(new Vector3(0f, -0.18f, 0f)).y == -180` | D31 |
| `FloorSurfaceServiceTests`（既存に追加） | EditMode | 1 | `DetectedFloorHeight_DoesNotMutateFrame` | `HeightMeters = 0.8f` の床を配信しても `WorldRenderer.Frame.Origin.y` が変わらない（`FakeFloorSurfaceProvider` + `WorldRenderer` を組み立てる） | **D32** / **I46** |
| `SceneSmokeTests`（既存に追加） | PlayMode | 1 | `Frame_OriginY_MatchesDetectedFloorHeight` | 起動後に `WorldEditing` へ入り、`session.World.Frame.Origin.y` が `FloorService.Floor.HeightMeters` と `1mm` 以内で一致 | I47 |

**追加合計: EditMode +15 / PlayMode +1。**

#### (b) 既存テストへの影響 — `grep` で実測した全件

| ファイル | テスト | 実測（grep の結果） | 影響 | 対処 |
|---|---|---|---|---|
| `Tests/EditMode/GridSnapperTests.cs` L146–153 | `Frame_AtFeet_DropsY` | `GridFrame.AtFeet(...)` を直接呼ぶ**唯一のテスト** | **なし**（`AtFeet` は y=0 のまま） | **そのまま** |
| `Tests/EditMode/GridRebaseTests.cs` L320–324 | `RebaseWorld_UpdatesOriginAndBlocks` | `RebaseWorld(world, new Vector3(0.30f, 1.65f, 0f))` → `Assert.AreEqual(0f, world.Frame.Origin.y, ...)` | **あり（破壊的）** | **書き換え:** 入力を `new Vector3(0.30f, 0f, 0f)` にし、`Origin.y == 0f` の assert を残す（`delta = (-1,0,0)` は変わらない）。**新設計の「y を保持する」は `RebaseWorld_KeepsOriginY` が固定する** |
| `Tests/EditMode/GridRebaseTests.cs` L332–344 | `RebaseWorld_NoMove_ReturnsZeroDelta` | `FrameAt(1.0f, 2.0f)`（y=0）→ `RebaseWorld(world, new Vector3(1.0f, 1.6f, 2.0f))` → `delta == Zero` を assert | **あり（破壊的）** | **書き換え:** 入力の y を `0f` に揃える（`new Vector3(1.0f, 0f, 2.0f)`）。**`1.6f` は頭の高さ**であり新設計では床の高さを渡すので、`1.6f` のままだと `delta.Y = Quantize(0 - 1.6) = -3` になり落ちる |
| `Tests/EditMode/GridRebaseTests.cs` L164–174 | `Rebase_DoesNotChangeCellY`（D13） | `FrameAt(0.9f, -1.3f)` → y=0 の新旧フレーム | **あり（意味が変わる）** | **改名 + 拡張:** `Rebase_ChangesCellYByDeltaY` にし、`[TestCase(0f, 0)]`（Y 不変）と `[TestCase(1.5f, -3)]`（Y が動く）の 2 ケースにする |
| `Tests/EditMode/GridRebaseTests.cs` L16–17 | `FrameAt(x, z)` ヘルパ | `Origin = new Vector3(x, 0f, z)`（**y は常に 0**） | **なし**（ヘルパは据え置き） | **そのまま。** Y を渡すヘルパ `FrameAtY(x, y, z)` を**追加**（既存ヘルパは変えない） |
| `Tests/EditMode/BlockPlacementTests.cs` L29 | `_frame = new GridFrame { Origin = Vector3.zero, ... }`（**24 件すべてが y=0**） | `Origin.y` を assert するテストは**0 件** | **なし** | **そのまま。** `Origin.y != 0` の経路は `Resolve_FloorPlane_UsesFrameOriginY`（追加）が固定 |
| `Tests/EditMode/BlockPlacementTests.cs` L197–208 | `Resolve_ClampsToFloor` | `_frame` は y=0。`target.Cell.Y == 0` を assert | **なし**（`clampToFloor` の意味は変えない。§`02` §2.2） | **そのまま** |
| `Tests/EditMode/WorldRepositoryTests.cs` L110 / L127 | `SaveAndLoad_RoundTrip` | `Origin = (1.234f, 0f, -2.5f)` → `Assert.AreEqual(0f, loaded.Frame.Origin.y, ...)` | **なし**（y=0 を往復するだけ。`originMm` は 3 成分なので通る） | **そのまま** |
| `Tests/EditMode/WorldRepositoryTests.cs` L143–159 | `OriginMm_RoundTrip_IsExact` | `Origin = (0.001f, 0f, -0.123f)`。`x` / `z` の mm だけ assert | **なし** | **そのまま。** `y` 版は `OriginMmY_RoundTrip_IsExact`（追加） |
| `Tests/EditMode/WorldRepositoryTests.cs` L85 / L135 / L172 / L180 / L281 / L302 / L331 | `originMm` を直接組み立てる fixture 7 箇所 | **すべて `y = 0` を明示** | **なし** | **そのまま** |
| `Tests/EditMode/WorldSessionTests.cs` L270 | `NotifyWorldMutated_DetectsExternalChange` | `RebaseWorld(session.World, new Vector3(0.30f, 0f, 0f))` | **なし**（y=0 を渡す） | **そのまま** |
| `Tests/EditMode/OriginResetFloorRefreshTests.cs` L42 / L89 / L213 | `Frame = GridFrame.Default` / `Apply(world, new Vector3(1f, 0f, 0f), ...)` | **すべて y=0**。`delta == (-2,0,0)` を assert | **なし** | **そのまま（5 件とも無変更で通る）** |
| `Tests/PlayMode/OriginResetFlowTests.cs` L113–117 | `session.World.Frame = new GridFrame { Origin = (head.x+1.0f, 0f, head.z) }` | y=0 を明示。`delta` は `GridRebase.CellDelta` と比較しているので**期待値が自動で追随** | **なし**（比較が `CellDelta` 経由なので実装に追従する） | **そのまま。** ただし `AppRoot.GetHeadPosition` が返す `y` がシーンの床の高さになるため、`delta.Y` が 0 でない可能性がある。**`Assert.That(delta, Is.Not.EqualTo(Int3.Zero))` は `delta.Y != 0` でも満たすので通る** |
| `Tests/EditMode/FloorRegionTests.cs` L135 / L204 | `Fallback` の `HeightMeters == 0` | `FloorRegion.Fallback` の高さは **0 のまま**（変更しない） | **なし** | **そのまま** |
| `Tests/PlayMode/FloorProvider_SmokeTests.cs` L134 | フォールバックの `HeightMeters == 0` | 同上 | **なし** | **そのまま** |
| `Tests/EditMode/FloorSurfaceProviderContractTests.cs` L63 | 同上 | 同上 | **なし** | **そのまま** |
| `Tests/EditMode/MrukFloorGeometryMapperTests.cs` L110 | `floor.HeightMeters == 1.25f` | **`floorAnchor.position.y` を読む既存の正しい挙動** | **なし**（変更しない） | **そのまま** |
| `Tests/EditMode/GridLineRendererTests.cs` L478 / L637 | `Origin = new Vector3(1.5f, 0f, -2.0f)` / `(1.5f, 0f, -2f)` | `go.transform.position == frame.Origin` を assert | **なし**（`Origin` をそのまま Transform に入れる既存挙動） | **そのまま** |
| `Tests/EditMode/BlockDataTests.cs` L99–113 | `Cell_NegativeY_Is_Invalid`（D6） | `new Int3(0, -1, 0)` は無効 | **`H12` 解決済み** | **ユーザー決定: 負の `Cell.Y` を許可。** 「`SizeCells = 7`」等で「仕様外を拒否する」意図を保ったまま書き換える |
| `Tests/EditMode/WorldSessionTests.cs` L165–175 | `InvalidBlock_IsRejected` | `new Int3(0, -1, 0)` を拒否することを assert | **`H12` 解決済み** | 同上（`SizeCells = 7` に差し替えれば**テストの意図は同じ**） |
| `Tests/EditMode/WorldRepositoryTests.cs` L589–601 / L731–739 | `Save_ValidationFailure_DoesNotStampTimestamps` / `Save_InvalidBlock_ReturnsFalse` | `new Int3(0, -1, 0)` を含むブロックで保存が失敗することを assert | **`H12` 解決済み** | 同上（`SizeCells = 7` に差し替えれば**テストの意図は同じ**） |

#### (c) `grep` で確認した「触らなくてよい」事実

| 確認 | コマンド | 結果 |
|---|---|---|
| `AtFeet` を直接呼ぶテストは 1 件だけ | `grep -rn "AtFeet" Tests/` | **`GridSnapperTests.cs` L146 / L148 の 1 件のみ**（`FloorRegionTests.cs` L196 の `Fallback_IsTwentyMetersSquare_AtFeet` は**名前が似ているだけ**で `AtFeet` を呼んでいない） |
| `AtFeet` を呼ぶ本番コードは 1 か所 | `grep -rn "AtFeet" Runtime/` | **`AppRoot.cs` L726 の 1 か所のみ**（+ 定義） |
| `Origin.y == 0` を assert するテストは 3 件 | `grep -rn "Origin\.y" Tests/` | **`GridSnapperTests` L150 / `GridRebaseTests` L324 / `WorldRepositoryTests` L127 の 3 件**。上表のとおり `GridRebaseTests` L324 だけ書き換える |
| `originMm` は 3 成分で往復する | `grep -rn "originMm" Tests/` + `WorldFileMapper.cs` L283–289 | **`Vec3Int { x, y, z }`。`ToMillimeters` が 3 成分すべてを書く。`FromMillimeters` が 3 成分すべてを読む** → **スキーマ変更不要** |
| `GridRebase.CellDelta` は y も量子化する | `grep -n "Quantize" Runtime/Core/Grid/GridRebase.cs` | **L32 で `Quantize(d.y)` を呼んでいる**。変更不要 |
| `WorldSession` の指紋は `Origin.y` を含む | `grep -n "Origin.y" Runtime/Core/Session/WorldSession.cs` | **L253 で `HashInt(hash, FloatToBits(world.Frame.Origin.y))`**。変更不要（`Origin.y` が変われば `IsDirty` になる = 正しい） |
| `GridLineRenderer` は `Origin.y` を使っている | `grep -n "Origin.y" Runtime/App/World/GridLineRenderer.cs` | **L405 の `float height = _frame.Origin.y;` のみ**（ポリゴンのワールド→ローカル変換）。**Transform は L238 で `frame.Origin` をそのまま使う** → 自動追随 |
| `BlockPlacementPlanner` は `Origin.y` を使っている | `grep -n "Origin.y" Runtime/App/Interaction/BlockPlacementPlanner.cs` | **L358 の `TryIntersectHorizontalPlane(ray, frame.Origin.y, ...)` のみ** → 自動追随 |
| `Origin.y` を 0 に落としている本番コード | `grep -rn "\.x, 0f, .*\.z" Runtime/` | **`GridFrame.AtFeet`（L29）/ `GridRebase.RebaseWorld`（L69）/ `AppRoot.GetHeadPosition`（L1239）/ `FloorSurfaceService.FeetPosition`（L324）/ `MrukFloorSurfaceProvider.FeetPosition`（L446）の 5 か所**。**前 3 つだけ直す。** 後 2 つは**フォールバック床の XZ を作る用途**（高さは `Fallback` が `0` を入れる）なので**据え置き。ただしコメントで「`GridFrame` を作らない」と明記する** |

> **件数の数え方:** 追加テストの件数は `unity command test list --mode editor` で確認する
> （`grep -c "\[Test\]"` は `[TestCase]` の分だけ少なく出る。§3.2 の注記）。
> **`Rebase_ChangesCellYByDeltaY` は `[TestCase]` 2 個を使うので、`grep -c` では 1 と数えられる。**

### 3.7 Phase 24（T26）で追加・変更するテスト（2026-12-02）

**実測方法:** `grep -rn "YawDegrees"` / `grep -rn "yaw"` を `MROCKS/Assets/Mrocks/` に実行した。
**`grep` の結果をそのまま書く。推測しない。**

#### 3.7.1 追加するテスト（新規クラス 1 本 + 既存クラスへの追加）

| クラス | 層 | 件数 | ケース名 | 固定する内容 | 対応する D / I |
|---|---|---|---|---|---|
| **`GridYawTests`**（**新規ファイル**） | EditMode | 1 | `FromForward_Zero_Degrees_ForWorldForward` | `forward = (0,0,1)` → `yaw == 0` | **D33** / **I52** |
| 同上 | | 1 | `FromForward_Ninety_Degrees_ForWorldRight` | `forward = (1,0,0)` → `yaw == 90`（**符号の確定**。`R_y(90)·(0,0,1) = (1,0,0)`） | **D33** / **I52** |
| 同上 | | 1 | `FromForward_TwoSeventy_Degrees_ForWorldLeft` | `forward = (-1,0,0)` → `yaw == -90`（`Normalize` 後）。`Atan2(-1, 0) = -π/2` | D33 |
| 同上 | | 1 | `FromForward_OneEighty_Degrees_ForWorldBack` | `forward = (0,0,-1)` → `|yaw| == 180`（`Atan2(0,-1) = π → 180`） | D33 |
| 同上 | | 4 | `FromForward_MatchesQuaternionForward`（`[TestCase]` 4 方位） | **`Quaternion.Euler(0, yaw, 0) * Vector3.forward` が元の水平 forward に一致する**（`1e-4`） | **D33 / I52（意味論的固定）** |
| 同上 | | 1 | `FromForward_TiltedForward_IgnoresPitch` | `forward = (0, -0.7, 0.714)`（水平から約 44° 下）→ `yaw == 0`（**y 成分を捨てる**） | D33 |
| 同上 | | 1 | `FromForward_StraightUp_IsDegenerate` | `forward = (0,1,0)` → `TryFromForward` が `false` | **D34** / **I53** |
| 同上 | | 1 | `FromForward_StraightDown_IsDegenerate` | `forward = (0,-1,0)` → `false` | D34 / I53 |
| 同上 | | 1 | `FromForward_NearVertical_IsDegenerate` | 水平から `80.5°`（`|h|² ≈ 0.0272 < 0.03015`）→ `false`（**境界の外側**） | D34 |
| 同上 | | 1 | `FromForward_AtTiltLimit_IsNotDegenerate` | 水平から `79.5°` → `true`、`80.5°` → `false`（**境界の内外を挟む**）。**`80.0°` ちょうどは assert しない** — `cos²(80°)` と閾値が同じ値になるため浮動小数の丸めで落ちうる（`02` §2.5.10 の注記） | D34 |
| 同上 | | 1 | `FromForward_NaNForward_IsDegenerate` | `float.NaN` を含む → `false`（例外を投げない） | D34 |
| 同上 | | 1 | `FromForward_Degenerate_ReturnsFallback` | `FromForward(up, 45f)` → `45f`（現在値を返す） | **D34** |
| 同上 | | 4 | `Normalize_FoldsIntoMinus180ExclusiveTo180Inclusive`（`[TestCase]`） | `370 → 10` / `-370 → -10` / `180 → 180` / `-180 → 180` | — |
| 同上 | | 3 | `DeltaDegrees_ReturnsShortestSignedDifference`（`[TestCase]`） | `(170, -170) → 20`（**-340 ではない**）/ `(-170, 170) → -20` / `(10, 10) → 0` | — |
| 同上 | | 2 | `IsSameYaw_UsesPointOneDegreeEpsilon`（`[TestCase]`） | `(0, 0.09) → true` / `(0, 0.11) → false` | **D36** |
| 同上 | | 1 | `AlignWorld_DoesNotChangeOrigin` | 適用後に `Frame.Origin` が**完全一致**（`1e-6`） | **D35 / I51** |
| 同上 | | 1 | `AlignWorld_DoesNotChangeAnyCell` | 3 個のブロック（`Y` が負を含む）で `Cell` が**要素ごとに完全一致** | **D35 / I51（最重要）** |
| 同上 | | 1 | `AlignWorld_KeepsCellCount` | `Blocks.Count` が不変（追加・削除をしない） | D35 |
| 同上 | | 1 | `AlignWorld_WritesNormalizedYaw` | `forward = (1,0,0)` → `YawDegrees == 90f` | D33 |
| 同上 | | 1 | `AlignWorld_AlreadyAligned_ReturnsFalse` | 既に `45f` で `forward` が 45° → `false` / `outcome == AlreadyAligned` / `YawDegrees == 45f`（**書かない**） | **D36 / I54** |
| 同上 | | 1 | `AlignWorld_WithinEpsilon_DoesNotWrite` | 既に `45f` で `forward` が `45.05°` → `YawDegrees == 45f`（**上書きしない**） | D36 / I54 |
| 同上 | | 1 | `AlignWorld_Degenerate_KeepsCurrentYaw` | `forward = up`、既に `45f` → `YawDegrees == 45f` / `outcome == DegenerateForward` | **D34** / I53 |
| 同上 | | 1 | `AlignWorld_NullWorld_DoesNotThrow` | `world == null` → `false` / `NoWorld`（例外を投げない） | — |
| 同上 | | 1 | `AlignWorld_AfterAlignment_RebaseStillWorks` | 軸合わせ → `GridRebase.RebaseWorld(world, newOrigin)` が**例外を投げない**（`RebaseCell` の yaw 前提が保たれる） | **D37 / I56** |
| 同上 | | 1 | `AlignWorld_ThenRebase_ThenAlign_AllSucceed` | 軸合わせ → 原点再設定 → 軸合わせ の 3 連続 | D37 |
| `GridLineRendererTests`（既存に追加） | EditMode | 1 | `GridLineRenderer_PolygonWithYawChange_RebuildsMesh` | 床ポリゴンを渡した状態で `Rebuild(frame, yaw: 30)` → `BuildCount` が **+1**、`transform.rotation.y == 30` | **D38 / I41** |
| 同上 | | 1 | `GridLineRenderer_RectangleWithYawChange_DoesNotRebuild` | **床ポリゴンなし**で `Rebuild(frame, yaw: 30)` → `BuildCount` が**変わらない**（矩形は Transform だけで正しい） | **D38 / I41** |
| 同上 | | 1 | `GridLineRenderer_SameYawTwice_PolygonDoesNotRebuild` | 同じポリゴン + 同じ yaw で 2 回 → `BuildCount` 不変（**再生成の暴走を防ぐ**） | D38 |
| `WorldRendererTests`（既存に追加） | EditMode | 1 | `Render_WithChangedYaw_MovesBlockTransforms` | `Render` 前後でブロックの `Transform.rotation.eulerAngles.y` が変わり、`position` が `CellCenterToWorld` と一致する | D35 |
| `ConfirmDialogTests`（既存に追加） | EditMode | 1 | `Dialog_AlignYaw_ShowsExecuteWithNoSecondary` | `Show(AlignYaw)` → `PrimaryLabel == "実行"` / `IsSecondaryVisible == false` / `MessageText` に「**回転して動きます**」を含む | **I57** |
| 同上 | | 1 | `AlignYaw_Cancel_DoesNotFireApproved` | `RequestAlignYaw` → `CancelConfirm` → `YawAlignApproved` が 0 回 | I57 |
| `ConfirmResponseMatrixTests`（既存を**書き換え**） | EditMode | — | `EnumCounts_MatchTheExpectedTable` | `ConfirmReason` を **4 → 5**、`ConfirmDecisionKind` を **7 → 8** に更新 | **I57** |
| 同上 | | 1 | `Planner_Resolve_CoversEveryReasonAndButton` に 1 行追加 | `AlignYaw` の行 = `[ApproveAlignYaw, None, Cancel]` | I57 |
| 同上 | | 1 | `Planner_NonSaveReasons_NeverUseSaveOrDiscard` の配列に `AlignYaw` を追加 | `SaveAndContinue` / `DiscardAndContinue` に落ちない | **I57（B-1 の再発防止）** |
| `OcclusionModeToggleTests`（既存を**書き換え**） | EditMode | — | `Panel_KeepsExistingElements` | 名前の配列に **`"YawAlignButton"` を追加**（既存 4 個 + 新 1 個 = 5 個） | — |

**追加合計（新規 + 変更）:** `GridYawTests` **32 件**（`[TestCase]` 展開後）/
`GridLineRendererTests` +3 / `WorldRendererTests` +1 / `ConfirmDialogTests` +2 /
`ConfirmResponseMatrixTests` 書き換え 1 + 追加 2 / `OcclusionModeToggleTests` 書き換え 1。

> **`GridYawTests` の件数は `[TestCase]` を展開した値。** `grep -c "\[Test\]"` では
> 12 前後にしかならない（§3.2 の注記と同じ罠）。**`unity command test list` で確認する。**

#### 3.7.2 既存テストへの影響 — `grep` で実測した全件

| ファイル | テスト | 実測（grep の結果） | 影響 | 対処 |
|---|---|---|---|---|
| `Tests/EditMode/GridSnapperTests.cs` L84–92 | `Snap_WithYaw90` | `YawDegrees = 90f` で `SnapMinCell` を検証。**「world −Z がローカル +X」というコメントで符号を固定している** | **なし**（`GridSnapper` は変えない） | **そのまま。** **このテストが符号の一次根拠**（`02` §2.5.1 の裏付け ①） |
| `Tests/EditMode/GridSnapperTests.cs` L96–109 | `Snap_OnGridLine_WithRotation_DoesNotFallBackOneCell` | `yaw ∈ {30,45,90,180,270}` で境界を検証 | **なし** | **そのまま** |
| `Tests/EditMode/GridSnapperTests.cs` L196–203 | `Frame_AtFeet_DropsY` | `AtFeet(head)` の `YawDegrees == 0` を assert（メッセージ「MVP は yaw 0 固定」） | **なし**（`AtFeet` の既定 `yawDegrees = 0f` は変えない） | **そのまま。** ただし**メッセージの「MVP は yaw 0 固定」が古くなる**ので「`AtFeet` の既定は 0」に直す（**assert は変えない**） |
| `Tests/EditMode/GridFrameHeightTests.cs` L45 | `AtFeetOnFloor_*` の `YawDegrees == 0` | 同上 | **なし** | 同上（**メッセージだけ**） |
| `Tests/EditMode/GridRebaseTests.cs` L203–216 | `Rebase_Throws_WhenYawDiffers`（**D14**） | `old.Yaw = 0` / `new.Yaw = 90` → `ArgumentException` | **なし（維持すべき契約）** | **そのまま。** **このテストを消さないこと**（`02` §2.5.9 / I56 の根拠） |
| `Tests/EditMode/GridRebaseTests.cs` L263–289 | `Rebase_ExactCellBoundary_WithFloatNoise_DoesNotShiftOneCell` | `yaw = 90` で `CellDelta` を検証。**符号の一次根拠 ②** | **なし** | **そのまま。** **このテストが「`Quaternion.Euler(0,yaw,0)` の回転方向」を `CellDelta` 側から固定している** |
| `Tests/EditMode/GridLineRendererTests.cs` L634–644 | `GridLineRenderer_SamePolygon_DoesNotRebuild` の**手順 2** | `moved = { Origin = (1.5,0,-2), YawDegrees = 30 }` → `BuildCount` が変わらないことを assert。**コメント「原点・yaw だけでは作り直さない」** | **あり（破壊的）** | **書き換え必須。** 手順 2 を **2 つに分割**する: ① **原点だけ**動かす → 作り直さない（`I41` の原点側を維持） ② **yaw を 30° に変える** → **+1 回作り直す**（`D38`）。**このテストは現状バグを固定している**（`02` §2.5.7） |
| `Tests/EditMode/GridLineRendererTests.cs` L409–439 | `GridLineRenderer_SetVisible_DoesNotRebuildMesh` | `Rebuild(frame)` を **yaw 0 → 45** で呼び、`BuildCount` 不変を assert | **なし**（床ポリゴンを渡していないので矩形経路 = 作り直さない） | **そのまま。** `D38` の「矩形では作り直さない」と整合 |
| `Tests/EditMode/GridLineRendererTests.cs` L467–491 | `GridLineRenderer_RebuildFollowsFrame` | `yaw = 30` で `transform.rotation.y == 30` を assert | **なし** | **そのまま** |
| `Tests/EditMode/WorldRendererTests.cs` L53–63 | `Plan_AppliesYawToRotation` | `yaw = 90` → `item.Rotation.eulerAngles.y == 90` | **なし**（`WorldRenderPlanner` は変えない） | **そのまま** |
| `Tests/EditMode/WorldRendererTests.cs` L371–397 | `RefreshFrame_WithSameFloor_DoesNotRebuildGridMesh` | `YawDegrees = 0f` 固定で `RefreshFrame` を 3 回 | **なし**（yaw を変えていない） | **そのまま** |
| `Tests/EditMode/DeleteHighlightTests.cs` L225–245 | `Resolve_FollowsFrame` | `yaw = 90` で `OutlineRotation == Quaternion.Euler(0,90,0)` | **なし** | **そのまま** |
| `Tests/EditMode/FloorRegionTests.cs` L304–320 | `yaw が回転したフレームでは 4 隅も回転` | `yaw = 45` で `ContainsCellFootprint` | **なし**（床判定の回転は既に正しい） | **そのまま** |
| `Tests/EditMode/WorldFileMapperTests.cs` L23 / L86 / L136 | fixture で `yawDegrees = 0f` を明示 | **0 だけ** | **なし** | **そのまま。** `yawDegrees != 0` の往復は `WorldRepositoryTests` 側の追加で固定する（下記） |
| `Tests/EditMode/WorldRepositoryTests.cs` L129 | `SaveAndLoad_RoundTrip` の `Assert.AreEqual(original.Frame.YawDegrees, loaded.Frame.YawDegrees)` | **yaw を既に比較している**（値は 0） | **なし** | **そのまま** |
| `Tests/EditMode/WorldSessionTests.cs` L255 | 指紋が `YawDegrees` を含む | `HashInt(hash, FloatToBits(world.Frame.YawDegrees))` | **なし** | **そのまま。** `I55`（yaw 変更で dirty）の根拠 |
| `Tests/EditMode/ConfirmResponseMatrixTests.cs` L72 / L78 | `EnumCounts_MatchTheExpectedTable` | `ConfirmReason == 4` / `ConfirmDecisionKind == 7` を assert | **あり（破壊的）** | **書き換え:** 5 / 8 に更新（`T26-3`/`T26-4` で 1 つずつ増える） |
| `Tests/EditMode/ConfirmDialogTests.cs` L97–107 | `Planner_Cancel_IsAlwaysCancel` | 理由の配列が **4 個を列挙** | **なし**（`AlignYaw` を足さなくても通る） | **追加推奨:** 配列に `AlignYaw` を足す（`Cancel` が返ることを明示） |
| `Tests/EditMode/OcclusionModeToggleTests.cs` L187–200 | `Panel_KeepsExistingElements` | ボタン名 4 個を列挙 | **なし**（既存 4 個は残る） | **書き換え推奨:** `"YawAlignButton"` を追加（レイアウト変更で既存を壊していないことの検証を強化） |
| `Tests/EditMode/PanelSlotPlannerTests.cs` L33–34 / L422 | `ToolWidth = 0.288f` / `ToolHeight = 0.312f` | **パネル寸法は変わらない**（480×520 のまま。ボタンを 1 個足すだけ） | **なし** | **そのまま** |
| `Tests/PlayMode/OriginResetFlowTests.cs` L113–117 | `Frame = new GridFrame { Origin = ..., YawDegrees = session.World.Frame.YawDegrees }` | **既存の yaw を引き継いでいる** | **なし**（yaw が 0 でも 45 でも動く） | **そのまま** |
| `Tests/PlayMode/SceneSmokeTests.cs` L664–695 | 既知の矩形で `YawDegrees = 0f` | グリッドのメッシュを検証 | **なし** | **そのまま** |

**結論: 破壊的に書き換えるのは 2 件だけ。**
① `GridLineRendererTests.GridLineRenderer_SamePolygon_DoesNotRebuild`（手順 2。**バグを固定している**）
② `ConfirmResponseMatrixTests.EnumCounts_MatchTheExpectedTable`（enum が 1 つ増える）
**あとは `AlignYaw` を配列や名前リストに足す「追加」だけで済む。**

#### 3.7.3 `grep` で確認した「触らなくてよい」事実

| 確認 | コマンド | 結果 |
|---|---|---|
| `YawDegrees` を**書いている**本番箇所 | `grep -rn "YawDegrees = " Runtime/` | **`GridFrame.cs`（`Default` / `AtFeet` / `AtFeetOnFloor` の初期化子）と `GridRebase.cs` L94（`oldFrame.YawDegrees` を保つ）の 2 ファイルだけ。** どちらも**変えない**（`GridYaw` が 3 つ目の書き込み口として加わる） |
| `YawDegrees` を**読んでいる**描画箇所 | `grep -rn "YawDegrees" Runtime/App/` | **`GridLineRenderer.cs` L239 / `OriginMarkerRenderer.cs` L75 / `WorldRenderPlanner.cs` L84 / `BlockViewPool.cs` L120 / `BlockPreviewVisual.cs` L318 / `DeleteHighlightPlanner.cs` L152 の 6 か所。** すべて `Quaternion.Euler(0, frame.YawDegrees, 0)` の形 → **自動追随。触らない** |
| `Quaternion.Euler(0, ∓Yaw, 0)` の変換 | `grep -n "Quaternion.Euler" Runtime/Core/Grid/GridFrame.cs` | **L105（`WorldToLocal` は `-YawDegrees`）/ L109（`LocalToWorld` は `+YawDegrees`）**。**触らない**（Phase 24 で初めて本番経路に乗る） |
| `yawDegrees` は保存形式にある | `grep -n "yawDegrees" Runtime/Core/Storage/` | **`WorldFileModel.cs` L40（`float yawDegrees`）/ `WorldFileMapper.cs` L96（書く）/ L203（読む）** → **`schemaVersion = 1` のまま。スキーマ変更不要**（`findings.md` §31.2 の実測どおり） |
| 指紋に yaw が入っている | `grep -n "YawDegrees" Runtime/Core/Session/WorldSession.cs` | **L255 の 1 か所のみ**（`HashInt(hash, FloatToBits(world.Frame.YawDegrees))`）→ **`NotifyWorldMutated` を呼べば dirty になる**（`I55`） |
| `GridRebase` は yaw を保つ | `grep -n "YawDegrees" Runtime/Core/Grid/GridRebase.cs` | **L19（`RebaseCell` の拒否）/ L22（`CellDelta` に渡す）/ L31（`Quaternion.Euler`）/ L94（`RebaseWorld` が旧値を保つ）** → **すべて変更不要**（`I56`） |
| `PanelPlacement.HorizontalForward` の閾値 | `grep -n "0.001f" Runtime/App/UI/PanelPlacement.cs` | **L63 のみ**（`forward.sqrMagnitude < 0.001f` ≒ 88°）。**`GridYaw` は別の値（80°）を使う**ので共有しない（`02` §2.5.3） |
| 「0 固定」と書いている箇所 | `grep -rn "0 固定" Runtime/` | **`GridFrame.cs` L11 / L70 の 2 か所だけ**（XML doc）→ **doc コメントを直す。コードは変えない** |

> **`grep -rn "YawDegrees = 0f" Runtime/` が 0 件になることを完了条件に入れない。**
> `GridFrame.Default` の初期化子は `YawDegrees = 0f` を持つ（正しい）。**「書いている箇所」の
> 一覧が上の表のとおりであることが正しい状態**。

### 3.3 PlayMode テスト一覧（実測: **27 件 / 5 クラス**）

`MROCKS.Tests.PlayMode` に置く。`SampleScene` をロードして数フレーム回す。

| クラス | 件数 | テスト |
|---|---|---|
| `SceneSmokeTests` | **13** | `Scene_Loads_WithoutExceptions` / `RigRef_OvrCameraRig_IsNotNull` / `QuestRigAutoWiring_RepairsNullRigRef` / `AppState_StartsAt_StartupMenu` / `StartupPanel_IsInFrontOfCamera` / `OcclusionProvider_Enable_DoesNotThrow` / `ConfirmDialog_IsHidden_AtStartup` / `PlatformImplementations_AreResolved` / `EnvironmentDepthManager_RemoveHands_IsFalse` / `Scene_DoesNotUse_AROcclusionManager` / `Palette_HasPlacementModeToggle_DefaultingToPlace` / `PaletteMode_IsApplied_ToPlacementController` / **`GridRoot_Mesh_IsFloorOnlyAndTwentyMetersWide`** |
| `BlockRenderPlayModeTests` | **5** | **`PlacedBlock_HasMaterialWithNewShaderAndColor`**（自前シェーダ + 色）/ **`ZeroAlphaBlock_HasOutlineMaterial`**（0% は輪郭）/ **`EnvironmentDepthManager_OcclusionShadersMode_IsSoft`** / **`OcclusionEnabled_IsZero_WhenDepthUnavailable`** / **`OcclusionProvider_KeepsOcclusionDisabled_WithoutDepth`** |
| `PlacementPlayModeTests` | **4** | `Placement_AddsOneBlock` / `Placement_ConsumesTriggerOnce` / `Placement_OverUi_DoesNotPlace` / `InputDisabled_SuppressesTrigger` |
| `OriginResetFlowTests` | **3** | `ResetOrigin_ViaDialog_Approve_MovesBlocksOnce` / `ResetOrigin_ViaDialog_Cancel_DoesNotMoveBlocks` / `LeavingWorldEditing_ClearsSession_AndUnsubscribes` |
| `DiscardAutosaveFlowTests` | **2** | `DiscardViaDialog_DeletesAutosave` / `Discard_DoesNotDeleteOtherWorldsAutosave` |

**合計: 13+5+4+3+2 = 27 件 / 5 クラス。**

#### 3.3.1 Phase 24（T26）で追加する PlayMode テスト — 新規 `YawAlignFlowTests`

**新規クラス `YawAlignFlowTests`（`Tests/PlayMode/`、5 件）。** `OriginResetFlowTests` と同じ組み立て
（実シーンの `AppRoot` を叩く）を踏襲する。**`AppRoot` の内部メソッドは private なので、
`InvokeOriginResetApprovedForTest` と同じ「internal の口」を使うか、UI 経由（ボタン押下）で通す。**

| # | ケース名 | 何を固定するか |
|---|---|---|
| Y1 | `YawAlign_ViaButton_EmptyWorld_AppliesWithoutDialog` | ブロック 0 個でボタン押下 → **確認ダイアログが出ない**（`_stateMachine.IsConfirming == false`）まま `YawDegrees` が変わる（`02` §2.5.8 の空ワールド特例） |
| Y2 | `YawAlign_ViaDialog_Approve_RotatesBlocksWithoutChangingCells` | ブロック 1 個以上 → ダイアログ → `InvokePrimary()` → **`Cell` が完全一致**・`Origin` 一致・`YawDegrees` だけ変化・`IsDirty == true`（設計の中核。I51 / I55） |
| Y3 | `YawAlign_ViaDialog_Cancel_DoesNotChangeYaw` | キャンセル → `YawDegrees` / `Cell` / `Origin` すべて不変・`IsDirty` も不変 |
| Y4 | `YawAlign_LookingStraightUp_KeepsYawAndShowsToast` | 目を真上に向けて承認 → `YawDegrees` 不変・`IsDirty` 不変（`DegenerateForward`。I53） |
| Y5 | `YawAlign_ThenOriginReset_BothSucceed` | 軸合わせ → 原点再設定 → 軸合わせ の 3 連続が**例外を投げずに**通る（`RebaseCell` の yaw 前提が保たれる。I56 / D37） |

> **Y2 が最重要。** 「セル座標を保持する」というユーザー決定が**実装で守られているか**を、
> データの完全一致で固定する。`YawDegrees` が変わったことだけを見るテストでは不十分
> （`GridRebase` を誤って通してしまっても `YawDegrees` は変わる）。

**レイの直接注入（テスト容易性の設計要件）:** `IsdkBlockRaySource` は `RayInteractor` を参照するが、テストでは
`RayInteractor` を無効化して `IBlockRaySource` のフェイクに差し替えられる必要がある。
→ **`BlockRayRouter` を `MonoBehaviour[]`（実行時に `IBlockRaySource` へキャスト）で受ける**設計にした
（`BlockRayRouter.SetSources`）。シーンでは `IsdkBlockRaySource` を配列に入れる。

> **この設計の代償:** `RayInteractor` → `ISelector` → `IsdkBlockRaySource` の**実配線は PlayMode で通っていない**
> （`03` IU3）。`IsdkBlockRaySourceTests` はフェイクの `ISelector` を注入して購読とトリガー消費だけを固定する。
> **実機での手動確認は完了している。**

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
| **M14**（Phase 24） | **「Z 軸を正面に」で Z 軸が向いている方向へ合う** | 実機 / Simulator で 45° 向いてボタン → `capture game_view` + ログ | グリッドの主線が体の正面方向に揃い、ログの `yaw` が約 45°。**ブロックは回転して動くが重ならない** | **未（実装後）** |
| **M15**（Phase 24） | **空ワールドでは確認なしで適用、ブロックがあれば確認が出る** | `capture game_view` | 0 個 → 即適用 / 1 個以上 → `AlignYaw` ダイアログ | **未（実装後）** |
| **M16**（Phase 24） | **床が検出されている状態で yaw を変えてもグリッドが床からずれない** | 実機（MRUK の床あり） | クリップ形状が新しい向きで作り直される（`02` §2.5.7） | **未（実装後・実機必須）** |
| **M17**（Phase 24） | **真上を向いて押しても yaw が変わらない** | Simulator で上を向いてボタン | トースト「水平方向を向いてから押してください」/ `yaw` 不変 | **未（実装後）** |
| **M18**（Phase 24） | **軸合わせ → 保存 → 再起動 → 読込で同じ向き** | `ls` + `console get` | `yawDegrees` が往復し、グリッドの向きが一致 | **未（実装後）** |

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
| **P25** | **`Resources/` の外にシェーダを置く / `m_AlwaysIncludedShaders` から外す** | プレイヤービルドから除外され、`Shader.Find` が実機で `null` を返す。`new Material(null)` の例外が `WorldRenderer.Render` を中断して**ブロックが 1 個も描かれない**（`findings.md` §22）。**エディタでは再現しない** |
| **P26** | `BlockMaterials.Create` で `new Material(shader)` を `shader == null` チェック前に呼ぶ | `ArgumentNullException`。**必ず `null` を返す**（呼び出し側は描画をスキップする） |
| **P27** | `GridLineRenderer.Rebuild` を `try/catch` で囲まずに `WorldRenderer.Render` から呼ぶ | グリッドの失敗がブロック描画を巻き添えにする。`ApplyFrameDecorations` で隔離する |
| **P28** | `MaterialPropertyBlock` でブロックの色を設定する | SRP Batcher 有効時（`useScriptableRenderPipelineBatching == true`）は `UnityPerMaterial` の上書きが**無効**。全ブロックが白になる。`BlockMaterialCache` を使う |
| **P29** | **`USE_SCENE` 権限を要求しない** | 実機で `granted=false` のままだと `EnvironmentDepthManager.OnEnable` が `SetDepthEnabled` を呼ばず、**深度が永遠に届かない**（`findings.md` §26）。`ScenePermissionGate` 経由で `OVRPermissionsRequester.Request` する |
| **P30** | 深度待ちをタイムアウトで `Mode = Off` にする | 深度は後から届く（権限許可後など）。`Mode` は**要求値を保持し続ける**。`DepthWaitScheduler` は警告を 1 回出すだけ |
| **P31** | `HandVisual.ForceOffVisibility` だけに頼る | 面倒を見るのは 1 つの `SkinnedMeshRenderer` だけで、どちらかは `#if ISDK_OPENXR_HAND` で切り替わる。**両方を明示的に `enabled = false`** する |
| **P32** | 削除モードのポインタ（球）に `MROCKS/PreviewGlow`（`Cull Front`）を使う | 手前半球が捨てられ、対象ブロックの内側に隠れて見えなくなる。ポインタは `MROCKS/Unlit`（`Cull Off`） |
| **P33** | `ToolPanelView.SetOcclusionMode` で `Toggle.isOn = value` を代入する | `onValueChanged` が発火して `OcclusionModeChanged` → `AppRoot.SetOcclusionMode` が再入する。**`SetIsOnWithoutNotify` を使う** |
| **P34** | `GridSpec.CellSizeMeters` と `DisplayLineStepMeters` を混同する | 前者は配置の刻み（0.5m）、後者は目安の線の間隔（0.25m）。混同すると 0.25m のブロックを作ってしまう |
| **P35** | `grep -c "\[Test\]"` の数字をテスト件数として書く | `[TestCase]` を 15 個使っているので **462** になる。実件数は **477**。`unity command test list --mode editor` で確認する |
| **P36** | **`MRUK.IsSupported` を使う** | **このバージョン（`com.meta.xr.mrutilitykit@26f06c35cd18`）に存在しない**（`grep` で 0 件）。`MRUK.Instance != null` で代用する（`01` §5.8.3） |
| **P37** | **`MRUKRoom.FloorAnchor` を使う** | `[Obsolete]`（`FloorAnchors` のリストに置き換わった）。`FloorAnchors` を使う。複数床がある場合に備えて「足元を含む床」を選ぶ（`01` §5.8.3） |
| **P38** | **`MRUKRoom.GetRoomOutline()` を床の輪郭として使う** | **複数床のとき空リストを返す**（`MRUKRoom.cs` L895–900）。また天井の輪郭も混ざり得る。**床そのものは `FloorAnchors[i].PlaneBoundary2D`** |
| **P39** | **`MRUK` の room / anchor を削除・変更する** | 公式ドキュメントの禁止事項（`unity-mr-utility-kit-manage-scene-data`「never delete or modify MRUK room, anchor, or trackables」）。**読むだけ**にする（`01` §5.8） |
| **P40** | **`MRUK.EnableWorldLock` を既定 `true` のまま放置する** | `TrackingSpace` が毎フレーム動き、`GridFrame.Origin`（= `CenterEyeAnchor` 由来）が保存時の現実の点とずれる。**`Start` で `false` に書く**（`01` §5.8.5） |
| **P41** | **`MRUK.prefab` の値を書き換える** | `Library/PackageCache/` 配下は読み取り専用。ビルドごとに戻る。**`MrukFloorSurfaceProvider.Start` で実行時に書く** |
| **P42** | **グリッドのメッシュを原点再設定で作り直す** | 原点・yaw は Transform が表現する（§`03` §1.6.5.1 の既存前提）。**作り直すのは「床ポリゴンの指紋が変わったとき」だけ**（I41）。ワールド座標で指紋を取る（ローカルで取ると原点再設定で変わって無駄に作り直す） |
| **P43** | **`PanelView.WorldWidthMeters` を `SetCanvasSize` の前に読む** | `CanvasRoot.sizeDelta` が 0 で視角 0° になり、重なり判定が常に「重ならない」になる。**`SetVisible(true)` → `EnsureBuilt` → `SetCanvasSize` の後に呼ぶ**（IU16） |
| **P44** | **`PanelPlacement.PlaceInFront` のシグネチャを変える** | `PanelPlacementTests` 13 件と `PanelView.PlaceInFront` / `UIFollow.PlaceNow` の呼び出しが全部壊れる。**重なり回避は別の関数（`PanelSlotPlanner`）として足す** |
| **P45**（Phase 23） | **`GridFrame.Origin.y` に `0f` をハードコードする / `AtFeet` を本番で使う** | **「検出した床の高さ」が失われ、ブロックが沈む / 浮く**（`findings.md` §30）。**本番は `AtFeetOnFloor(head, floorService.Floor.HeightMeters)`。`AtFeet` は tracking space の床（テスト用）** |
| **P46**（Phase 23） | **`GridRebase.RebaseWorld` で `newOrigin.y` を `0` に落とす** | 階段を上って原点を再設定しても原点の高さが変わらず、**新しい場所の床と合わない**。`Origin.y` は**受け取った値をそのまま使う**（非有限値だけ旧値へ落とす） |
| **P47**（Phase 23） | **`FloorRegion.HeightMeters` を配置・描画の基準に使う** | 床は**検出のたびに変わり得る**（`RoomUpdatedEvent`）。配置のたびに読むと**セッション中にワールド全体が上下する**。**基準は `GridFrame.Origin.y` だけ**（I46 / §`02` §2.1.2 (g)） |
| **P48**（Phase 23） | **`GridSnapper.SnapMinCell` に `FloorRegion` を渡すようシグネチャを変える** | `floor == null` で呼ぶ既存テスト 24 件（`BlockPlacementTests`）の意味が変わる。**`clampToFloor` の基準は `frame.Origin.y`（フレームローカル y=0）で足りる**（§`02` §2.2） |


---

## 6. 完了定義（Definition of Done）

| 条件 | 検証 | 状態 |
|---|---|---|
| `unity command test run --mode editor` が exit 0 | **477 件**（Phase 23 の +15 で **492 件**の見込み） | **達成**（Phase 23 は実装前） |
| `unity command test run --mode playmode --async-tests` + `test status` が exit 0 | **27 件**（Phase 23 の +1 で **28 件**の見込み） | **達成**（Phase 23 は実装前） |

| Play Mode で `console get --level error` が空 | M1 | **既知の Depth 警告 2 件のみ**（設計上の正常系。`03` §4.4） |
| `unity command build run --profile-name "Meta Quest" --confirm` が `Succeeded` | M10 | **達成** |
| `docs/` の 6 ファイルが実装と矛盾しない | レビュー | **達成**（Phase 8 + Phase 10〜15 の反映） |
| `docs/00-index.md` §5 の課題が「解消」または「意図的な未対応」として更新済み | レビュー | **達成**（Q1 / Q2 / Q6 / Q7 / Q9 / N9 / H2 / H4 / H8 を解決済みに） |
| `code-reviewer` の Blocking 指摘が 0 | T12 | **達成**（Approve with fixes） |
| **Phase 17 の設計（T20〜T24）が `docs/` に反映されている** | レビュー | **達成**（本作業） |
| **`IFloorSurfaceProvider` が `Platform.Abstractions` にあり、`App` の asmdef が `meta.xr.mrutilitykit` を参照していない** | `grep`（`*.asmdef`） | **設計で確定**（`01` §2.2 / §5.8） |
| **`PlacementTargetKind.Air` を生成するコードが `Runtime/` に 0 件** | `grep` | **T22 の完了条件**（未実装） |
| **`PanelPlacementTests` の 13 件が無変更で通る** | `test run` | **T23 の完了条件**（未実装） |
| **実機（Meta Quest 3）で動作する** | 手動 | **達成**（`USE_SCENE` 許可後に SOFT 遮蔽が動作。ブロック描画 / グリッド / 削除ハイライト / CG の手の非表示を確認） |
| **Phase 23（T25）: 新規ワールドの `GridFrame.Origin.y` が検出した床の高さになる** | `script eval` / PlayMode `Frame_OriginY_MatchesDetectedFloorHeight` | **設計で確定**（実装は Phase 24） |
| **Phase 23（T25）: `grep -rn "\.x, 0f, .*\.z" Runtime/` が 4 か所になる** | `grep` | **設計で確定。** 実測 5 か所のうち **`GridRebase`（L69）と `AppRoot`（L1239）から `0f` が消える**。残るのは ① `GridFrame.AtFeet`（L29。tracking space の床を返す関数として正しい）② `FloorSurfaceService.FeetPosition`（L324。**フォールバック床の XZ** を作る用途）③ `MrukFloorSurfaceProvider.FeetPosition`（L446。同じ） |


| `master` へマージしていない | `git log` | **達成**（`ai-master` にマージ済み） |

### 6.1 未達（意図的に残す）

| 項目 | 理由 | 追跡先 |
|---|---|---|
| **`MROCKS.Editor` の C#（0 ファイル）** | asmdef のみ。設計時の「検証メニュー・シーン診断」は未実装。シーン整合性は EditMode / PlayMode のテストが担う | `01` §2.4 |
| 日本語フォントの**他言語端末**での描画 | OS フォント依存（実機の日本語表示は確認済み） | `01` §10 H1 |
| 半透明ブロックの**詳細な**描画順 | 実機で SOFT 遮蔽つきの描画は確認済み。α < 1 の前後関係の網羅は未検証 | `01` §10 H3 |
| `Canvas.worldCamera` の `LateUpdate` 補正の実機安定性 | 目視で問題は出ていないが、フレーム順の競合は未検証 | `01` §10 H5 |
| フォーカス往復時に配置が復活しないこと | `PlacementGate` で論理的に防いでいるが、実機のイベント順は未検証 | `01` §10 H6 |
| `OpenXR Package Settings.asset` の `m_enabled` を読むテスト | 未実装 | `01` §5.4 |
| `RayInteractor` → `ISelector` の実配線を PlayMode で通す | フェイク注入で代替中（**実機の手動確認は完了**） | `03` IU3 |
| `com.oculus.vrshell` の「MR ホームワールドでない」判定 | アプリ側の遮蔽は動く。シェル側深度レイヤの扱いは未調査 | `findings.md` §26 / `00-index.md` N15 |
| **Phase 17 の設計（T20〜T24）の実装** | 設計のみ完了。実装は Phase 18 / 19 | `task_plan.md` Phase 18〜20 |
| **床検出の実機検証（H9〜H11）** | Simulator は Prefab のサンプル部屋に落ちる。実機の Space Setup が返す輪郭でしか判定できない | `01` §10 H9〜H11 |
