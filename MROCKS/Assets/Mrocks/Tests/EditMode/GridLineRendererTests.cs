namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.App.World;
    using Mrocks.Core.Spec;

    /// <summary>
    /// グリッド線の本数と座標（設計 04 T7 の仕様表 + ユーザー決定 2026-11-29）。
    /// </summary>
    /// <remarks>
    /// <b>床のみ・0.25m 刻み。</b>旧仕様（床 + 縦面 2 枚 = 98 本）は、原点がユーザーの足下なので
    /// 縦面が目の前と真横を壁のように塞いでいた（実機指摘・`findings.md` §19.1）。
    /// ±5.0m を 0.25m 刻みで 41 本 × 2 方向 = <b>82 本</b>。
    /// </remarks>
    [TestFixture]
    [Category("World")]
    public sealed class GridLineRendererTests
    {
        // ------------------------------------------------------------------
        // 仕様定数
        // ------------------------------------------------------------------

        /// <summary>線の間隔は 0.25m。ブロックの配置単位（0.5m）とは別物。</summary>
        [Test]
        public void GridSpec_DisplayLineStep_IsQuarterMeter()
        {
            Assert.AreEqual(0.25f, GridSpec.DisplayLineStepMeters, 1e-6f, "目安の線は 0.25m 刻み");
            Assert.AreEqual(
                0.5f,
                GridSpec.CellSizeMeters,
                1e-6f,
                "配置単位は 0.5m のまま（線の刻みと混同しない）");
        }

        /// <summary>±5.0m を 0.25m 刻みで表すと ±20 ステップ。</summary>
        [Test]
        public void GridSpec_DisplayRange_IsFiveMeters()
        {
            Assert.AreEqual(20, GridSpec.DisplayHalfStepsX);
            Assert.AreEqual(20, GridSpec.DisplayHalfStepsZ);

            Assert.AreEqual(5.0f, GridSpec.DisplayHalfStepsX * GridSpec.DisplayLineStepMeters, 1e-5f);
            Assert.AreEqual(5.0f, GridSpec.DisplayHalfStepsZ * GridSpec.DisplayLineStepMeters, 1e-5f);

            Assert.AreEqual(5.0f, GridLineSpec.HalfSizeMetersX, 1e-5f);
            Assert.AreEqual(5.0f, GridLineSpec.HalfSizeMetersZ, 1e-5f);
        }

        // ------------------------------------------------------------------
        // 本数の仕様（受け入れ条件 5: 82 本 = 41 + 41）
        // ------------------------------------------------------------------

        /// <summary>床 <c>Y=0</c> は X 方向 41 本 + Z 方向 41 本 = 82 本。</summary>
        [Test]
        public void GridLineSpec_Floor_HasEightyTwoLines()
        {
            Assert.AreEqual(
                41,
                GridLineSpec.FloorLinesAlongX,
                "X 方向（Z を走査）= 2 * DisplayHalfStepsZ + 1");
            Assert.AreEqual(
                41,
                GridLineSpec.FloorLinesAlongZ,
                "Z 方向（X を走査）= 2 * DisplayHalfStepsX + 1");
            Assert.AreEqual(82, GridLineSpec.FloorLineCount, "41 + 41");
        }

        /// <summary>合計 82 本。受け入れ条件 5。</summary>
        [Test]
        public void GridLineSpec_Total_IsEightyTwo()
        {
            Assert.AreEqual(82, GridLineSpec.TotalLineCount, "床のみ 41 + 41");
        }

        /// <summary>
        /// 範囲を変えたときに本数が追随する（41 / 82 をリテラルで書いていないことの担保）。
        /// </summary>
        [Test]
        public void GridLineSpec_LineCounts_AreDerivedFromGridSpec()
        {
            Assert.AreEqual(
                2 * GridSpec.DisplayHalfStepsX + 1,
                GridLineSpec.LinesAcrossScan(GridSpec.DisplayHalfStepsX));
            Assert.AreEqual(
                2 * GridSpec.DisplayHalfStepsZ + 1,
                GridLineSpec.LinesAcrossScan(GridSpec.DisplayHalfStepsZ));

            Assert.AreEqual(
                GridLineSpec.FloorLinesAlongX + GridLineSpec.FloorLinesAlongZ,
                GridLineSpec.TotalLineCount,
                "合計は床だけ");
        }

        // ------------------------------------------------------------------
        // 縦面が無いこと
        // ------------------------------------------------------------------

        /// <summary><b>すべての線分が <c>Y = 0</c> にある</b>（縦面を廃止したことの検証）。</summary>
        [Test]
        public void GridLineSpec_AllSegments_AreOnFloorPlane()
        {
            var segments = GridLineSpec.BuildSegments();

            Assert.That(segments, Is.Not.Empty);

            for (int i = 0; i < segments.Count; i++)
            {
                Assert.AreEqual(0f, segments[i].y, 1e-6f,
                    $"線分の頂点 {i} が床から離れている: {segments[i]}（縦面が残っている）");
            }
        }

        /// <summary>Y 軸方向の線分が 1 本も無い（縦面 <c>Z=0</c> / <c>X=0</c> が消えている）。</summary>
        [Test]
        public void GridLineSpec_ContainsNoVerticalLines()
        {
            var segments = GridLineSpec.BuildSegments();

            for (int i = 0; i < segments.Count; i += 2)
            {
                Vector3 dir = segments[i + 1] - segments[i];

                Assert.AreEqual(0f, dir.y, 1e-6f, $"Y 方向の線分が残っている: {dir}");
            }
        }

        /// <summary>X 方向と Z 方向の線が両方ある（床の格子）。</summary>
        [Test]
        public void GridLineSpec_ContainsLinesAlongXAndZ()
        {
            var segments = GridLineSpec.BuildSegments();

            bool alongX = false, alongZ = false;

            for (int i = 0; i < segments.Count; i += 2)
            {
                Vector3 dir = segments[i + 1] - segments[i];

                if (Mathf.Abs(dir.x) > 0f) alongX = true;
                if (Mathf.Abs(dir.z) > 0f) alongZ = true;
            }

            Assert.IsTrue(alongX, "X 軸方向の線がある");
            Assert.IsTrue(alongZ, "Z 軸方向の線がある");
        }

        /// <summary>指定した範囲（±5.0m・高さ 0）の外へ線が伸びていない。</summary>
        [Test]
        public void GridLineSpec_StaysWithinDisplayBounds()
        {
            float halfX = GridSpec.DisplayHalfStepsX * GridSpec.DisplayLineStepMeters;
            float halfZ = GridSpec.DisplayHalfStepsZ * GridSpec.DisplayLineStepMeters;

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
            Assert.AreEqual(0f, minY, 1e-4f, "Y は 0 のみ（縦面廃止）");
            Assert.AreEqual(0f, maxY, 1e-4f, "Y は 0 のみ（縦面廃止）");
        }

        /// <summary>線は 0.25m 刻みに並ぶ。</summary>
        [Test]
        public void GridLineSpec_AllCoordinates_AreMultiplesOfLineStep()
        {
            const float epsilon = 1e-4f;

            foreach (Vector3 v in GridLineSpec.BuildSegments())
            {
                AssertMultiple(v.x, GridSpec.DisplayLineStepMeters, epsilon, "x", v);
                AssertMultiple(v.y, GridSpec.DisplayLineStepMeters, epsilon, "y", v);
                AssertMultiple(v.z, GridSpec.DisplayLineStepMeters, epsilon, "z", v);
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
                Assert.AreEqual(segments.Count, mesh.vertexCount, "全線の頂点が入っている");
                Assert.AreEqual(GridLineSpec.TotalLineCount * 2, (int)mesh.GetIndexCount(0), "インデックス数 = 頂点数");

                // 受け入れ条件 9: bounds の Y が 0（高さを持たない）。
                Assert.AreEqual(0f, mesh.bounds.size.y, 1e-4f, "bounds の Y が 0");
                Assert.AreEqual(10f, mesh.bounds.size.x, 1e-4f, "bounds の X = ±5m");
                Assert.AreEqual(10f, mesh.bounds.size.z, 1e-4f, "bounds の Z = ±5m");
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        /// <summary>板ポリゴン版も本数・範囲は同じで、Y は 0 のまま。</summary>
        [Test]
        public void GridMeshBuilder_RibbonVariant_KeepsBoundsAndCount()
        {
            var segments = GridLineSpec.BuildSegments();
            Mesh mesh = GridMeshBuilder.CreateRibbon(segments, GridSpec.DisplayLineWidthMeters);

            try
            {
                Assert.AreEqual(MeshTopology.Triangles, mesh.GetTopology(0), "板は三角形");
                Assert.AreEqual(segments.Count * 2, mesh.vertexCount, "1 本 = 4 頂点");
                Assert.AreEqual(0f, mesh.bounds.size.y, 1e-4f, "板でも Y は 0（床のみ）");
                Assert.AreEqual(
                    10f + GridSpec.DisplayLineWidthMeters,
                    mesh.bounds.size.x,
                    1e-3f,
                    "幅のぶんだけ ±5m よりわずかに広い");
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
                Assert.AreEqual(0, mesh.vertexCount);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        /// <summary>板ポリゴン版も空の入力で例外を出さない。</summary>
        [Test]
        public void GridMeshBuilder_RibbonHandlesEmptyInput()
        {
            Mesh mesh = GridMeshBuilder.CreateRibbon(
                new System.Collections.Generic.List<Vector3>(),
                GridSpec.DisplayLineWidthMeters);

            try
            {
                Assert.AreEqual(0, mesh.vertexCount);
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
                Assert.AreEqual(GridLineSpec.TotalLineCount, sut.LineCount, "描画中の線は 82 本");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>既定は <see cref="MeshTopology.Lines"/>（実機で比べるまで板にはしない）。</summary>
        [Test]
        public void GridLineRenderer_DefaultsToLineTopology()
        {
            var go = new GameObject("GridLineRendererTest", typeof(MeshFilter), typeof(MeshRenderer));
            var sut = go.AddComponent<GridLineRenderer>();

            try
            {
                sut.Rebuild(new Mrocks.Core.Grid.GridFrame { Origin = Vector3.zero, YawDegrees = 0f });

                Assert.IsFalse(sut.UsesRibbonLines, "既定は 1px 線");
                Assert.AreEqual(
                    MeshTopology.Lines,
                    go.GetComponent<MeshFilter>().sharedMesh.GetTopology(0));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        private static void AssertMultiple(float value, float unit, float epsilon, string axis, Vector3 point)
        {
            float steps = value / unit;
            float rounded = Mathf.Round(steps);
            Assert.LessOrEqual(Mathf.Abs(steps - rounded), epsilon,
                $"{axis} が {unit}m の倍数でない: {point}");
        }
    }
}
