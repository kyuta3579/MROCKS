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
        DeclineRestoreAutosave = 6,

        /// <summary><c>ApproveAlignYaw()</c>（「Z 軸を正面に」の実行）。</summary>
        ApproveAlignYaw = 7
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
    /// <item><description><see cref="ConfirmReason.AlignYaw"/> … 「Z 軸を正面に」は
    /// <b>ブロックのセル座標を変えない</b>ので保存の概念が無い。使うと B-1 と同じ形で
    /// ダイアログが固まる（不変条件 I57）。</description></item>
    /// </list>
    /// </para>
    /// <para>
    /// <b>既定ラベル（fallback 節）も <c>_ =&gt;</c> も書かない（レビュー指摘 FIX-A）。</b>
    /// 網羅していない <see cref="ConfirmReason"/> があると CS8509 でコンパイルが止まる。
    /// 以前は既定ラベルがあり、理由を増やしてもコンパイルが通って
    /// 「新しい理由の実行」が黙って保存 / 破棄に落ちた。これは B-1 の障害機序そのもの。
    /// </para>
    /// </remarks>
    public static class ConfirmResponsePlanner
    {
        /// <summary>押されたボタンから状態機械への操作を決める。</summary>
        /// <remarks>
        /// <b>キャンセルは理由を問わず「何もせず閉じる」</b>ので先に返す。
        /// 残りは理由 × ボタンの全組み合わせを明示する。
        /// </remarks>
        public static ConfirmDecisionKind Resolve(ConfirmReason reason, ConfirmButton button)
        {
            if (button == ConfirmButton.Cancel) return ConfirmDecisionKind.Cancel;

            // switch 式で全 ConfirmReason を明示する（既定ラベル無し）。
            // CS8509（全値を扱っていない）は MROCKS.App の csc.rsp でエラーへ昇格してあるので、
            // 理由を増やした瞬間にコンパイルが止まる（＝対応表の書き忘れが動き出さない。FIX-A）。
            return reason switch
            {
                // 「実行」だけが承認。副ボタンは出ないが、出ても実行しない。
                ConfirmReason.ResetOrigin =>
                    button == ConfirmButton.Primary
                        ? ConfirmDecisionKind.ApproveResetOrigin
                        : ConfirmDecisionKind.None,

                // 同じく「実行 / キャンセル」の 2 択（設計 02 §2.5.8 / 不変条件 I57）。
                // 保存 / 破棄に落ちてはいけない（データは変わらないので保存の概念が無い）。
                ConfirmReason.AlignYaw =>
                    button == ConfirmButton.Primary
                        ? ConfirmDecisionKind.ApproveAlignYaw
                        : ConfirmDecisionKind.None,

                // 「復元する」/「復元しない」。どちらも意思表示なので Cancel にしない。
                ConfirmReason.RestoreAutosave =>
                    button == ConfirmButton.Primary
                        ? ConfirmDecisionKind.ApproveRestoreAutosave
                        : ConfirmDecisionKind.DeclineRestoreAutosave,

                // 保存 / 破棄に落ちるのはこの 2 つだけ。
                ConfirmReason.QuitApplication => SaveOrDiscard(button),
                ConfirmReason.LeaveWorldEditing => SaveOrDiscard(button)
            };
        }

        /// <summary>「保存して続行 / 保存せずに続行」の 2 択。</summary>
        private static ConfirmDecisionKind SaveOrDiscard(ConfirmButton button)
            => button == ConfirmButton.Primary
                ? ConfirmDecisionKind.SaveAndContinue
                : ConfirmDecisionKind.DiscardAndContinue;
    }
}
