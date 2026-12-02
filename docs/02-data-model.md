# 02 — データモデル / 保存形式 / グリッド座標系

> **本書の状態:** Phase 8（設計書同期）で実装に合わせて更新済み。**Phase 10〜15（2026-11-30）の変更を反映済み。**
> **2026-12-01 追加:** §1.4 に「床を `GridFrame` に入れない」決定、§2.4 に床面（`FloorRegion`）の座標系と配置可否の判定式、§3.10 に「床を保存しない」決定と将来手順。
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
        public Vector3 Origin;      // ユーザーが立つ床の点 (頭の X, 床の高さ, 頭の Z)
        public float YawDegrees;    // ワールド軸の Y 回転（度）。既定 0。★Phase 24 で 0 固定を解除

        /// <summary>床の高さの比較に使う許容値（m）。1mm。★Phase 23 で追加。</summary>
        public const float HeightEpsilonMeters = 1e-3f;

        public static GridFrame Default => new GridFrame { Origin = Vector3.zero, YawDegrees = 0f };

        /// <summary>tracking space の床（y=0）を床とみなす。既存互換・テスト用。★Phase 23 で役割を限定。</summary>
        public static GridFrame AtFeet(Vector3 headPosition, float yawDegrees = 0f);

        /// <summary>検出した床の高さを使う。XZ は頭、Y は <paramref name="floorHeightMeters"/>。★Phase 23 で追加。</summary>
        public static GridFrame AtFeetOnFloor(Vector3 headPosition, float floorHeightMeters, float yawDegrees = 0f);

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

> **`Origin` の y は「検出した床の高さ」（2026-12-01・Phase 23 で変更）。**
> `AtFeet` は頭の y を捨てて `0` を入れ、`AtFeetOnFloor` は第 2 引数の床の高さを入れる。
> `RebaseWorld` は `newOrigin.y` を**捨てない**。
>
> **なぜ変えたか（実測）:** `OVRManager._trackingOriginType = 1`（FloorLevel）なので tracking space の `y = 0` は
> 「**アプリ起動時の**基準の床（= ヘッドセットが決めた原点）」だが、**MRUK が返す床アンカーの `y` と一致する保証は無い**。
> Space Setup でスキャンした床は tracking space の原点に対して数十 cm ずれ得る。
> 実機で「置ける床面が実際の床より下になり、最初のブロックが沈む」という不具合が出た（`findings.md` §30）。
> 詳細は §2.1.2 を参照。
>
> **床は `GridFrame` に含めない（2026-12-01 決定・§2.4）。** 検出した床**ポリゴン**は `FloorRegion`（§2.4）が
> **ワールド座標で**保持する別の型であり、`GridFrame` には入れない。理由は §2.4.1 と §3.10 を参照。
> `GridFrame` は v1 のまま（`Origin` + `YawDegrees` の 2 フィールド）で、**保存形式も変えない**。
> **Phase 23 で変えたのは「`Origin.y` に何を入れるか」だけで、フィールド構成は変えていない。**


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
> **実装済み:** `Runtime/Core/Spec/PaletteSpec.cs`。`Hex(color)` / `Srgb(color)` / `Linear(color)` / `LinearWithAlpha(color, alphaPercent)` / `Count`。
> 9 色の hex は**添字 = `BlockColorId` の値**で並んでいる（`PaletteSpecTests.AllColors_AreDistinct` で固定）。
>
> **色名は `Core` に置かない（ローカライズ対応で移設 / `05-localization.md` §5）。**
> 日本語表示名 `PaletteSpec.DisplayNameJa` は **削除**し、`ja` / `en` の両方を
> `Mrocks.App.Localization.UiStrings.GetColorName(BlockColorId)` が返す（文字列 ID は `Palette_Color_*` の 9 個）。
> 理由: `MROCKS.Core` は UI の表示言語を知らない層であり、言語追加のたびに `Core` を触ることになるため。
> 固定先のテストも `PaletteSpecTests` から `UiStringTableTests`（ja / en の非空・非重複）へ移った。

---

## 2. グリッド座標系

### 2.1 座標系の定義

| 項目 | 定義 |
|---|---|
| 原点 | **ユーザーが立つ床の点。** `(頭の X, 検出した床の高さ, 頭の Z)`。床が未検出なら第 2 成分は `0`（tracking space の床）。**§2.1.2 を必ず読む** |
| 軸 | +X 右 / +Y 上 / +Z 前（Unity 標準）。**`YawDegrees` だけ Y 軸まわりに回せる**（§2.5） |
| セルサイズ | 0.5m |
| セル座標 | 整数。セル `(i,j,k)` は `[i*0.5, (i+1)*0.5) × [j*0.5, (j+1)*0.5) × [k*0.5, (k+1)*0.5)` を占める |
| ブロックの位置 | **最小コーナーのセル座標**（`BlockData.Cell`） |
| ブロックの Y 基準 | **底面基準**。`Cell.Y = 0` で底面が**フレームローカルの y = 0**（= `Origin.y` = 床）に一致する。中心基準ではない |
| `YawDegrees` | ワールド軸の Y 回転（度）。既定 `0`。**ツールパネルの「Z 軸を正面に」で HMD の水平 forward に合わせられる**（§2.5）。**`BlockData.Cell` は不変** |

**なぜ底面（最小コーナー）基準か:**
- 要件が「ユーザーが立つ床の位置を (0,0,0)」と定義しているため、`Cell.Y = 0` の底面が**床**に来るのが自然。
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
  **★Phase 23: Transform の y は `Origin.y`（= 床の高さ）になるので、線は現実の床の上に出る。** 式は変えない。
- `GridSpec.DisplayCellsY = 6` は**縦面廃止により現在未使用**（高さ方向の目安を戻すときの参照値）。
- **`wants.md` の「xyz それぞれで表示」との関係:** 縦面を廃止すると Y 軸方向の線は 0 本になる。
  実機で「縦面が視界を壁のように塞ぐ」指摘を受け、2026-11-29 のユーザー決定で床のみにした（`00-index.md` C9）。

### 2.1.2 `Origin.y` は「検出した床の高さ」（2026-12-01・Phase 23）

#### (a) 採用案（1 つに確定）

**採用: `GridFrame.Origin.y` = 「このワールドが基準にしている現実の床の、ワールド座標での高さ」。**
`Origin` の**意味**（= ユーザーが立つ床の点）は 2026-11-28 から変えていない。変えたのは **y に何を入れるか**だけ。

| 案 | 内容 | 判定 |
|---|---|---|
| **A（採用）** | `Origin.y` = 検出した床の高さ（`FloorRegion.HeightMeters`）。未検出なら `0` | **採用。** `Origin` = 床の点という既存の意味を保ったまま、実測と一致させる |
| B | `Origin.y` は `0` のまま、描画時だけ `Origin.y + floor.HeightMeters` を足す | **却下。** オフセットが「描画」「スナップ」「再配置」「保存」の 4 か所に散る。1 か所忘れると**ブロックと当たり判定がずれる**（`findings.md` §30 と同じ種類のバグを 4 倍作る） |
| C | 部屋の床を MRUK のアンカー座標系にし、`GridFrame` をアンカー相対にする | **却下。** 保存形式が v2 になり（§2.4.1 の案 B と同じ理由）、`MRUK.EnableWorldLock = false`（`01` §5.8.5）と `GridRebase` の「並進のみ・一様」保証の前提も崩れる |
| D | tracking space の座標系を MRUK に合わせて**動かす**（`TrackingSpaceOffset` を書く） | **却下。** `EnableWorldLock` を `false` にしている理由（`01` §5.8.5）と正面から衝突する。`TrackingSpace` を動かすと `CenterEyeAnchor` が動き、保存済みの `Origin.x` / `Origin.z` までずれる |

**案 A が「不具合の本体を 1 行で直す」理由:** 現状は 4 か所（`AppRoot.GetHeadPosition` /
`GridFrame.AtFeet` / `GridRebase.RebaseWorld` / `GridSnapper.clampToFloor` の基準）が
**それぞれ独立に「床 = y 0」と決め打ちしている**。これを `Origin.y` 1 か所に集約する。

#### (b) `wants.md` の「(0,0,0)」との整合 — **矛盾しない（解釈 A を採用）**

`wants.md`: 「ユーザーの位置を原点として、0.5m刻みで配置することが出来ます」「ユーザーが立つ床の位置を、(x, y, z) = (0, 0, 0)とする、という意味です」

| 解釈 | 内容 | 判定 |
|---|---|---|
| **A（採用）** | **(0,0,0) は「`GridFrame` のフレームローカル座標の原点」の意味。** ワールド座標では `Origin`（= 床の点）に一致する。`Origin.y` が 0 でなくても、「ユーザーが立つ床の点がフレームローカルの (0,0,0)」であることは厳密に成り立つ | **採用。** 要件の主眼は「**どこを基準にするか**」であり、基準点がワールド座標のどこにあるかではない。`wants.md` は同じ段落で「ユーザーが立つ**床の位置**を…とする」と書いており、基準は**床**であって y=0 平面ではない |
| B | ワールド座標でも y = 0 でなければならない | **却下。** これを守ると「床が y = 0 に無い部屋では、ユーザーが立つ床の点を原点にできない」。**要件の「ユーザーが立つ床の位置を原点にする」に反する。** また tracking space の y=0 はヘッドセットが起動時に決める値で、現実の床と一致する保証が無い（実測でずれた） |

**結論:** 解釈 A。`wants.md` との矛盾は無い。
むしろ**解釈 B を採ると要件違反になる**（床の点を原点にできなくなる）。
利用者に見える挙動（「立っている床が基準。ブロックは 0.5m 刻み」）は A でも B でも同じで、
A のほうが**現実の床に一致する**。

#### (c) `GridFrame.Default` は **y = 0 のまま**（変えない）

| 理由 | 内容 |
|---|---|
| テストの基準を動かさない | `GridFrame.Default` を参照するテストは **20 ファイル以上**（`PlacementReachabilityTests` / `DeleteHighlightTests` / `WorldRendererTests` / `SceneSmokeTests` など）。`Default` は「原点 (0,0,0)・yaw 0」という**抽象的な基準**であり、現実の床とは無関係 |
| 意味の分離 | `Default` は「まだ何も検出していないときの座標系」、`AtFeet` / `AtFeetOnFloor` は「現実から作る座標系」。混ぜない |
| `WorldData.Frame` の初期値 | `WorldData.Frame = GridFrame.Default`（フィールド初期化子）。読込前・生成前の一時状態として妥当 |

#### (d) `AtFeet` の扱い（シグネチャ）

| メソッド | 役割 | 実装 |
|---|---|---|
| `GridFrame.AtFeet(Vector3 headPosition, float yawDegrees = 0f)` | **既存のまま残す。** y は `0`（tracking space の床）。テストと後方互換のため | `Origin = (head.x, 0f, head.z)` |
| `GridFrame.AtFeetOnFloor(Vector3 headPosition, float floorHeightMeters, float yawDegrees = 0f)` | **新規（Phase 23）。** y に検出した床の高さを入れる。**本番（`AppRoot.CreateNewWorld`）はこちらを使う** | `Origin = (head.x, SanitizeHeight(floorHeightMeters), head.z)` |

- **既存 `AtFeet` を書き換えない理由:** 既存テスト `GridSnapperTests.Frame_AtFeet_DropsY` が
  「`AtFeet` は y を捨てる」を固定している。**その契約は今も正しい**（tracking space の床を返す関数としては正しい）。
  本番が使う関数を**明示的に分ける**ことで、「どちらが現実の床か」をコードで読めるようにする。
- **`SanitizeHeight`:** `float.IsNaN` / `IsInfinity` は `0` に落とす（`FloorRegion.Create` と同じ扱い）。
  壊れた床データでワールド全体が NaN になると、**ブロックが 1 個も描画されない**（`findings.md` §22 と同種の障害）。
- **オーバーロードにしなかった理由:** `AtFeet(head)` と `AtFeet(head, 0f)` が同じ形になり、
  「yaw を渡したつもりが床の高さになる」取り違えを型で防げない。**名前を分ける。**

#### (e) 保存形式への影響 — **スキーマ変更なし（v1 のまま）**（実測済み）

| 項目 | 実測 | 結論 |
|---|---|---|
| `WorldFileModel.GridDto.originMm` | **`Vec3Int`（x / y / z の 3 成分）**（`WorldFileModel.cs` L36–49） | **`Origin.y` は既に往復できる。** フィールドを足さない |
| `WorldFileMapper.ToMillimeters(Vector3)` | `x` / `y` / `z` をすべて `RoundToInt(m * 1000f)`（L283–289） | y も mm 整数で保存される |
| `WorldFileMapper.FromMillimeters(Vec3Int)` | 3 成分をすべて `/ 1000f`（L276–277） | y も復元される |
| `WorldFileMapper.HasValidStructure` | `originMm` の **3 成分すべて**を `MaxOriginMillimeters`（100000 = ±100m）で検査（L156–163） | **y も範囲検査済み。** 追加の検証は不要（`H` は実用上 ±3m 程度） |
| `WorldSession.RecalculateFingerprintOf` | `Origin.y` を**既にハッシュに含めている**（L253） | **`IsDirty` も自動で正しくなる。** `Origin.y` が変われば未保存になる（正しい） |

> **結論: `schemaVersion = 1` のまま。`WorldMigration` に分岐を足さない。`WorldFileModel` を変更しない。**
> `originMm.y` は**これまで常に `0` が書かれていた**（`AtFeet` と `RebaseWorld` が 0 に落としていたため）。
> 今後は検出した床の高さが入る。

#### (f) 既存の保存済みワールド（`originMm.y == 0`）を読んだときの挙動 — **そのまま採用する（移行しない）**

| ケース | 挙動 | 判断 |
|---|---|---|
| **`originMm.y == 0` のワールドを読む** | `Frame.Origin.y = 0` で復元され、その高さが**そのまま使われる**。ブロックは `Cell.Y = 0` の底面が `y = 0` に来る | **採用（移行しない）。** 「保存された `Origin` = 保存したときの現実の床の点」という意味を**全ワールドで一貫**させる。`y == 0` を「未設定」として検出値で上書きすると、**保存済みブロックが読み込みのたびに上下する**（同じファイルが環境で違う高さになる） |
| 上記ワールドを、床が `y = -0.12m` の部屋で開く | ブロックは現実の床より **12cm 浮く** | **既知の制約として受け入れる。** `x` / `z` でも同じ問題が起きる（別の tracking space で開けば数 cm〜数十 cm ずれる）。**利用者には「原点を再設定」で直せる**（§5）。マニュアルに 1 行足す |
| 新規作成（`AppRoot.CreateNewWorld`） | `AtFeetOnFloor(head, floorService.Floor.HeightMeters)` で**検出した床の高さ**が入る | 新規は常に現実と一致する |

> **なぜ「`y == 0` を未設定として自動補正」しないか:** 補正すると `originMm.y == 0` が
> 「本当に床が y=0 だった」なのか「旧バージョンが書いた 0」なのかを**判別できない**。
> 判別するには `schemaVersion` を上げる（v2）必要があり、`v1` のデータを壊さない原則（§3.10.1 の 4）に反する。
> **「原点再設定」という既存の操作で解決できる**ので、移行を作らない。

#### (g) `FloorRegion.HeightMeters` と `GridFrame.Origin.y` の二重管理 — **`GridFrame.Origin.y` を正とする**

| 型 | 役割 | 更新契機 | 消費する場所 |
|---|---|---|---|
| **`GridFrame.Origin.y`（正）** | **ワールドの基準の高さ。** ブロックの配置・描画・再配置・保存のすべてがこれ 1 つを見る | 新規作成時 / 原点再設定時 / 読込時（保存値） | `GridSnapper`（クランプ基準）/ `WorldRenderPlanner`（`CellCenterToWorld`）/ `GridLineRenderer`（Transform）/ `OriginMarkerRenderer`（Transform）/ `BlockPlacementPlanner`（床平面との交点）/ `WorldFileMapper` |
| `FloorRegion.HeightMeters`（**診断用**） | 「**そのとき取得した**床アンカーの高さ」。検出のたびに更新される観測値 | `IFloorSurfaceProvider.Refresh` | **`FloorSurfaceSnapshot.Fingerprint`（変更検出）/ ログ / `ToString()` のみ。** 配置・描画の計算には**使わない** |

**二重管理にしない理由と、それでも 2 つ持つ理由:**

| 論点 | 結論 |
|---|---|
| なぜ `FloorRegion.HeightMeters` を消さないか | **指紋（`FloorSurfaceSnapshot.ComputeFingerprint`）が高さを含む**（`FloorSurfaceSnapshot.cs` L92）。消すと「床の高さだけが変わった」ことを検出できず、グリッドと床の判定が古いまま残る。**また診断ログで「検出した床の高さ」と「ワールドが採用している高さ」を比べられる**（今回の不具合の再発検出に要る） |
| なぜ `FloorRegion.HeightMeters` を配置に使わないか | 床は**検出のたびに変わり得る**（`RoomUpdatedEvent`）。配置のたびに `floor.HeightMeters` を読むと、**セッション中に床が再検出された瞬間にワールド全体が上下する**。`GridFrame` は「ワールドの事実」なので、**明示操作（新規作成 / 原点再設定）でのみ動く** |
| 両者が食い違ったらどちらが勝つか | **`GridFrame.Origin.y` が常に勝つ。** `FloorRegion.HeightMeters` は「観測値」であり、`GridFrame` を書き換える権限を持たない |
| 食い違いを検出したらどうするか | **`1mm`（`GridFrame.HeightEpsilonMeters`）を超えたら `Log`（1 回だけ）。自動補正はしない。** 補正すると「勝手にワールドが動く」ことになり、`wants.md` の「原点再設定で明示的に動かす」操作と衝突する |

> **`FloorSurfaceService.OnFloorChanged` は `GridFrame` を書き換えない。** 現状どおり
> `WorldRenderer.SetFloor(floor)` に渡すだけ（グリッドのクリップ形状と配置可否に使う）。
> **`GridFrame.Origin.y` を書くのは次の 3 か所だけ**に限定する:
> ① `AppRoot.CreateNewWorld`（`AtFeetOnFloor`）② `GridRebase.RebaseWorld`（明示操作）③ 読込（保存値の復元）。
> **`FloorSurfaceService` / `IFloorSurfaceProvider` / `WorldRenderer` は `Origin.y` を書かない。**


### 2.2 ワールド → セル（スナップ）


```
local  = R(-yaw) * (worldHit - origin)
cell.x = floor(local.x / 0.5 + SnapEpsilonCells)     ← 実装
cell.y = floor(local.y / 0.5 + SnapEpsilonCells)
cell.z = floor(local.z / 0.5 + SnapEpsilonCells)
if (clampToFloor) cell.y = max(cell.y, 0)
```

- **床クランプは既定で ON。** 深度ノイズで床下を指した場合にブロックが床下へ埋まるのを防ぐ。
- **`clampToFloor` の「床」は `frame.Origin.y`（= フレームローカルの y=0）である（Phase 23 で意味を確定）。**
  `local` は `worldHit - Origin` なので、`cell.Y >= 0` は「**`Origin.y` より下に置かない**」を意味する。
  `Origin.y` が検出した床の高さ（§2.1.2）なので、**「現実の床より下に置かない」が自動的に成り立つ。**
  → **`clampToFloor` のシグネチャも実装も変えない。** 変わるのは `Origin.y` の中身だけ（§2.1.2）。
- X/Z はクランプしない（原点より後ろ・左右にも置ける）。
- 配置するブロックのサイズが 1 セルを超える場合、**`cell` を最小コーナーとして +X/+Y/+Z 方向へ伸ばす**（中心合わせしない）。プレビューで見えるので予測可能。UX 上の非対称性は `00-index.md` Q2 系の課題として記録。

```csharp
namespace Mrocks.Core.Grid
{
    public static class GridSnapper
    {
        /// レイのヒット点 → 配置するブロックの最小コーナーセル。
        /// ★Phase 23: シグネチャ・実装とも変更しない。「床」の基準は frame.Origin.y が持つ。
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

**「`clampToFloor` の基準を `floor.HeightMeters` にする」案を採らなかった理由（Phase 23）:**

| 案 | 内容 | 判定 |
|---|---|---|
| **A（採用）** | 基準は `frame.Origin.y`（フレームローカル y=0） | **採用。** 「床より下に置かない」は**フレームローカルの話**。`Origin.y` が床なので、`cell.Y >= 0` がそのまま「床より下に置かない」になる。`FloorRegion` を渡す必要が無く、`BlockPlacementPlanner.Resolve` の既存シグネチャ（`floor == null` でも動く）を壊さない |
| B | `floor.HeightMeters` を基準にする（`SnapMinCell(frame, hit, floorHeight, clamp)`） | **却下。** ① `FloorRegion` を渡さない既存 24 テストの意味が変わる ② 床がセッション中に再検出されると**クランプ境界が動く**（= ワールドが勝手に上下する） ③ `frame.Origin.y` と `floor.HeightMeters` が食い違ったときの優先順位がもう 1 か所増える（§2.1.2 (g) の一元化に反する） |

> **既存テストへの影響:** `BlockPlacementTests.Resolve_ClampsToFloor`（`_frame = Origin(0,0,0)`）は
> `clampToFloor` の**意味が変わらない**ので**無変更で通る**。`GridSnapperTests.Snap_ClampsBelowFloor` /
> `Snap_DoesNotClampBelowFloor_WhenDisabled` も `GridFrame.Default`（y=0）なので**無変更で通る**。
> **`Origin.y != 0` のクランプは新しいテストで固定する**（`§7` の D27）。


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

> **★Phase 23:** この式は `origin` の y を含む。`origin.y` が検出した床の高さ（§2.1.2）なので、
> `cell.Y = 0` のブロックの底面は**現実の床**に来る。**式は 1 文字も変えない。**
> `GridFrame.CellMinToWorld` / `CellCenterToWorld` が `Origin` をそのまま足していることが根拠
> （`GridFrame.cs` L42–53）。**描画側（`WorldRenderer` / `GridLineRenderer` / `OriginMarkerRenderer`）も
> `frame.Origin` を使っているので自動で追随する**（`findings.md` §30.3 の確認 3 の答え: 使っている）。


---

### 2.4 床面（検出した床ポリゴン）の座標系 — 2026-12-01 追加

要求「表示するグリッドを、検知した床面に合わせる」「ブロックを置ける場所を検知した床面と配置済みブロックに接する場所に限定する」のための型。
**設計の核は「床は `GridFrame` に入れない」こと。**

#### 2.4.1 床を `GridFrame` に入れない理由

| 案 | 内容 | 判定 |
|---|---|---|
| **A（採用）** | 床ポリゴンを **ワールド座標の `FloorRegion`** として別に持ち、`GridFrame` は v1 のまま | **採用。** 保存形式を変えない。原点再設定で床を再計算する必要がない（現実の床は動かない） |
| B | `GridFrame` に `FloorPolygonLocal` を足す（フレームローカル） | **却下。** 原点再設定のたびにポリゴンを回転・平行移動し直す必要があり、`GridRebase` の「並進のみ・一様」保証（§5.4）に新しい前提が増える。保存形式も v2 になる |
| C | 床を保存する（ワールド座標のまま v2 スキーマ） | **却下。** 別の部屋で読むと床が現実と一致しない。§3.4 の「別の部屋で読むと壊れる」を自分から作ることになる |

**要点:** 「現実の床」は**ユーザーが立っている部屋に属する事実**であり、「ワールド（ブロックの集合）」に属する事実ではない。
`GridFrame.Origin` は「ユーザーがその瞬間に立っている点」で、原点再設定で動く。床は動かない。**寿命が違うものを同じ型に入れない。**

#### 2.4.2 `FloorRegion`（ワールド座標・読み取り専用）

```csharp
namespace Mrocks.Core.Grid
{
    /// <summary>
    /// 検出した床面（1 枚の水平多角形）。<b>ワールド座標</b>で持つ。
    /// 設計 02 §2.4 / 03 §1.6.4 / 04 T20。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜワールド座標か:</b>「現実の床」は原点再設定で動かない。フレームローカルで持つと
    /// 原点再設定のたびに回転・平行移動が必要になり、<see cref="GridRebase"/> の
    /// 「全ブロック一様移動」の前提（§5.4）に余計な条件が増える。
    /// </para>
    /// <para>
    /// <b>高さは持たない。</b>床は水平（<c>Normal</c> は上向き）とみなし、<c>HeightMeters</c> だけ持つ。
    /// Quest の Scene API（MRUK の床アンカー）は水平面を返す。
    /// </para>
    /// <para>
    /// <b>不変（イミュータブル）として扱う。</b>プラットフォーム実装が作った配列をそのまま公開せず、
    /// コピーを保持する。呼び出し側は書き換えない（読み取り専用の <see cref="System.Collections.Generic.IReadOnlyList{T}"/>）。
    /// </para>
    /// </remarks>
    public sealed class FloorRegion
    {
        /// <summary>
        /// 床の高さ（ワールド y, m）。<b>診断用の観測値</b>（§2.1.2 (g)）。
        /// 配置・描画の基準は <see cref="GridFrame.Origin"/>.y であり、こちらではない。
        /// </summary>
        public float HeightMeters { get; }


        /// <summary>
        /// 床の輪郭（ワールド XZ）。<b>時計回り / 反時計回りは問わない</b>（内外判定は偶奇規則）。
        /// 3 点未満なら「床が無い」を意味する（<see cref="IsValid"/> が false）。
        /// </summary>
        public System.Collections.Generic.IReadOnlyList<UnityEngine.Vector2> BoundaryXZ { get; }

        /// <summary>
        /// セルの 4 隅のうち床の内側にあるものの数（0〜4）。<b>「一部だけはみ出す」と「全部が外」を分けるのに使う</b>
        /// （§2.4.5 の手順 4）。
        /// </summary>
        public int CountFootprintCornersInside(GridFrame frame, Model.Int3 cell, Model.Int3 sizeCells);

        /// <summary>
        /// 床の広がりの外接矩形（ワールド XZ）。グリッド線の走査範囲を決めるのに使う。
        /// </summary>
        public UnityEngine.Rect BoundsXZ { get; }

        /// <summary>この床が有効か（3 点以上の輪郭を持つか）。</summary>
        public bool IsValid => BoundaryXZ != null && BoundaryXZ.Count >= 3;

        private FloorRegion(float heightMeters, UnityEngine.Vector2[] boundaryXZ, UnityEngine.Rect boundsXZ);

        /// <summary>輪郭から作る。3 点未満・非有限値は「無効な床」として扱う（例外を投げない）。</summary>
        public static FloorRegion Create(float heightMeters,
            System.Collections.Generic.IReadOnlyList<UnityEngine.Vector2> boundaryXZ);

        /// <summary>ワールド XZ 点が床の内側か（境界上は<b>内側</b>）。§2.4.4</summary>
        public bool ContainsXZ(UnityEngine.Vector2 worldXZ);

        /// <summary>セルの水平範囲（最小コーナー + セル数）が床の内側に収まるか。§2.4.4</summary>
        public bool ContainsCellFootprint(GridFrame frame, Model.Int3 cell, Model.Int3 sizeCells);

        /// <summary>フォールバック（足下平面）。<see cref="FallbackHalfSizeMeters"/> の正方形。</summary>
        public static FloorRegion Fallback(UnityEngine.Vector3 feetPosition);

        /// <summary><see cref="Fallback"/> の半径（m）。±10m = <c>GridSpec.DisplayHalfStepsX * DisplayLineStepMeters</c>。</summary>
        public static float FallbackHalfSizeMeters { get; }

        public override string ToString();
    }
}
```

**戻り値・既定値の意味（実装者が迷わないための表）:**

| 項目 | 値 | 根拠 |
|---|---|---|
| `HeightMeters` | 検出成功時は床アンカーのワールド y。**フォールバック時は `0`（tracking space の床）** | **`0` のまま（Phase 23 で確認）。** `OVRManager._trackingOriginType = 1`（FloorLevel）なので tracking space の y=0 を「床」とみなすのは**フォールバックとしては正しい**（MRUK が無い環境では他に基準が無い）。`feetPosition.y`（頭の高さ）を使ってはいけない（§2.4.2 の実装注記） |
| `BoundaryXZ` | 検出成功時は床アンカーの輪郭をワールド XZ へ変換したもの。**フォールバック時は ±10m の正方形 4 点** | ユーザー決定 2026-11-30「足下平面（従来の y=0・頭の XZ）へフォールバック」と一致させる |
| `BoundsXZ` | 輪郭の外接矩形。**フォールバック時は `center = feet XZ` / `size = 20m × 20m`** | グリッド線の走査範囲 |
| 3 点未満 | `IsValid == false`。**`FloorRegion.Fallback` で置き換えるのは呼び出し側（`FloorSurfaceService`）の責務** | 「無効な床」と「フォールバックした床」を混同しない |
| 非有限値（NaN / Infinity）を含む | その点を捨てる。残りが 3 点未満なら無効 | 壊れた Scene データでアプリを止めない |

**★Phase 23: `HeightMeters` は配置・描画に使わない（§2.1.2 (g)）。** 使うのは
①`FloorSurfaceSnapshot.Fingerprint`（変更検出）②診断ログ ③`ToString()` の 3 つだけ。


> **`Rect` / `Vector2` を使う理由:** `Mrocks.Core` は `UnityEngine` の math（`Vector3` / `Quaternion`）を既に使っている
> （`GridFrame` が `Vector3` を持つ）。`Vector2` / `Rect` も同じ範囲で、ISDK・Meta SDK・uGUI には依存しない。
> **MRUK の型（`MRUKRoom` / `MRUKAnchor`）は Core に一切出さない。**

#### 2.4.3 ポリゴンの出どころ（プラットフォーム別・`Core` は知らない）

| 層 | 型 | 責務 |
|---|---|---|
| `MROCKS.Platform.Abstractions` | `IFloorSurfaceProvider`（新規） | 床を供給する interface。§`01` §5.8 |
| `MROCKS.Platform.Quest` | `MrukFloorSurfaceProvider`（新規） | `MRUK` から床ポリゴンを読む。**読むだけ**（削除・変更しない） |
| `MROCKS.App` | `FloorSurfaceService`（新規・純ロジック寄り） | provider の結果 + フォールバック判定 + トースト用の理由を保持 |
| `MROCKS.App` | `GridLineClipper`（新規・純関数） | 矩形の線分をポリゴンでクリップ。§`03` §1.6.5 |
| `MROCKS.App` / `MROCKS.Core` | `PlacementReachability`（新規・純ロジック） | 配置可否。§`03` §1.6.6 |

> **VisionOS / 汎用 OpenXR では `IFloorSurfaceProvider` の 2 実装目を足すだけ。** `Core` も `App` も無変更で済む
> （`IOcclusionProvider` と同じ差し替え方。§`01` §5.6）。

#### 2.4.4 内外判定（`ContainsXZ` / `ContainsCellFootprint`）

**アルゴリズム: 水平レイキャスト（crossing number）の偶奇規則。** 境界線上の点は**内側**として扱う。

```
ContainsXZ(p):
    1. p が BoundsXZ の外（境界含む外側の余白 0）なら false（早期棄却）
    2. inside = false
    3. 各辺 (a, b) について:
         (a.y > p.y) != (b.y > p.y) のとき
             xCross = a.x + (p.y - a.y) * (b.x - a.x) / (b.y - a.y)
             if p.x < xCross: inside = !inside
    4. 各辺 (a, b) について距離が OnBoundaryEpsilonMeters 以内なら true（= 境界は内側）
    5. return inside
```

| 定数（新規） | 値 | 置き場所 | 理由 |
|---|---|---|---|
| `FloorRegion.OnBoundaryEpsilonMeters` | `1e-4f`（0.1mm） | `FloorRegion` | 境界線上の点を「外」に落とすと、床の縁に沿ったセルが置けなくなる。`GridSpec.SnapEpsilonCells`（0.05mm）と**同じ桁**に揃える |
| `FloorRegion.MinBoundaryEdgeMeters` | `1e-3f`（1mm） | `FloorRegion` | 潰れた辺（長さ 0）を除く。除かないと `xCross` が NaN になる |

**セルの内外判定（`ContainsCellFootprint`）は「セルの水平 4 隅すべてが内側」を要求する。**

| 案 | 内容 | 判定 |
|---|---|---|
| **A（採用）** | **セルの 4 隅（`cell.X/Z` と `cell + size`）がすべて `ContainsXZ` を満たす** | **採用。** 「ブロックが床からはみ出さない」を保証する。境界上は内側扱い |
| B | セル中心だけを見る | 却下。中心が内側でも半分が床の外に出る。見た目と「置ける場所」が一致しない |
| C | 面積の過半が内側 | 却下。判定が重く、境界の挙動が説明できない（ユーザーに「なぜ置けないか」を言えない） |

> **`SnapEpsilonCells` を共有しない理由:** `SnapEpsilonCells` は「**セル境界ちょうどのヒットを 1 セル手前に落とさない**」ための
> セル単位の許容値（§2.2.1）。床の内外判定は**メートル単位の幾何**なので、`FloorRegion.OnBoundaryEpsilonMeters` を別に持つ。
> **同じ定数を流用すると、片方の都合で変更したときにもう片方の境界が動く**（`GridRebase` と `GridSnapper` が
> `SnapEpsilonCells` を共有しているのは「どちらもセル量子化」だから。床判定は量子化ではない）。

#### 2.4.5 配置可否の判定式（`PlacementReachability`）

**§`03` §1.6.6 が本体。ここではデータモデル側の契約だけ書く。**

```csharp
namespace Mrocks.Core.Grid
{
    /// <summary>1 セルにブロックを置けるか。設計 03 §1.6.6。</summary>
    public enum PlacementRejection
    {
        /// <summary>置ける。</summary>
        None = 0,

        /// <summary>床ポリゴンの内側でも、配置済みブロックの面の隣でもない。</summary>
        NotOnFloorOrAdjacent = 1,

        /// <summary>床の内側だが、ブロックの寸法が床からはみ出す。</summary>
        FootprintOutOfFloor = 2,

        /// <summary>配置済みブロックと重なる（<see cref="Model.BlockData.HasSameBounds"/> 以外の交差も含む）。</summary>
        OverlapsExistingBlock = 3
    }

    public static class PlacementReachability
    {
        /// <summary>
        /// セルに置けるかを判定する。<b>純関数</b>（床・ブロック集合・フレームを受け取るだけ）。
        /// </summary>
        /// <param name="frame">ワールドの座標系。</param>
        /// <param name="floor">現在の床（フォールバック済み）。null は「床なし」= 全拒否。</param>
        /// <param name="blocks">配置済みブロック（<see cref="Model.WorldData.Blocks"/>）。</param>
        /// <param name="cell">置きたい最小コーナーセル。</param>
        /// <param name="sizeCells">置きたい寸法（セル数）。</param>
        /// <param name="allowAdjacent">
        /// <c>true</c>（既定）なら「床の内側 <b>または</b> 既存ブロックに面で接する」を許可する。
        /// <b>ユーザー決定 2026-11-30「床ポリゴンの外にはみ出す『ブロックに接する配置』は許可する」はこの既定値で満たす。</b>
        /// <c>false</c> にすると「床の内側だけ」に狭める（テスト・将来の厳格モード用）。
        /// </param>
        public static PlacementRejection Evaluate(
            GridFrame frame,
            FloorRegion floor,
            System.Collections.Generic.IReadOnlyList<Model.BlockData> blocks,
            Model.Int3 cell,
            Model.Int3 sizeCells,
            bool allowAdjacent = true);
    }
}
```

**「ブロックに接する」の定義（`requireAdjacency` の判定）:**

| 案 | 内容 | 判定 |
|---|---|---|
| **A（採用）** | **6 方向の面で接する**（`cell ± 1` を軸ごとに動かした位置に、既存ブロックの**面**がある） | **採用。** Minecraft の「積む」は面で接する操作。斜め（辺・頂点だけ）は「浮いたブロック」に見える |
| B | 26 近傍（辺・頂点も含む） | 却下。辺で接するだけのブロックは重力を無視した浮遊に見え、`wants.md` の「現実空間で行う Minecraft」の見た目から外れる |
| C | 距離 `<= 0.5m`（中心間） | 却下。寸法が 1 セル超のブロックで誤判定する（3m のブロックの中心は 1.5m 先） |

**判定式（実装の順序。上から評価し、最初に該当した理由を返す）:**

```
1. floor == null || !floor.IsValid                        → NotOnFloorOrAdjacent
2. blocks を走査し、同じ領域（HasSameBounds）または交差する → OverlapsExistingBlock
     ※ 交差判定は「最小コーナーとセル数から作る AABB の重なり」。既存の HasSameBounds は完全一致のみ
3. insideCorners = floor.CountFootprintCornersInside(frame, cell, sizeCells)   ← 0..4
   inFloor      = insideCorners == 4
   adjacent     = ExistsFaceAdjacent(blocks, cell, sizeCells)                 ← 6 方向
4. insideCorners が 1..3（一部だけはみ出す）                → FootprintOutOfFloor
5. allowAdjacent なら (inFloor || adjacent)、そうでなければ inFloor
     → false なら NotOnFloorOrAdjacent
6. → None
```

> **手順 4 の切り分け:** `ContainsCellFootprint` は「4 隅すべてが内側」の真偽だけを返すので、
> 「一部だけはみ出す」と「全部が外」を区別するために **`FloorRegion.CountFootprintCornersInside` で 4 隅を個別に数える**。
> 0 個（全部が外）なら「床の外の接面配置」として手順 5 の `adjacent` で許可し、1〜3 個（一部だけはみ出す）なら
> `FootprintOutOfFloor`（置けない）。4 個なら `inFloor == true`。
> これはユーザー決定 2026-11-30「床の外へはみ出す接面配置は許可する」と「ブロックが床から半分はみ出すのは置かせない」の両立。

> **`SurfaceOffsetMeters = 1e-3f` と `FacingNormal` は変更しない。** これらは「レイのヒット点 → セル」の
> 変換（§`03` §1.6.2）の話であり、`PlacementReachability` は**決まったセルが置けるか**だけを見る。
> **2 段構え:** ①レイからセルを決める（既存の `BlockPlacementPlanner`）→ ②そのセルが置けるか判定する（新規）。
> 既存の積み上げ（上面ヒット → `cell + (0,1,0)`）は ②で `adjacent == true` になるので**そのまま通る**。

---

### 2.5 ワールド軸の回転（`YawDegrees`）— 「Z 軸を正面に」 ★Phase 24（2026-12-02）

`wants.md` の追加要求:

> 座標軸の向きについて、Z軸をHMDが向いている方向と平行にするボタンを追加してください。

`GridFrame.YawDegrees` の仕組みは **MVP 時点で既に全部ある**（`findings.md` §31.2 の実測）。
Phase 24 で変えるのは「0 固定をやめて、ツールパネルから書けるようにする」ことだけ。

> **用語の約束（本書とコードで表記が揺れないようにする）:**
>
> | 表記 | 何を指すか |
> |---|---|
> | **「Z 軸を正面に」** | **UI のボタン文言**（実際にパネルに出る文字列。`03` §3.4） |
> | **軸合わせ** / **`GridYaw.AlignWorld`** | **操作そのもの**（コード上の名前） |
> | `YawAlign*` | イベント・enum・テスト名の接頭辞（`YawAlignRequested` / `YawAlignOutcome` / `AlignYaw`） |
>
> 「Z 軸を正面に**合わせる**」は**説明文**であり、ボタンの文言ではない（11 文字でパネル幅の検算が
> やり直しになるため短縮した。`03` §3.4 の 3 案比較を参照）。

#### 2.5.1 `Quaternion.Euler(0, Yaw, 0)` の符号 — **コード読解とリポジトリ内の実測で確定**

**結論: `YawDegrees = Atan2(forward.x, forward.z)`（度）。符号は反転しない。**

| # | 根拠 | 内容 |
|---|---|---|
| 1 | Unity の定義 | `Quaternion.Euler(x, y, z)` は **Z → X → Y の順**に適用する。Y のみなら **+Y 軸まわりに `y` 度**。Unity は左手系（+X 右 / +Y 上 / +Z 前）で、**+Y から見て時計回り**が正 |
| 2 | 定義から導かれる式 | `R_y(θ) * (x,y,z) = (x·cosθ + z·sinθ, y, −x·sinθ + z·cosθ)`。したがって **`R_y(θ) * (0,0,1) = (sinθ, 0, cosθ)`** |
| 3 | したがって `Yaw = 0` | ローカル +Z → ワールド **+Z**（`(0,0,1)`） |
| 4 | したがって `Yaw = 90` | ローカル +Z → ワールド **+X**（`(1,0,0)`）。ローカル +X → ワールド **−Z** |
| 5 | したがって `Yaw = −90`（= 270） | ローカル +Z → ワールド **−X** |
| 6 | したがって `Yaw = 180` | ローカル +Z → ワールド **−Z** |

**リポジトリ内の実測による裏付け（記憶ではなくコードとテストの値）:**

| 裏付け | テスト | 値 | 式との一致 |
|---|---|---|---|
| ① `WorldToLocal` | `GridSnapperTests.Snap_WithYaw90` | `yaw=90`, world `(0,0,−1.1)` → local `(1.1, 0, 0)` | `R_y(−90)·(0,0,−1) = (−(−1), 0, 0) = (1,0,0)` ✓ |
| ② `GridRebase.CellDelta` | `GridRebaseTests.Rebase_ExactCellBoundary_WithFloatNoise_DoesNotShiftOneCell` | `yaw=90`, 原点を world **+Z** へ 0.75m → `delta = (2,0,0)` | `R_y(−90)·(0,0,−0.75) = (0.75,0,0)` → `Quantize(0.75) = 2` ✓（Z 成分は 0） |
| ③ 回転の向き | `GridSnapperTests.Snap_WithYaw90` のコメント「yaw=90 では world −Z がフレームローカルの +X になる」 | — | #2 の `R_y(θ)·(0,0,1)=(sinθ,0,cosθ)` と同じ回転 ✓ |

> **① と ② は互いに独立な式（`WorldToLocal` と `CellDelta`）で同じ結論を出している。**
> 両方が `Quaternion.Euler` の符号について同じ向きを主張しているので、符号は確定してよい。

**算出式（確定）:**

```
f = eye.forward
h = f − (f·up)·up                       ← 水平面へ射影（up = (0,1,0)）
if |h|² < MinHorizontalSqr:  射影が潰れた（§2.5.3）
h = h / |h|
YawDegrees = Atan2(h.x, h.z) * Rad2Deg   ← 度。Atan2(第1引数=y, 第2引数=x) なので (z, x) を渡す
```

- `Mathf.Atan2(a, b)` は **+b 軸から +a 軸へ測る角度**。`Atan2(h.x, h.z)` は「+Z から +X へ測る角度」= まさに `R_y` の θ。
- **`Atan2(h.z, h.x)` は誤り**（+X から +Z へ測る角度になり、90° ずれる）。
- 検算用の恒等式（テストで固定する）: `Quaternion.Euler(0, Yaw, 0) * Vector3.forward ≈ h`。
  **この 1 行が「符号を間違えていない」ことの意味論的なテストになる**（数値の暗記に頼らない）。

#### 2.5.2 純ロジックの置き場所とシグネチャ（EditMode でテストできる形）

**`Mrocks.Core.Grid.GridYaw`（静的クラス、`MonoBehaviour` に埋めない）。**
`GridRebase`（純関数 `CellDelta` + ワールド操作 `RebaseWorld`）と同じ形に揃える。

```csharp
namespace Mrocks.Core.Grid
{
    /// <summary>
    /// ワールド軸の Y 回転（yaw）の算出と適用。設計 02 §2.5。
    /// <b>ブロックのセル座標は一切変更しない</b>（原点再設定とは意味が逆。§2.5.5）。
    /// </summary>
    public static class GridYaw
    {
        /// <summary>
        /// 目線が水平から何度以上傾いたら「射影が潰れた」とみなすか（度）。
        /// </summary>
        /// <remarks>
        /// 射影の水平成分は <c>cos(傾き)</c>。傾きが大きいほど yaw の誤差が
        /// <c>1/cos(傾き)</c> 倍に増幅される（80° で 5.8 倍、85° で 11.5 倍）。
        /// 80° を上限にすると、HMD の角度ジッタ 0.1° は最大 0.58° の yaw 誤差に収まる
        /// （10m 先で 10cm。セル 0.5m より十分小さい）。
        /// </remarks>
        public const float MaxTiltFromHorizontalDegrees = 80f;

        /// <summary>
        /// 射影の水平成分の二乗の下限。<c>cos(MaxTiltFromHorizontalDegrees)²</c>。
        /// </summary>
        /// <remarks>
        /// <b>リテラルで書かない。</b><see cref="MaxTiltFromHorizontalDegrees"/> を変えたら自動で追随させる
        /// （`const` は `Mathf` を呼べないので <c>static readonly</c> ではなく<b>式形式のプロパティ</b>にする）。
        /// 実測値: `cos²(79.5°) = 0.033210` / `cos²(80°) = 0.030154` / `cos²(80.5°) = 0.027241`。
        /// </remarks>
        public static float MinimumHorizontalSqrMagnitude
        {
            get
            {
                float cos = Mathf.Cos(MaxTiltFromHorizontalDegrees * Mathf.Deg2Rad);
                return cos * cos;      // ≈ 0.030154
            }
        }

        /// <summary>「同じ yaw」とみなす許容値（度）。0.1°。</summary>
        /// <remarks>
        /// 知覚できる向きの差は約 0.5° なので、0.1° は「見て分からない差」。
        /// <b>ここを小さくしすぎると、押すたびに極小の回転が蓄積して毎回 dirty になる。</b>
        /// 実機のジッタ量は未測定（<c>00-index.md</c> H16）なので、足りなければここ 1 か所を上げる。
        /// </remarks>
        public const float SameYawEpsilonDegrees = 0.1f;

        /// <summary>目線の前方から yaw（度）を求める。射影が潰れたら <c>false</c>。</summary>
        public static bool TryFromForward(UnityEngine.Vector3 eyeForward, out float yawDegrees);

        /// <summary>
        /// 目線の前方から yaw（度）を求める。<paramref name="fallbackYawDegrees"/> は
        /// 射影が潰れたとき・非有限値のときに返す値（<b>現状の yaw を渡す</b>）。
        /// </summary>
        public static float FromForward(UnityEngine.Vector3 eyeForward, float fallbackYawDegrees);

        /// <summary>度を <c>(-180, 180]</c> へ畳む。<c>0</c> は <c>0</c> のまま。</summary>
        public static float Normalize(float yawDegrees);

        /// <summary><paramref name="from"/> → <paramref name="to"/> の最短符号付き差（度）。</summary>
        public static float DeltaDegrees(float from, float to);

        /// <summary>2 つの yaw が <see cref="SameYawEpsilonDegrees"/> 以内で同じか。</summary>
        public static bool IsSameYaw(float a, float b);

        /// <summary>
        /// ワールドの軸を目線の水平前方へ合わせる。<b>書き換えるのは <c>Frame.YawDegrees</c> だけ。</b>
        /// </summary>
        /// <param name="world">対象。<c>null</c> は <see cref="YawAlignOutcome.NoWorld"/>。</param>
        /// <param name="eyeForward">目の forward（<c>CenterEyeAnchor.forward</c>）。</param>
        /// <param name="outcome">結果の理由。</param>
        /// <param name="appliedYawDegrees">適用後の yaw（適用しなかった場合は現在値）。</param>
        /// <returns><c>true</c> = 実際に書き換えた。</returns>
        public static bool AlignWorld(
            Model.WorldData world,
            UnityEngine.Vector3 eyeForward,
            out YawAlignOutcome outcome,
            out float appliedYawDegrees);
    }

    /// <summary>「Z 軸を正面に合わせる」の結果。<c>AppRoot</c> がトーストを選ぶのに使う。</summary>
    public enum YawAlignOutcome
    {
        /// <summary>書き換えた。</summary>
        Applied = 0,

        /// <summary>既に同じ向き（<see cref="GridYaw.SameYawEpsilonDegrees"/> 以内）。何もしない。</summary>
        AlreadyAligned = 1,

        /// <summary>真上・真下を向いていて水平成分が取れない。<b>yaw は変えない。</b></summary>
        DegenerateForward = 2,

        /// <summary><c>world</c> が <c>null</c>。</summary>
        NoWorld = 3
    }
}
```

**`AlignWorld` の処理順（副作用の順序を 1 か所に閉じ込める。`GridRebase.RebaseWorld` と同じ流儀）:**

```
1. world == null                              → NoWorld, false（例外を投げない）
2. TryFromForward(eyeForward, out target) が false
                                              → DegenerateForward, false（YawDegrees を触らない）
3. target = Normalize(target)                 → (-180, 180]
4. current = world.Frame.YawDegrees
5. IsSameYaw(current, target)                 → AlreadyAligned, false（★ここで止まるので dirty にならない）
6. world.Frame = new GridFrame {
       Origin      = world.Frame.Origin,      ← ★Origin はそのまま（1mm も動かさない）
       YawDegrees  = target
   }
7. appliedYawDegrees = target; return true
   ★world.Blocks を 1 度も触らない（ループを書かない）
```

> **手順 7 に「ブロックのループが無い」ことが設計の主張そのもの。**
> `GridRebase.RebaseWorld` は `block.Cell = block.Cell + delta` を回すが、`AlignWorld` は回さない。
> **この非対称が「セル座標を保持する」というユーザー決定の実装上の表現**（§2.5.5）。
> 実装時に「一様性のために delta を……」と考えて足してはいけない。

#### 2.5.3 真上・真下を向いたときの扱い — **現状の yaw を維持する**

| 案 | 内容 | 判定 |
|---|---|---|
| **A（採用）** | 射影が潰れたら **現在の `YawDegrees` をそのまま返し、何もしない**（`DegenerateForward` トースト） | **採用。** ① 破壊的でない ② 冪等（何度押しても同じ） ③ 「その向き」の情報が実際に無いので、これ以上の推定は嘘になる |
| B | `0` にする | **却下。** 保存済みワールド（例: yaw 45°）で誤って押すと、**アプリ起動時の向きへテレポート**する。取り消せない（`0` に戻すボタンは無い） |
| C | 「直前の有効な yaw」を履歴で持つ | **却下。** 状態を持つと `WorldData` の外に座標系の一部が漏れる。`GridYaw` を純関数でなくする理由が無い |

- **閾値は 80°（水平から）。** `PanelPlacement.HorizontalForward` の `0.001`（≒88°）より**厳しい**。
  理由: パネル配置は「パネルが垂直に立っていればよい」ので多少の誤差を許せるが、
  **yaw はグリッド全体の向きなので誤差が距離に比例して増える**（§2.5.2 の `MaxTiltFromHorizontalDegrees` の注記）。
- **`PanelPlacement.HorizontalForward` と定数を共有しない。** 層が違う（`PanelPlacement` は `MROCKS.App.UI`、
  `GridYaw` は `MROCKS.Core`）ので `Core` から `App` は参照できない。**値が違うことは意図**（上の理由）。
  なお `PanelPlacement` のフォールバック（真上・真下なら世界 +Z）はそのまま残す。**触らない。**
- 非有限値（NaN / ±Infinity）の `forward` は「射影が潰れた」と同じ扱い（`DegenerateForward`）。
  壊れたトラッキング値でワールドの向きを変えない（`GridFrame.SanitizeHeight` と同じ方針）。

#### 2.5.4 適用後の処理

```
1. GridYaw.AlignWorld(session.World, eye.forward, out outcome, out yaw)
2. 適用された（true）ときだけ:
   a. session.NotifyWorldMutated()      ← 指紋を再計算（§2.5.6）
   b. worldRenderer.Render(session.World)  ← ブロック・グリッド・原点マーカーをすべて作り直す
   c. AppRoot.UpdateDirtyBadge()
   d. ShowToast("Z 軸を正面に合わせました（回転 +37.5°）")
   e. Log(...)
3. 適用されなかったときはトーストだけ（world は触らない）
```

- **`WorldRenderer.Render` を呼ぶ（`RefreshFrame` だけでは足りない）。** `RefreshFrame` は
  グリッドと原点マーカーだけを更新し、**ブロックの Transform を更新しない**。
  `Render` は内部で `ApplyFrameDecorations` を呼ぶので `RefreshFrame` の重ね掛けは不要
  （`OnOriginResetApproved` が両方呼んでいるのは既存の重複。新規経路では `Render` のみにする）。
- **`Render` が全描画を追随させる根拠（実測・`findings.md` §31.2）:**
  `WorldRenderPlanner.Build`（ブロック）/ `GridLineRenderer` / `OriginMarkerRenderer` /
  `BlockViewPool` / `BlockPreviewVisual` / `DeleteHighlightPlanner` が**すべて**
  `Quaternion.Euler(0, frame.YawDegrees, 0)` を使う。
- **ただしグリッドのメッシュだけは自動追随しない（§2.5.7 の罠）。**

回転角の表示: `delta = GridYaw.DeltaDegrees(previousYaw, yaw)` を
`{delta:+0.0;-0.0;0.0}°` で出す。**「回転 +37.5°」のように符号付き**にする
（どちらへ回ったかが分かると、意図と違うときにすぐ気づける）。

#### 2.5.5 「セル座標を保持」の意味 — 原点再設定とは**逆**

ユーザー決定（2026-12-02）: **既存ブロックはセル座標を保持する。**

| 操作 | `BlockData.Cell` | `Frame.Origin` | `Frame.YawDegrees` | 現実空間でのブロックの見え方 |
|---|---|---|---|---|
| **原点を再設定**（§5） | **書き換える**（`+delta`） | **動かす** | 変えない | **現実に固定**（`GridRebase` の一様性により 1mm も動かない） |
| **Z 軸を正面に合わせる**（§2.5） | **変えない** | **変えない** | **書き換える** | **回転して動く**（`Origin` を中心に回る） |

**これが設計上いちばん誤解されやすい点なので明記する:**

- 「セル座標を保持する」= **ブロックは新しい座標系で同じセル番号を占める**。
  座標系のほうが回るので、**見た目ではブロックが回転して動く**。
- 変位は `距離 × 2·sin(Δyaw/2)`。**原点からの距離に比例**する。
  例: `Origin` から 5m のブロックを 90° 回すと **約 7.07m 動く**。
  **原点再設定の「最大 0.25m」とは桁が違う。**（§2.5.8 で確認ダイアログを挟む理由）
- `Origin` は**動かさない**。動かすと「回転 + 平行移動」になり、`GridRebase` の一様性（§5.4）と
  混ざって「どこが基準か」を説明できなくなる。**`AlignWorld` は手順 6 で `Origin` をそのまま写す。**
- **「ブロックを現実に固定する」のは原点再設定の役割。** 軸合わせは
  「**ワールド（構造物）ごと回して、正面を Z 軸に合わせる**」操作であり、
  ユーザーが「この向きを作業基準にしたい」と思ったときに行う。

#### 2.5.6 dirty（未保存）の扱い — **dirty にする**

**結論: `session.NotifyWorldMutated()` を呼ぶ。`IsDirty` は `true` になる。**

| # | 理由 |
|---|---|
| 1 | **`YawDegrees` は保存される値。** `WorldFileMapper.ToModel` が `grid.yawDegrees` に書き、`ToWorld` が読み戻す（`v1` のまま）。**保存しなければ次回 0 で開く**＝「合わせたのに次回ずれる」 |
| 2 | **呼ばないと静かに失われる。** `IsDirty` は `WorldSession.AfterMutation()` でしか再計算されない。`AlignWorld` は `WorldData` を直接書き換えるので、`NotifyWorldMutated()` を呼ばないと **指紋が古いまま = `IsDirty == false`** になり、未保存警告が出ずに変更が消える（`§4.2` の `TryAddBlock` と同じ機序） |
| 3 | **原点再設定と同じ扱いにする。** `GridRebase.RebaseWorld` も `NotifyWorldMutated()` で dirty にする。どちらも「座標系を書き換えて保存対象を変える操作」なので、片方だけ dirty にしない |
| 4 | **ユーザーにとっても正しい。** 見た目が大きく動く操作なので、未保存バッジが出るのは邪魔ではなく**必要**な情報 |

**検討したが採らなかった案:**

| 案 | 内容 | 判定 |
|---|---|---|
| 指紋から `YawDegrees` を外す | 「見た目の操作」として dirty にしない | **却下。** 保存される値なので外せない。外すと「yaw を変えて保存 → 次回その向きで開ける」が壊れ、**変更が無言で失われる**（理由 2 と同じ事故） |
| `AlignWorld` の中で自動保存する | 未保存警告を出さない代わりに即保存 | **却下。** `wants.md` は「保存する操作」を明示的なボタンとして定義している。勝手に保存すると「保存せずに終了」の意味が壊れる |

> **「見た目だけの操作で未保存警告が出る」ことの是非:** yaw は**見た目だけの値ではない**
> （保存ファイルの内容そのもの）。`GridRebase` も同じ性質で dirty になる。**一貫性を優先する。**

**既に同じ向きのときは dirty にしない**（`AlignWorld` の手順 5 で止まる）。
「押しただけ」で未保存になるのは煩わしいので、ここは明示的に no-op にする。

#### 2.5.7 **罠: グリッドのメッシュは yaw 変更で作り直されない（要修正）**

**実測（コード読解）: `findings.md` §31.2 の「`YawDegrees` を書くだけで全描画が追随する」は
ブロックについては正しいが、グリッドのクリップ形状については成り立たない。**

`GridLineRenderer.RebuildInternal`（`App/World/GridLineRenderer.cs` L230–258）:

```csharp
_frame = frame;
transform.rotation = Quaternion.Euler(0f, frame.YawDegrees, 0f);   // ← Transform は追随する
int fingerprint = FloorPolygonFingerprint.Of(polygonWorldXZ);      // ← ワールド座標のポリゴン
bool polygonChanged = fingerprint != _polygonFingerprint;
if (_majorMesh == null || polygonChanged) { BuildMeshes(polygonWorldXZ); }  // ← 作り直さない
```

一方 `BuildMeshes` → `ToLocalPolygon` は `_frame.WorldToLocal` で
**ワールドの床ポリゴンをフレームローカルへ落としてから**クリップする（L401–416）。

| 変更 | ローカルポリゴン | 再生成が必要か |
|---|---|---|
| `Origin` だけ（原点再設定） | `WorldToLocal` は並進を引くだけ。**ワールドのポリゴンが同じならローカルも同じ** | **不要**（既存の `I41` は正しい） |
| `YawDegrees` だけ（軸合わせ） | `R(−yaw)` が掛かるので**ローカルポリゴンが回る** | **必要**（現状は作り直さない = **バグ**） |

**症状:** 床が検出されている環境で yaw を変えると、グリッド線が
**「古いローカルポリゴン」を新しい角度で回した領域**にクリップされる。
＝ 現実の床からはみ出した場所に線が出る / 床の内側なのに線が消える。

**なぜ今まで表に出なかったか:** `YawDegrees` が常に 0 だったので、
この経路が一度も実行されていなかった。**`GridLineRendererTests.GridLineRenderer_SamePolygon_DoesNotRebuild` の
手順 2 は「原点と yaw を同時に 30° へ動かしても作り直さない」を assert しており、
この誤った前提をテストが固定している。** Phase 24 で**テストごと直す**。

**修正方針（`GridLineRenderer` のみ。アルゴリズムは変えない）:**

```csharp
// 追加フィールド
/// <summary>直近にメッシュを作ったときの yaw（度）。ポリゴンがあるときだけ意味を持つ。</summary>
private float _builtYawDegrees;

// RebuildInternal の判定
bool hasPolygon = polygonWorldXZ != null && polygonWorldXZ.Count >= 3;
bool yawChanged = hasPolygon && !Mathf.Approximately(_builtYawDegrees, frame.YawDegrees);

if (_majorMesh == null || polygonChanged || yawChanged)
{
    BuildMeshes(polygonWorldXZ);
    _polygonFingerprint = fingerprint;
    _builtYawDegrees = frame.YawDegrees;      // ★作り直したときだけ更新する
}
```

| 論点 | 決定 |
|---|---|
| 床ポリゴンが無い（矩形）ときに作り直すか | **作り直さない。** 矩形グリッドは**フレームローカル座標で固定**（`GridSpec.DisplayHalfStepsX == DisplayHalfStepsZ == 40` の ±10m 正方形）なので、Transform の回転だけで正しい見た目になる。ここで作り直すと**押すたびに 162 本を再生成**する無駄が出る |
| `_builtYawDegrees` を初期化しないと | 既定 `0`。初回は `_majorMesh == null` で必ず作るので問題ない |
| `_polygonFingerprint` はワールド座標のままか | **そのまま。** 「床が動いたか」の判定であり、`I41`（原点・yaw で作り直さない）の**原点側の保証は維持**される。yaw だけ条件を足す |
| `GridLineClipper` のアルゴリズム | **触らない。** 入出力ともフレームローカルのまま（`I43`） |

> **`I41` の文言を更新する:** 「原点の変更では作り直さない（**yaw の変更では、床ポリゴンがあるときだけ**作り直す）」。
> **`docs/03` §1.6.5.4 / I41 と `docs/04` の該当箇所も同じ文言へ直す。**

#### 2.5.8 確認ダイアログを挟むか — **挟む**（空ワールドを除く）

**結論: ブロックが 1 個以上あるときは `ConfirmReason.AlignYaw` の確認を挟む。
ブロックが 0 個のときは確認せずに適用する。**

| 論点 | 判断 |
|---|---|
| なぜ挟むか | **① 影響が大きい**: ブロックは `Origin` からの距離に比例して動く（5m 先で 90° なら 7.07m）。**原点再設定の「最大 0.25m」より 1〜2 桁大きい** ② **取り消せない**: 元の角度へ戻すボタンは無い（戻すには元の向きに立って押すしかない） ③ **保存対象が変わる**: `IsDirty` が立ち、次回の向きも変わる ④ **一貫性**: 0.25m 動く「原点を再設定」が確認を挟むのに、数 m 動く軸合わせが挟まないのは説明できない |
| なぜ空ワールドは省くか | ブロックが無ければ**見た目が 1 ミリも変わらない**（グリッド線と原点マーカーは回るが、それは「向きの設定」そのもの）。**「最初に作業の向きを決める」という一番よく使う流れで、毎回 1 クリック増えるのを避ける**。判断は `AppRoot`（`BlockCount` を知っている）が行い、`AppStateMachine` は純粋なまま保つ |
| 却下: 毎回ダイアログ | 空ワールドでも確認が出ると、向きを試行錯誤する操作が苦痛になる |
| 却下: 一切ダイアログを出さない | 大きな構造物を誤タップ 1 回で数 m 回転させ、保存まで持ち込める。**取り消せないので許容できない** |

**ただし「押した瞬間に即適用」ではないことの説明責任:** ダイアログの文言で
「ブロックは**その場で回転して動きます**（セル座標は変わりません）」と明示する（`03` §5.6）。

`ConfirmReason` を 1 つ増やすので、**網羅 switch の 5 か所**（`MessageFor` / `PrimaryLabelFor` /
`SecondaryLabelFor` / `HasSecondaryButton` / `ConfirmResponsePlanner.Resolve`）を
すべて埋める必要がある。**`csc.rsp` の `-warnaserror:CS8509` により、書き忘れるとコンパイルが止まる**（意図どおり）。

#### 2.5.9 `GridRebase` との整合 — **`RebaseCell` の yaw 拒否はそのまま残す**

| 項目 | 決定 |
|---|---|
| `GridRebase.RebaseCell` の `ArgumentException` | **残す。** 原点再設定は**並進のみ**。§5.4 の一様性の証明は「`d + k·c` の `k` が整数だから `delta` が `k` に依存しない」に依存しており、**回転を混ぜると `k·c` が回転して `k` に依存する項が残る**（§5.5） |
| 軸合わせは `GridRebase` を通すか | **通さない。** `GridYaw.AlignWorld` という**別の操作**にする。`Cell` を触らないので `delta` の計算自体が不要 |
| `GridRebase.RebaseWorld` は yaw を保つか | **保つ**（現状どおり `YawDegrees = oldFrame.YawDegrees`）。**変えない** |
| 軸合わせの後に原点再設定できるか | **できる。** 軸合わせは yaw だけを変え、原点再設定は yaw を変えないので、`RebaseCell` の前提（`old.Yaw == new.Yaw`）は満たされる。**`YX` の順序に依存しない** |
| `Mathf.Approximately`（既存）と `SameYawEpsilonDegrees = 0.1°` の違い | **別物として扱う。** 前者は「**再配置の前提が崩れていないか**」の厳密チェック（1e-6 相対）、後者は「**押した結果が同じか**」の UX 判定（0.1°）。混ぜない |

#### 2.5.10 `GridFrame.HeightEpsilonMeters` に相当する許容値

| 定数 | 値 | 置き場所 | 役割 |
|---|---|---|---|
| `GridYaw.SameYawEpsilonDegrees` | `0.1f`（度） | `GridYaw` | **「押しても何も変わらない」判定。** `IsSameYaw` と `AlignWorld` 手順 5 が使う |
| `GridYaw.MaxTiltFromHorizontalDegrees` | `80f`（度） | `GridYaw` | **「射影が潰れた」判定**。下の `MinimumHorizontalSqrMagnitude` の導出元 |
| `GridYaw.MinimumHorizontalSqrMagnitude` | `0.030154f`（= `cos²(80°)`） | `GridYaw` | `TryFromForward` の早期リターン条件。**リテラルで書かず `Mathf.Cos(...)²` から導出**する（`80f` を変えたら自動で追随する）。実測: `cos²(79.5°) = 0.033210` / `cos²(80°) = 0.030154` / `cos²(80.5°) = 0.027241` |
| `GridFrame.HeightEpsilonMeters` | `1e-3f`（m） | `GridFrame` | 既存。**yaw には使わない**（単位が違う） |

> **定数は `GridYaw` の 1 か所だけに置く。** `AppRoot` や `ToolPanelView` に `0.1f` / `80f` を書かない
> （`BlockSpec` と同じ「リテラルを散らさない」規約）。
>
> **`80.0°` ちょうどのテストを書かない理由:** `TryFromForward` の判定は
> `|h|² <= MinimumHorizontalSqrMagnitude`（`<=`）にする。`80.0°` では
> `cos²(80°)` と閾値が**同じ値**になるため、`Mathf.Cos` の丸め方で結果が変わり得る。
> テストは **79.5° / 80.5° で挟む**（境界そのものを assert しない）。
> **比較演算子を `<=` にするか `<` にするかは挙動を変えない**（境界は測れないので）。
> `<=` を選ぶのは「閾値ちょうどは潰れた側」と読めるから。

---

## 3. 保存形式


### 3.1 保存先パス

| 環境 | 実パス |
|---|---|
| **Quest 3 / Android** | `/storage/emulated/0/Android/data/com.mrocks.app/files/MROCKS/`（2026-12-02 に applicationId を変更。旧 ID のデータは引き継がれない） |
| macOS Editor | `~/Library/Application Support/Mrocks/MROCKS/MROCKS/` |
| macOS Player | `~/Library/Application Support/unity.Mrocks.MROCKS/MROCKS/` |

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

### 3.10 床の情報を保存するか — **保存しない（v1 のまま）**（2026-12-01 決定）

**結論: `WorldFileModel` も `WorldData` も `GridFrame` も変更しない。`schemaVersion = 1` のまま。**

#### 3.10.1 理由

| # | 理由 |
|---|---|
| 1 | **床は「部屋の事実」であり「ワールドの事実」ではない。** 保存済みワールドを別の部屋で開いたとき、保存した床は現実と一致しない。保存すると「嘘の床」で配置判定することになる |
| 2 | **グリッドは目安（`GridSpec.DisplayLineStepMeters`）であり、配置の正典ではない。** 表示の見た目を保存する理由がない（`02` §2.1.1 の「線は置ける場所ではなく距離の目安」） |
| 3 | **配置可否は「そのときの現実の床」で決まるべき。** 保存した床で判定すると、部屋を移動した後に「置けるはずの場所に置けない」が起きる |
| 4 | **v1 互換を壊さない。** 既存の保存済みワールド（実機に複数ある）がそのまま読める。`WorldMigration` に新しい分岐を足さない |
| 5 | **原点再設定の一様性保証（§5.4）に新しい前提を足さない。** 床をフレームローカルで保存すると、原点再設定でポリゴンを回転・平行移動し直す必要が出る |

#### 3.10.2 「保存しない」ことによる既知の制約（意図的）

| 制約 | 影響 | 対処 |
|---|---|---|
| 起動時に床が未検出だと、保存済みブロックの一部が「床の外」になる | 表示はそのまま（描画は床に依存しない）。**配置だけが制限される** | ユーザー決定 2026-11-30 のとおり**フォールバック床（±10m の正方形）** で配置を許可する。トーストで「床が未検出」を知らせる |
| 保存したワールドを別の部屋で開くと、ブロックが壁の中に見える | 表示はそのまま（`WorldRenderer` は床を見ない） | **既存の挙動と同じ。** `wants.md` は「保存済みワールドを読み込んだ場合は、以前編集し作り上げたブロックを読み込んで配置」を求めており、部屋の一致は要求していない |
| 床の形が変わっても保存内容は変わらない | 意図的 | 「グリッドは見た目の目安」という立場（§3.10.1 の 2） |

#### 3.10.3 将来「床を保存する」必要が出た場合の手順（記録）

**現時点では不要。** もし「別の部屋でも同じ床で判定したい」という要件が出たら:

```
1. schemaVersion = 2 に上げる
2. GridDto に floor を追加（省略可能。無ければ「未保存の床」）:
     "floor": {
       "heightMm": 0,                      ← mm 整数（originMm と同じ理由・§3.4）
       "boundaryXZmm": [ {"x":0,"z":0}, ... ]   ← ワールド座標。フレームローカルにしない（§2.4.1）
     }
3. WorldMigration.Migrate に case 2 を追加し、v1 → v2 では floor を null のまま通す
     （= 「床が未保存」。起動時に検出した床で上書きする）
4. 読込時、floor が null なら現実の床（検出 or フォールバック）を使う
```

> **この手順を今は実行しない。** 理由は §3.10.1 の 1〜5。**`schemaVersion` を上げると
> `WorldRepositoryTests.Load_UnsupportedVersion_*` の期待値と `WorldFileModel.CurrentSchemaVersion` の
> テストも直す必要がある**（`04` §3.2 の `EnumCounts_MatchTheExpectedTable` と同じ種類の作業）。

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

「原点再設定」= **ワールドの座標系の原点を、現在のユーザーの足元（= 今立っている現実の床の点）に置き直す。**

- **ブロックは現実世界に留まる。** 設計上、ブロックのワールド位置を保持し、新フレームでのセル座標を**再計算**する。
- 再計算の結果、ブロックは**全ブロック共通の平行移動**を最大 0.25m/軸 受ける（相対配置は完全に保たれる。§5.4 に証明）。
- **★Phase 23: 縦（Y）方向も同じ規則で動く。** 以前は `Origin.y` を常に 0 に落としていたので
  「Y 方向は変化しない」だったが、**階段を上った / 床の高い部屋へ移った場合に原点の高さが変わるのが正しい**。
  ブロックは現実に固定されるので、**高い床へ移って原点を再設定するとブロックは相対的に沈む**（= 現実の見え方として正しい）。
- `YawDegrees` は変更しない（§5.5）。

**却下した案:**

| 案 | 内容 | 却下理由 |
|---|---|---|
| B | セル座標を固定し、ブロックを新グリッドへ移動 | 構造物が現実空間で最大 0.25m テレポートする。実空間に合わせて積んだ意味が壊れる |
| B' | 新原点を既存グリッドへスナップ（0.5m 単位に丸める） | ブロックの移動はゼロにできるが、原点がユーザーの足元から最大 0.25m ずれる。要件の「ユーザーが立つ床の位置を (0,0,0)」に反する |
| C | 全ブロックのワールド座標を保存する | 保存形式に「原点からの相対」でなく「絶対」を持つことになり、別の部屋で読むと壊れる |
| **D（Phase 23 で明示的に却下）** | **原点再設定で `newOrigin.y` を従来どおり `0` に落とす** | **不具合そのもの。** 階段を上って原点を再設定しても原点の高さが変わらず、**新しい場所の床と合わない**。`Origin.y` を「検出した床の高さ」にする方針（§2.1.2）と矛盾する |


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
        /// ★Phase 23: newOrigin.y を「そのまま使う」（0 に落とさない。§5.3 手順 2）。
        ///            非有限値だけ oldFrame.Origin.y に落とす（防御）。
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
2. newOrigin = (headPosition.x, newOriginY, headPosition.z)
     ★Phase 23: y を 0 に落とさない。
       newOriginY は呼び出し側（AppRoot.GetHeadPosition）が「検出した床の高さ」を入れた値。
       非有限値（NaN / Infinity）は GridFrame.HeightEpsilonMeters と同じ扱いで oldFrame.Origin.y に落とす。
3. delta = CellDelta(oldFrame.Origin, newOrigin, oldFrame.YawDegrees)   ← 旧原点のまま計算
4. world.Frame = { Origin = newOrigin, YawDegrees = oldFrame.YawDegrees }
5. foreach block in world.Blocks: block.Cell = block.Cell + delta
     （block が null ならスキップ。shifted.Y < 0 なら LogError して 0 にクランプ）
6. AppRoot: session.NotifyWorldMutated()  → 指紋再計算 → IsDirty 更新
7. AppRoot: worldRenderer.Render(world) + worldRenderer.RefreshFrame(frame)  → グリッド線・原点マーカー再生成
8. AppRoot: RefreshFloor()  → 床の取り直し（`OriginResetApplier` が順序を持つ）
```

- `delta` を先に計算してから原点を書き換える（順序を逆にすると `delta` が 0 になる）。
- **★Phase 23: `Cell.Y + delta.Y` が負になるケースは起こり得る。**
  `delta.Y` は `Quantize(originOld.y - originNew.y)` なので、**原点の高さが上がった（階段を上った）ときは `delta.Y < 0`**。
  床の上に置いてあるブロック（`Cell.Y = 0`）は `delta.Y` だけ下がり、**負になり得る**。
  これは「ブロックは現実に固定されている」の正しい帰結（新しい床より下＝現実には沈んでいる）だが、
  **`Cell.Y >= 0` の制約は Phase 23 で撤廃した（`H12` のユーザー決定・2026-12-01）。**
  `BlockData.IsValid()` は `Cell.Y` の符号を問わない。**クランプはしない。**
  「床より下に置けない」は**入力の制約**であり、配置時の `GridSnapper.clampToFloor` が担う
  （データの不変条件ではない）。クランプすると 1 階のブロックが `Cell.Y = 0` に潰れて**重なる**。
- `world == null` は無視して `Int3.Zero` を返す（`RebaseWorld_Null_DoesNotThrow`）。

> **★Phase 23: `GridRebase.RebaseWorld(world, newOrigin)` のシグネチャは変えない。**
> 呼び出し側（`OriginResetApplier` → `AppRoot.GetHeadPosition`）が `newOrigin.y` に
> 「検出した床の高さ」を入れる。`RebaseWorld` は**受け取った y をそのまま使う**（0 に落とさない）。
> 既存テスト `GridRebaseTests.RebaseWorld_UpdatesOriginAndBlocks` は
> `RebaseWorld(world, new Vector3(0.30f, 1.65f, 0f))` を渡して `Origin.y == 0` を assert しているので
> **書き換えが必要**（§7 の D13、`04` §3.6）。`1.65f` は「頭の高さ」であり、新設計では
> **呼び出し側が床の高さを渡す**ので、テストの入力も `1.65f` → `0f`（= 床）に直す。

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

> **★Phase 23 でも証明はそのまま成り立つ。** `d` / `delta` / `shift` の式は**軸ごとに独立**であり、
> `GridRebase.CellDelta` が `y` 成分も `Quantize` している（`GridRebase.cs` L29–33）。したがって
> **Y 軸も同じ一様性の保証に入る**（`|shift.y| ≤ 0.25m`）。
> 前提は「**yaw が変わらないこと**」だけで、`origin.y` の値には依存しない（`Quaternion.Euler(0, -yaw, 0)` は
> Y 軸回転なので y 成分を変えない）。
>
> **Y にも例外は無い（Phase 23・`H12` 解決済み・2026-12-01）。**
> `Cell.Y >= 0` のクランプを撤廃したので、**全ブロックが 3 軸すべてで一様に `delta` だけ移動する**。
> 原点の高さが上がると `Cell.Y` は負になり得るが、それは「新しい床より下」を意味する正しい値であり、
> **ワールド位置は 1mm も動かない**（§5.6 例 7）。


### 5.5 `YawDegrees` を変えない理由（**原点再設定の話**。軸合わせは別操作）

`YawDegrees` を変えると、上式の `k*c` が回転成分を含み `k` に依存する項が残るため、一様性が壊れる（各ブロックが別方向へ最大 0.35m ずれ、隣接が崩れる）。
→ **原点再設定は並進のみ。回転を許すなら別操作（ワールド回転）として設計し直す。**

> **★Phase 24（2026-12-02）で更新。「MVP では 0 固定なので実害はない」はもう成り立たない。**
> `YawDegrees` は**ツールパネルの「Z 軸を正面に合わせる」で書けるようになった**（§2.5）。
> したがってこの節の主張は「**原点再設定は並進のみ**」に限定される。内容は変えず、適用範囲を明確にする。

**2 つの操作は混ぜない（§2.5.5 の表を再掲）:**

| 操作 | `Cell` | `Origin` | `YawDegrees` | 一様性（§5.4） |
|---|---|---|---|---|
| **原点再設定**（この節） | **`+delta`** | **動かす** | **変えない** | **成立**（全ブロック同一 `delta`） |
| **Z 軸を正面に合わせる**（§2.5） | **変えない** | **変えない** | **書き換える** | **対象外**（`delta` の計算をしないので、一様性を語る前提が無い） |

- **`GridRebase.RebaseCell` の yaw 変化の拒否（`ArgumentException`）は維持する。**
  「回転を混ぜた再配置」は依然として非対応であり、**混ぜないためのガード**として正しい。
- 軸合わせは `GridYaw.AlignWorld` という**別経路**を通る。**`GridRebase` を経由しない**（`Cell` を触らない）。
- **順序に依存しない:** 軸合わせ（yaw のみ変更）→ 原点再設定（並進のみ）も、
  原点再設定 → 軸合わせも、どちらも前提を満たす。`RebaseCell` が見る `old.Yaw == new.Yaw` は常に成り立つ。

> **軸合わせでブロックが動くことの是非は §2.5.5 のとおりユーザー決定（2026-12-02）に従う。**
> 「セル座標を保持する」を選んだので、**見た目ではブロックが回転して動く**のが正しい挙動である。
> §5.4 の一様性は**原点再設定に対する保証**であり、「ワールドが絶対に動かない」という主張ではない。

### 5.6 計算例（入力と期待出力）

前提: `cellSize = 0.5m`, `yaw = 0`。**★Phase 23 以降、原点の y は「検出した床の高さ」であり 0 とは限らない。**
例 1〜4 は **`Origin.y = 0`（床が y=0）** の部屋での計算（従来と同じ）。例 6・7 が Phase 23 の追加。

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
| 新原点 | `(0.13, 0, 0.07)`（足元の XZ のみ。床が y=0 の部屋） |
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

**例 6 — ★Phase 23: 床が y = 0 に無い部屋での最初の配置（不具合の再現と修正）**

| 入力 | 値 |
|---|---|
| 検出した床の高さ | `-0.18m`（tracking space の y=0 より 18cm 下） |
| 頭の位置 | `(0.00, 1.47, 0.00)`（床 -0.18 から 1.65m） |
| レイのヒット | `(1.26, -0.15, -0.72)`（床のわずか上） |

**修正前（`AtFeet` が y を 0 に落とす）:**

```
origin = (0, 0, 0)
y: (-0.15 - 0) / 0.5 = -0.30 → floor = -1 → clamp → 0
cell = (2, 0, -2)
最小コーナーのワールド y = 0 + 0 = 0
→ ブロックの底面が y = 0 に来る。現実の床は y = -0.18 なので 18cm 浮く（= 実際には「沈む」と見える）
```

**修正後（`AtFeetOnFloor(head, -0.18f)`）:**

```
origin = (0.00, -0.18, 0.00)
y: (-0.15 - (-0.18)) / 0.5 = 0.06 → floor = 0
cell = (2, 0, -2)
最小コーナーのワールド y = -0.18 + 0 = -0.18
→ ブロックの底面が現実の床（y = -0.18）に一致する
```

**期待出力:** `cell = (2, 0, -2)`（セルは同じ）。**ワールド位置だけが 18cm 下がり、現実の床に乗る。**

> `clampToFloor` は**修正前も修正後も同じ `cell.Y = 0` を返す**。変わったのは
> 「`cell.Y = 0` がワールドのどこを指すか」だけ。**これが不具合の本体**（`findings.md` §30）。

---

**例 7 — ★Phase 23: 階段を上って原点を再設定する（Y の差分が出る）**

| 入力 | 値 |
|---|---|
| 旧原点 | `(0.00, 0.00, 0.00)`（1 階の床） |
| 新原点 | `(0.00, 1.50, 0.00)`（2 階の床。1.5m 上） |
| ブロック A | `cell (0,0,0)`, `size (1,1,1)`（1 階の床に置いた 0.5m 立方） |
| ブロック B | `cell (0,1,0)`, `size (1,1,1)`（A の上に積んだ 2 段目） |

```
d      = originOld - originNew = (0, -1.50, 0)
d/0.5  = (0, -3.00, 0)
delta  = (0, floor(-3.00 + 0.5 + ε), 0) = (0, -3, 0)      ← y の差分が出る（Phase 23 で初めて）
```

| | 旧セル | 新セル | 旧ワールド最小コーナー y | 新ワールド最小コーナー y | 変位 |
|---|---|---|---|---|---|
| A | `(0,0,0)` | `(0,-3,0)` | `0.00` | `1.50 + (-1.50) = 0.00` | `0.00` |
| B | `(0,1,0)` | `(0,-2,0)` | `0.50` | `1.50 + (-1.00) = 0.50` | `0.00` |

**期待出力:** `delta = (0,-3,0)`。**ワールド位置は 1mm も動かない**（= ブロックは現実に固定）。
セル座標だけが「2 階の床を 0 とする座標系」に書き換わる。

> **`Cell.Y < 0` はそのまま保持する（Phase 23・`H12` 解決済み・2026-12-01）。**
> `-3` / `-2` は「2 階の床を 0 とした座標系での値」であり、**負であることが正しい**。
> `BlockData.IsValid()` は `Cell.Y` の符号を問わない（`Cell` は整数のまま、`SizeCells` は 1..6 のまま、
> 保存形式も v1 のまま）。
>
> **クランプしてはいけない理由（実測）:** クランプすると A/B とも `(0, 0, 0)` になり、
> **1 階のブロックが重なってデータが壊れる**。上の例の 3 ブロック（`Cell.Y = 0, 1, 2`）を
> 2 階（`y = 1.5m`）から再設定すると `Cell.Y = -3, -2, -1` になり、**ワールド y は `0, 0.5, 1` のまま
> 1mm も動かない**（`script eval` で実測）。
>
> 「床より下に置けない」は**入力の制約**であり、配置時の `GridSnapper.clampToFloor` が担う。
> データの不変条件ではない。
> 選択肢は 2 つ:
>
> | 案 | 内容 | 影響 |
> |---|---|---|
> | (i) 現状維持（クランプ + `LogError`） | 2 階へ移すと 1 階のブロックは `Cell.Y = 0` に潰れて重なる | **データが壊れる。** ただし「階段を上って原点を再設定する」操作をしなければ起きない。MVP の割り切りとしては許容できるが、**無言で壊れるわけではない**（`LogError` が出る） |
> | **(ii) `BlockData.IsValid` から `Cell.Y >= 0` を外す（D6 の条件を狭める）** | **負のセル Y を許す。** 床より下のブロックは「床の下に埋まっている」状態として描画される（描画式は変えない） | **データモデルは壊れない。** `Cell` は整数のまま、`SizeCells` は 1..6 のまま、**保存形式も v1 のまま**（`cell.y` は既に 3 成分）。**「ユーザーが床より下に置けない」は `GridSnapper.clampToFloor` が担う**（§2.2）ので、UI 上の制約は失われない |
>
> **(ii) を採用（2026-12-01 ユーザー決定・`H12` 解決済み）。** 理由は「`Cell.Y >= 0` は**入力の制約**であって
> **データの不変条件**ではない」こと。**実装済み**（`BlockData.IsValid` から条件を削除、`GridRebase` のクランプも削除）。
> 入力は `clampToFloor` が守れば足り、データ側で禁じると**原点再設定が壊れる**。
>
> **ただし (ii) は既存テスト 4 件の前提を変える**ため、**ユーザー確認が必要（`blocked`）**:
> `BlockDataTests.Cell_NegativeY_Is_Invalid`（D6）/
> `WorldSessionTests.InvalidBlock_IsRejected` /
> `WorldRepositoryTests.Save_InvalidBlock_ReturnsFalse` /
> `WorldRepositoryTests.Save_ValidationFailure_DoesNotStampTimestamps`。
> **同じ「不正ブロック」を作る別の手段（`SizeCells = 7` / `AlphaPercent = 101` / 未定義の色）が残る**ので、
> テストの**意図**（仕様外を拒否する）は保ったまま書き換えられる。
> **（注: `H12` は 2026-12-01 にユーザー決定済み・実装も完了。上の 4 テストは書き換え済み。
> この段落は当時の検討記録として残す。）**
>
---

**例 8 — ★Phase 24: Z 軸を正面に合わせる（`Cell` は 1 つも変わらない）**

| 入力 | 値 |
|---|---|
| `Origin` | `(0.00, 0.00, 0.00)` |
| 旧 `YawDegrees` | `0.0°` |
| 目の forward | `(0.70711, 0.0, 0.70711)`（水平・北東 45°、傾き 0°） |
| ブロック A | `cell (0,0,0)`, `size (1,1,1)` |
| ブロック B | `cell (4,0,0)`, `size (1,1,1)` |

計算:

```
h          = forward の水平成分 = (0.70711, 0, 0.70711)     |h|² = 0.5 ≥ 0.03015 → 潰れていない
Yaw        = Atan2(h.x, h.z) * Rad2Deg
           = Atan2(0.70711, 0.70711) * 57.29578
           = 0.785398 rad * 57.29578 = 45.0°
IsSameYaw(0.0, 45.0) = false → 適用
```

| | 旧セル | 新セル | 旧ワールド中心 | 新ワールド中心 | 変位の大きさ |
|---|---|---|---|---|---|
| A | `(0,0,0)` | **`(0,0,0)`（不変）** | `(0.25, 0.25, 0.25)` | `(0.3536, 0.25, 0.0000)` | `0.271m` |
| B | `(4,0,0)` | **`(4,0,0)`（不変）** | `(2.25, 0.25, 0.25)` | `(1.7678, 0.25, -1.4142)` | `1.733m` |

計算の内訳（B）:

```
local 中心 = ((4 + 1*0.5)*0.5, (0 + 1*0.5)*0.5, (0 + 1*0.5)*0.5) = (2.25, 0.25, 0.25)
R_y(45) * (2.25, y, 0.25)
  = (2.25*cos45 + 0.25*sin45,  y,  -2.25*sin45 + 0.25*cos45)
  = (0.70711*(2.25+0.25), 0.25, 0.70711*(-2.25+0.25))
  = (1.7678, 0.25, -1.4142)
回転半径 r = sqrt(2.25² + 0.25²) = 2.2638m
変位 = 2*r*sin(Δyaw/2) = 2*2.2638*sin(22.5°) = 1.733m
```

**期待出力:** `YawDegrees = 45.0`、`Origin` 不変、**`Cell` は 2 個とも不変**。
**A も動く（`0.271m`）。** 「原点にあるブロックは動かない」のではない。
**回転の中心は `Origin` という 1 点**であり、ブロックの中心は `Origin` から
`sqrt(0.25² + 0.25²) = 0.354m` 離れているので、回れば動く。
動かないのは `Origin` ちょうどにある点だけである。

> **原点再設定（例 3）との違い:** 例 3 は**全ブロックが同じ `delta` だけセルを動かし、ワールド位置は 0.25m 以内**。
> 例 8 は**セルを 1 つも動かさず、ワールド位置が「`Origin` からの距離 × `2·sin(Δyaw/2)`」だけ動く**。
> **「セルを保つ／ワールド位置を保つ」が正反対**であることが、2 つの操作の本質的な違い。
> **`Origin` から遠いブロックほど大きく動く**ので、広いワールドでは 90° で数 m になり得る（§2.5.8）。

---

**例 9 — ★Phase 24: 真上を向いて押した（射影が潰れる）**

| 入力 | 値 |
|---|---|
| 旧 `YawDegrees` | `45.0°` |
| 目の forward | `(0.0, 1.0, 0.0)`（真上） |

```
h        = (0,1,0) − ((0,1,0)·(0,1,0))·(0,1,0) = (0,0,0)
|h|²     = 0 < 0.03015 → 潰れた
```

**期待出力:** `YawDegrees` は **`45.0°` のまま**（`AlignWorld` は `false`、`outcome = DegenerateForward`）。
`Origin` / `Cell` も不変。トースト「正面の向きが取れません。水平方向を向いてから押してください」。

---

**例 10 — ★Phase 24: 既に同じ向き（no-op）**

| 入力 | 値 |
|---|---|
| 旧 `YawDegrees` | `45.0°` |
| 目の forward | `(0.70703, 0.01, 0.70719)`（ほぼ 45°、わずかに上向き） |

```
h    = 水平射影を正規化 → 角度 ≈ 45.007°
IsSameYaw(45.0, 45.007) = |DeltaDegrees| = 0.007° ≤ 0.1° → true
```

**期待出力:** `YawDegrees` は **`45.0°` のまま**（`AlreadyAligned`）。
**`NotifyWorldMutated` を呼ばないので `IsDirty` は変わらない。** 見た目も動かない。

---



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
| D6 | `cell.Y >= 0`。`-1` は `IsValid() == false` | `BlockDataTests.Cell_NegativeY_Is_Invalid`。**★Phase 23: `H12`（§`02` §5.6 例 7）で「この条件を外すか」をユーザー確認中。外す場合はこの行と 4 テストを書き換える** |

| D7 | 保存→読込の往復で `WorldData` の全フィールドが一致する（`originMm` はミリメートル整数として一致） | `WorldRepositoryTests.SaveAndLoad_RoundTrip` / `OriginMm_RoundTrip_IsExact` |
| D8 | `Unknown` な `color` 文字列は `IsValid() == false`（`Enum.TryParse` 失敗） | `BlockDataTests.UndefinedColor_Is_Invalid` / `WorldFileMapperTests.ColorToName_RejectsUndefined` |
| D9 | `schemaVersion > 1` のファイルは `LoadStatus.UnsupportedVersion` を返し、`corrupt/` へ移動**しない** | `WorldRepositoryTests.Load_UnsupportedVersion_ReturnsUnsupported_WithoutQuarantine` |
| D10 | 破損ファイルの読込は `LoadStatus.Corrupt` を返し、`corrupt/` に退避ファイルが存在する | `WorldRepositoryTests.Load_BrokenJson_ReturnsCorrupt_AndQuarantines` |
| D11 | `RebaseCell` は全ブロックに同一 `delta` を返す（2 個以上のブロックで検証） | `GridRebaseTests.Rebase_Delta_IsIndependentOfCell` / `Rebase_ShiftIsUniform` |
| D12 | `RebaseCell` 後のブロック間距離は保存前と一致する（`1e-4` 以内） | `GridRebaseTests.Rebase_PreservesPairwiseDistance` |
| **D13** | **`YawDegrees` が同じなら、原点再設定で全ブロックのワールド位置は一様に平行移動する（軸は X / Y / Z の 3 軸すべて）。`Cell.Y` は `delta.Y` だけ変化する**（Phase 23 で「変化しない」から変更） | `GridRebaseTests.Rebase_DoesNotChangeCellY` を **`Rebase_ChangesCellYByDeltaY`** に改名。`delta.Y == 0` の入力では従来どおり不変（`[TestCase]` で両方） |
| D14 | `YawDegrees` が異なるフレーム間の `RebaseCell` は `ArgumentException` | `GridRebaseTests.Rebase_Throws_WhenYawDiffers` |
| D15 | 同一 `WorldData` を 2 回保存しても内容が同一（`modifiedUtc` を除く） | `WorldRepositoryTests.Save_Twice_ProducesIdenticalContent` |
| **D16** | `SnapEpsilonCells` は 1e-4 セル（0.05mm）。`GridSnapper` と `GridRebase` が**同じ定数**を参照する | `BlockSpecTests.GridSpec_SnapEpsilon_IsSmallEnough` / `GridRebaseTests.SnapEpsilon_IsSharedBySnapperAndRebase` |
| **D17** | 浮動小数の往復誤差で「ちょうどグリッド線 / ちょうど半セル」の点が 1 セルずれない | `GridSnapperTests.Snap_OnGridLine_WithRotation_DoesNotFallBackOneCell` / `GridRebaseTests.Rebase_ExactCellBoundary_WithFloatNoise_DoesNotShiftOneCell` |
| **D18** | `TryAddBlock` は呼び出し元の `BlockData` と参照を共有しない | `WorldSessionTests.AddBlock_DoesNotShareCallerInstance` / `AddBlock_ReusedPreviewInstance_KeepsEarlierBlocks` |
| **D19** | `BeginRestored` は `IsDirty == true` で開始する（ブロック 0 個なら `false`） | `AutosaveRestoreTests.BeginRestored_StartsDirty` / `BeginRestored_EmptyWorld_IsNotDirty` |
| **D20** | 原子的書き込みの失敗経路で旧内容と `.tmp` の少なくとも一方が残る | `WorldRepositoryTests.Save_ReplaceAndPromoteBothFail_OldFileSurvives` / `Save_UnrecoverableFailure_KeepsTmpAsLastCopy` |
| **D21** | 保存に失敗しても `CreatedUtc` / `ModifiedUtc` を進めない | `WorldRepositoryTests.Save_Failure_DoesNotStampTimestamps` / `Save_ValidationFailure_DoesNotStampTimestamps` |
| **D22** | **`FloorRegion` は `GridFrame` に含まれない**（`GridFrame` は `Origin` + `YawDegrees` の 2 フィールドのまま） | **新規** `FloorRegionTests.WorldFileModel_HasNoFloorField` / `GridFrame_HasOnlyOriginAndYaw` |
| **D23** | `FloorRegion.ContainsXZ` は**境界上を内側**として返す。3 点未満の輪郭は `IsValid == false` | **新規** `FloorRegionTests.ContainsXZ_OnBoundary_IsInside` / `Create_WithTwoPoints_IsInvalid` |
| **D24** | `FloorRegion.Fallback` は ±10m の正方形で、`HeightMeters == 0`（**tracking space の床。`feetPosition.y` ではない**）、中心は足下の XZ | **新規** `FloorRegionTests.Fallback_IsTwentyMetersSquare_AtFeet` |
| **D25** | `PlacementReachability` は **6 方向の面接する**配置を許可し、辺・頂点だけの接触は許可しない | **新規** `PlacementReachabilityTests.FaceAdjacent_*` / `EdgeTouchingOnly_IsRejected` |
| **D26** | 保存形式は v1 のまま。床のフィールドを JSON に足さない | **新規** `WorldFileMapperTests.V1Schema_HasNoFloorKey`（既存ファイルの往復） |
| **D27**（Phase 23） | **`GridFrame.Origin.y` は「検出した床の高さ」であり、`AtFeetOnFloor(head, h)` が `h` をそのまま入れる。非有限値は `0` に落とす** | **新規** `GridFrameHeightTests.AtFeetOnFloor_UsesFloorHeight` / `AtFeetOnFloor_NaN_FallsBackToZero` / `AtFeetOnFloor_KeepsXZFromHead` |
| **D28**（Phase 23） | **`AtFeet(head)` は y = 0 を返す（tracking space の床）。既存の契約を変えない** | **既存** `GridSnapperTests.Frame_AtFeet_DropsY`（**無変更で通る**） |
| **D29**（Phase 23） | **`GridSnapper.SnapMinCell(frame, hit, clampToFloor: true)` は `frame.Origin.y` より下のセルを `cell.Y = 0` にクランプする**（フレームローカル基準） | **新規** `GridSnapperTests.Snap_WithRaisedFloor_ClampsToFrameZero` / `Snap_BelowRaisedFloor_IsClampedToZero` |
| **D30**（Phase 23） | **`GridRebase.RebaseWorld(world, newOrigin)` は `newOrigin.y` を保持する**（0 に落とさない）。`delta.Y = Quantize(oldY - newY)` | **新規** `GridRebaseTests.RebaseWorld_KeepsOriginY` / `RebaseWorld_VerticalMove_ProducesDeltaY` |
| **D31**（Phase 23） | **`originMm.y` は mm 整数として往復する**（`y = 0` 以外でも） | **新規** `WorldRepositoryTests.OriginMmY_RoundTrip_IsExact` / `WorldFileMapperTests.ToMillimeters_PreservesY` |
| **D32**（Phase 23） | **`FloorRegion.HeightMeters` は配置・描画に使われない**（`GridFrame.Origin.y` だけが基準）。両者が `1mm` を超えて食い違っても `GridFrame` は書き換わらない | **新規** `FloorSurfaceServiceTests.DetectedFloorHeight_DoesNotMutateFrame`（`FakeFloorSurfaceProvider` で `HeightMeters = 0.8f` の床を配信し、`WorldRenderer.Frame.Origin.y` が変わらないこと） |
| **D33**（Phase 24） | **`GridYaw.TryFromForward` は `Atan2(h.x, h.z)` を使う。`Quaternion.Euler(0, yaw, 0) * Vector3.forward` が元の水平 forward に一致する**（符号の意味論的固定） | **新規** `GridYawTests.FromForward_Zero_Degrees_ForWorldForward` / `FromForward_Ninety_Degrees_ForWorldRight` / `FromForward_MatchesQuaternionForward`（`[TestCase]` で 4 方位 + 任意角） |
| **D34**（Phase 24） | **射影が潰れたら（水平から `80°` 超 / 非有限値）yaw を変えない**（`DegenerateForward`） | **新規** `GridYawTests.FromForward_StraightUp_IsDegenerate` / `FromForward_StraightDown_IsDegenerate` / `AlignWorld_Degenerate_KeepsCurrentYaw` |
| **D35**（Phase 24） | **`GridYaw.AlignWorld` は `Frame.YawDegrees` だけを書き換え、`Frame.Origin` と `Blocks[].Cell` を 1 つも変えない** | **新規** `GridYawTests.AlignWorld_DoesNotChangeOrigin` / `AlignWorld_DoesNotChangeAnyCell` / `AlignWorld_KeepsCellCount` |
| **D36**（Phase 24） | **既に同じ向き（`SameYawEpsilonDegrees = 0.1°` 以内）なら `AlignWorld` は `false` を返し、`YawDegrees` を書かない**（= 呼び出し側が `NotifyWorldMutated` を呼ばないので dirty にならない） | **新規** `GridYawTests.AlignWorld_AlreadyAligned_ReturnsFalse` / `GridYawTests.AlignWorld_WithinEpsilon_DoesNotWrite` |
| **D37**（Phase 24） | **`GridRebase.RebaseCell` は yaw が異なるフレームで `ArgumentException`（D14 を維持）。`AlignWorld` は `GridRebase` を通らない** | **既存** `GridRebaseTests.Rebase_Throws_WhenYawDiffers`（**無変更で通る**）+ **新規** `GridYawTests.AlignWorld_AfterAlignment_RebaseStillWorks`（軸合わせ → 原点再設定が成功する） |
| **D38**（Phase 24） | **`GridLineRenderer` は床ポリゴンがあるとき、yaw が変わったらメッシュを作り直す。床が無い（矩形）ときは作り直さない** | **新規** `GridLineRendererTests.GridLineRenderer_PolygonWithYawChange_RebuildsMesh` / `GridLineRenderer_RectangleWithYawChange_DoesNotRebuild`。**既存の `GridLineRenderer_SamePolygon_DoesNotRebuild` の手順 2 を書き換える**（`02` §2.5.7） |


---

## 8. データモデル層の課題（`wants.md` との関係）

| # | 課題 | 現状 |
|---|---|---|
| DM1 | **`cellSizeMm != 500` を「破損」として退避する前方互換の罠**（§3.8） | セルサイズを変えると旧ワールドが一覧から消える（データは `corrupt/` に残る）。仕様変更前に「移行」か「非対応扱い」かを決める必要がある |
| DM2 | **`IWorldClock` が `Core/Storage` にある**（名前空間は `Mrocks.Platform`） | 設計書 §1.1.1（`01`）のとおり意図的な逸脱。ただし `Platform.Abstractions` を参照しない層からも見えるので「時刻はプラットフォーム固有」という理解とはずれる |
| DM3 | **`WorldSession.BeginRestored` 直後に `DiscardChanges` すると空ワールドへ戻る** | 現状の遷移では到達しない（復元直後に破棄する経路が無い）。到達可能にするなら「保存済み = 仮想スナップショット」をユーザーに説明する必要がある |
| DM4 | **スキップした不正ブロックの件数を UI に出していない** | `LoadResult.Message` に載り、`WorldRenderer.SkippedIndices` にも残るが、`StatusBanner` へは流していない |
| DM5 | **`BlockEdgeMeters` が実装で使われていない** | 辺の指定は `Int3 SizeCells`（セル数）で行い、`BlockEdgeMeters` は enum として残っているだけ。`BlockEdgeMetersExtensions`（6 段階の列挙）も未実装。UI は `BlockSpec.MinCellsPerAxis..MaxCellsPerAxis` から直接生成する |
| **DM6** | **`FloorRegion` は「1 枚の水平多角形」だけを表す** | MRUK の High Fidelity シーン（V2）は床が複数あり得る（`MRUKRoom.FloorAnchors` がリスト）。本設計は **V1（床 1 枚）前提**で、`FloorAnchors` が複数あるときは「ユーザーの足元を含む床」を 1 枚だけ採用する（§`03` §1.6.4）。V2 への対応は将来（`Findings` の `MRUKSettings.EnableHighFidelityScene` は現在「無効・警告して V1 に落ちる」実装） |
| **DM7** | **床ポリゴンの頂点数に上限が無い** | MRUK の `PlaneBoundary2D` は数十点程度（実測のサンプル部屋で 4〜20 点）だが、確定していない。クリップと内外判定は O(頂点数) なので、極端に多いと毎フレームの判定が重くなる。**対策:** `FloorSurfaceService` が変更検出したときだけ判定し、結果をキャッシュする（§`03` §1.6.4）。**上限値は実機で測ってから決める**（未確定） |
| **DM8**（Phase 23） | **`GridFrame.Origin.y` と `FloorRegion.HeightMeters` が同じ「床の高さ」を 2 か所に持つ** | **`GridFrame.Origin.y` を正とし、`FloorRegion.HeightMeters` は診断用の観測値に格下げした**（§2.1.2 (g)）。**食い違いは自動補正しない**（`1mm` 超で `Log` 1 回）。自動補正すると「勝手にワールドが上下する」ため。**「同じ値が 2 つある」ことが将来の不具合源になり得る**ので、`FloorSurfaceService.OnFloorChanged` が `Origin.y` を書かないことをテストで固定する（D32） |
| **DM9**（Phase 23・**解決済み 2026-12-01**） | ~~`BlockData.IsValid` の `Cell.Y >= 0` が「階段を上って原点を再設定する」と衝突する~~ | §5.6 例 7 / `H12`。**ユーザー決定: 負の `Cell.Y` を許可。** `BlockData.IsValid` から条件を削除し、`GridRebase` のクランプも削除した。**ワールド位置は 1mm も動かない**（`script eval` で実測） |
| **DM10**（Phase 23） | **`originMm.y != 0` で保存されたワールドを別の tracking space で開くと浮く / 沈む** | **`x` / `z` でも同じ問題**（既存）。`wants.md` は部屋の一致を要求していないので**設計上の既知の制約**。`manual.md` の「トラブル」に「原点を再設定してください」を 1 行足す（§`02` §2.1.2 (f)） |

