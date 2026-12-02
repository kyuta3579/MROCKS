# MROCKS — エージェント向けガイド

MR アプリ。現実空間に指定サイズの直方体ブロックを置く「現実空間版 Minecraft」。要件の正典は `wants.md`（日本語）。回答も日本語。最初のターゲットは Meta Quest 3。

## リポジトリ構成（パスを取り違えやすい）
- リポジトリ直下は Unity プロジェクト**ではない**。`wants.md` / `AGENTS.md` / `opencode.json` / `.opencode/agents/` / `docs/` / `.planning/` が置かれている。
- Unity プロジェクト本体は **`MROCKS/`**（Unity 6000.6.11f1）。`Assets/`, `ProjectSettings/`, `Packages/` はすべて `MROCKS/` 配下。
- `MROCKS/build/outputs/` と `MROCKS/mrocks.apk` はビルド生成物（gitignore 済み）。
- ビルド対象シーンは `Assets/Scenes/SampleScene.unity` のみ。
- **`docs/`**: 設計書 6 冊（`00-index.md` / `01-architecture.md` / `02-data-model.md` / `03-interaction-and-platform.md` / `04-implementation-plan.md` / `manual.md`）。実装と同期済み。実装前に必ず読む。
- **`.planning/2026-11-28-mrocks-mvp-quest3/`**: 計画 3 冊（`task_plan.md` / `findings.md` / `progress.md`）。**`findings.md` は実機で確定した原因の一次資料**（§22 シェーダのビルド除外 / §26 `USE_SCENE` 権限）。

## プロジェクトの出自（重要）
- URP Blank テンプレート由来（`templatePackageId: com.unity.template.urp-blank@17.2.6`）。**MR テンプレートではない。**
- 旧 MR テンプレート資産（`Assets/MRTemplateAssets/`、`Assets/Samples/`、XRI、AR Foundation サンプル群）は削除済み。**もう存在しないので探さない。**
- `Assets/MRTemplateAssets/` などを前提にした記憶・古い記事を信用しない。実ディレクトリを見る。
- 自作 C# は `Assets/TutorialInfo/`（テンプレート同梱の Readme）と **`Assets/Mrocks/`（実装本体）**。**ゲームロジックは実装済み**（下記「実装の現状」）。

## 実装の現状（2026-12-02 時点）
- **実装済み**。実機（Meta Quest 3）で動作確認済み。
- `Assets/Mrocks/Runtime/` … 実装本体 **104** ファイル。エントリポイントは `App/Bootstrap/AppRoot.cs`。
- `Assets/Mrocks/Tests/` … **69** ファイル（EditMode 62 / PlayMode 7。EditMode **835** 件 / PlayMode 40 件）。
- `Assets/Mrocks/Editor/` … アイコン割り当てメニュー（`Art/AndroidIconApplier.cs`。T4 で追加）。
- `Assets/Mrocks/Resources/` … 自前シェーダ **4** 本。
- asmdef は **7** 本（Core / Platform.Abstractions / Platform.Quest / App / Editor / Tests.EditMode / Tests.PlayMode）。

## Unity CLI（GUI 不要の検証ループ）
`unity` CLI（`~/.unity/bin/unity`、`com.unity.pipeline` 由来）が**起動中の Editor** を HTTP 経由で操作できる。ビルド・テスト・設定確認はこれを使う。

- Editor が起動していないと `接続可能な Pipeline サーバーを持つ Unity Editor インスタンスが見つかりません` で失敗する。何より先に Editor を起動する。`unity pipeline editors` で一覧確認。
- 通常は自動検出するのでリポジトリ直下からそのまま叩ける。複数プロジェクトを開いているときだけ `--project-path MROCKS`。
- `unity command editor status` … 接続確認（`ready` / `playing` は正常）
- `unity command console get --format json` … Console ログ。`console status` は件数のみ
- `unity command build run --profile-name "Meta Quest" --confirm` … 非同期ビルド。`build status` を completed までポーリング
- `unity command test run --mode editor --filter-type TestName --filter Foo` … テスト。PlayMode は `--async-tests` 必須
- `unity command build get_settings` / `build list_profiles` / `settings.player get` … 実設定の確認。**推測せずこれで確認する**
- コマンド仕様: `MROCKS/Library/PackageCache/com.unity.pipeline@*/Documentation~/`

## ビルド設定（実測値）
- Android / **minSdk 32** / targetSdk 34 / IL2CPP / ARM64 のみ / GameActivity（`androidApplicationEntry: 2`）/ 新 Input System（`activeInputHandler: 1`）/ URP 17.6.0
- 配布形式は APK、Split Application Binary = OFF。**Play Asset Delivery は未使用**。
- applicationId は **`com.mrocks.app`**（2026-12-02 に変更）。`companyName: Mrocks` / `bundleVersion: 1.0.0` / `versionCode: 1`。
- ビルドプロファイル: `Assets/Settings/Build Profiles/Meta Quest.asset`。`--profile-name "Meta Quest"` で指定。
- `Assets/Plugins/Android/AndroidManifest.xml` は Meta XR SDK が生成・管理。手で書き換えない。
- **`Assets/Plugins/Android/AndroidManifest.xml` は SDK 生成物だが、未使用権限の削除だけは `tools:node="remove"` を追記してよい**（Meta 公式の Manifest override 手順）。理由と経緯は `findings.md` §10。

## パッケージ構成（取り違えやすい）
- manifest に**直接**あるのは: `com.meta.xr.sdk.all` 209 / `com.unity.xr.openxr` / `com.unity.xr.meta-openxr` 2.7 / `com.unity.xr.management` / URP / Input System / uGUI / pipeline / collab-proxy / `com.unity.ai.assistant` / `com.unity.ai.inference` / `com.unity.ide.rider` / `com.unity.ide.visualstudio`。
- **`com.unity.xr.hands` / `com.unity.xr.arfoundation` / `com.unity.xr.compositionlayers` は manifest に無い**（Meta SDK の推移依存、depth 1〜2）。直接参照・直接バージョン指定しない。
- `com.unity.xr.interaction.toolkit` は**完全に削除済み**。XRI の型（`XRGrabInteractable` 等）は使えない。インタラクションは **Oculus Interaction SDK**（`Oculus.Interaction.*`）を使う。
- `com.unity.test-framework` は推移依存のみ（manifest に無い）。テストを書くときは asmdef で明示参照する。

## オクルージョン / パススルー（実装済み・活かす）
- シーン `SampleScene` に **`EnvironmentDepthManager`**（`Meta.XR.EnvironmentDepth`、`_occlusionShadersMode: 2` = SoftOcclusion）が配置済み。
- パススルーは **`OVRPassthroughLayer`**（`Oculus.VR`）で有効化済み。
- カメラリグは **`OVRCameraRig`**（`Assets/InteractionSDK/OVRCameraRig.prefab` 由来）。XRI の `XR Origin` ではない。
- OpenXR で有効な機能（Android）: `MetaQuestFeature` / `MetaXRFeature` / `AROcclusionFeature` / `HandTracking` / `MetaHandTrackingDataSourceFeature` / `SpaceWarpFeature` / `MetaXRSubsampledLayout` / `MetaXRFoveationFeature` など。
- **作り直さない。この構成を拡張する。** CG の手・骨格メッシュでのオクルージョンは禁止。Quest 3 は Depth API。
- **`AROcclusionFeature` と `EnvironmentDepthManager` の役割は決着済み。** 遮蔽を制御するのは **`EnvironmentDepthManager` 一本**。
  `AROcclusionFeature`（Android で `m_enabled: 1`）は `MetaOpenXROcclusionSubsystem` の**下位供給元**なので**無効化してはいけない**（切ると `EnvironmentDepthManager.IsSupported` が false になる）。
  禁止なのは `AROcclusionManager` / `ARShaderOcclusion` の追加と `RemoveHands = true`。

### シェーダ（触ると実機で描画されなくなる最重要ポイント）
- **ブロック・グリッド・プレビューは自前シェーダ 4 本**（`Assets/Mrocks/Resources/` 配下、`GraphicsSettings.m_AlwaysIncludedShaders` に登録済み）を使う。
  `MROCKS/BlockOccluded` / `MROCKS/BlockOutline` / `MROCKS/PreviewGlow` / `MROCKS/Unlit`。
- **SDK の `EnvironmentDepth/OcclusionLit` と URP の `Universal Render Pipeline/Unlit` は使わない。**
  理由: URP の Unlit はどのマテリアルからも参照されずビルドから除外され、実機で `Shader.Find` が `null` を返す。
  その `null` で `new Material(null)` が例外を投げ、`WorldRenderer.Render` が中断して**ブロックが 1 個も描画されない**不具合になった（`findings.md` §22）。**エディタでは再現しない。**
- **`EnvironmentDepthManager.OcclusionShadersMode` は `SoftOcclusion` のまま**（`_occlusionShadersMode: 2`）。遮蔽の種類は SDK のキーワードが持つ。
- `_OcclusionEnabled`（グローバル float）は**深度を受信済みかのラッチ**。SDK のキーワード（種類）とは役割が別。
- **`USE_SCENE` 権限を実行時要求している**（`ScenePermissionGate` 経由、生涯 1 回）。権限が無いと深度が届かず遮蔽が効かない（`findings.md` §26）。
- **CG の手は `HandVisualVisibility` で既定非表示**（`_hideHandVisuals: 1`）。`wants.md` の「CG 手での遮蔽禁止」と整合する。**手が見えないのは仕様。**

## 数値仕様（テストで固定する対象）
- 辺: 0.5m 刻みで 0.5–3.0m の 6 段階のみ。それ以外は不正。
- 色: 緑・赤・青・黄・オレンジ・ピンク・シアン・白・黒 の 9 色。透明度 0–100%。
- 配置グリッド 0.5m。原点はユーザーの立つ床位置。原点再設定時は既存ブロックも再配置。
- 未保存で終了/モード離脱しようとしたら警告する。

## ローカライズ（実装済み・2026-12-02）
- **日本語（`ja`）/ 英語（`en`）の 2 言語**。文字列は `Assets/Mrocks/Runtime/App/Localization/` の
  `UiStringTable`（**70 キー**、`ja`/`en` を行で並べる）が唯一の正典。**UI にリテラルを書かない。**
- 引くのは `UiStrings.Get(UiStringId)` / `UiStrings.Format(...)` / `UiStrings.GetColorName(color)`。
  未訳は英語へフォールバックし、キー名や空文字は返さない。
- 起動時の言語は **保存値 > 端末言語（`Application.systemLanguage`）> 英語**。
  スタートパネル右上の「日本語」/「English」で切替（`UiLanguageService` が保存）。
- 実行時切替は **`PanelView.BindText` + `ApplyLanguage()`**。`BuildUi` を再実行しない
  （再実行すると GameObject が二重になる）。反映は `AppRoot.ApplyLanguageToPanels()` が全パネルへ配信。
- `MROCKS.Core` に表示文言を置かない（色名は `PaletteSpec.DisplayNameJa` を削除し `UiStrings` へ移設）。
- 設計は `docs/05-localization.md`（逸脱記録は §13〜§15）。**ログ・例外・Tooltip は翻訳対象外。**

## サブエージェント
`.opencode/agents/` に `design`（設計のみ、`docs/` へ出力）/ `implementation` / `test` / `debug`。設計→実装→テスト、不具合は `debug`。

## 運用上の注意
- テストは EditMode **835** / PlayMode **40**、asmdef は `Assets/Mrocks/Tests/` 配下に **2** 本（`MROCKS.Tests.EditMode` / `MROCKS.Tests.PlayMode`）。
  件数は `unity command test list` で確認する（`grep -c "[Test]"` は `[TestCase]` の分だけ少なく出る。実測 462 に対し実件数 477）。
- ドキュメントや記憶より実設定を信じる。迷ったら `build get_settings` / `settings.player get`。
- `Assets/Resources/MetaXRAcoustic*.asset` などの SDK 自動生成アセットが未追跡で出る。中身を理解せず消さない。
- 旧 `ClassNotFoundException: ...assetpacks.AssetPackManager` のログは現行ビルドのログには出ていない。再発しても PAD 未使用なら非致命（Unity が例外を捕捉する）。ビルド結果は `Build completed with a result of 'Succeeded'` で判断する。
