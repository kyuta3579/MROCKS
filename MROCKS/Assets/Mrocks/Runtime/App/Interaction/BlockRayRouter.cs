namespace Mrocks.App.Interaction
{
    using UnityEngine;
    using Mrocks.Core.Contracts;

    /// <summary>
    /// <see cref="IBlockRaySource"/> を束ね、「いま使う 1 本」を公開する薄いラッパー。設計 03 §1.5。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 選択ロジック本体は <see cref="BlockRaySelector"/>（純ロジック）。このコンポーネントは
    /// シーンからの参照束ねと <c>Update</c> の呼び出しだけを行う。
    /// </para>
    /// <para>
    /// <b><c>IsdkBlockRaySource</c> 型ではなく <see cref="IBlockRaySource"/> の配列で受ける。</b>
    /// これにより PlayMode テストでフェイクのレイを差し込める（設計 04 §3.3）。
    /// シーンでは <c>IsdkBlockRaySource</c>（<c>MonoBehaviour</c> + interface 実装）を配列に入れる。
    /// </para>
    /// <para>
    /// 実行順は設計 01 §8 の -400。供給元（<c>IsdkBlockRaySource</c>）は -410 で先に状態を更新する。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(ExecutionOrder)]
    public sealed class BlockRayRouter : MonoBehaviour
    {
        /// <summary>設計 01 §8 の実行順。</summary>
        public const int ExecutionOrder = -400;

        [SerializeField, Tooltip("配置に使うレイ（右手）。先頭ほど優先（同時に動いた場合）")]
        private MonoBehaviour[] _primarySources = new MonoBehaviour[0];

        [SerializeField, Tooltip("UI 操作に使うレイ（左手）")]
        private MonoBehaviour[] _secondarySources = new MonoBehaviour[0];

        [SerializeField, Tooltip("入力を受け付けるか。InputFocusGate が切り替える")]
        private bool _isInputEnabled = true;

        private BlockRaySelector _raySelector;

        /// <summary>ブロック配置に使うレイ（右手）。無ければ null。</summary>
        public IBlockRaySource ActivePrimary => _raySelector?.ActivePrimary;

        /// <summary>UI 操作に使うレイ（左手）。無ければ null。</summary>
        public IBlockRaySource ActiveSecondary => _raySelector?.ActiveSecondary;

        /// <summary>入力が有効か。</summary>
        public bool IsInputEnabled => _raySelector != null ? _raySelector.IsInputEnabled : _isInputEnabled;

        /// <summary>
        /// このフレームで配置してよいトリガーを取り出す。UI 上なら消費だけして false。
        /// 配置処理（Phase 4-B）はこれを 1 回だけ呼ぶ。
        /// </summary>
        public bool TryConsumePlacementTrigger(out IBlockRaySource source)
        {
            if (_raySelector == null)
            {
                source = null;
                return false;
            }

            return _raySelector.TryConsumePlacementTrigger(out source);
        }

        /// <summary>
        /// 供給元を差し替える（PlayMode テスト / 実行時の再配線）。次の <c>Update</c> で再構築する。
        /// </summary>
        public void SetSources(MonoBehaviour[] primarySources, MonoBehaviour[] secondarySources)
        {
            _primarySources = primarySources ?? new MonoBehaviour[0];
            _secondarySources = secondarySources ?? new MonoBehaviour[0];
            _raySelector = null;
        }

        /// <summary>
        /// 入力の受付を切り替える。フォーカス喪失時に <c>false</c> にする（設計 01 §3.2 の
        /// <c>InputFocusLost</c> 行）。
        /// </summary>
        public void SetInputEnabled(bool isEnabled)
        {
            _isInputEnabled = isEnabled;
            EnsureSelector();
            _raySelector.SetInputEnabled(isEnabled);
        }

        private void Awake()
        {
            EnsureSelector();
            _raySelector.SetInputEnabled(_isInputEnabled);
        }

        private void Update()
        {
            EnsureSelector();
            _raySelector.Tick(Time.deltaTime);
        }

        private void EnsureSelector()
        {
            if (_raySelector != null) return;

            _raySelector = new BlockRaySelector(
                ResolveSources(_primarySources, nameof(_primarySources)),
                ResolveSources(_secondarySources, nameof(_secondarySources)));

            _raySelector.SetInputEnabled(_isInputEnabled);
        }

        /// <summary>
        /// <see cref="MonoBehaviour"/> 配列から <see cref="IBlockRaySource"/> を取り出す。
        /// 実装していない要素は警告して捨てる（Inspector の設定ミスを可視化）。
        /// </summary>
        private IBlockRaySource[] ResolveSources(MonoBehaviour[] sources, string fieldName)
        {
            if (sources == null || sources.Length == 0)
            {
                return System.Array.Empty<IBlockRaySource>();
            }

            var result = new System.Collections.Generic.List<IBlockRaySource>(sources.Length);

            for (int i = 0; i < sources.Length; i++)
            {
                if (sources[i] is IBlockRaySource raySource)
                {
                    result.Add(raySource);
                    continue;
                }

                if (sources[i] == null) continue;

                Debug.LogWarning(
                    $"[MROCKS] {nameof(BlockRayRouter)}({name}) : {fieldName}[{i}] が " +
                    $"{nameof(IBlockRaySource)} を実装していません。無視します。", this);
            }

            return result.ToArray();
        }
    }
}
