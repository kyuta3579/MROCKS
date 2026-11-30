namespace Mrocks.App.UI
{
    using Mrocks.Platform;

    /// <summary>
    /// 遮蔽モードの表示文言。<c>AppRoot</c>（トースト）と <c>ToolPanelView</c>（トグル）が共有する。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ純関数に切り出すか:</b><c>AppRoot</c> は <see cref="UnityEngine.MonoBehaviour"/> で
    /// EditMode テストでは <c>Awake</c> が走らない。文言という「判断を含まない対応表」だけを
    /// ここへ出し、EditMode で固定できるようにする（設計 04 §3.1 の「純ロジックは分離」）。
    /// </para>
    /// <para>
    /// <b>「使えない」は失敗ではなく正常系。</b>Meta XR Simulator（macOS）は深度を供給しないため
    /// <c>TryEnable</c> が <c>false</c> を返す。それを「エラー」と書かず、
    /// 「この環境では遮蔽を使えません」と事実だけ伝える（設計 03 §4.4）。
    /// </para>
    /// </remarks>
    public static class OcclusionModeLabel
    {
        /// <summary>ソフト遮蔽が有効になったときの文言。</summary>
        public const string SoftText = "遮蔽: ソフト";

        /// <summary>ハード遮蔽が有効になったときの文言。</summary>
        public const string HardText = "遮蔽: ハード";

        /// <summary>遮蔽を切ったときの文言。</summary>
        public const string OffText = "遮蔽: オフ";

        /// <summary>この実行環境で遮蔽が使えないときの文言。</summary>
        /// <remarks>
        /// <b>Simulator を名指しする理由:</b>開発機（macOS）で最初に踏むのがこの経路なので、
        /// 「アプリの不具合ではなく環境の制約」であることをその場で伝える。
        /// </remarks>
        public const string UnavailableText =
            "この環境では遮蔽を使えません（Simulator は深度を供給しません）";

        /// <summary>
        /// 要求した <paramref name="mode"/> の結果を文言にする。
        /// </summary>
        /// <param name="mode">要求した遮蔽モード。</param>
        /// <param name="applied">
        /// 要求が受け付けられたか（<see cref="IOcclusionProvider.TryEnable"/> の戻り値）。
        /// </param>
        /// <remarks>
        /// <b><see cref="OcclusionMode.Off"/> は <paramref name="applied"/> を見ない。</b>
        /// 遮蔽を切る要求（<see cref="IOcclusionProvider.Disable"/>）は原理的に失敗しないため、
        /// 「使えません」と言うのは有効化を要求したときだけにする。
        /// </remarks>
        public static string Describe(OcclusionMode mode, bool applied)
        {
            if (mode == OcclusionMode.Off) return OffText;

            return applied ? Describe(mode) : UnavailableText;
        }

        /// <summary>
        /// 受け付けられた <paramref name="mode"/> の文言。失敗の表現は <see cref="Describe(OcclusionMode, bool)"/> が担う。
        /// </summary>
        public static string Describe(OcclusionMode mode)
        {
            switch (mode)
            {
                case OcclusionMode.Soft: return SoftText;
                case OcclusionMode.Hard: return HardText;
                default: return OffText;
            }
        }
    }
}
