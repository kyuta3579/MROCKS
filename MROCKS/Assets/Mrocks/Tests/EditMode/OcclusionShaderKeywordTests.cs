namespace Mrocks.Tests.EditMode
{
    using System.IO;
    using NUnit.Framework;
    using UnityEngine;
    using Mrocks.App.World;

    /// <summary>
    /// 遮蔽シェーダが <b>SDK のキーワードに従う</b>ことをソース走査で固定する。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜソース走査か。</b>「シェーダが自前で <c>#define HARD_OCCLUSION</c> しているか」は
    /// コンパイル後の <see cref="Shader"/> からは観測できない（<c>ShaderUtil</c> の内部情報を
    /// 使うことになり、Unity のバージョンで壊れる）。テキストとして読む方が確実で、
    /// 壊れたときのメッセージも具体的にできる。
    /// </para>
    /// <para>
    /// <b>何を守るか:</b>SDK 側を <c>SoftOcclusion</c> に戻したときに、シェーダが
    /// <c>#define HARD_OCCLUSION</c> で HARD 経路を強制していると、
    /// <b>キーワード（SOFT）と実際の計算（HARD）が食い違う</b>。
    /// 前回の実装はその状態だった（<c>findings.md</c> §20 → §21 で誤りと判明）。
    /// 現在は <c>multi_compile</c> で両方のバリアントを持ち、SDK が立てたキーワードに従う。
    /// </para>
    /// </remarks>
    [TestFixture]
    [Category("World")]
    public sealed class OcclusionShaderKeywordTests
    {
        private const string ShaderDirectory = "Assets/Mrocks/Resources";

        /// <summary>遮蔽を受ける 2 本のシェーダ。</summary>
        private static readonly string[] OccludedShaders =
        {
            "MrocksBlockOccluded.shader",
            "MrocksBlockOutline.shader"
        };

        /// <summary>
        /// 遮蔽シェーダが <c>#define HARD_OCCLUSION</c> / <c>#define SOFT_OCCLUSION</c> を
        /// <b>自分で定義していない</b>こと。
        /// </summary>
        [Test]
        public void OccludedShaders_DoNotSelfDefineOcclusionKeywords()
        {
            foreach (string file in OccludedShaders)
            {
                string source = ReadShaderWithoutComments(file);

                StringAssert.DoesNotMatch(@"#\s*define\s+HARD_OCCLUSION", source,
                    $"{file}: HARD_OCCLUSION を自前で define しないこと" +
                    "（SDK のキーワードと食い違う）。");
                StringAssert.DoesNotMatch(@"#\s*define\s+SOFT_OCCLUSION", source,
                    $"{file}: SOFT_OCCLUSION を自前で define しないこと（SDK が管理する）。");
            }
        }

        /// <summary>
        /// 遮蔽シェーダが <c>HARD_OCCLUSION</c> と <c>SOFT_OCCLUSION</c> の
        /// <b>両方のバリアントをコンパイルする</b>こと。
        /// </summary>
        /// <remarks>
        /// 片方しか無いと、SDK がもう片方のキーワードを立てたときに
        /// 「キーワードは立っているがシェーダにバリアントが無い」状態になる。
        /// </remarks>
        [Test]
        public void OccludedShaders_CompileBothOcclusionVariants()
        {
            foreach (string file in OccludedShaders)
            {
                string source = ReadShaderWithoutComments(file);

                StringAssert.Contains("multi_compile", source, $"{file}: multi_compile が必要");
                StringAssert.Contains("HARD_OCCLUSION", source, $"{file}: HARD_OCCLUSION のバリアントが無い");
                StringAssert.Contains("SOFT_OCCLUSION", source, $"{file}: SOFT_OCCLUSION のバリアントが無い");
            }
        }

        /// <summary>
        /// 遮蔽シェーダが安全弁 <c>_OcclusionEnabled</c> を<b>実行時分岐</b>で見ていること。
        /// </summary>
        /// <remarks>
        /// SDK のマクロ（<c>META_DEPTH_OCCLUDE_OUTPUT_PREMULTIPLY</c>）はキーワードが立っていれば
        /// 無条件に <c>output *= occlusionValue</c> する。深度が未準備の瞬間に
        /// 遮蔽値 0 を返すと<b>ブロックが完全に消える</b>。0 のときはマクロを呼ばない、が安全弁。
        /// </remarks>
        [Test]
        public void OccludedShaders_GuardMacroWithOcclusionEnabled()
        {
            foreach (string file in OccludedShaders)
            {
                string source = ReadShaderWithoutComments(file);

                StringAssert.Contains("_OcclusionEnabled > 0.5", source,
                    $"{file}: _OcclusionEnabled で遮蔽マクロを分岐すること" +
                    "（深度未準備でブロックが消えないように）");

                StringAssert.Contains("META_DEPTH_OCCLUDE_OUTPUT_PREMULTIPLY", source,
                    $"{file}: SDK の遮蔽マクロを使うこと");
            }
        }

        /// <summary>シェーダのソースを読む（存在しなければ失敗）。</summary>
        private static string ReadShader(string fileName)
        {
            string path = Path.Combine(ShaderDirectory, fileName);

            Assert.IsTrue(File.Exists(path), $"{path} がありません（パスを間違えていませんか）");
            return File.ReadAllText(path);
        }

        /// <summary>
        /// コメントを除いたソース。<b>説明文に <c>#define</c> と書いてもテストが誤検知しない</b>ため。
        /// </summary>
        /// <remarks>
        /// HLSL のブロックコメント（<c>/* */</c>）と行コメント（<c>//</c>）を落とすだけの素朴な実装。
        /// 文字列リテラルは扱わない（シェーダのコメントに <c>"</c> を書かない前提）。
        /// </remarks>
        private static string ReadShaderWithoutComments(string fileName)
        {
            string source = ReadShader(fileName);

            // 行コメントを落とす（ブロックコメントより先に処理しないと // の中の /* を拾う）。
            var builder = new System.Text.StringBuilder(source.Length);
            int i = 0;
            while (i < source.Length)
            {
                if (source[i] == '/' && i + 1 < source.Length && source[i + 1] == '/')
                {
                    while (i < source.Length && source[i] != '\n') i++;
                    continue;
                }

                if (source[i] == '/' && i + 1 < source.Length && source[i + 1] == '*')
                {
                    i += 2;
                    while (i + 1 < source.Length && !(source[i] == '*' && source[i + 1] == '/')) i++;
                    i += 2;
                    continue;
                }

                builder.Append(source[i]);
                i++;
            }

            return builder.ToString();
        }

        /// <summary>
        /// 遮蔽シェーダが <see cref="BlockMaterials"/> の定数と一致すること
        /// （シェーダ名を変えたときにテストが気付くように）。
        /// </summary>
        [Test]
        public void ShaderNames_MatchBlockMaterialsConstants()
        {
            Assert.IsNotNull(Shader.Find(BlockMaterials.LitShaderName), BlockMaterials.LitShaderName);
            Assert.IsNotNull(Shader.Find(BlockMaterials.UnlitShaderName), BlockMaterials.UnlitShaderName);
        }
    }
}
