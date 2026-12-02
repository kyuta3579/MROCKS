namespace Mrocks.Tests.EditMode
{
    using System.Collections.Generic;
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.App.Interaction;
    using Mrocks.App.UI;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;

    /// <summary>
    /// <see cref="BlockPlacementPlanner"/> と <see cref="PlacementReachability"/> の接続。
    /// 設計 03 §1.6.6 / 設計 04 T22-2・T22-3（不変条件 I30〜I34）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>ここで固定する 4 点:</b>
    /// </para>
    /// <list type="number">
    /// <item><description><c>floor == null</c> は床判定をスキップする（既存テスト 24 件の後方互換）</description></item>
    /// <item><description>床を渡したとき、床の外 / 接していないセルは <see cref="PlacementTargetKind.NotPlaceable"/>
    /// + <see cref="PlacementTarget.Rejection"/> になる</description></item>
    /// <item><description>積み上げ（上面ヒット → 1 つ上）は <c>adjacent</c> で通る</description></item>
    /// <item><description><see cref="PlacementTargetKind.Air"/> はどの経路でも生成されない（I30）</description></item>
    /// </list>
    /// </remarks>
    [TestFixture]
    [Category("Placement")]
    public sealed class BlockPlacementPlannerReachabilityTests
    {
        private static readonly GridFrame Frame = GridFrame.Default;

        /// <summary>±2m（セル -4..3）の正方形の床。中心付近は内側・外側の両方を作れる。</summary>
        private static FloorRegion SmallFloor()
            => FloorRegion.Create(0f, new[]
            {
                new Vector2(-2f, -2f), new Vector2(2f, -2f), new Vector2(2f, 2f), new Vector2(-2f, 2f)
            });

        private static List<BlockData> Blocks(params BlockData[] blocks) => new List<BlockData>(blocks);

        private static BlockData Block(int x, int y, int z, int sx = 1, int sy = 1, int sz = 1)
            => new BlockData(new Int3(x, y, z), new Int3(sx, sy, sz), BlockColorId.Green, 100);

        private static readonly Int3 OneCell = new Int3(1, 1, 1);

        // ------------------------------------------------------------------
        // I30: Air は生成されない
        // ------------------------------------------------------------------

        /// <summary>空を向いたレイは <c>None</c>。床を渡しても <c>Air</c> にはならない。</summary>
        [Test]
        public void Resolve_UpwardRay_ReturnsNone_EvenWithFloor()
        {
            var ray = new Ray(new Vector3(0f, 1.5f, 0f), Vector3.up);

            PlacementTarget target = BlockPlacementPlanner.Resolve(
                ray, PlacementProbe.Miss, Frame, PlacementMode.Place, SmallFloor(), Blocks(), OneCell);

            Assert.AreEqual(PlacementTargetKind.None, target.Kind);
            Assert.AreNotEqual(PlacementTargetKind.Air, target.Kind, "Air は生成しない（I30）");
            Assert.IsFalse(target.HasPlacement);
        }

        /// <summary>どの分岐も <c>Air</c> を返さない（網羅の確認）。</summary>
        [Test]
        public void Resolve_NeverReturnsAir()
        {
            var usable = new Ray(new Vector3(0.25f, 1.5f, 0.25f), Vector3.down);
            var upward = new Ray(new Vector3(0f, 1.5f, 0f), Vector3.up);
            var forward = new Ray(new Vector3(0f, 1.5f, 0f), Vector3.forward);

            var probes = new[]
            {
                PlacementProbe.Miss,
                PlacementProbe.Surface(new Vector3(0.25f, 0f, 0.25f), Vector3.up),
                PlacementProbe.Block(new Vector3(0.25f, 0.5f, 0.25f), Vector3.up, 0)
            };

            var rays = new[] { usable, upward, forward };

            foreach (Ray ray in rays)
            {
                foreach (PlacementProbe probe in probes)
                {
                    foreach (PlacementMode mode in new[] { PlacementMode.Place, PlacementMode.Delete })
                    {
                        PlacementTarget target = BlockPlacementPlanner.Resolve(
                            ray, probe, Frame, mode, SmallFloor(), Blocks(Block(0, 0, 0)), OneCell);

                        Assert.AreNotEqual(
                            PlacementTargetKind.Air, target.Kind,
                            $"Air を生成した（ray={ray.direction} probe={probe.HasHit} mode={mode}）");
                    }
                }
            }
        }

        // ------------------------------------------------------------------
        // 後方互換: floor == null は判定しない
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>床を渡さなければ従来どおり置ける</b>（既存 <c>BlockPlacementTests</c> 24 件の前提）。
        /// </summary>
        [Test]
        public void Resolve_NullFloor_SkipsReachability()
        {
            var ray = new Ray(new Vector3(0f, 1.5f, 0f), Vector3.forward);
            var probe = PlacementProbe.Surface(new Vector3(0f, 0f, 2.26f), Vector3.up);

            PlacementTarget withoutFloor = BlockPlacementPlanner.Resolve(
                ray, probe, Frame, PlacementMode.Place, null, null, OneCell);

            Assert.AreEqual(PlacementTargetKind.WorldSurface, withoutFloor.Kind);
            Assert.AreEqual(PlacementRejection.None, withoutFloor.Rejection);
            Assert.IsTrue(withoutFloor.HasPlacement);

            // 同じセルを「床の外」の床で判定すると NotPlaceable になる（対照実験）。
            FloorRegion farFloor = FloorRegion.Fallback(new Vector3(100f, 0f, 100f));

            PlacementTarget withFarFloor = BlockPlacementPlanner.Resolve(
                ray, probe, Frame, PlacementMode.Place, farFloor, null, OneCell);

            Assert.AreEqual(PlacementTargetKind.NotPlaceable, withFarFloor.Kind, "床の外は置けない");
            Assert.AreEqual(PlacementRejection.NotOnFloorOrAdjacent, withFarFloor.Rejection);
            Assert.IsFalse(withFarFloor.HasPlacement);
            Assert.IsTrue(withFarFloor.IsBlockedByRule);
        }

        // ------------------------------------------------------------------
        // 床の内側 / 外
        // ------------------------------------------------------------------

        /// <summary>床の内側なら従来どおりの <see cref="PlacementTargetKind"/> が返る。</summary>
        [Test]
        public void Resolve_InsideFloor_KeepsKind_AndHasNoRejection()
        {
            var ray = new Ray(new Vector3(0.25f, 1.5f, 0.25f), Vector3.down);
            var probe = PlacementProbe.Surface(new Vector3(0.25f, 0f, 0.25f), Vector3.up);

            PlacementTarget target = BlockPlacementPlanner.Resolve(
                ray, probe, Frame, PlacementMode.Place, SmallFloor(), Blocks(), OneCell);

            Assert.AreEqual(PlacementTargetKind.WorldSurface, target.Kind, "床の内側は従来どおり");
            Assert.AreEqual(PlacementRejection.None, target.Rejection);
            Assert.IsFalse(target.IsBlockedByRule);
        }

        /// <summary>床の内側だが、床平面から拾った点（手順 4b）も判定を通る。</summary>
        [Test]
        public void Resolve_FloorPlane_InsideFloor_IsPlaceable()
        {
            // 原点 (0,1.5,0) から真下 45° → y=0 と z=1.5 で交わる（床の内側）。
            var ray = new Ray(new Vector3(0f, 1.5f, 0f), new Vector3(0f, -1f, 1f).normalized);

            PlacementTarget target = BlockPlacementPlanner.Resolve(
                ray, PlacementProbe.Miss, Frame, PlacementMode.Place, SmallFloor(), Blocks(), OneCell);

            Assert.AreEqual(PlacementTargetKind.FloorPlane, target.Kind);
            Assert.AreEqual(new Int3(0, 0, 3), target.Cell);
            Assert.IsTrue(target.HasPlacement);
        }

        /// <summary>床平面の交点が床の外なら <see cref="PlacementTargetKind.NotPlaceable"/>。</summary>
        [Test]
        public void Resolve_FloorPlane_OutsideFloor_IsNotPlaceable()
        {
            // z = 10 で交わるレイ。±2m の床の外。
            var ray = new Ray(new Vector3(0f, 1.5f, 0f), new Vector3(0f, -0.15f, 1f).normalized);

            PlacementTarget target = BlockPlacementPlanner.Resolve(
                ray, PlacementProbe.Miss, Frame, PlacementMode.Place, SmallFloor(), Blocks(), OneCell);

            Assert.AreEqual(PlacementTargetKind.NotPlaceable, target.Kind);
            Assert.AreEqual(PlacementRejection.NotOnFloorOrAdjacent, target.Rejection);
            Assert.IsFalse(target.HasPlacement);
        }

        // ------------------------------------------------------------------
        // 重なり / はみ出し
        // ------------------------------------------------------------------

        /// <summary>既存ブロックと同じセルは <see cref="PlacementRejection.OverlapsExistingBlock"/>。</summary>
        [Test]
        public void Resolve_OverlappingBlock_IsNotPlaceable()
        {
            var ray = new Ray(new Vector3(0.25f, 1.5f, 0.25f), Vector3.down);
            var probe = PlacementProbe.Surface(new Vector3(0.25f, 0f, 0.25f), Vector3.up);

            PlacementTarget target = BlockPlacementPlanner.Resolve(
                ray, probe, Frame, PlacementMode.Place, SmallFloor(), Blocks(Block(0, 0, 0)), OneCell);

            Assert.AreEqual(PlacementTargetKind.NotPlaceable, target.Kind);
            Assert.AreEqual(PlacementRejection.OverlapsExistingBlock, target.Rejection);
        }

        /// <summary>
        /// 寸法が床からはみ出す（4 隅の一部だけ内側）なら
        /// <see cref="PlacementRejection.FootprintOutOfFloor"/>。
        /// </summary>
        /// <remarks>
        /// ±2m の床の縁（x = 2.0）をまたぐよう、<c>cell=(3,0,0)</c>・幅 2 セル
        /// （x は [1.5, 2.5)）を作る。<b>境界上は内側</b>なので、内側数は 2 になる。
        /// </remarks>
        [Test]
        public void Resolve_FootprintStraddlingFloorEdge_IsNotPlaceable()
        {
            GridFrame frame = Frame;
            FloorRegion floor = SmallFloor();
            var cell = new Int3(3, 0, 0);
            var size = new Int3(2, 1, 1);

            // 前提の確認: 4 隅のうち 2 つだけが内側（境界は内側）。
            Assert.AreEqual(2, floor.CountFootprintCornersInside(frame, cell, size),
                "前提が崩れている（このテストの対照条件）");

            var ray = new Ray(new Vector3(1.6f, 1.5f, 0.25f), Vector3.down);
            var probe = PlacementProbe.Surface(new Vector3(1.6f, 0f, 0.25f), Vector3.up);

            PlacementTarget target = BlockPlacementPlanner.Resolve(
                ray, probe, frame, PlacementMode.Place, floor, Blocks(), size);

            Assert.AreEqual(PlacementTargetKind.NotPlaceable, target.Kind);
            Assert.AreEqual(PlacementRejection.FootprintOutOfFloor, target.Rejection);
        }

        // ------------------------------------------------------------------
        // 積み上げ（面で接する）は通る
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>上面ヒット → 1 つ上は <c>adjacent</c> で通る</b>（wants.md の中核操作）。
        /// </summary>
        /// <remarks>
        /// 床の外に出る「ブロックに接する配置」を許可する（ユーザー決定 2026-11-30）ことの回帰。
        /// 床は「ブロックの下だけ」に置き、その上へ積む。
        /// </remarks>
        [Test]
        public void Resolve_StackOnExistingBlock_PassesByAdjacency()
        {
            // セル (0,0,0) だけを覆う床（ブロックと同じ広さ）。積む先 (0,1,0) は床の外。
            FloorRegion tightFloor = FloorRegion.Create(0f, new[]
            {
                new Vector2(-0.5f, -0.5f), new Vector2(0.5f, -0.5f), new Vector2(0.5f, 0.5f), new Vector2(-0.5f, 0.5f)
            });

            var blocks = Blocks(Block(0, 0, 0));

            var ray = new Ray(new Vector3(0.25f, 1.5f, 0.25f), Vector3.down);
            var probe = PlacementProbe.Block(new Vector3(0.25f, 0.5f, 0.25f), Vector3.up, 0);

            PlacementTarget target = BlockPlacementPlanner.Resolve(
                ray, probe, Frame, PlacementMode.Place, tightFloor, blocks, OneCell);

            Assert.AreEqual(PlacementTargetKind.BlockFace, target.Kind, "積み上げは通る");
            Assert.AreEqual(new Int3(0, 1, 0), target.Cell);
            Assert.AreEqual(PlacementRejection.None, target.Rejection);
            Assert.IsTrue(target.HasPlacement);
        }

        /// <summary>
        /// 床の外でも<b>面で接していなければ</b>置けない（I31 / I32）。
        /// </summary>
        /// <remarks>
        /// <c>SurfaceOffsetMeters</c>（1mm）でずらしてからスナップするので、床の縁ちょうどを
        /// 指すと 1 セル外へ出る。ここでは十分外側（z = 3.5m → セル 7）を指す。
        /// </remarks>
        [Test]
        public void Resolve_OutsideFloor_NotAdjacent_IsNotPlaceable()
        {
            // 床は原点付近（±2m）だけ。ブロックは遠く（セル (20,0,20)）に置いてある。
            var blocks = Blocks(Block(20, 0, 20));

            var ray = new Ray(new Vector3(0.25f, 1.5f, 0.25f), Vector3.forward);
            var probe = PlacementProbe.Surface(new Vector3(0.25f, 0f, 3.5f), Vector3.up);

            PlacementTarget target = BlockPlacementPlanner.Resolve(
                ray, probe, Frame, PlacementMode.Place, SmallFloor(), blocks, OneCell);

            Assert.AreEqual(PlacementTargetKind.NotPlaceable, target.Kind);
            Assert.AreEqual(PlacementRejection.NotOnFloorOrAdjacent, target.Rejection);
            Assert.AreEqual(new Int3(0, 0, 7), target.Cell, "z=3.5 → floor(3.5/0.5) = 7");
        }

        // ------------------------------------------------------------------
        // 削除は床判定を通さない
        // ------------------------------------------------------------------

        /// <summary>削除は床の外にあるブロックも消せる（床判定を通さない）。</summary>
        [Test]
        public void Resolve_DeleteMode_IgnoresFloor()
        {
            FloorRegion farFloor = FloorRegion.Fallback(new Vector3(100f, 0f, 100f));

            var ray = new Ray(new Vector3(0f, 1.5f, 0f), Vector3.forward);
            var probe = PlacementProbe.Block(new Vector3(0.25f, 0.25f, 0.25f), Vector3.up, 3);

            PlacementTarget target = BlockPlacementPlanner.Resolve(
                ray, probe, Frame, PlacementMode.Delete, farFloor, Blocks(Block(0, 0, 0)), OneCell);

            Assert.AreEqual(PlacementTargetKind.ExistingBlock, target.Kind, "床の外でも削除できる");
            Assert.IsTrue(target.IsDeletion);
            Assert.AreEqual(PlacementRejection.None, target.Rejection);
        }

        // ------------------------------------------------------------------
        // PlacementTarget の契約
        // ------------------------------------------------------------------

        /// <summary>4 引数のコンストラクタは従来どおり使える（<c>Rejection</c> は <c>None</c>）。</summary>
        [Test]
        public void PlacementTarget_FourArgumentConstructor_DefaultsToNoneRejection()
        {
            var target = new PlacementTarget(PlacementTargetKind.WorldSurface, Vector3.one, Int3.Zero, -1);

            Assert.AreEqual(PlacementRejection.None, target.Rejection);
            Assert.IsTrue(target.HasPlacement);
            Assert.IsFalse(target.IsBlockedByRule);
        }

        /// <summary><c>NotPlaceable</c> は <see cref="PlacementTarget.HasPlacement"/> から外れる。</summary>
        [Test]
        public void PlacementTarget_NotPlaceable_IsNotAPlacement()
        {
            var target = new PlacementTarget(
                PlacementTargetKind.NotPlaceable, Vector3.one, Int3.Zero, -1,
                PlacementRejection.FootprintOutOfFloor);

            Assert.IsFalse(target.HasPlacement);
            Assert.IsTrue(target.IsBlockedByRule);
            Assert.IsFalse(target.IsDeletion);
            Assert.AreEqual(PlacementRejection.FootprintOutOfFloor, target.Rejection);
        }

        /// <summary><c>NotPlaceable</c> に理由を渡し忘れても例外を出さない（既定 <c>None</c>）。</summary>
        [Test]
        public void PlacementTarget_NotPlaceableWithoutReason_DoesNotThrow()
        {
            PlacementTarget target = default;
            Assert.DoesNotThrow(
                () => target = new PlacementTarget(PlacementTargetKind.NotPlaceable, Vector3.zero, Int3.Zero, -1));

            Assert.AreEqual(PlacementRejection.None, target.Rejection);
            Assert.IsTrue(target.IsBlockedByRule);
        }

        /// <summary>enum の値は詰めない（ログ互換）。</summary>
        [Test]
        public void PlacementTargetKind_ValuesAreStable()
        {
            Assert.AreEqual(0, (int)PlacementTargetKind.None);
            Assert.AreEqual(1, (int)PlacementTargetKind.WorldSurface);
            Assert.AreEqual(2, (int)PlacementTargetKind.FloorPlane);
            Assert.AreEqual(3, (int)PlacementTargetKind.Air, "Air の値は詰めない（ログ互換）");
            Assert.AreEqual(4, (int)PlacementTargetKind.ExistingBlock);
            Assert.AreEqual(5, (int)PlacementTargetKind.BlockFace);
            Assert.AreEqual(6, (int)PlacementTargetKind.NotPlaceable);
        }
    }
}
