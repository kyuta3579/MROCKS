namespace Mrocks.App.World
{
    using System.Collections.Generic;
    using UnityEngine;
    using Mrocks.Core.Spec;

    /// <summary>
    /// グリッド線の線分リスト（フレームローカル座標）。設計 04 T7 の仕様表が正典。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>床 1 枚だけに限定する</b>（ユーザー決定 2026-11-29）。旧実装は床に加えて
    /// <c>Z = 0</c> と <c>X = 0</c> に高さ 3m の縦面 2 枚を持っていたが、原点がユーザーの足下なので
    /// <b>その 2 面が目の前と真横を壁のように横切っていた</b>（実機指摘・`findings.md` §19.1）。
    /// 縦面を廃止し、床の広がりが見えるようにした。
    /// </para>
    /// <para>
    /// <b>線の間隔は <see cref="GridSpec.DisplayLineStepMeters"/>（0.25m）。</b>
    /// ブロックの配置単位 <see cref="GridSpec.CellSizeMeters"/>（0.5m）とは別物。
    /// ±5.0m を 0.25m 刻みにするので 1 軸あたり 41 本、X/Z の 2 方向で <b>82 本</b>。
    /// </para>
    /// <para>
    /// 本数は <see cref="GridSpec"/> の定数から算出する。<b>41 や 82 をリテラルで書かない</b>
    /// （範囲を変えたときに本数が追随しないため）。
    /// </para>
    /// <para>
    /// 座標はフレームローカル。原点・yaw は呼び出し元（<see cref="GridLineRenderer"/>）が
    /// GameObject の Transform で表現する。yaw が変わってもメッシュを作り直さずに済む。
    /// </para>
    /// <para>
    /// <b>「xyz それぞれで表示」との関係:</b><c>wants.md</c> は xyz それぞれの目安線を求めるが、
    /// 縦面を廃止すると Y 軸方向の線は 0 本になる（高さの目安は原点マーカーとブロック自体が示す）。
    /// ユーザー決定 2026-11-29 は「縦面廃止・床のみ」を明示しているので、こちらを優先する。
    /// </para>
    /// </remarks>
    public static class GridLineSpec
    {
        /// <summary>
        /// 「走査軸方向の線」の本数 = 走査する別軸のステップ数 * 2 + 1（0 を含む）。
        /// 例: 床の X 方向の線は Z を走査するので <c>2 * DisplayHalfStepsZ + 1 = 41</c>。
        /// </summary>
        /// <param name="halfStepsAlongOtherAxis">走査する軸の ±ステップ数（0.25m 刻みの個数）。</param>
        public static int LinesAcrossScan(int halfStepsAlongOtherAxis) => 2 * halfStepsAlongOtherAxis + 1;

        /// <summary>
        /// 上方向（Y）の線の本数 = 0 を含むので <c>DisplayCellsY + 1</c>。
        /// </summary>
        /// <remarks>
        /// <b>現在は描画に使われない</b>（縦面廃止）。高さ方向の目安を戻すときの参照値として残す。
        /// </remarks>
        public static int LinesAlongY => GridSpec.DisplayCellsY + 1;

        // ------------------------------------------------------------------
        // 床（Y = 0）
        // ------------------------------------------------------------------

        /// <summary>床の X 方向の線（Z を走査）。既定 <c>2*20+1 = 41</c>。</summary>
        public static int FloorLinesAlongX => LinesAcrossScan(GridSpec.DisplayHalfStepsZ);

        /// <summary>床の Z 方向の線（X を走査）。既定 <c>2*20+1 = 41</c>。</summary>
        public static int FloorLinesAlongZ => LinesAcrossScan(GridSpec.DisplayHalfStepsX);

        /// <summary>床の本数（X 方向 + Z 方向）。既定 82。</summary>
        public static int FloorLineCount => FloorLinesAlongX + FloorLinesAlongZ;

        /// <summary>合計の線の本数。既定の <see cref="GridSpec"/> では 82（床のみ）。</summary>
        public static int TotalLineCount => FloorLineCount;

        /// <summary>表示範囲の X 半径（m）。既定 5.0m。</summary>
        public static float HalfSizeMetersX => GridSpec.DisplayHalfStepsX * GridSpec.DisplayLineStepMeters;

        /// <summary>表示範囲の Z 半径（m）。既定 5.0m。</summary>
        public static float HalfSizeMetersZ => GridSpec.DisplayHalfStepsZ * GridSpec.DisplayLineStepMeters;

        /// <summary>
        /// 線分を列挙する。<see cref="MeshTopology.Lines"/> なので 1 本 = 始点 + 終点。
        /// </summary>
        /// <param name="segments">追加先。null なら新しく作る。</param>
        /// <returns>始点・終点の並び（要素数 = <see cref="TotalLineCount"/> * 2）。</returns>
        public static List<Vector3> BuildSegments(List<Vector3> segments = null)
        {
            segments ??= new List<Vector3>(TotalLineCount * 2);

            BuildFloor(segments, HalfSizeMetersX, HalfSizeMetersZ);

            return segments;
        }

        /// <summary>床 <c>Y = 0</c>: X 方向の線（Z を走査）と Z 方向の線（X を走査）。</summary>
        private static void BuildFloor(List<Vector3> segments, float halfX, float halfZ)
        {
            const float step = GridSpec.DisplayLineStepMeters;

            for (int i = -GridSpec.DisplayHalfStepsZ; i <= GridSpec.DisplayHalfStepsZ; i++)
            {
                float z = i * step;
                segments.Add(new Vector3(-halfX, 0f, z));
                segments.Add(new Vector3(halfX, 0f, z));
            }

            for (int i = -GridSpec.DisplayHalfStepsX; i <= GridSpec.DisplayHalfStepsX; i++)
            {
                float x = i * step;
                segments.Add(new Vector3(x, 0f, -halfZ));
                segments.Add(new Vector3(x, 0f, halfZ));
            }
        }
    }
}
