namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;
    using UnityEngine;

    /// <summary>
    /// 原点再設定のセル再量子化。設計 02 §5（§5.6 の例 3–5、§7 の D11–D14）。
    /// </summary>
    [TestFixture]
    [Category("Grid")]
    public sealed class GridRebaseTests
    {
        private static GridFrame FrameAt(float x, float z = 0f)
            => new GridFrame { Origin = new Vector3(x, 0f, z), YawDegrees = 0f };

        /// <summary>
        /// 高さを指定してフレームを作る（Phase 23 で追加）。
        /// </summary>
        /// <remarks>
        /// <b><see cref="FrameAt"/> を変えずに追加する理由:</b> 既存 18 件は「原点の高さは常に 0」を
        /// 前提に書かれている。既存ヘルパに引数を足すと全テストの意味が静かに変わるので、
        /// <b>高さを渡したいテストだけ</b>がこちらを使う。
        /// </remarks>
        private static GridFrame FrameAtY(float x, float y, float z = 0f)
            => new GridFrame { Origin = new Vector3(x, y, z), YawDegrees = 0f };

        /// <summary>§5.6 例 3: delta = (-1,0,0)、ブロック間隔 1.00m 維持、変位は両方 -0.20m。</summary>
        [Test]
        public void Rebase_Example3_UniformDelta()
        {
            var oldFrame = FrameAt(0.00f);
            var newFrame = FrameAt(0.30f);

            var delta = GridRebase.CellDelta(oldFrame.Origin, newFrame.Origin, oldFrame.YawDegrees);
            Assert.AreEqual(new Int3(-1, 0, 0), delta, "例 3: delta は (-1,0,0)");

            var aOld = new Int3(0, 0, 0);
            var bOld = new Int3(2, 0, 0);

            var aNew = GridRebase.RebaseCell(aOld, oldFrame, newFrame);
            var bNew = GridRebase.RebaseCell(bOld, oldFrame, newFrame);

            Assert.AreEqual(new Int3(-1, 0, 0), aNew, "A の新セル");
            Assert.AreEqual(new Int3(1, 0, 0), bNew, "B の新セル");

            float aOldWorld = oldFrame.CellMinToWorld(aOld).x;
            float bOldWorld = oldFrame.CellMinToWorld(bOld).x;
            float aNewWorld = newFrame.CellMinToWorld(aNew).x;
            float bNewWorld = newFrame.CellMinToWorld(bNew).x;

            Assert.AreEqual(0.00f, aOldWorld, 1e-5f);
            Assert.AreEqual(1.00f, bOldWorld, 1e-5f);
            Assert.AreEqual(-0.20f, aNewWorld, 1e-5f, "A の新ワールド位置");
            Assert.AreEqual(0.80f, bNewWorld, 1e-5f, "B の新ワールド位置");

            Assert.AreEqual(-0.20f, aNewWorld - aOldWorld, 1e-5f, "A の変位");
            Assert.AreEqual(-0.20f, bNewWorld - bOldWorld, 1e-5f, "B の変位（A と同じ）");
            Assert.AreEqual(1.00f, bNewWorld - aNewWorld, 1e-5f, "間隔は 1.00m のまま");
        }

        /// <summary>§5.6 例 4: 半セル境界では delta = 0（ただしワールド位置は +0.25 動く）。</summary>
        [Test]
        public void Rebase_Example4_HalfCellBoundary()
        {
            var oldFrame = FrameAt(0.00f);
            var newFrame = FrameAt(0.25f);

            var delta = GridRebase.CellDelta(oldFrame.Origin, newFrame.Origin, oldFrame.YawDegrees);
            Assert.AreEqual(Int3.Zero, delta, "例 4: floor(-0.5 + 0.5) = 0");

            var cellOld = new Int3(3, 0, 0);
            var cellNew = GridRebase.RebaseCell(cellOld, oldFrame, newFrame);
            Assert.AreEqual(cellOld, cellNew, "セルは変わらない");

            float worldOld = oldFrame.CellMinToWorld(cellOld).x;
            float worldNew = newFrame.CellMinToWorld(cellNew).x;
            Assert.AreEqual(1.50f, worldOld, 1e-5f);
            Assert.AreEqual(1.75f, worldNew, 1e-5f, "原点が動いたのでワールド位置は +0.25");
        }

        /// <summary>§5.6 例 5: 垂直方向は変化しない。</summary>
        [Test]
        public void Rebase_Example5_NoVerticalChange()
        {
            var oldFrame = FrameAt(0.00f, 0.00f);
            var newFrame = FrameAt(0.13f, 0.07f);

            var delta = GridRebase.CellDelta(oldFrame.Origin, newFrame.Origin, oldFrame.YawDegrees);
            Assert.AreEqual(Int3.Zero, delta, "例 5: delta は (0,0,0)");

            var cellOld = new Int3(0, 0, 0);
            var cellNew = GridRebase.RebaseCell(cellOld, oldFrame, newFrame);
            Assert.AreEqual(cellOld, cellNew, "セルは不変");

            var worldOld = oldFrame.CellMinToWorld(cellOld);
            var worldNew = newFrame.CellMinToWorld(cellNew);
            Assert.AreEqual(0.13f, worldNew.x - worldOld.x, 1e-5f, "X の変位");
            Assert.AreEqual(0.00f, worldNew.y - worldOld.y, 1e-5f, "Y は不変");
            Assert.AreEqual(0.07f, worldNew.z - worldOld.z, 1e-5f, "Z の変位");
        }

        /// <summary>D11: <c>RebaseCell</c> は全ブロックに同一 delta を返す。</summary>
        [Test]
        public void Rebase_Delta_IsIndependentOfCell()
        {
            var oldFrame = FrameAt(0.00f);
            var newFrame = FrameAt(1.37f);

            var a = new Int3(0, 0, 0);
            var b = new Int3(100, 0, -50);
            var c = new Int3(-7, 3, 12);

            var deltaA = GridRebase.RebaseCell(a, oldFrame, newFrame) - a;
            var deltaB = GridRebase.RebaseCell(b, oldFrame, newFrame) - b;
            var deltaC = GridRebase.RebaseCell(c, oldFrame, newFrame) - c;

            Assert.AreEqual(deltaA, deltaB, "D11: cell に依存しない（a/b）");
            Assert.AreEqual(deltaA, deltaC, "D11: cell に依存しない（a/c）");
        }

        /// <summary>D12: <c>RebaseCell</c> 後もブロック間距離は保たれる。</summary>
        [Test]
        public void Rebase_PreservesPairwiseDistance()
        {
            var oldFrame = FrameAt(0.00f, 0.00f);
            var newFrame = FrameAt(0.37f, -0.21f);

            var a = new Int3(0, 0, 0);
            var b = new Int3(4, 2, -3);

            var aNew = GridRebase.RebaseCell(a, oldFrame, newFrame);
            var bNew = GridRebase.RebaseCell(b, oldFrame, newFrame);

            float before = Vector3.Distance(oldFrame.CellMinToWorld(a), oldFrame.CellMinToWorld(b));
            float after = Vector3.Distance(newFrame.CellMinToWorld(aNew), newFrame.CellMinToWorld(bNew));

            Assert.AreEqual(before, after, 1e-4f, "D12: 相対距離は保存される");
        }

        /// <summary>D12（補足）: 全ブロックの変位が同一であること（一様性）。</summary>
        [Test]
        public void Rebase_ShiftIsUniform()
        {
            var oldFrame = FrameAt(0.00f, 0.00f);
            var newFrame = FrameAt(-0.62f, 0.44f);

            Vector3? shift = null;
            foreach (var cell in new[] { new Int3(0, 0, 0), new Int3(3, 1, 5), new Int3(-2, 0, 8) })
            {
                var cellNew = GridRebase.RebaseCell(cell, oldFrame, newFrame);
                var d = newFrame.CellMinToWorld(cellNew) - oldFrame.CellMinToWorld(cell);

                if (shift == null)
                {
                    shift = d;
                }
                else
                {
                    Assert.AreEqual(shift.Value.x, d.x, 1e-5f, "変位 X は一様");
                    Assert.AreEqual(shift.Value.y, d.y, 1e-5f, "変位 Y は一様");
                    Assert.AreEqual(shift.Value.z, d.z, 1e-5f, "変位 Z は一様");
                }

                // 変位は 0.25m/軸 以内（設計 02 §5.4）。
                Assert.LessOrEqual(Mathf.Abs(d.x), 0.25f + 1e-5f, "変位は 0.25m 以内");
                Assert.LessOrEqual(Mathf.Abs(d.z), 0.25f + 1e-5f, "変位は 0.25m 以内");
            }
        }

        /// <summary>D13: 原点再設定で <c>cell.Y</c> は <c>delta.Y</c> だけ変化する（3 軸すべて一様）。</summary>
        /// <remarks>
        /// <para>
        /// <b>Phase 23 で「変化しない」から「<c>delta.Y</c> だけ変化する」に変わった。</b>
        /// 原点の高さが「検出した床」になったので、階段を上って原点を再設定すると Y も動く
        /// （設計 02 §5.6 例 7）。
        /// </para>
        /// <para>
        /// <b>床の高さが同じなら従来どおり不変</b>（<c>[TestCase(0f, 0)]</c>）。
        /// 同じテストで両方を固定しないと、「Y が動く」を理由に
        /// 「Y が勝手に動く」退行を見逃す。
        /// </para>
        /// </remarks>
        /// <param name="newOriginY">新しい原点の高さ（m）。</param>
        /// <param name="expectedDeltaY"><c>Quantize(0 - newOriginY)</c> の期待値（セル）。</param>
        [TestCase(0f, 0)]
        [TestCase(1.5f, -3)]
        public void Rebase_ChangesCellYByDeltaY(float newOriginY, int expectedDeltaY)
        {
            var oldFrame = FrameAt(0.00f, 0.00f);
            var newFrame = FrameAtY(0.9f, newOriginY, -1.3f);

            foreach (var cell in new[] { new Int3(0, 0, 0), new Int3(2, 3, 1), new Int3(-4, 6, -2) })
            {
                var cellNew = GridRebase.RebaseCell(cell, oldFrame, newFrame);
                Assert.AreEqual(cell.Y + expectedDeltaY, cellNew.Y,
                    $"D13: cell {cell} の Y は delta.Y だけ動く（newOriginY={newOriginY}）");
            }
        }

        /// <summary>D14: <c>YawDegrees</c> が異なるフレーム間の <c>RebaseCell</c> は例外。</summary>
        [Test]
        public void Rebase_Throws_WhenYawDiffers()
        {
            var oldFrame = new GridFrame { Origin = Vector3.zero, YawDegrees = 0f };
            var newFrame = new GridFrame { Origin = new Vector3(0.3f, 0f, 0f), YawDegrees = 90f };

            Assert.Throws<System.ArgumentException>(
                () => GridRebase.RebaseCell(Int3.Zero, oldFrame, newFrame),
                "D14: yaw を変える再配置は非対応");
        }

        /// <summary>
        /// 丸めは <c>floor(v + 0.5)</c> であること。<c>Mathf.Round</c>（banker's rounding）なら -2 になる入力で -1 を返す。
        /// </summary>
        [Test]
        public void Rebase_Rounding_IsFloorPlusHalf_NotBankers()
        {
            // d / 0.5 = -1.5 になる入力（d = -0.75m）。
            var oldFrame = FrameAt(0.00f);
            var newFrame = FrameAt(0.75f);

            var delta = GridRebase.CellDelta(oldFrame.Origin, newFrame.Origin, oldFrame.YawDegrees);
            Assert.AreEqual(-1, delta.X, "floor(-1.5 + 0.5) = -1。Mathf.Round(-1.5f) は -2 なので区別できる");

            // 直接の量子化関数でも固定する（-0.75 / 0.5 = -1.5）。
            Assert.AreEqual(-1, GridRebase.Quantize(-0.75f), "Quantize(-0.75) は -1");
            Assert.AreEqual(1, GridRebase.Quantize(0.25f), "Quantize(0.25) は 1（floor(1.0)）");
            Assert.AreEqual(0, GridRebase.Quantize(-0.25f), "Quantize(-0.25) は 0（floor(0.0)）");
        }

        /// <summary><c>Quantize</c> の境界を明示的に固定する（<c>floor(v/0.5 + 0.5)</c>）。</summary>
        [Test]
        public void Rebase_Quantize_Boundaries()
        {
            // floor(v/0.5 + 0.5)
            Assert.AreEqual(0, GridRebase.Quantize(0f));
            Assert.AreEqual(0, GridRebase.Quantize(0.24f));
            Assert.AreEqual(0, GridRebase.Quantize(-0.24f));
            Assert.AreEqual(1, GridRebase.Quantize(0.25f), "0.25/0.5=0.5 → floor(1.0)=1");
            Assert.AreEqual(-1, GridRebase.Quantize(-0.75f));
            Assert.AreEqual(-2, GridRebase.Quantize(-1.25f), "-2.5 → floor(-2.0) = -2");
        }

        /// <summary>
        /// <b>回帰 (FIX-3):</b> ちょうど整数セル境界（= 半セル単位）で float 誤差が下方向に出ても、
        /// <see cref="GridSnapper"/> と同じ結果になる（<c>delta</c> が 1 セルずれない）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <c>delta</c> は全ブロック共通なので、ここで 1 セルずれると<b>ワールド全体が 0.5m ジャンプ</b>する。
        /// <see cref="GridSnapper"/> は <see cref="GridSpec.SnapEpsilonCells"/> で境界を救っているが、
        /// 修正前の <see cref="GridRebase.Quantize"/> には許容値が無く、同じ境界で挙動が食い違っていた。
        /// </para>
        /// <para>
        /// 実測（yaw=90 / 原点を world +Z へ 0.75m 移動）:
        /// ローカル X は <c>0.74999994</c> になり、<c>/0.5 + 0.5</c> は <c>1.99999988</c>。
        /// 許容値なしの <c>floor</c> は <b>1</b>、許容値ありは <b>2</b>（期待値はどちらも「0.75m = 1.5 セル → +∞ で 2」）。
        /// </para>
        /// </remarks>
        [Test]
        public void Rebase_ExactCellBoundary_WithFloatNoise_DoesNotShiftOneCell()
        {
            // 1) yaw=90、原点を world +Z へ 0.75m。ローカル X が 0.74999994 になる実測ケース。
            var deltaYaw90 = GridRebase.CellDelta(
                new Vector3(0.00f, 0f, 0.00f),
                new Vector3(0.00f, 0f, 0.75f),
                90f);
            Assert.AreEqual(new Int3(2, 0, 0), deltaYaw90, "FIX-3: 0.75m = 1.5 セル → +∞ で 2。1 へ落ちない");

            // 2) 同じく yaw=90 で原点を world -X へ 0.75m（-Z 側の誤差 ±4e-08 を踏む）。
            var deltaYaw90Neg = GridRebase.CellDelta(
                new Vector3(0.00f, 0f, 0.00f),
                new Vector3(-0.75f, 0f, 0.00f),
                90f);
            Assert.AreEqual(new Int3(0, 0, 2), deltaYaw90Neg, "FIX-3: 負方向でも 2 へ揃う");

            // 3) 原点の絶対位置に依存しないこと（同じ移動量なら同じ delta）。
            foreach (float baseZ in new[] { 0.25f, 0.5f, 1.25f })
            {
                var delta = GridRebase.CellDelta(
                    new Vector3(0.00f, 0f, baseZ),
                    new Vector3(0.00f, 0f, baseZ + 0.75f),
                    90f);
                Assert.AreEqual(new Int3(2, 0, 0), delta, $"FIX-3: 原点 z={baseZ} でも同じ delta");
            }
        }

        /// <summary>
        /// <b>回帰 (FIX-3):</b> 半セル（<c>0.25m</c>）ちょうどでは +∞ 方向に倒れる（<c>delta == 1</c>）。
        /// 半セルより内側は 0 のまま（境界の外側を巻き込まない）。
        /// </summary>
        [Test]
        public void Rebase_Quantize_HalfCellBoundary_IsInclusiveOnlyAtBoundary()
        {
            // ちょうど半セルは +∞ 方向（1）。
            Assert.AreEqual(1, GridRebase.Quantize(0.25f), "0.25/0.5 = 0.5 → +∞ で 1");
            Assert.AreEqual(0, GridRebase.Quantize(-0.25f), "-0.25/0.5 = -0.5 → +∞ で 0");

            // 許容値の外側は巻き込まない（0.25m - 0.2mm）。
            float justBelow = 0.25f - 2f * GridSpec.SnapEpsilonCells * GridSpec.CellSizeMeters;
            Assert.AreEqual(0, GridRebase.Quantize(justBelow), "許容値より内側は 0");

            float justAbove = 0.25f + 2f * GridSpec.SnapEpsilonCells * GridSpec.CellSizeMeters;
            Assert.AreEqual(1, GridRebase.Quantize(justAbove), "許容値より外側は 1");
        }

        /// <summary>
        /// <b>回帰 (FIX-3):</b> <see cref="GridSpec.SnapEpsilonCells"/> は 1 か所だけで定義され、
        /// <see cref="GridSnapper"/> と <see cref="GridRebase"/> が同じ境界を使う。
        /// </summary>
        [Test]
        public void SnapEpsilon_IsSharedBySnapperAndRebase()
        {
            Assert.AreEqual(1e-4f, GridSpec.SnapEpsilonCells, "許容値は 1e-4 セル（0.05mm）");

            // Snapper は「セル境界 = 0.5m」、Rebase は「半セル = 0.25m」を見る。
            // どちらも許容値のぶんだけ境界の手前を救う（境界の外側は巻き込まない）。
            float epsilonMeters = GridSpec.SnapEpsilonCells * GridSpec.CellSizeMeters;

            Assert.AreEqual(1, GridSnapper.CellFromLocal(0.5f), "Snapper: 0.5m ちょうどはセル 1");
            Assert.AreEqual(0, GridSnapper.CellFromLocal(0.5f - 2f * epsilonMeters),
                "Snapper: 許容値より外側（約 0.4999m）はセル 0");

            Assert.AreEqual(1, GridRebase.Quantize(0.25f), "Rebase: 半セルちょうどは 1");
            Assert.AreEqual(0, GridRebase.Quantize(0.25f - 2f * epsilonMeters),
                "Rebase: 許容値より外側は 0");
        }

        /// <summary>§5.3 の実装シーケンス: 原点更新 + 全ブロック再配置。</summary>
        /// <remarks>
        /// <b>Phase 23 で入力の y を 0（= 床）に直した。**旧入力は <c>1.65f</c>（頭の高さ）で、
        /// <c>Origin.y</c> を 0 に落とす実装を前提にしていた。新設計では呼び出し側が
        /// <b>床の高さ</b>を渡すので、<c>1.65f</c> を渡すと <c>delta.Y = -3</c> になり意図が変わる
        /// （設計 04 §3.6 (b)）。「y を保持する」ことは <see cref="RebaseWorld_KeepsOriginY"/> が固定する。
        /// </remarks>
        [Test]
        public void RebaseWorld_UpdatesOriginAndBlocks()
        {
            var world = new WorldData
            {
                Id = "w-test",
                Frame = FrameAt(0.00f),
                Blocks =
                {
                    new BlockData(new Int3(0, 0, 0), new Int3(1, 1, 1), BlockColorId.Green, 100),
                    new BlockData(new Int3(2, 0, 0), new Int3(1, 1, 1), BlockColorId.Red, 60)
                }
            };

            var delta = GridRebase.RebaseWorld(world, new Vector3(0.30f, 0f, 0f));

            Assert.AreEqual(new Int3(-1, 0, 0), delta, "delta は (-1,0,0)");
            Assert.AreEqual(0.30f, world.Frame.Origin.x, 1e-5f, "原点は新しい足元");
            Assert.AreEqual(0f, world.Frame.Origin.y, 1e-5f, "床の高さを渡したので y は 0 のまま");

            Assert.AreEqual(new Int3(-1, 0, 0), world.Blocks[0].Cell, "A の再配置");
            Assert.AreEqual(new Int3(1, 0, 0), world.Blocks[1].Cell, "B の再配置");
        }

        /// <summary>変化が無ければ delta は 0。</summary>
        /// <remarks>
        /// <b>Phase 23 で入力の y を 0 に直した。</b>旧入力 <c>1.6f</c> は頭の高さであり、
        /// 新設計では <c>delta.Y = Quantize(0 - 1.6) = -3</c> になって「動いた」ことになる。
        /// </remarks>
        [Test]
        public void RebaseWorld_NoMove_ReturnsZeroDelta()
        {
            var world = new WorldData
            {
                Id = "w-test",
                Frame = FrameAt(1.0f, 2.0f),
                Blocks = { new BlockData(new Int3(1, 0, 1), new Int3(1, 1, 1), BlockColorId.Blue, 100) }
            };

            var delta = GridRebase.RebaseWorld(world, new Vector3(1.0f, 0f, 2.0f));
            Assert.AreEqual(Int3.Zero, delta, "同じ足元なら delta 0");
            Assert.AreEqual(new Int3(1, 0, 1), world.Blocks[0].Cell);
        }

        /// <summary>D30 / I48: <c>RebaseWorld</c> は <paramref name="newOrigin"/>.y を保持する（0 に落とさない）。</summary>
        /// <remarks>
        /// <b>これが不具合の本体。</b>以前は <c>new Vector3(newOrigin.x, 0f, newOrigin.z)</c> で
        /// y を捨てていたため、床が tracking space の y=0 に無い部屋では原点の高さが現実と合わず、
        /// ブロックが沈んだ（<c>findings.md</c> §30）。
        /// </remarks>
        [Test]
        public void RebaseWorld_KeepsOriginY()
        {
            var world = new WorldData
            {
                Id = "w-test",
                Frame = FrameAt(0.00f),
                Blocks = { new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.Green, 100) }
            };

            var delta = GridRebase.RebaseWorld(world, new Vector3(0.30f, -0.18f, 0f));

            Assert.AreEqual(-0.18f, world.Frame.Origin.y, 1e-5f, "y は 0 に落ちない（検出した床の高さ）");
            Assert.AreEqual(0.30f, world.Frame.Origin.x, 1e-5f);
            Assert.AreEqual(0, delta.Y, "-0.18m は半セル未満なのでセルは動かない");
        }

        /// <summary>
        /// D30 / I48 / 設計 02 §5.6 例 7: 階段を上って原点を再設定すると <c>delta.Y</c> が負になり、
        /// 全ブロックの <c>Cell.Y</c> が一様に動く。<b>ワールド位置は 1mm も動かない。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>クランプで潰れないことが肝。</b>修正前は <c>shifted.Y &lt; 0</c> を 0 にクランプしていたので、
        /// 1 階の 2 ブロックが同じセルに重なってワールドが壊れた（<c>H12</c>）。
        /// ユーザー決定 2026-12-01（負の <c>Cell.Y</c> を許可）でクランプを外した。
        /// </para>
        /// <para>
        /// <b>期待値:</b> 旧原点 <c>y = 0</c>（1 階）/ 新原点 <c>y = 1.5</c>（2 階）→
        /// <c>delta = Quantize(0 - 1.5) = -3</c>。
        /// </para>
        /// </remarks>
        [Test]
        public void RebaseWorld_VerticalMove_ProducesDeltaY()
        {
            var world = new WorldData
            {
                Id = "w-test",
                Frame = FrameAt(0.00f),
                Blocks =
                {
                    // A: 1 階の床に置いた 0.5m 立方（最小コーナー y = 0.00）。
                    new BlockData(new Int3(0, 0, 0), new Int3(1, 1, 1), BlockColorId.Green, 100),

                    // B: A の上に積んだ 2 段目（最小コーナー y = 0.50）。
                    new BlockData(new Int3(0, 1, 0), new Int3(1, 1, 1), BlockColorId.Red, 100)
                }
            };

            // 旧フレームでのワールド位置（ブロックは現実に固定なので、これが動いてはいけない）。
            Vector3 aWorldBefore = world.Frame.CellMinToWorld(world.Blocks[0].Cell);
            Vector3 bWorldBefore = world.Frame.CellMinToWorld(world.Blocks[1].Cell);

            var delta = GridRebase.RebaseWorld(world, new Vector3(0f, 1.5f, 0f));

            Assert.AreEqual(new Int3(0, -3, 0), delta, "2 階へ 1.5m 上がったので delta.Y = -3");
            Assert.AreEqual(1.5f, world.Frame.Origin.y, 1e-5f, "原点の高さは 2 階の床");

            // ★クランプされていないこと（潰れて重ならないこと）。
            Assert.AreEqual(new Int3(0, -3, 0), world.Blocks[0].Cell, "A は (0,-3,0)（0 に潰れない）");
            Assert.AreEqual(new Int3(0, -2, 0), world.Blocks[1].Cell, "B は (0,-2,0)（A と重ならない）");

            // ワールド位置は不変（= ブロックは現実に固定されている）。
            Vector3 aWorldAfter = world.Frame.CellMinToWorld(world.Blocks[0].Cell);
            Vector3 bWorldAfter = world.Frame.CellMinToWorld(world.Blocks[1].Cell);

            Assert.AreEqual(aWorldBefore.y, aWorldAfter.y, 1e-5f, "A のワールド y は動かない");
            Assert.AreEqual(bWorldBefore.y, bWorldAfter.y, 1e-5f, "B のワールド y は動かない");
            Assert.AreEqual(0.5f, bWorldAfter.y - aWorldAfter.y, 1e-5f, "A と B の高さの差は 0.5m のまま");
        }

        /// <summary>
        /// I48: <paramref name="newOrigin"/>.y が非有限値なら<b>旧原点の y</b> に落とす（防御）。
        /// </summary>
        /// <remarks>
        /// <b>0 ではなく旧値へ落とす理由:</b> 0 に落とすと「床が y=0 だった」と嘘をつくことになり、
        /// 実際の床と数十 cm ずれる（今回の不具合と同じ見え方）。壊れた入力のときは
        /// <b>直前まで正しかった値</b>を残すほうが被害が小さい。XZ も同じ扱いにする。
        /// </remarks>
        [Test]
        public void RebaseWorld_NonFiniteY_FallsBackToOldY()
        {
            var world = new WorldData
            {
                Id = "w-test",
                Frame = new GridFrame { Origin = new Vector3(0.5f, -0.12f, -0.4f), YawDegrees = 0f },
                Blocks = { new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.Green, 100) }
            };

            var delta = GridRebase.RebaseWorld(world, new Vector3(0.5f, float.NaN, -0.4f));

            Assert.AreEqual(-0.12f, world.Frame.Origin.y, 1e-5f, "NaN は旧原点の y に落ちる");
            Assert.AreEqual(Int3.Zero, delta, "原点が変わらないので delta 0");
            Assert.IsFalse(float.IsNaN(world.Frame.Origin.y), "NaN を残さない");
        }

        /// <summary>null ワールドは例外を投げない。</summary>
        [Test]
        public void RebaseWorld_Null_DoesNotThrow()
        {
            Assert.DoesNotThrow(() => GridRebase.RebaseWorld(null, Vector3.one));
            Assert.AreEqual(Int3.Zero, GridRebase.RebaseWorld(null, Vector3.one));
        }
    }
}
