namespace Mrocks.App.UI
{
    using UnityEngine;

    /// <summary>
    /// パネルをユーザーの目の前へ配置する。設計 03 §3.6。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>wants.md</c>「ユーザーの目の前へ表示します」を満たす。距離 1.5m は Quest の推奨 UI 距離
    /// （0.5〜2.0m）内で、Depth API の有効距離（0.2m 以上）にも余裕がある。
    /// </para>
    /// <para>
    /// <b>水平方向だけを使う。</b>目線の forward を <see cref="Vector3.up"/> へ射影してから正規化するので、
    /// 見下ろしていてもパネルは垂直に立つ（上を向いても床に寝ない）。
    /// forward が真上・真下を向いていて射影が潰れた場合は世界の +Z にフォールバックする。
    /// </para>
    /// <para>
    /// パネル中心は目線から <c>yOffset</c> だけ下げる（既定 -0.05m）。パネルの pivot が中央なので、
    /// これで「目の少し下」に来る。
    /// </para>
    /// </remarks>
    public static class PanelPlacement
    {
        /// <summary>既定の配置距離（m）。設計 03 §3.6。</summary>
        public const float DefaultDistance = 1.5f;

        /// <summary>既定の目線からの上下オフセット（m）。</summary>
        public const float DefaultYOffset = -0.05f;

        /// <summary>再配置を判断する角度の閾値（度）。設計 01 §3.4 の 60°。</summary>
        public const float RepositionAngleDegrees = 60f;

        /// <summary>
        /// ユーザーの目の前に配置する。<paramref name="panel"/> を <paramref name="eye"/> の
        /// 水平前方 <paramref name="distance"/> メートルへ動かし、ユーザーへ正対させる。
        /// </summary>
        /// <param name="panel">動かすパネルの Transform。</param>
        /// <param name="eye">目（<c>CenterEyeAnchor</c>）の Transform。</param>
        /// <param name="distance">目からの距離（m）。</param>
        /// <param name="yOffset">目線からの上下オフセット（m）。</param>
        public static void PlaceInFront(
            Transform panel,
            Transform eye,
            float distance = DefaultDistance,
            float yOffset = DefaultYOffset)
        {
            if (panel == null || eye == null) return;

            Vector3 forward = HorizontalForward(eye.forward);
            panel.position = eye.position + forward * distance + Vector3.up * yOffset;
            panel.rotation = Quaternion.LookRotation(forward, Vector3.up);
        }

        /// <summary>
        /// 目線の水平前方。真上・真下を向いている場合は世界の +Z を返す。
        /// </summary>
        public static Vector3 HorizontalForward(Vector3 eyeForward)
        {
            Vector3 forward = Vector3.ProjectOnPlane(eyeForward, Vector3.up);

            // sqrMagnitude は「ほぼ真上を向いた」ときだけ極小になる。0.001 は約 1.8° の余弦に相当。
            if (forward.sqrMagnitude < 0.001f) return Vector3.forward;

            return forward.normalized;
        }

        /// <summary>
        /// パネルが目線の正面からどれだけ外れているか（度）。再配置の判断に使う。
        /// </summary>
        public static float AngleFromView(Transform panel, Transform eye)
        {
            if (panel == null || eye == null) return 0f;

            Vector3 toPanel = Vector3.ProjectOnPlane(panel.position - eye.position, Vector3.up);
            if (toPanel.sqrMagnitude < 0.001f) return 180f;

            return Vector3.Angle(HorizontalForward(eye.forward), toPanel.normalized);
        }

        /// <summary>パネルが目線の水平前方から <paramref name="maxDegrees"/> 以上外れたか。</summary>
        public static bool NeedsReposition(Transform panel, Transform eye, float maxDegrees = RepositionAngleDegrees)
            => AngleFromView(panel, eye) > maxDegrees;

        /// <summary>位置ずれの許容値（m）。</summary>
        public const float DefaultPositionTolerance = 0.35f;

        /// <summary>
        /// パネルが「理想の配置位置」から <paramref name="toleranceMeters"/> 以上ずれているか。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>角度だけでは足りない理由:</b>XR のトラッキングは Play Mode 開始直後しばらく
        /// <c>CenterEyeAnchor</c> を既定の高さに置き、その後で実際の頭の位置へ飛ぶ
        /// （Editor / Simulator で実測: 配置時 y=0.98 → 数秒後 y=2.68）。
        /// 角度が変わらなくても<b>目線の高さが変わるとパネルが視界外へ外れる</b>。
        /// 位置のずれも見て再配置する。
        /// </para>
        /// </remarks>
        public static bool NeedsRepositionByPosition(
            Transform panel,
            Transform eye,
            float distance = DefaultDistance,
            float yOffset = DefaultYOffset,
            float toleranceMeters = DefaultPositionTolerance)
        {
            if (panel == null || eye == null) return false;

            Vector3 ideal = eye.position + HorizontalForward(eye.forward) * distance + Vector3.up * yOffset;
            return (panel.position - ideal).sqrMagnitude > toleranceMeters * toleranceMeters;
        }
    }
}
