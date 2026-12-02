namespace Mrocks.App.UI
{
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// 新しいパネルを「表示中のパネルと重ならない位置」に決める（純関数）。設計 03 §3.8.4。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Transform を受け取らない。</b>目の位置・向きと、表示中パネルの視角矩形（<see cref="PanelSlot"/>）
    /// だけを入力にする。これで EditMode で全候補を検証できる
    /// （<c>PlacementReachability</c> と同じ流儀）。
    /// </para>
    /// <para>
    /// <b>「距離を変えるだけ」では解決しない（設計 03 §3.8.2）。</b>手前に出すほど視角が増えて
    /// 余計に覆い、奥に出すと今度は手前のパネルの裏に入る。<b>水平方向へずらす</b>のが主手段で、
    /// 距離の変更は「ずらしても駄目なとき」の第 2 段に置く。
    /// </para>
    /// <para>
    /// <b>例外を投げない。</b><paramref name="occupied"/> が <c>null</c>、<paramref name="eyeForward"/> が
    /// 真上・零ベクトルでも希望位置を返す（UI が出ないほうが困る。設計 03 §3.8.5）。
    /// </para>
    /// </remarks>
    public static class PanelSlotPlanner
    {
        /// <summary>
        /// 重なり判定の余裕（度）。<b>この分だけ内側でなければ「重なる」としない。</b>
        /// </summary>
        /// <remarks>
        /// <b>0.5° を選んだ理由:</b>角度は <c>atan2</c> と目線の向きに由来し、トラッキングの揺れで
        /// 0.1° 単位に動く。ぴったり接する候補を「重なる」と判定し続けると、隣接候補が全部落ちて
        /// 選択肢が尽きる（設計 03 §3.8.3）。
        /// </remarks>
        public const float OverlapEpsilonDegrees = 0.5f;

        /// <summary>候補として許す最短距離（m）。Quest の快適距離の下限。</summary>
        /// <remarks>
        /// <b>0.5m を選んだ理由:</b>Depth API の有効距離は 0.2m だが、それに近づけると
        /// 視角が跳ね上がり（0.36m 幅 @ 0.35m = 54°）かえって覆う。0.5m は
        /// 「手元のパネル（0.45m）」と同程度で、読める下限。
        /// </remarks>
        public const float MinCandidateDistanceMeters = 0.5f;

        /// <summary>候補として許す最長距離（m）。これを超えると文字が読めない。</summary>
        public const float MaxCandidateDistanceMeters = 2.0f;

        /// <summary>候補の水平オフセット（度）。この順で試す（設計 03 §3.8.4）。</summary>
        /// <remarks>
        /// <b>右を先にする理由:</b>右手が主入力なので視線も右に寄る。
        /// <b>12° 刻みにする理由:</b>「できるだけ正面に近い」位置で済むことが多いため
        /// （<c>ToolPanel</c> の半幅 ≈ 17.7° + <c>ConfirmDialog</c> の半幅 ≈ 14.4° なので
        /// 中心を 24° 離せば確実に外れるが、まず 12° から試す）。
        /// <b>36° で止める理由:</b>これを超えると「正面の UI」として認識しにくい。
        /// </remarks>
        public static IReadOnlyList<float> CandidateYawOffsetsDegrees { get; } =
            new[] { 0f, 12f, -12f, 24f, -24f, 36f, -36f };

        /// <summary>候補の距離の<b>倍率</b>。希望距離に掛けて使う。この順で試す。</summary>
        /// <remarks>
        /// <para>
        /// <b><c>1.0</c> が Phase 1、残りが Phase 2。</b>掛けた結果は
        /// <see cref="MinCandidateDistanceMeters"/>..<see cref="MaxCandidateDistanceMeters"/> でクランプする。
        /// </para>
        /// <para>
        /// <b><c>1.4</c> を <c>0.85</c> より先にする理由:</b>奥へ動かすと視角が小さくなり覆う面積が減る。
        /// 手前は逆に視角が増えるので、後回しにする（設計 03 §3.8.4）。
        /// </para>
        /// </remarks>
        public static IReadOnlyList<float> CandidateDistanceMultipliers { get; } =
            new[] { 1f, 1.4f, 0.85f };

        /// <summary>1 つの候補位置。</summary>
        public readonly struct Candidate
        {
            /// <summary>希望位置からの水平オフセット（度）。右が正。</summary>
            public float YawOffsetDegrees { get; }

            /// <summary>目の位置から候補までの距離（m。クランプ済み）。</summary>
            public float DistanceMeters { get; }

            /// <summary>候補のワールド位置。</summary>
            public Vector3 Position { get; }

            /// <summary>候補の向き（ユーザーへ正対）。</summary>
            public Quaternion Rotation { get; }

            /// <summary>候補を作る。</summary>
            public Candidate(float yawOffsetDegrees, float distanceMeters, Vector3 position, Quaternion rotation)
            {
                YawOffsetDegrees = yawOffsetDegrees;
                DistanceMeters = distanceMeters;
                Position = position;
                Rotation = rotation;
            }
        }

        /// <summary><see cref="Resolve"/> の結果。</summary>
        public readonly struct Result
        {
            /// <summary>採用した候補。見つからなければ希望位置（<see cref="FallbackUsed"/> が true）。</summary>
            public Candidate Chosen { get; }

            /// <summary>重ならない候補が見つかったか。</summary>
            public bool Found { get; }

            /// <summary>どの候補も重なったので希望位置へフォールバックしたか。</summary>
            public bool FallbackUsed { get; }

            /// <summary>重なった相手の Id（診断用）。分からなければ <c>null</c>。</summary>
            public string OverlappedWith { get; }

            /// <summary>結果を作る。</summary>
            public Result(Candidate chosen, bool found, bool fallbackUsed, string overlappedWith)
            {
                Chosen = chosen;
                Found = found;
                FallbackUsed = fallbackUsed;
                OverlappedWith = overlappedWith;
            }
        }

        /// <summary>
        /// 重ならない位置を選ぶ。<b>どの候補も重なれば希望位置を返す</b>（例外は投げない）。
        /// </summary>
        /// <param name="eyePosition">目の位置。</param>
        /// <param name="eyeForward">目の forward。</param>
        /// <param name="panelWidthMeters">置きたいパネルのワールド幅。</param>
        /// <param name="panelHeightMeters">置きたいパネルのワールド高さ。</param>
        /// <param name="preferredDistanceMeters">希望距離（例: 確認ダイアログは 0.7m）。</param>
        /// <param name="preferredYawOffsetDegrees">希望の水平オフセット（通常 0 = 正面）。</param>
        /// <param name="occupied">表示中のパネルの視角矩形。<c>null</c> 可。</param>
        public static Result Resolve(
            Vector3 eyePosition,
            Vector3 eyeForward,
            float panelWidthMeters,
            float panelHeightMeters,
            float preferredDistanceMeters,
            float preferredYawOffsetDegrees,
            IReadOnlyList<PanelSlot> occupied)
        {
            Candidate fallback = MakeCandidate(
                eyePosition, eyeForward, ClampToComfortableRange(preferredDistanceMeters),
                preferredYawOffsetDegrees);

            // 表示中パネルが 1 枚も無い（起動直後の復元確認など）なら、希望位置がそのまま正解。
            if (occupied == null || occupied.Count == 0) return new Result(fallback, true, false, null);

            // Phase 1: 希望距離 × 水平オフセット
            // Phase 2: 距離を変えつつ水平オフセット
            for (int m = 0; m < CandidateDistanceMultipliers.Count; m++)
            {
                float multiplier = CandidateDistanceMultipliers[m];
                float distance = ClampToComfortableRange(preferredDistanceMeters * multiplier);

                for (int y = 0; y < CandidateYawOffsetsDegrees.Count; y++)
                {
                    float yawOffset = preferredYawOffsetDegrees + CandidateYawOffsetsDegrees[y];
                    Candidate candidate = MakeCandidate(eyePosition, eyeForward, distance, yawOffset);

                    if (!OverlapsAny(candidate, eyePosition, eyeForward, panelWidthMeters, panelHeightMeters, occupied))
                    {
                        return new Result(candidate, true, false, null);
                    }
                }
            }

            // Phase 3: フォールバック。設計 03 §3.8.5。
            // 「重なるが読める位置」＞「どこにも出さない」。wants.md は
            // 「選択させるウィンドウを表示」「警告を発すること」を求めており、出さない選択肢は無い。
            return new Result(fallback, false, true, FindOverlappingId(
                fallback, eyePosition, eyeForward, panelWidthMeters, panelHeightMeters, occupied));
        }

        /// <summary>候補を組み立てる。真上を向いていても壊れないよう水平 forward を経由する。</summary>
        private static Candidate MakeCandidate(
            Vector3 eyePosition, Vector3 eyeForward, float distanceMeters, float yawOffsetDegrees)
        {
            Vector3 forward = RotateAroundUp(PanelPlacement.HorizontalForward(eyeForward), yawOffsetDegrees);
            Vector3 position = eyePosition + forward * distanceMeters + Vector3.up * PanelPlacement.DefaultYOffset;

            return new Candidate(
                yawOffsetDegrees,
                distanceMeters,
                position,
                Quaternion.LookRotation(forward, Vector3.up));
        }

        /// <summary>水平 forward を上下軸まわりに <paramref name="degrees"/> 回す（右が正）。</summary>
        private static Vector3 RotateAroundUp(Vector3 forward, float degrees)
        {
            if (Mathf.Approximately(degrees, 0f)) return forward;

            Vector3 rotated = Quaternion.AngleAxis(degrees, Vector3.up) * forward;

            // 念のため水平を維持する（AngleAxis の丸め対策）。
            rotated.y = 0f;
            return rotated.sqrMagnitude > 1e-6f ? rotated.normalized : forward;
        }

        /// <summary>候補が表示中パネルのどれかと重なるか。</summary>
        private static bool OverlapsAny(
            Candidate candidate,
            Vector3 eyePosition,
            Vector3 eyeForward,
            float panelWidthMeters,
            float panelHeightMeters,
            IReadOnlyList<PanelSlot> occupied)
        {
            PanelSlot slot = PanelSlot.Create(
                null, eyePosition, eyeForward, candidate.Position, panelWidthMeters, panelHeightMeters);

            for (int i = 0; i < occupied.Count; i++)
            {
                if (slot.Overlaps(occupied[i])) return true;
            }

            return false;
        }

        /// <summary>候補と重なる最初のパネルの Id（診断用）。無ければ <c>null</c>。</summary>
        private static string FindOverlappingId(
            Candidate candidate,
            Vector3 eyePosition,
            Vector3 eyeForward,
            float panelWidthMeters,
            float panelHeightMeters,
            IReadOnlyList<PanelSlot> occupied)
        {
            PanelSlot slot = PanelSlot.Create(
                null, eyePosition, eyeForward, candidate.Position, panelWidthMeters, panelHeightMeters);

            for (int i = 0; i < occupied.Count; i++)
            {
                if (slot.Overlaps(occupied[i])) return occupied[i].Id;
            }

            return null;
        }

        /// <summary>距離を快適域へ丸める。<c>NaN</c> は既定距離として扱う。</summary>
        private static float ClampToComfortableRange(float distanceMeters)
        {
            if (float.IsNaN(distanceMeters)) return PanelPlacement.DefaultDistance;

            return Mathf.Clamp(distanceMeters, MinCandidateDistanceMeters, MaxCandidateDistanceMeters);
        }
    }
}
