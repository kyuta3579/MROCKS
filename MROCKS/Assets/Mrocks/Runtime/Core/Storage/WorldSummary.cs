namespace Mrocks.Core.Storage
{
    /// <summary>
    /// ワールド一覧の 1 行。設計 02 §3.9。
    /// </summary>
    public readonly struct WorldSummary
    {
        public string Id { get; }
        public string DisplayName { get; }
        public string ModifiedUtc { get; }
        public int BlockCount { get; }

        public WorldSummary(string id, string displayName, string modifiedUtc, int blockCount)
        {
            Id = id ?? string.Empty;
            DisplayName = displayName ?? string.Empty;
            ModifiedUtc = modifiedUtc ?? string.Empty;
            BlockCount = blockCount;
        }

        public override string ToString() => $"{Id} ({DisplayName}) {ModifiedUtc} blocks={BlockCount}";
    }
}
