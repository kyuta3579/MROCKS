namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.App.UI;

    /// <summary>
    /// パネル配置の計算。設計 03 §3.6、設計 04 §3.3 の <c>StartupPanel_IsInFrontOfCamera</c>。
    /// </summary>
    /// <remarks>
    /// <b>Transform を実際に動かして検証する。</b><see cref="PanelPlacement.PlaceInFront"/> は
    /// 位置と回転を書くだけなので、<see cref="GameObject"/> を 2 つ作れば EditMode で完全に検証できる。
    /// 目の向きを変えて「常に正面・常に同じ距離」を確かめる。
    /// </remarks>
    [TestFixture]
    [Category("UI")]
    public sealed class PanelPlacementTests
    {
        private GameObject _eyeObject;
        private GameObject _panelObject;

        [SetUp]
        public void SetUp()
        {
            _eyeObject = new GameObject("Eye");
            _panelObject = new GameObject("Panel");
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_eyeObject);
            Object.DestroyImmediate(_panelObject);
        }

        private Transform Eye => _eyeObject.transform;
        private Transform Panel => _panelObject.transform;

        // ------------------------------------------------------------------
        // 距離
        // ------------------------------------------------------------------

        [Test]
        public void PlaceInFront_PutsPanel_AtDefaultDistance()
        {
            Eye.position = new Vector3(1f, 1.6f, 2f);
            Eye.rotation = Quaternion.identity;

            PanelPlacement.PlaceInFront(Panel, Eye);

            float horizontal = Vector3.Distance(
                Vector3.ProjectOnPlane(Panel.position, Vector3.up),
                Vector3.ProjectOnPlane(Eye.position, Vector3.up));

            Assert.That(horizontal, Is.EqualTo(PanelPlacement.DefaultDistance).Within(1e-3f));
        }

        [Test]
        public void PlaceInFront_AppliesYOffset()
        {
            Eye.position = new Vector3(0f, 1.6f, 0f);
            Eye.rotation = Quaternion.identity;

            PanelPlacement.PlaceInFront(Panel, Eye, 1.5f, -0.05f);

            Assert.That(Panel.position.y, Is.EqualTo(1.55f).Within(1e-3f));
        }

        [Test]
        public void PlaceInFront_RespectsCustomDistance()
        {
            Eye.position = Vector3.zero;
            Eye.rotation = Quaternion.identity;

            PanelPlacement.PlaceInFront(Panel, Eye, 0.6f, 0f);

            Assert.That(Panel.position.magnitude, Is.EqualTo(0.6f).Within(1e-3f));
        }

        // ------------------------------------------------------------------
        // 向き
        // ------------------------------------------------------------------

        [Test]
        public void PlaceInFront_FacesTheEye()
        {
            Eye.position = new Vector3(0f, 1.6f, 0f);
            Eye.rotation = Quaternion.identity;

            PanelPlacement.PlaceInFront(Panel, Eye);

            // ワールド空間 Canvas の可視面は -Z を向く。したがってパネルの forward は
            // 「ユーザーの奥」を向き、-forward がユーザーを向く（= こちらを向いている）。
            Vector3 toEye = (Eye.position - Panel.position).normalized;
            Assert.That(Vector3.Dot(Panel.forward, toEye), Is.LessThan(-0.99f),
                "パネルの可視面（-forward）がユーザーを向くこと");
        }

        [Test]
        public void PlaceInFront_IsHorizontal_EvenWhenEyeLooksDown()
        {
            Eye.position = new Vector3(0f, 1.6f, 0f);
            Eye.rotation = Quaternion.Euler(60f, 0f, 0f);   // 60° 見下ろす

            PanelPlacement.PlaceInFront(Panel, Eye, 1.5f, 0f);

            // 目線の forward を水平に射影するので、パネルは垂直に立つ。
            Assert.That(Panel.up.y, Is.GreaterThan(0.99f));

            // パネルの可視面（-forward）が水平にユーザーを向く。
            Vector3 toEye = Vector3.ProjectOnPlane(Eye.position - Panel.position, Vector3.up).normalized;
            Vector3 panelFace = Vector3.ProjectOnPlane(-Panel.forward, Vector3.up).normalized;
            Assert.That(Vector3.Dot(panelFace, toEye), Is.GreaterThan(0.99f));
        }

        [Test]
        public void PlaceInFront_IsHorizontal_EvenWhenEyeLooksUp()
        {
            Eye.position = new Vector3(0f, 1.6f, 0f);
            Eye.rotation = Quaternion.Euler(-80f, 0f, 0f);

            PanelPlacement.PlaceInFront(Panel, Eye, 1.5f, 0f);

            Assert.That(Panel.up.y, Is.GreaterThan(0.99f), "真上を向いてもパネルは寝ない");
        }

        // ------------------------------------------------------------------
        // ±30°（設計 04 §3.3 の合格条件）
        // ------------------------------------------------------------------

        [Test]
        public void PlaceInFront_IsWithin30Degrees_ForYawRotation()
        {
            Eye.position = new Vector3(3f, 1.5f, -2f);
            Eye.rotation = Quaternion.Euler(0f, 37f, 0f);

            PanelPlacement.PlaceInFront(Panel, Eye);

            float angle = PanelPlacement.AngleFromView(Panel, Eye);
            Assert.That(angle, Is.LessThan(1f), "正面 0° に置かれる");
        }

        [Test]
        public void HorizontalForward_FallsBackToWorldZ_WhenLookingStraightUp()
        {
            Vector3 forward = PanelPlacement.HorizontalForward(Vector3.up);

            Assert.That(Vector3.Dot(forward, Vector3.forward), Is.EqualTo(1f).Within(1e-3f));
        }

        // ------------------------------------------------------------------
        // 再配置の判断
        // ------------------------------------------------------------------

        [Test]
        public void NeedsReposition_False_RightAfterPlacement()
        {
            Eye.position = new Vector3(0f, 1.6f, 0f);
            Eye.rotation = Quaternion.identity;

            PanelPlacement.PlaceInFront(Panel, Eye);

            Assert.That(PanelPlacement.NeedsReposition(Panel, Eye), Is.False);
        }

        [Test]
        public void NeedsReposition_True_WhenUserTurnsAround()
        {
            Eye.position = new Vector3(0f, 1.6f, 0f);
            Eye.rotation = Quaternion.identity;

            PanelPlacement.PlaceInFront(Panel, Eye);

            // ユーザーが 180° 振り向く（パネルは動かない）。
            Eye.rotation = Quaternion.Euler(0f, 180f, 0f);

            Assert.That(PanelPlacement.NeedsReposition(Panel, Eye), Is.True);
        }

        [Test]
        public void NeedsReposition_UsesConfiguredThreshold()
        {
            Eye.position = Vector3.zero;
            Eye.rotation = Quaternion.identity;

            PanelPlacement.PlaceInFront(Panel, Eye);

            // パネルを横へ 45° ずらす。
            Panel.position = Quaternion.Euler(0f, 45f, 0f) * Panel.position;

            Assert.That(PanelPlacement.NeedsReposition(Panel, Eye, 30f), Is.True);
            Assert.That(PanelPlacement.NeedsReposition(Panel, Eye, 60f), Is.False);
        }

        [Test]
        public void AngleFromView_Is180_WhenPanelIsOnTopOfEye()
        {
            Eye.position = Vector3.zero;
            Panel.position = Vector3.zero;

            Assert.That(PanelPlacement.AngleFromView(Panel, Eye), Is.EqualTo(180f));
        }

        [Test]
        public void PlaceInFront_IgnoresNullArguments()
        {
            Assert.DoesNotThrow(() => PanelPlacement.PlaceInFront(null, Eye));
            Assert.DoesNotThrow(() => PanelPlacement.PlaceInFront(Panel, null));
        }
    }
}
