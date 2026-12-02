namespace Mrocks.Tests.PlayMode
{
    using System.Collections;
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.SceneManagement;
    using UnityEngine.TestTools;
    using Mrocks.Core.Grid;
    using Mrocks.Platform;
    using Mrocks.Platform.Quest.Floor;
    using Meta.XR.MRUtilityKit;

    /// <summary>
    /// <see cref="MrukFloorSurfaceProvider"/>（Quest 実装）のスモーク。設計 04 T20-6 / §3.2.1。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>ここで判定順をテストしない理由:</b>判定順は <c>MRUK.Instance</c>（実シーン依存）を読むので、
    /// EditMode では固定できない。判定順は <c>MrukFloorSelectionPlannerTests</c>（純ロジック）で
    /// 固定済み（設計 01 §5.8.4）。ここでは <b>「実シーンで壊れていないこと」</b>だけを見る。
    /// </para>
    /// <para>
    /// <b><c>LogAssert</c> を切る理由:</b> <c>SceneSmokeTests</c> と同じ。Simulator は depth を供給せず、
    /// SDK がエラーを出す（設計 W5 の正常系）。ここで見るのは
    /// <b><c>MrukFloorSurfaceProvider</c> 由来の例外が 0 件</b>であること。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Smoke")]
    public sealed class FloorProvider_SmokeTests
    {
        private const string SceneName = "SampleScene";
        private const int WarmupFrames = 25;

        private MrukFloorSurfaceProvider _provider;
        private MRUK _mruk;
        private string _exceptionFromProvider;

        [UnitySetUp]
        public IEnumerator LoadSceneAndFindProvider()
        {
            LogAssert.ignoreFailingMessages = true;

            Scene current = SceneManager.GetActiveScene();
            if (current.name != SceneName || !current.isLoaded)
            {
                SceneManager.LoadScene(SceneName, LoadSceneMode.Single);
            }

            for (int i = 0; i < WarmupFrames; i++) yield return null;

            _provider = Object.FindAnyObjectByType<MrukFloorSurfaceProvider>(FindObjectsInactive.Include);
            _mruk = MRUK.Instance;
            _exceptionFromProvider = null;
        }

        [TearDown]
        public void TearDown()
        {
            LogAssert.ignoreFailingMessages = false;
            _exceptionFromProvider = null;
        }

        /// <summary>
        /// <b>MRUK がシーンに居る</b>（T20-8）。<c>MRUK.prefab</c> がシーンに無いと
        /// <c>MRUK.Instance</c> が null になり、床検出は <c>Unavailable</c> に落ちる。
        /// </summary>
        [UnityTest]
        public IEnumerator Mruk_IsInstantiatedInScene()
        {
            for (int i = 0; i < 5; i++) yield return null;

            Assert.That(_mruk, Is.Not.Null,
                "SampleScene に MRUK.prefab がインスタンス化されていません（設計 01 §6 / T20-8）");
        }

        /// <summary>
        /// <b><c>MRUK.EnableWorldLock</c> が実行時に <c>false</c> になっている</b>（設計 01 §5.8.5）。
        /// </summary>
        /// <remarks>
        /// <b><c>MRUK.prefab</c> のアセットは <c>true</c> のまま</b>（読み取り専用パッケージ配下）。
        /// provider が <c>Start</c> 以降に実行時代入する。これが効いていないと
        /// <c>TrackingSpace</c> が毎フレーム書き換えられ、<see cref="GridFrame.Origin"/> がずれる。
        /// </remarks>
        [UnityTest]
        public IEnumerator Mruk_EnableWorldLock_IsDisabledAtRuntime()
        {
            for (int i = 0; i < 10; i++) yield return null;

            Assert.That(_mruk, Is.Not.Null, "前提: MRUK が居る");
            Assert.That(_mruk.EnableWorldLock, Is.False,
                "provider が World Locking を止めていません（設計 01 §5.8.5）");
            Assert.That(_mruk.IsWorldLockActive, Is.False);
        }

        /// <summary>
        /// <b>provider が解決でき、契約（例外を投げない / <c>Current</c> は非 null）を満たす。</b>
        /// </summary>
        [UnityTest]
        public IEnumerator Provider_IsPresentAndContractHolds()
        {
            for (int i = 0; i < 10; i++) yield return null;

            Assert.That(_provider, Is.Not.Null,
                "シーンに MrukFloorSurfaceProvider がありません（設計 01 §6 の Support 配下）");

            Assert.DoesNotThrow(() => _provider.Refresh(), "Refresh は例外を投げない");

            FloorSurfaceSnapshot snapshot = _provider.Current;
            Assert.That(snapshot.Region, Is.Not.Null, "Current は null を返さない（I44）");
            Assert.That(snapshot.Region.IsValid, Is.True, "公開する床は常に有効（I44）");

            // MRUK が居れば IsSupported は true（MRUK.IsSupported は SDK 209 に存在しない）。
            Assert.That(_provider.IsSupported, Is.EqualTo(_mruk != null),
                "IsSupported は MRUK.Instance != null で決まる（設計 01 §5.8.3）");
        }

        /// <summary>
        /// <b><c>FloorSurfaceStatus</c> と床の形が矛盾しない</b>（設計 03 §7 の I44 / I33）。
        /// </summary>
        [UnityTest]
        public IEnumerator Provider_FallbackRegion_IsTwentyMetersSquare()
        {
            for (int i = 0; i < 10; i++) yield return null;

            FloorSurfaceSnapshot snapshot = _provider.Current;

            if (snapshot.Status == FloorSurfaceStatus.Detected) yield break;

            // Fallback / Unavailable はどちらも足下 ±10m の正方形。
            Assert.AreEqual(20f, snapshot.Region.BoundsXZ.width, 1e-3f,
                $"status={snapshot.Status} の床は ±10m の正方形（I33）");
            Assert.AreEqual(20f, snapshot.Region.BoundsXZ.height, 1e-3f);
            Assert.AreEqual(0f, snapshot.Region.HeightMeters, 1e-3f, "フォールバックの高さは 0");
        }

        /// <summary>
        /// <b>provider のログに例外が混ざらない。</b>
        /// </summary>
        /// <remarks>
        /// <c>MRUK</c> 自体は Simulator でも Prefab データソースに落ちる（<c>DataSource: 2</c>）が、
        /// その成否に関わらず provider は落ちてはいけない。
        /// </remarks>
        [UnityTest]
        public IEnumerator Provider_DoesNotThrow_DuringRepeatedRefresh()
        {
            for (int i = 0; i < 10; i++) yield return null;

            for (int i = 0; i < 5; i++)
            {
                Assert.DoesNotThrow(() => _provider.Refresh(), $"{i} 回目の Refresh で例外");
                yield return null;
            }

            Assert.That(_provider.Current.Region, Is.Not.Null);
        }
    }
}
