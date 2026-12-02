namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.App.Interaction;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using Mrocks.Core.Session;
    using Mrocks.Core.Spec;
    using Mrocks.Tests.EditMode.Fakes;

    /// <summary>
    /// レイ → スナップ → <see cref="WorldSession.TryAddBlock"/> の一連（設計 03 §1.6）。
    /// </summary>
    /// <remarks>
    /// <see cref="BlockPlacementController"/> は <see cref="MonoBehaviour"/> なので、
    /// 判定部分（<see cref="BlockPlacementPlanner"/>）を EditMode で厚く固定する（設計 04 §3.1）。
    /// </remarks>
    [TestFixture]
    [Category("Placement")]
    public sealed class BlockPlacementTests
    {
        private WorldSession _session;
        private GridFrame _frame;

        [SetUp]
        public void SetUp()
        {
            _frame = new GridFrame { Origin = Vector3.zero, YawDegrees = 0f };

            _session = new WorldSession();
            _session.BeginNew(new WorldData
            {
                Id = "w-test",
                DisplayName = "Test",
                Frame = _frame
            });
        }

        // ------------------------------------------------------------------
        // 手順 3: レイキャストのフォールバック
        // ------------------------------------------------------------------

        /// <summary>コライダーに当たったらその点を採用する（手順 4a）。</summary>
        [Test]
        public void Resolve_UsesColliderHit_WhenHitExists()
        {
            var ray = new Ray(new Vector3(0f, 1.5f, 0f), Vector3.forward);

            PlacementTarget target = BlockPlacementPlanner.Resolve(
                ray, PlacementProbe.Surface(new Vector3(0f, 0f, 2.26f)), _frame);

            Assert.AreEqual(PlacementTargetKind.WorldSurface, target.Kind);
            Assert.AreEqual(new Int3(0, 0, 4), target.Cell, "(0,0,2.26) → floor(2.26/0.5) = 4");
        }

        /// <summary>当たらなければレイと床平面（y=0）の交点（手順 4b）。</summary>
        [Test]
        public void Resolve_FallsBackToFloorPlane_WhenNoHit()
        {
            // 原点 (0, 1.5, 0) から真下 45° で、y=0 と交わるのは z = 1.5。
            var ray = new Ray(new Vector3(0f, 1.5f, 0f), new Vector3(0f, -1f, 1f).normalized);

            PlacementTarget target = BlockPlacementPlanner.Resolve(ray, PlacementProbe.Miss, _frame);

            Assert.AreEqual(PlacementTargetKind.FloorPlane, target.Kind);
            Assert.AreEqual(0f, target.Point.y, 1e-4f, "床平面の交点は y = 0");
            Assert.AreEqual(3, target.Cell.Z, "z=1.5 → floor(1.5/0.5) = 3");
        }

        /// <summary>
        /// <b>I50:</b> 「床平面」は <c>frame.Origin.y</c>。<c>0f</c> をハードコードしない。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>床が y=0 に無い部屋でしか区別できない。</b><c>Origin.y == 0</c> の部屋では
        /// 「<c>Origin.y</c> を使う」「<c>0f</c> を使う」の結果が同じになるので、
        /// このテストは<b>意図的に <c>Origin.y != 0</c></b> で書く（設計 04 §3.6 (a)）。
        /// </para>
        /// <para>
        /// <b>修正前は <c>0f</c> だった</b>ので、床が 0.80m にある部屋では交点が現実の床より
        /// 0.80m 下になり、そこからスナップしたブロックが沈んだ（<c>findings.md</c> §30）。
        /// </para>
        /// </remarks>
        [Test]
        public void Resolve_FloorPlane_UsesFrameOriginY()
        {
            var frame = new GridFrame { Origin = new Vector3(0f, 0.80f, 0f), YawDegrees = 0f };

            // 原点 (0, 1.5, 0) から真下 45°。床平面 y = 0.80 と交わるのは z = 0.7。
            var ray = new Ray(new Vector3(0f, 1.5f, 0f), new Vector3(0f, -1f, 1f).normalized);

            PlacementTarget target = BlockPlacementPlanner.Resolve(ray, PlacementProbe.Miss, frame);

            Assert.AreEqual(PlacementTargetKind.FloorPlane, target.Kind);
            Assert.AreEqual(0.80f, target.Point.y, 1e-4f, "床平面は frame.Origin.y（0f ではない）");
            Assert.AreEqual(1, target.Cell.Z, "z = 0.7 → floor(0.7/0.5) = 1");

            // 配置されるブロックの底面も現実の床に来る。
            Assert.AreEqual(0.80f, frame.CellMinToWorld(target.Cell).y, 1e-5f, "ブロックの底面は現実の床");
        }

        /// <summary>
        /// <b>床とも交差しないレイは「配置先なし」</b>（旧「空中配置」は廃止）。
        /// </summary>
        /// <remarks>
        /// ユーザー決定 2026-11-30「配置は検出した床面と、配置したブロックに接する場所に限定する」で
        /// <c>origin + forward * 3m</c> の空中配置は要件から外れた（設計 03 §1.6.6.2 / 不変条件 I30）。
        /// </remarks>
        [Test]
        public void Resolve_NoHitNoFloorIntersection_ReturnsNone()
        {
            var ray = new Ray(new Vector3(0f, 1.5f, 0f), Vector3.up);

            PlacementTarget target = BlockPlacementPlanner.Resolve(ray, PlacementProbe.Miss, _frame);

            Assert.AreEqual(PlacementTargetKind.None, target.Kind, "空を向いたレイは配置先を作らない");
            Assert.IsFalse(target.HasPlacement);
            Assert.IsFalse(target.IsBlockedByRule, "「置けない」ではなく「配置先が無い」");
        }

        /// <summary>
        /// 原点 (0,0,0) のレイは未初期化として弾く（Phase 4-A の懸念 2）。
        /// </summary>
        [Test]
        public void Resolve_RejectsUninitializedRay()
        {
            var ray = new Ray(Vector3.zero, Vector3.forward);

            PlacementTarget target = BlockPlacementPlanner.Resolve(ray, PlacementProbe.Miss, _frame);

            Assert.AreEqual(PlacementTargetKind.None, target.Kind, "起動直後のレイで配置先を作らない");
            Assert.IsFalse(target.HasPlacement);
            Assert.IsFalse(BlockPlacementPlanner.IsRayUsable(ray));
        }

        /// <summary>方向がゼロのレイも弾く。</summary>
        [Test]
        public void Resolve_RejectsZeroDirection()
        {
            var ray = new Ray(new Vector3(0f, 1.5f, 0f), Vector3.zero);

            Assert.IsFalse(BlockPlacementPlanner.IsRayUsable(ray));
            Assert.AreEqual(PlacementTargetKind.None, BlockPlacementPlanner.Resolve(ray, PlacementProbe.Miss, _frame).Kind);
        }

        /// <summary>平面より上から上を向くレイは交点を作らない（後ろ向きは採用しない）。</summary>
        [Test]
        public void TryIntersectHorizontalPlane_RejectsBackwardRay()
        {
            // 原点 y=1.5（平面の上）から +Y 向き → t = (0-1.5)/1 = -1.5 &lt; 0。
            var ray = new Ray(new Vector3(0f, 1.5f, 0f), Vector3.up);

            Assert.IsFalse(
                BlockPlacementPlanner.TryIntersectHorizontalPlane(ray, 0f, out _),
                "t <= 0 は交点として扱わない");
        }

        /// <summary>平面の下から上へ突き抜けるレイは交点を作る（t &gt; 0）。</summary>
        [Test]
        public void TryIntersectHorizontalPlane_AcceptsRayThroughPlaneFromBelow()
        {
            var ray = new Ray(new Vector3(0f, -1f, 0f), Vector3.up);

            Assert.IsTrue(BlockPlacementPlanner.TryIntersectHorizontalPlane(ray, 0f, out Vector3 point));
            Assert.AreEqual(0f, point.y, 1e-4f);
            Assert.AreEqual(new Vector3(0f, 0f, 0f), point);
        }

        /// <summary>レイが床と平行なら交点なし（0 除算しない）。</summary>
        [Test]
        public void TryIntersectHorizontalPlane_RejectsParallelRay()
        {
            var ray = new Ray(new Vector3(0f, 0f, 0f), Vector3.forward);

            Assert.IsFalse(BlockPlacementPlanner.TryIntersectHorizontalPlane(ray, 0f, out _));
        }

        /// <summary>原点が動いた（原点再設定）フレームでは新しい原点でスナップする。</summary>
        [Test]
        public void Resolve_UsesFrameOrigin()
        {
            var movedFrame = new GridFrame { Origin = new Vector3(10f, 0f, 0f), YawDegrees = 0f };
            var ray = new Ray(new Vector3(10f, 1.5f, 0f), Vector3.down);

            PlacementTarget target = BlockPlacementPlanner.Resolve(ray, PlacementProbe.Miss, movedFrame);

            Assert.AreEqual(0, target.Cell.X, "新原点の真下は x=0");
            Assert.AreEqual(0, target.Cell.Z);
        }

        // ------------------------------------------------------------------
        // 手順 4: スナップ → セッションへの追加
        // ------------------------------------------------------------------

        /// <summary>レイのヒット点 → スナップ → セッション追加の一連（設計 03 §1.6 の手順 4〜7）。</summary>
        [Test]
        public void Ray_Hit_Snap_Then_Add_AddsOneBlock()
        {
            var source = new FakeBlockRaySource("right-controller", new Vector3(0f, 1.5f, 0f), Vector3.forward);
            var ray = source.Ray;

            // 床の上の点 (0.74, 0, 1.26) を指したことにする。
            PlacementTarget target = BlockPlacementPlanner.Resolve(
                ray, PlacementProbe.Surface(new Vector3(0.74f, 0f, 1.26f)), _frame);

            var block = new BlockData(target.Cell, new Int3(1, 1, 1), BlockColorId.Green, 100);

            Assert.IsTrue(_session.TryAddBlock(block, out string reason), reason);
            Assert.AreEqual(1, _session.World.BlockCount);
            Assert.AreEqual(new Int3(1, 0, 2), _session.World.Blocks[0].Cell, "(0.74,0,1.26) → (1,0,2)");
        }

        /// <summary>同じセルへ 2 回置くと拒否される（I5・設計 02 §4）。</summary>
        [Test]
        public void Add_SameCell_Twice_IsRejected()
        {
            var cell = new Int3(0, 0, 0);

            Assert.IsTrue(_session.TryAddBlock(new BlockData(cell, new Int3(1, 1, 1), BlockColorId.Green, 100), out _));
            Assert.IsFalse(_session.TryAddBlock(new BlockData(cell, new Int3(1, 1, 1), BlockColorId.Red, 100), out string reason));

            Assert.AreEqual(1, _session.World.BlockCount, "重複は増えない");

            // 理由の文言は PlacementRejectionLabel 側で固定済み（設計 05 §9.3）。
            // ここは「拒否された理由が説明されている」ことだけを見る。
            Assert.IsFalse(string.IsNullOrEmpty(reason), "拒否理由が空（無言で失敗させない）");
        }

        /// <summary>床下を指すとクランプされ、cell.Y >= 0 になる（設計 02 §2.2）。</summary>
        [Test]
        public void Resolve_ClampsToFloor()
        {
            var ray = new Ray(new Vector3(0f, 1.5f, 0f), new Vector3(0f, -1f, 0.1f).normalized);

            PlacementTarget target = BlockPlacementPlanner.Resolve(
                ray, PlacementProbe.Surface(new Vector3(0.3f, -0.2f, 0.1f)), _frame);

            Assert.AreEqual(0, target.Cell.Y, "床下は 0 にクランプ");
            Assert.IsTrue(
                _session.TryAddBlock(new BlockData(target.Cell, new Int3(1, 1, 1), BlockColorId.Green, 100), out _),
                "クランプ後は有効なブロックになる");
        }

        /// <summary>応答のサイズ (2,1,1) でも最小コーナー基準で配置できる（設計 02 §2.2 の注記）。</summary>
        [Test]
        public void Add_MultiCellBlock_UsesMinCorner()
        {
            var target = new BlockData(new Int3(2, 0, 0), new Int3(2, 1, 1), BlockColorId.Cyan, 60);

            Assert.IsTrue(_session.TryAddBlock(target, out string reason), reason);

            BlockData stored = _session.World.Blocks[0];
            Assert.AreEqual(new Int3(2, 0, 0), stored.Cell, "中心合わせしない（+X/+Y/+Z へ伸ばす）");
            Assert.AreEqual(60, stored.AlphaPercent);
        }

        // ------------------------------------------------------------------
        // 積み上げ（ユーザー決定 2026-11-29 / レビュー B-2）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>配置モードで既存ブロックの上面に当たったら、1 つ上のセルへ配置する</b>（削除しない）。
        /// </summary>
        /// <remarks>
        /// <c>wants.md</c> の中核操作（Minecraft の積み上げ）。旧実装はこれを削除にしていたため、
        /// 積もうとするとブロックが消えた（レビュー B-2）。
        /// 床 1 個の上（cell=(0,0,0), size=(1,1,1)）に置いたブロックの上面は y=0.5。
        /// </remarks>
        [Test]
        public void Resolve_BlockTopFace_PlacesOneCellAbove()
        {
            _session.TryAddBlock(
                new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.Green, 100), out _);

            // 真上から下向きのレイで、ブロックの上面 (0.25, 0.5, 0.25) に当たった。
            var ray = new Ray(new Vector3(0.25f, 1.5f, 0.25f), Vector3.down);
            PlacementProbe probe = PlacementProbe.Block(
                new Vector3(0.25f, 0.5f, 0.25f), Vector3.up, blockIndex: 0);

            PlacementTarget target = BlockPlacementPlanner.Resolve(
                ray, probe, _frame, PlacementMode.Place);

            Assert.AreEqual(PlacementTargetKind.BlockFace, target.Kind, "ブロック面への配置");
            Assert.IsFalse(target.IsDeletion, "配置モードでは削除しない");
            Assert.AreEqual(-1, target.ExistingBlockIndex, "削除対象は無い");
            Assert.AreEqual(new Int3(0, 1, 0), target.Cell, "上面 → 1 つ上");
            Assert.IsTrue(target.HasPlacement);

            // 実際に積める（重複判定で弾かれない）。
            Assert.IsTrue(
                _session.TryAddBlock(
                    new BlockData(target.Cell, new Int3(1, 1, 1), BlockColorId.Red, 100), out string reason),
                reason);
            Assert.AreEqual(2, _session.World.BlockCount, "消えずに 2 個になる");
        }

        /// <summary>既存ブロックの側面に当たったら横のセルへ配置する。</summary>
        [Test]
        public void Resolve_BlockSideFace_PlacesBeside()
        {
            // 原点側の面（z = 0 側）を外向き -Z から指す。
            var ray = new Ray(new Vector3(0.25f, 0.25f, -1f), Vector3.forward);
            PlacementProbe probe = PlacementProbe.Block(
                new Vector3(0.25f, 0.25f, 0f), Vector3.back, blockIndex: 0);

            PlacementTarget target = BlockPlacementPlanner.Resolve(
                ray, probe, _frame, PlacementMode.Place);

            Assert.AreEqual(PlacementTargetKind.BlockFace, target.Kind);
            Assert.AreEqual(new Int3(0, 0, -1), target.Cell, "手前側の隣セル");
            Assert.IsFalse(target.IsDeletion);
        }

        /// <summary>
        /// <b>レイと法線の内積が正なら法線を反転する</b>（裏面ヒットで手前へずらさない）。
        /// </summary>
        [Test]
        public void FacingNormal_FlipsWhenRayAndNormalAgree()
        {
            var ray = new Ray(new Vector3(0f, 1.5f, 0f), Vector3.down);

            // 正しい上面ヒット: 法線 +Y、レイは -Y → 内積 -1（そのまま）。
            Assert.AreEqual(Vector3.up, BlockPlacementPlanner.FacingNormal(ray, Vector3.up));

            // 裏面ヒット（法線が下向き = レイと同じ向き）→ 反転して上向きに戻す。
            Assert.AreEqual(Vector3.up, BlockPlacementPlanner.FacingNormal(ray, Vector3.down),
                "レイと法線の内積が正なら反転する");
        }

        /// <summary>削除モードで既存ブロックに当たったら削除対象になる。</summary>
        [Test]
        public void Resolve_DeleteMode_BlockHit_IsDeletion()
        {
            var ray = new Ray(new Vector3(0f, 1.5f, 0f), Vector3.forward);
            PlacementProbe probe = PlacementProbe.Block(
                new Vector3(0.25f, 0.25f, 0.25f), Vector3.up, blockIndex: 3);

            PlacementTarget target = BlockPlacementPlanner.Resolve(
                ray, probe, _frame, PlacementMode.Delete);

            Assert.AreEqual(PlacementTargetKind.ExistingBlock, target.Kind);
            Assert.IsTrue(target.IsDeletion);
            Assert.IsFalse(target.HasPlacement, "削除は配置ではない");
            Assert.AreEqual(3, target.ExistingBlockIndex);
        }

        /// <summary>削除モードで何も無いところを指しても何もしない（誤爆しない）。</summary>
        [Test]
        public void Resolve_DeleteMode_NoBlockHit_DoesNothing()
        {
            var ray = new Ray(new Vector3(0f, 1.5f, 0f), Vector3.forward);

            // 床（ブロック以外）に当たった。
            PlacementTarget surface = BlockPlacementPlanner.Resolve(
                ray, PlacementProbe.Surface(new Vector3(0f, 0f, 2f), Vector3.up), _frame, PlacementMode.Delete);

            Assert.AreEqual(PlacementTargetKind.None, surface.Kind, "削除モードで床を指しても何もしない");

            // 何にも当たらなかった。
            PlacementTarget miss = BlockPlacementPlanner.Resolve(
                ray, PlacementProbe.Miss, _frame, PlacementMode.Delete);

            Assert.AreEqual(PlacementTargetKind.None, miss.Kind, "削除モードでは床 / 空中へ配置しない");
        }

        /// <summary>既定のモードは配置（安全側）。旧来の「ヒット＝削除」に戻っていないこと。</summary>
        [Test]
        public void Resolve_DefaultsToPlace_NotDelete()
        {
            var ray = new Ray(new Vector3(0.25f, 1.5f, 0.25f), Vector3.down);
            PlacementProbe probe = PlacementProbe.Block(
                new Vector3(0.25f, 0.5f, 0.25f), Vector3.up, blockIndex: 0);

            PlacementTarget target = BlockPlacementPlanner.Resolve(ray, probe, _frame);

            Assert.IsFalse(target.IsDeletion, "既定は配置（引数省略で削除しない）");
            Assert.AreEqual(PlacementTargetKind.BlockFace, target.Kind);
        }

        /// <summary>ブロック以外の面（床）は従来どおり当たった点をスナップする。</summary>
        [Test]
        public void Resolve_SurfaceHit_StaysOnSameCell()
        {
            var ray = new Ray(new Vector3(0f, 1.5f, 0f), Vector3.forward);

            PlacementTarget target = BlockPlacementPlanner.Resolve(
                ray, PlacementProbe.Surface(new Vector3(0f, 0f, 2.26f), Vector3.up), _frame,
                PlacementMode.Place);

            Assert.AreEqual(PlacementTargetKind.WorldSurface, target.Kind);
            Assert.AreEqual(new Int3(0, 0, 4), target.Cell, "(0,0,2.26) → floor(2.26/0.5) = 4");
        }

        /// <summary>削除 → 再描画でブロックが減る（<see cref="WorldSession.TryRemoveBlockAt"/>）。</summary>
        [Test]
        public void Delete_RemovesBlock()
        {
            _session.TryAddBlock(new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.Green, 100), out _);
            _session.TryAddBlock(new BlockData(new Int3(2, 0, 0), new Int3(1, 1, 1), BlockColorId.Red, 100), out _);

            Assert.IsTrue(_session.TryRemoveBlockAt(0));
            Assert.AreEqual(1, _session.World.BlockCount);
            Assert.AreEqual(new Int3(2, 0, 0), _session.World.Blocks[0].Cell, "残ったのは 2 個目");

            Assert.IsFalse(_session.TryRemoveBlockAt(5), "範囲外は false");
        }

        /// <summary>UI 上ではトリガーが消費されて捨てられ、ブロックが増えない（I2・受け入れ条件 5）。</summary>
        [Test]
        public void TriggerOverUI_DoesNotAddBlock()
        {
            var source = new FakeBlockRaySource("right-controller", new Vector3(0f, 1.5f, 0f), Vector3.forward);
            var selector = new BlockRaySelector(
                new Mrocks.Core.Contracts.IBlockRaySource[] { source },
                System.Array.Empty<Mrocks.Core.Contracts.IBlockRaySource>());

            selector.Tick(0f);

            source.IsOverUI = true;
            source.Press();

            // BlockRayController（MonoBehaviour）はここを通す。UI 上では配置しない。
            Assert.IsFalse(selector.TryConsumePlacementTrigger(out var consumed));
            Assert.IsNull(consumed);

            Assert.AreEqual(0, _session.World.BlockCount, "UI 上の押下ではブロックが増えない");
            Assert.AreEqual(0, source.RemainingTriggerCount, "トリガーは消費済み");

            // UI を外れても、さっきの押下が遅れて配置されない。
            source.IsOverUI = false;
            selector.Tick(0.1f);

            Assert.IsFalse(selector.TryConsumePlacementTrigger(out _));
            Assert.AreEqual(0, _session.World.BlockCount);
        }

        /// <summary>UI 上でなければ同じ一連でブロックが 1 個増える（対照実験）。</summary>
        [Test]
        public void TriggerOffUI_AddsOneBlock()
        {
            var source = new FakeBlockRaySource("right-controller", new Vector3(0f, 1.5f, 0f), Vector3.forward);
            var selector = new BlockRaySelector(
                new Mrocks.Core.Contracts.IBlockRaySource[] { source },
                System.Array.Empty<Mrocks.Core.Contracts.IBlockRaySource>());

            selector.Tick(0f);
            source.Press();

            Assert.IsTrue(selector.TryConsumePlacementTrigger(out var triggered));
            Assert.AreEqual(source, triggered);

            PlacementTarget target = BlockPlacementPlanner.Resolve(
                triggered.Ray, PlacementProbe.Miss, _frame);

            Assert.IsTrue(
                _session.TryAddBlock(new BlockData(target.Cell, new Int3(1, 1, 1), BlockColorId.Green, 100), out string reason),
                reason);

            Assert.AreEqual(1, _session.World.BlockCount);
        }

        /// <summary>消費セマンティクス: 同じフレームで 2 回呼ぶと 2 回目は false（I1）。</summary>
        [Test]
        public void ConsumeTrigger_IsSingleUse()
        {
            var source = new FakeBlockRaySource("right-controller", new Vector3(0f, 1.5f, 0f), Vector3.forward);
            var selector = new BlockRaySelector(
                new Mrocks.Core.Contracts.IBlockRaySource[] { source },
                System.Array.Empty<Mrocks.Core.Contracts.IBlockRaySource>());

            selector.Tick(0f);
            source.Press();

            Assert.IsTrue(selector.TryConsumePlacementTrigger(out _));
            Assert.IsFalse(selector.TryConsumePlacementTrigger(out _));
        }
    }
}
