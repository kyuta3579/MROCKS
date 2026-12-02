namespace Mrocks.App.UI
{
    using Mrocks.App.Localization;
    using Mrocks.Platform;

    /// <summary>
    /// 床の状態の表示文言。<c>FloorSurfaceService</c>（トースト）が使う。設計 03 §1.6.4 の文言表。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ純関数に切り出すか:</b><see cref="UnityEngine.MonoBehaviour"/> の <c>Awake</c> は
    /// EditMode テストで走らない。文言という「判断を含まない対応表」だけをここへ出し、
    /// EditMode で固定できるようにする（<see cref="OcclusionModeLabel"/> と同じ流儀）。
    /// </para>
    /// <para>
    /// <b>「使えない」は失敗ではなく正常系。</b>床検出が無い環境（Simulator / Space Setup 未実施）でも
    /// アプリは足下平面で全機能が動く（ユーザー決定 2026-11-30）。したがって
    /// <see cref="FloorSurfaceStatus.Fallback"/> も <see cref="FloorSurfaceStatus.Unavailable"/> も
    /// 「エラー」ではなく「今そこに無いので足下を使う」事実だけを伝える。
    /// </para>
    /// <para>
    /// <b><see cref="FloorSurfaceStatus.Detected"/> は空文字</b>（何も出さない）。検出できたことは
    /// グリッドが床の形になること自体で分かるので、トーストを出すと起動のたびに邪魔になる。
    /// </para>
    /// <para>
    /// <b>文言は <see cref="UiStrings"/> から引く門番（facade）。</b>設計 05 §9.4 のとおり
    /// <c>const string</c> を <c>public static string</c> プロパティへ変えた。呼び出し側は無変更で、
    /// <b>呼ぶたびに現在言語の文言が返る</b>。
    /// </para>
    /// </remarks>
    public static class FloorStatusLabel
    {
        /// <summary>検出できなかったとき（足下平面で動く）の文言。</summary>
        public static string FallbackText => UiStrings.Get(UiStringId.Floor_Fallback);

        /// <summary>この環境で床検出そのものが使えないときの文言。</summary>
        /// <remarks>
        /// <b><see cref="FallbackText"/> と分ける理由:</b>「まだ検出できていない」と
        /// 「この端末では検出できない」は、ユーザーが次に取る行動が違う（待つ / 諦める）。
        /// ただしどちらも足下平面で配置できるので、そこは同じ文言で伝える。
        /// </remarks>
        public static string UnavailableText => UiStrings.Get(UiStringId.Floor_Unavailable);

        /// <summary>フォールバックから検出へ復帰したときの文言。</summary>
        /// <remarks>
        /// <b>復帰だけ知らせる理由:</b>グリッドが急に床の形へ変わるので、
        /// 「なぜ形が変わったか」を 1 回だけ説明する価値がある（毎回は出さない）。
        /// </remarks>
        public static string DetectedText => UiStrings.Get(UiStringId.Floor_Detected);

        /// <summary>
        /// 状態の文言。<b>空文字なら何も出さない。</b>
        /// </summary>
        /// <param name="status">現在の床の状態。</param>
        /// <param name="fromStatus">直前の状態（復帰の判定に使う）。</param>
        /// <remarks>
        /// <b><paramref name="fromStatus"/> を見るのは「復帰」だけ。</b>呼び出し側の初期値は
        /// <see cref="FloorSurfaceStatus.Detected"/> にしてあるので、起動直後の
        /// <see cref="FloorSurfaceStatus.Detected"/> では何も出ず、いったん
        /// <see cref="FloorSurfaceStatus.Fallback"/> を経てから検出できたときだけ
        /// <see cref="DetectedText"/> が出る（設計 03 §1.6.4 の表）。
        /// </remarks>
        public static string Describe(FloorSurfaceStatus status, FloorSurfaceStatus fromStatus)
        {
            switch (status)
            {
                case FloorSurfaceStatus.Detected:
                    // フォールバック / 非対応から復帰したときだけ知らせる。
                    return fromStatus == FloorSurfaceStatus.Detected ? string.Empty : DetectedText;

                case FloorSurfaceStatus.Fallback:
                    return FallbackText;

                case FloorSurfaceStatus.Unavailable:
                    return UnavailableText;
            }

            return string.Empty;
        }
    }
}
