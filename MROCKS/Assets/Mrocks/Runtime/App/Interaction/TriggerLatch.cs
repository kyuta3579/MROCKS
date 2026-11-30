namespace Mrocks.App.Interaction
{
    /// <summary>
    /// 「決定」の立ち上がりを 1 回だけ取り出すためのラッチ。設計 03 §1.3 の消費セマンティクス。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="Set"/> で立ち上がりを記録し、<see cref="Consume"/> で 1 回だけ取り出して false に戻す。
    /// <c>bool</c> プロパティにすると、複数の購読者が同じフレームで二重に配置してしまう。
    /// </para>
    /// <para>
    /// <see cref="IsdkBlockRaySource"/> から切り離してあるのは、EditMode で消費セマンティクスを
    /// テストできるようにするため（<c>RayInteractor</c> を組み立てずに済む）。
    /// </para>
    /// </remarks>
    public sealed class TriggerLatch
    {
        private bool _latched;

        /// <summary>立ち上がりを記録する。</summary>
        public void Set() => _latched = true;

        /// <summary>記録を捨てる（レイが使えなくなったときの保険）。</summary>
        public void Clear() => _latched = false;

        /// <summary>
        /// 立ち上がりがあれば true を返し、同時に記録を消す。
        /// 2 回連続で呼ぶと 2 回目は false になる（消費セマンティクス）。
        /// </summary>
        public bool Consume()
        {
            if (!_latched) return false;

            _latched = false;
            return true;
        }
    }
}
