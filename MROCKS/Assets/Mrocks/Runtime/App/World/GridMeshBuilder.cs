namespace Mrocks.App.World
{
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// 線分リストから 1 ドローコールの <see cref="MeshTopology.Lines"/> メッシュを作る。設計 04 T7。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="LineRenderer"/> を線の本数ぶん置かない（98 個のレンダラーはモバイルで重い）。
    /// 1 メッシュに全線を結合し、<c>MeshFilter</c> + <c>MeshRenderer</c> で 1 ドローコールにする。
    /// </para>
    /// <para>
    /// <b>線の太さは 1px 固定</b>（<see cref="MeshTopology.Lines"/> の仕様でプラットフォーム依存）。
    /// 視認性が不足する場合は細い板ポリゴンへ切り替える（設計 04 T7 の注記・実機判断）。
    /// </para>
    /// </remarks>
    public static class GridMeshBuilder
    {
        /// <summary>
        /// 線分（始点・終点の並び）からメッシュを作る。要素数は偶数であること。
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
                // 線が 98 本（頂点 196 個）なので既定の 16bit で足りるが、
                // 範囲を広げても破綻しないよう明示する。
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
    }
}
