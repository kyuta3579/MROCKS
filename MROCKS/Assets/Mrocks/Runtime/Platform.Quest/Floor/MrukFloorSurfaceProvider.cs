namespace Mrocks.Platform.Quest.Floor
{
    using System;
    using System.Collections.Generic;
    using UnityEngine;
    using Mrocks.Core.Grid;
    using Mrocks.Platform;
    using Meta.XR.MRUtilityKit;

    /// <summary>
    /// MRUK の床アンカーから床ポリゴンを得て <see cref="IFloorSurfaceProvider"/> に適合させる。
    /// 設計 01 §5.8.3。T20-6。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>MRUK の room / anchor は読むだけ</b>（削除・変更しない。<c>findings.md</c> §27.2 の
    /// 公式ドキュメントの指示）。
    /// </para>
    /// <para>
    /// <b>MRUK の型に依存するのはこのクラスだけ。</b><c>MROCKS.App</c> / <c>MROCKS.Core</c> は
    /// MRUK を知らない（<see cref="MrukFloorSelectionPlanner"/> と
    /// <see cref="MrukFloorGeometryMapper"/> は MRUK 非依存）。
    /// </para>
    /// <para>
    /// <b>購読は <c>SceneLoadedEvent</c> と <c>RoomUpdatedEvent</c> の 2 つだけ。</b>
    /// 毎フレーム <see cref="Refresh"/> を回さない（MRUK の <c>PlaneBoundary2D</c> は数十点の配列なので、
    /// 毎フレーム変換すると無駄）。
    /// </para>
    /// <para>
    /// <b><c>MRUK.EnableWorldLock = false</c> を実行時に書く（設計 01 §5.8.5）。</b>
    /// World Locking が <c>TrackingSpace</c> を毎フレーム書き換えると
    /// <c>CenterEyeAnchor</c> のワールド座標が動き、<see cref="GridFrame.Origin"/> が
    /// 保存時の現実の点とずれる（ワールド全体が平行移動する）。
    /// <b><c>MRUK.prefab</c> のアセットは書き換えない</b>（<c>Library/PackageCache/</c> 配下は
    /// 読み取り専用。<see cref="MRUK.EnableWorldLock"/> は public フィールドなので実行時に代入できる）。
    /// </para>
    /// <para>
    /// <b>実行順 <c>-500</c>（設計 01 §8）。</b><c>AppRoot</c>（-450）より先に World Locking を
    /// 止めないと、起動直後の <c>CenterEyeAnchor</c> が動いて <see cref="GridFrame.Origin"/> がずれる。
    /// <b><c>Awake</c> では <c>MRUK.Instance</c> を触らない</b>（<c>MRUK</c> の <c>Awake</c> が
    /// 走る前かもしれない）。Unity は全 <c>Awake</c> の後に <c>Start</c> を実行するので、
    /// <c>Start</c> なら <c>MRUK.Instance</c> が入っている（<c>MRUK.cs</c> L585 で実読）。
    /// </para>
    /// <para>
    /// <b><c>MRUK.IsSupported</c> は SDK 209 に存在しない（実測 0 件）。</b>
    /// 公式ドキュメントは <c>MRUK.IsSupported</c> の確認を推奨しているが、このバージョンの
    /// ソースには無い。したがって <c>MRUK.Instance != null</c> を「MRUK が居るか」の判定に使う
    /// （設計 01 §5.8.3 の注記 / <c>findings.md</c> §28.2）。
    /// </para>
    /// <para>
    /// <b><see cref="Refresh"/> と <see cref="Current"/> は例外を投げない。</b>
    /// 未初期化・床なしなら <see cref="FloorRegion.Fallback"/>（足下 ±10m）を返す
    /// （設計 03 §7 の I44）。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(ExecutionOrder)]
    public sealed class MrukFloorSurfaceProvider : MonoBehaviour, IFloorSurfaceProvider
    {
        /// <summary>設計 01 §8 の実行順（-500）。<c>AppRoot</c>（-450）より先。</summary>
        public const int ExecutionOrder = -500;

        /// <summary>
        /// 足下フォールバックの元にする Transform。未設定なら <c>CenterEyeAnchor</c> を名前で探す。
        /// </summary>
        [SerializeField, Tooltip("足下フォールバックの基準。未設定なら CenterEyeAnchor を名前で探す")]
        private Transform _feetReference;

        [SerializeField, Tooltip("MRUK が居ないときの警告を 1 回だけ出す")]
        private bool _logUnsupportedOnce = true;

        /// <summary>MRUK の Change を購読したか（二重購読の防止・診断用）。</summary>
        public bool IsSubscribed { get; private set; }

        /// <summary>World Locking を無効化する代入を行ったか（診断用）。</summary>
        public bool DidDisableWorldLock { get; private set; }

        /// <summary>最後に検出した床アンカーのワールド位置（診断用）。検出していなければ <c>Vector3.zero</c>。</summary>
        public Vector3 LastFloorAnchorPosition { get; private set; }

        /// <summary>最後に採用した床アンカーの輪郭の点数（診断用）。</summary>
        public int LastFloorBoundaryPointCount { get; private set; }

        /// <summary><see cref="Refresh"/> を呼ばれた回数（診断用）。</summary>
        public int RefreshCount { get; private set; }

        /// <inheritdoc />
        public FloorSurfaceSnapshot Current { get; private set; }

        /// <inheritdoc />
        /// <remarks>
        /// <b><c>MRUK.IsSupported</c> ではなく <c>MRUK.Instance != null</c></b>
        /// （SDK 209 に <c>MRUK.IsSupported</c> は存在しない。実測）。
        /// </remarks>
        public bool IsSupported => MRUK.Instance != null;

        /// <inheritdoc />
        public event Action<FloorSurfaceSnapshot> Changed;

        private MRUK _mruk;
        private bool _loggedUnsupported;
        private bool _started;

        /// <summary>
        /// 次の <c>LateUpdate</c> で <see cref="Refresh"/> する予約。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>イベントの中で直接 <see cref="Refresh"/> しない理由（実測で確定した挙動）:</b>
        /// <c>MRUK.InitializeScene()</c> は <c>SceneLoadedEvent.Invoke()</c> を呼んだ<b>後</b>に
        /// <c>IsInitialized = true</c> を代入する（<c>MRUK.cs</c> L342–354）。
        /// したがってハンドラの中で取り直すと <c>IsInitialized == false</c> を観測し、
        /// <b>「MRUK が未初期化」のフォールバックのまま固まる</b>（Play Mode で実測）。
        /// </para>
        /// <para>
        /// 1 フレーム遅らせれば <c>IsInitialized</c> が立っている。MRUK の配列変換は数十点なので、
        /// 1 フレーム遅れても実害はない。
        /// </para>
        /// </remarks>
        private bool _refreshRequested;

        // ------------------------------------------------------------------
        // Unity ライフサイクル
        // ------------------------------------------------------------------

        private void Awake()
        {
            if (_feetReference == null) _feetReference = FindCenterEyeAnchor();

            // MRUK.Instance は **触らない**（MRUK の Awake が走る前かもしれない）。
            // 起動直後に Current を読まれても null を返さないよう、足下フォールバックを入れておく。
            Current = FloorSurfaceSnapshot.Fallback(FeetPosition, "MRUK が未初期化");
        }

        private void Start()
        {
            _started = true;
            SubscribeToMruk();
            Refresh();
        }

        private void OnDestroy() => UnsubscribeFromMruk();

        /// <summary>
        /// 予約された <see cref="Refresh"/> を 1 フレーム遅らせて実行する。
        /// </summary>
        /// <remarks>
        /// <c>MRUK.InitializeScene()</c> が <c>SceneLoadedEvent</c> を発火した<b>後</b>に
        /// <c>IsInitialized = true</c> を代入するため、イベントハンドラの中で取り直すと
        /// 未初期化のまま観測してしまう（<c>MRUK.cs</c> L342–354 を実読）。
        /// </remarks>
        private void LateUpdate()
        {
            if (!_refreshRequested) return;
            _refreshRequested = false;
            Refresh();
        }

        // ------------------------------------------------------------------
        // IFloorSurfaceProvider
        // ------------------------------------------------------------------

        /// <inheritdoc />
        public void Refresh()
        {
            RefreshCount++;

            FloorSurfaceSnapshot previous = Current;
            FloorSurfaceSnapshot next = BuildSnapshot();

            Current = next;

            // **指紋が変わったときだけ**発火する（I41 / 設計 03 §1.6.5.3）。
            if (next.Fingerprint == previous.Fingerprint) return;

            Changed?.Invoke(next);
        }

        // ------------------------------------------------------------------
        // MRUK の読み取り
        // ------------------------------------------------------------------

        /// <summary>
        /// MRUK から <see cref="MrukFloorSelectionPlanner.Input"/> を組み立て、判定して
        /// スナップショットにする。<b>例外を投げない。</b>
        /// </summary>
        private FloorSurfaceSnapshot BuildSnapshot()
        {
            Vector3 feet = FeetPosition;

            try
            {
                EnsureWorldLockDisabled();

                MRUK mruk = MRUK.Instance;
                MrukFloorSelectionPlanner.Input input = BuildInput(mruk, feet);

                MrukFloorSelectionPlanner.Result result = MrukFloorSelectionPlanner.Decide(input);

                if (!result.IsDetected)
                {
                    LogUnsupportedOnce(result.Status, result.Reason);
                    return new FloorSurfaceSnapshot(
                        FloorRegion.Fallback(feet),
                        result.Status,
                        result.Reason);
                }

                MrukFloorSelectionPlanner.Candidate candidate = input.Floors[result.SelectedIndex];
                var region = FloorRegion.Create(candidate.AnchorPosition.y, candidate.WorldBoundaryXZ);

                // provider の契約（設計 03 §7 の I44）: Detected でも無効な床は Detected として返さない。
                // 「無効な床」を Fallback で置き換えるのは呼び出し側（FloorSurfaceService）の責務だが、
                // provider 自身が無効と知っているなら Status を Fallback に落とし、**嘘をつかない**
                // （Status = Detected で無効な Region を返すと、購読側は「検出済み」と表示してしまう）。
                if (!region.IsValid)
                {
                    return new FloorSurfaceSnapshot(
                        FloorRegion.Fallback(feet),
                        FloorSurfaceStatus.Fallback,
                        "床アンカーの輪郭が無効（非有限値のみ）");
                }

                LastFloorAnchorPosition = candidate.AnchorPosition;
                LastFloorBoundaryPointCount = candidate.WorldBoundaryXZ?.Count ?? 0;

                return new FloorSurfaceSnapshot(region, FloorSurfaceStatus.Detected);
            }
            catch (Exception exception)
            {
                // MRUK の内部エラー等。**アプリを止めない**（設計 01 §5.8.3 の「例外」行）。
                Debug.LogWarning(
                    $"[MROCKS] 床の取得に失敗しました。足下（±10m）で動作します: {exception.GetType().Name}: {exception.Message}");

                return new FloorSurfaceSnapshot(
                    FloorRegion.Fallback(feet),
                    FloorSurfaceStatus.Fallback,
                    $"例外: {exception.GetType().Name}");
            }
        }

        /// <summary>MRUK から判定用の入力を組み立てる（MRUK 未初期化でも落ちない）。</summary>
        private MrukFloorSelectionPlanner.Input BuildInput(MRUK mruk, Vector3 feet)
        {
            var feetXZ = new Vector2(feet.x, feet.z);

            if (mruk == null)
            {
                return new MrukFloorSelectionPlanner.Input(
                    mrukPresent: false,
                    mrukInitialized: false,
                    roomPresent: false,
                    floors: Array.Empty<MrukFloorSelectionPlanner.Candidate>(),
                    feetXZ: feetXZ);
            }

            if (!mruk.IsInitialized)
            {
                return new MrukFloorSelectionPlanner.Input(
                    mrukPresent: true,
                    mrukInitialized: false,
                    roomPresent: false,
                    floors: Array.Empty<MrukFloorSelectionPlanner.Candidate>(),
                    feetXZ: feetXZ);
            }

            MRUKRoom room = mruk.GetCurrentRoom();
            if (room == null)
            {
                return new MrukFloorSelectionPlanner.Input(
                    mrukPresent: true,
                    mrukInitialized: true,
                    roomPresent: false,
                    floors: Array.Empty<MrukFloorSelectionPlanner.Candidate>(),
                    feetXZ: feetXZ);
            }

            return new MrukFloorSelectionPlanner.Input(
                mrukPresent: true,
                mrukInitialized: true,
                roomPresent: true,
                floors: BuildCandidates(room),
                feetXZ: feetXZ);
        }

        /// <summary>
        /// 部屋の床候補を集める（優先 3: <c>FloorAnchors</c> が空なら <c>GetRoomOutline()</c> を使う）。
        /// </summary>
        /// <remarks>
        /// <b>GetRoomOutline() は 1 床のときしか中身を返さない</b>（<c>MRUKRoom.cs</c> L895–900）。
        /// <c>FloorAnchors</c> が空のときだけの救済経路にする。
        /// </remarks>
        private static IReadOnlyList<MrukFloorSelectionPlanner.Candidate> BuildCandidates(MRUKRoom room)
        {
            List<MRUKAnchor> floorAnchors = room.FloorAnchors;
            if (floorAnchors != null && floorAnchors.Count > 0)
            {
                var candidates = new List<MrukFloorSelectionPlanner.Candidate>(floorAnchors.Count);
                for (int i = 0; i < floorAnchors.Count; i++)
                {
                    MRUKAnchor anchor = floorAnchors[i];
                    if (anchor == null) continue;

                    Vector2[] boundary = MrukFloorGeometryMapper.ToWorldBoundaryXZ(
                        anchor.transform,
                        anchor.PlaneBoundary2D);

                    candidates.Add(new MrukFloorSelectionPlanner.Candidate(anchor.transform.position, boundary));
                }

                return candidates;
            }

            // 優先 3: 床アンカーが無ければ部屋の輪郭（1 床のときだけ非空）。
            List<Vector3> outline = room.GetRoomOutline();
            if (outline == null || outline.Count < 3) return Array.Empty<MrukFloorSelectionPlanner.Candidate>();

            var outlineXZ = new Vector2[outline.Count];
            float height = outline[0].y;
            for (int i = 0; i < outline.Count; i++) outlineXZ[i] = new Vector2(outline[i].x, outline[i].z);

            return new[]
            {
                new MrukFloorSelectionPlanner.Candidate(new Vector3(0f, height, 0f), outlineXZ)
            };
        }

        /// <summary>
        /// <c>MRUK.EnableWorldLock = false</c> を 1 回だけ書く（設計 01 §5.8.5）。
        /// </summary>
        /// <remarks>
        /// <b><c>MRUK.prefab</c> の値を書き換えない。</b><c>EnableWorldLock</c> は public フィールドなので
        /// 実行時の代入で足りる。<c>MRUK.Instance</c> がまだ居なければ何もしない
        /// （次の <see cref="Refresh"/> で再試行する）。
        /// </remarks>
        private void EnsureWorldLockDisabled()
        {
            MRUK mruk = MRUK.Instance;
            if (mruk == null) return;

            if (!mruk.EnableWorldLock)
            {
                // 既に false（Editor で手動設定済み等）。代入は不要だが「済み」として記録する。
                DidDisableWorldLock = true;
                return;
            }

            mruk.EnableWorldLock = false;
            DidDisableWorldLock = true;

            Debug.Log(
                "[MROCKS] MRUK.EnableWorldLock を false にしました。" +
                "World Locking が TrackingSpace を動かすと GridFrame.Origin が保存時の現実の点とずれ、" +
                "ワールド全体が平行移動するためです（設計 01 §5.8.5）。");
        }

        // ------------------------------------------------------------------
        // 購読
        // ------------------------------------------------------------------

        /// <summary>
        /// 床が変わり得る MRUK のイベントを購読する。<b>二重購読しない。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>購読する 3 つと、その理由:</b> 設計 01 §5.8.3 は「<c>SceneLoadedEvent</c> と
        /// <c>RoomUpdatedEvent</c> の 2 つだけ」と書くが、実装指示（<c>docs/04</c> T20-6）は
        /// <c>SceneLoadedEvent</c> と <c>RoomCreatedEvent</c> を挙げている。
        /// <b>どちらも取りこぼさないよう 3 つ購読する</b>（<c>RoomCreatedEvent</c> は
        /// シーンキャプチャから部屋が作られた直後の 1 回、<c>RoomUpdatedEvent</c> は
        /// アンカーの追加・削除のたび）。
        /// </para>
        /// <para>
        /// <b>二重に発火しても問題ない:</b> <see cref="Refresh"/> は
        /// <see cref="FloorSurfaceSnapshot.Fingerprint"/> を比べ、変わったときだけ
        /// <see cref="Changed"/> を出す（設計 03 §7 の I41）。
        /// </para>
        /// <para>
        /// <b>毎フレームのポーリングはしない。</b>MRUK の <c>PlaneBoundary2D</c> は数十点の配列なので、
        /// 毎フレーム変換すると無駄（設計 01 §5.8.3）。
        /// </para>
        /// </remarks>
        private void SubscribeToMruk()
        {
            MRUK mruk = MRUK.Instance;
            if (mruk == null) return;
            if (IsSubscribed && ReferenceEquals(_mruk, mruk)) return;

            UnsubscribeFromMruk();

            _mruk = mruk;
            _mruk.SceneLoadedEvent.AddListener(OnMrukChanged);
            _mruk.RoomCreatedEvent.AddListener(OnMrukRoomChanged);
            _mruk.RoomUpdatedEvent.AddListener(OnMrukRoomChanged);
            IsSubscribed = true;
        }

        /// <summary><b>必ず解除する</b>（破棄された MonoBehaviour を UnityEvent が呼ぶと例外になる）。</summary>
        private void UnsubscribeFromMruk()
        {
            if (_mruk != null)
            {
                _mruk.SceneLoadedEvent.RemoveListener(OnMrukChanged);
                _mruk.RoomCreatedEvent.RemoveListener(OnMrukRoomChanged);
                _mruk.RoomUpdatedEvent.RemoveListener(OnMrukRoomChanged);
            }

            _mruk = null;
            IsSubscribed = false;
        }

        private void OnMrukChanged() => HandleMrukChanged();

        private void OnMrukRoomChanged(MRUKRoom room) => HandleMrukChanged();

        /// <summary>
        /// MRUK の変更を拾って取り直す。<b>1 フレーム遅らせる</b>（<see cref="LateUpdate"/> を参照）。
        /// </summary>
        /// <remarks>
        /// <b><c>SceneLoadedEvent</c> は <c>IsInitialized</c> が立つ前に発火する</b>ので、
        /// ここで直接 <see cref="Refresh"/> してはいけない。
        /// </remarks>
        private void HandleMrukChanged()
        {
            if (!_started) return;

            // MRUK が入れ替わった（シーン再読み込み等）なら購読を張り直す。
            if (!ReferenceEquals(_mruk, MRUK.Instance)) SubscribeToMruk();

            _refreshRequested = true;
        }

        // ------------------------------------------------------------------
        // 補助
        // ------------------------------------------------------------------

        /// <summary>
        /// 足下（頭の XZ を y=0 へ落とした点）。未設定なら原点。
        /// </summary>
        /// <remarks>
        /// <b>ここは <see cref="Mrocks.Core.Grid.GridFrame"/> を作らない。</b>用途は
        /// <see cref="Mrocks.Core.Grid.FloorRegion.Fallback"/> の <b>XZ の中心</b>だけで、
        /// 高さは <c>Fallback</c> が 0（tracking space の床）を入れる（設計 02 §2.1.2 (g) / I46）。
        /// ワールドの基準の高さは <c>GridFrame.Origin.y</c> が持つ（Phase 23）。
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

        /// <summary>
        /// <c>CenterEyeAnchor</c> を名前で探す。
        /// </summary>
        /// <remarks>
        /// <b>シーン参照で配線するのが本筋だが、未設定でも動くようにする。</b>
        /// <c>PanelView</c> / <c>UIFollow</c> / <c>AppRoot</c> が同じ解決をしているので、
        /// 同じ流儀（絶対パスで探す）を踏襲する。
        /// </remarks>
        private static Transform FindCenterEyeAnchor()
        {
            GameObject anchor = GameObject.Find("/OVRCameraRig/TrackingSpace/CenterEyeAnchor");
            return anchor != null ? anchor.transform : null;
        }

        /// <summary>「使えない」ことを 1 回だけ知らせる（ログ汚染を避ける）。</summary>
        private void LogUnsupportedOnce(FloorSurfaceStatus status, string reason)
        {
            if (!_logUnsupportedOnce || _loggedUnsupported) return;
            if (status == FloorSurfaceStatus.Detected) return;

            _loggedUnsupported = true;

            if (status == FloorSurfaceStatus.Unavailable)
            {
                Debug.LogWarning(
                    "[MROCKS] このシーンには MRUK がありません。床検出は使えませんが、" +
                    $"足下（±{FloorRegion.FallbackHalfSizeMeters:0.#}m）に配置できます（{reason}）。");
                return;
            }

            // Fallback は「まだ検出できていない」だけなので、起動直後は正常。
            Debug.Log(
                $"[MROCKS] 床が未検出です。足下（±{FloorRegion.FallbackHalfSizeMeters:0.#}m）に配置できます（{reason}）。");
        }

#if UNITY_EDITOR
        /// <summary>テスト用: 足下の基準を差し替える（シーンを組み立てずに検証する）。</summary>
        internal void SetFeetReferenceForTest(Transform feetReference) => _feetReference = feetReference;

        /// <summary>テスト用: 「Start 済み」の状態を作る（EditMode では Start が走らない）。</summary>
        internal void MarkStartedForTest()
        {
            _started = true;
            SubscribeToMruk();
        }

        /// <summary>テスト用: 現在のスナップショットを組み立てる（<see cref="Refresh"/> の副作用なし）。</summary>
        internal FloorSurfaceSnapshot BuildSnapshotForTest() => BuildSnapshot();

        /// <summary>テスト用: 購読を解除する。</summary>
        internal void UnsubscribeForTest() => UnsubscribeFromMruk();
#endif
    }
}
