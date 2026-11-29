namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.App.World;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>
    /// グリッド線の本数と座標（設計 04 T7 の仕様表）。
    /// </summary>
    [TestFixture]
    [Category("World")]
    public sealed class GridLineRendererTests
    {
        // ------------------------------------------------------------------
        // 本数の仕様（受け入れ条件 4: 98 本 = 42 + 28 + 28）
        // ------------------------------------------------------------------

        /// <summary>床 <c>Y=0</c> は X 方向 21 本 + Z 方向 21 本 = 42 本。</summary>
        [Test]
        public void GridLineSpec_Floor_HasFortyTwoLines()
        {
            Assert.AreEqual(21, GridLineSpec.FloorLinesAlongX, "X 方向（Z を走査）= 2 * DisplayHalfCellsZ + 1");
            Assert.AreEqual(21, GridLineSpec.FloorLinesAlongZ, "Z 方向（X を走査）= 2 * DisplayHalfCellsX + 1");
            Assert.AreEqual(42, GridLineSpec.FloorLineCount, "21 + 21");
        }

        /// <summary>縦面 <c>Z=0</c> は X 方向 7 本 + Y 方向 21 本 = 28 本。</summary>
        [Test]
        public void GridLineSpec_PlaneZ_HasTwentyEightLines()
        {
            Assert.AreEqual(
                2 * GridSpec.DisplayHalfCellsX + 1,
                GridLineSpec.PlaneZLinesAlongY,
                "Y 方向（X を走査）は DisplayHalfCellsX から算出される");
            Assert.AreEqual(
                GridSpec.DisplayCellsY + 1,
                GridLineSpec.PlaneZLinesAlongX,
                "X 方向（Y を走査）は DisplayCellsY から算出される");
            Assert.AreEqual(28, GridLineSpec.PlaneZLineCount, "7 + 21");
        }

        /// <summary>縦面 <c>X=0</c> は Z 方向 7 本 + Y 方向 21 本 = 28 本。</summary>
        [Test]
        public void GridLineSpec_PlaneX_HasTwentyEightLines()
        {
            Assert.AreEqual(
                2 * GridSpec.DisplayHalfCellsZ + 1,
                GridLineSpec.PlaneXLinesAlongY,
                "Y 方向（Z を走査）は DisplayHalfCellsZ から算出される");
            Assert.AreEqual(
                GridSpec.DisplayCellsY + 1,
                GridLineSpec.PlaneXLinesAlongZ,
                "Z 方向（Y を走査）は DisplayCellsY から算出される");
            Assert.AreEqual(28, GridLineSpec.PlaneXLineCount, "7 + 21");
        }

        /// <summary>合計 98 本。受け入れ条件 4。</summary>
        [Test]
        public void GridLineSpec_Total_IsNinetyEight()
        {
            Assert.AreEqual(98, GridLineSpec.TotalLineCount, "42 + 28 + 28");
        }

        /// <summary>
        /// 範囲を変えたときに本数が追随する（21 / 98 をリテラルで書いていないことの担保）。
        /// </summary>
        [Test]
        public void GridLineSpec_LineCounts_AreDerivedFromGridSpec()
        {
            Assert.AreEqual(GridSpec.DisplayCellsY + 1, GridLineSpec.LinesAlongY);
            Assert.AreEqual(2 * GridSpec.DisplayHalfCellsX + 1, GridLineSpec.LinesAcrossScan(GridSpec.DisplayHalfCellsX));
            Assert.AreEqual(2 * GridSpec.DisplayHalfCellsZ + 1, GridLineSpec.LinesAcrossScan(GridSpec.DisplayHalfCellsZ));

            Assert.AreEqual(
                GridSpec.DisplayCellsY + 1,
                GridLineSpec.PlaneZLinesAlongX + GridLineSpec.PlaneXLinesAlongZ - (GridSpec.DisplayCellsY + 1),
                "縦面の Y 走査線は DisplayCellsY から算出");
        }

        /// <summary>3 軸すべての方向の線が出ている（wants.md「xyz それぞれで表示」）。</summary>
        [Test]
        public void GridLineSpec_ContainsLinesAlongAllThreeAxes()
        {
            var segments = GridLineSpec.BuildSegments();

            bool alongX = false, alongY = false, alongZ = false;

            for (int i = 0; i < segments.Count; i += 2)
            {
                Vector3 dir = segments[i + 1] - segments[i];

                if (Mathf.Abs(dir.x) > 0f && Mathf.Abs(dir.y) == 0f && Mathf.Abs(dir.z) == 0f) alongX = true;
                else if (Mathf.Abs(dir.y) > 0f && Mathf.Abs(dir.x) == 0f && Mathf.Abs(dir.z) == 0f) alongY = true;
                else if (Mathf.Abs(dir.z) > 0f && Mathf.Abs(dir.x) == 0f && Mathf.Abs(dir.y) == 0f) alongZ = true;
            }

            Assert.IsTrue(alongX, "X 軸方向の線がある（縦面 Z=0 / 床）");
            Assert.IsTrue(alongY, "Y 軸方向の線がある（縦面 2 枚）");
            Assert.IsTrue(alongZ, "Z 軸方向の線がある（縦面 X=0 / 床）");
        }

        /// <summary>指定した範囲の外へ線が伸びていない（設計の ±5m / 0..3m）。</summary>
        [Test]
        public void GridLineSpec_StaysWithinDisplayBounds()
        {
            float halfX = GridSpec.DisplayHalfCellsX * GridSpec.CellSizeMeters;
            float halfZ = GridSpec.DisplayHalfCellsZ * GridSpec.CellSizeMeters;
            float top = GridSpec.DisplayCellsY * GridSpec.CellSizeMeters;

            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;

            foreach (Vector3 v in GridLineSpec.BuildSegments())
            {
                minX = Mathf.Min(minX, v.x);
                maxX = Mathf.Max(maxX, v.x);
                minY = Mathf.Min(minY, v.y);
                maxY = Mathf.Max(maxY, v.y);
                minZ = Mathf.Min(minZ, v.z);
                maxZ = Mathf.Max(maxZ, v.z);
            }

            Assert.AreEqual(-halfX, minX, 1e-4f, "X の最小 = -5.0m");
            Assert.AreEqual(halfX, maxX, 1e-4f, "X の最大 = +5.0m");
            Assert.AreEqual(-halfZ, minZ, 1e-4f, "Z の最小 = -5.0m");
            Assert.AreEqual(halfZ, maxZ, 1e-4f, "Z の最大 = +5.0m");
            Assert.AreEqual(0f, minY, 1e-4f, "Y の最小 = 0（床）");
            Assert.AreEqual(top, maxY, 1e-4f, "Y の最大 = 3.0m");
        }

        /// <summary>線は 0.5m 刻みに並ぶ（wants.md「0.5m 刻みの線」）。</summary>
        [Test]
        public void GridLineSpec_AllCoordinates_AreMultiplesOfCellSize()
        {
            const float epsilon = 1e-4f;

            foreach (Vector3 v in GridLineSpec.BuildSegments())
            {
                AssertMultiple(v.x, GridSpec.CellSizeMeters, epsilon, "x", v);
                AssertMultiple(v.y, GridSpec.CellSizeMeters, epsilon, "y", v);
                AssertMultiple(v.z, GridSpec.CellSizeMeters, epsilon, "z", v);
            }
        }

        // ------------------------------------------------------------------
        // メッシュ
        // ------------------------------------------------------------------

        /// <summary>線分の要素数 = 本数 * 2（<see cref="MeshTopology.Lines"/> の頂点は始点 + 終点）。</summary>
        [Test]
        public void BuildSegments_ReturnsTwoVerticesPerLine()
        {
            var segments = GridLineSpec.BuildSegments();

            Assert.AreEqual(GridLineSpec.TotalLineCount * 2, segments.Count, "1 本 = 始点 + 終点");
        }

        /// <summary>1 メッシュに全線が入り、<see cref="MeshTopology.Lines"/> で描かれる（1 ドローコール）。</summary>
        [Test]
        public void GridMeshBuilder_CreatesSingleLinesMeshWithAllSegments()
        {
            var segments = GridLineSpec.BuildSegments();
            Mesh mesh = GridMeshBuilder.Create(segments);

            try
            {
                Assert.AreEqual(MeshTopology.Lines, mesh.GetTopology(0), "Lines トポロジで 1 サブメッシュ");
                Assert.AreEqual(1, mesh.subMeshCount, "1 ドローコール（サブメッシュ 1 つ）");
                Assert.AreEqual(segments.Count, (int)mesh.vertexCount, "全線の頂点が入っている");
                Assert.AreEqual(GridLineSpec.TotalLineCount * 2, (int)mesh.GetIndexCount(0), "インデックス数 = 頂点数");
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        /// <summary>空の入力でも例外を出さない（防御）。</summary>
        [Test]
        public void GridMeshBuilder_HandlesEmptyInput()
        {
            Mesh mesh = GridMeshBuilder.Create(new System.Collections.Generic.List<Vector3>());

            try
            {
                Assert.AreEqual(0, (int)mesh.vertexCount);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        // ------------------------------------------------------------------
        // コンポーネント
        // ------------------------------------------------------------------

        /// <summary>
        /// <see cref="GridLineRenderer.Rebuild"/> でメッシュが 1 回だけ作られ、
        /// <see cref="GridLineRenderer.SetVisible"/> では作り直さない（設計 04 T7 の注記）。
        /// </summary>
        [Test]
        public void GridLineRenderer_SetVisible_DoesNotRebuildMesh()
        {
            var go = new GameObject("GridLineRendererTest", typeof(MeshFilter), typeof(MeshRenderer));
            var sut = go.AddComponent<GridLineRenderer>();

            try
            {
                sut.Rebuild(new Mrocks.Core.Grid.GridFrame { Origin = Vector3.zero, YawDegrees = 0f });
                int buildsAfterFirst = sut.BuildCount;

                sut.Rebuild(new Mrocks.Core.Grid.GridFrame { Origin = Vector3.zero, YawDegrees = 45f });
                Assert.AreEqual(buildsAfterFirst, sut.BuildCount, "2 回目の Rebuild でメッシュを作り直さない");

                sut.SetVisible(false);
                sut.SetVisible(true);
                sut.SetVisible(false);

                Assert.AreEqual(buildsAfterFirst, sut.BuildCount, "ON/OFF でメッシュを作り直さない");
                Assert.IsFalse(sut.IsVisible, "最後の SetVisible(false) が効いている");

                // SetActive ではなく Renderer.enabled を切る。GameObject は見つかったままにする
                // （UI のトグルから再アクセスできる必要がある）。
                Assert.IsTrue(go.activeSelf, "GameObject は active のまま");
                Assert.IsFalse(go.GetComponent<MeshRenderer>().enabled, "Renderer が無効");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>
        /// OFF → ON で描画が戻り、メッシュの生成回数も増えない（UI トグルの往復）。
        /// </summary>
        [Test]
        public void GridLineRenderer_SetVisible_RoundTrips()
        {
            var go = new GameObject("GridLineRendererTest", typeof(MeshFilter), typeof(MeshRenderer));
            var sut = go.AddComponent<GridLineRenderer>();

            try
            {
                sut.Rebuild(new Mrocks.Core.Grid.GridFrame { Origin = Vector3.zero, YawDegrees = 0f });
                Assert.IsTrue(sut.IsVisible, "Rebuild 直後は表示");

                sut.SetVisible(false);
                Assert.IsFalse(sut.IsVisible);

                sut.SetVisible(true);
                Assert.IsTrue(sut.IsVisible, "ON に戻せる");

                Assert.AreEqual(1, sut.BuildCount, "メッシュは 1 回しか作っていない");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        /// <summary><see cref="GridLineRenderer.Rebuild"/> が原点と yaw に追従する。</summary>
        [Test]
        public void GridLineRenderer_RebuildFollowsFrame()
        {
            var go = new GameObject("GridLineRendererTest", typeof(MeshFilter), typeof(MeshRenderer));
            var sut = go.AddComponent<GridLineRenderer>();

            try
            {
                var frame = new Mrocks.Core.Grid.GridFrame
                {
                    Origin = new Vector3(1.5f, 0f, -2.0f),
                    YawDegrees = 30f
                };

                sut.Rebuild(frame);

                Assert.AreEqual(frame.Origin, go.transform.position, "原点に追従");
                Assert.AreEqual(30f, go.transform.rotation.eulerAngles.y, 1e-3f, "yaw に追従");
                Assert.AreEqual(GridLineSpec.TotalLineCount, sut.LineCount, "描画中の線は 98 本");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        private static void AssertMultiple(float value, float unit, float epsilon, string axis, Vector3 point)
        {
            float cells = value / unit;
            float rounded = Mathf.Round(cells);
            Assert.LessOrEqual(Mathf.Abs(cells - rounded), epsilon,
                $"{axis} が {unit}m の倍数でない: {point}");
        }
    }
}
