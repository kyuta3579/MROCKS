namespace Mrocks.App.World
{
    using System.Collections.Generic;
    using UnityEngine;
    using Mrocks.Core.Spec;

    /// <summary>
    /// 0.5m グリッド線の線分リスト（フレームローカル座標）。設計 04 T7 の仕様表が正典。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>面を 3 枚に限定する</b>（全空間に格子を張ると数百本になり、モバイル GPU では無駄）。
    /// X / Y / Z の 3 軸すべての方向の線が出るので <c>wants.md</c> の「xyz それぞれで表示」を満たす。
    /// </para>
    /// <list type="table">
    /// <item>
    /// <term>床 <c>Y = 0</c></term>
    /// <description>X 方向 21 本 + Z 方向 21 本 = 42</description>
    /// </item>
    /// <item>
    /// <term>縦面 <c>Z = 0</c></term>
    /// <description>X 方向 7 本 + Y 方向 21 本 = 28</description>
    /// </item>
    /// <item>
    /// <term>縦面 <c>X = 0</c></term>
    /// <description>Z 方向 7 本 + Y 方向 21 本 = 28</description>
    /// </item>
    /// </list>
    /// <para>
    /// 本数は <see cref="GridSpec"/> の定数から算出する。<b>21 や 98 をリテラルで書かない</b>
    /// （範囲を変えたときに本数が追随しないため）。テストで 42 / 28 / 28 を固定する。
    /// </para>
    /// <para>
    /// 座標はフレームローカル。原点・yaw は呼び出し元（<see cref="GridLineRenderer"/>）が
    /// GameObject の Transform で表現する。yaw が変わってもメッシュを作り直さずに済む。
    /// </para>
    /// </remarks>
    public static class GridLineSpec
    {
        /// <summary>
        /// 「走査軸方向の線」の本数 = 走査する別軸のセル数 * 2 + 1。
        /// 例: 床の X 方向の線は Z を走査するので <c>2 * DisplayHalfCellsZ + 1</c>。
        /// </summary>
        /// <param name="halfCellsAlongOtherAxis">走査する軸の ±セル数。</param>
        public static int LinesAcrossScan(int halfCellsAlongOtherAxis) => 2 * halfCellsAlongOtherAxis + 1;

        /// <summary>上方向（Y）の線の本数 = 0 を含むので <c>DisplayCellsY + 1</c>。</summary>
        public static int LinesAlongY => GridSpec.DisplayCellsY + 1;

        // ------------------------------------------------------------------
        // 床（Y = 0）
        // ------------------------------------------------------------------

        /// <summary>床の X 方向の線（Z を走査）。既定 <c>2*10+1 = 21</c>。</summary>
        public static int FloorLinesAlongX => LinesAcrossScan(GridSpec.DisplayHalfCellsZ);

        /// <summary>床の Z 方向の線（X を走査）。既定 <c>2*10+1 = 21</c>。</summary>
        public static int FloorLinesAlongZ => LinesAcrossScan(GridSpec.DisplayHalfCellsX);

        /// <summary>床の本数（X 方向 + Z 方向）。既定 42。</summary>
        public static int FloorLineCount => FloorLinesAlongX + FloorLinesAlongZ;

        // ------------------------------------------------------------------
        // 縦面 Z = 0
        // ------------------------------------------------------------------

        /// <summary>縦面 <c>Z=0</c> の X 方向の線（Y を走査）。既定 <c>6+1 = 7</c>。</summary>
        public static int PlaneZLinesAlongX => LinesAlongY;

        /// <summary>縦面 <c>Z=0</c> の Y 方向の線（X を走査）。既定 <c>2*10+1 = 21</c>。</summary>
        public static int PlaneZLinesAlongY => LinesAcrossScan(GridSpec.DisplayHalfCellsX);

        /// <summary>縦面 <c>Z=0</c> の本数。既定 28。</summary>
        public static int PlaneZLineCount => PlaneZLinesAlongX + PlaneZLinesAlongY;

        // ------------------------------------------------------------------
        // 縦面 X = 0
        // ------------------------------------------------------------------

        /// <summary>縦面 <c>X=0</c> の Z 方向の線（Y を走査）。既定 <c>6+1 = 7</c>。</summary>
        public static int PlaneXLinesAlongZ => LinesAlongY;

        /// <summary>縦面 <c>X=0</c> の Y 方向の線（Z を走査）。既定 <c>2*10+1 = 21</c>。</summary>
        public static int PlaneXLinesAlongY => LinesAcrossScan(GridSpec.DisplayHalfCellsZ);

        /// <summary>縦面 <c>X=0</c> の本数。既定 28。</summary>
        public static int PlaneXLineCount => PlaneXLinesAlongZ + PlaneXLinesAlongY;

        /// <summary>合計の線の本数。既定の <see cref="GridSpec"/> では 98。</summary>
        public static int TotalLineCount => FloorLineCount + PlaneZLineCount + PlaneXLineCount;

        /// <summary>
        /// 線分を列挙する。<see cref="MeshTopology.Lines"/> なので 1 本 = 始点 + 終点。
        /// </summary>
        /// <param name="segments">追加先。null なら新しく作る。</param>
        /// <returns>始点・終点の並び（要素数 = <see cref="TotalLineCount"/> * 2）。</returns>
        public static List<Vector3> BuildSegments(List<Vector3> segments = null)
        {
            segments ??= new List<Vector3>(TotalLineCount * 2);

            float halfX = GridSpec.DisplayHalfCellsX * GridSpec.CellSizeMeters;
            float halfZ = GridSpec.DisplayHalfCellsZ * GridSpec.CellSizeMeters;
            float top = GridSpec.DisplayCellsY * GridSpec.CellSizeMeters;

            BuildFloor(segments, halfX, halfZ);
            BuildPlaneZ(segments, halfX, top);
            BuildPlaneX(segments, halfZ, top);

            return segments;
        }

        /// <summary>床 <c>Y = 0</c>: X 方向の線（Z を走査）と Z 方向の線（X を走査）。</summary>
        private static void BuildFloor(List<Vector3> segments, float halfX, float halfZ)
        {
            for (int i = -GridSpec.DisplayHalfCellsZ; i <= GridSpec.DisplayHalfCellsZ; i++)
            {
                float z = i * GridSpec.CellSizeMeters;
                segments.Add(new Vector3(-halfX, 0f, z));
                segments.Add(new Vector3(halfX, 0f, z));
            }

            for (int i = -GridSpec.DisplayHalfCellsX; i <= GridSpec.DisplayHalfCellsX; i++)
            {
                float x = i * GridSpec.CellSizeMeters;
                segments.Add(new Vector3(x, 0f, -halfZ));
                segments.Add(new Vector3(x, 0f, halfZ));
            }
        }

        /// <summary>縦面 <c>Z = 0</c>: X 方向の線（Y を走査）と Y 方向の線（X を走査）。</summary>
        private static void BuildPlaneZ(List<Vector3> segments, float halfX, float top)
        {
            for (int i = 0; i <= GridSpec.DisplayCellsY; i++)
            {
                float y = i * GridSpec.CellSizeMeters;
                segments.Add(new Vector3(-halfX, y, 0f));
                segments.Add(new Vector3(halfX, y, 0f));
            }

            for (int i = -GridSpec.DisplayHalfCellsX; i <= GridSpec.DisplayHalfCellsX; i++)
            {
                float x = i * GridSpec.CellSizeMeters;
                segments.Add(new Vector3(x, 0f, 0f));
                segments.Add(new Vector3(x, top, 0f));
            }
        }

        /// <summary>縦面 <c>X = 0</c>: Z 方向の線（Y を走査）と Y 方向の線（Z を走査）。</summary>
        private static void BuildPlaneX(List<Vector3> segments, float halfZ, float top)
        {
            for (int i = 0; i <= GridSpec.DisplayCellsY; i++)
            {
                float y = i * GridSpec.CellSizeMeters;
                segments.Add(new Vector3(0f, y, -halfZ));
                segments.Add(new Vector3(0f, y, halfZ));
            }

            for (int i = -GridSpec.DisplayHalfCellsZ; i <= GridSpec.DisplayHalfCellsZ; i++)
            {
                float z = i * GridSpec.CellSizeMeters;
                segments.Add(new Vector3(0f, 0f, z));
                segments.Add(new Vector3(0f, top, z));
            }
        }
    }
}
