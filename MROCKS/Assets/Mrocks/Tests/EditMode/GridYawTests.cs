namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;

    /// <summary>
    /// 「Z 軸を正面に」の yaw 算出と適用（<see cref="GridYaw"/>）。設計 02 §2.5 / Phase 24。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>何を固定するか:</b>
    /// </para>
    /// <list type="number">
    /// <item><description>符号（<c>yaw = Atan2(h.x, h.z)</c> であること）。
    /// 数値の暗記ではなく <c>Quaternion.Euler(0, yaw, 0) * Vector3.forward ≈ h</c> で固定する（D33 / I52）</description></item>
    /// <item><description>真上・真下を向いたら <b>yaw を変えない</b>（D34 / I53）</description></item>
    /// <item><description><b><c>Origin</c> と <c>Blocks[].Cell</c> を 1 つも変えない</b>（D35 / I51。最重要）</description></item>
    /// <item><description>既に同じ向きなら書かない（dirty にしない。D36 / I54）</description></item>
    /// <item><description>軸合わせの後でも <see cref="GridRebase"/> が通る（D37 / I56）</description></item>
    /// </list>
    /// <para>
    /// <b>「セル座標を保持する」がユーザー決定（2026-12-02）。</b>
    /// 原点再設定はセルを書き換えてブロックを現実に固定するが、軸合わせは
    /// <b>座標系のほうを回す</b>ので、見た目ではブロックが回転して動く（設計 02 §2.5.5）。
    /// このテストが守るのは「データは動かない」ことだけ。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Grid")]
    public sealed class GridYawTests
    {
        // ------------------------------------------------------------------
        // 符号（D33 / I52）
        // ------------------------------------------------------------------

        /// <summary>ワールド +Z を向いたら yaw 0。</summary>
        [Test]
        public void FromForward_Zero_Degrees_ForWorldForward()
        {
            Assert.IsTrue(GridYaw.TryFromForward(Vector3.forward, out float yaw));
            Assert.AreEqual(0f, yaw, 1e-4f);
        }

        /// <summary>
        /// ワールド +X を向いたら yaw 90。<b>符号の確定</b>（<c>R_y(90)·(0,0,1) = (1,0,0)</c>）。
        /// </summary>
        [Test]
        public void FromForward_Ninety_Degrees_ForWorldRight()
        {
            Assert.IsTrue(GridYaw.TryFromForward(Vector3.right, out float yaw));
            Assert.AreEqual(90f, yaw, 1e-4f);
        }

        /// <summary>ワールド −X を向いたら yaw −90（<c>Atan2(-1, 0) = -π/2</c>）。</summary>
        [Test]
        public void FromForward_TwoSeventy_Degrees_ForWorldLeft()
        {
            Assert.IsTrue(GridYaw.TryFromForward(Vector3.left, out float yaw));
            Assert.AreEqual(-90f, yaw, 1e-4f);
        }

        /// <summary>ワールド −Z を向いたら |yaw| = 180（<c>Atan2(0, -1) = π</c>）。</summary>
        [Test]
        public void FromForward_OneEighty_Degrees_ForWorldBack()
        {
            Assert.IsTrue(GridYaw.TryFromForward(Vector3.back, out float yaw));
            Assert.AreEqual(180f, Mathf.Abs(yaw), 1e-4f);
        }

        // ------------------------------------------------------------------
        // 意味論的な符号の固定（D33 / I52）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b><c>Quaternion.Euler(0, yaw, 0) * Vector3.forward</c> が元の水平 forward に一致する。</b>
        /// </summary>
        /// <remarks>
        /// <b>これが「符号を間違えていない」ことの意味論的なテスト。</b>
        /// <c>Atan2(h.z, h.x)</c> に取り違えると 90° ずれるが、数値の暗記（"90 になるはず"）では
        /// どちらの式でも辻褄を合わせられてしまう。回転して戻ることを直接見る。
        /// </remarks>
        [TestCase(0f, 0f, 1f)]
        [TestCase(90f, 1f, 0f)]
        [TestCase(180f, 0f, -1f)]
        [TestCase(-90f, -1f, 0f)]
        public void FromForward_MatchesQuaternionForward(float expectedYaw, float x, float z)
        {
            var forward = new Vector3(x, 0f, z);

            Assert.IsTrue(GridYaw.TryFromForward(forward, out float yaw));
            Assert.AreEqual(expectedYaw, yaw, 1e-4f);

            Vector3 rotated = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

            Assert.AreEqual(forward.x, rotated.x, 1e-4f, $"yaw={yaw}");
            Assert.AreEqual(forward.z, rotated.z, 1e-4f, $"yaw={yaw}");
        }

        /// <summary>斜め（45°）でも同じ恒等式が成り立つ。</summary>
        [Test]
        public void FromForward_Diagonal_MatchesQuaternionForward()
        {
            var forward = new Vector3(0.70711f, 0f, 0.70711f);

            Assert.IsTrue(GridYaw.TryFromForward(forward, out float yaw));
            Assert.AreEqual(45f, yaw, 1e-2f);

            Vector3 rotated = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Assert.AreEqual(forward.x, rotated.x, 1e-3f);
            Assert.AreEqual(forward.z, rotated.z, 1e-3f);
        }

        // ------------------------------------------------------------------
        // 射影（y を捨てる）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>うつむいても yaw は変わらない</b>（y 成分を捨てる）。
        /// </summary>
        /// <remarks>
        /// 設計 02 §2.5.2 の検算値（水平から約 44° 下向き）。y 成分を混ぜて
        /// <c>Atan2(f.x, f.z)</c> をそのまま使うとここは通るが、傾きの影響を受けないことを
        /// 明示しておく。
        /// </remarks>
        [Test]
        public void FromForward_TiltedForward_IgnoresPitch()
        {
            var forward = new Vector3(0f, -0.7f, 0.714f);

            Assert.IsTrue(GridYaw.TryFromForward(forward, out float yaw));
            Assert.AreEqual(0f, yaw, 1e-3f, "y 成分は捨てる");
        }

        /// <summary>同じ方位なら、上を向いていても下を向いていても同じ yaw になる。</summary>
        [Test]
        public void FromForward_PitchDoesNotChangeYaw()
        {
            Assert.IsTrue(GridYaw.TryFromForward(new Vector3(0f, 0.5f, 0.866f), out float up));
            Assert.IsTrue(GridYaw.TryFromForward(new Vector3(0f, -0.5f, 0.866f), out float down));

            Assert.AreEqual(up, down, 1e-4f);
            Assert.AreEqual(0f, up, 1e-4f);
        }

        // ------------------------------------------------------------------
        // 射影が潰れたとき（D34 / I53）
        // ------------------------------------------------------------------

        /// <summary>真上を向いたら「潰れた」（例外は投げない）。</summary>
        [Test]
        public void FromForward_StraightUp_IsDegenerate()
        {
            Assert.IsFalse(GridYaw.TryFromForward(Vector3.up, out float yaw));
            Assert.AreEqual(0f, yaw);
        }

        /// <summary>真下を向いても「潰れた」。</summary>
        [Test]
        public void FromForward_StraightDown_IsDegenerate()
        {
            Assert.IsFalse(GridYaw.TryFromForward(Vector3.down, out float yaw));
        }

        /// <summary>
        /// <b>水平から 80.5° は「潰れた」</b>（<c>|h|² ≈ 0.0272 &lt; 0.03015</c>。境界の外側）。
        /// </summary>
        /// <remarks>
        /// <b>80.0° ちょうどは assert しない。</b><c>cos²(80°)</c> と閾値が同じ値になるため、
        /// <c>Mathf.Cos</c> の丸め方で結果が変わり得る（設計 02 §2.5.10）。
        /// </remarks>
        [Test]
        public void FromForward_NearVertical_IsDegenerate()
        {
            float radians = 80.5f * Mathf.Deg2Rad;
            var forward = new Vector3(0f, Mathf.Sin(radians), Mathf.Cos(radians));

            Assert.IsFalse(GridYaw.TryFromForward(forward, out _));
        }

        /// <summary>
        /// <b>80.5° は潰れ、79.5° は潰れない</b>（境界の内外を挟む）。
        /// </summary>
        [Test]
        public void FromForward_AtTiltLimit_IsNotDegenerate()
        {
            float near = 79.5f * Mathf.Deg2Rad;
            var inside = new Vector3(0f, Mathf.Sin(near), Mathf.Cos(near));

            Assert.IsTrue(GridYaw.TryFromForward(inside, out float yaw), "79.5° はまだ使える");
            Assert.AreEqual(0f, yaw, 1e-3f);

            float outside = 80.5f * Mathf.Deg2Rad;
            var beyond = new Vector3(0f, Mathf.Sin(outside), Mathf.Cos(outside));

            Assert.IsFalse(GridYaw.TryFromForward(beyond, out _), "80.5° は潰れた扱い");
        }

        /// <summary>閾値は 80° から導出されている（リテラルで書かない）。</summary>
        [Test]
        public void MinimumHorizontalSqrMagnitude_IsDerivedFromTheTiltLimit()
        {
            float cos = Mathf.Cos(GridYaw.MaxTiltFromHorizontalDegrees * Mathf.Deg2Rad);

            Assert.AreEqual(80f, GridYaw.MaxTiltFromHorizontalDegrees);
            Assert.AreEqual(cos * cos, GridYaw.MinimumHorizontalSqrMagnitude, 1e-7f);
            Assert.AreEqual(0.030154f, GridYaw.MinimumHorizontalSqrMagnitude, 1e-5f, "cos²(80°)");
        }

        /// <summary><c>NaN</c> を含む forward は「潰れた」と同じ扱い（例外を投げない）。</summary>
        [Test]
        public void FromForward_NaNForward_IsDegenerate()
        {
            var forward = new Vector3(float.NaN, 0f, 1f);

            Assert.DoesNotThrow(() =>
            {
                Assert.IsFalse(GridYaw.TryFromForward(forward, out _));
            });
        }

        /// <summary>無限大も「潰れた」と同じ扱い。</summary>
        [Test]
        public void FromForward_InfiniteForward_IsDegenerate()
        {
            Assert.IsFalse(GridYaw.TryFromForward(
                new Vector3(float.PositiveInfinity, 0f, 1f), out _));
        }

        /// <summary>ゼロベクトルも「潰れた」と同じ扱い（0 除算しない）。</summary>
        [Test]
        public void FromForward_ZeroVector_IsDegenerate()
        {
            Assert.IsFalse(GridYaw.TryFromForward(Vector3.zero, out _));
        }

        /// <summary><b>潰れたら「現在の yaw」を返す</b>（<c>0</c> へテレポートさせない。D34）。</summary>
        [Test]
        public void FromForward_Degenerate_ReturnsFallback()
        {
            Assert.AreEqual(45f, GridYaw.FromForward(Vector3.up, 45f));
            Assert.AreEqual(-30f, GridYaw.FromForward(new Vector3(float.NaN, 0f, 1f), -30f));

            // 使えるときはフォールバックを無視する。
            Assert.AreEqual(90f, GridYaw.FromForward(Vector3.right, 45f), 1e-4f);
        }

        // ------------------------------------------------------------------
        // Normalize / DeltaDegrees / IsSameYaw
        // ------------------------------------------------------------------

        /// <summary>度を <c>(-180, 180]</c> へ畳む。</summary>
        [TestCase(370f, 10f)]
        [TestCase(-370f, -10f)]
        [TestCase(180f, 180f)]
        [TestCase(-180f, 180f)]
        public void Normalize_FoldsIntoMinus180ExclusiveTo180Inclusive(float input, float expected)
        {
            Assert.AreEqual(expected, GridYaw.Normalize(input), 1e-4f);
        }

        /// <summary>範囲内の値は変えない。<c>0</c> は <c>0</c> のまま。</summary>
        [Test]
        public void Normalize_KeepsValuesInsideTheRange()
        {
            Assert.AreEqual(0f, GridYaw.Normalize(0f));
            Assert.AreEqual(45f, GridYaw.Normalize(45f), 1e-4f);
            Assert.AreEqual(-45f, GridYaw.Normalize(-45f), 1e-4f);
            Assert.AreEqual(179.9f, GridYaw.Normalize(179.9f), 1e-4f);
        }

        /// <summary>非有限値は <c>0</c> に落とす（<c>NaN</c> を保存しない）。</summary>
        [Test]
        public void Normalize_NonFinite_BecomesZero()
        {
            Assert.AreEqual(0f, GridYaw.Normalize(float.NaN));
            Assert.AreEqual(0f, GridYaw.Normalize(float.PositiveInfinity));
        }

        /// <summary><b>最短符号付き差</b>（<c>170 → -170</c> は <c>+20</c>、<c>-340</c> ではない）。</summary>
        [TestCase(170f, -170f, 20f)]
        [TestCase(-170f, 170f, -20f)]
        [TestCase(10f, 10f, 0f)]
        public void DeltaDegrees_ReturnsShortestSignedDifference(float from, float to, float expected)
        {
            Assert.AreEqual(expected, GridYaw.DeltaDegrees(from, to), 1e-4f);
        }

        /// <summary>
        /// <b>「同じ yaw」は 0.1° 以内</b>（知覚できる差の 1/5。D36）。
        /// </summary>
        [TestCase(0f, 0.09f, true)]
        [TestCase(0f, 0.11f, false)]
        public void IsSameYaw_UsesPointOneDegreeEpsilon(float a, float b, bool expected)
        {
            Assert.AreEqual(expected, GridYaw.IsSameYaw(a, b));
        }

        /// <summary>180° をまたいでも「同じ」と判定できる（畳んでから比べる）。</summary>
        /// <remarks>
        /// <b>境界値（ちょうど 0.1° 差）は使わない。</b><c>Normalize</c> の <c>Repeat</c> を通すので
        /// 浮動小数の丸めで 0.1 をわずかに超え得る（<see cref="GridYaw.SameYawEpsilonDegrees"/> の注記）。
        /// </remarks>
        [Test]
        public void IsSameYaw_WrapsAroundTheAntimeridian()
        {
            Assert.IsTrue(GridYaw.IsSameYaw(179.98f, -179.98f));
            Assert.IsFalse(GridYaw.IsSameYaw(179f, -179f));
        }

        // ------------------------------------------------------------------
        // AlignWorld（D35 / I51。最重要）
        // ------------------------------------------------------------------

        /// <summary>テスト用のワールド（必要ならブロック付き）。</summary>
        private static WorldData CreateWorld(Vector3 origin, float yawDegrees)
        {
            var world = new WorldData { Id = "w-test", DisplayName = "Test" };
            world.Frame = new GridFrame { Origin = origin, YawDegrees = yawDegrees };
            return world;
        }

        /// <summary>
        /// <b><c>Origin</c> を 1mm も動かさない</b>（不変条件 I51）。
        /// </summary>
        [Test]
        public void AlignWorld_DoesNotChangeOrigin()
        {
            var world = CreateWorld(new Vector3(1.25f, 0.3f, -2.75f), 0f);

            Assert.IsTrue(GridYaw.AlignWorld(world, Vector3.right, out _, out float yaw));

            Assert.AreEqual(1.25f, world.Frame.Origin.x, 0f);
            Assert.AreEqual(0.3f, world.Frame.Origin.y, 0f);
            Assert.AreEqual(-2.75f, world.Frame.Origin.z, 0f);

            Assert.AreEqual(90f, yaw, 1e-4f);
            Assert.AreEqual(90f, world.Frame.YawDegrees, 1e-4f);
        }

        /// <summary>
        /// <b><c>Blocks[].Cell</c> が 1 つも変わらない</b>（不変条件 I51。最重要）。
        /// </summary>
        /// <remarks>
        /// <b>これが「セル座標を保持する」というユーザー決定のテスト。</b>
        /// <c>YawDegrees</c> が変わったことだけを見るテストでは不十分（<c>GridRebase</c> を
        /// 誤って通してしまっても <c>YawDegrees</c> は変わる）。<b>負の <c>Cell.Y</c> も含める</b>のは、
        /// 原点再設定で負になったセルが軸合わせで潰されないことを固定するため。
        /// </remarks>
        [Test]
        public void AlignWorld_DoesNotChangeAnyCell()
        {
            var world = CreateWorld(new Vector3(-3f, 0.5f, 4f), 0f);
            world.Blocks.Add(new BlockData(new Int3(0, 0, 0), new Int3(1, 1, 1), BlockColorId.Green, 100));
            world.Blocks.Add(new BlockData(new Int3(2, -3, -1), new Int3(2, 1, 3), BlockColorId.Red, 50));
            world.Blocks.Add(new BlockData(new Int3(-4, 7, 11), new Int3(6, 6, 6), BlockColorId.Black, 0));

            var before = new Int3[world.Blocks.Count];
            for (int i = 0; i < before.Length; i++) before[i] = world.Blocks[i].Cell;

            // 座標系のほうを回す（見た目では 90° 動く）。
            Assert.IsTrue(GridYaw.AlignWorld(world, Vector3.right, out YawAlignOutcome outcome, out _));
            Assert.AreEqual(YawAlignOutcome.Applied, outcome);

            for (int i = 0; i < before.Length; i++)
            {
                Assert.AreEqual(before[i].X, world.Blocks[i].Cell.X, $"block[{i}].Cell.X");
                Assert.AreEqual(before[i].Y, world.Blocks[i].Cell.Y, $"block[{i}].Cell.Y");
                Assert.AreEqual(before[i].Z, world.Blocks[i].Cell.Z, $"block[{i}].Cell.Z");
            }
        }

        /// <summary>ブロックの数も変わらない（追加・削除をしない）。</summary>
        [Test]
        public void AlignWorld_KeepsCellCount()
        {
            var world = CreateWorld(Vector3.zero, 0f);
            world.Blocks.Add(new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.Blue, 100));

            Assert.IsTrue(GridYaw.AlignWorld(world, Vector3.left, out _, out _));

            Assert.AreEqual(1, world.Blocks.Count);
        }

        /// <summary>ブロックが 0 個でも適用できる（空ワールドの特例の前提）。</summary>
        [Test]
        public void AlignWorld_EmptyWorld_Applies()
        {
            var world = CreateWorld(Vector3.zero, 0f);

            Assert.IsTrue(GridYaw.AlignWorld(world, Vector3.right, out YawAlignOutcome outcome, out _));
            Assert.AreEqual(YawAlignOutcome.Applied, outcome);
            Assert.AreEqual(0, world.BlockCount);
        }

        /// <summary>正規化した yaw（<c>(-180, 180]</c>）を書く。</summary>
        [Test]
        public void AlignWorld_WritesNormalizedYaw()
        {
            var world = CreateWorld(Vector3.zero, 0f);

            Assert.IsTrue(GridYaw.AlignWorld(world, Vector3.right, out _, out float yaw));

            Assert.AreEqual(90f, yaw, 1e-4f);
            Assert.AreEqual(90f, world.Frame.YawDegrees, 1e-4f);
            Assert.LessOrEqual(Mathf.Abs(world.Frame.YawDegrees), 180f);
        }

        /// <summary>
        /// <b>既に同じ向きなら書かない</b>（<c>AlreadyAligned</c>。dirty にしない。D36 / I54）。
        /// </summary>
        [Test]
        public void AlignWorld_AlreadyAligned_ReturnsFalse()
        {
            // yaw 45 のワールドに、45° 方向から押す。
            var world = CreateWorld(new Vector3(1f, 0f, 1f), 45f);
            Vector3 forward = Quaternion.Euler(0f, 45f, 0f) * Vector3.forward;

            Assert.IsFalse(GridYaw.AlignWorld(world, forward, out YawAlignOutcome outcome, out float yaw));

            Assert.AreEqual(YawAlignOutcome.AlreadyAligned, outcome);
            Assert.AreEqual(45f, yaw, 1e-4f, "現在値を返す");
            Assert.AreEqual(45f, world.Frame.YawDegrees, 0f, "1 ビットも書かない");
        }

        /// <summary>
        /// <b>許容値の内側（45.05°）でも上書きしない</b>（0.1° 以内は「同じ向き」。D36 / I54）。
        /// </summary>
        [Test]
        public void AlignWorld_WithinEpsilon_DoesNotWrite()
        {
            var world = CreateWorld(Vector3.zero, 45f);
            Vector3 forward = Quaternion.Euler(0f, 45.05f, 0f) * Vector3.forward;

            Assert.IsFalse(GridYaw.AlignWorld(world, forward, out YawAlignOutcome outcome, out _));

            Assert.AreEqual(YawAlignOutcome.AlreadyAligned, outcome);
            Assert.AreEqual(45f, world.Frame.YawDegrees, 0f, "0.05° では書かない");
        }

        /// <summary>許容値の外側（45.5°）なら書く。</summary>
        [Test]
        public void AlignWorld_OutsideEpsilon_Writes()
        {
            var world = CreateWorld(Vector3.zero, 45f);
            Vector3 forward = Quaternion.Euler(0f, 45.5f, 0f) * Vector3.forward;

            Assert.IsTrue(GridYaw.AlignWorld(world, forward, out YawAlignOutcome outcome, out _));

            Assert.AreEqual(YawAlignOutcome.Applied, outcome);
            Assert.AreEqual(45.5f, world.Frame.YawDegrees, 1e-3f);
        }

        /// <summary>
        /// <b>真上・真下を向いて押しても yaw が変わらない</b>（<c>DegenerateForward</c>。D34 / I53）。
        /// </summary>
        [Test]
        public void AlignWorld_Degenerate_KeepsCurrentYaw()
        {
            var world = CreateWorld(new Vector3(2f, 0.1f, 3f), 45f);

            Assert.IsFalse(GridYaw.AlignWorld(world, Vector3.up, out YawAlignOutcome outcome, out float yaw));

            Assert.AreEqual(YawAlignOutcome.DegenerateForward, outcome);
            Assert.AreEqual(45f, yaw, 0f);
            Assert.AreEqual(45f, world.Frame.YawDegrees, 0f, "触らない");
            Assert.AreEqual(new Vector3(2f, 0.1f, 3f), world.Frame.Origin, "原点も触らない");

            Assert.IsFalse(GridYaw.AlignWorld(world, Vector3.down, out YawAlignOutcome down, out _));
            Assert.AreEqual(YawAlignOutcome.DegenerateForward, down);
            Assert.AreEqual(45f, world.Frame.YawDegrees, 0f);
        }

        /// <summary><c>null</c> でも例外を投げない。</summary>
        [Test]
        public void AlignWorld_NullWorld_DoesNotThrow()
        {
            Assert.DoesNotThrow(() =>
            {
                Assert.IsFalse(GridYaw.AlignWorld(null, Vector3.forward, out YawAlignOutcome outcome, out _));
                Assert.AreEqual(YawAlignOutcome.NoWorld, outcome);
            });
        }

        // ------------------------------------------------------------------
        // GridRebase との整合（D37 / I56）
        // ------------------------------------------------------------------

        /// <summary>
        /// <b>軸合わせの後でも原点再設定が通る</b>（<c>RebaseCell</c> の yaw 前提が保たれる）。
        /// </summary>
        /// <remarks>
        /// <see cref="GridRebase.RebaseCell"/> は yaw の変化を拒否する（不変条件 I56）。
        /// 軸合わせは yaw だけを変え、原点再設定は yaw を変えないので、<b>順序に依存しない</b>。
        /// </remarks>
        [Test]
        public void AlignWorld_AfterAlignment_RebaseStillWorks()
        {
            var world = CreateWorld(new Vector3(1f, 0f, 2f), 0f);
            world.Blocks.Add(new BlockData(Int3.Zero, new Int3(1, 1, 1), BlockColorId.Green, 100));

            Assert.IsTrue(GridYaw.AlignWorld(world, Vector3.right, out _, out _));

            float yawAfterAlign = world.Frame.YawDegrees;

            Assert.DoesNotThrow(() =>
                GridRebase.RebaseWorld(world, new Vector3(2.5f, 0f, 3.5f)));

            Assert.AreEqual(yawAfterAlign, world.Frame.YawDegrees, 0f, "原点再設定は yaw を変えない");
        }

        /// <summary>
        /// <b>軸合わせ → 原点再設定 → 軸合わせ が 3 連続で成功する</b>（D37 / I56）。
        /// </summary>
        [Test]
        public void AlignWorld_ThenRebase_ThenAlign_AllSucceed()
        {
            var world = CreateWorld(Vector3.zero, 0f);
            world.Blocks.Add(new BlockData(new Int3(1, 0, 0), new Int3(1, 1, 1), BlockColorId.Green, 100));

            Assert.IsTrue(GridYaw.AlignWorld(world, Vector3.right, out _, out _));
            Assert.AreEqual(90f, world.Frame.YawDegrees, 1e-4f);

            Assert.DoesNotThrow(() => GridRebase.RebaseWorld(world, new Vector3(0.5f, 0f, 0.5f)));
            Assert.AreEqual(90f, world.Frame.YawDegrees, 0f, "原点再設定は yaw を保つ");

            Assert.IsTrue(GridYaw.AlignWorld(world, Vector3.forward, out YawAlignOutcome outcome, out _));
            Assert.AreEqual(YawAlignOutcome.Applied, outcome);
            Assert.AreEqual(0f, world.Frame.YawDegrees, 1e-4f);
        }

        /// <summary>
        /// <b><see cref="GridRebase.RebaseCell"/> は yaw の変化を拒否したまま</b>（不変条件 I56）。
        /// </summary>
        /// <remarks>
        /// 軸合わせは <see cref="GridRebase"/> を通さない<b>別の操作</b>。
        /// ここを緩めると、原点再設定の一様性（設計 02 §5.4）が回転と混ざって壊れる。
        /// </remarks>
        [Test]
        public void RebaseCell_StillRejectsYawChanges()
        {
            var oldFrame = new GridFrame { Origin = Vector3.zero, YawDegrees = 0f };
            var newFrame = new GridFrame { Origin = Vector3.zero, YawDegrees = 90f };

            Assert.Throws<System.ArgumentException>(
                () => GridRebase.RebaseCell(Int3.Zero, oldFrame, newFrame));
        }
    }
}
