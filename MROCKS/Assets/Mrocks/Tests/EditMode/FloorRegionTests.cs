namespace Mrocks.Tests.EditMode
{
    using System.Collections.Generic;
    using NUnit.Framework;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using UnityEngine;

    /// <summary>
    /// <see cref="FloorRegion"/> の内外判定・境界・フォールバック。設計 02 §2.4.2 / §2.4.4、
    /// 設計 04 §3.2.1（D22〜D24 / I44）。
    /// </summary>
    [TestFixture]
    [Category("Floor")]
    public sealed class FloorRegionTests
    {
        /// <summary>原点中心の 4m × 4m の正方形（±2m）。</summary>
        private static FloorRegion Square4m()
            => FloorRegion.Create(0f, new[]
            {
                new Vector2(-2f, -2f),
                new Vector2(2f, -2f),
                new Vector2(2f, 2f),
                new Vector2(-2f, 2f)
            });

        // ------------------------------------------------------------------
        // D23: 境界上は内側
        // ------------------------------------------------------------------

        [Test]
        public void ContainsXZ_Inside_IsTrue()
        {
            FloorRegion floor = Square4m();

            Assert.That(floor.ContainsXZ(new Vector2(0f, 0f)), Is.True, "中心は内側");
            Assert.That(floor.ContainsXZ(new Vector2(1.9f, -1.9f)), Is.True, "際どく内側");
        }

        [Test]
        public void ContainsXZ_Outside_IsFalse()
        {
            FloorRegion floor = Square4m();

            Assert.That(floor.ContainsXZ(new Vector2(2.5f, 0f)), Is.False, "+X の外");
            Assert.That(floor.ContainsXZ(new Vector2(0f, -2.5f)), Is.False, "-Z の外");
            Assert.That(floor.ContainsXZ(new Vector2(-100f, 100f)), Is.False, "遥か遠方");
        }

        /// <summary>D23: 境界上の点は<b>内側</b>（設計 02 §2.4.4 の手順 3）。</summary>
        [Test]
        public void ContainsXZ_OnBoundary_IsInside()
        {
            FloorRegion floor = Square4m();

            Assert.That(floor.ContainsXZ(new Vector2(2f, 0f)), Is.True, "+X の辺の上");
            Assert.That(floor.ContainsXZ(new Vector2(0f, -2f)), Is.True, "-Z の辺の上");
            Assert.That(floor.ContainsXZ(new Vector2(2f, 2f)), Is.True, "頂点の上");
        }

        /// <summary>境界の許容値（<see cref="FloorRegion.OnBoundaryEpsilonMeters"/>）より外は外。</summary>
        [Test]
        public void ContainsXZ_JustOutsideBoundaryByMoreThanEpsilon_IsFalse()
        {
            FloorRegion floor = Square4m();
            float outside = FloorRegion.OnBoundaryEpsilonMeters * 10f;

            Assert.That(floor.ContainsXZ(new Vector2(2f + outside, 0f)), Is.False);
        }

        // ------------------------------------------------------------------
        // D23: 3 点未満は無効
        // ------------------------------------------------------------------

        [Test]
        public void Create_WithTwoPoints_IsInvalid()
        {
            FloorRegion floor = FloorRegion.Create(0f, new[] { new Vector2(0f, 0f), new Vector2(1f, 0f) });

            Assert.That(floor.IsValid, Is.False, "2 点では床にならない");
            Assert.That(floor.ContainsXZ(Vector2.zero), Is.False, "無効な床は常に外（全拒否）");
        }

        [Test]
        public void Create_WithNull_IsInvalid_WithoutThrowing()
        {
            FloorRegion floor = null;
            Assert.DoesNotThrow(() => floor = FloorRegion.Create(0f, null));

            Assert.That(floor, Is.Not.Null);
            Assert.That(floor.IsValid, Is.False);
            Assert.That(floor.BoundaryXZ, Is.Not.Null, "BoundaryXZ は null にしない");
            Assert.That(floor.BoundaryXZ.Count, Is.EqualTo(0));
        }

        /// <summary>D23 / 設計 02 §2.4.2 の表: 非有限値を含む点は捨てる。</summary>
        [Test]
        public void Create_DropsNonFinitePoints()
        {
            FloorRegion floor = FloorRegion.Create(0f, new[]
            {
                new Vector2(0f, 0f),
                new Vector2(float.NaN, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(float.PositiveInfinity, 5f),
                new Vector2(0f, 1f)
            });

            Assert.That(floor.IsValid, Is.True, "有限な 4 点が残る");
            Assert.That(floor.BoundaryXZ.Count, Is.EqualTo(4));
        }

        [Test]
        public void Create_AllNonFinite_IsInvalid()
        {
            FloorRegion floor = FloorRegion.Create(0f, new[]
            {
                new Vector2(float.NaN, 0f),
                new Vector2(float.PositiveInfinity, float.NegativeInfinity),
                new Vector2(float.NaN, float.NaN)
            });

            Assert.That(floor.IsValid, Is.False);
        }

        [Test]
        public void Create_NonFiniteHeight_FallsBackToZero()
        {
            FloorRegion floor = FloorRegion.Create(float.NaN, new[]
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f)
            });

            Assert.That(floor.HeightMeters, Is.EqualTo(0f));
        }

        [Test]
        public void ContainsXZ_NonFinitePoint_IsFalse_WithoutThrowing()
        {
            FloorRegion floor = Square4m();

            bool result = true;
            Assert.DoesNotThrow(() => result = floor.ContainsXZ(new Vector2(float.NaN, 0f)));
            Assert.That(result, Is.False);
        }

        // ------------------------------------------------------------------
        // 配列をコピーして保持する
        // ------------------------------------------------------------------

        [Test]
        public void Create_CopiesBoundary_SoCallerMutationDoesNotLeak()
        {
            var source = new List<Vector2>
            {
                new Vector2(-2f, -2f), new Vector2(2f, -2f),
                new Vector2(2f, 2f), new Vector2(-2f, 2f)
            };

            FloorRegion floor = FloorRegion.Create(0f, source);

            source[0] = new Vector2(-100f, -100f);

            Assert.That(floor.BoundaryXZ[0], Is.EqualTo(new Vector2(-2f, -2f)),
                "呼び出し元の配列を参照し続けてはいけない");
            Assert.That(floor.ContainsXZ(new Vector2(0f, 0f)), Is.True, "判定も影響を受けない");
        }

        // ------------------------------------------------------------------
        // BoundsXZ
        // ------------------------------------------------------------------

        [Test]
        public void BoundsXZ_IsOutlineBoundingBox()
        {
            FloorRegion floor = FloorRegion.Create(0f, new[]
            {
                new Vector2(-1f, -3f), new Vector2(4f, -3f), new Vector2(4f, 1f), new Vector2(-1f, 1f)
            });

            Rect bounds = floor.BoundsXZ;

            Assert.AreEqual(-1f, bounds.xMin, 1e-5f);
            Assert.AreEqual(-3f, bounds.yMin, 1e-5f);
            Assert.AreEqual(4f, bounds.xMax, 1e-5f);
            Assert.AreEqual(1f, bounds.yMax, 1e-5f);
        }

        // ------------------------------------------------------------------
        // D24: Fallback
        // ------------------------------------------------------------------

        /// <summary>D24: ±10m の正方形・高さ 0・中心は足下の XZ。</summary>
        [Test]
        public void Fallback_IsTwentyMetersSquare_AtFeet()
        {
            const float half = 10f;
            var feet = new Vector3(3f, 1.65f, -2f);

            FloorRegion floor = FloorRegion.Fallback(feet);

            Assert.That(floor.IsValid, Is.True);
            Assert.That(floor.HeightMeters, Is.EqualTo(0f), "高さは 0（頭の y を使わない）");
            Assert.That(floor.BoundaryXZ.Count, Is.EqualTo(4));

            Assert.AreEqual(half, FloorRegion.FallbackHalfSizeMeters, 1e-5f);

            Rect bounds = floor.BoundsXZ;
            Assert.AreEqual(3f, bounds.center.x, 1e-5f, "中心 X は足下");
            Assert.AreEqual(-2f, bounds.center.y, 1e-5f, "中心 Z は足下");
            Assert.AreEqual(20f, bounds.width, 1e-5f);
            Assert.AreEqual(20f, bounds.height, 1e-5f);

            Assert.That(floor.ContainsXZ(new Vector2(3f, -2f)), Is.True, "足下は内側");
            Assert.That(floor.ContainsXZ(new Vector2(3f + half - 0.01f, -2f)), Is.True, "縁の内側");
            Assert.That(floor.ContainsXZ(new Vector2(3f + half + 1f, -2f)), Is.False, "縁の外");
        }

        /// <summary>I33: フォールバックは ±10m = グリッド表示範囲と一致する。</summary>
        [Test]
        public void FallbackHalfSize_MatchesGridDisplayRange()
        {
            Assert.AreEqual(
                Mrocks.Core.Spec.GridSpec.DisplayHalfStepsX
                    * Mrocks.Core.Spec.GridSpec.DisplayLineStepMeters,
                FloorRegion.FallbackHalfSizeMeters,
                1e-5f);
        }

        [Test]
        public void Fallback_NonFiniteFeet_UsesZero()
        {
            FloorRegion floor = FloorRegion.Fallback(new Vector3(float.NaN, 0f, float.PositiveInfinity));

            Assert.That(floor.IsValid, Is.True);
            Assert.AreEqual(0f, floor.BoundsXZ.center.x, 1e-5f);
            Assert.AreEqual(0f, floor.BoundsXZ.center.y, 1e-5f);
        }

        // ------------------------------------------------------------------
        // CountFootprintCornersInside / ContainsCellFootprint
        // ------------------------------------------------------------------

        /// <summary>原点中心の ±1m（= セル -2..2）の正方形で、セルの 4 隅の個数を数える。</summary>
        [Test]
        public void CountFootprintCornersInside_ReturnsFour_WhenFullyInside()
        {
            FloorRegion floor = Square4m();

            int corners = floor.CountFootprintCornersInside(
                GridFrame.Default, new Int3(0, 0, 0), new Int3(1, 1, 1));

            Assert.That(corners, Is.EqualTo(4));
            Assert.That(floor.ContainsCellFootprint(GridFrame.Default, new Int3(0, 0, 0), new Int3(1, 1, 1)),
                Is.True);
        }

        [Test]
        public void CountFootprintCornersInside_ReturnsZero_WhenFullyOutside()
        {
            FloorRegion floor = Square4m();

            int corners = floor.CountFootprintCornersInside(
                GridFrame.Default, new Int3(10, 0, 10), new Int3(1, 1, 1));

            Assert.That(corners, Is.EqualTo(0));
        }

        /// <summary>
        /// 一部だけはみ出すセル（1〜3 隅）。±2m の床に対して
        /// セル (2,0,0) は [1.0,1.5] × [0,0.5] で全部内側。
        /// セル (4,0,0) は [2.0,2.5] で 2 隅が境界上・2 隅が外 → 境界上は内側なので 2 隅。
        /// </summary>
        [Test]
        public void CountFootprintCornersInside_ReturnsBetweenOneAndThree_WhenPartiallyOutside()
        {
            FloorRegion floor = Square4m();

            int corners = floor.CountFootprintCornersInside(
                GridFrame.Default, new Int3(4, 0, 0), new Int3(1, 1, 1));

            Assert.That(corners, Is.GreaterThan(0).And.LessThan(4),
                $"2 隅が境界上（内側）・2 隅が外。実際: {corners}");
            Assert.That(floor.ContainsCellFootprint(GridFrame.Default, new Int3(4, 0, 0), new Int3(1, 1, 1)),
                Is.False, "4 隅すべてでなければ床の内側ではない");
        }

        /// <summary>
        /// <see cref="FloorRegion.ContainsCellFootprint"/> は <b>Y を見ない</b>（床は水平）。
        /// 高さ 10 セルでも水平位置が同じなら同じ結果になる。
        /// </summary>
        [Test]
        public void ContainsCellFootprint_IgnoresHeight()
        {
            FloorRegion floor = Square4m();

            Assert.That(floor.ContainsCellFootprint(GridFrame.Default, new Int3(0, 0, 0), new Int3(1, 1, 1)),
                Is.True);
            Assert.That(floor.ContainsCellFootprint(GridFrame.Default, new Int3(0, 10, 0), new Int3(1, 1, 1)),
                Is.True);
        }

        /// <summary>yaw が回転したフレームでは、セルの 4 隅も回転して判定される。</summary>
        [Test]
        public void CountFootprintCornersInside_RespectsFrameYaw()
        {
            // 45 度回したフレームの原点セルは、ワールドで見ると菱形の 4 隅になる。
            // ワールドの正方形（±2m）に収まるので 4 隅とも内側のまま。
            var frame = new GridFrame { Origin = Vector3.zero, YawDegrees = 45f };
            FloorRegion floor = Square4m();

            int corners = floor.CountFootprintCornersInside(frame, Int3.Zero, new Int3(1, 1, 1));

            Assert.That(corners, Is.EqualTo(4));
        }

        /// <summary>原点がずれたフレームでは、同じセルでもワールド位置が変わる。</summary>
        [Test]
        public void CountFootprintCornersInside_RespectsFrameOrigin()
        {
            var frame = new GridFrame { Origin = new Vector3(100f, 0f, 0f), YawDegrees = 0f };
            FloorRegion floor = Square4m();

            Assert.That(
                floor.CountFootprintCornersInside(frame, new Int3(0, 0, 0), new Int3(1, 1, 1)),
                Is.EqualTo(0), "原点 100m のフレームのセル 0 は床（±2m）の外");
        }

        /// <summary>多セルのブロックは、最小コーナーと <c>cell + size</c> の両方の隅を見る。</summary>
        [Test]
        public void CountFootprintCornersInside_UsesFarCornerOfMultiCellBlock()
        {
            FloorRegion floor = Square4m();

            // セル (0,0,0) から 3 セル = 1.5m。±2m の床に収まる。
            Assert.That(floor.CountFootprintCornersInside(
                GridFrame.Default, new Int3(0, 0, 0), new Int3(3, 1, 3)), Is.EqualTo(4));

            // セル (2,0,2) から 3 セル = 1.0m..2.5m。Z/X の + 側がはみ出す。
            Assert.That(floor.CountFootprintCornersInside(
                GridFrame.Default, new Int3(2, 0, 2), new Int3(3, 1, 3)), Is.EqualTo(1),
                "最小コーナーの隅だけが内側（他は外）");
        }

        [Test]
        public void CountFootprintCornersInside_InvalidFloor_ReturnsZero()
        {
            FloorRegion floor = FloorRegion.Create(0f, new[] { new Vector2(0f, 0f), new Vector2(1f, 0f) });

            Assert.That(floor.CountFootprintCornersInside(
                GridFrame.Default, Int3.Zero, new Int3(1, 1, 1)), Is.EqualTo(0));
        }

        /// <summary>凹ポリゴンでも偶奇規則で正しく判定する（L 字）。</summary>
        [Test]
        public void ContainsXZ_ConcavePolygon_UsesParityRule()
        {
            // L 字: (0,0)-(3,0)-(3,1)-(1,1)-(1,3)-(0,3)
            FloorRegion floor = FloorRegion.Create(0f, new[]
            {
                new Vector2(0f, 0f), new Vector2(3f, 0f), new Vector2(3f, 1f),
                new Vector2(1f, 1f), new Vector2(1f, 3f), new Vector2(0f, 3f)
            });

            Assert.That(floor.ContainsXZ(new Vector2(0.5f, 0.5f)), Is.True, "L の左下");
            Assert.That(floor.ContainsXZ(new Vector2(2.5f, 0.5f)), Is.True, "L の右脚");
            Assert.That(floor.ContainsXZ(new Vector2(0.5f, 2.5f)), Is.True, "L の上腕");
            Assert.That(floor.ContainsXZ(new Vector2(2.5f, 2.5f)), Is.False, "L の切り欠き");
        }

        /// <summary>輪郭の向き（時計回り / 反時計回り）に依存しない。</summary>
        [Test]
        public void ContainsXZ_IsIndependentOfWinding()
        {
            var clockwise = FloorRegion.Create(0f, new[]
            {
                new Vector2(-2f, -2f), new Vector2(-2f, 2f),
                new Vector2(2f, 2f), new Vector2(2f, -2f)
            });

            Assert.That(clockwise.ContainsXZ(Vector2.zero), Is.True);
            Assert.That(clockwise.ContainsXZ(new Vector2(3f, 0f)), Is.False);
        }
    }
}
