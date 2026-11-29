namespace Mrocks.App.UI
{
    using Mrocks.Core.Session;

    /// <summary>確認ダイアログで押されたボタン。</summary>
    public enum ConfirmButton
    {
        /// <summary>左（主）ボタン。「保存して終了」「実行」「復元する」。</summary>
        Primary = 0,

        /// <summary>中（副）ボタン。「保存せずに終了」「復元しない」。</summary>
        Secondary = 1,

        /// <summary>右の「キャンセル」。Esc 相当。</summary>
        Cancel = 2
    }

    /// <summary>押されたボタンを状態機械への操作に翻訳した結果。</summary>
    public enum ConfirmDecisionKind
    {
        /// <summary>何もしない（不正な組み合わせ）。</summary>
        None = 0,

        /// <summary><c>ResolveConfirm(save: true, discard: false)</c>。</summary>
        SaveAndContinue = 1,

        /// <summary><c>ResolveConfirm(save: false, discard: true)</c>。</summary>
        DiscardAndContinue = 2,

        /// <summary><c>CancelConfirm()</c>。</summary>
        Cancel = 3,

        /// <summary><c>ApproveResetOrigin()</c>。</summary>
        ApproveResetOrigin = 4,

        /// <summary><c>ApproveRestoreAutosave()</c>。</summary>
        ApproveRestoreAutosave = 5,

        /// <summary><c>DeclineRestoreAutosave()</c>（オートセーブを捨てる）。</summary>
        DeclineRestoreAutosave = 6
    }

    /// <summary>
    /// 「<see cref="ConfirmReason"/> × 押されたボタン」→「状態機械への操作」の対応表（純ロジック）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ切り出すか:</b><see cref="ConfirmDialogView"/> が状態機械の内部事情（どの理由に
    /// どの承認メソッドを使うか）を知ると、<c>ResetOrigin</c> で「実行」を押したときに
    /// 誤って <see cref="AppStateMachine.ResolveConfirm"/> を呼び、ダイアログが開いたまま固まる
    /// 事故が起きる（レビュー B-1 の実障害）。ここに対応表を 1 か所だけ置き、
    /// <c>AppRoot</c> がその結果を実行する。<see cref="ConfirmDialogView"/> は理由とボタン種別を
    /// event で流すだけになる。
    /// </para>
    /// <para>
    /// <b><see cref="ResolveConfirm"/> を使わない理由の一覧:</b>
    /// <list type="bullet">
    /// <item><description><see cref="ConfirmReason.ResetOrigin"/> … 保存 / 破棄の概念が無い。
    /// 使うと状態機械が警告して無視する（＝ボタンが死ぬ）。</description></item>
    /// <item><description><see cref="ConfirmReason.RestoreAutosave"/> … 復元は「保存」ではない。
    /// 「復元しない」は<b>ファイルを消す</b>ので、キャンセル（何もしない）と別物。</description></item>
    /// </list>
    /// </para>
    /// </remarks>
    public static class ConfirmResponsePlanner
    {
        /// <summary>押されたボタンから状態機械への操作を決める。</summary>
        public static ConfirmDecisionKind Resolve(ConfirmReason reason, ConfirmButton button)
        {
            // キャンセルは理由を問わず「何もせず閉じる」。
            if (button == ConfirmButton.Cancel) return ConfirmDecisionKind.Cancel;

            switch (reason)
            {
                case ConfirmReason.ResetOrigin:
                    // 「実行」だけが承認。副ボタンは出ないが、出ても実行しない。
                    return button == ConfirmButton.Primary
                        ? ConfirmDecisionKind.ApproveResetOrigin
                        : ConfirmDecisionKind.None;

                case ConfirmReason.RestoreAutosave:
                    // 「復元する」/「復元しない」。どちらも意思表示なので Cancel にしない。
                    return button == ConfirmButton.Primary
                        ? ConfirmDecisionKind.ApproveRestoreAutosave
                        : ConfirmDecisionKind.DeclineRestoreAutosave;

                case ConfirmReason.QuitApplication:
                case ConfirmReason.LeaveWorldEditing:
                default:
                    return button == ConfirmButton.Primary
                        ? ConfirmDecisionKind.SaveAndContinue
                        : ConfirmDecisionKind.DiscardAndContinue;
            }
        }
    }
}
