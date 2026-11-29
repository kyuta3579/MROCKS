namespace Mrocks.Core.Spec
{
    /// <summary>
    /// wants.md の数値仕様。UI・保存・スナップ計算は必ずここを参照する。
    /// ここ以外に 0.5f や 6 や 9 をハードコードしてはならない。
    /// </summary>
    public static class BlockSpec
    {
        /// <summary>1 セルの辺長（m）。0.5m 刻みの「刻み」そのもの。</summary>
        public const float CellSizeMeters = 0.5f;

        /// <summary>1 辺あたりの最小セル数（0.5m）。</summary>
        public const int MinCellsPerAxis = 1;

        /// <summary>1 辺あたりの最大セル数（3.0m）。</summary>
        public const int MaxCellsPerAxis = 6;

        /// <summary>選べる色の数（Green..Black）。BlockColorId と一致すること。</summary>
        public const int ColorCount = 9;

        /// <summary>透明度の下限・上限（%）。</summary>
        public const int MinAlphaPercent = 0;
        public const int MaxAlphaPercent = 100;

        /// <summary>
        /// 1 ワールドに保存できるブロック数の上限。設計 02 §3.8 / §4 の 20000。
        /// 読込時の構造検証と <c>WorldSession.TryAddBlock</c> の両方で使う。
        /// </summary>
        public const int MaxBlocksPerWorld = 20000;

        /// <summary>セル数を物理長(m)へ。</summary>
        public static float CellsToMeters(int cells) => cells * CellSizeMeters;

        /// <summary>物理長(m)が仕様内か。</summary>
        public static bool IsValidEdgeMeters(float meters)
            => meters >= MinCellsPerAxis * CellSizeMeters
            && meters <= MaxCellsPerAxis * CellSizeMeters;
    }
}
