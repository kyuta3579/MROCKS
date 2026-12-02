namespace Mrocks.Core.Model
{
    using System;

    /// <summary>
    /// 1 個の直方体。
    /// 位置は「最小コーナーのセル座標」、サイズは「セル数」で持つ（設計 02 §5 参照）。
    /// </summary>
    [Serializable]
    public sealed class BlockData
    {
        /// <summary>
        /// 最小コーナーのセル座標。床面に接する面が基準（設計 02 §2.1）。
        /// Y = 0 が「そのワールドの原点の床」。
        /// </summary>
        /// <remarks>
        /// <b>負の Y は「原点より下」を意味する</b>（設計 02 §5.6 例 7）。
        /// 階段を上った場所で原点を再設定すると、1 階に置いたブロックの <c>Cell.Y</c> は
        /// 負になる（<c>delta.Y &lt; 0</c>）。ブロックは現実に固定されたままなので、
        /// 新しい原点より下＝負が正しい。「床より下に置かせない」制約は
        /// <c>GridSnapper.SnapMinCell</c> の <c>clampToFloor</c> が担う（入力の制約）。
        /// </remarks>
        public Int3 Cell = Int3.Zero;

        /// <summary>各軸のセル数。1..6（0.5m..3.0m）。物理長 = セル数 * 0.5m。</summary>
        public Int3 SizeCells = new Int3(1, 1, 1);

        public BlockColorId Color = BlockColorId.Green;

        /// <summary>透明度 0..100（%）。0 = 完全透明、100 = 不透明。</summary>
        public int AlphaPercent = 100;

        public BlockData() { }

        public BlockData(Int3 cell, Int3 sizeCells, BlockColorId color, int alphaPercent)
        {
            Cell = cell;
            SizeCells = sizeCells;
            Color = color;
            AlphaPercent = alphaPercent;
        }

        /// <summary>
        /// 保存・描画してよい値か。設計 02 §7 の D4・D5・D8 を 1 か所に集約する。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b><c>Cell.Y &gt;= 0</c> は条件に含めない</b>（ユーザー決定 2026-12-01 / 設計 02 §1.4 (d)）。
        /// 「床より下に置けない」は<b>入力の制約</b>であり、<c>GridSnapper</c> の
        /// <c>clampToFloor</c> が守る。データ側で禁じると<b>原点再設定が壊れる</b>
        /// （階段を上ると 1 階のブロックが負になる。設計 02 §5.6 例 7 / H12）。
        /// </para>
        /// <para>
        /// X / Z は元々どの符号も許している（原点より後ろ・左右にも置ける）。
        /// </para>
        /// </remarks>
        public bool IsValid()
            => IsValidAxis(SizeCells.X)
            && IsValidAxis(SizeCells.Y)
            && IsValidAxis(SizeCells.Z)
            && AlphaPercent >= Spec.BlockSpec.MinAlphaPercent
            && AlphaPercent <= Spec.BlockSpec.MaxAlphaPercent
            && Enum.IsDefined(typeof(BlockColorId), Color);

        /// <summary>透明度の 0..1 表現。</summary>
        public float Alpha01 => AlphaPercent / 100f;

        /// <summary>
        /// このブロックが占めるセル集合が、指定セルと完全一致するか（設計 02 §4 の重複判定）。
        /// 最小コーナーとサイズの両方が一致すれば同一ブロック。
        /// </summary>
        public bool HasSameBounds(BlockData other)
            => other != null && Cell.Equals(other.Cell) && SizeCells.Equals(other.SizeCells);

        public BlockData Clone()
            => new BlockData(Cell, SizeCells, Color, AlphaPercent);

        public override string ToString()
            => $"{Color} cell={Cell} size={SizeCells} alpha={AlphaPercent}";

        private static bool IsValidAxis(int cells)
            => cells >= Spec.BlockSpec.MinCellsPerAxis && cells <= Spec.BlockSpec.MaxCellsPerAxis;
    }
}
