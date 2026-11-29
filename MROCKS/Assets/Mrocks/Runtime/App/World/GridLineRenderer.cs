namespace Mrocks.App.World
{
    using UnityEngine;
    using Mrocks.Core.Grid;

    /// <summary>
    /// 0.5m グリッド線（床 1 枚 + 縦面 2 枚 = 98 本）を 1 ドローコールで描く。設計 04 T7。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 線分の定義は <see cref="GridLineSpec"/>、メッシュ生成は <see cref="GridMeshBuilder"/> に分離してある。
    /// このコンポーネントは「Transform を <see cref="GridFrame"/> に合わせる」「メッシュを 1 度だけ作る」
    /// 「ON/OFF は <c>SetActive</c>」だけを行う。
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

        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private Mesh _mesh;
        private Material _material;
        private GridFrame _frame;

        /// <summary>現在のグリッド線が従っている座標系。</summary>
        public GridFrame Frame => _frame;

        /// <summary>メッシュを作り直した回数（テスト・診断用）。</summary>
        public int BuildCount { get; private set; }

        /// <summary>描画中の線の本数（テスト・診断用）。</summary>
        public int LineCount => _mesh != null ? (int)(_mesh.GetIndexCount(0) / 2) : 0;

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
        public void Rebuild(GridFrame frame)
        {
            EnsureComponents();

            _frame = frame;
            transform.position = frame.Origin;
            transform.rotation = Quaternion.Euler(0f, frame.YawDegrees, 0f);

            if (_mesh == null)
            {
                _mesh = GridMeshBuilder.Create(GridLineSpec.BuildSegments());
                _meshFilter.sharedMesh = _mesh;
                BuildCount++;
            }

            EnsureMaterial();
        }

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
            if (_meshRenderer != null) _meshRenderer.enabled = visible;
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
