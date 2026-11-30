namespace Mrocks.Core.Storage
{
    using System;
    using Mrocks.Core.Model;
    using UnityEngine;

    /// <summary>
    /// <see cref="WorldData"/> ↔ <see cref="WorldFileModel"/> の変換。設計 02 §3.3・§3.5。
    /// 検証は「保存してよいか」と「読んでよいか」の 2 方向で別メソッドに分ける。
    /// </summary>
    public static class WorldFileMapper
    {
        /// <summary><c>appVersion</c> に入れる値。情報のみで移行判断には使わない。</summary>
        public const string AppVersion = "0.1.0";

        /// <summary>座標（ミリメートル）として許す絶対値の上限。設計 02 §3.8。</summary>
        public const int MaxOriginMillimeters = 100000;

        // ------------------------------------------------------------------
        // WorldData → DTO
        // ------------------------------------------------------------------

        /// <summary>
        /// 保存用 DTO を組み立てる。値が仕様外なら <c>false</c> を返し、理由を <paramref name="error"/> に入れる。
        /// </summary>
        public static bool TryToModel(WorldData world, string appVersion, out WorldFileModel model, out string error)
        {
            model = null;
            error = string.Empty;

            if (world == null)
            {
                error = "world is null";
                return false;
            }

            if (string.IsNullOrEmpty(world.Id))
            {
                error = "world.id is empty";
                return false;
            }

            var blocks = world.Blocks ?? new System.Collections.Generic.List<BlockData>();
            if (blocks.Count > Spec.BlockSpec.MaxBlocksPerWorld)
            {
                error = $"block count {blocks.Count} exceeds {Spec.BlockSpec.MaxBlocksPerWorld}";
                return false;
            }

            var blockDtos = new WorldFileModel.BlockDto[blocks.Count];
            for (int i = 0; i < blocks.Count; i++)
            {
                var block = blocks[i];
                if (block == null)
                {
                    error = $"block[{i}] is null";
                    return false;
                }

                if (!block.IsValid())
                {
                    error = $"block[{i}] is invalid: {block}";
                    return false;
                }

                if (!ColorToName(block.Color, out string colorName))
                {
                    error = $"block[{i}] has an undefined color {block.Color}";
                    return false;
                }

                blockDtos[i] = new WorldFileModel.BlockDto
                {
                    cell = ToDto(block.Cell),
                    size = ToDto(block.SizeCells),
                    color = colorName,
                    alphaPercent = block.AlphaPercent
                };
            }

            model = new WorldFileModel
            {
                schemaVersion = WorldFileModel.CurrentSchemaVersion,
                appVersion = string.IsNullOrEmpty(appVersion) ? AppVersion : appVersion,
                world = new WorldFileModel.WorldMeta
                {
                    id = world.Id,
                    displayName = world.DisplayName ?? string.Empty,
                    createdUtc = world.CreatedUtc ?? string.Empty,
                    modifiedUtc = world.ModifiedUtc ?? string.Empty
                },
                grid = new WorldFileModel.GridDto
                {
                    cellSizeMm = Spec.GridSpec.CellSizeMillimeters,
                    originMm = ToMillimeters(world.Frame.Origin),
                    yawDegrees = world.Frame.YawDegrees
                },
                blocks = blockDtos
            };

            return true;
        }

        // ------------------------------------------------------------------
        // 構造検証
        // ------------------------------------------------------------------

        /// <summary>
        /// 読込前の構造検証。設計 02 §3.8 の必須項目。
        /// 破損と判定した場合は <paramref name="reason"/> に理由を入れて <c>false</c>。
        /// </summary>
        /// <remarks>
        /// <c>schemaVersion &gt; 現行</c> の判定はここでは行わない（破損ではなく「非対応」として別扱いするため）。
        /// ブロック数上限もここでは見ない（<see cref="LoadStatus.TooManyBlocks"/> として区別するため）。
        /// </remarks>
        public static bool HasValidStructure(WorldFileModel file, out string reason)
        {
            reason = string.Empty;

            if (file == null)
            {
                reason = "root is null";
                return false;
            }

            if (file.schemaVersion < 1)
            {
                reason = $"schemaVersion {file.schemaVersion} is invalid";
                return false;
            }

            if (file.grid == null)
            {
                reason = "grid is missing";
                return false;
            }

            if (file.grid.cellSizeMm != Spec.GridSpec.CellSizeMillimeters)
            {
                reason = $"grid.cellSizeMm {file.grid.cellSizeMm} != {Spec.GridSpec.CellSizeMillimeters}";
                return false;
            }

            if (file.blocks == null)
            {
                reason = "blocks are missing";
                return false;
            }

            if (file.world == null || string.IsNullOrEmpty(file.world.id))
            {
                reason = "world.id is empty";
                return false;
            }

            var o = file.grid.originMm;
            if (Math.Abs(o.x) > MaxOriginMillimeters
                || Math.Abs(o.y) > MaxOriginMillimeters
                || Math.Abs(o.z) > MaxOriginMillimeters)
            {
                reason = $"originMm out of range ({o.x},{o.y},{o.z})";
                return false;
            }

            return true;
        }

        // ------------------------------------------------------------------
        // DTO → WorldData
        // ------------------------------------------------------------------

        /// <summary>
        /// DTO → <see cref="WorldData"/>。不正なブロックは <paramref name="skippedBlocks"/> に数えてスキップする（設計 02 §6）。
        /// </summary>
        /// <remarks>
        /// 呼び出し前に <see cref="HasValidStructure"/> と <see cref="WorldMigration"/> を通しておくこと。
        /// </remarks>
        public static WorldData ToWorld(WorldFileModel file, out int skippedBlocks)
        {
            skippedBlocks = 0;
            if (file == null) return null;

            var blocks = new System.Collections.Generic.List<BlockData>(file.blocks?.Length ?? 0);
            if (file.blocks != null)
            {
                for (int i = 0; i < file.blocks.Length; i++)
                {
                    if (!TryToBlock(file.blocks[i], out var block))
                    {
                        skippedBlocks++;
                        Debug.LogWarning($"[MROCKS] block[{i}] をスキップしました（値が仕様外です）。");
                        continue;
                    }

                    blocks.Add(block);
                }
            }

            // UnityEngine.Grid（コンポーネント型）と衝突するため名前空間を明示する。
            var frame = new Mrocks.Core.Grid.GridFrame
            {
                Origin = FromMillimeters(file.grid.originMm),
                YawDegrees = file.grid.yawDegrees
            };

            return new WorldData
            {
                Id = file.world.id ?? string.Empty,
                DisplayName = file.world.displayName ?? string.Empty,
                Frame = frame,
                Blocks = blocks,
                CreatedUtc = file.world.createdUtc ?? string.Empty,
                ModifiedUtc = file.world.modifiedUtc ?? string.Empty
            };
        }

        /// <summary>1 ブロックの DTO → モデル。色名の解決に失敗したら <c>false</c>（D8）。</summary>
        public static bool TryToBlock(WorldFileModel.BlockDto dto, out BlockData block)
        {
            block = null;
            if (dto == null) return false;

            if (!TryParseColor(dto.color, out var color)) return false;

            var candidate = new BlockData(
                new Int3(dto.cell.x, dto.cell.y, dto.cell.z),
                new Int3(dto.size.x, dto.size.y, dto.size.z),
                color,
                dto.alphaPercent);

            if (!candidate.IsValid()) return false;

            block = candidate;
            return true;
        }

        /// <summary>
        /// 色名 → <see cref="BlockColorId"/>。未定義の名前・範囲外の数値は <c>false</c>（D8）。
        /// </summary>
        public static bool TryParseColor(string name, out BlockColorId color)
        {
            if (string.IsNullOrEmpty(name) || !Enum.TryParse(name, out color))
            {
                color = BlockColorId.Green;
                return false;
            }

            // "5" のような数値文字列も Enum.TryParse は通すため、定義済みか明示的に確認する。
            if (!Enum.IsDefined(typeof(BlockColorId), color))
            {
                color = BlockColorId.Green;
                return false;
            }

            return true;
        }

        /// <summary><see cref="BlockColorId"/> → 保存用の名前。</summary>
        public static bool ColorToName(BlockColorId color, out string name)
        {
            if (!Enum.IsDefined(typeof(BlockColorId), color))
            {
                name = null;
                return false;
            }

            name = color.ToString();
            return true;
        }

        // ------------------------------------------------------------------
        // 座標の変換
        // ------------------------------------------------------------------

        /// <summary>ミリメートル整数 → <see cref="Vector3"/>（メートル）。</summary>
        public static Vector3 FromMillimeters(WorldFileModel.Vec3Int mm)
            => new Vector3(mm.x / 1000f, mm.y / 1000f, mm.z / 1000f);

        /// <summary>
        /// <see cref="Vector3"/>（メートル）→ ミリメートル整数。
        /// float をそのまま JSON に書くと往復誤差が出るため、整数へ丸めて保存する（設計 02 §3.4）。
        /// </summary>
        public static WorldFileModel.Vec3Int ToMillimeters(Vector3 meters)
            => new WorldFileModel.Vec3Int
            {
                x = Mathf.RoundToInt(meters.x * 1000f),
                y = Mathf.RoundToInt(meters.y * 1000f),
                z = Mathf.RoundToInt(meters.z * 1000f)
            };

        private static WorldFileModel.Vec3Int ToDto(Int3 v)
            => new WorldFileModel.Vec3Int { x = v.X, y = v.Y, z = v.Z };
    }
}
