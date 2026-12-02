namespace Mrocks.Core.Grid
{
    using System;
    using UnityEngine;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>
    /// ワールドの座標系。
    /// Origin は「ユーザーが立つ床の点」= 頭の XZ と<b>検出した床の高さ</b>（y）。
    /// YawDegrees はワールド軸の Y 回転（既定 0 = アプリ起動時の正面）。
    /// <b>ツールパネルの「Z 軸を正面に」で書ける</b>（設計 02 §2.5）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b><see cref="Origin"/>.y は「そのとき検出した床の高さ」</b>（設計 02 §2.1.2 / 不変条件 I47）。
    /// 以前は常に 0 と決め打ちしていたため、床が tracking space の y=0 に無い部屋では
    /// ブロックの置ける面が現実の床より下になり、最初のブロックが沈んだ（<c>findings.md</c> §30）。
    /// </para>
    /// <para>
    /// <b>床の高さを入れる入口は <see cref="AtFeetOnFloor"/> だけ</b>（本番）。
    /// <see cref="AtFeet"/> は tracking space の y=0 を返す<b>テスト・後方互換用</b>として残す。
    /// 2 つを分けるのは、「どちらが現実の床か」を呼び出し側のコードで読めるようにするため。
    /// オーバーロードにすると <c>AtFeet(head, 0f)</c> が「yaw 0」とも「床 0m」とも読めてしまう。
    /// </para>
    /// </remarks>
    [Serializable]
    public struct GridFrame
    {
        public Vector3 Origin;
        public float YawDegrees;

        /// <summary>
        /// 床の高さの比較に使う許容値（m）。1mm。
        /// </summary>
        /// <remarks>
        /// <b>自動補正はしない。</b><see cref="Origin"/>.y と <c>FloorRegion.HeightMeters</c> が
        /// これ以上食い違っても、ワールドを勝手に上下させない（設計 02 §2.1.2 (g)）。
        /// 「勝手に動く」と <c>wants.md</c> の「原点再設定で明示的に動かす」操作と衝突する。
        /// </remarks>
        public const float HeightEpsilonMeters = 1e-3f;

        /// <summary>抽象的な基準（原点 (0,0,0)・yaw 0）。<b>現実の床とは無関係</b>（設計 02 §1.4 (c)）。</summary>
        public static GridFrame Default => new GridFrame
        {
            Origin = Vector3.zero,
            YawDegrees = 0f
        };

        /// <summary>
        /// tracking space の床（y = 0）を床とみなす。<b>テスト・後方互換用</b>。
        /// </summary>
        /// <remarks>
        /// <b>本番は <see cref="AtFeetOnFloor"/> を使う</b>（設計 02 §1.4 (d) / 不変条件 I47）。
        /// こちらは <c>OVRManager._trackingOriginType = FloorLevel</c> の y=0 をそのまま返す。
        /// その契約（y を捨てる）は既存テスト <c>GridSnapperTests.Frame_AtFeet_DropsY</c> が固定している。
        /// </remarks>
        public static GridFrame AtFeet(Vector3 headPosition, float yawDegrees = 0f)
            => new GridFrame
            {
                // 床は tracking space の y=0（OVRManager._trackingOriginType = FloorLevel）
                Origin = new Vector3(headPosition.x, 0f, headPosition.z),
                YawDegrees = yawDegrees
            };

        /// <summary>
        /// <b>検出した床の高さ</b>を使う。XZ は頭の位置、Y は <paramref name="floorHeightMeters"/>。
        /// </summary>
        /// <param name="headPosition">頭（<c>CenterEyeAnchor</c>）のワールド位置。XZ だけ使う。</param>
        /// <param name="floorHeightMeters">検出した床の高さ（ワールド y）。非有限値は 0 に落とす。</param>
        /// <param name="yawDegrees">ワールド軸の回転（既定 0 = 起動時の正面）。</param>
        /// <remarks>
        /// <para>
        /// <b>なぜ <paramref name="headPosition"/>.y を使わないか:</b> 頭の高さは身長で変わる。
        /// 原点は「立っている床の点」なので、床の高さは<b>検出結果</b>（<c>FloorRegion.HeightMeters</c>）から取る。
        /// </para>
        /// <para>
        /// <b>非有限値を 0 に落とす理由:</b> 壊れた床データで <c>Origin.y</c> が NaN になると、
        /// 座標変換がすべて NaN になり<b>ブロックが 1 個も描画されない</b>
        /// （<c>findings.md</c> §22 と同種の障害）。<see cref="Mrocks.Core.Grid.FloorRegion.Create"/> と同じ扱い。
        /// </para>
        /// </remarks>
        public static GridFrame AtFeetOnFloor(
            Vector3 headPosition,
            float floorHeightMeters,
            float yawDegrees = 0f)
            => new GridFrame
            {
                Origin = new Vector3(
                    SanitizeHeight(headPosition.x),
                    SanitizeHeight(floorHeightMeters),
                    SanitizeHeight(headPosition.z)),
                YawDegrees = yawDegrees
            };

        /// <summary>非有限値（NaN / ±Infinity）を 0 に落とす。<b>例外は投げない。</b></summary>
        /// <remarks>
        /// XZ にも同じ関数を掛けるのは、壊れたトラッキング値が 1 軸だけ来た場合に
        /// 「原点の 1 成分だけ NaN」という最悪の状態を作らないため。
        /// </remarks>
        private static float SanitizeHeight(float meters)
            => float.IsNaN(meters) || float.IsInfinity(meters) ? 0f : meters;

        /// <summary>ワールド座標 → フレームローカル座標（回転のみ打ち消す）。</summary>
        public Vector3 WorldToLocal(Vector3 world)
            => Quaternion.Euler(0f, -YawDegrees, 0f) * (world - Origin);

        /// <summary>フレームローカル座標 → ワールド座標。</summary>
        public Vector3 LocalToWorld(Vector3 local)
            => Origin + Quaternion.Euler(0f, YawDegrees, 0f) * local;

        /// <summary>セル座標 → そのセルの最小コーナーのワールド座標。</summary>
        public Vector3 CellMinToWorld(Int3 cell)
            => LocalToWorld(new Vector3(
                cell.X * GridSpec.CellSizeMeters,
                cell.Y * GridSpec.CellSizeMeters,
                cell.Z * GridSpec.CellSizeMeters));

        /// <summary>セル座標 + セル数 → 直方体の中心のワールド座標（描画 Transform 用）。</summary>
        public Vector3 CellCenterToWorld(Int3 cell, Int3 sizeCells)
            => LocalToWorld(new Vector3(
                (cell.X + sizeCells.X * 0.5f) * GridSpec.CellSizeMeters,
                (cell.Y + sizeCells.Y * 0.5f) * GridSpec.CellSizeMeters,
                (cell.Z + sizeCells.Z * 0.5f) * GridSpec.CellSizeMeters));

        /// <summary>直方体のワールドスケール（1 セル = 1m の Cube プレハブ前提）。</summary>
        public static Vector3 ScaleFor(Int3 sizeCells)
            => new Vector3(
                sizeCells.X * GridSpec.CellSizeMeters,
                sizeCells.Y * GridSpec.CellSizeMeters,
                sizeCells.Z * GridSpec.CellSizeMeters);

        public override string ToString() => $"origin={Origin} yaw={YawDegrees}";
    }
}
