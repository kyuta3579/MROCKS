namespace Mrocks.App.Interaction
{
    using System.Collections.Generic;
    using UnityEngine;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>トリガーの意味。パレットで切り替える（ユーザー決定 2026-11-29）。</summary>
    /// <remarks>
    /// <b>なぜモード制にしたか:</b>旧実装は「配置済みブロックに当たったら必ず削除」だったため、
    /// ブロックの上に積むことができず、積もうとすると既存ブロックが消えた（レビュー B-2）。
    /// 「トリガーは常に配置、削除はパレットで明示的に選ぶ」に変更する。
    /// </remarks>
    public enum PlacementMode
    {
        /// <summary>配置。既存ブロックに当たったら<b>当たった面の隣のセル</b>へ置く（積み上げ）。</summary>
        Place = 0,

        /// <summary>削除。既存ブロックに当たったときだけ削除する。何も無ければ何もしない。</summary>
        Delete = 1
    }

    /// <summary>配置先の決まり方。ログと UI の分岐に使う。</summary>
    /// <remarks>
    /// <b>値を詰めない。</b>ログ・診断の文字列にこの名前が出る。並びを変えると過去のログの意味が変わる
    /// （<see cref="Mrocks.Core.Grid.PlacementRejection"/> と同じ理由）。
    /// </remarks>
    public enum PlacementTargetKind
    {
        /// <summary>配置先が無い（レイが使えない / 距離が範囲外 / 削除モードで何も無い）。</summary>
        None = 0,

        /// <summary>既存のコライダー（ブロック以外の床・壁など）に当たった。</summary>
        WorldSurface = 1,

        /// <summary>コライダーには当たらず、レイと床平面（y = 0）の交点を採用した。</summary>
        FloorPlane = 2,

        /// <summary>
        /// <b>廃止（値だけ残す）。</b>旧実装は床とも交差しないレイで
        /// <c>origin + forward * 3m</c> を採用していた（空中配置）が、
        /// ユーザー決定 2026-11-30 で「配置は検出した床面と、配置したブロックに接する場所に限定する」に
        /// 変わったため<b>生成しない</b>（設計 03 §1.6.6.2 / 不変条件 I30）。
        /// </summary>
        /// <remarks>
        /// <b>値を詰めない理由:</b>ログ・診断に <see cref="PlacementTargetKind"/> の名前が出る。
        /// 詰めると過去のログの意味が変わる。
        /// </remarks>
        Air = 3,

        /// <summary>配置済みブロックに当たり、<b>削除</b>する（削除モードのみ）。</summary>
        ExistingBlock = 4,

        /// <summary>
        /// 配置済みブロックに当たり、<b>その面の隣のセルへ配置</b>する（配置モード）。
        /// 法線が上向きなら積み上がる。
        /// </summary>
        BlockFace = 5,

        /// <summary>
        /// <b>セルは決まったが置けない</b>（床の外 / ブロックに接していない / 床からはみ出す / 重なる）。
        /// 設計 03 §1.6.6.3。理由は <see cref="PlacementTarget.Rejection"/> が持つ。
        /// </summary>
        /// <remarks>
        /// <b><see cref="PlacementTargetKind.None"/> と分ける理由:</b><c>None</c> は「レイが何も指していない」で
        /// プレビューもトーストも出さないが、こちらは「指した先がルール違反」なので
        /// <b>トリガーを引いたときだけ理由を知らせる</b>（設計 03 §1.6.6.6）。
        /// </remarks>
        NotPlaceable = 6
    }

    /// <summary>レイキャストの結果（<see cref="BlockPlacementPlanner"/> の入力）。</summary>
    public readonly struct PlacementProbe
    {
        private PlacementProbe(bool hasHit, Vector3 point, Vector3 normal, int existingBlockIndex)
        {
            HasHit = hasHit;
            Point = point;
            Normal = normal;
            ExistingBlockIndex = existingBlockIndex;
        }

        /// <summary>コライダーに当たったか。</summary>
        public bool HasHit { get; }

        /// <summary>当たった点（ワールド座標）。</summary>
        public Vector3 Point { get; }

        /// <summary>当たった面の外向き法線（<c>RaycastHit.normal</c> そのまま）。</summary>
        /// <remarks>
        /// <b>「外向き」を保証するのは <see cref="BlockPlacementPlanner.Resolve"/> の責務。</b>
        /// <c>Physics.Raycast</c> の <c>hit.normal</c> は既に外向きだが、
        /// 裏面から当たった場合（コライダーの厚みゼロ・裏返りなど）に備えて
        /// レイ方向との内積で判定し直す（<see cref="BlockPlacementPlanner.FacingNormal"/>）。
        /// </remarks>
        public Vector3 Normal { get; }

        /// <summary>当たったのが配置済みブロックならその添字。そうでなければ -1。</summary>
        public int ExistingBlockIndex { get; }

        /// <summary>当たらなかった。</summary>
        public static PlacementProbe Miss => new PlacementProbe(false, default, Vector3.up, -1);

        /// <summary>既存ブロック以外の面に当たった。</summary>
        public static PlacementProbe Surface(Vector3 point) => new PlacementProbe(true, point, Vector3.up, -1);

        /// <summary>既存ブロック以外の面に当たった（法線つき）。</summary>
        public static PlacementProbe Surface(Vector3 point, Vector3 normal)
            => new PlacementProbe(true, point, normal, -1);

        /// <summary>配置済みブロックに当たった。</summary>
        public static PlacementProbe Block(Vector3 point, int blockIndex)
            => new PlacementProbe(true, point, Vector3.up, blockIndex);

        /// <summary>配置済みブロックに当たった（法線つき）。</summary>
        public static PlacementProbe Block(Vector3 point, Vector3 normal, int blockIndex)
            => new PlacementProbe(true, point, normal, blockIndex);
    }

    /// <summary>1 フレーム分の配置判断。</summary>
    /// <remarks>
    /// <para>
    /// <b><see cref="Rejection"/> は「セルは決まったが置けない」理由を持つ</b>（設計 03 §1.6.6.3）。
    /// <see cref="Kind"/> が <see cref="PlacementTargetKind.NotPlaceable"/> 以外なら必ず
    /// <see cref="Mrocks.Core.Grid.PlacementRejection.None"/>。
    /// </para>
    /// <para>
    /// <b>コンストラクタは 4 引数のまま使える（<paramref name="rejection"/> はオプション引数）。</b>
    /// 既存の呼び出し（<c>DeleteHighlightTests</c>）を壊さないため（設計 03 §1.6.6.5）。
    /// </para>
    /// </remarks>
    public readonly struct PlacementTarget
    {
        public PlacementTarget(
            PlacementTargetKind kind,
            Vector3 point,
            Int3 cell,
            int existingBlockIndex,
            PlacementRejection rejection = PlacementRejection.None)
        {
            Kind = kind;
            Point = point;
            Cell = cell;
            ExistingBlockIndex = existingBlockIndex;
            Rejection = rejection;
        }

        /// <summary>配置先の決まり方。</summary>
        public PlacementTargetKind Kind { get; }

        /// <summary>スナップ前のヒット点（ワールド座標）。</summary>
        public Vector3 Point { get; }

        /// <summary>スナップ後の最小コーナーセル。配置しない場合は既定値。</summary>
        public Int3 Cell { get; }

        /// <summary>削除対象の <see cref="WorldData.Blocks"/> 添字。削除でなければ -1。</summary>
        public int ExistingBlockIndex { get; }

        /// <summary>
        /// 置けない理由。<see cref="Kind"/> が <see cref="PlacementTargetKind.NotPlaceable"/> のときだけ
        /// <see cref="PlacementRejection.None"/> 以外になる（設計 03 §1.6.6.3）。
        /// </summary>
        public PlacementRejection Rejection { get; }

        /// <summary>このフレームはブロックを削除するか。</summary>
        public bool IsDeletion => Kind == PlacementTargetKind.ExistingBlock;

        /// <summary>このフレームはブロックを配置できるか。</summary>
        /// <remarks>
        /// <b><see cref="PlacementTargetKind.NotPlaceable"/> は「配置できない」。</b>セルは決まっているが
        /// ルール違反なので、プレビューも出さない（設計 03 §1.6.6.6）。
        /// </remarks>
        public bool HasPlacement => Kind != PlacementTargetKind.None
                                 && Kind != PlacementTargetKind.NotPlaceable
                                 && !IsDeletion;

        /// <summary>ルール上置けない（床の外 / 接していない / はみ出す / 重なる）。</summary>
        /// <remarks>
        /// <b><see cref="PlacementTargetKind.None"/> と区別する。</b>こちらは「指した先がルール違反」で、
        /// トリガーを引いたときに理由を 1 回だけ知らせる（設計 03 §1.6.6.6）。
        /// </remarks>
        public bool IsBlockedByRule => Kind == PlacementTargetKind.NotPlaceable;

        /// <summary>配置先が無い。</summary>
        public static PlacementTarget None => new PlacementTarget(PlacementTargetKind.None, default, Int3.Zero, -1);
    }

    /// <summary>
    /// レイ → 配置先セル / 削除対象の決定（純ロジック）。設計 03 §1.6 の手順 3〜5。
    /// </summary>
    /// <remarks>
    /// <para>手順（設計 03 §1.6 / §1.6.6.2）:</para>
    /// <list type="number">
    /// <item><description>コライダーのヒット（<c>MrocksBlock</c> + <c>Default</c>）を採用する</description></item>
    /// <item><description>当たらなければレイと床平面（y = 0）の交点を採用する</description></item>
    /// <item><description>それも無ければ <b>何も返さない</b>（旧「空中配置」は廃止。不変条件 I30）</description></item>
    /// <item><description>配置モードでは、決まったセルを <see cref="PlacementReachability.Evaluate"/> に通す。
    /// 置けなければ <see cref="PlacementTargetKind.NotPlaceable"/> + 理由を返す</description></item>
    /// </list>
    /// <para>
    /// <b>既存ブロックに当たったときの扱いは <see cref="PlacementMode"/> で決まる</b>
    /// （ユーザー決定 2026-11-29）:
    /// </para>
    /// <list type="bullet">
    /// <item><description><see cref="PlacementMode.Place"/> … <b>当たった面の隣のセルへ配置</b>する。
    /// 上面に当たれば 1 つ上（積み上げ）、側面なら横。<see cref="BlockPlacementPlanner.SurfaceOffsetMeters"/>
    /// だけ法線方向へずらしてからスナップする。</description></item>
    /// <item><description><see cref="PlacementMode.Delete"/> … 削除。ブロックに当たらなければ何もしない。
    /// <b>床判定は通さない</b>（床の外にあるブロックも消せるべき）。</description></item>
    /// </list>
    /// <para>
    /// <b>原点が (0,0,0) のレイは未初期化として弾く</b>（Phase 4-A の懸念 2）。
    /// <c>RayInteractor</c> が起動直後に原点を返す間、そこへブロックが飛ぶのを防ぐ。
    /// </para>
    /// <para>
    /// <b>2 段構えの 1 段目。</b>① レイ → セル（ここ・<c>SurfaceOffsetMeters</c> / <c>FacingNormal</c>）→
    /// ② セル → 置けるか（<see cref="PlacementReachability"/>・<see cref="PlacementRejection"/>）。
    /// 積み上げ（上面ヒット → <c>cell + (0,1,0)</c>）は ② で <c>adjacent == true</c> になるので通る。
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

        /// <summary>
        /// <b>未使用（互換のため残す）。</b>旧「空中配置」の距離（m）。設計 03 §1.6 手順 4c。
        /// </summary>
        /// <remarks>
        /// 空中配置はユーザー決定 2026-11-30 で廃止された（設計 03 §1.6.6.2 / 不変条件 I30）。
        /// <see cref="Resolve"/> はこの値を使わない。<b>引数だけ残している</b>のは、
        /// 呼び出し側（<c>BlockPlacementController</c> / 既存テスト）のシグネチャを壊さないため。
        /// </remarks>
        public const float DefaultAirDistance = 3.0f;

        /// <summary>
        /// ブロック面ヒット時に法線方向へずらす距離（m）。1mm。
        /// </summary>
        /// <remarks>
        /// <b>0.5m の 1/500 なので、ずらしでセルが 2 つ動くことはない。</b>必要なのは
        /// 「面のちょうど上（例: y = 0.5）が <c>floor(0.5 / 0.5) = 1</c> になる」ことではなく、
        /// 「float 誤差で <c>0.49999997</c> になっても <c>floor</c> が 0 に落ちない」こと。
        /// <see cref="GridSpec.SnapEpsilonCells"/>（0.05mm）より大きく、1mm に置く。
        /// </remarks>
        public const float SurfaceOffsetMeters = 1e-3f;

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
        /// 当たった面の「レイから見た外向き法線」を返す。
        /// </summary>
        /// <remarks>
        /// <b>レイと法線の内積が正なら反転する。</b>レイは外向き法線の側から面へ向かうので、
        /// 正しい面では内積が負になる。正になるのは裏面に当たった場合（コライダーの裏返り・
        /// 厚みゼロの板・プレビュー残骸など）で、そのまま使うと隣セルが手前側（レイ側）へ
        /// ずれて、同じセルへ置こうとして失敗する。
        /// </remarks>
        public static Vector3 FacingNormal(in Ray ray, Vector3 surfaceNormal)
        {
            if (surfaceNormal.sqrMagnitude < MinimumDirectionSqrMagnitude) return Vector3.up;

            Vector3 n = surfaceNormal.normalized;
            return Vector3.Dot(ray.direction, n) > 0f ? -n : n;
        }

        /// <summary>
        /// 1 フレーム分の配置判断を返す。
        /// </summary>
        /// <param name="ray">配置レイ。</param>
        /// <param name="probe">コライダーのヒット結果。</param>
        /// <param name="frame">ワールドの座標系。</param>
        /// <param name="mode">トリガーの意味（配置 / 削除）。</param>
        /// <param name="floor">
        /// 現在の床（フォールバック済み）。<c>null</c> は<b>「床判定をスキップ」</b>
        /// （後方互換。既存の <c>BlockPlacementTests</c> 24 件が渡さない）。
        /// </param>
        /// <param name="blocks">配置済みブロック。<c>null</c> は「配置済みブロックなし」。</param>
        /// <param name="sizeCells">
        /// 置きたい寸法（セル数）。<b>いずれかの軸が 0 以下なら 1 セル（0.5m）とみなす</b>
        /// （既定引数はコンパイル時定数しか書けないため <c>default</c> を正規化する）。
        /// </param>
        /// <param name="airDistance">
        /// <b>未使用。</b>旧「空中配置」の距離。互換のために残す（<see cref="DefaultAirDistance"/>）。
        /// </param>
        public static PlacementTarget Resolve(
            in Ray ray,
            in PlacementProbe probe,
            GridFrame frame,
            PlacementMode mode = PlacementMode.Place,
            FloorRegion floor = null,
            IReadOnlyList<BlockData> blocks = null,
            Int3 sizeCells = default,
            float airDistance = DefaultAirDistance)
        {
            if (!IsRayUsable(ray)) return PlacementTarget.None;

            Int3 size = NormalizeSizeCells(sizeCells);

            // 手順 a: コライダーのヒット。
            if (probe.HasHit)
            {
                bool isBlock = probe.ExistingBlockIndex >= 0;

                if (mode == PlacementMode.Delete)
                {
                    // 削除はブロックに当たったときだけ。床や壁を指しても何もしない。
                    // 床判定は通さない（床の外にあるブロックも消せるべき。設計 03 §1.6.6.2）。
                    if (!isBlock) return PlacementTarget.None;

                    return new PlacementTarget(
                        PlacementTargetKind.ExistingBlock,
                        probe.Point,
                        Int3.Zero,
                        probe.ExistingBlockIndex);
                }

                // 配置モード: ブロックでも床でも「当たった面の隣」へ置く。
                Vector3 normal = FacingNormal(ray, probe.Normal);
                PlacementTargetKind kind = isBlock
                    ? PlacementTargetKind.BlockFace
                    : PlacementTargetKind.WorldSurface;

                return Placed(kind, probe.Point + normal * SurfaceOffsetMeters, frame, floor, blocks, size);
            }

            // 削除モードでは、当たっていないレイに配置先を作らない（削除対象が無い）。
            if (mode == PlacementMode.Delete) return PlacementTarget.None;

            // 手順 b: 床平面（y = frame の原点高さ。原点は常に床なので 0）。
            if (TryIntersectHorizontalPlane(ray, frame.Origin.y, out Vector3 floorPoint))
            {
                return Placed(PlacementTargetKind.FloorPlane, floorPoint, frame, floor, blocks, size);
            }

            // 手順 c: 床とも交差しない = 置き場所が決まらない。
            // 旧実装は origin + forward * 3m を採っていた（空中配置）が、要件から外れた
            // （ユーザー決定 2026-11-30 / 設計 03 §1.6.6.2 / 不変条件 I30）。
            return PlacementTarget.None;
        }

        /// <summary>
        /// セルを確定し、ルール（床の内側 / 面で接する / はみ出さない / 重ならない）に通す。
        /// </summary>
        /// <remarks>
        /// <b><paramref name="floor"/> が <c>null</c> なら判定をスキップする</b>（後方互換）。
        /// 既存の <c>BlockPlacementTests</c> 24 件は床を渡さないので、ここで全拒否にすると
        /// 従来の検証（積み上げ・スナップ）がすべて壊れる（設計 03 §1.6.6.5）。
        /// </remarks>
        private static PlacementTarget Placed(
            PlacementTargetKind kind,
            Vector3 point,
            GridFrame frame,
            FloorRegion floor,
            IReadOnlyList<BlockData> blocks,
            Int3 sizeCells)
        {
            Int3 cell = GridSnapper.SnapMinCell(frame, point, clampToFloor: true);

            // 床が渡されていなければ従来どおり（判定しない）。
            if (floor == null) return new PlacementTarget(kind, point, cell, -1);

            PlacementRejection rejection =
                PlacementReachability.Evaluate(frame, floor, blocks, cell, sizeCells);

            if (rejection != PlacementRejection.None)
            {
                return new PlacementTarget(
                    PlacementTargetKind.NotPlaceable, point, cell, -1, rejection);
            }

            return new PlacementTarget(kind, point, cell, -1);
        }

        /// <summary>
        /// 寸法の正規化。<c>default</c>（全軸 0）は「1 セル」とみなす。
        /// </summary>
        /// <remarks>
        /// 既定引数にはコンパイル時定数しか書けないため <c>BlockSpec.MinCellsPerAxis</c> を
        /// 既定値にできない。<b>「0 以下 = 未指定」</b>と解釈してここで 1 セルへ倒す。
        /// </remarks>
        private static Int3 NormalizeSizeCells(Int3 sizeCells)
            => sizeCells.X > 0 && sizeCells.Y > 0 && sizeCells.Z > 0
                ? sizeCells
                : new Int3(BlockSpec.MinCellsPerAxis, BlockSpec.MinCellsPerAxis, BlockSpec.MinCellsPerAxis);
    }
}
