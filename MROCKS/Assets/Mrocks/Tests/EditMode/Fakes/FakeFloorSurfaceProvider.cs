namespace Mrocks.Tests.EditMode
{
    using System;
    using Mrocks.Core.Grid;
    using Mrocks.Platform;
    using UnityEngine;

    /// <summary>
    /// 契約テスト用の <see cref="IFloorSurfaceProvider"/>。設計 04 T20-3。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜフェイクを使うか:</b> <see cref="Mrocks.Platform.Quest.Floor.MrukFloorSurfaceProvider"/> の
    /// 判定順は <c>MRUK.Instance</c>（実シーン依存）を読む。契約（I44 / I45）は provider 非依存なので、
    /// 状態を明示的に作れるフェイクで固定する（<see cref="FakeOcclusionProvider"/> と同じ流儀）。
    /// </para>
    /// <para>
    /// <b>本物と同じ失敗の仕方をする。</b><see cref="Current"/> は<b>必ず非 null</b>（値型）を返し、
    /// <see cref="Changed"/> は値が変わったときだけ発火する。
    /// </para>
    /// </remarks>
    public sealed class FakeFloorSurfaceProvider : IFloorSurfaceProvider
    {
        /// <summary><see cref="Refresh"/> を呼ばれた回数。</summary>
        public int RefreshCount { get; private set; }

        /// <summary><see cref="Changed"/> の発火回数。</summary>
        public int ChangedCount { get; private set; }

        /// <summary>直近に <see cref="Changed"/> へ渡されたスナップショット。</summary>
        public FloorSurfaceSnapshot LastChanged { get; private set; }

        /// <summary>テストから <see cref="IsSupported"/> を決める。</summary>
        public bool Supported { get; set; } = true;

        /// <inheritdoc />
        public bool IsSupported => Supported;

        /// <inheritdoc />
        public FloorSurfaceSnapshot Current { get; private set; }

        /// <inheritdoc />
        public event Action<FloorSurfaceSnapshot> Changed;

        /// <summary>初期状態（足下フォールバック）を作る。</summary>
        public FakeFloorSurfaceProvider()
        {
            Current = FloorSurfaceSnapshot.Fallback(Vector3.zero, "フェイク初期状態");
        }

        /// <summary>
        /// 次の <see cref="Refresh"/> で返すスナップショットを差し替える。
        /// </summary>
        public void SetNext(FloorSurfaceSnapshot snapshot) => _next = snapshot;

        private FloorSurfaceSnapshot _next;

        /// <inheritdoc />
        public void Refresh()
        {
            RefreshCount++;

            FloorSurfaceSnapshot next = _next.Region != null ? _next : Current;
            FloorSurfaceSnapshot previous = Current;
            Current = next;

            // 本物と同じく「指紋が変わったときだけ」発火する（I41 / I45）。
            if (next.Fingerprint == previous.Fingerprint) return;

            ChangedCount++;
            LastChanged = next;
            Changed?.Invoke(next);
        }

        /// <summary>テストから「床を検出した」ことにする。</summary>
        public void SimulateDetected(FloorRegion region, string reason = "")
        {
            _next = new FloorSurfaceSnapshot(region, FloorSurfaceStatus.Detected, reason);
            Refresh();
        }

        /// <summary>テストから「検出できない」ことにする。</summary>
        public void SimulateFallback(Vector3 feetPosition, string reason = "フェイク")
        {
            _next = FloorSurfaceSnapshot.Fallback(feetPosition, reason);
            Refresh();
        }
    }
}
