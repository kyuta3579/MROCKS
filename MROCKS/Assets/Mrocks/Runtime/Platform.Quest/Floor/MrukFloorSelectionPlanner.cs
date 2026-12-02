namespace Mrocks.Platform.Quest.Floor
{
    using System.Collections.Generic;
    using UnityEngine;
    using Mrocks.Core.Grid;

    /// <summary>
    /// 床の選択と状態決定（純ロジック・<b>MRUK 非依存</b>）。設計 01 §5.8.4。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ判定順をここへ切り出すか:</b> <c>MrukFloorSurfaceProvider</c> の判定順は
    /// <c>MRUK.Instance</c>（実シーン依存）を読むため EditMode で固定できない。判定だけを
    /// 純ロジックに出し、provider は「MRUK から <see cref="Input"/> を組み立てて
    /// <see cref="Decide"/> を呼び、結果をスナップショットにする」だけの薄い層にする
    /// （<c>BlockRaySelector</c> と <c>BlockRayRouter</c> の関係と同じ）。
    /// </para>
    /// <para>
    /// <b><c>GetRoomOutline()</c> を主経路にしない理由:</b> <c>MRUKRoom</c> の実装を読むと
    /// <c>_corners</c> に点を入れるのは <c>FloorAnchors.Count == 1</c> のときだけで、
    /// <b>複数床では空リストが返る</b>（<c>MRUKRoom.cs</c> L895–900）。さらに
    /// <c>FloorAnchors</c> と <c>CeilingAnchors</c> の両方を走査するので天井の輪郭が混ざり得る。
    /// 床そのものの輪郭は <c>FloorAnchors[i].PlaneBoundary2D</c> が正しい。
    /// ただし <c>FloorAnchors</c> が空のときに限り、provider が <c>GetRoomOutline()</c> の結果を
    /// <b>候補 1 件として</b> <see cref="Input.Floors"/> に入れてよい（設計 01 §5.8.3 の優先 3）。
    /// その判断は provider 側で行う。
    /// </para>
    /// </remarks>
    public static class MrukFloorSelectionPlanner
    {
        /// <summary>1 回の判定に必要な入力。</summary>
        /// <remarks>
        /// <b>MRUK の型を持たない。</b>provider が MRUK を読んで詰め替える。
        /// </remarks>
        public readonly struct Input
        {
            /// <summary><c>MRUK.Instance != null</c> か。</summary>
            public readonly bool MrukPresent;

            /// <summary><c>MRUK.Instance.IsInitialized</c> か。</summary>
            public readonly bool MrukInitialized;

            /// <summary><c>MRUK.Instance.GetCurrentRoom() != null</c> か。</summary>
            public readonly bool RoomPresent;

            /// <summary>候補の床（アンカー位置 + ワールド XZ の輪郭）。<c>null</c> は「候補なし」。</summary>
            public readonly IReadOnlyList<Candidate> Floors;

            /// <summary>ユーザーの足元のワールド XZ（頭の XZ を y=0 へ落とした点）。</summary>
            public readonly Vector2 FeetXZ;

            public Input(
                bool mrukPresent,
                bool mrukInitialized,
                bool roomPresent,
                IReadOnlyList<Candidate> floors,
                Vector2 feetXZ)
            {
                MrukPresent = mrukPresent;
                MrukInitialized = mrukInitialized;
                RoomPresent = roomPresent;
                Floors = floors;
                FeetXZ = feetXZ;
            }
        }

        /// <summary>床の候補 1 件。</summary>
        public readonly struct Candidate
        {
            /// <summary>アンカーのワールド位置。<b>XZ 距離の比較に使う</b>（高さは無視）。</summary>
            public readonly Vector3 AnchorPosition;

            /// <summary>ワールド XZ の輪郭（<c>PlaneBoundary2D</c> を変換済み）。</summary>
            public readonly IReadOnlyList<Vector2> WorldBoundaryXZ;

            public Candidate(Vector3 anchorPosition, IReadOnlyList<Vector2> worldBoundaryXZ)
            {
                AnchorPosition = anchorPosition;
                WorldBoundaryXZ = worldBoundaryXZ;
            }
        }

        /// <summary>判定結果。<b>採用した候補の添字</b>を返す（採用しなければ -1）。</summary>
        public readonly struct Result
        {
            public Mrocks.Platform.FloorSurfaceStatus Status { get; }

            /// <summary>状態の理由（診断ログ・トースト用）。<c>Detected</c> なら空文字。</summary>
            public string Reason { get; }

            /// <summary>採用した候補の添字。採用しなかったら -1。</summary>
            public int SelectedIndex { get; }

            public Result(Mrocks.Platform.FloorSurfaceStatus status, string reason, int selectedIndex)
            {
                Status = status;
                Reason = reason ?? string.Empty;
                SelectedIndex = selectedIndex;
            }

            public bool IsDetected => Status == Mrocks.Platform.FloorSurfaceStatus.Detected;
        }

        /// <summary>
        /// 判定の順序（設計 01 §5.8.3 の手順 0〜5。上から評価し、最初に該当した状態を返す）:
        /// <list type="number">
        /// <item><description>MRUK が居ない → <c>Unavailable</c></description></item>
        /// <item><description>MRUK が未初期化 → <c>Fallback</c></description></item>
        /// <item><description>部屋が無い → <c>Fallback</c></description></item>
        /// <item><description>候補から 1 枚選ぶ（足元を含む → 足元に最も近い）。選べない → <c>Fallback</c></description></item>
        /// <item><description>選んだ床の輪郭が 3 点未満 → <c>Fallback</c></description></item>
        /// <item><description>それ以外 → <c>Detected</c></description></item>
        /// </list>
        /// <b>例外を投げない。</b><see cref="Input.Floors"/> が <c>null</c> でも動く。
        /// </summary>
        public static Result Decide(in Input input)
        {
            // 手順 0: MRUK がシーンに居ない = この端末では床検出そのものが使えない。
            if (!input.MrukPresent)
            {
                return new Result(
                    Mrocks.Platform.FloorSurfaceStatus.Unavailable,
                    "MRUK がシーンに居ない",
                    -1);
            }

            // 手順 1: 未初期化。シーン読み込み前は正常な状態なので Fallback。
            if (!input.MrukInitialized)
            {
                return new Result(
                    Mrocks.Platform.FloorSurfaceStatus.Fallback,
                    "MRUK が未初期化",
                    -1);
            }

            // 手順 2: 部屋が無い（Space Setup 未実施）。
            if (!input.RoomPresent)
            {
                return new Result(
                    Mrocks.Platform.FloorSurfaceStatus.Fallback,
                    "部屋が無い（Space Setup 未実施）",
                    -1);
            }

            // 手順 3: 候補から 1 枚選ぶ。
            int selectedIndex = SelectFloor(input.Floors, input.FeetXZ);
            if (selectedIndex < 0)
            {
                return new Result(
                    Mrocks.Platform.FloorSurfaceStatus.Fallback,
                    "床アンカーが無い",
                    -1);
            }

            // 手順 4: 選んだ床の輪郭が 3 点未満なら「床が無い」。
            IReadOnlyList<Vector2> boundary = input.Floors[selectedIndex].WorldBoundaryXZ;
            if (boundary == null || boundary.Count < 3)
            {
                return new Result(
                    Mrocks.Platform.FloorSurfaceStatus.Fallback,
                    "床アンカーの輪郭が 3 点未満",
                    -1);
            }

            // 手順 5: 検出成功。
            return new Result(Mrocks.Platform.FloorSurfaceStatus.Detected, string.Empty, selectedIndex);
        }

        /// <summary>
        /// 候補から 1 枚選ぶ。採用できなければ -1。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>優先 1:</b> 足元の XZ を含む床（複数あれば<b>最初に見つかったもの</b>。MRUK の列挙順を尊重する）。
        /// <b>優先 2:</b> 無ければ足元に最も近い床（アンカー中心との XZ 距離が最小。同距離なら先の候補）。
        /// 設計 01 §5.8.3 の優先表の 1〜2。
        /// </para>
        /// <para>
        /// <b>優先 2 では輪郭の点数で絞らない。</b>「選んだ床の輪郭が 3 点未満」という判定（手順 4）を
        /// <b>到達可能にする</b>ため。ここで 3 点未満を除外すると、唯一の床が 2 点のときに
        /// 「床アンカーが無い」と報告してしまい、原因（Scene データの輪郭が壊れている）を
        /// ログから読み取れなくなる。
        /// </para>
        /// </remarks>
        public static int SelectFloor(IReadOnlyList<Candidate> floors, Vector2 feetXZ)
        {
            if (floors == null || floors.Count == 0) return -1;

            // 優先 1: 足元を含む床。内外判定は FloorRegion に任せる（偶奇規則を二重に持たない）。
            // 無効な輪郭（3 点未満）は ContainsXZ が常に false なので自然に外れる。
            for (int i = 0; i < floors.Count; i++)
            {
                IReadOnlyList<Vector2> boundary = floors[i].WorldBoundaryXZ;
                if (boundary == null || boundary.Count < 3) continue;

                FloorRegion region = FloorRegion.Create(0f, boundary);
                if (region.ContainsXZ(feetXZ)) return i;
            }

            // 優先 2: 足元に最も近い床（XZ 距離）。
            // 輪郭が無い / 壊れている候補も「選んでから理由を付ける」ために候補として残す。
            int nearest = -1;
            float nearestDistanceSquared = float.PositiveInfinity;
            for (int i = 0; i < floors.Count; i++)
            {
                Candidate candidate = floors[i];

                float dx = candidate.AnchorPosition.x - feetXZ.x;
                float dz = candidate.AnchorPosition.z - feetXZ.y;
                float distanceSquared = dx * dx + dz * dz;

                if (distanceSquared < nearestDistanceSquared)
                {
                    nearestDistanceSquared = distanceSquared;
                    nearest = i;
                }
            }

            return nearest;
        }
    }
}
