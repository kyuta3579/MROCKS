namespace Mrocks.Tests.EditMode
{
    using System.Collections.Generic;
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.App.Localization;
    using Mrocks.App.UI;
    using Mrocks.App.World;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using Mrocks.Platform;

    /// <summary>
    /// <see cref="FloorSurfaceService"/> の配信と、<see cref="FloorStatusLabel"/> の文言。
    /// 設計 03 §1.6.4 / 不変条件 I44 / I45。T21-4 / T21-5。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜフェイクの provider を使うか:</b> 本物（<c>MrukFloorSurfaceProvider</c>）は
    /// <c>MRUK.Instance</c>（実シーン依存）を読む。配信の契約は provider 非依存なので、
    /// 状態を明示的に作れる <see cref="FakeFloorSurfaceProvider"/> で固定する
    /// （<see cref="FloorSurfaceProviderContractTests"/> と同じ流儀）。
    /// </para>
    /// <para>
    /// <b><c>Awake</c> は EditMode で走らない。</b>そこで検証対象は
    /// <c>SetProvider</c> / <c>RefreshNow</c> / <c>ApplyForTest</c>（公開 API と
    /// <c>internal</c> の注入口）に限る。MonoBehaviour のライフサイクルに依存する部分は
    /// PlayMode のスモーク（<c>FloorProvider_SmokeTests</c>）が担う。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("World")]
    public sealed class FloorSurfaceServiceTests
    {
        private GameObject _root;
        private FloorSurfaceService _sut;
        private FakeFloorSurfaceProvider _provider;

        // 記録した通知。
        private readonly List<string> _notifications = new List<string>();
        private readonly List<FloorRegion> _floors = new List<FloorRegion>();

        [SetUp]
        public void SetUp()
        {
            // 端末言語で結果が変わらないよう英語へ固定する（設計 05 §9.2）。
            UiStrings.Language = UiLanguage.En;

            _root = new GameObject("FloorSurfaceServiceTest");
            _sut = _root.AddComponent<FloorSurfaceService>();
            _provider = new FakeFloorSurfaceProvider();

            _notifications.Clear();
            _floors.Clear();

            _sut.NotifyRequested += message => _notifications.Add(message);
            _sut.FloorChanged += floor => _floors.Add(floor);
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
            UiStrings.Language = UiLanguage.En;
        }

        // ------------------------------------------------------------------
        // 配信
        // ------------------------------------------------------------------

        /// <summary><b>provider の <c>Changed</c> が床とともに配信される</b>（<c>FloorChanged</c> が 1 回）。</summary>
        [Test]
        public void ProviderChange_IsDeliveredAsFloor()
        {
            _sut.SetProvider(_provider, null);

            var floor = Square(-5f, -5f, 5f, 5f);
            _provider.SimulateDetected(floor);

            Assert.AreEqual(1, _sut.ReceivedCount, "スナップショットを 1 件受け取った");
            Assert.AreEqual(FloorSurfaceStatus.Detected, _sut.Status);
            Assert.IsNotNull(_sut.Floor);
            Assert.IsTrue(_sut.Floor.IsValid);

            Assert.AreEqual(4, _sut.Floor.BoundaryXZ.Count);
            Assert.AreEqual(-5f, _sut.Floor.BoundsXZ.xMin, 1e-4f);

            Assert.That(_notifications, Is.Empty, "検出済みはトーストを出さない");
        }

        /// <summary>
        /// <b>同じ床を二度配信しない</b>（provider の指紋で弾かれる。I41 / I45）。
        /// </summary>
        /// <remarks>
        /// ここが壊れると、原点再設定のたびにグリッドのメッシュ再構築が走る。
        /// </remarks>
        [Test]
        public void SameFloorTwice_IsDeliveredOnce()
        {
            _sut.SetProvider(_provider, null);

            var floor = Square(-5f, -5f, 5f, 5f);
            _provider.SimulateDetected(floor);
            _provider.SimulateDetected(floor);
            _provider.SimulateDetected(floor);

            Assert.AreEqual(1, _sut.ReceivedCount, "1 回だけ配信する");
            Assert.AreEqual(1, _floors.Count);
        }

        /// <summary><b>床の形が変われば配信し直す</b>（作り直しの判定に使う）。</summary>
        [Test]
        public void DifferentFloor_IsDeliveredAgain()
        {
            _sut.SetProvider(_provider, null);

            _provider.SimulateDetected(Square(-5f, -5f, 5f, 5f));
            _provider.SimulateDetected(Square(-4f, -4f, 4f, 4f));

            Assert.AreEqual(2, _sut.ReceivedCount);
            Assert.AreEqual(2, _floors.Count);
            Assert.AreEqual(-4f, _sut.Floor.BoundsXZ.xMin, 1e-4f, "最新の床が入る");
        }

        /// <summary>
        /// <b>provider が契約（I44）に反して無効な床を返したら、フォールバックへ差し替える。</b>
        /// </summary>
        /// <remarks>
        /// 「検出済み」と名乗ったまま無効な床を配ると、配置可否（Phase 20）が全拒否になる。
        /// 受け取る側の番人が service の責務（設計 01 §5.8.2 の表）。
        /// </remarks>
        [Test]
        public void InvalidFloor_IsReplacedByFallback()
        {
            _sut.SetProvider(_provider, null);

            // 3 点未満 = 無効な床を「Detected」として流し込む。
            var invalid = new FloorSurfaceSnapshot(
                FloorRegion.Create(0f, new List<Vector2> { Vector2.zero, Vector2.one }),
                FloorSurfaceStatus.Detected);

            _sut.ApplyForTest(invalid);

            Assert.IsNotNull(_sut.Floor);
            Assert.IsTrue(_sut.Floor.IsValid, "公開する床は常に有効（I44）");
            Assert.AreEqual(FloorSurfaceStatus.Fallback, _sut.Status, "無効なら Fallback と名乗る");
            Assert.AreEqual(
                FloorRegion.FallbackHalfSizeMeters * 2f,
                _sut.Floor.BoundsXZ.width,
                1e-3f,
                "足下 ±10m へ差し替わる");
        }

        // ------------------------------------------------------------------
        // I45: トーストは状態が変わったときだけ
        // ------------------------------------------------------------------

        /// <summary>
        /// <b><c>Fallback</c> は状態が変わったときだけトーストする</b>（毎回出すと連発する。I45）。
        /// </summary>
        /// <remarks>
        /// <b>先に検出済みを 1 回流す理由:</b>フェイクの初期状態は Fallback なので、そのまま Fallback を
        /// 流しても<b>指紋が変わらず発火しない</b>（provider の契約どおり）。「検出済み → 未検出」の
        /// 変化を作ってから、未検出が繰り返されても 1 回しか出ないことを見る。
        /// </remarks>
        [Test]
        public void Fallback_NotifiesOnlyOnce()
        {
            _sut.SetProvider(_provider, null);

            _provider.SimulateDetected(Square(-5f, -5f, 5f, 5f));
            Assert.That(_notifications, Is.Empty, "検出済みは出さない");

            _provider.SimulateFallback(Vector3.zero, "部屋が無い（1）");
            _provider.SimulateFallback(Vector3.zero, "部屋が無い（2）");

            Assert.AreEqual(1, _notifications.Count, "Fallback の文言は 1 回だけ");
            Assert.AreEqual(FloorStatusLabel.FallbackText, _notifications[0]);
            Assert.AreEqual(1, _sut.NotifiedCount);
        }

        /// <summary><b><c>Unavailable</c> は <c>Fallback</c> と文言だけ違う</b>（経路は同じ）。</summary>
        [Test]
        public void Unavailable_UsesDifferentWording()
        {
            _sut.SetProvider(_provider, null);

            _sut.ApplyForTest(FloorSurfaceSnapshot.Fallback(Vector3.zero, "MRUK が居ない"));
            Assert.AreEqual(1, _notifications.Count);
            Assert.AreEqual(FloorStatusLabel.FallbackText, _notifications[0]);

            // Unavailable はフォールバック床を使うが、状態は「非対応」（文言だけ違う）。
            var unavailable = new FloorSurfaceSnapshot(
                FloorRegion.Fallback(Vector3.zero), FloorSurfaceStatus.Unavailable, "非対応");

            _sut.ApplyForTest(unavailable);

            Assert.AreEqual(2, _notifications.Count, "Fallback → Unavailable は状態が変わったので 2 回");
            Assert.AreEqual(FloorStatusLabel.UnavailableText, _notifications[1]);

            // 同じ Unavailable を繰り返しても増えない。
            _sut.ApplyForTest(unavailable);
            Assert.AreEqual(2, _notifications.Count);
        }

        /// <summary>
        /// <b><c>Fallback</c> → <c>Detected</c> の復帰で「検出しました」を 1 回だけ出す。</b>
        /// </summary>
        /// <remarks>
        /// グリッドの形が急に変わるので、理由の説明は 1 回だけ価値がある。
        /// </remarks>
        [Test]
        public void DetectedAfterFallback_NotifiesRecovery()
        {
            _sut.SetProvider(_provider, null);

            // 先に「未検出」を 1 回配信する（フェイクの初期値も Fallback だが、provider は
            // 指紋が同じなので発火しない。ここでは配信経路を明示的に作る）。
            _sut.ApplyForTest(FloorSurfaceSnapshot.Fallback(Vector3.zero, "未検出"));

            Assert.AreEqual(1, _notifications.Count);
            Assert.AreEqual(FloorStatusLabel.FallbackText, _notifications[0]);
            Assert.AreEqual(FloorSurfaceStatus.Fallback, _sut.Status);

            _provider.SimulateDetected(Square(-5f, -5f, 5f, 5f));

            Assert.AreEqual(2, _notifications.Count);
            Assert.AreEqual(FloorStatusLabel.DetectedText, _notifications[1]);
            Assert.AreEqual(FloorSurfaceStatus.Detected, _sut.Status);

            // 検出済みが続く限り増えない。
            _provider.SimulateDetected(Square(-4f, -4f, 4f, 4f));
            Assert.AreEqual(2, _notifications.Count, "検出済みの連続では出さない");
        }

        /// <summary><b>最初から <c>Detected</c> ならトーストを出さない</b>（待っていない）。</summary>
        [Test]
        public void DetectedWithoutPreviousFallback_DoesNotNotify()
        {
            _sut.SetProvider(_provider, null);

            _provider.SimulateDetected(Square(-5f, -5f, 5f, 5f));

            Assert.That(_notifications, Is.Empty);
            Assert.AreEqual(0, _sut.NotifiedCount);
            Assert.AreEqual(FloorSurfaceStatus.Detected, _sut.Status);
        }

        // ------------------------------------------------------------------
        // provider 未設定でも動く
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>provider が未設定でも <see cref="FloorSurfaceService.Floor"/> は必ず有効な床を返す。</b>
        /// </summary>
        /// <remarks>
        /// 床が無くてもアプリは全機能で動く（ユーザー決定 2026-11-30）。
        /// <c>SetProvider(null, ...)</c> は「provider 未設定」を作る最短の経路。
        /// </remarks>
        [Test]
        public void NoProvider_StillHasValidFallbackFloor()
        {
            var service = new GameObject("FloorSurfaceServiceNoProvider").AddComponent<FloorSurfaceService>();

            try
            {
                var notifications = new List<string>();
                service.NotifyRequested += message => notifications.Add(message);

                Assert.DoesNotThrow(() => service.RefreshNow(), "provider 未設定でも例外を投げない");

                Assert.IsNotNull(service.Floor, "床は null にならない");
                Assert.IsTrue(service.Floor.IsValid, "常に有効（I44）");
                Assert.AreEqual(FloorSurfaceStatus.Unavailable, service.Status,
                    "「未検出」ではなく「非対応」と名乗る（provider が居ないため）");
                Assert.AreEqual(
                    FloorRegion.FallbackHalfSizeMeters * 2f,
                    service.Floor.BoundsXZ.width,
                    1e-3f);
            }
            finally
            {
                Object.DestroyImmediate(service.gameObject);
            }
        }

        /// <summary><b><c>SetProvider(null)</c> でも落ちない</b>（provider が消えた場合の経路）。</summary>
        [Test]
        public void SetProviderNull_DoesNotThrow()
        {
            _sut.SetProvider(_provider, null);
            _provider.SimulateDetected(Square(-5f, -5f, 5f, 5f));

            Assert.DoesNotThrow(() => _sut.SetProvider(null, null));
            Assert.IsTrue(_sut.Floor.IsValid, "フォールバック床が入っている");
        }

        /// <summary><b>provider の差し替えで二重購読しない</b>（1 回の変化で 1 回だけ配信）。</summary>
        [Test]
        public void SetProvider_DoesNotDoubleSubscribe()
        {
            var another = new FakeFloorSurfaceProvider();

            _sut.SetProvider(_provider, null);
            _sut.SetProvider(another, null);

            another.SimulateDetected(Square(-3f, -3f, 3f, 3f));

            Assert.AreEqual(1, _floors.Count, "差し替え前の provider を購読し続けない");
        }

        // ------------------------------------------------------------------
        // 文言（T21-5）
        // ------------------------------------------------------------------

        /// <summary><b><c>Detected</c> は空文字</b>（何も出さない）。</summary>
        [Test]
        public void Label_DetectedIsEmpty()
        {
            Assert.AreEqual(
                string.Empty,
                FloorStatusLabel.Describe(FloorSurfaceStatus.Detected, FloorSurfaceStatus.Detected));
        }

        /// <summary><b>フォールバック / 非対応は文言を返し、両者を区別できる。</b></summary>
        /// <remarks>
        /// 日本語の部分一致ではなく <b>ID の一致</b>で固定する（設計 05 §9.3）。
        /// 文言の一部を assert すると、ja / en のどちらかを直すたびにテストが壊れる。
        /// </remarks>
        [Test]
        public void Label_FallbackAndUnavailable_TellTheRange()
        {
            string fallback = FloorStatusLabel.FallbackText;
            string unavailable = FloorStatusLabel.UnavailableText;

            Assert.AreEqual(UiStrings.Get(UiStringId.Floor_Fallback), fallback);
            Assert.AreEqual(UiStrings.Get(UiStringId.Floor_Unavailable), unavailable);

            Assert.IsFalse(string.IsNullOrEmpty(fallback), "床が未検出の案内が空");
            Assert.IsFalse(string.IsNullOrEmpty(unavailable), "検出不可の案内が空");
            Assert.AreNotEqual(fallback, unavailable,
                "「待てば検出できる」と「この端末では無理」を同じ文言にしない");
        }

        /// <summary><b>復帰だけ「検出しました」</b>を返す（<c>Detected</c> → <c>Detected</c> は空）。</summary>
        [Test]
        public void Label_DetectedAfterFallback_IsRecovery()
        {
            Assert.AreEqual(
                FloorStatusLabel.DetectedText,
                FloorStatusLabel.Describe(FloorSurfaceStatus.Detected, FloorSurfaceStatus.Fallback));

            Assert.AreEqual(
                FloorStatusLabel.DetectedText,
                FloorStatusLabel.Describe(FloorSurfaceStatus.Detected, FloorSurfaceStatus.Unavailable));
        }

        /// <summary><b>文言の数値が定数と一致する</b>（仕様値を文言へ写して食い違わせない）。</summary>
        /// <remarks>
        /// <para>
        /// フォールバック床の半径は <see cref="FloorRegion.FallbackHalfSizeMeters"/> が正典。
        /// 文言だけ別の数字を書くと、範囲を変えたときに UI が嘘をつく。
        /// </para>
        /// <para>
        /// <b>言語非依存にする（設計 05 §9.3）。</b>「±10m」という表記は言語ごとに変わる
        /// （en は <c>±10 m</c> と空白が入る）ので、<b>数値の芯だけ</b>を両言語で確認する。
        /// </para>
        /// </remarks>
        [Test]
        public void Label_RangeMatchesFallbackConstant()
        {
            string radius = FloorRegion.FallbackHalfSizeMeters.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

            foreach (UiStringId id in new[] { UiStringId.Floor_Fallback, UiStringId.Floor_Unavailable })
            {
                StringAssert.Contains(
                    radius,
                    UiStrings.Get(UiLanguage.Ja, id),
                    $"ja の {id} に範囲の数値が無い");
                StringAssert.Contains(
                    radius,
                    UiStrings.Get(UiLanguage.En, id),
                    $"en の {id} に範囲の数値が無い");
            }
        }

        // ------------------------------------------------------------------
        // 補助
        // ------------------------------------------------------------------

        // ------------------------------------------------------------------
        // I46 / D32: 床が配信されても GridFrame は動かない
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>D32 / I46: 床の高さが配信されても <see cref="GridFrame"/>.Origin は書き換わらない。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>なぜこれが不変条件か:</b> 床は <c>RoomUpdatedEvent</c> で<b>セッション中に何度でも</b>
        /// 再検出される。配信のたびに <c>GridFrame</c> を書き換えると
        /// <b>ワールド全体が勝手に上下する</b>（＝ブロックが現実からずれる）。
        /// <c>wants.md</c> は「原点は明示操作（新規作成 / 原点再設定）で動く」ものと読める。
        /// </para>
        /// <para>
        /// <b><c>GridFrame.Origin</c> を書いてよいのは 3 か所だけ:</b>
        /// ① <c>AppRoot.CreateNewWorld</c> ② <c>GridRebase.RebaseWorld</c> ③ 読込の復元。
        /// <c>FloorSurfaceService</c> / <c>IFloorSurfaceProvider</c> / <c>WorldRenderer</c> は書かない。
        /// </para>
        /// <para>
        /// <b>ここでは <c>WorldRenderer.Frame</c> を観測する。</b>描画層が採用している原点が
        /// 動かないことが、利用者から見た「ブロックが動かない」に直結する。
        /// </para>
        /// </remarks>
        [Test]
        public void DetectedFloorHeight_DoesNotMutateFrame()
        {
            var rendererRoot = new GameObject("WorldRendererForFrameTest");
            try
            {
                var renderer = rendererRoot.AddComponent<WorldRenderer>();
                var world = new WorldData
                {
                    Id = "w-test",
                    DisplayName = "Test",
                    Frame = new GridFrame { Origin = new Vector3(0.4f, 0f, -0.7f), YawDegrees = 0f }
                };

                renderer.Render(world);
                Assert.AreEqual(0f, renderer.Frame.Origin.y, 1e-6f, "前提: 原点の高さは 0");

                _sut.SetProvider(_provider, null);

                // 0.8m の高さの床を配信する（食い違い 0.8m ≫ HeightEpsilonMeters = 1mm）。
                _provider.SimulateDetected(Square(0.8f, -5f, -5f, 5f, 5f));

                Assert.AreEqual(FloorSurfaceStatus.Detected, _sut.Status, "前提: 床は検出済み");
                Assert.AreEqual(0.8f, _sut.Floor.HeightMeters, 1e-4f, "前提: 検出した床の高さは 0.8m");

                Assert.AreEqual(0f, renderer.Frame.Origin.y, 1e-6f,
                    "D32: 床の高さが届いても GridFrame.Origin.y は書き換わらない");
                Assert.AreEqual(0.4f, renderer.Frame.Origin.x, 1e-6f);
                Assert.AreEqual(-0.7f, renderer.Frame.Origin.z, 1e-6f);
                Assert.AreEqual(0f, world.Frame.Origin.y, 1e-6f, "ワールド側の原点も動かない");
            }
            finally
            {
                Object.DestroyImmediate(rendererRoot);
            }
        }

        private static FloorRegion Square(float minX, float minZ, float maxX, float maxZ)
            => FloorRegion.Create(0f, new List<Vector2>
            {
                new Vector2(minX, minZ),
                new Vector2(maxX, minZ),
                new Vector2(maxX, maxZ),
                new Vector2(minX, maxZ)
            });

        /// <summary>高さを指定した正方形の床（Phase 23 で追加）。</summary>
        private static FloorRegion Square(float heightMeters, float minX, float minZ, float maxX, float maxZ)
            => FloorRegion.Create(heightMeters, new List<Vector2>
            {
                new Vector2(minX, minZ),
                new Vector2(maxX, minZ),
                new Vector2(maxX, maxZ),
                new Vector2(minX, maxZ)
            });
    }
}
