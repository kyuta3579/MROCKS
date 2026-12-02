namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.Core.Grid;
    using Mrocks.Platform.Quest.Floor;

    /// <summary>
    /// <see cref="MrukFloorGeometryMapper"/> の変換規則。設計 01 §5.8.3 / §5.8.4、設計 04 T20-4。
    /// </summary>
    /// <remarks>
    /// <b>MRUK を組み立てない。</b><paramref name="MrukFloorGeometryMapper.ToFloorRegion"/> は
    /// <see cref="Transform"/> と <see cref="Vector2"/> 配列しか受け取らないので、
    /// <c>MRUKRoom</c> / <c>MRUKAnchor</c> を作らずに変換規則を固定できる（設計 01 §5.8.4）。
    /// </remarks>
    [TestFixture]
    [Category("Floor")]
    public sealed class MrukFloorGeometryMapperTests
    {
        private GameObject _anchorObject;

        [TearDown]
        public void TearDown()
        {
            if (_anchorObject != null) Object.DestroyImmediate(_anchorObject);
            _anchorObject = null;
        }

        /// <summary>アンカー用の <see cref="Transform"/> を 1 つ作る（テスト間で共有しない）。</summary>
        private Transform CreateAnchor(Vector3 position, Quaternion rotation, Vector3? scale = null)
        {
            _anchorObject = new GameObject("FloorAnchor");
            _anchorObject.transform.SetPositionAndRotation(position, rotation);
            _anchorObject.transform.localScale = scale ?? Vector3.one;
            return _anchorObject.transform;
        }

        /// <summary>±1m の正方形（アンカーローカル XY 平面）。</summary>
        private static Vector2[] UnitSquare() => new[]
        {
            new Vector2(-1f, -1f),
            new Vector2(1f, -1f),
            new Vector2(1f, 1f),
            new Vector2(-1f, 1f)
        };

        // ------------------------------------------------------------------
        // 恒等変換
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>恒等変換では XY 平面が XZ 平面に寝ない。</b>ローカル <c>(x, y, 0)</c> は
        /// ワールド <c>(x, y, 0)</c> に写るので、XZ へ落とすと Z が常に 0 になり線に潰れる。
        /// これは変換式（<c>TransformPoint</c>）の当然の帰結であり、
        /// 「床アンカーは水平面を向く回転を持つ」という前提を裏付ける。
        /// </summary>
        [Test]
        public void ToFloorRegion_IdentityTransform_FollowsTransformPointExactly()
        {
            Transform anchor = CreateAnchor(new Vector3(10f, 0.5f, -3f), Quaternion.identity);

            FloorRegion floor = MrukFloorGeometryMapper.ToFloorRegion(anchor, UnitSquare());

            Assert.That(floor.IsValid, Is.True);

            // ローカル (-1, -1, 0) → ワールド (9, -0.5, -3) → XZ (9, -3)
            Assert.AreEqual(9f, floor.BoundaryXZ[0].x, 1e-4f);
            Assert.AreEqual(-3f, floor.BoundaryXZ[0].y, 1e-4f);

            // ローカル (1, 1, 0) → ワールド (11, 1.5, -3) → XZ (11, -3)
            Assert.AreEqual(11f, floor.BoundaryXZ[2].x, 1e-4f);
            Assert.AreEqual(-3f, floor.BoundaryXZ[2].y, 1e-4f);

            Assert.AreEqual(0f, floor.BoundsXZ.height, 1e-4f,
                "XZ へ落とすと Z が潰れる（水平面ではない回転）");
        }

        /// <summary>
        /// 実際の床アンカー（水平面 = X 軸まわりに倒した回転）では 2m × 2m の床になる。
        /// </summary>
        [Test]
        public void ToFloorRegion_HorizontalFloorAnchor_MapsLocalXYOntoWorldXZ()
        {
            // 床アンカーの典型的な向き（ローカル XY 平面を水平にする）。
            Transform anchor = CreateAnchor(
                new Vector3(10f, 0.5f, -3f), Quaternion.Euler(90f, 0f, 0f));

            FloorRegion floor = MrukFloorGeometryMapper.ToFloorRegion(anchor, UnitSquare());

            // Euler(90,0,0) はローカル (x, y, 0) をワールド (x, 0, y) へ写す。
            // ローカル (-1, -1, 0) → ワールド (9, 0.5, -4) → XZ (9, -4)
            Assert.AreEqual(9f, floor.BoundaryXZ[0].x, 1e-4f);
            Assert.AreEqual(-4f, floor.BoundaryXZ[0].y, 1e-4f);

            Assert.AreEqual(11f, floor.BoundaryXZ[2].x, 1e-4f);
            Assert.AreEqual(-2f, floor.BoundaryXZ[2].y, 1e-4f);

            Assert.AreEqual(2f, floor.BoundsXZ.width, 1e-4f);
            Assert.AreEqual(2f, floor.BoundsXZ.height, 1e-4f);
        }

        /// <summary>高さは<b>アンカーのワールド y</b>（<c>transform.position.y</c>）。</summary>
        [Test]
        public void ToFloorRegion_UsesAnchorWorldYAsHeight()
        {
            Transform anchor = CreateAnchor(new Vector3(0f, 1.25f, 0f), Quaternion.identity);

            FloorRegion floor = MrukFloorGeometryMapper.ToFloorRegion(anchor, UnitSquare());

            Assert.AreEqual(1.25f, floor.HeightMeters, 1e-5f);
        }

        // ------------------------------------------------------------------
        // 回転
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>X 軸まわり 90 度</b>（床アンカーが水平面を向く典型）。ローカル XY 平面が
        /// ワールド XZ 平面へ寝る。
        /// </summary>
        [Test]
        public void ToFloorRegion_RotatedNinetyDegreesAboutX_LaysPlaneOntoWorldXZ()
        {
            Transform anchor = CreateAnchor(
                new Vector3(0f, 0f, 0f), Quaternion.Euler(90f, 0f, 0f));

            // ローカル (±1, ±1, 0) → ワールド (±1, 0, ∓1)
            FloorRegion floor = MrukFloorGeometryMapper.ToFloorRegion(anchor, UnitSquare());

            Assert.That(floor.IsValid, Is.True);
            Assert.AreEqual(2f, floor.BoundsXZ.width, 1e-4f, "X 方向は 2m");
            Assert.AreEqual(2f, floor.BoundsXZ.height, 1e-4f, "Z 方向は 2m");
            Assert.AreEqual(0f, floor.BoundsXZ.center.x, 1e-4f);
            Assert.AreEqual(0f, floor.BoundsXZ.center.y, 1e-4f);
        }

        /// <summary>Y 軸（yaw）まわり 90 度: ワールド XZ で軸が入れ替わる。</summary>
        /// <remarks>
        /// 床アンカーの向き（<c>Euler(90,0,0)</c>）に yaw 90 を掛け、<b>水平を保ったまま</b>
        /// 平面を回す。<c>yaw * pitch</c> の順で掛ける（ローカルの平面を寝かせてから、
        /// ワールド Y で回す）。
        /// </remarks>
        [Test]
        public void ToFloorRegion_RotatedNinetyDegreesAboutY_SwapsAxes()
        {
            Transform anchor = CreateAnchor(
                Vector3.zero, Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(90f, 0f, 0f));

            // 横長の長方形（ローカル X が長い = 4m）。
            var local = new[]
            {
                new Vector2(-2f, -1f),
                new Vector2(2f, -1f),
                new Vector2(2f, 1f),
                new Vector2(-2f, 1f)
            };

            FloorRegion floor = MrukFloorGeometryMapper.ToFloorRegion(anchor, local);

            Assert.AreEqual(2f, floor.BoundsXZ.width, 1e-4f, "yaw 90 で長辺が Z へ回る");
            Assert.AreEqual(4f, floor.BoundsXZ.height, 1e-4f);
        }

        /// <summary>回転 + 並進の合成。</summary>
        [Test]
        public void ToFloorRegion_WithRotationAndTranslation()
        {
            Transform anchor = CreateAnchor(
                new Vector3(5f, 0f, 5f), Quaternion.Euler(90f, 0f, 0f));

            FloorRegion floor = MrukFloorGeometryMapper.ToFloorRegion(anchor, UnitSquare());

            Assert.AreEqual(5f, floor.BoundsXZ.center.x, 1e-4f);
            Assert.AreEqual(5f, floor.BoundsXZ.center.y, 1e-4f);
            Assert.AreEqual(2f, floor.BoundsXZ.width, 1e-4f);
            Assert.AreEqual(2f, floor.BoundsXZ.height, 1e-4f);
        }

        // ------------------------------------------------------------------
        // スケール
        // ------------------------------------------------------------------

        /// <summary>
        /// <see cref="Transform.TransformPoint(Vector3)"/> はスケールも反映する。
        /// <c>PlaneBoundary2D</c> が「メートル」で来るならスケールは 1 だが、
        /// 変換式を写すときにスケールを落とさないことを固定する。
        /// </summary>
        [Test]
        public void ToFloorRegion_AppliesAnchorScale()
        {
            Transform anchor = CreateAnchor(
                Vector3.zero, Quaternion.Euler(90f, 0f, 0f), new Vector3(2f, 2f, 1f));

            FloorRegion floor = MrukFloorGeometryMapper.ToFloorRegion(anchor, UnitSquare());

            Assert.AreEqual(4f, floor.BoundsXZ.width, 1e-4f, "±1m × scale 2 = ±2m");
            Assert.AreEqual(4f, floor.BoundsXZ.height, 1e-4f);
        }

        // ------------------------------------------------------------------
        // 異常系: 例外を投げない
        // ------------------------------------------------------------------

        [Test]
        public void ToFloorRegion_NullTransform_ReturnsInvalidFloor()
        {
            FloorRegion floor = null;
            Assert.DoesNotThrow(() => floor = MrukFloorGeometryMapper.ToFloorRegion(null, UnitSquare()));

            Assert.That(floor, Is.Not.Null);
            Assert.That(floor.IsValid, Is.False);
        }

        [Test]
        public void ToFloorRegion_NullBoundary_ReturnsInvalidFloor()
        {
            Transform anchor = CreateAnchor(Vector3.zero, Quaternion.identity);

            FloorRegion floor = null;
            Assert.DoesNotThrow(() => floor = MrukFloorGeometryMapper.ToFloorRegion(anchor, null));

            Assert.That(floor, Is.Not.Null);
            Assert.That(floor.IsValid, Is.False);
        }

        [Test]
        public void ToFloorRegion_TwoPoints_ReturnsInvalidFloor()
        {
            Transform anchor = CreateAnchor(Vector3.zero, Quaternion.identity);

            FloorRegion floor = MrukFloorGeometryMapper.ToFloorRegion(
                anchor, new[] { new Vector2(0f, 0f), new Vector2(1f, 0f) });

            Assert.That(floor.IsValid, Is.False);
        }

        [Test]
        public void ToFloorRegion_NonFiniteLocalPoint_IsDropped()
        {
            Transform anchor = CreateAnchor(Vector3.zero, Quaternion.identity);

            FloorRegion floor = MrukFloorGeometryMapper.ToFloorRegion(anchor, new[]
            {
                new Vector2(-1f, -1f),
                new Vector2(float.NaN, -1f),
                new Vector2(1f, -1f),
                new Vector2(1f, 1f),
                new Vector2(-1f, 1f)
            });

            Assert.That(floor.IsValid, Is.True, "残り 4 点で有効");
            Assert.That(floor.BoundaryXZ.Count, Is.EqualTo(4));
        }

        // ------------------------------------------------------------------
        // ToWorldBoundaryXZ（判定順の純ロジックに渡す形）
        // ------------------------------------------------------------------

        [Test]
        public void ToWorldBoundaryXZ_MatchesToFloorRegionBoundary()
        {
            Transform anchor = CreateAnchor(
                new Vector3(2f, 0.3f, -1f), Quaternion.Euler(0f, 30f, 0f));

            Vector2[] boundary = MrukFloorGeometryMapper.ToWorldBoundaryXZ(anchor, UnitSquare());
            FloorRegion floor = MrukFloorGeometryMapper.ToFloorRegion(anchor, UnitSquare());

            Assert.That(boundary.Length, Is.EqualTo(floor.BoundaryXZ.Count));
            for (int i = 0; i < boundary.Length; i++)
            {
                Assert.AreEqual(floor.BoundaryXZ[i].x, boundary[i].x, 1e-5f, $"点 {i} の X");
                Assert.AreEqual(floor.BoundaryXZ[i].y, boundary[i].y, 1e-5f, $"点 {i} の Z");
            }
        }

        [Test]
        public void ToWorldBoundaryXZ_NullInputs_ReturnEmpty()
        {
            Transform anchor = CreateAnchor(Vector3.zero, Quaternion.identity);

            Assert.That(MrukFloorGeometryMapper.ToWorldBoundaryXZ(null, UnitSquare()).Length,
                Is.EqualTo(0));
            Assert.That(MrukFloorGeometryMapper.ToWorldBoundaryXZ(anchor, null).Length,
                Is.EqualTo(0));
        }
    }
}
