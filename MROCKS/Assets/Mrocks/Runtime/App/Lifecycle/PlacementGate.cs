namespace Mrocks.App.Lifecycle
{
    using Mrocks.Core.Session;

    /// <summary>
    /// 「いまブロックを配置してよいか」の判定（純ロジック）。レビュー N-1 の修正の核。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ純ロジックに切り出すか:</b><see cref="InputFocusGate"/> は
    /// <see cref="UnityEngine.MonoBehaviour"/> で、EditMode ではフォーカスイベントが来ない。
    /// 「ゲートが開いたとき配置も開けてよいか」は状態だけで決まるので、ここへ出せば
    /// EditMode で全組み合わせを固定できる（<c>BlockPlacementPlanner</c> と同じ流儀）。
    /// </para>
    /// <para>
    /// <b>壊れていた挙動:</b><c>SetGateOpen(true)</c> が無条件に
    /// <c>BlockPlacementController.IsEnabled = true</c> にしていた。起動メニューで
    /// Universal Menu を開いて閉じる（フォーカスが往復する）だけで配置が有効になり、
    /// <b>背後でブロックが置けた</b>。<c>AppRoot</c> と同じ「状態機械を見る」ガードを入れる。
    /// </para>
    /// </remarks>
    public static class PlacementGate
    {
        /// <summary>
        /// 配置を有効にしてよいか。<b>ゲートが開いていて、かつ編集モードのときだけ</b>許可する。
        /// </summary>
        /// <param name="state">状態機械の状態。</param>
        /// <param name="isConfirming">確認ダイアログ表示中か。</param>
        /// <param name="isGateOpen">入力フォーカスのゲートが開いているか。</param>
        public static bool ShouldEnablePlacement(AppState state, bool isConfirming, bool isGateOpen)
        {
            if (!isGateOpen) return false;

            // 確認ダイアログ表示中は背面の操作を止める（設計 03 §3.7）。
            if (isConfirming) return false;

            // Saving は編集モードの続き（書込み中）。配置は止める（状態機械が
            // Saving 中のトリガーを想定していない）。
            return state == AppState.WorldEditing;
        }
    }
}
