namespace Mrocks.Core.Model
{
    /// <summary>
    /// 直方体の辺の指定。インデックスではなく物理長で持つ（UI の選択肢と 1:1）。
    /// 設計 02 §1.2。
    /// </summary>
    public enum BlockEdgeMeters
    {
        M05 = 0,   // 0.5m  (1 セル)
        M10 = 1,   // 1.0m  (2 セル)
        M15 = 2,   // 1.5m  (3 セル)
        M20 = 3,   // 2.0m  (4 セル)
        M25 = 4,   // 2.5m  (5 セル)
        M30 = 5    // 3.0m  (6 セル)
    }

    /// <summary>
    /// <see cref="BlockEdgeMeters"/> と「セル数 / メートル」の相互変換。
    /// 0.5m 刻みの 6 段階はここだけが知る。
    /// </summary>
    public static class BlockEdgeMetersExtensions
    {
        /// <summary>
        /// 選べる辺の段階数（6）。<see cref="Spec.BlockSpec"/> から導出し、値を 2 か所に持たない。
        /// </summary>
        public const int Count = Spec.BlockSpec.MaxCellsPerAxis - Spec.BlockSpec.MinCellsPerAxis + 1;

        /// <summary>全段階（UI の並び順）。</summary>
        public static readonly BlockEdgeMeters[] All =
        {
            BlockEdgeMeters.M05,
            BlockEdgeMeters.M10,
            BlockEdgeMeters.M15,
            BlockEdgeMeters.M20,
            BlockEdgeMeters.M25,
            BlockEdgeMeters.M30
        };

        /// <summary>辺のセル数（1..6）。仕様外の値は 0。</summary>
        public static int ToCells(this BlockEdgeMeters edge)
        {
            int i = (int)edge;
            return i >= 0 && i < Count ? i + Spec.BlockSpec.MinCellsPerAxis : 0;
        }

        /// <summary>辺の物理長(m)。仕様外の値は 0。</summary>
        public static float ToMeters(this BlockEdgeMeters edge)
            => Spec.BlockSpec.CellsToMeters(edge.ToCells());

        /// <summary>セル数から辺の指定へ。仕様外は false。</summary>
        public static bool TryFromCells(int cells, out BlockEdgeMeters edge)
        {
            if (cells < Spec.BlockSpec.MinCellsPerAxis || cells > Spec.BlockSpec.MaxCellsPerAxis)
            {
                edge = BlockEdgeMeters.M05;
                return false;
            }

            edge = (BlockEdgeMeters)(cells - Spec.BlockSpec.MinCellsPerAxis);
            return true;
        }
    }
}
