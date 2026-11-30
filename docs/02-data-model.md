# 02 — データモデル / 保存形式 / グリッド座標系

> **本書の状態:** Phase 8（設計書同期）で実装に合わせて更新済み。**Phase 10〜15（2026-11-30）の変更を反映済み。**
> 設計時の想定と実装が違う箇所は
> **「設計時の想定 → 実装 → 理由」** を `> **逸脱:**` として明記する。実装の実体は `MROCKS/Assets/Mrocks/Runtime/Core/`。

---

## 1. データモデル（C# 型定義）

すべて `MROCKS.Core`（`Assets/Mrocks/Runtime/Core/`）に置く。`UnityEngine` の math 型（`Vector3`）は使うが、ISDK・Meta SDK・uGUI は参照しない。

### 1.1 数値仕様（唯一の正典）

```csharp
namespace Mrocks.Core.Spec
{
    /// wants.md の数値仕様。UI・保存・スナップ計算は必ずここを参照する。
    /// ここ以外に 0.5f や 6 や 9 をハードコードしてはならない。
    public static class BlockSpec
    {
        /// 1 セルの辺長（m）。0.5m 刻みの「刻み」そのもの。
        public const float CellSizeMeters = 0.5f;

        /// 1 辺あたりの最小セル数（0.5m）。
        public const int MinCellsPerAxis = 1;

        /// 1 辺あたりの最大セル数（3.0m）。
        public const int MaxCellsPerAxis = 6;

        /// 選べる色の数（Green..Black）。BlockColorId と一致すること。
        public const int ColorCount = 9;

        /// 透明度の下限・上限（%）。
        public const int MinAlphaPercent = 0;
        public const int MaxAlphaPercent = 100;

        /// 1 ワールドに保存できるブロック数の上限（20000）。
        /// 読込時の構造検証と WorldSession.TryAddBlock の両方で使う。
        public const int MaxBlocksPerWorld = 20000;

        /// セル数を物理長(m)へ。
        public static float CellsToMeters(int cells) => cells * CellSizeMeters;

        /// 物理長(m)が仕様内か。
        public static bool IsValidEdgeMeters(float meters)
            => meters >= MinCellsPerAxis * CellSizeMeters
            && meters <= MaxCellsPerAxis * CellSizeMeters;
    }

    public static class GridSpec
    {
        /// <summary>ブロックを置ける最小単位（= スナップ・保存の刻み）。0.5m。</summary>
        public const float CellSizeMeters = BlockSpec.CellSizeMeters;

        /// <summary>
        /// グリッド<b>線</b>の間隔（m）。0.25m。CellSizeMeters の半分。
        /// <b>配置単位ではない。</b>
        /// </summary>
        public const float DisplayLineStepMeters = 0.25f;

        /// <summary>
        /// グリッド線の表示範囲（原点基準）。X/Z は ±10.0m = ±40 ステップ（0.25m 刻み）。
        /// </summary>
        /// <remarks>
        /// <b>旧仕様は ±5.0m（20 ステップ）。</b>実機ログでユーザーが原点から 65m 離れた地点を指して配置しており、
        /// ±5m では「狭い」と感じたため ±10.0m へ広げた（findings.md §23）。
        /// <b>範囲はここ 1 か所だけで定義する</b>（本数は GridLineSpec が算出する）。
        /// </remarks>
        public const int DisplayHalfStepsX = 40;   // ±10.0m
        public const int DisplayHalfStepsZ = 40;   // ±10.0m

        /// <summary>
        /// 高さ方向の表示範囲（0..6 セル = 0..3.0m）。
        /// <b>縦面廃止により現在未使用。</b>この値を使う描画は無い（将来の参照用に残す）。
        /// </summary>
        public const int DisplayCellsY = 6;        // 0..3.0m（線は 7 本）

        /// <summary>板ポリゴンで描くときの<b>補助線</b>の幅（m）。2.5mm。</summary>
        public const float DisplayLineWidthMeters = 0.0025f;

        /// <summary>板ポリゴンで描くときの<b>主線</b>（0.5m の倍数）の幅（m）。6mm。</summary>
        public const float DisplayMajorLineWidthMeters = 0.006f;

        /// <summary>板ポリゴンを床から浮かせる高さ（m）。1mm（Z ファイティング回避）。</summary>
        public const float DisplayLineLiftMeters = 0.001f;

        /// <summary>永続化フォーマットのセルサイズ。仕様変更の検出に使う。</summary>
        public const int CellSizeMillimeters = 500;

        /// <summary>
        /// セル境界ちょうどの値を救う許容値（セル単位）。GridSnapper と GridRebase が共有する。
        /// ★設計から追加。§2.2.1
        /// </summary>
        public const float SnapEpsilonCells = 1e-4f;   // 1e-4 セル = 0.05mm
    }
}
```

`MaxBlocksPerWorld` も `BlockSpec` に集約する（実装）。`GridSpec.SnapEpsilonCells` の導入理由は §2.2.1。

**`CellSizeMeters` と `DisplayLineStepMeters` を混同しないこと。** 前者は「ブロックの置き場所」の刻み（0.5m）、
後者は「目安の線」の間隔（0.25m）。混同すると 0.25m のブロックを作ってしまう（`GridSpec` の XML doc に明記）。

**`DisplayHalfSteps*` という名前にした理由（旧仕様の識別子）:** 旧名 `DisplayHalfCells` は「セル（0.5m）基準の個数」と紛らわしかった。
ステップは `DisplayLineStepMeters`（0.25m）の個数。**旧名の識別子は残していない。**

### 1.2 値型

```csharp
namespace Mrocks.Core.Model
{
    using System;

    /// 直方体の辺の指定。インデックスではなく物理長で持つ（UI の選択肢と 1:1）。
    public enum BlockEdgeMeters
    {
        M05 = 0,   // 0.5m  (1 セル)
        M10 = 1,   // 1.0m  (2 セル)
        M15 = 2,   // 1.5m  (3 セル)
        M20 = 3,   // 2.0m  (4 セル)
        M25 = 4,   // 2.5m  (5 セル)
        M30 = 5    // 3.0m  (6 セル)
    }

    /// 9 色。順序は UI の並び順でもある。
    public enum BlockColorId
    {
        Green = 0,
        Red = 1,
        Blue = 2,
        Yellow = 3,
        Orange = 4,
        Pink = 5,
        Cyan = 6,
        White = 7,
        Black = 8
    }

    /// 3 次元の整数。セル座標とセル数サイズの両方に使う。
    [Serializable]
    public struct Int3 : IEquatable<Int3>
    {
        public int X;
        public int Y;
        public int Z;

        public Int3(int x, int y, int z) { X = x; Y = y; Z = z; }

        public static readonly Int3 Zero = new Int3(0, 0, 0);

        public bool Equals(Int3 other) => X == other.X && Y == other.Y && Z == other.Z;
        public override bool Equals(object obj) => obj is Int3 other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(X, Y, Z);
        public override string ToString() => $"({X},{Y},{Z})";
    }
}
```

### 1.3 ブロックとワールド

```csharp
namespace Mrocks.Core.Model
{
    using System;
    using System.Collections.Generic;

    /// 1 個の直方体。
    /// 位置は「最小コーナーのセル座標」、サイズは「セル数」で持つ（§5 参照）。
    [Serializable]
    public sealed class BlockData
    {
        /// 最小コーナーのセル座標。床面に接する面が基準（§2.1）。Y = 0 が床。
        public Int3 Cell = Int3.Zero;

        /// 各軸のセル数。1..6（0.5m..3.0m）。物理長 = セル数 * 0.5m。
        public Int3 SizeCells = new Int3(1, 1, 1);

        public BlockColorId Color = BlockColorId.Green;

        /// 透明度 0..100（%）。0 = 完全透明、100 = 不透明。
        public int AlphaPercent = 100;

        public BlockData();
        public BlockData(Int3 cell, Int3 sizeCells, BlockColorId color, int alphaPercent);

        // ---- 派生値（保存しない） ----

        public bool IsValid();                              // D4/D5/D6/D8 を 1 か所に集約
        public float Alpha01 => AlphaPercent / 100f;

        /// 最小コーナーとサイズの両方が一致するか（§4 の重複判定）。
        public bool HasSameBounds(BlockData other);

        /// ★設計から追加: 呼び出し元との参照共有を断つ深いコピー。
        public BlockData Clone();

        public override string ToString();
    }

    /// 1 つのワールド（= 1 つの JSON ファイル）。
    /// 座標系は GridFrame に従う。ブロックのセル座標は Frame 相対。
    [Serializable]
    public sealed class WorldData
    {
        /// ファイル名にもなる一意 ID。`w-yyyyMMdd-HHmmss` 形式（§3.2）。
        public string Id = string.Empty;

        /// 一覧表示名。MVP では作成時に `World N` を割り当てる。
        public string DisplayName = string.Empty;

        /// このワールドの座標系。
        public Grid.GridFrame Frame = Grid.GridFrame.Default;

        /// 配置順。配列の順序をそのまま描画順・重複判定順に使う（ID は持たない）。
        public List<BlockData> Blocks = new List<BlockData>();

        /// ISO-8601 UTC。`IWorldClock` 経由で取得する（テストで固定するため）。
        public string CreatedUtc = string.Empty;
        public string ModifiedUtc = string.Empty;

        public int BlockCount => Blocks?.Count ?? 0;
    }
}
```

**`BlockData.Clone()` が必要な理由（設計から追加）:** `WorldSession.TryAddBlock` が呼び出し元の `BlockData` を
**そのまま `WorldData.Blocks` へ入れない**ため（§4.3）。`BlockPlacementController.CurrentSpec` は
プレビュー用の **1 インスタンスを使い回す**ので、参照を共有すると配置済みブロックが後から書き換わり、
指紋が更新されないまま内容だけ変わる（`IsDirty == false` のまま変更が失われる）。

**`HasSameBounds` の定義:** 最小コーナーとサイズの**両方**が一致したときだけ「同じ領域」。
同じセルでもサイズが違えば別ブロックとして許可する（D5 系のテストで固定）。

### 1.4 グリッドフレーム

```csharp
namespace Mrocks.Core.Grid
{
    [Serializable]
    public struct GridFrame
    {
        public Vector3 Origin;      // ユーザーが立つ床の点 (頭の X, 0, 頭の Z)
        public float YawDegrees;    // MVP では 0 固定

        public static GridFrame Default => new GridFrame { Origin = Vector3.zero, YawDegrees = 0f };

        public static GridFrame AtFeet(Vector3 headPosition, float yawDegrees = 0f);

        public Vector3 WorldToLocal(Vector3 world);     // Quaternion.Euler(0, -yaw, 0) * (world - Origin)
        public Vector3 LocalToWorld(Vector3 local);     // Origin + Quaternion.Euler(0, yaw, 0) * local
        public Vector3 CellMinToWorld(Int3 cell);
        public Vector3 CellCenterToWorld(Int3 cell, Int3 sizeCells);

        /// ★設計から追加: 1 セル = 1m の Cube プレハブに掛けるスケール。
        public static Vector3 ScaleFor(Int3 sizeCells);  // sizeCells * GridSpec.CellSizeMeters

        public override string ToString();
    }
}
```

> **`Origin` は常に y = 0。** `AtFeet` が頭の y を捨てる。`RebaseWorld` も `newOrigin.y` を 0 に落とす。
> これが「Y 方向は再配置で変化しない」（D13）の根拠。

### 1.5 色テーブル（暫定値・要確認 Q8）

`Mrocks.Core.Spec.PaletteSpec` に持つ。`BlockColorId` の順と一致させる。

| `BlockColorId` | 名前 | 表示名（JA） | sRGB Hex |
|---|---|---|---|
| 0 | Green | 緑 | `#2ECC40` |
| 1 | Red | 赤 | `#E03C3C` |
| 2 | Blue | 青 | `#2D6BFF` |
| 3 | Yellow | 黄 | `#FFD200` |
| 4 | Orange | オレンジ | `#FF8A1E` |
| 5 | Pink | ピンク | `#FF5FA2` |
| 6 | Cyan | シアン | `#29D9D5` |
| 7 | White | 白 | `#F2F2F2` |
| 8 | Black | 黒 | `#1A1A1A` |

> **実装指示:** Linear 値は表に書かず、実行時に `ColorUtility.TryParseHtmlString(hex, out var srgb)` → `var linear = srgb.linear` で求める。数値をハードコードすると sRGB/Linear の取り違えが起きる。
> **`Black` の扱い:** 100% 不透明だと周囲が暗い場合に「穴」に見える。`03-interaction-and-platform.md` §4.3 のとおり α 0.15 の輪郭を併用する。
> **要確認（Q8）:** この 9 色は暫定値。ブランドカラーが決まれば差し替える（`PaletteSpec.HexByColor` の 1 箇所のみ変更すれば全 UI に反映される）。
>
> **実装済み:** `Runtime/Core/Spec/PaletteSpec.cs`。`Hex(color)` / `DisplayNameJa(color)`（日本語表示名）/ `Srgb(color)` / `Linear(color)` / `LinearWithAlpha(color, alphaPercent)`。
> 9 色の hex と日本語名は**添字 = `BlockColorId` の値**で並んでいる（`PaletteSpecTests.AllColors_AreDistinct` / `AllColors_HaveJapaneseDisplayName` で固定）。

---

## 2. グリッド座標系

### 2.1 座標系の定義

| 項目 | 定義 |
|---|---|
| 原点 | ユーザーが立つ床の点。(頭の X, 0, 頭の Z)。トラッキング空間の y=0 が床（`OVRManager._trackingOriginType = 1 = FloorLevel`、シーンで設定済み） |
| 軸 | +X 右 / +Y 上 / +Z 前（Unity 標準。ただし `YawDegrees` で回せる） |
| セルサイズ | 0.5m |
| セル座標 | 整数。セル `(i,j,k)` は `[i*0.5, (i+1)*0.5) × [j*0.5, (j+1)*0.5) × [k*0.5, (k+1)*0.5)` を占める |
| ブロックの位置 | **最小コーナーのセル座標**（`BlockData.Cell`） |
| ブロックの Y 基準 | **底面基準**。`Cell.Y = 0` で底面が床 y=0 に一致する。中心基準ではない |
| `YawDegrees` | MVP では **0 固定**。将来、部屋の向きに合わせる場合はここを変える（`BlockData` は不変） |

**なぜ底面（最小コーナー）基準か:**
- 要件が「ユーザーが立つ床の位置を (0,0,0)」と定義しているため、y=0 に「面」が来るのが自然。
- 中心基準にすると、`Cell.Y` が奇数のとき底面が 0.25m 浮く、といった半端が出る。
- 最小コーナー基準だと、セル座標がそのまま「どのセルを占めるか」の集合になり、重複判定が整数比較で済む。

### 2.1.1 表示グリッド（目安の線）の仕様（2026-11-30 時点）

**配置の刻み（0.5m）と、目安の線の刻み（0.25m）は別物。** 線は「置ける場所」ではなく「距離の目安」。

| 項目 | 値 | 出所 |
|---|---|---|
| 線の刻み | **0.25m** | `GridSpec.DisplayLineStepMeters` |
| 範囲 | **X/Z ±10.0m** | `GridSpec.DisplayHalfStepsX/Z = 40` |
| 総本数 | **162 本**（主線 82 + 補助線 80。**床のみ**） | `GridLineSpec.TotalLineCount` / `MajorLineCount` |
| 縦面 | **廃止**（`BuildPlaneZ` / `BuildPlaneX` は存在しない） | `GridLineSpec` |
| 主線 | 0.5m の倍数。**α 0.55 / 幅 6mm** | `GridLineRenderer._majorAlpha` / `GridSpec.DisplayMajorLineWidthMeters` |
| 補助線 | 0.25m で 0.5m の倍数でない位置。**α 0.12 / 幅 2.5mm** | `_minorAlpha` / `GridSpec.DisplayLineWidthMeters` |
| 床からの浮かせ | **1mm** | `GridSpec.DisplayLineLiftMeters` |
| 描画方式 | **板ポリゴンが既定**（`MeshTopology.Lines` ではない） | `GridMeshBuilder.CreateRibbon`（`GridLineRenderer._useLineTopology = false`） |
| マテリアル | `MROCKS/Unlit`、主線・補助線で**別マテリアル（2 ドローコール）** | `GridLineRenderer.UsesSeparateMaterials` |
| ON/OFF | `Renderer.enabled`（`SetActive` ではない） | `GridLineRenderer.SetVisible` |

- 本数は `GridSpec` の定数から算出する。**81 / 162 をリテラルで書かない。**
- 線分はフレームローカル座標。原点・yaw は Transform で表現するので、原点再設定でもメッシュを作り直さない。
- `GridSpec.DisplayCellsY = 6` は**縦面廃止により現在未使用**（高さ方向の目安を戻すときの参照値）。
- **`wants.md` の「xyz それぞれで表示」との関係:** 縦面を廃止すると Y 軸方向の線は 0 本になる。
  実機で「縦面が視界を壁のように塞ぐ」指摘を受け、2026-11-29 のユーザー決定で床のみにした（`00-index.md` C9）。

### 2.2 ワールド → セル（スナップ）

```
local  = R(-yaw) * (worldHit - origin)
cell.x = floor(local.x / 0.5 + SnapEpsilonCells)     ← 実装
cell.y = floor(local.y / 0.5 + SnapEpsilonCells)
cell.z = floor(local.z / 0.5 + SnapEpsilonCells)
if (clampToFloor) cell.y = max(cell.y, 0)
```

- **床クランプ**は既定で ON。深度ノイズで床下を指した場合にブロックが床下へ埋まるのを防ぐ。
- X/Z はクランプしない（原点より後ろ・左右にも置ける）。
- 配置するブロックのサイズが 1 セルを超える場合、**`cell` を最小コーナーとして +X/+Y/+Z 方向へ伸ばす**（中心合わせしない）。プレビューで見えるので予測可能。UX 上の非対称性は `00-index.md` Q2 系の課題として記録。

```csharp
namespace Mrocks.Core.Grid
{
    public static class GridSnapper
    {
        /// レイのヒット点 → 配置するブロックの最小コーナーセル。
        public static Int3 SnapMinCell(GridFrame frame, Vector3 worldHit, bool clampToFloor = true)
        {
            Vector3 local = frame.WorldToLocal(worldHit);
            var cell = new Int3(
                CellFromLocal(local.x), CellFromLocal(local.y), CellFromLocal(local.z));
            if (clampToFloor && cell.Y < 0) cell.Y = 0;
            return cell;
        }

        /// フレームローカル座標 1 軸 → セル番号。
        public static int CellFromLocal(float local)
        {
            float cells = local / GridSpec.CellSizeMeters;
            return Mathf.FloorToInt(cells + GridSpec.SnapEpsilonCells);
        }
    }
}
```

> `Mathf.FloorToInt` は負値でも正しく床方向へ丸める（`-0.72 / 0.5 = -1.44` → `-2`）。`(int)` キャストは 0 方向へ切り捨てるので**使わない**。

### 2.2.1 `SnapEpsilonCells` が必要な理由（設計からの逸脱）

| 項目 | 内容 |
|---|---|
| **設計時の想定** | `floor(local / 0.5)` をそのまま使う（素朴な式） |
| **実装** | `floor(local / 0.5 + GridSpec.SnapEpsilonCells)`。`GridSpec.SnapEpsilonCells = 1e-4f`（**1e-4 セル = 0.05mm**） |
| **理由** | `GridFrame.WorldToLocal` は `Quaternion.Euler(0, -yaw, 0) * (world - origin)` を通す。**yaw ≠ 0 では「ちょうどグリッド線上の点」が `-6.6e-08` のような負の極小値になる**（浮動小数の往復誤差）。そのまま `floor` に渡すと**1 セル手前へ落ちる**（実測: yaw=90, hit `(0,0,-1.1)` の Z が `-1` になる。期待は `-2`） |
| **値の根拠** | 0.05mm は Depth API の分解能（mm〜cm オーダー）より 2 桁以上小さい。「0.05mm 手前の値を次のセルに入れる」ことに実害はない。かつ `BlockPlacementPlanner.SurfaceOffsetMeters = 1mm = 0.002 セル` より 1 桁小さいので、面ヒットのオフセット計算を壊さない |
| **共有** | `GridRebase.Quantize` と**同じ定数**を使う。別々に定義すると片方だけ更新されて境界がずれる（`GridRebaseTests.SnapEpsilon_IsSharedBySnapperAndRebase` で固定） |
| **使わないもの** | `Mathf.Round`（banker's rounding で非対称。§5.2）。`(int)` キャスト（0 方向切り捨て） |

> **`floor` の意味は壊していない。** `floor(v + ε)` は `floor(v)` と同じ結果を返し、`v` が「ちょうど整数」の
> 直下（`n - 6.6e-08`）に落ちたときだけ `n` に持ち上げる。**+∞ 方向へ 0.05mm バイアスするだけ**。

### 2.3 セル → ワールド

```csharp
// 最小コーナー
world = origin + R(yaw) * (cell * 0.5)
// 中心（Transform.position に入れる値）
worldCenter = origin + R(yaw) * ((cell + size * 0.5) * 0.5)
// Transform.localScale
scale = size * 0.5   // 1 セル = 1m の Cube プレハブを使う場合
```

---

## 3. 保存形式

### 3.1 保存先パス

| 環境 | 実パス |
|---|---|
| **Quest 3 / Android** | `/storage/emulated/0/Android/data/com.UnityTechnologies.com.unity.template.urpblank/files/MROCKS/` |
| macOS Editor | `~/Library/Application Support/DefaultCompany/MROCKS/MROCKS/` |
| macOS Player | `~/Library/Application Support/unity.DefaultCompany.MROCKS/MROCKS/` |

`Application.persistentDataPath` 配下（`docs` 表記）:

```
{persistentDataPath}/
└── MROCKS/
    ├── worlds/
    │   ├── w-20261128-173045.json
    │   └── w-20261128-180102.json
    ├── autosave/
    │   └── w-20261128-173045.autosave.json      … OS 中断時の復旧用
    └── corrupt/
        └── w-20261128-173045.20261128T091203Z.broken.json  … 読めなかった退避
```

- Android の `applicationId` は現状テンプレート既定値（実測 `ProjectSettings.asset` L173）。**この値を変えるとパスが変わり既存セーブが読めなくなる**（W6）。MVP では変更しない（`00-index.md` E2）。
- `persistentDataPath` は `Context.getExternalFilesDir` 解決で、**アプリ更新では消えない**（W6）。アンインストールで消える。

### 3.2 ファイル名 / ID

```
worldId = "w-" + UTC の yyyyMMdd-HHmmss
例: "w-20261128-173045"
```

同一秒に 2 つ作ろうとした場合は `-2`, `-3` を後置する（衝突回避）。

### 3.3 JSON スキーマ（v1）

```jsonc
{
  "schemaVersion": 1,
  "appVersion": "0.1.0",

  "world": {
    "id": "w-20261128-173045",
    "displayName": "World 1",
    "createdUtc": "2026-11-28T08:30:45Z",
    "modifiedUtc": "2026-11-28T09:12:03Z"
  },

  "grid": {
    "cellSizeMm": 500,
    "originMm": { "x": 0, "y": 0, "z": 0 },
    "yawDegrees": 0.0
  },

  "blocks": [
    {
      "cell":  { "x": 0,  "y": 0, "z": 0 },
      "size":  { "x": 2,  "y": 1, "z": 2 },
      "color": "Green",
      "alphaPercent": 100
    },
    {
      "cell":  { "x": 2,  "y": 0, "z": 0 },
      "size":  { "x": 1,  "y": 3, "z": 1 },
      "color": "Red",
      "alphaPercent": 60
    },
    {
      "cell":  { "x": -3, "y": 0, "z": -3 },
      "size":  { "x": 6,  "y": 1, "z": 6 },
      "color": "Cyan",
      "alphaPercent": 35
    }
  ]
}
```

**この実例の意味（読解用）:**
- 1 個目: 原点の真上に 1.0m × 0.5m × 1.0m の緑・不透明ブロック。中心は `(0.5, 0.25, 0.5)`。
- 2 個目: 1 個目の +X 側に接して 0.5m × 1.5m × 0.5m の赤・透明度 60%。中心は `(1.25, 0.75, 0.25)`。
- 3 個目: 原点を中心とする 3.0m × 0.5m × 3.0m のシアン・透明度 35% の床板（`-1.5m..+1.5m`）。中心は `(0.0, 0.25, 0.0)`。

### 3.4 スキーマ設計上の決定

| 決定 | 理由 |
|---|---|
| `originMm` を**整数ミリメートル**で保存 | `float` を JSON に書くと `JsonUtility` の丸め・ロケール・往復誤差の影響を受ける。ミリメートル整数なら往復が厳密で、テストで `Assert.AreEqual` が使える |
| `cellSizeMm` を保存 | 仕様変更（0.5m → 別値）を検出して移行できる。読込時に `500` 以外は移行 or 拒否 |
| `color` を**文字列**で保存 | enum の数値は並び替えで壊れる。名前なら安定。`Enum.TryParse<BlockColorId>` で読む |
| `blocks` を**配列**で保存 | `JsonUtility` は `Dictionary` 非対応。順序がそのまま描画順 |
| ブロックに `id` を持たせない | MVP は「配置のみ + 削除」。index で一意。編集機能を足すときに `id` を追加（v2）する |
| `appVersion` は情報のみ | 移行判断は `schemaVersion` のみで行う |

### 3.5 C# DTO（`JsonUtility` 用）

```csharp
namespace Mrocks.Core.Storage
{
    using System;
    using Mrocks.Core.Model;

    [Serializable]
    public sealed class WorldFileModel
    {
        public const int CurrentSchemaVersion = 1;

        public int schemaVersion;
        public string appVersion;
        public WorldMeta world;
        public GridDto grid;
        public BlockDto[] blocks;

        [Serializable]
        public sealed class WorldMeta
        {
            public string id;
            public string displayName;
            public string createdUtc;
            public string modifiedUtc;
        }

        [Serializable]
        public sealed class GridDto
        {
            public int cellSizeMm;
            public Vec3Int originMm;
            public float yawDegrees;
        }

        [Serializable] public struct Vec3Int { public int x; public int y; public int z; }

        [Serializable]
        public sealed class BlockDto
        {
            public Vec3Int cell;
            public Vec3Int size;
            public string color;      // BlockColorId の名前
            public int alphaPercent;
        }
    }
}
```

> `JsonUtility.ToJson(obj, prettyPrint: true)` を使う。フィールド名はそのまま JSON キーになるので**小文字始まり**で定義する（C# 側の命名規則から外れるが、保存形式の可読性を優先）。

### 3.6 原子的書き込み（実装後の方式）

**不変条件:** どの失敗経路でも「旧内容か新内容の少なくとも一方」がディスク上に残る。
旧内容は `{target}.bak`、新内容は `{target}.tmp` に退避される。

```
1. {target}.tmp に書く（File.WriteAllText）
2. target が存在しない場合:
     MoveFile(tmp → target) して成功
     （旧ファイルが無いので、昇格に失敗しても失われるものは無い）
3. target が存在する場合:
   a. File.Replace(tmp, target, backup: target.bak) を試す
      → 成功: backup を削除して完了
   b. 失敗したらフォールバック:
      - 前回の .bak 残骸があれば削除（ただし target が既に失われている場合は消さない）
      - MoveFile(target → target.bak)     ← File.Delete で先に消さない
      - MoveFile(tmp → target)
        → ここで失敗したら .bak から target を復元してから例外を投げ直す
   c. 成功したら .bak を削除
4. 例外時の後始末:
   - target が存在する          → .tmp を削除（新内容は不要）
   - target が無く .bak から復元できた → .tmp を削除
   - どちらも成り立たない       → **.tmp を残す**（新内容の唯一のコピー。データ救済の最後の手段）
```

| 設計時の想定 | 実装 | 理由 |
|---|---|---|
| `File.Replace(tmp, target, backup: null)` → 失敗時 `File.Delete(target); File.Move(tmp, target)` | `File.Replace(tmp, target, target.bak)` → 失敗時「target を `.bak` へ退避 → tmp 昇格 → 失敗なら `.bak` から復元」 | 設計どおりの `Delete` → `Move` は、**`Delete` の直後に `Move` が失敗すると旧ファイルも新ファイルも失われる**（レビュー B-1 の Blocking）。`.bak` を経由すれば必ずどちらかが残る |
| 「失敗時は tmp を削除」 | tmp を消すのは「target が存在する or `.bak` 復元成功」の場合のみ | それ以外では tmp が**唯一のコピー**。消すとデータが消える |

- `File.Replace` は Android でも概ね動作するが、保証しない（未確認）。フォールバックを必須にする。
- 書込中に電源断が起きても、`worlds/` には**旧ファイルか新ファイルのどちらか**しか残らない。
- 失敗経路を再現するため、`File.Replace` / `File.Move` は `internal Action<...>` の**差し替え口**を持つ
  （`FileReplaceOverride` / `FileMoveOverride`。`InternalsVisibleTo("MROCKS.Tests.EditMode")` 経由でテストが注入）。
  これが無いと `chmod 555` で `WriteAllText` の段階で失敗し、**置換経路を一度も通らないテスト**になる（レビュー N-13）。

### 3.6.1 タイムスタンプの順序（`TrySerializeAndWrite`）

```
1. 検証 + DTO 化（WorldFileMapper.TryToModel）  → 失敗したら ModifiedUtc を触らない
2. 書き込む内容にだけ stamp を載せる（world は変更しない）
     stamp     = IWorldClock.UtcNowIso8601()
     createdUtc = world.CreatedUtc が空なら stamp、そうでなければ既存値
     modifiedUtc = stamp
3. WriteAtomic で書き込む → 失敗したら ModifiedUtc を触らない
4. 書き込み成功後にだけメモリへ反映: world.CreatedUtc / world.ModifiedUtc
```

**設計時の想定:** 検証順序の記述が無かった。
**理由:** 先に stamp すると、保存に失敗しても `ModifiedUtc` だけ進み、ディスクと不整合になる
（レビュー FIX-5）。`WorldRepositoryTests.Save_Failure_DoesNotStampTimestamps` で固定。

### 3.7 バージョン移行方針

| 状況 | 動作 |
|---|---|
| `schemaVersion == 1` | そのまま読む |
| `schemaVersion < 1`（0 など） | `WorldMigration.Migrate` を順に適用（v1 実装では「不明」として破損扱い） |
| `schemaVersion > CurrentSchemaVersion` | **読まない。** 破損扱いにせず、`StatusBanner` に「このワールドは新しいバージョンで作成されています」と出す（データを壊さない） |
| 移行後 | メモリ上は最新、保存はしない（ユーザーが保存したときに新版で書く） |

```csharp
namespace Mrocks.Core.Storage
{
    public static class WorldMigration
    {
        /// 破損・非対応は null。移行結果を返す。
        /// MVP では v1 のみ対応のため、v1 以外はすべて null（= 読めない）。
        public static Model.WorldData Migrate(WorldFileModel file, out string reason);
    }
}
```

**機能追加時の指針（例）:**
- 削除機能でブロックに `id` を足す → `schemaVersion = 2`。v1→v2 は `id` を index から採番。
- 回転（yaw/pitch）を足す → `schemaVersion = 3`。v2→v3 は `rotation: 0` を補完。

### 3.8 破損時の扱い

読込手順と分岐（`WorldRepository.Load` の実体）:

```
1. worldId が空                          → LoadStatus.NotFound
2. File.Exists チェック                  → 無ければ NotFound
3. File.ReadAllText                      → 例外 → Unreadable（退避しない）
4. JsonUtility.FromJson<WorldFileModel>  → 例外 / null → Corrupt（corrupt/ へ退避）
5. schemaVersion > 現行                  → UnsupportedVersion（**退避しない**。データを壊さない）
6. WorldFileMapper.HasValidStructure     → 失敗 → Corrupt（退避）
7. blocks.Length > BlockSpec.MaxBlocksPerWorld → TooManyBlocks（**退避しない**）
8. WorldMigration.Migrate(v1)            → null → Corrupt（退避）
9. 各 BlockDto → BlockData.IsValid()     → 失敗したブロックは**スキップして続行**（ワールドは捨てない）
```

> **設計からの逸脱（手順 9）:** 設計時の §3.8 手順 6 は「不正ブロックは破損扱い（＝ワールド全体を捨てる）」だったが、
> **実装はスキップして続行する**（§6 と整合）。理由: 1 個の壊れたブロックでワールド全体が読めなくなるのは UX が悪い。
> ブロック数上限は `LoadStatus.TooManyBlocks` として**別扱い**にした（データは壊れていないので退避しない）。
> スキップ件数は `LoadResult.Message` に載り、UI が `StatusBanner` に出せる。

構造検証の必須項目（`WorldFileMapper.HasValidStructure`）:
- `schemaVersion >= 1`
- `grid != null && grid.cellSizeMm == GridSpec.CellSizeMillimeters`（= 500）
- `blocks != null`（**要素数の上限はここでは見ない**。`TooManyBlocks` として別扱いするため）
- `world.id` が空でない
- `originMm` の各成分が `-100000..100000`（`WorldFileMapper.MaxOriginMillimeters`）

**破損を検出したときの動作（データを消さない）:**
1. ファイルを `MROCKS/corrupt/{id}.{timestamp}.broken.json` に**移動**（コピーではなく移動。元の場所からは消える）。
   同一秒に複数回退避する場合は `-2`, `-3` を後置して衝突を避ける。
2. 退避に失敗した場合は**元ファイルを残す**（`File.Move` が失敗したら `QuarantinePath = null` で `Corrupt`）。
3. `WorldRepository.Load` は `LoadResult.Corrupt(message, quarantinePath)` を返す。
4. UI は `StartupMenu` に留まり、`StatusBanner` に「ワールド '<id>' を読み込めませんでした。ファイルは corrupt/ に退避しました。」を出す。
5. **自動削除・自動上書きは一切しない。**

**`cellSizeMm != 500` を「破損」として退避する前方互換の罠（課題）:**
将来セルサイズを変えたビルドで旧データを開くと、`cellSizeMm` の不一致で `Corrupt` になり
**ワールドが一覧から消える**（`corrupt/` に退避されるのでデータ自体は残る）。
`WorldMigration` にセルサイズ変換を足すか、`UnsupportedVersion` と同じ「非対応」扱いにするかを決める必要がある。
**MVP ではセルサイズを変えないため実害は無いが、仕様変更前に必ず判断すること。**

`LoadResult`:

```csharp
namespace Mrocks.Core.Storage
{
    public enum LoadStatus { Ok, NotFound, Unreadable, Corrupt, UnsupportedVersion, TooManyBlocks }

    public readonly struct LoadResult
    {
        public LoadStatus Status { get; }
        public Model.WorldData World { get; }       // Ok のときのみ非 null
        public string Message { get; }              // ログ/UI 用
        public string QuarantinePath { get; }       // 退避した場合のみ
        public bool IsOk => Status == LoadStatus.Ok;
        // 静的ファクトリ: Ok / NotFound / Unreadable / Corrupt / UnsupportedVersion / TooManyBlocks
    }
}
```

### 3.9 `WorldRepository` のシグネチャ（実装後）

```csharp
namespace Mrocks.Core.Storage
{
    public sealed class WorldRepository
    {
        public const string RootFolderName = "MROCKS";
        public const string WorldsFolderName = "worlds";
        public const string AutosaveFolderName = "autosave";
        public const string CorruptFolderName = "corrupt";

        public WorldRepository(string persistentDataPath, IWorldClock clock);   // clock null なら SystemWorldClock.Instance

        public string RootDirectory { get; }
        public string WorldsDirectory { get; }
        public string AutosaveDirectory { get; }
        public string CorruptDirectory { get; }

        public bool EnsureDirectories(out string error);
        public string NewWorldId();                                            // w-yyyyMMdd-HHmmss（衝突時 -2, -3）

        /// 一覧（modifiedUtc 降順）。壊れたファイルはスキップし、理由を out で返す。
        public IReadOnlyList<WorldSummary> ListWorlds(out string[] warnings);

        public LoadResult Load(string worldId);
        public bool Save(Model.WorldData world, out string error);
        public bool SaveAutosave(Model.WorldData world, out string error);
        public bool TryLoadAutosave(string worldId, out Model.WorldData world);
        public bool DeleteAutosave(string worldId, out string error);          // ★追加
        public bool Delete(string worldId, out string error);

        public string GetWorldPath(string worldId);
        public string GetAutosavePath(string worldId);
        public string GetCorruptPath(string worldId);
    }

    public readonly struct WorldSummary
    {
        public string Id { get; }
        public string DisplayName { get; }
        public string ModifiedUtc { get; }
        public int BlockCount { get; }
    }
}
```

**設計から追加:** `DeleteAutosave`（破棄時のオートセーブ削除に必要。レビュー FIX-D）、`EnsureDirectories` / `RootDirectory` / `NewWorldId` / `Get*Path`（`AppRoot` が ID 採番と一覧に使う）。

**テスト容易性:** `persistentDataPath` をコンストラクタで受け取る（`Application.persistentDataPath` を内部参照しない）。これで EditMode テストが `Path.GetTempPath()` 配下で往復テストできる。

---

## 4. 保存対象と `IsDirty`

`WorldSession` が「編集中のワールド」と未保存フラグを持つ。

```csharp
namespace Mrocks.Core.Session
{
    public sealed class WorldSession
    {
        public Model.WorldData World { get; private set; }
        public bool IsNew { get; private set; }
        public bool IsDirty => _isDirty;                 // 指紋比較の結果をキャッシュ

        public event System.Action Changed;              // 内容が変わった
        public event System.Action DirtyChanged;         // IsDirty の「値が変わったときだけ」

        public void BeginNew(Model.WorldData world);       // IsDirty = false から
        public void BeginLoaded(Model.WorldData world);    // IsDirty = false から
        public void BeginRestored(Model.WorldData world);  // ★IsDirty = true から（オートセーブ復元）

        public bool TryAddBlock(Model.BlockData block, out string reason);   // クローンして保持
        public bool TryRemoveBlockAt(int index);

        public void MarkSaved();
        public void DiscardChanges();                     // 最後に保存した内容へ戻す（メモリのみ）
        public void NotifyWorldMutated();                 // ★外部からの直接書き換えを検知
    }
}
```

**`IsDirty` を bool フィールドで持たず、指紋比較にする理由:**
- 「配置して削除して元に戻した」ケースで「未保存だが差分なし」を正しく扱える（警告を出さない）。
- `MarkSaved()` の呼び忘れで「保存したのに未保存扱い」になる事故が起きない（保存時に指紋を更新する 1 箇所だけ）。
- 実装は `Blocks` を走査して **FNV-1a（64bit）** でハッシュを計算。ブロック数上限 20000 なら 1 回の走査は十分軽い。毎フレームではなく**変更操作と `NotifyWorldMutated` のときだけ**計算する。

**指紋に含めるもの:** `Frame.Origin`（x/y/z を `BitConverter.SingleToInt32Bits` でビット化）, `Frame.YawDegrees`, `Blocks` の `Cell` / `SizeCells` / `Color` / `AlphaPercent`（順序込み）, `Blocks.Count`。
**含めないもの:** `Id` / `DisplayName` / `ModifiedUtc` / `CreatedUtc`。

`DirtyChanged` は `IsDirty` の値が**変わったときだけ**発火する（`SetDirty` が同値なら return）。

### 4.1 `BeginRestored`（設計から追加）

```csharp
public void BeginRestored(WorldData world)
```

**オートセーブは「保存されていない変更そのもの」。** 復元直後に `IsDirty == false` だと、終了・離脱時に警告が出ず、
**復元した内容が黙って失われる**。したがって `BeginLoaded` と分けて `IsDirty == true` から始める。

**実装（指紋方式をそのまま使う）:** 「保存時点」として
**同じ `Id` / `DisplayName` / `Frame` / `CreatedUtc` / `ModifiedUtc` を持ち、`Blocks` が空の仮想スナップショット**を記録する。
復元した内容はブロックを持つので、指紋比較で必ず差が出て `IsDirty = true` になる。

**副作用として正しいこと:** **ブロック 0 個のワールドを復元した場合は `IsDirty == false` になる**。
保存すべき内容が無いので、これは正しい（テスト `AutosaveRestoreTests.BeginRestored_EmptyWorld_IsNotDirty`）。

`DiscardChanges` の到達先は「空ワールド」（仮想スナップショット）になるが、現状の遷移では
復元直後に `DiscardChanges` を呼ぶ経路が無いので実害は無い（レビュー Non-blocking 5 として残る）。

### 4.2 `TryAddBlock` がクローンを保持する理由

```csharp
World.Blocks.Add(block.Clone());    // 呼び出し元のインスタンスを参照共有しない
```

**壊れる筋道:** `BlockPlacementController.CurrentSpec` は**プレビュー用の `BlockData` 1 インスタンスを使い回す**
（毎フレーム `_spec` のフィールドを書き換えて返す）。これをそのまま `Blocks` に入れると、
次のフレームで色やサイズを変えたときに**配置済みブロックが後から書き換わる**。
指紋は変更操作時にしか再計算しないので、`IsDirty == false` のまま内容だけ変わり、変更が失われる。

**テストで固定:** `WorldSessionTests.AddBlock_DoesNotShareCallerInstance` / `AddBlock_ReusedPreviewInstance_KeepsEarlierBlocks`。

### 4.3 `TryAddBlock` の検証順序

```
1. World == null            → false「session が開始されていません」
2. block == null            → false
3. !block.IsValid()         → false（仕様外）
4. Blocks.Count >= BlockSpec.MaxBlocksPerWorld → false（上限）
5. 既存ブロックと HasSameBounds が一致 → false（重複）
6. Add(block.Clone()) → AfterMutation() → true
```

**重複判定は `HasSameBounds`（最小コーナー + サイズの完全一致）。** 重なり（部分的な交差）は許容する（Q3 の暫定回答どおり）。

---

## 5. 原点再設定（再配置）アルゴリズム

### 5.1 セマンティクス（採用: 案 A）

「原点再設定」= **ワールドの座標系の原点を、現在のユーザーの足元に置き直す。**

- **ブロックは現実世界に留まる。** 設計上、ブロックのワールド位置を保持し、新フレームでのセル座標を**再計算**する。
- 再計算の結果、ブロックは**全ブロック共通の平行移動**を最大 0.25m/軸 受ける（相対配置は完全に保たれる。§5.4 に証明）。
- `YawDegrees` は変更しない（§5.5）。

**却下した案:**

| 案 | 内容 | 却下理由 |
|---|---|---|
| B | セル座標を固定し、ブロックを新グリッドへ移動 | 構造物が現実空間で最大 0.25m テレポートする。実空間に合わせて積んだ意味が壊れる |
| B' | 新原点を既存グリッドへスナップ（0.5m 単位に丸める） | ブロックの移動はゼロにできるが、原点がユーザーの足元から最大 0.25m ずれる。要件の「ユーザーが立つ床の位置を (0,0,0)」に反する |
| C | 全ブロックのワールド座標を保存する | 保存形式に「原点からの相対」でなく「絶対」を持つことになり、別の部屋で読むと壊れる |

### 5.2 計算式

```
dLocal = R(-yaw) * (originOld - originNew)        // フレームローカルの差分
delta  = Quantize(dLocal)                        // 整数セル
  Quantize(v) = floor(v / 0.5 + 0.5 + SnapEpsilonCells)   ← 実装（§5.2.1）
cellNew = cellOld + delta
```

```csharp
namespace Mrocks.Core.Grid
{
    public static class GridRebase
    {
        /// 旧原点でのセル座標を、新原点でのセル座標へ変換する。
        /// 前提: YawDegrees は old/new で同一。違えば ArgumentException（§5.5）。
        public static Int3 RebaseCell(Int3 cellOld, GridFrame oldFrame, GridFrame newFrame)
        {
            if (!Mathf.Approximately(oldFrame.YawDegrees, newFrame.YawDegrees))
                throw new System.ArgumentException("Yaw changes are not supported by rebase.");

            Int3 delta = CellDelta(oldFrame.Origin, newFrame.Origin, oldFrame.YawDegrees);
            return new Int3(cellOld.X + delta.X, cellOld.Y + delta.Y, cellOld.Z + delta.Z);
        }

        /// 全ブロックに共通のセル差分。§5.4 の一様性により、これ 1 つで足りる。
        public static Int3 CellDelta(Vector3 originOld, Vector3 originNew, float yawDegrees)
        {
            Vector3 d = Quaternion.Euler(0f, -yawDegrees, 0f) * (originOld - originNew);
            return new Int3(Quantize(d.x), Quantize(d.y), Quantize(d.z));
        }

        /// 半端を +∞ 方向へ丸める量子化。
        public static int Quantize(float localMeters)
            => Mathf.FloorToInt(localMeters / GridSpec.CellSizeMeters + 0.5f + GridSpec.SnapEpsilonCells);

        /// ★設計から追加: シーケンス全体（§5.3）を 1 呼び出しで行う。
        /// 対象ワールドの Frame を差し替え、全ブロックへ共通 delta を適用する。適用した delta を返す。
        public static Int3 RebaseWorld(WorldData world, Vector3 newOrigin);
    }
}
```

**丸め規則を `Mathf.Floor(v + 0.5f)` にする理由:**
`Mathf.Round` は **banker's rounding**（`.5` を偶数へ丸める）で、`Mathf.Round(0.5f) == 0`、`Mathf.Round(1.5f) == 2` のように非対称。テストの期待値が書きにくく、ユーザーから見て挙動が説明できない。`floor(v + 0.5)` は常に +∞ 方向で対称性が明文で決まる。

### 5.2.1 `SnapEpsilonCells` を Quantize にも入れる理由（設計からの逸脱）

| 項目 | 内容 |
|---|---|
| **設計時の想定** | `Quantize(v) = floor(v / 0.5 + 0.5)` |
| **実装** | `floor(v / 0.5 + 0.5 + GridSpec.SnapEpsilonCells)` |
| **理由** | `Quaternion.Euler` を通した差分は「ちょうど半セル（0.25m）」の点が `-6e-08` のような負の極小値になる。素朴な `floor` では **1 セル下へ落ちる**。`delta` は**全ブロック共通**なので、そこで落ちると **ワールド全体が 0.5m ジャンプ**し、§5.4 の「変位 ≤ 0.25m/軸」保証が破れる（レビュー N-1） |
| **対策** | `GridSnapper` と同じ `GridSpec.SnapEpsilonCells`（1e-4 セル = 0.05mm）で吸収する。**定数を 1 か所に置く**のが肝（片方だけ更新するとスナップとリベースの境界がずれる） |
| **テスト** | `GridRebaseTests.Rebase_ExactCellBoundary_WithFloatNoise_DoesNotShiftOneCell` / `Rebase_Quantize_HalfCellBoundary_IsInclusiveOnlyAtBoundary` / `SnapEpsilon_IsSharedBySnapperAndRebase` |

### 5.3 実装シーケンス（副作用の順序）

`GridRebase.RebaseWorld(world, newOrigin)` が 1〜5 を担当し、6〜7 は呼び出し側（`AppRoot.OnOriginResetApproved`）。

```
1. oldFrame = world.Frame
2. newOrigin = (headPosition.x, 0, headPosition.z)     ← y は必ず 0 に落とす
3. delta = CellDelta(oldFrame.Origin, newOrigin, oldFrame.YawDegrees)   ← 旧原点のまま計算
4. world.Frame = { Origin = newOrigin, YawDegrees = oldFrame.YawDegrees }
5. foreach block in world.Blocks: block.Cell = block.Cell + delta
     （block が null ならスキップ。shifted.Y < 0 なら LogError して 0 にクランプ）
6. AppRoot: session.NotifyWorldMutated()  → 指紋再計算 → IsDirty 更新
7. AppRoot: worldRenderer.Render(world) + worldRenderer.RefreshFrame(frame)  → グリッド線・原点マーカー再生成
```

- `delta` を先に計算してから原点を書き換える（順序を逆にすると `delta` が 0 になる）。
- `Cell.Y + delta.Y` が負になるケース: `delta.Y` は 0（`originNew.y = 0`、`originOld.y = 0`）なので理論上発生しない。発生したら `LogError` してクランプ（防御）。
- `world == null` は無視して `Int3.Zero` を返す（`RebaseWorld_Null_DoesNotThrow`）。

> **設計から追加:** `RebaseWorld` にまとめた理由は「`delta` の計算 → 原点更新 → 全ブロック適用」の
> **順序を 1 か所に閉じ込める**ため。呼び出し側で順序を間違えると `delta` が 0 になる罠があるので、
> シーケンスごと純ロジックへ出して EditMode で固定した（`RebaseWorld_UpdatesOriginAndBlocks`）。

### 5.4 一様性の証明（テストで固定する性質）

旧セル `k`（整数）の旧ワールド位置（フレームローカル）は `k * c`（`c = 0.5`）。
新フレームでの相対ローカル位置は `d + k*c`（`d = originOld - originNew` のローカル表現）。

```
cellNew = floor((d + k*c) / c + 0.5 + ε)
        = floor(d/c + k + 0.5 + ε)
        = k + floor(d/c + 0.5 + ε)        ∵ k は整数
        = k + delta
```

ε = `SnapEpsilonCells`（1e-4）は `k` に依存しないので、**`delta` は `k` に依存しない**という結論は変わらない
（ε が無いと `d/c + 0.5` がちょうど整数のとき浮動小数誤差で 1 セル落ちる。§5.2.1）。
よって全ブロックが同じセル差分を受け、ワールド上の変位も同一:

```
shift = originNew + (k + delta)*c - (originOld + k*c) = (originNew - originOld) + delta*c
|shift| ≤ 0.25 per axis              （丸め誤差の上限）
```

隣接関係・相対距離は**厳密に保存される**。

### 5.5 `YawDegrees` を変えない理由

`YawDegrees` を変えると、上式の `k*c` が回転成分を含み `k` に依存する項が残るため、一様性が壊れる（各ブロックが別方向へ最大 0.35m ずれ、隣接が崩れる）。
→ **原点再設定は並進のみ。** 回転を許すなら別操作（ワールド回転）として設計し直す。MVP では `YawDegrees` を 0 固定なので実害はない。

### 5.6 計算例（入力と期待出力）

前提: `cellSize = 0.5m`, `yaw = 0`, 原点の y は常に 0。

---

**例 1 — レイのヒット点をスナップする（基本）**

| 入力 | 値 |
|---|---|
| `worldHit` | `(1.26, 0.44, -0.72)` |
| 原点 | `(0, 0, 0)` |

計算:

```
x: 1.26 / 0.5 =  2.52 → floor =  2
y: 0.44 / 0.5 =  0.88 → floor =  0
z: -0.72 / 0.5 = -1.44 → floor = -2
```

**期待出力:** `cell = (2, 0, -2)`。
サイズ `(2, 1, 1)`（1.0 × 0.5 × 0.5 m）なら最小コーナーは `(1.0, 0.0, -1.0)`、中心は `(1.5, 0.25, -0.75)`。

---

**例 2 — 床下を指したときのクランプ**

| 入力 | 値 |
|---|---|
| `worldHit` | `(0.30, -0.20, 0.10)` |
| 原点 | `(0, 0, 0)` |
| `clampToFloor` | `true` |

計算:

```
x:  0.30 / 0.5 =  0.60 → floor =  0
y: -0.20 / 0.5 = -0.40 → floor = -1 → clamp → 0
z:  0.10 / 0.5 =  0.20 → floor =  0
```

**期待出力:** `cell = (0, 0, 0)`（床に接する）。`clampToFloor = false` なら `(0, -1, 0)`（床下に埋まる）。

---

**例 3 — 原点再設定（全ブロック一様移動）**

| 入力 | 値 |
|---|---|
| 旧原点 | `(0.00, 0, 0.00)` |
| 新原点 | `(0.30, 0, 0.00)` |
| ブロック A | `cell (0,0,0)`, `size (1,1,1)` |
| ブロック B | `cell (2,0,0)`, `size (1,1,1)` |

計算:

```
d      = originOld - originNew = (-0.30, 0, 0)
d/0.5  = (-0.60, 0, 0)
delta  = floor(-0.60 + 0.5) = floor(-0.10) = -1     （各軸）
```

| | 旧ワールド最小コーナー | 新セル | 新ワールド最小コーナー | 変位 |
|---|---|---|---|---|
| A | `(0.00, 0, 0)` | `(-1, 0, 0)` | `0.30 + (-0.5) = -0.20` | `-0.20` |
| B | `(1.00, 0, 0)` | `( 1, 0, 0)` | `0.30 + ( 0.5) =  0.80` | `-0.20` |

**期待出力:** 両方 `delta = (-1, 0, 0)`。A と B の間隔は `1.00m` のまま（`0.80 - (-0.20) = 1.00`）。変位は両方 `-0.20`（0.25m 以内）。

---

**例 4 — 原点再設定（丸めが発生しない境界）**

| 入力 | 値 |
|---|---|
| 旧原点 | `(0.00, 0, 0.00)` |
| 新原点 | `(0.25, 0, 0.00)` |
| ブロック A | `cell (3,0,0)` |

計算:

```
d      = -0.25
d/0.5  = -0.50
delta  = floor(-0.50 + 0.5) = floor(0.00) = 0
```

**期待出力:** `cell (3,0,0)` のまま。ワールド最小コーナーは `1.50 → 1.75`（+0.25 移動）。`delta == 0` なのでセルは変わらないが、**原点が動いたのでワールド位置は動く**（`shift = +0.25`）。

> このケースは `Mathf.Round` を使うと `Round(-0.5) = 0`（偶数の 0 へ）で同じ結果だが、`d = -0.75` では `Round(-1.5) = -2`、`floor(-1.5+0.5) = -1` と**食い違う**。§5.2 の丸め規則を守ること。

---

**例 5 — 垂直方向は変化しない**

| 入力 | 値 |
|---|---|
| 旧原点 | `(0.00, 0, 0.00)` |
| 新原点 | `(0.13, 0, 0.07)`（足元の XZ のみ。y は常に 0） |
| ブロック A | `cell (0,0,0)` |

```
d      = (-0.13, 0, -0.07)
x: -0.26 → floor(-0.26+0.5)=floor(0.24)= 0
y:  0.00 → 0
z: -0.14 → floor(-0.14+0.5)=floor(0.36)= 0
delta  = (0, 0, 0)
```

**期待出力:** `delta = (0,0,0)`。XZ の変位は `(+0.13, 0, +0.07)`（セルは不変、ワールド位置のみ移動）。Y は不変。

---

## 6. ワールド生成（読込）時の再構築

読込んだ `WorldData` からシーンを組み立てる手順。判定と座標変換は `WorldRenderPlanner.Build(world)`（純ロジック）が行い、
`WorldRenderer.Render(world)` がプールと Transform へ反映する。

```
1. BlockViewPool.ReturnAll()                     既存の子をすべてプールへ返却
2. plan = WorldRenderPlanner.Build(world)        world.Frame を採用し、描画手順を作る
3. GridLineRenderer.Rebuild(frame)              グリッド線を Frame に合わせる（位置 + yaw）
4. OriginMarkerRenderer.Rebuild(frame)          原点マーカー（床の十字）を Frame.Origin に置く
5. foreach item in plan.Items:                  **不正ブロックは plan に入っていない**
     view = pool.Rent()
     view.SourceIndex = item.SourceIndex
     view.transform.position   = item.Center      Frame.CellCenterToWorld(cell, size)
     view.transform.rotation   = item.Rotation    Quaternion.Euler(0, yaw, 0)
     view.transform.localScale = item.Scale       GridFrame.ScaleFor(size) = size * 0.5
     pool.ApplyAppearance(view, item.Appearance)  BlockAppearanceResolver の結果
6. plan.SkippedIndices を SkippedIndices に保持し、1 件以上なら LogWarning（1 回）
```

- **不正なブロックはスキップして続行する。** 1 個の壊れたブロックでワールド全体が読めなくなるのは UX が悪い。スキップ件数は `WorldRenderer.SkippedCount` / `SkippedIndices` に出る（UI 表示は未実装。課題）。
- `Transform.localScale` でサイズを表現するため、プレハブは **1m の Cube** を基本にする。`Assets/Mrocks/Prefabs/BlockCube.prefab` がそれ（レイヤ 8 = `MrocksBlock`、`BoxCollider` 付き）。未設定なら `GameObject.CreatePrimitive(PrimitiveType.Cube)` で生成する。
- 非一様スケールによるライティングの破綻は MVP では許容（課題）。
- **`BlockView.SourceIndex` は `Blocks` の添字をそのまま持つ**（描画時に詰めない）。削除（レイヒット）で「どのブロックを消すか」を特定するために必要。

---

## 7. データモデルの不変条件（テストで固定する）

| ID | 不変条件 | 固定しているテスト |
|---|---|---|
| D1 | `BlockSpec.CellSizeMeters == 0.5f` | `BlockSpecTests.CellSize_Is_0_5m` |
| D2 | `MinCellsPerAxis == 1`, `MaxCellsPerAxis == 6` | `BlockSpecTests.MinCells_Is_1_And_MaxCells_Is_6` |
| D3 | `ColorCount == 9` かつ `Enum.GetValues<BlockColorId>().Length == 9` | `BlockSpecTests.ColorCount_Matches_Enum_Length` / `PaletteSpecTests` |
| D4 | `AlphaPercent` は `0..100` のみ有効（`-1`, `101` は `IsValid() == false`） | `BlockDataTests.Alpha_*` |
| D5 | `size` は各軸 `1..6`。`0` や `7` は `IsValid() == false` | `BlockDataTests.Size_*` |
| D6 | `cell.Y >= 0`。`-1` は `IsValid() == false` | `BlockDataTests.Cell_NegativeY_Is_Invalid` |
| D7 | 保存→読込の往復で `WorldData` の全フィールドが一致する（`originMm` はミリメートル整数として一致） | `WorldRepositoryTests.SaveAndLoad_RoundTrip` / `OriginMm_RoundTrip_IsExact` |
| D8 | `Unknown` な `color` 文字列は `IsValid() == false`（`Enum.TryParse` 失敗） | `BlockDataTests.UndefinedColor_Is_Invalid` / `WorldFileMapperTests.ColorToName_RejectsUndefined` |
| D9 | `schemaVersion > 1` のファイルは `LoadStatus.UnsupportedVersion` を返し、`corrupt/` へ移動**しない** | `WorldRepositoryTests.Load_UnsupportedVersion_ReturnsUnsupported_WithoutQuarantine` |
| D10 | 破損ファイルの読込は `LoadStatus.Corrupt` を返し、`corrupt/` に退避ファイルが存在する | `WorldRepositoryTests.Load_BrokenJson_ReturnsCorrupt_AndQuarantines` |
| D11 | `RebaseCell` は全ブロックに同一 `delta` を返す（2 個以上のブロックで検証） | `GridRebaseTests.Rebase_Delta_IsIndependentOfCell` / `Rebase_ShiftIsUniform` |
| D12 | `RebaseCell` 後のブロック間距離は保存前と一致する（`1e-4` 以内） | `GridRebaseTests.Rebase_PreservesPairwiseDistance` |
| D13 | 原点再設定で `cell.Y` は変化しない | `GridRebaseTests.Rebase_DoesNotChangeCellY` |
| D14 | `YawDegrees` が異なるフレーム間の `RebaseCell` は `ArgumentException` | `GridRebaseTests.Rebase_Throws_WhenYawDiffers` |
| D15 | 同一 `WorldData` を 2 回保存しても内容が同一（`modifiedUtc` を除く） | `WorldRepositoryTests.Save_Twice_ProducesIdenticalContent` |
| **D16** | `SnapEpsilonCells` は 1e-4 セル（0.05mm）。`GridSnapper` と `GridRebase` が**同じ定数**を参照する | `BlockSpecTests.GridSpec_SnapEpsilon_IsSmallEnough` / `GridRebaseTests.SnapEpsilon_IsSharedBySnapperAndRebase` |
| **D17** | 浮動小数の往復誤差で「ちょうどグリッド線 / ちょうど半セル」の点が 1 セルずれない | `GridSnapperTests.Snap_OnGridLine_WithRotation_DoesNotFallBackOneCell` / `GridRebaseTests.Rebase_ExactCellBoundary_WithFloatNoise_DoesNotShiftOneCell` |
| **D18** | `TryAddBlock` は呼び出し元の `BlockData` と参照を共有しない | `WorldSessionTests.AddBlock_DoesNotShareCallerInstance` / `AddBlock_ReusedPreviewInstance_KeepsEarlierBlocks` |
| **D19** | `BeginRestored` は `IsDirty == true` で開始する（ブロック 0 個なら `false`） | `AutosaveRestoreTests.BeginRestored_StartsDirty` / `BeginRestored_EmptyWorld_IsNotDirty` |
| **D20** | 原子的書き込みの失敗経路で旧内容と `.tmp` の少なくとも一方が残る | `WorldRepositoryTests.Save_ReplaceAndPromoteBothFail_OldFileSurvives` / `Save_UnrecoverableFailure_KeepsTmpAsLastCopy` |
| **D21** | 保存に失敗しても `CreatedUtc` / `ModifiedUtc` を進めない | `WorldRepositoryTests.Save_Failure_DoesNotStampTimestamps` / `Save_ValidationFailure_DoesNotStampTimestamps` |

---

## 8. データモデル層の課題（`wants.md` との関係）

| # | 課題 | 現状 |
|---|---|---|
| DM1 | **`cellSizeMm != 500` を「破損」として退避する前方互換の罠**（§3.8） | セルサイズを変えると旧ワールドが一覧から消える（データは `corrupt/` に残る）。仕様変更前に「移行」か「非対応扱い」かを決める必要がある |
| DM2 | **`IWorldClock` が `Core/Storage` にある**（名前空間は `Mrocks.Platform`） | 設計書 §1.1.1（`01`）のとおり意図的な逸脱。ただし `Platform.Abstractions` を参照しない層からも見えるので「時刻はプラットフォーム固有」という理解とはずれる |
| DM3 | **`WorldSession.BeginRestored` 直後に `DiscardChanges` すると空ワールドへ戻る** | 現状の遷移では到達しない（復元直後に破棄する経路が無い）。到達可能にするなら「保存済み = 仮想スナップショット」をユーザーに説明する必要がある |
| DM4 | **スキップした不正ブロックの件数を UI に出していない** | `LoadResult.Message` に載り、`WorldRenderer.SkippedIndices` にも残るが、`StatusBanner` へは流していない |
| DM5 | **`BlockEdgeMeters` が実装で使われていない** | 辺の指定は `Int3 SizeCells`（セル数）で行い、`BlockEdgeMeters` は enum として残っているだけ。`BlockEdgeMetersExtensions`（6 段階の列挙）も未実装。UI は `BlockSpec.MinCellsPerAxis..MaxCellsPerAxis` から直接生成する |
