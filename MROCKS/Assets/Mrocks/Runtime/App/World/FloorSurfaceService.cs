namespace Mrocks.App.World
{
    using UnityEngine;
    using Mrocks.App.UI;
    using Mrocks.Core.Grid;
    using Mrocks.Platform;

    /// <summary>
    /// 床の供給元を保持し、グリッドと配置可否へ配信する。設計 03 §1.6.4。T21-4。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>薄い層にする。</b>床の取得（MRUK）は <see cref="IFloorSurfaceProvider"/> の実装側
    /// （Quest では <c>MrukFloorSurfaceProvider</c>）にあり、このクラスは MRUK も
    /// <c>MROKS.Platform.Quest</c> も知らない（<c>AppRoot</c> と同じ流儀。設計 01 §5.7）。
    /// </para>
    /// <para>
    /// <b>フォールバックの「知らせ」を 1 回だけ出す責任を持つ。</b>
    /// 検出成功 → フォールバック → 検出成功 と何度も切り替わるとトーストが連発するので、
    /// <see cref="FloorSurfaceStatus"/> が<b>変わったときだけ</b>知らせる
    /// （<see cref="NotifyOnStatusChanged"/> / 不変条件 I45）。
    /// </para>
    /// <para>
    /// <b>provider が未設定でも動く。</b>その場合は <see cref="FloorRegion.Fallback"/> を作って
    /// 「この環境では床検出が使えません」を知らせる（<c>LogWarning</c> 1 回）。
    /// 床が無くてもアプリはフル機能で動く（ユーザー決定 2026-11-30）。
    /// </para>
    /// <para>
    /// <b><see cref="Floor"/> は「無効な床」を返さない。</b>provider が契約（I44）に反して
    /// 無効な <see cref="FloorRegion"/> を返したら、このクラスが
    /// <see cref="FloorRegion.Fallback"/> に差し替えて <see cref="FloorSurfaceStatus.Fallback"/> として配信する
    /// （受け取る側の番人）。
    /// </para>
    /// <para>
    /// <b>例外を投げない。</b>床は「あると嬉しい」情報で、無い場合の経路が必ず存在する
    /// （<see cref="FloorRegion.Fallback"/>）。ここで投げるとグリッドも配置も道連れになる。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(ExecutionOrder)]
    public sealed class FloorSurfaceService : MonoBehaviour
    {
        /// <summary>設計 01 §8 の実行順（-420）。<c>AppRoot</c>（-450）の後・ルーター（-400）の前。</summary>
        public const int ExecutionOrder = -420;

        [Header("供給元（interface 越し）")]
        [SerializeField, Oculus.Interaction.Interface(typeof(IFloorSurfaceProvider)),
         Tooltip("床の供給元。Quest では MrukFloorSurfaceProvider")]
        private Object _providerSource;

        [Header("足下フォールバック")]
        [SerializeField, Tooltip("足下フォールバックの基準。未設定なら CenterEyeAnchor を名前で探す")]
        private Transform _feetReference;

        [SerializeField, Tooltip("状態が変わったときだけ知らせる（トーストの連発を防ぐ。I45）")]
        private bool _notifyOnStatusChanged = true;

        /// <summary>配置可否の判定が参照する現在の床（必ず非 null・必ず <see cref="FloorRegion.IsValid"/>）。</summary>
        public FloorRegion Floor { get; private set; }

        /// <summary>現在の状態（トーストの文言に使う）。</summary>
        public FloorSurfaceStatus Status { get; private set; }

        /// <summary>状態の理由（診断ログ用）。</summary>
        public string Reason { get; private set; } = string.Empty;

        /// <summary>届いたスナップショットの数（テスト・診断用）。</summary>
        public int ReceivedCount { get; private set; }

        /// <summary>トーストを出した回数（テスト用）。</summary>
        public int NotifiedCount { get; private set; }

        /// <summary>
        /// provider を差し込む（テスト・実行時）。<b>購読はここで張り直す</b>（二重購読しない）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>ここで取り直しはしない</b>（<see cref="RefreshNow"/> の責務）。
        /// 起動時の初回取得は <c>Start</c>（＝全 <c>Awake</c> の後）に 1 回だけ行う。
        /// ここで取り直すと、<c>Awake</c> から呼ばれた直後に <c>Start</c> でもう一度走り、
        /// 「同じ床を二度配信する」経路ができる。
        /// </para>
        /// <para>
        /// <b><c>null</c> を渡されたら足下フォールバックを配信する。</b>provider が消えた場面で
        /// <see cref="Floor"/> を null のままにしない（受け取る側に null チェックを強いない）。
        /// </para>
        /// </remarks>
        public void SetProvider(IFloorSurfaceProvider provider, Transform feetReference)
        {
            UnsubscribeProvider();

            _provider = provider;
            if (feetReference != null) _feetReference = feetReference;

            if (_provider == null)
            {
                PublishFallback(FloorSurfaceStatus.Unavailable, "provider が未設定");
                return;
            }

            SubscribeProvider();
        }

        /// <summary>今すぐ取り直して配信する（起動時・原点再設定の直後）。<b>例外を投げない。</b></summary>
        public void RefreshNow()
        {
            if (_provider == null)
            {
                // provider が居ない = 足下フォールバック（Awake で既に配信済みなら何もしない）。
                PublishFallback(FloorSurfaceStatus.Unavailable, "provider が未設定");
                return;
            }

            _provider.Refresh();

            // provider の Refresh は Changed を経由して Apply を呼ぶが、
            // 指紋が変わらないと発火しない。起動直後の初回だけは必ず配信したいので、
            // 現在の Snapshot を直接読んで適用する（Apply は同じ指紋なら何もしない）。
            Apply(_provider.Current);
        }

        /// <summary>床が変わったときに発火する（グリッドと配置がこれを購読する）。</summary>
        public event System.Action<FloorRegion> FloorChanged;

        /// <summary>トーストで知らせるための文言。空文字なら何も出さない。</summary>
        public event System.Action<string> NotifyRequested;

        /// <summary>provider（未設定なら null）。</summary>
        public IFloorSurfaceProvider Provider => _provider;

        /// <summary>直近に配信した指紋（同じ床を二度配信しないため）。</summary>
        private int _lastFingerprint = int.MinValue;

        /// <summary>「状態が変わった」の基準にする直前の状態。</summary>
        private FloorSurfaceStatus _lastStatus = FloorSurfaceStatus.Detected;

        /// <summary>購読中の provider（解除先を間違えないため保持）。</summary>
        private IFloorSurfaceProvider _provider;

        private bool _subscribed;
        private bool _loggedNoProvider;

        // ------------------------------------------------------------------
        // Unity ライフサイクル
        // ------------------------------------------------------------------

        private void Awake()
        {
            if (_feetReference == null) _feetReference = FindCenterEyeAnchor();

            // provider は interface 越しのシリアライズ参照。Scene 側で未設定でも落ちない。
            if (_provider == null) _provider = _providerSource as IFloorSurfaceProvider;

            if (_provider == null)
            {
                // 1 回だけ。床が無いのは正常系なので LogError にはしない（IOcclusionProvider と同じ判断）。
                if (!_loggedNoProvider)
                {
                    _loggedNoProvider = true;
                    Debug.LogWarning(
                        "[MROCKS] FloorSurfaceService: IFloorSurfaceProvider が未設定です。" +
                        $"足下（±{FloorRegion.FallbackHalfSizeMeters:0.#}m）で動作します。" +
                        "シーンに MrukFloorSurfaceProvider を置き、AppRoot から参照してください。");
                }

                PublishFallback(FloorSurfaceStatus.Unavailable, "provider が未設定");
                return;
            }

            SubscribeProvider();
        }

        private void Start() => RefreshNow();

        private void OnDestroy() => UnsubscribeProvider();

        // ------------------------------------------------------------------
        // 購読
        // ------------------------------------------------------------------

        private void SubscribeProvider()
        {
            if (_provider == null || _subscribed) return;

            _provider.Changed += OnProviderChanged;
            _subscribed = true;
        }

        private void UnsubscribeProvider()
        {
            if (!_subscribed) return;

            // 破棄された provider を触ると例外になり得るので、null でも解除を試みる。
            if (_provider != null) _provider.Changed -= OnProviderChanged;

            _subscribed = false;
        }

        /// <summary>provider の <see cref="IFloorSurfaceProvider.Changed"/>。<b>例外を外へ出さない。</b></summary>
        private void OnProviderChanged(FloorSurfaceSnapshot snapshot)
        {
            try
            {
                Apply(snapshot);
            }
            catch (System.Exception e)
            {
                // 床の配信で例外が出ても他の機能を止めない（グリッド・配置はフォールバックで動ける）。
                Debug.LogError(
                    $"[MROCKS] {nameof(FloorSurfaceService)} : 床の配信に失敗しました。" +
                    " 足下（±10m）のフォールバックで継続します。\n" + e);
            }
        }

        // ------------------------------------------------------------------
        // 配信
        // ------------------------------------------------------------------

        /// <summary>
        /// スナップショットを採用して配信する。同じ床（同じ指紋）なら何もしない。
        /// </summary>
        private void Apply(FloorSurfaceSnapshot snapshot)
        {
            // provider の Refresh が指紋で弾いた場合もここへ来る（RefreshNow 経由）。
            // Snapshot は値型なので「未設定」は Region が null かどうかで判定する。
            if (snapshot.Region == null)
            {
                PublishFallback(FloorSurfaceStatus.Unavailable, "スナップショットが無い");
                return;
            }

            if (snapshot.Fingerprint == _lastFingerprint) return;

            ReceivedCount++;

            FloorSurfaceStatus previousStatus = _lastStatus;
            FloorRegion region = snapshot.Region;
            FloorSurfaceStatus status = snapshot.Status;

            // 番人: 契約（I44）に反する無効な床はフォールバックへ差し替える。
            // 「検出済み」と名乗ったまま無効な床を配ると、配置可否が全拒否になる。
            if (!region.IsValid)
            {
                region = FloorRegion.Fallback(FeetPosition);
                status = FloorSurfaceStatus.Fallback;
            }

            _lastFingerprint = snapshot.Fingerprint;
            _lastStatus = status;

            Floor = region;
            Status = status;
            Reason = snapshot.Reason;

            FloorChanged?.Invoke(region);

            NotifyStatus(previousStatus, status);
        }

        /// <summary>
        /// 状態が<b>変わったときだけ</b>トーストの文言を流す（不変条件 I45）。
        /// </summary>
        private void NotifyStatus(FloorSurfaceStatus previous, FloorSurfaceStatus current)
        {
            if (!_notifyOnStatusChanged) return;

            // 検出済み → 検出済み は何もしない。文言表が空文字を返す経路も含めて 1 か所で判定する。
            string message = FloorStatusLabel.Describe(current, previous);
            if (string.IsNullOrEmpty(message)) return;

            NotifiedCount++;
            NotifyRequested?.Invoke(message);

            Debug.Log("[MROCKS] 床: " + message);
        }

        /// <summary>
        /// provider が無い / 契約違反のときの配信。<b><see cref="FloorSurfaceStatus"/> が変わったときだけ知らせる。</b>
        /// </summary>
        private void PublishFallback(FloorSurfaceStatus status, string reason)
        {
            FloorSurfaceStatus previous = _lastStatus;

            // 指紋は provider が居ないので「変わった」を自前で作る（同じ理由で連発しないよう理由も混ぜる）。
            int fingerprint = CombineFallbackFingerprint(status, reason);
            if (fingerprint == _lastFingerprint) return;

            _lastFingerprint = fingerprint;
            _lastStatus = status;

            Floor = FloorRegion.Fallback(FeetPosition);
            Status = status;
            Reason = reason;

            FloorChanged?.Invoke(Floor);
            NotifyStatus(previous, status);
        }

        /// <summary>provider 無し経路の指紋。理由が変わったときだけ再配信する。</summary>
        private static int CombineFallbackFingerprint(FloorSurfaceStatus status, string reason)
        {
            unchecked
            {
                int hash = (int)status * 397;
                hash ^= reason?.GetHashCode() ?? 0;
                // 0 は「未配信」の番兵として使わない（int.MinValue が未配信）。
                return hash;
            }
        }

        // ------------------------------------------------------------------
        // 補助
        // ------------------------------------------------------------------

        /// <summary>
        /// 足下（頭の XZ を y=0 へ落とした点）。未設定なら原点。
        /// </summary>
        /// <remarks>
        /// <b>ここは <see cref="GridFrame"/> を作らない。</b>用途は <see cref="FloorRegion.Fallback"/> の
        /// <b>XZ の中心</b>だけで、高さは <c>Fallback</c> が 0（tracking space の床）を入れる
        /// （設計 02 §2.1.2 (g) / I46）。ワールドの基準の高さは <c>GridFrame.Origin.y</c> が持つ。
        /// </remarks>
        private Vector3 FeetPosition
        {
            get
            {
                Transform reference = _feetReference != null ? _feetReference : FindCenterEyeAnchor();
                if (reference == null) return Vector3.zero;

                Vector3 position = reference.position;
                return new Vector3(position.x, 0f, position.z);
            }
        }

        /// <summary><c>CenterEyeAnchor</c> を名前で探す（<c>AppRoot</c> / <c>UIFollow</c> と同じ流儀）。</summary>
        private static Transform FindCenterEyeAnchor()
        {
            GameObject anchor = GameObject.Find("/OVRCameraRig/TrackingSpace/CenterEyeAnchor");
            return anchor != null ? anchor.transform : null;
        }

#if UNITY_EDITOR
        /// <summary>テスト用: 足下の基準を差し替える（シーンを組み立てずに検証する）。</summary>
        internal void SetFeetReferenceForTest(Transform feetReference) => _feetReference = feetReference;

        /// <summary>テスト用: スナップショットを直接適用する（provider を経由しない）。</summary>
        internal void ApplyForTest(FloorSurfaceSnapshot snapshot) => Apply(snapshot);

        /// <summary>テスト用: 直近に配信した指紋（同じ床を二度配信していないことの検証）。</summary>
        internal int LastFingerprintForTest => _lastFingerprint;
#endif
    }
}
