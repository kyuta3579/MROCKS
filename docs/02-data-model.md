# 02 — データモデル / 保存形式 / グリッド座標系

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

        /// セル数を物理長(m)へ。
        public static float CellsToMeters(int cells) => cells * CellSizeMeters;

        /// 物理長(m)が仕様内か。
        public static bool IsValidEdgeMeters(float meters)
            => meters >= MinCellsPerAxis * CellSizeMeters
            && meters <= MaxCellsPerAxis * CellSizeMeters;
    }

    public static class GridSpec
    {
        public const float CellSizeMeters = BlockSpec.CellSizeMeters;

        /// グリッド表示の範囲（原点セル基準）。X/Z は ±10 セル、Y は 0..6 セル。
        public const int DisplayHalfCellsX = 10;   // ±5.0m
        public const int DisplayHalfCellsZ = 10;   // ±5.0m
        public const int DisplayCellsY = 6;        // 0..3.0m（線は 7 本）

        /// 永続化フォーマットのセルサイズ。仕様変更の検出に使う。
        public const int CellSizeMillimeters = 500;
    }
}
```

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
        /// 最小コーナーのセル座標。床面に接する面が基準（§5.2）。
        /// Y = 0 が床。
        public Int3 Cell = Int3.Zero;

        /// 各軸のセル数。1..6（0.5m..3.0m）。物理長 = セル数 * 0.5m。
        public Int3 SizeCells = new Int3(1, 1, 1);

        public BlockColorId Color = BlockColorId.Green;

        /// 透明度 0..100（%）。0 = 完全透明、100 = 不透明。
        public int AlphaPercent = 100;

        // ---- 派生値（保存しない） ----

        public bool IsValid()
            => SizeCells.X >= Spec.BlockSpec.MinCellsPerAxis
            && SizeCells.X <= Spec.BlockSpec.MaxCellsPerAxis
            && SizeCells.Y >= Spec.BlockSpec.MinCellsPerAxis
            && SizeCells.Y <= Spec.BlockSpec.MaxCellsPerAxis
            && SizeCells.Z >= Spec.BlockSpec.MinCellsPerAxis
            && SizeCells.Z <= Spec.BlockSpec.MaxCellsPerAxis
            && Cell.Y >= 0
            && AlphaPercent >= Spec.BlockSpec.MinAlphaPercent
            && AlphaPercent <= Spec.BlockSpec.MaxAlphaPercent
            && Enum.IsDefined(typeof(BlockColorId), Color);

        public float Alpha01 => AlphaPercent / 100f;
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

### 1.4 グリッドフレーム

```csharp
namespace Mrocks.Core.Grid
{
    using System;
    using UnityEngine;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// ワールドの座標系。
    /// Origin は「ユーザーが立つ床の位置」= 頭の XZ を床 (y=0) へ落とした点。
    /// YawDegrees は MVP では 0 固定（ワールド軸 = アプリ起動時の正面）。
    [Serializable]
    public struct GridFrame
    {
        public Vector3 Origin;
        public float YawDegrees;

        public static GridFrame Default => new GridFrame
        {
            Origin = Vector3.zero,
            YawDegrees = 0f
        };

        public static GridFrame AtFeet(Vector3 headPosition, float yawDegrees = 0f)
            => new GridFrame
            {
                // 床は tracking space の y=0（OVRManager._trackingOriginType = FloorLevel）
                Origin = new Vector3(headPosition.x, 0f, headPosition.z),
                YawDegrees = yawDegrees
            };

        /// ワールド座標 → フレームローカル座標（回転のみ打ち消す）。
        public Vector3 WorldToLocal(Vector3 world)
            => Quaternion.Euler(0f, -YawDegrees, 0f) * (world - Origin);

        /// フレームローカル座標 → ワールド座標。
        public Vector3 LocalToWorld(Vector3 local)
            => Origin + Quaternion.Euler(0f, YawDegrees, 0f) * local;

        /// セル座標 → そのセルの最小コーナーのワールド座標。
        public Vector3 CellMinToWorld(Int3 cell)
            => LocalToWorld(new Vector3(
                cell.X * GridSpec.CellSizeMeters,
                cell.Y * GridSpec.CellSizeMeters,
                cell.Z * GridSpec.CellSizeMeters));

        /// セル座標 + セル数 → 直方体の中心のワールド座標（描画 Transform 用）。
        public Vector3 CellCenterToWorld(Int3 cell, Int3 sizeCells)
            => LocalToWorld(new Vector3(
                (cell.X + sizeCells.X * 0.5f) * GridSpec.CellSizeMeters,
                (cell.Y + sizeCells.Y * 0.5f) * GridSpec.CellSizeMeters,
                (cell.Z + sizeCells.Z * 0.5f) * GridSpec.CellSizeMeters));
    }
}
```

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
> **要確認（Q8）:** この 9 色は暫定値。ブランドカラーが決まれば差し替える（`PaletteSpec` の 1 箇所のみ変更すれば全 UI に反映される設計）。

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

### 2.2 ワールド → セル（スナップ）

```
local  = R(-yaw) * (worldHit - origin)
cell.x = floor(local.x / 0.5)
cell.y = floor(local.y / 0.5)
cell.z = floor(local.z / 0.5)
if (clampToFloor) cell.y = max(cell.y, 0)
```

- **床クランプ**は既定で ON。深度ノイズで床下を指した場合にブロックが床下へ埋まるのを防ぐ。
- X/Z はクランプしない（原点より後ろ・左右にも置ける）。
- 配置するブロックのサイズが 1 セルを超える場合、**`cell` を最小コーナーとして +X/+Y/+Z 方向へ伸ばす**（中心合わせしない）。プレビューで見えるので予測可能。UX 上の非対称性は `00-index.md` Q2 系の課題として記録。

```csharp
namespace Mrocks.Core.Grid
{
    using UnityEngine;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    public static class GridSnapper
    {
        /// レイのヒット点 → 配置するブロックの最小コーナーセル。
        public static Int3 SnapMinCell(GridFrame frame, Vector3 worldHit, bool clampToFloor = true)
        {
            Vector3 local = frame.WorldToLocal(worldHit);
            int Cell(float v) => Mathf.FloorToInt(v / GridSpec.CellSizeMeters);

            var cell = new Int3(Cell(local.x), Cell(local.y), Cell(local.z));
            if (clampToFloor && cell.Y < 0) cell.Y = 0;
            return cell;
        }
    }
}
```

> `Mathf.FloorToInt` は負値でも正しく床方向へ丸める（`-0.72 / 0.5 = -1.44` → `-2`）。`(int)` キャストは 0 方向へ切り捨てるので**使わない**。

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

### 3.6 原子的書き込み

```
1. {target}.tmp に書く（File.WriteAllText）
2. target が存在する場合:
   a. File.Replace(tmp, target, backup: null) を試す
   b. 例外（Android の一部 FS / ストレージ不足）なら
      File.Delete(target); File.Move(tmp, target);
3. 失敗時は tmp を削除し、例外を呼び出し元へ返す
```

- `File.Replace` は Android でも概ね動作するが、保証しない（未確認）。フォールバックを必須にする。
- 書込中に電源断が起きても、`worlds/` には**旧ファイルか新ファイルのどちらか**しか残らない。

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

読込手順と分岐:

```
1. File.Exists チェック                  → 無ければ「見つかりません」
2. File.ReadAllText                      → IOException → 「読み込めません」
3. JsonUtility.FromJson<WorldFileModel>  → ArgumentException → 破損
4. 構造検証（下記）                       → 失敗 → 破損
5. WorldMigration.Migrate                → null → 「非対応 or 破損」
6. 各 BlockData.IsValid()                → 失敗 → 破損（該当 index をログ）
```

構造検証の必須項目:
- `schemaVersion >= 1`
- `grid != null && grid.cellSizeMm == 500`
- `blocks != null && blocks.Length <= 20000`（上限。超えたら拒否）
- `world.id` が空でない
- `originMm` の各成分が `-100000..100000`

**破損を検出したときの動作（データを消さない）:**
1. ファイルを `MROCKS/corrupt/{id}.{timestamp}.broken.json` に**移動**（コピーではなく移動。元の場所からは消える）。
2. `WorldRepository.Load` は `LoadResult.Corrupt(path)` を返す。
3. UI は `StartupMenu` に留まり、`StatusBanner` に「ワールド '<id>' を読み込めませんでした。ファイルは corrupt/ に退避しました。」を出す。
4. **自動削除・自動上書きは一切しない。**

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
    }
}
```

### 3.9 `WorldRepository` のシグネチャ

```csharp
namespace Mrocks.Core.Storage
{
    public sealed class WorldRepository
    {
        public WorldRepository(string persistentDataPath, IWorldClock clock);

        public string WorldsDirectory { get; }
        public string AutosaveDirectory { get; }

        /// 一覧（modifiedUtc 降順）。壊れたファイルはスキップし、理由を out で返す。
        public System.Collections.Generic.IReadOnlyList<WorldSummary> ListWorlds(out string[] warnings);

        public LoadResult Load(string worldId);

        /// 原子的書き込み。成功で true。
        public bool Save(Model.WorldData world, out string error);

        /// OS 中断時の復旧用。worlds/ には書かない。
        public bool SaveAutosave(Model.WorldData world, out string error);

        public bool TryLoadAutosave(string worldId, out Model.WorldData world);

        public bool Delete(string worldId, out string error);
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

        /// 最後に保存した内容のハッシュ。現在のハッシュと比較して IsDirty を出す。
        private string _savedFingerprint;
        public bool IsDirty => Fingerprint() != _savedFingerprint;

        public event System.Action Changed;
        public event System.Action DirtyChanged;

        public void BeginNew(Model.WorldData world);
        public void BeginLoaded(Model.WorldData world);

        public bool TryAddBlock(Model.BlockData block, out string reason);
        public bool TryRemoveBlockAt(int index);

        public void MarkSaved();
        public void DiscardChanges();   // 最後に保存した内容へ戻す（メモリのみ）

        private string Fingerprint();
    }
}
```

**`IsDirty` を bool フィールドで持たず、指紋比較にする理由:**
- 「配置して削除して元に戻した」ケースで「未保存だが差分なし」を正しく扱える（警告を出さない）。
- 実装は `Blocks` を走査してハッシュ（FNV-1a など）を計算。ブロック数上限 20000 なら 1 回の走査は十分軽い。毎フレームではなく**変更イベント時のみ**計算する。

**指紋に含めるもの:** `Frame.Origin`, `Frame.YawDegrees`, `Blocks` の全フィールド（順序込み）。
**含めないもの:** `ModifiedUtc`, `DisplayName`（名前変更機能が無いため）。

`DirtyChanged` は `IsDirty` の値が**変わったときだけ**発火する（`00-index.md` §5.2 のテスト対象）。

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
  Quantize(v) = floor(v / 0.5 + 0.5)             // 各軸。半端は +∞ 方向へ
cellNew = cellOld + delta
```

```csharp
namespace Mrocks.Core.Grid
{
    using UnityEngine;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    public static class GridRebase
    {
        /// 旧原点でのセル座標を、新原点でのセル座標へ変換する。
        /// 前提: YawDegrees は old/new で同一。違えば例外（§5.5）。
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
            int Q(float v) => Mathf.FloorToInt(v / GridSpec.CellSizeMeters + 0.5f);
            return new Int3(Q(d.x), Q(d.y), Q(d.z));
        }
    }
}
```

**丸め規則を `Mathf.Floor(v + 0.5f)` にする理由:**
`Mathf.Round` は **banker's rounding**（`.5` を偶数へ丸める）で、`Mathf.Round(0.5f) == 0`、`Mathf.Round(1.5f) == 2` のように非対称。テストの期待値が書きにくく、ユーザーから見て挙動が説明できない。`floor(v + 0.5)` は常に +∞ 方向で対称性が明文で決まる。

### 5.3 実装シーケンス（副作用の順序）

```
1. headPosition = CenterEyeAnchor.position            （OVRCameraRig から取得）
2. newOrigin = (headPosition.x, 0, headPosition.z)
3. delta = GridRebase.CellDelta(world.Frame.Origin, newOrigin, world.Frame.YawDegrees)
4. world.Frame.Origin = newOrigin                     （※ セル更新より先に）
5. foreach block in world.Blocks:
       block.Cell = block.Cell + delta
6. 変化がある場合のみ WorldSession.Changed を発火 → 再描画 + IsDirty 更新
7. グリッド線を新原点で再生成
```

- `delta` を先に計算してから原点を書き換える（順序を逆にすると `delta` が 0 になる）。
- `Cell.Y + delta.Y` が負になるケース: `delta.Y` は 0（`originNew.y = 0`、`originOld.y = 0`）なので発生しない。発生したら `LogError` してクランプ。

### 5.4 一様性の証明（テストで固定する性質）

旧セル `k`（整数）の旧ワールド位置（フレームローカル）は `k * c`（`c = 0.5`）。
新フレームでの相対ローカル位置は `d + k*c`（`d = originOld - originNew` のローカル表現）。

```
cellNew = floor((d + k*c) / c + 0.5)
        = floor(d/c + k + 0.5)
        = k + floor(d/c + 0.5)        ∵ k は整数
        = k + delta
```

→ **`delta` は `k` に依存しない。** よって全ブロックが同じセル差分を受け、ワールド上の変位も同一:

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

読込んだ `WorldData` からシーンを組み立てる手順。

```
1. WorldRoot/Blocks の子をすべて破棄（プールへ返却）
2. world.Frame を GridFrame として採用
3. グリッド線を Frame に合わせて再生成
4. foreach block in world.Blocks:
     if (!block.IsValid()) → ログして**スキップ**（ワールド全体は捨てない）
     view = BlockViewPool.Rent()
     view.transform.position   = Frame.CellCenterToWorld(block.Cell, block.SizeCells)
     view.transform.rotation   = Quaternion.Euler(0, Frame.YawDegrees, 0)
     view.transform.localScale = (Vector3)block.SizeCells * 0.5f   // 1m Cube プレハブ
     view.SetMaterial(block.Color, block.Alpha01)
5. 原点マーカー（床の十字）を Frame.Origin に置く
```

- **不正なブロックはスキップして続行する。** 1 個の壊れたブロックでワールド全体が読めなくなるのは UX が悪い。スキップ件数は `StatusBanner` に出す。
- `Transform.localScale` でサイズを表現するため、プレハブは **1m の Cube**（`PrimitiveType.Cube`）を基本にする。非一様スケールによるライティングの破綻は MVP では許容（課題）。

---

## 7. データモデルの不変条件（テストで固定する）

| ID | 不変条件 |
|---|---|
| D1 | `BlockSpec.CellSizeMeters == 0.5f` |
| D2 | `MinCellsPerAxis == 1`, `MaxCellsPerAxis == 6` |
| D3 | `ColorCount == 9` かつ `Enum.GetValues<BlockColorId>().Length == 9` |
| D4 | `AlphaPercent` は `0..100` のみ有効（`-1`, `101` は `IsValid() == false`） |
| D5 | `size` は各軸 `1..6`。`0` や `7` は `IsValid() == false` |
| D6 | `cell.Y >= 0`。`-1` は `IsValid() == false` |
| D7 | 保存→読込の往復で `WorldData` の全フィールドが一致する（`originMm` はミリメートル整数として一致） |
| D8 | `Unknown` な `color` 文字列は `IsValid() == false`（`Enum.TryParse` 失敗） |
| D9 | `schemaVersion > 1` のファイルは `LoadStatus.UnsupportedVersion` を返し、`corrupt/` へ移動**しない** |
| D10 | 破損ファイルの読込は `LoadStatus.Corrupt` を返し、`corrupt/` に退避ファイルが存在する |
| D11 | `RebaseCell` は全ブロックに同一 `delta` を返す（2 個以上のブロックで検証） |
| D12 | `RebaseCell` 後のブロック間距離は保存前と一致する（`1e-4` 以内） |
| D13 | 原点再設定で `cell.Y` は変化しない |
| D14 | `YawDegrees` が異なるフレーム間の `RebaseCell` は `ArgumentException` |
| D15 | 同一 `WorldData` を 2 回保存しても内容が同一（`modifiedUtc` を除く） |
