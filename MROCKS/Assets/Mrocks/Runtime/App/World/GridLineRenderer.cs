namespace Mrocks.App.World
{
    using UnityEngine;
    using System.Collections.Generic;
    using Mrocks.Core.Grid;

    /// <summary>
    /// 0.25m グリッド線（床のみ = 82 本）を 1 ドローコールで描く。設計 04 T7。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 線分の定義は <see cref="GridLineSpec"/>、メッシュ生成は <see cref="GridMeshBuilder"/> に分離してある。
    /// このコンポーネントは「Transform を <see cref="GridFrame"/> に合わせる」「メッシュを 1 度だけ作る」
    /// 「ON/OFF は <c>SetActive</c>」だけを行う。
    /// </para>
    /// <para>
    /// <b>縦面は無い</b>（ユーザー決定 2026-11-29・`findings.md` §19.1）。原点が足下なので
    /// <c>Z=0</c> / <c>X=0</c> の縦面が視界を壁のように塞いでいた。床のみにすると広がりが見える。
    /// </para>
    /// <para>
    /// <b>線の太さ:</b>既定は <see cref="MeshTopology.Lines"/>（1px 固定）。
    /// 0.25m 刻みで 82 本になると遠方が密集する可能性があるので、
    /// <see cref="_useRibbonLines"/> を ON にすると細い板ポリゴン（幅
    /// <c>GridSpec.DisplayLineWidthMeters</c> = 5mm）で描く。どちらが良いかは実機判断。
    /// </para>
    /// <para>
    /// <b><see cref="SetVisible"/> でメッシュを再生成しない。</b>OFF/ON を頻繁に切り替える UI があるため、
    /// <c>gameObject.SetActive</c> だけで済ませる（設計 04 T7 の注記）。
    /// </para>
    /// <para>
    /// <b>yaw は Transform の回転で表現する。</b>線分はフレームローカル座標で持つので、
    /// <see cref="Rebuild"/> で yaw が変わってもメッシュを作り直さない。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class GridLineRenderer : MonoBehaviour
    {
        /// <summary>線の色（設計 04 T7: <c>#FFFFFF</c> α 0.25）。</summary>
        public static readonly Color LineColor = new Color(1f, 1f, 1f, 0.25f);

        /// <summary>
        /// 線の材質。<see cref="MeshTopology.Lines"/> を描くだけなので URP Unlit を使う
        /// （環境遮蔽は不要・設計 04 T7）。
        /// </summary>
        private const string LineColorProperty = "_BaseColor";

        [SerializeField, Tooltip("1px 線ではなく 5mm 幅の板ポリゴンで描く（実機で視認性を比べる用）")]
        private bool _useRibbonLines;

        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private Mesh _mesh;
        private Material _material;
        private GridFrame _frame;
        private int _lineCount;

        /// <summary>現在のグリッド線が従っている座標系。</summary>
        public GridFrame Frame => _frame;

        /// <summary>
        /// テスト用の失敗注入。<b><c>null</c> 以外なら <see cref="Rebuild"/> がその例外を投げる</b>。
        /// </summary>
        /// <remarks>
        /// <see cref="WorldRenderer"/> がグリッド線の失敗でブロック描画を止めないことを固定するため
        /// （実機 2026-11-29 の不具合 <c>findings.md</c> §22 の再発防止）。
        /// <b>実運用では常に <c>null</c></b>。
        /// </remarks>
        internal System.Exception RebuildFailureForTest { get; set; }

        /// <summary>メッシュを作り直した回数（テスト・診断用）。</summary>
        public int BuildCount { get; private set; }

        /// <summary>描画中の線の本数（テスト・診断用）。</summary>
        public int LineCount => _lineCount;

        /// <summary>板ポリゴンで描いているか（診断用）。</summary>
        public bool UsesRibbonLines => _useRibbonLines;

        private void Awake()
        {
            EnsureComponents();
        }

        private void OnDestroy()
        {
            DestroyMesh();
            if (_material != null) DestroyObject(_material);
        }

        /// <summary>
        /// 座標系に合わせて再生成する。原点が動いた場合（原点再設定）と yaw が変わった場合に呼ぶ。
        /// </summary>
        /// <remarks>
        /// <b>メッシュは 1 度しか作らない。</b>線分はフレームローカル座標なので、原点と yaw は
        /// Transform で表現でき、作り直しが要らない。
        /// </remarks>
        public void Rebuild(GridFrame frame)
        {
            EnsureComponents();

            // テスト用の失敗注入（実運用では null）。WorldRenderer の隔離を検証するために使う。
            if (RebuildFailureForTest != null) throw RebuildFailureForTest;

            _frame = frame;
            transform.position = frame.Origin;
            transform.rotation = Quaternion.Euler(0f, frame.YawDegrees, 0f);

            if (_mesh == null)
            {
                var segments = GridLineSpec.BuildSegments();
                _mesh = BuildMesh(segments);
                _lineCount = segments.Count / 2;
                _meshFilter.sharedMesh = _mesh;
                BuildCount++;
            }

            EnsureMaterial();
        }

        /// <summary>
        /// マテリアルを用意できたか。<b><c>false</c> なら線は描かない</b>（他は止めない）。
        /// </summary>
        /// <remarks>
        /// 実機 2026-11-29: グリッド線のシェーダがビルドに含まれず <c>null</c> になり、
        /// <c>new Material(null)</c> の例外が <see cref="WorldRenderer.Render"/> を中断させて
        /// <b>ブロックが 1 個も描かれなかった</b>。グリッドは「目安」なので、
        /// 描けないなら描かないで先へ進むのが正しい。
        /// </remarks>
        public bool HasMaterial => _material != null;

        /// <summary>
        /// 表示を切り替える。<b>メッシュは作り直さない</b>（設計 04 T7）。
        /// </summary>
        /// <remarks>
        /// <b><see cref="Renderer.enabled"/> を切り替える</b>（<c>SetActive</c> ではない）。
        /// <c>SetActive(false)</c> にするとこの GameObject 自体が
        /// <c>GameObject.Find</c> / <c>FindAnyObjectByType</c> から消え、
        /// UI のトグルや <see cref="WorldRenderer.SetGridVisible"/> が
        /// グリッドへ再アクセスできなくなる（実測で踏んだ）。描画負荷は変わらない。
        /// </remarks>
        public void SetVisible(bool visible)
        {
            EnsureComponents();

            // ON にしようとしたがマテリアルを作れない場合は、再試行して駄目なら OFF のまま。
            // （マテリアルが null のまま enabled=true にするとマゼンタで描かれる）
            if (visible) EnsureMaterial();

            if (_meshRenderer != null) _meshRenderer.enabled = visible && _material != null;
        }

        /// <summary>表示中か（<see cref="Renderer.enabled"/>）。</summary>
        public bool IsVisible
        {
            get
            {
                EnsureComponents();
                return _meshRenderer != null && _meshRenderer.enabled;
            }
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        private void EnsureComponents()
        {
            if (_meshFilter == null) _meshFilter = GetComponent<MeshFilter>();
            if (_meshRenderer == null) _meshRenderer = GetComponent<MeshRenderer>();
        }

        private Mesh BuildMesh(List<Vector3> segments)
        {
            if (!_useRibbonLines) return GridMeshBuilder.Create(segments);

            return GridMeshBuilder.CreateRibbon(segments, Mrocks.Core.Spec.GridSpec.DisplayLineWidthMeters);
        }

        /// <summary>
        /// 線のマテリアルを用意する。<b>作れなければ線を描かない</b>（例外は投げない）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>ここで例外を投げると <see cref="WorldRenderer.Render"/> が中断し、
        /// ブロックが 1 個も描かれなくなる</b>（実機 2026-11-29）。
        /// グリッド線は「配置の目安」であって主役ではないので、描けないなら諦める。
        /// </para>
        /// <para>
        /// 失敗を<b>覚えない</b>（<c>_material</c> を <c>null</c> のままにする）ので、
        /// 次回の <see cref="Rebuild"/> で再試行する。
        /// </para>
        /// </remarks>
        private void EnsureMaterial()
        {
            if (_meshRenderer == null) return;

            if (_material == null)
            {
                _material = BlockMaterials.Create(
                    BlockMaterials.GridShaderName, LineColorProperty, LineColor, "GridLines");

                // 線は「床の上に浮いている目安」なので影を落とさない（見た目が汚れる・負荷）。
                _meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _meshRenderer.receiveShadows = false;
            }

            // マテリアルが無い（シェーダがビルドに含まれていない等）なら線は描かない。
            // Renderer を無効にしておくと「線が無い」ことが状態として読める。
            if (_material == null)
            {
                _meshRenderer.enabled = false;
                return;
            }

            if (_meshRenderer.sharedMaterial != _material) _meshRenderer.sharedMaterial = _material;
        }

        private void DestroyMesh()
        {
            if (_mesh == null) return;

            if (_meshFilter != null && _meshFilter.sharedMesh == _mesh) _meshFilter.sharedMesh = null;

            DestroyObject(_mesh);
            _mesh = null;
        }

        private static void DestroyObject(Object target)
        {
            if (target == null) return;

            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }
    }
}
