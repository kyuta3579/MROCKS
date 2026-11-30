namespace Mrocks.Tests.EditMode.Fakes
{
    using System.Collections.Generic;
    using UnityEngine;
    using Mrocks.Core.Contracts;

    /// <summary>
    /// <see cref="IBlockRaySource"/> のテスト用フェイク。MonoBehaviour に依存しない純 C#。
    /// </summary>
    /// <remarks>
    /// 選択規則（設計 03 §1.5）はレイの向き・原点の変化だけを見るので、テストは
    /// <see cref="MoveTo"/> / <see cref="AimAt"/> で「動いた」ことを表現する。
    /// </remarks>
    public sealed class FakeBlockRaySource : IBlockRaySource
    {
        private readonly Queue<bool> _triggers = new Queue<bool>();

        public FakeBlockRaySource(string sourceId, Vector3 origin = default, Vector3 direction = default)
        {
            SourceId = sourceId;
            IsAvailable = true;
            Ray = new Ray(origin, direction == default ? Vector3.forward : direction);
        }

        /// <inheritdoc />
        public string SourceId { get; }

        /// <inheritdoc />
        public bool IsAvailable { get; set; }

        /// <inheritdoc />
        public Ray Ray { get; private set; }

        /// <inheritdoc />
        public bool IsOverUI { get; set; }

        /// <summary>この供給元の <see cref="ConsumeTrigger"/> が呼ばれた回数（消費セマンティクスの検証用）。</summary>
        public int ConsumeTriggerCallCount { get; private set; }

        /// <summary>設定したトリガーのうち消費されずに残っている数。</summary>
        public int RemainingTriggerCount => _triggers.Count;

        /// <summary>レイを動かす（選択規則の「直近に動いた」を表現する）。</summary>
        public void MoveTo(Vector3 origin, Vector3 direction)
        {
            Ray = new Ray(origin, direction);
        }

        /// <summary>原点を保ったまま向きだけ変える。</summary>
        public void AimAt(Vector3 direction)
        {
            Ray = new Ray(Ray.origin, direction);
        }

        /// <summary>トリガーを 1 回押したことにする。</summary>
        public void Press()
        {
            _triggers.Enqueue(true);
        }

        /// <inheritdoc />
        public bool ConsumeTrigger()
        {
            ConsumeTriggerCallCount++;

            if (_triggers.Count == 0) return false;

            _triggers.Dequeue();
            return true;
        }
    }
}
