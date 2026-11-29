namespace Mrocks.Core.Storage
{
    using System;
    using Mrocks.Core.Model;

    /// <summary>
    /// 保存 JSON の DTO（v1）。設計 02 §3.5。
    /// <see cref="UnityEngine.JsonUtility"/> 用なので public フィールドのみ・小文字始まり。
    /// JSON キー = フィールド名になる（保存形式の可読性を優先）。
    /// </summary>
    [Serializable]
    public sealed class WorldFileModel
    {
        /// <summary>現行スキーマバージョン。</summary>
        public const int CurrentSchemaVersion = 1;

        public int schemaVersion;

        /// <summary>情報のみ。移行判断には使わない。</summary>
        public string appVersion;

        public WorldMeta world;
        public GridDto grid;
        public BlockDto[] blocks;

        [Serializable]
        public sealed class WorldMeta
        {
            public string id;
            public string displayName;
            public string createdUtc;
            public string modifiedUtc;
        }

        [Serializable]
        public sealed class GridDto
        {
            public int cellSizeMm;
            public Vec3Int originMm;
            public float yawDegrees;
        }

        [Serializable]
        public struct Vec3Int
        {
            public int x;
            public int y;
            public int z;
        }

        [Serializable]
        public sealed class BlockDto
        {
            public Vec3Int cell;
            public Vec3Int size;

            /// <summary><see cref="BlockColorId"/> の名前。数値は並び替えで壊れるので使わない。</summary>
            public string color;

            public int alphaPercent;
        }
    }
}
