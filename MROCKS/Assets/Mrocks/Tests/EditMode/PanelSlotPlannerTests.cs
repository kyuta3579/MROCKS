namespace Mrocks.Tests.EditMode
{
    using System.Collections.Generic;
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.App.UI;

    /// <summary>
    /// <see cref="PanelSlotPlanner"/>（候補生成順 + 選択規則 + フォールバック）。設計 03 §3.8.4 / §3.8.5。
    /// 不変条件 I35 / I36 / I40。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>実寸で検証する（設計 03 §3.8.7 の表）。</b>起動パネル 0.672m 幅 @1.5m、
    /// 確認ダイアログ 0.36m 幅 @0.7m、ツールパネル 0.288m 幅 @手元 0.45m。
    /// テスト側に写しているのは <c>PanelScale</c> が <c>protected</c> のため。
    /// </para>
    /// <para>
    /// <b>「重ならない」を必ず assert する。</b>候補の角度をハードコードで断言すると、
    /// 定数を 1 つ変えただけで意味の無い失敗になる。ここでは
    /// 「返ってきた候補が本当に重ならないか」を <see cref="PanelSlot.Overlaps"/> で再検証する
    /// （本番と同じ判定を通す）。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("UI")]
    public sealed class PanelSlotPlannerTests
    {
        private const float StartupWidth = 0.672f;    // 480px × 0.0014
        private const float StartupHeight = 0.588f;   // 420px × 0.0014
        private const float DialogWidth = 0.36f;      // 400px × 0.0009
        private const float DialogHeight = 0.216f;    // 240px × 0.0009
        private const float ToolWidth = 0.288f;       // 480px × 0.0006
        private const float ToolHeight = 0.312f;      // 520px × 0.0006

        private const float ConfirmDistance = 0.7f;

        private static readonly Vector3 Eye = new Vector3(0f, 1.6f, 0f);
        private static readonly Vector3 Forward = Vector3.forward;
        private static readonly Vector3 Right = Vector3.right;

        // ------------------------------------------------------------------
        // 候補の定義（設計 03 §3.8.4）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>候補の水平オフセットは <c>{ 0, +12, -12, +24, -24, +36, -36 }</c> の順。</b>
        /// </summary>
        /// <remarks>
        /// <b>右を先にする理由:</b>右手が主入力なので視線も右に寄る。
        /// <b>順序を固定する理由:</b>「できるだけ正面に近い」位置を選ぶ規則そのものなので、
        /// 集合が同じでも順序が変われば結果が変わる（不変条件 I36）。
        /// </remarks>
        [Test]
        public void CandidateYawOffsets_AreFixedAndRightFirst()
        {
            CollectionAssert.AreEqual(
                new[] { 0f, 12f, -12f, 24f, -24f, 36f, -36f },
                PanelSlotPlanner.CandidateYawOffsetsDegrees);
        }

        /// <summary><b>距離の倍率は <c>{ 1.0, 1.4, 0.85 }</c> の順（奥を先）。</b></summary>
        [Test]
        public void CandidateDistanceMultipliers_AreFixedAndFarBeforeNear()
        {
            CollectionAssert.AreEqual(
                new[] { 1f, 1.4f, 0.85f },
                PanelSlotPlanner.CandidateDistanceMultipliers);

            Assert.That(PanelSlotPlanner.CandidateDistanceMultipliers[1],
                Is.GreaterThan(PanelSlotPlanner.CandidateDistanceMultipliers[2]),
                "奥（1.4）を手前（0.85）より先に試す");
        }

        /// <summary><b>定数は設計どおり（0.5° / 0.5m / 2.0m）。</b></summary>
        [Test]
        public void Constants_MatchTheDesign()
        {
            Assert.That(PanelSlotPlanner.OverlapEpsilonDegrees, Is.EqualTo(0.5f));
            Assert.That(PanelSlotPlanner.MinCandidateDistanceMeters, Is.EqualTo(0.5f));
            Assert.That(PanelSlotPlanner.MaxCandidateDistanceMeters, Is.EqualTo(2.0f));
        }

        // ------------------------------------------------------------------
        // Phase 1
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>重なり相手が居なければ、希望距離・正面がそのまま選ばれる。</b>
        /// </summary>
        [Test]
        public void Resolve_WithoutOccupied_UsesPreferredPlacement()
        {
            PanelSlotPlanner.Result result = PanelSlotPlanner.Resolve(
                Eye, Forward, DialogWidth, DialogHeight, ConfirmDistance, 0f, null);

            Assert.That(result.Found, Is.True);
            Assert.That(result.FallbackUsed, Is.False);
            Assert.That(result.OverlappedWith, Is.Null);

            Assert.That(result.Chosen.YawOffsetDegrees, Is.EqualTo(0f), "正面");
            Assert.That(result.Chosen.DistanceMeters, Is.EqualTo(ConfirmDistance).Within(1e-4f));
            AssertPosition(result.Chosen.Position, Eye + Forward * ConfirmDistance + Vector3.up * PanelPlacement.DefaultYOffset);
        }

        /// <summary>
        /// <b>希望の水平オフセットは保たれる。</b>（呼び出し側が「少し右に出したい」と言える）
        /// </summary>
        [Test]
        public void Resolve_KeepsPreferredYawOffset_WhenFree()
        {
            PanelSlotPlanner.Result result = PanelSlotPlanner.Resolve(
                Eye, Forward, DialogWidth, DialogHeight, ConfirmDistance, 10f, null);

            Assert.That(result.Chosen.YawOffsetDegrees, Is.EqualTo(10f).Within(1e-4f));
        }

        /// <summary>
        /// <b>起動パネル（0.672m @1.5m）があると、確認ダイアログは正面を避けて横へ逃げる。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>実害 1 の回帰（設計 03 §3.8.1）。</b>正面同士では視角が重なる
        /// （<see cref="PanelSlotTests.StartupPanel_AndConfirmDialog_Overlap_WhenBothCentered"/>）。
        /// プランナーは水平オフセットを広げて、重ならない角度まで動かす。
        /// </para>
        /// <para>
        /// <b>距離を変えずに解決する（Phase 1）。</b>0.7m のまま動くので、奥の 1.5m へ
        /// 逃げて起動パネルの裏に入ることはない。
        /// </para>
        /// </remarks>
        [Test]
        public void Resolve_WithStartupPanel_MovesAsideWithoutChangingDistance()
        {
            PanelSlot startup = StartupSlot();
            var occupied = new List<PanelSlot> { startup };

            PanelSlotPlanner.Result result = PanelSlotPlanner.Resolve(
                Eye, Forward, DialogWidth, DialogHeight, ConfirmDistance, 0f, occupied);

            Assert.That(result.Found, Is.True, "重ならない候補が見つかること");
            Assert.That(result.FallbackUsed, Is.False);
            Assert.That(result.Chosen.YawOffsetDegrees, Is.Not.EqualTo(0f), "正面は空いていない");
            Assert.That(result.Chosen.DistanceMeters, Is.EqualTo(ConfirmDistance).Within(1e-4f),
                "Phase 1 で解決する（距離を変えない）");

            AssertNoOverlap(result.Chosen, startup);
        }

        /// <summary>
        /// <b>ツールパネル（手元 0.45m・左 0.30m）があるときも、重ならない候補を選ぶ。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>実害 2 / 3 の回帰（設計 03 §3.8.1）。</b>編集モードで「終了」「原点再設定」の確認を
        /// 出しても、左手前のツールパネルと重ならない位置に置かれる。
        /// </para>
        /// <para>
        /// <b>実寸では希望位置（正面 0.7m）が既に約 2° だけ外れている。</b>その場合は
        /// 正面がそのまま選ばれる（無駄に動かさない）。ここで固定するのは
        /// 「選ばれた候補が本当に重ならない」ことと「フォールバックしない」こと。
        /// </para>
        /// </remarks>
        [Test]
        public void Resolve_WithToolPanel_ChoosesNonOverlappingCandidate()
        {
            PanelSlot tool = ToolSlot(leftMeters: 0.30f);
            var occupied = new List<PanelSlot> { tool };

            PanelSlotPlanner.Result result = PanelSlotPlanner.Resolve(
                Eye, Forward, DialogWidth, DialogHeight, ConfirmDistance, 0f, occupied);

            Assert.That(result.Found, Is.True);
            Assert.That(result.FallbackUsed, Is.False);
            AssertNoOverlap(result.Chosen, tool);
        }

        /// <summary>
        /// <b>ツールパネルが正面寄り（左 0.15m）なら、確認ダイアログは右へ逃げる。</b>
        /// </summary>
        /// <remarks>
        /// <b>「逃げる」経路そのものを固定する。</b>実寸（左 0.30m）では希望位置が既に外れているため、
        /// 逃げる経路が一度も走らない。ここではツールパネルを正面寄りに置いて<b>必ず重ならせ</b>、
        /// 右（正のオフセット）を先に試す規則が効いていることを見る。
        /// </remarks>
        [Test]
        public void Resolve_WithToolPanelNearCenter_EscapesToTheRight()
        {
            PanelSlot tool = ToolSlot(leftMeters: 0.15f);
            var occupied = new List<PanelSlot> { tool };

            // 前提: 正面 0.7m は重なる。
            PanelSlot centered = PanelSlot.Create(
                "Centered", Eye, Forward, Eye + Forward * ConfirmDistance + Vector3.up * PanelPlacement.DefaultYOffset,
                DialogWidth, DialogHeight);

            Assert.That(centered.Overlaps(tool), Is.True,
                $"前提が崩れています（中心角 {tool.CenterYawDegrees:0.0}° / 半幅 {tool.HalfYawDegrees:0.0}°）");

            PanelSlotPlanner.Result result = PanelSlotPlanner.Resolve(
                Eye, Forward, DialogWidth, DialogHeight, ConfirmDistance, 0f, occupied);

            Assert.That(result.Found, Is.True, "逃げ先が見つかること");
            Assert.That(result.Chosen.YawOffsetDegrees, Is.GreaterThan(0f), "右へ逃げる（右を先に試す）");
            AssertNoOverlap(result.Chosen, tool);
        }

        // ------------------------------------------------------------------
        // Phase 2（距離を変える）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>Phase 1 で全滅したら、距離を 1.4 倍して視角を狭める（Phase 2）。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>覆う角度を「Phase 1 では届かず、Phase 2 では外れる」幅に選ぶ。</b>半幅 21° の相手は
        /// 0.7m の確認ダイアログ（半幅 14.4°）に対し、最大オフセット +36° でも
        /// <c>21 + 17.7 - 0.5 = 38.2° &gt; 36°</c> でまだ重なる。0.98m まで離すと
        /// ダイアログの半幅が 12.8° に減り <c>21 + 12.8 - 0.5 = 33.3° &lt; 36°</c> で外れる。
        /// </para>
        /// <para>
        /// <b>前提をテスト自身で assert する。</b>定数（<c>OverlapEpsilonDegrees</c> や倍率）を
        /// 変えたときに「そもそも Phase 1 が全滅していたのか」が崩れるので、
        /// 期待値だけでなく前提も固定する（Phase 20 と同じ流儀）。
        /// </para>
        /// </remarks>
        [Test]
        public void Resolve_WhenAllYawOffsetsOverlap_ChangesDistance()
        {
            // 中心 0°・半幅 21°・上下は十分広い（水平だけを見る）。
            var blocker = new PanelSlot("Blocker", 0f, 21f, 0f, 60f, 1f);

            // 前提 1: Phase 1 の両端（正面 / ±36°）は重なる。
            Assert.That(CandidateSlot(ConfirmDistance, 0f).Overlaps(blocker), Is.True, "前提: 正面は塞がっている");
            Assert.That(CandidateSlot(ConfirmDistance, 36f).Overlaps(blocker), Is.True, "前提: 1.0 倍の +36° も塞がっている");
            Assert.That(CandidateSlot(ConfirmDistance, -36f).Overlaps(blocker), Is.True, "前提: 1.0 倍の -36° も塞がっている");

            // 前提 2: Phase 2 の 1.4 倍 +36° は外れる。
            Assert.That(CandidateSlot(ConfirmDistance * 1.4f, 36f).Overlaps(blocker), Is.False,
                "前提: 0.98m まで離せば +36° で外れる");

            PanelSlotPlanner.Result result = PanelSlotPlanner.Resolve(
                Eye, Forward, DialogWidth, DialogHeight, ConfirmDistance, 0f,
                new List<PanelSlot> { blocker });

            Assert.That(result.Found, Is.True, "Phase 2 で見つかること");
            Assert.That(result.FallbackUsed, Is.False);
            Assert.That(result.Chosen.DistanceMeters, Is.EqualTo(ConfirmDistance * 1.4f).Within(1e-3f),
                "Phase 2 の 1.4 倍（奥）が選ばれること");
            Assert.That(result.Chosen.YawOffsetDegrees, Is.EqualTo(36f).Within(1e-3f),
                "距離を広げても正面側は塞がっているので、最後の候補で外れる");

            AssertNoOverlap(result.Chosen, blocker);
        }

        /// <summary>
        /// <b>Phase 1 で解決できるなら、距離を変えない（Phase 2 へ落ちない）。</b>
        /// </summary>
        [Test]
        public void Resolve_DoesNotChangeDistance_WhenPhase1Succeeds()
        {
            PanelSlot startup = StartupSlot();
            var occupied = new List<PanelSlot> { startup };

            PanelSlotPlanner.Result result = PanelSlotPlanner.Resolve(
                Eye, Forward, DialogWidth, DialogHeight, ConfirmDistance, 0f, occupied);

            Assert.That(result.Chosen.DistanceMeters, Is.EqualTo(ConfirmDistance).Within(1e-4f));
        }

        // ------------------------------------------------------------------
        // Phase 3（フォールバック。設計 03 §3.8.5）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>どの候補も重なるときは、希望位置を返して <c>FallbackUsed == true</c> にする。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>「出さない」選択肢は無い。</b><c>wants.md</c> は「選択させるウィンドウを表示」
        /// 「警告を発すること」を求めるので、重なっても希望位置に出す。
        /// </para>
        /// <para>
        /// <b>必ず <c>OverlappedWith</c> が埋まる。</b><c>AppRoot</c> はこれを使って
        /// 1 回だけ警告を出す（不変条件 I40）。
        /// </para>
        /// </remarks>
        [Test]
        public void Resolve_WhenEverythingOverlaps_FallsBackToPreferredPosition()
        {
            // 全方向を覆う相手（半幅 180° = 全周）。
            var wall = new PanelSlot("Wall", 0f, 180f, 0f, 90f, 1f);
            var occupied = new List<PanelSlot> { wall };

            PanelSlotPlanner.Result result = PanelSlotPlanner.Resolve(
                Eye, Forward, DialogWidth, DialogHeight, ConfirmDistance, 0f, occupied);

            Assert.That(result.Found, Is.False);
            Assert.That(result.FallbackUsed, Is.True);
            Assert.That(result.OverlappedWith, Is.EqualTo("Wall"), "重なった相手を報告する");

            Assert.That(result.Chosen.YawOffsetDegrees, Is.EqualTo(0f), "希望オフセット（正面）");
            Assert.That(result.Chosen.DistanceMeters, Is.EqualTo(ConfirmDistance).Within(1e-4f), "希望距離");

            Vector3 expected = Eye + Forward * ConfirmDistance + Vector3.up * PanelPlacement.DefaultYOffset;
            AssertPosition(result.Chosen.Position, expected);
        }

        // ------------------------------------------------------------------
        // 壊れないこと（例外を投げない）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>目の向きが真上でも例外を投げず、世界の +Z を前方として候補を作る。</b>
        /// </summary>
        /// <remarks>
        /// <b>トラッキングの立ち上がりで起きる。</b>Play Mode 開始直後は head の回転が
        /// 既定値（真上）になることがあり、そこで例外を投げると UI が出なくなる。
        /// </remarks>
        [Test]
        public void Resolve_LookingStraightUp_DoesNotThrow()
        {
            PanelSlotPlanner.Result result = default;

            Assert.DoesNotThrow(() => result = PanelSlotPlanner.Resolve(
                Eye, Vector3.up, DialogWidth, DialogHeight, ConfirmDistance, 0f, null));

            Assert.That(result.Found, Is.True);
            Assert.That(result.Chosen.Position.z, Is.GreaterThan(Eye.z), "世界の +Z に置かれる");
            Assert.That(Mathf.Abs(result.Chosen.Position.x - Eye.x), Is.LessThan(1e-3f));
        }

        /// <summary><b>目の forward が零ベクトルでも例外を投げない。</b></summary>
        [Test]
        public void Resolve_ZeroForward_DoesNotThrow()
        {
            Assert.DoesNotThrow(() => PanelSlotPlanner.Resolve(
                Eye, Vector3.zero, DialogWidth, DialogHeight, ConfirmDistance, 0f, null));
        }

        /// <summary>
        /// <b>距離は快適域（0.5〜2.0m）にクランプされる。</b>
        /// </summary>
        /// <remarks>
        /// 手前すぎると視角が跳ね上がって余計に覆い、遠すぎると文字が読めない。
        /// 呼び出し側の希望値が範囲外でもそのまま使わない。
        /// </remarks>
        [Test]
        public void Resolve_ClampsDistanceToComfortableRange()
        {
            PanelSlotPlanner.Result tooNear = PanelSlotPlanner.Resolve(
                Eye, Forward, DialogWidth, DialogHeight, 0.2f, 0f, null);

            PanelSlotPlanner.Result tooFar = PanelSlotPlanner.Resolve(
                Eye, Forward, DialogWidth, DialogHeight, 5f, 0f, null);

            Assert.That(tooNear.Chosen.DistanceMeters,
                Is.EqualTo(PanelSlotPlanner.MinCandidateDistanceMeters).Within(1e-4f));
            Assert.That(tooFar.Chosen.DistanceMeters,
                Is.EqualTo(PanelSlotPlanner.MaxCandidateDistanceMeters).Within(1e-4f));
        }

        /// <summary><b>表示中パネルが 0 枚でもフォールバック扱いにしない。</b></summary>
        [Test]
        public void Resolve_WithEmptyOccupied_IsFound()
        {
            PanelSlotPlanner.Result result = PanelSlotPlanner.Resolve(
                Eye, Forward, DialogWidth, DialogHeight, ConfirmDistance, 0f, new List<PanelSlot>());

            Assert.That(result.Found, Is.True);
            Assert.That(result.FallbackUsed, Is.False);
        }

        /// <summary>
        /// <b>フォールバックでも候補の向きは「ユーザーへ正対」。</b>
        /// </summary>
        /// <remarks>
        /// ワールド空間 Canvas の可視面は <c>-forward</c> なので、パネルの <c>forward</c> は
        /// ユーザーの奥を向く（<see cref="PanelPlacement"/> と同じ規約）。
        /// </remarks>
        [Test]
        public void Resolve_ChosenRotation_FacesTheEye()
        {
            var wall = new PanelSlot("Wall", 0f, 180f, 0f, 90f, 1f);

            PanelSlotPlanner.Result result = PanelSlotPlanner.Resolve(
                Eye, Forward, DialogWidth, DialogHeight, ConfirmDistance, 0f,
                new List<PanelSlot> { wall });

            Vector3 toEye = (Eye - result.Chosen.Position).normalized;
            Assert.That(Vector3.Dot(result.Chosen.Rotation * Vector3.forward, toEye),
                Is.LessThan(-0.99f), "可視面（-forward）がユーザーを向く");
        }

        // ------------------------------------------------------------------
        // ヘルパ
        // ------------------------------------------------------------------

        /// <summary>起動パネル（1.5m 先・目線 0.05m 下・正面）の視角矩形。</summary>
        private static PanelSlot StartupSlot()
            => PanelSlot.Create(
                nameof(StartupPanelView),
                Eye,
                Forward,
                Eye + Forward * PanelPlacement.DefaultDistance + Vector3.up * PanelPlacement.DefaultYOffset,
                StartupWidth,
                StartupHeight);

        /// <summary>
        /// ツールパネル（<c>AppRoot.PlaceHandsPanels</c> と同じ手元配置）の視角矩形。
        /// </summary>
        /// <param name="leftMeters">左へ寄せる量（実装は 0.30m）。</param>
        private static PanelSlot ToolSlot(float leftMeters)
        {
            Vector3 position = Eye
                               + Forward * 0.45f
                               - Right * leftMeters
                               + Vector3.up * -0.22f;

            return PanelSlot.Create(
                nameof(ToolPanelView), Eye, Forward, position, ToolWidth, ToolHeight);
        }

        /// <summary>
        /// 指定の距離・オフセットに置いた確認ダイアログの視角矩形（前提の assert 用）。
        /// </summary>
        private static PanelSlot CandidateSlot(float distanceMeters, float yawOffsetDegrees)
        {
            Vector3 forward = Quaternion.AngleAxis(yawOffsetDegrees, Vector3.up) * Forward;
            Vector3 position = Eye + forward * distanceMeters + Vector3.up * PanelPlacement.DefaultYOffset;

            return PanelSlot.Create("Candidate", Eye, Forward, position, DialogWidth, DialogHeight);
        }

        /// <summary>採用候補が相手と重ならないことを、本番と同じ判定で確かめる。</summary>
        private static void AssertNoOverlap(in PanelSlotPlanner.Candidate candidate, in PanelSlot other)
        {
            PanelSlot slot = PanelSlot.Create(
                "Chosen", Eye, Forward, candidate.Position, DialogWidth, DialogHeight);

            Assert.That(slot.Overlaps(other), Is.False,
                $"採用候補（yaw {candidate.YawOffsetDegrees:0.0}° / {candidate.DistanceMeters:0.00}m）が" +
                $" '{other.Id}'（中心 {other.CenterYawDegrees:0.0}° / 半幅 {other.HalfYawDegrees:0.0}°）と重なっています。");
        }

        /// <summary>位置を成分ごとに比較する（<see cref="Vector3"/> の == は近似なので使わない）。</summary>
        private static void AssertPosition(Vector3 actual, Vector3 expected)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(1e-4f), $"x: {actual} vs {expected}");
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(1e-4f), $"y: {actual} vs {expected}");
            Assert.That(actual.z, Is.EqualTo(expected.z).Within(1e-4f), $"z: {actual} vs {expected}");
        }
    }
}
