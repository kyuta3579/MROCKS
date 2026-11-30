namespace Mrocks.Platform
{
    /// <summary>
    /// 遮蔽シェーダが読むグローバル値の名前。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>意味は「深度テクスチャを受信済みか」。</b>遮蔽の種類（SOFT / HARD）は
    /// SDK の <c>EnvironmentDepthManager.OcclusionShadersMode</c> が管理するグローバルキーワード
    /// （<c>SOFT_OCCLUSION</c> / <c>HARD_OCCLUSION</c>）が決める。<b>二重制御ではない。</b>
    /// </para>
    /// <para>
    /// MROCKS のシェーダ（<c>MROCKS/BlockOccluded</c> / <c>MROCKS/BlockOutline</c>）は
    /// <b>両方が揃ったとき</b>だけ遮蔽を掛ける。これにより
    /// 「キーワードは立っているが前処理テクスチャが未生成」という SDK の初回フレーム
    /// （<c>SetOcclusionShaderKeywords</c> が <c>PreprocessDepthTexture</c> より先に走る）でも
    /// ブロックが消えない。
    /// <b>この値を設定するのはプラットフォーム実装（Quest は
    /// <c>EnvironmentDepthOcclusionProvider</c>）だけ</b>。
    /// </para>
    /// <para>
    /// 定数を <c>Platform.Abstractions</c> に置く理由: シェーダ名・プロパティ名は
    /// 描画側（<c>MROCKS.App</c>）と供給側（<c>MROCKS.Platform.Quest</c>）の両方が知る必要がある。
    /// <c>Platform.Quest</c> から <c>MROCKS.App</c> を参照すると依存が逆流する
    /// （<c>App</c> → <c>Platform.Abstractions</c> が正しい向き）。
    /// </para>
    /// </remarks>
    public static class OcclusionGlobals
    {
        /// <summary>遮蔽の ON/OFF を表すグローバル float。1 = 適用、0 = 素通し。</summary>
        public const string OcclusionEnabledProperty = "_OcclusionEnabled";
    }
}
