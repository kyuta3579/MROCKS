# 04 — 実装計画 / テスト戦略 / `unity` CLI コマンド集

---

## 1. 前提と守るべき制約

| 制約 | 出所 |
|---|---|
| ブランチは `ai-master` とそこから切ったもののみ。`master` へマージしない | ユーザー明示 |
| Unity プロジェクトは `MROCKS/`。編集は `unity` CLI を積極的に使う | ユーザー明示 / `AGENTS.md` |
| 実機確認はしない。**Meta XR Simulator** を使う（ただし depth は供給されない） | ユーザー明示 / W5 |
| XRI 型は使わない。`Oculus.Interaction.*` を使う | `AGENTS.md` |
| `com.unity.xr.hands` / `arfoundation` / `compositionlayers` / `test-framework` を manifest に直接足さない | `AGENTS.md` |
| オクルージョンはプラットフォーム別、インタラクションは共通。CG 手での遮蔽は禁止 | `wants.md` / `AGENTS.md` |
| `Assets/Plugins/Android/AndroidManifest.xml` は手で書き換えない | `AGENTS.md` |
| SDK 自動生成アセット（`Assets/Resources/MetaXRAcoustic*.asset` 等）を消さない | `AGENTS.md` |

**設計担当からの申し送り:** 本計画は `docs/00-index.md` §5 の課題（特に Q1 原点再設定のセマンティクス、Q2 削除機能、Q7 自動保存、Q9 「右手位置」の解釈）に暫定回答を与えて進める。実装開始前にユーザーの合意が得られていることが望ましい。合意が得られない項目は `TODO(要確認)` をコードに残さず、`docs/00-index.md` を更新してから実装する。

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
| T3-2 | `WorldData` ↔ `WorldFileModel` の変換 | `Core/Storage/WorldFileMapper.cs` | D7 |
| T3-3 | `WorldMigration.Migrate`（v1 のみ） | `Core/Storage/WorldMigration.cs` | D9 |
| T3-4 | `WorldRepository`（List / Load / Save / SaveAutosave / Delete） | `Core/Storage/WorldRepository.cs` | D10, D15 |
| T3-5 | 原子的書き込み（`File.Replace` + フォールバック） | `WorldRepository` 内 | 失敗時に旧ファイルが残る |
| T3-6 | `IWorldClock` と テスト用実装 | `Platform.Abstractions/IWorldClock.cs` | — |

**テスト用の `persistentDataPath`:** `Path.Combine(Path.GetTempPath(), "mrocks-tests", Guid.NewGuid().ToString("N"))`。`[TearDown]` で削除。

**完了条件:** JSON 往復テストが通り、生成された実ファイルを目視で確認できる（§`02` §3.3 の例と同じ構造）。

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
| T5-1 | `IOcclusionProvider` / `OcclusionMode` / `IAppLifecycleSource` / `IPlatformInfo` / `IWorldClock` | `Platform.Abstractions/` | — |
| T5-2 | `EnvironmentDepthOcclusionProvider` | `Platform.Quest/Occlusion/` | I7, I8（フェイクで） |
| T5-3 | `QuestAppLifecycleSource`（`OVRManager` の static イベントを購読） | `Platform.Quest/Lifecycle/` | — |
| T5-4 | `QuestRigAutoWiring` | `Platform.Quest/Rig/` | T0-2 の再発防止 |
| T5-5 | `QuestPlatformInfo` / `QuestAppLifecycleSource` | `Platform.Quest/` | — |
| T5-6 | `IOcclusionProvider` の契約テスト用フェイク | `Tests/EditMode/Fakes/` | I7, I8 |

**`EnvironmentDepthOcclusionProvider` の単体テスト方針:** `EnvironmentDepthManager` は `MonoBehaviour` で `IsSupported` が static なので、EditMode から直接叩くと環境依存になる。**`IOcclusionProvider` の契約テストはフェイク実装に対して行い、Quest 実装は PlayMode のスモークテスト（例外が出ないこと）に留める。**

**完了条件:** `TryEnable` が Simulator で `false` を返し、`console get --level error` が空。

---

### T6 — 入力抽象と配置（2.5 日）

**依存:** T2, T4

| # | タスク | ファイル | テスト |
|---|---|---|---|
| T6-1 | `IBlockRaySource` | `Core/Contracts/IBlockRaySource.cs` | — |
| T6-2 | `ISelector` の API 確認（`WhenSelected` のシグネチャ） | 調査ログ | — |
| T6-3 | `IsdkBlockRaySource` | `App/Interaction/` | I1, I2, I6 |
| T6-4 | `BlockRayRouter` | `App/Interaction/` | I3, I4 |
| T6-5 | `BlockPlacementController` | `App/Interaction/` | — |
| T6-6 | `BlockPreviewVisual`（持ち手プレビュー + 配置プレビューの 2 段階。`03` §1.7） | `App/Interaction/` | — |
| T6-7 | シーンに `IsdkBlockRaySource` × 2（右手コントローラー / 右手ハンド）を配置し、`RayInteractor` と `ISelector` を配線 | シーン | Play Mode で配置できる |
| T6-8 | 配置用レイヤ（`MrocksBlock` / `MrocksPreview`）を `TagManager.asset` に追加 | 設定 | — |

**配線の実体（`OVRComprehensiveInteractionRig` 配下を探す）:**

```bash
# 右手コントローラーの RayInteractor を探す
unity command gameobject find --name "ControllerRayInteractor"
unity command gameobject find --name "HandRayInteractor"
unity command gameobject find --name "Selector"
```

`HandRayInteractor` / `ControllerRayInteractor` の GameObject 名で見つけ、`GetComponent<RayInteractor>()` でコンポーネントを取得する。**型名で `find --type HandRayInteractor` は使わない**（型が存在しない）。

**完了条件:** Simulator で右手レイがグリッド上に出て、トリガーでブロックが 1 個増える（ログで確認）。

---

### T7 — 表示（ブロック / グリッド）（2 日）

**依存:** T6

| # | タスク | ファイル |
|---|---|---|
| T7-1 | `BlockViewPool`（1m Cube プレハブのプール） | `App/World/` |
| T7-2 | `WorldRenderer`（`WorldData` → シーン構築、`02` §6） | `App/World/` |
| T7-3 | `GridLineRenderer`（0.5m 線、XYZ、ON/OFF） | `App/World/` |
| T7-4 | ブロック用マテリアル（`EnvironmentDepth/OcclusionLit`）と色適用 | `Materials/` |
| T7-5 | 原点マーカー（床の十字） | `App/World/` |

**グリッド線の仕様（`wants.md`「0.5m 刻みの線を、xyzそれぞれで表示」）:**

`GridSpec` の値（X/Z: ±10 セル = ±5.0m、Y: 0..6 セル = 0..3.0m）に従い、**描画する面を 3 枚に限定**する。全空間に格子を張ると線が数百本になり、Quest 3 のモバイル GPU では無駄。

| 面 | 位置 | 線の内容 | 本数 |
|---|---|---|---|
| 床グリッド | `Y = 0` 平面 | **X 軸方向**の線: `Z = -5.0..+5.0` を 0.5m 刻み（21 本）<br>**Z 軸方向**の線: `X = -5.0..+5.0` を 0.5m 刻み（21 本） | 42 |
| 縦面 1 | `Z = 0` 平面 | **X 軸方向**の線: `Y = 0..3.0` を 0.5m 刻み（7 本）<br>**Y 軸方向**の線: `X = -5.0..+5.0` を 0.5m 刻み（21 本） | 28 |
| 縦面 2 | `X = 0` 平面 | **Z 軸方向**の線: `Y = 0..3.0` を 0.5m 刻み（7 本）<br>**Y 軸方向**の線: `Z = -5.0..+5.0` を 0.5m 刻み（21 本） | 28 |

これで **X / Y / Z の 3 軸すべての方向の線**が表示され、`wants.md` の「xyzそれぞれで表示」を満たす。合計 98 本。`LineRenderer` を 98 個置かず、**1 メッシュに全線を結合**して 1 ドローコールで描く（`MeshFilter` + `MeshRenderer`、`MeshTopology.Lines`）。

- 線の太さは `MeshTopology.Lines` では 1px 固定（プラットフォーム依存）。視認性が不足する場合は細い板ポリゴン（幅 0.005m）に切り替える。**この判断は実機で行う**（Simulator では見え方が違う）。
- マテリアルは URP Unlit（遮蔽なし）。`_Color` は `#FFFFFF` α 0.25。
- ON/OFF は `GridLineRenderer.gameObject.SetActive(bool)` で行う（メッシュ再生成しない）。

**完了条件:** グリッドの ON/OFF が UI から切り替わり、OFF で描画負荷が下がる（`diagnostics get_performance`）。

---

### T8 — UI（3 日）

**依存:** T4, T7

| # | タスク | ファイル |
|---|---|---|
| T8-1 | `MrocksPanel.prefab`（`EmptyUIBackplateWithCanvas` の複製 + Canvas サイズ変更） | `UI/` |
| T8-2 | `StartupPanelView` + ワールド一覧 ScrollRect | `App/UI/` |
| T8-3 | `BlockPalettePanelView`（9 色 + サイズ 3 軸 + 透明度） | `App/UI/` |
| T8-4 | `ToolPanelView`（グリッド / 原点 / 保存 / 離脱 / 終了） | `App/UI/` |
| T8-5 | `ConfirmDialogView` | `App/UI/` |
| T8-6 | `StatusBannerView` | `App/UI/` |
| T8-7 | `PanelPlacement` | `App/UI/` |
| T8-8 | `UIContainer` の `_throwWhenUnselected` を `0` に変更 | シーン |

**UI の実装方針:** uGUI（`Canvas` + `Button` + `Toggle` + `Slider`）を使う。**UI Toolkit は使わない**（`PointableCanvas` が uGUI 前提）。TMP テキストを使う場合は `Assets/TextMesh Pro` の essentials がインポート済みか確認（未インポートなら TMP のポップアップが出るが、`com.unity.ugui` 2.6 に TMP が統合されているので通常は不要）。

**完了条件:** Simulator で全パネルが表示され、Ray と Poke の両方でボタンが押せる。

---

### T9 — ライフサイクル / 未保存警告（1.5 日）

**依存:** T3, T4, T8

| # | タスク | ファイル | テスト |
|---|---|---|---|
| T9-1 | `UnsavedChangesWatcher` | `App/Lifecycle/` | I11, I12 |
| T9-2 | `InputFocusGate`（`IAppLifecycleSource` 経由。Quest 実装は `Platform.Quest`） | `App/Lifecycle/` | I6 |
| T9-3 | 復旧ファイルの検出と通知（`AppRoot` 起動時） | `App/Bootstrap/` | — |
| T9-4 | `Confirming` 中の入力停止 | `App/State/` | I13 |

**完了条件:** Play Mode で「配置 → 離脱」するとダイアログが出る。`Application.persistentDataPath` に autosave が生成される。

---

### T10 — 配線と統合（1.5 日）

**依存:** T5–T9

| # | タスク |
|---|---|
| T10-1 | `MrocksRoot` 配下にすべてのコンポーネントを配置 |
| T10-2 | `PlatformServices` に `EnvironmentDepthOcclusionProvider` と `QuestAppLifecycleSource` を参照させる（`AppRoot` は interface のみ保持） |
| T10-3 | `ExecutionOrder` を `01` §8 のとおり設定 |
| T10-4 | シーンを `SampleScene` に保存 |
| T10-5 | ビルドプロファイル `Meta Quest` でビルドが通ることを確認 |

```bash
unity command build run --profile-name "Meta Quest" --confirm
unity command build status
```

**完了条件:** `Build completed with a result of 'Succeeded'`。

---

### T11 — テスト仕上げ（1.5 日）

**依存:** T2–T10

| # | タスク |
|---|---|
| T11-1 | EditMode の全テストを通す |
| T11-2 | PlayMode のスモークテストを通す |
| T11-3 | `console get --level error` が空 |
| T11-4 | `capture game_view` でスクリーンショットを取得し、目視確認 |

---

### T12 — レビューと片付け（1 日）

| # | タスク |
|---|---|
| T12-1 | `code-reviewer` にレビューを依頼 |
| T12-2 | Blocking 指摘を解消 |
| T12-3 | `docs/00-index.md` §5 の課題を更新（実装で判明したことを反映） |
| T12-4 | `pwf_check` で全フェーズ完了を確認 |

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

### 3.2 EditMode テスト一覧（クラスと代表テスト名）

`MROCKS.Tests.EditMode` に置く。カテゴリ `Spec` / `Grid` / `Storage` / `State` / `Platform`。

#### `BlockSpecTests`（カテゴリ `Spec`）

| テスト名 | 検証 |
|---|---|
| `CellSize_Is_0_5m` | D1 |
| `MinCells_Is_1_And_MaxCells_Is_6` | D2 |
| `ColorCount_Matches_Enum_Length` | D3 |
| `IsValidEdgeMeters_Accepts_Only_Six_Values` | 0.5/1.0/1.5/2.0/2.5/3.0 が true、0.25/3.5/0 が false |

#### `BlockDataTests`（`Spec`）

| テスト名 | 検証 |
|---|---|
| `Size_Zero_Is_Invalid` | D5 |
| `Size_Seven_Is_Invalid` | D5 |
| `Alpha_Negative_Is_Invalid` | D4 |
| `Alpha_101_Is_Invalid` | D4 |
| `Cell_NegativeY_Is_Invalid` | D6 |
| `UndefinedColor_Is_Invalid` | D8 |

#### `GridSnapperTests`（カテゴリ `Grid`）

| テスト名 | 入力 → 期待 |
|---|---|
| `Snap_Example1` | hit `(1.26, 0.44, -0.72)` → `(2, 0, -2)` |
| `Snap_ClampsBelowFloor` | hit `(0.30, -0.20, 0.10)`, clamp=true → `(0, 0, 0)` |
| `Snap_DoesNotClampBelowFloor_WhenDisabled` | 同, clamp=false → `(0, -1, 0)` |
| `Snap_NegativeValues_RoundTowardNegativeInfinity` | hit `(-0.55, 0, 0)` → `(-2, 0, 0)`（`-1` ではない） |
| `Snap_ExactlyOnBoundary` | hit `(0.5, 0, 0)` → `(1, 0, 0)` |
| `Snap_WithNonZeroOrigin` | origin `(10, 0, 0)`, hit `(10.3, 0, 0)` → `(0, 0, 0)` |
| `Snap_WithYaw90` | yaw=90, origin 0, hit `(0, 0, -1.1)` → `(2, 0, 0)`（回転が効く） |

#### `GridRebaseTests`（カテゴリ `Grid`）

| テスト名 | 入力 → 期待 |
|---|---|
| `Rebase_Example3_UniformDelta` | 例 3: delta `(-1,0,0)`, A/B の間隔 1.00m 維持 |
| `Rebase_Example4_HalfCellBoundary` | 例 4: delta `(0,0,0)` |
| `Rebase_Example5_NoVerticalChange` | 例 5: delta `(0,0,0)` |
| `Rebase_Delta_IsIndependentOfCell` | D11: cell `(0,0,0)` と `(100,0,-50)` で同じ delta |
| `Rebase_PreservesPairwiseDistance` | D12 |
| `Rebase_DoesNotChangeCellY` | D13 |
| `Rebase_Throws_WhenYawDiffers` | D14 |
| `Rebase_Rounding_IsFloorPlusHalf_NotBankers` | `d/c = -1.5` → delta `-1`（`Mathf.Round` なら `-2`） |

#### `WorldRepositoryTests`（カテゴリ `Storage`）

| テスト名 | 検証 |
|---|---|
| `SaveAndLoad_RoundTrip` | D7 |
| `Save_Writes_PrettyJson_WithSchemaVersion1` | 生成ファイルを文字列で検査 |
| `Save_IsAtomic_OldFileSurvivesFailure` | 書込先をロックして失敗させる |
| `Load_NotFound_ReturnsNotFound` | — |
| `Load_BrokenJson_ReturnsCorrupt_AndQuarantines` | D10 |
| `Load_UnsupportedVersion_ReturnsUnsupported_WithoutQuarantine` | D9 |
| `Load_SkipsInvalidBlock_ButKeepsOthers` | `02` §6 |
| `Load_Rejects_MoreThan20000Blocks` | — |
| `SaveAutosave_DoesNotTouchWorldsDirectory` | — |
| `Save_Twice_ProducesIdenticalContent` | D15 |
| `OriginMm_RoundTrip_IsExact` | ミリメートル整数の厳密性 |

#### `AppStateMachineTests`（カテゴリ `State`）

`01-architecture.md` §3.2 の遷移表を 1 行 1 テストで。

| テスト名 |
|---|
| `Boot_To_StartupMenu_WhenInitialized` |
| `NewWorld_GoesTo_WorldEditing_NotDirty` |
| `LoadWorld_GoesTo_WorldLoading` |
| `LoadFinished_Failure_ReturnsTo_StartupMenu` |
| `Leave_WhenClean_GoesTo_StartupMenu_WithoutDialog` |
| `Leave_WhenDirty_OpensConfirmDialog` |
| `Quit_WhenDirty_OpensConfirmDialog` |
| `Confirm_SaveAndContinue_SavesThenLeaves` |
| `Confirm_DiscardAndContinue_DoesNotSave` |
| `Confirm_Cancel_ReturnsToPreviousState` |
| `RequestQuit_WhileConfirming_IsIgnored`（I13） |

#### `WorldSessionTests`（カテゴリ `State`）

| テスト名 | 検証 |
|---|---|
| `NewSession_IsNotDirty` | — |
| `AddBlock_MakesDirty` | — |
| `AddThenRemove_ReturnsToClean` | 指紋方式の利点 |
| `DuplicateCell_IsRejected` | I5 |
| `MarkSaved_ClearsDirty` | — |
| `DiscardChanges_RestoresSavedState` | — |
| `DirtyChanged_FiresOnlyOnTransition` | 連続 `AddBlock` では 1 回 |

#### `OcclusionProviderContractTests`（カテゴリ `Platform`）

フェイク `FakeOcclusionProvider` に対して:

| テスト名 | 検証 |
|---|---|
| `TryEnable_ReturnsFalse_WhenUnsupported_WithoutThrowing` | I7 |
| `Disable_IsSafe_WhenUnsupported` | — |
| `RunningChanged_DoesNotFireForSameValueTwice` | I8 |
| `Mode_UpdatesOnlyOnSuccess` | — |

#### `SceneIntegrityTests`（カテゴリ `Spec`, EditMode のみ）

**シーンのシリアライズ値を固定する回帰テスト。** `EditorSceneManager.OpenScene` は EditMode テストで使えるが、他テストへの影響を避けるため **`ScriptableObject` に焼かず、`scene get_hierarchy` 相当の API を直接叩くのではなく、`UnityEditor` API で読む**。

| テスト名 | 検証 |
|---|---|
| `SampleScene_EnvironmentDepthManager_IsSoftOcclusion` | I9 の一部（`OcclusionShadersMode == SoftOcclusion`） |
| `SampleScene_EnvironmentDepthManager_RemoveHands_IsFalse` | I9 |
| `SampleScene_HasNo_AROcclusionManager` | I10 |
| `SampleScene_OvrManager_TrackingOrigin_IsFloorLevel` | E3 |

実装は `EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Additive)` → 検索 → `CloseScene`。他テストと干渉しないよう `[NonParallelizable]` を付ける。

### 3.3 PlayMode テスト一覧（カテゴリ `Smoke`）

`MROCKS.Tests.PlayMode` に置く。`SampleScene` をロードして数フレーム回す。

| テスト名 | 内容 |
|---|---|
| `Scene_Loads_WithoutExceptions` | `LogAssert.NoUnexpectedReceived()` |
| `OcclusionProvider_IsResolved` | `PlatformServices.OcclusionProvider != null` |
| `OcclusionProvider_Enable_DoesNotThrow` | `TryEnable` を呼んで例外なし（戻り値は環境依存なので検証しない） |
| `RigRef_OvrCameraRig_IsNotNull` | T0-2 の回帰 |
| `AppState_StartsAt_StartupMenu` | 数フレーム後に `AppState.StartupMenu` |
| `StartupPanel_IsInFrontOfCamera` | 距離 1.0–2.0m、正面 ±30° |
| `Placement_AddsOneBlock` | レイを直接注入してトリガー → `WorldSession.BlockCount == 1` |
| `Palette_ChangesBlockSpec` | パレットの値がプレビューに反映 |

**レイの直接注入（テスト容易性の設計要件）:** `IsdkBlockRaySource` は `RayInteractor` を参照するが、テストでは `RayInteractor` を無効化して `IBlockRaySource` のフェイクに差し替えられる必要がある。→ `BlockRayRouter` を **`IBlockRaySource` の配列で受ける**設計にする（`01` §T6）。シーンでは `IsdkBlockRaySource`（`MonoBehaviour` + `interface`）を配列に入れる。

### 3.4 テストで**やらない**こと（意図的）

| やらないこと | 理由 |
|---|---|
| 遮蔽の見た目の検証 | depth が Simulator で供給されない（W5）。実機が必要 |
| `EnvironmentDepthManager.IsSupported` の値の検証 | 環境依存。契約は「false でも壊れない」こと |
| 実際のピンチ/トリガーの検出 | Simulator の入力注入は手動確認に回す（自動化は将来） |
| `OVRCameraRig` のトラッキング値 | Simulator 依存 |

### 3.5 手動検証チェックリスト（Phase 6 / Simulator）

| # | 確認項目 | 方法 | 合格条件 |
|---|---|---|---|
| M1 | 起動時に例外が出ない | `console get --level error` | 0 件 |
| M2 | 起動パネルが目の前に出る | `capture game_view` | パネルが見える |
| M3 | 新規作成で編集モードに入る | ログ | `AppState.WorldEditing` |
| M4 | 右手レイでブロックが置ける | `capture game_view` + ログ | ブロックが増える |
| M5 | 色・サイズ・透明度が反映される | `capture game_view` | 見た目が変わる |
| M6 | グリッドの ON/OFF | `capture game_view` | 線が消える |
| M7 | 原点再設定でブロックが動く | ログ（delta） | `delta != 0` かつ相対配置維持 |
| M8 | 保存 → 再起動 → 読込で復元 | `ls` + ログ | ブロック数一致 |
| M9 | 未保存で離脱 → ダイアログ | `capture game_view` | ダイアログ表示 |
| M10 | ビルドが成功する | `build status` | `Succeeded` |
| M11 | 遮蔽が「無い」ことに起因するエラーが無い | `console get --level error` | 0 件 |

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

---

## 6. 完了定義（Definition of Done）

| 条件 | 検証 |
|---|---|
| `unity command test run --mode editor` が exit 0 | — |
| `unity command test run --mode playmode --async-tests` + `test status` が exit 0 | — |
| Play Mode で `console get --level error` が空 | M1 |
| `unity command build run --profile-name "Meta Quest" --confirm` が `Succeeded` | M10 |
| `docs/` の 5 ファイルが実装と矛盾しない | レビュー |
| `docs/00-index.md` §5 の課題が「解消」または「意図的な未対応」として更新済み | レビュー |
| `code-reviewer` の Blocking 指摘が 0 | T12 |
| `master` へマージしていない | `git log` |
