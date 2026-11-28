# MROCKS — エージェント向けガイド

MR アプリ。現実空間に指定サイズの直方体ブロックを置く「現実空間版 Minecraft」。要件の正典は `wants.md`（日本語）。回答も日本語。最初のターゲットは Meta Quest 3。

## リポジトリ構成（パスを取り違えやすい）
- リポジトリ直下は Unity プロジェクト**ではない**。`wants.md` / `AGENTS.md` / `opencode.json` / `.opencode/agents/` のみ。
- Unity プロジェクト本体は **`MROCKS/`**（Unity 6000.6.11f1）。`Assets/`, `ProjectSettings/`, `Packages/` はすべて `MROCKS/` 配下。
- `MROCKS/build/outputs/` と `MROCKS/mrocks.apk` はビルド生成物（gitignore 済み）。
- ビルド対象シーンは `Assets/Scenes/SampleScene.unity` のみ。

## プロジェクトの出自（重要）
- URP Blank テンプレート由来（`templatePackageId: com.unity.template.urp-blank@17.2.6`）。**MR テンプレートではない。**
- 旧 MR テンプレート資産（`Assets/MRTemplateAssets/`、`Assets/Samples/`、XRI、AR Foundation サンプル群）は削除済み。**もう存在しないので探さない。**
- `Assets/MRTemplateAssets/` などを前提にした記憶・古い記事を信用しない。実ディレクトリを見る。
- 自作 C# は `Assets/TutorialInfo/`（テンプレート同梱の Readme）だけ。**ゲームロジックはまだ 1 行もない**。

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
- applicationId は未変更の `com.UnityTechnologies.com.unity.template.urpblank`。
- ビルドプロファイル: `Assets/Settings/Build Profiles/Meta Quest.asset`。`--profile-name "Meta Quest"` で指定。
- `Assets/Plugins/Android/AndroidManifest.xml` は Meta XR SDK が生成・管理。手で書き換えない。

## パッケージ構成（取り違えやすい）
- manifest に**直接**あるのは: `com.meta.xr.sdk.all` 209 / `com.unity.xr.openxr` / `com.unity.xr.meta-openxr` 2.7 / `com.unity.xr.management` / URP / Input System / uGUI / pipeline / collab-proxy。
- **`com.unity.xr.hands` / `com.unity.xr.arfoundation` / `com.unity.xr.compositionlayers` は manifest に無い**（Meta SDK の推移依存、depth 1〜2）。直接参照・直接バージョン指定しない。
- `com.unity.xr.interaction.toolkit` は**完全に削除済み**。XRI の型（`XRGrabInteractable` 等）は使えない。インタラクションは **Oculus Interaction SDK**（`Oculus.Interaction.*`）を使う。
- `com.unity.test-framework` は推移依存のみ（manifest に無い）。テストを書くときは asmdef で明示参照する。

## オクルージョン / パススルー（実装済み・活かす）
- シーン `SampleScene` に **`EnvironmentDepthManager`**（`Meta.XR.EnvironmentDepth`、`_occlusionShadersMode: 2` = SoftOcclusion）が配置済み。
- パススルーは **`OVRPassthroughLayer`**（`Oculus.VR`）で有効化済み。
- カメラリグは **`OVRCameraRig`**（`Assets/InteractionSDK/OVRCameraRig.prefab` 由来）。XRI の `XR Origin` ではない。
- OpenXR で有効な機能（Android）: `MetaQuestFeature` / `MetaXRFeature` / `AROcclusionFeature` / `HandTracking` / `MetaHandTrackingDataSourceFeature` / `SpaceWarpFeature` / `MetaXRSubsampledLayout` / `MetaXRFoveationFeature` など。
- **作り直さない。この構成を拡張する。** CG の手・骨格メッシュでのオクルージョンは禁止。Quest 3 は Depth API。
- `AROcclusionFeature`（AR Foundation 系）と `EnvironmentDepthManager`（Meta SDK 系）が併存している。**どちらを使うか決めてから触る**。両方に手を入れると二重管理になる。

## 数値仕様（テストで固定する対象）
- 辺: 0.5m 刻みで 0.5–3.0m の 6 段階のみ。それ以外は不正。
- 色: 緑・赤・青・黄・オレンジ・ピンク・シアン・白・黒 の 9 色。透明度 0–100%。
- 配置グリッド 0.5m。原点はユーザーの立つ床位置。原点再設定時は既存ブロックも再配置。
- 未保存で終了/モード離脱しようとしたら警告する。

## サブエージェント
`.opencode/agents/` に `design`（設計のみ、`docs/` へ出力）/ `implementation` / `test` / `debug`。設計→実装→テスト、不具合は `debug`。

## 運用上の注意
- テストは 0 件、テスト用 asmdef も未作成。`MROCKS/Assets/Tests/` から作る。
- ドキュメントや記憶より実設定を信じる。迷ったら `build get_settings` / `settings.player get`。
- `Assets/Resources/MetaXRAcoustic*.asset` などの SDK 自動生成アセットが未追跡で出る。中身を理解せず消さない。
- 旧 `ClassNotFoundException: ...assetpacks.AssetPackManager` のログは現行ビルドのログには出ていない。再発しても PAD 未使用なら非致命（Unity が例外を捕捉する）。ビルド結果は `Build completed with a result of 'Succeeded'` で判断する。
