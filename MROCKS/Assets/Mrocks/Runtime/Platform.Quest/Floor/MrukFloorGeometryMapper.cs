namespace Mrocks.Platform.Quest.Floor
{
    using System.Collections.Generic;
    using UnityEngine;
    using Mrocks.Core.Grid;

    /// <summary>
    /// MRUK の床アンカー → <see cref="FloorRegion"/> の変換（純関数）。設計 01 §5.8.3。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>MRUK の型を引数に取らない</b>（<see cref="Transform"/> + <see cref="Vector2"/> 配列だけ）。
    /// これで EditMode テストが <c>MRUKRoom</c> / <c>MRUKAnchor</c> を組み立てずに変換規則を固定できる
    /// （設計 01 §5.8.4）。<see cref="Transform.TransformPoint(Vector3)"/> は Unity の実装なので
    /// EditMode で動く。
    /// </para>
    /// <para>
    /// <b>変換式（設計 01 §5.8.3）:</b>
    /// <code>
    /// worldPoint = floorAnchor.TransformPoint(new Vector3(localBoundary[i].x, localBoundary[i].y, 0f))
    /// worldXZ    = new Vector2(worldPoint.x, worldPoint.z)
    /// height     = floorAnchor.position.y
    /// </code>
    /// </para>
    /// <para>
    /// <b><c>z = 0</c> を渡す理由:</b> <c>PlaneBoundary2D</c> は<b>アンカーローカルの XY 平面</b>の点なので
    /// Z は 0。<c>MRUKRoom.CalculateRoomOutlineAndBounds</c> も同じことをしている
    /// （<c>MRUKRoom.cs</c> L886 / L907 で実読）。
    /// </para>
    /// </remarks>
    public static class MrukFloorGeometryMapper
    {
        /// <summary>
        /// アンカーローカルの輪郭をワールド XZ の <see cref="FloorRegion"/> へ変換する。
        /// 3 点未満・非有限値は無効な床として返す（<b>例外を投げない</b>）。
        /// </summary>
        /// <param name="floorAnchor">
        /// 床アンカーの <see cref="Transform"/>。位置・回転・スケールをすべて反映する
        /// （<see cref="Transform.TransformPoint(Vector3)"/> がローカル → ワールドの変換そのもの）。
        /// </param>
        /// <param name="localBoundary">
        /// アンカーローカルの輪郭（<c>MRUKAnchor.PlaneBoundary2D</c>）。<c>null</c> 可。
        /// </param>
        /// <remarks>
        /// <b><paramref name="floorAnchor"/> が <c>null</c> なら無効な床を返す。</b>
        /// 座標系が決まらないので変換できない（例外を投げない）。
        /// </remarks>
        public static FloorRegion ToFloorRegion(
            Transform floorAnchor,
            IReadOnlyList<Vector2> localBoundary)
        {
            if (floorAnchor == null) return FloorRegion.Create(0f, null);

            return FloorRegion.Create(floorAnchor.position.y, ToWorldBoundaryXZ(floorAnchor, localBoundary));
        }

        /// <summary>
        /// アンカーローカルの輪郭を、その場でワールド XZ へ落とす（多角形だけが欲しいとき）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>判定順を純ロジックへ切り出すため</b>に用意する。設計 01 §5.8.4 の
        /// <c>MrukFloorSelectionPlanner.Candidate.WorldBoundaryXZ</c> がこの形を要求する。
        /// </para>
        /// <para>
        /// <b>変換式はここ 1 か所にだけ書く</b>（<see cref="ToFloorRegion"/> もこの関数を通す）。
        /// 2 か所に書くと、片方だけ直して変換規則がずれる。
        /// </para>
        /// </remarks>
        public static Vector2[] ToWorldBoundaryXZ(
            Transform floorAnchor,
            IReadOnlyList<Vector2> localBoundary)
        {
            int count = localBoundary?.Count ?? 0;
            if (floorAnchor == null || count == 0) return System.Array.Empty<Vector2>();

            var worldXZ = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                Vector2 local = localBoundary[i];
                Vector3 world = floorAnchor.TransformPoint(new Vector3(local.x, local.y, 0f));
                worldXZ[i] = new Vector2(world.x, world.z);
            }

            return worldXZ;
        }
    }
}
