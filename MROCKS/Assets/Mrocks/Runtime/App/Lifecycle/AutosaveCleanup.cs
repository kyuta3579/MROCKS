namespace Mrocks.App.Lifecycle
{
    using Mrocks.Core.Storage;

    /// <summary>
    /// 「保存せずに終了」が確定したワールドの復旧用オートセーブを消す（1 か所だけ）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ必要か（レビュー指摘 FIX-D）:</b>オートセーブを消さずに変更を破棄すると、
    /// 起動メニューへ戻った直後に <c>AppRoot.PromptRestoreAutosaveIfAny</c> が
    /// <b>いま破棄した変更</b>を「復元しますか？」と提示する。ユーザーは捨てたつもりなのに戻ってくる。
    /// </para>
    /// <para>
    /// <b>消すのは渡された 1 つのワールド ID のオートセーブだけ。</b>ディレクトリごと消したり、
    /// 「最新の 1 件」を推測で消したりしない。他のワールドで作業中の内容を巻き添えにすると、
    /// それはそれで「無言で失われる」不具合になる。
    /// </para>
    /// <para>
    /// <b><c>WorldRepository</c> を触るので <c>MROCKS.App</c> の純ロジック側に置く。</b>
    /// <c>AppRoot</c>（<c>MonoBehaviour</c>）から切り離しておくと、EditMode で
    /// 「対象 1 件だけ消える / 他のワールドは残る」をファイルシステム相手に固定できる。
    /// </para>
    /// </remarks>
    public static class AutosaveCleanup
    {
        /// <summary>
        /// <paramref name="worldId"/> のオートセーブを削除する。無ければ成功扱い。
        /// </summary>
        /// <param name="worldId">破棄したワールドの ID。空なら何もしない。</param>
        /// <param name="repository">保存先。null なら何もしない。</param>
        /// <param name="error">失敗理由。成功・対象なしなら空。</param>
        /// <returns>削除できた（または対象が無かった）ら <c>true</c>。</returns>
        public static bool TryDeleteForWorld(
            string worldId, WorldRepository repository, out string error)
        {
            error = string.Empty;

            // 破棄対象が特定できないなら触らない（推測で消さない）。
            if (string.IsNullOrEmpty(worldId)) return true;
            if (repository == null) return true;

            return repository.DeleteAutosave(worldId, out error);
        }
    }
}
