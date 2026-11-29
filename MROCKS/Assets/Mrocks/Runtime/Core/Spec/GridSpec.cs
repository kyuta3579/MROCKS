namespace Mrocks.Core.Spec
{
    /// <summary>グリッドの寸法と表示範囲。設計 02 §1.1。</summary>
    public static class GridSpec
    {
        public const float CellSizeMeters = BlockSpec.CellSizeMeters;

        /// <summary>グリッド表示の範囲（原点セル基準）。X/Z は ±10 セル、Y は 0..6 セル。</summary>
        public const int DisplayHalfCellsX = 10;   // ±5.0m
        public const int DisplayHalfCellsZ = 10;   // ±5.0m
        public const int DisplayCellsY = 6;        // 0..3.0m（線は 7 本）

        /// <summary>永続化フォーマットのセルサイズ。仕様変更の検出に使う。</summary>
        public const int CellSizeMillimeters = 500;

        /// <summary>
        /// セル境界ちょうどの値を救う許容値（セル単位）。<c>GridSnapper</c> と <c>GridRebase</c> が共有する。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>設計からの逸脱（意図的）:</b> 設計 02 §2.2 / §5.2 は <c>floor(v / 0.5)</c> と
        /// <c>floor(v / 0.5 + 0.5)</c> を素朴に書くが、<c>Quaternion.Euler</c> を通した座標は
        /// 「ちょうどグリッド線上 / ちょうど半セル」の点が <c>-6.6e-08</c> のような負の極小値になる。
        /// そのまま <c>Mathf.FloorToInt</c> へ渡すと 1 セル手前へ落ちる。
        /// </para>
        /// <para>
        /// 1e-4 セル = 0.05mm。Depth API の分解能（mm〜cm オーダー）より 2 桁以上小さく、
        /// 「0.05mm 手前の値を次のセルに入れる」ことによる実害はない。
        /// <c>Mathf.Round</c> は使わない（banker's rounding で非対称になるため）。
        /// </para>
        /// <para>
        /// この定数は<b>ここ 1 か所だけ</b>で定義する。各計算クラスはこれを参照すること
        /// （別々に持つと片方だけ更新されて <c>GridSnapper</c> と <c>GridRebase</c> の境界がずれる）。
        /// </para>
        /// </remarks>
        public const float SnapEpsilonCells = 1e-4f;
    }
}
