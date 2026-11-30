namespace Mrocks.Core.Grid
{
    using UnityEngine;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>
    /// レイのヒット点 → セル座標のスナップ計算（純関数）。設計 02 §2.2。
    /// </summary>
    public static class GridSnapper
    {
        /// <summary>
        /// レイのヒット点 → 配置するブロックの最小コーナーセル。
        /// </summary>
        /// <param name="frame">ワールドの座標系。</param>
        /// <param name="worldHit">ワールド座標のヒット点。</param>
        /// <param name="clampToFloor">床下（Y &lt; 0）を 0 にクランプするか。既定 ON。</param>
        /// <remarks>
        /// <see cref="Mathf.FloorToInt"/> は負値でも正しく床方向へ丸める
        /// （-0.72 / 0.5 = -1.44 → -2）。(int) キャストは 0 方向へ切り捨てるので使わない（設計 02 §2.2 の注記）。
        /// </remarks>
        public static Int3 SnapMinCell(GridFrame frame, Vector3 worldHit, bool clampToFloor = true)
        {
            Vector3 local = frame.WorldToLocal(worldHit);
            var cell = new Int3(CellFromLocal(local.x), CellFromLocal(local.y), CellFromLocal(local.z));
            if (clampToFloor && cell.Y < 0) cell.Y = 0;
            return cell;
        }

        /// <summary>
        /// フレームローカル座標 1 軸 → セル番号。
        /// 仕様は <c>floor(v / 0.5)</c>（<see cref="GridSpec.SnapEpsilonCells"/> の許容値つき）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>設計からの逸脱（意図的）:</b> 設計 02 §2.2 は <c>floor(local / 0.5)</c> と素朴に書くが、
        /// <c>WorldToLocal</c> は <c>Quaternion.Euler</c> を通すため、yaw ≠ 0 では
        /// 「ちょうどグリッド線上の点」が <c>-6.6e-08</c> のような負の極小値になり、
        /// <c>floor</c> で 1 セル手前へ落ちる（実測: yaw=90, hit (0,0,-1.1) の Z が -1 になる）。
        /// </para>
        /// <para>
        /// 許容値は <see cref="GridSpec.SnapEpsilonCells"/>（1e-4 セル = 0.05mm）を <see cref="GridRebase"/> と共有する。
        /// <c>Mathf.Round</c> も <c>(int)</c> キャストも使わない。
        /// </para>
        /// </remarks>
        public static int CellFromLocal(float local)
        {
            float cells = local / GridSpec.CellSizeMeters;
            return Mathf.FloorToInt(cells + GridSpec.SnapEpsilonCells);
        }
    }
}
