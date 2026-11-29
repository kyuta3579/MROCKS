namespace Mrocks.App.Interaction
{
    using UnityEngine;
    using Mrocks.App.World;
    using Mrocks.Core.Contracts;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using Mrocks.Core.Session;
    using Mrocks.Core.Spec;

    /// <summary>
    /// 右手レイでブロックを配置 / 削除する。設計 03 §1.6 の 1 フレーム手順。
    /// </summary>
    /// <remarks>
    /// <para>手順（設計 03 §1.6。このクラスは 3〜7 を担当する）:</para>
    /// <list type="number">
    /// <item><description><c>ActivePrimary</c> を取得。null ならプレビュー非表示で終了</description></item>
    /// <item><description><c>IsOverUI</c> が true ならプレビュー非表示で終了</description></item>
    /// <item><description><c>RaycastHit</c> を取得（コライダー → 床平面 → 空中の順）</description></item>
    /// <item><description><c>cell = GridSnapper.SnapMinCell(frame, hitPoint + normal * ε, clampToFloor: true)</c></description></item>
    /// <item><description>プレビューを更新</description></item>
    /// <item><description><c>router.TryConsumePlacementTrigger</c> が true なら配置 / 削除</description></item>
    /// </list>
    /// <para>
    /// <b>トリガーの意味は <see cref="Mode"/> が決める（ユーザー決定 2026-11-29）。</b>
    /// <c>wants.md</c> の中核操作は「積み上げ」なので、<b>配置モードでは既存ブロックに当たっても
    /// 削除しない</b>。当たった面の隣のセルへ置く。削除はパレットで「削除」を選んだときだけ
    /// （旧実装は常に削除で、積むと既存ブロックが消えた = レビュー B-2）。
    /// </para>
    /// <para>
    /// <b>判定は <see cref="BlockPlacementPlanner"/>（純ロジック）に追い出してある。</b>
    /// このクラスは「物理クエリ」「セッションへの反映」「プレビューの駆動」だけを行う。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(ExecutionOrder)]
    public sealed class BlockPlacementController : MonoBehaviour
    {
        /// <summary>設計 01 §8。ルーター（-400）の後。</summary>
        public const int ExecutionOrder = -200;

        [Header("参照")]
        [SerializeField, Tooltip("右手レイのルーター。未設定ならシーン内から探す")]
        private BlockRayRouter _router;

        [SerializeField, Tooltip("編集中のワールド。Phase 4-C の UI が Session プロパティ経由で設定する")]
        private WorldSession _session;

        [SerializeField, Tooltip("プレビュー。未設定ならシーン内から探す")]
        private BlockPreviewVisual _preview;

        [SerializeField, Tooltip("ワールドの描画。未設定ならシーン内から探す")]
        private WorldRenderer _worldRenderer;

        [Header("現在のブロック（Phase 4-C のパレット UI が更新する）")]
        [SerializeField, Tooltip("X 軸のセル数（0.5m 刻み）")]
        private int _currentSizeX = BlockSpec.MinCellsPerAxis;

        [SerializeField, Tooltip("Y 軸のセル数（0.5m 刻み）")]
        private int _currentSizeY = BlockSpec.MinCellsPerAxis;

        [SerializeField, Tooltip("Z 軸のセル数（0.5m 刻み）")]
        private int _currentSizeZ = BlockSpec.MinCellsPerAxis;

        [SerializeField, Tooltip("色")]
        private BlockColorId _currentColor = BlockColorId.Green;

        [SerializeField, Range(BlockSpec.MinAlphaPercent, BlockSpec.MaxAlphaPercent), Tooltip("透明度（%）")]
        private int _currentAlphaPercent = BlockSpec.MaxAlphaPercent;

        [Header("挙動")]
        [SerializeField, Tooltip("配置・削除を有効にするか")]
        private bool _isEnabled = true;

        [SerializeField, Tooltip("トリガーの意味。パレットのモードトグルが切り替える")]
        private PlacementMode _mode = PlacementMode.Place;

        [SerializeField, Tooltip("削除を許可するか（ユーザー承認済み）")]
        private bool _allowDeletion = true;

        [SerializeField, Tooltip("配置レイの最大距離(m)")]
        private float _placementMaxDistance = 6f;

        [SerializeField, Tooltip("操作ログを出すか")]
        private bool _logOperations = true;

        [SerializeField, Tooltip("ブロックを配置できる最小距離(m)。これより近いヒットは無視する（設計 03 §4.5）")]
        private float _minimumPlacementDistance = 0.3f;

        private BlockData _spec;

        /// <summary>直近のフレームで決まった配置先（診断・テスト用）。</summary>
        public PlacementTarget LastTarget { get; private set; } = PlacementTarget.None;

        /// <summary>編集中のワールド。Phase 4-C の UI が設定する。</summary>
        public WorldSession Session
        {
            get => _session;
            set => _session = value;
        }

        /// <summary>
        /// 現在のブロック寸法（各軸のセル数）。UI が更新する。
        /// </summary>
        /// <remarks>
        /// <b>3 軸独立。</b><c>wants.md</c> は「直方体」なので立方体に限らない（ユーザー決定 2026-11-29）。
        /// 旧 <c>CurrentSizeCells: int</c>（1 辺）は削除した。各軸は
        /// <see cref="BlockSpec.MinCellsPerAxis"/>..<see cref="BlockSpec.MaxCellsPerAxis"/> にクランプする。
        /// </remarks>
        public Int3 CurrentSizeCells
        {
            get => new Int3(_currentSizeX, _currentSizeY, _currentSizeZ);
            set
            {
                Int3 clamped = ClampSize(value);
                _currentSizeX = clamped.X;
                _currentSizeY = clamped.Y;
                _currentSizeZ = clamped.Z;
            }
        }

        /// <summary>現在の色。UI が更新する。</summary>
        public BlockColorId CurrentColor
        {
            get => _currentColor;
            set => _currentColor = value;
        }

        /// <summary>現在の透明度（%）。UI が更新する。</summary>
        public int CurrentAlphaPercent
        {
            get => _currentAlphaPercent;
            set => _currentAlphaPercent = Mathf.Clamp(value, BlockSpec.MinAlphaPercent, BlockSpec.MaxAlphaPercent);
        }

        /// <summary>トリガーの意味（配置 / 削除）。パレットのモードトグルが更新する。</summary>
        public PlacementMode Mode
        {
            get => _mode;
            set => _mode = value;
        }

        /// <summary>配置・削除を受け付けるか。</summary>
        public bool IsEnabled
        {
            get => _isEnabled;
            set => _isEnabled = value;
        }

        /// <summary>現在の寸法・色・透明度から組み立てた <see cref="BlockData"/>（毎フレーム使い回さない）。</summary>
        public BlockData CurrentSpec
        {
            get
            {
                _spec ??= new BlockData();
                _spec.Cell = Int3.Zero;
                _spec.SizeCells = ClampSize(CurrentSizeCells);
                _spec.Color = _currentColor;
                _spec.AlphaPercent = Mathf.Clamp(
                    _currentAlphaPercent, BlockSpec.MinAlphaPercent, BlockSpec.MaxAlphaPercent);

                return _spec;
            }
        }

        // ------------------------------------------------------------------
        // Unity ライフサイクル
        // ------------------------------------------------------------------

        private void Awake()
        {
            ResolveReferences();
            MrocksLayers.WarnIfMissing();
        }

        private void Update()
        {
            ResolveReferences();

            if (!_isEnabled || _session?.World == null)
            {
                _preview?.Hide();
                LastTarget = PlacementTarget.None;
                return;
            }

            IBlockRaySource source = _router != null ? _router.ActivePrimary : null;

            // 手順 1: レイが無ければプレビュー非表示で終了。
            if (source == null)
            {
                _preview?.Hide();
                LastTarget = PlacementTarget.None;
                return;
            }

            // 手順 2: UI 操作を優先する。
            if (source.IsOverUI)
            {
                _preview?.Hide();
                LastTarget = PlacementTarget.None;
                return;
            }

            if (!BlockPlacementPlanner.IsRayUsable(source.Ray))
            {
                // 起動直後の未初期化レイ（Phase 4-A の懸念 2）。
                _preview?.Hide();
                LastTarget = PlacementTarget.None;
                return;
            }

            GridFrame frame = _session.World.Frame;

            // 手順 3: レイキャスト（コライダー → 床平面 → 空中は Planner が行う）。
            PlacementProbe probe = Probe(source.Ray);

            // 手順 4〜5: 配置先セルを決めてプレビューを更新する。
            BlockData spec = CurrentSpec;
            PlacementTarget target = BlockPlacementPlanner.Resolve(
                source.Ray, probe, frame, _mode, BlockPlacementPlanner.DefaultAirDistance);
            LastTarget = target;

            // 近すぎるヒットは無視する（Depth API の有効距離 0.2m 対策・設計 03 §4.5）。
            bool tooClose = target.Kind != PlacementTargetKind.None
                && target.Kind != PlacementTargetKind.Air
                && (target.Point - source.Ray.origin).sqrMagnitude
                   < _minimumPlacementDistance * _minimumPlacementDistance;

            if (tooClose) target = PlacementTarget.None;

            // 削除モードでは配置プレビューを出さない（「ここに置く」と誤解させない）。
            bool showPlacementPreview = target.HasPlacement && _mode == PlacementMode.Place;

            _preview?.Show(
                source,
                frame,
                spec,
                showPlacement: showPlacementPreview,
                placementCell: showPlacementPreview ? target.Cell : Int3.Zero);

            // 手順 6: トリガー。UI 上なら消費だけして false が返る（BlockRaySelector の責務）。
            if (!_router.TryConsumePlacementTrigger(out IBlockRaySource triggered) || triggered == null) return;

            if (tooClose || target.Kind == PlacementTargetKind.None)
            {
                if (_logOperations)
                {
                    Debug.Log($"[MROCKS] 配置先がありませんでした（source={triggered.SourceId} mode={_mode}）。");
                }

                return;
            }

            if (target.IsDeletion)
            {
                if (!_allowDeletion) return;
                TryRemove(target.ExistingBlockIndex);
                return;
            }

            TryPlace(target.Cell, spec);
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        private void TryPlace(Int3 cell, BlockData spec)
        {
            var block = new BlockData(cell, spec.SizeCells, spec.Color, spec.AlphaPercent);

            if (!_session.TryAddBlock(block, out string reason))
            {
                if (_logOperations) Debug.Log($"[MROCKS] 配置できません: {reason}");
                return;
            }

            if (_logOperations)
            {
                Debug.Log($"[MROCKS] 配置しました: cell={cell} size={block.SizeCells} color={block.Color} alpha={block.AlphaPercent}");
            }

            // 実機診断: 「どこに置いたか」を出す（描画側のログと突き合わせる）。
            Mrocks.App.Diagnostics.BlockRenderDiagnostics.ReportPlacement(
                cell, block.SizeCells, block.Color, block.AlphaPercent);

            _worldRenderer?.Render(_session.World);
        }

        private void TryRemove(int index)
        {
            int removedIndex = index;

            // 描画側の添字は Blocks の添字そのもの（WorldRenderPlanner が詰めずに保持する）。
            if (!_session.TryRemoveBlockAt(removedIndex))
            {
                if (_logOperations) Debug.Log($"[MROCKS] 削除できません: index={removedIndex}");
                return;
            }

            if (_logOperations) Debug.Log($"[MROCKS] 削除しました: index={removedIndex}");

            _worldRenderer?.Render(_session.World);
        }

        /// <summary>
        /// レイキャスト。<c>MrocksBlock</c> + <c>Default</c> のみ拾い、
        /// 当たったのが配置済みブロックなら添字と<b>面の法線</b>を返す（設計 03 §1.6 手順 4a）。
        /// </summary>
        /// <remarks>
        /// <b><c>hit.normal</c> を捨てない。</b>配置モードで「当たった面の隣」へ置くには法線が要る
        /// （上面に当たったら積み上がる）。向きの正規化は
        /// <see cref="BlockPlacementPlanner.FacingNormal"/> が行う。
        /// </remarks>
        private PlacementProbe Probe(Ray ray)
        {
            if (!Physics.Raycast(
                    ray,
                    out RaycastHit hit,
                    _placementMaxDistance,
                    MrocksLayers.PlacementHitMask,
                    QueryTriggerInteraction.Ignore))
            {
                return PlacementProbe.Miss;
            }

            BlockView view = hit.collider.GetComponentInParent<BlockView>();
            if (view != null && view.SourceIndex >= 0)
            {
                return PlacementProbe.Block(hit.point, hit.normal, view.SourceIndex);
            }

            return PlacementProbe.Surface(hit.point, hit.normal);
        }

        private void ResolveReferences()
        {
            if (_router == null) _router = FindAnyObjectByType<BlockRayRouter>();
            if (_preview == null) _preview = FindAnyObjectByType<BlockPreviewVisual>();
            if (_worldRenderer == null) _worldRenderer = FindAnyObjectByType<WorldRenderer>();
        }

        private static Int3 ClampSize(Int3 size)
        {
            return new Int3(
                Mathf.Clamp(size.X, BlockSpec.MinCellsPerAxis, BlockSpec.MaxCellsPerAxis),
                Mathf.Clamp(size.Y, BlockSpec.MinCellsPerAxis, BlockSpec.MaxCellsPerAxis),
                Mathf.Clamp(size.Z, BlockSpec.MinCellsPerAxis, BlockSpec.MaxCellsPerAxis));
        }
    }
}
