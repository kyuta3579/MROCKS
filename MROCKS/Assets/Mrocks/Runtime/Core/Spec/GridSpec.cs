namespace Mrocks.Core.Spec
{
    /// <summary>グリッドの寸法と表示範囲。設計 02 §1.1。</summary>
    public static class GridSpec
    {
        /// <summary>
        /// ブロックを置ける最小単位（m）。<b>配置・スナップ・保存はすべてこの刻み</b>。
        /// </summary>
        /// <remarks>
        /// <see cref="DisplayLineStepMeters"/> とは<b>別物</b>。あちらは「目安の線」の間隔で、
        /// こちらは「ブロックの置き場所」の刻み。混同すると 0.25m のブロックを作ってしまう。
        /// </remarks>
        public const float CellSizeMeters = BlockSpec.CellSizeMeters;

        /// <summary>
        /// グリッド<b>線</b>の間隔（m）。<see cref="CellSizeMeters"/> の半分（0.25m）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// 0.5m 刻みだけだと足下 30cm に線が 1 本も入らず「グリッドが小さい」と感じるため、
        /// 目安の線だけ細かくする（ユーザー決定 2026-11-29）。<b>配置単位は変えない。</b>
        /// </para>
        /// <para>
        /// 0.5m の線を 0.25m の線より明るく描き分けると配置単位が読みやすいが、
        /// MVP では 1 色・1 太さで描く（設計 04 T7）。
        /// </para>
        /// </remarks>
        public const float DisplayLineStepMeters = 0.25f;

        /// <summary>
        /// グリッド表示の範囲（原点基準）。X/Z は ±5.0m = ±20 ステップ（0.25m 刻み）。
        /// </summary>
        /// <remarks>
        /// 「ステップ」は <see cref="DisplayLineStepMeters"/> の個数。旧名はセル基準（0.5m）の
        /// 個数と紛らわしかったので改名した（旧名の識別子は残さない）。
        /// </remarks>
        public const int DisplayHalfStepsX = 20;   // ±5.0m
        public const int DisplayHalfStepsZ = 20;   // ±5.0m

        /// <summary>
        /// 高さ方向の表示範囲（0..6 セル = 0..3.0m）。
        /// </summary>
        /// <remarks>
        /// <b>現在未使用。</b>縦面を廃止してグリッドは床のみになったため、この値を使う描画は無い。
        /// 高さ方向の目安（壁など）を将来戻すときのために残してある。
        /// </remarks>
        public const int DisplayCellsY = 6;        // 0..3.0m（線は 7 本）

        /// <summary>
        /// 板ポリゴンで線を描くときの幅（m）。<c>GridMeshBuilder</c> の代替経路だけが使う
        /// （既定は <c>MeshTopology.Lines</c> の 1px 線）。
        /// </summary>
        public const float DisplayLineWidthMeters = 0.005f;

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
