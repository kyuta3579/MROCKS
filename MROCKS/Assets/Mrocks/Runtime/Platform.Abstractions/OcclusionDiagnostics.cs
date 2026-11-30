namespace Mrocks.Platform
{
    /// <summary>
    /// 遮蔽の実装が「いま何をしているか」を診断用に開示する任意の口。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b><see cref="IOcclusionProvider"/> を拡張せず別 interface にしてある理由:</b>
    /// 遮蔽の本質的な契約（<see cref="IOcclusionProvider"/>）と、
    /// 「実機で原因を確定するための表示」は寿命が違う。診断を本契約へ入れると、
    /// テスト用フェイクや将来の visionOS 実装まで診断用のメンバーを実装させられる。
    /// 実装したいものだけが実装すればよい。
    /// </para>
    /// <para>
    /// <b>App 層が Meta SDK の型を知らずに済む。</b>診断は <c>MROCKS.App</c> から呼ぶが、
    /// <c>EnvironmentDepthManager</c> は <c>MROCKS.Platform.Quest</c> の中だけに閉じ込める
    /// （設計 01 §1.1 の依存方向）。
    /// </para>
    /// </remarks>
    public interface IOcclusionDiagnosticsSource
    {
        /// <summary>現在の遮蔽の内部状態を返す。<b>例外を投げない。</b></summary>
        OcclusionDiagnosticsSnapshot DescribeOcclusion();
    }

    /// <summary>
    /// 遮蔽の内部状態のスナップショット（診断ログ用の値の束）。
    /// </summary>
    /// <remarks>
    /// <b>表示のための構造体なので計算を持たない。</b>ログの整形は App 側で行う。
    /// </remarks>
    public readonly struct OcclusionDiagnosticsSnapshot
    {
        public OcclusionDiagnosticsSnapshot(
            bool supported,
            bool managerAssigned,
            bool managerEnabled,
            bool depthAvailable,
            string shadersMode,
            bool removeHands,
            bool isRunning,
            string requestedMode,
            float occlusionEnabledValue,
            string scenePermissionState = "Unknown")
        {
            Supported = supported;
            ManagerAssigned = managerAssigned;
            ManagerEnabled = managerEnabled;
            DepthAvailable = depthAvailable;
            ShadersMode = shadersMode ?? "n/a";
            RemoveHands = removeHands;
            IsRunning = isRunning;
            RequestedMode = requestedMode ?? "Off";
            OcclusionEnabledValue = occlusionEnabledValue;
            ScenePermissionState = scenePermissionState ?? "Unknown";
        }

        /// <summary><c>EnvironmentDepthManager.IsSupported</c>（静的・環境依存）。</summary>
        public bool Supported { get; }

        /// <summary>深度マネージャの参照が解決できているか。</summary>
        public bool ManagerAssigned { get; }

        /// <summary><c>EnvironmentDepthManager.enabled</c>。</summary>
        public bool ManagerEnabled { get; }

        /// <summary><c>EnvironmentDepthManager.IsDepthAvailable</c>（深度テクスチャを受信済みか）。</summary>
        public bool DepthAvailable { get; }

        /// <summary><c>OcclusionShadersMode</c> の名前（<c>None</c> / <c>SoftOcclusion</c> / <c>HardOcclusion</c>）。</summary>
        public string ShadersMode { get; }

        /// <summary><c>RemoveHands</c>。<c>true</c> は要件違反（<c>wants.md</c>）。</summary>
        public bool RemoveHands { get; }

        /// <summary><see cref="IOcclusionProvider.IsRunning"/>。</summary>
        public bool IsRunning { get; }

        /// <summary>要求中の <see cref="OcclusionMode"/> の名前。</summary>
        public string RequestedMode { get; }

        /// <summary>MROCKS シェーダが見るグローバル float <c>_OcclusionEnabled</c> の値。</summary>
        public float OcclusionEnabledValue { get; }

        /// <summary>
        /// <c>USE_SCENE</c> 権限の状態（<c>Unknown</c> / <c>Requesting</c> / <c>Granted</c> / <c>Denied</c>）。
        /// </summary>
        /// <remarks>
        /// <b>実機の遮蔽が動かない原因を 1 行で切り分けるために足した（<c>findings.md</c> §26）。</b>
        /// Meta XR SDK は権限が無いと <c>SetDepthEnabled</c> を呼ばないので、
        /// 「<c>depthAvailable=False</c>」の理由が「権限」なのか「環境」なのかはここを見る。
        /// 診断 interface の既定値は <c>"Unknown"</c>（実装しない provider も壊れない）。
        /// </remarks>
        public string ScenePermissionState { get; }
    }
}
