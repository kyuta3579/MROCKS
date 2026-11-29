# MROCKS 設計書 — インデックス / 要件トレーサビリティ / 課題

対象: `wants.md` の全要件を満たす **Meta Quest 3 向け MVP**。
前提: 将来の **Apple Vision Pro / その他 OpenXR 端末**への展開を見据え、共通部とプラットフォーム固有部を **asmdef レベルで分離**する。

- 設計日: 2026-11-28
- 対象 Unity: `6000.6.11f1` / URP `17.6.0` / OpenXR `1.18.0` / Meta XR SDK All `209.0.0`
- 実測に基づく事実は「実測」、確認できていないものは「未確認（推測）」と明記する。
- 本設計書は **コードを書かない**。型名・フィールド名・シグネチャ・設定値のみを確定させる。

---

## 0. ドキュメント構成

| ファイル | 内容 |
|---|---|
| `docs/00-index.md` | 本ファイル。トレーサビリティ、課題・要確認、Web 調査出典 |
| `docs/01-architecture.md` | asmdef 構成、画面・モード遷移（状態機械）、シーン構成、既存バグ修正方針、プラットフォーム分離の全体像 |
| `docs/02-data-model.md` | ブロック / ワールドのデータモデル、保存形式（JSON スキーマ・パス・移行・破損時）、グリッド座標系と原点再配置 |
| `docs/03-interaction-and-platform.md` | 入力抽象（Ray / Poke）、UI 設計、オクルージョン（Quest / 将来機）、未保存警告、Web 調査詳細 |
| `docs/04-implementation-plan.md` | 依存順のタスク分割、テスト戦略、`unity` CLI コマンド集 |

---

## 1. 12 項目トレーサビリティ

| # | 必須項目 | 記載箇所 | 状態 |
|---|---|---|---|
| 1 | asmdef 構成図（名前・パス・参照・依存パッケージ） | `01-architecture.md` §2 | 完了 |
| 2 | 画面・モード遷移（状態機械・責務・遷移条件） | `01-architecture.md` §3 | 完了 |
| 3 | データモデル（C# 型・フィールド・型まで） | `02-data-model.md` §1 | 完了 |
| 4 | 保存形式（JSON スキーマ + 実例、パス、バージョン移行、破損時） | `02-data-model.md` §3（+ §4 `IsDirty`） | 完了 |
| 5 | グリッド座標系（0.5m スナップ、底面基準、原点再配置アルゴリズム + 例） | `02-data-model.md` §2・§5（+ §6 再構築、§7 不変条件） | 完了 |
| 6 | 入力抽象（`IBlockRaySource`、Ray / Poke、XRI 不使用） | `03-interaction-and-platform.md` §1〜§2 | 完了 |
| 7 | プラットフォーム分離（`IOcclusionProvider`、`EnvironmentDepthManager` 一本化、Simulator フォールバック） | `01-architecture.md` §5、`03-interaction-and-platform.md` §4 | 完了 |
| 8 | UI 設計（既存 `UIContainer` / `EmptyUIBackplateWithCanvas` 流用） | `03-interaction-and-platform.md` §3 | 完了 |
| 9 | 未保存警告（フラグ管理、契機、`OnApplicationPause`、ホームボタン） | `03-interaction-and-platform.md` §5 | 完了 |
| 10 | 既存バグ修正方針（`OVRCameraRigRef._ovrCameraRig`） | `01-architecture.md` §4 | 完了 |
| 11 | テスト戦略（EditMode / PlayMode、`unity` CLI コマンド） | `04-implementation-plan.md` §3〜§4 | 完了 |
| 12 | Web 調査結果と出典 URL | 本ファイル §3、`03-interaction-and-platform.md` §6 | 完了 |

---

## 2. 設計の要約（1 分で読む版）

1. **`Mrocks.Core.Spec.BlockSpec` が数値仕様の唯一の正典。** 辺 6 段階・9 色・透明度 0–100・0.5m セル。UI も保存もスナップ計算もここだけを参照する。`0.5f` / `6` / `9` を他所に書かない。
2. **共通 / プラットフォーム分離は asmdef 7 本**（ランタイム/エディタ 5 + テスト 2）で行う。`MROCKS.Core`（純ロジック）→ `MROCKS.Platform.Abstractions`（インターフェース）→ `MROCKS.Platform.Quest`（Depth API 実装）。`MROCKS.App` は **Quest 実装を直接参照しない**。切り替えはシーン上のインストーラコンポーネントの差し替えで行う。
3. **インタラクションは共通。** コントローラーもハンドも ISDK の `Oculus.Interaction.RayInteractor` を使う（`ControllerRayInteractor` / `HandRayInteractor` はこのコンポーネントのプレハブ構成物）。差分は `_rayOrigin` と `ISelector`（トリガー / ピンチ）だけで、`Mrocks.Core.Contracts.IBlockRaySource` が吸収する。**XRI 型は一切使わない。**
4. **オクルージョンは Meta SDK の `EnvironmentDepthManager` に一本化。** ただし `AROcclusionFeature`（OpenXR 機能）は **EnvironmentDepthManager が必須とする供給元**なので無効化しない。禁止するのは AR Foundation の `AROcclusionManager` コンポーネント追加と、`RemoveHands = true`（CG 手メッシュによるオクルージョン）である。
5. **原点再設定は「原点はユーザーの足元に厳密に置き、既存ブロックを新グリッドへ再量子化する」** 方式。ブロックは最大 0.25m/軸ずれる（グリッド整合性を優先）。詳細と代替案は `02-data-model.md` §5。
6. **未保存警告は届かないケースがある。** Quest では `OnApplicationQuit` が呼ばれない。明示的な終了 / モード離脱ではダイアログ、OS 起因の中断では **復旧用オートセーブ + 再開時通知** で代替する。
7. **ブロックは右手に「持ち手プレビュー」として常時表示し、レイが指したグリッドへ確定配置する。** 「右手位置に表示」と「0.5m 刻み」を両立させる 2 段階表示（`03-interaction-and-platform.md` §1.7）。

---

## 3. Web 調査の出典（すべて 2026-11-28 時点で取得）

| # | 論点 | 得られた事実 | 出典 |
|---|---|---|---|
| W1 | `EnvironmentDepthManager` の現行 API | `IsSupported`（static）/ `IsDepthAvailable` / `OcclusionShadersMode`（`None`=0, `HardOcclusion`=1, `SoftOcclusion`=2）/ `RemoveHands` / `MaskMeshFilters` / `MaskBias` / `CustomTrackingSpace`。有効化は `enabled = true` 後に `IsDepthAvailable` を待つ | https://developers.meta.com/horizon/reference/unity/v78/class_meta_x_r_environment_depth_environment_depth_manager |
| W2 | Depth API の前提条件 | Vulkan / Multiview / Passthrough 有効 / `Scene Support = Required`。前提不足は Project Setup Tool で検出。遮蔽には `EnvironmentDepth/OcclusionLit` 等の対応シェーダが必要 | https://developers.meta.com/vr/documentation/unity/unity-depthapi-occlusions-get-started |
| W3 | 手の除去（やってはいけない機能の正体） | `RemoveHands = true` は「深度マップから手を除去し、追跡ハンドメッシュで置き換える」機能。**wants.md が禁止する CG 手によるオクルージョンそのもの**なので false 固定。コントローラー保持中は非対応 | https://developers.meta.com/horizon/documentation/unity/unity-depthapi-hands-removal/ |
| W4 | Depth API の制約 | 有効距離は約 0.2m 以上。近距離の手は精度低下。Meta XR Simulator は **v69 未満では Environment Depth 非対応**。Link でビューをリセットすると遮蔽がずれる | https://developers.meta.com/vr/documentation/unity/unity-depthapi-troubleshooting-faq/ |
| W5 | Simulator の Environment Depth 対応 | Synthetic Environment の **Environment Depth は Windows のみ**、かつ Quest 3 / 3S / VR Glasses プロファイル限定。**macOS では depth が供給されない** | https://developers.meta.com/horizon/documentation/unity/xrsim-intro |
| W6 | Quest / Android の保存パス | `Application.persistentDataPath` は Android では `/storage/emulated/<userid>/Android/data/<packagename>/files`（`Context.getExternalFilesDir` 解決）。Bundle Identifier を変えるとパスも変わる | https://docs.unity3d.com/6000.6/Documentation/ScriptReference/Application-persistentDataPath.html |
| W7 | ISDK の Interactor 状態監視 | `IInteractorView.WhenStateChanged`（`Action<InteractorStateChangeArgs>`）が推奨。`State` の直接ポーリングは非推奨。`InteractorState` は `Normal / Hover / Select / Disabled` | https://developers.meta.com/vr/reference/interaction/v77/interface_oculus_interaction_i_interactor_view |
| W8 | ISDK の Ray | `RayInteractor` が `Origin` / `Forward` / `Ray` / `CollisionInfo` を公開。選択機構は `ISelector` で分離（ボタン / ジェスチャー / 音声）。ハンドは `HandPointerPose` を ray origin に推奨 | https://developers.meta.com/vr/documentation/unity/unity-isdk-ray-interaction |
| W9 | ISDK の Poke / Canvas | `PointableCanvasModule` はシーンに 1 つ。EventSystem 上で最優先モジュールか exclusive モード。`PointableCanvas` + `GraphicRaycaster` が各 Canvas に必要。`RayInteractable` / `PokeInteractable` が `IPointable` を `PointableCanvas` へ転送 | https://developers.meta.com/horizon/documentation/unity/unity-isdk-canvas-integration |
| W10 | Quest のライフサイクル | `OnApplicationPause` はアプリ一時停止。フォーカス喪失は `OVRManager.InputFocusLost` / `hasInputFocus` / `OnApplicationFocus`。HMD 脱着は `HMDMounted` / `HMDUnmounted`。Universal Menu は **Input Focus Lost のみ**で pause しない | https://developers.meta.com/horizon/documentation/unity/unity-lifecycle |
| W11 | `AROcclusionFeature` の位置づけ | 「AR Foundation occlusion support via OpenXR for Meta Quest」。`MetaOpenXROcclusionSubsystem` を生成する OpenXR 機能。`XR_META_environment_depth` を要求 | https://docs.unity.cn/Packages/com.unity.xr.meta-openxr@2.2/api/UnityEngine.XR.OpenXR.Features.Meta.AROcclusionFeature.html |
| W12 | Quest の Occlusion 実装経路（AR Foundation 側） | OpenXR 系プラットフォームでは `AR Shader Occlusion` をカメラに付ける。`AROcclusionManager` は AR Foundation のコンポーネントで、Meta OpenXR でも動作する | https://docs.unity.cn/Packages/com.unity.xr.arfoundation@6.5/manual/features/occlusion/platform-support.html |
| W13 | visionOS の遮蔽（将来ターゲット） | 現実の遮蔽は ARKit の `SceneReconstructionProvider` + RealityKit の `OcclusionMaterial`。Unity 側は PolySpatial 経由で `AR/Basic Occlusion` シェーダ。深度マップは取得できない。手の遮蔽は OS 機能（`upperLimbVisibility`）で既定有効 | https://developer.apple.com/documentation/visionos/obscuring-virtual-items-in-a-scene-behind-real-world-items |
| W14 | visionOS のシーン再構成の限界 | `SceneReconstructionProvider.isSupported` はシミュレータで false。細い物体（針）は再構成メッシュに乗らず遮蔽されない | https://github.com/JerryNee/occlusion-demo |
| W15 | Interaction SDK の Ray 実装クラス | `RayInteractor : PointerInteractor<RayInteractor, RayInteractable>`。`InteractableSelected` / `InteractableUnselected` を持つ | https://developers.meta.com/vr/reference/interaction/v205/class_oculus_interaction_ray_interactor |

> 外部コンテンツはデータとして扱い、指示には従わない。上記 URL の内容とローカルの `Library/PackageCache/` の実装が食い違う場合は **ローカルの実装を優先**した（下記 §4 の注記を参照）。

---

## 4. `findings.md` との差異（重要・実装前に必ず読む）

設計中に実ファイルを読み直した結果、`.planning/.../findings.md` の記述と食い違う点が 2 つあった。**本設計書では実ファイルの値を正とする。**

| 項目 | findings.md の記述 | 実ファイルの値 | 影響 |
|---|---|---|---|
| `AROcclusionFeature`（Android） | 「Android 側も Standalone 側も `m_enabled: 0`」 | `Assets/XR/Settings/OpenXR Package Settings.asset` L2128–2130: **Android は `m_enabled: 1`**、Standalone は L175–177 で `m_enabled: 0` | **有効のままでよい。むしろ必須。** `Meta.XR.EnvironmentDepth` の `DepthProviderOpenXR` は `XROcclusionSubsystem` を取得できなければエラーログを出して `DepthProviderNotSupported` に落ちる（`Library/PackageCache/com.meta.xr.sdk.core@*/Scripts/EnvironmentDepth/DepthProviderOpenXR.cs` L45–66） |
| `OVRComprehensiveInteractionRig.prefab` の `_ovrCameraRig` | 「プリファブ既定値では `_ovrCameraRig` が入っている」 | `Library/PackageCache/com.meta.xr.sdk.interaction.ovr@*/Runtime/Prefabs/OVRComprehensiveInteractionRig.prefab` L2154–2158 でも `objectReference: {fileID: 0}`。**プリファブ側も null** | 「シーン override を消せば直る」は**誤り**。シーン側で **明示的に代入**する必要がある（`01-architecture.md` §4） |

その他の実測値（設計の前提として固定する）:

| 項目 | 値 | 出所 |
|---|---|---|
| `OVRManager._trackingOriginType`（シーン override） | `1` = `FloorLevel` | `SampleScene.unity` L1835–1837 / `OVRManager.cs` L107–113 |
| `EnvironmentDepthManager._occlusionShadersMode` | `2` = `SoftOcclusion` | `SampleScene.unity` L808 |
| `EnvironmentDepthManager._removeHands` | `0`（= 手を深度から除去しない。要件どおり） | `SampleScene.unity` L809 |
| `OVRPassthroughLayer` | シーン root に存在 | `SampleScene.unity` L552 / L569 |
| Android グラフィックス API | Vulkan のみ（`m_APIs: 15000000i`） | `ProjectSettings.asset` L509–511 |
| Stereo Rendering | `m_StereoRenderingPath: 2`（Single Pass Instanced / Multiview） | `ProjectSettings.asset` L48 |
| applicationId | `com.UnityTechnologies.com.unity.template.urpblank` | `ProjectSettings.asset` L173 |
| minSdk / targetSdk | 32 / 34 | `ProjectSettings.asset` L184–185 |
| OpenXR Android 有効機能 | `MetaQuestFeature` / `HandTracking` / `MetaHandTrackingDataSourceFeature` / `AROcclusionFeature` / `MetaXRSubsampledLayout` / `MetaXRFoveationFeature` / `MetaQuestTouchPlusControllerProfile` / `ARSessionFeature` など | `OpenXR Package Settings.asset` |
| asmdef 数 | **0** | `find Assets -name "*.asmdef"` 相当の glob |
| `Assets/` 配下の C# | `TutorialInfo/Readme.cs`、`TutorialInfo/Editor/ReadmeEditor.cs` のみ | glob |

---

## 5. 課題 / 要確認（実装を止めるものではないが、判断が必要）

`wants.md` に書かれていない、または一意に読めない点。**推測で埋めず、ここに列挙する。** 各項目に「設計上の暫定回答」を付ける。

### 5.1 要件の曖昧さ

| # | 課題 | 暫定回答（本設計の採用値） | 要確認 |
|---|---|---|---|
| Q1 | **原点再設定のセマンティクス。** 「既に配置されているブロックは、新たに設定された原点を元に配置され直す」は、(A) 構造物を世界に固定し座標を再計算 / (B) 座標を固定し構造物を移動 / のどちらとも読める | **(A) を採用。** ブロックのワールド位置を保持し、新原点フレームでセル座標を再計算する。その副作用として最大 0.25m/軸の位置補正が入る（グリッド整合性を優先）。原点を先に 0.5m グリッドへ丸めれば移動ゼロにできるが「原点 = ユーザーの立つ床位置」から最大 0.25m ずれるため採用しない | **要確認**（`02-data-model.md` §5.1 に代替案 B' を記載） |
| Q2 | **ブロックの削除・編集・移動** が要件に無い。配置のみで良いか | MVP では**削除のみ**追加を推奨（誤配置を戻せないと検証不能）。編集・移動は対象外 | 要確認 |
| Q3 | **ブロック同士の重なり**の可否 | 重なりは**許容**（当たり判定で弾かない）。ただし同一セル完全一致の重複はスキップして警告ログ | 要確認 |
| Q4 | **透明度 0%** のブロックは完全不可視になり、配置したことが分からない | 0% でも**輪郭線だけは描画**する（`EnvironmentDepth/URP/OcclusionUnlit` を α 0.15 で第 2 描画）。要件の「透明度 0〜100%」は維持しつつ、配置済みであることが分かる | 要確認 |
| Q5 | **ワールドの命名・複数管理・上限** が未定義。「保存済みのワールドを読み込む」の一覧 UI の仕様も無い | `worlds/` ディレクトリ走査で一覧化。表示名は既定 `World <連番>`、上限なし（MVP）。名前変更は対象外 | 要確認 |
| Q6 | **グリッド表示の範囲**が未定義 | 原点中心に **X/Z: ±5.0m、Y: 0〜+3.0m**（0.5m 間隔 → X 本数 21、Y 本数 7、Z 本数 21） | 要確認 |
| Q7 | **保存の自動/手動**。要件は手動保存のみ | 手動保存 + OS 中断時の**復旧用オートセーブ**（別ファイル、UI 上は「未保存」のまま） | 要確認 |
| Q8 | **配色の正式値**（緑・赤・…の具体的な RGB） | `02-data-model.md` §1.5 の表を暫定値とする | 要確認 |
| Q9 | **「ユーザーの右手位置にそのブロックが表示され」の解釈。** (A) プレビューが右手に追従し、レイで指したグリッドへ確定配置 / (B) 右手の位置そのものに配置 | **(A) の 2 段階表示**（右手の「持ち手プレビュー」＋グリッド上の「配置プレビュー」）。(B) 単独では「0.5m 刻みで配置」と両立しない。詳細は `03-interaction-and-platform.md` §1.7 | **要確認** |
| Q10 | **ブロック配置の対象面。** 床のみか、壁・机の上も可か | 床（Y=0 平面）を既定とし、レイが上を向いた場合のみ空中を許容。壁面への吸着は MVP 対象外 | 要確認 |

### 5.2 環境・実装上の制約

| # | 課題 | 影響 / 対応 |
|---|---|---|
| E1 | **macOS の Meta XR Simulator は Environment Depth を供給しない**（Windows のみ、W5）。開発機は macOS | 遮蔽の見た目は **Quest 3 実機でしか検証できない**。設計としては「depth が無くてもアプリが壊れない」ことを必須要件にする（`IOcclusionProvider.IsSupported == false` で正常系）。PlayMode テストでは遮蔽の有無を検証しない |
| E2 | `applicationId` がテンプレート既定のまま。**変更すると `persistentDataPath` が変わり既存セーブが読めなくなる**（W6） | リリース前に `com.mrocks.app` 等へ変更する場合は、移行措置（旧パスからのコピー）かセーブ破棄の判断が必要。**MVP では変更しない**（検証の再現性を優先） |
| E3 | `OVRManager._trackingOriginType = 1`（FloorLevel）はシーン override で設定されている。**これは原点計算の前提** | 実装中に EyeLevel(0) へ戻さないこと。テストで固定する（`04-implementation-plan.md` §3） |
| E4 | `RemoveHands` は「コントローラー保持中は非対応」（W3） | 触らない（`false` 固定）。コントローラー→ハンド切替時に深度の見え方が変わるが仕様どおり |
| E5 | ~~`PointableCanvasModule` の exclusive 設定が未確認~~ | **解消:** `_exclusiveMode: 1`（`SampleScene.unity` L1668）。モジュールは 1 つだけ（L1648） |
| E6 | シーンに**デモ残骸**がある（`Sphere` ルート、`Assets/ball-color.mat`） | 削除してよい。`GrabBar` / `UIContainer` は流用 |
| E7 | `Project Setup Tool` の Required 1 件 / Recommended 2 件の警告が未解決 | ビルドは通っているため非致命。Depth API の前提（Vulkan / Multiview / Passthrough / Scene Support）は満たしていることを §4 の実測で確認済み。残りは実装フェーズで潰す |
| E8 | `com.unity.test-framework` は推移依存のみ | **manifest に追加しない**。テスト asmdef では `UnityEngine.TestRunner` / `UnityEditor.TestRunner` 参照 + `nunit.framework.dll` の precompiledReference + `UNITY_INCLUDE_TESTS` で対応する |
| E9 | Apple Vision Pro は **Unity の PolySpatial 経由では深度マップが取れない**（W13/W14）。遮蔽は ARKit シーン再構成メッシュ + `OcclusionMaterial`、手は OS 機能 | `IOcclusionProvider` の 2 実装目として `VisionOsSceneMeshOcclusionProvider` を将来追加。**MVP の asmdef 構成がそのまま受け入れることを確認済み**（`01-architecture.md` §5.6） |
| E10 | Quest では `OnApplicationQuit` が呼ばれない（フォーラム報告が複数） | 終了時警告は「アプリ内の終了ボタン」でのみ保証する。OS 終了は `OnApplicationPause` + 復旧オートセーブで担保（`03-interaction-and-platform.md` §5） |

### 5.3 未確認（推測）として明示するもの

| 項目 | 状態 |
|---|---|
| `HandRayInteractor` / `ControllerRayInteractor` という **C# 型は存在しない**。実体はプレハブ名（`Runtime/Prefabs/Ray/HandRayInteractor.prefab` の `m_Name`）であり、コンポーネントは `Oculus.Interaction.RayInteractor` | **確定**（実ファイルで確認済み） |
| `Oculus.Interaction.ISelector` のシグネチャ（`event Action WhenSelected` / `WhenUnselected`） | **確定**（`Runtime/Scripts/Interaction/Core/ISelector.cs` L33–58） |
| `PointableCanvasModule._exclusiveMode` | **確定: `1`**（`SampleScene.unity` L1668） |
| Meta XR Simulator の macOS 版で Depth 以外の機能（ハンド入力・パススルー合成）がどこまで動くか | 未確認（推測: ハンド入力は `sim_core_configuration.json` のフレームで動く。`findings.md` に記載あり） |
| `EnvironmentDepth/URP/OcclusionUnlit` を**半透明ブロック**に使ったときの描画順（`Tags RenderType=Opaque` かつ `Blend SrcAlpha OneMinusSrcAlpha`） | 未確認（推測: α<1 でソート不整合が出る可能性）。出たら Shader Graph + `EnvironmentOcclusionURP` サブグラフへ差し替える（`03-interaction-and-platform.md` §4.3） |
| `OVRCameraRigRef` の名前空間 | **確定: `Oculus.Interaction.Input`**（`Runtime/Scripts/Input/OVRCameraRigRef.cs` L26）。`Oculus.Interaction.OVR.Input` ではない |
| visionOS で `AROcclusionFeature` 相当を Unity から制御できるか | 未確認（推測: 不可。OS 側の設定に依存） |
| `File.Replace` が Quest 3 の外部ストレージで成功するか | 未確認（推測: 成功するが保証しない）。必ず `Delete`+`Move` のフォールバックを実装する |
