namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using UnityEngine;

    /// <summary>
    /// <see cref="GridFrame.Origin"/>.y が「検出した床の高さ」であることの固定。
    /// 設計 02 §1.4 / §7 の D27・D28・D22、設計 03 §7 の I47。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ新しいクラスを作るか:</b> 不具合「ブロックを置ける床面が実際の床より下で、
    /// 最初のブロックが沈む」（<c>findings.md</c> §30）の原因は
    /// <b><see cref="GridFrame"/> が y を 0 と決め打ちしていたこと</b>。修正の入口は
    /// <see cref="GridFrame.AtFeetOnFloor"/> なので、その契約を 1 か所に固める。
    /// </para>
    /// <para>
    /// <b><see cref="GridFrame.AtFeet"/> の契約も同じクラスで固定する（D28）。</b>
    /// 「y を捨てる側」を誤って書き換えると、本番の <c>AtFeetOnFloor</c> との区別が消え、
    /// どちらが現実の床か読めなくなる。2 か所（<c>GridSnapperTests</c> と ここ）で
    /// 落ちるようにして、片方の削除で気づけるようにする。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Grid")]
    public sealed class GridFrameHeightTests
    {
        /// <summary>
        /// D27: <c>AtFeetOnFloor</c> は床の高さをそのまま <c>Origin.y</c> に入れる。
        /// </summary>
        /// <remarks>
        /// <b>負の床高は異常ではない。</b>MRUK の床アンカーは tracking space の原点に対して
        /// 数十 cm 上にも下にもずれる（実機で確認済み）。ここでは下にずれる例も通す。
        /// </remarks>
        [Test]
        public void AtFeetOnFloor_UsesFloorHeight()
        {
            GridFrame frame = GridFrame.AtFeetOnFloor(new Vector3(1.2f, 1.47f, -0.7f), -0.18f);

            Assert.AreEqual(1.2f, frame.Origin.x, 1e-5f, "X は頭の位置");
            Assert.AreEqual(-0.18f, frame.Origin.y, 1e-5f, "Y は検出した床の高さ（0 に落とさない）");
            Assert.AreEqual(-0.7f, frame.Origin.z, 1e-5f, "Z は頭の位置");
            Assert.AreEqual(0f, frame.YawDegrees, 1e-5f, "AtFeetOnFloor の既定は yaw 0");
        }

        /// <summary>
        /// D27: XZ は頭の位置、Y は <b>床の高さ</b>（<c>head.y</c> は使わない）。
        /// </summary>
        /// <remarks>
        /// <b>取り違えの検出力:</b> 頭の高さ（1.47m）を使う実装だと <c>Origin.y == 1.47</c> になって落ちる。
        /// 原点は「立っている床の点」であって「目の高さ」ではない。
        /// </remarks>
        [Test]
        public void AtFeetOnFloor_KeepsXZFromHead()
        {
            GridFrame frame = GridFrame.AtFeetOnFloor(new Vector3(2.5f, 1.7f, 3.25f), 1.2f);

            Assert.AreEqual(2.5f, frame.Origin.x, 1e-6f);
            Assert.AreEqual(3.25f, frame.Origin.z, 1e-6f);
            Assert.AreEqual(1.2f, frame.Origin.y, 1e-6f, "頭の高さ 1.7m ではなく床の高さ 1.2m");

            // セル (0,0,0) の最小コーナーは原点そのもの。ここが現実の床に来ることが修正の本体。
            Assert.AreEqual(1.2f, frame.CellMinToWorld(Int3.Zero).y, 1e-6f,
                "最初のブロックの底面は y = 1.2m（現実の床）");
        }

        /// <summary>
        /// D27 / I47: 非有限値は 0 に落とす（例外を投げない）。
        /// </summary>
        /// <remarks>
        /// <b>なぜ 0 か:</b> <c>NaN</c> を <c>Origin.y</c> に入れると座標変換がすべて NaN になり、
        /// <b>ブロックが 1 個も描画されない</b>（<c>findings.md</c> §22 と同種の障害）。
        /// 0 は「tracking space の床」= 修正前と同じ安全側の値。
        /// </remarks>
        [Test]
        public void AtFeetOnFloor_NaN_FallsBackToZero()
        {
            foreach (float broken in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                GridFrame frame = default;
                Assert.DoesNotThrow(
                    () => frame = GridFrame.AtFeetOnFloor(new Vector3(0.4f, 1.6f, -0.3f), broken),
                    $"床の高さ {broken} で例外を投げない");

                Assert.AreEqual(0f, frame.Origin.y, 1e-6f, $"床の高さ {broken} は 0 に落ちる");
                Assert.AreEqual(0.4f, frame.Origin.x, 1e-6f, "X は壊れていないので残る");
                Assert.AreEqual(-0.3f, frame.Origin.z, 1e-6f, "Z も残る");
            }
        }

        /// <summary>
        /// D28: 既存 <see cref="GridFrame.AtFeet"/> は <c>y = 0</c> のまま（契約を変えない）。
        /// </summary>
        /// <remarks>
        /// <c>AtFeet</c> は「tracking space の床（<c>FloorLevel</c> の y=0）」を返す関数として正しい。
        /// <b>本番が使う関数を分けた</b>のであって、こちらを直す必要は無い。
        /// </remarks>
        [Test]
        public void AtFeet_StillDropsY()
        {
            GridFrame frame = GridFrame.AtFeet(new Vector3(1.2f, 1.65f, -0.7f), 0f);

            Assert.AreEqual(1.2f, frame.Origin.x, 1e-5f);
            Assert.AreEqual(0f, frame.Origin.y, 1e-5f, "AtFeet は tracking space の床（y=0）");
            Assert.AreEqual(-0.7f, frame.Origin.z, 1e-5f);

            // 2 つの入口が別物であることを型ではなく値で示す（同じ頭の位置から作る）。
            var head = new Vector3(1.2f, 1.65f, -0.7f);
            Assert.AreNotEqual(
                GridFrame.AtFeet(head).Origin.y,
                GridFrame.AtFeetOnFloor(head, 0.35f).Origin.y,
                "AtFeet と AtFeetOnFloor は y の扱いが違う");
        }

        /// <summary>D22 / §1.4 (c): <see cref="GridFrame.Default"/> は原点 (0,0,0) のまま（変えない）。</summary>
        /// <remarks>
        /// <see cref="GridFrame.Default"/> は「まだ何も検出していないときの抽象的な基準」であり、
        /// 現実の床とは無関係。20 ファイル以上のテストがこれを参照しているので動かさない。
        /// </remarks>
        [Test]
        public void Default_IsZeroHeight()
        {
            Assert.AreEqual(Vector3.zero, GridFrame.Default.Origin, "Default は原点 (0,0,0)");
            Assert.AreEqual(0f, GridFrame.Default.YawDegrees, 1e-6f);
            Assert.AreEqual(0f, GridFrame.Default.Origin.y, 1e-6f, "Default の高さは 0 のまま");
        }
    }
}
