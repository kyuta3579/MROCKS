namespace Mrocks.App.Localization
{
    using Mrocks.Core.Storage;

    /// <summary>
    /// 読込失敗の理由（<see cref="LoadFailureReason"/>）を UI 文言へ写す対応表。設計 05 §3.6。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ <c>MROCKS.App</c> に置くか:</b><see cref="LoadResult.Message"/> は日本語で、
    /// <c>MROCKS.Core</c> は表示言語を知らない（設計 05 §1.2）。<b>理由だけを Core が持ち、
    /// 訳文は UI 側のここが選ぶ。</b>
    /// </para>
    /// <para>
    /// <b><see cref="Describe"/> は空文字を返すことがある。</b><see cref="LoadFailureReason.None"/>
    /// （= 成功）は「出す文言が無い」なので <see cref="string.Empty"/>。<see cref="UiStrings"/> の
    /// 「空文字を返さない」規約はテーブル引きの話で、ここは<b>呼び出し側の分岐</b>で空を表現する
    /// （<c>PlacementRejectionLabel.Describe(None)</c> と同じ扱い）。
    /// </para>
    /// <para>
    /// <b>既定ラベルを書かない。</b><see cref="LoadFailureReason"/> を増やしたら、
    /// <see cref="IdOf"/> の <c>switch</c> 式が CS8509 でコンパイルを止める。
    /// </para>
    /// </remarks>
    public static class LoadFailureLabel
    {
        /// <summary>
        /// 読込結果のエラー文言。<b><see cref="LoadStatus.Ok"/> なら <see cref="string.Empty"/></b>。
        /// </summary>
        /// <param name="result">リポジトリの読込結果。</param>
        /// <remarks>
        /// <b><see cref="LoadResult.Message"/> は返さない。</b>日本語のログ用文字列なので、
        /// 英語に切り替えても日本語のまま出てしまう。
        /// </remarks>
        public static string Describe(LoadResult result)
        {
            if (result.IsOk) return string.Empty;

            return UiStrings.Get(IdOf(result.Reason));
        }

        /// <summary>
        /// 失敗理由の文字列 ID。
        /// </summary>
        /// <param name="reason">失敗理由。</param>
        /// <remarks>
        /// <b><see cref="LoadFailureReason.None"/> は <see cref="UiStringId.Startup_LoadError_Unreadable"/> へ落とさない</b>
        /// —— <see cref="Describe"/> が <c>None</c> を「成功」として先に弾く。ここへ
        /// <c>None</c> が来るのは呼び出しの誤りなので、最も無害な「読めない」を返して<b>例外にしない</b>
        /// （画面が固まるより、一般論のエラーが出るほうがよい）。
        /// </remarks>
        public static UiStringId IdOf(LoadFailureReason reason)
        {
            return reason switch
            {
                LoadFailureReason.NotFound => UiStringId.Startup_LoadError_NotFound,
                LoadFailureReason.Unreadable => UiStringId.Startup_LoadError_Unreadable,
                LoadFailureReason.Corrupt => UiStringId.Startup_LoadError_Corrupt,
                LoadFailureReason.UnsupportedVersion => UiStringId.Startup_LoadError_UnsupportedVersion,
                LoadFailureReason.TooManyBlocks => UiStringId.Startup_LoadError_TooManyBlocks,

                // 成功（Describe が先に弾くので実経路では通らない）。呼び出しの誤りで
                // 例外を投げると画面が固まるため、一般論の「読めない」に落とす。
                LoadFailureReason.None => UiStringId.Startup_LoadError_Unreadable
            };
        }
    }
}
