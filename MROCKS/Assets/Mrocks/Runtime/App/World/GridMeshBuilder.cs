namespace Mrocks.App.World
{
    using System.Collections.Generic;
    using UnityEngine;
    using Mrocks.Core.Spec;

    /// <summary>
    /// 線分リストから 1 ドローコールのグリッドメッシュを作る。設計 04 T7。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="LineRenderer"/> を線の本数ぶん置かない（82 個のレンダラーはモバイルで重い）。
    /// 1 メッシュに全線を結合し、<c>MeshFilter</c> + <c>MeshRenderer</c> で 1 ドローコールにする。
    /// </para>
    /// <para>
    /// <b>既定は <see cref="MeshTopology.Lines"/>（1px 固定）。</b>0.25m 刻みで 82 本になると
    /// 遠方が密集して見える可能性があるため、代替として<b>細い板ポリゴン（三角形）</b>で描く
    /// <see cref="CreateRibbon"/> を用意してある（<see cref="GridLineRenderer"/>
    /// の <c>_useRibbonLines</c>）。切り替えは実機判断・既定は Lines。
    /// </para>
    /// <para>
    /// <b>板ポリゴンでも Y は 0 のまま</b>（幅は水平面内で振る）。床のみのグリッドなので、
    /// 板を立てると床から浮いて見える。
    /// </para>
    /// </remarks>
    public static class GridMeshBuilder
    {
        /// <summary>
        /// 線分（始点・終点の並び）から <see cref="MeshTopology.Lines"/> のメッシュを作る。
        /// 要素数は偶数であること。
        /// </summary>
        /// <param name="segments"><see cref="GridLineSpec.BuildSegments"/> の出力。</param>
        /// <param name="meshName">メッシュ名（デバッグ用）。</param>
        public static Mesh Create(IReadOnlyList<Vector3> segments, string meshName = "MROCKS/GridLines")
        {
            var vertices = new List<Vector3>(segments?.Count ?? 0);
            var indices = new List<int>(segments?.Count ?? 0);
            var bounds = new Bounds();

            if (segments != null)
            {
                for (int i = 0; i < segments.Count; i++)
                {
                    Vector3 v = segments[i];
                    vertices.Add(v);

                    if (i == 0) bounds = new Bounds(v, Vector3.zero);
                    else bounds.Encapsulate(v);
                }

                for (int i = 0; i < vertices.Count; i++) indices.Add(i);
            }

            var mesh = new Mesh
            {
                name = meshName,
                // 82 本（頂点 164 個）なので 16bit で足りるが、範囲を広げても破綻しないよう明示する。
                indexFormat = vertices.Count > ushort.MaxValue
                    ? UnityEngine.Rendering.IndexFormat.UInt32
                    : UnityEngine.Rendering.IndexFormat.UInt16,
                hideFlags = HideFlags.HideAndDontSave
            };

            mesh.SetVertices(vertices);
            mesh.SetIndices(indices, MeshTopology.Lines, 0, calculateBounds: false);
            mesh.bounds = bounds;

            return mesh;
        }

        /// <summary>
        /// 線分を「幅を持つ板ポリゴン」として 1 メッシュにまとめる（<see cref="MeshTopology.Lines"/> の
        /// 代替）。1 本 = 2 三角形（頂点 4 個）。
        /// </summary>
        /// <param name="segments">始点・終点の並び（<see cref="GridLineSpec.BuildSegments"/> の出力）。</param>
        /// <param name="widthMeters">板の幅（m）。<see cref="GridSpec.DisplayLineWidthMeters"/> を渡す。</param>
        /// <param name="meshName">メッシュ名（デバッグ用）。</param>
        /// <remarks>
        /// 幅は<b>水平面内で線に直交する方向</b>へ振る（床のグリッドなので Y は 0 のまま）。
        /// 線が真上から見て縦でも横でも同じ幅になる。
        /// </remarks>
        public static Mesh CreateRibbon(
            IReadOnlyList<Vector3> segments,
            float widthMeters,
            string meshName = "MROCKS/GridRibbons")
        {
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            var bounds = new Bounds();
            float halfWidth = Mathf.Max(0f, widthMeters) * 0.5f;

            if (segments != null)
            {
                for (int i = 0; i + 1 < segments.Count; i += 2)
                {
                    Vector3 a = segments[i];
                    Vector3 b = segments[i + 1];

                    // 水平面内で線に直交する向き。真上から見た 90 度回転。
                    Vector3 along = b - a;
                    var flat = new Vector3(along.x, 0f, along.z);
                    Vector3 side = flat.sqrMagnitude > 1e-8f
                        ? new Vector3(-flat.z, 0f, flat.x).normalized * halfWidth
                        : Vector3.zero;

                    int baseIndex = vertices.Count;
                    vertices.Add(a - side);
                    vertices.Add(a + side);
                    vertices.Add(b - side);
                    vertices.Add(b + side);

                    indices.Add(baseIndex + 0);
                    indices.Add(baseIndex + 2);
                    indices.Add(baseIndex + 1);

                    indices.Add(baseIndex + 1);
                    indices.Add(baseIndex + 2);
                    indices.Add(baseIndex + 3);

                    if (baseIndex == 0) bounds = new Bounds(vertices[0], Vector3.zero);
                    for (int k = 0; k < 4; k++) bounds.Encapsulate(vertices[baseIndex + k]);
                }
            }

            var mesh = new Mesh
            {
                name = meshName,
                indexFormat = vertices.Count > ushort.MaxValue
                    ? UnityEngine.Rendering.IndexFormat.UInt32
                    : UnityEngine.Rendering.IndexFormat.UInt16,
                hideFlags = HideFlags.HideAndDontSave
            };

            mesh.SetVertices(vertices);
            mesh.SetIndices(indices, MeshTopology.Triangles, 0, calculateBounds: false);
            mesh.bounds = bounds;

            return mesh;
        }
    }
}
