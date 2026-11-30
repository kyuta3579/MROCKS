namespace Mrocks.App.UI
{
    using UnityEngine;

    /// <summary>
    /// パネルを頭の位置に追従させる小さな駆動役。設計 01 §3.4 の「追従」。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>追従するパネル:</b>
    /// </para>
    /// <list type="table">
    /// <item><term>StartupPanel</term><description>目線との角度が 60° を超えたら 1.5m 前面へ再配置（0.5 秒スロットル）</description></item>
    /// <item><term>StatusBanner</term><description>視界下 15° に常駐（距離 1.2m）</description></item>
    /// </list>
    /// <para>
    /// <b>編集モード中は <c>ToolPanel</c> / <c>BlockPalettePanel</c> を追従させない。</b>
    /// 勝手に動くと作業の邪魔になる（設計 03 §3.6）。
    /// </para>
    /// <para>
    /// <b>目の参照は実行時に解決する。</b><c>CenterEyeAnchor</c> は Play Mode 開始と同時に
    /// 生成されるシーンオブジェクトなので、シリアライズ参照は使えるが、テストで
    /// カメラだけ差し替えたい場合に備えて <see cref="SetEye"/> を持つ。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    public sealed class UIFollow : MonoBehaviour
    {
        /// <summary>StartupPanel の再配置を判定する間隔（秒）。設計 01 §3.4 の 0.5 秒。</summary>
        public const float RepositionIntervalSeconds = 0.5f;

        /// <summary>StatusBanner の配置距離（m）。</summary>
        public const float BannerDistance = 1.2f;

        /// <summary>StatusBanner を目線からどれだけ下げるか（m）。視界下 15° × 1.2m ≒ 0.32m。</summary>
        public const float BannerDropMeters = 0.28f;

        [SerializeField, Tooltip("目（CenterEyeAnchor）。未設定なら OVRCameraRig から探す")]
        private Transform _eye;

        [SerializeField, Tooltip("追従するパネル（起動メニュー）。表示中だけ再配置判定する")]
        private PanelView _repositionTarget;

        [SerializeField, Tooltip("常駐パネル（トースト）。視界下に置く")]
        private PanelView _banner;

        private float _nextCheckTime;

        /// <summary>目線の Transform。未設定なら解決する。</summary>
        public Transform Eye
        {
            get
            {
                if (_eye == null) _eye = ResolveEye();
                return _eye;
            }
        }

        /// <summary>テスト / 実行時の注入。</summary>
        public void SetEye(Transform eye) => _eye = eye;

        /// <summary>追従対象を設定する。</summary>
        public void SetTargets(PanelView repositionTarget, PanelView banner)
        {
            _repositionTarget = repositionTarget;
            _banner = banner;
        }

        /// <summary>再配置対象を「今すぐ」配置する（状態遷移の直後に呼ぶ）。</summary>
        public void PlaceNow(PanelView panel, float distance = PanelPlacement.DefaultDistance)
        {
            if (panel == null || Eye == null) return;
            panel.PlaceInFront(Eye, distance);
            _nextCheckTime = Time.unscaledTime + RepositionIntervalSeconds;
        }

        private void Update()
        {
            Transform eye = Eye;
            if (eye == null) return;

            float now = Time.unscaledTime;

            if (_banner != null && _banner.IsVisible)
            {
                PanelPlacement.PlaceInFront(_banner.transform, eye, BannerDistance, -BannerDropMeters);
            }

            if (now < _nextCheckTime) return;
            _nextCheckTime = now + RepositionIntervalSeconds;

            if (_repositionTarget == null || !_repositionTarget.IsVisible) return;

            // 角度（振り向き）と位置（トラッキングの立ち上がりで目線が飛ぶ）の両方を見る。
            if (PanelPlacement.NeedsReposition(_repositionTarget.transform, eye)
                || PanelPlacement.NeedsRepositionByPosition(_repositionTarget.transform, eye))
            {
                _repositionTarget.PlaceInFront(eye, PanelPlacement.DefaultDistance);
            }
        }

        private static Transform ResolveEye()
        {
            // OVRCameraRig は App の asmdef から型参照できない（Oculus.VR を参照しない）ので、
            // 名前で探す。Quest のリグ構成は設計 01 §6 で固定されている。
            GameObject anchor = GameObject.Find("/OVRCameraRig/TrackingSpace/CenterEyeAnchor");
            if (anchor != null) return anchor.transform;

            Camera camera = Camera.main;
            return camera != null ? camera.transform : null;
        }
    }
}
