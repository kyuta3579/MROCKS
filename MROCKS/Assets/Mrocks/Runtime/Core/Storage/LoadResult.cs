namespace Mrocks.Core.Storage
{
    /// <summary>読込結果の分類。設計 02 §3.8。</summary>
    public enum LoadStatus
    {
        /// <summary>読めた。</summary>
        Ok,

        /// <summary>ファイルが無い。</summary>
        NotFound,

        /// <summary>I/O エラーで読めなかった。</summary>
        Unreadable,

        /// <summary>JSON 不正・構造不正・ブロック不正。<c>corrupt/</c> へ退避済み。</summary>
        Corrupt,

        /// <summary>未知の新しい <c>schemaVersion</c>。データは壊さず退避もしない。</summary>
        UnsupportedVersion,

        /// <summary>ブロック数が上限を超えている。退避しない。</summary>
        TooManyBlocks
    }

    /// <summary>
    /// 読込に失敗した理由。UI の文言選択に使う（設計 05 §3.6）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ文言ではなく理由を持つか:</b><see cref="LoadResult.Message"/> は日本語のログ用文字列で、
    /// UI へそのまま出すと英語に切り替えられない。<c>MROCKS.Core</c> は表示言語を知らない規約なので、
    /// <b>理由だけを Core に置き、訳文は <c>MROCKS.App</c></b>（<c>LoadFailureLabel</c>）で選ぶ。
    /// </para>
    /// <para>
    /// <b><see cref="None"/> は「成功」。失敗ではない。</b>UI 側は <c>None</c> で空文字を出す。
    /// 並びは <see cref="LoadStatus"/> と 1 対 1（<c>Ok</c> 以外は同名）。
    /// </para>
    /// </remarks>
    public enum LoadFailureReason
    {
        /// <summary>失敗していない（<see cref="LoadStatus.Ok"/>）。</summary>
        None = 0,

        /// <summary>ファイルが無い。</summary>
        NotFound,

        /// <summary>I/O エラーで読めなかった。</summary>
        Unreadable,

        /// <summary>JSON 不正・構造不正・ブロック不正。</summary>
        Corrupt,

        /// <summary>未知の新しい <c>schemaVersion</c>。</summary>
        UnsupportedVersion,

        /// <summary>ブロック数が上限を超えている。</summary>
        TooManyBlocks
    }

    /// <summary>
    /// <see cref="WorldRepository.Load"/> の結果。設計 02 §3.8。
    /// </summary>
    public readonly struct LoadResult
    {
        public LoadStatus Status { get; }

        /// <summary><see cref="LoadStatus.Ok"/> のときのみ非 null。</summary>
        public Model.WorldData World { get; }

        /// <summary>ログ / UI 用のメッセージ。<b>UI へはそのまま出さない</b>（設計 05 §3.6）。</summary>
        /// <remarks>
        /// 日本語の説明文で、ログには有用だが<b>翻訳されない</b>。UI の文言は
        /// <see cref="Reason"/> から <c>Mrocks.App.Localization.LoadFailureLabel</c> が選ぶ。
        /// </remarks>
        public string Message { get; }

        /// <summary>読込に失敗した理由。<see cref="LoadStatus.Ok"/> なら <see cref="LoadFailureReason.None"/>。</summary>
        public LoadFailureReason Reason { get; }

        /// <summary>
        /// 不正のためスキップしたブロック数。<b>成功かつ一部スキップしたときだけ 0 より大きい</b>。
        /// </summary>
        /// <remarks>
        /// 「読めたが一部のブロックが壊れていた」を UI で知らせるために持つ
        /// （UI 側の <c>Toast_LoadSkippedBlocks</c> が件数を埋める）。
        /// </remarks>
        public int SkippedBlocks { get; }

        /// <summary>退避した場合のみ非 null（退避先の絶対パス）。</summary>
        public string QuarantinePath { get; }

        private LoadResult(
            LoadStatus status,
            Model.WorldData world,
            string message,
            LoadFailureReason reason,
            int skippedBlocks,
            string quarantinePath)
        {
            Status = status;
            World = world;
            Message = message ?? string.Empty;
            Reason = reason;
            SkippedBlocks = skippedBlocks < 0 ? 0 : skippedBlocks;
            QuarantinePath = quarantinePath;
        }

        public bool IsOk => Status == LoadStatus.Ok;

        /// <summary>読めた。<paramref name="skippedBlocks"/> は不正で読み飛ばした数（既定 0）。</summary>
        public static LoadResult Ok(Model.WorldData world, string message = "", int skippedBlocks = 0)
            => new LoadResult(LoadStatus.Ok, world, message, LoadFailureReason.None, skippedBlocks, null);

        public static LoadResult NotFound(string message)
            => new LoadResult(LoadStatus.NotFound, null, message, LoadFailureReason.NotFound, 0, null);

        public static LoadResult Unreadable(string message)
            => new LoadResult(LoadStatus.Unreadable, null, message, LoadFailureReason.Unreadable, 0, null);

        public static LoadResult Corrupt(string message, string quarantinePath)
            => new LoadResult(LoadStatus.Corrupt, null, message, LoadFailureReason.Corrupt, 0, quarantinePath);

        public static LoadResult UnsupportedVersion(string message)
            => new LoadResult(
                LoadStatus.UnsupportedVersion, null, message, LoadFailureReason.UnsupportedVersion, 0, null);

        public static LoadResult TooManyBlocks(string message)
            => new LoadResult(LoadStatus.TooManyBlocks, null, message, LoadFailureReason.TooManyBlocks, 0, null);

        public override string ToString()
            => $"{Status}: {Message}";
    }
}
