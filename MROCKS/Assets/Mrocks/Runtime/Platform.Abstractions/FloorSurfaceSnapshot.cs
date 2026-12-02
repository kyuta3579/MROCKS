namespace Mrocks.Platform
{
    using System.Collections.Generic;
    using UnityEngine;
    using Mrocks.Core.Grid;

    /// <summary>
    /// 床のスナップショット（不変）。<see cref="Region"/> と<b>なぜその状態か</b>を対で持つ。
    /// 設計 01 §5.8.2。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>値型にして <c>null</c> を表現不能にする。</b><see cref="IFloorSurfaceProvider.Current"/> の
    /// 契約「<b>必ず非 null を返す</b>」を型で担保する（設計 03 §7 の I44）。
    /// </para>
    /// <para>
    /// <b><see cref="Region"/> は必ず非 null・必ず <see cref="FloorRegion.IsValid"/>。</b>
    /// 無効な床を provider が返した場合は、受け取る側（<c>FloorSurfaceService</c>）が
    /// <see cref="FloorRegion.Fallback"/> に差し替える。この型自身は差し替えない
    /// （「無効な床」と「フォールバックした床」を混同しないため。設計 02 §2.4.2 の表）。
    /// </para>
    /// </remarks>
    public readonly struct FloorSurfaceSnapshot
    {
        /// <summary>床。必ず非 null・必ず <see cref="FloorRegion.IsValid"/>。</summary>
        public FloorRegion Region { get; }

        /// <summary>現在の状態（トーストの文言選択に使う）。</summary>
        public FloorSurfaceStatus Status { get; }

        /// <summary>
        /// 状態の理由（診断ログ・トースト用）。<see cref="FloorSurfaceStatus.Detected"/> なら空文字。
        /// </summary>
        /// <example>
        /// "MRUK がシーンに居ない" / "MRUK が未初期化" / "部屋が無い（Space Setup 未実施）" /
        /// "床アンカーが無い" / "床アンカーの輪郭が 3 点未満"
        /// </example>
        public string Reason { get; }

        /// <summary>
        /// 変化を検出するための指紋（輪郭の頂点数 + 各点のビット表現 + 高さ）。
        /// </summary>
        /// <remarks>
        /// <b>値の比較ではなく指紋で「変わった」を判定する理由:</b>
        /// MRUK は毎フレーム<b>同じ内容の別配列</b>を返し得る。<see cref="FloorRegion"/> は
        /// <see cref="IReadOnlyList{T}"/> を参照比較するしかないので、<c>Equals</c> では
        /// 「同じ床」を判定できない（設計 01 §5.8.2 の表）。
        /// </remarks>
        public int Fingerprint { get; }

        /// <summary>スナップショットを作る。指紋は引数から計算する（呼び出し側に計算させない）。</summary>
        public FloorSurfaceSnapshot(FloorRegion region, FloorSurfaceStatus status, string reason = "")
        {
            Region = region;
            Status = status;
            Reason = reason ?? string.Empty;
            Fingerprint = ComputeFingerprint(region, status);
        }

        /// <summary>
        /// フォールバック床のスナップショット（<see cref="FloorRegion.Fallback"/> + 理由）。
        /// </summary>
        /// <remarks>
        /// <b>配置を禁止しない。</b>床が無くてもアプリはフル機能で動く（設計 03 §1.6.4）。
        /// </remarks>
        public static FloorSurfaceSnapshot Fallback(Vector3 feetPosition, string reason)
            => new FloorSurfaceSnapshot(
                FloorRegion.Fallback(feetPosition),
                FloorSurfaceStatus.Fallback,
                reason);

        /// <summary>
        /// FNV-1a（32bit）。輪郭の点数・各点の <c>float</c> ビット表現・床の高さ・状態を混ぜる。
        /// </summary>
        /// <remarks>
        /// <b>状態も混ぜる理由:</b> 「検出成功 → フォールバック」で輪郭がたまたま同じ形になる
        /// ことは無いが、<see cref="Status"/> が変われば購読側は文言を変える必要がある。
        /// 指紋 1 つで「再構築が必要か」を判定できるようにしておく。
        /// </remarks>
        private static int ComputeFingerprint(FloorRegion region, FloorSurfaceStatus status)
        {
            const uint FnvOffsetBasis = 2166136261u;
            const uint FnvPrime = 16777619u;

            uint hash = FnvOffsetBasis;

            hash = Mix(hash, (uint)status, FnvPrime);
            hash = Mix(hash, region == null ? 0u : (uint)region.BoundaryXZ.Count, FnvPrime);

            if (region != null)
            {
                hash = Mix(hash, FloatBits(region.HeightMeters), FnvPrime);

                IReadOnlyList<Vector2> boundary = region.BoundaryXZ;
                for (int i = 0; i < boundary.Count; i++)
                {
                    hash = Mix(hash, FloatBits(boundary[i].x), FnvPrime);
                    hash = Mix(hash, FloatBits(boundary[i].y), FnvPrime);
                }
            }

            return unchecked((int)hash);
        }

        private static uint Mix(uint hash, uint value, uint prime)
            => unchecked((hash ^ value) * prime);

        /// <summary>
        /// <c>float</c> のビット表現。<c>-0f</c> と <c>0f</c> は同じ床なので同じ値に寄せる。
        /// </summary>
        private static uint FloatBits(float value)
            => value == 0f ? 0u : unchecked((uint)System.BitConverter.SingleToInt32Bits(value));
    }
}
