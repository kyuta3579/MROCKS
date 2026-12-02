namespace Mrocks.App.Bootstrap
{
    using UnityEngine;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;

    /// <summary>
    /// 原点再設定が承認された後の処理順（ブロックの再配置 → 再描画 → 床の取り直し）を 1 か所に持つ。
    /// 設計 02 §5 / 設計 03 §1.6.4 の契機 ②。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ <c>AppRoot</c> から切り出すか（レビュー指摘 N-2）:</b><c>AppRoot</c> は
    /// <see cref="MonoBehaviour"/> なので EditMode では <c>Awake</c> が走らず、組み立てられない。
    /// 「ブロックを動かした<b>後</b>に床を取り直す」という<b>順序</b>こそが今回の修正の本体であり、
    /// 順序を <c>AppRoot</c> の中に置いたままだと EditMode で固定できない
    /// （<c>ConfirmDecisionApplier</c> / <c>AutosaveCleanup</c> と同じ流儀で外へ出す）。
    /// 本番とテストが<b>同じこのメソッド</b>を通る。
    /// </para>
    /// <para>
    /// <b>床の取り直しを再配置より後に置く理由:</b>原点再設定は「ブロックのセル座標を再量子化する」
    /// 処理で、床の取り直しは「足下が変わったので、どの床アンカーを使うか選び直す」処理。
    /// 先に床を配信すると、<b>まだ動いていないブロック</b>と<b>新しい原点で評価した床</b>が
    /// 一瞬だけ食い違う（グリッドと配置可否は床の配信を契機に作り直される）。
    /// </para>
    /// <para>
    /// <b>例外を投げない。</b><paramref name="world"/> が <c>null</c> なら何もせず
    /// <see cref="Int3.Zero"/> を返す（I34 と同じ「壊れた入力でアプリを止めない」方針）。
    /// 呼び出し側の <c>AppRoot.RefreshFloor</c> 自身も例外を握り潰す。
    /// </para>
    /// </remarks>
    public static class OriginResetApplier
    {
        /// <summary>
        /// 原点を <paramref name="headPosition"/> へ再設定し、再描画と床の取り直しを順に行う。
        /// </summary>
        /// <param name="world">対象ワールド。<c>null</c> なら何もしない。</param>
        /// <param name="headPosition">新しい原点（頭の XZ を床へ落とした点）。</param>
        /// <param name="afterRebase">
        /// 再配置が終わった直後に呼ぶ（dirty の再計算・<see cref="Mrocks.App.World.WorldRenderer"/> の再描画・
        /// トースト）。<b>適用したセル差分</b>を受け取る（呼び出し側がトーストに出せるように）。
        /// </param>
        /// <param name="refreshFloor">
        /// 床を取り直す（<c>AppRoot.RefreshFloor</c>）。<b>再配置より後</b>に呼ばれる。
        /// </param>
        /// <returns>全ブロックに適用したセル差分（<see cref="GridRebase.RebaseWorld"/> の戻り値）。</returns>
        public static Int3 Apply(
            WorldData world,
            Vector3 headPosition,
            System.Action<Int3> afterRebase = null,
            System.Action refreshFloor = null)
        {
            if (world == null) return Int3.Zero;

            // 1) ブロックを現実空間に固定したまま、新原点でのセル座標へ再量子化する（設計 02 §5）。
            Int3 delta = GridRebase.RebaseWorld(world, headPosition);

            // 2) 動いた後の内容で dirty を再計算し、描画を作り直す。
            afterRebase?.Invoke(delta);

            // 3) 足下が変わったので床を取り直す（設計 03 §1.6.4 の契機 ②）。必ず 1) 2) の後。
            refreshFloor?.Invoke();

            return delta;
        }
    }
}
