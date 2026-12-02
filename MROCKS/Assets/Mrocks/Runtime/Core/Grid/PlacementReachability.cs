namespace Mrocks.Core.Grid
{
    using System.Collections.Generic;
    using Mrocks.Core.Model;

    /// <summary>1 セルにブロックを置けるか。設計 02 §2.4.5 / 03 §1.6.6。</summary>
    /// <remarks>
    /// <b>値を詰めない。</b>ログ・トーストにこの名前が出る。並びを変えると過去のログの意味が変わる
    /// （<c>PlacementTargetKind.Air</c> を残したのと同じ理由）。
    /// </remarks>
    public enum PlacementRejection
    {
        /// <summary>置ける。</summary>
        None = 0,

        /// <summary>床ポリゴンの内側でも、配置済みブロックの面の隣でもない。</summary>
        NotOnFloorOrAdjacent = 1,

        /// <summary>床の内側だが、ブロックの寸法が床からはみ出す。</summary>
        FootprintOutOfFloor = 2,

        /// <summary>
        /// 配置済みブロックと重なる（<see cref="BlockData.HasSameBounds"/> の完全一致以外の交差も含む）。
        /// </summary>
        OverlapsExistingBlock = 3
    }

    /// <summary>
    /// 決まったセルに置けるかを判定する（純ロジック）。設計 02 §2.4.5 / 03 §1.6.6。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>2 段構えの 2 段目。</b>① レイ → セル（<c>BlockPlacementPlanner.Resolve</c>・
    /// <c>SurfaceOffsetMeters</c> / <c>FacingNormal</c> はそちらの話）→ ② セル → 置けるか（ここ）→
    /// ③ 置ける → 実行（<c>BlockPlacementController.TryPlace</c>）。
    /// ①に床判定を混ぜると、既存の `BlockPlacementTests` 24 件の意味が変わり、積み上げの回帰が
    /// 読みにくくなる（設計 03 §1.6.6.1 の案 C を却下した理由）。
    /// </para>
    /// <para>
    /// <b>積み上げ（上面ヒット → <c>cell + (0,1,0)</c>）はここで <c>adjacent == true</c> になる</b>ので
    /// そのまま通る。
    /// </para>
    /// <para>
    /// <b>例外を投げない（設計 03 §7 の I34）。</b><paramref name="floor"/> が <c>null</c> なら
    /// 「床なし」= 全拒否（<see cref="PlacementRejection.NotOnFloorOrAdjacent"/>）、
    /// <paramref name="blocks"/> が <c>null</c> なら「配置済みブロックなし」として扱う。
    /// </para>
    /// </remarks>
    public static class PlacementReachability
    {
        /// <summary>
        /// セルに置けるかを判定する。<b>純関数</b>（床・ブロック集合・フレームを受け取るだけ）。
        /// </summary>
        /// <param name="frame">ワールドの座標系。</param>
        /// <param name="floor">現在の床（フォールバック済み）。<c>null</c> は「床なし」= 全拒否。</param>
        /// <param name="blocks">配置済みブロック（<see cref="WorldData.Blocks"/> など）。<c>null</c> は空。</param>
        /// <param name="cell">置きたい最小コーナーセル。</param>
        /// <param name="sizeCells">置きたい寸法（セル数）。</param>
        /// <param name="allowAdjacent">
        /// <c>true</c>（既定）なら「床の内側 <b>または</b> 既存ブロックに面で接する」を許可する。
        /// <b>ユーザー決定 2026-11-30「床ポリゴンの外にはみ出す『ブロックに接する配置』は許可する」は
        /// この既定値で満たす。</b><c>false</c> にすると「床の内側だけ」に狭める
        /// （テスト・将来の厳格モード用）。
        /// </param>
        /// <remarks>
        /// <b>判定順（設計 02 §2.4.5）。</b>上から評価し、最初に該当した理由を返す。
        /// <list type="number">
        /// <item><description><c>floor == null</c> または無効 → <see cref="PlacementRejection.NotOnFloorOrAdjacent"/></description></item>
        /// <item><description>既存ブロックと同じ領域 / 交差 → <see cref="PlacementRejection.OverlapsExistingBlock"/></description></item>
        /// <item><description>4 隅の内側数を数える（0..4）。</description></item>
        /// <item><description>1〜3 隅（一部だけはみ出す） → <see cref="PlacementRejection.FootprintOutOfFloor"/></description></item>
        /// <item><description><c>inFloor</c>（4 隅）または <c>adjacent</c>（面で接する）でなければ
        /// <see cref="PlacementRejection.NotOnFloorOrAdjacent"/></description></item>
        /// <item><description><see cref="PlacementRejection.None"/></description></item>
        /// </list>
        /// </remarks>
        public static PlacementRejection Evaluate(
            GridFrame frame,
            FloorRegion floor,
            IReadOnlyList<BlockData> blocks,
            Int3 cell,
            Int3 sizeCells,
            bool allowAdjacent = true)
        {
            // 手順 1: 床が無ければ全拒否。
            if (floor == null || !floor.IsValid) return PlacementRejection.NotOnFloorOrAdjacent;

            // 防御: 寸法が 0 以下なら領域を持たない。設計 02 §2.4.5 の手順には無い入力なので、
            // 「置けない」に倒す（呼び出し側は BlockData.IsValid で 1..6 を保証している）。
            if (sizeCells.X <= 0 || sizeCells.Y <= 0 || sizeCells.Z <= 0)
            {
                return PlacementRejection.FootprintOutOfFloor;
            }

            // 手順 2: 重なり。完全一致だけでなく AABB の交差も見る。
            if (OverlapsAny(blocks, cell, sizeCells)) return PlacementRejection.OverlapsExistingBlock;

            // 手順 3: 4 隅の内側数。
            int insideCorners = floor.CountFootprintCornersInside(frame, cell, sizeCells);

            // 手順 4: 一部だけはみ出す（0 = 全部外 / 4 = 全部内 のどちらでもない）。
            if (insideCorners > 0 && insideCorners < 4) return PlacementRejection.FootprintOutOfFloor;

            // 手順 5: 床の内側（4 隅）か、既存ブロックに面で接するか。
            bool inFloor = insideCorners == 4;
            bool allowed = allowAdjacent
                ? inFloor || ExistsFaceAdjacent(blocks, cell, sizeCells)
                : inFloor;

            if (!allowed) return PlacementRejection.NotOnFloorOrAdjacent;

            // 手順 6。
            return PlacementRejection.None;
        }

        /// <summary>
        /// 6 方向の面で既存ブロックに接するか（設計 02 §2.4.5 の案 A）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>26 近傍（辺・頂点）は採らない。</b>辺で接するだけのブロックは重力を無視した浮遊に見え、
        /// <c>wants.md</c> の「現実空間で行う Minecraft」の見た目から外れる（設計 03 の I32）。
        /// </para>
        /// <para>
        /// <b>中心間距離で代用しない。</b>寸法が 1 セル超のブロックでは誤判定する
        /// （3m のブロックの中心は 1.5m 先）。
        /// </para>
        /// <para>
        /// 「面で接する」の判定は<b>セルの整数区間の接触</b>で行う。置きたい領域
        /// <c>[cell, cell + sizeCells)</c> を、6 方向それぞれについて<b>その向きへ 1 セル広げた領域</b>
        /// （<c>-X</c> なら <c>[cell.X - 1, cell.X + sizeCells.X)</c>、<c>+X</c> なら
        /// <c>[cell.X, cell.X + sizeCells.X + 1)</c>）が既存ブロックの占める領域と交差するかを調べる。
        /// </para>
        /// <para>
        /// <b>負方向を <c>cell - sizeCells</c> にしてはいけない（2026-12-01 のレビュー指摘）。</b>
        /// それは「幅の分だけずらす」＝移動量が <c>sizeCells</c> という意味になり、幅 3 の領域なら
        /// 2 セル分の隙間を跨いで「接している」と誤判定する（幅 1 のブロックばかり触っていると気づけない）。
        /// <c>wants.md</c> の「配置したブロックに接する場所に限定する」と不変条件 I32 に反していた。
        /// 正しい移動量は<b>常に 1 セル</b>（<see cref="OverlapsInflated"/>）。
        /// </para>
        /// <para>
        /// <b>重なっているブロックも真になる。</b>広げた領域は置きたい領域自身を含むため。
        /// 呼び出し側（<see cref="Evaluate"/>）は<b>重なりを先に</b>判定して
        /// <see cref="PlacementRejection.OverlapsExistingBlock"/> を返すので、ここへは届かない。
        /// </para>
        /// </remarks>
        public static bool ExistsFaceAdjacent(IReadOnlyList<BlockData> blocks, Int3 cell, Int3 sizeCells)
        {
            if (blocks == null) return false;

            for (int i = 0; i < blocks.Count; i++)
            {
                BlockData block = blocks[i];
                if (block == null) continue;

                if (OverlapsInflated(cell, sizeCells, 1, 0, 0, block)) return true;
                if (OverlapsInflated(cell, sizeCells, -1, 0, 0, block)) return true;
                if (OverlapsInflated(cell, sizeCells, 0, 1, 0, block)) return true;
                if (OverlapsInflated(cell, sizeCells, 0, -1, 0, block)) return true;
                if (OverlapsInflated(cell, sizeCells, 0, 0, 1, block)) return true;
                if (OverlapsInflated(cell, sizeCells, 0, 0, -1, block)) return true;
            }

            return false;
        }

        /// <summary>
        /// 置きたい領域が既存ブロックのいずれかと交差するか（AABB）。
        /// </summary>
        /// <remarks>
        /// <see cref="BlockData.HasSameBounds"/> は完全一致のみなので、寸法の違う重なりを取り逃す
        /// （設計 02 §2.4.5 の手順 2 の注記）。
        /// </remarks>
        public static bool OverlapsAny(IReadOnlyList<BlockData> blocks, Int3 cell, Int3 sizeCells)
        {
            if (blocks == null) return false;

            for (int i = 0; i < blocks.Count; i++)
            {
                BlockData block = blocks[i];
                if (block == null) continue;
                if (Overlaps(cell, sizeCells, block)) return true;
            }

            return false;
        }

        /// <summary>
        /// 置きたい領域（最小コーナー + セル数）が、1 個の既存ブロックと交差するか。
        /// </summary>
        /// <remarks>
        /// <b>半開区間で比べる。</b>セル <c>i</c> は <c>[i, i+1)</c> を占める（設計 02 §2.1）ので、
        /// 隣り合うセルは「交差しない」であり、「面で接する」は別の判定。
        /// </remarks>
        public static bool Overlaps(Int3 cell, Int3 sizeCells, BlockData block)
        {
            if (block == null) return false;

            return cell.X < block.Cell.X + block.SizeCells.X
                && cell.X + sizeCells.X > block.Cell.X
                && cell.Y < block.Cell.Y + block.SizeCells.Y
                && cell.Y + sizeCells.Y > block.Cell.Y
                && cell.Z < block.Cell.Z + block.SizeCells.Z
                && cell.Z + sizeCells.Z > block.Cell.Z;
        }

        /// <summary>
        /// 置きたい領域を<b>指定した 1 軸の向きへ 1 セル広げた</b>領域が、既存ブロックと交差するか。
        /// </summary>
        /// <param name="cell">置きたい最小コーナーセル。</param>
        /// <param name="sizeCells">置きたい寸法（セル数）。</param>
        /// <param name="dx">X 軸の広げる向き。-1 / 0 / +1 のいずれか（同時に 1 軸だけ）。</param>
        /// <param name="dy">Y 軸の広げる向き。</param>
        /// <param name="dz">Z 軸の広げる向き。</param>
        /// <param name="block">比べる既存ブロック。</param>
        /// <remarks>
        /// <para>
        /// <b>負方向は「最小コーナーを 1 減らす」と「寸法を 1 足す」の両方を変える。</b>
        /// 片方だけ変えると広がる向きが逆になる（<c>+X</c> に広げたいのに <c>-X</c> が伸びる）。
        /// 幅 <c>sizeCells</c> の分だけ最小コーナーを動かす実装（2026-12-01 まで）は、
        /// 移動量が 1 セルではなく <c>sizeCells</c> セルになり、<b>幅 - 1 セル分の隙間を跨いで</b>
        /// 「面で接している」と誤判定していた。
        /// </para>
        /// <para>
        /// 広げる前の領域（<paramref name="cell"/> / <paramref name="sizeCells"/> そのもの）も
        /// 含まれるので、<b>既存ブロックと重なる配置も <c>true</c> になる</b>。
        /// 重なりの拒否は <see cref="Evaluate"/> の手順 2 が先に行う。
        /// </para>
        /// </remarks>
        private static bool OverlapsInflated(
            Int3 cell, Int3 sizeCells, int dx, int dy, int dz, BlockData block)
        {
            if (block == null) return false;

            // 負方向へ広げるときは最小コーナーを 1 減らす。正方向は最小コーナーのまま。
            var inflated = new Int3(
                cell.X + (dx < 0 ? -1 : 0),
                cell.Y + (dy < 0 ? -1 : 0),
                cell.Z + (dz < 0 ? -1 : 0));

            // 広げた軸だけ寸法を 1 足す（向きに依らない）。
            var inflatedSize = new Int3(
                sizeCells.X + (dx != 0 ? 1 : 0),
                sizeCells.Y + (dy != 0 ? 1 : 0),
                sizeCells.Z + (dz != 0 ? 1 : 0));

            return Overlaps(inflated, inflatedSize, block);
        }
    }
}
