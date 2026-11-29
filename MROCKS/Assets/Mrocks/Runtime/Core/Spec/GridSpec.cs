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
        /// グリッド表示の範囲（原点基準）。X/Z は ±10.0m = ±40 ステップ（0.25m 刻み）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// 「ステップ」は <see cref="DisplayLineStepMeters"/> の個数。旧名はセル基準（0.5m）の
        /// 個数と紛らわしかったので改名した（旧名の識別子は残さない）。
        /// </para>
        /// <para>
        /// <b>±5.0m（20 ステップ）から ±10.0m（40 ステップ）へ広げた</b>（2026-11-30・
        /// <c>findings.md</c> §23）。実機ログでユーザーが原点から 65m 離れた地点を指して配置しており、
        /// ±5m では操作位置からグリッドが遥か遠方になって「狭い」と感じていた。
        /// </para>
        /// <para>
        /// <b>範囲はここ 1 か所だけで定義する。</b>線の本数は <c>GridLineSpec</c> が
        /// この定数から算出する（リテラルを散らさない）。
        /// </para>
        /// </remarks>
        public const int DisplayHalfStepsX = 40;   // ±10.0m
        public const int DisplayHalfStepsZ = 40;   // ±10.0m

        /// <summary>
        /// 高さ方向の表示範囲（0..6 セル = 0..3.0m）。
        /// </summary>
        /// <remarks>
        /// <b>現在未使用。</b>縦面を廃止してグリッドは床のみになったため、この値を使う描画は無い。
        /// 高さ方向の目安（壁など）を将来戻すときのために残してある。
        /// </remarks>
        public const int DisplayCellsY = 6;        // 0..3.0m（線は 7 本）

        /// <summary>
        /// 板ポリゴンで線を描くときの<b>補助線</b>の幅（m）。2.5mm。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>2026-11-30 から板ポリゴンが既定。</b><see cref="MeshTopology.Lines"/> は
        /// 1px 固定で、±10m まで広げると 0.25m 間隔が遠方で潰れてモアレになる
        /// （<c>findings.md</c> §23）。幅を持つ板なら距離に依らず一定の見え方になる。
        /// </para>
        /// <para>
        /// <b>補助線（0.25m の位置のうち 0.5m の倍数でない線）は細く</b>、
        /// <see cref="DisplayMajorLineWidthMeters"/> の主線と太さで区別する。
        /// </para>
        /// </remarks>
        public const float DisplayLineWidthMeters = 0.0025f;

        /// <summary>
        /// 主線（<see cref="CellSizeMeters"/> = 0.5m の倍数の位置）の板の幅（m）。6mm。
        /// </summary>
        /// <remarks>
        /// 補助線（2.5mm）の 2.4 倍。「ブロックを置ける単位は 0.5m だ」と一目で読めるようにする。
        /// <b>実機で見て調整する前提の値</b>なので、ここ 1 か所だけに置く。
        /// </remarks>
        public const float DisplayMajorLineWidthMeters = 0.006f;

        /// <summary>
        /// 板ポリゴンを床から浮かせる高さ（m）。1mm。
        /// </summary>
        /// <remarks>
        /// 床（<c>Y = 0</c>）と同じ平面に板を置くと Z ファイティングでちらつく。
        /// 1mm は 0.25m 刻みの 1/250 なので、見た目の位置ずれとしては認識できない。
        /// </remarks>
        public const float DisplayLineLiftMeters = 0.001f;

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
