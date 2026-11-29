namespace Mrocks.Core.Session
{
    using System;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>
    /// 編集中のワールドと「未保存かどうか」を持つ。設計 02 §4。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>IsDirty</c> は bool フィールドではなく、**保存時点の指紋と現在の指紋の比較**で導出する。
    /// これにより「配置して削除して元に戻した」ケースで警告を出さない（設計 02 §4）。
    /// </para>
    /// <para>
    /// 指紋に含めるもの: <c>Frame.Origin</c>、<c>Frame.YawDegrees</c>、<c>Blocks</c> の全フィールド（順序込み）。
    /// 含めないもの: <c>ModifiedUtc</c>、<c>DisplayName</c>。
    /// </para>
    /// <para>
    /// 毎フレーム計算はしない。変更操作（<see cref="TryAddBlock"/> など）と
    /// <see cref="NotifyWorldMutated"/> のときだけ再計算する。
    /// </para>
    /// </remarks>
    public sealed class WorldSession
    {
        private const ulong FnvOffsetBasis = 14695981039346656037UL;
        private const ulong FnvPrime = 1099511628211UL;

        private ulong _savedFingerprint;
        private ulong _currentFingerprint;
        private bool _isDirty;

        /// <summary>最後に保存した内容のスナップショット（<see cref="DiscardChanges"/> 用）。</summary>
        private WorldData _savedSnapshot;

        /// <summary>編集中のワールド。未開始なら null。</summary>
        public WorldData World { get; private set; }

        /// <summary>新規作成されたワールドか（読込なら false）。</summary>
        public bool IsNew { get; private set; }

        /// <summary>保存時点から内容が変わっているか。</summary>
        public bool IsDirty => _isDirty;

        /// <summary>内容が変わったとき（ブロック追加・削除・原点再設定など）に発火する。</summary>
        public event Action Changed;

        /// <summary><see cref="IsDirty"/> の値が**変わったときだけ**発火する。</summary>
        public event Action DirtyChanged;

        /// <summary>新規ワールドを開始する。保存済みが無いので <see cref="IsDirty"/> は false から始まる。</summary>
        public void BeginNew(WorldData world)
        {
            Begin(world, isNew: true);
        }

        /// <summary>保存済みワールドを読み込んで開始する。<see cref="IsDirty"/> は false。</summary>
        public void BeginLoaded(WorldData world)
        {
            Begin(world, isNew: false);
        }

        /// <summary>
        /// 復旧用オートセーブから復元して開始する。<b><see cref="IsDirty"/> は true から始まる。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>なぜ <see cref="BeginLoaded"/> と分けるか:</b>オートセーブは「保存されていない変更」そのもの。
        /// 復元直後に <see cref="IsDirty"/> が false だと、終了・離脱時に警告が出ず、
        /// <b>復元した内容が黙って失われる</b>（レビュー N-3 の延長にある穴）。
        /// </para>
        /// <para>
        /// 実装は「保存済みスナップショットを空のワールドとして記録し、現状と比較させる」だけ。
        /// 指紋方式（設計 02 §4）をそのまま使い、特別な <c>_isDirty = true</c> の強制はしない。
        /// <b>ブロック 0 個のワールドを復元した場合は dirty にならない</b>が、それで正しい
        /// （保存すべき内容が無い）。
        /// </para>
        /// </remarks>
        public void BeginRestored(WorldData world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));

            World = world;
            World.Blocks ??= new System.Collections.Generic.List<BlockData>();
            IsNew = false;

            // 保存時点 = 「同じ ID・同じ Frame でブロックが空」。
            // 復元した内容と必ず差が出るので IsDirty = true になる（ブロック 0 個なら false のまま）。
            _savedSnapshot = new WorldData
            {
                Id = world.Id,
                DisplayName = world.DisplayName,
                Frame = world.Frame,
                Blocks = new System.Collections.Generic.List<BlockData>(),
                CreatedUtc = world.CreatedUtc,
                ModifiedUtc = world.ModifiedUtc
            };

            _savedFingerprint = RecalculateFingerprintOf(_savedSnapshot);
            AfterMutation();
        }

        /// <summary>
        /// ブロックを追加する。仕様外・上限超過・同一領域の重複は拒否する（I5）。
        /// </summary>
        /// <remarks>
        /// <b>クローンしてから保持する</b>（設計 04 §3 のプレビュー用インスタンス再利用対策）。
        /// 呼び出し元の <see cref="BlockData"/> をそのまま <see cref="WorldData.Blocks"/> へ入れると、
        /// Phase 4 でプレビュー用インスタンスを使い回したときに配置済みブロックが後から書き換わり、
        /// 指紋が更新されないまま内容だけ変わる（<see cref="IsDirty"/> が false のまま変更が失われる）。
        /// </remarks>
        public bool TryAddBlock(BlockData block, out string reason)
        {
            if (World == null)
            {
                reason = "session が開始されていません";
                return false;
            }

            if (block == null)
            {
                reason = "block is null";
                return false;
            }

            if (!block.IsValid())
            {
                reason = $"block が仕様外です: {block}";
                return false;
            }

            World.Blocks ??= new System.Collections.Generic.List<BlockData>();

            if (World.Blocks.Count >= BlockSpec.MaxBlocksPerWorld)
            {
                reason = $"ブロック数が上限 {BlockSpec.MaxBlocksPerWorld} に達しています";
                return false;
            }

            for (int i = 0; i < World.Blocks.Count; i++)
            {
                var existing = World.Blocks[i];
                if (existing != null && existing.HasSameBounds(block))
                {
                    reason = $"同じ領域に既にブロックがあります: cell={block.Cell} size={block.SizeCells}";
                    return false;
                }
            }

            // 呼び出し元のインスタンスを参照共有しない（プレビュー用 BlockData の使い回し対策）。
            World.Blocks.Add(block.Clone());
            reason = string.Empty;
            AfterMutation();
            return true;
        }

        /// <summary>index 番目のブロックを削除する。範囲外は false。</summary>
        public bool TryRemoveBlockAt(int index)
        {
            if (World?.Blocks == null) return false;
            if (index < 0 || index >= World.Blocks.Count) return false;

            World.Blocks.RemoveAt(index);
            AfterMutation();
            return true;
        }

        /// <summary>
        /// 保存が成功したことを記録する。以後 <see cref="IsDirty"/> は false になる。
        /// </summary>
        public void MarkSaved()
        {
            if (World == null) return;

            _savedFingerprint = RecalculateFingerprint();
            _currentFingerprint = _savedFingerprint;
            _savedSnapshot = SnapshotWorld(World);
            SetDirty(false);
        }

        /// <summary>
        /// 最後に保存した内容へ戻す（メモリのみ。ファイルは触らない）。
        /// </summary>
        public void DiscardChanges()
        {
            if (World == null || _savedSnapshot == null) return;

            World.Frame = _savedSnapshot.Frame;
            World.Blocks = CloneBlocks(_savedSnapshot.Blocks);
            World.ModifiedUtc = _savedSnapshot.ModifiedUtc;

            _currentFingerprint = RecalculateFingerprint();
            SetDirty(false);
            Changed?.Invoke();
        }

        /// <summary>
        /// <see cref="World"/> が外部から直接書き換えられた場合（<c>GridRebase.RebaseWorld</c> など）に
        /// 指紋を再計算して <see cref="IsDirty"/> を更新する。
        /// </summary>
        public void NotifyWorldMutated()
        {
            if (World == null) return;
            AfterMutation();
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        private void Begin(WorldData world, bool isNew)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
            World.Blocks ??= new System.Collections.Generic.List<BlockData>();
            IsNew = isNew;

            _savedFingerprint = RecalculateFingerprint();
            _currentFingerprint = _savedFingerprint;
            _savedSnapshot = SnapshotWorld(World);

            // 開始直後は未保存ではない（新規作成も「まだ何もしていない」ので警告不要）。
            SetDirty(false);
            Changed?.Invoke();
        }

        private void AfterMutation()
        {
            _currentFingerprint = RecalculateFingerprint();
            SetDirty(_currentFingerprint != _savedFingerprint);
            Changed?.Invoke();
        }

        private void SetDirty(bool value)
        {
            if (_isDirty == value) return;
            _isDirty = value;
            DirtyChanged?.Invoke();
        }

        private ulong RecalculateFingerprint() => RecalculateFingerprintOf(World);

        /// <summary>
        /// 指定ワールドの指紋。<see cref="BeginRestored"/> が「保存時点」の仮想ワールドを
        /// 測るために、対象を引数で受ける版を用意する。
        /// </summary>
        private static ulong RecalculateFingerprintOf(WorldData world)
        {
            ulong hash = FnvOffsetBasis;

            if (world == null) return hash;

            hash = HashInt(hash, FloatToBits(world.Frame.Origin.x));
            hash = HashInt(hash, FloatToBits(world.Frame.Origin.y));
            hash = HashInt(hash, FloatToBits(world.Frame.Origin.z));
            hash = HashInt(hash, FloatToBits(world.Frame.YawDegrees));

            var blocks = world.Blocks;
            if (blocks != null)
            {
                hash = HashInt(hash, blocks.Count);
                for (int i = 0; i < blocks.Count; i++)
                {
                    var block = blocks[i];
                    if (block == null)
                    {
                        hash = HashInt(hash, -1);
                        continue;
                    }

                    hash = HashInt(hash, block.Cell.X);
                    hash = HashInt(hash, block.Cell.Y);
                    hash = HashInt(hash, block.Cell.Z);
                    hash = HashInt(hash, block.SizeCells.X);
                    hash = HashInt(hash, block.SizeCells.Y);
                    hash = HashInt(hash, block.SizeCells.Z);
                    hash = HashInt(hash, (int)block.Color);
                    hash = HashInt(hash, block.AlphaPercent);
                }
            }

            return hash;
        }

        private static ulong HashInt(ulong hash, int value)
        {
            unchecked
            {
                uint v = (uint)value;
                for (int i = 0; i < 4; i++)
                {
                    hash ^= (byte)(v & 0xFF);
                    hash *= FnvPrime;
                    v >>= 8;
                }
            }

            return hash;
        }

        private static int FloatToBits(float value)
            => BitConverter.SingleToInt32Bits(value);

        private static WorldData SnapshotWorld(WorldData source)
        {
            return new WorldData
            {
                Id = source.Id,
                DisplayName = source.DisplayName,
                Frame = source.Frame,
                Blocks = CloneBlocks(source.Blocks),
                CreatedUtc = source.CreatedUtc,
                ModifiedUtc = source.ModifiedUtc
            };
        }

        private static System.Collections.Generic.List<BlockData> CloneBlocks(
            System.Collections.Generic.List<BlockData> source)
        {
            var result = new System.Collections.Generic.List<BlockData>(source?.Count ?? 0);
            if (source == null) return result;

            for (int i = 0; i < source.Count; i++)
            {
                var block = source[i];
                result.Add(block?.Clone());
            }

            return result;
        }
    }
}
