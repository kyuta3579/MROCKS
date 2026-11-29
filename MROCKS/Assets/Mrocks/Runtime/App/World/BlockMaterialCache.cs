namespace Mrocks.App.World
{
    using System.Collections.Generic;
    using UnityEngine;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>
    /// 見た目（マテリアル種別 × 色 × 透明度）ごとの <see cref="Material"/> をキャッシュする。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b><see cref="MaterialPropertyBlock"/> を使わない。</b><c>GraphicsSettings.useScriptableRenderPipelineBatching</c>
    /// が <c>true</c>（実測）のとき、<c>MaterialPropertyBlock</c> による
    /// <c>CBUFFER_START(UnityPerMaterial)</c> 内プロパティの上書きは<b>無効</b>になる。
    /// 実際に「全ブロックがマテリアル初期値の白になる」不具合が出た（実機報告 2026-11-29）。
    /// </para>
    /// <para>
    /// <b>遅延生成。</b>キーは最大 9 色 × 101 段階 × 3 種 = 2727 通りあるが、
    /// 実際に使われた組み合わせだけを作る。20000 ブロックを置いても、
    /// 色と透明度の種類数までしか増えない。
    /// </para>
    /// <para>
    /// <b>キーに <c>float</c> を使わない。</b>透明度は <c>int</c>（%）で持つ
    /// （<see cref="BlockAppearance.AlphaPercent"/>）。浮動小数の一致比較は環境でぶれる。
    /// </para>
    /// <para>
    /// 生成したマテリアルは <see cref="HideFlags.HideAndDontSave"/>。
    /// 明示的に <see cref="Dispose"/> するまで破棄されない（シーンに保存されない）。
    /// </para>
    /// </remarks>
    public sealed class BlockMaterialCache
    {
        /// <summary>キャッシュのキー。（種別, 色, 透明度%）。</summary>
        private readonly struct Key : System.IEquatable<Key>
        {
            public Key(BlockSurfaceKind kind, BlockColorId color, int alphaPercent)
            {
                Kind = kind;
                Color = color;
                AlphaPercent = alphaPercent;
            }

            public BlockSurfaceKind Kind { get; }
            public BlockColorId Color { get; }
            public int AlphaPercent { get; }

            public bool Equals(Key other)
                => Kind == other.Kind && Color == other.Color && AlphaPercent == other.AlphaPercent;

            public override bool Equals(object obj) => obj is Key other && Equals(other);

            public override int GetHashCode()
                => ((int)Kind * 397) ^ ((int)Color * 31) ^ AlphaPercent;
        }

        private readonly Dictionary<Key, Material> _materials = new Dictionary<Key, Material>();

        /// <summary>キャッシュ済みのマテリアル数（テスト・診断用）。</summary>
        public int Count => _materials.Count;

        /// <summary>
        /// 見た目に対応するマテリアルを返す。初回だけ生成する。
        /// <b>生成できなければ <c>null</c></b>（例外は投げない）。
        /// </summary>
        /// <param name="appearance">色・透明度・種別。</param>
        /// <remarks>
        /// <para>
        /// 透明度は <see cref="BlockAppearance.AlphaPercent"/> を使う。輪郭系は 0 なので
        /// 「色 × 1 段階」で済む。
        /// </para>
        /// <para>
        /// <b><c>null</c> をキャッシュしない。</b>シェーダが後から解決できるようになった場合
        /// （アセットの再インポート等）に再試行できるようにするため、失敗したキーは記録しない。
        /// 呼び出し側（<see cref="BlockViewPool.ApplyAppearance"/>）は <c>null</c> なら描画をスキップする。
        /// </para>
        /// </remarks>
        public Material Get(BlockAppearance appearance)
        {
            var key = new Key(appearance.Kind, appearance.ColorId, appearance.AlphaPercent);
            if (_materials.TryGetValue(key, out Material cached) && cached != null) return cached;

            Material created = BlockMaterials.CreateFor(appearance);
            if (created == null) return null;

            _materials[key] = created;
            return created;
        }

        /// <summary>生成したマテリアルをすべて破棄する。</summary>
        public void Dispose()
        {
            foreach (var pair in _materials)
            {
                Material material = pair.Value;
                if (material == null) continue;

                if (Application.isPlaying) Object.Destroy(material);
                else Object.DestroyImmediate(material);
            }

            _materials.Clear();
        }
    }
}
