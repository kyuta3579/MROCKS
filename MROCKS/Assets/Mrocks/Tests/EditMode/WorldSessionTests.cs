namespace Mrocks.Tests.EditMode
{
    using System;
    using NUnit.Framework;
    using Mrocks.Core.Model;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Session;

    /// <summary>
    /// 編集中ワールドと未保存フラグ。設計 02 §4（指紋方式の IsDirty）。
    /// </summary>
    [TestFixture]
    [Category("Session")]
    public sealed class WorldSessionTests
    {
        private static WorldData NewWorld(string id = "w-test")
            => new WorldData
            {
                Id = id,
                DisplayName = "World 1",
                Frame = GridFrame.Default,
                CreatedUtc = "2026-11-28T08:00:00Z",
                ModifiedUtc = "2026-11-28T08:00:00Z"
            };

        private static BlockData Block(int x, int y, int z)
            => new BlockData(new Int3(x, y, z), new Int3(1, 1, 1), BlockColorId.Green, 100);

        [Test]
        public void NewSession_IsNotDirty()
        {
            var session = new WorldSession();
            session.BeginNew(NewWorld());

            Assert.IsFalse(session.IsDirty, "開始直後は未保存ではない");
            Assert.IsTrue(session.IsNew);
            Assert.AreEqual(0, session.World.BlockCount);
        }

        [Test]
        public void LoadedSession_IsNotDirty_AndNotNew()
        {
            var world = NewWorld();
            world.Blocks.Add(Block(0, 0, 0));

            var session = new WorldSession();
            session.BeginLoaded(world);

            Assert.IsFalse(session.IsDirty);
            Assert.IsFalse(session.IsNew);
            Assert.AreEqual(1, session.World.BlockCount);
        }

        [Test]
        public void AddBlock_MakesDirty()
        {
            var session = new WorldSession();
            session.BeginNew(NewWorld());

            Assert.IsTrue(session.TryAddBlock(Block(0, 0, 0), out string reason), reason);
            Assert.IsTrue(session.IsDirty, "ブロックを足したら未保存");
            Assert.AreEqual(1, session.World.BlockCount);
        }

        /// <summary>指紋方式の利点: 追加して削除すれば「差分なし」= 警告不要。</summary>
        [Test]
        public void AddThenRemove_ReturnsToClean()
        {
            var session = new WorldSession();
            session.BeginNew(NewWorld());

            Assert.IsTrue(session.TryAddBlock(Block(1, 0, 1), out string reason), reason);
            Assert.IsTrue(session.IsDirty);

            Assert.IsTrue(session.TryRemoveBlockAt(0));
            Assert.IsFalse(session.IsDirty, "元に戻ったら未保存ではない");
        }

        /// <summary>I5: 同一領域への重複配置は拒否され、ブロック数が増えない。</summary>
        [Test]
        public void DuplicateCell_IsRejected()
        {
            var session = new WorldSession();
            session.BeginNew(NewWorld());

            Assert.IsTrue(session.TryAddBlock(Block(2, 0, 3), out string first), first);
            int countAfterFirst = session.World.BlockCount;

            Assert.IsFalse(session.TryAddBlock(Block(2, 0, 3), out string duplicate), "I5: 重複は拒否");
            Assert.IsFalse(string.IsNullOrEmpty(duplicate), "理由が返る");
            Assert.AreEqual(countAfterFirst, session.World.BlockCount, "I5: 増えない");
        }

        /// <summary>サイズが違えば同じ最小コーナーでも別ブロック扱い。</summary>
        [Test]
        public void DifferentSize_SameCell_IsAllowed()
        {
            var session = new WorldSession();
            session.BeginNew(NewWorld());

            Assert.IsTrue(session.TryAddBlock(new BlockData(new Int3(0, 0, 0), new Int3(1, 1, 1), BlockColorId.Green, 100), out string a), a);
            Assert.IsTrue(session.TryAddBlock(new BlockData(new Int3(0, 0, 0), new Int3(2, 1, 2), BlockColorId.Red, 100), out string b), b);
            Assert.AreEqual(2, session.World.BlockCount);
        }

        /// <summary>
        /// <b>回帰 (FIX-4):</b> 追加した <see cref="BlockData"/> は呼び出し元のインスタンスを参照共有しない。
        /// </summary>
        /// <remarks>
        /// Phase 4 でプレビュー用インスタンスを使い回すと、配置済みブロックが後から書き換わり、
        /// 指紋が再計算されないまま内容だけ変わる（<see cref="WorldSession.IsDirty"/> が false のまま
        /// 変更が失われる）。クローンしてから保持することで防ぐ。
        /// </remarks>
        [Test]
        public void AddBlock_DoesNotShareCallerInstance()
        {
            var session = new WorldSession();
            session.BeginNew(NewWorld());

            var source = Block(0, 0, 0);
            Assert.IsTrue(session.TryAddBlock(source, out string reason), reason);

            Assert.AreNotSame(source, session.World.Blocks[0], "FIX-4: 同一インスタンスを保持しない");

            // 呼び出し元を書き換えてもワールド内のブロックは影響を受けない。
            source.Cell = new Int3(7, 0, 7);
            source.SizeCells = new Int3(3, 3, 3);
            source.Color = BlockColorId.Black;
            source.AlphaPercent = 10;

            var stored = session.World.Blocks[0];
            Assert.AreEqual(new Int3(0, 0, 0), stored.Cell, "FIX-4: cell は影響を受けない");
            Assert.AreEqual(new Int3(1, 1, 1), stored.SizeCells, "FIX-4: size は影響を受けない");
            Assert.AreEqual(BlockColorId.Green, stored.Color, "FIX-4: color は影響を受けない");
            Assert.AreEqual(100, stored.AlphaPercent, "FIX-4: alpha は影響を受けない");

            // 指紋も汚れていない（呼び出し元の書き換えでは IsDirty が立たない = 失われる変更が無い）。
            Assert.IsTrue(session.IsDirty, "追加自体で dirty にはなる");
        }

        /// <summary>
        /// <b>回帰 (FIX-4):</b> プレビュー用インスタンスを使い回して 2 個配置しても、1 個目は書き換わらない。
        /// </summary>
        [Test]
        public void AddBlock_ReusedPreviewInstance_KeepsEarlierBlocks()
        {
            var session = new WorldSession();
            session.BeginNew(NewWorld());

            // Phase 4 のプレビューを模す: 1 つのインスタンスを書き換えて使い回す。
            var preview = Block(0, 0, 0);
            Assert.IsTrue(session.TryAddBlock(preview, out string a), a);

            preview.Cell = new Int3(3, 0, 0);
            preview.Color = BlockColorId.Blue;
            Assert.IsTrue(session.TryAddBlock(preview, out string b), b);

            Assert.AreEqual(2, session.World.BlockCount);
            Assert.AreEqual(new Int3(0, 0, 0), session.World.Blocks[0].Cell, "FIX-4: 1 個目は元のセルのまま");
            Assert.AreEqual(BlockColorId.Green, session.World.Blocks[0].Color, "FIX-4: 1 個目は元の色のまま");
            Assert.AreEqual(new Int3(3, 0, 0), session.World.Blocks[1].Cell);
            Assert.AreEqual(BlockColorId.Blue, session.World.Blocks[1].Color);
        }

        [Test]
        public void InvalidBlock_IsRejected()
        {
            var session = new WorldSession();
            session.BeginNew(NewWorld());

            // 仕様外は「サイズ 7」（D5）。★Phase 23: 負の Cell.Y は有効になったので、
            // 位置ではなくサイズで仕様外を作る（設計 04 §3.6 (b)）。テストの意図（仕様外は拒否）は同じ。
            var invalid = new BlockData(new Int3(0, 0, 0), new Int3(7, 1, 1), BlockColorId.Green, 100);
            Assert.IsFalse(session.TryAddBlock(invalid, out string reason), "仕様外は拒否");
            Assert.IsFalse(string.IsNullOrEmpty(reason));
            Assert.AreEqual(0, session.World.BlockCount);
        }

        /// <summary>
        /// <b>Phase 23:</b> 負の <c>Cell.Y</c> は<b>有効なブロックとして受け入れる</b>。
        /// </summary>
        /// <remarks>
        /// 原点再設定で階段を上ると 1 階のブロックの <c>Cell.Y</c> は負になる（設計 02 §5.6 例 7）。
        /// ここで弾くと、<c>GridRebase</c> の結果を <c>TryAddBlock</c> 経由で戻す経路が壊れる。
        /// </remarks>
        [Test]
        public void NegativeCellY_IsAccepted()
        {
            var session = new WorldSession();
            session.BeginNew(NewWorld());

            var lowered = new BlockData(new Int3(0, -3, 0), new Int3(1, 1, 1), BlockColorId.Green, 100);
            Assert.IsTrue(session.TryAddBlock(lowered, out string reason), reason);
            Assert.AreEqual(new Int3(0, -3, 0), session.World.Blocks[0].Cell);
        }

        [Test]
        public void MarkSaved_ClearsDirty()
        {
            var session = new WorldSession();
            session.BeginNew(NewWorld());

            Assert.IsTrue(session.TryAddBlock(Block(0, 0, 0), out string reason), reason);
            Assert.IsTrue(session.IsDirty);

            session.MarkSaved();

            Assert.IsFalse(session.IsDirty, "保存後は未保存ではない");

            // さらに変更すると再び dirty。
            Assert.IsTrue(session.TryAddBlock(Block(1, 0, 0), out string second), second);
            Assert.IsTrue(session.IsDirty);
        }

        [Test]
        public void DiscardChanges_RestoresSavedState()
        {
            var session = new WorldSession();
            session.BeginNew(NewWorld());

            Assert.IsTrue(session.TryAddBlock(Block(0, 0, 0), out string a), a);
            session.MarkSaved();

            Assert.IsTrue(session.TryAddBlock(Block(1, 0, 0), out string b), b);
            Assert.AreEqual(2, session.World.BlockCount);

            session.DiscardChanges();

            Assert.AreEqual(1, session.World.BlockCount, "保存時の状態へ戻る");
            Assert.IsFalse(session.IsDirty);
        }

        /// <summary>DirtyChanged は値が変わったときだけ発火する。</summary>
        [Test]
        public void DirtyChanged_FiresOnlyOnTransition()
        {
            var session = new WorldSession();
            session.BeginNew(NewWorld());

            int fired = 0;
            session.DirtyChanged += () => fired++;

            // clean → dirty で 1 回。
            Assert.IsTrue(session.TryAddBlock(Block(0, 0, 0), out string a), a);
            Assert.AreEqual(1, fired, "clean → dirty で 1 回");

            // dirty のまま連続追加しても増えない。
            Assert.IsTrue(session.TryAddBlock(Block(1, 0, 0), out string b), b);
            Assert.IsTrue(session.TryAddBlock(Block(2, 0, 0), out string c), c);
            Assert.AreEqual(1, fired, "dirty のままなら発火しない");

            // dirty → clean で 1 回。
            session.MarkSaved();
            Assert.AreEqual(2, fired, "dirty → clean で 1 回");

            // clean のまま再保存しても発火しない。
            session.MarkSaved();
            Assert.AreEqual(2, fired, "clean のままなら発火しない");
        }

        [Test]
        public void Changed_FiresOnMutation()
        {
            var session = new WorldSession();
            session.BeginNew(NewWorld());

            int fired = 0;
            session.Changed += () => fired++;

            Assert.IsTrue(session.TryAddBlock(Block(0, 0, 0), out string a), a);
            Assert.AreEqual(1, fired);

            Assert.IsTrue(session.TryRemoveBlockAt(0));
            Assert.AreEqual(2, fired);

            // 拒否された操作では発火しない。
            Assert.IsFalse(session.TryRemoveBlockAt(5));
            Assert.AreEqual(2, fired);
        }

        /// <summary>原点再設定のように World を外部から直接書き換えた場合の通知経路。</summary>
        [Test]
        public void NotifyWorldMutated_DetectsExternalChange()
        {
            var session = new WorldSession();
            session.BeginNew(NewWorld());
            Assert.IsFalse(session.IsDirty);

            // 外部（GridRebase）が原点を書き換える。
            GridRebase.RebaseWorld(session.World, new UnityEngine.Vector3(0.30f, 0f, 0f));
            session.NotifyWorldMutated();

            Assert.IsTrue(session.IsDirty, "原点が変われば未保存");
        }

        [Test]
        public void TryRemoveBlockAt_OutOfRange_ReturnsFalse()
        {
            var session = new WorldSession();
            session.BeginNew(NewWorld());

            Assert.IsFalse(session.TryRemoveBlockAt(0), "空なら false");
            Assert.IsFalse(session.TryRemoveBlockAt(-1), "負の index は false");
        }

        [Test]
        public void Session_WithoutBegin_RejectsAdd()
        {
            var session = new WorldSession();
            Assert.IsNull(session.World);
            Assert.IsFalse(session.TryAddBlock(Block(0, 0, 0), out string reason));
            Assert.IsFalse(string.IsNullOrEmpty(reason));
        }

        [Test]
        public void Begin_Null_Throws()
        {
            var session = new WorldSession();
            Assert.Throws<ArgumentNullException>(() => session.BeginNew(null));
        }
    }
}
