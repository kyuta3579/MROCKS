namespace Mrocks.Tests.EditMode
{
    using System.Collections.Generic;
    using System.IO;
    using NUnit.Framework;
    using Mrocks.App.Lifecycle;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using Mrocks.Core.Session;
    using Mrocks.Core.Storage;
    using Mrocks.Platform;

    /// <summary>
    /// 「保存せずに終了」で破棄したワールドのオートセーブを消すこと（レビュー指摘 FIX-D）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>塞ぐ再現筋:</b>
    /// </para>
    /// <code>
    /// 1. ブロックを置く → UnsavedChangesWatcher が worlds とは別に autosave/w-1.autosave.json を書く
    /// 2. 「保存せずに終了」→ DiscardChanges() → StartupMenu
    /// 3. AppRoot.PromptRestoreAutosaveIfAny が「いま破棄した変更」を
    ///    「復元しますか？」と提示する（ユーザーは捨てたつもり）
    /// </code>
    /// <para>
    /// <b>消すのは 1 ワールド分だけ。</b>ディレクトリごと消す / 「最新の 1 件」を推測で消す実装にすると、
    /// 別のワールドで作業中のオートセーブが巻き添えで消える（それも「無言で失われる」不具合）。
    /// </para>
    /// <para>
    /// <b>なぜ <see cref="AutosaveCleanup"/> を切り出したか:</b><see cref="Mrocks.App.Bootstrap.AppRoot"/>
    /// は <c>MonoBehaviour</c> で EditMode では <c>Awake</c> が完全に走らない。破棄の副作用のうち
    /// ファイル操作だけを純ロジックへ出し、<b>本番とテストが同じ実装</b>を通す
    /// （B-1 の教訓: テスト専用の別実装を書いたら意味が無い）。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Lifecycle")]
    public sealed class DiscardAutosaveCleanupTests
    {
        private string _root;
        private WorldRepository _repository;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(
                Path.GetTempPath(), "MROCKS-discard-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);

            _repository = new WorldRepository(_root, SystemWorldClock.Instance);
            Assert.IsTrue(_repository.EnsureDirectories(out string error), error);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        }

        private static WorldData MakeWorld(string id, params Int3[] cells)
        {
            var world = new WorldData
            {
                Id = id,
                DisplayName = "Discard Target",
                Frame = GridFrame.Default,
                Blocks = new List<BlockData>()
            };

            for (int i = 0; i < cells.Length; i++)
            {
                world.Blocks.Add(new BlockData(cells[i], new Int3(1, 1, 1), BlockColorId.Red, 100));
            }

            return world;
        }

        // ------------------------------------------------------------------
        // 破棄 → オートセーブが消える
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>破棄したワールドのオートセーブが消える。</b>これが FIX-D の本体。
        /// </summary>
        [Test]
        public void Discard_DeletesThatWorldsAutosave()
        {
            _repository.SaveAutosave(MakeWorld("w-1", Int3.Zero), out _);

            string path = _repository.GetAutosavePath("w-1");
            Assert.IsTrue(File.Exists(path), "前提: 未保存の変更がオートセーブされている");

            // 「保存せずに終了」が確定した経路。AppRoot.OnDiscardApproved と同じ呼び方。
            WorldSession session = new WorldSession();
            session.BeginRestored(MakeWorld("w-1", Int3.Zero, new Int3(1, 0, 0)));
            session.DiscardChanges();

            Assert.IsTrue(AutosaveCleanup.TryDeleteForWorld(session.World.Id, _repository, out string error),
                error);

            Assert.IsFalse(File.Exists(path), "破棄したらオートセーブも消える");
            Assert.IsFalse(_repository.TryLoadAutosave("w-1", out _));
        }

        /// <summary>
        /// <b>残っても「復元しますか？」が出ない状態になっていること。</b>
        /// 削除単体ではなく、提示の対象が無くなったことまで見る。
        /// </summary>
        [Test]
        public void Discard_LeavesNothingToPromptForThatWorld()
        {
            _repository.SaveAutosave(MakeWorld("w-1", Int3.Zero), out _);

            Assert.IsTrue(AutosaveCleanup.TryDeleteForWorld("w-1", _repository, out _));

            // AppRoot.PromptRestoreAutosaveIfAny は autosave/*.autosave.json のうち
            // 最も新しい 1 件を提示する。それが w-1 しか無ければ、もう候補は無い。
            _repository.SaveAutosave(MakeWorld("w-1", Int3.Zero), out _);
            string path = _repository.GetAutosavePath("w-1");
            Assert.IsTrue(File.Exists(path));

            Assert.IsTrue(AutosaveCleanup.TryDeleteForWorld("w-1", _repository, out _));

            Assert.IsEmpty(
                Directory.GetFiles(_repository.AutosaveDirectory, "*.autosave.json"),
                "自動保存の候補が残っていない（次回起動で聞かれない）");
        }

        // ------------------------------------------------------------------
        // 巻き添えにしない
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>他のワールドのオートセーブを消さない。</b>「いま破棄したワールド」だけが対象。
        /// </summary>
        [Test]
        public void Discard_DoesNotDeleteOtherWorldsAutosave()
        {
            _repository.SaveAutosave(MakeWorld("w-1", Int3.Zero), out _);
            _repository.SaveAutosave(MakeWorld("w-2", Int3.Zero, new Int3(1, 0, 0)), out _);

            string keepPath = _repository.GetAutosavePath("w-2");
            Assert.IsTrue(File.Exists(keepPath), "前提: 別ワールドのオートセーブがある");

            Assert.IsTrue(AutosaveCleanup.TryDeleteForWorld("w-1", _repository, out string error), error);

            Assert.IsFalse(File.Exists(_repository.GetAutosavePath("w-1")), "対象は消える");
            Assert.IsTrue(File.Exists(keepPath), "別のワールドは巻き添えにしない");
            Assert.IsTrue(_repository.TryLoadAutosave("w-2", out WorldData kept),
                "別のワールドのオートセーブは読める");
            Assert.AreEqual(2, kept.BlockCount);
        }

        /// <summary>
        /// <b>ワールドの保存ファイル（<c>worlds/</c>）は触らない。</b>破棄はメモリ上の操作で、
        /// 保存済みファイルを消してはいけない。
        /// </summary>
        [Test]
        public void Discard_DoesNotDeleteSavedWorldFile()
        {
            WorldData world = MakeWorld("w-1", Int3.Zero);
            Assert.IsTrue(_repository.Save(world, out string saveError), saveError);
            _repository.SaveAutosave(world, out _);

            string worldPath = _repository.GetWorldPath("w-1");
            Assert.IsTrue(File.Exists(worldPath), "前提: 保存済みファイルがある");

            Assert.IsTrue(AutosaveCleanup.TryDeleteForWorld("w-1", _repository, out _));

            Assert.IsTrue(File.Exists(worldPath), "保存済みファイルは残る");
            Assert.IsTrue(_repository.Load("w-1").IsOk, "保存済みワールドは読める");
        }

        // ------------------------------------------------------------------
        // 何もしない条件（誤爆しない）
        // ------------------------------------------------------------------

        /// <summary><b>ID が空なら何もしない。</b>推測で消さない。</summary>
        [Test]
        public void EmptyWorldId_DeletesNothing()
        {
            _repository.SaveAutosave(MakeWorld("w-1", Int3.Zero), out _);

            Assert.IsTrue(AutosaveCleanup.TryDeleteForWorld(null, _repository, out string error), error);
            Assert.IsTrue(AutosaveCleanup.TryDeleteForWorld(string.Empty, _repository, out error), error);

            Assert.IsTrue(File.Exists(_repository.GetAutosavePath("w-1")),
                "対象が特定できないなら何も消さない");
        }

        /// <summary><b>repository が null でも落ちない。</b>起動前の経路で例外を出さない。</summary>
        [Test]
        public void NullRepository_DoesNotThrow()
        {
            Assert.IsTrue(AutosaveCleanup.TryDeleteForWorld("w-1", null, out string error));
            Assert.AreEqual(string.Empty, error);
        }

        /// <summary><b>オートセーブが無くても成功扱い。</b>二重削除で警告を出さない。</summary>
        [Test]
        public void MissingAutosave_IsTreatedAsSuccess()
        {
            Assert.IsTrue(AutosaveCleanup.TryDeleteForWorld("w-none", _repository, out string error));
            Assert.AreEqual(string.Empty, error);
        }
    }
}
