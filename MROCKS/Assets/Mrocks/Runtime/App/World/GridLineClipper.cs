namespace Mrocks.App.World
{
    using System.Collections.Generic;
    using UnityEngine;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Spec;

    /// <summary>
    /// 矩形のグリッド線を床ポリゴンでクリップする（純関数）。設計 03 §1.6.5。T21-1 / T21-2。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>入出力はどちらもフレームローカル座標。</b>呼び出し側（<see cref="GridLineRenderer"/>）が
    /// <see cref="GridFrame.WorldToLocal"/> で床ポリゴンをローカルへ落としてから渡し、
    /// 出力をそのままメッシュにする。原点・yaw は Transform が表現する（既存の前提を壊さない。
    /// 設計 03 §1.6.5.1 / 不変条件 I43）。
    /// </para>
    /// <para>
    /// <b>線は「軸に平行な直線」ではなく「矩形の走査線」として扱う。</b>
    /// X 方向の線は <c>z = k * 0.25</c> の水平線、Z 方向の線は <c>x = k * 0.25</c> の垂直線。
    /// ポリゴンの辺は任意方向なので、<b>走査線とポリゴン辺の交差</b>で切る（設計 03 §1.6.5.3）。
    /// </para>
    /// <para>
    /// <b>内外判定は <see cref="FloorRegion.ContainsXZ"/> を再利用する。</b>偶奇規則 + 「境界は内側」の
    /// 規則を 2 か所に書くと、片方だけ直したときにグリッドと配置可否（同じ判定を使う）が食い違う。
    /// 走査線ごとに <see cref="FloorRegion"/> を作り直さないよう、内部では 1 個を使い回す。
    /// </para>
    /// <para>
    /// <b>例外を投げない。</b>ポリゴンが <c>null</c> / 3 点未満なら矩形の線分をそのまま返す
    /// （後方互換。設計 03 §1.6.5.3 の手順 1）。
    /// </para>
    /// </remarks>
    public static class GridLineClipper
    {
        /// <summary>
        /// これ未満の長さの区間は捨てる（m）。1mm。
        /// </summary>
        /// <remarks>
        /// <para>
        /// 画面上で見えないうえ、板ポリゴン（<see cref="GridMeshBuilder.CreateRibbon"/>）が潰れて
        /// Z ファイティングを起こす。<b><see cref="GridSpec.DisplayLineLiftMeters"/>（1mm）と同じ桁</b>に揃える。
        /// </para>
        /// <para>
        /// <b><see cref="FloorRegion.MinBoundaryEdgeMeters"/> を流用しない理由:</b> あちらは
        /// 「ポリゴンの潰れた辺を捨てる」閾値で、こちらは「見えない線分を捨てる」閾値。
        /// 意味が違う定数を共有すると、片方の都合でもう片方が黙って動く（設計 03 §1.6.5.3 の注記）。
        /// </para>
        /// </remarks>
        public const float MinVisibleSegmentMeters = 1e-3f;

        /// <summary>
        /// 交差の重複を潰す許容値（m）。0.1mm。
        /// </summary>
        /// <remarks>
        /// 走査線がポリゴンの頂点をちょうど通るとき、隣り合う 2 辺が同じ交点を返す。
        /// <see cref="FloorRegion.OnBoundaryEpsilonMeters"/> と同じ値だが、
        /// <b>片方の都合で他方が動かないよう別の定数として持つ</b>（設計 03 §1.6.5.3 の注記）。
        /// </remarks>
        public const float OnBoundaryEpsilonMeters = 1e-4f;

        /// <summary>走査線の向き。<c>X</c> は「X 方向に伸びる線」。</summary>
        public enum ScanAxis
        {
            /// <summary>X 方向に伸びる線（固定座標は <c>z</c>）。</summary>
            X = 0,

            /// <summary>Z 方向に伸びる線（固定座標は <c>x</c>）。</summary>
            Z = 1
        }

        /// <summary>
        /// 矩形の走査線をポリゴンでクリップする。
        /// </summary>
        /// <param name="polygonLocalXZ">
        /// クリップに使うポリゴン（<b>フレームローカルの XZ</b>）。<c>null</c> / 3 点未満なら何もクリップしない
        /// （矩形のまま）。
        /// </param>
        /// <param name="halfSizeX">矩形の X 半径（m）。<see cref="GridLineSpec.HalfSizeMetersX"/>。</param>
        /// <param name="halfSizeZ">矩形の Z 半径（m）。<see cref="GridLineSpec.HalfSizeMetersZ"/>。</param>
        /// <param name="stepMeters">線の刻み（m）。<see cref="GridSpec.DisplayLineStepMeters"/>。</param>
        /// <param name="majorOnly">
        /// <c>true</c> なら主線だけ、<c>false</c> なら補助線だけ、<c>null</c> なら全部。
        /// <see cref="GridLineSpec"/> と同じ意味。
        /// </param>
        /// <param name="segments">追加先。null なら新しく作る。</param>
        /// <returns>始点・終点の並び（要素数は偶数）。<b>クリップで 0 本になれば空リスト</b>（I42）。</returns>
        /// <remarks>
        /// <b>走査線の本数は引数から算出する</b>（<c>halfSizeZ / stepMeters</c> の整数）。
        /// 既定値（10m / 0.25m）では <see cref="GridSpec.DisplayHalfStepsX"/> /
        /// <see cref="GridSpec.DisplayHalfStepsZ"/>（40）と一致する。
        /// </remarks>
        public static List<Vector3> BuildClippedSegments(
            IReadOnlyList<Vector2> polygonLocalXZ,
            float halfSizeX,
            float halfSizeZ,
            float stepMeters,
            bool? majorOnly,
            List<Vector3> segments = null)
        {
            // 手順 1: ポリゴンが無い / 3 点未満 → 矩形のまま（既存メソッドを呼び、挙動を変えない）。
            if (!IsUsable(polygonLocalXZ))
            {
                segments ??= new List<Vector3>(GridLineSpec.TotalLineCount * 2);
                AppendRectangleSegments(segments, majorOnly);
                return segments;
            }

            float step = stepMeters > 0f ? stepMeters : GridSpec.DisplayLineStepMeters;
            if (step <= 0f) return segments ?? new List<Vector3>();

            segments ??= new List<Vector3>(GridLineSpec.TotalLineCount * 2);

            var region = FloorRegion.Create(0f, polygonLocalXZ);
            if (!region.IsValid)
            {
                // 非有限値だけで構成されていた等。クリップできないので矩形へ倒す（例外は投げない）。
                AppendRectangleSegments(segments, majorOnly);
                return segments;
            }

            int halfStepsX = HalfSteps(halfSizeX, step);
            int halfStepsZ = HalfSteps(halfSizeZ, step);

            var crossings = new List<float>(16);
            var intervals = new List<Vector2>(4);

            // 手順 2: X 方向の線（Z を走査する）。
            for (int i = -halfStepsZ; i <= halfStepsZ; i++)
            {
                float z = i * step;
                if (!Matches(z, majorOnly)) continue;

                ClipScanLineCore(ScanAxis.X, z, -halfSizeX, halfSizeX, region, crossings, intervals);
                AppendIntervals(segments, intervals, fixedCoordinate: z, ScanAxis.X);
            }

            // 手順 3: Z 方向の線（X を走査する）。
            for (int i = -halfStepsX; i <= halfStepsX; i++)
            {
                float x = i * step;
                if (!Matches(x, majorOnly)) continue;

                ClipScanLineCore(ScanAxis.Z, x, -halfSizeZ, halfSizeZ, region, crossings, intervals);
                AppendIntervals(segments, intervals, fixedCoordinate: x, ScanAxis.Z);
            }

            // 手順 4: そのまま返す（0 本でも正常）。
            return segments;
        }

        /// <summary>
        /// 1 本の走査線（軸に平行）をポリゴンで切った区間のリストを返す。
        /// </summary>
        /// <param name="axis">走査線の向き。<c>X</c> なら「X 方向に伸びる線」。</param>
        /// <param name="coordinate">走査線の固定座標（<c>axis == X</c> なら <c>z</c>）。</param>
        /// <param name="min">走査線が伸びる範囲の下限（矩形の端）。</param>
        /// <param name="max">同上限。</param>
        /// <param name="polygonLocalXZ">ポリゴン（ローカル XZ）。</param>
        /// <param name="intervals">結果（<c>[t0, t1]</c> の並び。<c>x</c> = 始点 / <c>y</c> = 終点）。</param>
        /// <remarks>
        /// <b>ポリゴンが無い（<c>null</c> / 3 点未満）ときは「クリップしない」= <c>[min, max]</c> 1 区間</b>を返す。
        /// <see cref="BuildClippedSegments"/> の「ポリゴンが無ければ矩形のまま」と同じ契約に揃える
        /// （同じ関数の中で 2 つの解釈を持たない）。
        /// </remarks>
        public static void ClipScanLine(
            ScanAxis axis,
            float coordinate,
            float min,
            float max,
            IReadOnlyList<Vector2> polygonLocalXZ,
            List<Vector2> intervals)
        {
            if (intervals == null) return;
            intervals.Clear();
            if (max <= min) return;

            if (!IsUsable(polygonLocalXZ))
            {
                intervals.Add(new Vector2(min, max));
                return;
            }

            var region = FloorRegion.Create(0f, polygonLocalXZ);
            if (!region.IsValid)
            {
                intervals.Add(new Vector2(min, max));
                return;
            }

            ClipScanLineCore(axis, coordinate, min, max, region, new List<float>(16), intervals);
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        /// <summary>クリップできるポリゴンか（<c>null</c> / 3 点未満を弾く）。</summary>
        private static bool IsUsable(IReadOnlyList<Vector2> polygonLocalXZ)
            => polygonLocalXZ != null && polygonLocalXZ.Count >= 3;

        /// <summary>矩形の線分を既存メソッド経由で追加する（クリップしない経路の挙動を変えない）。</summary>
        private static void AppendRectangleSegments(List<Vector3> segments, bool? majorOnly)
        {
            if (majorOnly.HasValue)
            {
                if (majorOnly.Value) GridLineSpec.BuildMajorSegments(segments);
                else GridLineSpec.BuildMinorSegments(segments);
                return;
            }

            GridLineSpec.BuildSegments(segments);
        }

        /// <summary>±ステップ数。既定値（10m / 0.25m）で 40 になる。</summary>
        private static int HalfSteps(float halfSizeMeters, float stepMeters)
        {
            if (halfSizeMeters <= 0f) return 0;

            float steps = halfSizeMeters / stepMeters;
            return Mathf.Max(0, Mathf.RoundToInt(steps));
        }

        /// <summary>
        /// 主線 / 補助線の判定。<b><see cref="GridLineSpec.IsMajorCoordinate"/> を共有する</b>
        /// （2 か所に書かない）。
        /// </summary>
        private static bool Matches(float coordinate, bool? majorOnly)
        {
            if (!majorOnly.HasValue) return true;

            bool isMajor = GridLineSpec.IsMajorCoordinate(coordinate);
            return majorOnly.Value ? isMajor : !isMajor;
        }

        /// <summary>区間を線分（始点・終点）として追加する。<see cref="MinVisibleSegmentMeters"/> 未満は捨てる。</summary>
        private static void AppendIntervals(
            List<Vector3> segments, List<Vector2> intervals, float fixedCoordinate, ScanAxis axis)
        {
            for (int i = 0; i < intervals.Count; i++)
            {
                float t0 = intervals[i].x;
                float t1 = intervals[i].y;

                if (t1 - t0 < MinVisibleSegmentMeters) continue;

                if (axis == ScanAxis.X)
                {
                    segments.Add(new Vector3(t0, 0f, fixedCoordinate));
                    segments.Add(new Vector3(t1, 0f, fixedCoordinate));
                }
                else
                {
                    segments.Add(new Vector3(fixedCoordinate, 0f, t0));
                    segments.Add(new Vector3(fixedCoordinate, 0f, t1));
                }
            }
        }

        /// <summary>
        /// 走査線 1 本のクリップ本体（設計 03 §1.6.5.3 の手順 1〜6）。
        /// <b><see cref="FloorRegion"/> を受け取る</b>のは、走査線ごとにポリゴンを作り直さないため。
        /// </summary>
        private static void ClipScanLineCore(
            ScanAxis axis,
            float coordinate,
            float min,
            float max,
            FloorRegion region,
            List<float> crossings,
            List<Vector2> intervals)
        {
            intervals.Clear();
            crossings.Clear();

            IReadOnlyList<Vector2> polygon = region.BoundaryXZ;
            int count = polygon.Count;
            float degenerateSquared = FloorRegion.MinBoundaryEdgeMeters * FloorRegion.MinBoundaryEdgeMeters;

            // 手順 2: 各辺と走査線の交点（軸座標）を集める。
            for (int i = 0; i < count; i++)
            {
                Vector2 a = polygon[i];
                Vector2 b = polygon[(i + 1) % count];

                if ((b - a).sqrMagnitude < degenerateSquared) continue;

                float aAxis = axis == ScanAxis.X ? a.y : a.x;
                float bAxis = axis == ScanAxis.X ? b.y : b.x;
                float aAlong = axis == ScanAxis.X ? a.x : a.y;
                float bAlong = axis == ScanAxis.X ? b.x : b.y;

                bool aOnLine = Mathf.Abs(aAxis - coordinate) <= OnBoundaryEpsilonMeters;
                bool bOnLine = Mathf.Abs(bAxis - coordinate) <= OnBoundaryEpsilonMeters;

                if (aOnLine && bOnLine)
                {
                    // 走査線が辺と重なる（辺が走査線に平行で同じ高さ）。
                    // 区間の端として両端を入れる（重複は手順 3 で潰す）。
                    AddCrossing(crossings, aAlong);
                    AddCrossing(crossings, bAlong);
                    continue;
                }

                if (aOnLine)
                {
                    // 走査線が頂点を通る。隣の辺でも同じ点が拾われるが、重複は後で潰す。
                    AddCrossing(crossings, aAlong);
                    continue;
                }

                if (bOnLine)
                {
                    AddCrossing(crossings, bAlong);
                    continue;
                }

                float da = aAxis - coordinate;
                float db = bAxis - coordinate;

                // 両方が同じ側なら交差しない（跨ぐときだけ 1 点で交わる）。
                if ((da > 0f) == (db > 0f)) continue;

                float tCross = aAlong + (coordinate - aAxis) * (bAlong - aAlong) / (bAxis - aAxis);
                AddCrossing(crossings, tCross);
            }

            // 手順 3: 昇順ソート + 重複（差 < OnBoundaryEpsilonMeters）を潰す。
            if (crossings.Count < 2) return;

            crossings.Sort();

            int unique = 1;
            for (int i = 1; i < crossings.Count; i++)
            {
                if (crossings[i] - crossings[unique - 1] < OnBoundaryEpsilonMeters) continue;
                crossings[unique] = crossings[i];
                unique++;
            }

            // 手順 4/5: 2 個ずつ組にし、中点がポリゴンの内側の区間だけ残す。
            // 偶奇だけに頼らないのは、走査線がポリゴンの頂点を通るときに交差数が奇数になり得るため
            // （設計 03 §1.6.5.3 の手順 5）。
            //
            // ★このガードは「自己交差するポリゴン」でしか発火しない。単純な多角形では
            //   交点の組が必ず内側に対応するので、EditMode テストでは観測できない
            //   （ミューテーション検証で確認済み）。**削除しないこと**（MRUK の輪郭が
            //   自己交差する可能性を排除できない。設計 02 §2.4.4 と同じ防御）。
            for (int i = 0; i + 1 < unique; i += 2)
            {
                float t0 = crossings[i];
                float t1 = crossings[i + 1];
                if (t1 - t0 <= 0f) continue;

                float mid = (t0 + t1) * 0.5f;
                Vector2 midPoint = axis == ScanAxis.X
                    ? new Vector2(mid, coordinate)
                    : new Vector2(coordinate, mid);

                if (!region.ContainsXZ(midPoint)) continue;

                // ★矩形の外へはみ出す区間は「捨てる」のではなく「矩形の端で切る」。
                // 捨てると、矩形より大きいポリゴン（部屋が ±10m より広い）で
                // 交点が全部範囲外になり **線が 0 本** になる（実測で踏んだ）。
                float clipped0 = Mathf.Max(t0, min);
                float clipped1 = Mathf.Min(t1, max);
                if (clipped1 - clipped0 <= 0f) continue;

                intervals.Add(new Vector2(clipped0, clipped1));
            }
        }

        /// <summary>有限値だけを追加する（範囲での足切りはしない）。</summary>
        /// <remarks>
        /// <b>範囲外の交点を捨ててはいけない。</b>ポリゴンが矩形より大きいとき、走査線の
        /// 交点はすべて矩形の外にあり、捨てると「ポリゴンが矩形を覆っている = 全線を引くべき」
        /// 場面で 0 本になる。範囲は区間を作った後で矩形の端にクランプする。
        /// </remarks>
        private static void AddCrossing(List<float> crossings, float value)
        {
            if (!IsFinite(value)) return;
            crossings.Add(value);
        }

        /// <summary>NaN / Infinity を弾く。</summary>
        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }

    /// <summary>
    /// 床ポリゴンの指紋（FNV-1a）。<b>ポリゴンが変わったときだけ</b>グリッドのメッシュを作り直すため。
    /// 設計 03 §1.6.5.4 の <c>FloorPolygonFingerprint.Of</c>。T21-2。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>ワールド座標のまま指紋を取る。</b>フレームローカルへ落としてから指紋を取ると、
    /// <b>原点再設定で指紋が変わって無駄にメッシュを作り直す</b>。床は現実に固定なので、
    /// ワールド座標の指紋は原点再設定で変わらない（不変条件 I41）。
    /// </para>
    /// <para>
    /// <b>なぜ値の比較ではなく指紋か:</b><see cref="FloorSurfaceSnapshot.Fingerprint"/> と同じ理由。
    /// MRUK は毎回「同じ内容の別配列」を返すので、<see cref="IReadOnlyList{T}"/> の参照比較では
    /// 「同じ床」を判定できない（設計 01 §5.8.2）。ただし<b>この指紋はサービス側の
    /// <c>FloorSurfaceSnapshot.Fingerprint</c> を置き換えるものではない</b>（あちらは状態も混ぜる）。
    /// </para>
    /// <para>
    /// <b>32bit の FNV-1a を使う理由:</b> 保持先（<c>GridLineRenderer._polygonFingerprint</c>）と
    /// 戻り値が <c>int</c> であり、<c>FloorSurfaceSnapshot.ComputeFingerprint</c> と同じ実装に揃えると
    /// 「床の指紋」の作り方が 1 通りに保たれる。衝突確率はこの用途（メッシュ再生成の判定）で十分小さい。
    /// </para>
    /// </remarks>
    internal static class FloorPolygonFingerprint
    {
        /// <summary>ポリゴンが無い（= 矩形のグリッド）を表す指紋。</summary>
        public const int None = 0;

        private const uint FnvOffsetBasis = 2166136261u;
        private const uint FnvPrime = 16777619u;

        /// <summary>
        /// ワールド XZ のポリゴンから指紋を作る。<c>null</c> / 3 点未満は <see cref="None"/>（矩形）。
        /// </summary>
        public static int Of(IReadOnlyList<Vector2> polygonWorldXZ)
        {
            if (polygonWorldXZ == null || polygonWorldXZ.Count < 3) return None;

            uint hash = FnvOffsetBasis;

            hash = Mix(hash, (uint)polygonWorldXZ.Count);
            for (int i = 0; i < polygonWorldXZ.Count; i++)
            {
                hash = Mix(hash, FloatBits(polygonWorldXZ[i].x));
                hash = Mix(hash, FloatBits(polygonWorldXZ[i].y));
            }

            // 0 は「矩形」の予約値なので、偶然 0 になったら 1 へ寄せる（None と衝突させない）。
            int fingerprint = unchecked((int)hash);
            return fingerprint == None ? 1 : fingerprint;
        }

        private static uint Mix(uint hash, uint value) => unchecked((hash ^ value) * FnvPrime);

        /// <summary><c>float</c> のビット表現。<c>-0f</c> と <c>0f</c> は同じ座標として扱う。</summary>
        private static uint FloatBits(float value)
            => value == 0f ? 0u : unchecked((uint)System.BitConverter.SingleToInt32Bits(value));
    }
}
