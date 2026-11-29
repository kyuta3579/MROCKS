# 01 — アーキテクチャ（asmdef / 状態機械 / シーン / 既存バグ / プラットフォーム分離）

---

## 1. 全体方針

### 1.1 依存の向き（1 方向のみ）

```
                ┌───────────────────────────┐
                │      MROCKS.Core          │  純ロジック。UnityEngine の math のみ。
                │  仕様定数 / データモデル /  │  ISDK・Meta SDK・uGUI を参照しない。
                │  グリッド / 保存 / 状態機械 │
                └────────────▲──────────────┘
                             │
                ┌────────────┴──────────────┐
                │ MROCKS.Platform.Abstractions │  interface のみ。
                │  IOcclusionProvider ほか   │  実装を持たない。
                └────────────▲──────────────┘
                             │
        ┌────────────────────┴────────────────────┐
        │                                         │
┌───────┴──────────┐                  ┌───────────┴──────────────┐
│   MROCKS.App     │                  │  MROCKS.Platform.Quest    │
│  画面 / UI / 入力 │  ←参照しない─    │  Depth API / OVR 配線     │
│  (ISDK のみ依存) │                  │  (Meta SDK に依存)        │
└──────────────────┘                  └──────────────────────────┘
```

**鉄則: `MROCKS.App` は `MROCKS.Platform.Quest` を参照しない。**
プラットフォーム実装はシーン上のコンポーネント（インストーラ）として差し込む。これにより visionOS 版を追加するとき `MROCKS.App` と `MROCKS.Core` は無変更で済む。

### 1.2 参照してよいパッケージ（実測名）

| パッケージ | asmdef 名（実測） | 使用側 |
|---|---|---|
| Oculus Interaction SDK | `Oculus.Interaction` | `MROCKS.App` |
| Oculus Interaction SDK (OVR 連携) | `Oculus.Interaction.OVR` | `MROCKS.Platform.Quest` のみ |
| Meta XR Core SDK | `Oculus.VR` | `MROCKS.Platform.Quest` のみ |
| Meta XR Environment Depth | `Meta.XR.EnvironmentDepth` | `MROCKS.Platform.Quest` のみ |
| uGUI | `UnityEngine.UI` | `MROCKS.App` |
| TextMeshPro | `Unity.TextMeshPro` | `MROCKS.App` |
| Unity Test Framework | `UnityEngine.TestRunner` / `UnityEditor.TestRunner` | テスト asmdef のみ |

**参照禁止:** `Unity.XR.Interaction.Toolkit`（削除済み・存在しない）、`Unity.XR.Hands`（推移依存なので直接参照しない）、`Unity.XR.ARFoundation` / `UnityEngine.XR.ARSubsystems`（推移依存なので直接参照しない）、`Unity.XR.CompositionLayers`（同上）。

> `Meta.XR.EnvironmentDepth` は `UnityEngine.XR.ARSubsystems` を内部参照しているが、それは **SDK 側の asmdef 内**の話。こちらの asmdef が直接参照する必要はない。

---

## 2. asmdef 構成

### 2.1 一覧（ランタイム / エディタ 5 本 + テスト 2 本 = 7 本）

| # | asmdef 名 | 配置パス | 参照先 | プラットフォーム | 備考 |
|---|---|---|---|---|---|
| A1 | `MROCKS.Core` | `Assets/Mrocks/Runtime/Core/MROCKS.Core.asmdef` | （なし） | すべて | `noEngineReferences: false`。UnityEngine の math は使う |
| A2 | `MROCKS.Platform.Abstractions` | `Assets/Mrocks/Runtime/Platform.Abstractions/MROCKS.Platform.Abstractions.asmdef` | `MROCKS.Core` | すべて | interface と DTO のみ。実装クラスを置かない |
| A3 | `MROCKS.Platform.Quest` | `Assets/Mrocks/Runtime/Platform.Quest/MROCKS.Platform.Quest.asmdef` | `MROCKS.Core`, `MROCKS.Platform.Abstractions`, `Oculus.VR`, `Oculus.Interaction.OVR`, `Meta.XR.EnvironmentDepth` | `Android`, `Editor` | `includePlatforms` で絞る。visionOS ビルドでは自動的に除外される |
| A4 | `MROCKS.App` | `Assets/Mrocks/Runtime/App/MROCKS.App.asmdef` | `MROCKS.Core`, `MROCKS.Platform.Abstractions`, `Oculus.Interaction`, `UnityEngine.UI`, `Unity.TextMeshPro` | すべて | **Quest 実装を知らない** |
| A5 | `MROCKS.Editor` | `Assets/Mrocks/Editor/MROCKS.Editor.asmdef` | `MROCKS.Core`, `MROCKS.App`, `MROCKS.Platform.Quest` | `Editor` | 検証メニュー、シーン診断 |
| A6 | `MROCKS.Tests.EditMode` | `Assets/Mrocks/Tests/EditMode/MROCKS.Tests.EditMode.asmdef` | `MROCKS.Core`, `MROCKS.Platform.Abstractions`, `MROCKS.Platform.Quest`, `UnityEngine.TestRunner`, `UnityEditor.TestRunner` | `Editor` | `nunit.framework.dll` を precompiledReferences に |
| A7 | `MROCKS.Tests.PlayMode` | `Assets/Mrocks/Tests/PlayMode/MROCKS.Tests.PlayMode.asmdef` | `MROCKS.Core`, `MROCKS.App`, `UnityEngine.TestRunner`, `UnityEditor.TestRunner` | `Editor`, `Android`（任意） | 同上 |

`MROCKS.Platform.Quest` を `Android` + `Editor` に限定する理由: `Meta.XR.EnvironmentDepth` の `DepthProviderOpenXR` は `#if OPEN_XR_META_2_1_OR_NEWER && (UNITY_ANDROID || UNITY_EDITOR)`（`Library/PackageCache/com.meta.xr.sdk.core@*/Scripts/EnvironmentDepth/DepthProviderOpenXR.cs` L22）でしかコンパイルされない。iOS/visionOS にこの asmdef を載せても意味がなく、載せると `EnvironmentDepthManager` の挙動が「常に NotSupported」になるだけなので、明示的に除外して **「ビルド時に切り分けられる形」**（`wants.md` の要求）を asmdef レベルで満たす。

### 2.2 asmdef の実体（コピーして使える JSON）

**A1 `MROCKS.Core`**

```json
{
  "name": "MROCKS.Core",
  "rootNamespace": "Mrocks.Core",
  "references": [],
  "includePlatforms": [],
  "excludePlatforms": [],
  "allowUnsafeCode": false,
  "overrideReferences": false,
  "precompiledReferences": [],
  "autoReferenced": true,
  "defineConstraints": [],
  "versionDefines": [],
  "noEngineReferences": false
}
```

**A2 `MROCKS.Platform.Abstractions`**

```json
{
  "name": "MROCKS.Platform.Abstractions",
  "rootNamespace": "Mrocks.Platform",
  "references": ["MROCKS.Core"],
  "includePlatforms": [],
  "excludePlatforms": [],
  "allowUnsafeCode": false,
  "overrideReferences": false,
  "precompiledReferences": [],
  "autoReferenced": true,
  "defineConstraints": [],
  "versionDefines": [],
  "noEngineReferences": false
}
```

**A3 `MROCKS.Platform.Quest`**

```json
{
  "name": "MROCKS.Platform.Quest",
  "rootNamespace": "Mrocks.Platform.Quest",
  "references": [
    "MROCKS.Core",
    "MROCKS.Platform.Abstractions",
    "Oculus.VR",
    "Oculus.Interaction.OVR",
    "Meta.XR.EnvironmentDepth"
  ],
  "includePlatforms": ["Android", "Editor"],
  "excludePlatforms": [],
  "allowUnsafeCode": false,
  "overrideReferences": false,
  "precompiledReferences": [],
  "autoReferenced": true,
  "defineConstraints": [],
  "versionDefines": [],
  "noEngineReferences": false
}
```

**A4 `MROCKS.App`**

```json
{
  "name": "MROCKS.App",
  "rootNamespace": "Mrocks.App",
  "references": [
    "MROCKS.Core",
    "MROCKS.Platform.Abstractions",
    "Oculus.Interaction",
    "UnityEngine.UI",
    "Unity.TextMeshPro"
  ],
  "includePlatforms": [],
  "excludePlatforms": [],
  "allowUnsafeCode": false,
  "overrideReferences": false,
  "precompiledReferences": [],
  "autoReferenced": true,
  "defineConstraints": [],
  "versionDefines": [],
  "noEngineReferences": false
}
```

**A6 `MROCKS.Tests.EditMode`**（`com.unity.test-framework` を manifest に足さないための必須設定）

```json
{
  "name": "MROCKS.Tests.EditMode",
  "rootNamespace": "Mrocks.Tests.EditMode",
  "references": [
    "MROCKS.Core",
    "MROCKS.Platform.Abstractions",
    "MROCKS.Platform.Quest",
    "UnityEngine.TestRunner",
    "UnityEditor.TestRunner"
  ],
  "includePlatforms": ["Editor"],
  "excludePlatforms": [],
  "allowUnsafeCode": false,
  "overrideReferences": true,
  "precompiledReferences": ["nunit.framework.dll"],
  "autoReferenced": false,
  "defineConstraints": ["UNITY_INCLUDE_TESTS"],
  "versionDefines": [],
  "noEngineReferences": false
}
```

### 2.3 ディレクトリ構成（`Assets/Mrocks/` 配下）

```
Assets/Mrocks/
├── Runtime/
│   ├── Core/                          [A1 MROCKS.Core]
│   │   ├── Spec/
│   │   │   ├── BlockSpec.cs           辺6段階・9色・透明度の唯一の正典
│   │   │   └── GridSpec.cs            CellSize=0.5f, 表示範囲
│   │   ├── Model/
│   │   │   ├── BlockData.cs
│   │   │   ├── WorldData.cs
│   │   │   ├── BlockEdgeMeters.cs   辺 6 段階の enum
│   │   │   ├── BlockColorId.cs      9 色の enum
│   │   │   └── Int3.cs              セル座標 / セル数
│   │   ├── Grid/
│   │   │   ├── GridFrame.cs           原点 + セル変換
│   │   │   └── GridSnapper.cs         スナップ計算（純関数）
│   │   ├── Session/
│   │   │   ├── WorldSession.cs        編集中ワールド + IsDirty
│   │   │   └── AppStateMachine.cs     状態機械
│   │   ├── Storage/
│   │   │   ├── WorldRepository.cs     JSON 保存/読込/列挙
│   │   │   ├── WorldFileModel.cs      JSON DTO（スキーマ正典）
│   │   │   └── WorldMigration.cs      バージョン移行
│   │   └── Contracts/                 ← 入力の抽象（※A4 からも見える）
│   │       └── IBlockRaySource.cs
│   ├── Platform.Abstractions/         [A2]
│   │   ├── IOcclusionProvider.cs
│   │   ├── OcclusionMode.cs
│   │   ├── IAppLifecycleSource.cs     フォーカス / 中断 / HMD 脱着
│   │   ├── IPlatformInfo.cs
│   │   └── IWorldClock.cs             テスト用の時刻抽象（保存タイムスタンプ）
│   ├── Platform.Quest/                [A3]
│   │   ├── Occlusion/
│   │   │   └── EnvironmentDepthOcclusionProvider.cs
│   │   ├── Lifecycle/
│   │   │   └── QuestAppLifecycleSource.cs
│   │   ├── Rig/
│   │   │   └── QuestRigAutoWiring.cs  _ovrCameraRig null の実行時ガード
│   │   └── QuestPlatformInfo.cs
│   └── App/                           [A4]
│       ├── Bootstrap/
│       │   ├── AppRoot.cs             DIコンテナではなく素のフィールド注入
│       │   └── PlatformServices.cs    interface を受けて保持
│       ├── State/
│       │   ├── StateMachineRunner.cs
│       │   └── Screens/               MainMenuScreen / WorldEditScreen ...
│       ├── Interaction/
│       │   ├── IsdkBlockRaySource.cs
│       │   ├── BlockRayRouter.cs
│       │   ├── BlockPlacementController.cs
│       │   └── BlockPreviewVisual.cs
│       ├── World/
│       │   ├── BlockViewPool.cs
│       │   ├── WorldRenderer.cs
│       │   └── GridLineRenderer.cs
│       ├── UI/
│       │   ├── StartupPanelView.cs
│       │   ├── BlockPalettePanelView.cs
│       │   ├── ToolPanelView.cs
│       │   ├── ConfirmDialogView.cs
│       │   ├── StatusBannerView.cs
│       │   └── PanelPlacement.cs
│       └── Lifecycle/
│           ├── UnsavedChangesWatcher.cs
│           └── InputFocusGate.cs      フォーカス連動の入力停止
├── Editor/                            [A5]
├── Tests/
│   ├── EditMode/                      [A6]
│   └── PlayMode/                      [A7]
├── UI/                                プレハブ（MrocksPanel.prefab 等）
├── Materials/
└── Prefabs/
```

> `IBlockRaySource` を `Core/Contracts` に置く理由: `MROCKS.App` の中で「レイの供給元」を差し替え可能にするため。Unity 固有型（`Ray`）を使うので厳密には「純ロジック」ではないが、`UnityEngine` の math と `Ray` は Core の参照範囲内に収まる。ISDK 型は **App 側の実装クラスに閉じ込める**（Core が `Oculus.Interaction` を参照しない）。

---

## 3. 画面・モード遷移

### 3.1 状態一覧

| 状態 | 種別 | 責務 | 表示 |
|---|---|---|---|
| `Boot` | 一時 | `AppRoot` の初期化（サービス束ね、保存ディレクトリ作成、最後のワールド一覧取得） | なし（黒 + スプラッシュ） |
| `StartupMenu` | 定常 | 起動ウィンドウ。新規作成 / 保存済み読込 / 終了 | `StartupPanel` をユーザー正面 1.5m |
| `WorldLoading` | 一時 | ファイル読込 + ブロック生成。失敗時は `StartupMenu` にエラー表示で戻る | `StatusBanner`（Loading） |
| `WorldEditing` | 定常 | 編集モード本体。配置 / パレット / グリッド / 原点 / 保存 / 離脱 | `BlockPalettePanel` + `ToolPanel` + ワールド |
| `Confirming` | モーダル | 確認ダイアログ。背面の状態は保持（`WorldEditing` or `StartupMenu`） | `ConfirmDialog` |
| `Saving` | 一時 | 原子的書き込み。成功で `IsDirty = false` | `StatusBanner` |
| `Quitting` | 一時 | プラットフォーム終了要求 | — |

`Confirming` は **オーバーレイ**（`AppStateMachine.Modal` として別レイヤに持つ）。これにより「ダイアログを閉じたら元の状態へ戻る」が単純になる。

### 3.2 遷移表

| From | イベント | Guard | To | 副作用 |
|---|---|---|---|---|
| `Boot` | 初期化完了 | 保存ディレクトリが作れた | `StartupMenu` | `StartupPanel` を正面に配置、ワールド一覧を読み直す || `Boot` | 初期化失敗 | — | `Boot` | `StatusBanner` にエラー（ループしない。再試行ボタン） |
| `StartupMenu` | `NewWorldPressed` | — | `WorldEditing` | 空 `WorldData` を生成、原点 = 現在の足元、`IsDirty = false` |
| `StartupMenu` | `LoadWorldPressed(worldId)` | ファイルが存在 | `WorldLoading` | — |
| `StartupMenu` | `LoadWorldPressed` | ファイル無し / 破損 | `StartupMenu` | `StatusBanner` にエラー。ファイルは退避済み |
| `WorldLoading` | 読込成功 | `schemaVersion` が既知 | `WorldEditing` | ブロック生成、`IsDirty = false` |
| `WorldLoading` | 読込失敗 | — | `StartupMenu` | エラー表示 |
| `WorldEditing` | `SavePressed` | — | `Saving` | `WorldRepository.Save` |
| `Saving` | 成功 | — | `WorldEditing` | `IsDirty = false`、トースト「保存しました」 |
| `Saving` | 失敗 | — | `WorldEditing` | `IsDirty = true` のまま、トースト「保存に失敗」 |
| `WorldEditing` | `LeavePressed` | `IsDirty == false` | `StartupMenu` | ワールド破棄、原点リセット |
| `WorldEditing` | `LeavePressed` | `IsDirty == true` | `Confirming(Leave)` | — |
| `WorldEditing` | `QuitPressed` | `IsDirty == false` | `Quitting` | `Application.Quit()` |
| `WorldEditing` | `QuitPressed` | `IsDirty == true` | `Confirming(Quit)` | — |
| `Confirming(*Stack*)` | `SaveAndContinue` | — | `Saving` → 元の遷移先 | 保存成功後、要求されていた遷移を実行 |
| `Confirming(*Stack*)` | `DiscardAndContinue` | — | 元の遷移先 | `IsDirty = false`、変更破棄 |
| `Confirming(*Stack*)` | `Cancel` | — | 元の状態 | — |
| `WorldEditing` | `OnApplicationPause(true)` | `IsDirty == true` | `WorldEditing`（状態は変えない） | **復旧用オートセーブ**を書く。`ResumeNoticePending = true` |
| `WorldEditing` | `InputFocusLost` | — | 同状態 | 入力の受付を止める（`BlockRayRouter.SetInputEnabled(false)`） |
| `WorldEditing` | `InputFocusAcquired` | `ResumeNoticePending` | 同状態 | `StatusBanner` に「未保存の変更があります（自動復旧ファイルを保存しました）」 |
| `WorldEditing` | `HeadsetRemoved` | `IsDirty == true` | 同状態 | 復旧用オートセーブ |
| `WorldEditing` | `ResetOriginRequested` | — | `Confirming(ResetOrigin)` | — |
| `Confirming(ResetOrigin)` | `ApproveResetOrigin` | — | `WorldEditing` | 原点を現在位置へ更新 + 既存ブロック再配置 + `IsDirty` 更新 |
| `Confirming(ResetOrigin)` | `Cancel` | — | `WorldEditing` | — |

> 「離脱」= 編集モードを抜けて起動メニューへ戻る操作。「終了」= アプリを閉じる操作。`wants.md` の「保存せずにゲームを終了・もしくはワールド編集モードを終了する場合は警告」は両方に対応する。

### 3.3 状態機械の型（C#）

```csharp
namespace Mrocks.Core.Session
{
    public enum AppState
    {
        Boot,
        StartupMenu,
        WorldLoading,
        WorldEditing,
        Saving,
        Quitting
    }

    public enum ConfirmReason
    {
        LeaveWorldEditing,
        QuitApplication,
        ResetOrigin          // 破壊的だが未保存フラグとは無関係の確認
    }

    public enum PendingAction
    {
        None,
        GoToStartupMenu,
        Quit
    }

    /// 状態機械は純ロジック。副作用は event で外へ出す。
    public sealed class AppStateMachine
    {
        public AppState State { get; private set; } = AppState.Boot;

        /// null でなければモーダル表示中。背面の状態は State に保持。
        public ConfirmReason? Modal { get; private set; }

        public PendingAction Pending { get; private set; } = PendingAction.None;

        public event System.Action<AppState, AppState> StateChanged;   // (from, to)
        public event System.Action<ConfirmReason> ConfirmRequested;
        public event System.Action ConfirmClosed;
        public event System.Action QuitRequested;
        public event System.Action OriginResetApproved;

        public void NotifyInitialized(bool success);               // Boot → StartupMenu（失敗時は Boot に留まる）
        public void RequestNewWorld();
        public void RequestLoadWorld(string worldId);
        public void NotifyLoadFinished(bool success);
        public void RequestSave();
        public void NotifySaveFinished(bool success);
        public void RequestLeaveWorld(bool isDirty);
        public void RequestQuit(bool isDirty);
        public void RequestResetOrigin();                       // ConfirmReason.ResetOrigin を開く
        public void ResolveConfirm(bool save, bool discard);    // Leave / Quit 用
        public void ApproveResetOrigin();                       // ResetOrigin 用
        public void CancelConfirm();
    }
}
```

`RequestLeaveWorld(bool isDirty)` / `RequestQuit(bool isDirty)` のように **dirty を外から渡す**。状態機械がセッションを参照しないので EditMode テストが容易。

### 3.4 画面の生成タイミング（T=遷移直後）

| 画面 | 生成 | 配置 |
|---|---|---|
| `StartupPanel` | `StartupMenu` 進入時にアクティブ化 | `PanelPlacement.PlaceInFront(distance: 1.5f, eyeHeight: 1.35f)`。以後、頭の向きが 60° 以上変わったら再配置（1 回/0.5s スロットル） |
| `BlockPalettePanel` | `WorldEditing` 進入時にアクティブ化 | 右手前 0.5m・下 0.2m に「手のひらパレット」として追従（`HandPaletteFollow`）。見失ったら正面へフォールバック |
| `ToolPanel` | `WorldEditing` 進入時にアクティブ化 | 左手前 0.5m に固定。`UIContainer` の `Grabbable` で手動移動可 |
| `ConfirmDialog` | `Confirming` 進入時 | 目の前 0.6m に強制配置（どのパネルより手前）。背面パネルの `PointableCanvas` は入力停止 |
| `StatusBanner` | 常駐 | 視界下 15° に追従。3 秒でフェード |

---

## 4. 既存バグ修正方針（`OVRCameraRigRef._ovrCameraRig` が null）

### 4.1 原因（実測で確定）

| 事実 | 出所 |
|---|---|
| `SampleScene.unity` の `[BuildingBlock] OVRComprehensiveInteractionRig` インスタンスが `_ovrCameraRig: objectReference: {fileID: 0}` を override している | `SampleScene.unity` L1160–1163 |
| `OVRComprehensiveInteractionRig.prefab` **自身も** `_ovrCameraRig: {fileID: 0}`（＝プリファブ既定も null） | `Library/PackageCache/com.meta.xr.sdk.interaction.ovr@4e70c9a29106/Runtime/Prefabs/OVRComprehensiveInteractionRig.prefab` L2154–2158 |
| `OVRCameraRigRef.Start()` は `this.AssertField(_ovrCameraRig, ...)` で検証するが、`AssertField` は**警告ログのみ**で例外を投げない | `.../Runtime/Scripts/Input/OVRCameraRigRef.cs` L84–89 |
| `CameraRig => _ovrCameraRig` を `TrackingToWorldTransformerOVR.Transform` が直接触るため、null のまま毎フレーム NRE | `.../TrackingToWorldTransformerOVR.cs` L35 |
| プリファブは **npm パッケージ配下（読み取り専用）** なので、プリファブ既定値を直せない | `Library/PackageCache/` |

→ **「シーン override を消す」だけでは直らない。シーン側で明示的に `OVRCameraRig` を代入する。**

### 4.2 修正手順（第一案: `script eval` で注入。推奨）

Editor を起動した状態で、リポジトリ直下から:

```bash
unity command script eval --code '
var rig = GameObject.Find("/[BuildingBlock] OVRComprehensiveInteractionRig");
if (rig == null) return "rig not found";
var rigRef = rig.GetComponentInChildren<Oculus.Interaction.Input.OVRCameraRigRef>(true);
var ovrRig = Object.FindAnyObjectByType<OVRCameraRig>();
if (rigRef == null || ovrRig == null) return $"missing ref={rigRef==null} rig={ovrRig==null}";
rigRef.InjectInteractionOVRCameraRig(ovrRig);
UnityEditor.EditorUtility.SetDirty(rigRef);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(rigRef.gameObject.scene);
UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
return "wired";
'
```

- `InjectInteractionOVRCameraRig(OVRCameraRig)` は SDK の公開 API（`OVRCameraRigRef.cs` L150–156）。`_leftHand` / `_rightHand` のキャッシュもクリアされる。
- 名前空間は **`Oculus.Interaction.Input`**（`Library/PackageCache/com.meta.xr.sdk.interaction.ovr@4e70c9a29106/Runtime/Scripts/Input/OVRCameraRigRef.cs` L26 で確認済み）。`Oculus.Interaction.OVR.Input` ではない。
- `SaveOpenScenes()` によりプリファブインスタンスの override として `_ovrCameraRig` がシーンに保存される。以降 Editor を再起動しても保持される。

### 4.3 修正手順（第二案: パイプライン CLI のみで完結）

```bash
# 1) 現状確認
unity command component get_fields \
  --target "/[BuildingBlock] OVRComprehensiveInteractionRig" \
  --component OVRCameraRigRef --field _ovrCameraRig --detail value

# 2) OVRCameraRig コンポーネントのハンドルを取得（instanceId か hierarchyPath）
unity command gameobject find --name "OVRCameraRig" --type OVRCameraRig

# 3) 代入（value は ObjectRef。返ってきたハンドルをそのまま渡す）
unity command component set_field \
  --target "/[BuildingBlock] OVRComprehensiveInteractionRig" \
  --component OVRCameraRigRef \
  --field _ovrCameraRig \
  --value '<gameobject find が返した component ハンドル>'

# 4) 保存
unity command scene save
```

> `component set_field` は `ObjectRef`（`instanceId` / `hierarchyPath` / `globalId`）を受け取る（`Library/PackageCache/com.unity.pipeline@*/Documentation~/commands/scripts.md` L42–54）。`gameobject find --type` が返す identity をそのまま渡せばよい。**第一案のほうが確実**（名前空間・型解決を Unity に任せられる）。

### 4.4 実行時ガード（再発防止。実装フェーズで追加）

プリファブが読み取り専用である以上、**Building Blocks からリグを再追加すると同じ null が再発する**。`MROCKS.Platform.Quest` に以下を置く。

```csharp
namespace Mrocks.Platform.Quest.Rig
{
    /// OVRCameraRigRef._ovrCameraRig が null のまま起動した場合の最後の砦。
    /// プリファブ既定が null のため、シーン側の配線が失われると NRE が毎フレーム出る。
    [UnityEngine.DefaultExecutionOrder(-1000)] // OVRCameraRigRef は -90
    public sealed class QuestRigAutoWiring : UnityEngine.MonoBehaviour
    {
        [UnityEngine.SerializeField] private Oculus.Interaction.Input.OVRCameraRigRef _rigRef;
        [UnityEngine.SerializeField] private OVRCameraRig _cameraRig;
        [UnityEngine.SerializeField] private bool _logWhenRepaired = true;

        // Awake で _rigRef.CameraRig == null なら InjectInteractionOVRCameraRig(_cameraRig) し、
        // 修復したことを 1 回だけ Debug.LogWarning する。_cameraRig も null なら
        // FindAnyObjectByType<OVRCameraRig>() で探し、見つからなければ LogError。
    }
}
```

- **設計判断:** これは「バグを隠す」のではなく「シーンデータの欠落を実行時に自己修復する」。警告ログを必ず出すので、根本原因（シーン配線漏れ）は見えるままにする。
- このコンポーネントは `SampleScene` の root（例: `AppRoot` と同じ GameObject）に 1 つ置く。

### 4.5 検証（受け入れ条件）

```bash
unity command editor.playmode start
# 数秒待ってから
unity command console get --format json --level error
unity command editor.playmode stop
```

- 合格条件: `NullReferenceException` が **0 件**。特に `TrackingToWorldTransformerOVR.get_Transform` が出ないこと。
- 参考: 修正前は Play Mode 開始直後から 1963 件（`findings.md`）。

---

## 5. プラットフォーム分離

### 5.1 分離するもの / しないもの

| 関心事 | 分離 | 理由 |
|---|---|---|
| オクルージョン（遮蔽） | **する**（`IOcclusionProvider`） | Quest は Depth API、visionOS はシーン再構成メッシュ + `OcclusionMaterial`。API が根本的に違う |
| パススルー有効化 | **する**（`IPassthroughController` は将来。MVP はシーン固定） | Quest は `OVRPassthroughLayer`、visionOS は OS が常時合成 |
| 手の遮蔽 | **する**（オクルージョンと同梱） | Quest は Depth API に手が写る、visionOS は OS の `upperLimbVisibility` |
| 入力（Ray / Poke / ピンチ） | **しない（共通）** | ISDK の抽象で両プラットフォームを覆える。visionOS も `SpatialPointerDevice` → 独自 Interactor を 1 つ追加するだけで、上位の `IBlockRaySource` は不変 |
| データモデル / 保存 / グリッド | **しない（共通）** | 端末非依存 |
| 画面・UI | **しない（共通）** | uGUI + `PointableCanvas` は ISDK が吸収。visionOS では Poke 相当は OS の indirect pinch になるが UI 構造は同じ |
| ライフサイクル（中断・終了 / フォーカス） | **する**（`IAppLifecycleSource`） | Quest は `OVRManager` の static イベント、visionOS は Unity の `OnApplicationFocus`。**`OVRManager` は `MROCKS.App` から参照できない**（asmdef に `Oculus.VR` が無い）ため、抽象が必須 |

### 5.2 `IOcclusionProvider`

```csharp
namespace Mrocks.Platform
{
    public enum OcclusionMode
    {
        Off = 0,
        Soft = 1
    }

    /// 現実の物体による遮蔽。実装はプラットフォームごとに別 asmdef。
    /// この interface は「現実の深度で遮蔽する」ことだけを約束し、
    /// CG の手メッシュによる遮蔽は実装してはならない（wants.md の禁止事項）。
    public interface IOcclusionProvider
    {
        /// この端末/実行環境で遮蔽が可能か。false でもアプリは正常動作しなければならない。
        bool IsSupported { get; }

        /// 現在実際に遮蔽が効いているか（深度テクスチャ受信済み）。
        bool IsRunning { get; }

        OcclusionMode Mode { get; }

        /// 有効化を要求する。非対応環境では false を返し、例外を投げない。
        bool TryEnable(OcclusionMode mode);

        void Disable();

        /// IsRunning が変化したとき（受信開始/停止）。
        event System.Action<bool> RunningChanged;
    }
}
```

**契約（テストで固定する）:**
1. `IsSupported == false` のとき `TryEnable` は例外を投げず `false` を返す。
2. `IsSupported == false` でも `Disable()` は安全。
3. `RunningChanged` は同じ値で連続発火しない。
4. `Mode` は `TryEnable` 成功後のみ要求値になる。

### 5.3 Quest 実装（`EnvironmentDepthOcclusionProvider`）

```csharp
namespace Mrocks.Platform.Quest.Occlusion
{
    /// Meta XR SDK の EnvironmentDepthManager を IOcclusionProvider に適合させる。
    /// シーン既存の EnvironmentDepthManager（SoftOcclusion 設定済み）をそのまま使う。
    public sealed class EnvironmentDepthOcclusionProvider
        : UnityEngine.MonoBehaviour, Mrocks.Platform.IOcclusionProvider
    {
        [UnityEngine.SerializeField]
        private Meta.XR.EnvironmentDepth.EnvironmentDepthManager _depthManager;

        [UnityEngine.SerializeField, UnityEngine.Tooltip("深度受信待ちのタイムアウト秒")]
        private float _depthWaitTimeoutSeconds = 5f;

        [UnityEngine.SerializeField, UnityEngine.Tooltip("非対応環境で警告を 1 回だけ出す")]
        private bool _logUnsupportedOnce = true;

        public bool IsSupported => Meta.XR.EnvironmentDepth.EnvironmentDepthManager.IsSupported;
        public bool IsRunning { get; private set; }
        public Mrocks.Platform.OcclusionMode Mode { get; private set; } = Mrocks.Platform.OcclusionMode.Off;
        public event System.Action<bool> RunningChanged;

        public bool TryEnable(Mrocks.Platform.OcclusionMode mode) { /* 後述 */ }
        public void Disable() { /* 後述 */ }
    }
}
```

`TryEnable` の実装要件（SDK の実 API に即す）:

1. `_depthManager == null` → `Debug.LogError` して `false`。
2. `EnvironmentDepthManager.IsSupported == false` → 1 回だけ `Debug.Log`（「この環境では深度が供給されません」）して `false`。**例外を投げない。** `enabled = false` にしておく。
3. 対応環境: `_depthManager.enabled = true` → `IsDepthAvailable` が true になるまでコルーチンで待つ（`_depthWaitTimeoutSeconds` で打ち切り）。
4. 受信開始したら `_depthManager.OcclusionShadersMode = OcclusionShadersMode.SoftOcclusion`（`none(0)`, `hard(1)`, `soft(2)`。**既存シーンは 2 で設定済み** → `SampleScene.unity` L808）。
5. **`_depthManager.RemoveHands = false` を明示代入する。** `RemoveHands = true` は「深度から手を除去し CG の手で置き換える」機能であり、`wants.md` が禁止する方式そのもの（W3）。既定値 `0` を **コードで固定**しておく（将来 Inspector で誤って true にされても起動時に戻す）。
6. `RunningChanged` は値が変わったときだけ発火。

`Disable()`: `OcclusionShadersMode = None` → `enabled = false`。`IsRunning = false` を通知。

### 5.4 二重管理を避ける方針（`AROcclusionFeature` の扱い）— **重要**

現状、シーンには 2 系統のオクルージョン関連が存在する。

| 系統 | 実体 | 現状 |
|---|---|---|
| Meta XR Core SDK 系 | `EnvironmentDepthManager`（`Meta.XR.EnvironmentDepth`）コンポーネント + `EnvironmentDepth/OcclusionLit` シェーダ | シーンに配置済み・`_occlusionShadersMode: 2` |
| AR Foundation / Unity OpenXR Meta 系 | `AROcclusionFeature`（OpenXR Feature）+ `MetaOpenXROcclusionSubsystem` + `AROcclusionManager` / `ARShaderOcclusion` コンポーネント | `AROcclusionFeature` は **Android で `m_enabled: 1`**（`OpenXR Package Settings.asset` L2128–2130）。コンポーネントはシーンに無い |

**決定: アプリのオクルージョンを制御するのは `EnvironmentDepthManager` 一本。** 根拠と禁止事項を明確化する。

1. **`AROcclusionFeature` は無効化しない。むしろ必須。**
   `Meta.XR.EnvironmentDepth` の `DepthProviderOpenXR` はコンストラクタで `loader.GetLoadedSubsystem<XROcclusionSubsystem>() as MetaOpenXROcclusionSubsystem` を取得し、null ならエラーログを出して `IsSupported == false` になる（`DepthProviderOpenXR.cs` L45–66）。`MetaOpenXROcclusionSubsystem` を生成するのは `AROcclusionFeature`（W11）。つまり **`AROcclusionFeature` は `EnvironmentDepthManager` の下位供給元**であって、競合する代替実装ではない。よって「二重管理」とは呼ばない。
2. **禁止: `AROcclusionManager` / `ARShaderOcclusion` コンポーネントを追加しない。**
   これらを追加すると AR Foundation 側が同じ `XROcclusionSubsystem` を start/stop し、`EnvironmentDepthManager` と**サブシステムのライフサイクルを取り合う**。これが本当の二重管理。シーンに追加しないことを AGENTS 運用ルールとして明記する。
3. **禁止: `AROcclusionFeature.m_EnableHandRemoval` を有効にしない。**
   現状 `0`（`OpenXR Package Settings.asset` L2140）。`EnvironmentDepthManager.RemoveHands` と二重の手除去経路になる。`EnvironmentDepthManager` 側で `RemoveHands = false` 固定にしているので、両方 false で一致させておく。
4. **シェーダは 1 系統に統一する。** ブロックのマテリアルは `EnvironmentDepth/OcclusionLit`（または `EnvironmentDepth/URP/OcclusionUnlit`）のみを使う。AR Foundation の遮蔽シェーダ（`AR/Basic Occlusion` 系）は使わない。
5. **Standalone（Editor/Simulator）では `AROcclusionFeature` が `m_enabled: 0`。** これはそのままにする。Simulator の depth 非供給（W5）と整合する。**Standalone 側を 1 にしない**（Editor で不要なサブシステムを起動しない）。

> 実装時のチェックリスト（`04-implementation-plan.md` のタスク T0 に含める）
> - [ ] `SampleScene` に `AROcclusionManager` コンポーネントが無いこと
> - [ ] `AROcclusionFeature Android` が `m_enabled: 1` のままであること
> - [ ] `EnvironmentDepthManager._removeHands: 0` のままであること
> - [ ] `EnvironmentDepthManager._occlusionShadersMode: 2` のままであること

### 5.5 Simulator（depth なし）フォールバック設計

macOS の Meta XR Simulator は Environment Depth を供給しない（W5: Windows のみ）。これは**設計上の正常系**として扱う。

| 局面 | 期待挙動 |
|---|---|
| 起動 | `EnvironmentDepthManager.IsSupported == false` → 警告ログ 1 回のみ。`TryEnable` は `false` を返す |
| ブロック描画 | 遮蔽シェーダは「深度テクスチャ未受信時は通常描画」にフォールバックする（`EnvironmentOcclusionURP.hlsl` のキーワード未定義時挙動）。**真っ黒やピンクにならないこと**を PlayMode で確認 |
| UI | 影響なし |
| デバッグ表示 | `StatusBanner` ではなく `DebugOverlay`（Editor/Development ビルドのみ）に `Occlusion: unavailable (no depth)` を出す |
| 例外 | **0 件**。`IsSupported` チェックを飛ばして `enabled = true` にすると SDK が `Debug.LogError` を出す（`EnvironmentDepthManager.cs` L164）ので、必ずガードする |

フォールバックの方針: **遮蔽が無いこと以外はフル機能で動く。** 遮蔽は「見た目の品質」であって機能要件ではない、と切り分ける（`wants.md` の要求は「深度を用いたオクルージョンを実装する」であり、非対応環境での代替描画は求めていない）。

### 5.6 将来の visionOS 追加手順（設計が受け入れ可能なことの確認）

1. `MROCKS.Platform.VisionOs` asmdef を追加（`includePlatforms: ["VisionOS"]`）。
2. `VisionOsOcclusionProvider : IOcclusionProvider` を実装。
   - `IsSupported` = ARKit シーン再構成が使えるか（`SceneReconstructionProvider.isSupported` 相当。**Unity 側 API 名は未確認（推測）**）。
   - 実装方式: AR Mesh Manager 相当でメッシュを取得 → `OcclusionMaterial` 相当（PolySpatial の `AR/Basic Occlusion`）を適用（W13/W14）。
   - 手の遮蔽は OS 機能に任せる（`upperLimbVisibility` 既定有効, W13）。**CG 手は使わない**という禁止事項は維持。
3. visionOS 用シーン（`SampleScene.VisionOs.unity`）を作り、`EnvironmentDepthOcclusionProvider` の代わりに `VisionOsSceneMeshOcclusionProvider` を置く（シーン差し替えのみ）。
4. `MROCKS.App` / `MROCKS.Core` は**無変更**。`AppRoot` のシリアライズ参照（`UnityEngine.Object` + `Interface` 属性）が `IOcclusionProvider` を実装したコンポーネントをそのまま受ける。

asmdef の `includePlatforms` により、Quest 実装は visionOS ビルドに含まれず、visionOS 実装は Quest ビルドに含まれない。**ビルド時の切り分けが asmdef で成立する。**

### 5.7 プラットフォーム実装の差し込み方（DI コンテナを使わない）

```csharp
namespace Mrocks.App.Bootstrap
{
    /// 素の参照束。Zenject / VContainer / ECS は導入しない。
    public sealed class PlatformServices : UnityEngine.MonoBehaviour
    {
        // ISDK と同じ流儀: UnityEngine.Object + Interface 属性でシリアライズし、
        // 実行時に interface へキャストする。これで asmdef 依存を切れる。
        [UnityEngine.SerializeField, Oculus.Interaction.Interface(typeof(Mrocks.Platform.IOcclusionProvider))]
        private UnityEngine.Object _occlusionProviderSource;

        [UnityEngine.SerializeField, Oculus.Interaction.Interface(typeof(Mrocks.Platform.IAppLifecycleSource))]
        private UnityEngine.Object _lifecycleSource;

        public Mrocks.Platform.IOcclusionProvider OcclusionProvider { get; private set; }
        public Mrocks.Platform.IAppLifecycleSource Lifecycle { get; private set; }

        private void Awake()
        {
            OcclusionProvider = _occlusionProviderSource as Mrocks.Platform.IOcclusionProvider;
            Lifecycle         = _lifecycleSource as Mrocks.Platform.IAppLifecycleSource;

            if (OcclusionProvider == null)
                UnityEngine.Debug.LogError("[MROCKS] IOcclusionProvider が未設定です。" +
                    "シーンに EnvironmentDepthOcclusionProvider を置き、AppRoot から参照してください。");
            if (Lifecycle == null)
                UnityEngine.Debug.LogError("[MROCKS] IAppLifecycleSource が未設定です。" +
                    "シーンに QuestAppLifecycleSource を置き、AppRoot から参照してください。");
        }
    }
}
```

- `Oculus.Interaction.InterfaceAttribute` は ISDK の公開属性。`Oculus.Interaction` への依存で済む（`MROCKS.App` の参照内）。
- **インストーラの間接層は作らない。** シーンに直接 `EnvironmentDepthOcclusionProvider`（`IOcclusionProvider` 実装）と `QuestAppLifecycleSource`（`IAppLifecycleSource` 実装）を置き、`PlatformServices` から参照する。1 段減らすことで「参照が切れている」ことが Inspector で即座に分かる。
- `EnvironmentDepthOcclusionProvider` / `QuestAppLifecycleSource` はどちらも `MROCKS.Platform.Quest`（A3）の `MonoBehaviour`。**`AppRoot` は型名を知らず、`IOcclusionProvider` / `IAppLifecycleSource` としてだけ扱う。** asmdef の参照（A4 が A3 を参照しない）と整合する。

---

## 6. シーン構成（`SampleScene` の改修後）

```
SampleScene
├── Directional Light                     （既存・維持）
├── Global Volume                          （既存・維持）
├── [BuildingBlock] OVRComprehensiveInteractionRig （既存・_ovrCameraRig を配線）
├── Pointable Canvas Module                （既存・維持。exclusive 設定を確認）
├── UIContainer                            （既存・Grabbable。ToolPanel の親として流用）
│   └── EmptyUIBackplateWithCanvas         （既存。ToolPanel の中身を載せる）
├── GrabBar                                （既存・維持）
├── ISDK_HandGrabInteraction               （既存・維持）
├── PassthroughLayer                       （既存・OVRPassthroughLayer）
├── OVRCameraRig                           （既存。_trackingOriginType: 1 = FloorLevel を維持）
├── EnvironmentDepthManager                （既存。_occlusionShadersMode: 2, _removeHands: 0）
├── Sphere                                 （削除推奨。デモ残骸 + ball-color.mat）
└── MrocksRoot                             ★新規（空 GameObject）
    ├── AppRoot                            AppRoot / PlatformServices / AppStateMachineRunner
    ├── EnvironmentDepthOcclusionProvider  IOcclusionProvider 実装（A3）
    ├── QuestAppLifecycleSource            IAppLifecycleSource 実装（A3）
    ├── QuestRigAutoWiring                 _ovrCameraRig null の実行時ガード（A3）
    ├── Interaction
    │   └── BlockRayRouter                 IsdkBlockRaySource x2 を集約
    ├── WorldRoot                          生成ブロックの親（実行時）
    │   ├── Blocks
    │   └── Preview
    ├── GridRoot                           GridLineRenderer の親
    └── UI
        ├── StartupPanel                   （非アクティブで保持）
        ├── BlockPalettePanel              （右手追従）
        ├── ToolPanel                      （左手前）
        ├── ConfirmDialog                  （モーダル）
        └── StatusBanner
```

**`UIContainer` を流用する理由:** `wants.md` の「ユーザーの目の前へ表示」「設定パネル」は、既にシーンにある `UIContainer`（`Rigidbody` + `Grabbable` + `SphereCollider` + `EmptyUIBackplateWithCanvas`）で要件を満たせる。**作り直さない。**

ただし `UIContainer` は `_throwWhenUnselected: 1`（`SampleScene.unity` L1607）なので、投げると UI が行方不明になる。`ToolPanel` として使う場合は `_throwWhenUnselected: 0` に変更し、`GrabBar` で位置調整できるようにする。

---

## 7. レイヤとマテリアル

### 7.1 レイヤ追加（`TagManager.asset` に追加する。実装フェーズ）

| レイヤ | 用途 | 理由 |
|---|---|---|
| `MrocksBlock` | 配置済みブロック | 配置レイのヒット対象を限定する（UI や手を拾わない） |
| `MrocksPreview` | 配置プレビュー | レイのヒット対象外（`Physics` レイヤマスクで除外） |

現在のレイヤは `Default` / `TransparentFX` / `Ignore Raycast` / `Water` / `UI` のみ（実測 `TagManager.asset` L35–41）。**新しい物理レイヤを 2 つ追加する。**

### 7.2 マテリアル

| 用途 | シェーダ | 理由 |
|---|---|---|
| ブロック本体 | `EnvironmentDepth/OcclusionLit`（SDK 同梱, `Shaders/EnvironmentDepth/OcclusionLit.shader`） | 遮蔽に対応。URP/BiRP 両対応 |
| ブロック（透明度 0% の輪郭） | `EnvironmentDepth/URP/OcclusionUnlit` を `_BaseColor` の α だけ上げて使用 | 0% でも位置が分かるようにする |
| プレビュー | 上記 + 半透明 + 発光 | — |
| グリッド線 | URP Unlit（遮蔽不要） | 線は常に見えていてほしい |

**未確認（推測）:** `OcclusionLit` / `OcclusionUnlit` は `Tags { "RenderType" = "Opaque" }` かつ `Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha` の構成（`OcclusionUnlit.shader` L35–38）。α < 1 の半透明ブロックで描画順の問題が出る可能性がある。出た場合は Shader Graph + `EnvironmentOcclusionURP` サブグラフで Transparent 版を作る。**この検証は Quest 3 実機が必要**（E1）。

---

## 8. 起動と初期化順序

`DefaultExecutionOrder` で順序を固定する。DI フレームワークは使わない。

| 順序 | コンポーネント | 責務 |
|---|---|---|
| -1000 | `QuestRigAutoWiring` | `OVRCameraRigRef._ovrCameraRig` の null 修復 |
| -500 | `PlatformServices` | `IOcclusionProvider` / `IAppLifecycleSource` 解決、`Application.persistentDataPath` 検証 |
| -450 | `AppRoot` | `WorldRepository` 生成、`AppStateMachine` 生成、画面 View の解決 |
| -400 | `BlockRayRouter` | `IsdkBlockRaySource` の収集と優先度解決 |
| -350 | `InputFocusGate` | フォーカス購読（`BlockRayRouter` の後） |
| 0 | 各 View | 表示のみ |
| 100 | `UnsavedChangesWatcher` | ライフサイクルイベント購読（他が初期化された後） |

`Boot` 完了条件: 上記すべての `Awake` が終わり、`Start` で `AppStateMachine.NotifyInitialized()` を呼ぶ（`Boot` → `StartupMenu`）。

---

## 9. 主要な設計判断とその理由（レビュー用）

| 判断 | 理由 | 代替案（却下理由） |
|---|---|---|
| asmdef を 7 本（ランタイム/エディタ 5 + テスト 2）に絞る | MVP に必要な分離は「Core / Abstractions / Quest / App」の 4 層。Editor とテストは慣例上分ける | プラットフォームごとに App を分ける → UI コードが二重管理になる |
| `MROCKS.App` が Quest を参照しない | visionOS 追加時に App が無変更で済む。asmdef の `includePlatforms` で担保 | シーンで直接 `EnvironmentDepthManager` を触る → 分離が崩れる |
| サービスロケータも DI も使わず、`UnityEngine.Object` + `Interface` 属性 | ISDK 標準の流儀。シーンで見える・壊れたら Inspector で分かる | Zenject/VContainer → 依存追加・学習コストが MVP に見合わない |
| 状態機械を純 C# で実装 | EditMode で全遷移をテストできる | MonoBehaviour の状態フラグ → 遷移の網羅テストが書けない |
| ブロック配置のレイ判定を自前計算 | スナップ計算を純関数としてテストできる。UI との干渉も `RayInteractor.State` 1 つで判定できる | セルごとに `RayInteractable` を置く → 数千セルで破綻 |
| オクルージョンは `EnvironmentDepthManager` 一本 | AGENTS.md の指示。`AROcclusionFeature` は下位供給元で競合しない（§5.4） | AR Foundation の `AROcclusionManager` に寄せる → 既存実装を捨てることになる |
