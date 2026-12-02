namespace Mrocks.Core.Storage
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using Mrocks.Core.Model;
    using Mrocks.Platform;
    using UnityEngine;

    /// <summary>
    /// ワールドの JSON 保存 / 読込 / 列挙 / 削除。設計 02 §3.9。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>Application.persistentDataPath</c> は内部参照しない。コンストラクタで受け取ることで
    /// EditMode テストが一時ディレクトリで往復テストできる（設計 02 §3.9 / P14）。
    /// </para>
    /// <para>
    /// ディレクトリ構成（設計 02 §3.1）:
    /// <code>
    /// {persistentDataPath}/MROCKS/worlds/*.json
    /// {persistentDataPath}/MROCKS/autosave/*.autosave.json
    /// {persistentDataPath}/MROCKS/corrupt/*.broken.json
    /// </code>
    /// </para>
    /// </remarks>
    public sealed class WorldRepository
    {
        /// <summary>persistentDataPath 直下に作るアプリ用フォルダ名。</summary>
        public const string RootFolderName = "MROCKS";
        public const string WorldsFolderName = "worlds";
        public const string AutosaveFolderName = "autosave";
        public const string CorruptFolderName = "corrupt";

        private const string WorldFileExtension = ".json";
        private const string AutosaveFileExtension = ".autosave.json";
        private const string BrokenFileExtension = ".broken.json";
        private const string TempFileExtension = ".tmp";
        private const string BackupFileExtension = ".bak";

        /// <summary>
        /// 退避ファイル名のタイムスタンプ書式（<c>yyyyMMddTHHmmssZ</c>）。
        /// <c>T</c> / <c>Z</c> は ISO-8601 のリテラルなのでシングルクォートで囲む（FIX-9）。
        /// 同一書式が 2 か所（<see cref="GetCorruptPath"/> と衝突回避の連番生成）に出るため、定数化して 1 か所に寄せる。
        /// </summary>
        private const string FileNameStampFormat = "yyyyMMdd'T'HHmmss'Z'";

        private readonly IWorldClock _clock;

        public WorldRepository(string persistentDataPath, IWorldClock clock)
        {
            if (string.IsNullOrEmpty(persistentDataPath))
                throw new ArgumentException("persistentDataPath is null or empty", nameof(persistentDataPath));

            _clock = clock ?? SystemWorldClock.Instance;

            RootDirectory = Path.Combine(persistentDataPath, RootFolderName);
            WorldsDirectory = Path.Combine(RootDirectory, WorldsFolderName);
            AutosaveDirectory = Path.Combine(RootDirectory, AutosaveFolderName);
            CorruptDirectory = Path.Combine(RootDirectory, CorruptFolderName);
        }

        public string RootDirectory { get; }
        public string WorldsDirectory { get; }
        public string AutosaveDirectory { get; }
        public string CorruptDirectory { get; }

        /// <summary>保存用ディレクトリを作る。既にあれば何もしない。</summary>
        public bool EnsureDirectories(out string error)
        {
            try
            {
                Directory.CreateDirectory(WorldsDirectory);
                Directory.CreateDirectory(AutosaveDirectory);
                Directory.CreateDirectory(CorruptDirectory);
                error = string.Empty;
                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }
        }

        // ------------------------------------------------------------------
        // ID 採番
        // ------------------------------------------------------------------

        /// <summary>
        /// <c>w-yyyyMMdd-HHmmss</c> 形式の ID を作る。既存ファイルと衝突したら <c>-2</c>, <c>-3</c> を後置する（設計 02 §3.2）。
        /// </summary>
        public string NewWorldId()
        {
            string baseId = "w-" + _clock.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string id = baseId;
            int suffix = 2;
            while (File.Exists(GetWorldPath(id)))
            {
                id = baseId + "-" + suffix.ToString(CultureInfo.InvariantCulture);
                suffix++;
            }

            return id;
        }

        // ------------------------------------------------------------------
        // 一覧
        // ------------------------------------------------------------------

        /// <summary>
        /// 一覧（<c>modifiedUtc</c> 降順）。壊れたファイルはスキップし、理由を <paramref name="warnings"/> で返す。
        /// </summary>
        public IReadOnlyList<WorldSummary> ListWorlds(out string[] warnings)
        {
            var result = new List<WorldSummary>();
            var warningList = new List<string>();

            if (!Directory.Exists(WorldsDirectory))
            {
                warnings = Array.Empty<string>();
                return result;
            }

            string[] files;
            try
            {
                files = Directory.GetFiles(WorldsDirectory, "*" + WorldFileExtension, SearchOption.TopDirectoryOnly);
            }
            catch (Exception e)
            {
                warnings = new[] { $"worlds ディレクトリを列挙できません: {e.Message}" };
                return result;
            }

            foreach (string path in files)
            {
                // .autosave.json も "*.json" に一致するので除外する。
                if (path.EndsWith(AutosaveFileExtension, StringComparison.OrdinalIgnoreCase)) continue;

                try
                {
                    string json = File.ReadAllText(path);
                    var file = JsonUtility.FromJson<WorldFileModel>(json);
                    if (file?.world == null || string.IsNullOrEmpty(file.world.id))
                    {
                        warningList.Add($"'{Path.GetFileName(path)}' を読めませんでした（メタ情報がありません）。");
                        continue;
                    }

                    result.Add(new WorldSummary(
                        file.world.id,
                        file.world.displayName,
                        file.world.modifiedUtc,
                        file.blocks?.Length ?? 0));
                }
                catch (Exception e)
                {
                    warningList.Add($"'{Path.GetFileName(path)}' を読めませんでした: {e.Message}");
                }
            }

            // modifiedUtc 降順（空文字は末尾）。
            result.Sort((a, b) => string.CompareOrdinal(b.ModifiedUtc, a.ModifiedUtc));

            warnings = warningList.ToArray();
            return result;
        }

        // ------------------------------------------------------------------
        // 読込
        // ------------------------------------------------------------------

        /// <summary>
        /// ワールドを読む。破損時は <c>corrupt/</c> へ退避して <see cref="LoadStatus.Corrupt"/> を返す（設計 02 §3.8）。
        /// </summary>
        public LoadResult Load(string worldId)
        {
            if (string.IsNullOrEmpty(worldId))
                return LoadResult.NotFound("worldId is empty");

            string path = GetWorldPath(worldId);

            if (!File.Exists(path))
                return LoadResult.NotFound($"ワールド '{worldId}' が見つかりません。");

            string json;
            try
            {
                json = File.ReadAllText(path);
            }
            catch (Exception e)
            {
                return LoadResult.Unreadable($"ワールド '{worldId}' を読み込めません: {e.Message}");
            }

            WorldFileModel file;
            try
            {
                file = JsonUtility.FromJson<WorldFileModel>(json);
            }
            catch (Exception e)
            {
                // JsonUtility は不正 JSON で ArgumentException を投げる。
                return QuarantineAndCorrupt(worldId, path, $"JSON として解釈できません: {e.Message}");
            }

            if (file == null)
                return QuarantineAndCorrupt(worldId, path, "JSON のルートが null です。");

            // 新しいバージョンは「破損」ではなく「非対応」。**退避しない**（D9）。
            if (file.schemaVersion > WorldFileModel.CurrentSchemaVersion)
            {
                return LoadResult.UnsupportedVersion(
                    $"ワールド '{worldId}' は新しいバージョン（schemaVersion {file.schemaVersion}）で作成されています。");
            }

            if (!WorldFileMapper.HasValidStructure(file, out string structureReason))
                return QuarantineAndCorrupt(worldId, path, $"構造が不正です: {structureReason}");

            // ブロック数上限。データは壊れていないので退避しない。
            if (file.blocks.Length > Spec.BlockSpec.MaxBlocksPerWorld)
            {
                return LoadResult.TooManyBlocks(
                    $"ワールド '{worldId}' のブロック数 {file.blocks.Length} が上限 {Spec.BlockSpec.MaxBlocksPerWorld} を超えています。");
            }

            var world = WorldMigration.Migrate(file, out string migrationReason, out int skippedBlocks);
            if (world == null)
                return QuarantineAndCorrupt(worldId, path, $"移行できません: {migrationReason}");

            string message = skippedBlocks > 0
                ? $"'{worldId}' を読み込みました。{skippedBlocks} 個のブロックが不正のためスキップしました。"
                : string.Empty;

            // スキップ件数は UI でも使う（設計 05 §3.6）。Message はログ専用で翻訳されない。
            return LoadResult.Ok(world, message, skippedBlocks);
        }

        // ------------------------------------------------------------------
        // 保存
        // ------------------------------------------------------------------

        /// <summary>
        /// 原子的書き込み（設計 02 §3.6）。成功で <c>true</c>。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <paramref name="world"/> の <c>ModifiedUtc</c> を <see cref="IWorldClock"/> の現在時刻で更新する
        /// （<c>CreatedUtc</c> が空なら併せて埋める）。保存時刻の管理はここ 1 か所に閉じる。
        /// </para>
        /// <para>
        /// タイムスタンプを<b>書き込み成功後にだけ</b>メモリへ反映する（FIX-5）。
        /// 先に stamp すると、保存に失敗しても <c>ModifiedUtc</c> だけ進み、ディスクと不整合になる。
        /// </para>
        /// </remarks>
        public bool Save(Model.WorldData world, out string error)
        {
            if (world == null)
            {
                error = "world is null";
                return false;
            }

            if (string.IsNullOrEmpty(world.Id))
            {
                error = "world.id is empty";
                return false;
            }

            if (!EnsureDirectories(out error)) return false;

            return TrySerializeAndWrite(world, GetWorldPath(world.Id), out error);
        }

        /// <summary>
        /// OS 中断時の復旧用。WorldsDirectory には書かない（設計 02 §3.1 / §3.9）。
        /// </summary>
        public bool SaveAutosave(Model.WorldData world, out string error)
        {
            if (world == null)
            {
                error = "world is null";
                return false;
            }

            if (string.IsNullOrEmpty(world.Id))
            {
                error = "world.id is empty";
                return false;
            }

            if (!EnsureDirectories(out error)) return false;

            return TrySerializeAndWrite(world, GetAutosavePath(world.Id), out error);
        }

        /// <summary>
        /// オートセーブを読む。壊れていても退避しない（復旧用の控えなので、静かに <c>false</c>）。
        /// </summary>
        public bool TryLoadAutosave(string worldId, out Model.WorldData world)
        {
            world = null;
            if (string.IsNullOrEmpty(worldId)) return false;

            string path = GetAutosavePath(worldId);
            if (!File.Exists(path)) return false;

            try
            {
                string json = File.ReadAllText(path);
                var file = JsonUtility.FromJson<WorldFileModel>(json);
                if (file == null) return false;
                if (file.schemaVersion != WorldFileModel.CurrentSchemaVersion) return false;
                if (!WorldFileMapper.HasValidStructure(file, out _)) return false;
                if (file.blocks.Length > Spec.BlockSpec.MaxBlocksPerWorld) return false;

                world = WorldMigration.Migrate(file, out _, out _);
                return world != null;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[MROCKS] オートセーブ '{worldId}' を読めませんでした: {e.Message}");
                return false;
            }
        }

        /// <summary>オートセーブを削除する。無ければ成功扱い。</summary>
        public bool DeleteAutosave(string worldId, out string error)
        {
            error = string.Empty;
            if (string.IsNullOrEmpty(worldId))
            {
                error = "worldId is empty";
                return false;
            }

            try
            {
                string path = GetAutosavePath(worldId);
                if (File.Exists(path)) File.Delete(path);
                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }
        }

        /// <summary>ワールドファイルを削除する。無ければ成功扱い。</summary>
        public bool Delete(string worldId, out string error)
        {
            error = string.Empty;
            if (string.IsNullOrEmpty(worldId))
            {
                error = "worldId is empty";
                return false;
            }

            try
            {
                string path = GetWorldPath(worldId);
                if (File.Exists(path)) File.Delete(path);
                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }
        }

        // ------------------------------------------------------------------
        // パス
        // ------------------------------------------------------------------

        public string GetWorldPath(string worldId)
            => Path.Combine(WorldsDirectory, SanitizeId(worldId) + WorldFileExtension);

        public string GetAutosavePath(string worldId)
            => Path.Combine(AutosaveDirectory, SanitizeId(worldId) + AutosaveFileExtension);

        /// <summary>破損ファイルの退避先パス。<c>{id}.{timestamp}.broken.json</c>。</summary>
        public string GetCorruptPath(string worldId)
        {
            string stamp = _clock.UtcNow.ToString(FileNameStampFormat, CultureInfo.InvariantCulture);
            return Path.Combine(CorruptDirectory, SanitizeId(worldId) + "." + stamp + BrokenFileExtension);
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        /// <summary>
        /// 破損ファイルを <c>corrupt/</c> へ移動する（コピーではなく移動）。**削除はしない**（設計 02 §3.8）。
        /// </summary>
        private LoadResult QuarantineAndCorrupt(string worldId, string path, string reason)
        {
            string quarantinePath = null;
            try
            {
                Directory.CreateDirectory(CorruptDirectory);
                quarantinePath = GetCorruptPath(worldId);

                // 同一秒に複数回退避しようとした場合の衝突回避。
                int suffix = 2;
                string uniquePath = quarantinePath;
                while (File.Exists(uniquePath))
                {
                    uniquePath = Path.Combine(
                        CorruptDirectory,
                        SanitizeId(worldId) + "." + _clock.UtcNow.ToString(FileNameStampFormat, CultureInfo.InvariantCulture)
                        + "-" + suffix.ToString(CultureInfo.InvariantCulture) + BrokenFileExtension);
                    suffix++;
                }

                quarantinePath = uniquePath;
                File.Move(path, quarantinePath);
            }
            catch (Exception e)
            {
                // 退避に失敗しても元ファイルは残す。理由はメッセージに含める。
                return LoadResult.Corrupt(
                    $"ワールド '{worldId}' を読み込めませんでした（{reason}）。退避にも失敗しました: {e.Message}",
                    null);
            }

            return LoadResult.Corrupt(
                $"ワールド '{worldId}' を読み込めませんでした（{reason}）。ファイルは corrupt/ に退避しました。",
                quarantinePath);
        }

        /// <summary>
        /// シリアライズして原子的に書き込む。タイムスタンプは**書き込み成功後にだけ**メモリへ反映する（FIX-5）。
        /// </summary>
        /// <remarks>
        /// 検証・DTO 化・JSON 化のどこかで失敗した場合、<paramref name="world"/> の
        /// <c>CreatedUtc</c> / <c>ModifiedUtc</c> は変更しない（ディスクと不整合を作らない）。
        /// </remarks>
        private bool TrySerializeAndWrite(Model.WorldData world, string targetPath, out string error)
        {
            // 1) 検証 + DTO 化。失敗してもメモリのタイムスタンプは触らない。
            if (!WorldFileMapper.TryToModel(world, WorldFileMapper.AppVersion, out var model, out error))
                return false;

            // 2) 書き込む内容にだけタイムスタンプを載せる（この時点では world を変更しない）。
            string stamp = _clock.UtcNowIso8601();
            string createdUtc = string.IsNullOrEmpty(world.CreatedUtc) ? stamp : world.CreatedUtc;
            model.world.createdUtc = createdUtc;
            model.world.modifiedUtc = stamp;

            string json = JsonUtility.ToJson(model, prettyPrint: true);

            // 3) 書き込みが成功して初めてメモリへ反映する。
            if (!WriteAtomic(targetPath, json, out error)) return false;

            world.CreatedUtc = createdUtc;
            world.ModifiedUtc = stamp;
            return true;
        }

        // ------------------------------------------------------------------
        // ファイル操作の差し替え口（テスト専用）
        // ------------------------------------------------------------------

        /// <summary>
        /// <see cref="File.Replace(string, string, string)"/> の差し替え口。テストが失敗経路を注入するために使う。
        /// null なら本物を呼ぶ。
        /// </summary>
        internal Action<string, string, string> FileReplaceOverride;

        /// <summary>
        /// <see cref="File.Move(string, string)"/> の差し替え口。テストが失敗経路を注入するために使う。
        /// null なら本物を呼ぶ。引数は <c>(source, destination)</c>。
        /// </summary>
        internal Action<string, string> FileMoveOverride;

        private void ReplaceFile(string source, string destination, string backupFileName)
        {
            if (FileReplaceOverride != null)
            {
                FileReplaceOverride(source, destination, backupFileName);
                return;
            }

            File.Replace(source, destination, backupFileName);
        }

        private void MoveFile(string source, string destination)
        {
            if (FileMoveOverride != null)
            {
                FileMoveOverride(source, destination);
                return;
            }

            File.Move(source, destination);
        }

        /// <summary>
        /// <c>{target}.tmp</c> に書いてから置換する（設計 02 §3.6）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>不変条件:</b> どの失敗経路でも「旧内容か新内容の少なくとも一方」がディスク上に残る。
        /// 旧内容は <c>{target}.bak</c>、新内容は <c>{target}.tmp</c> に退避される。
        /// </para>
        /// <para>
        /// <b>経路:</b>
        /// </para>
        /// <list type="number">
        /// <item><description><c>File.Replace(tmp, target, bak)</c>。原子的で、旧内容が <c>.bak</c> に残る。</description></item>
        /// <item><description>失敗時はフォールバック。旧ファイルを <c>.bak</c> へ移してから tmp を昇格する
        /// （<c>File.Delete</c> で先に消さない。消した直後に <c>Move</c> が失敗すると旧内容が失われるため）。</description></item>
        /// <item><description>昇格が失敗したら <c>.bak</c> から旧内容を復元して例外を投げ直す。</description></item>
        /// </list>
        /// <para>
        /// <b>後始末:</b> <c>.tmp</c> を消すのは「<c>target</c> が存在する」または「<c>.bak</c> から復元できた」場合だけ。
        /// どちらも成り立たないときは <c>.tmp</c> が新内容の唯一のコピーなので<b>残す</b>（データ救済の最後の手段）。
        /// 成功時は <c>.bak</c> を削除する。
        /// </para>
        /// </remarks>
        private bool WriteAtomic(string targetPath, string content, out string error)
        {
            error = string.Empty;
            string tmpPath = targetPath + TempFileExtension;
            string backupPath = targetPath + BackupFileExtension;

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(targetPath) ?? ".");

                File.WriteAllText(tmpPath, content);

                if (!File.Exists(targetPath))
                {
                    // 旧ファイルが無い。昇格に失敗しても失われる旧内容は無いので、tmp をそのまま残せばよい。
                    MoveFile(tmpPath, targetPath);
                    return true;
                }

                bool replaced = false;
                try
                {
                    // 同一ボリューム上での置換。Android でも概ね動作するが保証はない（設計 02 §3.6）。
                    // backup を渡すことで、置換中に落ちても旧内容が .bak に残る。
                    ReplaceFile(tmpPath, targetPath, backupPath);
                    replaced = true;
                }
                catch (Exception)
                {
                    // フォールバック経路へ。target はまだ無傷。
                }

                if (!replaced)
                {
                    // 旧内容を消さずに退避する（File.Delete → File.Move は「消した後で失敗」するとデータが消える）。
                    // 前回の残骸があると Move が失敗するので片付けるが、target が既に失われている場合は
                    // その .bak が旧内容の唯一のコピーかもしれないので消さない（復元に回す）。
                    if (File.Exists(targetPath)) TryDelete(backupPath);
                    MoveFile(targetPath, backupPath);

                    try
                    {
                        MoveFile(tmpPath, targetPath);
                    }
                    catch (Exception)
                    {
                        // 昇格に失敗した。旧内容を .bak から戻してから報告する。
                        TryRestoreFromBackup(backupPath, targetPath);
                        throw;
                    }
                }

                // 成功したので旧内容の控えは不要。
                TryDelete(backupPath);
                return true;
            }
            catch (Exception e)
            {
                error = e.Message;

                // tmp を消してよいのは「target が存在する」か「.bak から復元できた」場合だけ。
                // どちらも無いなら tmp が新内容の唯一のコピーなので残す。
                if (File.Exists(targetPath))
                {
                    TryDelete(tmpPath);
                }
                else if (TryRestoreFromBackup(backupPath, targetPath))
                {
                    TryDelete(tmpPath);
                }

                return false;
            }
        }

        /// <summary>
        /// <c>{target}.bak</c> から旧内容を戻す。戻せたら（または既に <c>target</c> があるなら）<c>true</c>。
        /// </summary>
        private bool TryRestoreFromBackup(string backupPath, string targetPath)
        {
            try
            {
                if (File.Exists(targetPath)) return true;
                if (!File.Exists(backupPath)) return false;

                MoveFile(backupPath, targetPath);
                return File.Exists(targetPath);
            }
            catch
            {
                return false;
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
                // 後始末の失敗は握りつぶす（元の例外を報告する）。
            }
        }

        /// <summary>ID をファイル名として安全な文字だけに落とす。</summary>
        private static string SanitizeId(string worldId)
        {
            if (string.IsNullOrEmpty(worldId)) return "invalid";

            var invalid = Path.GetInvalidFileNameChars();
            var chars = worldId.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (Array.IndexOf(invalid, chars[i]) >= 0) chars[i] = '_';
            }

            return new string(chars);
        }
    }
}
