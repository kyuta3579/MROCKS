namespace Mrocks.Tests.EditMode
{
    using System.Collections.Generic;
    using NUnit.Framework;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using UnityEngine;

    /// <summary>
    /// <see cref="PlacementReachability"/> の判定。設計 02 §2.4.5 / 設計 03 §1.6.6、
    /// 設計 04 §3.2.1（D25 / I31〜I34）。
    /// </summary>
    /// <remarks>
    /// <b>座標の約束:</b> セルは 0.5m。<c>GridFrame.Default</c> のセル <c>(x, y, z)</c> は
    /// ワールドで <c>[x*0.5, (x+1)*0.5) × [y*0.5, ...) × [z*0.5, ...)</c> を占める。
    /// 以降のテストでは「床」を原点中心の正方形として与える。
    /// </remarks>
    [TestFixture]
    [Category("Floor")]
    public sealed class PlacementReachabilityTests
    {
        private static readonly GridFrame Frame = GridFrame.Default;

        /// <summary>±5m（セル -10..10）の正方形の床。十分広い。</summary>
        private static FloorRegion WideFloor()
            => FloorRegion.Create(0f, new[]
            {
                new Vector2(-5f, -5f), new Vector2(5f, -5f), new Vector2(5f, 5f), new Vector2(-5f, 5f)
            });

        private static List<BlockData> Blocks(params BlockData[] blocks) => new List<BlockData>(blocks);

        private static BlockData Block(int x, int y, int z, int sx = 1, int sy = 1, int sz = 1)
            => new BlockData(new Int3(x, y, z), new Int3(sx, sy, sz), BlockColorId.Green, 100);

        // ------------------------------------------------------------------
        // 床の内側
        // ------------------------------------------------------------------

        [Test]
        public void Evaluate_InsideFloor_NoBlocks_IsAllowed()
        {
            PlacementRejection rejection = PlacementReachability.Evaluate(
                Frame, WideFloor(), Blocks(), Int3.Zero, new Int3(1, 1, 1));

            Assert.That(rejection, Is.EqualTo(PlacementRejection.None));
        }

        [Test]
        public void Evaluate_InsideFloor_NullBlocks_IsTreatedAsEmpty()
        {
            PlacementRejection rejection = PlacementReachability.Evaluate(
                Frame, WideFloor(), null, Int3.Zero, new Int3(1, 1, 1));

            Assert.That(rejection, Is.EqualTo(PlacementRejection.None), "null は空として扱う（I34）");
        }

        // ------------------------------------------------------------------
        // I34: floor == null は全拒否
        // ------------------------------------------------------------------

        [Test]
        public void Evaluate_NullFloor_IsRejected_WithoutThrowing()
        {
            PlacementRejection rejection = PlacementRejection.None;
            Assert.DoesNotThrow(() => rejection = PlacementReachability.Evaluate(
                Frame, null, Blocks(), Int3.Zero, new Int3(1, 1, 1)));

            Assert.That(rejection, Is.EqualTo(PlacementRejection.NotOnFloorOrAdjacent));
        }

        [Test]
        public void Evaluate_InvalidFloor_IsRejected()
        {
            FloorRegion invalid = FloorRegion.Create(0f, new[] { new Vector2(0f, 0f), new Vector2(1f, 0f) });

            Assert.That(
                PlacementReachability.Evaluate(Frame, invalid, Blocks(), Int3.Zero, new Int3(1, 1, 1)),
                Is.EqualTo(PlacementRejection.NotOnFloorOrAdjacent));
        }

        [Test]
        public void Evaluate_AllNullInputs_DoesNotThrow()
        {
            PlacementRejection rejection = PlacementRejection.None;
            Assert.DoesNotThrow(() => rejection = PlacementReachability.Evaluate(
                Frame, null, null, Int3.Zero, new Int3(1, 1, 1)));

            Assert.That(rejection, Is.EqualTo(PlacementRejection.NotOnFloorOrAdjacent));
        }

        // ------------------------------------------------------------------
        // D25 / I32: 6 方向の面接続は許可、辺・頂点だけは拒否
        // ------------------------------------------------------------------

        /// <summary>
        /// 床の外（はるか遠方）に既存ブロックを置き、6 方向それぞれで面接続が許可されることを見る。
        /// </summary>
        /// <remarks>
        /// <b>床の外で試す理由:</b>「床の内側だから通った」と「面で接したから通った」を
        /// 切り分けるため。±5m の床はセル <c>(100,0,0)</c> 付近に届かない。
        /// </remarks>
        [TestCase(1, 0, 0)]
        [TestCase(-1, 0, 0)]
        [TestCase(0, 1, 0)]
        [TestCase(0, -1, 0)]
        [TestCase(0, 0, 1)]
        [TestCase(0, 0, -1)]
        public void FaceAdjacent_AllSixDirections_AreAllowedOutsideFloor(int dx, int dy, int dz)
        {
            var baseCell = new Int3(100, 0, 0);
            var existing = Block(baseCell.X, baseCell.Y, baseCell.Z);
            Int3 target = baseCell + new Int3(dx, dy, dz);

            Assert.That(WideFloor().ContainsXZ(
                    new Vector2(target.X * 0.5f + 0.25f, target.Z * 0.5f + 0.25f)),
                Is.False, "前提: 対象セルは床の外");

            PlacementRejection rejection = PlacementReachability.Evaluate(
                Frame, WideFloor(), Blocks(existing), target, new Int3(1, 1, 1));

            Assert.That(rejection, Is.EqualTo(PlacementRejection.None),
                $"6 方向の面接続は許可（offset=({dx},{dy},{dz})）");
        }

        /// <summary>I32: 辺だけで接する配置は拒否する（設計 02 §2.4.5 の案 B を却下した理由）。</summary>
        [Test]
        public void EdgeTouchingOnly_IsRejected()
        {
            var baseCell = new Int3(100, 0, 0);
            var edgeOnly = baseCell + new Int3(1, 0, 1);   // X と Z の両方を動かす = 辺だけ接触

            PlacementRejection rejection = PlacementReachability.Evaluate(
                Frame, WideFloor(), Blocks(Block(baseCell.X, baseCell.Y, baseCell.Z)),
                edgeOnly, new Int3(1, 1, 1));

            Assert.That(rejection, Is.EqualTo(PlacementRejection.NotOnFloorOrAdjacent),
                "辺だけで接する配置は許可しない");
        }

        /// <summary>I32: 頂点だけで接する配置も拒否する。</summary>
        [Test]
        public void CornerTouchingOnly_IsRejected()
        {
            var baseCell = new Int3(100, 0, 0);
            var cornerOnly = baseCell + new Int3(1, 1, 1);

            PlacementRejection rejection = PlacementReachability.Evaluate(
                Frame, WideFloor(), Blocks(Block(baseCell.X, baseCell.Y, baseCell.Z)),
                cornerOnly, new Int3(1, 1, 1));

            Assert.That(rejection, Is.EqualTo(PlacementRejection.NotOnFloorOrAdjacent));
        }

        /// <summary>設計 03 §1.6.6.1: 積み上げ（上面ヒット → 1 セル上）は通る。</summary>
        [Test]
        public void StackOnTop_IsAllowed()
        {
            var existing = Block(0, 0, 0);

            PlacementRejection rejection = PlacementReachability.Evaluate(
                Frame, WideFloor(), Blocks(existing), new Int3(0, 1, 0), new Int3(1, 1, 1));

            Assert.That(rejection, Is.EqualTo(PlacementRejection.None));
        }

        /// <summary>
        /// 1 セル超のブロックでも負方向の面接続を正しく判定する。
        /// <b>負方向へ 1 セル広げるときは最小コーナーを 1 だけ減らす</b>（幅の分だけずらさない）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>なぜ「幅 3」で試すか:</b> 幅 1 だと「1 セルずらす」と「幅の分ずらす」が同じ値になり、
        /// 誤りが観測できない。幅 3（セル数 3）にして初めて差が出る（2026-12-01 のレビュー指摘）。
        /// </para>
        /// <para>
        /// <b>以前の期待値は誤っていた。</b>旧テストは「既存がセル 97・置きたい領域が <c>[100,103)</c>」を
        /// 「面で接する」としていたが、実際にはセル 98・99 の <b>2 セル分の隙間</b>がある。
        /// </para>
        /// </remarks>
        [Test]
        public void FaceAdjacent_MultiCell_NegativeDirection_RequiresOneCellGap()
        {
            // 幅 3 の領域 [100,103)。-X 側の面は x = 100 なので、既存ブロックはセル 99 に接する。
            var target = new Int3(100, 0, 0);
            var size = new Int3(3, 1, 1);

            // 1) 接している: 既存がセル 99（[99,100)）なら -X の面で接する。
            Assert.That(
                PlacementReachability.Evaluate(
                    Frame, WideFloor(), Blocks(Block(99, 0, 0, 1, 1, 1)), target, size),
                Is.EqualTo(PlacementRejection.None),
                "幅 3 の領域の -X 側の面が既存ブロック（セル 99）に接する");

            // 2) 1 セル隙間: 既存が幅 2 で [97,99) なら、セル 99 が空くので接しない。
            //    旧実装は「最小コーナーを 3 減らす」ため [97,100) を作り、この隙間を跨いで誤許可していた。
            Assert.That(
                PlacementReachability.Evaluate(
                    Frame, WideFloor(), Blocks(Block(97, 0, 0, 2, 1, 1)), target, size),
                Is.EqualTo(PlacementRejection.NotOnFloorOrAdjacent),
                "幅 3 を置く位置と幅 2 の既存の間に 1 セル隙間があるので接していない");

            // 3) 幅 1 の既存が隣接（セル 99）: 幅の大小に依らず 1 セルで接する。
            Assert.That(
                PlacementReachability.Evaluate(
                    Frame, WideFloor(), Blocks(Block(99, 0, 0, 1, 1, 1)), target, size),
                Is.EqualTo(PlacementRejection.None),
                "既存の幅が 1 でも 1 セルで接する");

            // 4) 幅 3 の既存が隣接（[97,100)）: こちらも接する。
            Assert.That(
                PlacementReachability.Evaluate(
                    Frame, WideFloor(), Blocks(Block(97, 0, 0, 3, 1, 1)), target, size),
                Is.EqualTo(PlacementRejection.None),
                "既存の幅が 3 でも 1 セルで接する");
        }

        /// <summary>
        /// <b>6 方向すべてで「1 セル広げる」が効いている</b>（幅 3 の領域）。
        /// </summary>
        /// <remarks>
        /// <b>広げる向きを間違えるとここで落ちる。</b>負方向で「最小コーナーを 1 減らす」と同時に
        /// 「寸法を 1 足す」の両方を変えていないと、広がる向きが逆になる（例: <c>-X</c> のつもりが
        /// <c>+X</c> に伸びる）。6 方向を個別に固定する。
        /// </remarks>
        [TestCase(1, 0, 0)]
        [TestCase(-1, 0, 0)]
        [TestCase(0, 1, 0)]
        [TestCase(0, -1, 0)]
        [TestCase(0, 0, 1)]
        [TestCase(0, 0, -1)]
        public void FaceAdjacent_MultiCell_OneCellOutsideFace_IsAdjacent(int dx, int dy, int dz)
        {
            Int3 target = new Int3(100, 3, 100);
            var size = new Int3(3, 3, 3);

            Int3 existingCell = AdjacentCell(target, size, dx, dy, dz);

            PlacementRejection rejection = PlacementReachability.Evaluate(
                Frame, WideFloor(), Blocks(Block(existingCell.X, existingCell.Y, existingCell.Z)), target, size);

            Assert.That(rejection, Is.EqualTo(PlacementRejection.None),
                $"面の 1 つ外側（offset=({dx},{dy},{dz}) / 既存={existingCell}）は接している");
        }

        /// <summary>
        /// <b>6 方向すべてで「1 セル隙間は接しない」</b>（幅 3 の領域）。
        /// </summary>
        /// <remarks>
        /// 負方向の 3 方向（<c>-X</c> / <c>-Y</c> / <c>-Z</c>）が<b>旧実装では誤許可していた</b>
        /// （移動量が幅の分になっていたため）。正方向は元から正しかったが、退行防止に 6 方向すべてを固定する。
        /// </remarks>
        [TestCase(1, 0, 0)]
        [TestCase(-1, 0, 0)]
        [TestCase(0, 1, 0)]
        [TestCase(0, -1, 0)]
        [TestCase(0, 0, 1)]
        [TestCase(0, 0, -1)]
        public void FaceAdjacent_MultiCell_OneCellGapInAnyDirection_IsNotAdjacent(int dx, int dy, int dz)
        {
            Int3 target = new Int3(100, 3, 100);
            var size = new Int3(3, 3, 3);

            // 面の 1 つ外側の「さらに 1 セル先」= 1 セルの隙間を空けた位置。
            Int3 existingCell = AdjacentCell(target, size, dx, dy, dz)
                + new Int3(dx, dy, dz);

            PlacementRejection rejection = PlacementReachability.Evaluate(
                Frame, WideFloor(), Blocks(Block(existingCell.X, existingCell.Y, existingCell.Z)), target, size);

            Assert.That(rejection, Is.EqualTo(PlacementRejection.NotOnFloorOrAdjacent),
                $"1 セルの隙間があるので接していない（offset=({dx},{dy},{dz}) / 既存={existingCell}）");
        }

        // ------------------------------------------------------------------
        // I31: 床の外で接していない → 拒否
        // ------------------------------------------------------------------

        [Test]
        public void OutsideFloor_NotAdjacent_IsRejected()
        {
            PlacementRejection rejection = PlacementReachability.Evaluate(
                Frame, WideFloor(), Blocks(), new Int3(100, 0, 0), new Int3(1, 1, 1));

            Assert.That(rejection, Is.EqualTo(PlacementRejection.NotOnFloorOrAdjacent));
        }

        /// <summary><c>allowAdjacent: false</c> にすると「床の内側だけ」に狭まる。</summary>
        [Test]
        public void OutsideFloor_FaceAdjacent_IsRejected_WhenAllowAdjacentIsFalse()
        {
            var baseCell = new Int3(100, 0, 0);
            var target = baseCell + new Int3(1, 0, 0);

            PlacementRejection rejection = PlacementReachability.Evaluate(
                Frame, WideFloor(), Blocks(Block(baseCell.X, baseCell.Y, baseCell.Z)),
                target, new Int3(1, 1, 1), allowAdjacent: false);

            Assert.That(rejection, Is.EqualTo(PlacementRejection.NotOnFloorOrAdjacent));
        }

        // ------------------------------------------------------------------
        // はみ出しの 3 分岐（0 隅 / 1〜3 隅 / 4 隅）
        // ------------------------------------------------------------------

        /// <summary>
        /// 1〜3 隅だけ床の内側 → <see cref="PlacementRejection.FootprintOutOfFloor"/>（設計 02 §2.4.5 手順 4）。
        /// </summary>
        [Test]
        public void Evaluate_PartiallyOutsideFloor_IsFootprintOutOfFloor()
        {
            // ±2m の床でセル (4,0,0) = [2.0,2.5] は 2 隅が境界上（内側）・2 隅が外。
            FloorRegion floor = FloorRegion.Create(0f, new[]
            {
                new Vector2(-2f, -2f), new Vector2(2f, -2f), new Vector2(2f, 2f), new Vector2(-2f, 2f)
            });

            PlacementRejection rejection = PlacementReachability.Evaluate(
                Frame, floor, Blocks(), new Int3(4, 0, 0), new Int3(1, 1, 1));

            Assert.That(rejection, Is.EqualTo(PlacementRejection.FootprintOutOfFloor));
        }

        /// <summary>
        /// 4 隅すべて外（0 隅）でも、既存ブロックに面で接していれば許可する
        /// （ユーザー決定 2026-11-30「床の外へはみ出す接面配置は許可する」）。
        /// </summary>
        [Test]
        public void Evaluate_FullyOutsideButFaceAdjacent_IsAllowed()
        {
            FloorRegion floor = FloorRegion.Create(0f, new[]
            {
                new Vector2(-2f, -2f), new Vector2(2f, -2f), new Vector2(2f, 2f), new Vector2(-2f, 2f)
            });

            // 床の縁に置いたブロック（セル 3 = [1.5, 2.0] は 4 隅とも内側）。
            var insideAtEdge = Block(3, 0, 0);

            Assert.That(FloorRejection(floor, Blocks(insideAtEdge), new Int3(4, 0, 0)),
                Is.EqualTo(PlacementRejection.FootprintOutOfFloor),
                "セル 4 = [2.0, 2.5] は 2 隅が内側（境界上）なので『一部はみ出す』扱い");

            // セル 5 = [2.5, 3.0] は 0 隅。セル 4 が存在すればセル 5 は面で接する。
            Assert.That(FloorRejection(floor, Blocks(insideAtEdge, Block(4, 0, 0)), new Int3(5, 0, 0)),
                Is.EqualTo(PlacementRejection.None),
                "0 隅 + 面で接するので許可（ユーザー決定 2026-11-30）");

            Assert.That(FloorRejection(floor, Blocks(insideAtEdge), new Int3(5, 0, 0)),
                Is.EqualTo(PlacementRejection.NotOnFloorOrAdjacent),
                "0 隅 + 接しないので拒否");
        }

        /// <summary>4 隅すべて内側は「床の内側」（<see cref="PlacementRejection.None"/>）。</summary>
        [Test]
        public void Evaluate_FourCornersInside_IsAllowed_WithoutAdjacency()
        {
            FloorRegion floor = FloorRegion.Create(0f, new[]
            {
                new Vector2(-2f, -2f), new Vector2(2f, -2f), new Vector2(2f, 2f), new Vector2(-2f, 2f)
            });

            PlacementRejection rejection = PlacementReachability.Evaluate(
                Frame, floor, Blocks(), Int3.Zero, new Int3(1, 1, 1), allowAdjacent: false);

            Assert.That(rejection, Is.EqualTo(PlacementRejection.None));
        }

        // ------------------------------------------------------------------
        // 重なり
        // ------------------------------------------------------------------

        [Test]
        public void Evaluate_SameBounds_IsOverlapsExistingBlock()
        {
            var existing = Block(0, 0, 0);

            PlacementRejection rejection = PlacementReachability.Evaluate(
                Frame, WideFloor(), Blocks(existing), new Int3(0, 0, 0), new Int3(1, 1, 1));

            Assert.That(rejection, Is.EqualTo(PlacementRejection.OverlapsExistingBlock));
        }

        /// <summary>
        /// <see cref="BlockData.HasSameBounds"/> は完全一致のみ。寸法の違う重なりも検出する
        /// （設計 02 §2.4.5 の手順 2 の注記）。
        /// </summary>
        [Test]
        public void Evaluate_PartialOverlap_IsOverlapsExistingBlock()
        {
            var existing = Block(0, 0, 0, 2, 1, 2);   // [0,2)×[0,2) セル

            PlacementRejection rejection = PlacementReachability.Evaluate(
                Frame, WideFloor(), Blocks(existing), new Int3(1, 0, 1), new Int3(1, 1, 1));

            Assert.That(rejection, Is.EqualTo(PlacementRejection.OverlapsExistingBlock),
                "完全一致ではないが交差する");
        }

        [Test]
        public void Evaluate_LargerBlockSwallowingExisting_IsOverlapsExistingBlock()
        {
            var existing = Block(2, 0, 2);

            PlacementRejection rejection = PlacementReachability.Evaluate(
                Frame, WideFloor(), Blocks(existing), new Int3(0, 0, 0), new Int3(4, 1, 4));

            Assert.That(rejection, Is.EqualTo(PlacementRejection.OverlapsExistingBlock));
        }

        /// <summary>重なりの判定は<b>床の判定より先</b>（手順 2 &lt; 手順 4）。</summary>
        [Test]
        public void Evaluate_OverlapTakesPrecedenceOverFootprintOutOfFloor()
        {
            FloorRegion floor = FloorRegion.Create(0f, new[]
            {
                new Vector2(-2f, -2f), new Vector2(2f, -2f), new Vector2(2f, 2f), new Vector2(-2f, 2f)
            });

            // セル (4,0,0) は「一部はみ出す」だが、既存ブロックと重なる。
            var existing = Block(4, 0, 0);

            PlacementRejection rejection = PlacementReachability.Evaluate(
                Frame, floor, Blocks(existing), new Int3(4, 0, 0), new Int3(1, 1, 1));

            Assert.That(rejection, Is.EqualTo(PlacementRejection.OverlapsExistingBlock),
                "重なりを先に返す");
        }

        [Test]
        public void Evaluate_AdjacentButNotOverlapping_IsAllowed()
        {
            var existing = Block(0, 0, 0);

            PlacementRejection rejection = PlacementReachability.Evaluate(
                Frame, WideFloor(), Blocks(existing), new Int3(1, 0, 0), new Int3(1, 1, 1));

            Assert.That(rejection, Is.EqualTo(PlacementRejection.None));
        }

        // ------------------------------------------------------------------
        // 例外を投げない（I34）
        // ------------------------------------------------------------------

        [Test]
        public void Evaluate_NullBlockInList_IsSkipped_WithoutThrowing()
        {
            var blocks = new List<BlockData> { null, Block(0, 0, 0) };

            PlacementRejection rejection = PlacementRejection.None;
            Assert.DoesNotThrow(() => rejection = PlacementReachability.Evaluate(
                Frame, WideFloor(), blocks, new Int3(1, 0, 0), new Int3(1, 1, 1)));

            Assert.That(rejection, Is.EqualTo(PlacementRejection.None));
        }

        [Test]
        public void Evaluate_ZeroSize_IsRejected_WithoutThrowing()
        {
            PlacementRejection rejection = PlacementRejection.None;
            Assert.DoesNotThrow(() => rejection = PlacementReachability.Evaluate(
                Frame, WideFloor(), Blocks(), Int3.Zero, Int3.Zero));

            Assert.That(rejection, Is.Not.EqualTo(PlacementRejection.None), "寸法 0 は置けない");
        }

        // ------------------------------------------------------------------
        // I33: フォールバック床では ±10m の内側が「床の内側」
        // ------------------------------------------------------------------

        [Test]
        public void Evaluate_FallbackFloor_AllowsPlacementInsideTwentyMeters()
        {
            FloorRegion fallback = FloorRegion.Fallback(Vector3.zero);

            // 原点から 9.5m（セル 19 = [9.5, 10.0]）は境界上まで含めて内側。
            Assert.That(
                PlacementReachability.Evaluate(Frame, fallback, Blocks(), new Int3(19, 0, 0), new Int3(1, 1, 1)),
                Is.EqualTo(PlacementRejection.None));

            // 10.5m（セル 21）は外。
            Assert.That(
                PlacementReachability.Evaluate(Frame, fallback, Blocks(), new Int3(21, 0, 0), new Int3(1, 1, 1)),
                Is.EqualTo(PlacementRejection.NotOnFloorOrAdjacent));
        }

        // ------------------------------------------------------------------
        // 補助
        // ------------------------------------------------------------------

        private static PlacementRejection FloorRejection(
            FloorRegion floor, IReadOnlyList<BlockData> blocks, Int3 cell)
            => PlacementReachability.Evaluate(Frame, floor, blocks, cell, new Int3(1, 1, 1));

        /// <summary>
        /// <paramref name="cell"/> / <paramref name="size"/> の領域に、<b>指定した向きで面で接する</b>
        /// 1 セルの既存ブロックの位置。
        /// </summary>
        /// <remarks>
        /// <b>向きで式が変わる。</b><c>+X</c> 側に接するブロックは領域の終端（<c>cell.X + size.X</c>）、
        /// <c>-X</c> 側に接するブロックは領域の手前（<c>cell.X - 1</c>）。<b>両方とも「1 セル動かす」</b>で
        /// あり、幅の分だけ動かすわけではない（今回の修正点そのもの）。
        /// </remarks>
        private static Int3 AdjacentCell(Int3 cell, Int3 size, int dx, int dy, int dz)
            => new Int3(
                cell.X + (dx > 0 ? size.X : dx < 0 ? -1 : 0),
                cell.Y + (dy > 0 ? size.Y : dy < 0 ? -1 : 0),
                cell.Z + (dz > 0 ? size.Z : dz < 0 ? -1 : 0));
    }
}
