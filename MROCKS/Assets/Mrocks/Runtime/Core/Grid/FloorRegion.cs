namespace Mrocks.Core.Grid
{
    using System.Collections.Generic;
    using UnityEngine;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>
    /// 検出した床面（1 枚の水平多角形）。<b>ワールド座標</b>で持つ。
    /// 設計 02 §2.4 / 03 §1.6.4 / 04 T20-1。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜワールド座標か:</b>「現実の床」は原点再設定で動かない。フレームローカルで持つと
    /// 原点再設定のたびに回転・平行移動が必要になり、<see cref="GridRebase"/> の
    /// 「全ブロック一様移動」の前提（設計 02 §5.4）に余計な条件が増える。
    /// 設計 02 §2.4.1 の案 B（フレームローカル）・案 C（床を保存する）はどちらも却下されている。
    /// </para>
    /// <para>
    /// <b>高さは 1 つだけ持つ。</b>床は水平（法線は上向き）とみなす。Quest の Scene API
    /// （MRUK の床アンカー）は水平面を返すので、傾きは表現しない。
    /// </para>
    /// <para>
    /// <b>不変（イミュータブル）として扱う。</b><see cref="Create"/> は呼び出し元の配列を
    /// <b>コピーして保持する</b>。呼び出し側は書き換えないこと（<see cref="BoundaryXZ"/> は
    /// 読み取り専用の <see cref="IReadOnlyList{T}"/> で公開する）。
    /// </para>
    /// <para>
    /// <b>例外を投げない。</b>壊れた Scene データ（<c>null</c> / NaN / 3 点未満）でアプリを
    /// 止めないため、すべて「無効な床」（<see cref="IsValid"/> が <c>false</c>）として扱う。
    /// 「無効な床」を <see cref="Fallback"/> で置き換えるのは呼び出し側の責務
    /// （設計 02 §2.4.2 の表）。
    /// </para>
    /// <para>
    /// <b>MRUK の型（<c>MRUKRoom</c> / <c>MRUKAnchor</c>）はこの型に一切出さない。</b>
    /// <see cref="Vector2"/> / <see cref="Rect"/> は <c>Mrocks.Core</c> が既に使っている
    /// <c>UnityEngine</c> の math 型の範囲（<see cref="GridFrame"/> が <c>Vector3</c> を持つ）。
    /// ISDK・Meta SDK・uGUI には依存しない。
    /// </para>
    /// </remarks>
    public sealed class FloorRegion
    {
        /// <summary>
        /// 境界線上の点を「内側」と判定する許容値（m）。0.1mm。
        /// </summary>
        /// <remarks>
        /// <para>
        /// 境界線上の点を「外」に落とすと、<b>床の縁に沿ったセルが置けなくなる</b>
        /// （設計 02 §2.4.4）。<see cref="GridSpec.SnapEpsilonCells"/>（0.05mm）と<b>同じ桁</b>に揃える。
        /// </para>
        /// <para>
        /// <b><see cref="GridSpec.SnapEpsilonCells"/> を流用しない理由:</b> あちらは
        /// 「セル境界ちょうどのヒットを 1 セル手前に落とさない」ための<b>セル単位</b>の許容値で、
        /// こちらは<b>メートル単位の幾何</b>。意味が違う定数を共有すると、片方の都合で
        /// 変更したときにもう片方の境界が黙って動く（設計 02 §2.4.4 の注記）。
        /// </para>
        /// </remarks>
        public const float OnBoundaryEpsilonMeters = 1e-4f;

        /// <summary>
        /// 潰れた辺（長さがこれ未満）を輪郭から除く（m）。1mm。
        /// </summary>
        /// <remarks>
        /// 長さ 0 の辺は内外判定（crossing number）にも境界判定にも寄与しない。
        /// 残すと <c>xCross</c> の計算が退化して NaN を作り得る（設計 02 §2.4.4）。
        /// </remarks>
        public const float MinBoundaryEdgeMeters = 1e-3f;

        /// <summary>正規化済みの輪郭（ワールド XZ）。<b>呼び出し元の配列ではない</b>。</summary>
        private readonly Vector2[] _boundary;

        /// <summary>輪郭の外接矩形（ワールド XZ）。早期棄却に使う。</summary>
        private readonly Rect _boundsXZ;

        /// <summary>床の高さ（ワールド y, m）。Quest は tracking space の y=0 相当。</summary>
        public float HeightMeters { get; }

        /// <summary>
        /// 床の輪郭（ワールド XZ）。<b>時計回り / 反時計回りは問わない</b>（内外判定は偶奇規則）。
        /// 3 点未満なら「床が無い」を意味する（<see cref="IsValid"/> が <c>false</c>）。
        /// </summary>
        /// <remarks>
        /// <b>書き換えないこと。</b><see cref="Create"/> が作った <see cref="FloorRegion"/> は
        /// 不変として扱う（設計 02 §2.4.2）。
        /// </remarks>
        public IReadOnlyList<Vector2> BoundaryXZ => _boundary;

        /// <summary>
        /// 床の広がりの外接矩形（ワールド XZ）。グリッド線の走査範囲を決めるのに使う。
        /// </summary>
        public Rect BoundsXZ => _boundsXZ;

        /// <summary>この床が有効か（3 点以上の輪郭を持つか）。</summary>
        public bool IsValid => _boundary.Length >= 3;

        /// <summary>
        /// <see cref="Fallback"/> の半径（m）。±10m。
        /// </summary>
        /// <remarks>
        /// <b>グリッドの表示範囲と一致させる</b>（<see cref="GridSpec.DisplayHalfStepsX"/> ×
        /// <see cref="GridSpec.DisplayLineStepMeters"/> = 40 × 0.25m = 10m）。
        /// 一致していれば「見えているグリッド = 置ける範囲」が保たれる（設計 03 §1.6.4）。
        /// </remarks>
        public static float FallbackHalfSizeMeters => GridSpec.DisplayHalfStepsX * GridSpec.DisplayLineStepMeters;

        private FloorRegion(float heightMeters, Vector2[] boundary, Rect boundsXZ)
        {
            HeightMeters = heightMeters;
            _boundary = boundary;
            _boundsXZ = boundsXZ;
        }

        /// <summary>
        /// 輪郭から作る。3 点未満・非有限値は「無効な床」として扱う（<b>例外を投げない</b>）。
        /// </summary>
        /// <param name="heightMeters">床の高さ（ワールド y）。非有限値は 0 に落とす。</param>
        /// <param name="boundaryXZ">アンカー / プラットフォームから得た輪郭（ワールド XZ）。<c>null</c> 可。</param>
        /// <remarks>
        /// <b>非有限値（NaN / Infinity）を含む点は捨てる</b>（設計 02 §2.4.2 の表）。
        /// 残りが 3 点未満なら <see cref="IsValid"/> が <c>false</c> になる。
        /// <c>null</c> を渡しても例外を投げず、無効な床を返す。
        /// </remarks>
        public static FloorRegion Create(float heightMeters, IReadOnlyList<Vector2> boundaryXZ)
        {
            float height = IsFinite(heightMeters) ? heightMeters : 0f;

            int sourceCount = boundaryXZ?.Count ?? 0;
            if (sourceCount == 0)
            {
                return new FloorRegion(height, System.Array.Empty<Vector2>(), new Rect(0f, 0f, 0f, 0f));
            }

            // 呼び出し元の配列を参照し続けない（コピーして保持する）。
            var points = new List<Vector2>(sourceCount);
            for (int i = 0; i < sourceCount; i++)
            {
                Vector2 point = boundaryXZ[i];
                if (!IsFinite(point.x) || !IsFinite(point.y)) continue;
                points.Add(point);
            }

            if (points.Count == 0)
            {
                return new FloorRegion(height, System.Array.Empty<Vector2>(), new Rect(0f, 0f, 0f, 0f));
            }

            var array = points.ToArray();
            return new FloorRegion(height, array, ComputeBounds(array));
        }

        /// <summary>
        /// ワールド XZ 点が床の内側か。<b>境界上は内側</b>（設計 02 §2.4.4）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>アルゴリズム:</b> 水平レイキャスト（crossing number）の偶奇規則。
        /// 手順は設計 02 §2.4.4 のとおり。
        /// </para>
        /// <list type="number">
        /// <item><description>外接矩形の外（余白 0）なら早期棄却。</description></item>
        /// <item><description>各辺との交差回数を数え、奇数なら内側。</description></item>
        /// <item><description>各辺との距離が <see cref="OnBoundaryEpsilonMeters"/> 以内なら内側。</description></item>
        /// </list>
        /// <para>
        /// <b>無効な床（3 点未満）は常に <c>false</c>。</b>「床が無い」を「全面が床」と
        /// 取り違えないため。<see cref="Fallback"/> を挟むのは呼び出し側の責務。
        /// </para>
        /// </remarks>
        public bool ContainsXZ(Vector2 worldXZ)
        {
            if (!IsValid) return false;
            if (!IsFinite(worldXZ.x) || !IsFinite(worldXZ.y)) return false;

            // 手順 1: 外接矩形の外なら早期棄却（境界は棄却しない = 後段の境界判定に委ねる）。
            if (worldXZ.x < _boundsXZ.xMin || worldXZ.x > _boundsXZ.xMax) return false;
            if (worldXZ.y < _boundsXZ.yMin || worldXZ.y > _boundsXZ.yMax) return false;

            // 手順 2: 交差回数の偶奇。
            bool inside = false;
            for (int i = 0; i < _boundary.Length; i++)
            {
                Vector2 a = _boundary[i];
                Vector2 b = _boundary[(i + 1) % _boundary.Length];

                if ((b - a).sqrMagnitude < MinBoundaryEdgeMeters * MinBoundaryEdgeMeters) continue;

                // 「片方だけが点より上」のときだけ水平レイと交差する（両方が同じ側なら交差しない）。
                bool aAbove = a.y > worldXZ.y;
                bool bAbove = b.y > worldXZ.y;
                if (aAbove == bAbove) continue;

                float xCross = a.x + (worldXZ.y - a.y) * (b.x - a.x) / (b.y - a.y);
                if (worldXZ.x < xCross) inside = !inside;
            }

            // 手順 3: 境界上の点は内側（設計 02 §2.4.4）。
            float epsilonSquared = OnBoundaryEpsilonMeters * OnBoundaryEpsilonMeters;
            for (int i = 0; i < _boundary.Length; i++)
            {
                Vector2 a = _boundary[i];
                Vector2 b = _boundary[(i + 1) % _boundary.Length];

                if ((b - a).sqrMagnitude < MinBoundaryEdgeMeters * MinBoundaryEdgeMeters) continue;
                if (DistanceToSegmentSquared(worldXZ, a, b) <= epsilonSquared) return true;
            }

            // 手順 4（設計の手順 5）。
            return inside;
        }

        /// <summary>
        /// セルの水平範囲（最小コーナー + セル数）が床の内側に収まるか。
        /// <b>セルの水平 4 隅すべてが <see cref="ContainsXZ"/> を満たす</b>こと（設計 02 §2.4.4 の案 A）。
        /// </summary>
        /// <remarks>
        /// <b>中心だけを見る案（設計の案 B）は採らない。</b>中心が内側でも半分が床の外に出るので、
        /// 見た目と「置ける場所」が一致しない。
        /// </remarks>
        public bool ContainsCellFootprint(GridFrame frame, Int3 cell, Int3 sizeCells)
            => CountFootprintCornersInside(frame, cell, sizeCells) == 4;

        /// <summary>
        /// セルの水平 4 隅のうち床の内側にあるものの数（0〜4）。
        /// <b>「一部だけはみ出す」と「全部が外」を分けるのに使う</b>（設計 02 §2.4.5 の手順 4）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <see cref="ContainsCellFootprint"/> は「4 隅すべてが内側」の真偽しか返さない。
        /// 「床の上で半分だけ浮くブロック」（1〜3 隅）を拒否しつつ、「床の外へ張り出す接面配置」
        /// （0 隅）を許可するには、隅の<b>個数</b>が要る（設計 03 §1.6.6.4）。
        /// </para>
        /// <para>
        /// <b>Y は見ない。</b>床は水平なので、配置可否は水平 4 隅の XZ だけで決まる。
        /// </para>
        /// </remarks>
        public int CountFootprintCornersInside(GridFrame frame, Int3 cell, Int3 sizeCells)
        {
            if (!IsValid) return 0;
            if (sizeCells.X <= 0 || sizeCells.Z <= 0) return 0;

            float size = GridSpec.CellSizeMeters;
            float x0 = cell.X * size;
            float x1 = (cell.X + sizeCells.X) * size;
            float z0 = cell.Z * size;
            float z1 = (cell.Z + sizeCells.Z) * size;

            int inside = 0;
            if (ContainsXZ(ToWorldXZ(frame, x0, z0))) inside++;
            if (ContainsXZ(ToWorldXZ(frame, x1, z0))) inside++;
            if (ContainsXZ(ToWorldXZ(frame, x0, z1))) inside++;
            if (ContainsXZ(ToWorldXZ(frame, x1, z1))) inside++;

            return inside;
        }

        /// <summary>
        /// フォールバック（足下平面）。<see cref="FallbackHalfSizeMeters"/> の正方形。
        /// </summary>
        /// <remarks>
        /// <para>
        /// 設計 02 §2.4.2 の表: <c>HeightMeters</c> は 0、<c>BoundaryXZ</c> は ±10m の正方形 4 点、
        /// <c>BoundsXZ</c> は中心 = 足下 XZ / サイズ 20m × 20m。
        /// </para>
        /// <para>
        /// <b>高さを 0 に落とす理由:</b> <c>OVRManager._trackingOriginType = 1</c>（FloorLevel）なので
        /// tracking space の y=0 が床。頭の高さ（<c>feetPosition.y</c>）をそのまま使うと
        /// 床が目の高さに来る。
        /// </para>
        /// <para>
        /// <b>配置を禁止しない。</b>ユーザー決定 2026-11-30「足下平面へフォールバックし、
        /// トーストで知らせる。配置を禁止しない」（設計 03 §1.6.4）。
        /// </para>
        /// </remarks>
        public static FloorRegion Fallback(Vector3 feetPosition)
        {
            float centerX = IsFinite(feetPosition.x) ? feetPosition.x : 0f;
            float centerZ = IsFinite(feetPosition.z) ? feetPosition.z : 0f;

            float half = FallbackHalfSizeMeters;
            var boundary = new[]
            {
                new Vector2(centerX - half, centerZ - half),
                new Vector2(centerX + half, centerZ - half),
                new Vector2(centerX + half, centerZ + half),
                new Vector2(centerX - half, centerZ + half)
            };

            var bounds = new Rect(centerX - half, centerZ - half, half * 2f, half * 2f);
            return new FloorRegion(0f, boundary, bounds);
        }

        public override string ToString()
            => $"floor(h={HeightMeters:0.###}m, points={_boundary.Length}, bounds={_boundsXZ}, valid={IsValid})";

        /// <summary>フレームローカルの水平座標 → ワールド XZ。<b>yaw の回転は必ず <see cref="GridFrame"/> に任せる</b>。</summary>
        private static Vector2 ToWorldXZ(GridFrame frame, float localX, float localZ)
        {
            Vector3 world = frame.LocalToWorld(new Vector3(localX, 0f, localZ));
            return new Vector2(world.x, world.z);
        }

        private static Rect ComputeBounds(Vector2[] points)
        {
            float xMin = float.PositiveInfinity;
            float xMax = float.NegativeInfinity;
            float yMin = float.PositiveInfinity;
            float yMax = float.NegativeInfinity;

            for (int i = 0; i < points.Length; i++)
            {
                Vector2 p = points[i];
                if (p.x < xMin) xMin = p.x;
                if (p.x > xMax) xMax = p.x;
                if (p.y < yMin) yMin = p.y;
                if (p.y > yMax) yMax = p.y;
            }

            return new Rect(xMin, yMin, xMax - xMin, yMax - yMin);
        }

        /// <summary>点と線分の距離の二乗（境界判定用）。</summary>
        private static float DistanceToSegmentSquared(Vector2 point, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lengthSquared = ab.sqrMagnitude;
            if (lengthSquared <= 0f) return (point - a).sqrMagnitude;

            float t = Vector2.Dot(point - a, ab) / lengthSquared;
            t = Mathf.Clamp01(t);

            Vector2 closest = a + t * ab;
            return (point - closest).sqrMagnitude;
        }

        /// <summary>NaN / Infinity を弾く。<c>float.IsNaN</c> と <c>float.IsInfinity</c> の合成。</summary>
        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
