# 06 — ストアリリース設定 / 提出チェックリスト（設計）

対象: MROCKS を **Meta Horizon Store に提出できる状態**へ近づけるための、アプリ側のリリース設定と提出物の棚卸し。
前提: `.planning/2026-12-02-store-release-localization/{task_plan,findings}.md`（以下 `findings`）§2〜§3・§6。
関連: `docs/05-localization.md`（言語設定。`PlayerPrefs` が `applicationId` に紐づく点を §6 で扱う）。

- 設計日: 2026-12-02
- 対象 Unity: `6000.6.11f1` / Android `minSdk 32` / `targetSdk 34` / IL2CPP / ARM64 のみ / GameActivity
- **本書は設計。** 実測値は「実測（ファイル直読）」、確認できていないものは「未確認（推測）」と明記する。
- 進捗表（済み / 未 / 差し戻し）は **実装担当が本ファイル §7 に追記する**。本設計では「チェック項目と判定条件」だけを確定させる。

> **実測手段の制約:** 本設計では Editor の `unity` CLI（`unity command build get_settings` / `settings.player get`）を**叩いていない**（設計セッションに shell が無い）。
> よって以下の値は `MROCKS/ProjectSettings/ProjectSettings.asset` と `MROCKS/Assets/Settings/Build Profiles/Meta Quest.asset` の**直読**である。
> 実装フェーズでは必ず `unity command build get_settings --profile-name "Meta Quest"` と `settings.player get` で**再確認**する（`AGENTS.md` の規約）。

---

## 0. 決定の要約（1 分で読む版）

| # | 項目 | 変更後の確定値 | 変更先 |
|---|---|---|---|
| 1 | Android `applicationId` | **`com.mrocks.app`** | `ProjectSettings.asset` L173（+ ビルドプロファイル L266） |
| 2 | `companyName` | **`Mrocks`** | 同 L15（+ プロファイル L107） |
| 3 | `bundleVersion` | **`1.0.0`** | 同 L152（+ プロファイル L244） |
| 4 | `AndroidBundleVersionCode` | **`1`**（変更しない。既に `1`） | 同 L183（+ プロファイル L276） |
| 5 | Android アイコン | 1024 から **6 サイズ**を派生して割り当て | `ProjectSettings.asset` L403–434（+ プロファイル L496–527） |
| 6 | リリース署名 | **リポジトリに入れない。** 手順のみ文書化（§5） | — |
| 7 | 権限 3 件 | **削除しない**（用途あり）。説明文だけ用意（§4） | — |
| 8 | `AndroidManifest.xml` | **手で触らない**（Meta XR SDK が生成・管理） | — |

**asmdef は 1 本も増やさない。** 追加するのは `MROCKS.Editor` 配下の Editor スクリプト 1 本（`Assets/Mrocks/Editor/` は現在 **0 ファイル**。実測: `00-index.md` §4 の実測表）と、アイコン画像アセットのみ。

---

## 1. アプリケーション ID / 会社名 / バージョン

### 1.1 変更前（実測・ファイル直読）

| 項目 | 変更前 | 根拠 |
|---|---|---|
| Android `applicationId` | `com.UnityTechnologies.com.unity.template.urpblank` | `ProjectSettings.asset` L173、`Meta Quest.asset` L266 |
| `companyName` | `DefaultCompany` | `ProjectSettings.asset` L15、`Meta Quest.asset` L107 |
| `productName` | `MROCKS` | `ProjectSettings.asset` L16（**変更しない**） |
| `bundleVersion` | `0.1.0` | `ProjectSettings.asset` L152、`Meta Quest.asset` L244 |
| `AndroidBundleVersionCode` | `1` | `ProjectSettings.asset` L183、`Meta Quest.asset` L276 |
| `overrideDefaultApplicationIdentifier` | `1` | `ProjectSettings.asset` L182 |
| `AndroidMinSdkVersion` / `AndroidTargetSdkVersion` | `32` / `34` | 同 L184–185（**要件を満たす。変更しない**） |
| `AndroidTargetArchitectures` | `2`（ARM64） | 同 L276（**変更しない**） |
| `scriptingBackend.Android` | `1`（IL2CPP） | 同 L279 付近（**変更しない**） |
| `androidUseCustomKeystore` | `0` | 同 L292（§5 で `1` にする） |

### 1.2 変更後（確定値）

| 項目 | 変更後 | 理由 |
|---|---|---|
| Android `applicationId` | **`com.mrocks.app`** | ユーザー決定（`findings` §1）。テンプレート ID のままだと審査で「独自性が無い」と見られ、`persistentDataPath` も共有される |
| `companyName` | **`Mrocks`** | `DefaultCompany` はテンプレート既定。**大文字小文字は `Mrocks`**（`Application.companyName` は macOS / Windows の保存パスに使われる。Android の保存パスは `applicationId` のみ） |
| `bundleVersion` | **`1.0.0`** | 初回公開版。`0.1.0` は MVP の内部版番号 |
| `AndroidBundleVersionCode` | **`1`（据え置き）** | 初回アップロードなので `1` でよい。**2 回目以降は必ず増やす**（§7 の C-03） |
| `productName` | `MROCKS`（据え置き） | ストア表示名は Dashboard 側で別に設定する（最大 30 文字）。`productName` は APK のラベル |

### 1.3 変更先が 2 か所ある（重要）

Unity 6 の **ビルドプロファイルは `PlayerSettings` の複製を YAML で保持する**（実測: `Assets/Settings/Build Profiles/Meta Quest.asset` L94–1023 に `m_PlayerSettingsYaml` があり、`bundleVersion` / `applicationIdentifier` / `m_BuildTargetPlatformIcons` を含む）。

| 案 | 内容 | 判定 |
|---|---|---|
| **A（採用）** | **ビルドプロファイルをアクティブにした状態で Editor API 経由で設定する**（`PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.mrocks.app")` / `PlayerSettings.companyName` / `PlayerSettings.bundleVersion`）。`unity command` の `settings.player set` 相当、または Editor メニュー 1 つ | **採用。** `ProjectSettings.asset` と プロファイルの両方へ一貫して書かれる。**手で YAML を編集しない** |
| B | `ProjectSettings.asset` と `Meta Quest.asset` の YAML を手で書き換える | 却下。プロファイル側は `'| '` 前置きの複製 YAML で、行番号がずれると**プロファイルが読めなくなる**。壊れるとビルドが通らなくなる |
| C | プロファイルを削除して `ProjectSettings` だけにする | 却下。`--profile-name "Meta Quest"` が `AGENTS.md` の標準手順であり、`m_BuildType: 2` 等の設定が失われる |

**完了条件（実装）:** `unity command build get_settings --profile-name "Meta Quest"` の出力で `applicationId` が `com.mrocks.app`、`bundleVersion` が `1.0.0`、`versionCode` が `1` になっていること。**両ファイルを `grep` して旧値（`com.UnityTechnologies` / `DefaultCompany` / `0.1.0`）が 0 件**であること。

> **実装時に判明（重要 / 案 A の手順不足）:** `settings.player set` と `script eval` は
> **メモリ上では成功するが、`ProjectSettings.asset` と `Meta Quest.asset` へ書き出されない**
> （`applied: true` なのに `git status` はクリーン、mtime も不変。`Save Project` でも反映されない）。
> 原因は **ビルドプロファイルがアクティブ**なこと。`PlayerSettings` の書き込み先は
> プロファイル側の `m_PlayerSettingsYaml` に切り替わっており、グローバル
> `ProjectSettings.asset` は `BuildProfile.GetGlobalPlayerSettings()` が返す別シリアライズオブジェクトになる。
> **どちらも既定では dirty にならない。**
>
> **実装した手順（YAML の手編集はしていない）:** 設定コマンドの後に Editor API で
> ① プロファイル: `BuildProfile.SerializePlayerSettings()`（internal のため reflection）→ `SetDirty` → `SaveAssetIfDirty`
> ② グローバル: `GetGlobalPlayerSettings()` → `SetDirty` → `SaveAssetIfDirty`
> を行う。結果の差分は **`ProjectSettings.asset` 3 行 + `Meta Quest.asset` 3 行の計 6 行のみ**（意図した値だけ）。

### 1.4 `applicationId` 変更の副作用（データ移行）

| 影響 | 内容 |
|---|---|
| `Application.persistentDataPath` | **変わる**（`/storage/emulated/0/Android/data/<applicationId>/files`）。既存インストールの `MROCKS/worlds/*.json` は**新規インストール扱い**になる（`findings` §3 の注意書き） |
| `PlayerPrefs`（`05` §4.2 の言語設定） | **変わる**。選択言語が消えて端末言語追従へ戻る（破綻しない） |
| 判断 | **移行措置は作らない。** ストア公開前で開発機の既存データしか無いため（ユーザー決定済み・`findings` §3） |

---

## 2. Android アイコン

### 2.1 現状（実測）

`ProjectSettings.asset` L403–434。Android の **6 スロットすべて `m_Textures: []`**（未設定）。

| # | `m_Width` × `m_Height` | `m_Kind` | `m_SubKind` |
|---|---|---|---|
| 1 | 432 × 432 | 2 | （空） |
| 2 | 324 × 324 | 2 | （空） |
| 3 | 216 × 216 | 2 | （空） |
| 4 | 162 × 162 | 2 | （空） |
| 5 | 108 × 108 | 2 | （空） |
| 6 | 81 × 81 | 2 | （空） |

> **確定（実装時に `script eval` で実測）:** `m_Kind: 2` は **`AndroidPlatformIconKind.Adaptive`**。
> `PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, AndroidPlatformIconKind.Adaptive)` が返すのは
> **6 スロット**で、サイズは `432 / 324 / 216 / 162 / 108 / 81` と `ProjectSettings.asset` の 6 件に完全一致する。
> `Legacy` / `Round` は **obsolete 属性付き**（「Use Adaptive instead」）。
> **スロット数はコードへ焼き込まない**方針は維持する（API から読む。§2.3）。

### 2.2 用意する画像

| 用途 | サイズ | 形式 | パス |
|---|---|---|---|
| **元画像（ストア提出用 兼 派生元）** | **1024 × 1024** | PNG（RGBA） | `MROCKS/Assets/Mrocks/Art/AppIcon/MrocksIcon_1024.png` |
| Android 6 サイズ（派生） | 432 / 324 / 216 / 162 / 108 / 81 | PNG | `MROCKS/Assets/Mrocks/Art/AppIcon/Android/MrocksIcon_{size}.png` |

- ストア要件: **1024×1024 の PNG / JPEG。角丸はストア側が付ける**（`findings` §2.4）。**角丸を焼き込まない。**
- 1024 の画像は**アプリにも含める**（提出物と派生元を 1 つに保つ。ビルドサイズへの影響は約 1MB 未満）。

### 2.3 生成と割り当ての方式

| 案 | 内容 | 判定 |
|---|---|---|
| **A（採用）: `sips` で生成 + Editor スクリプトで割り当て** | ① 1024 から `sips -z N N` で 6 枚生成（macOS 標準。`findings` §6-6 のとおり ImageMagick は無い） ② Editor メニューが**生成済み PNG を `Texture2D` として読み、`PlayerSettings.SetPlatformIcons` で割り当てるだけ** | **採用。** 画質は `sips`（Lanczos）に任せ、スクリプトは「読み込んで割り当てる」だけなので**画像処理コードを書かない**。壊れたときの切り分けが容易 |
| B | Editor スクリプトが `Graphics.Blit` + `ReadPixels` で縮小まで行う | 却下。バイリニア縮小になりアイコンの品質が落ちる。`RenderTexture` の後始末（`Release`）を忘れるとリークする。得るものが無い |
| C | ユーザーが 6 サイズを手で書き出す | 却下（単独では）。ただし**元の 1024 アートはユーザー用意**（§2.5） |

**生成コマンド（`docs` に残す手順。`MROCKS/` で実行）:**

```
cd MROCKS/Assets/Mrocks/Art/AppIcon
for s in 432 324 216 162 108 81; do
  sips -z $s $s MrocksIcon_1024.png --out Android/MrocksIcon_$s.png
done
```

### 2.4 割り当てスクリプト（設計）

| 項目 | 内容 |
|---|---|
| 型 | `Mrocks.Editor.Art.AndroidIconApplier`（static） |
| パス | **`MROCKS/Assets/Mrocks/Editor/Art/AndroidIconApplier.cs`** |
| asmdef | `MROCKS.Editor`（既存。`includePlatforms: ["Editor"]`。実測: `Assets/Mrocks/Editor/MROCKS.Editor.asmdef` L9） |
| 依存追加 | **なし**（`UnityEditor` / `UnityEditor.Android` / `UnityEngine` のみ。`MROCKS.Core` / `MROCKS.App` を参照しない） |
| メニュー | `MROCKS/Art/Android アイコンを割り当てる` |
| 入力 | `Assets/Mrocks/Art/AppIcon/Android/MrocksIcon_{size}.png` |

```csharp
namespace Mrocks.Editor.Art
{
    /// <summary>Android のランチャーアイコンを 1024 の派生 PNG から割り当てる。設計 06 §2.4。</summary>
    public static class AndroidIconApplier
    {
        /// <summary>派生元の 1024 PNG。存在しなければ何もせず false。</summary>
        public const string SourceIconPath = "Assets/Mrocks/Art/AppIcon/MrocksIcon_1024.png";

        /// <summary>派生 PNG のディレクトリ。</summary>
        public const string DerivedDirectory = "Assets/Mrocks/Art/AppIcon/Android";

        /// <summary>割り当てを実行する。<b>失敗しても例外を投げず理由を返す</b>（Editor メニュー用）。</summary>
        /// <param name="kind">割り当てる種別。既定は <c>AndroidPlatformIconKind.Adaptive</c>。</param>
        /// <returns>割り当てたスロット数。0 なら失敗（理由は <paramref name="error"/>）。</returns>
        /// <remarks>
        /// <b>引数の型は <see cref="UnityEditor.PlatformIconKind"/>（実装で修正）。</b>
        /// <c>AndroidPlatformIconKind</c> は enum ではなく「<c>PlatformIconKind</c> を返す静的フィールドを持つクラス」で、
        /// 引数型にできない（実測: コンパイルエラー）。呼び出し側は <c>AndroidPlatformIconKind.Adaptive</c> を
        /// そのまま渡せるので、使う側の書き味は設計どおり。
        /// </remarks>
        public static int Apply(UnityEditor.PlatformIconKind kind, out string error);

        /// <summary>1024 が存在するか（メニューの Validate 用）。</summary>
        public static bool HasSourceIcon();
    }
}
```

**アルゴリズム（`Apply`）:**

1. `PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind)` で**スロット配列を取得**（長さはハードコードしない）。
2. 各スロット `icons[i]` の `width` を読み、`{DerivedDirectory}/MrocksIcon_{width}.png` を `AssetDatabase.LoadAssetAtPath<Texture2D>` で読む。
3. `icons[i].SetTextures(new[] { texture })`（`Adaptive` で 2 層要求される場合は同じ画像を 2 枚入れる。**層数はスロットが持つ値に従う** — `PlatformIcon` の層数プロパティを読む）。
4. `PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kind, icons)`。
5. `AssetDatabase.SaveAssets()`。

> **`PlayerSettings.SetIcons` を使わない理由:** Unity 6 のドキュメントに「On Android, `SetIcons` affects only Legacy launcher icons ... For Adaptive or Round icons, use `GetPlatformIcons` and `SetPlatformIcons`」と明記されている（https://docs.unity3d.com/6000.0/Documentation/ScriptReference/PlayerSettings.SetPlatformIcons.html）。
> `m_Kind: 2` の 6 スロットを `SetIcons` で埋められる保証が無いため、**`Get`/`SetPlatformIcons` の対で行う。**

### 2.5 元アートは誰が用意するか

| 選択肢 | 判定 |
|---|---|
| **ユーザーが 1024×1024 PNG を 1 枚用意する（採用）** | **採用。** MROCKS のロゴはブランド判断（色・モチーフ）であり、設計セッションで生成すべきでない。**`findings` §2.4 の「Exact Title Match」**（アセットにアプリ名を入れる）の判断もユーザー側 |
| 設計が `generate_image` で仮アイコンを作る | 却下（仮置きは審査に出せない。仮で進めると「差し替え忘れ」が起きる） |
| テンプレート既定アイコンのまま | 却下（`findings` §3 R3「審査で目立つ」） |

**設計が確定させるのは「置き場所・サイズ・形式・派生手順・割り当てスクリプト」まで。** 画像そのものは実装フェーズでユーザーが用意する（§7 の C-10）。

---

## 3. 権限 3 件の用途（審査向けの説明）

`Assets/Plugins/Android/AndroidManifest.xml` L22–24 に 3 件（**SDK が生成・管理。手で書き換えない**）。

> **実測（2026-12-02・APK を `aapt2` で確認）:** 最終 APK の権限は **10 件**ある。
> manifest 直書きの 3 件に加え、`VIBRATE` / `INTERNET` / `ACCESS_NETWORK_STATE` /
> `RECORD_AUDIO` / `MODIFY_AUDIO_SETTINGS` / `BLUETOOTH` / `DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION` が
> **ビルド時に注入**される（`findings` §10 に注入元を特定）。
>
> **MROCKS は音声・録音・Bluetooth・通信を一切使わない。** したがって
> `RECORD_AUDIO` / `MODIFY_AUDIO_SETTINGS` / `BLUETOOTH` は**未使用権限**であり、
> `VRC.Quest.Security.2`（最小権限）と `permissions-review-required`（用途説明を要求）の両面でリスク。
> **削除する**（ユーザー決定 2026-12-02）。手段は Meta 公式の Manifest override（`tools:node="remove"`）。

| 権限 | 用途（和文） | Purpose (English, for the review form) | 削除可否 |
|---|---|---|---|
| `com.oculus.permission.HAND_TRACKING` | 素手での操作（ピンチ・レイ）に使う。`wants.md`「コントローラーとハンドインタラクションどちらにも対応」 | Used to let the wearer place blocks with bare hands (pinch to select, hand ray to aim). Controllers remain fully supported, so hand tracking can be denied without losing core functionality. | **不可** |
| `com.oculus.permission.USE_SCENE` | 深度マップ（Depth API）を受け取り、**現実の手でブロックを遮蔽**するために使う。`findings` §26 のとおり実行時要求している（`ScenePermissionGate`） | Used to receive the environment depth map so that real hands and objects correctly occlude virtual blocks. Without it the app still runs, but occlusion is disabled. | **不可**（切ると `EnvironmentDepthManager.IsSupported` が false になる。`00-index.md` §4 IW3） |
| `com.oculus.permission.USE_ANCHOR_API` | MRUK が **Scene Anchor** から部屋・床を取得するために SDK が自動付与する（`sceneSupport: 2`。`findings` §3 R6） | Used to read Scene Anchors so the app can align its block grid to the real floor. | **不可** |

**運用（重要）:** 監査は**マージ後の APK** を `aapt dump permissions` で見る（`findings` §2.3）。
manifest 直読みでは不十分なので、**ビルド後に必ず APK で確認する**（§7 の C-06）。

- `AndroidManifest.xml` を**手で編集しない**（`AGENTS.md` の規約）。権限を減らしたい場合は `Project Setup Tool` の設定（`Scene Support` / `Hand Tracking`）を変え、**SDK に再生成させる**。
- `com.oculus.supportedDevices` は `quest2|questpro|quest3|quest3s|vrglasses`（実測: L16）。**Quest 3 のみに絞るかは未決定**（§9 K2）。

---

### 3.1 未使用権限の除去（実装・2026-12-02 決定）

**削除する 3 件**（MROCKS のコードから参照 0 件）:

| 権限 | 注入元 | なぜ不要か |
|---|---|---|
| `android.permission.RECORD_AUDIO` | Unity が `Microphone` クラス参照を検出して自動付与（パッケージ側コードが参照） | MROCKS は録音しない。`permissions-review-required` で用途説明を要求される |
| `android.permission.MODIFY_AUDIO_SETTINGS` | 同上（`Microphone` 使用時の連鎖） | 同ガイドに「アプリ内音量ならこの権限は不要」と明記 |
| `android.permission.BLUETOOTH` | 同上。**Unity の `ModifyAndroidManifestMeta` は「Meta 認定に落ちるので削除する」処理を持つが、`XR_MGMT_4_4_0_OR_NEWER` の新経路に移植されておらず効いていない**（`com.unity.xr.management` 4.7.0 のため新経路） | MROCKS は Bluetooth を使わない |

**手段**（`resources/permissions-remove` の Unity / Option B）: `AndroidManifest.xml` に
`<uses-permission android:name="..." tools:node="remove" />` を追記する。`xmlns:tools` は既に宣言済み。

**残すもの:** `INTERNET` / `ACCESS_NETWORK_STATE`（MRUK / OpenXR ランタイムへの影響が未検証）/
`VIBRATE`（`com.unity.dt.app-ui` が追加）/ Oculus 3 件（用途あり）/ `DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION`（AndroidX 内部）。

**検証:** ビルド後に `aapt2 dump permissions` で 3 件が 0 件になったことを確認する（推測で終わらせない）。

---

## 4. ストア提出チェックリスト（設計）

**判定は「アプリ内で完結するか / リポジトリの外の成果物か」で分ける。** 担当列は `実装`（コード・設定を変更する）/ `ユーザー`（Dashboard・実機・法務）。

### 4.1 アプリ / ビルド設定（担当: 実装）

| ID | 項目 | 判定条件（完了の定義） | 現状（設計時点） | 担当 | 根拠 URL / 出所 |
|---|---|---|---|---|---|
| C-01 | `applicationId` = `com.mrocks.app` | `build get_settings` の出力 + `grep` で旧値 0 件 | **未**（テンプレート値） | 実装 | `findings` §3 R1（内部実測。`ProjectSettings.asset` L173） |
| C-02 | `companyName` = `Mrocks` | 同上 | **未**（`DefaultCompany`） | 実装 | `findings` §3 R4（`ProjectSettings.asset` L15） |
| C-03 | `bundleVersion` = `1.0.0` / `AndroidBundleVersionCode` = `1` | `build get_settings` | **未**（`0.1.0`） | 実装 | `findings` §3 R5（`ProjectSettings.asset` L152 / L183） |
| C-04 | Android アイコン 6 スロットが設定済み | `ProjectSettings.asset` の Android 6 スロットで `m_Textures` が空でない | **未**（6 件すべて空） | 実装 | `findings` §3 R3 / 本書 §2.1（`ProjectSettings.asset` L403–434） |
| C-05 | ストア用 1024×1024 PNG が存在 | `MROCKS/Assets/Mrocks/Art/AppIcon/MrocksIcon_1024.png` が 1024×1024 | **未**（アセット無し） | 実装 | https://developers.meta.com/vr/resources/asset-guidelines |
| C-06 | マージ後 APK の権限が**すべて用途を説明できる** | `aapt2 dump permissions` の各権限に用途を説明できる。**未使用の `RECORD_AUDIO` / `MODIFY_AUDIO_SETTINGS` / `BLUETOOTH` が 0 件** | **実測 10 件 → 未使用 3 件を削除**（`findings` §10） | 実装 | https://developers.meta.com/vr/resources/vrc-quest-security-2 / https://developers.meta.com/vr/resources/permissions-review-required |
| C-07 | リリース署名（v2） | `apksigner verify --verbose` が `Verified using v2 scheme: true`、かつ**デバッグ証明書でない** | **未**（`AndroidKeystoreName` 空） | ユーザー + 実装（§5） | https://developers.meta.com/vr/resources/publish-mobile-app-signing |
| C-08 | `minSdk 29–34` / `targetSdk 34` / `installLocation auto` / `ARM64` / `IL2CPP` | `build get_settings` | **済**（32 / 34 / 0 / 2 / 1） | 実装 | https://developers.meta.com/vr/resources/publish-mobile-manifest |
| C-09 | `android.hardware.vr.headtracking` を `required="true" version="1"` で宣言 | manifest | **済**（L19） | 実装 | 同上 |
| C-10 | 1024 元アートの提供 | ファイルが存在する | **未**（ユーザー用意） | ユーザー | 本書 §2.5 |
| C-11 | 既定言語が端末言語・未対応は英語 | `05-localization.md` の T-9〜T-14 が通る | **未**（`05` の実装待ち） | 実装 | https://developers.meta.com/vr/resources/vrc-quest-functional-13 |
| C-12 | 英語 / 日本語の全パネルで文字切れ・はみ出しが無い | 目視 + スクリーンショット（Editor / Simulator） | **未**（`05` の実装待ち） | 実装 | https://developers.meta.com/vr/resources/testing-localization |
| C-13 | Supported Languages の一覧が実際の対応言語（ja / en）と一致 | Dashboard 側の設定が `05` と一致 | **未**（Dashboard はユーザー） | ユーザー | https://developers.meta.com/vr/resources/testing-localization |

### 4.2 提出物（担当: ユーザー。設計は「必要なこと」を確定させるだけ）

| ID | 項目 | 要件 | 現状 | 担当 | 根拠 URL |
|---|---|---|---|---|---|
| S-01 | App name | 30 文字以内。**アセットのタイトルと完全一致** | **未**（`MROCKS` 6 文字で充足見込み） | ユーザー | https://developers.meta.com/vr/resources/asset-guidelines |
| S-02 | App icon（提出） | 1024×1024 PNG / JPEG。角丸はストア側 | **未**（C-05 と同じファイル） | ユーザー | 同上 |
| S-03 | Hero art（横） | 2560×1440。**タイトルを内側 80% の安全域へ** | **未** | ユーザー | 同上 |
| S-04 | Screenshot | 2560×1440 以上 3 枚。**実機で撮影**（Editor / モック不可） | **未**（実機が必要） | ユーザー | 同上 |
| S-05 | Short description | 150 文字以内 | **未** | ユーザー | 同上 |
| S-06 | Long description | 4000 文字以内。**ja / en の両方を用意**（Supported Languages と一致させる） | **未** | ユーザー | 同上 / https://developers.meta.com/vr/resources/testing-localization |
| S-07 | Privacy policy URL | **必須**（無料・アカウント不要でも） | **未**（リポジトリ外） | ユーザー | https://developers.meta.com/vr/resources/publish-submit/ |
| S-08 | Support URL または email | 必須 | **未**（リポジトリ外） | ユーザー | 同上 |
| S-09 | Category / Comfort rating / IARC 年齢区分 | Dashboard で設定。Comfortable = 静止 / テレポート | **未** | ユーザー | 同上 |
| S-10 | Release channel へのアップロード → 審査開始 | Dashboard のみ（`metavr store dist upload` はアップロードで、提出ではない） | **未** | ユーザー | https://developers.meta.com/vr/resources/publish-submit/ |

### 4.3 検証（担当: 実装 + ユーザー）

| ID | 項目 | 判定条件 | 現状 | 担当 | 根拠 |
|---|---|---|---|---|---|
| V-01 | ビルド成功 | `unity command build run --profile-name "Meta Quest" --confirm` が `Succeeded` | **未**（`05` の実装後に確認） | 実装 | `AGENTS.md`（`unity` CLI の項） |
| V-02 | ストア事前検証 | `metavr store submission validate`（APK が要る） | **未**（APK 未生成） | 実装 | https://developers.meta.com/vr/resources/publish-submit/ |
| V-03 | 性能（72/90Hz 維持・サーマル・起動 15 秒以内） | `metavr vrc-local perf-check` | **未**（実機） | ユーザー | https://developers.meta.com/vr/resources/publish-quest-req |
| V-04 | 署名検証 | `apksigner verify --verbose` | **未**（§5） | ユーザー + 実装 | https://developers.meta.com/vr/resources/publish-mobile-app-signing |

---

## 5. リリース署名（手順のみ。**秘匿情報はリポジトリに入れない**）

### 5.1 原則

| 原則 | 内容 |
|---|---|
| **keystore をコミットしない** | `*.keystore` / `*.jks` はリポジトリに入れない。`.gitignore` に対象を追加する（**実装担当が `.gitignore` を 1 行足す**） |
| **パスワードをコミットしない** | Unity は `ProjectSettings.asset` に `AndroidKeystorePass` / `AndroidKeyaliasPass` を持つが、**空のまま**（Unity は未設定だと環境変数 / CI シークレットから読む運用にする）。`AndroidKeystoreName` も**各自のローカル絶対パス**を入れるため、コミットすると他者の環境で壊れる |
| **証明書は永久固定** | 「All subsequent updates to your application must be signed with the same certificate file」（`findings` §2.4）。**失うと更新を出せない** |
| **v2 必須** | `apksigner verify --verbose` で `Verified using v2 scheme (APK Signature Scheme v2): true`（`findings` §2.4 / 署名要件） |

> **未確認（推測）:** `ProjectSettings.asset` に `AndroidKeystorePass` / `AndroidKeyaliasPass` のフィールドが現行のシリアライズに**存在しない**（実測: `grep "Pass"` は `ps4Passcode` と `metroCertificatePassword` のみ）。
> Unity 6 ではパスワードは `ProjectSettings.asset` に保存されず `EditorPrefs` / 環境変数 / CI から供給される。**実装担当はまず `ProjectSettings.asset` の `AndroidKeystoreName` 周辺（L279–292）を実測し、パスワードの供給経路を確定させる。**

### 5.2 手順（ユーザー作業）

1. **keystore を作る**（1 回だけ）。`keytool -genkeypair -v -keystore mrocks-release.keystore -alias mrocks -keyalg RSA -keysize 2048 -validity 10000`。
   - 出力先は**リポジトリの外**（例: `~/secrets/mrocks-release.keystore`）。
   - パスワードはパスワードマネージャへ。**チャット・Issue・コミットに書かない。**
2. **Unity に入れる**: `Edit > Project Settings > Player > Publishing Settings` で
   - `Use Existing Keystore` を ON（= `androidUseCustomKeystore: 1`）
   - `Keystore Path` = ローカルの絶対パス
   - `Project Keystore Password` / `Key Alias` / `Key Alias Password` を入力
3. **ビルドして検証**:
   - `apksigner verify --verbose MROCKS/mrocks.apk` → `Verified using v2 scheme: true`
   - **デバッグ署名でない**こと（`apksigner` の証明書が `CN=Android Debug` でない）
4. **設定をコミットしない**。`ProjectSettings.asset` の `AndroidKeystoreName` に**絶対パスが入った状態でコミットしない**（`git diff` を確認する）。

> **CI を作る場合（今回は対象外）:** `UNITY_ANDROID_KEYSTORE_PATH` / `UNITY_ANDROID_KEYSTORE_PASS` / `UNITY_ANDROID_KEYALIAS_NAME` / `UNITY_ANDROID_KEYALIAS_PASS` をシークレットから供給する。**本書では手順のみ。**

### 5.3 `.gitignore` に足す行（実装担当）

```
# 06 §5.1: リリース署名（秘匿情報）
*.keystore
*.jks
```

---

## 6. 無関係だが記録する（今回は触らない）

| # | 項目 | 実測 | 扱い |
|---|---|---|---|
| R8 | Unity スプラッシュ | `ProjectSettings.asset` の `m_ShowUnitySplashScreen: 1`、**ビルドプロファイルは `0`**（`Meta Quest.asset` L112） | **今回は触らない。** ただし `m_SplashScreenLogos: []`（Unity 既定ロゴ）で、**Personal ライセンスではスプラッシュの非表示が許されない**可能性がある。**未確認（推測）。** ライセンス区分はユーザー確認事項（§9 K1） |
| R9 | `PlayerPrefs` と `applicationId` | `05-localization.md` §4.2 の言語設定は `applicationId` に紐づく**（§1.4） | 設計済み（消えても端末言語へ戻るだけ） |
| R10 | `androidAppCategory: 3` / `useAndroidAppCategory: 1` | `ProjectSettings.asset` L286–287 | 変更しない（ストアのカテゴリは Dashboard 側） |
| R11 | `applicationIdentifier` の他プラットフォーム | `Standalone` / `iPhone` / `tvOS` が `com.Unity-Technologies.com.unity.template.urp-blank`（L174–176） | **Android のみ変更する。** visionOS / OpenXR 対応時にまとめて変更する |
| R12 | `Use Custom Main Manifest` など | すべて `0`（L361–368） | **変更しない。** `AndroidManifest.xml` を手で持たない方針（`AGENTS.md`）と一致 |

---

## 7. 進捗表（**実装担当が追記する**）

> 本節は実装フェーズで埋める。設計時点では空。**「済み」の根拠はコマンド出力かファイル行番号で書く。**

| ID | 項目 | 状態 | 根拠（コマンド出力 / 行番号） | 日付 |
|---|---|---|---|---|
| C-01 | | | | |
| C-02 | | | | |
| C-03 | | | | |
| C-04 | | | | |
| C-05 | | | | |
| C-06 | | | | |
| C-07 | | | | |
| C-10 | | | | |
| C-11 | | | | |
| C-12 | | | | |
| V-01 | | | | |
| V-02 | | | | |
| V-04 | | | | |

**判定の記法:** `済` / `未` / `保留（理由）` / `対象外（理由）`。

---

## 8. 実装順（依存順）

1. `ProjectSettings` の `applicationId` / `companyName` / `bundleVersion`（§1.3 案 A。**プロファイルも同時に更新される**）。
2. `.gitignore` に keystore 2 行（§5.3）。
3. 1024 元アートを置く（ユーザー。§2.5）→ `sips` で 6 枚生成（§2.3）。
4. `MROCKS/Assets/Mrocks/Editor/Art/AndroidIconApplier.cs` を追加し、メニューから割り当て（§2.4）。
5. `unity command build get_settings` / `settings.player get` で**再確認**（§1.3 の完了条件）。
6. ビルド（`Succeeded`）→ `aapt dump permissions` / `apksigner verify`（§3・§5）。
7. `05-localization.md` の実装（言語設定）。C-11 / C-12 はその後。
8. 本節 §7 の進捗表を埋める。`docs/manual.md` は別途更新（実装フェーズ）。

---

## 9. 課題・申し送り

| # | 課題 | 影響 | 扱い |
|---|---|---|---|
| K1 | **Unity のライセンス区分**（Personal / Plus / Pro）が不明。Personal だとスプラッシュの非表示が許されず、ビルドプロファイルの `m_ShowUnitySplashScreen: 0` が効かない可能性 | 審査で「Unity ロゴが出ていない」と差し戻される可能性 | **未確認（推測）。** ユーザー確認事項。§6 R8 |
| K2 | `com.oculus.supportedDevices` に `quest2` / `questpro` / `vrglasses` が入っている（manifest L16） | Quest 3 以外の端末へ配信され得る | **未決定。** Quest 3 のみに絞るなら `Project Setup Tool` の対象デバイス設定を変える（manifest は手で触らない）。MVP は Quest 3 で検証済みのため、**絞ることを推奨**するが、ユーザー判断 |
| K3 | `m_Kind: 2` の 6 スロットがどの `PlatformIconKind` か | アイコンが割り当たらない / 余計なスロットが空く | **未確認（推測: Adaptive）。** §2.4 のとおり**スロット数をハードコードせず API から読む**ので、どちらでも動く |
| K4 | `sips` は macOS 専用 | CI / 他 OS でアイコンを再生成できない | 生成は**一度きりの作業**なので許容。CI で必要になったら Editor スクリプト化（§2.3 案 B）を再検討 |
| K5 | `AndroidKeystorePass` の供給経路が Unity 6 のシリアライズに無い（§5.1 の注記） | 署名設定の手順が環境依存 | **未確認（推測）。** 実装担当が `ProjectSettings.asset` L279–292 周辺を実測して確定させる |
| K6 | プライバシーポリシー / サポート URL / 実機スクリーンショット 3 枚 / Hero art / 説明文（ja・en） | 提出できない | **ユーザー作業**（§4.2）。アプリ外の成果物のため設計対象外 |
| K7 | `playerPrefsMaxSize: 32768` と `05` の言語設定 | 言語設定は 3 バイトなので無関係 | 記録のみ |
| K8 | `docs/00-index.md` §5.2 E2 が「`applicationId` は MVP では変更しない」と書いている | 本設計で変更するため記述が古くなる | **未編集**（既存設計書の本文を改変しない指示）。実装フェーズで E2 を「解決済み（`com.mrocks.app` へ変更）」に更新する |

---

## 7. 進捗表（実測で記入 / 2026-12-02）

> 根拠は「コマンド出力」または「ファイル行番号」。**推測で「済」にしない。**
> 判定: `済` / `未` / `保留（理由）` / `対象外（理由）`

### 7.1 アプリ / ビルド設定

| ID | 項目 | 状態 | 根拠 | 日付 |
|---|---|---|---|---|
| C-01 | `applicationId` = `com.mrocks.app` | **済** | `PlayerSettings.GetApplicationIdentifier` の戻り値 + `aapt2 dump badging` の `package: name='com.mrocks.app'` | 2026-12-02 |
| C-02 | `companyName` = `Mrocks` | **済** | `settings.player get` → `"company-name":"Mrocks"` | 2026-12-02 |
| C-03 | `bundleVersion` = `1.0.0` / versionCode `1` | **済** | 同 `"bundle-version":"1.0.0"` / `aapt2 badging` の `versionCode='1' versionName='1.0.0'` | 2026-12-02 |
| C-04 | Android アイコン 6 スロット設定済み | **未** | 原画 `MrocksIcon_1024.png` が未提供。**スクリプトは実測で 6 スロット×2 層に割り当て成功済み**（一時ファイルで往復確認 → 復元） | 2026-12-02 |
| C-05 | ストア用 1024×1024 PNG | **未** | 同上（ユーザー用意） | 2026-12-02 |
| C-06 | 権限がすべて用途説明可能・未使用が 0 件 | **済** | `aapt2 dump permissions` → **8 行**（`VIBRATE` / Oculus 3 / `INTERNET` / `ACCESS_NETWORK_STATE` / `DYNAMIC_RECEIVER...`）。`RECORD_AUDIO` / `MODIFY_AUDIO_SETTINGS` / `BLUETOOTH` は **0 件** | 2026-12-02 |
| C-07 | リリース署名（v2・デバッグ証明書でない） | **未** | `aapt2`/`apksigner` は `v2 scheme: true` だが証明書が **`CN=Android Debug`**。`androidUseCustomKeystore: 0`（`ProjectSettings.asset` L292）。keystore はユーザー作業 | 2026-12-02 |
| C-08 | `minSdk 29–34` / `targetSdk 34` / `installLocation auto` / ARM64 / IL2CPP | **済** | `aapt2 badging` の `minSdkVersion:'32' targetSdkVersion:'34' install-location:'auto'` / `script eval` の `arch=ARM64` | 2026-12-02 |
| C-09 | `android.hardware.vr.headtracking` を `required="true" version="1"` | **済** | `MROCKS/Assets/Plugins/Android/AndroidManifest.xml` L19 | 2026-12-02 |
| C-10 | 1024 元アートの提供 | **未** | ユーザー作業 | 2026-12-02 |
| C-11 | 既定言語が端末言語・未対応は英語 | **済** | `UiLanguageServiceTests` 5 件 + `LanguageResolverTests` 21 件が通過（EditMode 830/830） | 2026-12-02 |
| C-12 | 日英の全パネルで文字切れ・はみ出しが無い | **保留（目視未実施）** | `LocalizedPanelTests` で**構造**（`Text` 数・子要素数が増えない）は固定したが、実機/Simulator の**目視**は未実施。設計 `05` §12 K2 | 2026-12-02 |
| C-13 | Dashboard の Supported Languages が ja / en と一致 | **未** | Dashboard はユーザー作業 | 2026-12-02 |

### 7.2 提出物（ユーザー作業）

| ID | 項目 | 状態 | 備考 | 日付 |
|---|---|---|---|---|
| S-01 | App name（30 文字以内・アセットと一致） | **未** | `MROCKS`（6 文字）で充足見込み | — |
| S-02 | App icon（1024×1024） | **未** | C-05 と同じファイル | — |
| S-03 | Hero art（2560×1440・タイトルは内側 80%） | **未** | — | — |
| S-04 | Screenshot（2560×1440 以上 3 枚・実機撮影） | **未** | 実機が必要 | — |
| S-05 | Short description（150 文字以内） | **未** | — | — |
| S-06 | Long description（4000 文字以内・ja / en 両方） | **未** | — | — |
| S-07 | Privacy policy URL | **未** | 必須（無料でも） | — |
| S-08 | Support URL または email | **未** | 必須 | — |
| S-09 | Category / Comfort rating / IARC | **未** | — | — |
| S-10 | Release channel へアップロード → 審査開始 | **未** | Dashboard のみ | — |

### 7.3 検証

| ID | 項目 | 状態 | 根拠 | 日付 |
|---|---|---|---|---|
| V-01 | ビルド成功 | **済** | `build_4680399d864c` → `completed` / `Succeeded` / errors 0 | 2026-12-02 |
| V-02 | `metavr store submission validate` | **未** | APK はあるが署名が Debug。keystore 設定後に実行 | 2026-12-02 |
| V-03 | 性能（72/90Hz・サーマル・起動 15 秒） | **未** | 実機（`metavr vrc-local perf-check`） | — |
| V-04 | 署名検証（`apksigner verify --verbose`） | **未** | v2 は true だが証明書が Debug。C-07 と同じ | 2026-12-02 |

### 7.4 ビルド時警告（想定内）

```
Unity is trying to add element uses-permission#android.permission.RECORD_AUDIO
  but it is already declared by the user in Assets/Plugins/Android/AndroidManifest.xml.
```
`MODIFY_AUDIO_SETTINGS` / `BLUETOOTH` も同文。**Unity が SDK 由来で足そうとしたが
ユーザー宣言（`tools:node="remove"`）が優先された**という診断で、
APK 側で 0 件になったことの裏付け。**対処不要。**
