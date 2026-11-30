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
    /// <see cref="WorldRepository.Load"/> の結果。設計 02 §3.8。
    /// </summary>
    public readonly struct LoadResult
    {
        public LoadStatus Status { get; }

        /// <summary><see cref="LoadStatus.Ok"/> のときのみ非 null。</summary>
        public Model.WorldData World { get; }

        /// <summary>ログ / UI 用のメッセージ。</summary>
        public string Message { get; }

        /// <summary>退避した場合のみ非 null（退避先の絶対パス）。</summary>
        public string QuarantinePath { get; }

        private LoadResult(LoadStatus status, Model.WorldData world, string message, string quarantinePath)
        {
            Status = status;
            World = world;
            Message = message ?? string.Empty;
            QuarantinePath = quarantinePath;
        }

        public bool IsOk => Status == LoadStatus.Ok;

        public static LoadResult Ok(Model.WorldData world, string message = "")
            => new LoadResult(LoadStatus.Ok, world, message, null);

        public static LoadResult NotFound(string message)
            => new LoadResult(LoadStatus.NotFound, null, message, null);

        public static LoadResult Unreadable(string message)
            => new LoadResult(LoadStatus.Unreadable, null, message, null);

        public static LoadResult Corrupt(string message, string quarantinePath)
            => new LoadResult(LoadStatus.Corrupt, null, message, quarantinePath);

        public static LoadResult UnsupportedVersion(string message)
            => new LoadResult(LoadStatus.UnsupportedVersion, null, message, null);

        public static LoadResult TooManyBlocks(string message)
            => new LoadResult(LoadStatus.TooManyBlocks, null, message, null);

        public override string ToString()
            => $"{Status}: {Message}";
    }
}
