namespace Mrocks.App.UI
{
    using Mrocks.Core.Session;

    /// <summary>
    /// <see cref="ConfirmResponsePlanner"/> の決定を <see cref="AppStateMachine"/> へ適用する（1 か所だけ）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b><c>AppRoot</c> が持っていた switch をここへ出した理由:</b>EditMode で
    /// 「ResetOrigin の実行 → <c>ApproveResetOrigin</c> が呼ばれる」を固定するには、
    /// <c>MonoBehaviour</c>（<c>AppRoot</c>）を丸ごと動かさずに同じ switch を叩ける必要がある。
    /// ただしテスト用の別実装を書いたら意味が無い（本番と違うコードをテストすることになる）ので、
    /// <b>本番とテストが同じこのメソッドを通る</b>。
    /// </para>
    /// <para>
    /// <b>保存の実行（<c>WorldRepository.Save</c>）はここでやらない。</b>副作用のうち
    /// 状態機械の外にあるもの（ファイル書き込み・トースト）は <c>AppRoot</c> の責務。
    /// ここは「状態機械への操作」だけを行う。
    /// </para>
    /// </remarks>
    public static class ConfirmDecisionApplier
    {
        /// <summary>
        /// 押されたボタンを状態機械へ適用し、何をしたかを返す。
        /// </summary>
        /// <param name="machine">対象の状態機械。</param>
        /// <param name="reason">表示中の確認理由。</param>
        /// <param name="button">押されたボタン。</param>
        /// <returns>適用した決定。<see cref="ConfirmDecisionKind.SaveAndContinue"/> のときだけ
        /// 呼び出し側が保存を実行する（状態機械は <c>Saving</c> になっている）。</returns>
        public static ConfirmDecisionKind Apply(
            AppStateMachine machine, ConfirmReason reason, ConfirmButton button)
        {
            if (machine == null) return ConfirmDecisionKind.None;

            ConfirmDecisionKind kind = ConfirmResponsePlanner.Resolve(reason, button);

            switch (kind)
            {
                case ConfirmDecisionKind.SaveAndContinue:
                    machine.ResolveConfirm(save: true, discard: false);
                    break;

                case ConfirmDecisionKind.DiscardAndContinue:
                    machine.ResolveConfirm(save: false, discard: true);
                    break;

                case ConfirmDecisionKind.ApproveResetOrigin:
                    machine.ApproveResetOrigin();
                    break;

                case ConfirmDecisionKind.ApproveRestoreAutosave:
                    machine.ApproveRestoreAutosave();
                    break;

                case ConfirmDecisionKind.DeclineRestoreAutosave:
                    machine.DeclineRestoreAutosave();
                    break;

                case ConfirmDecisionKind.Cancel:
                    machine.CancelConfirm();
                    break;

                case ConfirmDecisionKind.None:
                default:
                    // 不正な組み合わせでダイアログを開いたままにすると固まるので、必ず閉じる。
                    UnityEngine.Debug.LogWarning(
                        $"[MROCKS] 確認ダイアログの組み合わせが不正です: reason={reason} button={button}。" +
                        "キャンセルとして閉じます。");
                    machine.CancelConfirm();
                    break;
            }

            return kind;
        }
    }
}
