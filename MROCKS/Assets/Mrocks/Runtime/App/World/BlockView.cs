namespace Mrocks.App.World
{
    using UnityEngine;

    /// <summary>
    /// 配置済みブロック 1 個の見た目。<see cref="BlockViewPool"/> が貸し出すメッシュ付き GameObject に付く。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>論理サイズを持たない。</b>寸法は <see cref="Transform.localScale"/> で表現する（設計 02 §2.3:
    /// 1m Cube プレハブ × <c>size * 0.5</c>）。位置・回転・スケールは <see cref="WorldRenderer"/> が
    /// <see cref="WorldRenderPlanner"/> の結果から設定する。
    /// </para>
    /// <para>
    /// <see cref="SourceIndex"/> は <see cref="Mrocks.Core.Model.WorldData.Blocks"/> の添字。
    /// 削除（ユーザー承認済み）で「どのブロックを消すか」を特定するために持つ。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class BlockView : MonoBehaviour
    {
        [SerializeField, Tooltip("描画に使う MeshRenderer。未設定なら自分から取得する")]
        private MeshRenderer _renderer;

        /// <summary>描画に使う <see cref="MeshRenderer"/>。未設定なら <c>GetComponent</c> で解決する。</summary>
        public MeshRenderer Renderer
        {
            get
            {
                if (_renderer == null) _renderer = GetComponent<MeshRenderer>();
                return _renderer;
            }
        }

        /// <summary>
        /// <see cref="Mrocks.Core.Model.WorldData.Blocks"/> の添字。未使用なら -1。
        /// </summary>
        public int SourceIndex { get; set; } = -1;

        /// <summary>
        /// 見た目を差し替える。マテリアルとプロパティブロックの決定は
        /// <see cref="BlockViewPool.Apply"/> に集約してある（プールが素材を知っている）。
        /// </summary>
        public void SetAppearance(Material material, MaterialPropertyBlock properties)
        {
            var renderer = Renderer;
            if (renderer == null) return;

            renderer.sharedMaterial = material;
            renderer.SetPropertyBlock(properties);
        }
    }
}
