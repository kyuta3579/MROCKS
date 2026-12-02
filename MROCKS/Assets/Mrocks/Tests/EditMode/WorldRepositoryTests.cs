namespace Mrocks.Tests.EditMode
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using NUnit.Framework;
    using Mrocks.Core.Model;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Storage;
    using Mrocks.Platform;
    using UnityEngine;
    using UnityEngine.TestTools;

    /// <summary>
    /// テスト用に時刻を固定する <see cref="IWorldClock"/>。
    /// </summary>
    public sealed class FakeWorldClock : IWorldClock
    {
        public DateTime Current { get; set; } = new DateTime(2026, 11, 28, 8, 30, 45, DateTimeKind.Utc);

        public DateTime UtcNow => Current;

        public string UtcNowIso8601()
            => Current.ToString(SystemWorldClock.Iso8601Format, System.Globalization.CultureInfo.InvariantCulture);

        public void AdvanceSeconds(int seconds)
        {
            Current = Current.AddSeconds(seconds);
        }
    }

    /// <summary>
    /// JSON 保存 / 読込 / 退避。設計 02 §3 と §7 の D7・D9・D10・D15。
    /// </summary>
    [TestFixture]
    [Category("Storage")]
    public sealed class WorldRepositoryTests
    {
        private string _rootPath;
        private WorldRepository _repository;
        private FakeWorldClock _clock;

        [SetUp]
        public void SetUp()
        {
            // P14: Application.persistentDataPath は使わない。
            _rootPath = Path.Combine(Path.GetTempPath(), "mrocks-tests", Guid.NewGuid().ToString("N"));
            _clock = new FakeWorldClock();
            _repository = new WorldRepository(_rootPath, _clock);

            Assert.IsTrue(_repository.EnsureDirectories(out string error), error);
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                if (Directory.Exists(_rootPath)) Directory.Delete(_rootPath, recursive: true);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[MROCKS tests] 一時ディレクトリの削除に失敗: {e.Message}");
            }
        }

        // ------------------------------------------------------------------
        // ヘルパ
        // ------------------------------------------------------------------

        private static WorldData SampleWorld(string id = "w-20261128-173045")
        {
            var world = new WorldData
            {
                Id = id,
                DisplayName = "World 1",
                Frame = new GridFrame { Origin = new Vector3(0f, 0f, 0f), YawDegrees = 0f },
                CreatedUtc = "2026-11-28T08:30:45Z",
                ModifiedUtc = "2026-11-28T09:12:03Z"
            };

            world.Blocks.Add(new BlockData(new Int3(0, 0, 0), new Int3(2, 1, 2), BlockColorId.Green, 100));
            world.Blocks.Add(new BlockData(new Int3(2, 0, 0), new Int3(1, 3, 1), BlockColorId.Red, 60));
            world.Blocks.Add(new BlockData(new Int3(-3, 0, -3), new Int3(6, 1, 6), BlockColorId.Cyan, 35));

            return world;
        }

        private string WriteRawWorldFile(string fileName, string json)
        {
            string path = Path.Combine(_repository.WorldsDirectory, fileName);
            File.WriteAllText(path, json);
            return path;
        }

        private int CountFiles(string directory, string pattern)
            => Directory.Exists(directory)
                ? Directory.GetFiles(directory, pattern, SearchOption.TopDirectoryOnly).Length
                : 0;

        // ------------------------------------------------------------------
        // D7: 保存往復
        // ------------------------------------------------------------------

        /// <summary>D7: 保存 → 読込で <see cref="WorldData"/> の全フィールドが一致する。</summary>
        [Test]
        public void SaveAndLoad_RoundTrip()
        {
            var original = SampleWorld();
            original.Frame = new GridFrame { Origin = new Vector3(1.234f, 0f, -2.5f), YawDegrees = 0f };

            Assert.IsTrue(_repository.Save(original, out string saveError), saveError);

            var result = _repository.Load(original.Id);
            Assert.AreEqual(LoadStatus.Ok, result.Status, result.Message);
            Assert.IsTrue(result.IsOk);
            Assert.IsNull(result.QuarantinePath, "正常読込では退避しない");

            var loaded = result.World;
            Assert.IsNotNull(loaded);

            Assert.AreEqual(original.Id, loaded.Id, "D7: id");
            Assert.AreEqual(original.DisplayName, loaded.DisplayName, "D7: displayName");
            Assert.AreEqual(original.BlockCount, loaded.BlockCount, "D7: ブロック数");
            Assert.AreEqual(original.CreatedUtc, loaded.CreatedUtc, "D7: createdUtc");
            Assert.AreEqual(1.234f, loaded.Frame.Origin.x, 1e-6f, "D7: origin.x（ミリメートル整数の往復）");
            Assert.AreEqual(0f, loaded.Frame.Origin.y, 1e-6f, "D7: origin.y");
            Assert.AreEqual(-2.5f, loaded.Frame.Origin.z, 1e-6f, "D7: origin.z");
            Assert.AreEqual(original.Frame.YawDegrees, loaded.Frame.YawDegrees, 1e-6f, "D7: yawDegrees");

            for (int i = 0; i < original.BlockCount; i++)
            {
                var a = original.Blocks[i];
                var b = loaded.Blocks[i];

                Assert.AreEqual(a.Cell, b.Cell, $"D7: block[{i}].cell");
                Assert.AreEqual(a.SizeCells, b.SizeCells, $"D7: block[{i}].size");
                Assert.AreEqual(a.Color, b.Color, $"D7: block[{i}].color");
                Assert.AreEqual(a.AlphaPercent, b.AlphaPercent, $"D7: block[{i}].alphaPercent");
            }
        }

        /// <summary>D7（補足）: 原点はミリメートル整数として厳密に往復する。</summary>
        [Test]
        public void OriginMm_RoundTrip_IsExact()
        {
            var world = SampleWorld();
            world.Frame = new GridFrame { Origin = new Vector3(0.001f, 0f, -0.123f), YawDegrees = 0f };

            Assert.IsTrue(_repository.Save(world, out string error), error);

            string json = File.ReadAllText(_repository.GetWorldPath(world.Id));
            StringAssert.Contains("\"x\": 1", json, "0.001m は 1mm として保存される");
            StringAssert.Contains("\"z\": -123", json, "-0.123m は -123mm として保存される");

            var loaded = _repository.Load(world.Id);
            Assert.AreEqual(LoadStatus.Ok, loaded.Status, loaded.Message);
            Assert.AreEqual(0.001f, loaded.World.Frame.Origin.x, 1e-6f);
            Assert.AreEqual(-0.123f, loaded.World.Frame.Origin.z, 1e-6f);
        }

        /// <summary>保存ファイルは v1 スキーマの pretty JSON で、設計 02 §3.3 の構造を持つ。</summary>
        [Test]
        public void Save_Writes_PrettyJson_WithSchemaVersion1()
        {
            var world = SampleWorld();
            Assert.IsTrue(_repository.Save(world, out string error), error);

            string json = File.ReadAllText(_repository.GetWorldPath(world.Id));

            StringAssert.Contains("\"schemaVersion\": 1", json, "schemaVersion は 1");
            StringAssert.Contains("\"appVersion\"", json);
            StringAssert.Contains("\"world\"", json);
            StringAssert.Contains("\"grid\"", json);
            StringAssert.Contains("\"cellSizeMm\": 500", json, "cellSizeMm は 500");
            StringAssert.Contains("\"originMm\"", json);
            StringAssert.Contains("\"yawDegrees\"", json);
            StringAssert.Contains("\"blocks\"", json);
            StringAssert.Contains("\"color\": \"Green\"", json, "色は名前で保存する");
            StringAssert.Contains("\"alphaPercent\": 100", json);
            StringAssert.Contains("\"cell\"", json);
            StringAssert.Contains("\"size\"", json);

            // pretty print なので改行とインデントが入る。
            StringAssert.Contains("\n", json, "prettyPrint されている");
        }

        /// <summary>D15: 同一 <see cref="WorldData"/> を 2 回保存しても内容が同一（modifiedUtc を除く）。</summary>
        [Test]
        public void Save_Twice_ProducesIdenticalContent()
        {
            var world = SampleWorld();

            Assert.IsTrue(_repository.Save(world, out string firstError), firstError);
            string first = File.ReadAllText(_repository.GetWorldPath(world.Id));

            // 時刻を進めても、modifiedUtc 以外は変わらないことを示す。
            _clock.AdvanceSeconds(60);
            Assert.IsTrue(_repository.Save(world, out string secondError), secondError);
            string second = File.ReadAllText(_repository.GetWorldPath(world.Id));

            Assert.AreEqual(
                RemoveModifiedUtc(first),
                RemoveModifiedUtc(second),
                "D15: 2 回保存しても modifiedUtc 以外は同一");
        }

        private static string RemoveModifiedUtc(string json)
        {
            // "\"modifiedUtc\": \"...\"" の行を落とす。
            var lines = json.Replace("\r\n", "\n").Split('\n');
            var kept = new List<string>(lines.Length);
            foreach (string line in lines)
            {
                if (line.Contains("\"modifiedUtc\"")) continue;
                kept.Add(line);
            }

            return string.Join("\n", kept);
        }

        /// <summary>保存時に <c>modifiedUtc</c> がクロックで更新される。</summary>
        [Test]
        public void Save_StampsModifiedUtc_FromClock()
        {
            var world = SampleWorld();
            world.CreatedUtc = string.Empty;
            world.ModifiedUtc = string.Empty;

            Assert.IsTrue(_repository.Save(world, out string error), error);

            string expected = _clock.UtcNowIso8601();
            Assert.AreEqual(expected, world.ModifiedUtc, "modifiedUtc はクロックの値");
            Assert.AreEqual(expected, world.CreatedUtc, "createdUtc が空なら同じ値で埋める");
        }

        // ------------------------------------------------------------------
        // D9: 未知の schemaVersion
        // ------------------------------------------------------------------

        /// <summary>D9: <c>schemaVersion &gt; 1</c> は UnsupportedVersion を返し、corrupt/ へ移動しない。</summary>
        [Test]
        public void Load_UnsupportedVersion_ReturnsUnsupported_WithoutQuarantine()
        {
            const string id = "w-future";
            string path = WriteRawWorldFile(id + ".json",
                "{\"schemaVersion\": 99, \"world\": {\"id\": \"w-future\"}, \"grid\": {\"cellSizeMm\": 500}, \"blocks\": []}");

            var result = _repository.Load(id);

            Assert.AreEqual(LoadStatus.UnsupportedVersion, result.Status, "D9: UnsupportedVersion");
            Assert.IsNull(result.World, "D9: World は null");
            Assert.IsNull(result.QuarantinePath, "D9: 退避しない");
            Assert.IsTrue(File.Exists(path), "D9: 元ファイルは残る");
            Assert.AreEqual(0, CountFiles(_repository.CorruptDirectory, "*.broken.json"), "D9: corrupt/ は空");
        }

        // ------------------------------------------------------------------
        // D10: 破損
        // ------------------------------------------------------------------

        /// <summary>D10: 破損 JSON は Corrupt を返し、corrupt/ に退避ファイルが存在する。</summary>
        [Test]
        public void Load_BrokenJson_ReturnsCorrupt_AndQuarantines()
        {
            const string id = "w-broken";
            string path = WriteRawWorldFile(id + ".json", "{ this is not json ");

            var result = _repository.Load(id);

            Assert.AreEqual(LoadStatus.Corrupt, result.Status, "D10: Corrupt");
            Assert.IsNotNull(result.QuarantinePath, "D10: 退避先が返る");
            Assert.IsTrue(File.Exists(result.QuarantinePath), "D10: 退避ファイルが存在する");
            Assert.IsFalse(File.Exists(path), "D10: 元ファイルは移動済み");
            Assert.AreEqual(1, CountFiles(_repository.CorruptDirectory, "*.broken.json"), "D10: corrupt/ に 1 件");
            StringAssert.Contains(_repository.CorruptDirectory, result.QuarantinePath);
        }

        /// <summary>構造不正（cellSizeMm 違い）も破損として退避する。</summary>
        [Test]
        public void Load_WrongCellSize_ReturnsCorrupt()
        {
            const string id = "w-wrong-cell";
            WriteRawWorldFile(id + ".json",
                "{\"schemaVersion\": 1, \"world\": {\"id\": \"w-wrong-cell\"}, \"grid\": {\"cellSizeMm\": 250}, \"blocks\": []}");

            var result = _repository.Load(id);

            Assert.AreEqual(LoadStatus.Corrupt, result.Status);
            StringAssert.Contains("cellSizeMm", result.Message);
            Assert.AreEqual(1, CountFiles(_repository.CorruptDirectory, "*.broken.json"));
        }

        /// <summary>ブロックが仕様外なら、そのブロックだけスキップして読込は成功する（設計 02 §6）。</summary>
        [Test]
        public void Load_SkipsInvalidBlock_ButKeepsOthers()
        {
            const string id = "w-partial";
            WriteRawWorldFile(id + ".json",
                "{\"schemaVersion\": 1, \"appVersion\": \"0.1.0\"," +
                " \"world\": {\"id\": \"w-partial\", \"displayName\": \"P\", \"createdUtc\": \"\", \"modifiedUtc\": \"\"}," +
                " \"grid\": {\"cellSizeMm\": 500, \"originMm\": {\"x\": 0, \"y\": 0, \"z\": 0}, \"yawDegrees\": 0}," +
                " \"blocks\": [" +
                "   {\"cell\": {\"x\": 0, \"y\": 0, \"z\": 0}, \"size\": {\"x\": 1, \"y\": 1, \"z\": 1}, \"color\": \"Green\", \"alphaPercent\": 100}," +
                "   {\"cell\": {\"x\": 5, \"y\": 0, \"z\": 5}, \"size\": {\"x\": 99, \"y\": 1, \"z\": 1}, \"color\": \"Red\", \"alphaPercent\": 100}," +
                "   {\"cell\": {\"x\": 2, \"y\": 0, \"z\": 0}, \"size\": {\"x\": 1, \"y\": 1, \"z\": 1}, \"color\": \"Magenta\", \"alphaPercent\": 100}," +
                "   {\"cell\": {\"x\": 3, \"y\": 0, \"z\": 0}, \"size\": {\"x\": 1, \"y\": 1, \"z\": 1}, \"color\": \"Blue\", \"alphaPercent\": 100}" +
                " ]}");

            // 不正ブロックのスキップは警告ログを出す（P15: 期待するログを明示する）。
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex(@"block\[1\] をスキップ"));
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex(@"block\[2\] をスキップ"));

            var result = _repository.Load(id);

            Assert.AreEqual(LoadStatus.Ok, result.Status, result.Message);
            Assert.AreEqual(2, result.World.BlockCount, "有効な 2 個だけ残る");
            Assert.AreEqual(BlockColorId.Green, result.World.Blocks[0].Color);
            Assert.AreEqual(BlockColorId.Blue, result.World.Blocks[1].Color);
            StringAssert.Contains("2", result.Message, "スキップ件数をメッセージに含める");
        }

        /// <summary>ブロック数が上限を超えたら TooManyBlocks。データは壊れていないので退避しない。</summary>
        [Test]
        public void Load_Rejects_MoreThan20000Blocks()
        {
            const string id = "w-huge";

            var sb = new System.Text.StringBuilder();
            sb.Append("{\"schemaVersion\": 1, \"world\": {\"id\": \"w-huge\"},");
            sb.Append(" \"grid\": {\"cellSizeMm\": 500, \"originMm\": {\"x\": 0, \"y\": 0, \"z\": 0}, \"yawDegrees\": 0},");
            sb.Append(" \"blocks\": [");
            const int count = 20001;
            for (int i = 0; i < count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("{\"cell\": {\"x\": 0, \"y\": 0, \"z\": 0}, \"size\": {\"x\": 1, \"y\": 1, \"z\": 1}, \"color\": \"Green\", \"alphaPercent\": 100}");
            }

            sb.Append("]}");
            WriteRawWorldFile(id + ".json", sb.ToString());

            var result = _repository.Load(id);

            Assert.AreEqual(LoadStatus.TooManyBlocks, result.Status);
            Assert.IsNull(result.QuarantinePath, "データは壊れていないので退避しない");
            Assert.AreEqual(0, CountFiles(_repository.CorruptDirectory, "*.broken.json"));
        }

        /// <summary>存在しない ID は NotFound。</summary>
        [Test]
        public void Load_NotFound_ReturnsNotFound()
        {
            var result = _repository.Load("w-does-not-exist");

            Assert.AreEqual(LoadStatus.NotFound, result.Status);
            Assert.IsNull(result.World);
            Assert.IsNull(result.QuarantinePath, "存在しないファイルは退避しない");
        }

        // ------------------------------------------------------------------
        // 一覧 / 削除 / オートセーブ
        // ------------------------------------------------------------------

        [Test]
        public void ListWorlds_ReturnsSavedWorlds_NewestFirst()
        {
            Assert.IsTrue(_repository.Save(SampleWorld("w-old"), out string e1), e1);
            _clock.AdvanceSeconds(60);
            Assert.IsTrue(_repository.Save(SampleWorld("w-new"), out string e2), e2);

            var list = _repository.ListWorlds(out string[] warnings);

            Assert.AreEqual(2, list.Count);
            Assert.AreEqual(0, warnings.Length, string.Join("\n", warnings));
            Assert.AreEqual("w-new", list[0].Id, "modifiedUtc 降順");
            Assert.AreEqual("w-old", list[1].Id);
            Assert.AreEqual(3, list[0].BlockCount, "ブロック数も返す");
        }

        [Test]
        public void ListWorlds_SkipsBrokenFiles_WithWarnings()
        {
            Assert.IsTrue(_repository.Save(SampleWorld(), out string e), e);
            WriteRawWorldFile("w-garbage.json", "not json at all");

            var list = _repository.ListWorlds(out string[] warnings);

            Assert.AreEqual(1, list.Count, "壊れたファイルは一覧に出ない");
            Assert.AreEqual(1, warnings.Length, "理由が warnings に入る");
        }

        [Test]
        public void Delete_RemovesFile_AndIsIdempotent()
        {
            Assert.IsTrue(_repository.Save(SampleWorld(), out string e), e);

            Assert.IsTrue(_repository.Delete("w-20261128-173045", out string error), error);
            Assert.IsFalse(File.Exists(_repository.GetWorldPath("w-20261128-173045")));

            Assert.IsTrue(_repository.Delete("w-20261128-173045", out string secondError), "2 回目も成功扱い: " + secondError);
        }

        /// <summary>オートセーブは worlds/ を汚さない。</summary>
        [Test]
        public void SaveAutosave_DoesNotTouchWorldsDirectory()
        {
            var world = SampleWorld();

            Assert.IsTrue(_repository.SaveAutosave(world, out string error), error);

            Assert.AreEqual(0, CountFiles(_repository.WorldsDirectory, "*.json"), "worlds/ は空のまま");
            Assert.IsTrue(File.Exists(_repository.GetAutosavePath(world.Id)), "autosave/ に書かれている");
        }

        [Test]
        public void TryLoadAutosave_RoundTrips()
        {
            var world = SampleWorld();

            Assert.IsTrue(_repository.SaveAutosave(world, out string error), error);
            Assert.IsTrue(_repository.TryLoadAutosave(world.Id, out var loaded), "オートセーブを読める");

            Assert.AreEqual(world.Id, loaded.Id);
            Assert.AreEqual(world.BlockCount, loaded.BlockCount);
        }

        [Test]
        public void TryLoadAutosave_ReturnsFalse_WhenMissing()
        {
            Assert.IsFalse(_repository.TryLoadAutosave("w-nothing", out var loaded));
            Assert.IsNull(loaded);
        }

        [Test]
        public void DeleteAutosave_RemovesFile()
        {
            var world = SampleWorld();
            Assert.IsTrue(_repository.SaveAutosave(world, out string e), e);

            Assert.IsTrue(_repository.DeleteAutosave(world.Id, out string error), error);
            Assert.IsFalse(File.Exists(_repository.GetAutosavePath(world.Id)));
        }

        // ------------------------------------------------------------------
        // 原子的書き込み
        // ------------------------------------------------------------------

        /// <summary>保存後に <c>.tmp</c> が残らない（置換が完了している）。</summary>
        [Test]
        public void Save_LeavesNoTempFile()
        {
            var world = SampleWorld();
            Assert.IsTrue(_repository.Save(world, out string error), error);
            Assert.IsTrue(_repository.Save(world, out string secondError), secondError);

            Assert.AreEqual(0, CountFiles(_repository.WorldsDirectory, "*.tmp"), ".tmp が残らない");
            Assert.AreEqual(0, CountFiles(_repository.WorldsDirectory, "*.bak"), ".bak も残らない");
        }

        // ------------------------------------------------------------------
        // 原子的書き込み（FIX-1 / FIX-2）: 差し込みによる失敗経路
        // ------------------------------------------------------------------

        private static void ThrowInjectedReplace(string source, string destination, string backup)
            => throw new IOException("injected File.Replace failure");

        /// <summary>
        /// <b>回帰 (FIX-2):</b> <c>File.Replace</c> が失敗し、フォールバックの <c>File.Move</c>（tmp → target）も
        /// 失敗しても、<b>旧ファイルの内容がディスクに残る</b>。
        /// </summary>
        /// <remarks>
        /// 修正前は <c>File.Delete(target)</c> の後に <c>File.Move</c> が失敗すると旧内容が失われた。
        /// この経路は環境非依存で必ず実行する（<c>Assert.Ignore</c> を使わない）。
        /// </remarks>
        [Test]
        public void Save_ReplaceAndPromoteBothFail_OldFileSurvives()
        {
            var world = SampleWorld();
            Assert.IsTrue(_repository.Save(world, out string firstError), firstError);

            string path = _repository.GetWorldPath(world.Id);
            string before = File.ReadAllText(path);

            // 置換は必ず失敗。昇格（tmp → target）だけ失敗させ、退避（target → bak）と復元は通す。
            _repository.FileReplaceOverride = ThrowInjectedReplace;
            _repository.FileMoveOverride = (source, destination) =>
            {
                if (source.EndsWith(".tmp", StringComparison.Ordinal))
                    throw new IOException("injected File.Move failure (promote)");

                File.Move(source, destination);
            };

            world.Blocks.Add(new BlockData(new Int3(9, 0, 9), new Int3(1, 1, 1), BlockColorId.White, 100));

            Assert.IsFalse(_repository.Save(world, out string error), "置換も昇格も失敗すれば false");
            Assert.IsFalse(string.IsNullOrEmpty(error), "失敗理由が返る");

            Assert.IsTrue(File.Exists(path), "FIX-1: 旧ファイルが残る");
            Assert.AreEqual(before, File.ReadAllText(path), "FIX-1: 旧ファイルの内容がディスクに残る");
        }

        /// <summary>
        /// <b>回帰 (FIX-2):</b> <c>File.Replace</c> だけが失敗し、フォールバック経路が成功すれば保存は成功する。
        /// </summary>
        /// <remarks>
        /// 修正前のテストは <c>File.WriteAllText</c> の段階で失敗していたため、
        /// <c>File.Replace</c> → フォールバックの経路を一度も通っていなかった。
        /// </remarks>
        [Test]
        public void Save_ReplaceFails_FallbackPathSucceeds()
        {
            var world = SampleWorld();
            Assert.IsTrue(_repository.Save(world, out string firstError), firstError);

            _repository.FileReplaceOverride = ThrowInjectedReplace;

            world.Blocks.Add(new BlockData(new Int3(9, 0, 9), new Int3(1, 1, 1), BlockColorId.White, 100));
            var expected = SampleWorld();
            expected.Blocks.Add(new BlockData(new Int3(9, 0, 9), new Int3(1, 1, 1), BlockColorId.White, 100));

            Assert.IsTrue(_repository.Save(world, out string error), "フォールバックで保存できる: " + error);

            var result = _repository.Load(world.Id);
            Assert.AreEqual(LoadStatus.Ok, result.Status, result.Message);
            Assert.AreEqual(expected.BlockCount, result.World.BlockCount, "新しい内容が書かれている");

            Assert.AreEqual(0, CountFiles(_repository.WorldsDirectory, "*.tmp"), "成功時に .tmp は残らない");
            Assert.AreEqual(0, CountFiles(_repository.WorldsDirectory, "*.bak"), "成功時に .bak も残らない");
        }

        /// <summary>
        /// <b>回帰 (FIX-1):</b> 置換が「対象を消してから」失敗し、退避も復元もできないときは
        /// <c>.tmp</c> が新内容の唯一のコピーなので<b>残す</b>。
        /// </summary>
        [Test]
        public void Save_UnrecoverableFailure_KeepsTmpAsLastCopy()
        {
            var world = SampleWorld();
            Assert.IsTrue(_repository.Save(world, out string firstError), firstError);

            string path = _repository.GetWorldPath(world.Id);
            string tmpPath = path + ".tmp";

            // File.Replace が target を消してから失敗する最悪ケース（一部 FS の挙動を模す）。
            _repository.FileReplaceOverride = (source, destination, backup) =>
            {
                File.Delete(destination);
                throw new IOException("injected File.Replace failure after delete");
            };

            world.Blocks.Add(new BlockData(new Int3(9, 0, 9), new Int3(1, 1, 1), BlockColorId.White, 100));

            Assert.IsFalse(_repository.Save(world, out string error), "保存は失敗する");
            Assert.IsFalse(string.IsNullOrEmpty(error), "失敗理由が返る");

            Assert.IsFalse(File.Exists(path), "前提: target は失われている");
            Assert.IsTrue(File.Exists(tmpPath), "FIX-1: tmp を消さず残す（データ救済の最後のコピー）");
            StringAssert.Contains("\"w-20261128-173045\"", File.ReadAllText(tmpPath), "tmp には新内容が入っている");
        }

        /// <summary>
        /// <b>回帰 (FIX-5):</b> 保存に失敗したら <c>ModifiedUtc</c> / <c>CreatedUtc</c> を変更しない。
        /// </summary>
        [Test]
        public void Save_Failure_DoesNotStampTimestamps()
        {
            var world = SampleWorld();
            world.CreatedUtc = string.Empty;
            world.ModifiedUtc = string.Empty;

            _clock.Current = new DateTime(2026, 11, 28, 9, 0, 0, DateTimeKind.Utc);

            // 置換も昇格も失敗させる（退避も失敗させるので target は保たれる）。
            _repository.FileReplaceOverride = ThrowInjectedReplace;
            _repository.FileMoveOverride = (source, destination) =>
                throw new IOException("injected File.Move failure");

            Assert.IsFalse(_repository.Save(world, out _), "保存は失敗する");

            Assert.AreEqual(string.Empty, world.ModifiedUtc, "FIX-5: 失敗時に modifiedUtc を進めない");
            Assert.AreEqual(string.Empty, world.CreatedUtc, "FIX-5: 失敗時に createdUtc を埋めない");
        }

        /// <summary>
        /// <b>回帰 (FIX-5):</b> 検証エラー（仕様外ブロック）でもタイムスタンプを変更しない。
        /// </summary>
        [Test]
        public void Save_ValidationFailure_DoesNotStampTimestamps()
        {
            var world = SampleWorld();
            world.CreatedUtc = "2026-11-28T08:00:00Z";
            world.ModifiedUtc = "2026-11-28T08:00:00Z";

            // ★Phase 23: 負の Cell.Y は有効になったので、仕様外は「サイズ 7」（D5）で作る。
            world.Blocks.Add(new BlockData(new Int3(0, 0, 0), new Int3(7, 1, 1), BlockColorId.Green, 100));

            Assert.IsFalse(_repository.Save(world, out _), "仕様外ブロックで失敗する");

            Assert.AreEqual("2026-11-28T08:00:00Z", world.ModifiedUtc, "FIX-5: modifiedUtc は不変");
            Assert.AreEqual("2026-11-28T08:00:00Z", world.CreatedUtc, "FIX-5: createdUtc も不変");
        }

        /// <summary>
        /// 書き込みに失敗しても旧ファイルが残る（原子的書き込みの要件）。
        /// ディレクトリを読み取り専用にして失敗させる。
        /// </summary>
        [Test]
        public void Save_IsAtomic_OldFileSurvivesFailure()
        {
            var world = SampleWorld();
            Assert.IsTrue(_repository.Save(world, out string firstError), firstError);

            string path = _repository.GetWorldPath(world.Id);
            string before = File.ReadAllText(path);

            // ブロックを増やした状態で保存を試み、置換を失敗させる。
            world.Blocks.Add(new BlockData(new Int3(9, 0, 9), new Int3(1, 1, 1), BlockColorId.White, 100));

            bool madeReadOnly = TryMakeDirectoryReadOnly(_repository.WorldsDirectory);
            if (!madeReadOnly)
            {
                Assert.Ignore("ディレクトリを読み取り専用にできませんでした（この環境では atomic 失敗テストをスキップ）。");
            }

            try
            {
                bool saved = _repository.Save(world, out string error);

                if (saved)
                {
                    // root 実行などで書き込めてしまった場合は判定不能。
                    Assert.Ignore("読み取り専用ディレクトリへ書き込めてしまったため、失敗経路を検証できません。");
                }

                Assert.IsFalse(string.IsNullOrEmpty(error), "失敗理由が返る");
                Assert.IsTrue(File.Exists(path), "旧ファイルは残る");
                Assert.AreEqual(before, File.ReadAllText(path), "旧ファイルの内容は変わらない");
            }
            finally
            {
                RestoreWritable(_repository.WorldsDirectory);
            }
        }

        private static bool TryMakeDirectoryReadOnly(string directory)
        {
#if UNITY_EDITOR_WIN
            return false; // Windows では属性で実現する必要があり、MVP の検証対象外。
#else
            try
            {
                // r-xr-xr-x
                System.Diagnostics.Process.Start("chmod", $"555 \"{directory}\"")?.WaitForExit();
                return true;
            }
            catch
            {
                return false;
            }
#endif
        }

        private static void RestoreWritable(string directory)
        {
            try
            {
                System.Diagnostics.Process.Start("chmod", $"755 \"{directory}\"")?.WaitForExit();
            }
            catch
            {
                // 後始末の失敗は無視する（TearDown が削除を試みる）。
            }
        }

        // ------------------------------------------------------------------
        // ID 採番
        // ------------------------------------------------------------------

        [Test]
        public void NewWorldId_UsesTimestampFormat()
        {
            string id = _repository.NewWorldId();

            StringAssert.StartsWith("w-", id);
            Assert.AreEqual("w-20261128-083045", id, "w-yyyyMMdd-HHmmss");
        }

        [Test]
        public void NewWorldId_AvoidsCollision_WithSuffix()
        {
            _clock.Current = new DateTime(2026, 11, 28, 8, 30, 45, DateTimeKind.Utc);

            string first = _repository.NewWorldId();
            File.WriteAllText(_repository.GetWorldPath(first), "{}");

            string second = _repository.NewWorldId();
            Assert.AreEqual(first + "-2", second, "同一秒の衝突は -2 を後置");

            File.WriteAllText(_repository.GetWorldPath(second), "{}");
            string third = _repository.NewWorldId();
            Assert.AreEqual(first + "-3", third);
        }

        // ------------------------------------------------------------------
        // 引数エラー
        // ------------------------------------------------------------------

        [Test]
        public void Constructor_RejectsEmptyPath()
        {
            Assert.Throws<ArgumentException>(() => new WorldRepository(null, _clock));
            Assert.Throws<ArgumentException>(() => new WorldRepository(string.Empty, _clock));
        }

        [Test]
        public void Save_NullWorld_ReturnsFalse()
        {
            Assert.IsFalse(_repository.Save(null, out string error));
            Assert.IsFalse(string.IsNullOrEmpty(error));
        }

        [Test]
        public void Save_EmptyId_ReturnsFalse()
        {
            var world = SampleWorld();
            world.Id = string.Empty;
            Assert.IsFalse(_repository.Save(world, out string error));
            StringAssert.Contains("id", error);
        }

        [Test]
        public void Save_InvalidBlock_ReturnsFalse()
        {
            var world = SampleWorld();

            // ★Phase 23: 負の Cell.Y は有効。仕様外は「サイズ 7」（D5）で作る（設計 04 §3.6 (b)）。
            world.Blocks.Add(new BlockData(new Int3(0, 0, 0), new Int3(7, 1, 1), BlockColorId.Green, 100));

            Assert.IsFalse(_repository.Save(world, out string error), "仕様外のブロックは保存しない");
            StringAssert.Contains("invalid", error);
        }

        /// <summary>
        /// <b>D31（Phase 23）:</b> <c>originMm.y</c> は <c>y = 0</c> 以外でも mm 整数として往復する。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>なぜ必要か:</b> <see cref="GridFrame"/>.Origin.y が「検出した床の高さ」になったので、
        /// 保存・読込で y が落ちると<b>読み込み直後にブロックが沈む / 浮く</b>
        /// （<c>findings.md</c> §30 の再発）。
        /// </para>
        /// <para>
        /// <b>スキーマ変更が不要な理由（実測）:</b> <c>originMm</c> は元から <c>Vec3Int</c>（x/y/z）で、
        /// <c>ToMillimeters</c> / <c>FromMillimeters</c> が 3 成分すべてを扱っている。
        /// <c>HasValidStructure</c> も 3 成分を範囲検査している。
        /// </para>
        /// </remarks>
        [Test]
        public void OriginMmY_RoundTrip_IsExact()
        {
            var world = SampleWorld();
            world.Frame = new GridFrame { Origin = new Vector3(0.5f, -0.183f, -1.0f), YawDegrees = 0f };

            Assert.IsTrue(_repository.Save(world, out string error), error);

            string json = File.ReadAllText(_repository.GetWorldPath(world.Id));
            StringAssert.Contains("-183", json, "-0.183m は -183mm として保存される");

            var loaded = _repository.Load(world.Id);
            Assert.AreEqual(LoadStatus.Ok, loaded.Status, loaded.Message);
            Assert.AreEqual(-0.183f, loaded.World.Frame.Origin.y, 1e-6f, "D31: y は mm 整数で往復する");
            Assert.AreEqual(0.5f, loaded.World.Frame.Origin.x, 1e-6f);
            Assert.AreEqual(-1.0f, loaded.World.Frame.Origin.z, 1e-6f);
        }

        [Test]
        public void Paths_AreUnderRootDirectory()
        {
            StringAssert.StartsWith(_rootPath, _repository.RootDirectory);
            StringAssert.Contains("worlds", _repository.WorldsDirectory);
            StringAssert.Contains("autosave", _repository.AutosaveDirectory);
            StringAssert.Contains("corrupt", _repository.CorruptDirectory);

            StringAssert.EndsWith(".json", _repository.GetWorldPath("w-x"));
            StringAssert.EndsWith(".autosave.json", _repository.GetAutosavePath("w-x"));
            StringAssert.EndsWith(".broken.json", _repository.GetCorruptPath("w-x"));
        }
    }
}
