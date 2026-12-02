# 01 — アーキテクチャ（asmdef / 状態機械 / シーン / 既存バグ / プラットフォーム分離）

> **本書の状態:** Phase 8（設計書同期）で実装に合わせて更新済み。**Phase 10〜15（2026-11-30）の変更を反映済み。**
> **2026-12-01 追加（Phase 17 設計）:** §1.1 / §1.2 / §2.1〜§2.3 に床検出の asmdef 追加（`meta.xr.mrutilitykit`）、
> §5.8 に `IFloorSurfaceProvider` / Quest 実装 / World Locking の判断、§6 に `MRUK` のシーン配置、
> §8 に `MrukFloorSurfaceProvider` / `FloorSurfaceService` の実行順、§9 に設計判断、§10 に H9〜H11。
> 設計時の想定と実装が違う箇所は
> **「設計時の想定 → 実装した内容 → 理由」** の 3 点セットで `> **逸脱:**` として明記する。
> 実装の実体は `MROCKS/Assets/Mrocks/` 配下。特に断りのないファイルパスはこのルートからの相対。
> **実機（Meta Quest 3）で動作確認済み。**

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

> **2026-12-01 追加（床検出）:** 床も同じ流儀で分離する。`MROCKS.Platform.Abstractions` に **`IFloorSurfaceProvider`**、
> `MROCKS.Platform.Quest` に **`MrukFloorSurfaceProvider`**（MRUK 依存）。`MROCKS.Core` は MRUK の型を知らず、
> 床を **`FloorRegion`（`Core/Grid`、ワールド座標の多角形）** として受け取る。
> `MROCKS.App` は `IFloorSurfaceProvider` を **interface として**を受け取り、`App` の asmdef に `meta.xr.mrutilitykit` を足さない（§5.8）。

#### 1.1.1 `IWorldClock` を `Core/Storage/` に置いた理由（設計からの逸脱）

| 項目 | 内容 |
|---|---|
| **設計時の想定** | `IWorldClock` は `Platform.Abstractions/IWorldClock.cs`（A2）に置く（§2.1 A2、`04` T3-6） |
| **実装** | `Assets/Mrocks/Runtime/Core/Storage/IWorldClock.cs`。**名前空間は `Mrocks.Platform` のまま**。実装 `SystemWorldClock` も同ファイル |
| **理由** | `WorldRepository`（`Mrocks.Core`）が保存時刻の刻印に `IWorldClock` を使う。Abstractions に置くと **`Core → Platform.Abstractions` という逆依存**が発生し、上の図（1 方向のみ）が壊れる |
| **利用側への影響** | なし。全アセンブリが `MROCKS.Core` を参照するので、`using Mrocks.Platform;` は設計どおりで通る。`MROCKS.Platform.Abstractions` を参照しないテストからも見える |

> **逸脱の判断:** 名前空間よりアセンブリ依存の向きを優先した。型の「所属する層」は名前空間ではなく asmdef で決まる、という本設計の原則（§1.2）に沿っている。

### 1.2 参照してよいパッケージ（実測名）

| パッケージ | asmdef 名（実測） | 使用側 |
|---|---|---|
| Oculus Interaction SDK | `Oculus.Interaction` | `MROCKS.App` / `MROCKS.Tests.*` |
| Oculus Interaction SDK (OVR 連携) | `Oculus.Interaction.OVR` | `MROCKS.Platform.Quest` / `MROCKS.Tests.PlayMode` |
| Meta XR Core SDK | `Oculus.VR` | `MROCKS.Platform.Quest` / `MROCKS.Tests.PlayMode` |
| Meta XR Environment Depth | `Meta.XR.EnvironmentDepth` | `MROCKS.Platform.Quest` / `MROCKS.Tests.PlayMode` |
| **Mixed Reality Utility Kit** | **`meta.xr.mrutilitykit`**（新規・2026-12-01） | **`MROCKS.Platform.Quest` のみ**（`.meta` 無しの asmdef 名で、`com.meta.xr.sdk.all` の推移依存。§5.8） |
| uGUI | `UnityEngine.UI` | `MROCKS.App` / `MROCKS.Tests.PlayMode` |
| TextMeshPro | `Unity.TextMeshPro` | `MROCKS.App`（**参照は残っているが実装では未使用**。§3.5 の理由参照） |
| URP ランタイム | `Unity.RenderPipelines.Universal.Runtime` | `MROCKS.App`（**`BlockRenderDiagnostics` が URP アセットを読むため**。Phase 11 で追加） |
| Unity Test Framework | `UnityEngine.TestRunner` / `UnityEditor.TestRunner` | テスト asmdef のみ |

**参照禁止:** `Unity.XR.Interaction.Toolkit`（削除済み・存在しない）、`Unity.XR.Hands`（推移依存なので直接参照しない）、`Unity.XR.ARFoundation` / `UnityEngine.XR.ARSubsystems`（推移依存なので直接参照しない）、`Unity.XR.CompositionLayers`（同上）。

> `Meta.XR.EnvironmentDepth` は `UnityEngine.XR.ARSubsystems` を内部参照しているが、それは **SDK 側の asmdef 内**の話。こちらの asmdef が直接参照する必要はない。

---

## 2. asmdef 構成

### 2.1 一覧（ランタイム / エディタ 5 本 + テスト 2 本 = 7 本）

| # | asmdef 名 | 配置パス | 参照先 | プラットフォーム | 備考 |
|---|---|---|---|---|---|
| A1 | `MROCKS.Core` | `Assets/Mrocks/Runtime/Core/MROCKS.Core.asmdef` | （なし） | すべて | `noEngineReferences: false`。UnityEngine の math は使う |
| A2 | `MROCKS.Platform.Abstractions` | `Assets/Mrocks/Runtime/Platform.Abstractions/MROCKS.Platform.Abstractions.asmdef` | `MROCKS.Core` | すべて | interface と enum・定数のみ。実装クラスを置かない。**`IWorldClock` は Core 側**（§1.1.1） |
| A3 | `MROCKS.Platform.Quest` | `Assets/Mrocks/Runtime/Platform.Quest/MROCKS.Platform.Quest.asmdef` | `MROCKS.Core`, `MROCKS.Platform.Abstractions`, `Oculus.VR`, `Oculus.Interaction.OVR`, `Meta.XR.EnvironmentDepth`, **`meta.xr.mrutilitykit`**（新規・§5.8） | `Android`, `Editor` | `includePlatforms` で絞る。visionOS ビルドでは自動的に除外される |
| A4 | `MROCKS.App` | `Assets/Mrocks/Runtime/App/MROCKS.App.asmdef` | `MROCKS.Core`, `MROCKS.Platform.Abstractions`, `Oculus.Interaction`, `UnityEngine.UI`, `Unity.TextMeshPro`, **`Unity.RenderPipelines.Universal.Runtime`** | すべて | **Quest 実装を知らない**。`Unity.RenderPipelines.Universal.Runtime` は `BlockRenderDiagnostics` が URP アセット（レンダラー / `RenderQueue`）を読むため（Phase 11 で追加） |
| A5 | `MROCKS.Editor` | `Assets/Mrocks/Editor/MROCKS.Editor.asmdef` | `MROCKS.Core`, `MROCKS.App`, `MROCKS.Platform.Quest` | `Editor` | asmdef のみ存在（C# はまだ無い。§2.4） |
| A6 | `MROCKS.Tests.EditMode` | `Assets/Mrocks/Tests/EditMode/MROCKS.Tests.EditMode.asmdef` | `MROCKS.Core`, `MROCKS.Platform.Abstractions`, `MROCKS.Platform.Quest`, `MROCKS.App`, **`Oculus.VR`**, `Oculus.Interaction`, **`Meta.XR.EnvironmentDepth`**, **`meta.xr.mrutilitykit`**（新規・§5.8.4）, `UnityEngine.TestRunner`, `UnityEditor.TestRunner` | `Editor` | `nunit.framework.dll` を precompiledReferences に。`Oculus.VR` は `ScenePermissionGate` の権限型、`Meta.XR.EnvironmentDepth` は `OcclusionShaderKeywordTests` が SDK の enum / キーワード名を直接検証するため（Phase 14–15 で追加）。`meta.xr.mrutilitykit` は床の変換関数のテスト用 |
| A7 | `MROCKS.Tests.PlayMode` | `Assets/Mrocks/Tests/PlayMode/MROCKS.Tests.PlayMode.asmdef` | `MROCKS.Core`, `MROCKS.App`, `MROCKS.Platform.Abstractions`, `MROCKS.Platform.Quest`, `Oculus.Interaction`, `Oculus.Interaction.OVR`, `Oculus.VR`, `Meta.XR.EnvironmentDepth`, **`meta.xr.mrutilitykit`**（新規・§5.8.4）, `UnityEngine.UI`, `UnityEngine.TestRunner` | **制限なし**（`includePlatforms: []`） | 同上。`meta.xr.mrutilitykit` は `FloorProvider_SmokeTests` が `MRUK.Instance.EnableWorldLock` を実測で読むため |

> **逸脱（A6 / A7 の参照）:** 設計時の A6 は `MROCKS.App` を参照していなかったが、実装では UI / Applier / PlacementGate を EditMode で検証するため **`MROCKS.App` と `Oculus.Interaction` を追加**した。A7 も設計時の「`Android`, `Editor`（任意）」ではなく **`includePlatforms: []`（全プラットフォーム）** にした（PlayMode テストは Editor でしか走らせていないが、asmdef で絞ると `UNITY_INCLUDE_TESTS` との組み合わせで CI 側の取り回しが悪くなるため）。

> **A2 の実体（実装後）:** `IOcclusionProvider.cs` / `IAppLifecycleSource.cs` / `IPlatformInfo.cs` / `OcclusionMode.cs` / **`OcclusionDiagnostics.cs`** / **`OcclusionGlobals.cs`** の **6 ファイル**。設計時は「interface のみ」だったが、`OcclusionMode`（enum）と、シェーダ名・グローバルプロパティ名の定数（`OcclusionGlobals.OcclusionEnabledProperty = "_OcclusionEnabled"`）と診断用 DTO（`OcclusionDiagnostics`）を含む。`IWorldClock` は §1.1.1 の理由で Core に移った。
>
> **2026-12-01 追加:** 床の供給元として **`IFloorSurfaceProvider.cs` / `FloorSurfaceSnapshot.cs` / `FloorSurfaceStatus.cs` の 3 ファイル**を足す（合計 9 ファイル。§5.8）。
> `FloorSurfaceSnapshot` は `Core.Grid.FloorRegion` を返すので、`Platform.Abstractions` は `MROCKS.Core` を参照する（既存の参照のまま）。
>
> **`OcclusionGlobals` を Abstractions に置く理由:** シェーダ名・プロパティ名は描画側（`MROCKS.App`）と供給側（`MROCKS.Platform.Quest`）の両方が知る必要がある。`Platform.Quest` から `MROCKS.App` を参照すると依存が逆流するため、共通の下位層に定数だけ置いた。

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
    "Meta.XR.EnvironmentDepth",
    "meta.xr.mrutilitykit"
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

> **`meta.xr.mrutilitykit` を足した理由（2026-12-01・§5.8）:** 床検出（`MRUK.Instance` / `MRUKRoom.FloorAnchors` /
> `MRUKAnchor.PlaneBoundary2D`）を `MROCKS.Platform.Quest` に閉じ込めるため。
> **asmdef 名は `meta.xr.mrutilitykit`**（`Library/PackageCache/com.meta.xr.mrutilitykit@26f06c35cd18/meta.xr.mrutilitykit.asmdef` L2 で実測）。
> **`manifest.json` には追加しない。** `com.meta.xr.mrutilitykit` 209.0.0 は `com.meta.xr.sdk.all` の**推移依存（depth 1）**として
> 既に入っている（`Packages/packages-lock.json` L3–L14）。`AGENTS.md` の「推移依存に直接バージョン指定しない」に従い、
> asmdef の `references` に**名前だけ**書く（バージョンは書かない）。

> **A3 の参照追加はここだけ。`MROCKS.App`（A4）には `meta.xr.mrutilitykit` も `MROCKS.Platform.Quest` も足さない。**
> `AppRoot` は `IFloorSurfaceProvider` を `UnityEngine.Object` + `Interface` 属性で受ける（§5.8.3）。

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
    "Unity.TextMeshPro",
    "Unity.RenderPipelines.Universal.Runtime"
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

> **`Unity.RenderPipelines.Universal.Runtime` を足した理由（Phase 11）:** `App/Diagnostics/BlockRenderDiagnostics.cs` が
> `UniversalRenderPipelineAsset` / `ScriptableRenderer` / `RenderQueueRange` を読んで「URP がどう設定されているか」を
> 実機ログに出すため。これが無いと「エディタでは描画されるが実機では描かれない」を診断できない。

**A6 `MROCKS.Tests.EditMode`**（`com.unity.test-framework` を manifest に足さないための必須設定）

```json
{
  "name": "MROCKS.Tests.EditMode",
  "rootNamespace": "Mrocks.Tests.EditMode",
  "references": [
    "MROCKS.Core",
    "MROCKS.Platform.Abstractions",
    "MROCKS.Platform.Quest",
    "MROCKS.App",
    "Oculus.VR",
    "Oculus.Interaction",
    "Meta.XR.EnvironmentDepth",
    "meta.xr.mrutilitykit",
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

> **`meta.xr.mrutilitykit` を A6 に足した理由（2026-12-01）:** `MrukFloorSurfaceProvider` の
> 「`MRUKRoom` から `FloorRegion` へ変換する純関数」を EditMode で固定するため（`MRUKRoom` を実際に組み立てるのではなく、
> **`Vector2[]` を受け取る変換関数**を公開して固定する。§5.8.4）。MRUK の型名を**テストから直接書ける**ようにする。

> **`Oculus.VR` / `Meta.XR.EnvironmentDepth` を足した理由（Phase 14–15）:** `ScenePermissionGate` は
> `OVRPermissionsRequester.Permission.Scene` を扱い、`OcclusionShaderKeywordTests` は SDK の
> `OcclusionShadersMode` enum と `SOFT_OCCLUSION` / `HARD_OCCLUSION` のキーワード名を**直接**検証する（文字列の写し間違いを防ぐ）。
> PlayMode 側は元から両方参照している。

### 2.2.1 `csc.rsp`（設計書に無かった追加ファイル）

`Assets/Mrocks/Runtime/App/csc.rsp` は **1 行だけ**:

```
-warnaserror:CS8509
```

**意図:** `ConfirmReason` / `ConfirmDecisionKind` に対する switch **式**（既定ラベル無し）が全値を扱っていない場合に
CS8509（警告）を**エラーへ昇格**させる。「確認ダイアログの理由を増やしたのに分岐を書き忘れる」＝
レビュー B-1（`ResetOrigin` の「実行」が黙って保存に落ち、ダイアログが固まる）の障害機序を**コンパイルで止める**。

| 試した手段 | 実測結果 |
|---|---|
| `default:` を外した switch **文** | CS0161（全パス return 無し）でビルド不能。**enum 追加の検出にはならない** |
| `#pragma warning error CS8509` | **CS1634: Expected 'disable' or 'restore'**。`#pragma warning` に `error` は書けない |
| switch 式 + asmdef ローカル `csc.rsp` の `-warnaserror:CS8509` | **採用。enum 追加で CS8509 ×5 のビルド失敗を実測**（`findings.md` §16 実測メモ） |

**落とし穴（実測）:**
- `csc.rsp` に**コメントを書けない**。行頭 `//` も `#` も「オプション」として解釈され **CS2007: Unrecognized option** になる。理由は `.cs` の XML doc に書く。
- `csc.rsp` は **asmdef と同じフォルダに置くとその asmdef にだけ**効く。`MROCKS.App` の `csc.rsp` は `MROCKS.Core` に影響しない。
- 同じ仕組みを使う別アセンブリを足すときは、そこにも `csc.rsp` が必要。

### 2.2.2 ディレクトリ構成（設計からの逸脱の要約）

> **逸脱（旧 §2.3）:** 設計時は `App/State/`・`Screens/`・`PlatformServices.cs`・`Assets/Mrocks/UI/`（プレハブ）を前提にしていたが、
> 実装では `App/State/` も `PlatformServices` も `Screens/` も `UI/`（プレハブ置き場）も存在しない。
> 状態機械の駆動は `AppRoot` が直接行い、UI はコードで構築する（`03` §3.2.1）。
> 実体は次の §2.3 のとおり。

### 2.3 ディレクトリ構成（`Assets/Mrocks/` 配下・実測）

```
Assets/Mrocks/
├── Runtime/
│   ├── Core/                          [A1 MROCKS.Core]
│   │   ├── AssemblyInfo.cs            InternalsVisibleTo("MROCKS.Tests.EditMode")
│   │   ├── Spec/
│   │   │   ├── BlockSpec.cs           辺6段階・9色・透明度・MaxBlocksPerWorld の正典
│   │   │   ├── GridSpec.cs            CellSize / 表示範囲 / SnapEpsilonCells
│   │   │   └── PaletteSpec.cs         9色の sRGB hex（表示名は App/Localization 側）
│   │   ├── Model/
│   │   │   ├── BlockData.cs            Clone() / HasSameBounds() / IsValid()
│   │   │   ├── WorldData.cs
│   │   │   ├── BlockEdgeMeters.cs     辺 6 段階の enum
│   │   │   ├── BlockColorId.cs        9 色の enum
│   │   │   └── Int3.cs                セル座標 / セル数
│   │   ├── Grid/
│   │   │   ├── GridFrame.cs           原点 + セル変換 + ScaleFor
│   │   │   ├── GridSnapper.cs         スナップ計算（純関数）
│   │   │   ├── GridRebase.cs          原点再設定の再量子化 + RebaseWorld
│   │   │   ├── FloorRegion.cs         ★新規: 検出した床（ワールド座標の多角形）
│   │   │   └── PlacementReachability.cs ★新規: 床の内側 / 面で接する の判定（純ロジック）
│   │   ├── Session/
│   │   │   ├── WorldSession.cs        BeginNew / BeginLoaded / **BeginRestored** / IsDirty
│   │   │   └── AppStateMachine.cs     状態機械（純ロジック）
│   │   ├── Storage/
│   │   │   ├── WorldRepository.cs     JSON 保存/読込/列挙/削除/オートセーブ
│   │   │   ├── WorldFileModel.cs      JSON DTO（スキーマ正典）
│   │   │   ├── WorldFileMapper.cs     WorldData ↔ DTO、構造検証、mm 変換
│   │   │   ├── WorldMigration.cs      バージョン移行（v1 のみ）
│   │   │   ├── WorldSummary.cs        一覧の 1 行
│   │   │   ├── LoadResult.cs          読込結果 + LoadStatus
│   │   │   └── IWorldClock.cs         ★設計では Abstractions。§1.1.1
│   │   └── Contracts/
│   │       └── IBlockRaySource.cs     入力の抽象（※A4 からも見える）
│   ├── Platform.Abstractions/         [A2]
│   │   ├── IOcclusionProvider.cs
│   │   ├── OcclusionMode.cs           Off / Soft / Hard
│   │   ├── OcclusionGlobals.cs        ★"_OcclusionEnabled" の定数（App と Quest の共有）
│   │   ├── OcclusionDiagnostics.cs    ★診断 DTO / IOcclusionDiagnosticsSource
│   │   ├── IFloorSurfaceProvider.cs   ★新規: 床面の供給元（§5.8）
│   │   ├── FloorSurfaceSnapshot.cs    ★新規: interface の戻り値（多角形 + 状態 + 理由）
│   │   ├── FloorSurfaceStatus.cs      ★新規: Detected / Fallback / Unavailable
│   │   ├── IAppLifecycleSource.cs     フォーカス / 中断 / HMD 脱着
│   │   └── IPlatformInfo.cs
│   ├── Platform.Quest/                [A3]
│   │   ├── AssemblyInfo.cs
│   │   ├── Occlusion/
│   │   │   ├── EnvironmentDepthOcclusionProvider.cs
│   │   │   ├── ScenePermissionGate.cs        ★USE_SCENE 権限の状態機械（純ロジック）
│   │   │   └── DepthWaitScheduler.cs         ★深度待ちの間引き / タイムアウト警告（純ロジック）
│   │   ├── Floor/
│   │   │   ├── MrukFloorSurfaceProvider.cs   ★新規: MRUK から床ポリゴンを読む（MRUK 依存はここだけ）
│   │   │   └── MrukFloorGeometryMapper.cs    ★新規: MRUKAnchor.PlaneBoundary2D → FloorRegion（純関数）
│   │   ├── Lifecycle/
│   │   │   └── QuestAppLifecycleSource.cs
│   │   ├── Rig/
│   │   │   └── QuestRigAutoWiring.cs  _ovrCameraRig null の実行時ガード
│   │   └── QuestPlatformInfo.cs
│   └── App/                           [A4]
│       ├── AssemblyInfo.cs
│       ├── csc.rsp                    ★ -warnaserror:CS8509（§2.2.1）
│       ├── Bootstrap/
│       │   └── AppRoot.cs             ★アプリの唯一のエントリポイント（§3.6）
│       ├── Interaction/
│       │   ├── IsdkBlockRaySource.cs
│       │   ├── TriggerLatch.cs
│       │   ├── BlockRaySelector.cs    ★選択規則（純ロジック）
│       │   ├── BlockRayRouter.cs      薄いラッパー
│       │   ├── BlockPlacementPlanner.cs ★配置/削除の判定（純ロジック）
│       │   ├── BlockPlacementController.cs
│       │   ├── BlockPreviewVisual.cs
│       │   ├── DeleteHighlightPlanner.cs  ★削除モードの表示内容（純ロジック）
│       │   └── DeleteHighlightVisual.cs   ★赤球ポインタ + 赤い加算輪郭
│       ├── Visuals/
│       │   └── HandVisualVisibility.cs    ★CG の手を既定で非表示（§7.3）
│       ├── Diagnostics/
│       │   └── BlockRenderDiagnostics.cs  ★実機描画診断（[MROCKS][DIAG]）
│       ├── World/
│       │   ├── BlockView.cs
│       │   ├── BlockViewPool.cs       + BlockMaterials（シェーダ名・マテリアル生成）
│       │   ├── BlockMaterialCache.cs   ★色 × 透明度の遅延キャッシュ（MPB 廃止）
│       │   ├── BlockAppearanceResolver.cs
│       │   ├── WorldRenderPlanner.cs  描画手順（純ロジック）
│       │   ├── WorldRenderer.cs
│       │   ├── GridLineSpec.cs        162 本の線分定義（床のみ）
│       │   ├── GridLineClipper.cs     ★新規: 矩形の線分を床ポリゴンでクリップ（純関数・§1.6.5）
│       │   ├── GridMeshBuilder.cs     Create（Lines）/ CreateRibbon（板。既定）
│       │   ├── GridLineRenderer.cs    主線・補助線の 2 ドローコール
│       │   ├── OriginMarkerRenderer.cs
│       │   ├── FloorSurfaceService.cs ★新規: provider + フォールバック + トースト理由（§1.6.4）
│       │   └── MrocksLayers.cs        MrocksBlock / MrocksPreview
│       ├── UI/
│       │   ├── PanelView.cs           全パネル共通の土台（抽象）
│       │   ├── UiFactory.cs           uGUI 要素のコード生成
│       │   ├── UiFont.cs              OS フォントの動的生成
│       │   ├── PanelPlacement.cs
│       │   ├── PanelSlotPlanner.cs    ★新規: 重ならない位置の選択（純関数・§3.8）
│       │   ├── PanelSlot.cs           ★新規: パネルの視野矩形（Transform 非依存）
│       │   ├── UIFollow.cs
│       │   ├── StartupPanelView.cs
│       │   ├── BlockPalettePanelView.cs
│       │   ├── ToolPanelView.cs
│       │   ├── OcclusionModeLabel.cs  ★「遮蔽: ソフト / ハード / オフ / 使えません」の文言
│       │   ├── FloorStatusLabel.cs    ★新規: 「床が未検出」トーストの文言（§1.6.4）
│       │   ├── ConfirmDialogView.cs
│       │   ├── StatusBannerView.cs
│       │   ├── ConfirmResponse.cs     ★理由×ボタン → 操作の対応表（§3.7）
│       │   └── ConfirmDecisionApplier.cs ★状態機械操作の唯一の経路（§3.7）
│       └── Lifecycle/
│           ├── UnsavedChangesWatcher.cs
│           ├── AutosaveThrottle.cs    スロットル判定（純ロジック）
│           ├── AutosaveCleanup.cs     ★破棄時のオートセーブ削除（§3.7）
│           ├── PlacementGate.cs       ★モーダル中の配置防止（純ロジック）
│           └── InputFocusGate.cs
├── Resources/                         ★シェーダ 4 本。ビルドに必ず含める（§7.2）
│   ├── MrocksBlockOccluded.shader     MROCKS/BlockOccluded
│   ├── MrocksBlockOutline.shader      MROCKS/BlockOutline
│   ├── MrocksPreviewGlow.shader       MROCKS/PreviewGlow
│   └── MrocksUnlit.shader             MROCKS/Unlit
├── Editor/
│   └── MROCKS.Editor.asmdef           [A5] C# はまだ無い（0 ファイル）
├── Tests/
│   ├── EditMode/                      [A6] 477 テスト / 35 クラス + Fakes 3 本
│   └── PlayMode/                      [A7] 27 テスト / 5 クラス
├── Materials/                         BlockLit.mat / BlockOutline.mat / GridLine.mat（実行時は使わない。§7.2）
└── Prefabs/
    └── BlockCube.prefab               1m Cube（レイヤ 8 = MrocksBlock）
```

> **規模（実測）:** `Runtime/` の `.cs` は **77**、`Tests/` は **43**（EditMode 35 + PlayMode 5 + Fakes 3）、`Editor/` は **0**、`Resources/` のシェーダは **4**。

> **逸脱（`Assets/Mrocks/UI/`）:** 設計時は `UI/`（プレハブ置き場）を作る前提だったが、パネルの中身は
> `BlockSpec` と実行時データから生成する必要があるため、**プレハブを置かずコードで構築**する（`03` §3.2）。
> 土台だけは既存の `EmptyUIBackplateWithCanvas.prefab`（`Assets/InteractionSDK/`）をシーンにインスタンス化して使う。

> `IBlockRaySource` を `Core/Contracts` に置く理由: `MROCKS.App` の中で「レイの供給元」を差し替え可能にするため。Unity 固有型（`Ray`）を使うので厳密には「純ロジック」ではないが、`UnityEngine` の math と `Ray` は Core の参照範囲内に収まる。ISDK 型は **App 側の実装クラスに閉じ込める**（Core が `Oculus.Interaction` を参照しない）。

### 2.4 `MROCKS.Editor` の現状

**asmdef のみ存在し、C# ファイルは 0 本。** 設計時の「検証メニュー・シーン診断」は未実装。
シーン整合性の検証は EditMode の `SceneSmokeTests` / PlayMode のスモークテストが担っている（`04` §3）。

---

## 3. 画面・モード遷移

### 3.1 状態一覧

| 状態 | 種別 | 責務 | 表示 |
|---|---|---|---|
| `Boot` | 一時 | `AppRoot` の初期化（サービス束ね、保存ディレクトリ作成、最後のワールド一覧取得） | なし（黒 + スプラッシュ） |
| `StartupMenu` | 定常 | 起動ウィンドウ。新規作成 / 保存済み読込 / 終了 | `StartupPanel` をユーザー正面 1.5m |
| `WorldLoading` | 一時 | ファイル読込 + ブロック生成。失敗時は `StartupMenu` にエラー表示で戻る | `StatusBanner`（Loading） |
| `WorldEditing` | 定常 | 編集モード本体。配置 / パレット / グリッド / 遮蔽 SOFT↔HARD / 原点 / 保存 / 離脱 | `BlockPalettePanel` + `ToolPanel` + ワールド |
| `Confirming` | モーダル | 確認ダイアログ。背面の状態は保持（`WorldEditing` or `StartupMenu`） | `ConfirmDialog` |
| `Saving` | 一時 | 原子的書き込み。成功で `IsDirty = false` | `StatusBanner` |
| `Quitting` | 一時 | プラットフォーム終了要求 | — |

`Confirming` は **オーバーレイ**（`AppStateMachine.Modal` として別レイヤに持つ）。これにより「ダイアログを閉じたら元の状態へ戻る」が単純になる。

### 3.2 遷移表

| From | イベント | Guard | To | 副作用 |
|---|---|---|---|---|
| `Boot` | 初期化完了 | 保存ディレクトリが作れた | `StartupMenu` | `StartupPanel` を正面に配置、ワールド一覧を読み直す || `Boot` | 初期化失敗 | — | `Boot` | `StatusBanner` にエラー（ループしない。再試行ボタン） |
| `StartupMenu` | `NewWorldPressed` | — | `WorldEditing` | 空 `WorldData` を生成、原点 = 現在の足元（**`AtFeetOnFloor(頭の XZ, 検出した床の高さ)`**。Phase 23）、`IsDirty = false` |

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
| `Confirming(*Stack*)` | `DiscardAndContinue` | — | 元の遷移先 | `IsDirty = false`、変更破棄、**そのワールドのオートセーブも削除**（§3.7） |
| `Confirming(*Stack*)` | `Cancel` | — | 元の状態 | — |
| `WorldEditing` | `OnApplicationPause(true)` | `IsDirty == true` | `WorldEditing`（状態は変えない） | **復旧用オートセーブ**を書く。`ResumeNoticePending = true` |
| `WorldEditing` | `InputFocusLost` | — | 同状態 | 入力の受付を止める（`BlockRayRouter.SetInputEnabled(false)`） |
| `WorldEditing` | `InputFocusAcquired` | `ResumeNoticePending` | 同状態 | `StatusBanner` に「未保存の変更があります（自動復旧ファイルを保存しました）」 |
| `WorldEditing` | `HeadsetRemoved` | `IsDirty == true` | 同状態 | 復旧用オートセーブ |
| `WorldEditing` | `ResetOriginRequested` | — | `Confirming(ResetOrigin)` | — |
| `Confirming(ResetOrigin)` | `ApproveResetOrigin` | — | `WorldEditing` | 原点を現在位置へ更新 + 既存ブロック再配置 + `IsDirty` 更新 |
| `Confirming(ResetOrigin)` | `Cancel` | — | `WorldEditing` | — |
| `WorldEditing` | `OcclusionModeChanged(Soft \| Hard)` | — | **同状態（遷移しない）** | `AppRoot.SetOcclusionMode` → `IOcclusionProvider.TryEnable`。**要求値は成否に関わらず保持**（§5.4.2）。結果をトースト。`Off` は UI に無い（コードからのみ） |
| **`StartupMenu`** | **起動時のオートセーブ検出** | オートセーブが 1 件以上あり、まだ 1 度も尋ねていない | **`Confirming(RestoreAutosave)`（背面は `StartupMenu`）** | `PendingAutosaveWorldId` に「最新 1 件」のワールド ID を入れる。**自動では復元しない**（W-7） |
| `Confirming(RestoreAutosave)` | `ApproveRestoreAutosave` | 読込成功 | `WorldEditing` | `TryLoadAutosave` → `WorldSession.BeginRestored`（**`IsDirty = true` で開始**）→ `EnterEditingWithRestoredWorld`。読込後オートセーブを削除 |
| `Confirming(RestoreAutosave)` | `ApproveRestoreAutosave` | 読込失敗 | `StartupMenu` | トースト「読み込めませんでした。破棄しました」。オートセーブを削除 |
| `Confirming(RestoreAutosave)` | `DeclineRestoreAutosave` | — | `StartupMenu` | **そのオートセーブを削除**（`Cancel` とは別物。「捨てる」意思表示） |
| `Confirming(RestoreAutosave)` | `Cancel` | — | `StartupMenu` | 何もしない（ファイルは残る。次回起動でまた聞く） |

> **追加行（`RestoreAutosave`）の背景:** `wants.md` は「保存せずに終了したら警告」を求めるが、Quest では
> OS 起因の終了でダイアログを出せない（E10）。そこで「OS 中断時に復旧用オートセーブを書き、次回起動時に
> **ユーザーの明示操作で**復元する」導線を追加した（ユーザー決定 2026-11-29、`03` §5.3 の W-7）。
> 状態機械の変更点は `ConfirmReason.RestoreAutosave` と下表のメソッド／イベント。

> 「離脱」= 編集モードを抜けて起動メニューへ戻る操作。「終了」= アプリを閉じる操作。`wants.md` の「保存せずにゲームを終了・もしくはワールド編集モードを終了する場合は警告」は両方に対応する。

### 3.3 状態機械の型（C#・実装後の実体）

`Assets/Mrocks/Runtime/Core/Session/AppStateMachine.cs` の実体。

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
        ResetOrigin,          // 破壊的だが未保存フラグとは無関係の確認
        RestoreAutosave       // ★追加（W-7）。起動時にだけ出る「復元する / 復元しない」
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
        public ConfirmReason? Modal { get; private set; }         // null でなければモーダル表示中
        public PendingAction Pending { get; private set; } = PendingAction.None;
        public string RequestedWorldId { get; private set; }      // ★読込対象（NotifyLoadFinished まで保持）
        public string PendingAutosaveWorldId { get; private set; } // ★RestoreAutosave の対象
        public bool IsConfirming => Modal.HasValue;

        public event System.Action<AppState, AppState> StateChanged;   // (from, to)
        public event System.Action<ConfirmReason> ConfirmRequested;
        public event System.Action ConfirmClosed;
        public event System.Action QuitRequested;
        public event System.Action OriginResetApproved;
        public event System.Action<string> RestoreAutosaveApproved;    // ★引数 = worldId
        public event System.Action<string> RestoreAutosaveDeclined;    // ★引数 = worldId
        public event System.Action DiscardApproved;                    // ★「保存せずに閉じた」を区別する

        public void NotifyInitialized(bool success);
        public void RequestNewWorld();
        public void RequestLoadWorld(string worldId);
        public void NotifyLoadFinished(bool success);
        public void RequestSave();
        public void NotifySaveFinished(bool success);
        public void RequestLeaveWorld(bool isDirty);
        public void RequestQuit(bool isDirty);
        public void RequestResetOrigin();
        public bool RequestRestoreAutosave(string worldId);        // ★追加。開けたら true
        public void ResolveConfirm(bool save, bool discard);       // Leave / Quit 用
        public void ApproveResetOrigin();                          // ResetOrigin 用
        public void ApproveRestoreAutosave();                      // ★RestoreAutosave 用
        public void DeclineRestoreAutosave();                      // ★RestoreAutosave 用（捨てる）
        public void CancelConfirm();
        public void EnterEditingWithRestoredWorld();               // ★復元経由で WorldEditing へ
    }
}
```

`RequestLeaveWorld(bool isDirty)` / `RequestQuit(bool isDirty)` のように **dirty を外から渡す**。状態機械がセッションを参照しないので EditMode テストが容易。

**設計から追加された API とその理由:**

| 追加 | 理由 |
|---|---|
| `ConfirmReason.RestoreAutosave` | 起動時の「復元しますか？」を既存のモーダル機構に載せる。`ResetOrigin` と同じ「はい / いいえ」で `ResolveConfirm`（保存 / 破棄）は使わない |
| `PendingAutosaveWorldId` + `RestoreAutosaveApproved` / `Declined` | 状態機械はファイル I/O を持たない。**対象 ID だけ**を持ち、読み書きは購読側（`AppRoot`）の責務にする |
| `DiscardApproved` | `ConfirmClosed` だけでは「保存して閉じた」のか「破棄して閉じた」のか区別できず、破棄時のオートセーブ削除（FIX-D）を差し込めない |
| `RequestedWorldId` | `RequestLoadWorld` の引数を `NotifyLoadFinished` まで保持する。従来は呼び出し側が覚えていた |
| `EnterEditingWithRestoredWorld()` | `RequestNewWorld` と同じ遷移だが「セッションは購読側が先に用意済み」であることを名前で示す |
| `ResolveConfirm` が `ResetOrigin` / `RestoreAutosave` を**警告して拒否** | B-1 の実障害（`ResetOrigin` の「実行」が `ResolveConfirm` に落ちてダイアログが固まる）の再発防止を状態機械側でも二重に持つ |

> **不正遷移の扱い:** 例外を投げず `Debug.LogWarning` を出して無視する（UI の二度押し・ライフサイクルイベントの重複でアプリが止まらないことを優先）。
> `IsConfirming` 中の `RequestSave` / `RequestLeaveWorld` / `RequestQuit` / `RequestResetOrigin` はすべて無視する。

**`WorldSession.BeginRestored`（追加 API）:**

```csharp
public void BeginRestored(WorldData world)   // IsDirty = true で開始する
```

オートセーブは「保存されていない変更そのもの」なので、復元直後に `IsDirty == false` だと終了時に警告が出ず、**復元した内容が黙って失われる**。
実装は「保存済みスナップショットを『同じ ID・同じ Frame・ブロック 0 個』の仮想ワールドとして記録し、現状と比較させる」だけ（指紋方式をそのまま使う）。
**ブロック 0 個のワールドを復元した場合は `IsDirty == false` になる**が、それは正しい（保存すべき内容が無い）。

### 3.4 画面の生成タイミング（T=遷移直後・実装後の実測）

| 画面 | 生成 | 配置（実装値） |
|---|---|---|
| `StartupPanel` | `StartupMenu` 進入時にアクティブ化 | `PanelPlacement.PlaceInFront(eye, 1.5f)`（`AppRoot._startupPanelDistance = 1.5`）。以後 `UIFollow` が **60° 超 or 位置ずれ 0.35m 超**で再配置（0.5 秒スロットル） |
| `BlockPalettePanel` | `WorldEditing` 進入時にアクティブ化 | 目線から前方 0.45m・右 0.30m・下 0.22m（`AppRoot.PlaceHandsPanels`）。**手の Transform は型参照できない**（`Oculus.VR` を参照しない）ため目線基準で左右に振り分ける |
| `ToolPanel` | `WorldEditing` 進入時にアクティブ化 | 同上の左 0.30m |
| `ConfirmDialog` | `Confirming` 進入時 | **目の前 0.7m**（`AppRoot.OnConfirmRequested`）。どのパネルより手前。背面の入力は `BlockRayRouter.SetInputEnabled(false)` で停止 |
| `StatusBanner` | 常駐 | 目線下 0.28m・距離 1.2m（`UIFollow.BannerDistance` / `BannerDropMeters`）。3 秒保持 + 0.35 秒フェード |

> **逸脱:** 設計時は `BlockPalettePanel` を「右手追従（`HandPaletteFollow`）」、`ToolPanel` を「`UIContainer` の子として左手前」としていた。
> 実装では **`HandPaletteFollow` を作らず**、`UIContainer` の子にもしていない。理由: (1) ISDK の手の Transform を `MROCKS.App` から型参照できない、
> (2) `UIContainer` の `Grabbable` は `_throwWhenUnselected: 0` に変更済みだが、パネルを掴んで動かす操作は Ray/Poke の入力と競合するため MVP では
> 起動時の位置決めだけにした。**パネルは掴んで動かせる**（`Grabbable` は残っている）。

> **`UIContainer._throwWhenUnselected`:** シーン実測で **`0`** に変更済み（設計時の指示どおり。投げても UI が行方不明にならない）。
> `UIContainer` はシーン root のまま残っており、`ToolPanel` の親にはしていない。

### 3.5 UI 技術の選定（実装後の確定事項）

| 論点 | 実装 | 理由 |
|---|---|---|
| テキスト | **レガシー uGUI `Text`**（`UnityEngine.UI.Text`） | このプロジェクトには `TMP_Settings` も `Assets/TextMesh Pro/` も存在しない（実測）。`TextMeshProUGUI` を置くと TMP が「Settings asset not found」で描画を止め、さらに **TMP Importer ダイアログで Editor が止まる**。MVP では uGUI 標準で足りる |
| 日本語フォント | `Font.CreateDynamicFontFromOSFont(string[], int)` で **OS フォントから動的生成**（`UiFont`） | レガシー `Text` はフォントアセットを要求するが、日本語を含むフォントアセットを同梱していない。候補は `Hiragino Sans`（macOS）→ `Noto Sans CJK JP` → `Droid Sans Fallback`（Android）→ `sans-serif` の順。**解決に失敗したらキャッシュせず次回リトライ**（起動直後は `null` を返すことがある） |
| `Unity.TextMeshPro` 参照 | asmdef に**残っている** | 実際には未使用。外すと将来 TMP へ移行するときに asmdef を触ることになるので、MVP では残した（**課題**: 未使用参照として整理するか判断） |
| レイアウト | `LayoutGroup` を使わず **アンカー + `anchoredPosition` で明示配置** | `LayoutGroup` は再構築が 1 フレーム遅れ、PlayMode テストで位置検証が不安定になる。パネル寸法は固定なので手計算で足りる（例外: ワールド一覧の `ScrollRect` の中身だけは `VerticalLayoutGroup`） |

### 3.6 `AppRoot` の責務（アプリの唯一のエントリポイント）

`Assets/Mrocks/Runtime/App/Bootstrap/AppRoot.cs`。**`MonoBehaviour` はこれ 1 つが全体を束ねる。**

| 責務 | 内容 |
|---|---|
| サービス束ね | `WorldRepository` / `WorldSession` / `AppStateMachine` を生成。`IOcclusionProvider` / `IAppLifecycleSource` は `UnityEngine.Object` + `Oculus.Interaction.InterfaceAttribute` で受け取り、実行時に interface へキャスト（`PluginServices` 相当の別クラスは**作らなかった**） |
| 状態機械の駆動 | `AppStateMachine` の全イベントを購読し、画面の表示切替・ワールドの生成/読込/保存・入力の有効化を実行 |
| 画面の表示制御 | `SetVisible` を呼ぶのは `AppRoot` だけ。各 View は「自分を隠す」判断をしない（非アクティブで置かれたパネルは `Awake` が走らないため） |
| 確認ダイアログの適用 | `ConfirmDecisionApplier.Apply` を通してのみ状態機械を操作する（§3.7） |
| 参照解決 | 未設定のシーン参照は `FindAnyObjectByType` で解決（Inspector 配線漏れでも起動する） |

**公開 API（UI から呼ばれる）:** `RequestNewWorld` / `RequestLoadWorld` / `RequestSave` / `RequestLeaveWorld` / `RequestQuit` / `RequestResetOrigin` / `SetGridVisible` / `SetOcclusionMode(OcclusionMode)` / `TryEnableOcclusion`。
**診断用の公開プロパティ:** `StateMachine` / `Session` / `Repository` / `OcclusionProvider` / `OcclusionMode` / `OcclusionEnableResult` / `Lifecycle` / `IsDirty`。

> **`SetOcclusionMode`（Phase 14 で追加）:** `ToolPanelView.OcclusionModeChanged` →
> `AppRoot.SetOcclusionMode` → `IOcclusionProvider.TryEnable(mode)` へ配線する。**要求値は成否に関わらず保持する**
> （Simulator では `IsSupported == false` で `false` が返るが、トグルを戻すとユーザーの操作が無かったことになる）。
> 成否は `OcclusionModeLabel.Describe(mode, applied)` のトーストで伝える。詳細は §5.4.2。

> **逸脱:** 設計時は `PlatformServices`（interface を受けて保持する別 `MonoBehaviour`）を置く前提だったが、
> **`AppRoot` が直接 `IOcclusionProvider` / `IAppLifecycleSource` を持つ**形にした。間接層を 1 段減らすことで
> 「Inspector で参照が切れている」ことが即座に分かる（設計 §5.7 の「インストーラの間接層は作らない」を徹底）。

### 3.7 状態機械操作の一本化（`ConfirmResponsePlanner` / `ConfirmDecisionApplier` / `csc.rsp`）

**問題（レビュー B-1 の実障害）:** `ConfirmDialogView` の「実行」が `AppStateMachine.ResolveConfirm(save: true)` を呼んでいたため、
`ResetOrigin` の確認で「実行」を押すと状態機械が警告して無視し、**ダイアログが開いたまま固まった**。
`ApproveResetOrigin()` はテストからしか呼ばれておらず、本番経路に穴があった。

**解決:** 「理由 × 押されたボタン → 状態機械への操作」の対応表を純ロジックに切り出し、**本番とテストが同じ関数を通る**ようにした。

| 型 | ファイル | 責務 |
|---|---|---|
| `ConfirmButton`（enum） | `App/UI/ConfirmResponse.cs` | `Primary` / `Secondary` / `Cancel` |
| `ConfirmDecisionKind`（enum） | 同上 | `None` / `SaveAndContinue` / `DiscardAndContinue` / `Cancel` / `ApproveResetOrigin` / `ApproveRestoreAutosave` / `DeclineRestoreAutosave` |
| `ConfirmResponsePlanner.Resolve(reason, button)` | 同上 | 対応表。**switch 式・既定ラベル無し** |
| `ConfirmDecisionApplier.Apply(machine, reason, button)` | `App/UI/ConfirmDecisionApplier.cs` | 状態機械への適用（唯一の経路）。`ConfirmDecisionKind` も switch 式で網羅 |

**`ConfirmDialogView` は状態機械を知らない。** `PrimaryRequested` / `SecondaryRequested` / `CancelRequested` を投げるだけ。
`AppRoot` の `OnConfirmPrimary` / `OnConfirmSecondary` / `OnConfirmCancel` は**すべて** `ApplyConfirmDecision(button)` を通す
（`OnConfirmCancel` だけ `CancelConfirm()` を直呼びしていたのを FIX-C で統一）。

**強制力（`csc.rsp`）:** `ConfirmReason` / `ConfirmDecisionKind` に値を足すと、対応表の switch 式が全値を扱わなくなり
**CS8509 がエラーになってビルドが止まる**（§2.2.1）。「新しい理由が黙って保存/破棄に落ちる」ことを型で防ぐ。

**関連する補助型:**

| 型 | ファイル | 責務 |
|---|---|---|
| `AutosaveCleanup` | `App/Lifecycle/AutosaveCleanup.cs` | 破棄したワールドのオートセーブを **1 件だけ** 削除（FIX-D）。`AppRoot` から出すことで EditMode でファイルシステム相手に固定できる |
| `PlacementGate` | `App/Lifecycle/PlacementGate.cs` | 「ゲートが開いていて、かつ `WorldEditing` のときだけ配置を許可」。**モーダル中の配置復活**を防ぐ（レビュー N-1） |
| `AutosaveThrottle` | `App/Lifecycle/AutosaveThrottle.cs` | 5 秒スロットル + 「未保存でなければ書かない」（I11 / I12） |

> **`DiscardApproved` の副作用順序（重要）:** `ResolveConfirm(discard: true)` は
> `Pending = ToPending(reason)` → `CloseConfirm()` → **`DiscardApproved?.Invoke()`** → `ExecutePending()` の順に動く。
> したがって `AppRoot.OnDiscardApproved` の時点では `_session` はまだ**旧ワールドのまま**で、`_session.World.Id` が破棄対象を正しく指す。
> **購読者を増やすときはこの順序に依存していることを忘れないこと。**

---

## 4. 既存バグ修正方針（`OVRCameraRigRef._ovrCameraRig` が null）

### 4.1 原因（実測で確定）

| 事実 | 出所 |
|---|---|
| `SampleScene.unity` の `[BuildingBlock] OVRComprehensiveInteractionRig` インスタンスが `_ovrCameraRig` を override していた（修正前は `objectReference: {fileID: 0}`）。**修正後**は `{fileID: 2063217956}`（`OVRCameraRig`）を指す | `SampleScene.unity` L1717–1720 |
| `OVRComprehensiveInteractionRig.prefab` **自身も** `_ovrCameraRig: {fileID: 0}`（＝プリファブ既定も null） | `Library/PackageCache/com.meta.xr.sdk.interaction.ovr@4e70c9a29106/Runtime/Prefabs/OVRComprehensiveInteractionRig.prefab` L2154–2158 |
| `OVRCameraRigRef.Start()` は `this.AssertField(_ovrCameraRig, ...)` で検証するが、`AssertField` は**警告ログのみ**で例外を投げない | `.../Runtime/Scripts/Input/OVRCameraRigRef.cs` L84–89 |
| `CameraRig => _ovrCameraRig` を `TrackingToWorldTransformerOVR.Transform` が直接触るため、null のまま毎フレーム NRE | `.../TrackingToWorldTransformerOVR.cs` L35 |
| プリファブは **npm パッケージ配下（読み取り専用）** なので、プリファブ既定値を直せない | `Library/PackageCache/` |

→ **「シーン override を消す」だけでは直らない。シーン側で明示的に `OVRCameraRig` を代入する。**

### 4.2 修正手順（実行済み: `script eval` で注入）

**この修正は Phase 3 で実施済み**（commit `f6dfa87`）。シーンには既に `_ovrCameraRig` が override として保存されている
（`SampleScene.unity` L1717–1720: `_ovrCameraRig` → `{fileID: 2063217956}`）。Play Mode の `TrackingToWorldTransformerOVR` NRE は 0 件。

以下は再発時の手順（別シーン・リグ再追加時）。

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

### 4.4 実行時ガード（実装済み: `QuestRigAutoWiring`）

プリファブが読み取り専用である以上、**Building Blocks からリグを再追加すると同じ null が再発する**。再発しても
Play Mode が例外で埋まらないよう、`MROCKS.Platform.Quest` の `QuestRigAutoWiring` が `Awake` で自己修復する。

```csharp
namespace Mrocks.Platform.Quest.Rig
{
    /// OVRCameraRigRef._ovrCameraRig が null のまま起動した場合の最後の砦。
    /// プリファブ既定が null のため、シーン側の配線が失われると NRE が毎フレーム出る。
    [DisallowMultipleComponent]
    [UnityEngine.DefaultExecutionOrder(ExecutionOrder)] // OVRCameraRigRef は -90
    public sealed class QuestRigAutoWiring : UnityEngine.MonoBehaviour
    {
        public const int ExecutionOrder = -1000;

        [UnityEngine.SerializeField] private Oculus.Interaction.Input.OVRCameraRigRef _rigRef;
        [UnityEngine.SerializeField] private OVRCameraRig _cameraRig;
        [UnityEngine.SerializeField] private bool _logWhenRepaired = true;

        /// <summary>このコンポーネントが配線を修復したか（テスト・診断用）。</summary>
        public bool DidRepair { get; private set; }
        // Awake で _rigRef.CameraRig != null なら何もしない（正常系・ログなし）。
        // null なら InjectInteractionOVRCameraRig(_cameraRig) → DidRepair = true + LogWarning。
        // _cameraRig も null なら FindAnyObjectByType<OVRCameraRig>() で探し、見つからなければ LogError。
    }
}
```

- **設計判断:** これは「バグを隠す」のではなく「シーンデータの欠落を実行時に自己修復する」。警告ログを必ず出すので、根本原因（シーン配線漏れ）は見えるままにする。
- `SampleScene` の `MrocksRoot/Support/QuestRigAutoWiring` に置いてある（`SampleScene.unity` L354–386）。
- 回帰テスト: PlayMode `SceneSmokeTests.QuestRigAutoWiring_RepairsNullRigRef`（`Tests/PlayMode/SceneSmokeTests.cs` L192）。

### 4.5 検証（受け入れ条件・達成済み）

```bash
unity command editor.playmode start
# 数秒待ってから
unity command console get --format json --level error
unity command editor.playmode stop
```

- 合格条件: `NullReferenceException` が **0 件**。特に `TrackingToWorldTransformerOVR.get_Transform` が出ないこと。
- 参考: 修正前は Play Mode 開始直後から 1963 件（`findings.md`）。**修正後は 0 件**（残る 2 件は
  Simulator の Depth 非対応に関する既知の `Debug.LogError` で、`NullReferenceException` ではない）。
- PlayMode で固定: `SceneSmokeTests.RigRef_OvrCameraRig_IsNotNull` / `QuestRigAutoWiring_RepairsNullRigRef`。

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
        Off = 0,    // 遮蔽しない（深度テクスチャを要求しない）
        Soft = 1,   // 柔らかい遮蔽。Quest の既定（シーンの _occlusionShadersMode: 2）
        Hard = 2    // 硬い遮蔽。輪郭がくっきりするが、深度の解像度がそのまま出る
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

> **設計から追加:** `OcclusionMode.Hard`。SDK の `OcclusionShadersMode` は `None=0 / HardOcclusion=1 / SoftOcclusion=2` の 3 値。
> `Off` / `Soft` の 2 値にすると Hard を選べない（要件ではないが、SDK の全能力を抽象が握り潰すのは避ける）。
> **int へキャストして SDK に渡してはならない**（列挙順が違う）。変換は `Platform.Quest` 側で明示的に行う。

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

`TryEnable` の実装（実装後の実体。順序を守ること）:

1. `_depthManager == null` → `Debug.LogError` して `false`。
2. `EnvironmentDepthManager.IsSupported == false` → 1 回だけ `Debug.LogWarning`（「この実行環境では Environment Depth が供給されません」）して `false`。**例外を投げない。** `_depthManager.enabled == true` なら `false` に落とす。
3. **`USE_SCENE` 権限を確認する**（後述）。無ければ `OVRPermissionsRequester.Request` で要求してコルーチンで待ち、許可されたら `TryEnable` をやり直す。拒否 / タイムアウトは警告 1 回で以後要求しない（`ScenePermissionGate`）。
4. `mode == OcclusionMode.Off` → `Disable()` して `true`（要求は受け付けた）。
5. `_depthManager.RemoveHands = false` を**明示代入**（`enabled = true` の直前）。
6. **`_depthManager.OcclusionShadersMode = ToShadersMode(mode)` を `enabled = true` の前に設定**（`Soft → SoftOcclusion` / `Hard → HardOcclusion`）。
7. `_depthManager.enabled = true`（`DidEnableDepthManager` を立てる）→ `IsDepthAvailable` が既に true なら即モード確定、そうでなければ **コルーチンで待つ**（`DepthWaitScheduler`）。
8. **待機中は `_OcclusionEnabled`（グローバル float）を 0 のまま**にする。深度が準備できたら（= 受信開始）1 へ切り替え、`Mode` を確定して `SetRunning(true)`。
9. **`RemoveHands = false` は `Awake` でも強制**する（Inspector の値を信用しない。設計 P6）。
10. `RunningChanged` は値が変わったときだけ発火（`SetRunning`）。
11. **タイムアウトしても `Mode` を `Off` にしない。** 警告を 1 回出し、待機は継続する（§5.4.1）。

`Disable()`: `StopWait()` → `Mode = Off` → `OcclusionShadersMode = None` → `enabled = false` → `_OcclusionEnabled = 0` → `SetRunning(false)`。

> **`OcclusionShadersMode` は依然として SDK の標準経路。** SOFT / HARD の**種類**は SDK が管理するグローバルキーワード
> （`SOFT_OCCLUSION` / `HARD_OCCLUSION`）が決める。MROCKS のシェーダはそのキーワードに対応した
> `multi_compile` バリアントを持ち、かつ `_OcclusionEnabled == 1` のときだけ遮蔽を掛ける（§7.2）。
> 既定は `AppRoot._occlusionMode = OcclusionMode.Soft`。

### 5.4 二重管理を避ける方針（`AROcclusionFeature` の扱い）— **重要**

シーンには 2 系統のオクルージョン関連が存在する。

| 系統 | 実体 | 現状（実測） |
|---|---|---|
| Meta XR Core SDK 系 | `EnvironmentDepthManager`（`Meta.XR.EnvironmentDepth`）コンポーネント（＋ SDK の遮蔽シェーダは**使わない**。MROCKS は自前 4 本。§7.2） | シーンに配置済み・`_occlusionShadersMode: 2` / `_removeHands: 0`（`SampleScene.unity` L1184–1185） |
| AR Foundation / Unity OpenXR Meta 系 | `AROcclusionFeature`（OpenXR Feature）+ `MetaOpenXROcclusionSubsystem` + `AROcclusionManager` / `ARShaderOcclusion` コンポーネント | `AROcclusionFeature` は **Android で `m_enabled: 1`**（`OpenXR Package Settings.asset` L2128–2130）、Standalone は `m_enabled: 0`（L175–177）。コンポーネントはシーンに無い |

**決定: アプリのオクルージョンを制御するのは `EnvironmentDepthManager` 一本。** 根拠と禁止事項を明確化する。

1. **`AROcclusionFeature` は無効化しない。むしろ必須。**
   `Meta.XR.EnvironmentDepth` の `DepthProviderOpenXR` はコンストラクタで `loader.GetLoadedSubsystem<XROcclusionSubsystem>() as MetaOpenXROcclusionSubsystem` を取得し、null ならエラーログを出して `IsSupported == false` になる（`DepthProviderOpenXR.cs` L45–66）。`MetaOpenXROcclusionSubsystem` を生成するのは `AROcclusionFeature`（W11）。つまり **`AROcclusionFeature` は `EnvironmentDepthManager` の下位供給元**であって、競合する代替実装ではない。よって「二重管理」とは呼ばない。
2. **禁止: `AROcclusionManager` / `ARShaderOcclusion` コンポーネントを追加しない。**
   これらを追加すると AR Foundation 側が同じ `XROcclusionSubsystem` を start/stop し、`EnvironmentDepthManager` と**サブシステムのライフサイクルを取り合う**。これが本当の二重管理。シーンに追加しないことを AGENTS 運用ルールとして明記する。
3. **禁止: `AROcclusionFeature.m_EnableHandRemoval` を有効にしない。**
   現状 `0`（`OpenXR Package Settings.asset` L187 / L2140）。`EnvironmentDepthManager.RemoveHands` と二重の手除去経路になる。`EnvironmentDepthManager` 側で `RemoveHands = false` 固定にしているので、両方 false で一致させておく。
4. **シェーダは 1 系統に統一する。ブロックのマテリアルは自前の 4 本のみを使う。** `MROCKS/BlockOccluded`（本体）/ `MROCKS/BlockOutline`（透明度 0% の輪郭）/ `MROCKS/PreviewGlow`（プレビュー輪郭。加算合成）/ `MROCKS/Unlit`（グリッド・原点マーカー・代替）。**SDK の `EnvironmentDepth/OcclusionLit` / `EnvironmentDepth/URP/OcclusionUnlit` も、URP 標準の `Universal Render Pipeline/Unlit` も使わない**（§7.2 / `findings.md` §22）。AR Foundation の遮蔽シェーダ（`AR/Basic Occlusion` 系）は使わない。
5. **Standalone（Editor/Simulator）では `AROcclusionFeature` が `m_enabled: 0`。** これはそのままにする。Simulator の depth 非供給（W5）と整合する。**Standalone 側を 1 にしない**（Editor で不要なサブシステムを起動しない）。

> **チェックリスト（実装済み・テストで固定）**
> - [x] `SampleScene` に `AROcclusionManager` コンポーネントが無いこと — PlayMode `SceneSmokeTests.Scene_DoesNotUse_AROcclusionManager`
> - [x] `AROcclusionFeature Android` が `m_enabled: 1` のままであること（実測 L2130）
> - [x] `EnvironmentDepthManager._removeHands: 0` のままであること — PlayMode `SceneSmokeTests.EnvironmentDepthManager_RemoveHands_IsFalse`
> - [x] `EnvironmentDepthManager._occlusionShadersMode: 2` のままであること（実測 L1184）— PlayMode `BlockRenderPlayModeTests.EnvironmentDepthManager_OcclusionShadersMode_IsSoft`
> - [x] ブロックのマテリアルが自前シェーダを使っていること — PlayMode `BlockRenderPlayModeTests.PlacedBlock_HasMaterialWithNewShaderAndColor` / EditMode `ShaderResolutionRegressionTests`
> - [x] **`USE_SCENE` 権限の要求経路があること** — EditMode `ScenePermissionGateTests`（12 件）
>
> **残る穴:** `Scene_DoesNotUse_AROcclusionManager` は**シーン上の `MonoBehaviour` しか見ない**ので、
> OpenXR 機能側の `m_enabled` の反転は検出しない。`OpenXR Package Settings.asset` を読むテストは未実装（課題）。

### 5.4.1 `USE_SCENE` 権限の実行時要求（Phase 15・実機で確定した必須要件）

**背景（実機で確定・`findings.md` §26）:** Quest 3 実機の `dumpsys package` で
`com.oculus.permission.USE_SCENE: granted=false` / `horizonos.permission.USE_SCENE: granted=false` だった。
`EnvironmentDepthManager.OnEnable` は権限が無いと `provider.SetDepthEnabled(true, ...)` を**呼ばない**ため、
`_EnvironmentDepthTexture` が永遠に `null` のままで遮蔽が動かない。**アプリ側から要求しない限り深度は届かない。**

| 型 | 責務 | 実装 |
|---|---|---|
| `ScenePermissionGate`（純ロジック） | `Unknown → Requesting → Granted / Denied` の状態機械。**生涯 1 回だけ要求**（`ShouldRequest` は `Unknown` のときだけ true）。`Poll` は**常に `Granted` を優先**して返す（`Denied` からの復帰を許す） | `Platform.Quest/Occlusion/ScenePermissionGate.cs` |
| `DepthWaitScheduler`（純ロジック） | 深度待ちのポーリング間隔を **0.1 → 0.5 → 2 秒**と間引く（`MediumAfterSeconds = 10` / `SlowAfterSeconds = 30`）。タイムアウトは**警告を 1 回出すだけ**の合図に格下げし、**待機は継続** | `Platform.Quest/Occlusion/DepthWaitScheduler.cs` |
| `EnvironmentDepthOcclusionProvider`（MonoBehaviour） | `IsScenePermissionGranted()` を確認 → `ShouldRequest` なら `OVRPermissionsRequester.Request(new[] { Permission.Scene })` → コルーチンで `Poll` → 許可で `TryEnable` をやり直す | `Platform.Quest/Occlusion/EnvironmentDepthOcclusionProvider.cs` |

- **`OVRPermissionsRequester.Request` は Android の権限ダイアログを出す。** 非同期なので、ダイアログが 30 秒以上開いていても
  `ScenePermissionGate.RequestTimeoutSeconds = 30` の後は**要求を重ねない**が、`Poll` は**2 秒間隔で観測を続ける**（後から許可されたら拾う）。
- **`Denied` 確定後も 2 秒間隔で観測を続ける。** 設定画面から許可された場合も拾えるようにするため。
- **タイムアウトしても `Mode` を `Off` にしない。** 旧実装は 5 秒で諦めていたが、深度は後から届く。`Mode` は**要求値を保持し続ける**。
- 実機で「権限ダイアログが出る → `pm grant` をセッション中に実行 → 30 秒待たずに許可を検知して深度受信」を確認済み。
- テスト: `ScenePermissionGateTests`（12 件）/ `DepthWaitSchedulerTests`（18 件）/ `OcclusionShaderKeywordTests`。

### 5.4.2 遮蔽の種類（SOFT / HARD）の切り替え（Phase 14）

`ToolPanelView` に **「遮蔽: ソフト」/「遮蔽: ハード」の 2 択トグル**を置き、`OcclusionModeChanged` →
`AppRoot.SetOcclusionMode(mode)` → `IOcclusionProvider.TryEnable(mode)` へ配線する。**新しい下位実装は不要**
（`EnvironmentDepthOcclusionProvider.TryEnable` が `Soft → SoftOcclusion` / `Hard → HardOcclusion` に変換する）。

| 層 | 役割 |
|---|---|
| `ToolPanelView` | トグルの**状態だけ**を持つ。`ToggleGroup` は使わない（他を自動 OFF にすると通知が混ざる）。選択色は `Toggle.graphic` の checkmark |
| `OcclusionModeLabel` | 「遮蔽: ソフト / ハード / オフ / この環境では使えません」の文言を 1 か所に集約 |
| `AppRoot.SetOcclusionMode` | **要求値は成否に関わらず保持する**（Simulator では `IsSupported == false` で `false` が返るが、トグルを戻さない）。成否はトーストで伝える。`OcclusionMode.Off` は UI に無く、コードからのみ |
| `EnvironmentDepthOcclusionProvider` | `OcclusionShadersMode` を設定してから `enabled = true`。`_OcclusionEnabled` は「深度受信済み」のラッチで、種類ではない |

- **`_OcclusionEnabled`（グローバル float）と SDK キーワードの役割分担:**
  - SDK キーワード（`SOFT_OCCLUSION` / `HARD_OCCLUSION`）= **遮蔽の種類**（`EnvironmentDepthManager` が管理）
  - `_OcclusionEnabled` = **深度テクスチャを受信済みか**（`EnvironmentDepthOcclusionProvider` だけが書く）
  - MROCKS のシェーダは**両方が揃ったときだけ**遮蔽を掛ける。これで「キーワードは立っているが前処理テクスチャが未生成」という SDK の初回フレームでもブロックが消えない。
- テスト: `OcclusionModeToggleTests`（10 件）/ `OcclusionGlobalFlagTests`（6 件）/ `OcclusionShaderKeywordTests`（4 件）。

### 5.5 Simulator（depth なし）フォールバック設計

macOS の Meta XR Simulator は Environment Depth を供給しない（W5: Windows のみ）。これは**設計上の正常系**として扱う。

| 局面 | 期待挙動 |
|---|---|
| 起動 | `EnvironmentDepthManager.IsSupported == false` → 警告ログ 1 回のみ。`TryEnable` は `false` を返す |
| ブロック描画 | 自前シェーダは `_OcclusionEnabled == 0` の間マクロを呼ばないので**通常描画**。**真っ黒やピンクにならないこと**を PlayMode で確認（`BlockRenderPlayModeTests.OcclusionEnabled_IsZero_WhenDepthUnavailable`） |
| 遮蔽モードのトグル | 「遮蔽: ソフト / ハード」を押すと「この環境では使えません」のトーストが出る。**トグルは押した方のまま**（要求値を保持） |
| UI | 影響なし |
| デバッグ表示 | `DebugOverlay` は作らなかった。`BlockRenderDiagnostics`（`[MROCKS][DIAG]`）が起動時に 1 回、深度・キーワード・GPU テクスチャの実測値を出す |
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

### 5.7 プラットフォーム実装の差し込み方（DI コンテナを使わない・`PlatformServices` は作らなかった）

```csharp
namespace Mrocks.App.Bootstrap
{
    /// アプリの唯一のエントリポイント。Zenject / VContainer / ECS は導入しない。
    public sealed class AppRoot : MonoBehaviour
    {
        // ISDK と同じ流儀: UnityEngine.Object + Interface 属性でシリアライズし、
        // 実行時に interface へキャストする。これで asmdef 依存を切れる。
        [SerializeField, Oculus.Interaction.Interface(typeof(IOcclusionProvider))]
        private Object _occlusionProviderSource;

        [SerializeField, Oculus.Interaction.Interface(typeof(IAppLifecycleSource))]
        private Object _lifecycleSource;

        public IOcclusionProvider OcclusionProvider { get; private set; }
        public IAppLifecycleSource Lifecycle { get; private set; }

        private void Awake()
        {
            OcclusionProvider = _occlusionProviderSource as IOcclusionProvider;
            Lifecycle         = _lifecycleSource as IAppLifecycleSource;

            if (OcclusionProvider == null) Debug.LogWarning("[MROCKS] AppRoot: IOcclusionProvider が未設定です。遮蔽なしで動作します。…");
            if (Lifecycle == null)         Debug.LogWarning("[MROCKS] AppRoot: IAppLifecycleSource が未設定です。…");
        }
    }
}
```

- `Oculus.Interaction.InterfaceAttribute` は ISDK の公開属性。`Oculus.Interaction` への依存で済む（`MROCKS.App` の参照内）。
- **インストーラも中間クラスも作らない。** 設計時は `PlatformServices`（`IOcclusionProvider` を受けて保持する別 `MonoBehaviour`）を挟む前提だったが、実装では **`AppRoot` が直接シリアライズ参照を持つ**。1 段減らすことで「参照が切れている」ことが Inspector で即座に分かる。
- `EnvironmentDepthOcclusionProvider` / `QuestAppLifecycleSource` はどちらも `MROCKS.Platform.Quest`（A3）の `MonoBehaviour`。**`AppRoot` は型名を知らず、`IOcclusionProvider` / `IAppLifecycleSource` としてだけ扱う。** asmdef の参照（A4 が A3 を参照しない）と整合する。
- **未設定時のログは `LogWarning`（`LogError` ではない）。** 遮蔽もライフサイクルも「無くても動く」設計なので、起動を止める理由がない（遮蔽なしでフォールバックする。§5.5）。
- 別の `MonoBehaviour` が `IAppLifecycleSource` を別途必要とする場合（`InputFocusGate` / `UnsavedChangesWatcher`）は、**それぞれが自前で `Interface` 属性付き参照を持つ**。`AppRoot` から配線を配らない（参照が分散するが、Inspector で「誰が何を必要としているか」が見える）。

---

### 5.8 床検出（`IFloorSurfaceProvider` / Quest 実装 / World Locking）— 2026-12-01 追加

### 5.8.1 何を分離し、何を共通にするか

| 関心事 | 分離 | 理由 |
|---|---|---|
| **床の検出**（`MRUK` / `FloorAnchors` / `PlaneBoundary2D`） | **する**（`IFloorSurfaceProvider`） | Quest は MRUK（Scene API）、visionOS は ARKit のシーン再構成。**API が根本的に違う**（`IOcclusionProvider` と同じ理由） |
| **床ポリゴンの表現**（`FloorRegion`） | **しない（共通）** | ワールド座標の多角形 + 高さ。端末非依存 |
| **グリッドのクリップ**（`GridLineClipper`） | **しない（共通）** | 純粋な幾何。床がどこから来たかを知らない |
| **配置可否**（`PlacementReachability`） | **しない（共通）** | 同上。`wants.md` の「置ける場所」の定義は端末非依存 |
| **World Locking**（`MRUK.EnableWorldLock`） | **プラットフォーム実装の内部事情** | §5.8.5 |

> **`wants.md` の「ハンドオクルージョンは各プラットフォームごとに個別実装・ビルド時に切り分け」と同じ形**を床にも適用する。
> これは `AGENTS.md` の「オクルージョンはプラットフォーム別、インタラクションは共通」と同じ原則の別適用例。

### 5.8.2 `IFloorSurfaceProvider`（`MROCKS.Platform.Abstractions`・新規）

```csharp
namespace Mrocks.Platform
{
    /// <summary>床面の供給元。実装はプラットフォームごとに別 asmdef。設計 01 §5.8。</summary>
    /// <remarks>
    /// <para>
    /// <b>契約（テストで固定する。`03` §7 の I44 / I45）:</b>
    /// </para>
    /// <list type="number">
    /// <item><description><see cref="Current"/> は<b>必ず非 null</b> を返す（<c>FloorSurfaceSnapshot</c> は値型）。</description></item>
    /// <item><description><see cref="Current"/> の <c>Status</c> が <c>Detected</c> 以外なら <c>FloorRegion</c> は
    /// <b>足下フォールバック</b>（±10m の正方形）である。</description></item>
    /// <item><description><see cref="Refresh"/> は<b>例外を投げない</b>（MRUK が未初期化でも落ちない）。</description></item>
    /// <item><description><see cref="Changed"/> は<b>ポリゴンが実際に変わったときだけ</b>発火する（毎フレーム発火しない）。</description></item>
    /// <item><description>実装は <b>MRUK の room / anchor を削除・変更しない</b>（読むだけ）。</description></item>
    /// </list>
    /// </remarks>
    public interface IFloorSurfaceProvider
    {
        /// <summary>現在の床。起動直後（未検出）でもフォールバックを返す（null を返さない）。</summary>
        FloorSurfaceSnapshot Current { get; }

        /// <summary>この端末 / 実行環境で床検出が可能か。<c>false</c> でもアプリは動かなければならない。</summary>
        bool IsSupported { get; }

        /// <summary>
        /// 床を取り直す。呼び出し頻度は呼び出し側（<c>FloorSurfaceService</c>）が決める。
        /// <b>例外を投げない。</b>
        /// </summary>
        void Refresh();

        /// <summary>床ポリゴンが変わったとき（検出成功 / フォールバックへの切替 / 再検出）。</summary>
        event System.Action<FloorSurfaceSnapshot> Changed;
    }
}
```

```csharp
namespace Mrocks.Platform
{
    /// <summary>床の状態。設計 01 §5.8。</summary>
    public enum FloorSurfaceStatus
    {
        /// <summary>MRUK から床を取得できた。</summary>
        Detected = 0,

        /// <summary>取得できなかったので足下平面（±10m の正方形）を使っている。<b>配置は許可する</b>。</summary>
        Fallback = 1,

        /// <summary>
        /// この端末では床検出そのものが使えない（<c>IsSupported == false</c>）。<c>Fallback</c> と同じ床を使うが、
        /// トーストの文言が違う（「未検出」ではなく「非対応」）。
        /// </summary>
        Unavailable = 2
    }

    /// <summary>床のスナップショット（不変）。<see cref="FloorRegion"/> と<b>なぜその状態か</b>を対で持つ。</summary>
    public readonly struct FloorSurfaceSnapshot
    {
        /// <summary>床。必ず非 null・必ず <c>IsValid</c>。</summary>
        public Core.Grid.FloorRegion Region { get; }

        public FloorSurfaceStatus Status { get; }

        /// <summary>状態の理由（診断ログ・トースト用）。<c>Detected</c> なら空文字。</summary>
        /// <example>"MRUK.IsInitialized が false" / "FloorAnchors が空" / "床アンカーの PlaneBoundary2D が 2 点"</example>
        public string Reason { get; }

        /// <summary>変化を検出するための指紋（ポリゴンの頂点数 + 各点のビット表現 + 高さ）。</summary>
        /// <remarks>MRUK が毎フレーム同じ配列を返すので、<b>値の比較ではなく指紋で「変わった」を判定する</b>。</remarks>
        public int Fingerprint { get; }
    }
}
```

| メンバ | 戻り値の意味 | フォールバック時の値 |
|---|---|---|
| `IFloorSurfaceProvider.Current` | 現在の床。**null を返さない**（値型のスナップショット） | `Status = Fallback` / `Region = FloorRegion.Fallback(feet)` / `Reason` = 理由文字列 |
| `IsSupported` | 端末が床検出に対応しているか | Quest 実装は `MRUK.Instance != null`（§5.8.3） |
| `Refresh()` | 取り直す。**例外を投げない** | MRUK が無ければ何もせず `Current` を維持 |
| `Changed` | ポリゴンが**実際に変わったときだけ** | 初回 `Refresh` でフォールバック → 検出成功で 1 回発火 |

### 5.8.3 Quest 実装（`MrukFloorSurfaceProvider`）

**実測した MRUK の API（`Library/PackageCache/com.meta.xr.mrutilitykit@26f06c35cd18/Core/Scripts/` を実読）:**

| メンバ | 実測したシグネチャ | 出所 |
|---|---|---|
| `MRUK.Instance` | `public static MRUK Instance { get; private set; }`（`Awake` で設定、`OnDestroy` で null） | `MRUK.cs` L565–569 / L573–585 |
| `MRUK.IsInitialized` | `public bool IsInitialized { get; private set; }`（`InitializeScene()` が `SceneLoadedEvent.Invoke()` の後に true） | `MRUK.cs` L250–254 / L342–354 |
| `MRUK.SceneLoadedEvent` | `public UnityEvent SceneLoadedEvent` | `MRUK.cs` L263–267 |
| `MRUK.RoomUpdatedEvent` | `public UnityEvent<MRUKRoom> RoomUpdatedEvent` | `MRUK.cs` L287–292 |
| `MRUK.GetCurrentRoom()` | `public MRUKRoom GetCurrentRoom()`（部屋が無ければ null） | `MRUK.cs` L442–446 |
| `MRUK.Rooms` | `public List<MRUKRoom> Rooms { get; }` | `MRUK.cs` L556–559 |
| `MRUK.EnableWorldLock` | `public bool EnableWorldLock = true;`（**public フィールド**） | `MRUK.cs` L314 |
| `MRUK.IsWorldLockActive` | `public bool IsWorldLockActive => EnableWorldLock && _worldLockActive;` | `MRUK.cs` L323 |
| `MRUK.LoadDeviceResult` | `public enum LoadDeviceResult` に `Success = OVRAnchor.FetchResult.Success` / `NoScenePermission` / `NoRoomsFound` / `NotInitialized` 等 | `MRUK.cs` L115–204 |
| `MRUKRoom.FloorAnchors` | `public List<MRUKAnchor> FloorAnchors { get; }` | `MRUKRoom.cs` L162–165 |
| `MRUKRoom.FloorAnchor` | **`[Obsolete]`**（`FloorAnchors.Count == 0 ? null : FloorAnchors[0]`） | `MRUKRoom.cs` L155–157 |
| `MRUKRoom.GetRoomOutline()` | `public List<Vector3> GetRoomOutline()`。<b>複数床のときは空リスト</b>（`_corners` に追加するのは `FloorAnchors.Count == 1` のときだけ） | `MRUKRoom.cs` L550–554 / L895–900 |
| `MRUKRoom.IsPositionInRoom(Vector3, bool)` | ネイティブ関数へ委譲（`MRUKNativeFuncs.IsPositionInRoom`） | `MRUKRoom.cs` L843–846 |
| `MRUKAnchor.PlaneBoundary2D` | `public List<Vector2> PlaneBoundary2D { get; internal set; }`（**アンカーローカル座標**） | `MRUKAnchor.cs` L128–133 |
| `MRUKAnchor.PlaneRect` | `public Rect? PlaneRect { get; internal set; }`（**アンカーローカル**） | `MRUKAnchor.cs` L116–120 |
| `MRUKAnchor.transform` | `MRUKAnchor : MonoBehaviour`（**`transform.TransformPoint` でワールドへ**） | `MRUKAnchor.cs` L52 |
| `MRUKRoom.Anchor` | `public OVRAnchor Anchor { get; internal set; }` | `MRUKRoom.cs` L104 |

> **`MRUK.IsSupported` は存在しない（実測で 0 件）。** `AGENTS.md` と `findings.md` §27.4 は「`MRUK.IsSupported`」と書いているが、
> **`Library/PackageCache/com.meta.xr.mrutilitykit@26f06c35cd18` を `grep` して 0 件**（`IsSupported` を持つのは
> `EnvironmentRaycastManager` / `PassthroughCameraAccess` だけ）。**公式ドキュメント（Best Practices）は `MRUK.IsSupported` を推奨している**が、
> このバージョンのソースには無い。→ **`MRUK.Instance != null` を「MRUK が居るか」の判定に使う**（§5.8.3 の判定表）。
> この不一致は `00-index.md` §5.6 に課題として記録する。

**`MrukFloorSurfaceProvider` の実装方針（設計）:**

```csharp
namespace Mrocks.Platform.Quest.Floor
{
    /// <summary>
    /// MRUK の床アンカーから床ポリゴンを得て IFloorSurfaceProvider に適合させる。
    /// <b>MRUK の room / anchor は読むだけ</b>（削除・変更しない）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>MRUK の型に依存するのはこのクラスと <see cref="MrukFloorGeometryMapper"/> だけ。</b>
    /// <c>MROCKS.App</c> / <c>MROCKS.Core</c> は MRUK を知らない。
    /// </para>
    /// <para>
    /// <b>購読は <c>SceneLoadedEvent</c> と <c>RoomUpdatedEvent</c> の 2 つだけ。</b>毎フレーム <c>Refresh</c> を回さない
    /// （MRUK の <c>PlaneBoundary2D</c> は数十点の配列なので、毎フレーム変換すると無駄）。
    /// </para>
    /// </remarks>
    public sealed class MrukFloorSurfaceProvider : UnityEngine.MonoBehaviour, Mrocks.Platform.IFloorSurfaceProvider
    {
        /// <summary>足下フォールバックの元にする Transform。未設定なら CenterEyeAnchor を名前で探す。</summary>
        [UnityEngine.SerializeField] private UnityEngine.Transform _feetReference;

        /// <summary>MRUK の Change を購読したか（二重購読の防止・テスト用）。</summary>
        public bool IsSubscribed { get; }

        /// <summary>最後に検出した床アンカーのワールド位置（診断用）。</summary>
        public UnityEngine.Vector3 LastFloorAnchorPosition { get; }

        public Mrocks.Platform.FloorSurfaceSnapshot Current { get; }
        public bool IsSupported { get; }
        public void Refresh();
        public event System.Action<Mrocks.Platform.FloorSurfaceSnapshot> Changed;
    }
}
```

**判定の順序（`Refresh()` の実体。この順で評価し、最初に該当した状態を返す）:**

```
0. MRUK.Instance == null                    → Unavailable / "MRUK がシーンに居ない"
1. MRUK.Instance.IsInitialized == false     → Fallback    / "MRUK が未初期化"
2. room = MRUK.Instance.GetCurrentRoom()
   room == null                             → Fallback    / "部屋が無い（Space Setup 未実施）"
3. floor = ユーザーの足元を含む床を 1 枚選ぶ   → 選べないなら Fallback / "床アンカーが無い"
4. boundary = floor.PlaneBoundary2D
   boundary == null || boundary.Count < 3   → Fallback    / "床アンカーの輪郭が 3 点未満"
5. 変換（MrukFloorGeometryMapper）
   floor.transform.TransformPoint(new Vector3(p.x, p.y, 0f)) を XZ へ落とす
   → Detected / Reason = ""
例外（MRUK の内部エラー等）                    → Fallback / 例外メッセージ（LogWarning 1 回）
```

**手順 3「ユーザーの足元を含む床を 1 枚選ぶ」の規則（High Fidelity / 複数床対策）:**

| 優先 | 条件 |
|---|---|
| 1 | `footprint`（`FloorAnchors`）のうち、**足元の XZ を含むもの**（`PlaneBoundary2D` のアンカーローカル座標で判定） |
| 2 | 無ければ **足元に最も近い床**（アンカー中心との XZ 距離が最小） |
| 3 | `FloorAnchors` が空なら `GetRoomOutline()` を使う（**1 床のときだけ非空**。`MRUKRoom.cs` L895–900 で実測） |
| 4 | どれも無ければ Fallback |

> **`GetRoomOutline()` を主経路にしない理由:** 実装を読むと `_corners` に点を入れるのは
> `FloorAnchors.Count == 1` のときだけ（L895–900 の `if (FloorAnchors.Count == 1)`）。**複数床では空リストが返る。**
> また `GetRoomOutline()` は **`FloorAnchors` と `CeilingAnchors` の両方**を走査する（L882–916）ので、
> 天井の輪郭が混ざり得る。**床そのものの輪郭は `FloorAnchors[i].PlaneBoundary2D` が正**。

**`MrukFloorGeometryMapper`（純関数・テスト対象）:**

```csharp
namespace Mrocks.Platform.Quest.Floor
{
    /// <summary>MRUK の床アンカー → <see cref="Mrocks.Core.Grid.FloorRegion"/> の変換（純関数）。</summary>
    /// <remarks>
    /// <b>MRUK の型を引数に取らない</b>（<c>Transform</c> + <c>Vector2 配列</c> だけ）。
    /// これで EditMode テストが MRUK を組み立てずに変換規則を固定できる（§5.8.4）。
    /// </remarks>
    public static class MrukFloorGeometryMapper
    {
        /// <summary>
        /// アンカーローカルの輪郭をワールド XZ の <see cref="Mrocks.Core.Grid.FloorRegion"/> へ変換する。
        /// 3 点未満・非有限値は無効な床として返す（例外を投げない）。
        /// </summary>
        public static Mrocks.Core.Grid.FloorRegion ToFloorRegion(
            UnityEngine.Transform floorAnchor,
            System.Collections.Generic.IReadOnlyList<UnityEngine.Vector2> localBoundary);
    }
}
```

**変換式（実装者が写せる形）:**

```
worldPoint = floorAnchor.TransformPoint(new Vector3(localBoundary[i].x, localBoundary[i].y, 0f))
worldXZ    = new Vector2(worldPoint.x, worldPoint.z)
height     = worldAnchorPosition.y   // floorAnchor.position.y
```

> **`z = 0` を渡す理由:** `MRUKRoom.CalculateRoomOutlineAndBounds` が同じことをしている（`MRUKRoom.cs` L886 / L907）。
> `PlaneBoundary2D` は**アンカーローカルの XY 平面**の点なので、Z は 0。

### 5.8.4 テスト戦略（床）

| 対象 | テスト | 理由 |
|---|---|---|
| `MrukFloorGeometryMapper.ToFloorRegion` | **EditMode**（`MRUKRoom` を組み立てない。`Vector2[]` + `Transform` だけ） | 変換規則を固定。`Transform.TransformPoint` は Unity の実装なので EditMode で動く |
| `IFloorSurfaceProvider` の契約 | **EditMode**（`FakeFloorSurfaceProvider`） | 「null を返さない」「Fallback は ±10m」「例外を投げない」を固定 |
| `MrukFloorSurfaceProvider` の判定順 | **EditMode 不可**（`MRUK.Instance` が実シーン依存） | PlayMode のスモーク（`IsSupported == false` でも例外 0 件）に留める。**判定順は `MrukFloorSelectionPlanner`（純ロジック）へ切り出して EditMode で固定する**（下記） |
| 実機の床検出 | **実機のみ** | Simulator は MRUK の Prefab データソースを使わない限り床が無い（`SceneDataSource.Device` が既定。`MRUK.prefab` の `DataSource: 2` = `DeviceWithPrefabFallback` を実測） |

**判定順を純ロジックへ切り出す（重要）:** 上の手順 0〜5 を `MrukFloorSelectionPlanner`（`MROCKS.Platform.Quest`・`MRUK` 非依存）に置く。

```csharp
namespace Mrocks.Platform.Quest.Floor
{
    /// <summary>床の選択と状態決定（純ロジック・MRUK 非依存）。設計 01 §5.8.4。</summary>
    public static class MrukFloorSelectionPlanner
    {
        /// <summary>1 フレーム分の入力。</summary>
        public readonly struct Input
        {
            public bool MrukPresent;
            public bool MrukInitialized;
            public bool RoomPresent;
            /// <summary>候補の床（アンカー位置 + ワールド XZ の輪郭）。</summary>
            public System.Collections.Generic.IReadOnlyList<Candidate> Floors;
            public UnityEngine.Vector2 FeetXZ;
        }

        public readonly struct Candidate
        {
            public UnityEngine.Vector3 AnchorPosition;
            public System.Collections.Generic.IReadOnlyList<UnityEngine.Vector2> WorldBoundaryXZ;
        }

        public readonly struct Result
        {
            public Mrocks.Platform.FloorSurfaceStatus Status;
            public string Reason;
            /// <summary>採用した候補の添字。採用しなかったら -1。</summary>
            public int SelectedIndex;
        }

        public static Result Decide(in Input input);
    }
}
```

> **これで「MRUK が無い / 未初期化 / 部屋が無い / 床が 2 点 / 複数床のうち足元を含むもの」を
> すべて EditMode で固定できる。** `MrukFloorSurfaceProvider` は「MRUK から `Input` を組み立てて
> `Decide` を呼び、結果を `FloorSurfaceSnapshot` にする」だけの薄い層になる（`BlockRaySelector` と
> `BlockRayRouter` の関係と同じ）。

### 5.8.5 MRUK の World Locking との干渉（設計判断）

**実測した挙動（`MRUK.cs` L306–314 / L323 / L707–764）:**

- `EnableWorldLock` は **public フィールドで既定 `true`**（`MRUK.prefab` の `EnableWorldLock: 1` も実測）。
- 有効なとき、`MRUK.Update()` が**毎フレーム `TrackingSpace` の position / rotation を書き換える**（L729–748）。
  ネイティブの `GetWorldLockOffset` の結果を `TrackingSpaceOffset` に通して `trackingSpace.SetPositionAndRotation(...)` する。
- 無効にすると `trackingSpace.localPosition = Vector3.zero` / `localRotation = identity` に**戻す**（L750–756）。
- `IsWorldLockActive` は「`EnableWorldLock` **かつ** 現在の部屋のローカライズに成功している」ときだけ true（L323）。

**問題:** `GridFrame.Origin` は `CenterEyeAnchor.position` から作る（`GridFrame.AtFeet`）。World Locking が `TrackingSpace` を動かすと
**`CenterEyeAnchor` のワールド座標が動く** → 保存した `Origin` が「保存時の現実の点」とずれる。ブロックは `Origin` 相対なので、
**ワールド全体が現実に対して平行移動する**。

| 案 | 内容 | 判定 |
|---|---|---|
| **A（採用）** | **`MRUK.EnableWorldLock = false` にする**（`MrucksFloorSurfaceProvider` の `Awake` で明示代入） | **採用。** 理由は下記 |
| B | `EnableWorldLock = true` のまま、`GridFrame.Origin` を「アンカーの子」として持つ | 却下。`GridFrame` がアンカー相対になり、保存形式が v2 になる（§`02` §3.10 の A 案と同じ理由で却下）。原点再設定（案 A・`GridRebase`）の「ワールド座標で一様移動」の前提も崩れる |
| C | `EnableWorldLock = true` のまま何もしない | 却下。**保存したワールドを開いた直後に、ブロックが現実の壁から数 cm ずれる**（World Locking の補正量はセッションごとに違う。`IsWorldLockActive` が false のセッションでは補正が入らない）。実機で再現し得る |
| D | `TrackingSpaceOffset` で相殺する | 却下。相殺量を求めるには「保存時のオフセット」を保存する必要があり、結局 v2 になる |

**A を採る理由（3 点）:**

1. **`GridFrame.Origin` は「ユーザーが立つ床の点」であって「アンカーの位置」ではない。** World Locking を切っても
   tracking space の `y = 0` は**起動時の基準の床**（`OVRManager._trackingOriginType = 1` = FloorLevel）であり、
   その基準は保たれる。
   **★Phase 23: `Origin.y` には tracking space の `y = 0` ではなく「MRUK が返す床の高さ」を入れる**（`02` §2.1.2）。
   World Locking を切る判断（本節）は Phase 23 でも変わらない — むしろ**切らないと `CenterEyeAnchor` が毎フレーム動き、
   MRUK の床アンカーの `y` と `CenterEyeAnchor` の XZ の両方が動いて `Origin` が安定しない**。

2. **原点再設定（`GridRebase`）は「並進のみ・全ブロック一様」を保証している（§`02` §5.4）。** World Locking が
   `TrackingSpace` を回転させると、`GridFrame.YawDegrees` が 0 のままでも**見かけの yaw が変わる**。
   一様性の証明はワールド座標の平行移動だけを仮定しているので、回転が入ると壊れる。
3. **`wants.md` は「現実空間に積む」ことを求めており、`Origin` の安定が最優先。** World Locking は
   「アンカーを親にしないアプリ」のための補助であり、MROCKS は**自分で `Origin` を持つ**ので恩恵が無い。

**A の欠点（受け入れる）:**

| 欠点 | 影響 | 対処 |
|---|---|---|
| 長時間セッションで追跡ドリフトが蓄積し得る | ブロックが現実から数 cm ずれる可能性 | **既存の「原点を再設定」操作**がそのまま対処になる（`GridRebase` で現実に合わせ直す）。`wants.md` が求める操作 |
| `MRUKRoom.IsPositionInRoom` など、World Locking 前提の API の結果が変わる | **使わない**（床の内外判定は `FloorRegion` が行う） | 設計で MRUK の空間クエリを使わない |
| 部屋のローカライズ失敗時は元々 `IsWorldLockActive == false`（補正が入らない） | **A のほうが挙動が一定** | — |

> **無効化の置き場所:** `MrukFloorSurfaceProvider.Awake` で `MRUK.Instance.EnableWorldLock = false`。
> **`MRUK.prefab` の値を書き換えない**（`Library/PackageCache/` 配下は読み取り専用。`AGENTS.md` の「プリファブ既定値を直せない」と同じ制約）。
> `MRUK.Instance` が `Awake` の時点で居ない場合は `Start` で再試行し、**1 回だけ警告**を出す。

### 5.8.6 `AppRoot` の受け取り方（既存の流儀を守る）

```csharp
// AppRoot.cs（既存の _occlusionProviderSource / _lifecycleSource の隣に足す）
[Header("プラットフォーム実装（interface 越し）")]
[SerializeField, Oculus.Interaction.Interface(typeof(IFloorSurfaceProvider)),
 Tooltip("床の供給元。Quest では MrukFloorSurfaceProvider")]
private Object _floorProviderSource;

public IFloorSurfaceProvider FloorProvider { get; private set; }

// Awake
FloorProvider = _floorProviderSource as IFloorSurfaceProvider;
if (FloorProvider == null)
    Debug.LogWarning("[MROCKS] AppRoot: IFloorSurfaceProvider が未設定です。足下平面（±10m）で動作します。…");
```

- **`MROCKS.App` の asmdef に `MROCKS.Platform.Quest` も `meta.xr.mrutilitykit` も足さない。** 既存の `IOcclusionProvider` と完全に同じ流儀。
- **未設定時は `LogWarning`（`LogError` ではない）。** 床が無くてもアプリは動く（フォールバック床で配置可能）。`IOcclusionProvider` と同じ判断。
- `FloorSurfaceService`（`App/World`）が `FloorProvider` を受け取り、`Changed` を購読してグリッドと配置可否を更新する。

### 5.8.7 将来の visionOS / 汎用 OpenXR 実装手順

1. `MROCKS.Platform.VisionOs` asmdef を追加（`includePlatforms: ["VisionOS"]`）。
2. `ArkFloorSurfaceProvider : IFloorSurfaceProvider` を実装。
   - ARKit のシーン再構成（`SceneReconstructionProvider`）から床の水平面を取る、または `ARRaycastManager` の平面を取る（**Unity 側 API 名は未確認（推測）**）。
   - 高さは `ARRaycastHit.pose.position.y`。
3. `MrukFloorGeometryMapper` に相当する変換を visionOS 側に置く。
4. `MROCKS.App` / `MROCKS.Core` は**無変更**。`AppRoot` のシリアライズ参照が `IFloorSurfaceProvider` を実装したコンポーネントをそのまま受ける。

---

## 6. シーン構成（`SampleScene` の改修後）

```
SampleScene
├── Directional Light                     （既存・維持）
├── Global Volume                          （既存・維持）
├── [BuildingBlock] OVRComprehensiveInteractionRig （既存・_ovrCameraRig を配線済み）
├── Pointable Canvas Module                （既存・維持。_exclusiveMode: 1 を実測確認）
├── UIContainer                            （既存・Grabbable。_throwWhenUnselected を 0 に変更済み）
├── GrabBar                                （既存・維持）
├── ISDK_HandGrabInteraction               （既存・維持）
├── ISDK_PokeInteraction                   （既存・維持）
├── PassthroughLayer                       （既存・OVRPassthroughLayer）
├── OVRCameraRig                           （既存。_trackingOriginType: 1 = FloorLevel を維持）
├── EnvironmentDepthManager                （既存。_occlusionShadersMode: 2, _removeHands: 0）
├── Directional Light / Global Volume      （既存・維持）
├── WorldRoot                              ★WorldRenderer + Blocks の親
├── GridRoot                               ★GridLineRenderer（床のみ・162 本）+ GridLinesMinor（子）
│   └── OriginMarker                       ★OriginMarkerRenderer（子なので SetActive で消さない）
├── MRUK                                   ★新規: MRUK.prefab のインスタンス（§5.8）。EnableWorldLock は実行時に false
└── MrocksRoot                             ★空 GameObject（論理的なまとめ）
    ├── AppRoot                            ★唯一のエントリポイント。Occlusion/Lifecycle/Floor の interface 参照も持つ
    ├── BlockPlacementController           ★配置 / 削除
    ├── BlockPreviewVisual                 ★2 段階プレビュー
    ├── DeleteHighlightVisual              ★削除モードの赤球ポインタ + 赤い加算輪郭（§7.4）
    ├── BlockRayRouter                     ★IsdkBlockRaySource × 2 を primary として保持
    ├── UIFollow                           ★パネル追従
    ├── HandVisualVisibility               ★CG の手を既定で非表示（§7.3）
    ├── BlockRenderDiagnostics             ★実機描画診断（[MROCKS][DIAG]、-450 の後）
    ├── FloorSurfaceService                ★新規: provider + フォールバック + グリッド/配置への配信（§1.6.4）
    ├── Support                            ★（入れ物）
    │   ├── EnvironmentDepthOcclusionProvider  IOcclusionProvider 実装（A3）
    │   ├── QuestAppLifecycleSource            IAppLifecycleSource 実装（A3）
    │   ├── MrukFloorSurfaceProvider           ★新規: IFloorSurfaceProvider 実装（A3・MRUK 依存）
    │   ├── QuestRigAutoWiring                 _ovrCameraRig null の実行時ガード（A3）
    │   ├── QuestPlatformInfo                  IPlatformInfo 実装（A3）
    │   ├── InputFocusGate
    │   └── UnsavedChangesWatcher
    └── UI                                 ★
        ├── StartupPanel                   （非アクティブで保持）
        ├── BlockPalettePanel              （非アクティブで保持）
        ├── ToolPanel                      （非アクティブで保持）
        ├── ConfirmDialog                  （非アクティブで保持）
        └── StatusBanner                   （非アクティブで保持）
```

> **`MRUK.prefab` の置き方（2026-12-01 追加）:** `Library/PackageCache/com.meta.xr.mrutilitykit@26f06c35cd18/Core/Tools/MRUK.prefab`
> をシーンにインスタンス化する（プレハブは読み取り専用なので**値を書き換えない**）。
> 実測した既定値: `EnableWorldLock: 1`（→ §5.8.5 のとおり実行時に false へ）/ `SceneSettings.DataSource: 2`（= `DeviceWithPrefabFallback`）/
> `SceneSettings.LoadSceneOnStartup: 1`。**`DataSource: 2` は Editor / Simulator でも Prefab のサンプル部屋に落ちる**ので、
> 床検出の動作確認を Editor で行える（`Core/Rooms/Prefabs/{Bedroom,LivingRoom,Office,...}` が同梱されているのを実測）。
> `MRUK.Awake` は `OVRCameraRig.Instance` を要求する（`MRUK.cs` L575–578）。**シーンに `OVRCameraRig` があるので満たされる。**

> **実測の補足（`SampleScene.unity`）:**
> - `IsdkBlockRaySource` は **[BuildingBlock] OVRComprehensiveInteractionRig のプレハブインスタンス配下に追加**されている
>   （`m_AddedComponents` で 2 つ。`_sourceId: right-controller` / `right-hand`）。`MrocksRoot` の子ではない。
> - `WorldRoot` / `GridRoot` は **シーン root**（`MrocksRoot` の子ではない）。`WorldRenderer` が `GridRoot` の
>   `GridLineRenderer` と `OriginMarker` をシリアライズ参照している。
> - 5 つの UI パネルはすべて `m_IsActive: 0` で保存されており、`AppRoot` が `SetVisible(true)` したときに
>   `Awake → BuildUi` が走る（`PanelView` の設計。§3.6）。
> - `Sphere`（デモ残骸）は**既に削除済み**（シーンに存在しない）。`ball-color.mat` も参照されていない。

**`UIContainer` を流用する理由:** `wants.md` の「ユーザーの目の前へ表示」「設定パネル」は、既にシーンにある `UIContainer`（`Rigidbody` + `Grabbable` + `SphereCollider`）で要件を満たせる。**作り直さない。**

ただし `UIContainer` は `_throwWhenUnselected: 1` だったので、投げると UI が行方不明になる。**実装で `0` に変更済み**（`SampleScene.unity` L2312）。
なお **`ToolPanel` の親にはしていない**（§3.4 の逸脱参照）。`UIContainer` はシーン root に残っている。

---

## 7. レイヤとマテリアル

### 7.1 レイヤ追加（`TagManager.asset`・実装済み）

| レイヤ番号 | 名前 | 用途 | 理由 |
|---|---|---|---|
| 8 | `MrocksBlock` | 配置済みブロック | 配置レイのヒット対象を限定する（UI や手を拾わない） |
| 9 | `MrocksPreview` | 配置プレビュー | レイのヒット対象外（`Physics` レイヤマスクで除外） |

実測: `TagManager.asset` L43–44。名前解決は `MrocksLayers`（`App/World/MrocksLayers.cs`）が行い、
**未定義なら `0`（Default）へフォールバックして 1 度だけ警告**する（別プロジェクトへコピーしたときに描画を止めないため）。

配置レイのヒットマスクは `MrocksLayers.PlacementHitMask = (1 << 0) | BlockMask`（Default + MrocksBlock）。

### 7.2 シェーダ（実装後の実体）— **最重要**

**MROCKS は自前の 4 シェーダだけを使う。** すべて `Assets/Mrocks/Resources/` 配下で、
`GraphicsSettings.m_AlwaysIncludedShaders` にも登録済み（`GraphicsSettings.asset` L37–40）。

| 用途 | シェーダ名（文字列定数） | ファイル | ブレンド | 理由 |
|---|---|---|---|---|
| ブロック本体 | `MROCKS/BlockOccluded`（`BlockMaterials.LitShaderName`） | `MrocksBlockOccluded.shader` | `Blend One OneMinusSrcAlpha`（乗算済み） | 遮蔽のキーワード（`SOFT_OCCLUSION` / `HARD_OCCLUSION`）を `multi_compile` で持ち、`_OcclusionEnabled` が 1 のときだけ遮蔽を掛ける |
| 透明度 0% の輪郭 | `MROCKS/BlockOutline`（`BlockMaterials.UnlitShaderName`） | `MrocksBlockOutline.shader` | `Blend SrcAlpha OneMinusSrcAlpha`（通常） | 0% でも位置が分かるようにする。遮蔽は同じく `_OcclusionEnabled` で制御 |
| プレビュー輪郭（発光） | `MROCKS/PreviewGlow`（`BlockMaterials.PreviewGlowShaderName`） | `MrocksPreviewGlow.shader` | `Blend SrcAlpha One`（**加算合成**）/ `ZWrite Off` / `Cull Front` | URP Unlit には `_EmissionColor` が無く、`_SURFACE_TYPE_TRANSPARENT` は `shader_feature_local` なのでビルドで剥がれ得る。専用シェーダで固定する |
| グリッド・原点マーカー・代替 | `MROCKS/Unlit`（`BlockMaterials.GridShaderName` / `FallbackShaderName`） | `MrocksUnlit.shader` | — | 遮蔽不要。`Cull Off`。**削除モードの赤球ポインタにも使う**（`Cull Front` だと手前半球が捨てられて見えなくなる） |

**使わないシェーダ（重要）:**

| シェーダ | なぜ使わないか |
|---|---|
| **`EnvironmentDepth/OcclusionLit`** | SDK の遮蔽シェーダ。`wants.md` の要件自体は満たせるが、**MROCKS の色・透明度の扱い（SRP Batcher 下でマテリアルを色 × 透明度ごとに持つ）と `_OcclusionEnabled` による「深度未準備なら遮蔽しない」安全弁を自分で持ちたい**ため、同じブレンド規約で自前実装に置き換えた（`findings.md` §20→§22 の経緯） |
| **`EnvironmentDepth/URP/OcclusionUnlit`** | 同上。輪郭は自前の `MROCKS/BlockOutline` |
| **`Universal Render Pipeline/Unlit`** | **これが実機不具合の真因**（下記）。ビルドから除外され `Shader.Find` が `null` を返す |

**実機 2026-11-29 の不具合と原因（`findings.md` §22）:**

```
実機ログ:
  [MROCKS] シェーダ 'Universal Render Pipeline/Unlit' が見つかりません。
  ArgumentNullException: Parameter name: shader
    at UnityEngine.Material.CreateWithShader
    at Mrocks.App.World.BlockMaterials.Create(...)
    at Mrocks.App.World.GridLineRenderer.EnsureMaterial()
    at Mrocks.App.World.GridLineRenderer.Rebuild(...)
    at Mrocks.App.World.WorldRenderer.Render(WorldData world)   ← ★ここで例外
```

1. URP の `Unlit` はどのマテリアルからも参照されず `m_AlwaysIncludedShaders` にも無いため、**プレイヤービルドから除外**される。
2. `BlockMaterials.Create` のフォールバック先も同じ `Universal Render Pipeline/Unlit` だったので、両方 `null`。
3. `new Material(null)` が `ArgumentNullException` を投げ、**`WorldRenderer.Render` の手順 2/3（グリッド再生成）で中断**。
   手順 4 のブロック描画ループに到達せず、**ブロックが 1 個も作られない**。
4. エディタでは `Shader.Find` がプロジェクト内の全シェーダを検索できるため**再現しない**（＝「エディタでは正常、実機だけ見えない」の説明）。

**再発防止（触ると壊れる箇所）:**

| 対策 | 実装 |
|---|---|
| 必ずビルドに含める | `Assets/Mrocks/Resources/` 配下に置く（`Resources/` は常にビルドへ含まれる）+ `m_AlwaysIncludedShaders` に登録 |
| 例外を投げない | `BlockMaterials.Create` はシェーダ不在時に **`null` を返す**。呼び出し側は描画をスキップする |
| グリッドの失敗を隔離 | `WorldRenderer.ApplyFrameDecorations` が `GridLineRenderer.Rebuild` を `try/catch` で囲む（`GridLineRendererTests` に失敗注入 `RebuildFailureForTest` あり） |
| 失敗を覚えない | `BlockMaterialCache` は **`null` をキャッシュしない**（次回リトライできる） |
| 回帰テスト | `ShaderResolutionRegressionTests`（14 件）/ `BlockMaterialCacheTests`（10 件）/ `BlockRenderPlayModeTests`（5 件） |

**色の規約（`BlockAppearanceResolver.Resolve`）:**

```csharp
// MROCKS/BlockOccluded は Blend One OneMinusSrcAlpha（乗算済み）。
// RGB をそのまま渡すと加算されて明るく飛ぶので、α を掛けてから渡す。
if (alpha01 <= 0)
    return (TransparentOutline /* MROCKS/BlockOutline */, linear with a = OutlineAlpha(0.15f));

return (Lit /* MROCKS/BlockOccluded */, new Color(linear.r * alpha, linear.g * alpha, linear.b * alpha, alpha));
```

`MROCKS/BlockOutline` は通常の α ブレンドなので **α を掛けない**。この違いを間違えると半透明ブロックが白飛びする
（`WorldRendererTests.Appearance_SemiTransparent_PremultipliesRgb` で固定）。
色は `PaletteSpec.Linear(color)`（sRGB hex → `Color.linear`）で求める。**Linear 値をハードコードしない。**

**`MaterialPropertyBlock` は使わない（`findings.md` §20 原因 2）:**
`GraphicsSettings.useScriptableRenderPipelineBatching == true` のとき、`MaterialPropertyBlock` による
`CBUFFER_START(UnityPerMaterial)` 内プロパティの上書きは**無効**になる（全ブロックがマテリアル初期値の白になった）。
→ `BlockMaterialCache` が **色 × 透明度（% の整数）× 種別** ごとにマテリアルを1個ずつ遅延生成する。
キーに `float` を使わない（`AlphaPercent` は `int`）。生成数は最大 9 色 × 101 段階 × 3 種だが、使われた組合せだけ。

### 7.3 CG の手の非表示（`HandVisualVisibility`・Phase 13）

`App/Visuals/HandVisualVisibility.cs`。**既定で CG の手を非表示**（`_hideHandVisuals = true`）。

| 項目 | 内容 |
|---|---|
| なぜ必要か | パススルーで現実の手が見えているところへ ISDK の `HandVisual` がボーン追従メッシュを重ねるため、手が二重に見える。`wants.md` の「現実の手を表示する仕組み／CG の手でのオクルージョンは禁止」に合わせる |
| 単独の API で足りない理由 | `HandVisual.ForceOffVisibility` が面倒を見るのは 1 つの `SkinnedMeshRenderer` だけで、どちらかは `#if ISDK_OPENXR_HAND` で `_skinnedMeshRenderer` / `_openXRSkinnedMeshRenderer` が切り替わる。シーンには両系統が同居している |
| 対策 | `ForceOffVisibility = true` **+ 両方の `SkinnedMeshRenderer` を明示的に `enabled = false`**（二重の防御）。private フィールドは `System.Reflection` で読む（ランタイムに `SerializedObject` が無いため） |
| 適用タイミング | `Awake` / `OnEnable` / `Start`（`HandVisual.Start` の後）。**毎フレームは回さない**（`ForceOffVisibility` が追跡中も維持する） |
| 切替 API | `SetVisualsHidden(bool)`。`AreVisualsHidden` は**設定値**を返す（EditMode では `Awake` が走らないため、適用結果を返すと誤読する） |
| シーン | `MrocksRoot/HandVisualVisibility`（`_hideHandVisuals: 1`、左右の `HandVisual` を配線済み） |
| テスト | `HandVisualVisibilityTests`（9 件） |

> **`wants.md` との関係:** CG の手を**描画しない**ので、「CG の手やボーンを用いてのオクルージョン」は構造的に起こり得ない。
> `EnvironmentDepthManager.RemoveHands = false` により現実の手は深度に含まれ、ブロックを隠す。

### 7.4 削除モードの視覚フィードバック（`DeleteHighlightPlanner` / `DeleteHighlightVisual`・Phase 12）

| 要素 | 値 | 出所 |
|---|---|---|
| レイ先端のポインタ | **赤い球・直径 2cm**（`PointerDiameterMeters = 0.02f`）/ 加算量 α 0.85（`PointerAlpha`） | `DeleteHighlightVisual` |
| ポインタを出す条件 | レイが使える限り常に（何も無い空間を指していても `rayOrigin + forward * 1.5m` に出す） | `DeleteHighlightPlanner.PointerFallbackDistanceMeters` |
| 削除対象の輪郭 | **赤い加算合成の箱・1.05 倍**（`OutlineScale = 1.05f`）。削除は取り消せないので配置プレビュー（1.04）より大きく | `DeleteHighlightPlanner` |
| 輪郭の最小帯幅 | 4mm（`OutlineMinBandMeters`）。小さいブロックでも輪郭が見えるように | 同上 |
| 表示の決定 | **毎フレーム `DeleteHighlightPlanner.Resolve` に決めさせる**。`Place` モードでは必ず `Hidden` を返すので、モードを抜けた瞬間の消し忘れが構造的に起きない | 同上 |
| 使うシェーダ | 輪郭 = `MROCKS/PreviewGlow`（加算合成・`Cull Front`）/ ポインタ = `MROCKS/Unlit`（`Cull Off`） | 同上 |

> **なぜイベント購読ではなくポーリングか:** モード変更の経路が「パレット UI」「`BlockPlacementController.Mode` の直接代入」「テスト」の 3 つあり、
> イベントだと経路を 1 つ足したときに購読が漏れる。純ロジックが毎フレーム状態を返す形にして、EditMode で固定した
> （`DeleteHighlightTests` 18 件）。

---

## 8. 起動と初期化順序

`DefaultExecutionOrder` で順序を固定する。DI フレームワークは使わない。

| 順序 | コンポーネント | 実装での付与 | 責務 |
|---|---|---|---|
| -1000 | `QuestRigAutoWiring` | **`[DefaultExecutionOrder(-1000)]` あり** | `OVRCameraRigRef._ovrCameraRig` の null 修復 |
| **-500** | **`MrukFloorSurfaceProvider`**（新規） | **`ExecutionOrder = -500` を付ける** | **`MRUK.EnableWorldLock = false` を書く（§5.8.5）。`AppRoot`（-450）より先に World Locking を止めないと、起動直後の `CenterEyeAnchor` が動いて `GridFrame.Origin` がずれる** |
| -450 | `AppRoot` | **`[DefaultExecutionOrder(-450)]` あり** | `WorldRepository` / `AppStateMachine` 生成、画面 View の解決、`IOcclusionProvider` / `IFloorSurfaceProvider` 解決 |
| **-420** | **`FloorSurfaceService`**（新規） | **`ExecutionOrder = -420` を付ける** | **`AppRoot` の後・ルーターの前。provider の `Changed` 購読と初回 `Refresh`** |
| -410 | `IsdkBlockRaySource` | **あり** | `IsAvailable` / `IsOverUI` をルーターが読む前に更新 |
| -400 | `BlockRayRouter` | **あり** | `BlockRaySelector.Tick` の駆動 |
| -350 | `InputFocusGate` | **あり** | フォーカス購読（`BlockRayRouter` の後） |
| -300 | `WorldRenderer` | **なし**（定数のみ） | `WorldData` → シーン構築。`BlockPlacementController` から同期呼び出しされるため実害なし |
| -250 | `BlockPreviewVisual` | **なし**（定数のみ） | プレビュー描画。同上 |
| -200 | `BlockPlacementController` | **あり** | 配置 / 削除（`Update`）。**`PlacementReachability` をここから呼ぶ** |
| 0 | `PanelView`（各 View の基底） | **あり**（`PanelView.ExecutionOrder = 0`） | 表示のみ。`LateUpdate` で `Canvas.worldCamera` 補正 |
| 100 | `UnsavedChangesWatcher` | **あり** | ライフサイクルイベント購読（他が初期化された後） |
| 100 | `UIFollow` | **あり**（`[DefaultExecutionOrder(100)]` 直書き） | パネル追従 |
| **100** | **`HandVisualVisibility`** | **あり**（`ExecutionOrder = 100`） | **`HandVisual`（実行順 0）の後に CG の手を無効化する（§7.3）** |
| **100** | **`BlockRenderDiagnostics`** | **あり**（`ExecutionOrder = 100`） | **他の `MROCKS` コンポーネントの `Awake` が終わってから、起動時の実測値を 1 回だけ `[MROCKS][DIAG]` で出す** |

**相対順序の要点:**
- **`MrukFloorSurfaceProvider`（-500）の `Start` は `MRUK` の `Awake` より後になる。** Unity は全 `Awake` を実行してから
  `Start` を実行するので、`Start` 内なら `MRUK.Instance` が入っている（`MRUK.cs` L585 の `Awake` で設定）。
  `ExecutionOrder = -500` は**全 `Start` の中での順序**を決める指定。`AppRoot`（-450）の `Start` より先に走るので、
  `AppRoot.Start` が `FloorProvider.Refresh()` を呼ぶ時点で World Locking は止まっている。
- **`MrukFloorSurfaceProvider` は `Awake` で `MRUK.Instance` を触らない。** `MRUK` の `Awake` が走る前かもしれない。
- `HandVisualVisibility` は `HandVisual`（0）より後でなければならない。
- `BlockRenderDiagnostics` は `AppRoot`（-450）と `WorldRenderer` / `BlockPlacementController` の初期化が済んだ後に動く必要がある。

**設計書 §8 との不一致（実測）:** 設計時の表にあった `PlatformServices`（-500）は**存在しない**（§5.7）。
また `WorldRenderer` / `BlockPreviewVisual` には `ExecutionOrder` 定数と XML doc のコメントはあるが
**`[DefaultExecutionOrder]` 属性が付いていない**。両者とも `BlockPlacementController.Update` から
同期呼び出しされるため順序に依存せず、実害は無い。**属性を足すか、定数を消すかを決めるのが課題**（`00-index.md` N2）。

`Boot` 完了条件: 上記すべての `Awake` が終わり、`AppRoot.Start` で
`_stateMachine.NotifyInitialized(IsInitialized)` → `TryEnableOcclusion()` を呼ぶ（`Boot` → `StartupMenu`）。
読込・保存は同期なので `WorldLoading` / `Saving` は 1 回の呼び出しの中で完結し、観測上ほぼ見えない。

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
| **「理由 × ボタン → 状態機械操作」を純ロジックの対応表に切り出す**（§3.7・実装で追加） | `ConfirmDialogView` が状態機械の内部事情を知ると B-1（ダイアログが固まる）を再発させる。本番とテストが同じ関数を通る | View が理由ごとに if 分岐 → テストが本番経路を通らない |
| **`csc.rsp` で CS8509 をエラー化**（§2.2.1・実装で追加） | enum 追加時の分岐漏れをコンパイルで止める。`#pragma warning error` は CS1634 で不可 | コメントとレビューで守る → B-1 と同じ穴が再発する |
| **`IsDirty` を指紋比較で導出**（実装で追加した含意） | 「配置して削除して元に戻した」で誤警告を出さない。`MarkSaved` の呼び忘れ事故も起きない | bool フラグ → 復元（`BeginRestored`）で「未保存から開始」を表現できない |
| **床を `GridFrame` に入れず `FloorRegion` として別に持つ**（2026-12-01・§5.8） | 床は「部屋の事実」、`GridFrame` は「ワールドの事実」。寿命が違う。保存形式も変えず、`GridRebase` の一様性保証に新しい前提を足さない | `GridFrame.FloorPolygonLocal`（原点再設定で再変換が必要）→ `02` §2.4.1 の B / C |
| **`MRUK.EnableWorldLock = false`**（2026-12-01・§5.8.5） | World Locking が `TrackingSpace` を動かすと `GridFrame.Origin`（= `CenterEyeAnchor` 由来）が保存時の現実の点とずれ、ワールド全体が平行移動する。MROCKS は自分で `Origin` を持つので恩恵が無い | アンカー相対で持つ → 保存形式 v2 + `GridRebase` の前提崩壊 |
| **床検出も `IFloorSurfaceProvider` でプラットフォーム分離**（2026-12-01） | `wants.md` の「各プラットフォームごとに個別実装・ビルド時に切り分け」を床にも適用。`MRUK` の型が `MROCKS.Platform.Quest` から出ない | `App` で MRUK を直接触る → visionOS 追加時に `App` の全面改修になる |
| **配置可否は「① レイからセルを決める ② そのセルが置けるか判定する」の 2 段**（2026-12-01） | `SurfaceOffsetMeters` / `FacingNormal` の既存仕様を壊さず、積み上げ（上面ヒット → 1 つ上）もそのまま通る | `BlockPlacementPlanner.Resolve` の中で床判定を混ぜる → 既存テスト 24 件の意味が変わり、積み上げの回帰が読みにくくなる |
| **パネルの重なり回避は「視角（角度）ベースの矩形」で判定**（2026-12-01・`03` §3.8） | パネルの見え方は距離で変わる。ワールド矩形で比べると「遠くの大きいパネル」と「近くの小さいパネル」の重なりを取り違える | ワールド AABB で判定 → 距離差で誤判定（§`03` §3.8.3 の C 案） |

---

## 10. 実機確認が必要な未検証事項（Simulator では判定できない）

Simulator（macOS）は Environment Depth を供給しない（W5）ため、以下は **Quest 3 実機でのみ**判定できる。
設計としては「判定できていない」ことを明示し、PlayMode テストの対象外とする。

> **実機確認の結果（2026-11-30）:** H1（日本語表示）/ H4（遮蔽）は実機で確認済み、H2 / H8 は**解消済み**。H3 は SOFT 遮蔽つきの描画を確認済みで詳細のみ未検証。H5 / H6 / H7 は残る。

| # | 項目 | なぜ Simulator で判定できないか | 状態 | 関連 |
|---|---|---|---|---|
| H1 | **日本語フォントが表示されるか** | `UiFont` は `Font.CreateDynamicFontFromOSFont` で OS フォントを要求する。macOS は `Hiragino Sans` で解決できるが、**Android に `Noto Sans CJK JP` / `Droid Sans Fallback` がある保証はない**。解決できないと豆腐（□）になる | **実機で日本語が表示されることを確認済み。残るのは他言語端末での確認** | `03` §3.2 |
| H2 | ~~グリッド線の視認性~~ | `MeshTopology.Lines` は 1px 固定で遠方が潰れる | **解決済み: 板ポリゴン化（`GridMeshBuilder.CreateRibbon` が既定）+ 主線 6mm / 補助線 2.5mm + 濃淡** | `04` T7 / §7.1 |
| H3 | **半透明ブロックの描画順** | `MROCKS/BlockOccluded` は透明パス（`renderQueue = 3000`）で描く。α < 1 で前後関係が破綻しないかは実機の深度テクスチャが要る | **実機で SOFT 遮蔽つきの描画を確認済み。より細かい前後関係は未検証** | `01` §7.2 |
| H4 | ~~遮蔽そのものの見た目（Soft / Hard）~~ | depth が供給されない | **解決済み（実機）: `USE_SCENE` 許可後に深度が届き、SOFT 遮蔽が動くことを `[MROCKS][DIAG]` ログで確認** | `01` §5.4.1 |
| H5 | **`Canvas.worldCamera` の `LateUpdate` 補正が安定するか** | `PointableCanvas` が `OnEnable` で `worldCamera` を上書きする。実機のフレーム順で競合しないかは未確認 | 未確認（パネルは表示されているので実害は観測されていない） | `03` §3.2 |
| H6 | **フォーカス往復時に配置が復活しないか** | `PlacementGate` で論理的に防いでいるが、Universal Menu の実際のイベント順は実機依存 | 未確認 | `03` §2.3 |
| H7 | **Depth API の近距離精度（0.2m 未満）** | 実機のみ。`_minimumPlacementDistance = 0.3m` で回避しているが、境界の見え方は未確認 | 未確認 | `03` §4.5 |
| H8 | ~~削除モードで「何が消えるか」の視覚フィードバックが無い~~ | 設計上の未解決だった | **解決済み: `DeleteHighlightPlanner` / `DeleteHighlightVisual`（赤球 2cm + 赤い輪郭 1.05 倍）** | §7.4 |
| **H9** | **床検出（MRUK）が実機で動くか** | Simulator は `MRUK.prefab` の `DataSource: 2`（`DeviceWithPrefabFallback`）で Prefab のサンプル部屋に落ちるため、**実機の Space Setup で得た床の輪郭が正しく取れるかは判定できない**。部屋の形・家具の有無・複数床の有無は実機依存 | **未確認（新規）** | §5.8 |
| **H10** | **`MRUK.EnableWorldLock = false` で長時間セッションのドリフトが許容範囲か** | 実機のトラッキングでしか測れない。World Locking を切る判断（§5.8.5）の妥当性はここで決まる | **未確認（新規）** | §5.8.5 |
| **H11** | **床ポリゴンの頂点数がクリップ性能に与える影響** | 実機の Space Setup が返す輪郭の点数が不明（`02` DM7）。O(頂点数 × 線分数) のクリップは床が変わったときだけ走る設計だが、上限値を実測してから決める | **未確認（新規）** | `03` §1.6.5 / `04` T20 |

### 10.1 実機での既知の残課題

| # | 項目 | 内容 |
|---|---|---|
| R1 | `com.oculus.vrshell` が「MR ホームワールドでない」としてシェル側の深度レイヤを pause する | `findings.md` §26 の「原因 2」。**アプリ側のプロバイダは止まらず `IsDepthAvailable` は true のまま**なので遮蔽は動く。シェル側レイヤの扱いは未調査（`00-index.md` N15） |
