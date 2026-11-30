namespace Mrocks.Core.Grid
{
    using UnityEngine;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>
    /// 原点再設定時のセル座標の再量子化。設計 02 §5。
    /// 「ブロックは現実世界に留まり、新フレームでのセル座標を再計算する」（案 A）。
    /// </summary>
    public static class GridRebase
    {
        /// <summary>
        /// 旧原点でのセル座標を、新原点でのセル座標へ変換する。
        /// 前提: <c>YawDegrees</c> は old/new で同一。違えば <see cref="System.ArgumentException"/>（設計 02 §5.5）。
        /// </summary>
        public static Int3 RebaseCell(Int3 cellOld, GridFrame oldFrame, GridFrame newFrame)
        {
            if (!Mathf.Approximately(oldFrame.YawDegrees, newFrame.YawDegrees))
                throw new System.ArgumentException("Yaw changes are not supported by rebase.");

            Int3 delta = CellDelta(oldFrame.Origin, newFrame.Origin, oldFrame.YawDegrees);
            return new Int3(cellOld.X + delta.X, cellOld.Y + delta.Y, cellOld.Z + delta.Z);
        }

        /// <summary>
        /// 全ブロックに共通のセル差分。設計 02 §5.4 の一様性により、これ 1 つで足りる。
        /// </summary>
        public static Int3 CellDelta(Vector3 originOld, Vector3 originNew, float yawDegrees)
        {
            Vector3 d = Quaternion.Euler(0f, -yawDegrees, 0f) * (originOld - originNew);
            return new Int3(Quantize(d.x), Quantize(d.y), Quantize(d.z));
        }

        /// <summary>
        /// 半端を +∞ 方向へ丸める量子化。<c>floor(v / 0.5 + 0.5)</c> に許容値 <see cref="GridSpec.SnapEpsilonCells"/> を足す。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <see cref="Mathf.Round"/> は banker's rounding で <c>Round(0.5f) == 0</c> / <c>Round(1.5f) == 2</c> と
        /// 非対称なので使わない（設計 02 §5.2）。<see cref="Mathf.FloorToInt"/> は負値でも床方向へ丸める。
        /// </para>
        /// <para>
        /// <b>設計からの逸脱（意図的）:</b> 設計 02 §5.2 は <c>floor(v / 0.5 + 0.5)</c> と素朴に書くが、
        /// <see cref="Quaternion.Euler"/> を通した差分は「ちょうど半セル（0.25m）」の点が
        /// <c>-6e-08</c> のような負の極小値になり、<c>floor</c> で 1 セル下へ落ちる。
        /// delta は全ブロック共通なので、そこで落ちると<b>ワールド全体が 0.5m ジャンプ</b>し、
        /// 設計 02 §5.4 の「変位 ≤ 0.25m/軸」保証が破れる。
        /// <see cref="GridSnapper"/> と同じ許容値（<see cref="GridSpec.SnapEpsilonCells"/>）で吸収する。
        /// </para>
        /// </remarks>
        public static int Quantize(float localMeters)
            => Mathf.FloorToInt(localMeters / GridSpec.CellSizeMeters + 0.5f + GridSpec.SnapEpsilonCells);

        /// <summary>
        /// 設計 02 §5.3 の実装シーケンス。原点を差し替え、全ブロックのセルを共通 delta で再配置する。
        /// </summary>
        /// <param name="world">対象ワールド。null は無視。</param>
        /// <param name="newOrigin">新しい原点（床の点。y は 0 に落とす）。</param>
        /// <returns>全ブロックに適用したセル差分。変化なしなら <see cref="Int3.Zero"/>。</returns>
        /// <remarks>
        /// delta を先に計算してから原点を書き換える（順序を逆にすると delta が 0 になる）。
        /// </remarks>
        public static Int3 RebaseWorld(WorldData world, Vector3 newOrigin)
        {
            if (world == null) return Int3.Zero;

            var oldFrame = world.Frame;
            Vector3 normalizedOrigin = new Vector3(newOrigin.x, 0f, newOrigin.z);

            // 1) delta を旧原点のまま計算する。
            Int3 delta = CellDelta(oldFrame.Origin, normalizedOrigin, oldFrame.YawDegrees);

            // 2) 原点を更新する（delta 計算より後）。
            world.Frame = new GridFrame
            {
                Origin = normalizedOrigin,
                YawDegrees = oldFrame.YawDegrees
            };

            // 3) 全ブロックへ同一 delta を適用する。
            if (world.Blocks != null)
            {
                for (int i = 0; i < world.Blocks.Count; i++)
                {
                    var block = world.Blocks[i];
                    if (block == null) continue;

                    Int3 shifted = block.Cell + delta;
                    if (shifted.Y < 0)
                    {
                        // 設計 02 §5.3: 本来発生しない（両原点とも y=0）。発生したら記録してクランプ。
                        Debug.LogError(
                            $"[MROCKS] GridRebase: block {i} の cell.Y が負になりました {block.Cell} + {delta}。0 にクランプします。");
                        shifted.Y = 0;
                    }

                    block.Cell = shifted;
                }
            }

            return delta;
        }
    }
}
