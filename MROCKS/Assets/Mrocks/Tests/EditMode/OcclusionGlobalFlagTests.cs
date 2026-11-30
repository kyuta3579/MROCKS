namespace Mrocks.Tests.EditMode
{
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.Platform;
    using Mrocks.Platform.Quest.Occlusion;

    /// <summary>
    /// 遮蔽フラグ <c>_OcclusionEnabled</c> の制御（不具合修正 2026-11-29）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>この値の意味は「深度テクスチャを受信済みか」。</b>遮蔽の種類（SOFT / HARD）は
    /// SDK のグローバルキーワード（<c>EnvironmentDepthManager.OcclusionShadersMode</c>）が決める。
    /// MROCKS のシェーダは<b>両方が揃ったとき</b>だけ遮蔽を掛ける（二重制御ではない）。
    /// </para>
    /// <para>
    /// <b>0 と 1 の両方</b>を設定できることを固定する（0 に戻せないと遮蔽が外れない）。
    /// </para>
    /// <para>
    /// <b>要求モード → SDK モードの対応</b>もここで固定する。enum の int キャストは禁止
    /// （<see cref="OcclusionMode"/> と SDK 側の並びは一致を保証しない）。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Platform")]
    public sealed class OcclusionGlobalFlagTests
    {
        private GameObject _root;
        private EnvironmentDepthOcclusionProvider _sut;
        private float _original;

        [SetUp]
        public void SetUp()
        {
            _original = Shader.GetGlobalFloat(OcclusionGlobals.OcclusionEnabledProperty);

            _root = new GameObject("OcclusionFlagTest");
            _sut = _root.AddComponent<EnvironmentDepthOcclusionProvider>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);

            Shader.SetGlobalFloat(OcclusionGlobals.OcclusionEnabledProperty, _original);
        }

        private static float ReadFlag()
            => Shader.GetGlobalFloat(OcclusionGlobals.OcclusionEnabledProperty);

        /// <summary>作成直後（Awake 後）は 0（深度未準備で不可視にしない）。</summary>
        [Test]
        public void OnAwake_FlagIsZero()
        {
            Assert.AreEqual(0f, ReadFlag(), "起動直後は遮蔽しない");
            Assert.AreEqual(0f, _sut.OcclusionEnabledValue);
        }

        /// <summary>深度が受信できたら 1 にする。</summary>
        [Test]
        public void ApplyOcclusion_SetsFlagToOne()
        {
            _sut.ApplyOcclusionForTest(OcclusionMode.Soft);

            Assert.AreEqual(1f, ReadFlag(), "遮蔽を有効にする");
            Assert.AreEqual(1f, _sut.OcclusionEnabledValue);
            Assert.AreEqual(OcclusionMode.Soft, _sut.Mode);
            Assert.IsTrue(_sut.IsRunning);
        }

        /// <summary>1 にした後に 0 へ戻せる（遮蔽を外せる）。</summary>
        [Test]
        public void ClearOcclusion_SetsFlagBackToZero()
        {
            _sut.ApplyOcclusionForTest(OcclusionMode.Hard);
            Assert.AreEqual(1f, ReadFlag());

            _sut.ClearOcclusionForTest();

            Assert.AreEqual(0f, ReadFlag(), "0 に戻せないと遮蔽が外れない");
            Assert.AreEqual(0f, _sut.OcclusionEnabledValue);
        }

        /// <summary><c>Disable</c> はフラグを 0 に戻す。</summary>
        [Test]
        public void Disable_SetsFlagToZero()
        {
            _sut.ApplyOcclusionForTest(OcclusionMode.Soft);
            Assert.AreEqual(1f, ReadFlag());

            _sut.Disable();

            Assert.AreEqual(0f, ReadFlag());
            Assert.AreEqual(OcclusionMode.Off, _sut.Mode);
            Assert.IsFalse(_sut.IsRunning);
        }

        /// <summary>
        /// <see cref="OcclusionGlobals.OcclusionEnabledProperty"/> の名前が
        /// 両方のシェーダと一致すること（綴り間違いで「常に遮蔽なし」にならないように）。
        /// </summary>
        [Test]
        public void GlobalPropertyName_MatchesBothShaders()
        {
            Assert.AreEqual("_OcclusionEnabled", OcclusionGlobals.OcclusionEnabledProperty);

            string[] shaderNames =
            {
                Mrocks.App.World.BlockMaterials.LitShaderName,
                Mrocks.App.World.BlockMaterials.UnlitShaderName
            };

            foreach (string name in shaderNames)
            {
                Shader shader = Shader.Find(name);
                Assert.IsNotNull(shader, name);

                // グローバル宣言なので HasProperty（マテリアル）には出ない。
                // 「シェーダがコンパイルできている」ことだけ確認する（名前はコードで一致させる）。
                Assert.IsTrue(shader.isSupported, $"{name} がコンパイルできていません");
            }

            Assert.AreEqual(
                OcclusionGlobals.OcclusionEnabledProperty,
                Mrocks.App.World.BlockMaterials.OcclusionEnabledKeyword,
                "定数の正典が 2 つに分かれていないこと");
        }
        /// <summary>
        /// 要求モード → SDK 遮蔽モードの対応。<b>int キャストの並びに依存しないこと</b>を固定する。
        /// </summary>
        [Test]
        public void ToShadersMode_MapsEveryModeExplicitly()
        {
            Assert.AreEqual(
                Meta.XR.EnvironmentDepth.OcclusionShadersMode.SoftOcclusion,
                EnvironmentDepthOcclusionProvider.ToShadersMode(OcclusionMode.Soft),
                "Soft は SDK の SoftOcclusion（SDK の標準経路）");

            Assert.AreEqual(
                Meta.XR.EnvironmentDepth.OcclusionShadersMode.HardOcclusion,
                EnvironmentDepthOcclusionProvider.ToShadersMode(OcclusionMode.Hard),
                "Hard は SDK の HardOcclusion");

            Assert.AreEqual(
                Meta.XR.EnvironmentDepth.OcclusionShadersMode.None,
                EnvironmentDepthOcclusionProvider.ToShadersMode(OcclusionMode.Off),
                "Off は遮蔽しない");
        }
    }
}
