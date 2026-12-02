# MROCKS 設計書 — インデックス / 要件トレーサビリティ / 課題

対象: `wants.md` の全要件を満たす **Meta Quest 3 向け MVP**。
前提: 将来の **Apple Vision Pro / その他 OpenXR 端末**への展開を見据え、共通部とプラットフォーム固有部を **asmdef レベルで分離**する。

- 設計日: 2026-11-28 / 実装同期: 2026-11-29（Phase 8）→ **2026-11-30（Phase 10〜15 を反映）** → **2026-12-01（Phase 17 / 23 の設計を反映）** → **2026-12-02（Phase 24「Z 軸を正面に」の設計を反映）**
- 対象 Unity: `6000.6.11f1` / URP `17.6.0` / OpenXR `1.18.0` / Meta XR SDK All `209.0.0`
- **実機（Meta Quest 3）で動作確認済み。** 以下の記述は Phase 15 時点の実装の実測値。
- 実測に基づく事実は「実測」、確認できていないものは「未確認（推測）」と明記する。
- 本設計書は **コードを書かない**。型名・フィールド名・シグネチャ・設定値のみを確定させる。
- **Phase 3 時点の設計から実装が意図的に逸脱した箇所は、各書で `> **逸脱:**` として「設計時の想定 → 実装 → 理由」を残す。**

---

## 0. ドキュメント構成

| ファイル | 内容 |
|---|---|
| `docs/00-index.md` | 本ファイル。トレーサビリティ、課題・要確認、Web 調査出典 |
| `docs/01-architecture.md` | asmdef 構成、画面・モード遷移（状態機械）、シーン構成、既存バグ修正方針、プラットフォーム分離の全体像 |
| `docs/02-data-model.md` | ブロック / ワールドのデータモデル、保存形式（JSON スキーマ・パス・移行・破損時）、グリッド座標系と原点再配置 |
| `docs/03-interaction-and-platform.md` | 入力抽象（Ray / Poke）、UI 設計、オクルージョン（Quest / 将来機）、未保存警告、Web 調査詳細 |
| `docs/04-implementation-plan.md` | 依存順のタスク分割、テスト戦略、`unity` CLI コマンド集 |
| `docs/05-localization.md` | **ローカライズ**（日本語 / 英語）。言語解決の規則、文字列テーブル（70 キー）と ID 命名規則、実行時切替の反映経路、`PaletteSpec.DisplayNameJa` の扱い、保存の抽象、未訳時のフォールバック、テスト移行（2026-12-02 設計・**実装済み**） |
| `docs/06-store-release.md` | **ストアリリース設定 / 提出チェックリスト**。`applicationId` / `companyName` / バージョン / アイコン / 権限 3 件の用途 / 署名手順 / 提出物の棚卸し（2026-12-02 設計・**実装済み**） |
| `docs/manual.md` | **取扱説明書**（エンドユーザー向けの操作手順。実装から実測して作成） |

---

## 1. 12 項目トレーサビリティ（実装後の状態）

すべて **完了**。根拠は実ファイルパスで示す（`MROCKS/Assets/Mrocks/` からの相対）。

| # | 必須項目 | 記載箇所 | 状態 | 実装の根拠 |
|---|---|---|---|---|
| 1 | asmdef 構成図（名前・パス・参照・依存パッケージ） | `01-architecture.md` §2 | **完了** | `Runtime/Core/MROCKS.Core.asmdef` / `Runtime/Platform.Abstractions/MROCKS.Platform.Abstractions.asmdef` / `Runtime/Platform.Quest/MROCKS.Platform.Quest.asmdef` / `Runtime/App/MROCKS.App.asmdef` / `Editor/MROCKS.Editor.asmdef` / `Tests/EditMode/MROCKS.Tests.EditMode.asmdef` / `Tests/PlayMode/MROCKS.Tests.PlayMode.asmdef`（7 本） |
| 2 | 画面・モード遷移（状態機械・責務・遷移条件） | `01` §3 | **完了** | `Runtime/Core/Session/AppStateMachine.cs`（`RestoreAutosave` を含む 4 理由 / 6 状態） |
| 3 | データモデル（C# 型・フィールド・型まで） | `02-data-model.md` §1 | **完了** | `Runtime/Core/Model/{BlockData,WorldData,BlockEdgeMeters,BlockColorId,Int3}.cs` |
| 4 | 保存形式（JSON スキーマ + 実例、パス、バージョン移行、破損時） | `02` §3（+ §4 `IsDirty`） | **完了** | `Runtime/Core/Storage/{WorldFileModel,WorldFileMapper,WorldMigration,WorldRepository,LoadResult,WorldSummary,IWorldClock}.cs` |
| 5 | グリッド座標系（0.5m スナップ、底面基準、原点再配置アルゴリズム + 例） | `02` §2・§5（+ §2.1.1 表示グリッド、**§2.1.2 `Origin.y` = 床の高さ**、**§2.4 床面の座標系**、§6 再構築、§7 不変条件 D1–D32） | **完了**（2026-12-01 に床面、**Phase 23 で `Origin.y` の意味を追加**） | `Runtime/Core/Grid/{GridFrame,GridSnapper,GridRebase}.cs`、**`Runtime/Core/Grid/{FloorRegion,PlacementReachability}.cs`（新規・設計）**、`Runtime/Core/Spec/GridSpec.cs`、`Runtime/App/World/{GridLineSpec,GridLineClipper,GridMeshBuilder,GridLineRenderer,FloorSurfaceService}.cs` |

| 6 | 入力抽象（`IBlockRaySource`、Ray / Poke、XRI 不使用） | `03-interaction-and-platform.md` §1 | **完了** | `Runtime/Core/Contracts/IBlockRaySource.cs`、`Runtime/App/Interaction/*.cs`（`IsdkBlockRaySource` / `TriggerLatch` / `BlockRaySelector` / `BlockRayRouter` / `BlockPlacementPlanner` / `BlockPlacementController` / `BlockPreviewVisual` / `DeleteHighlightPlanner` / `DeleteHighlightVisual`） |
| 7 | プラットフォーム分離（`IOcclusionProvider`、`EnvironmentDepthManager` 一本化、Simulator フォールバック） | `01` §5、§5.8（床）、`03` §4 | **完了**（2026-12-01 に床の分離を追加） | `Runtime/Platform.Abstractions/*.cs`（**6 ファイル + 床の 3 ファイルは設計**）、`Runtime/Platform.Quest/{Occlusion,Lifecycle,Rig,Floor}/*.cs`、`Runtime/App/Bootstrap/AppRoot.cs`（interface で受ける） |
| 8 | UI 設計（既存 `EmptyUIBackplateWithCanvas` 流用・コード構築） | `03` §3（+ **§3.8 パネルの重なり回避**） | **完了**（2026-12-01 に重なり回避を追加） | `Runtime/App/UI/{PanelView,UiFactory,UiFont,PanelPlacement,PanelSlot,PanelSlotPlanner,UIFollow,StartupPanelView,BlockPalettePanelView,ToolPanelView,OcclusionModeLabel,FloorStatusLabel,PlacementRejectionLabel,ConfirmDialogView,StatusBannerView}.cs` |
| 9 | 未保存警告（フラグ管理、契機、`OnApplicationPause`、ホームボタン、オートセーブ復元） | `03` §5 | **完了** | `Runtime/App/Lifecycle/{UnsavedChangesWatcher,AutosaveThrottle,AutosaveCleanup}.cs`、`AppStateMachine.RestoreAutosave` |
| 10 | 既存バグ修正方針（`OVRCameraRigRef._ovrCameraRig`） | `01` §4 | **完了**（修正済み + 実行時ガード） | `SampleScene.unity` の override（L1717–1720）、`Runtime/Platform.Quest/Rig/QuestRigAutoWiring.cs` |
| 11 | テスト戦略（EditMode / PlayMode、`unity` CLI コマンド） | `04-implementation-plan.md` §3〜§4 | **完了**（EditMode **477** / PlayMode **27**） | `Tests/EditMode/`（**35 クラス**）、`Tests/PlayMode/`（**5 クラス**） |
| 12 | Web 調査結果と出典 URL | 本ファイル §3、`03` §6 | **完了** | 下記 §3（実装中に確認した事実を追記） |

---

## 2. 設計の要約（1 分で読む版）

1. **`Mrocks.Core.Spec.BlockSpec` が数値仕様の唯一の正典。** 辺 6 段階・9 色・透明度 0–100・0.5m セル・上限 20000。UI も保存もスナップ計算もここだけを参照する。`0.5f` / `6` / `9` / `20000` を他所に書かない。
2. **共通 / プラットフォーム分離は asmdef 7 本**（ランタイム/エディタ 5 + テスト 2）で行う。`MROCKS.Core`（純ロジック）→ `MROCKS.Platform.Abstractions`（interface）→ `MROCKS.Platform.Quest`（Depth API 実装）。`MROCKS.App` は **Quest 実装を直接参照しない**。切り替えはシーン上のインストーラコンポーネントの差し替えで行う。**`IWorldClock` だけは Core 側**（逆依存回避。`01` §1.1.1）。
3. **インタラクションは共通。** コントローラーもハンドも ISDK の `Oculus.Interaction.RayInteractor` を使い、トリガーは `ISelector`（`ControllerSelector` / `IndexPinchSelector`）を直接購読する。**XRI 型は一切使わない。**
4. **オクルージョンは Meta SDK の `EnvironmentDepthManager` に一本化。** `AROcclusionFeature`（OpenXR 機能）は **`MetaOpenXROcclusionSubsystem` の供給元**なので `m_enabled: 1` を維持する。**ブロックのシェーダは SDK の `OcclusionLit` ではなく自前の 4 本**（`Resources/` 配下、§4 の S1 を参照）。**`USE_SCENE` 権限は実行時に要求する**（`ScenePermissionGate`。実機で権限が無く深度が届かなかったため）。禁止するのは ① AR Foundation の `AROcclusionManager` コンポーネント追加 ② `RemoveHands = true`（CG 手メッシュによるオクルージョン）③ `m_EnableHandRemoval` の有効化。
5. **原点再設定は「原点はユーザーの足元に厳密に置き、既存ブロックを新グリッドへ再量子化する」** 方式（案 A・ユーザー決定 2026-11-28）。ブロックは最大 0.25m/軸ずれる（グリッド整合性を優先）。詳細は `02` §5。
6. **未保存警告は届かないケースがある。** Quest では `OnApplicationQuit` が呼ばれない。明示的な終了 / モード離脱では **確認ダイアログ**、OS 起因の中断では **復旧用オートセーブ + 次回起動時の復元確認**（`ConfirmReason.RestoreAutosave`）で代替する。
7. **ブロックは右手に「持ち手プレビュー」として常時表示し、レイが指したグリッドへ確定配置する。** 「右手位置に表示」と「0.5m 刻み」を両立させる 2 段階表示（ユーザー決定 2026-11-29）。**持ち手プレビューは原寸の 1/10**（原寸だと 3.0m のブロックが眼前 30cm を塞ぐ）、**配置プレビューは設定された透明度そのまま**で発光輪郭を重ねる。
8. **配置と削除はモードで分ける。** トリガーは常に配置。既存ブロックに当たったら**当たった面の隣のセル**へ置く（積み上げ）。削除はパレットの「削除」モードでのみ行い、**レイ先端の赤球（直径 2cm）と削除対象の赤い輪郭（1.05 倍）**で対象を示す（ユーザー決定 2026-11-29。B-2 の修正 / 2026-11-30 にハイライト追加）。
9. **確認ダイアログの「理由 × ボタン → 状態機械操作」は純ロジックの対応表 1 か所**（`ConfirmResponsePlanner` / `ConfirmDecisionApplier`）。`csc.rsp` の `-warnaserror:CS8509` で、理由を増やして分岐を書き忘れると**コンパイルが止まる**。
10. **UI はコードで構築し、テキストはレガシー uGUI `Text`。** `TMP_Settings` 不在で TMP Importer ダイアログが Editor を止めるため。日本語は `Font.CreateDynamicFontFromOSFont` で OS フォントから動的生成（**実機で日本語表示を確認済み**。他言語端末は課題 → H1）。
11. **ブロックのシェーダは自前 4 本を `Resources/` に置く。** URP 標準 Unlit はビルドから除外され `Shader.Find` が実機で `null` を返し、`new Material(null)` の例外が `WorldRenderer.Render` を中断して**ブロックが 1 個も描かれなかった**（`findings.md` §22）。`MROCKS/BlockOccluded` / `BlockOutline` / `PreviewGlow` / `Unlit` の 4 本 + `m_AlwaysIncludedShaders` 登録で解決。
12. **遮蔽は `_OcclusionEnabled`（深度受信済みのラッチ）と SDK キーワード（SOFT/HARD の種類）の二段構え。** `USE_SCENE` 権限を実行時に要求する（`ScenePermissionGate`）。タイムアウトしても待機を続ける（`DepthWaitScheduler`）。**CG の手は `HandVisualVisibility` で既定非表示**。
13. **床検出もプラットフォーム分離（2026-12-01）。** `IFloorSurfaceProvider`（`Platform.Abstractions`）→ `MrukFloorSurfaceProvider`（`Platform.Quest`、MRUK 依存はここだけ）。`Core` は **`FloorRegion`（ワールド座標の多角形）** だけを知る。**`MRUK` の型は `MROCKS.App` / `MROCKS.Core` に出さない。**
14. **床は保存しない。`GridFrame` にも入れない（2026-12-01）。** 床は「部屋の事実」、`GridFrame` は「ワールドの事実」。`schemaVersion = 1` のまま（`02` §2.4.1 / §3.10）。
15. **グリッドは床ポリゴンの内側にクリップする（2026-12-01）。** 線分は**フレームローカル**のまま（原点・yaw は Transform が表現する既存前提を維持）。**メッシュを作り直すのは「床ポリゴンの指紋が変わったとき」だけ。** 刻み 0.25m・主線/補助線・1mm 浮かせは維持（`03` §1.6.5）。
16. **配置は「① レイ → セル」と「② そのセルが置けるか」の 2 段（2026-12-01）。** ② は `Core.Grid.PlacementReachability`（純ロジック）。置けるのは **床ポリゴンの内側**か**既存ブロックに面で接する**セルだけ。**`PlacementTargetKind.Air`（空中配置）は廃止。** `SurfaceOffsetMeters` / `FacingNormal` / 積み上げは変えない（`03` §1.6.6）。
17. **床が未検出なら足下の ±10m にフォールバックし、トーストで知らせる（2026-12-01）。** 配置は禁止しない（ユーザー決定 2026-11-30）。床ポリゴンの外へはみ出す「ブロックに接する配置」は許可する。
18. **`MRUK.EnableWorldLock = false` を実行時に書く（2026-12-01）。** World Locking が `TrackingSpace` を動かすと `GridFrame.Origin`（= `CenterEyeAnchor` 由来）が保存時の現実の点とずれる。`MRUK.prefab` は読み取り専用なので `MrukFloorSurfaceProvider.Start` で書く（`01` §5.8.5）。
19. **新しく出すパネルは視角矩形が重ならない位置へ（2026-12-01）。** 判定は**角度ベース**（`PanelSlot` + `Overlaps`）。候補は「希望距離 × 水平オフセット ±12°..±36°」→「距離変更」→「フォールバック」。`StatusBanner` は対象外、`UIFollow` の自動追従も対象外（`03` §3.8）。
20. **`GridFrame.Origin.y` は「検出した床の高さ」（Phase 23）。** tracking space の `y = 0` は**起動時の基準**であって MRUK の床アンカーと一致しない（実測で数十 cm ずれ、ブロックが沈んだ）。`AtFeetOnFloor(head, floor.HeightMeters)` で入れ、`GridRebase.RebaseWorld` は `newOrigin.y` を**捨てない**。**`Origin` を足している既存の描画式が自動で追随する**ので、変更は `GridFrame` / `GridRebase` / `AppRoot` の 3 本だけ（`02` §2.1.2 / `03` §1.6.8）。
21. **`GridSnapper.clampToFloor` の基準は `frame.Origin.y`（フレームローカル y=0）で変えない（Phase 23）。** `Origin.y` が床なので `cell.Y >= 0` がそのまま「現実の床より下に置かない」になる。**シグネチャも実装も変えない**ので既存テスト 24 件が無変更で通る（`02` §2.2）。
22. **保存形式は v1 のまま（Phase 23 でも変えない）。** `originMm` は**既に 3 成分**（`Vec3Int{x,y,z}`）で `Origin.y` を往復できる。`originMm.y == 0` の既存ワールドは**そのまま採用**（「未設定」として自動補正しない。補正すると同じファイルが環境で違う高さになる）。別の tracking space で開いて浮く/沈むのは `x` / `z` と同じ既知の制約で、「原点を再設定」で直せる（`02` §2.1.2 (e) / (f)）。
23. **`FloorRegion.HeightMeters` は診断用の観測値、`GridFrame.Origin.y` が正（Phase 23）。** 床は検出のたびに変わり得るので、**配置のたびに `floor.HeightMeters` を読むとワールドが勝手に上下する**。`Origin` を書くのは「新規作成 / 原点再設定 / 読込」の 3 か所だけ（`03` I46）。
24. **「Z 軸を正面に」は `YawDegrees` だけを書き換える（Phase 24）。** `YawDegrees = Atan2(h.x, h.z)`（度、`h` = 目の forward の水平射影）。**`BlockData.Cell` と `Frame.Origin` を 1 つも変えない**ので、**見た目ではブロックが `Origin` を中心に回転して動く**（原点再設定とは意味が逆）。`yaw` は保存される値なので **dirty にする**。`GridRebase` の yaw 拒否は**維持**（`02` §2.5）。
25. **グリッドのクリップ形状だけは yaw 変更に追随しない（Phase 24 で修正）。** `GridLineRenderer` はポリゴンの指紋しか見ていないため、`YawDegrees` を変えてもメッシュを作り直さず、**グリッドが現実の床からずれる**。`_builtYawDegrees` を足して、**床ポリゴンがあるときだけ** yaw 変更で作り直す（`02` §2.5.7 / I41）。


---

## 2.1 Phase 17 の設計決定一覧（2026-12-01）

`findings.md` §27.4 の「設計で決めるべき 6 点」に対する回答。**採用案は 1 つに決まっている。**

| # | 論点 | 採用案 | 理由（要約） | 採らなかった案の欠点 | 記載 |
|---|---|---|---|---|---|
| 1 | **床の抽象化** | `IFloorSurfaceProvider`（`Platform.Abstractions`）+ `FloorRegion`（`Core.Grid`・**ワールド座標の多角形**）。Quest 実装は `MrukFloorSurfaceProvider` + **`MrukFloorSelectionPlanner`（純ロジック）** + **`MrukFloorGeometryMapper`（純関数）** | `Core` が MRUK 型を知らない。判定順と変換を純ロジックへ出して EditMode で固定できる | `App` で MRUK を直接触る → visionOS 追加時に `App` の全面改修。`FloorRegion` をフレームローカルに持つ → 原点再設定でポリゴン再変換が必要 | `01` §5.8 |
| 2 | **グリッドのポリゴンクリップ** | `GridLineClipper.BuildClippedSegments`（純関数）+ `GridLineRenderer.Rebuild(frame, polygonWorldXZ)`。**指紋が変わったときだけ**メッシュ再生成。線分は**フレームローカルのまま** | 原点・yaw を Transform で表現する既存前提を壊さない。刻み 0.25m・主線/補助線・1mm 浮かせを維持 | `Rebuild` で常に作り直す → 原点再設定のたびに数百頂点を再生成。矩形のままクリップしない → ユーザー決定（床の内側にクリップ）に反する | `03` §1.6.5 |
| 3 | **配置可否の判定** | `Core.Grid.PlacementReachability.Evaluate`（純ロジック）+ `PlacementTargetKind.NotPlaceable`。**`Air` は廃止**（値は残すが生成しない）。床 = **セルの水平 4 隅が内側**（境界上は内側）/ 接する = **6 方向の面** | ①レイ→セル（既存 `BlockPlacementPlanner`）と ②置けるか（新規）を分けることで、`SurfaceOffsetMeters` / `FacingNormal` / 積み上げをそのまま活かせる | `Resolve` の中で床判定を混ぜる → 既存テスト 24 件の意味が変わって積み上げの回帰が読めない。26 近傍 → 浮いたブロックを許してしまう | `03` §1.6.6、`02` §2.4.5 |
| 4 | **パネルの重なり回避** | `PanelSlot`（視角矩形・Transform 非依存）+ `PanelSlotPlanner.Resolve`（純関数）。候補 = Phase 1（希望距離 × ±12/24/36°）→ Phase 2（距離 1.4 / 0.85 倍）→ Phase 3（フォールバック + 警告 1 回） | 視角ベースなので距離の違うパネル同士でも正しく重なりを判定できる。水平に逃がすので「手前すぎて余計に覆う」を避けられる | 距離だけ変える → 手前にすると視角が増えて余計に覆い、奥にすると `StartupPanel` の裏に入る。ワールド AABB → 距離差で誤判定 | `03` §3.8 |
| 5 | **保存形式への影響** | **変えない（v1 のまま）。** 床は保存しない。`GridFrame` も 2 フィールドのまま | 床は「部屋の事実」であり「ワールドの事実」ではない。別の部屋で読むと嘘の床で判定することになる。既存データを壊さない | 保存する → 別の部屋で嘘の床になる + v2 移行が必要 + `GridRebase` の一様性保証に前提が増える | `02` §3.10（将来手順も記載） |
| 6 | **MRUK の World Locking との干渉** | **`EnableWorldLock = false` を実行時に書く**（`MRUK.prefab` は触らない） | `Origin` が保存時の現実の点と一致し、`GridRebase` の「並進のみ・一様」保証が保たれる。ドリフトは既存の「原点を再設定」で対処できる | アンカー相対で持つ → 保存形式 v2 + `GridRebase` の前提崩壊。何もしない → セッションごとにブロックが現実から数 cm ずれる | `01` §5.8.5 |

**あわせて確定した細部:**

| 論点 | 決定 |
|---|---|
| `MRUK.IsSupported` の有無 | **SDK（209.0.0）に存在しない**（`grep` で 0 件）。`MRUK.Instance != null` で代用（`01` §5.8.3） |
| 床の輪郭の出どころ | `MRUKRoom.FloorAnchors[i].PlaneBoundary2D`（アンカーローカル）。**`GetRoomOutline()` は使わない**（複数床で空・天井が混ざる） |
| クリップで線が 0 本 | **正常**（例外なし・トーストなし）。見えないこと自体が「置けない」の情報 |
| 床の内外で `SnapEpsilonCells` を使うか | **使わない。** `FloorRegion.OnBoundaryEpsilonMeters`（1e-4m）を別に持つ（量子化と幾何で許容値の意味が違う） |
| `StartupPanel` のワールド幅 | **0.672m**（480px × 0.0014）。`findings.md` §27.1 の「0.48m」は誤り。実装が正 |
| 床未検出時のフォールバックの広さ | **±10m の正方形**（`GridSpec.DisplayHalfStepsX/Z` と一致させ、「見えているグリッド＝置ける範囲」を保つ） |

---

## 2.2 Phase 23 の設計決定一覧（2026-12-01）

不具合「ブロックを置ける床面が実際の床より下で、最初のブロックが沈む」（`findings.md` §30）に対する決定。
**採用案は 1 つに決まっている。** 詳細は `02` §2.1.2 / §5.3、`03` §1.6.8、`04` §2.1 の T25。

| # | 論点 | 採用案 | 理由（要約） | 採らなかった案の欠点 | 記載 |
|---|---|---|---|---|---|
| 1 | **`GridFrame.Origin.y` の意味** | **「このワールドが基準にしている現実の床の高さ」。** `Origin` の意味（= ユーザーが立つ床の点）は変えない | 4 か所に散った「床 = y 0」の決め打ちを **1 か所に集約**できる。`Origin` を足している既存の描画式（`CellCenterToWorld` / `Transform.position = Origin`）が**自動で追随**するので変更ファイルが 3 本で済む | 描画時だけ `floor.HeightMeters` を足す案 → オフセットが描画・スナップ・再配置・保存の 4 か所に散り、1 か所忘れると**当たり判定と見た目がずれる**。MRUK のアンカー座標系にする案 → 保存形式 v2 + `EnableWorldLock = false` の前提が崩れる | `02` §2.1.2 (a) |
| 2 | **`wants.md` の「(0,0,0)」との整合** | **解釈 A: (0,0,0) は `GridFrame` のフレームローカル座標の原点。** ワールド座標では `Origin`（= 床の点）に一致する | 要件の主眼は「**どこを基準にするか**」であり、基準点がワールド座標のどこにあるかではない。同じ段落が「ユーザーが立つ**床の位置**を…とする」と書いている | **解釈 B（ワールド座標でも y=0）を採ると要件違反。** 「床が y=0 に無い部屋では、ユーザーが立つ床の点を原点にできない」ことになる | `02` §2.1.2 (b) |
| 3 | **`GridFrame.Default` を変えるか** | **y = 0 のまま変えない** | `Default` は「まだ何も検出していないときの座標系」という**抽象的な基準**。20 ファイル以上のテストが参照している。`AtFeet` / `AtFeetOnFloor` は「現実から作る座標系」で、役割が違う | `Default` に検出値を入れる → 現実に依存しないはずのテストが環境依存になる | `02` §2.1.2 (c) |
| 4 | **`AtFeet` のシグネチャ** | **`AtFeet` は残す（y=0）。`AtFeetOnFloor(head, floorHeightMeters, yaw)` を新設し、本番はこちらを使う** | `AtFeet` の契約（tracking space の床を返す）は今も正しく、テストが固定している。**本番がどちらを使うかを名前で読める** | オーバーロード `AtFeet(head, height)` にすると `AtFeet(head, 0f)` と同じ形になり、**yaw と床の高さの取り違えを型で防げない**。既存 `AtFeet` を書き換えると `Frame_AtFeet_DropsY` が落ちる | `02` §2.1.2 (d) |
| 5 | **原点再設定で `newOrigin.y` を 0 に落とすか** | **落とさない。そのまま使う** | 「今立っている場所を新しい原点にする」操作なので、**階段を上れば原点の高さも変わるのが正しい**。`CellDelta` は既に 3 軸を量子化しているので、`delta.Y` が出るだけで実装は 1 行 | 0 に落とす（従来）→ **階段を上って原点を再設定しても床と合わない**。まさに今回の不具合と同じ構造 | `02` §5.1 / §5.3 |
| 6 | **`GridSnapper.clampToFloor` の基準** | **`frame.Origin.y`（フレームローカル y=0）のまま。シグネチャも実装も変えない** | 「床より下に置かない」は**フレームローカルの話**。`Origin.y` が床なので `cell.Y >= 0` がそのまま「現実の床より下に置かない」になる。`floor == null` で呼ぶ既存テスト 24 件の意味も変わらない | `floor.HeightMeters` を基準にする → ① 既存 24 テストの意味が変わる ② 床の再検出でクランプ境界が動く（ワールドが勝手に上下する） | `02` §2.2 |
| 7 | **保存形式を変えるか / 既存ワールドの扱い** | **変えない（v1 のまま）。`originMm` は 3 成分なので `Origin.y` は既に往復する。`originMm.y == 0` の既存ワールドはそのまま採用（移行しない）** | 「保存された `Origin` = 保存したときの現実の床の点」を**全ワールドで一貫**させる。`y == 0` を「未設定」として検出値で上書きすると、**同じファイルが環境で違う高さになる**（開くたびにブロックが上下する） | v2 に上げて「未設定」を持つ → `WorldMigration` の分岐 + `Load_UnsupportedVersion_*` の期待値変更。既存データを壊さない原則（`02` §3.10.1 の 4）に反する | `02` §2.1.2 (e) / (f) |
| 8 | **`FloorRegion.HeightMeters` と `GridFrame.Origin.y` の二重管理** | **`GridFrame.Origin.y` を正とする。`FloorRegion.HeightMeters` は「取得時の床の高さ」の診断用に格下げ。食い違いは自動補正しない（1mm 超で `Log` 1 回）** | 床は**検出のたびに変わり得る**（`RoomUpdatedEvent`）。配置のたびに読むと**セッション中にワールド全体が上下する**。ワールドの基準高さは**明示操作（新規作成 / 原点再設定 / 読込）でしか動かない**べき | `FloorRegion` を消す → `FloorSurfaceSnapshot.Fingerprint` が高さを含むので**「高さだけ変わった」を検出できなくなる**。自動補正する → 「勝手にワールドが動く」ことになり、`wants.md` の「原点再設定」操作の意味が薄れる | `02` §2.1.2 (g) / `03` I46 |
| 9 | **床が未検出 / 検出失敗時の高さ** | **`FloorRegion.Fallback` の `HeightMeters = 0` のまま。`GridFrame.Origin.y` も `0`**（= tracking space の床） | MRUK が無い環境では tracking space の y=0 以外に基準が無い。**「足下平面へフォールバック」というユーザー決定 2026-11-30 と一致** | `feetPosition.y`（頭の高さ）を使う → **床が目の高さに来る**（既存の実装注記で明示的に禁止されている） | `02` §2.4.2 |
| 10 | **検出成功 → フォールバックへ切り替わったとき** | **`Origin.y` は変えない。ワールドは上下しない** | ワールドが勝手に数十 cm 動くと**配置済みブロックがテレポートする**。`wants.md` はワールドを動かす操作を「原点再設定」だけと定義している | 自動で合わせる → ユーザーが配置を始めた後に床が届くと**ブロックが数十 cm 動く** | `03` §1.6.8 (d) |
| 11 | **階段を上って原点を再設定したとき `Cell.Y < 0` になる** | **解決済み（2026-12-01・`H12`）。** `BlockData.IsValid` から `Cell.Y >= 0` を外し、`GridRebase` のクランプも削除した。**負の `Cell.Y` を許可する** | 「`Cell.Y >= 0`」は**入力の制約**であり**データの不変条件**ではない。入力は `GridSnapper.clampToFloor` が守れば足りる。データ側で禁じると**原点再設定が壊れる** | クランプを続ける → 2 階へ移すと 1 階のブロックが `Cell.Y = 0` に潰れて**重なる**（`LogError` は出るがデータは壊れる） | `02` §5.6 例 7 / §5.4 |

---

## 2.3 Phase 24 の設計決定一覧（2026-12-02）

追加要求「座標軸の向きについて、Z軸をHMDが向いている方向と平行にするボタンを追加してください。」
**採用案は 1 つに決まっている。** 詳細は `02` §2.5、`03` §3.4 / §3.9、`04` §2.1 の T26。

**前提（`findings.md` §31.2 の実測）:** `YawDegrees` の仕組みは既に全部ある。MVP では 0 固定なだけ。

| # | 論点 | 採用案 | 理由（要約） | 採らなかった案の欠点 | 記載 |
|---|---|---|---|---|---|
| 1 | **yaw の算出式** | **`Atan2(h.x, h.z)` を度へ。`h` = 目の forward の水平射影。** 符号は反転しない | `Quaternion.Euler(0,θ,0)·(0,0,1) = (sinθ,0,cosθ)` から**一意に決まる**（`02` §2.5.1）。`Snap_WithYaw90` と `Rebase_ExactCellBoundary…` の 2 つの独立なテストが同じ向きを主張している | `Atan2(h.z, h.x)` → **90° ずれる**。`-Atan2` → 鏡像になる | `02` §2.5.1 |
| 2 | **真上・真下を向いたとき** | **現状の yaw を維持する**（`DegenerateForward` トースト）。閾値は水平から **80°** | ① 破壊的でない ② 冪等 ③ 情報が無いので推定は嘘になる | `0` にする → 保存済みの向き（例 45°）が**起動時の向きへテレポート**し、取り消せない。「直前の有効値」を履歴で持つ → 座標系の一部が `WorldData` の外へ漏れる | `02` §2.5.3 |
| 3 | **既存ブロックの扱い** | **ユーザー決定: セル座標を保持。** `Cell` を 1 つも変えず、`Frame.YawDegrees` だけ書く | 「新しい座標系で同じセル番号を占める」= **見た目では `Origin` を中心に回転して動く**。`AlignWorld` に**ブロックのループが無い**ことが実装上の表現 | `Cell` を再計算する → 「ブロックを現実に固定する」= **原点再設定と同じ意味**になり、ユーザーの決定に反する | `02` §2.5.5 |
| 4 | **`Origin` を変えるか** | **変えない**（1mm も） | `Origin` を動かすと「回転 + 平行移動」になり、`GridRebase` の一様性（§5.4）と混ざって**どこが基準か説明できない** | `Origin` も最適化する → 2 つの操作の意味が混ざり、`RebaseCell` の yaw 前提も崩れる | `02` §2.5.5 |
| 5 | **dirty（未保存）の扱い** | **dirty にする**（`NotifyWorldMutated`） | `YawDegrees` は**保存される値**。呼ばないと指紋が古いまま `IsDirty == false` になり、**未保存警告が出ずに変更が消える**。原点再設定と同じ扱いにする | 指紋から外す → 「yaw を変えて保存 → 次回その向き」が壊れる。自動保存 → 「保存せずに終了」の意味が壊れる | `02` §2.5.6 / I55 |
| 6 | **`GridRebase` との整合** | **`RebaseCell` の yaw 拒否を維持。** 軸合わせは `GridYaw.AlignWorld` という**別経路** | 原点再設定の一様性の証明は「`k` が整数だから `delta` が `k` に依存しない」に依存する。回転を混ぜると壊れる（§5.5） | `RebaseCell` に回転を許す → §5.4 の証明が崩れ、§5.5 の「最大 0.35m」の根拠も失う | `02` §2.5.9 / I56 |
| 7 | **純ロジックの置き場所** | **`Core/Grid/GridYaw.cs`（静的クラス）。** `MonoBehaviour` に埋めない | `GridRebase` と同じ形（純関数 + ワールド操作）。EditMode で全部固定できる | `AppRoot` に書く → `AppRoot` は EditMode で `Awake` が走らず、本番とテストが別経路になる | `02` §2.5.2 |
| 8 | **ボタンの場所と文言** | **`ToolPanel` の「原点を再設定」の直後（`top = 226`）。文言「Z 軸を正面に」** | パネル幅に余裕で収まる 7 文字。`wants.md` の「Z 軸」を残す。「原点を再設定」と並べて「座標系を操作する 2 つ」と読める | 「Z 軸を正面に合わせる」（11 文字）→ 既存最長より長くレイアウト検算が必要。**配置は「保存」の後**→ 座標系の操作とファイル操作が混ざる | `03` §3.4 |
| 9 | **確認ダイアログを挟むか** | **ブロックが 1 個以上なら挟む。0 個なら挟まない** | ① **影響が大きい**（`Origin` から 5m 先のブロックは 90° で 7.07m 動く。原点再設定の 0.25m と桁が違う） ② **取り消せない** ③ 0.25m で確認を挟むのに数 m で挟まないのは説明できない。0 個は見た目が変わらないので省く | 毎回挟む → 向きを試行錯誤する操作が苦痛。一切挟まない → **誤タップ 1 回で数 m 回転し、保存まで持ち込める** | `02` §2.5.8 / `03` §5.6 |
| 10 | **グリッドが yaw 変更に追随するか** | **追随しない（バグ）。`GridLineRenderer` に `_builtYawDegrees` を足す** | 現状はポリゴンの指紋だけを見るので、**床があるとクリップ形状が古いまま**残り、グリッドが現実の床からずれる。`Origin` だけの変更では作り直さない（既存 `I41` の原点側は維持） | 常に作り直す → **yaw を押すたびに 162 本を再生成**（矩形でも無駄）。何もしない → **実機でグリッドが床からずれる** | `02` §2.5.7 / I41 |

**あわせて確定した細部:**

| 論点 | 決定 |
|---|---|
| 許容値（同じ向きとみなす） | **`GridYaw.SameYawEpsilonDegrees = 0.1°`**（`GridFrame.HeightEpsilonMeters` とは別。単位が違う） |
| `PanelPlacement.HorizontalForward` の閾値と共有するか | **しない。** `GridYaw.MaxTiltFromHorizontalDegrees = 80°` のほうが厳しい（yaw は距離に比例して誤差が増える）。層も違う（`Core` から `App` は参照不可） |
| トースト文言 | `Z 軸を正面に合わせました（回転 +37.5°）`（**符号付き 0.1° 精度**）。真上・真下は「水平方向を向いてから押してください」 |
| 保存形式 | **v1 のまま。** `yawDegrees` は既に往復する（`WorldFileModel.GridDto.yawDegrees`） |
| `AppStateMachine` に `WorldSession` を持たせるか | **持たせない。** `RequestAlignYaw` / `YawAlignApproved` を `ResetOrigin` と同型にし、`BlockCount` の判断は `AppRoot` が行う |

---

## 3. Web 調査の出典（すべて 2026-11-28 時点で取得。実装中に確認した事実は §3.1 に追記）

| # | 論点 | 得られた事実 | 出典 |
|---|---|---|---|
| W1 | `EnvironmentDepthManager` の現行 API | `IsSupported`（static）/ `IsDepthAvailable` / `OcclusionShadersMode`（`None`=0, `HardOcclusion`=1, `SoftOcclusion`=2）/ `RemoveHands` / `MaskMeshFilters` / `MaskBias` / `CustomTrackingSpace`。有効化は `enabled = true` 後に `IsDepthAvailable` を待つ | https://developers.meta.com/horizon/reference/unity/v78/class_meta_x_r_environment_depth_environment_depth_manager |
| W2 | Depth API の前提条件 | Vulkan / Multiview / Passthrough 有効 / `Scene Support = Required`。前提不足は Project Setup Tool で検出。SDK のドキュメントは遮蔽対応シェーダ（`EnvironmentDepth/OcclusionLit` 等）を案内しているが、**MROCKS はビルド除外問題のため自前シェーダを採用した**（本ファイル §4 S1） | https://developers.meta.com/vr/documentation/unity/unity-depthapi-occlusions-get-started |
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

### 3.1 実装中に確認した事実（設計時に確定できなかったもの）

| # | 論点 | 確認結果 | 出所（ローカル実装を優先） | 反映先 |
|---|---|---|---|---|
| IW1 | **`EnvironmentDepthManager.RemoveHands` の挙動** | `true` は「深度マップから手を除去し、追跡ハンドメッシュで置き換える」機能。**`wants.md` が禁止する CG 手によるオクルージョンそのもの**。コントローラー保持中は非対応。→ `false` を `Awake` で強制 + `TryEnable` 直前で再代入 + シーン値 `0` を PlayMode で固定 | `Meta.XR.EnvironmentDepth` のシリアライズ値（`SampleScene.unity` L1185）+ W3 | `01` §5.3、`03` §4.3、PlayMode `EnvironmentDepthManager_RemoveHands_IsFalse` |
| IW2 | **SDK 遮蔽シェーダのブレンドモード（参考・現在は未使用）** | 調査時点では `EnvironmentDepth/OcclusionLit` を使う前提で `Blend One OneMinusSrcAlpha`（乗算済み）を確認し、RGB も α 倍していた。**Phase 10 以降は自前の `MROCKS/BlockOccluded` が同じ乗算済みブレンドを持つ**（`_BaseColor.rgb` を α 倍して渡す規約は維持） | `MrocksBlockOccluded.shader` / `BlockAppearanceResolver.Resolve` | `01` §7.2、`04` T7-4、`WorldRendererTests.Appearance_SemiTransparent_PremultipliesRgb` |
| IW3 | **`AROcclusionFeature` が `MetaOpenXROcclusionSubsystem` の供給元であること** | `DepthProviderOpenXR` が `loader.GetLoadedSubsystem<XROcclusionSubsystem>() as MetaOpenXROcclusionSubsystem` を取得し、null ならエラーログ + `IsSupported == false`。**`AROcclusionFeature` を無効化すると `EnvironmentDepthManager` が動かない**（「二重管理」ではなく「下位依存」） | `DepthProviderOpenXR.cs` L45–66 + W11 | `01` §5.4、`03` §4.1 / §6.7 |
| IW4 | **`AROcclusionFeature` の Standalone / Android の実値** | Standalone は `m_enabled: 0`（L175–177）、**Android は `m_enabled: 1`（L2128–2130）**。`m_EnableHandRemoval` は両方 `0`（L187 / L2140） | `Assets/XR/Settings/OpenXR Package Settings.asset` | `01` §5.4 |
| IW5 | **`OVRComprehensiveInteractionRig.prefab` の `_ovrCameraRig` 既定値** | **プリファブ自身も `objectReference: {fileID: 0}`（null）**。「シーン override を消せば直る」は誤り → **シーンで明示代入が必要** | `Library/PackageCache/com.meta.xr.sdk.interaction.ovr@*/Runtime/Prefabs/OVRComprehensiveInteractionRig.prefab` L2154–2158 | §4（下記）、`01` §4.1 / §4.4 |
| IW6 | **`csc.rsp` の書式** | **コメント不可**（行頭 `//` も `#` も CS2007）。asmdef と同じフォルダに置くとその asmdef にだけ効く。`#pragma warning error CS8509` は **CS1634 で不可** | 実測（`findings.md` §16 実測メモ） | `01` §2.2.1、`04` P17 / P18 |
| IW7 | **`Font.CreateDynamicFontFromOSFont` の挙動** | シーン読み込み直後は `null` を返すことがある（Editor で実測）。**一度 `null` を掴むと全パネルの文字が消える** → null はキャッシュしない | 実測（`UiFont` の XML doc） | `03` §3.2.2、`01` §10 H1 |
| IW8 | **World Space Canvas は無効な `worldCamera` だと描画されない** | 土台のプレハブが無効な `Pointable Canvas Module` カメラを指しており、Play Mode でパネルが**まったく見えなかった** | 実測（`PanelView.EnsureWorldCamera` の XML doc） | `03` §3.2.4、`01` §10 H5 |
| IW9 | **`Physics.Raycast` による UI 判定は `BoxCollider` が必須** | uGUI の `Graphic` は物理判定を持たない → `IsOverUI` が永久に false になり、UI 上でトリガーを引いてもブロックが置けた | 実測（`PanelView.EnsureUiCollider` の XML doc） | `03` §3.2.3、`04` P20 |
| IW10 | **`MeshTopology.Lines` の ON/OFF は `Renderer.enabled`** | `gameObject.SetActive(false)` にすると `FindAnyObjectByType` から消え、UI トグルが再アクセスできない。`OriginMarker` が `GridRoot` の子なので `SetActive` だと原点十字まで消える | 実測（`GridLineRenderer.SetVisible` の XML doc） | `04` T7-3、P23 |
| **IW11** | **`Shader.Find` はビルドから除外されたシェーダに `null` を返す（実機で確定）** | `Universal Render Pipeline/Unlit` はどのマテリアルからも参照されず `m_AlwaysIncludedShaders` にも無いため**プレイヤービルドから除外**され、実機で `Shader.Find` が `null`。`new Material(null)` の `ArgumentNullException` が `WorldRenderer.Render` を中断し**ブロックが 1 個も描かれなかった**。エディタは全シェーダを検索できるので再現しない。→ **自前シェーダ 4 本を `Assets/Mrocks/Resources/` に置き、`m_AlwaysIncludedShaders` にも登録**。`BlockMaterials.Create` はシェーダ不在時に **`null` を返して例外を投げない**契約にした | `findings.md` §22、`MrocksBlockOccluded.shader` ほか、`GraphicsSettings.asset` L37–40 | `01` §7.2、`03` §4.3、`04` T7-4 / P25 |
| **IW12** | **`USE_SCENE` 権限が無いと深度が永遠に届かない（実機で確定）** | 実機の `dumpsys` で `com.oculus.permission.USE_SCENE: granted=false`。`EnvironmentDepthManager.OnEnable` は権限が無いと `SetDepthEnabled` を呼ばない。→ `OVRPermissionsRequester.Request` で**実行時に要求**する（`ScenePermissionGate` が生涯 1 回だけ要求）。許可後は `TryEnable` をやり直す | `findings.md` §26、`EnvironmentDepthOcclusionProvider.TryEnsureScenePermission` | `01` §5.4、`03` §4.2 |
| **IW13** | **`MRUK.IsSupported` は SDK 209.0.0 に存在しない** | `findings.md` §27.4 と公式ドキュメント（`unity-mr-utility-kit-manage-scene-data` の Best Practices）は `MRUK.IsSupported` を推奨しているが、`com.meta.xr.mrutilitykit@26f06c35cd18` を `grep` して **0 件**。`IsSupported` を持つのは `EnvironmentRaycastManager` / `PassthroughCameraAccess` だけ。→ **`MRUK.Instance != null` で代用**する。SDK 更新で追加されたら差し替える | `Library/PackageCache/com.meta.xr.mrutilitykit@26f06c35cd18/Core/Scripts/MRUK.cs`（`IsSupported` 0 件の `grep`）、`EnvironmentRaycastManager.cs` L187 | `01` §5.8.3、`03` IU12 |
| **IW14** | **`MRUKRoom.GetRoomOutline()` は複数床で空リストを返す** | `CalculateRoomOutlineAndBounds` が `_corners` に点を入れるのは `FloorAnchors.Count == 1` のときだけ（`MRUKRoom.cs` L895–900）。また `FloorAnchors` と `CeilingAnchors` の**両方**を走査する（L882–916）ので天井が混ざり得る。→ **床の輪郭は `FloorAnchors[i].PlaneBoundary2D` から取る** | `MRUKRoom.cs` L550–554 / L858–920 | `01` §5.8.3、`04` P38 |
| **IW15** | **`MRUK.EnableWorldLock` の実挙動** | `public bool EnableWorldLock = true;`（public フィールド）。有効なとき `Update()` が**毎フレーム `TrackingSpace.SetPositionAndRotation(...)` を呼ぶ**（L729–748）。無効にすると identity へ戻す（L750–756）。`IsWorldLockActive` は「有効かつローカライズ成功」でのみ true | `MRUK.cs` L306–314 / L323 / L707–764、`MRUK.prefab` の `EnableWorldLock: 1` | `01` §5.8.5、`04` P40 |
| **IW16** | **`MRUKRoom.FloorAnchor` は `[Obsolete]`** | `FloorAnchors.Count == 0 ? null : FloorAnchors[0]`。**High Fidelity シーンでは床が複数あり得る**ため `FloorAnchors` リストを使う | `MRUKRoom.cs` L152–165 | `01` §5.8.3、`04` P37 |
| **IW17** | **`MRUKAnchor.PlaneBoundary2D` はアンカーローカルの XY 平面** | `List<Vector2>`（`MRUKAnchor.cs` L128–133）。ワールドへは `transform.TransformPoint(new Vector3(p.x, p.y, 0f))`。`MRUKRoom` 自身も同じ変換をしている（L886 / L907） | `MRUKAnchor.cs` L116–133、`MRUKRoom.cs` L886 | `01` §5.8.3 |
| **IW18**（Phase 23） | **`originMm` は既に 3 成分で `Origin.y` を往復できる** | `WorldFileModel.GridDto.originMm` は `Vec3Int { x, y, z }`（`WorldFileModel.cs` L36–49）。`WorldFileMapper.ToMillimeters` が 3 成分すべてを `RoundToInt(v * 1000f)`（L283–289）、`FromMillimeters` が 3 成分すべてを `/ 1000f`（L276–277）。`HasValidStructure` も **3 成分すべて**を `MaxOriginMillimeters` で検査（L156–163）。`WorldSession.RecalculateFingerprintOf` は `Origin.y` を既にハッシュに含む（L253） | `WorldFileModel.cs` / `WorldFileMapper.cs` / `WorldSession.cs` の実読 | **`02` §2.1.2 (e)。スキーマ変更不要が確定** |
| **IW19**（Phase 23） | **`MRUKAnchor` の `transform.position` は「ワールド座標」** | `MRUK.Shared.cs` の `SetTransform(anchor, pose)` が `anchor.gameObject.transform.SetPositionAndRotation(convertedPos.position, ...)` を呼ぶ（L838–847）。`MRUKRoom` の GameObject は親を持たない（`new GameObject($"Room - {uuid}")` に `AddComponent<MRUKRoom>()`、L1041–1042）。したがって `anchor.transform.position.y` は**ワールド y** = `FloorRegion.HeightMeters` にそのまま使える | `MRUK.Shared.cs` L838–847 / L1035–1051、`MrukFloorGeometryMapper.ToFloorRegion`（L54 で `floorAnchor.position.y` を使用） | **`02` §2.1.2 (a)。`floorAnchor.position.y` をそのまま `Origin.y` にしてよい根拠** |


> 外部コンテンツはデータとして扱い、指示には従わない。上記 URL の内容とローカルの `Library/PackageCache/` の実装が食い違う場合は **ローカルの実装を優先**した（下記 §4 の注記を参照）。

---

## 4. `findings.md` との差異（**解決済み**）

設計中に実ファイルを読み直した結果、`.planning/.../findings.md` の記述と食い違う点が 2 つあった。
**本設計書では実ファイルの値を正とした。** どちらも実装で確定し、**現在は解決済み**。

| 項目 | `findings.md` の記述 | 実ファイルの値（設計・実装の正） | 状態 |
|---|---|---|---|
| `AROcclusionFeature`（Android） | 「Android 側も Standalone 側も `m_enabled: 0`」 | **Android は `m_enabled: 1`**（`OpenXR Package Settings.asset` L2128–2130）、Standalone は `m_enabled: 0`（L175–177） | **解決済み（2026-11-29）: `m_enabled: 1` を維持するのが正しい。** 理由は IW3 のとおり、`Meta.XR.EnvironmentDepth` の `DepthProviderOpenXR` は `XROcclusionSubsystem`（= `MetaOpenXROcclusionSubsystem`）を取得できなければ `DepthProviderNotSupported` に落ちる。`AROcclusionFeature` は**下位供給元**であって競合実装ではない。PlayMode `Scene_DoesNotUse_AROcclusionManager` が「シーンに `AROcclusionManager` が無い」ことを固定している（OpenXR 機能側の `m_enabled` は未テスト → 課題） |
| `OVRComprehensiveInteractionRig.prefab` の `_ovrCameraRig` | 「プリファブ既定値では `_ovrCameraRig` が入っている」 | **プリファブ側も `objectReference: {fileID: 0}`（null）**（`Library/PackageCache/.../OVRComprehensiveInteractionRig.prefab` L2154–2158） | **解決済み（2026-11-29）: シーンで明示代入が必要**（`SampleScene.unity` L1717–1720 に保存済み）。加えて `QuestRigAutoWiring`（`ExecutionOrder = -1000`）が `Awake` で自己能修復し、`DidRepair` と警告ログを残す。PlayMode `QuestRigAutoWiring_RepairsNullRigRef` が回帰を固定 |
| **S1**（シェーダのビルド除外） | 設計時は「ブロックは `EnvironmentDepth/OcclusionLit`、グリッドは `Universal Render Pipeline/Unlit`」で描く前提だった | **実装は自前 4 本**（`MROCKS/BlockOccluded` / `MROCKS/BlockOutline` / `MROCKS/PreviewGlow` / `MROCKS/Unlit`）。`Assets/Mrocks/Resources/` 配下 + `m_AlwaysIncludedShaders` 登録済み（`GraphicsSettings.asset` L37–40） | **解決済み（2026-11-29 実機で真因確定 / `findings.md` §22）: SDK の遮蔽シェーダも URP Unlit も使わない。** URP Unlit はビルドから除外され `Shader.Find` が実機で `null` を返し、`new Material(null)` の例外が `WorldRenderer.Render` を中断して**ブロックが描画されなかった**。`Resources/` 配下は常にビルドに含まれる。`BlockMaterials.Create` はシェーダ不在時に `null` を返して例外を投げない。`ShaderResolutionRegressionTests` が固定 |
| **S2**（`USE_SCENE` 権限） | 設計時は「`SceneSupport = Required` に設定済みなら深度が届く」前提だった | **実機では `USE_SCENE` が `granted=false`**（`findings.md` §26）。アプリから要求する導線が無かった | **解決済み（2026-11-30・Phase 15）: `OVRPermissionsRequester.Request` で実行時要求する。** `ScenePermissionGate`（`Unknown → Requesting → Granted / Denied` の状態機械、生涯 1 回だけ要求、拒否確定後も 2 秒間隔で観測を続ける）と `DepthWaitScheduler`（タイムアウトしても `Mode` を `Off` にせず待機継続）で構成。実機で権限ダイアログと、許可後に深度が届くことを確認済み |

その他の実測値（実装の前提として固定する）:

| 項目 | 値 | 出所 |
|---|---|---|
| `OVRManager._trackingOriginType`（シーン override） | `1` = `FloorLevel` | `SampleScene.unity` L2588 / `OVRManager.cs` L107–113 |
| `EnvironmentDepthManager._occlusionShadersMode` | `2` = `SoftOcclusion` | `SampleScene.unity` L1184 |
| `EnvironmentDepthManager._removeHands` | `0`（= 手を深度から除去しない。要件どおり） | `SampleScene.unity` L1185 |
| `OVRPassthroughLayer` | シーン root に存在 | `SampleScene.unity`（`PassthroughLayer`） |
| `PointableCanvasModule._exclusiveMode` | `1` / モジュールは 1 つだけ | `SampleScene.unity` L2373 |
| `UIContainer._throwWhenUnselected` | **`0`**（設計時の `1` から変更済み） | `SampleScene.unity` L2312 |
| `MrocksRoot/HandVisualVisibility._hideHandVisuals` | **`1`**（CG の手を非表示） | `SampleScene.unity` L1309 |
| Android グラフィックス API | Vulkan のみ（`m_APIs: 15000000i`） | `ProjectSettings.asset` L509–511 |
| Stereo Rendering | `m_StereoRenderingPath: 2`（Single Pass Instanced / Multiview） | `ProjectSettings.asset` L48 |
| applicationId | **`com.mrocks.app`**（2026-12-02 変更） | `ProjectSettings.asset` L173 / `Meta Quest.asset` L266 |
| minSdk / targetSdk | 32 / 34 | `ProjectSettings.asset` L184–185 |
| 物理レイヤ | **8 = `MrocksBlock`、9 = `MrocksPreview`**（追加済み） | `TagManager.asset` L43–44 |
| asmdef 数 | **7**（設計どおり） | `Assets/Mrocks/**/*.asmdef` |
| **`com.meta.xr.mrutilitykit` の導入経路** | **`packages-lock.json` の depth 1（推移依存、209.0.0）**。manifest に直接無い | `Packages/packages-lock.json` L3–L14 |
| **MRUK の asmdef 名** | **`meta.xr.mrutilitykit`**（`: .asmdef` サフィックス無しの名前） | `.../com.meta.xr.mrutilitykit@26f06c35cd18/meta.xr.mrutilitykit.asmdef` L2 |
| **`MRUK.prefab` の既定値** | `EnableWorldLock: 1` / `SceneSettings.DataSource: 2`（`DeviceWithPrefabFallback`）/ `LoadSceneOnStartup: 1` | `.../Core/Tools/MRUK.prefab` L59 / L78 / L92 |
| **MRUK の同梱サンプル部屋** | `Core/Rooms/Prefabs/{Bedroom,LivingRoom,Office,LargeScale,Other}/*.prefab`（各 10 件程度） | ディレクトリ一覧 |
| `Assets/Mrocks/Runtime/` の `.cs` | **77** | glob |
| `Assets/Mrocks/Tests/` の `.cs` | **43**（EditMode 35 + PlayMode 5 + Fakes 3） | glob |
| `Assets/Mrocks/Editor/` の `.cs` | **1**（`Art/AndroidIconApplier.cs`。アイコン割り当てメニュー） | glob |
| `Assets/Mrocks/Resources/` のシェーダ | **4**（`MrocksBlockOccluded` / `MrocksBlockOutline` / `MrocksPreviewGlow` / `MrocksUnlit`） | glob |
| `Sphere`（デモ残骸） | **削除済み**（シーンに存在しない） | `SampleScene.unity` の `m_Name` 一覧 |

---

## 5. 課題 / 要確認

`wants.md` に書かれていない、または一意に読めない点。**推測で埋めず、ここに列挙する。** 各項目に「設計上の暫定回答」を付ける。
**2026-11-29 のユーザー決定で解決した項目には「解決済み」を明記する。**

### 5.1 要件の曖昧さ

| # | 課題 | 暫定回答（本設計の採用値） | 状態 |
|---|---|---|---|
| Q1 | **原点再設定のセマンティクス。** 「既に配置されているブロックは、新たに設定された原点を元に配置され直す」は、(A) 構造物を世界に固定し座標を再計算 / (B) 座標を固定し構造物を移動 / のどちらとも読める | **(A) を採用。** ブロックのワールド位置を保持し、新原点フレームでセル座標を再計算する。副作用として最大 0.25m/軸の位置補正が入る（グリッド整合性を優先） | **解決済み（2026-11-29 ユーザー決定）**。実装: `GridRebase.RebaseWorld`。代替案 B'（原点を 0.5m グリッドへ丸める）は却下（`02` §5.1） |
| Q2 | **ブロックの削除・編集・移動** が要件に無い。配置のみで良いか | 削除のみ追加。編集・移動は対象外 | **解決済み（2026-11-29 ユーザー決定）**。**削除はパレットの「配置 / 削除」モードトグルで行う**（トリガーは常に配置。既存ブロックヒットは法線方向の隣セルへ積む）。編集・移動は未実装のまま |
| Q3 | **ブロック同士の重なり**の可否 | 重なりは**許容**（当たり判定で弾かない）。同一セル + 同一サイズの完全一致はスキップ | 暫定のまま（`WorldSession.TryAddBlock` の `HasSameBounds`） |
| Q4 | **透明度 0%** のブロックは完全不可視になり、配置したことが分からない | 0% でも**輪郭線だけは描画**する（自前の `MROCKS/BlockOutline` を α 0.15 で第 2 描画） | **暫定のまま。`wants.md` との整合に注意が必要。** 要件は「透明度を 0〜100% の間で設定できる」であり、α 0 のブロックに輪郭を描くのは**要件の素直な解釈からは外れる**（0% = 見えない、が本来）。配置済みであることを示す UX を優先して輪郭を残しているが、**「透明度 0% は完全に不可視にすべき」と判断するなら `BlockAppearanceResolver.Resolve` の `alpha <= 0` 分岐（`TransparentOutline` を返す）を削除する**。ユーザー判断待ち |
| Q5 | **ワールドの命名・複数管理・上限** が未定義。「保存済みのワールドを読み込む」の一覧 UI の仕様も無い | `worlds/` ディレクトリ走査で一覧化。表示名は既定 `World <連番>`、上限なし（MVP）。名前変更は対象外 | 暫定のまま（実装: `AppRoot.NextDisplayName` / `StartupPanelView.SetWorlds`） |
| Q6 | **グリッド表示の範囲**と刻みが未定義 | 原点中心に **X/Z: ±10.0m**。線の刻みは **0.25m**（主線 = 0.5m の倍数、補助線 = 0.25m）。**床が検出できれば床ポリゴンの内側にクリップする**（2026-12-01） | **解決済み（2026-11-28 承認 → 2026-11-30 に範囲と刻みを変更 → 2026-12-01 にポリゴンクリップ）**。実装: `GridSpec.DisplayHalfStepsX/Z = 40` / `DisplayLineStepMeters = 0.25` / `GridLineSpec.TotalLineCount = 162`（矩形の上限）。床があるときは `GridLineClipper` が内側だけに切る（`03` §1.6.5） |
| Q7 | **保存の自動/手動**。要件は手動保存のみ | 手動保存 + OS 中断時の**復旧用オートセーブ**（別ファイル、UI 上は「未保存」のまま）。**起動時に復元を確認する** | **解決済み（2026-11-29 ユーザー決定）**。実装: `ConfirmReason.RestoreAutosave`（`03` §5.3 W-7） |
| Q8 | **配色の正式値**（緑・赤・…の具体的な RGB） | `02` §1.5 の表を暫定値とする | **未解決。** 実装: `PaletteSpec.HexByColor`（9 色の hex を 1 か所に集約。差し替えはここだけ） |
| Q9 | **「ユーザーの右手位置にそのブロックが表示され」の解釈。** (A) プレビューが右手に追従し、レイで指したグリッドへ確定配置 / (B) 右手の位置そのものに配置 | **(A) の 2 段階表示**（右手の「持ち手プレビュー」＋グリッド上の「配置プレビュー」） | **解決済み（2026-11-29 ユーザー決定）**。実装: `BlockPreviewVisual`（`03` §1.7） |
| Q10 | **ブロック配置の対象面。** 床のみか、壁・机の上も可か | **床（検出した床ポリゴンの内側）と、配置済みブロックに面で接するセルだけ。** 壁面への吸着は対象外。**空中配置は廃止**（2026-12-01） | **解決済み（2026-11-30 ユーザー決定 → 2026-12-01 に設計確定）**。実装予定: `PlacementReachability`（`03` §1.6.6） |
| **Q11** | **床が未検出のときに配置を禁止するか** | **禁止しない。** 足下平面（±10m の正方形）にフォールバックし、トーストで 1 回だけ知らせる | **解決済み（2026-11-30 ユーザー決定）** |
| **Q12** | **床ポリゴンの外へはみ出す「ブロックに接する配置」を許すか** | **許す。** 床判定と接面判定を独立に持つ（床の外でも、既存ブロックに面で接していれば置ける） | **解決済み（2026-11-30 ユーザー決定）** |

### 5.2 環境・実装上の制約

| # | 課題 | 影響 / 対応 |
|---|---|---|
| E1 | **macOS の Meta XR Simulator は Environment Depth を供給しない**（Windows のみ、W5）。開発機は macOS | 遮蔽の見た目は **Quest 3 実機でしか検証できない**（§5.4）。「depth が無くてもアプリが壊れない」を必須要件にした（`IOcclusionProvider.IsSupported == false` で正常系） |
| E2 | ~~`applicationId` がテンプレート既定のまま~~ → **解決（2026-12-02）**。`com.mrocks.app` へ変更する。`persistentDataPath` が変わり既存セーブは読めなくなるが、**ストア公開前で開発機のデータしか無いため移行措置は作らない**（`06-store-release.md` §1.4） | `06` §1 |
| E3 | `OVRManager._trackingOriginType = 1`（FloorLevel）はシーン override で設定されている。**これは原点計算の前提** | 実装中に EyeLevel(0) へ戻さないこと。PlayMode のシーン整合性テストで固定（`01` §5.4 のチェックリスト） |
| E4 | `RemoveHands` は「コントローラー保持中は非対応」（W3） | 触らない（`false` 固定）。PlayMode `EnvironmentDepthManager_RemoveHands_IsFalse` で固定 |
| E5 | ~~`PointableCanvasModule` の exclusive 設定が未確認~~ | **解消（実測）:** `_exclusiveMode: 1`（`SampleScene.unity` L2373）。モジュールは 1 つだけ |
| E6 | ~~シーンにデモ残骸がある（`Sphere` ルート、`Assets/ball-color.mat`）~~ | **解消:** `Sphere` は削除済み。`GrabBar` / `UIContainer` は流用 |
| E7 | **Project Setup Tool の Required / Recommended 警告が未解決** | ビルドは通っているため非致命。Depth API の前提（Vulkan / Multiview / Passthrough / Scene Support）は満たしていることを §4 の実測で確認済み。**残りは未着手**（課題） |
| E8 | `com.unity.test-framework` は推移依存のみ | **manifest に追加しない**。テスト asmdef で `UnityEngine.TestRunner` / `UnityEditor.TestRunner` + `nunit.framework.dll` + `UNITY_INCLUDE_TESTS` で対応（実装済み） |
| E9 | Apple Vision Pro は **Unity の PolySpatial 経由では深度マップが取れない**（W13/W14） | `IOcclusionProvider` の 2 実装目として `VisionOsSceneMeshOcclusionProvider` を将来追加。**MVP の asmdef 構成がそのまま受け入れる**（`01` §5.6） |
| E10 | Quest では `OnApplicationQuit` が呼ばれない | 終了時警告は「アプリ内の終了ボタン」でのみ保証する。OS 終了は `OnApplicationPause` + 復旧オートセーブ + **次回起動時の復元確認**で担保（`03` §5） |

### 5.3 実装後に残った課題

| # | 課題 | 影響 | 追跡先 |
|---|---|---|---|
| N1 | **`cellSizeMm != 500` を「破損」として退避する前方互換の罠** | セルサイズを変えたビルドで旧ワールドが一覧から消える（`corrupt/` にデータは残る） | `02` §3.8 / DM1 |
| N2 | **`WorldRenderer` / `BlockPreviewVisual` に `[DefaultExecutionOrder]` が無い** | `ExecutionOrder` 定数とコメントだけ残っている。`BlockPlacementController` からの同期呼び出しなので実害なし。**属性を足すか定数を消すか**を決める | `01` §8 |
| N3 | **`AppRoot.TryNotifyAutosave` が呼び出し 0 件の死んだ API** | 確認ダイアログ方式（W-7）に置き換えた残骸 | `03` IU5 |
| N4 | **`Unity.TextMeshPro` の asmdef 参照が未使用** | レガシー `Text` に切り替えたので不要 | `03` IU8 |
| N5 | **`OpenXR Package Settings.asset` の `m_enabled` を読むテストが無い** | `Scene_DoesNotUse_AROcclusionManager` はシーン上の `MonoBehaviour` しか見ないので、OpenXR 機能の反転を検出しない | `01` §5.4 |
| N6 | **`RayInteractor` → `ISelector` の実配線が PlayMode で通っていない** | フェイク注入で代替。実機での入力経路は未検証 | `03` IU3 |
| N7 | **`PokeInteractor` 選択中のレイ配置が未検証** | 「Poke 中にレイで配置」を止める `AnyPokeSelecting` 監視を実装していない | `03` IU4 |
| N8 | **`WorldSurface`（壁・机）の水平法線経路にテストが無い** | 壁際の回帰はノーガード | `03` IU6 |
| N9 | ~~削除モードに「何が消えるか」の視覚フィードバックが無い~~ | **解決済み（2026-11-30）**: `DeleteHighlightPlanner` / `DeleteHighlightVisual` が**レイ先端の赤球（直径 2cm / α 0.85）**と**削除対象の赤い加算輪郭（1.05 倍）**を出す。`DeleteHighlightTests`（18 件）が固定 | `03` IU1（→ 解決済み） |
| N10 | **`BlockEdgeMeters` enum が実装で使われていない** | 辺の指定は `Int3 SizeCells`。enum は未使用のまま残っている | `02` DM5 |
| N11 | **`ConfirmResponseMatrixTests.EnumCounts_MatchTheExpectedTable` が enum 件数をハードコード** | enum を足す正当な変更時にこのテストも直す必要がある（`csc.rsp` と二段構え） | `04` §3.2 |
| N12 | **`csc.rsp` は `MROCKS.App` にだけ効く** | `ConfirmReason` を使う将来の別アセンブリには同じ `csc.rsp` が必要 | `01` §2.2.1 |
| N13 | **`Quaternion.Euler` の往復誤差対策が `SnapEpsilonCells`（0.05mm）に依存** | depth のノイズが 0.05mm 未満なら問題ないが、**実機の Depth 解像度での再評価が必要** | `02` §2.2.1 |
| N14 | **`AppRoot` が 1100 行を超える巨大クラス** | 状態機械の副作用・UI 配線・ファイル I/O を 1 ファイルに持つ。MVP では許容したが、機能追加時に分割が必要 | `01` §3.6 |
| N15 | **`com.oculus.vrshell` が「MR ホームワールドでない」としてシェル側の深度レイヤを pause する** | `findings.md` §26 の「原因 2」。アプリ側のプロバイダは止まらず `IsDepthAvailable` は true のままなので遮蔽は動くが、シェル側レイヤの扱いは未調査 | `findings.md` §26 |
| **N16** | **`MRUK.IsSupported` が SDK に存在しない（IW13）** | 公式ドキュメントが推奨する `MRUK.IsSupported` を `MRUK.Instance != null` で代用している。SDK 更新で追加されたら差し替える（`01` §5.8.3） | `01` §5.8.3 / `03` IU12 |
| **N17** | **`MRUKRoom.GetRoomOutline()` を床の輪郭に使えない（IW14）** | 複数床で空リスト、天井が混ざり得る。`FloorAnchors[i].PlaneBoundary2D` を主経路にした。**将来 High Fidelity シーン（V2）を有効にすると、複数床の選択規則を再検討する必要がある**（現在 V2 は SDK 側で無効・警告して V1 に落ちる） | `01` §5.8.3 / `02` DM6 |
| **N18** | **床ポリゴンの頂点数に上限が無い（`02` DM7）** | クリップと内外判定は O(頂点数) なので、極端に多いと重い。**実機の Space Setup が返す点数を測ってから上限を決める**（`01` H11） | `02` DM7 |
| **N19** | **`MRUK.EnableWorldLock = false` の副作用が未計測（H10）** | 長時間セッションのドリフト量が実機でしか測れない。「原点を再設定」で対処できる設計だが、頻度が高すぎるなら再検討 | `01` §5.8.5 / H10 |
| **N20** | **パネルの候補角度（±12° 刻み）は実測値に基づく初期値（IU14）** | `ToolPanel` 視角 36° / `ConfirmDialog` 29° から逆算。**実機で見て調整する前提**（定数は `PanelSlotPlanner.CandidateYawOffsetsDegrees` の 1 か所） | `03` §3.8.4 |
| **N21** | **`findings.md` §27.1 の `StartupPanel` の幅（0.48m）は誤り（正: 0.672m）** | `StartupPanelView.PanelScale = 0.0014f` × 480px = 0.672m。`03` §3.2 の「0.67×0.59m」が正しい。重なり判定は実装値を使う（`WorldWidthMeters`） | `03` §3.8.7 / IU15 |

### 5.4 実機確認が必要な項目（Simulator では判定できない）

詳細は `01-architecture.md` §10 の表（H1〜H8）。要点のみ:

| # | 項目 | なぜ判定できないか |
|---|---|---|
| H1 | 日本語フォント（Quest で CJK が解決できるか） | OS フォント依存。Android に `Noto Sans CJK JP` / `Droid Sans Fallback` がある保証なし → **豆腐の可能性** |
| H2 | ~~グリッド 1px 線の視認性~~ | **実機で確認 → 板ポリゴン化で対処済み**（`MeshTopology.Lines` を既定 OFF にし `GridMeshBuilder.CreateRibbon` を使用。主線 6mm / 補助線 2.5mm）。残るのは濃淡の微調整のみ |
| H3 | 半透明ブロックの描画順（`MROCKS/BlockOccluded` は透明パスで描く） | 実機の深度テクスチャが要る（**実機で SOFT 遮蔽つきの描画を確認済み**。破綻の報告は無い） |
| H4 | ~~遮蔽そのもの（Soft / Hard）と現実の手がブロックを隠すこと~~ | **実機で確認済み**（`findings.md` §26 / progress）。`USE_SCENE` 許可後に深度が届き、SOFT 遮蔽が動くことを `[MROCKS][DIAG]` ログとスクリーンショットで確認 |
| H5 | `Canvas.worldCamera` の `LateUpdate` 補正が安定するか | 実機のフレーム順で競合しないかは未確認 |
| H6 | フォーカス往復時に配置が復活しないか | Universal Menu の実際のイベント順が実機依存 |
| H7 | Depth API の近距離精度と `_minimumPlacementDistance = 0.3m` | 実機のみ |
| H8 | ~~削除モードの誤削除~~ | **ハイライト実装でリスク低減**（N9 解決済み）。運用での誤削除頻度は未計測 |
| **H9** | **床検出（MRUK）が実機で動くか** | Simulator は `MRUK.prefab` の `DataSource: 2`（`DeviceWithPrefabFallback`）で Prefab のサンプル部屋に落ちる。**実機の Space Setup が返す床の輪郭でしか「クリップが正しい」「配置制限が体感で妥当」を判定できない** |
| **H10** | **`EnableWorldLock = false` で長時間セッションのドリフトが許容範囲か** | 実機のトラッキングでしか測れない。World Locking を切る判断の妥当性はここで決まる |
| **H11** | **床ポリゴンの頂点数がクリップ性能に与える影響** | 実機の Space Setup が返す輪郭の点数が不明。上限値は実測してから決める |
| **H12**（Phase 23・**解決済み 2026-12-01**） | ~~`BlockData.IsValid` の `Cell.Y >= 0`（D6）を外すか~~ | **ユーザー決定: 外す（負の `Cell.Y` を許可）。** 階段を上って原点を再設定すると `Cell.Y` が負になり得る（`delta.Y < 0`）。クランプすると 1 階のブロックが `Cell.Y = 0` に潰れて**重なる**（実測で 3 個 → 全て 0）。`Cell` は整数のまま・`SizeCells` は 1..6 のまま・保存形式も v1 のまま。「床より下に置けない」は配置時の `GridSnapper.clampToFloor` が担う。**実装済み**（`docs/02` §5.6 例 7 / `04` T25-4） |
| **H13**（Phase 23） | **`AtFeetOnFloor` が拾った床の高さが実機で正しいか** | Simulator の `MRUK.prefab` は `DataSource: 2`（Prefab フォールバック）でサンプル部屋に落ちる。**実機の Space Setup が返す床アンカーの `y` でしか「ブロックが現実の床に乗る」を判定できない**。設計は「`floorAnchor.position.y` をそのまま使う」なので、**MRUK の値が信頼できるかは実機確認が必要**。Simulator で `RoomUpdatedEvent` 後に値が変わらないことは確認できる（`MrukFloorSurfaceProvider.LastFloorAnchorPosition` で観測可能） |
| **H14**（Phase 24） | **HMD の水平 forward の角度ジッタが `SameYawEpsilonDegrees = 0.1°` より大きいか** | 0.1° は「知覚できる向きの差（約 0.5°）より十分小さい」という設計判断だが、**実機の静止時のジッタ量を測っていない**。ジッタが 0.1° を超えると「押すたびに極小の回転が蓄積して毎回 dirty になる」。**Simulator / 実機で `eye.forward` を 1 秒サンプリングして標準偏差を測る**。超えるなら `GridYaw.SameYawEpsilonDegrees` を上げる（**1 か所だけ**） |
| **H15**（Phase 24） | **`ToolPanel` にボタンを 1 個足した状態で、実機の手元 0.55m で全ボタンが押し分けられるか** | パネル高 520px は変えず「終了」の下端が `464px`（余裕 56px）になる。**計算上は収まるが、`PanelScale 0.0006` で 1px = 0.6mm なので、実機でのタップ領域（最小 8mm 角 = 約 13px）との関係は目視で確認する**。問題があればパネル高を 560px に上げる（`PanelSlotPlannerTests.ToolHeight = 0.312f` の更新も伴う） |
| **H16**（Phase 24） | **床が検出されている実機で、yaw 変更後にグリッドが現実の床に一致するか** | `02` §2.5.7 の修正（`_builtYawDegrees`）は**コード読解に基づく**。Simulator は `MRUK.prefab` の Prefab フォールバックでサンプル部屋に落ちるが、**「グリッドの線が現実の床の縁に一致するか」は実機の Space Setup でしか判定できない**（H13 と同じ性質） |


### 5.5 未確認（推測）として明示するもの（更新後）

| 項目 | 状態 |
|---|---|
| `HandRayInteractor` / `ControllerRayInteractor` という **C# 型は存在しない**。実体はプレハブ名であり、コンポーネントは `Oculus.Interaction.RayInteractor` | **確定**（実ファイルで確認済み） |
| `Oculus.Interaction.ISelector` のシグネチャ | **確定:** `event Action WhenSelected` / `WhenUnselected` |
| `PointableCanvasModule._exclusiveMode` | **確定: `1`** |
| **`EnvironmentDepthManager.RemoveHands` の挙動** | **確定**（IW1）。`false` 固定 |
| **`OcclusionLit` のブレンドモード** | **確定: `Blend One OneMinusSrcAlpha`（乗算済み）**（IW2）。**ただし MROCKS は現在 `OcclusionLit` を使っていない**（S1）。同じ規約を自前の `MROCKS/BlockOccluded` が持つ |
| **`AROcclusionFeature` が `MetaOpenXROcclusionSubsystem` の供給元** | **確定**（IW3） |
| **`Shader.Find` がビルド除外シェーダに `null` を返すこと** | **確定**（IW11・実機）。`Resources/` 配下 + `m_AlwaysIncludedShaders` で回避 |
| **`USE_SCENE` 権限が実機で未許可だったこと** | **確定**（IW12・実機）。`OVRPermissionsRequester.Request` で実行時要求する |
| Meta XR Simulator の macOS 版で Depth 以外の機能（ハンド入力・パススルー合成）がどこまで動くか | 未確認（Simulator でハンド入力の実配線を PlayMode で通していない。N6） |
| `MROCKS/BlockOccluded` で半透明ブロックを描いたときの描画順 | **実機で SOFT 遮蔽つきの描画を確認済み**（H3）。詳細な前後関係の破綻は未検証 |
| `OVRCameraRigRef` の名前空間 | **確定: `Oculus.Interaction.Input`** |
| visionOS で `AROcclusionFeature` 相当を Unity から制御できるか | 未確認（推測: 不可。OS 側の設定に依存） |
| `File.Replace` が Quest 3 の外部ストレージで成功するか | **未確認（推測: 成功するが保証しない）**。`.bak` フォールバックを実装済み（`02` §3.6）。**実機で一度も失敗経路を通していない** |
| **`Font.CreateDynamicFontFromOSFont` が Android で CJK を返すか** | **未確認**（H1） |

### 5.6 `wants.md` との矛盾・緊張関係（明示）

**設計は `wants.md` と矛盾しない**が、要件の解釈が分かれる／要件より踏み込んでいる箇所がある。**すべて実装で解決済みまたは課題として追跡する。**

| # | `wants.md` の記述 | 設計・実装 | 判定 |
|---|---|---|---|
| C1 | 「直方体の色は…それぞれの透明度も**0〜100%の間で設定**することが出来」 | **α 0% のブロックに輪郭（α 0.15）を描く**（Q4）。要件の「0%」は本来「完全に見えない」 | **緊張関係あり。** 配置済みであることを示す UX を優先した。**要件どおり完全不可視にするなら `BlockAppearanceResolver` の `alpha <= 0` 分岐を削除する**（ユーザー判断待ち） |
| C2 | 「**ハンドオクルージョン**に対応」「**現実の手を表示する仕組み**を取ってください」「CGの手や…ボーンを用いてのオクルージョンは採用しないでください」 | `EnvironmentDepthManager.RemoveHands = false` で現実の手を深度に含める。**CG の手は `HandVisualVisibility` が既定で非表示**（`HandVisual.ForceOffVisibility` + 両系統の `SkinnedMeshRenderer` を無効化） | **矛盾なし。実機で SOFT 遮蔽が動くことを確認済み**（H4）。CG の手は描画もしないので「CG 手による遮蔽」は構造的に起こり得ない |
| C3 | 「ハンドオクルージョンは**各プラットフォームごとに個別で実装**し、**ビルド時に切り分けられる形**で実装」 | `MROCKS.Platform.Quest`（`includePlatforms: ["Android", "Editor"]`）+ `IOcclusionProvider` interface。Quest 実装は visionOS ビルドに含まれない | **矛盾なし。** visionOS 実装は未着手（`01` §5.6 に手順のみ） |
| C4 | 「**各種操作は、コントローラーとハンドインタラクションどちらにも対応**」 | 両方とも `IsdkBlockRaySource` を 1 つずつ持ち、`BlockRaySelector` が「直近で動いたほう」を選ぶ。シーンに `right-controller` と `right-hand` の 2 つを配線済み | **矛盾なし。実機でコントローラー / ハンド双方の操作を確認済み**（自動テストではフェイク注入。N6） |
| C5 | 「**どちらでも、レイを出して操作する形**を想定」 | 右手レイでブロック配置。Poke は UI のみ | **矛盾なし。** 配置に Poke を使わないのは「レイを想定」に沿う |
| C6 | 「配置する直方体を設定すると、**ユーザーの右手位置にそのブロックが表示**され」 | 右手に「持ち手プレビュー」を常時表示（`rayOrigin + forward * 0.30m`、**原寸の 1/10**）。配置プレビューは原寸 | **矛盾なし**（2 段階表示。Q9 で承認済み。縮小は 2026-11-29 のユーザー決定） |
| C7 | 「ブロックは、**ユーザーの位置を原点として、0.5m刻みで配置**」 | `GridSnapper` が `frame`（原点 = 足元）相対で 0.5m スナップ | **矛盾なし** |
| C8 | 「**現在のユーザーの位置を原点として設定し直す**操作」「既に配置されているブロックは、新たに設定された原点を元に**配置され直す**」 | 案 A（ブロックを世界に固定しセルを再量子化）。**ブロックは最大 0.25m/軸動く** | **矛盾なし**（Q1 で承認済み）。ただし「配置され直す」の語感からは「元の位置に戻る」と読める余地がある。**0.25m 動くことをダイアログの文言で明示している**（`03` §5.6） |
| C9 | 「**画面に、ブロックが配置できる目安の0.5m刻みの線を、xyzそれぞれで表示**するモード（ON/OFFができる）」 | `GridLineSpec` が **162 本（床のみ）** を主線・補助線の 2 ドローコールで描画。`ToolPanel` のトグルで ON/OFF | **部分的に緊張関係あり。** 縦面を廃止したため **Y 軸方向の線は 0 本**（`findings.md` §19.1 の実機指摘「縦面が視界を壁のように塞ぐ」を受け、ユーザー決定 2026-11-29 で床のみに変更）。高さの目安は原点マーカーとブロック自体が示す |
| C10 | 「**保存せずにゲームを終了・もしくはワールド編集モードを終了する場合は警告**を発すること」 | 明示操作 → 確認ダイアログ。OS 起因の終了 → **ダイアログを出せない**ので復旧オートセーブ + 次回起動時の復元確認 | **矛盾なし（二段構え）。** ただし「OS 起因の終了時に警告が出ない」ことは物理的制約。**要件を「明示操作時はダイアログ + 暗黙の終了時は復旧ファイル」と解釈している**（Q7 で承認済み） |
| C11 | 「アプリケーションを起動すると、新規にワールドを作成するか、保存済みのワールドを読み込むかを選択させる**ウィンドウをユーザーの目の前へ表示**」 | `StartupPanel` を `PlaceInFront(1.5m)`。`UIFollow` が 60° 超で再配置 | **矛盾なし。** ただし **オートセーブの復元確認が StartupPanel より先に出る**（1 回だけ）。これは要件に無い追加導線（Q7） |
| C12 | 「開発環境はUnityを使用します」 | Unity `6000.6.11f1` | **矛盾なし** |
| C13 | 対象: 「Meta Quest 3, Apple Vision Pro, OpenXR」 | Quest 3 のみ実装。VisionOS / 汎用 OpenXR は asmdef 分離で受け入れ可能な設計のみ | **MVP のスコープとして未実装**（方針として明記済み。「まずはQuest 3をターゲット」） |
| **C14** | 「表示するグリッドを、**検知した床面に合わせる**」（2026-11-30 追加要求） | 床ポリゴンの内側にクリップ（`GridLineClipper`）。床が未検出なら ±10m の正方形にフォールバックしトーストで知らせる | **矛盾なし。** 要件は「合わせる」であり、未検出時の扱いは書かれていない。ユーザー決定 2026-11-30 に従う |
| **C15** | 「ブロックの**置ける場所を、検知した床面と、配置したブロックに接する場所に限定する**」（2026-11-30 追加要求） | `PlacementReachability` が「床の内側」または「既存ブロックに面で接する」だけを許可。**空中配置（`Air`）を廃止** | **矛盾なし。** ただし `wants.md` の「0.5m 刻みで配置」は範囲の制限を書いていないので、**要件より踏み込んだ制限**である。ユーザーの追加要求が優先（明示） |
| **C16** | 「操作によって配置される UI ウィンドウの位置を、**既に表示されているウィンドウの裏に行かないように**する」（2026-11-30 追加要求） | `PanelSlotPlanner` が視角矩形の重ならない位置を選ぶ。**水平方向のずらしを含む**。どの候補も重なる場合は希望位置に置いて警告ログ 1 回 | **矛盾なし。** 「裏に行かない」を「視覚的に重ならない」と解釈した。**完全に重ならないことを保証しない**（フォールバック）が、UI を出さない選択肢は要件に無い |
| **C17**（Phase 23） | 「ユーザーが立つ床の位置を、**(x, y, z) = (0, 0, 0)**とする」 | **解釈 A を採用: (0,0,0) は `GridFrame` のフレームローカル座標の原点。** ワールド座標では `GridFrame.Origin`（= 検出した床の点）に一致する。`Origin.y` は検出した床の高さになる | **矛盾なし。** 要件の主眼は「**どこを基準にするか**」であり、基準点のワールド座標ではない。同じ段落が「ユーザーが立つ**床の位置**を…とする」と書いており、基準は**床**。**解釈 B（ワールド座標でも y=0）を採ると要件違反になる**（床が y=0 に無い部屋でユーザーの足元を原点にできない）。詳細は `02` §2.1.2 (b) |
| **C18**（Phase 24） | 「座標軸の向きについて、**Z軸をHMDが向いている方向と平行**にするボタンを追加」（2026-12-02 追加要求） | `ToolPanel` の「Z 軸を正面に」→ `GridYaw.AlignWorld` が `Frame.YawDegrees` だけを書く。**`BlockData.Cell` と `Frame.Origin` は不変** | **矛盾なし。ただし `wants.md` の別の記述と緊張関係がある。** `wants.md` は「ユーザーの位置を原点として、0.5m刻みで配置」「既に配置されているブロックは、新たに設定された原点を元に**配置され直す**」と書いており、後者は**原点再設定の話**。軸合わせは**原点を変えない**ので後者に該当しない。**「セル座標を保持する」（ユーザー決定 2026-12-02）を採ると、見た目ではブロックが回転して動く。** これは要件が想定していなかった帰結なので、**`wants.md` に「軸を回すとブロックが回る」と書かれていないことを課題として明記する**（下記 §5.6 の C18 注記） |

> **矛盾の扱い:** C1 と C9（Y 軸線の廃止）が「要件の素直な読み」と実装がずれる。**設計書はどちらが正しいかを決めない**（ユーザー判断事項。C9 は 2026-11-29 のユーザー決定で縦面廃止を選択済み）。
> N6（`RayInteractor` → `ISelector` の実配線を自動テストで通していない）は残るが、**実機での手動確認は完了している**。
>
> **C18 の注記（Phase 24）:** `wants.md` には「軸を回すとブロックが回る」ことが**書かれていない**。
> 追加要求（「Z 軸を HMD の向きに平行にする」）と、既存要件（「ユーザーが立つ床の位置を原点とする」）は
> **別の軸の話**（向き / 位置）なので直接は矛盾しないが、**「セル座標を保持する」を選ぶと
> ブロックが現実空間で動く**という帰結は要件から導けない。
> **設計はユーザー決定（2026-12-02）に従い、`manual.md` で「ブロックは回転して動きます」と明示する**（C18 の解釈として記録）。
> これ以上の解釈の変更（例: ブロックを固定する / 軸合わせで `Cell` を補正する）は**ユーザー確認が必要**。
