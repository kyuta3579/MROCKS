namespace Mrocks.App.World
{
    using System.Collections.Generic;
    using UnityEngine;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;

    /// <summary>1 個のブロックを描画するための決定（Transform に入れる値と見た目）。</summary>
    public readonly struct BlockDrawItem
    {
        public BlockDrawItem(int sourceIndex, Vector3 center, Quaternion rotation, Vector3 scale, BlockAppearance appearance)
        {
            SourceIndex = sourceIndex;
            Center = center;
            Rotation = rotation;
            Scale = scale;
            Appearance = appearance;
        }

        /// <summary><see cref="WorldData.Blocks"/> の添字。</summary>
        public int SourceIndex { get; }

        /// <summary>ワールド座標の中心（<see cref="GridFrame.CellCenterToWorld"/>）。</summary>
        public Vector3 Center { get; }

        /// <summary>ワールド回転（yaw のみ）。</summary>
        public Quaternion Rotation { get; }

        /// <summary>1m Cube プレハブに掛けるスケール。</summary>
        public Vector3 Scale { get; }

        /// <summary>マテリアル種別と色。</summary>
        public BlockAppearance Appearance { get; }
    }

    /// <summary>
    /// <see cref="WorldData"/> → 描画手順の純ロジック。設計 02 §6。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>不正ブロックはスキップして続行する</b>（設計 02 §6 の注記。1 個の壊れたブロックで
    /// ワールド全体を捨てない）。スキップした添字は <see cref="SkippedIndices"/> に残す。
    /// </para>
    /// <para>
    /// <see cref="MonoBehaviour"/> に依存しないので、EditMode でスキップ規則と座標変換を固定できる。
    /// </para>
    /// </remarks>
    public static class WorldRenderPlanner
    {
        /// <summary>描画手順の結果。</summary>
        public sealed class Plan
        {
            /// <summary>このフレームで採用する座標系（<c>world.Frame</c>）。</summary>
            public GridFrame Frame;

            /// <summary>描画するブロック。<b>不正なものは含まれない。</b></summary>
            public List<BlockDrawItem> Items = new List<BlockDrawItem>();

            /// <summary>スキップしたブロックの添字（ログ・UI 表示用）。</summary>
            public List<int> SkippedIndices = new List<int>();
        }

        /// <summary><see cref="WorldData"/> を描画手順へ変換する。</summary>
        public static Plan Build(WorldData world)
        {
            var plan = new Plan { Frame = GridFrame.Default };
            if (world?.Blocks == null) return plan;

            plan.Frame = world.Frame;

            for (int i = 0; i < world.Blocks.Count; i++)
            {
                BlockData block = world.Blocks[i];

                if (block == null || !block.IsValid())
                {
                    plan.SkippedIndices.Add(i);
                    continue;
                }

                plan.Items.Add(new BlockDrawItem(
                    i,
                    plan.Frame.CellCenterToWorld(block.Cell, block.SizeCells),
                    Quaternion.Euler(0f, plan.Frame.YawDegrees, 0f),
                    GridFrame.ScaleFor(block.SizeCells),
                    BlockAppearanceResolver.Resolve(block.Color, block.AlphaPercent)));
            }

            return plan;
        }
    }
}
