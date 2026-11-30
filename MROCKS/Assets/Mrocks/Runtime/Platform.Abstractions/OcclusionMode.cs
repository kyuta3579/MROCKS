namespace Mrocks.Platform
{
    /// <summary>
    /// 現実の物体による遮蔽の強さ。設計 01 §5.2。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 値は <c>Meta.XR.EnvironmentDepth.OcclusionShadersMode</c> と 1 対 1 で対応する
    /// （<c>None = 0</c> / <c>HardOcclusion = 1</c> / <c>SoftOcclusion = 2</c>）。
    /// <b>ただし int へキャストして SDK に渡してはならない。</b>列挙順が変わると壊れるため、
    /// 変換はプラットフォーム実装側で明示的に行う。
    /// </para>
    /// <para>
    /// この enum は「どの方式で遮蔽するか」ではなく「どの強さで遮蔽するか」だけを表す。
    /// CG の手メッシュによる遮蔽という選択肢は意図的に持たない（<c>wants.md</c> の禁止事項）。
    /// </para>
    /// </remarks>
    public enum OcclusionMode
    {
        /// <summary>遮蔽しない（深度テクスチャを要求しない）。</summary>
        Off = 0,

        /// <summary>柔らかい遮蔽。Quest の既定（シーンの <c>_occlusionShadersMode: 2</c>）。</summary>
        Soft = 1,

        /// <summary>硬い遮蔽。輪郭がくっきりするが、深度の解像度がそのまま出る。</summary>
        Hard = 2
    }
}
