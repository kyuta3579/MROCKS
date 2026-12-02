namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;
    using UnityEngine;

    /// <summary>
    /// レイのヒット点 → セルのスナップ。設計 02 §2.2 と §5.6 の例 1・例 2。
    /// </summary>
    [TestFixture]
    [Category("Grid")]
    public sealed class GridSnapperTests
    {
        private static readonly GridFrame DefaultFrame = GridFrame.Default;

        /// <summary>§5.6 例 1: hit (1.26, 0.44, -0.72) → cell (2, 0, -2)。</summary>
        [Test]
        public void Snap_Example1()
        {
            var cell = GridSnapper.SnapMinCell(DefaultFrame, new Vector3(1.26f, 0.44f, -0.72f));
            Assert.AreEqual(new Int3(2, 0, -2), cell, "例 1 の期待値");

            // 付随する期待値: size (2,1,1) の最小コーナーと中心。
            var min = DefaultFrame.CellMinToWorld(cell);
            Assert.AreEqual(1.0f, min.x, 1e-5f, "最小コーナー X");
            Assert.AreEqual(0.0f, min.y, 1e-5f, "最小コーナー Y");
            Assert.AreEqual(-1.0f, min.z, 1e-5f, "最小コーナー Z");

            var center = DefaultFrame.CellCenterToWorld(cell, new Int3(2, 1, 1));
            Assert.AreEqual(1.5f, center.x, 1e-5f, "中心 X");
            Assert.AreEqual(0.25f, center.y, 1e-5f, "中心 Y");
            Assert.AreEqual(-0.75f, center.z, 1e-5f, "中心 Z");
        }

        /// <summary>§5.6 例 2: 床下を指したらクランプする。</summary>
        [Test]
        public void Snap_ClampsBelowFloor()
        {
            var cell = GridSnapper.SnapMinCell(DefaultFrame, new Vector3(0.30f, -0.20f, 0.10f), clampToFloor: true);
            Assert.AreEqual(new Int3(0, 0, 0), cell, "例 2: 床に接する");
        }

        /// <summary>§5.6 例 2 の別分岐: クランプしなければ床下に埋まる。</summary>
        [Test]
        public void Snap_DoesNotClampBelowFloor_WhenDisabled()
        {
            var cell = GridSnapper.SnapMinCell(DefaultFrame, new Vector3(0.30f, -0.20f, 0.10f), clampToFloor: false);
            Assert.AreEqual(new Int3(0, -1, 0), cell, "クランプ無効なら Y=-1");
        }

        /// <summary>負値は 0 方向ではなく負の無限大方向へ丸める（<c>(int)</c> キャストの禁止）。</summary>
        [Test]
        public void Snap_NegativeValues_RoundTowardNegativeInfinity()
        {
            var cell = GridSnapper.SnapMinCell(DefaultFrame, new Vector3(-0.55f, 0f, 0f), clampToFloor: false);
            Assert.AreEqual(-2, cell.X, "-0.55 / 0.5 = -1.1 → floor = -2（-1 ではない）");
        }

        /// <summary>ちょうどセル境界の点は上のセルに入る。</summary>
        [Test]
        public void Snap_ExactlyOnBoundary()
        {
            var cell = GridSnapper.SnapMinCell(DefaultFrame, new Vector3(0.5f, 0f, 0f));
            Assert.AreEqual(new Int3(1, 0, 0), cell, "0.5m はセル 1 の開始点");
        }

        /// <summary>原点が動けばスナップ結果も動く。</summary>
        [Test]
        public void Snap_WithNonZeroOrigin()
        {
            var frame = new GridFrame { Origin = new Vector3(10f, 0f, 0f), YawDegrees = 0f };
            var cell = GridSnapper.SnapMinCell(frame, new Vector3(10.3f, 0f, 0f));
            Assert.AreEqual(new Int3(0, 0, 0), cell, "原点直上のヒットはセル 0");
        }

        /// <summary>Yaw が回転していればローカル座標へ変換してからスナップする。</summary>
        /// <remarks>
        /// <c>Quaternion.Euler</c> の往復誤差で「ちょうどグリッド線上のヒット」は
        /// <c>-6.6e-08</c> のような負の極小値になる。<see cref="GridSpec.SnapEpsilonCells"/> が
        /// この誤差を吸収し、1 セル手前へ落ちないことを固定する（設計 04 §3.2 の期待値 (2,0,0)）。
        /// </remarks>
        [Test]
        public void Snap_WithYaw90()
        {
            var frame = new GridFrame { Origin = Vector3.zero, YawDegrees = 90f };

            // yaw=90 では world -Z がフレームローカルの +X になる。
            var cell = GridSnapper.SnapMinCell(frame, new Vector3(0f, 0f, -1.1f));
            Assert.AreEqual(new Int3(2, 0, 0), cell, "ローカル X = 1.1 → セル 2。Z は丸め誤差で -1 にならない");
        }

        /// <summary>回転があっても「ちょうどグリッド線上」の点が 1 セル手前へ落ちないこと。</summary>
        [Test]
        public void Snap_OnGridLine_WithRotation_DoesNotFallBackOneCell()
        {
            // 90 度回転でローカル X がちょうど 1.0 (= セル 2 の境界) になるワールド点。
            foreach (float yaw in new[] { 30f, 45f, 90f, 180f, 270f })
            {
                var frame = new GridFrame { Origin = Vector3.zero, YawDegrees = yaw };

                // ローカル (1.0, 0, 0) をワールドへ戻した点 = 境界そのもの。
                var worldOnBoundary = frame.LocalToWorld(new Vector3(1.0f, 0f, 0f));
                var cell = GridSnapper.SnapMinCell(frame, worldOnBoundary);
                Assert.AreEqual(2, cell.X, $"yaw={yaw}: 境界上のヒットはセル 2（floor(1.0)）");
                Assert.AreEqual(0, cell.Z, $"yaw={yaw}: Z は 0");
            }
        }

        /// <summary>X/Z はクランプしない（原点より後ろ・左右にも置ける）。</summary>
        [Test]
        public void Snap_DoesNotClampNegativeXZ()
        {
            var cell = GridSnapper.SnapMinCell(DefaultFrame, new Vector3(-1.2f, 0f, -2.7f));
            Assert.AreEqual(-3, cell.X, "X は負のまま");
            Assert.AreEqual(-6, cell.Z, "Z は負のまま");
        }

        /// <summary>
        /// D29 / I49: <c>clampToFloor</c> の基準は <c>frame.Origin.y</c>（フレームローカル y=0）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>床が上がっている部屋（<c>Origin.y = 0.80m</c>）で床下を指したケース。</b>
        /// ワールド y が 0.80m 未満でも、<b>フレームローカルで 0 未満</b>ならクランプする。
        /// </para>
        /// <para>
        /// <b>なぜこのテストが要るか:</b> 修正前は <c>Origin.y</c> が常に 0 だったので、
        /// 「ワールド y &lt; 0」と「フレームローカル y &lt; 0」が同じ意味だった。
        /// 床が y=0 に無い部屋では別物になる（不具合の再発検出）。
        /// </para>
        /// </remarks>
        [Test]
        public void Snap_WithRaisedFloor_ClampsToFrameZero()
        {
            var frame = new GridFrame { Origin = new Vector3(0f, 0.80f, 0f), YawDegrees = 0f };

            // ワールド y = 0.70m は正の値だが、原点（0.80m）より 10cm 下 = フレームローカルで負。
            Int3 cell = GridSnapper.SnapMinCell(frame, new Vector3(0.10f, 0.70f, 0.10f), clampToFloor: true);
            Assert.AreEqual(0, cell.Y, "フレームローカル 0 にクランプ（ワールド y の符号では判定しない）");

            // クランプ後のセルのワールド最小コーナーは原点の高さ（= 現実の床）。
            Assert.AreEqual(0.80f, frame.CellMinToWorld(cell).y, 1e-5f, "底面は現実の床");
        }

        /// <summary>
        /// D29 / I49: 原点が下がっている部屋（<c>Origin.y = -0.18m</c>）でも同じ規則。
        /// </summary>
        /// <remarks>
        /// <b>ワールド y だけを見る実装だと落ちる。</b>ワールド y が -0.20m でも
        /// 原点 (-0.18m) より上なので、フレームローカルでは正（= クランプ不要）…ではなく
        /// -0.02m なので負 → クランプ 0。<b>ワールド y の符号で判定すると
        /// 「床より上なのにクランプする / 下なのにクランプしない」が起きる。</b>
        /// </remarks>
        [Test]
        public void Snap_BelowRaisedFloor_IsClampedToZero()
        {
            var frame = new GridFrame { Origin = new Vector3(0f, -0.18f, 0f), YawDegrees = 0f };

            // ワールド y = -0.20m は原点 (-0.18m) より 2cm 下 = フレームローカル -0.02m。
            Int3 cell = GridSnapper.SnapMinCell(frame, new Vector3(0.10f, -0.20f, 0.10f), clampToFloor: true);
            Assert.AreEqual(0, cell.Y, "フレームローカルで負なのでクランプ");

            // クランプしなければフレームローカル -0.02m → floor(-0.04) = -1。
            Int3 unclamped = GridSnapper.SnapMinCell(frame, new Vector3(0.10f, -0.20f, 0.10f), clampToFloor: false);
            Assert.AreEqual(-1, unclamped.Y, "clampToFloor を切れば原点より下に入る（クランプが効いている証拠）");
        }

        /// <summary><see cref="GridSnapper.CellFromLocal"/> は floor セマンティクス。</summary>
        [Test]
        public void CellFromLocal_UsesFloor()
        {
            Assert.AreEqual(0, GridSnapper.CellFromLocal(0.49f));
            Assert.AreEqual(1, GridSnapper.CellFromLocal(0.5f));
            Assert.AreEqual(-1, GridSnapper.CellFromLocal(-0.01f));
            Assert.AreEqual(-1, GridSnapper.CellFromLocal(-0.5f));
            Assert.AreEqual(-2, GridSnapper.CellFromLocal(-0.51f));
        }

        /// <summary>ワールド ↔ ローカルの往復。</summary>
        [Test]
        public void Frame_WorldLocal_RoundTrips()
        {
            var frame = new GridFrame { Origin = new Vector3(1.5f, 0f, -2.0f), YawDegrees = 37f };
            var world = new Vector3(3.1f, 1.2f, 0.4f);

            var roundTrip = frame.LocalToWorld(frame.WorldToLocal(world));
            Assert.AreEqual(world.x, roundTrip.x, 1e-4f);
            Assert.AreEqual(world.y, roundTrip.y, 1e-4f);
            Assert.AreEqual(world.z, roundTrip.z, 1e-4f);
        }

        /// <summary>原点は頭の XZ を床 (y=0) へ落とす。</summary>
        [Test]
        public void Frame_AtFeet_DropsY()
        {
            var frame = GridFrame.AtFeet(new Vector3(1.2f, 1.65f, -0.7f));
            Assert.AreEqual(1.2f, frame.Origin.x, 1e-5f);
            Assert.AreEqual(0f, frame.Origin.y, 1e-5f, "床は y=0 固定");
            Assert.AreEqual(-0.7f, frame.Origin.z, 1e-5f);
            Assert.AreEqual(0f, frame.YawDegrees, 1e-5f, "AtFeet の既定は yaw 0");
        }
    }
}
