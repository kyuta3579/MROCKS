namespace Mrocks.App.World
{
    using UnityEngine;

    /// <summary>
    /// MROCKS が使う物理レイヤの名前とマスク。設計 01 §7.1 / 04 T6-8。
    /// </summary>
    /// <remarks>
    /// <para>
    /// レイヤは <c>ProjectSettings/TagManager.asset</c> の user layer（8–31）へ
    /// <c>unity command settings.tags_layers set</c> で追加済み（実測: 8 = <c>MrocksBlock</c>、9 = <c>MrocksPreview</c>）。
    /// </para>
    /// <para>
    /// レイヤ名が無い環境（別プロジェクトへコピーした等）では <see cref="BlockIndex"/> が
    /// <c>0</c>（Default）へフォールバックする。<b>例外は投げない</b>（プレイヤーを止めるより、
    /// 描画が Default レイヤで動き続ける方がまし）。実行時に <see cref="WarnIfMissing"/> で 1 度だけ警告する。
    /// </para>
    /// </remarks>
    public static class MrocksLayers
    {
        /// <summary>配置済みブロックのレイヤ名。</summary>
        public const string BlockName = "MrocksBlock";

        /// <summary>プレビューのレイヤ名。レイキャストの対象外にする。</summary>
        public const string PreviewName = "MrocksPreview";

        private static bool _warned;
        private static bool _resolved;
        private static int _blockIndex;
        private static int _previewIndex;

        /// <summary>配置済みブロックのレイヤ番号。未定義なら 0。</summary>
        public static int BlockIndex
        {
            get
            {
                Resolve();
                return _blockIndex;
            }
        }

        /// <summary>プレビューのレイヤ番号。未定義なら 0。</summary>
        public static int PreviewIndex
        {
            get
            {
                Resolve();
                return _previewIndex;
            }
        }

        /// <summary>配置済みブロックだけを拾うマスク。</summary>
        public static int BlockMask => 1 << BlockIndex;

        /// <summary>配置レイのヒット対象マスク（Default + MrocksBlock）。設計 03 §1.6 の手順 4a。</summary>
        public static int PlacementHitMask => (1 << 0) | BlockMask;

        /// <summary>
        /// レイヤ名が解決できたかをログに出す（1 回だけ）。
        /// </summary>
        public static void WarnIfMissing()
        {
            Resolve();
            if (_warned) return;
            _warned = true;

            if (LayerMask.NameToLayer(BlockName) < 0)
            {
                Debug.LogWarning(
                    $"[MROCKS] レイヤ '{BlockName}' が TagManager にありません。Default レイヤで代用します。" +
                    "`unity command settings.tags_layers set` でレイヤを追加してください。");
            }
        }

        private static void Resolve()
        {
            if (_resolved) return;
            _resolved = true;

            int block = LayerMask.NameToLayer(BlockName);
            int preview = LayerMask.NameToLayer(PreviewName);

            _blockIndex = block >= 0 ? block : 0;
            _previewIndex = preview >= 0 ? preview : 0;
        }
    }
}
