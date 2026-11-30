namespace Mrocks.Core.Storage
{
    /// <summary>
    /// スキーマのバージョン移行。設計 02 §3.7。
    /// </summary>
    /// <remarks>
    /// MVP は v1 のみ対応。将来 v2（ブロックに <c>id</c>）、v3（回転）を足すときはここへ段階的に追加する。
    /// </remarks>
    public static class WorldMigration
    {
        /// <summary>
        /// 破損・非対応は <c>null</c>。移行結果を返す。
        /// </summary>
        /// <param name="file">読み込んだ DTO。</param>
        /// <param name="reason">失敗理由（成功時は空文字）。</param>
        /// <param name="skippedBlocks">値が仕様外でスキップしたブロック数。</param>
        public static Model.WorldData Migrate(WorldFileModel file, out string reason, out int skippedBlocks)
        {
            skippedBlocks = 0;

            if (file == null)
            {
                reason = "file is null";
                return null;
            }

            // 将来のバージョンは「破損」ではなく「非対応」。ここに来る前に呼び出し元が弾く想定だが、
            // 防御的に同じ扱い（null + reason）にしておく。
            if (file.schemaVersion > WorldFileModel.CurrentSchemaVersion)
            {
                reason = $"schemaVersion {file.schemaVersion} is newer than supported {WorldFileModel.CurrentSchemaVersion}";
                return null;
            }

            switch (file.schemaVersion)
            {
                case 1:
                    reason = string.Empty;
                    return WorldFileMapper.ToWorld(file, out skippedBlocks);

                default:
                    // v0 以下は移行手段が無い（MVP）。
                    reason = $"schemaVersion {file.schemaVersion} is not migratable";
                    return null;
            }
        }
    }
}
