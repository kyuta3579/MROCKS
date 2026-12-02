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
    /// <para>
    /// <b>既定ラベルを書かない（レビュー指摘 FIX-A）。</b><see cref="ConfirmDecisionKind"/> を
    /// 増やしたら CS8509 でコンパイルが止まる。以前は既定ラベルがあり、新しい決定が
    /// 黙って「キャンセル扱い」に落ちていた（B-1 と同種の無言の握り潰し）。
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

            Execute(machine, kind, reason, button);

            return kind;
        }

        /// <summary>決定を状態機械へ適用する。<b>網羅していないと CS8509 でコンパイルが止まる。</b></summary>
        private static bool Execute(
            AppStateMachine machine, ConfirmDecisionKind kind, ConfirmReason reason, ConfirmButton button)
        {
            return kind switch
            {
                ConfirmDecisionKind.SaveAndContinue => Resolve(machine, save: true, discard: false),
                ConfirmDecisionKind.DiscardAndContinue => Resolve(machine, save: false, discard: true),
                ConfirmDecisionKind.ApproveResetOrigin => ApproveResetOrigin(machine),
                ConfirmDecisionKind.ApproveAlignYaw => ApproveAlignYaw(machine),
                ConfirmDecisionKind.ApproveRestoreAutosave => ApproveRestoreAutosave(machine),
                ConfirmDecisionKind.DeclineRestoreAutosave => DeclineRestoreAutosave(machine),
                ConfirmDecisionKind.Cancel => Cancel(machine),
                ConfirmDecisionKind.None => RejectInvalid(machine, reason, button)
            };
        }

        private static bool Resolve(AppStateMachine machine, bool save, bool discard)
        {
            machine.ResolveConfirm(save, discard);
            return true;
        }

        private static bool ApproveResetOrigin(AppStateMachine machine)
        {
            machine.ApproveResetOrigin();
            return true;
        }

        private static bool ApproveAlignYaw(AppStateMachine machine)
        {
            machine.ApproveAlignYaw();
            return true;
        }

        private static bool ApproveRestoreAutosave(AppStateMachine machine)
        {
            machine.ApproveRestoreAutosave();
            return true;
        }

        private static bool DeclineRestoreAutosave(AppStateMachine machine)
        {
            machine.DeclineRestoreAutosave();
            return true;
        }

        private static bool Cancel(AppStateMachine machine)
        {
            machine.CancelConfirm();
            return true;
        }

        /// <summary>
        /// 対応表が <see cref="ConfirmDecisionKind.None"/> を返した（不正な組み合わせ）。
        /// 通知せずに閉じると固まるので、警告を出して必ず閉じる。
        /// </summary>
        private static bool RejectInvalid(
            AppStateMachine machine, ConfirmReason reason, ConfirmButton button)
        {
            UnityEngine.Debug.LogWarning(
                $"[MROCKS] 確認ダイアログの組み合わせが不正です: reason={reason} button={button}。" +
                "キャンセルとして閉じます。");

            machine.CancelConfirm();
            return false;
        }
    }
}
