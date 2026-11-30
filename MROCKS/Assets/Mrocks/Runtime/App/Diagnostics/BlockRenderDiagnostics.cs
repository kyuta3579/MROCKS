namespace Mrocks.App.Diagnostics
{
    using System.Collections;
    using System.Collections.Generic;
    using System.Text;
    using UnityEngine;
    using UnityEngine.Rendering;
    using UnityEngine.Rendering.Universal;
    using Mrocks.App.Bootstrap;
    using Mrocks.App.Interaction;
    using Mrocks.App.World;
    using Mrocks.Core.Model;
    using Mrocks.Platform;

    /// <summary>
    /// 「実機で配置したブロックが見えない」を<b>実機ログ 1 回で確定する</b>ための診断。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ必要か。</b>エディタ / Simulator では完全に正しく描画され
    /// （<c>active=True, layer=8, pos/scale/bounds 正常, mat 正常</c>）、
    /// 実機との差を説明できる要因をコードから特定できなかった（<c>findings.md</c> §21）。
    /// 推測を重ねるより、<b>実機で測る</b>方が速い。
    /// </para>
    /// <para><b>出力する 3 種類:</b></para>
    /// <list type="number">
    /// <item><description><b>(A) 起動時に 1 回</b>: レイヤ・カメラ・URP・深度・遮蔽キーワード・
    /// グリッド・WorldRoot の実測値。常に出す。</description></item>
    /// <item><description><b>(B) ブロック配置ごと</b>: 配置セルと、描画された各ブロックの
    /// アクティブ / レイヤ / Transform / マテリアル / 視錐台内外。レイが実際に当たった位置と
    /// ブロックが置かれた位置の齟齬を 1 行で見るため。<see cref="Verbose"/> で切れる。</description></item>
    /// <item><description><b>(C) 配置の 2 秒後</b>: 何かが後からブロックを無効化していないかの確認。
    /// <see cref="Verbose"/> で切れる。</description></item>
    /// </list>
    /// <para>
    /// <b>エディタ限定にしない。</b><c>Conditional</c> 属性も、エディタ限定の
    /// プリプロセッサ分岐も使わない。このログは<b>実機でこそ</b>必要なので、
    /// プレイヤービルドにも必ず残す。量が多いので <see cref="Verbose"/> で (B)(C) だけを
    /// 切れるようにしてある。
    /// </para>
    /// <para>
    /// <b>診断はアプリを止めない。</b>参照が欠けていても例外を投げず「未設定」と出す。
    /// 呼び出し側（<see cref="WorldRenderer"/> / <see cref="BlockPlacementController"/>）は
    /// <see cref="IsVerbose"/> を見てから呼ぶので、シーンにこのコンポーネントが無ければ
    /// 一切のコストが掛からない。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(ExecutionOrder)]
    public sealed class BlockRenderDiagnostics : MonoBehaviour
    {
        /// <summary>他の <c>MROCKS</c> コンポーネントの <c>Awake</c> の後に 1 回だけ動く。</summary>
        public const int ExecutionOrder = 100;

        /// <summary>診断ログの接頭辞。<b>この文字列で <c>grep</c> する</b>。</summary>
        public const string Prefix = "[MROCKS][DIAG]";

        /// <summary>遮蔽キーワード（SDK が管理する）。</summary>
        public const string SoftOcclusionKeyword = "SOFT_OCCLUSION";

        /// <summary>遮蔽キーワード（SDK が管理する）。</summary>
        public const string HardOcclusionKeyword = "HARD_OCCLUSION";

        [Header("出力")]
        [SerializeField, Tooltip("(B)(C) の詳細ログを出す。(A) の環境診断は常に出す")]
        private bool _verbose = true;

        [SerializeField, Tooltip("配置から何秒後に生存確認を出すか")]
        private float _aliveCheckDelaySeconds = 2f;

        [Header("参照（未設定ならシーン内から探す）")]
        [SerializeField, Tooltip("診断対象のカメラ。未設定なら Camera.main")]
        private Camera _camera;

        [SerializeField, Tooltip("ワールドの描画。未設定ならシーン内から探す")]
        private WorldRenderer _worldRenderer;

        [SerializeField, Tooltip("ブロック配置。未設定ならシーン内から探す")]
        private BlockPlacementController _placement;

        [SerializeField, Tooltip("グリッド線。未設定ならシーン内から探す")]
        private GridLineRenderer _gridLines;

        [SerializeField, Tooltip("状態機械と遮蔽の供給元を持つ。未設定ならシーン内から探す")]
        private AppRoot _appRoot;

        /// <summary>
        /// シーン上の唯一のインスタンス（静的ヘルパーの入口）。
        /// </summary>
        /// <remarks>
        /// <b>遅延解決する理由:</b>エディタの非再生状態では <c>AddComponent</c> が
        /// <c>Awake</c> を呼ばない（<c>[ExecuteAlways]</c> が無いため）。
        /// <c>Awake</c> だけで代入すると、EditMode テストや エディタ上でのプレビューで
        /// 参照できない。見つからなければ 1 度だけシーンを探す。
        /// </remarks>
        public static BlockRenderDiagnostics Current
        {
            get
            {
                if (_current != null) return _current;

#if UNITY_2023_1_OR_NEWER
                _current = FindAnyObjectByType<BlockRenderDiagnostics>(FindObjectsInactive.Include);
#else
                _current = FindObjectOfType<BlockRenderDiagnostics>(true);
#endif
                return _current;
            }
            private set => _current = value;
        }

        private static BlockRenderDiagnostics _current;

        /// <summary>(B)(C) を出すか。インスタンスが無ければ <c>false</c>。</summary>
        public static bool IsVerbose => Current != null && Current._verbose;

        /// <summary>(B)(C) を出す設定か（Inspector の値）。</summary>
        public bool Verbose
        {
            get => _verbose;
            internal set => _verbose = value;
        }

        /// <summary>環境診断を出力した回数（テスト・診断用）。</summary>
        public int EnvironmentReportCount { get; private set; }

        /// <summary>配置ログを出力した回数（テスト・診断用）。</summary>
        public int PlacementReportCount { get; private set; }

        /// <summary>生存確認を出力した回数（テスト・診断用）。</summary>
        public int AliveCheckCount { get; private set; }

        /// <summary>直近の生存確認を待っているコルーチン。</summary>
        private Coroutine _aliveCheck;

        // ------------------------------------------------------------------
        // Unity ライフサイクル
        // ------------------------------------------------------------------

        private void Awake()
        {
            Current = this;
            ResolveReferences();
        }

        private void Start()
        {
            // (A) 起動時に 1 回だけ。他のコンポーネントの Awake / Start が終わってから測る。
            ReportEnvironment();

            // 深度は非同期に届く（実機では権限許可後 0.3 秒）。起動時の 1 回では
            // 「_EnvironmentDepthTexture が非 null になったか」を観測できないので、
            // **遮蔽が有効になった瞬間に (A) をもう一度出す**（findings.md §26）。
            if (_appRoot != null && _appRoot.OcclusionProvider != null)
            {
                _appRoot.OcclusionProvider.RunningChanged += OnOcclusionRunningChanged;
            }
        }

        private void OnDestroy()
        {
            if (_appRoot != null && _appRoot.OcclusionProvider != null)
            {
                _appRoot.OcclusionProvider.RunningChanged -= OnOcclusionRunningChanged;
            }

            if (_current == this) _current = null;
        }

        /// <summary>遮蔽が有効になったら環境診断をもう一度出す（深度テクスチャの実測）。</summary>
        private void OnOcclusionRunningChanged(bool running)
        {
            if (!running) return;

            Log("遮蔽が有効になりました。深度テクスチャの実測値を出します。");
            ReportEnvironment();
        }

        // ------------------------------------------------------------------
        // (A) 環境診断
        // ------------------------------------------------------------------

        /// <summary>
        /// レイヤ・カメラ・URP・深度・遮蔽・グリッド・WorldRoot の実測値を 1 回出力する。
        /// </summary>
        /// <remarks>
        /// <b>推測ではなく実測値を出す。</b>「実機だけ描画されない」を切り分けるには
        /// カリングマスク・URP のレイヤマスク・深度の準備状態・遮蔽キーワードの 4 点が要る。
        /// </remarks>
        public void ReportEnvironment()
        {
            ResolveReferences();

            EnvironmentReportCount++;

            Log("===== ブロック描画診断 =====");

            // --- レイヤ ---
            Log($"layer: MrocksBlock={MrocksLayers.BlockIndex} MrocksPreview={MrocksLayers.PreviewIndex} " +
                $"PlacementHitMask=0x{MrocksLayers.PlacementHitMask:X} " +
                $"(名前解決: {LayerName(MrocksLayers.BlockName)} / {LayerName(MrocksLayers.PreviewName)})");

            // --- カメラ ---
            ReportCamera(_camera != null ? _camera : Camera.main);

            // --- URP ---
            ReportRenderPipeline();

            // --- 深度・遮蔽 ---
            ReportOcclusion();

            // --- グリッド ---
            // rendererIsVisible も出す。**描画されている物体**との比較用（対照値）。
            // ブロックの isVisible=False が「描画されていない」なのか
            // 「この環境で isVisible が信用できない」のかを切り分けられる。
            // グリッドは起動メニューでは非表示（SetVisible(false) で renderer.enabled=false）なので、
            // その場合の False は「描画されていない」の意味で正しい。
            if (_gridLines != null)
            {
                Renderer gridRenderer = _gridLines.GetComponent<Renderer>();
                bool gridVisible = gridRenderer != null && gridRenderer.enabled && gridRenderer.isVisible;

                Log($"grid: visible={_gridLines.IsVisible} rendererIsVisible={gridVisible} " +
                    $"rendererEnabled={(gridRenderer != null && gridRenderer.enabled)} " +
                    $"pos={V(_gridLines.transform.position)} lines={_gridLines.LineCount}");
            }
            else
            {
                Log("grid: <GridLineRenderer 未設定>");
            }

            // --- WorldRoot（ブロックの親） ---
            Transform worldRoot = _worldRenderer != null ? _worldRenderer.transform : null;
            if (worldRoot != null)
            {
                Log($"worldRoot: pos={V(worldRoot.position)} scale={V(worldRoot.lossyScale)} " +
                    $"active={worldRoot.gameObject.activeInHierarchy} drafted={_worldRenderer.DrawnCount}");
            }
            else
            {
                Log("worldRoot: <WorldRenderer 未設定>");
            }

            Log("===== ここまで =====");
        }

        /// <summary>カメラのカリングマスク・クリップ面・姿勢。</summary>
        private void ReportCamera(Camera camera)
        {
            if (camera == null)
            {
                Log("camera: <見つかりません>");
                return;
            }

            int mask = camera.cullingMask;
            bool hasBlock = (mask & (1 << MrocksLayers.BlockIndex)) != 0;
            bool hasPreview = (mask & (1 << MrocksLayers.PreviewIndex)) != 0;

            Log($"camera: name={camera.name} tag={camera.tag} cullingMask=0x{mask:X} " +
                $"(layer8含む={hasBlock} layer9含む={hasPreview})");

            Log($"camera: near={camera.nearClipPlane:0.###} far={camera.farClipPlane:0.###} " +
                $"position={V(camera.transform.position)} forward={V(camera.transform.forward)} " +
                $"enabled={camera.enabled} targetEye={camera.stereoTargetEye}");
        }

        /// <summary>URP アセットの設定（描画されない原因になりうる値だけ）。</summary>
        private void ReportRenderPipeline()
        {
            UniversalRenderPipelineAsset asset = UniversalRenderPipeline.asset;
            if (asset == null)
            {
                // BiRP か、URP 以外のパイプライン。GraphicsSettings 側は常に読める。
                RenderPipelineAsset current = GraphicsSettings.currentRenderPipeline;
                Log($"urp: asset=<null> (currentRenderPipeline={Describe(current)}) " +
                    "→ URP 以外のパイプラインで動いています");
                return;
            }

            string opaqueMask = "n/a";
            string transparentMask = "n/a";

            // opaqueLayerMask / transparentLayerMask は UniversalRendererData にしか無い。
            // Data が別種でも落ちないように描画できない場合は名前だけ出す。
            var dataList = asset.rendererDataList;
            for (int i = 0; i < dataList.Length; i++)
            {
                if (dataList[i] is UniversalRendererData data)
                {
                    opaqueMask = $"0x{data.opaqueLayerMask.value:X}";
                    transparentMask = $"0x{data.transparentLayerMask.value:X}";
                    break;
                }
            }

            Log($"urp: asset={asset.name} renderScale={asset.renderScale:0.###} " +
                $"msaa={asset.msaaSampleCount} srpBatcher={asset.useSRPBatcher} " +
                $"opaqueLayerMask={opaqueMask} transparentLayerMask={transparentMask}");

            // shaderVariantLogLevel は UniversalRenderPipelineAsset では非推奨
            // （URP 17 系で GraphicsSettings 側へ移った）。描画の可否に直結しないので
            // ここでは graphics API とインスタンシング対応だけを出す。
            Log($"urp: hdr={asset.supportsHDR} " +
                $"graphicsApi={SystemInfo.graphicsDeviceType} " +
                $"supportsInstancing={SystemInfo.supportsInstancing}");
        }

        /// <summary>深度 API と遮蔽キーワードの状態。</summary>
        private void ReportOcclusion()
        {
            IOcclusionProvider provider = _appRoot != null ? _appRoot.OcclusionProvider : null;

            if (provider is IOcclusionDiagnosticsSource source)
            {
                OcclusionDiagnosticsSnapshot s = source.DescribeOcclusion();

                Log($"depth: supported={s.Supported} enabled={s.ManagerEnabled} " +
                    $"depthAvailable={s.DepthAvailable} permission={s.ScenePermissionState} " +
                    $"shadersMode={s.ShadersMode} " +
                    $"removeHands={s.RemoveHands} running={s.IsRunning} requested={s.RequestedMode}" +
                    (s.ManagerAssigned ? string.Empty : " (manager=<未設定>)"));
            }
            else if (provider == null)
            {
                Log("depth: <IOcclusionProvider 未配線>");
            }
            else
            {
                Log($"depth: supported={provider.IsSupported} running={provider.IsRunning} " +
                    $"mode={provider.Mode} (診断 interface 非対応の実装)");
            }

            bool soft = Shader.IsKeywordEnabled(SoftOcclusionKeyword);
            bool hard = Shader.IsKeywordEnabled(HardOcclusionKeyword);
            float enabledValue = Shader.GetGlobalFloat(OcclusionGlobals.OcclusionEnabledProperty);

            Log($"occlusion: {SoftOcclusionKeyword}={soft} {HardOcclusionKeyword}={hard} " +
                $"{OcclusionGlobals.OcclusionEnabledProperty}={enabledValue:0.##}");

            ReportOcclusionGlobals();
        }

        /// <summary>
        /// 遮蔽シェーダが実際に読む<b>グローバルテクスチャ / 行列</b>の状態。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>これが「SOFT でブロックが消える」を確定できる唯一の観測点。</b>
        /// SDK の SOFT 経路（<c>CalculateEnvironmentDepthSoftOcclusion</c>）は
        /// <c>_PreprocessedEnvironmentDepthTexture</c> をサンプルし、その値から遮蔽率を出す。
        /// テクスチャが未生成・未設定のまま <c>SOFT_OCCLUSION</c> キーワードだけが立つと
        /// 遮蔽率は <b>0</b> になり、シェーダの <c>output *= 0</c> で
        /// <b>ブロックが完全に不可視</b>になる。
        /// </para>
        /// <para>
        /// SDK は <c>SetOcclusionShaderKeywords</c> を <c>PreprocessDepthTexture</c> より
        /// 先に呼ぶ（<c>TryFetchDepthTexture</c> 内）。<b>この順序は SDK の実装であって
        /// MROCKS のバグではない</b>が、初回フレームは不整合になり得る。
        /// MROCKS 側は <c>_OcclusionEnabled</c> で二重に守っているが、
        /// <b>実機で本当にそうなっているか</b>はここでしか分からない。
        /// </para>
        /// <para>
        /// 名前は SDK のソースで確認済み（<c>EnvironmentDepthManager</c> の
        /// <c>private static readonly int</c> 定数と <c>EnvironmentOcclusionURP.hlsl</c> の宣言）。
        /// </para>
        /// </remarks>
        private void ReportOcclusionGlobals()
        {
            Texture depthTexture = Shader.GetGlobalTexture(EnvironmentDepthTextureProperty);
            Texture preprocessed = Shader.GetGlobalTexture(PreprocessedEnvironmentDepthTextureProperty);
            Matrix4x4[] reprojection = Shader.GetGlobalMatrixArray(ReprojectionMatricesProperty);

            Log($"occlusion.gpu: {EnvironmentDepthTextureProperty}={DescribeTexture(depthTexture)} " +
                $"{PreprocessedEnvironmentDepthTextureProperty}={DescribeTexture(preprocessed)} " +
                $"{ReprojectionMatricesProperty}={(reprojection != null ? reprojection.Length.ToString() : "null")} 個");

            // 危険な組み合わせを名指しする（読み手が判断しなくて済むように）。
            if (Shader.IsKeywordEnabled(SoftOcclusionKeyword) && !IsUsable(preprocessed))
            {
                Log("occlusion.gpu: ★危険★ SOFT_OCCLUSION が立っているのに " +
                    $"{PreprocessedEnvironmentDepthTextureProperty} が未生成 → 遮蔽率 0 → ブロックが消えます");
            }

            if (Shader.IsKeywordEnabled(HardOcclusionKeyword) && !IsUsable(depthTexture))
            {
                Log($"occlusion.gpu: ★危険★ {HardOcclusionKeyword} が立っているのに " +
                    $"{EnvironmentDepthTextureProperty} が未設定 → 遮蔽率 0 → ブロックが消えます");
            }
        }

        /// <summary>テクスチャが実際にサンプルできる状態か。</summary>
        private static bool IsUsable(Texture texture)
        {
            if (texture == null) return false;
            if (texture is RenderTexture renderTexture) return renderTexture.IsCreated();

            return texture.width > 0 && texture.height > 0;
        }

        /// <summary>描画ごとに出す 1 行版（<see cref="ReportOcclusionGlobals"/> の短縮形）。</summary>
        /// <remarks>
        /// 「キーワードは立ったが前処理テクスチャが無い」は一瞬だけ起きるので、
        /// 起動時の 1 回では捕まらない。<b>ブロックを置いた瞬間の値</b>が要る。
        /// </remarks>
        private void ReportOcclusionGlobalsCompact()
        {
            Texture depthTexture = Shader.GetGlobalTexture(EnvironmentDepthTextureProperty);
            Texture preprocessed = Shader.GetGlobalTexture(PreprocessedEnvironmentDepthTextureProperty);

            Log($"occlusion.gpu: {SoftOcclusionKeyword}={Shader.IsKeywordEnabled(SoftOcclusionKeyword)} " +
                $"{HardOcclusionKeyword}={Shader.IsKeywordEnabled(HardOcclusionKeyword)} " +
                $"_OcclusionEnabled={Shader.GetGlobalFloat(OcclusionGlobals.OcclusionEnabledProperty):0.##} " +
                $"{EnvironmentDepthTextureProperty}={DescribeTexture(depthTexture)} " +
                $"{PreprocessedEnvironmentDepthTextureProperty}={DescribeTexture(preprocessed)}");
        }

        /// <summary>SDK が深度テクスチャを公開するグローバル名（実測: SDK のソースで確認）。</summary>
        private const string EnvironmentDepthTextureProperty = "_EnvironmentDepthTexture";

        /// <summary>SOFT 遮蔽が使う前処理テクスチャのグローバル名。</summary>
        private const string PreprocessedEnvironmentDepthTextureProperty = "_PreprocessedEnvironmentDepthTexture";

        /// <summary>深度の再投影行列のグローバル名。</summary>
        private const string ReprojectionMatricesProperty = "_EnvironmentDepthReprojectionMatrices";

        private static string DescribeTexture(Texture texture)
        {
            if (texture == null) return "<null>";

            // IsCreated() は Texture には無い（RenderTexture / Texture2D にある）。
            // 型で分岐し、分からない型は寸法だけ出す。
            if (texture is RenderTexture renderTexture)
            {
                return renderTexture.IsCreated()
                    ? $"{renderTexture.width}x{renderTexture.height} {renderTexture.graphicsFormat}"
                    : $"{renderTexture.width}x{renderTexture.height} <未生成>";
            }

            return $"{texture.width}x{texture.height} {texture.graphicsFormat} ({texture.GetType().Name})";
        }

        // ------------------------------------------------------------------
        // (B) ブロックの状態
        // ------------------------------------------------------------------

        /// <summary>配置操作 1 回分（セル・寸法・色・透明度）を出す。常に <see cref="IsVerbose"/> を見る。</summary>
        public static void ReportPlacement(Int3 cell, Int3 size, BlockColorId color, int alphaPercent)
        {
            if (!IsVerbose) return;

            Current.PlacementReportCount++;

            LogStatic($"place: cell={cell} size={size} color={color} alpha={alphaPercent} " +
                      $"worldMin={V(CellMinToWorld(cell))}");
        }

        /// <summary>
        /// 描画結果（<see cref="WorldRenderer.Render"/> の直後）を出す。
        /// 各ブロックの Transform・マテリアル・視錐台内外まで含める。
        /// </summary>
        public static void ReportRender(WorldRenderer renderer, WorldData world)
        {
            if (!IsVerbose || renderer == null) return;

            BlockRenderDiagnostics self = Current;
            if (self == null) return;

            self.ResolveReferences();

            BlockViewPool pool = renderer.Pool;
            int count = pool?.ActiveCount ?? 0;

            LogStatic($"render: count={count} skipped={renderer.SkippedCount} " +
                      $"worldBlocks={world?.BlockCount ?? 0}");

            if (pool == null || count == 0)
            {
                LogStatic("render: 描画対象が 0 個です（ワールドにブロックが無いか、" +
                          "Render が呼ばれていません）");
                self?.ScheduleAliveCheck();
                return;
            }

            Camera camera = self != null ? self.ResolveCamera() : Camera.main;

            // 視錐台の平面は 1 回だけ計算する（ブロックごとに作ると 20000 個で破綻する）。
            // 対照値もここで 1 回だけ取る。
            Plane[] frustumPlanes = camera != null
                ? GeometryUtility.CalculateFrustumPlanes(camera)
                : System.Array.Empty<Plane>();

            // isVisible の基準値を取る。
            // この環境では「描画されていることが分かっている物体」でも isVisible=False になる
            // ことがある（実測: URP/Lit の対照用キューブが False）。そのため isVisible の
            // 生値だけでは「描画されていない」と断定できない。基準値を併記して読み手が判断できるようにする。
            bool? controlVisible = self != null ? self.ProbeControlVisibility() : (bool?)null;

            if (controlVisible.HasValue)
            {
                LogStatic($"render: isVisible の対照値（URP/Lit の一時キューブ）={controlVisible.Value} " +
                          "→ これが False なら isVisible は描画の有無を表さない");
            }

            // 遮蔽のグローバルも描画ごとに出す。
            // 「キーワードは立ったが前処理テクスチャが無い」は<b>一瞬だけ</b>起きるので、
            // 起動時の 1 回だけでは捕まらない。ブロックを置いた瞬間の値が要る。
            self.ReportOcclusionGlobalsCompact();

            // 読み手が「同じ座標系で」解釈できるよう、カメラの姿勢をこの行より前に出す。
            if (camera != null)
            {
                LogStatic($"render: camera={camera.name} position={V(camera.transform.position)} " +
                          $"forward={V(camera.transform.forward)}");
            }

            for (int i = 0; i < count; i++)
            {
                BlockView view = pool.Active[i];
                if (view == null)
                {
                    LogStatic($"block[{i}]: <null>");
                    continue;
                }

                Transform t = view.transform;
                Renderer r = view.Renderer;
                Material material = r != null ? r.sharedMaterial : null;

                LogStatic($"block[{i}]: name={view.name} active={view.gameObject.activeInHierarchy} " +
                          $"layer={view.gameObject.layer} pos={V(t.position)} scale={V(t.lossyScale)} " +
                          $"mat={(material != null && material.shader != null ? material.shader.name : "<null>")} " +
                          $"rendererEnabled={(r != null && r.enabled)} isVisible={(r != null && r.isVisible)} " +
                          $"bounds={(r != null ? B(r.bounds) : "<null>")} srcIndex={view.SourceIndex}");

                ReportFrustum(camera, frustumPlanes, view, i);
            }

            self?.ScheduleAliveCheck();
        }

        /// <summary>
        /// 「必ず描画されるはずの物体」を一時的に置いて <c>Renderer.isVisible</c> を測る。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>なぜ要るか（実測）。</b>このプロジェクトでは、カメラの正面 2m に置いた
        /// URP/Lit の立方体でさえ <c>Renderer.isVisible == false</c> を返した。
        /// つまり <c>isVisible</c> は「描画されたか」を表さない状況がある
        /// （Play Mode の XR レンダリング / カメラの <c>targetTexture</c> 等が関係すると推測。
        /// <b>断定はしない</b>）。
        /// </para>
        /// <para>
        /// ブロックの <c>isVisible</c> だけを見て「描かれていない」と結論すると誤診する。
        /// <b>同じ条件で測った対照値</b>と並べて出せば、実機ログを読む側が
        /// 「この環境では isVisible が使えない」のか「ブロックだけ描かれていない」のかを分けられる。
        /// </para>
        /// <para>
        /// 物体は <see cref="HideFlags.DontSave"/> を付けてすぐ破棄する。シーンには残さない。
        /// </para>
        /// </remarks>
        private bool? ProbeControlVisibility()
        {
            Camera camera = ResolveCamera();
            if (camera == null) return null;

            GameObject probe = null;
            try
            {
                probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                probe.name = "MROCKS_DiagControlProbe";
                probe.hideFlags = HideFlags.DontSave;
                probe.transform.position = camera.transform.position + camera.transform.forward * 2f;
                probe.transform.localScale = Vector3.one * 0.3f;

                // 当たり判定は要らない（物理に影響させない）。
                Collider collider = probe.GetComponent<Collider>();
                if (collider != null) Object.DestroyImmediate(collider);

                // 遮蔽を受けない素の URP Lit。これが見えないはずはない。
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader != null)
                {
                    var material = new Material(shader) { hideFlags = HideFlags.DontSave };
                    probe.GetComponent<MeshRenderer>().sharedMaterial = material;
                }

                Renderer renderer = probe.GetComponent<Renderer>();
                return renderer != null && renderer.isVisible;
            }
            catch (System.Exception e)
            {
                // 診断のための計測なので、失敗しても黙って諦める（アプリを止めない）。
                Debug.LogWarning($"{Prefix} 対照値の取得に失敗しました: {e.Message}");
                return null;
            }
            finally
            {
                if (probe != null) Object.Destroy(probe);
            }
        }

        /// <summary>カメラから見た位置関係（向き・距離・視錐台）を出す。</summary>
        /// <param name="camera">基準のカメラ。</param>
        /// <param name="frustumPlanes">事前に計算した視錐台の平面（ブロックごとに作らない）。</param>
        /// <param name="view">判定するブロック。</param>
        /// <param name="index">ログに出す添字。</param>
        private static void ReportFrustum(Camera camera, Plane[] frustumPlanes, BlockView view, int index)
        {
            if (camera == null || view == null)
            {
                LogStatic($"block[{index}]: <camera 未設定のため視錐台判定なし>");
                return;
            }

            Transform cam = camera.transform;
            Vector3 toBlock = view.transform.position - cam.position;
            float distance = toBlock.magnitude;

            float dot = distance > 1e-5f
                ? Vector3.Dot(cam.forward, toBlock / distance)
                : 0f;

            Renderer r = view.Renderer;
            bool inFrustum = false;
            if (r != null && frustumPlanes.Length > 0)
            {
                inFrustum = GeometryUtility.TestPlanesAABB(frustumPlanes, r.bounds);
            }

            LogStatic($"block[{index}]: dot(cam.forward, blockDir)={dot:0.###} " +
                      $"distance={distance:0.###} inFrustum={inFrustum}");
        }

        // ------------------------------------------------------------------
        // (C) 生存確認
        // ------------------------------------------------------------------

        /// <summary>配置から数秒後に状態を出し直す（後から無効化されていないか）。</summary>
        private void ScheduleAliveCheck()
        {
            if (!_verbose) return;

            if (_aliveCheck != null) StopCoroutine(_aliveCheck);
            _aliveCheck = StartCoroutine(AliveCheckRoutine());
        }

        private IEnumerator AliveCheckRoutine()
        {
            yield return new WaitForSeconds(Mathf.Max(0f, _aliveCheckDelaySeconds));

            _aliveCheck = null;

            BlockViewPool pool = _worldRenderer != null ? _worldRenderer.Pool : null;
            if (pool == null)
            {
                Log($"still-alive: count=0 active=0 visible=0 (pool なし)");
                AliveCheckCount++;
                yield break;
            }

            int count = pool.ActiveCount;
            int active = 0;
            int visible = 0;

            for (int i = 0; i < count; i++)
            {
                BlockView view = pool.Active[i];
                if (view == null) continue;

                if (view.gameObject.activeInHierarchy) active++;

                Renderer r = view.Renderer;
                if (r != null && r.enabled && r.isVisible) visible++;
            }

            AliveCheckCount++;
            Log($"still-alive: count={count} active={active} visible={visible}");
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        private Camera ResolveCamera()
        {
            if (_camera == null) _camera = Camera.main;
            return _camera;
        }

        private void ResolveReferences()
        {
            if (_camera == null) _camera = Camera.main;
            if (_worldRenderer == null) _worldRenderer = FindAnyObjectByType<WorldRenderer>();
            if (_placement == null) _placement = FindAnyObjectByType<BlockPlacementController>();
            if (_appRoot == null) _appRoot = FindAnyObjectByType<AppRoot>();

#if UNITY_2023_1_OR_NEWER
            if (_gridLines == null) _gridLines = FindAnyObjectByType<GridLineRenderer>(FindObjectsInactive.Include);
#else
            if (_gridLines == null) _gridLines = FindObjectOfType<GridLineRenderer>(true);
#endif
        }

        /// <summary>インスタンスメソッドから出す（(A)(C) 用）。</summary>
        private static void LogStatic(string message) => Debug.Log($"{Prefix} {message}");

        private void Log(string message) => LogStatic(message);

        private static string LayerName(string layerName)
        {
            int index = LayerMask.NameToLayer(layerName);
            return index >= 0 ? index.ToString() : "未定義";
        }

        private static string V(Vector3 value) => $"({value.x:0.###},{value.y:0.###},{value.z:0.###})";

        private static string B(Bounds bounds)
            => $"c={V(bounds.center)} s={V(bounds.size)}";

        private static string Describe(RenderPipelineAsset asset)
            => asset != null ? $"{asset.name} ({asset.GetType().Name})" : "null";

        /// <summary>
        /// セル → ワールドの最小コーナー。診断で「置こうとした場所」を出すためだけに使う。
        /// </summary>
        /// <remarks>
        /// <see cref="WorldRenderer.Frame"/> を読むと <c>Render</c> 前は既定値になるが、
        /// 診断は「実際に置かれた直後」に呼ばれるので問題にならない。
        /// <b>ここで例外を出さないこと</b>が優先なので、失敗したらゼロを返す。
        /// </remarks>
        private static Vector3 CellMinToWorld(Int3 cell)
        {
            WorldRenderer renderer = Current != null ? Current._worldRenderer : null;
            if (renderer == null) return Vector3.zero;

            return renderer.Frame.CellMinToWorld(cell);
        }
    }
}
