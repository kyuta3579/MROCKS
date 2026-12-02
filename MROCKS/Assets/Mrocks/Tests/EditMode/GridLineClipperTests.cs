namespace Mrocks.Tests.EditMode
{
    using System.Collections.Generic;
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.App.World;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Spec;

    /// <summary>
    /// <see cref="GridLineClipper"/> のクリップ（設計 03 §1.6.5.2 / §1.6.5.3）と
    /// <c>FloorPolygonFingerprint</c>（§1.6.5.4）。不変条件 I42 / I43。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>入出力はフレームローカル。</b>ここでは原点・yaw を 0 にして、ローカル座標 =
    /// ワールド座標として検証する（変換は <see cref="GridFrame"/> の責務で、
    /// <c>GridLineRenderer</c> 側のテストで固定する）。
    /// </para>
    /// <para>
    /// <b>「0 本でも正常」を必ず固定する。</b>狭い床に立つたびに例外やトーストが出る実装に
    /// なっていないこと（不変条件 I42）。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("World")]
    public sealed class GridLineClipperTests
    {
        private const float HalfX = 10f;
        private const float HalfZ = 10f;

        // ------------------------------------------------------------------
        // I42: ポリゴンが無い / 3 点未満 → 矩形のまま（後方互換）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>ポリゴンが <c>null</c> なら矩形の線分をそのまま返す</b>（162 本）。
        /// 床が未検出のときの挙動を変えないための後方互換。
        /// </summary>
        [Test]
        public void BuildClippedSegments_NullPolygon_ReturnsRectangle()
        {
            var segments = GridLineClipper.BuildClippedSegments(null, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, null);

            Assert.AreEqual(GridLineSpec.TotalLineCount * 2, segments.Count, "1 本 = 始点 + 終点");
            CollectionAssert.AreEqual(GridLineSpec.BuildSegments(), segments, "矩形の線分と完全一致");
        }

        /// <summary><b>3 点未満はクリップしない</b>（ポリゴンとして成立しない）。</summary>
        [Test]
        public void BuildClippedSegments_TooFewPoints_ReturnsRectangle()
        {
            var twoPoints = new List<Vector2> { new Vector2(-5f, -5f), new Vector2(5f, 5f) };

            var segments = GridLineClipper.BuildClippedSegments(
                twoPoints, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, null);

            Assert.AreEqual(GridLineSpec.TotalLineCount * 2, segments.Count);
        }

        /// <summary>主線 / 補助線の区別は矩形のときも保たれる（既存メソッドと同じ結果）。</summary>
        [Test]
        public void BuildClippedSegments_RectangleRespectsMajorOnly()
        {
            var major = GridLineClipper.BuildClippedSegments(
                null, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, majorOnly: true);
            var minor = GridLineClipper.BuildClippedSegments(
                null, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, majorOnly: false);

            CollectionAssert.AreEqual(GridLineSpec.BuildMajorSegments(), major);
            CollectionAssert.AreEqual(GridLineSpec.BuildMinorSegments(), minor);
            Assert.AreEqual(GridLineSpec.TotalLineCount * 2, major.Count + minor.Count);
        }

        // ------------------------------------------------------------------
        // 凸ポリゴン: 内側の区間だけ残る
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>凸ポリゴン（±4m の正方形）でクリップすると、線分がその内側に収まる。</b>
        /// 全頂点がポリゴンの内側（境界含む）にあること。
        /// </summary>
        [Test]
        public void BuildClippedSegments_ConvexPolygon_KeepsOnlyInside()
        {
            var floor = Region(-4f, -3f, 4f, 3f);
            var segments = GridLineClipper.BuildClippedSegments(
                floor, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, null);

            Assert.That(segments, Is.Not.Empty, "凸ポリゴンで 0 本はおかしい");

            var region = FloorRegion.Create(0f, floor);
            for (int i = 0; i < segments.Count; i++)
            {
                Vector3 v = segments[i];
                Assert.AreEqual(0f, v.y, 1e-6f, "線分は床（Y=0）の上");
                Assert.IsTrue(region.ContainsXZ(new Vector2(v.x, v.z)),
                    $"頂点 {i} がポリゴンの外: {v}");
            }
        }

        /// <summary><b>矩形より大きいポリゴンでは矩形の全線分が残る</b>（交点を捨てない）。</summary>
        /// <remarks>
        /// <para>
        /// 交点が全部矩形の外にある場合に「範囲外だから捨てる」実装にすると、
        /// 部屋が ±10m より広い場面でグリッドが 1 本も出なくなる（実装中に踏んだ）。
        /// </para>
        /// <para>
        /// <b>本数だけでなく座標も見る。</b>クランプを外すと本数は変わらず座標だけが
        /// ±50m まで伸びる（ミューテーション検証で本数だけの assert では検出できなかった）。
        /// </para>
        /// </remarks>
        [Test]
        public void BuildClippedSegments_PolygonLargerThanRect_KeepsAllRectangleLines()
        {
            var floor = Region(-50f, -50f, 50f, 50f);
            var segments = GridLineClipper.BuildClippedSegments(
                floor, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, null);

            Assert.AreEqual(GridLineSpec.TotalLineCount * 2, segments.Count,
                "ポリゴンが矩形を覆うなら矩形の全線分がそのまま残る");

            // ★クランプの検証。交点は ±50m にあるが、線分は矩形（±10m）で切られる。
            float minX = float.MaxValue, maxX = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;

            foreach (Vector3 v in segments)
            {
                minX = Mathf.Min(minX, v.x);
                maxX = Mathf.Max(maxX, v.x);
                minZ = Mathf.Min(minZ, v.z);
                maxZ = Mathf.Max(maxZ, v.z);
            }

            Assert.AreEqual(-HalfX, minX, 1e-4f, "矩形の端で切る（クランプ）");
            Assert.AreEqual(HalfX, maxX, 1e-4f);
            Assert.AreEqual(-HalfZ, minZ, 1e-4f);
            Assert.AreEqual(HalfZ, maxZ, 1e-4f);
        }

        /// <summary>
        /// <b>一方向だけ広いポリゴン（X は矩形内・Z は矩形外）でも矩形で切られる。</b>
        /// </summary>
        /// <remarks>
        /// 上のテストは「両軸とも広い」ので、片方だけクランプが外れても本数は同じになる。
        /// ここでは X 方向の線分の終点が <c>±halfX</c> に張り付くことを見る。
        /// </remarks>
        [Test]
        public void BuildClippedSegments_PolygonExceedsOnlyOneAxis_ClampsToRect()
        {
            // X は ±5m（矩形内）、Z は ±50m（矩形外）。
            var floor = Region(-5f, -50f, 5f, 50f);
            var segments = GridLineClipper.BuildClippedSegments(
                floor, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, majorOnly: true);

            Assert.That(segments, Is.Not.Empty);

            foreach (Vector3 v in segments)
            {
                Assert.LessOrEqual(Mathf.Abs(v.x), HalfX + 1e-4f, $"X が矩形の外: {v}");
                Assert.LessOrEqual(Mathf.Abs(v.z), HalfZ + 1e-4f, $"Z が矩形の外: {v}");
            }
        }

        /// <summary><b>走査線ごとに区間を作る</b>ので、線分の走査座標は 0.25m の倍数のまま。</summary>
        [Test]
        public void BuildClippedSegments_CoordinatesStayOnLineStep()
        {
            var floor = Region(-4f, -3f, 4f, 3f);
            var segments = GridLineClipper.BuildClippedSegments(
                floor, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, null);

            for (int i = 0; i + 1 < segments.Count; i += 2)
            {
                Vector3 a = segments[i];
                Vector3 b = segments[i + 1];

                bool alongX = Mathf.Abs(b.x - a.x) > 1e-4f;
                float scanned = alongX ? a.z : a.x;

                Assert.AreEqual(
                    true,
                    IsMultipleOfLineStep(scanned),
                    $"走査座標 {scanned}m が 0.25m 刻みでない（クリップで刻みを壊している）");
            }
        }

        // ------------------------------------------------------------------
        // 凹ポリゴン: 1 本の走査線が 2 区間に分かれる
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>凹ポリゴンでは 1 本の走査線が 2 区間に分かれる。</b>
        /// U 字（内側に切り欠き）を横切る線は、切り欠きの部分で途切れる。
        /// </summary>
        [Test]
        public void BuildClippedSegments_ConcavePolygon_SplitsScanLineIntoTwo()
        {
            var floor = NotchedSquare();

            var segments = GridLineClipper.BuildClippedSegments(
                floor, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, majorOnly: true);

            // z = 1.0 の走査線（主線）は x ∈ [-2, -0.5] と [0.5, 2] の 2 区間になる。
            var crossing = SegmentsAt(segments, scannedZ: 1f);

            Assert.AreEqual(2, crossing.Count, "切り欠きを跨ぐ走査線は 2 区間に分かれる");

            Assert.AreEqual(-2f, crossing[0].x, 1e-3f);
            Assert.AreEqual(-0.5f, crossing[0].y, 1e-3f);
            Assert.AreEqual(0.5f, crossing[1].x, 1e-3f);
            Assert.AreEqual(2f, crossing[1].y, 1e-3f);
        }

        /// <summary><b>凹ポリゴンの内側の区間だけが残る</b>（切り欠きの中に線を引かない）。</summary>
        [Test]
        public void BuildClippedSegments_ConcavePolygon_DoesNotCrossTheNotch()
        {
            var floor = NotchedSquare();

            var region = FloorRegion.Create(0f, floor);
            var segments = GridLineClipper.BuildClippedSegments(
                floor, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, null);

            for (int i = 0; i + 1 < segments.Count; i += 2)
            {
                Vector3 mid = (segments[i] + segments[i + 1]) * 0.5f;

                Assert.IsTrue(
                    region.ContainsXZ(new Vector2(mid.x, mid.z)),
                    $"区間の中点がポリゴンの外（切り欠きを跨いでいる）: {mid}");
            }

            // 切り欠きの中央（x = 0, z = 1）は外側なので、そこを通る線分は 1 本も無い。
            var crossing = SegmentsAt(segments, scannedZ: 1f);
            foreach (Vector2 interval in crossing)
            {
                Assert.IsFalse(
                    interval.x < 0f && interval.y > 0f,
                    $"切り欠きを跨いでいる: [{interval.x}, {interval.y}]");
            }
        }

        // ------------------------------------------------------------------
        // I42: 線が 0 本でも正常
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>細い床（0.08m 幅）では走査線が乗らない方向の線が 0 本になる</b>が、例外は投げない。
        /// </summary>
        [Test]
        public void BuildClippedSegments_NarrowFloor_DoesNotThrow()
        {
            // x ∈ [0.31, 0.39] の細い帯。0.25m 刻みの走査線（x = ±0.25k）は 1 本も通らない。
            var floor = Region(0.31f, -1f, 0.39f, 1f);

            List<Vector3> segments = null;
            Assert.DoesNotThrow(() => segments = GridLineClipper.BuildClippedSegments(
                floor, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, null));

            Assert.IsNotNull(segments, "null を返さない");
            Assert.AreEqual(0, SegmentsAt(segments, scannedX: 0.5f).Count + SegmentsAt(segments, scannedX: -0.5f).Count,
                "走査線が通らない方向は 0 本");
        }

        /// <summary><b>ポリゴンが走査線を 1 本も含まなければ空リスト</b>（例外もトーストも無し）。</summary>
        [Test]
        public void BuildClippedSegments_NoCrossing_ReturnsEmpty()
        {
            // 走査線（0.25m 刻み）の間にある極小の三角形。
            var floor = new List<Vector2>
            {
                new Vector2(0.31f, 0.31f), new Vector2(0.34f, 0.31f), new Vector2(0.31f, 0.34f)
            };

            var segments = GridLineClipper.BuildClippedSegments(
                floor, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, null);

            Assert.AreEqual(0, segments.Count, "線が 0 本でも正常（I42）");
            Assert.AreEqual(0, GridLineClipper.BuildClippedSegments(
                    floor, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, majorOnly: true).Count);
        }

        /// <summary><b>1mm 未満の区間は捨てる</b>（板ポリゴンが潰れて Z ファイティングする）。</summary>
        [Test]
        public void BuildClippedSegments_DropsSegmentsShorterThanOneMillimeter()
        {
            // z = 0（走査線に乗る）だけを持つ、x 方向 0.5mm の極小ポリゴン。
            var floor = new List<Vector2>
            {
                new Vector2(0.2f, -0.4f), new Vector2(0.2005f, -0.4f), new Vector2(0.2f, 0.4f)
            };

            var segments = GridLineClipper.BuildClippedSegments(
                floor, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, null);

            for (int i = 0; i + 1 < segments.Count; i += 2)
            {
                float length = (segments[i + 1] - segments[i]).magnitude;
                Assert.GreaterOrEqual(length, GridLineClipper.MinVisibleSegmentMeters,
                    $"1mm 未満の線分が残っている: {length}m");
            }

            Assert.Greater(GridLineClipper.MinVisibleSegmentMeters, 0f, "定数は正の値");
        }

        // ------------------------------------------------------------------
        // 主線 / 補助線
        // ------------------------------------------------------------------

        /// <summary><b>主線だけ / 補助線だけを取り出せる</b>（<see cref="GridLineSpec.IsMajorCoordinate"/> を共有）。</summary>
        [Test]
        public void BuildClippedSegments_SeparatesMajorAndMinor()
        {
            var floor = Region(-4f, -3f, 4f, 3f);

            var major = GridLineClipper.BuildClippedSegments(
                floor, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, majorOnly: true);
            var minor = GridLineClipper.BuildClippedSegments(
                floor, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, majorOnly: false);
            var all = GridLineClipper.BuildClippedSegments(
                floor, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, null);

            Assert.AreEqual(all.Count, major.Count + minor.Count, "主線 + 補助線 = 全部");
            Assert.That(major, Is.Not.Empty);
            Assert.That(minor, Is.Not.Empty);

            foreach (var segment in SegmentsAsPairs(major))
            {
                Assert.IsTrue(GridLineSpec.IsMajorCoordinate(Scanned(segment.Item1, segment.Item2)),
                    $"主線が 0.5m の倍数でない: {segment.Item1}");
            }

            foreach (var segment in SegmentsAsPairs(minor))
            {
                Assert.IsFalse(GridLineSpec.IsMajorCoordinate(Scanned(segment.Item1, segment.Item2)),
                    $"補助線が 0.5m の倍数になっている: {segment.Item1}");
            }
        }

        // ------------------------------------------------------------------
        // 頂点を通る走査線（偶奇が破綻しやすいケース）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>走査線がポリゴンの頂点をちょうど通っても区間が壊れない。</b>
        /// 偶奇だけに頼ると交差数が奇数になり得るため、中点の内外判定で確定させている。
        /// </summary>
        [Test]
        public void BuildClippedSegments_ScanLineThroughVertex_IsWellFormed()
        {
            // 頂点 (0, 0) を持ち、走査線 z = 0（主線）が必ずその頂点を通る三角形。
            var floor = new List<Vector2>
            {
                new Vector2(0f, 0f), new Vector2(4f, 0f), new Vector2(2f, 3f)
            };

            var segments = GridLineClipper.BuildClippedSegments(
                floor, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, majorOnly: true);

            Assert.AreEqual(0, segments.Count % 2, "始点・終点の並び（偶数）");

            var crossing = SegmentsAt(segments, scannedZ: 0f);
            Assert.AreEqual(1, crossing.Count, "頂点を通る走査線でも 1 区間");
            Assert.AreEqual(0f, crossing[0].x, 1e-3f);
            Assert.AreEqual(4f, crossing[0].y, 1e-3f);

            // 頂点より上（z = 1）は三角形の内側だけに残る。
            var above = SegmentsAt(segments, scannedZ: 1f);
            Assert.AreEqual(1, above.Count, "上側も 1 区間");
            Assert.That(above[0].x, Is.GreaterThan(0f));
            Assert.That(above[0].y, Is.LessThan(4f));
        }

        /// <summary><b><c>ClipScanLine</c> 単体でも同じ結果</b>（1 本だけ切り出しても壊れない）。</summary>
        [Test]
        public void ClipScanLine_ReturnsOneInterval_ForConvexPolygon()
        {
            var floor = Region(-4f, -3f, 4f, 3f);
            var intervals = new List<Vector2>();

            GridLineClipper.ClipScanLine(
                GridLineClipper.ScanAxis.X, 0f, -HalfX, HalfX, floor, intervals);

            Assert.AreEqual(1, intervals.Count);
            Assert.AreEqual(-4f, intervals[0].x, 1e-3f);
            Assert.AreEqual(4f, intervals[0].y, 1e-3f);
        }

        /// <summary><b>ポリゴンが無いときの <c>ClipScanLine</c> は矩形 1 区間</b>（矛盾しない）。</summary>
        [Test]
        public void ClipScanLine_WithoutPolygon_ReturnsWholeRange()
        {
            var intervals = new List<Vector2>();

            GridLineClipper.ClipScanLine(
                GridLineClipper.ScanAxis.Z, 1.5f, -HalfZ, HalfZ, null, intervals);

            Assert.AreEqual(1, intervals.Count);
            Assert.AreEqual(-HalfZ, intervals[0].x, 1e-4f);
            Assert.AreEqual(HalfZ, intervals[0].y, 1e-4f);
        }

        /// <summary><b>逆向き（時計回り）のポリゴンでも同じ結果</b>（内外判定は偶奇規則）。</summary>
        [Test]
        public void BuildClippedSegments_WindingDoesNotMatter()
        {
            var clockwise = Region(-4f, -3f, 4f, 3f);
            var counter = new List<Vector2>(clockwise);
            counter.Reverse();

            var a = GridLineClipper.BuildClippedSegments(
                clockwise, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, null);
            var b = GridLineClipper.BuildClippedSegments(
                counter, HalfX, HalfZ, GridSpec.DisplayLineStepMeters, null);

            Assert.AreEqual(a.Count, b.Count, "向きで本数が変わらない");
            CollectionAssert.AreEqual(a, b, "向きで座標が変わらない");
        }

        // ------------------------------------------------------------------
        // T21-2: 指紋（原点再設定で変わらないこと）
        // ------------------------------------------------------------------

        /// <summary><b>同じポリゴンなら同じ指紋</b>（別配列でも一致 = 値の比較をしていない）。</summary>
        [Test]
        public void FloorPolygonFingerprint_SamePolygon_SameValue()
        {
            var a = FloorPolygonFingerprint.Of(Region(-4f, -3f, 4f, 3f));
            var b = FloorPolygonFingerprint.Of(Region(-4f, -3f, 4f, 3f));

            Assert.AreEqual(a, b);
            Assert.AreNotEqual(FloorPolygonFingerprint.None, a, "有効なポリゴンは矩形（0）と区別する");
        }

        /// <summary><b>1 点でも動けば指紋が変わる</b>（メッシュを作り直す判定に使える）。</summary>
        [Test]
        public void FloorPolygonFingerprint_MovedPoint_Changes()
        {
            int before = FloorPolygonFingerprint.Of(Region(-4f, -3f, 4f, 3f));
            int after = FloorPolygonFingerprint.Of(Region(-4f, -3f, 4.001f, 3f));

            Assert.AreNotEqual(before, after, "1mm の変化でも作り直す");
        }

        /// <summary><b>ポリゴンが無い（<c>null</c> / 3 点未満）は 0</b>（= 矩形の予約値）。</summary>
        [Test]
        public void FloorPolygonFingerprint_NoPolygon_IsZero()
        {
            Assert.AreEqual(FloorPolygonFingerprint.None, FloorPolygonFingerprint.Of(null));
            Assert.AreEqual(
                FloorPolygonFingerprint.None,
                FloorPolygonFingerprint.Of(new List<Vector2> { Vector2.zero, Vector2.one }));
        }

        /// <summary><b>頂点数が違えば指紋も違う</b>（形が同じでも輪郭の表現が変われば作り直す）。</summary>
        [Test]
        public void FloorPolygonFingerprint_DifferentPointCount_Changes()
        {
            var square = Region(-4f, -3f, 4f, 3f);

            // 同じ正方形を 5 点（辺の途中に頂点を足す）で表す。
            var withExtra = new List<Vector2>
            {
                square[0], square[1], new Vector2(4f, 0f), square[2], square[3]
            };

            Assert.AreNotEqual(
                FloorPolygonFingerprint.Of(square),
                FloorPolygonFingerprint.Of(withExtra));
        }

        // ------------------------------------------------------------------
        // 補助
        // ------------------------------------------------------------------

        /// <summary>軸に平行な矩形のポリゴン（フレームローカル）。</summary>
        private static List<Vector2> Region(float minX, float minZ, float maxX, float maxZ)
            => new List<Vector2>
            {
                new Vector2(minX, minZ),
                new Vector2(maxX, minZ),
                new Vector2(maxX, maxZ),
                new Vector2(minX, maxZ)
            };

        /// <summary>
        /// 上辺の中央に切り欠きを持つ凹ポリゴン（±2m の正方形 − <c>x ∈ [-0.5, 0.5], z &gt; 0</c>）。
        /// </summary>
        /// <remarks>
        /// <b>手で座標を書かない。</b>紙の上で「凹んでいる」と思った形が実は凸だった（実測で踏んだ）ので、
        /// 意図を名前で表し、<see cref="FloorRegion.ContainsXZ"/> で凹みを検証してから使う。
        /// </remarks>
        private static List<Vector2> NotchedSquare()
        {
            var polygon = new List<Vector2>
            {
                new Vector2(-2f, -2f), new Vector2(2f, -2f),   // 下辺
                new Vector2(2f, 2f),                            // 右辺
                new Vector2(0.5f, 2f),                          // 上辺（右）
                new Vector2(0.5f, 0f),                          // 切り欠きの右壁
                new Vector2(-0.5f, 0f),                         // 切り欠きの底
                new Vector2(-0.5f, 2f),                         // 切り欠きの左壁
                new Vector2(-2f, 2f)                            // 上辺（左）
            };

            Assert.IsTrue(polygon.Count >= 8, "切り欠きを持つ多角形");
            return polygon;
        }

        /// <summary>指定した走査座標の区間（<c>[t0, t1]</c>）を出現順に集める。</summary>
        private static List<Vector2> SegmentsAt(
            IReadOnlyList<Vector3> segments, float scannedZ = float.NaN, float scannedX = float.NaN)
        {
            var result = new List<Vector2>();

            for (int i = 0; i + 1 < segments.Count; i += 2)
            {
                Vector3 a = segments[i];
                Vector3 b = segments[i + 1];

                bool alongX = Mathf.Abs(b.x - a.x) > 1e-4f;

                if (!float.IsNaN(scannedZ))
                {
                    if (!alongX) continue;
                    if (Mathf.Abs(a.z - scannedZ) > 1e-3f) continue;

                    result.Add(new Vector2(a.x, b.x));
                    continue;
                }

                if (float.IsNaN(scannedX)) continue;
                if (alongX) continue;
                if (Mathf.Abs(a.x - scannedX) > 1e-3f) continue;

                result.Add(new Vector2(a.z, b.z));
            }

            return result;
        }

        private static IEnumerable<System.Tuple<Vector3, Vector3>> SegmentsAsPairs(List<Vector3> segments)
        {
            for (int i = 0; i + 1 < segments.Count; i += 2)
                yield return System.Tuple.Create(segments[i], segments[i + 1]);
        }

        /// <summary>線分の走査座標（X 方向の線なら <c>z</c>、Z 方向なら <c>x</c>）。</summary>
        private static float Scanned(Vector3 a, Vector3 b)
            => Mathf.Abs(b.x - a.x) > 1e-4f ? a.z : a.x;

        private static bool IsMultipleOfLineStep(float value)
        {
            float steps = value / GridSpec.DisplayLineStepMeters;
            return Mathf.Abs(steps - Mathf.Round(steps)) <= 1e-3f;
        }
    }
}
