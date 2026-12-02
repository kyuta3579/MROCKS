namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.App.World;
    using Mrocks.Core.Spec;

    /// <summary>
    /// グリッド線の本数と座標（設計 04 T7 の仕様表 + ユーザー決定 2026-11-29/30）。
    /// </summary>
    /// <remarks>
    /// <b>床のみ・0.25m 刻み・±10m。</b>旧仕様（床 + 縦面 2 枚 = 98 本）は、原点がユーザーの足下なので
    /// 縦面が目の前と真横を壁のように塞いでいた（実機指摘・`findings.md` §19.1）。
    /// 範囲は ±5.0m から ±10.0m へ広げた（`findings.md` §23: 実際の操作位置から ±5m は狭すぎた）。
    /// ±10.0m を 0.25m 刻みで 81 本 × 2 方向 = <b>162 本</b>。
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

        /// <summary>±10.0m を 0.25m 刻みで表すと ±40 ステップ。</summary>
        [Test]
        public void GridSpec_DisplayRange_IsTenMeters()
        {
            Assert.AreEqual(40, GridSpec.DisplayHalfStepsX);
            Assert.AreEqual(40, GridSpec.DisplayHalfStepsZ);

            Assert.AreEqual(10.0f, GridSpec.DisplayHalfStepsX * GridSpec.DisplayLineStepMeters, 1e-5f);
            Assert.AreEqual(10.0f, GridSpec.DisplayHalfStepsZ * GridSpec.DisplayLineStepMeters, 1e-5f);

            Assert.AreEqual(10.0f, GridLineSpec.HalfSizeMetersX, 1e-5f);
            Assert.AreEqual(10.0f, GridLineSpec.HalfSizeMetersZ, 1e-5f);
        }

        // ------------------------------------------------------------------
        // 本数の仕様（受け入れ条件 3: 162 本 = 81 + 81）
        // ------------------------------------------------------------------

        /// <summary>床 <c>Y=0</c> は X 方向 81 本 + Z 方向 81 本 = 162 本。</summary>
        [Test]
        public void GridLineSpec_Floor_HasOneHundredSixtyTwoLines()
        {
            Assert.AreEqual(
                81,
                GridLineSpec.FloorLinesAlongX,
                "X 方向（Z を走査）= 2 * DisplayHalfStepsZ + 1");
            Assert.AreEqual(
                81,
                GridLineSpec.FloorLinesAlongZ,
                "Z 方向（X を走査）= 2 * DisplayHalfStepsX + 1");
            Assert.AreEqual(162, GridLineSpec.FloorLineCount, "81 + 81");
        }

        /// <summary>合計 162 本。</summary>
        [Test]
        public void GridLineSpec_Total_IsOneHundredSixtyTwo()
        {
            Assert.AreEqual(162, GridLineSpec.TotalLineCount, "床のみ 81 + 81");
        }

        /// <summary>
        /// 範囲を変えたときに本数が追随する（81 / 162 をリテラルで書いていないことの担保）。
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
        // 主線 / 補助線（受け入れ条件 5 の前提）
        // ------------------------------------------------------------------

        /// <summary>
        /// 主線は 0.5m の倍数、補助線は 0.25m の倍数だが 0.5m の倍数でない位置。
        /// <b>両者の合計が総本数と一致する</b>（取りこぼし・二重計上が無い）。
        /// </summary>
        [Test]
        public void GridLineSpec_MajorAndMinor_AddUpToTotal()
        {
            Assert.AreEqual(
                GridLineSpec.TotalLineCount,
                GridLineSpec.MajorLineCount + GridLineSpec.MinorLineCount,
                "主線 + 補助線 = 総本数");

            // ±10m を 0.5m 刻みにすると 41 本、2 方向で 82 本。
            Assert.AreEqual(82, GridLineSpec.MajorLineCount, "主線は 2 * 40 / 2 + 1 本 × 2 方向");
            Assert.AreEqual(80, GridLineSpec.MinorLineCount, "残りは補助線");
        }

        /// <summary>主線の座標はすべて 0.5m の倍数で、補助線は 1 本も 0.5m の倍数でない。</summary>
        [Test]
        public void GridLineSpec_MajorSegments_AreOnHalfMeterMultiples()
        {
            AssertCoordinatesMatch(
                GridLineSpec.BuildMajorSegments(),
                expectMajor: true,
                "主線");

            AssertCoordinatesMatch(
                GridLineSpec.BuildMinorSegments(),
                expectMajor: false,
                "補助線");
        }

        /// <summary>主線・補助線の合計が <see cref="GridLineSpec.BuildSegments"/> と一致する。</summary>
        [Test]
        public void GridLineSpec_MajorAndMinorSegments_ReconstructAllSegments()
        {
            var all = GridLineSpec.BuildSegments();
            var major = GridLineSpec.BuildMajorSegments();
            var minor = GridLineSpec.BuildMinorSegments();

            Assert.AreEqual(all.Count, major.Count + minor.Count, "線分が抜けていない");
            Assert.AreEqual(GridLineSpec.MajorLineCount * 2, major.Count);
            Assert.AreEqual(GridLineSpec.MinorLineCount * 2, minor.Count);
        }

        /// <summary>0.5m の倍数の判定（主線の定義）。</summary>
        [TestCase(0f, true)]
        [TestCase(0.5f, true)]
        [TestCase(-1.5f, true)]
        [TestCase(10f, true)]
        [TestCase(0.25f, false)]
        [TestCase(-0.75f, false)]
        [TestCase(9.75f, false)]
        public void GridLineSpec_IsMajorCoordinate(float meters, bool expected)
        {
            Assert.AreEqual(expected, GridLineSpec.IsMajorCoordinate(meters), $"{meters}m");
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

        /// <summary>指定した範囲（±10.0m・高さ 0）の外へ線が伸びていない。</summary>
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

            Assert.AreEqual(-halfX, minX, 1e-4f, "X の最小 = -10.0m");
            Assert.AreEqual(halfX, maxX, 1e-4f, "X の最大 = +10.0m");
            Assert.AreEqual(-halfZ, minZ, 1e-4f, "Z の最小 = -10.0m");
            Assert.AreEqual(halfZ, maxZ, 1e-4f, "Z の最大 = +10.0m");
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

        /// <summary>1 メッシュに全線が入り、<see cref="MeshTopology.Lines"/> で描かれる。</summary>
        [Test]
        public void GridMeshBuilder_CreatesSingleLinesMeshWithAllSegments()
        {
            var segments = GridLineSpec.BuildSegments();
            Mesh mesh = GridMeshBuilder.Create(segments);

            try
            {
                Assert.AreEqual(MeshTopology.Lines, mesh.GetTopology(0), "Lines トポロジで 1 サブメッシュ");
                Assert.AreEqual(1, mesh.subMeshCount, "サブメッシュ 1 つ");
                Assert.AreEqual(segments.Count, mesh.vertexCount, "全線の頂点が入っている");
                Assert.AreEqual(GridLineSpec.TotalLineCount * 2, (int)mesh.GetIndexCount(0), "インデックス数 = 頂点数");

                // bounds の Y が 0（高さを持たない）。
                Assert.AreEqual(0f, mesh.bounds.size.y, 1e-4f, "bounds の Y が 0");
                Assert.AreEqual(20f, mesh.bounds.size.x, 1e-4f, "bounds の X = ±10m");
                Assert.AreEqual(20f, mesh.bounds.size.z, 1e-4f, "bounds の Z = ±10m");
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        /// <summary>
        /// 板ポリゴン版は本数・範囲が同じで、<b>床から 1mm 浮く</b>（Z ファイティング回避）。
        /// </summary>
        [Test]
        public void GridMeshBuilder_RibbonVariant_KeepsBoundsAndCount()
        {
            var segments = GridLineSpec.BuildSegments();
            Mesh mesh = GridMeshBuilder.CreateRibbon(segments, GridSpec.DisplayLineWidthMeters);

            try
            {
                Assert.AreEqual(MeshTopology.Triangles, mesh.GetTopology(0), "板は三角形");
                Assert.AreEqual(segments.Count * 2, mesh.vertexCount, "1 本 = 4 頂点");
                Assert.AreEqual(0f, mesh.bounds.size.y, 1e-4f, "板は水平（幅は XZ 平面内）");
                Assert.AreEqual(
                    20f + GridSpec.DisplayLineWidthMeters,
                    mesh.bounds.size.x,
                    1e-3f,
                    "幅のぶんだけ ±10m よりわずかに広い");

                // すべての頂点が床より上（lift）にある。
                Assert.AreEqual(
                    GridSpec.DisplayLineLiftMeters,
                    mesh.bounds.min.y,
                    1e-5f,
                    "Z ファイティング回避のため 1mm 浮いている");

                foreach (Vector3 v in mesh.vertices)
                {
                    Assert.Greater(v.y, 0f, "床（Y=0）と同じ平面に置くとちらつく");
                }
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        /// <summary>幅を太くすると bounds も広がる（主線 6mm / 補助線 2.5mm の差が効く）。</summary>
        [Test]
        public void GridMeshBuilder_MajorRibbonIsWiderThanMinor()
        {
            Assert.Greater(
                GridSpec.DisplayMajorLineWidthMeters,
                GridSpec.DisplayLineWidthMeters,
                "主線の方が太い");

            // 同じ 1 本の線を幅だけ変えて比べる（範囲の違いに紛れないように）。
            var oneSegment = new System.Collections.Generic.List<Vector3>
            {
                new Vector3(-1f, 0f, 0f),
                new Vector3(1f, 0f, 0f)
            };

            Mesh majorMesh = GridMeshBuilder.CreateRibbon(oneSegment, GridSpec.DisplayMajorLineWidthMeters);
            Mesh minorMesh = GridMeshBuilder.CreateRibbon(oneSegment, GridSpec.DisplayLineWidthMeters);

            try
            {
                Assert.AreEqual(2f, majorMesh.bounds.size.x, 1e-4f, "幅は長さ方向に影響しない");
                Assert.AreEqual(
                    GridSpec.DisplayMajorLineWidthMeters, majorMesh.bounds.size.z, 1e-5f,
                    "主線の板の幅");
                Assert.AreEqual(
                    GridSpec.DisplayLineWidthMeters, minorMesh.bounds.size.z, 1e-5f,
                    "補助線の板の幅");
                Assert.Greater(majorMesh.bounds.size.z, minorMesh.bounds.size.z, "主線の方が太い");
            }
            finally
            {
                Object.DestroyImmediate(majorMesh);
                Object.DestroyImmediate(minorMesh);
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

        /// <summary>OFF → ON で描画が戻り、メッシュの生成回数も増えない（UI トグルの往復）。</summary>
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
                Assert.AreEqual(GridLineSpec.TotalLineCount, sut.LineCount, "描画中の線は 162 本");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>
        /// <b>既定は板ポリゴン</b>（`findings.md` §23: 1px 線は遠方で 0.25m 間隔が潰れてモアレになる）。
        /// </summary>
        [Test]
        public void GridLineRenderer_DefaultsToRibbonTopology()
        {
            var go = new GameObject("GridLineRendererTest", typeof(MeshFilter), typeof(MeshRenderer));
            var sut = go.AddComponent<GridLineRenderer>();

            try
            {
                sut.Rebuild(new Mrocks.Core.Grid.GridFrame { Origin = Vector3.zero, YawDegrees = 0f });

                Assert.IsTrue(sut.UsesRibbonLines, "既定は板ポリゴン");
                Assert.AreEqual(
                    MeshTopology.Triangles,
                    go.GetComponent<MeshFilter>().sharedMesh.GetTopology(0));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>
        /// <b>主線と補助線が別マテリアルで描かれる</b>（受け入れ条件 5）。
        /// 主線の方が明るく、板も太い。
        /// </summary>
        [Test]
        public void GridLineRenderer_UsesSeparateMaterialsForMajorAndMinor()
        {
            var go = new GameObject("GridLineRendererTest", typeof(MeshFilter), typeof(MeshRenderer));
            var sut = go.AddComponent<GridLineRenderer>();

            try
            {
                sut.Rebuild(new Mrocks.Core.Grid.GridFrame { Origin = Vector3.zero, YawDegrees = 0f });

                Assert.IsTrue(sut.UsesSeparateMaterials, "主線と補助線は別マテリアル");
                Assert.AreNotSame(sut.MajorMaterial, sut.MinorMaterial);

                Color major = sut.MajorMaterial.GetColor(BlockViewPool.UnlitColorProperty);
                Color minor = sut.MinorMaterial.GetColor(BlockViewPool.UnlitColorProperty);

                Assert.Greater(major.a, minor.a, "主線の方が明るい（α が大きい）");
                Assert.Greater(
                    GridSpec.DisplayMajorLineWidthMeters,
                    GridSpec.DisplayLineWidthMeters,
                    "主線の方が太い");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // ------------------------------------------------------------------
        // 床ポリゴンによるクリップ（設計 03 §1.6.5.4 / 不変条件 I41）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>ポリゴンを渡すとメッシュを作り直し、線がポリゴンの内側に収まる。</b>
        /// </summary>
        /// <remarks>
        /// 矩形（<c>Rebuild(frame)</c>）の 162 本はそのまま（既存テストが固定）。
        /// ここでは<b>ポリゴン版だけ</b>の挙動を見る。
        /// </remarks>
        [Test]
        public void GridLineRenderer_RebuildWithPolygon_ReclipsMesh()
        {
            var go = new GameObject("GridLineRendererTest", typeof(MeshFilter), typeof(MeshRenderer));
            var sut = go.AddComponent<GridLineRenderer>();

            try
            {
                var frame = new Mrocks.Core.Grid.GridFrame { Origin = Vector3.zero, YawDegrees = 0f };
                sut.Rebuild(frame);

                Assert.AreEqual(GridLineSpec.TotalLineCount, sut.LineCount, "まず矩形で 162 本");
                int buildsAfterRectangle = sut.BuildCount;

                var square = new System.Collections.Generic.List<Vector2>
                {
                    new Vector2(-4f, -3f), new Vector2(4f, -3f),
                    new Vector2(4f, 3f), new Vector2(-4f, 3f)
                };

                sut.Rebuild(frame, square);

                Assert.AreEqual(buildsAfterRectangle + 1, sut.BuildCount, "ポリゴンが来たら作り直す");
                Assert.Less(sut.LineCount, GridLineSpec.TotalLineCount, "矩形より少ない本数になる");

                Mesh mesh = go.GetComponent<MeshFilter>().sharedMesh;
                Assert.IsNotNull(mesh);
                Assert.LessOrEqual(mesh.bounds.size.x, 8f + 1e-2f, $"bounds.x = {mesh.bounds.size.x}");
                Assert.LessOrEqual(mesh.bounds.size.z, 6f + 1e-2f, $"bounds.z = {mesh.bounds.size.z}");
                Assert.AreEqual(0f, mesh.bounds.size.y, 1e-2f, "床のみ（縦面なし）");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>
        /// <b>同じポリゴンなら作り直さない / 原点だけの変更でも作り直さない /
        /// ポリゴンがあるときの yaw 変更では作り直す。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// ここが壊れると、原点再設定のたびに 162 本のメッシュ再構築が走る（不変条件 I41）。
        /// </para>
        /// <para>
        /// <b>指紋はワールド座標で取る</b>ので、原点が動いてもポリゴンの指紋は変わらない
        /// （床は現実に固定）。変換はフレームローカルへ落とすときだけ行う。
        /// </para>
        /// <para>
        /// <b>手順 2 で yaw を変えたら作り直す（設計 02 §2.5.7 / D38）。</b>
        /// クリップ形状はワールドのポリゴンをローカルへ落として作るので、yaw が変われば形も回る。
        /// 以前のこのテストは「原点と yaw を同時に動かしても作り直さない」を assert しており、
        /// <b>「yaw を変えるとグリッドが現実の床からずれる」バグを固定していた</b>。
        /// </para>
        /// </remarks>
        [Test]
        public void GridLineRenderer_SamePolygon_DoesNotRebuild()
        {
            var go = new GameObject("GridLineRendererTest", typeof(MeshFilter), typeof(MeshRenderer));
            var sut = go.AddComponent<GridLineRenderer>();

            try
            {
                var square = new System.Collections.Generic.List<Vector2>
                {
                    new Vector2(-4f, -3f), new Vector2(4f, -3f),
                    new Vector2(4f, 3f), new Vector2(-4f, 3f)
                };

                var frame = new Mrocks.Core.Grid.GridFrame { Origin = Vector3.zero, YawDegrees = 0f };
                sut.Rebuild(frame, square);
                int buildsAfterFirst = sut.BuildCount;
                int linesAfterFirst = sut.LineCount;

                // 1) 同じポリゴン（別配列）でも作り直さない。
                sut.Rebuild(frame, new System.Collections.Generic.List<Vector2>(square));
                Assert.AreEqual(buildsAfterFirst, sut.BuildCount, "同じポリゴンでは作り直さない");
                Assert.AreEqual(linesAfterFirst, sut.LineCount);

                // 2a) 原点だけ動かしても作り直さない（Transform で表現する。I41 の原点側）。
                var moved = new Mrocks.Core.Grid.GridFrame
                {
                    Origin = new Vector3(1.5f, 0f, -2f),
                    YawDegrees = 0f
                };
                sut.Rebuild(moved, square);

                Assert.AreEqual(buildsAfterFirst, sut.BuildCount, "原点だけでは作り直さない");
                Assert.AreEqual(moved.Origin, go.transform.position, "Transform は追従する");

                // 2b) ポリゴンがある状態で yaw を変えたら作り直す（D38。ローカル形状が回る）。
                var rotated = new Mrocks.Core.Grid.GridFrame
                {
                    Origin = moved.Origin,
                    YawDegrees = 30f
                };
                sut.Rebuild(rotated, square);

                Assert.AreEqual(buildsAfterFirst + 1, sut.BuildCount,
                    "ポリゴンがあるときの yaw 変更では作り直す（床からずれないため）");
                Assert.AreEqual(rotated.Origin, go.transform.position, "Transform は追従する");
                Assert.AreEqual(30f, go.transform.rotation.eulerAngles.y, 1e-3f);

                // 2c) 同じ yaw をもう一度渡しても作り直さない（再生成の暴走を防ぐ）。
                sut.Rebuild(rotated, square);
                Assert.AreEqual(buildsAfterFirst + 1, sut.BuildCount, "同じ yaw では作り直さない");

                // 3) ポリゴンが変われば作り直す。
                var smaller = new System.Collections.Generic.List<Vector2>
                {
                    new Vector2(-3f, -2f), new Vector2(3f, -2f),
                    new Vector2(3f, 2f), new Vector2(-3f, 2f)
                };
                sut.Rebuild(rotated, smaller);

                Assert.AreEqual(buildsAfterFirst + 2, sut.BuildCount, "形が変われば作り直す");
                Assert.Less(sut.LineCount, linesAfterFirst);

                // 4) 床が無くなった（null）ら矩形へ戻す。
                sut.Rebuild(rotated);
                Assert.AreEqual(buildsAfterFirst + 3, sut.BuildCount, "矩形へ戻すときも作り直す");
                Assert.AreEqual(GridLineSpec.TotalLineCount, sut.LineCount, "矩形の 162 本");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>
        /// <b>床ポリゴンがあるとき、yaw を変えたらメッシュを作り直す</b>（設計 02 §2.5.7 / D38）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>これが Phase 24 で直したバグの回帰テスト。</b>クリップ形状はワールドの床ポリゴンを
        /// <c>WorldToLocal</c> でローカルへ落として作るので、yaw が変わると<b>ローカル形状も回る</b>。
        /// 指紋はワールド座標で取るため yaw の変化を見ておらず、以前は作り直さなかった。
        /// 症状は「回した後、現実の床からはみ出した場所に線が出る / 床の内側なのに線が消える」。
        /// </para>
        /// <para>
        /// <b>ビルド回数だけでなく、ローカル形状が実際に変わったことも見る。</b>
        /// 回数だけだと「作り直したが中身が同じ」を見逃す。
        /// </para>
        /// </remarks>
        [Test]
        public void GridLineRenderer_PolygonWithYawChange_RebuildsMesh()
        {
            var go = new GameObject("GridLineRendererTest", typeof(MeshFilter), typeof(MeshRenderer));
            var sut = go.AddComponent<GridLineRenderer>();

            try
            {
                // 4m x 3m の床。yaw 0 と yaw 45 ではローカルへ落とした形が明確に違う。
                var floor = new System.Collections.Generic.List<Vector2>
                {
                    new Vector2(-4f, -3f), new Vector2(4f, -3f),
                    new Vector2(4f, 3f), new Vector2(-4f, 3f)
                };

                var frame = new Mrocks.Core.Grid.GridFrame { Origin = Vector3.zero, YawDegrees = 0f };
                sut.Rebuild(frame, floor);
                int buildsAfterFirst = sut.BuildCount;

                MeshFilter filter = go.GetComponent<MeshFilter>();
                Vector3 boundsAtZero = filter.sharedMesh.bounds.size;

                var rotated = new Mrocks.Core.Grid.GridFrame { Origin = Vector3.zero, YawDegrees = 45f };
                sut.Rebuild(rotated, floor);

                Assert.AreEqual(buildsAfterFirst + 1, sut.BuildCount, "yaw 変更で作り直す（D38）");
                Assert.AreEqual(45f, go.transform.rotation.eulerAngles.y, 1e-3f, "Transform も追従する");

                Vector3 boundsAtFortyFive = filter.sharedMesh.bounds.size;

                // ローカル形状が回っているので、メッシュの AABB は x/z で入れ替わり正方形寄りになる。
                Assert.AreNotEqual(boundsAtZero, boundsAtFortyFive,
                    "回した後のローカルポリゴンでクリップし直している（古い形状が残っていない）");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>
        /// <b>床ポリゴンが無い（矩形）とき、yaw を変えても作り直さない</b>（設計 02 §2.5.7 / D38）。
        /// </summary>
        /// <remarks>
        /// 矩形はフレームローカル座標で固定（±10m の正方形）なので、Transform の回転だけで正しい見た目になる。
        /// ここで作り直すと、ボタンを押すたびに 162 本を再生成する無駄が出る。
        /// </remarks>
        [Test]
        public void GridLineRenderer_RectangleWithYawChange_DoesNotRebuild()
        {
            var go = new GameObject("GridLineRendererTest", typeof(MeshFilter), typeof(MeshRenderer));
            var sut = go.AddComponent<GridLineRenderer>();

            try
            {
                sut.Rebuild(new Mrocks.Core.Grid.GridFrame { Origin = Vector3.zero, YawDegrees = 0f });
                int buildsAfterFirst = sut.BuildCount;

                var rotated = new Mrocks.Core.Grid.GridFrame
                {
                    Origin = new Vector3(1f, 0f, 2f),
                    YawDegrees = 30f
                };
                sut.Rebuild(rotated);

                Assert.AreEqual(buildsAfterFirst, sut.BuildCount,
                    "矩形では yaw 変更で作り直さない（Transform だけで正しい）");
                Assert.AreEqual(30f, go.transform.rotation.eulerAngles.y, 1e-3f, "見た目は追従する");
                Assert.AreEqual(GridLineSpec.TotalLineCount, sut.LineCount, "162 本のまま");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>
        /// <b>線が 0 本になるポリゴンでも例外を投げず、マテリアルは用意する。</b>
        /// 設計 03 §1.6.5.5 / 不変条件 I42。
        /// </summary>
        [Test]
        public void GridLineRenderer_EmptyClip_IsNormalAndKeepsMaterial()
        {
            var go = new GameObject("GridLineRendererTest", typeof(MeshFilter), typeof(MeshRenderer));
            var sut = go.AddComponent<GridLineRenderer>();

            try
            {
                // 走査線が 1 本も通らない極小ポリゴン。
                var tiny = new System.Collections.Generic.List<Vector2>
                {
                    new Vector2(0.31f, 0.31f), new Vector2(0.34f, 0.31f), new Vector2(0.31f, 0.34f)
                };

                Assert.DoesNotThrow(() => sut.Rebuild(
                    new Mrocks.Core.Grid.GridFrame { Origin = Vector3.zero, YawDegrees = 0f }, tiny));

                Assert.AreEqual(0, sut.LineCount, "線が 0 本でも正常（I42）");
                Assert.IsTrue(sut.HasMaterial, "空メッシュでもマテリアルは用意する");
                Assert.IsNotNull(go.GetComponent<MeshFilter>().sharedMesh, "空のメッシュを持つ");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>補助線用の子 GameObject は <see cref="GridLineRenderer"/> を持たない
        /// （<c>FindAnyObjectByType</c> が 2 個見つけてはいけない）。</summary>
        [Test]
        public void GridLineRenderer_MinorChild_HasNoGridLineRendererComponent()
        {
            var go = new GameObject("GridLineRendererTest", typeof(MeshFilter), typeof(MeshRenderer));
            var sut = go.AddComponent<GridLineRenderer>();

            try
            {
                sut.Rebuild(new Mrocks.Core.Grid.GridFrame { Origin = Vector3.zero, YawDegrees = 0f });

                Assert.AreEqual(1, go.GetComponentsInChildren<GridLineRenderer>(includeInactive: true).Length);
                Assert.AreEqual(1, go.GetComponentsInChildren<MeshFilter>(includeInactive: true).Length - 1,
                    "補助線用の MeshFilter が子に 1 つ増える");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        private static void AssertCoordinatesMatch(
            System.Collections.Generic.List<Vector3> segments, bool expectMajor, string label)
        {
            for (int i = 0; i + 1 < segments.Count; i += 2)
            {
                Vector3 a = segments[i];
                Vector3 b = segments[i + 1];

                // X 方向の線なら走査座標は z、Z 方向の線なら x。
                bool alongX = Mathf.Abs(b.x - a.x) > 1e-4f;
                float scanned = alongX ? a.z : a.x;

                Assert.AreEqual(
                    expectMajor,
                    GridLineSpec.IsMajorCoordinate(scanned),
                    $"{label} の座標 {scanned}m が主線/補助線の定義と食い違う");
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
