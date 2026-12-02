namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using Mrocks.Core.Model;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Storage;
    using UnityEngine;
    using UnityEngine.TestTools;

    /// <summary>
    /// DTO 変換とバージョン移行。設計 02 §3.5・§3.7・§7 の D8/D9 補助。
    /// </summary>
    [TestFixture]
    [Category("Storage")]
    public sealed class WorldFileMapperTests
    {
        private static WorldData ValidWorld()
        {
            var world = new WorldData
            {
                Id = "w-test",
                DisplayName = "Test",
                Frame = new GridFrame { Origin = new Vector3(0.5f, 0f, -1.0f), YawDegrees = 0f },
                CreatedUtc = "2026-11-28T08:00:00Z",
                ModifiedUtc = "2026-11-28T09:00:00Z"
            };
            world.Blocks.Add(new BlockData(new Int3(0, 0, 0), new Int3(2, 1, 2), BlockColorId.Green, 100));
            world.Blocks.Add(new BlockData(new Int3(-3, 0, -3), new Int3(6, 1, 6), BlockColorId.Cyan, 35));
            return world;
        }

        [Test]
        public void TryToModel_ProducesSchemaVersion1()
        {
            Assert.IsTrue(WorldFileMapper.TryToModel(ValidWorld(), WorldFileMapper.AppVersion, out var model, out string error), error);

            Assert.AreEqual(1, model.schemaVersion);
            Assert.AreEqual(WorldFileMapper.AppVersion, model.appVersion);
            Assert.AreEqual("w-test", model.world.id);
            Assert.AreEqual(500, model.grid.cellSizeMm);
            Assert.AreEqual(500, model.grid.originMm.x, "0.5m → 500mm");
            Assert.AreEqual(-1000, model.grid.originMm.z, "-1.0m → -1000mm");
            Assert.AreEqual(2, model.blocks.Length);
            Assert.AreEqual("Green", model.blocks[0].color);
            Assert.AreEqual(2, model.blocks[0].size.x);
        }

        [Test]
        public void TryToModel_NullWorld_ReturnsFalse()
        {
            Assert.IsFalse(WorldFileMapper.TryToModel(null, WorldFileMapper.AppVersion, out _, out string error));
            StringAssert.Contains("null", error);
        }

        [Test]
        public void TryToModel_EmptyId_ReturnsFalse()
        {
            var world = ValidWorld();
            world.Id = string.Empty;

            Assert.IsFalse(WorldFileMapper.TryToModel(world, WorldFileMapper.AppVersion, out _, out string error));
            StringAssert.Contains("id", error);
        }

        [Test]
        public void TryToModel_InvalidBlock_ReturnsFalse()
        {
            var world = ValidWorld();
            world.Blocks.Add(new BlockData(new Int3(0, 0, 0), new Int3(0, 1, 1), BlockColorId.Green, 100));

            Assert.IsFalse(WorldFileMapper.TryToModel(world, WorldFileMapper.AppVersion, out _, out string error));
            StringAssert.Contains("invalid", error);
        }

        [Test]
        public void ToWorld_SkipsInvalidBlocks()
        {
            var model = new WorldFileModel
            {
                schemaVersion = 1,
                world = new WorldFileModel.WorldMeta { id = "w-test" },
                grid = new WorldFileModel.GridDto
                {
                    cellSizeMm = 500,
                    originMm = new WorldFileModel.Vec3Int { x = 0, y = 0, z = 0 },
                    yawDegrees = 0f
                },
                blocks = new[]
                {
                    new WorldFileModel.BlockDto
                    {
                        cell = new WorldFileModel.Vec3Int { x = 0, y = 0, z = 0 },
                        size = new WorldFileModel.Vec3Int { x = 1, y = 1, z = 1 },
                        color = "Green",
                        alphaPercent = 100
                    },
                    new WorldFileModel.BlockDto
                    {
                        cell = new WorldFileModel.Vec3Int { x = 0, y = 0, z = 0 },
                        size = new WorldFileModel.Vec3Int { x = 0, y = 1, z = 1 },
                        color = "Red",
                        alphaPercent = 100
                    }
                }
            };

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex(@"block\[1\] をスキップ"));

            var world = WorldFileMapper.ToWorld(model, out int skipped);

            Assert.AreEqual(1, skipped);
            Assert.AreEqual(1, world.BlockCount);
            Assert.AreEqual(BlockColorId.Green, world.Blocks[0].Color);
        }

        [Test]
        public void HasValidStructure_AcceptsValidModel()
        {
            Assert.IsTrue(WorldFileMapper.TryToModel(ValidWorld(), WorldFileMapper.AppVersion, out var model, out string e), e);
            Assert.IsTrue(WorldFileMapper.HasValidStructure(model, out string reason), reason);
        }

        [Test]
        public void HasValidStructure_Rejects_MissingParts()
        {
            Assert.IsFalse(WorldFileMapper.HasValidStructure(null, out _));

            var model = new WorldFileModel { schemaVersion = 1, world = new WorldFileModel.WorldMeta { id = "w" } };
            Assert.IsFalse(WorldFileMapper.HasValidStructure(model, out string reason), "grid が無い");
            StringAssert.Contains("grid", reason);

            model.grid = new WorldFileModel.GridDto
            {
                cellSizeMm = 500,
                originMm = new WorldFileModel.Vec3Int(),
                yawDegrees = 0f
            };
            Assert.IsFalse(WorldFileMapper.HasValidStructure(model, out reason), "blocks が無い");
            StringAssert.Contains("blocks", reason);

            model.blocks = System.Array.Empty<WorldFileModel.BlockDto>();
            model.world = null;
            Assert.IsFalse(WorldFileMapper.HasValidStructure(model, out reason), "world が無い");
            StringAssert.Contains("world", reason);
        }

        [Test]
        public void HasValidStructure_Rejects_SchemaVersionZero()
        {
            var model = new WorldFileModel
            {
                schemaVersion = 0,
                world = new WorldFileModel.WorldMeta { id = "w" },
                grid = new WorldFileModel.GridDto { cellSizeMm = 500 },
                blocks = System.Array.Empty<WorldFileModel.BlockDto>()
            };

            Assert.IsFalse(WorldFileMapper.HasValidStructure(model, out string reason));
            StringAssert.Contains("schemaVersion", reason);
        }

        [Test]
        public void HasValidStructure_Rejects_OriginOutOfRange()
        {
            var model = new WorldFileModel
            {
                schemaVersion = 1,
                world = new WorldFileModel.WorldMeta { id = "w" },
                grid = new WorldFileModel.GridDto
                {
                    cellSizeMm = 500,
                    originMm = new WorldFileModel.Vec3Int { x = 100001, y = 0, z = 0 }
                },
                blocks = System.Array.Empty<WorldFileModel.BlockDto>()
            };

            Assert.IsFalse(WorldFileMapper.HasValidStructure(model, out string reason));
            StringAssert.Contains("originMm", reason);

            model.grid.originMm = new WorldFileModel.Vec3Int { x = 100000, y = -100000, z = 0 };
            Assert.IsTrue(WorldFileMapper.HasValidStructure(model, out reason), "上限ちょうどは有効: " + reason);
        }

        // ------------------------------------------------------------------
        // WorldMigration
        // ------------------------------------------------------------------

        [Test]
        public void Migrate_V1_ReturnsWorld()
        {
            Assert.IsTrue(WorldFileMapper.TryToModel(ValidWorld(), WorldFileMapper.AppVersion, out var model, out string e), e);

            var world = WorldMigration.Migrate(model, out string reason, out int skipped);

            Assert.IsNotNull(world, reason);
            Assert.AreEqual(string.Empty, reason);
            Assert.AreEqual(0, skipped);
            Assert.AreEqual(2, world.BlockCount);
        }

        /// <summary>D9（移行層）: 未知の新バージョンは null + reason。</summary>
        [Test]
        public void Migrate_NewerVersion_ReturnsNullWithReason()
        {
            var model = new WorldFileModel
            {
                schemaVersion = 2,
                world = new WorldFileModel.WorldMeta { id = "w" },
                grid = new WorldFileModel.GridDto { cellSizeMm = 500 },
                blocks = System.Array.Empty<WorldFileModel.BlockDto>()
            };

            var world = WorldMigration.Migrate(model, out string reason, out _);

            Assert.IsNull(world, "未知のバージョンは読まない");
            StringAssert.Contains("newer", reason);
        }

        [Test]
        public void Migrate_ZeroVersion_ReturnsNull()
        {
            var model = new WorldFileModel
            {
                schemaVersion = 0,
                world = new WorldFileModel.WorldMeta { id = "w" },
                grid = new WorldFileModel.GridDto { cellSizeMm = 500 },
                blocks = System.Array.Empty<WorldFileModel.BlockDto>()
            };

            Assert.IsNull(WorldMigration.Migrate(model, out string reason, out _));
            StringAssert.Contains("not migratable", reason);
        }

        [Test]
        public void Migrate_Null_ReturnsNull()
        {
            Assert.IsNull(WorldMigration.Migrate(null, out string reason, out _));
            Assert.IsFalse(string.IsNullOrEmpty(reason));
        }

        // ------------------------------------------------------------------
        // 座標変換
        // ------------------------------------------------------------------

        [Test]
        public void Millimeters_Convert_BothWays()
        {
            var mm = new WorldFileModel.Vec3Int { x = 500, y = 0, z = -1250 };
            var meters = WorldFileMapper.FromMillimeters(mm);

            Assert.AreEqual(0.5f, meters.x, 1e-6f);
            Assert.AreEqual(0f, meters.y, 1e-6f);
            Assert.AreEqual(-1.25f, meters.z, 1e-6f);

            var back = WorldFileMapper.ToMillimeters(meters);
            Assert.AreEqual(500, back.x);
            Assert.AreEqual(0, back.y);
            Assert.AreEqual(-1250, back.z);
        }

        /// <summary>
        /// <b>D31（Phase 23）:</b> <c>ToMillimeters</c> は <c>y</c> も mm 整数として書く。
        /// </summary>
        /// <remarks>
        /// <b>なぜ固定するか:</b> <see cref="GridFrame"/>.Origin.y が「検出した床の高さ」になったので、
        /// ここで y を落とすと保存 → 読込で床の高さが消え、ブロックが沈む / 浮く
        /// （<c>findings.md</c> §30 の再発）。<c>x</c> / <c>z</c> だけのテストでは検出できない。
        /// </remarks>
        [Test]
        public void ToMillimeters_PreservesY()
        {
            var mm = WorldFileMapper.ToMillimeters(new Vector3(0f, -0.18f, 0f));
            Assert.AreEqual(0, mm.x);
            Assert.AreEqual(-180, mm.y, "y も mm 整数で保存する（-0.18m → -180mm）");
            Assert.AreEqual(0, mm.z);

            // 往復しても同じ値（読み込みで床の高さが戻る）。
            var back = WorldFileMapper.FromMillimeters(mm);
            Assert.AreEqual(-0.18f, back.y, 1e-6f);
        }

        [Test]
        public void ColorToName_RejectsUndefined()
        {
            Assert.IsTrue(WorldFileMapper.ColorToName(BlockColorId.Black, out string name));
            Assert.AreEqual("Black", name);

            Assert.IsFalse(WorldFileMapper.ColorToName((BlockColorId)42, out _));
        }

        [Test]
        public void JsonUtility_RoundTripsModel()
        {
            Assert.IsTrue(WorldFileMapper.TryToModel(ValidWorld(), WorldFileMapper.AppVersion, out var model, out string e), e);

            string json = JsonUtility.ToJson(model, prettyPrint: true);
            var parsed = JsonUtility.FromJson<WorldFileModel>(json);

            Assert.AreEqual(model.schemaVersion, parsed.schemaVersion);
            Assert.AreEqual(model.world.id, parsed.world.id);
            Assert.AreEqual(model.grid.cellSizeMm, parsed.grid.cellSizeMm);
            Assert.AreEqual(model.grid.originMm.x, parsed.grid.originMm.x);
            Assert.AreEqual(model.blocks.Length, parsed.blocks.Length);
            Assert.AreEqual(model.blocks[0].color, parsed.blocks[0].color);
            Assert.AreEqual(model.blocks[0].cell.x, parsed.blocks[0].cell.x);
        }
    }
}
