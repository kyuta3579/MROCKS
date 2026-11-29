namespace Mrocks.App.Interaction
{
    using UnityEngine;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;

    /// <summary>配置先の決まり方。ログと UI の分岐に使う。</summary>
    public enum PlacementTargetKind
    {
        /// <summary>配置先が無い（レイが使えない / 距離が範囲外）。</summary>
        None = 0,

        /// <summary>既存のコライダー（ブロック以外の床・壁など）に当たった。</summary>
        WorldSurface = 1,

        /// <summary>コライダーには当たらず、レイと床平面（y = 0）の交点を採用した。</summary>
        FloorPlane = 2,

        /// <summary>床とも交差しない（空を向いている）。<c>origin + forward * 3m</c> を採用した。</summary>
        Air = 3,

        /// <summary>配置済みブロックに当たった。<b>配置ではなく削除</b>になる。</summary>
        ExistingBlock = 4
    }

    /// <summary>レイキャストの結果（<see cref="BlockPlacementPlanner"/> の入力）。</summary>
    public readonly struct PlacementProbe
    {
        private PlacementProbe(bool hasHit, Vector3 point, int existingBlockIndex)
        {
            HasHit = hasHit;
            Point = point;
            ExistingBlockIndex = existingBlockIndex;
        }

        /// <summary>コライダーに当たったか。</summary>
        public bool HasHit { get; }

        /// <summary>当たった点（ワールド座標）。</summary>
        public Vector3 Point { get; }

        /// <summary>当たったのが配置済みブロックならその添字。そうでなければ -1。</summary>
        public int ExistingBlockIndex { get; }

        /// <summary>当たらなかった。</summary>
        public static PlacementProbe Miss => new PlacementProbe(false, default, -1);

        /// <summary>既存ブロック以外の面に当たった。</summary>
        public static PlacementProbe Surface(Vector3 point) => new PlacementProbe(true, point, -1);

        /// <summary>配置済みブロックに当たった（削除対象）。</summary>
        public static PlacementProbe Block(Vector3 point, int blockIndex)
            => new PlacementProbe(true, point, blockIndex);
    }

    /// <summary>1 フレーム分の配置判断。</summary>
    public readonly struct PlacementTarget
    {
        public PlacementTarget(PlacementTargetKind kind, Vector3 point, Int3 cell, int existingBlockIndex)
        {
            Kind = kind;
            Point = point;
            Cell = cell;
            ExistingBlockIndex = existingBlockIndex;
        }

        /// <summary>配置先の決まり方。</summary>
        public PlacementTargetKind Kind { get; }

        /// <summary>スナップ前のヒット点（ワールド座標）。</summary>
        public Vector3 Point { get; }

        /// <summary>スナップ後の最小コーナーセル。配置しない場合は既定値。</summary>
        public Int3 Cell { get; }

        /// <summary>削除対象の <see cref="WorldData.Blocks"/> 添字。削除でなければ -1。</summary>
        public int ExistingBlockIndex { get; }

        /// <summary>このフレームはブロックを削除するか。</summary>
        public bool IsDeletion => Kind == PlacementTargetKind.ExistingBlock;

        /// <summary>このフレームはブロックを配置できるか。</summary>
        public bool HasPlacement => Kind != PlacementTargetKind.None && !IsDeletion;

        /// <summary>配置先が無い。</summary>
        public static PlacementTarget None => new PlacementTarget(PlacementTargetKind.None, default, Int3.Zero, -1);
    }

    /// <summary>
    /// レイ → 配置先セル / 削除対象の決定（純ロジック）。設計 03 §1.6 の手順 3〜5。
    /// </summary>
    /// <remarks>
    /// <para>手順（設計 03 §1.6）:</para>
    /// <list type="number">
    /// <item><description>コライダーのヒット（<c>MrocksBlock</c> + <c>Default</c>）を採用する</description></item>
    /// <item><description>当たらなければレイと床平面（y = 0）の交点を採用する</description></item>
    /// <item><description>それも無ければ <c>origin + forward * airDistance</c> を採用する（空中配置）</description></item>
    /// </list>
    /// <para>
    /// <b>ヒットしたのが配置済みブロックなら削除</b>（ユーザー承認済み）。配置と同じトリガーで
    /// 競合しないよう、優先順位は「削除 &gt; 配置」の 1 本にする。
    /// </para>
    /// <para>
    /// <b>原点が (0,0,0) のレイは未初期化として弾く</b>（Phase 4-A の懸念 2）。
    /// <c>RayInteractor</c> が起動直後に原点を返す間、そこへブロックが飛ぶのを防ぐ。
    /// </para>
    /// </remarks>
    public static class BlockPlacementPlanner
    {
        /// <summary>原点を「未初期化」と判定する二乗距離の閾値（m²）。</summary>
        /// <remarks>
        /// 実際に手をかざしたレイの原点はトラッキング原点から 0.3m 以上離れる。
        /// 0.1mm（1e-8 m²）を下回るのは「初期化前の <c>Vector3.zero</c>」だけとみなしてよい。
        /// </remarks>
        public const float UninitializedOriginSqrMagnitude = 1e-8f;

        /// <summary>方向ベクトルがゼロでないとみなす閾値。</summary>
        public const float MinimumDirectionSqrMagnitude = 1e-8f;

        /// <summary>空中配置の距離（m）。設計 03 §1.6 手順 4c。</summary>
        public const float DefaultAirDistance = 3.0f;

        /// <summary>このレイを配置判断に使ってよいか。</summary>
        public static bool IsRayUsable(in Ray ray)
            => ray.origin.sqrMagnitude > UninitializedOriginSqrMagnitude
            && ray.direction.sqrMagnitude > MinimumDirectionSqrMagnitude;

        /// <summary>
        /// レイと水平面 <c>y = planeY</c> の交点。後ろ向き（<c>t &lt;= 0</c>）と平行は false。
        /// </summary>
        public static bool TryIntersectHorizontalPlane(in Ray ray, float planeY, out Vector3 point)
        {
            point = default;

            if (Mathf.Abs(ray.direction.y) < 1e-6f) return false;

            float t = (planeY - ray.origin.y) / ray.direction.y;
            if (t <= 0f) return false;

            point = ray.origin + ray.direction * t;
            return true;
        }

        /// <summary>
        /// 1 フレーム分の配置判断を返す。
        /// </summary>
        /// <param name="ray">配置レイ。</param>
        /// <param name="probe">コライダーのヒット結果。</param>
        /// <param name="frame">ワールドの座標系。</param>
        /// <param name="airDistance">空中配置の距離(m)。</param>
        public static PlacementTarget Resolve(
            in Ray ray,
            in PlacementProbe probe,
            GridFrame frame,
            float airDistance = DefaultAirDistance)
        {
            if (!IsRayUsable(ray)) return PlacementTarget.None;

            // 手順 a: コライダーのヒット。既存ブロックなら削除。
            if (probe.HasHit)
            {
                if (probe.ExistingBlockIndex >= 0)
                {
                    return new PlacementTarget(
                        PlacementTargetKind.ExistingBlock,
                        probe.Point,
                        Int3.Zero,
                        probe.ExistingBlockIndex);
                }

                return Placed(PlacementTargetKind.WorldSurface, probe.Point, frame);
            }

            // 手順 b: 床平面（y = frame の原点高さ。原点は常に床なので 0）。
            if (TryIntersectHorizontalPlane(ray, frame.Origin.y, out Vector3 floorPoint))
            {
                return Placed(PlacementTargetKind.FloorPlane, floorPoint, frame);
            }

            // 手順 c: 空中（origin + forward * airDistance）。
            Vector3 airPoint = ray.origin + ray.direction * airDistance;
            return Placed(PlacementTargetKind.Air, airPoint, frame);
        }

        private static PlacementTarget Placed(PlacementTargetKind kind, Vector3 point, GridFrame frame)
            => new PlacementTarget(kind, point, GridSnapper.SnapMinCell(frame, point, clampToFloor: true), -1);
    }
}
