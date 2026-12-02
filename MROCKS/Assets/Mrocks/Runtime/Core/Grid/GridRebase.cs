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
        /// <param name="newOrigin">
        /// 新しい原点（床の点）。<b><c>y</c> は「そのときの床の高さ」</b>としてそのまま使う
        /// （呼び出し側 = <c>AppRoot.GetHeadPosition</c> が検出値を入れる）。<b>0 に落とさない。</b>
        /// </param>
        /// <returns>全ブロックに適用したセル差分。変化なしなら <see cref="Int3.Zero"/>。</returns>
        /// <remarks>
        /// <para>
        /// delta を先に計算してから原点を書き換える（順序を逆にすると delta が 0 になる）。
        /// </para>
        /// <para>
        /// <b>y を保持する理由（不変条件 I48）:</b> 階段を上って原点を再設定すると
        /// <c>delta.Y = Quantize(oldY - newY)</c> が負になり、1 階のブロックの <c>Cell.Y</c> も負になる。
        /// 以前はここで <c>y = 0</c> に落としていたため、床が tracking space の y=0 に無い部屋で
        /// 原点の高さが現実と合わなかった（<c>findings.md</c> §30）。
        /// </para>
        /// <para>
        /// <b>非有限値だけ旧原点の y へ落とす。</b>壊れた入力 1 つで <c>Origin.y</c> を NaN にすると
        /// 座標変換がすべて NaN になり、<b>ブロックが 1 個も描画されない</b>
        /// （<c>findings.md</c> §22 と同種の障害）。XZ も同じ扱いにする。
        /// </para>
        /// </remarks>
        public static Int3 RebaseWorld(WorldData world, Vector3 newOrigin)
        {
            if (world == null) return Int3.Zero;

            var oldFrame = world.Frame;
            Vector3 normalizedOrigin = Sanitize(newOrigin, oldFrame.Origin);

            // 1) delta を旧原点のまま計算する。
            Int3 delta = CellDelta(oldFrame.Origin, normalizedOrigin, oldFrame.YawDegrees);

            // 2) 原点を更新する（delta 計算より後）。
            world.Frame = new GridFrame
            {
                Origin = normalizedOrigin,
                YawDegrees = oldFrame.YawDegrees
            };

            // 3) 全ブロックへ同一 delta を適用する。
            // ★Phase 23（ユーザー決定 2026-12-01）: 負の Cell.Y を許可したので、クランプしない。
            // クランプすると「2 階へ原点を移した瞬間に 1 階のブロックが Cell.Y = 0 に潰れて重なる」
            // （設計 02 §5.6 例 7 / H12）。一様性（§5.4）を保つには全ブロックに同じ delta を足すだけにする。
            if (world.Blocks != null)
            {
                for (int i = 0; i < world.Blocks.Count; i++)
                {
                    var block = world.Blocks[i];
                    if (block == null) continue;

                    block.Cell = block.Cell + delta;
                }
            }

            return delta;
        }

        /// <summary>
        /// 新しい原点を「使える値」に整える。<b>非有限値だけ</b> <paramref name="fallback"/> へ落とす。
        /// </summary>
        /// <remarks>
        /// <b>y を 0 に落とさないのが要点。</b>ここで 0 に落とすと、床が tracking space の y=0 に
        /// 無い部屋で原点の高さが現実と合わない（<c>findings.md</c> §30 の不具合そのもの）。
        /// 非有限値のときだけ旧原点の値を使う（壊れた入力でワールド全体を NaN にしない）。
        /// </remarks>
        private static Vector3 Sanitize(Vector3 candidate, Vector3 fallback)
            => new Vector3(
                float.IsNaN(candidate.x) || float.IsInfinity(candidate.x) ? fallback.x : candidate.x,
                float.IsNaN(candidate.y) || float.IsInfinity(candidate.y) ? fallback.y : candidate.y,
                float.IsNaN(candidate.z) || float.IsInfinity(candidate.z) ? fallback.z : candidate.z);
    }
}
