namespace Mrocks.Tests.PlayMode
{
    using System.Collections;
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.TestTools;
    using Mrocks.App.World;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using Mrocks.Platform;

    /// <summary>
    /// 「配置したブロックが見えない」不具合（実機 2026-11-29）の回帰テスト。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>原因 1（本命・実機のみ）:</b>SDK の <c>EnvironmentDepth/OcclusionLit</c> は
    /// <c>SOFT_OCCLUSION</c> キーワードが立っていて前処理テクスチャが未生成の間、
    /// 遮蔽値 0 を返して <c>output *= 0</c> する（= 完全に不可視）。
    /// Simulator は <c>IsSupported == false</c> でキーワードが立たないので再現しない。
    /// 対策として自前シェーダ <c>MROCKS/BlockOccluded</c> に置き換え、
    /// グローバル float <c>_OcclusionEnabled</c> で ON/OFF する。
    /// </para>
    /// <para>
    /// <b>原因 2:</b><see cref="MaterialPropertyBlock"/> は SRP Batcher 有効時に
    /// <c>UnityPerMaterial</c> プロパティの上書きが無効になる。色はマテリアルに持たせる。
    /// そのため <b>配置されたブロックの <see cref="MeshRenderer.sharedMaterial"/> が
    /// 非 null で、期待するシェーダと色を持つこと</b>を固定する。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("Smoke")]
    public sealed class BlockRenderPlayModeTests
    {
        private GameObject _root;
        private WorldRenderer _renderer;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("BlockRenderTestRoot");
            _renderer = _root.AddComponent<WorldRenderer>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.DestroyImmediate(_root);
        }

        private static WorldData SingleBlockWorld(BlockColorId color, int alphaPercent)
        {
            var world = new WorldData { Frame = GridFrame.Default };
            world.Blocks.Add(new BlockData(new Int3(0, 0, 2), new Int3(2, 1, 2), color, alphaPercent));
            return world;
        }

        /// <summary>
        /// 配置したブロックの <see cref="MeshRenderer"/> にマテリアルが付き、
        /// 新しいシェーダ（<c>MROCKS/BlockOccluded</c>）と指定色を持つこと。
        /// </summary>
        [UnityTest]
        public IEnumerator PlacedBlock_HasMaterialWithNewShaderAndColor()
        {
            yield return null;

            WorldData world = SingleBlockWorld(BlockColorId.Red, 100);
            _renderer.Render(world);

            var blocks = GameObject.Find("/BlockRenderTestRoot/Blocks");
            Assert.That(blocks, Is.Not.Null, "Blocks ルートが作られていません。");
            Assert.That(blocks.transform.childCount, Is.EqualTo(1));

            var renderer = blocks.transform.GetChild(0).GetComponent<MeshRenderer>();
            Assert.That(renderer, Is.Not.Null);
            Assert.That(renderer.sharedMaterial, Is.Not.Null, "マテリアルが null です（描画されません）");
            Assert.That(renderer.sharedMaterial.shader, Is.Not.Null);
            Assert.That(renderer.sharedMaterial.shader.name, Is.EqualTo(BlockMaterials.LitShaderName),
                "SDK の OcclusionLit に戻すと実機で不可視になります。");

            // 色はマテリアルが持つ（PropertyBlock は SRP Batcher で無効）。
            Color expected = BlockAppearanceResolver.Resolve(BlockColorId.Red, 100).Color;
            Color actual = renderer.sharedMaterial.GetColor(BlockViewPool.LitColorProperty);
            Assert.That(actual.r, Is.EqualTo(expected.r).Within(1e-3f));
            Assert.That(actual.g, Is.EqualTo(expected.g).Within(1e-3f));
            Assert.That(actual.a, Is.EqualTo(1f).Within(1e-3f));

            yield return null;
        }

        /// <summary>透明度 0% のブロックは輪郭シェーダで描かれる（不可視ではない）。</summary>
        [UnityTest]
        public IEnumerator ZeroAlphaBlock_HasOutlineMaterial()
        {
            yield return null;

            _renderer.Render(SingleBlockWorld(BlockColorId.Black, 0));

            var renderer = GameObject.Find("/BlockRenderTestRoot/Blocks")
                .transform.GetChild(0).GetComponent<MeshRenderer>();

            Assert.That(renderer.sharedMaterial, Is.Not.Null);
            Assert.That(renderer.sharedMaterial.shader.name, Is.EqualTo(BlockMaterials.UnlitShaderName));
            Assert.That(renderer.sharedMaterial.GetColor(BlockViewPool.UnlitColorProperty).a,
                Is.EqualTo(BlockAppearanceResolver.OutlineAlpha).Within(1e-3f));

            yield return null;
        }

        /// <summary>
        /// シーンの <see cref="Meta.XR.EnvironmentDepth.EnvironmentDepthManager.OcclusionShadersMode"/>
        /// が <c>None</c> であること。
        /// </summary>
        /// <remarks>
        /// <b>SDK のグローバルキーワードに頼らないため（ユーザー決定 2026-11-29）。</b>
        /// <c>SoftOcclusion</c> にすると <c>SOFT_OCCLUSION</c> キーワードが立ち、
        /// SDK の遮蔽シェーダは前処理テクスチャ未生成の間 <c>output *= 0</c> する（実機で不可視）。
        /// MROCKS のシェーダは自前の <c>_OcclusionEnabled</c> で制御するので、
        /// SDK 側は深度テクスチャの供給だけに使う（<c>None</c> でも供給される）。
        /// </remarks>
        [UnityTest]
        public IEnumerator EnvironmentDepthManager_OcclusionShadersMode_IsNone()
        {
            yield return null;

            var managers = Object.FindObjectsByType<Meta.XR.EnvironmentDepth.EnvironmentDepthManager>(
                FindObjectsInactive.Include);

            Assert.That(managers, Is.Not.Empty);

            foreach (var manager in managers)
            {
                Assert.That(manager.OcclusionShadersMode,
                    Is.EqualTo(Meta.XR.EnvironmentDepth.OcclusionShadersMode.None),
                    $"{manager.name}: OcclusionShadersMode は None にすること" +
                    "（SDK のグローバルキーワードに頼らない）。");
            }
        }

        /// <summary>
        /// <b>Simulator（深度なし）では遮蔽が無効（<c>_OcclusionEnabled == 0</c>）。</b>
        /// 1 のままだと実機以外では遮蔽テクスチャが無く、不可視になる恐れがある。
        /// </summary>
        /// <remarks>
        /// Quest 実機では <c>EnvironmentDepthOcclusionProvider</c> が深度受信後に 1 にする。
        /// ここでは環境非依存の「Simulator / Editor での既定」を固定する。
        /// </remarks>
        [UnityTest]
        public IEnumerator OcclusionEnabled_IsZero_WhenDepthUnavailable()
        {
            yield return null;

            bool supported = Meta.XR.EnvironmentDepth.EnvironmentDepthManager.IsSupported;
            float value = Shader.GetGlobalFloat(OcclusionGlobals.OcclusionEnabledProperty);

            if (!supported)
            {
                Assert.That(value, Is.EqualTo(0f),
                    "深度が無い環境では _OcclusionEnabled を 0 にすること（ブロックを不可視にしない）。");
            }
            else
            {
                Assert.That(value == 0f || value == 1f, Is.True, "0 か 1 のどちらか");
            }

            yield return null;
        }

        /// <summary>
        /// 深度が無いシーンでは、シェーダが遮蔽マクロを適用しないこと（<c>_OcclusionEnabled == 0</c>）。
        /// </summary>
        /// <remarks>
        /// 実際の遮蔽の見え方は Quest 3 実機でのみ確認できる（Simulator は depth 非供給・設計 W5）。
        /// ここでは「遮蔽フラグが 0 なら素通し」という契約だけを固定する。
        /// </remarks>
        [UnityTest]
        public IEnumerator OcclusionProvider_KeepsOcclusionDisabled_WithoutDepth()
        {
            yield return null;

            var provider = Object.FindAnyObjectByType<
                Mrocks.Platform.Quest.Occlusion.EnvironmentDepthOcclusionProvider>();

            if (provider == null)
            {
                Assert.Ignore("シーンに EnvironmentDepthOcclusionProvider がありません。");
            }

            if (Meta.XR.EnvironmentDepth.EnvironmentDepthManager.IsSupported)
            {
                Assert.Ignore("深度が供給される環境では Simulator 用の契約を検証できない。");
            }

            Assert.That(provider.OcclusionEnabledValue, Is.EqualTo(0f));

            yield return null;
        }
    }
}
