namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.App.UI;

    /// <summary>
    /// <see cref="PanelSlot"/>（視角矩形 + 重なり判定）と、<see cref="PanelView"/> の
    /// ワールド寸法。設計 03 §3.8.3 / §3.8.7。不変条件 I37。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>角度で比べる理由を固定する。</b><see cref="PanelSlot"/> が扱うのは「目の前でどれだけの
    /// 角度を占めるか」であって、ワールドの矩形ではない。距離の違うパネル同士
    /// （起動パネル 1.5m と確認ダイアログ 0.7m）が<b>見た目で重なる</b>ことを最初のテストで固定する。
    /// </para>
    /// <para>
    /// <b>境界は「重ならない」側。</b><c>halfA + halfB - OverlapEpsilonDegrees</c> ちょうどの
    /// 配置を作り、<see cref="PanelSlot.Overlaps"/> が <c>false</c> を返すことを確かめる。
    /// 位置から作ると <c>atan2</c> の丸めで境界を跨ぐので、角度を直接与える
    /// <see cref="PanelSlot"/> のコンストラクタを使う（それが公開されている理由）。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("UI")]
    public sealed class PanelSlotTests
    {
        // 実装の実寸（設計 03 §3.8.7 の表。PanelScale は protected なのでテスト側に写す）。
        private const float StartupPanelWidth = 0.672f;   // 480px × 0.0014
        private const float StartupPanelHeight = 0.588f;  // 420px × 0.0014
        private const float DialogWidth = 0.36f;          // 400px × 0.0009
        private const float DialogHeight = 0.216f;        // 240px × 0.0009

        private static readonly Vector3 Eye = new Vector3(0f, 1.6f, 0f);
        private static readonly Vector3 Forward = Vector3.forward;

        // ------------------------------------------------------------------
        // 視角の計算（設計 03 §3.8.3 の式）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>正面 1.5m の起動パネルは、水平中心 0°・半幅 12.6°・距離 1.5m。</b>
        /// </summary>
        [Test]
        public void Create_FrontPanel_HasExpectedHalfWidth()
        {
            // PlaceInFront は目線から 0.05m 下げる（PanelPlacement.DefaultYOffset）。
            Vector3 panel = Eye + Forward * 1.5f + Vector3.up * (-0.05f);

            PanelSlot slot = PanelSlot.Create(
                "StartupPanel", Eye, Forward, panel, StartupPanelWidth, StartupPanelHeight);

            Assert.That(slot.CenterYawDegrees, Is.EqualTo(0f).Within(1e-3f), "正面なので水平中心 0°");
            Assert.That(slot.HalfYawDegrees,
                Is.EqualTo(Mathf.Atan2(StartupPanelWidth * 0.5f, 1.5f) * Mathf.Rad2Deg).Within(1e-3f),
                "半幅 = atan2(幅/2, 前方距離)");
            Assert.That(slot.DistanceMeters, Is.EqualTo(1.5008f).Within(1e-3f), "0.05m 下げた分だけ長い");

            // 上下角は「目の高さ」との差。設計の式はここを二重に引いていた（実装を正とする）。
            Assert.That(slot.CenterPitchDegrees, Is.EqualTo(Mathf.Atan2(-0.05f, 1.5f) * Mathf.Rad2Deg)
                .Within(1e-3f));
            Assert.That(slot.HalfPitchDegrees,
                Is.EqualTo(Mathf.Atan2(StartupPanelHeight * 0.5f, 1.5f) * Mathf.Rad2Deg).Within(1e-3f));
        }

        /// <summary><b>右へ寄ったパネルは水平中心が正。</b>（右が正の符号規約）</summary>
        [Test]
        public void Create_PanelOnRight_HasPositiveYaw()
        {
            Vector3 panel = Eye + new Vector3(0.5f, 0f, 1.5f);

            PanelSlot slot = PanelSlot.Create("Right", Eye, Forward, panel, 0.3f, 0.3f);

            Assert.That(slot.CenterYawDegrees,
                Is.EqualTo(Mathf.Atan2(0.5f, 1.5f) * Mathf.Rad2Deg).Within(1e-3f));
            Assert.That(slot.CenterYawDegrees, Is.GreaterThan(0f), "右が正");
        }

        /// <summary><b>上へ寄ったパネルは上下中心が正。</b></summary>
        [Test]
        public void Create_PanelAbove_HasPositivePitch()
        {
            Vector3 panel = Eye + new Vector3(0f, 0.3f, 1.5f);

            PanelSlot slot = PanelSlot.Create("Above", Eye, Forward, panel, 0.3f, 0.3f);

            Assert.That(slot.CenterPitchDegrees, Is.EqualTo(11.3099f).Within(1e-2f));
        }

        /// <summary>
        /// <b>目の真上を向いていても壊れない。</b>水平 forward は世界の +Z へフォールバックする
        /// （<see cref="PanelPlacement.HorizontalForward"/> と同じ規則）。
        /// </summary>
        [Test]
        public void Create_LookingStraightUp_DoesNotThrow()
        {
            Vector3 panel = Eye + Vector3.forward * 1.5f;

            PanelSlot slot = default;

            Assert.DoesNotThrow(() => slot = PanelSlot.Create(
                "Up", Eye, Vector3.up, panel, StartupPanelWidth, StartupPanelHeight));

            Assert.That(slot.CenterYawDegrees, Is.EqualTo(0f).Within(1e-3f), "+Z を前方として扱う");
            Assert.That(slot.DistanceMeters, Is.GreaterThan(1f));
        }

        /// <summary>
        /// <b>幅・高さが 0 / 負 / <c>NaN</c> でも例外を投げない。</b>
        /// 未構築のパネル（<c>sizeDelta == 0</c>）を渡す経路がある。
        /// </summary>
        [Test]
        public void Create_DegenerateSizes_DoNotThrow()
        {
            Vector3 panel = Eye + Forward * 0.7f;

            Assert.DoesNotThrow(() => PanelSlot.Create("Zero", Eye, Forward, panel, 0f, 0f));
            Assert.DoesNotThrow(() => PanelSlot.Create("Negative", Eye, Forward, panel, -1f, -1f));

            PanelSlot nan = default;
            Assert.DoesNotThrow(() => nan = PanelSlot.Create(
                "NaN", Eye, Forward, panel, float.NaN, float.PositiveInfinity));

            Assert.That(nan.HalfYawDegrees, Is.EqualTo(0f), "NaN は 0 として扱う（視角 0）");
            Assert.That(nan.HalfPitchDegrees, Is.EqualTo(0f));
        }

        // ------------------------------------------------------------------
        // I37: 目の後ろ・真横は重ならない
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>目の後ろのパネルは <see cref="PanelSlot.DistanceMeters"/> が 0 になり、重ならない</b>（I37）。
        /// </summary>
        /// <remarks>
        /// <b>ここを 0 にしないと候補が全滅する。</b>後ろのパネルに視角を与えると、
        /// 180° 側の候補が全部「重なる」と判定される（実際には見えないので無害なのに）。
        /// </remarks>
        [Test]
        public void Create_PanelBehind_HasZeroDistance_AndNeverOverlaps()
        {
            Vector3 behind = Eye + Forward * (-1.0f);
            PanelSlot slot = PanelSlot.Create("Behind", Eye, Forward, behind, 5f, 5f);

            PanelSlot front = PanelSlot.Create(
                "Front", Eye, Forward, Eye + Forward * 0.7f, DialogWidth, DialogHeight);

            Assert.That(slot.DistanceMeters, Is.EqualTo(0f));
            Assert.That(slot.Overlaps(front), Is.False, "後ろのパネルは視角を持たない");

            // 逆順でも同じ（判定は対称）。
            Assert.That(front.Overlaps(slot), Is.False);
        }

        // ------------------------------------------------------------------
        // 実害 1（設計 03 §3.8.1）: 起動パネルと復元確認は「正面同士では重なる」
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>1.5m 先の起動パネル（0.672m 幅）と 0.7m 先の確認ダイアログ（0.36m 幅）は、
        /// どちらも正面にあると重なる。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>これが「距離を変えるだけでは解決しない」ことの証拠。</b>ワールドの矩形では
        /// （1.5m と 0.7m で奥行きが違うので）重ならないが、視角では重なる。
        /// </para>
        /// <para>
        /// <b>安全マージンを入れない。</b>ここは 26.6° に対して 0° 差なので、
        /// 実装が「重ならない」に倒れたら設計が崩れている。
        /// </para>
        /// </remarks>
        [Test]
        public void StartupPanel_AndConfirmDialog_Overlap_WhenBothCentered()
        {
            Vector3 startup = Eye + Forward * 1.5f + Vector3.up * (-0.05f);
            Vector3 dialog = Eye + Forward * 0.7f + Vector3.up * (-0.05f);

            PanelSlot startupSlot = PanelSlot.Create(
                "StartupPanel", Eye, Forward, startup, StartupPanelWidth, StartupPanelHeight);

            PanelSlot dialogSlot = PanelSlot.Create(
                "ConfirmDialog", Eye, Forward, dialog, DialogWidth, DialogHeight);

            Assert.That(dialogSlot.Overlaps(startupSlot), Is.True,
                $"起動パネル（半幅 {startupSlot.HalfYawDegrees:0.0}°）と確認ダイアログ" +
                $"（半幅 {dialogSlot.HalfYawDegrees:0.0}°）が正面同士で重ならない判定になっています。" +
                "視角ベースの判定が壊れています。");

            Assert.That(startupSlot.Overlaps(dialogSlot), Is.True, "判定は対称");
        }

        // ------------------------------------------------------------------
        // 重なり判定の境界（境界は「重ならない」側）
        // ------------------------------------------------------------------

        /// <summary><b>中心が同じで十分に広ければ重なる。</b>（前提の確認）</summary>
        [Test]
        public void Overlaps_SameCenter_IsTrue()
        {
            var a = new PanelSlot("a", 0f, 10f, 0f, 10f, 1f);
            var b = new PanelSlot("b", 0f, 10f, 0f, 10f, 1f);

            Assert.That(a.Overlaps(b), Is.True);
        }

        /// <summary>
        /// <b><c>halfA + halfB - ε</c> ちょうどは「重ならない」。</b>
        /// </summary>
        /// <remarks>
        /// ここを「重なる」に倒すと、隣接候補（±12° 刻み）が全部落ちて選択肢が尽きる。
        /// 1e-3° 内側へ入れたときだけ「重なる」ことを併せて固定する。
        /// </remarks>
        [Test]
        public void Overlaps_ExactlyAtEpsilonBoundary_IsFalse_AndJustInsideIsTrue()
        {
            const float halfA = 10f;
            const float halfB = 6f;
            float epsilon = PanelSlotPlanner.OverlapEpsilonDegrees;

            // 中心差 = halfA + halfB - ε（ちょうど境界）
            float boundary = halfA + halfB - epsilon;
            var a = new PanelSlot("a", 0f, halfA, 0f, 20f, 1f);
            var b = new PanelSlot("b", boundary, halfB, 0f, 20f, 1f);

            Assert.That(a.Overlaps(b), Is.False, "境界は重ならない側へ倒す");

            // 1e-3° だけ内側へ寄せると重なる。
            var inside = new PanelSlot("b", boundary - 1e-3f, halfB, 0f, 20f, 1f);
            Assert.That(a.Overlaps(inside), Is.True);
        }

        /// <summary>
        /// <b>水平だけ離れていれば、上下が重なっていても「重ならない」。</b>
        /// </summary>
        /// <remarks>
        /// パネル同士が左右に離れて見えるなら、上下の帯が同じ高さでも視界は奪い合っていない。
        /// 設計 03 §3.8.3 の「水平と上下の両方が重なったときだけ重なり」を固定する。
        /// </remarks>
        [Test]
        public void Overlaps_SeparatedHorizontally_IsFalse_EvenWhenVerticallyAligned()
        {
            var a = new PanelSlot("a", 0f, 5f, 0f, 30f, 1f);
            var b = new PanelSlot("b", 40f, 5f, 0f, 30f, 1f);

            Assert.That(a.Overlaps(b), Is.False);
        }

        /// <summary>
        /// <b>上下だけ離れていれば、水平が重なっていても「重ならない」。</b>
        /// 視界下のトーストと正面のダイアログがこれに当たる（設計 03 §3.8.8）。
        /// </summary>
        [Test]
        public void Overlaps_SeparatedVertically_IsFalse_EvenWhenHorizontallyAligned()
        {
            var a = new PanelSlot("a", 0f, 20f, 0f, 5f, 1f);
            var b = new PanelSlot("b", 0f, 20f, -40f, 5f, 1f);

            Assert.That(a.Overlaps(b), Is.False);
        }

        // ------------------------------------------------------------------
        // T23-3: PanelView.WorldWidthMeters / WorldHeightMeters
        // ------------------------------------------------------------------

        /// <summary>
        /// <b><see cref="PanelView.WorldWidthMeters"/> は <c>sizeDelta * PanelScale</c>。</b>
        /// </summary>
        /// <remarks>
        /// <see cref="PanelView.PanelScale"/> は <c>protected</c> なので、テスト用のサブクラスで
        /// 既知のスケールを与えて検証する（本番の View を Editor で組み立てる必要は無い）。
        /// </remarks>
        [Test]
        public void WorldWidthMeters_IsCanvasSizeTimesPanelScale()
        {
            var root = new GameObject("ProbePanel", typeof(RectTransform));

            try
            {
                var panel = root.AddComponent<ProbePanelView>();
                panel.SetSizeForTest(400f, 240f);

                Assert.That(panel.WorldWidthMeters, Is.EqualTo(0.4f).Within(1e-4f), "400px × 0.001");
                Assert.That(panel.WorldHeightMeters, Is.EqualTo(0.24f).Within(1e-4f));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// <b>まだ <c>SetCanvasSize</c> を通っていないパネルでも例外を投げない。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>テスト環境では <c>CanvasRoot</c> が無い</b>（<c>AddComponent</c> しただけの素の
        /// GameObject で、<c>BuildUi</c> が <c>SetCanvasSize</c> を呼ぶ前）。ここで例外を投げると、
        /// <c>CollectOccupiedSlots</c> がパネル 1 枚のせいで全部落ちる。
        /// </para>
        /// <para>
        /// <b>値は RectTransform の既定値（100×100px）になる。</b><see cref="PanelView.PrepareCanvas"/>
        /// が最小構成の Canvas を作るためで、0 にはならない（実測）。
        /// 表示中のパネルは必ず <c>SetVisible(true)</c> → <c>EnsureBuilt</c> → <c>SetCanvasSize</c> を
        /// 通るので、<c>CollectOccupiedSlots</c> が読む値は常に実寸。ここで固定するのは
        /// 「例外を投げない」ことと「スケールが掛かっている」こと。
        /// </para>
        /// </remarks>
        [Test]
        public void WorldWidthMeters_WithoutCanvasSize_DoesNotThrow()
        {
            var root = new GameObject("UnbuiltPanel", typeof(RectTransform));

            try
            {
                var panel = root.AddComponent<ProbePanelView>();

                Assert.That(panel.WorldWidthMeters, Is.EqualTo(0.1f).Within(1e-4f), "100px × 0.001");
                Assert.That(panel.WorldHeightMeters, Is.EqualTo(0.1f).Within(1e-4f));

                // 幅 0 として扱っても落ちないこと（PanelSlot 側の安全側の確認）。
                Assert.DoesNotThrow(() => PanelSlot.Create(
                    "Unbuilt", Vector3.zero, Vector3.forward, Vector3.forward, 0f, 0f));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>テスト用の最小パネル。<c>PanelScale</c> を 1px = 1mm に固定する。</summary>
        private sealed class ProbePanelView : PanelView
        {
            protected override float PanelScale => 0.001f;

            /// <summary><c>SetCanvasSize</c>（protected）をテストから呼ぶ。</summary>
            public void SetSizeForTest(float width, float height) => SetCanvasSize(width, height);

            protected override void BuildUi()
            {
                // 何もしない（寸法の検証だけが目的）。
            }
        }
    }
}
