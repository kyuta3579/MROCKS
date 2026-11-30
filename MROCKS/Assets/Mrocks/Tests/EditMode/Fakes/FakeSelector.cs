namespace Mrocks.Tests.EditMode.Fakes
{
    using System;
    using Oculus.Interaction;

    /// <summary>
    /// <see cref="ISelector"/> のテスト用フェイク。購読数を見える化する。
    /// </summary>
    /// <remarks>
    /// <see cref="WhenSelected"/> / <see cref="WhenUnselected"/> の購読解除漏れを検出できるよう、
    /// イベントの追加・削除を数えている。
    /// </remarks>
    public sealed class FakeSelector : ISelector
    {
        private event Action SelectedHandlers;
        private event Action UnselectedHandlers;

        /// <summary><see cref="WhenSelected"/> の現在の購読者数。</summary>
        public int SelectedSubscriberCount => SelectedHandlers?.GetInvocationList().Length ?? 0;

        /// <summary><see cref="WhenUnselected"/> の現在の購読者数。</summary>
        public int UnselectedSubscriberCount => UnselectedHandlers?.GetInvocationList().Length ?? 0;

        /// <inheritdoc />
        public event Action WhenSelected
        {
            add => SelectedHandlers += value;
            remove => SelectedHandlers -= value;
        }

        /// <inheritdoc />
        public event Action WhenUnselected
        {
            add => UnselectedHandlers += value;
            remove => UnselectedHandlers -= value;
        }

        /// <summary>押下の立ち上がりを発生させる。</summary>
        public void Press() => SelectedHandlers?.Invoke();

        /// <summary>押下の立ち下がりを発生させる。</summary>
        public void Release() => UnselectedHandlers?.Invoke();
    }
}
