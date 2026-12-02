namespace Mrocks.App.UI
{
    using Mrocks.App.Localization;
    using Mrocks.Core.Grid;

    /// <summary>
    /// 配置できない理由の文言。<c>BlockPlacementController</c>（トースト・ログ）が使う。
    /// 設計 03 §1.6.6.6 の文言表。T22-3。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ純関数に切り出すか:</b><see cref="UnityEngine.MonoBehaviour"/> の <c>Update</c> は
    /// EditMode テストで走らない。文言という「判断を含まない対応表」だけをここへ出し、
    /// EditMode で固定できるようにする（<see cref="OcclusionModeLabel"/> /
    /// <see cref="FloorStatusLabel"/> と同じ流儀）。
    /// </para>
    /// <para>
    /// <b><see cref="PlacementRejection.None"/> は空文字</b>（何も出さない）。置けたときに
    /// トーストを出すと毎フレーム鳴り続ける。呼び出し側は「空文字なら出さない」だけでよい。
    /// </para>
    /// <para>
    /// <b>文言は <see cref="UiStrings"/> から引く門番（facade）。</b>設計 05 §9.4 のとおり
    /// <c>const string</c> を <c>public static string</c> プロパティへ変えた。呼び出し側は無変更で、
    /// <b>呼ぶたびに現在言語の文言が返る</b>。
    /// </para>
    /// <para>
    /// <b><c>switch</c> 式を使わない理由:</b><c>Runtime/App/csc.rsp</c> に
    /// <c>-warnaserror:CS8509</c> があるため、<see cref="PlacementRejection"/> に値を足したときに
    /// <b>黙って既定文言へ落ちるのではなくコンパイルが止まる</b>必要がある。ただし
    /// <c>switch</c> <b>式</b>は網羅を強制する代わりに「式の結果」を返す形になり、
    /// 既存の <see cref="OcclusionModeLabel"/> / <see cref="FloorStatusLabel"/> の文体
    /// （<c>switch</c> 文 + 各 <c>case</c> で <c>return</c>）と揃わない。
    /// <b>網羅の担保は末尾の <c>default</c> 無しの <c>switch</c> 文ではなく、
    /// テスト（<c>PlacementRejectionLabelTests</c> の全値列挙）で行う。</b>
    /// </para>
    /// </remarks>
    public static class PlacementRejectionLabel
    {
        /// <summary>床の上でも既存ブロックの面の隣でもないときの文言。</summary>
        public static string NotOnFloorOrAdjacentText
            => UiStrings.Get(UiStringId.Placement_NotOnFloorOrAdjacent);

        /// <summary>ブロックの寸法が床からはみ出すときの文言。</summary>
        public static string FootprintOutOfFloorText
            => UiStrings.Get(UiStringId.Placement_FootprintOutOfFloor);

        /// <summary>配置済みブロックと重なるときの文言。</summary>
        public static string OverlapsExistingBlockText
            => UiStrings.Get(UiStringId.Placement_OverlapsExistingBlock);

        /// <summary>
        /// 理由の文言。<b>空文字なら何も出さない</b>（= 置ける）。
        /// </summary>
        /// <param name="rejection">配置可否の判定結果。</param>
        public static string Describe(PlacementRejection rejection)
        {
            switch (rejection)
            {
                case PlacementRejection.None:
                    // 置けたときは何も言わない（トリガーのたびに鳴ると邪魔）。
                    return string.Empty;

                case PlacementRejection.NotOnFloorOrAdjacent:
                    return NotOnFloorOrAdjacentText;

                case PlacementRejection.FootprintOutOfFloor:
                    return FootprintOutOfFloorText;

                case PlacementRejection.OverlapsExistingBlock:
                    return OverlapsExistingBlockText;
            }

            // ここへは来ない（上の 4 値で網羅）。将来 enum を足したときは
            // PlacementRejectionLabelTests の全値列挙テストが落ちる。
            return string.Empty;
        }
    }
}
