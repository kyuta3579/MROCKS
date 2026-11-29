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
    /// <see cref="LineRenderer"/> を線の本数ぶん置かない（162 個のレンダラーはモバイルで重い）。
    /// 1 メッシュに全線を結合し、<c>MeshFilter</c> + <c>MeshRenderer</c> で 1 ドローコールにする。
    /// 主線と補助線で 2 メッシュ・2 ドローコールになるが、それでも 162 個より遥かに軽い。
    /// </para>
    /// <para>
    /// <b>2026-11-30 から既定は <see cref="CreateRibbon"/>（板ポリゴン）。</b>
    /// <see cref="MeshTopology.Lines"/> は 1px 固定で、±10m まで広げると 0.25m 間隔が
    /// 遠方で潰れてモアレになる（`findings.md` §23）。<see cref="Create"/> は
    /// 比較・検証用に残してある。
    /// </para>
    /// <para>
    /// <b>板は水平（幅は XZ 平面内で振る）で、<c>Y = lift</c> に置く。</b>
    /// 床（<c>Y = 0</c>）と同じ平面だと Z ファイティングでちらつくため、
    /// <see cref="GridSpec.DisplayLineLiftMeters"/>（1mm）だけ浮かせる。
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
                // 162 本（頂点 324 個）なので 16bit で足りるが、範囲を広げても破綻しないよう明示する。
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
        /// 線分を「幅を持つ板ポリゴン」として 1 メッシュにまとめる（<b>グリッドの既定方式</b>）。
        /// 1 本 = 2 三角形（頂点 4 個）。
        /// </summary>
        /// <param name="segments">始点・終点の並び（<see cref="GridLineSpec.BuildMajorSegments"/> 等の出力）。</param>
        /// <param name="widthMeters">
        /// 板の幅（m）。主線は <see cref="GridSpec.DisplayMajorLineWidthMeters"/>、
        /// 補助線は <see cref="GridSpec.DisplayLineWidthMeters"/> を渡す。
        /// </param>
        /// <param name="meshName">メッシュ名（デバッグ用）。</param>
        /// <param name="liftMeters">
        /// 床から浮かせる高さ（m）。既定は <see cref="GridSpec.DisplayLineLiftMeters"/>（1mm）。
        /// <b>0 にすると床と Z ファイティングしてちらつく。</b>
        /// </param>
        /// <remarks>
        /// 幅は<b>水平面内で線に直交する方向</b>へ振る（床のグリッドなので板は常に水平）。
        /// 線が真上から見て縦でも横でも同じ幅になる。
        /// </remarks>
        public static Mesh CreateRibbon(
            IReadOnlyList<Vector3> segments,
            float widthMeters,
            string meshName = "MROCKS/GridRibbons",
            float liftMeters = GridSpec.DisplayLineLiftMeters)
        {
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            var bounds = new Bounds();
            float halfWidth = Mathf.Max(0f, widthMeters) * 0.5f;
            float lift = liftMeters;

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

                    // Z ファイティング回避のため床からわずかに浮かせる。
                    a.y += lift;
                    b.y += lift;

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
