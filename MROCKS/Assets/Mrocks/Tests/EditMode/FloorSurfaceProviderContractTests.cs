namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.Core.Grid;
    using Mrocks.Platform;

    /// <summary>
    /// <see cref="IFloorSurfaceProvider"/> の契約。設計 01 §5.8.2 / 設計 03 §7 の I44 / I45、
    /// 設計 04 T20-3。
    /// </summary>
    /// <remarks>
    /// <b>Quest 実装を直接テストしない理由:</b> <c>MrukFloorSurfaceProvider</c> の判定順は
    /// <c>MRUK.Instance</c>（実シーン依存）を読む。契約は provider 非依存なのでフェイクに対して固定し、
    /// Quest 実装の判定順は <see cref="MrukFloorSelectionPlannerTests"/>（純ロジック）で固定する
    /// （設計 01 §5.8.4）。Quest 実装そのものは PlayMode のスモークに留める。
    /// </remarks>
    [TestFixture]
    [Category("Floor")]
    public sealed class FloorSurfaceProviderContractTests
    {
        private FakeFloorSurfaceProvider _sut;

        [SetUp]
        public void SetUp()
        {
            _sut = new FakeFloorSurfaceProvider();
        }

        // ------------------------------------------------------------------
        // I44: Current は null を返さない（値型なので型で担保される）
        // ------------------------------------------------------------------

        [Test]
        public void Current_IsNeverNull_BeforeRefresh()
        {
            Assert.That(_sut.Current.Region, Is.Not.Null, "Current は必ず非 null の Region を持つ");
            Assert.That(_sut.Current.Status, Is.EqualTo(FloorSurfaceStatus.Fallback));
        }

        [Test]
        public void Current_IsNeverNull_AfterRefresh()
        {
            _sut.Refresh();

            Assert.That(_sut.Current.Region, Is.Not.Null);
            Assert.That(_sut.Current.Region.IsValid, Is.True, "公開する床は常に有効");
        }

        // ------------------------------------------------------------------
        // I44: Detected 以外は足下フォールバック（±10m）
        // ------------------------------------------------------------------

        [Test]
        public void Fallback_RegionIsTwentyMetersSquare()
        {
            var feet = new Vector3(2f, 1.7f, -3f);
            _sut.SimulateFallback(feet);

            Assert.That(_sut.Current.Status, Is.EqualTo(FloorSurfaceStatus.Fallback));
            Assert.AreEqual(20f, _sut.Current.Region.BoundsXZ.width, 1e-4f);
            Assert.AreEqual(20f, _sut.Current.Region.BoundsXZ.height, 1e-4f);
            Assert.AreEqual(0f, _sut.Current.Region.HeightMeters, 1e-5f);
            Assert.AreEqual(2f, _sut.Current.Region.BoundsXZ.center.x, 1e-4f, "中心は足下の X");
            Assert.AreEqual(-3f, _sut.Current.Region.BoundsXZ.center.y, 1e-4f, "中心は足下の Z");
        }

        [Test]
        public void Detected_RegionIsTheGivenFloor()
        {
            FloorRegion region = FloorRegion.Create(0.1f, new[]
            {
                new Vector2(0f, 0f), new Vector2(4f, 0f), new Vector2(4f, 3f), new Vector2(0f, 3f)
            });

            _sut.SimulateDetected(region);

            Assert.That(_sut.Current.Status, Is.EqualTo(FloorSurfaceStatus.Detected));
            Assert.That(_sut.Current.Region, Is.SameAs(region));
        }

        // ------------------------------------------------------------------
        // I45 / I41: Changed は「変わったときだけ」発火
        // ------------------------------------------------------------------

        [Test]
        public void Changed_FiresOnce_OnFallbackToDetected()
        {
            FloorRegion region = FloorRegion.Create(0f, new[]
            {
                new Vector2(-1f, -1f), new Vector2(1f, -1f), new Vector2(1f, 1f), new Vector2(-1f, 1f)
            });

            _sut.SimulateDetected(region);

            Assert.That(_sut.ChangedCount, Is.EqualTo(1));
            Assert.That(_sut.LastChanged.Status, Is.EqualTo(FloorSurfaceStatus.Detected));
        }

        [Test]
        public void Changed_DoesNotFire_WhenSnapshotIsIdentical()
        {
            Vector3 feet = Vector3.zero;
            _sut.SimulateFallback(feet);
            int afterFirst = _sut.ChangedCount;

            _sut.SimulateFallback(feet);
            _sut.SimulateFallback(feet);

            Assert.That(_sut.ChangedCount, Is.EqualTo(afterFirst),
                "同じ床なら発火しない（毎フレームのメッシュ再構築を避ける）");
        }

        [Test]
        public void Changed_FiresAgain_WhenFloorShapeChanges()
        {
            _sut.SimulateDetected(FloorRegion.Create(0f, new[]
            {
                new Vector2(0f, 0f), new Vector2(2f, 0f), new Vector2(2f, 2f), new Vector2(0f, 2f)
            }));
            int afterFirst = _sut.ChangedCount;

            _sut.SimulateDetected(FloorRegion.Create(0f, new[]
            {
                new Vector2(0f, 0f), new Vector2(4f, 0f), new Vector2(4f, 4f), new Vector2(0f, 4f)
            }));

            Assert.That(_sut.ChangedCount, Is.EqualTo(afterFirst + 1));
        }

        [Test]
        public void Changed_FiresAgain_WhenHeightChanges()
        {
            var boundary = new[]
            {
                new Vector2(0f, 0f), new Vector2(2f, 0f), new Vector2(2f, 2f), new Vector2(0f, 2f)
            };

            _sut.SimulateDetected(FloorRegion.Create(0f, boundary));
            int afterFirst = _sut.ChangedCount;

            _sut.SimulateDetected(FloorRegion.Create(0.5f, boundary));

            Assert.That(_sut.ChangedCount, Is.EqualTo(afterFirst + 1),
                "高さも指紋に含む");
        }

        // ------------------------------------------------------------------
        // Fingerprint
        // ------------------------------------------------------------------

        [Test]
        public void Fingerprint_IsStableForSameContent()
        {
            var boundary = new[]
            {
                new Vector2(0f, 0f), new Vector2(2f, 0f), new Vector2(2f, 2f), new Vector2(0f, 2f)
            };

            var a = new FloorSurfaceSnapshot(FloorRegion.Create(0f, boundary), FloorSurfaceStatus.Detected);
            var b = new FloorSurfaceSnapshot(FloorRegion.Create(0f, boundary), FloorSurfaceStatus.Detected);

            Assert.That(a.Fingerprint, Is.EqualTo(b.Fingerprint),
                "別インスタンスでも内容が同じなら同じ指紋");
        }

        [Test]
        public void Fingerprint_DiffersByStatus()
        {
            FloorRegion region = FloorRegion.Create(0f, new[]
            {
                new Vector2(0f, 0f), new Vector2(2f, 0f), new Vector2(2f, 2f), new Vector2(0f, 2f)
            });

            var detected = new FloorSurfaceSnapshot(region, FloorSurfaceStatus.Detected);
            var fallback = new FloorSurfaceSnapshot(region, FloorSurfaceStatus.Fallback);

            Assert.That(detected.Fingerprint, Is.Not.EqualTo(fallback.Fingerprint),
                "状態も指紋に混ぜる（トーストの文言が変わる）");
        }

        [Test]
        public void Fingerprint_NullRegion_DoesNotThrow()
        {
            FloorSurfaceSnapshot snapshot = default;
            Assert.DoesNotThrow(() => _ = snapshot.Fingerprint);
            Assert.That(snapshot.Region, Is.Null);
        }

        // ------------------------------------------------------------------
        // Reason
        // ------------------------------------------------------------------

        [Test]
        public void Reason_NullBecomesEmpty()
        {
            var snapshot = new FloorSurfaceSnapshot(FloorRegion.Fallback(Vector3.zero),
                FloorSurfaceStatus.Fallback, null);

            Assert.That(snapshot.Reason, Is.EqualTo(string.Empty), "null を保持しない");
        }

        [Test]
        public void FallbackFactory_SetsFallbackStatusAndReason()
        {
            FloorSurfaceSnapshot snapshot = FloorSurfaceSnapshot.Fallback(
                new Vector3(1f, 1.6f, 2f), "MRUK が未初期化");

            Assert.That(snapshot.Status, Is.EqualTo(FloorSurfaceStatus.Fallback));
            Assert.That(snapshot.Reason, Is.EqualTo("MRUK が未初期化"));
            Assert.That(snapshot.Region.IsValid, Is.True);
            Assert.AreEqual(1f, snapshot.Region.BoundsXZ.center.x, 1e-4f);
            Assert.AreEqual(2f, snapshot.Region.BoundsXZ.center.y, 1e-4f);
        }
    }
}
