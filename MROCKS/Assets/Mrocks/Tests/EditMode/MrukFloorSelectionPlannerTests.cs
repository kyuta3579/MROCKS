namespace Mrocks.Tests.EditMode
{
    using System.Collections.Generic;
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.Platform;
    using Mrocks.Platform.Quest.Floor;

    /// <summary>
    /// <see cref="MrukFloorSelectionPlanner"/> の判定順。設計 01 §5.8.3 / §5.8.4、設計 04 T20-5。
    /// </summary>
    /// <remarks>
    /// <b>MRUK を組み立てない。</b>判定順は純ロジックへ切り出してあるので、
    /// 「MRUK が無い / 未初期化 / 部屋が無い / 床が 2 点 / 複数床のうち足元を含むもの」を
    /// すべて EditMode で固定できる（設計 01 §5.8.4）。
    /// </remarks>
    [TestFixture]
    [Category("Floor")]
    public sealed class MrukFloorSelectionPlannerTests
    {
        private static MrukFloorSelectionPlanner.Candidate Candidate(
            Vector3 anchorPosition, params Vector2[] boundary)
            => new MrukFloorSelectionPlanner.Candidate(anchorPosition, boundary);

        /// <summary>中心 <paramref name="center"/> の ±<paramref name="half"/> の正方形。</summary>
        private static Vector2[] Square(Vector2 center, float half = 2f) => new[]
        {
            new Vector2(center.x - half, center.y - half),
            new Vector2(center.x + half, center.y - half),
            new Vector2(center.x + half, center.y + half),
            new Vector2(center.x - half, center.y + half)
        };

        // ------------------------------------------------------------------
        // 手順 0〜2: MRUK の状態
        // ------------------------------------------------------------------

        /// <summary>手順 0: MRUK が居ない → <see cref="FloorSurfaceStatus.Unavailable"/>（Fallback ではない）。</summary>
        [Test]
        public void Decide_MrukMissing_IsUnavailable()
        {
            var input = new MrukFloorSelectionPlanner.Input(
                mrukPresent: false,
                mrukInitialized: false,
                roomPresent: false,
                floors: new List<MrukFloorSelectionPlanner.Candidate>(),
                feetXZ: Vector2.zero);

            MrukFloorSelectionPlanner.Result result = MrukFloorSelectionPlanner.Decide(input);

            Assert.That(result.Status, Is.EqualTo(FloorSurfaceStatus.Unavailable),
                "「非対応」と「未検出」は文言が違う");
            Assert.That(result.SelectedIndex, Is.EqualTo(-1));
            Assert.That(result.Reason, Is.Not.Empty);
        }

        [Test]
        public void Decide_MrukNotInitialized_IsFallback()
        {
            var input = new MrukFloorSelectionPlanner.Input(
                mrukPresent: true,
                mrukInitialized: false,
                roomPresent: false,
                floors: null,
                feetXZ: Vector2.zero);

            MrukFloorSelectionPlanner.Result result = MrukFloorSelectionPlanner.Decide(input);

            Assert.That(result.Status, Is.EqualTo(FloorSurfaceStatus.Fallback));
            Assert.That(result.Reason, Does.Contain("未初期化"));
        }

        [Test]
        public void Decide_NoRoom_IsFallback()
        {
            var input = new MrukFloorSelectionPlanner.Input(
                mrukPresent: true,
                mrukInitialized: true,
                roomPresent: false,
                floors: null,
                feetXZ: Vector2.zero);

            MrukFloorSelectionPlanner.Result result = MrukFloorSelectionPlanner.Decide(input);

            Assert.That(result.Status, Is.EqualTo(FloorSurfaceStatus.Fallback));
            Assert.That(result.Reason, Does.Contain("部屋"));
        }

        // ------------------------------------------------------------------
        // 手順 3: 床の選択
        // ------------------------------------------------------------------

        [Test]
        public void Decide_NoFloors_IsFallback()
        {
            var input = new MrukFloorSelectionPlanner.Input(
                mrukPresent: true,
                mrukInitialized: true,
                roomPresent: true,
                floors: new List<MrukFloorSelectionPlanner.Candidate>(),
                feetXZ: Vector2.zero);

            MrukFloorSelectionPlanner.Result result = MrukFloorSelectionPlanner.Decide(input);

            Assert.That(result.Status, Is.EqualTo(FloorSurfaceStatus.Fallback));
            Assert.That(result.Reason, Does.Contain("床アンカー"));
        }

        [Test]
        public void Decide_NullFloors_DoesNotThrow()
        {
            var input = new MrukFloorSelectionPlanner.Input(
                mrukPresent: true,
                mrukInitialized: true,
                roomPresent: true,
                floors: null,
                feetXZ: Vector2.zero);

            MrukFloorSelectionPlanner.Result result = default;
            Assert.DoesNotThrow(() => result = MrukFloorSelectionPlanner.Decide(input));

            Assert.That(result.Status, Is.EqualTo(FloorSurfaceStatus.Fallback));
        }

        /// <summary>手順 4: 輪郭が 2 点なら Fallback。</summary>
        [Test]
        public void Decide_BoundaryWithTwoPoints_IsFallback()
        {
            var floors = new List<MrukFloorSelectionPlanner.Candidate>
            {
                Candidate(Vector3.zero, new Vector2(-1f, 0f), new Vector2(1f, 0f))
            };

            var input = new MrukFloorSelectionPlanner.Input(
                mrukPresent: true,
                mrukInitialized: true,
                roomPresent: true,
                floors: floors,
                feetXZ: Vector2.zero);

            MrukFloorSelectionPlanner.Result result = MrukFloorSelectionPlanner.Decide(input);

            Assert.That(result.Status, Is.EqualTo(FloorSurfaceStatus.Fallback));
            Assert.That(result.Reason, Does.Contain("3 点未満"));
        }

        /// <summary>手順 5: 正常なら <see cref="FloorSurfaceStatus.Detected"/> で添字を返す。</summary>
        [Test]
        public void Decide_ValidSingleFloor_IsDetected()
        {
            var floors = new List<MrukFloorSelectionPlanner.Candidate>
            {
                Candidate(Vector3.zero, Square(Vector2.zero))
            };

            var input = new MrukFloorSelectionPlanner.Input(
                mrukPresent: true,
                mrukInitialized: true,
                roomPresent: true,
                floors: floors,
                feetXZ: Vector2.zero);

            MrukFloorSelectionPlanner.Result result = MrukFloorSelectionPlanner.Decide(input);

            Assert.That(result.Status, Is.EqualTo(FloorSurfaceStatus.Detected));
            Assert.That(result.SelectedIndex, Is.EqualTo(0));
            Assert.That(result.Reason, Is.Empty, "Detected の理由は空文字");
        }

        // ------------------------------------------------------------------
        // 優先 1: 足元を含む床
        // ------------------------------------------------------------------

        /// <summary>
        /// 複数床のうち<b>足元を含むもの</b>を選ぶ（設計 01 §5.8.3 の優先 1）。
        /// 近いほう（優先 2）ではないことを固定するため、遠い床が足元を含む配置にする。
        /// </summary>
        [Test]
        public void Decide_PrefersFloorContainingFeet_OverNearest()
        {
            var floors = new List<MrukFloorSelectionPlanner.Candidate>
            {
                // 0: 足元のすぐ近く（アンカー中心距離 0.5m）だが輪郭は足元を含まない。
                Candidate(new Vector3(0.5f, 0f, 0f), Square(new Vector2(0.5f, 0f), half: 0.2f)),
                // 1: アンカー中心は遠い（10m）が輪郭は足元を含む。
                Candidate(new Vector3(10f, 0f, 0f), Square(new Vector2(10f, 0f), half: 20f))
            };

            var input = new MrukFloorSelectionPlanner.Input(
                mrukPresent: true,
                mrukInitialized: true,
                roomPresent: true,
                floors: floors,
                feetXZ: Vector2.zero);

            MrukFloorSelectionPlanner.Result result = MrukFloorSelectionPlanner.Decide(input);

            Assert.That(result.SelectedIndex, Is.EqualTo(1), "足元を含む床を優先する");
        }

        /// <summary>複数の床が足元を含むなら<b>最初に見つかったもの</b>（MRUK の列挙順を尊重）。</summary>
        [Test]
        public void Decide_MultipleFloorsContainingFeet_PicksFirst()
        {
            var floors = new List<MrukFloorSelectionPlanner.Candidate>
            {
                Candidate(new Vector3(0f, 0f, 3f), Square(Vector2.zero, half: 10f)),
                Candidate(new Vector3(0f, 0f, -3f), Square(Vector2.zero, half: 10f))
            };

            var input = new MrukFloorSelectionPlanner.Input(
                mrukPresent: true,
                mrukInitialized: true,
                roomPresent: true,
                floors: floors,
                feetXZ: Vector2.zero);

            Assert.That(MrukFloorSelectionPlanner.Decide(input).SelectedIndex, Is.EqualTo(0));
        }

        // ------------------------------------------------------------------
        // 優先 2: 足元に最も近い床
        // ------------------------------------------------------------------

        [Test]
        public void Decide_NoFloorContainsFeet_PicksNearestAnchor()
        {
            var floors = new List<MrukFloorSelectionPlanner.Candidate>
            {
                // 0: アンカー中心 (10, 0)。足元 (0,0) から 10m。
                Candidate(new Vector3(10f, 0f, 0f), Square(new Vector2(10f, 0f), half: 0.5f)),
                // 1: アンカー中心 (0, 5)。足元から 5m。こちらが近い。
                Candidate(new Vector3(0f, 0f, 5f), Square(new Vector2(0f, 5f), half: 0.5f)),
                // 2: アンカー中心 (20, 0)。足元から 20m。
                Candidate(new Vector3(20f, 0f, 0f), Square(new Vector2(20f, 0f), half: 0.5f))
            };

            var input = new MrukFloorSelectionPlanner.Input(
                mrukPresent: true,
                mrukInitialized: true,
                roomPresent: true,
                floors: floors,
                feetXZ: Vector2.zero);

            Assert.That(MrukFloorSelectionPlanner.Decide(input).SelectedIndex, Is.EqualTo(1));
        }

        /// <summary>高さ（y）は距離に含めない（XZ 距離）。</summary>
        [Test]
        public void Decide_NearestUsesXZDistanceIgnoringHeight()
        {
            var floors = new List<MrukFloorSelectionPlanner.Candidate>
            {
                // 0: 水平距離 10m だが高さ 0。
                Candidate(new Vector3(10f, 0f, 0f), Square(new Vector2(10f, 0f), half: 0.5f)),
                // 1: 水平距離 1m だが高さ -50m。
                Candidate(new Vector3(1f, -50f, 0f), Square(new Vector2(1f, 0f), half: 0.5f))
            };

            var input = new MrukFloorSelectionPlanner.Input(
                mrukPresent: true,
                mrukInitialized: true,
                roomPresent: true,
                floors: floors,
                feetXZ: Vector2.zero);

            Assert.That(MrukFloorSelectionPlanner.Decide(input).SelectedIndex, Is.EqualTo(1),
                "XZ 距離で選ぶ（高さは見ない）");
        }

        /// <summary>同距離なら先の候補を選ぶ（<c>&lt;</c> 比較で決定的）。</summary>
        [Test]
        public void Decide_EqualDistance_PicksEarlierCandidate()
        {
            var floors = new List<MrukFloorSelectionPlanner.Candidate>
            {
                Candidate(new Vector3(3f, 0f, 0f), Square(new Vector2(3f, 0f), half: 0.5f)),
                Candidate(new Vector3(-3f, 0f, 0f), Square(new Vector2(-3f, 0f), half: 0.5f))
            };

            var input = new MrukFloorSelectionPlanner.Input(
                mrukPresent: true,
                mrukInitialized: true,
                roomPresent: true,
                floors: floors,
                feetXZ: Vector2.zero);

            Assert.That(MrukFloorSelectionPlanner.Decide(input).SelectedIndex, Is.EqualTo(0));
        }

        // ------------------------------------------------------------------
        // 優先 1 の判定は境界を内側として扱う（FloorRegion と同じ規則）
        // ------------------------------------------------------------------

        [Test]
        public void Decide_FeetExactlyOnFloorBoundary_SelectsThatFloor()
        {
            var floors = new List<MrukFloorSelectionPlanner.Candidate>
            {
                // 足元 (0,0) はこの床の頂点。
                Candidate(new Vector3(5f, 0f, 5f), Square(new Vector2(2f, 2f), half: 2f)),
                Candidate(new Vector3(50f, 0f, 50f), Square(new Vector2(50f, 50f), half: 2f))
            };

            var input = new MrukFloorSelectionPlanner.Input(
                mrukPresent: true,
                mrukInitialized: true,
                roomPresent: true,
                floors: floors,
                feetXZ: Vector2.zero);

            Assert.That(MrukFloorSelectionPlanner.Decide(input).SelectedIndex, Is.EqualTo(0),
                "境界上は内側（設計 02 §2.4.4）");
        }

        // ------------------------------------------------------------------
        // 候補の中に無効なものがあっても落ちない
        // ------------------------------------------------------------------

        [Test]
        public void Decide_SkipsInvalidCandidates_WithoutThrowing()
        {
            var floors = new List<MrukFloorSelectionPlanner.Candidate>
            {
                Candidate(Vector3.zero, new Vector2(0f, 0f), new Vector2(1f, 0f)), // 2 点
                Candidate(new Vector3(1f, 0f, 0f), Square(Vector2.zero))
            };

            var input = new MrukFloorSelectionPlanner.Input(
                mrukPresent: true,
                mrukInitialized: true,
                roomPresent: true,
                floors: floors,
                feetXZ: Vector2.zero);

            MrukFloorSelectionPlanner.Result result = default;
            Assert.DoesNotThrow(() => result = MrukFloorSelectionPlanner.Decide(input));

            Assert.That(result.Status, Is.EqualTo(FloorSurfaceStatus.Detected));
            Assert.That(result.SelectedIndex, Is.EqualTo(1), "無効な候補は飛ばす");
        }

        [Test]
        public void SelectFloor_NullBoundaryCandidate_IsSkipped()
        {
            var floors = new List<MrukFloorSelectionPlanner.Candidate>
            {
                new MrukFloorSelectionPlanner.Candidate(Vector3.zero, null),
                Candidate(Vector3.zero, Square(Vector2.zero))
            };

            Assert.That(MrukFloorSelectionPlanner.SelectFloor(floors, Vector2.zero), Is.EqualTo(1));
        }

        [Test]
        public void SelectFloor_EmptyOrNull_ReturnsMinusOne()
        {
            Assert.That(MrukFloorSelectionPlanner.SelectFloor(null, Vector2.zero), Is.EqualTo(-1));
            Assert.That(
                MrukFloorSelectionPlanner.SelectFloor(
                    new List<MrukFloorSelectionPlanner.Candidate>(), Vector2.zero),
                Is.EqualTo(-1));
        }
    }
}
