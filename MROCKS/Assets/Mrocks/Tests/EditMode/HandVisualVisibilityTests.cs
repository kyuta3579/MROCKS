namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using Oculus.Interaction;
    using Mrocks.App.Visuals;

    /// <summary>
    /// CG の手（3D ポリゴン）の非表示（<c>findings.md</c> §24・ユーザー要望 2026-11-30）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>対象の二重性がテストの主眼。</b><see cref="HandVisual"/> が実際に面倒を見る
    /// <see cref="SkinnedMeshRenderer"/> は、<c>ISDK_OPENXR_HAND</c> の有無で
    /// <c>_skinnedMeshRenderer</c> / <c>_openXRSkinnedMeshRenderer</c> に切り替わる。
    /// どちらがコンパイルされるかはプラットフォーム依存なので、
    /// <b>「両方が同じ状態へ揃う」</b>ことをここで固定する。
    /// </para>
    /// <para>
    /// <b>シーンの <see cref="HandVisual"/> を触らない。</b><see cref="HandVisualVisibility"/> は
    /// <c>FindObjectsByType</c> でシーン全体を拾うため、テストで実シーンを汚すと他テストへ波及する。
    /// <see cref="Object.DestroyImmediate(Object)"/> で作った検証用の階層だけを片付ける。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Visuals")]
    public sealed class HandVisualVisibilityTests
    {
        private GameObject _root;
        private GameObject _leftHandObject;
        private GameObject _rightHandObject;
        private HandVisual _leftHand;
        private HandVisual _rightHand;
        private SkinnedMeshRenderer _leftOculusRenderer;
        private SkinnedMeshRenderer _leftOpenXRRenderer;
        private SkinnedMeshRenderer _rightOculusRenderer;
        private SkinnedMeshRenderer _rightOpenXRRenderer;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("HandVisualVisibilityTest");

            _leftHandObject = CreateHand("Left", out _leftHand, out _leftOculusRenderer, out _leftOpenXRRenderer);
            _rightHandObject = CreateHand("Right", out _rightHand, out _rightOculusRenderer, out _rightOpenXRRenderer);
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null)
            {
                Object.DestroyImmediate(_root);
            }

            if (_leftHandObject != null)
            {
                Object.DestroyImmediate(_leftHandObject);
            }

            if (_rightHandObject != null)
            {
                Object.DestroyImmediate(_rightHandObject);
            }
        }

        /// <summary>
        /// 検証用の手。<b>実物と同じく 2 系統</b>（OculusHand 系 / OpenXR 系）のレンダラを持たせる。
        /// </summary>
        private static GameObject CreateHand(
            string side,
            out HandVisual handVisual,
            out SkinnedMeshRenderer oculusRenderer,
            out SkinnedMeshRenderer openXRRenderer)
        {
            var hand = new GameObject("Hand" + side);
            handVisual = hand.AddComponent<HandVisual>();

            var oculusRoot = new GameObject("OculusHand_" + side);
            oculusRoot.transform.SetParent(hand.transform, false);
            var oculusNode = new GameObject("handMeshNode_" + side);
            oculusNode.transform.SetParent(oculusRoot.transform, false);
            oculusRenderer = oculusNode.AddComponent<SkinnedMeshRenderer>();
            oculusRenderer.enabled = true;

            var openXRRoot = new GameObject("OpenXR" + side + "Hand");
            openXRRoot.transform.SetParent(hand.transform, false);
            var openXRNode = new GameObject(side + "Hand");
            openXRNode.transform.SetParent(openXRRoot.transform, false);
            openXRRenderer = openXRNode.AddComponent<SkinnedMeshRenderer>();
            openXRRenderer.enabled = true;

            // private フィールドへ実物と同じ経路（リフレクション）で入れる。
            SetPrivateField(handVisual, HandVisualVisibility.PrimaryRendererFieldName, oculusRenderer);
            SetPrivateField(handVisual, HandVisualVisibility.OpenXRRendererFieldName, openXRRenderer);

            return hand;
        }

        private static void SetPrivateField(object target, string name, object value)
        {
            System.Reflection.FieldInfo field = target.GetType().GetField(
                name,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(field, name + " が HandVisual に存在する（SDK 側のシグネチャ変更を検知する）");
            field.SetValue(target, value);
        }

        private static object GetPrivateField(object target, string name)
        {
            System.Reflection.FieldInfo field = target.GetType().GetField(
                name,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(field, name + " が HandVisual に存在する");
            return field.GetValue(target);
        }

        private HandVisualVisibility CreateSut(bool hide)
        {
            var go = new GameObject("HandVisualVisibility");
            go.transform.SetParent(_root.transform, false);
            var sut = go.AddComponent<HandVisualVisibility>();
            sut.SetLeftHandForTest(_leftHand);
            sut.SetRightHandForTest(_rightHand);
            sut.SetVisualsHidden(hide);
            return sut;
        }

        // ------------------------------------------------------------------
        // 既定値
        // ------------------------------------------------------------------

        /// <summary>既定は<b>非表示</b>。ユーザー要望が「非表示にする設定」なので既定で消えている。</summary>
        [Test]
        public void Default_HidesVisuals()
        {
            var go = new GameObject("Default");
            go.transform.SetParent(_root.transform, false);
            var sut = go.AddComponent<HandVisualVisibility>();

            Assert.IsTrue(sut.IsHideHandVisualsForTest, "_hideHandVisuals の既定は true");
            Assert.IsTrue(sut.AreVisualsHidden, "既定で隠す");
        }

        /// <summary>既定値は<b>シーンで保存された値</b>でもある（<c>SerializeField</c> の初期値）。</summary>
        [Test]
        public void HideHandVisualsField_DefaultsToTrue()
        {
            var go = new GameObject("FieldDefault");
            go.transform.SetParent(_root.transform, false);
            var sut = go.AddComponent<HandVisualVisibility>();

            object value = GetPrivateField(sut, "_hideHandVisuals");
            Assert.IsTrue((bool)value, "_hideHandVisuals は true で初期化される");
        }

        // ------------------------------------------------------------------
        // 切り替え
        // ------------------------------------------------------------------

        /// <summary>隠すと <see cref="HandVisual.ForceOffVisibility"/> が立ち、両系統のレンダラが落ちる。</summary>
        [Test]
        public void SetVisualsHidden_True_SetsForceOffAndDisablesBothRenderers()
        {
            var sut = CreateSut(hide: false);

            sut.SetVisualsHidden(true);

            Assert.IsTrue(sut.AreVisualsHidden);
            Assert.IsTrue(_leftHand.ForceOffVisibility, "左手 ForceOffVisibility");
            Assert.IsTrue(_rightHand.ForceOffVisibility, "右手 ForceOffVisibility");
            Assert.IsFalse(_leftOculusRenderer.enabled, "左手（Oculus 系）");
            Assert.IsFalse(_leftOpenXRRenderer.enabled, "左手（OpenXR 系）");
            Assert.IsFalse(_rightOculusRenderer.enabled, "右手（Oculus 系）");
            Assert.IsFalse(_rightOpenXRRenderer.enabled, "右手（OpenXR 系）");
        }

        /// <summary>戻すと <see cref="HandVisual.ForceOffVisibility"/> が下り、両系統のレンダラが元へ戻る。</summary>
        [Test]
        public void SetVisualsHidden_False_RestoresBothRenderers()
        {
            var sut = CreateSut(hide: true);

            sut.SetVisualsHidden(false);

            Assert.IsFalse(sut.AreVisualsHidden);
            Assert.IsFalse(_leftHand.ForceOffVisibility, "左手 ForceOffVisibility");
            Assert.IsFalse(_rightHand.ForceOffVisibility, "右手 ForceOffVisibility");
            Assert.IsTrue(_leftOculusRenderer.enabled, "左手（Oculus 系）");
            Assert.IsTrue(_leftOpenXRRenderer.enabled, "左手（OpenXR 系）");
            Assert.IsTrue(_rightOculusRenderer.enabled, "右手（Oculus 系）");
            Assert.IsTrue(_rightOpenXRRenderer.enabled, "右手（OpenXR 系）");
        }

        /// <summary>何度往復しても同じ結果になる（片道だけ効く実装を弾く）。</summary>
        [Test]
        public void SetVisualsHidden_RepeatedCallsAreIdempotent()
        {
            var sut = CreateSut(hide: true);

            sut.SetVisualsHidden(true);
            sut.SetVisualsHidden(true);
            Assert.IsFalse(_leftOculusRenderer.enabled, "2 回隠しても隠れたまま");
            Assert.IsFalse(_leftOpenXRRenderer.enabled, "2 回隠しても隠れたまま");

            sut.SetVisualsHidden(false);
            sut.SetVisualsHidden(false);
            Assert.IsTrue(_leftOculusRenderer.enabled, "2 回戻しても戻ったまま");
            Assert.IsTrue(_leftOpenXRRenderer.enabled, "2 回戻しても戻ったまま");

            sut.SetVisualsHidden(true);
            Assert.IsFalse(_leftOculusRenderer.enabled, "再び隠せる");
        }

        // ------------------------------------------------------------------
        // 左右
        // ------------------------------------------------------------------

        /// <summary>左右<b>両方</b>が対象になる（片手だけ消える実装を弾く）。</summary>
        [Test]
        public void BothHands_AreTargeted()
        {
            var sut = CreateSut(hide: false);

            sut.SetVisualsHidden(true);
            Assert.IsTrue(_leftHand.ForceOffVisibility, "左手が対象");
            Assert.IsTrue(_rightHand.ForceOffVisibility, "右手が対象");

            sut.SetVisualsHidden(false);
            Assert.IsFalse(_leftHand.ForceOffVisibility, "左手が戻る");
            Assert.IsFalse(_rightHand.ForceOffVisibility, "右手が戻る");
        }

        // ------------------------------------------------------------------
        // 参照が無いとき
        // ------------------------------------------------------------------

        /// <summary>
        /// <see cref="HandVisual"/> が 1 つも無くても例外を投げない。
        /// シーン配線漏れでアプリが止まらないことが要件。
        /// </summary>
        [Test]
        public void NoHandVisuals_DoesNotThrow()
        {
            _leftHandObject.SetActive(false);
            _rightHandObject.SetActive(false);
            Object.DestroyImmediate(_leftHandObject);
            Object.DestroyImmediate(_rightHandObject);
            _leftHandObject = null;
            _rightHandObject = null;

            var go = new GameObject("NoHands");
            go.transform.SetParent(_root.transform, false);

            HandVisualVisibility sut = null;
            Assert.DoesNotThrow(() => sut = go.AddComponent<HandVisualVisibility>(),
                "HandVisual が無いシーンでも Awake が通る");
            Assert.IsNotNull(sut);
            Assert.DoesNotThrow(() => sut.SetVisualsHidden(true), "隠しても投げない");
            Assert.DoesNotThrow(() => sut.SetVisualsHidden(false), "戻しても投げない");
        }

        /// <summary>参照が <c>null</c> のまま <see cref="HandVisualVisibility"/> を付けても落ちない。</summary>
        [Test]
        public void NullReferences_DoNotThrow()
        {
            var go = new GameObject("NullRefs");
            go.transform.SetParent(_root.transform, false);

            HandVisualVisibility sut = null;
            Assert.DoesNotThrow(() => sut = go.AddComponent<HandVisualVisibility>());
            Assert.IsNotNull(sut);
            Assert.DoesNotThrow(() => sut.SetVisualsHidden(true));
        }

        /// <summary>
        /// 片方だけ配線されていても、もう片方をシーンから拾う
        /// （<c>FindObjectsByType</c> のフォールバック）。
        /// </summary>
        [Test]
        public void OnlyLeftWired_StillTargetsRight()
        {
            var go = new GameObject("OnlyLeft");
            go.transform.SetParent(_root.transform, false);
            var sut = go.AddComponent<HandVisualVisibility>();
            sut.SetLeftHandForTest(_leftHand);

            sut.SetVisualsHidden(true);

            Assert.IsTrue(_leftHand.ForceOffVisibility, "配線した左手");
            Assert.IsTrue(_rightHand.ForceOffVisibility, "自動解決した右手");
        }
    }
}
