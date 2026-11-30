namespace Mrocks.App.Interaction
{
    using UnityEngine;
    using Mrocks.Core.Contracts;

    /// <summary>
    /// <see cref="Oculus.Interaction.RayInteractor"/> を <see cref="IBlockRaySource"/> に適合させる。設計 03 §1.4。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 1 インスタンス = 1 本のレイ（右手コントローラー / 右手ハンド で 2 つ）。
    /// </para>
    /// <para>
    /// <b>なぜ <c>RayInteractor.State</c>（<c>Select</c>）ではなく <c>ISelector</c> を購読するか:</b>
    /// <c>Select</c> は <c>RayInteractable</c> に当たっているときしか発生しない。ブロック配置は
    /// 「何も無い空間（グリッド）」を指してトリガーするため、<c>RayInteractable</c> が無いと
    /// トリガーを拾えない。<c>ControllerSelector</c> / <c>IndexPinchSelector</c> はレイのヒット有無に
    /// 依存しないので、空中を指しても <c>WhenSelected</c> が来る。
    /// </para>
    /// <para>
    /// <c>_selectorSource</c> には、同じ GameObject の子にある <c>ControllerSelector</c> /
    /// <c>IndexPinchSelector</c>（<c>RayInteractor</c> の <c>_selector</c> に入っているのと同じインスタンス）
    /// を割り当てる。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(ExecutionOrder)]
    public sealed class IsdkBlockRaySource : MonoBehaviour, IBlockRaySource
    {
        /// <summary>
        /// 設計 01 §8 の <see cref="BlockRayRouter"/>（-400）より前。
        /// ルーターが読む前に <see cref="IsAvailable"/> / <see cref="IsOverUI"/> を更新する。
        /// </summary>
        public const int ExecutionOrder = -410;
        [SerializeField, Tooltip("この供給元が使うレイ")]
        private Oculus.Interaction.RayInteractor _rayInteractor;

        [SerializeField, Oculus.Interaction.Interface(typeof(Oculus.Interaction.ISelector)),
         Tooltip("RayInteractor と同じ Selector（ControllerSelector / IndexPinchSelector）")]
        private Object _selectorSource;

        [SerializeField, Tooltip("UI 上にあるかを判定する層")]
        private LayerMask _uiLayerMask;

        [SerializeField, Tooltip("UI 判定のレイ長(m)")]
        private float _uiProbeDistance = 5f;

        [SerializeField, Tooltip("配置の最大距離(m)")]
        private float _placementMaxDistance = 6f;

        [SerializeField, Tooltip("識別子（ログ用）。right-controller / right-hand など")]
        private string _sourceId = "right-hand";

        private Oculus.Interaction.ISelector _selector;
        private bool _subscribed;

        /// <summary>トリガーの立ち上がりを保持する。1 回読まれたら false に戻る。</summary>
        private readonly TriggerLatch _trigger = new TriggerLatch();

        /// <inheritdoc />
        public string SourceId => _sourceId;

        /// <inheritdoc />
        public bool IsAvailable { get; private set; }

        /// <inheritdoc />
        public Ray Ray => _rayInteractor != null
            ? new Ray(_rayInteractor.Origin, _rayInteractor.Forward)
            : new Ray(Vector3.zero, Vector3.forward);

        /// <inheritdoc />
        public bool IsOverUI { get; private set; }

        /// <summary>このレイで配置してよい最大距離(m)。配置フロー（Phase 4-B）が参照する。</summary>
        public float PlacementMaxDistance => _placementMaxDistance;

        // ------------------------------------------------------------------
        // Unity ライフサイクル
        // ------------------------------------------------------------------

        private void Awake()
        {
            _selector = _selectorSource as Oculus.Interaction.ISelector;

            if (_rayInteractor == null)
            {
                Debug.LogWarning($"[MROCKS] {nameof(IsdkBlockRaySource)}({name}) : _rayInteractor が未設定です。" +
                                 " Inspector で RayInteractor を割り当ててください。", this);
            }

            if (_selector == null)
            {
                Debug.LogWarning($"[MROCKS] {nameof(IsdkBlockRaySource)}({name}) : _selectorSource が未設定か " +
                                 "ISelector ではありません。トリガーを取得できません。", this);
            }
        }

        private void OnEnable()
        {
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
            IsAvailable = false;
            IsOverUI = false;
            _trigger.Clear();
        }

        private void Update()
        {
            UpdateAvailability();

            if (!IsAvailable)
            {
                // 手持ちの RayInteractor が無効化されている間はトリガーを捨てる（立ちっぱなし防止の保険）。
                _trigger.Clear();
                IsOverUI = false;
                return;
            }

            // UI 上かどうかは UI レイヤへの Physics.Raycast で判定する。
            // RayInteractor.CollisionInfo は RayInteractable 専用で、選択状態に依存するため使えない。
            IsOverUI = Physics.Raycast(Ray, out _, _uiProbeDistance, _uiLayerMask);
        }

        // ------------------------------------------------------------------
        // IBlockRaySource
        // ------------------------------------------------------------------

        /// <inheritdoc />
        public bool ConsumeTrigger() => _trigger.Consume();

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        private void UpdateAvailability()
        {
            IsAvailable = _rayInteractor != null && _rayInteractor.isActiveAndEnabled;
        }

        private void Subscribe()
        {
            if (_subscribed || _selector == null) return;

            _selector.WhenSelected += OnSelected;
            _selector.WhenUnselected += OnUnselected;
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed) return;

            // 購読解除漏れは「破棄済みオブジェクトへのコールバック」になるため必ず両方を外す。
            if (_selector != null)
            {
                _selector.WhenSelected -= OnSelected;
                _selector.WhenUnselected -= OnUnselected;
            }

            _subscribed = false;
        }

        private void OnSelected()
        {
            // 立ち上がりエッジ。WhenSelected の後に必ず WhenUnselected が来る契約（ISelector）。
            _trigger.Set();
        }

        private void OnUnselected()
        {
            // 何もしない。次の WhenSelected まで待つ（押しっぱなしで連射しないため）。
        }

        // ------------------------------------------------------------------
        // テスト用の差し替え口
        // ------------------------------------------------------------------

        /// <summary>
        /// <c>ISelector</c> を後から注入する。ISDK の <c>InjectSelector</c> と同じ流儀。
        /// </summary>
        /// <remarks>
        /// シーン組み立てが無い EditMode テストで購読とトリガーの消費セマンティクスを検証するために
        /// <c>internal</c> で公開している（<c>InternalsVisibleTo("MROCKS.Tests.EditMode")</c>）。
        /// 本番コードからは呼ばない。
        /// </remarks>
        internal void InjectSelectorForTest(Oculus.Interaction.ISelector selector)
        {
            Unsubscribe();
            _selector = selector;
            Subscribe();
        }

        /// <summary>購読中か（テスト用）。</summary>
        internal bool IsSubscribedForTest => _subscribed;

        /// <summary>
        /// EditMode では <c>Awake</c> / <c>OnEnable</c> / <c>OnDisable</c> が呼ばれないため、
        /// テストから同じ本体を明示的に走らせる（<c>[ExecuteAlways]</c> を付けて実行時挙動を変えないため）。
        /// </summary>
        internal void SimulateAwakeAndEnableForTest()
        {
            Awake();
            OnEnable();
        }

        /// <summary>テスト用。実際の <c>OnDisable</c> 本体を走らせる（購読解除の検証）。</summary>
        internal void SimulateDisableForTest() => OnDisable();

        /// <summary>テスト用。実際の <c>OnEnable</c> 本体を走らせる（再購読の検証）。</summary>
        internal void SimulateEnableForTest() => OnEnable();

    }
}
