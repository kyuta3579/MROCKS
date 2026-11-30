namespace Mrocks.Tests.EditMode
{
    using System;
    using NUnit.Framework;
    using Mrocks.Platform;

    /// <summary>
    /// 契約テスト用の <see cref="IOcclusionProvider"/>。設計 04 T5-6。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜフェイクを使うか:</b><see cref="Meta.XR.EnvironmentDepth.EnvironmentDepthManager"/> の
    /// <c>IsSupported</c> は <c>static</c> で実行環境に依存する。EditMode で本物を叩くと
    /// テストが「Simulator か実機か」で変わってしまう。契約（I7 / I8）は provider 非依存なので、
    /// 状態を明示的に作れるフェイクで固定する（設計 04 §3.1）。
    /// </para>
    /// <para>
    /// <b>本物と同じ失敗の仕方をする。</b><see cref="TryEnable"/> は非対応なら例外を投げず
    /// <c>false</c>、<see cref="RunningChanged"/> は値が変わったときだけ発火する。
    /// </para>
    /// </remarks>
    public sealed class FakeOcclusionProvider : IOcclusionProvider
    {
        /// <summary><see cref="TryEnable"/> を呼ばれた回数。</summary>
        public int TryEnableCount { get; private set; }

        /// <summary><see cref="Disable"/> を呼ばれた回数。</summary>
        public int DisableCount { get; private set; }

        /// <summary>最後に <see cref="TryEnable"/> へ渡されたモード。</summary>
        public OcclusionMode LastRequestedMode { get; private set; } = OcclusionMode.Off;

        /// <summary><see cref="RunningChanged"/> の発火回数。</summary>
        public int RunningChangedCount { get; private set; }

        /// <summary>直近に <see cref="RunningChanged"/> へ渡された値。</summary>
        public bool LastRunningValue { get; private set; }

        /// <summary>テストから <see cref="IsSupported"/> を決める。</summary>
        public bool Supported { get; set; } = true;

        /// <inheritdoc />
        public bool IsSupported => Supported;

        /// <inheritdoc />
        public bool IsRunning { get; private set; }

        /// <inheritdoc />
        public OcclusionMode Mode { get; private set; } = OcclusionMode.Off;

        /// <inheritdoc />
        public event Action<bool> RunningChanged;

        /// <inheritdoc />
        public bool TryEnable(OcclusionMode mode)
        {
            TryEnableCount++;
            LastRequestedMode = mode;

            if (!Supported) return false;
            if (mode == OcclusionMode.Off)
            {
                Disable();
                return true;
            }

            Mode = mode;
            return true;
        }

        /// <inheritdoc />
        public void Disable()
        {
            DisableCount++;
            Mode = OcclusionMode.Off;
            SetRunning(false);
        }

        /// <summary>テストから「深度が届いた」ことにする。</summary>
        public void SimulateDepthAvailable() => SetRunning(true);

        /// <summary>テストから「深度が止まった」ことにする。</summary>
        public void SimulateDepthLost() => SetRunning(false);

        private void SetRunning(bool value)
        {
            if (IsRunning == value) return;

            IsRunning = value;
            RunningChangedCount++;
            LastRunningValue = value;
            RunningChanged?.Invoke(value);
        }
    }
}
