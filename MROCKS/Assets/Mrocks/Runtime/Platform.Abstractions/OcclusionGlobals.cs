namespace Mrocks.Platform
{
    /// <summary>
    /// 遮蔽シェーダが読むグローバル値の名前。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>SDK のグローバルキーワード（<c>SOFT_OCCLUSION</c> / <c>HARD_OCCLUSION</c>）には頼らない。</b>
    /// <c>EnvironmentDepthManager</c> はキーワードを前処理テクスチャの生成より先に立てるため、
    /// 初回フレームで「遮蔽値 0 → <c>output *= 0</c> → 完全に不可視」になる（実機の不具合の原因）。
    /// </para>
    /// <para>
    /// 代わりに MROCKS のシェーダ（<c>MROCKS/BlockOccluded</c> / <c>MROCKS/BlockOutline</c>）は
    /// <see cref="OcclusionEnabledProperty"/> が 1 のときだけ遮蔽を適用し、0 なら素通しする。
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
