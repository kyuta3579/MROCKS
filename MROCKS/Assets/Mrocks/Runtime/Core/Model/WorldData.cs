namespace Mrocks.Core.Model
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// 1 つのワールド（= 1 つの JSON ファイル）。
    /// 座標系は <see cref="Grid.GridFrame"/> に従う。ブロックのセル座標は Frame 相対。
    /// </summary>
    [Serializable]
    public sealed class WorldData
    {
        /// <summary>
        /// ファイル名にもなる一意 ID。<c>w-yyyyMMdd-HHmmss</c> 形式（設計 02 §3.2）。
        /// </summary>
        public string Id = string.Empty;

        /// <summary>一覧表示名。MVP では作成時に <c>World N</c> を割り当てる。</summary>
        public string DisplayName = string.Empty;

        /// <summary>このワールドの座標系。</summary>
        public Grid.GridFrame Frame = Grid.GridFrame.Default;

        /// <summary>
        /// 配置順。配列の順序をそのまま描画順・重複判定順に使う（ID は持たない）。
        /// </summary>
        public List<BlockData> Blocks = new List<BlockData>();

        /// <summary>ISO-8601 UTC。<c>IWorldClock</c> 経由で取得する（テストで固定するため）。</summary>
        public string CreatedUtc = string.Empty;
        public string ModifiedUtc = string.Empty;

        public int BlockCount => Blocks?.Count ?? 0;
    }
}
