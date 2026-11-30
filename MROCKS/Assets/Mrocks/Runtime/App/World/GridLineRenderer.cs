namespace Mrocks.App.World
{
    using UnityEngine;
    using System.Collections.Generic;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Spec;

    /// <summary>
    /// 0.25m グリッド線（床のみ = 162 本）を<b>主線・補助線の 2 ドローコール</b>で描く。設計 04 T7。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 線分の定義は <see cref="GridLineSpec"/>、メッシュ生成は <see cref="GridMeshBuilder"/> に分離してある。
    /// このコンポーネントは「Transform を <see cref="GridFrame"/> に合わせる」「メッシュを 1 度だけ作る」
    /// 「ON/OFF は <see cref="Renderer.enabled"/>」だけを行う。
    /// </para>
    /// <para>
    /// <b>主線と補助線は別メッシュ・別マテリアル</b>（2026-11-30・`findings.md` §23）。
    /// 全線が同じ太さ・同じ濃さだと 0.25m の細かさがノイズに見え、ブロックの配置単位である
    /// 0.5m が読み取れなかった。
    /// </para>
    /// <list type="table">
    /// <item>
    /// <term>主線</term>
    /// <description>
    /// 0.5m の倍数の位置。<see cref="MajorAlpha"/>（0.55）・幅
    /// <see cref="GridSpec.DisplayMajorLineWidthMeters"/>（6mm）。
    /// </description>
    /// </item>
    /// <item>
    /// <term>補助線</term>
    /// <description>
    /// 0.25m の倍数だが 0.5m の倍数でない位置。<see cref="MinorAlpha"/>（0.12）・幅
    /// <see cref="GridSpec.DisplayLineWidthMeters"/>（2.5mm）。
    /// </description>
    /// </item>
    /// </list>
    /// <para>
    /// <b>方式 (a)（2 メッシュ + 2 マテリアル）を採る理由:</b>頂点カラーで濃淡を付ける方式 (b) は
    /// 1 ドローコールで済むが、頂点カラーを受け取るシェーダを新設する必要があり、
    /// 既存の <c>MROCKS/Unlit</c>（<c>_BaseColor</c> のみ）と二重管理になる。
    /// ドローコール 2 は ±10m の床グリッドに対して許容範囲（設計 04 T7 の「1 ドローコール」は
    /// 82 本時代の前提）。
    /// </para>
    /// <para>
    /// <b>縦面は無い</b>（ユーザー決定 2026-11-29・`findings.md` §19.1）。原点が足下なので
    /// <c>Z=0</c> / <c>X=0</c> の縦面が視界を壁のように塞いでいた。床のみにすると広がりが見える。
    /// </para>
    /// <para>
    /// <b><see cref="SetVisible"/> でメッシュを再生成しない。</b>OFF/ON を頻繁に切り替える UI があるため、
    /// <see cref="Renderer.enabled"/> だけで済ませる（設計 04 T7 の注記）。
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
        /// <summary>
        /// 主線（0.5m の倍数）の色。ブロックの配置単位が読めるように明るくする。
        /// </summary>
        /// <remarks>
        /// <b>実機で見て調整する前提の値</b>。ここ 1 か所だけに置く。
        /// </remarks>
        public static readonly Color MajorLineColor = new Color(1f, 1f, 1f, 0.55f);

        /// <summary>
        /// 補助線（0.25m の位置のうち 0.5m の倍数でない線）の色。主線を邪魔しないよう暗くする。
        /// </summary>
        public static readonly Color MinorLineColor = new Color(1f, 1f, 1f, 0.12f);

        /// <summary>
        /// 旧・単色グリッドの色。互換のため残す（<see cref="MajorLineColor"/> と同値ではない）。
        /// </summary>
        /// <remarks>
        /// <b>現在の描画では使わない。</b>主線・補助線に分けた（2026-11-30）ので、
        /// 実際に描く色は <see cref="MajorLineColor"/> / <see cref="MinorLineColor"/>。
        /// </remarks>
        public static readonly Color LineColor = MajorLineColor;

        /// <summary>線の材質の色プロパティ（<c>MROCKS/Unlit</c>）。</summary>
        private const string LineColorProperty = "_BaseColor";

        [Header("描画方式")]
        [SerializeField, Tooltip("1px 線（MeshTopology.Lines）で描く。既定 OFF = 板ポリゴン（実機で比べる用）")]
        private bool _useLineTopology;

        [Header("濃淡（実機で調整する）")]
        [SerializeField, Range(0f, 1f), Tooltip("主線（0.5m の倍数）の α")]
        private float _majorAlpha = 0.55f;

        [SerializeField, Range(0f, 1f), Tooltip("補助線（0.25m の倍数で 0.5m の倍数でない）の α")]
        private float _minorAlpha = 0.12f;

        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;

        // 主線（0.5m の倍数）用。
        private Mesh _majorMesh;
        private Material _majorMaterial;

        // 補助線用。MeshFilter/MeshRenderer は実行時に子 GameObject として作る。
        private GameObject _minorObject;
        private MeshFilter _minorMeshFilter;
        private MeshRenderer _minorMeshRenderer;
        private Mesh _minorMesh;
        private Material _minorMaterial;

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

        /// <summary>描画中の線の本数（主線 + 補助線）。</summary>
        public int LineCount => _lineCount;

        /// <summary>板ポリゴンで描いているか（診断用）。</summary>
        public bool UsesRibbonLines => !_useLineTopology;

        /// <summary>主線の本数（診断用）。</summary>
        public int MajorLineCount => GridLineSpec.MajorLineCount;

        /// <summary>補助線の本数（診断用）。</summary>
        public int MinorLineCount => GridLineSpec.MinorLineCount;

        /// <summary>
        /// 主線と補助線が<b>別マテリアルで描かれている</b>か（診断・テスト用）。
        /// </summary>
        /// <remarks>
        /// 受け入れ条件 5「主線と補助線が別マテリアル（または別の濃淡）で描かれている」を
        /// コードから確認できるようにする。片方がマテリアルを作れなかった場合は false。
        /// </remarks>
        public bool UsesSeparateMaterials
            => _majorMaterial != null && _minorMaterial != null && _majorMaterial != _minorMaterial;

        /// <summary>主線のマテリアル（テスト・診断用）。</summary>
        public Material MajorMaterial => _majorMaterial;

        /// <summary>補助線のマテリアル（テスト・診断用）。</summary>
        public Material MinorMaterial => _minorMaterial;

        private void Awake()
        {
            EnsureComponents();
        }

        private void OnDestroy()
        {
            DestroyMesh(ref _majorMesh, _meshFilter);
            DestroyMesh(ref _minorMesh, _minorMeshFilter);

            DestroyObject(_majorMaterial);
            DestroyObject(_minorMaterial);

            // 補助線の GameObject はこの GameObject の子なので、親の破棄で一緒に消える。
            // ここで明示的に Destroy すると、破棄中の OnDestroy で二重破棄になり得るため触らない。
            _minorObject = null;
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

            if (_majorMesh == null)
            {
                BuildMeshes();
            }

            // 補助線の GameObject も原点・yaw に追従させる（子なので Transform は自動だが、
            // 生成直後は親の Transform を継承しないため明示的に合わせる）。
            SyncMinorTransform();

            EnsureMaterials();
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
        public bool HasMaterial => _majorMaterial != null;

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
            if (visible) EnsureMaterials();

            if (_meshRenderer != null) _meshRenderer.enabled = visible && _majorMaterial != null;
            if (_minorMeshRenderer != null) _minorMeshRenderer.enabled = visible && _minorMaterial != null;
        }

        /// <summary>表示中か（主線の <see cref="Renderer.enabled"/>）。</summary>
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

            EnsureMinorObject();
        }

        /// <summary>
        /// 補助線用の子 GameObject を用意する。<b>主線と同じ GameObject に 2 つ目の MeshRenderer は
        /// 付けられない</b>ので、子として作る。
        /// </summary>
        /// <remarks>
        /// 子にすることで原点・yaw は親の Transform に自動で追従する。
        /// <b><see cref="GridLineRenderer"/> は付けない</b>（<c>FindAnyObjectByType</c> が
        /// 2 個見つけてしまう）。レンダラだけを持つ素の GameObject にする。
        /// </remarks>
        private void EnsureMinorObject()
        {
            if (_minorObject != null) return;

            _minorObject = new GameObject("GridLinesMinor");
            _minorObject.transform.SetParent(transform, worldPositionStays: false);
            _minorObject.transform.localPosition = Vector3.zero;
            _minorObject.transform.localRotation = Quaternion.identity;
            _minorObject.transform.localScale = Vector3.one;
            _minorObject.layer = gameObject.layer;

            _minorMeshFilter = _minorObject.AddComponent<MeshFilter>();
            _minorMeshRenderer = _minorObject.AddComponent<MeshRenderer>();

            // 影は落とさない（床の目安なので）。
            _minorMeshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _minorMeshRenderer.receiveShadows = false;
        }

        private void SyncMinorTransform()
        {
            if (_minorObject == null) return;

            // 子なので親に追従するが、生成直後に親の Transform を継承していない場合に備える。
            _minorObject.transform.localPosition = Vector3.zero;
            _minorObject.transform.localRotation = Quaternion.identity;
            _minorObject.transform.localScale = Vector3.one;
        }

        /// <summary>主線・補助線の 2 メッシュを作る（1 度だけ）。</summary>
        private void BuildMeshes()
        {
            List<Vector3> majorSegments = GridLineSpec.BuildMajorSegments();
            List<Vector3> minorSegments = GridLineSpec.BuildMinorSegments();

            _majorMesh = BuildMesh(
                majorSegments, GridSpec.DisplayMajorLineWidthMeters, "MROCKS/GridLinesMajor");
            _lineCount = majorSegments.Count / 2;

            _minorMesh = BuildMesh(
                minorSegments, GridSpec.DisplayLineWidthMeters, "MROCKS/GridLinesMinor");
            _lineCount += minorSegments.Count / 2;

            _meshFilter.sharedMesh = _majorMesh;
            if (_minorMeshFilter != null) _minorMeshFilter.sharedMesh = _minorMesh;

            BuildCount++;
        }

        private Mesh BuildMesh(List<Vector3> segments, float ribbonWidth, string meshName)
        {
            if (_useLineTopology)
            {
                return GridMeshBuilder.Create(segments, meshName);
            }

            return GridMeshBuilder.CreateRibbon(segments, ribbonWidth, meshName);
        }

        /// <summary>
        /// 主線・補助線のマテリアルを用意する。<b>作れなければ線を描かない</b>（例外は投げない）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>ここで例外を投げると <see cref="WorldRenderer.Render"/> が中断し、
        /// ブロックが 1 個も描かれなくなる</b>（実機 2026-11-29）。
        /// グリッド線は「配置の目安」であって主役ではないので、描けないなら諦める。
        /// </para>
        /// <para>
        /// 失敗を<b>覚えない</b>（<c>null</c> のままにする）ので、次回の <see cref="Rebuild"/> で再試行する。
        /// </para>
        /// </remarks>
        private void EnsureMaterials()
        {
            if (_meshRenderer == null) return;

            if (_majorMaterial == null)
            {
                _majorMaterial = BlockMaterials.Create(
                    BlockMaterials.GridShaderName,
                    LineColorProperty,
                    WithAlpha(MajorLineColor, _majorAlpha),
                    "GridLinesMajor");

                // 線は「床の上に浮いている目安」なので影を落とさない（見た目が汚れる・負荷）。
                _meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _meshRenderer.receiveShadows = false;
            }

            if (_minorMaterial == null)
            {
                _minorMaterial = BlockMaterials.Create(
                    BlockMaterials.GridShaderName,
                    LineColorProperty,
                    WithAlpha(MinorLineColor, _minorAlpha),
                    "GridLinesMinor");
            }

            // マテリアルが無い（シェーダがビルドに含まれていない等）なら線は描かない。
            // Renderer を無効にしておくと「線が無い」ことが状態として読める。
            if (_majorMaterial == null)
            {
                _meshRenderer.enabled = false;
            }
            else if (_meshRenderer.sharedMaterial != _majorMaterial)
            {
                _meshRenderer.sharedMaterial = _majorMaterial;
            }

            if (_minorMeshRenderer != null)
            {
                if (_minorMaterial == null) _minorMeshRenderer.enabled = false;
                else if (_minorMeshRenderer.sharedMaterial != _minorMaterial)
                    _minorMeshRenderer.sharedMaterial = _minorMaterial;
            }
        }

        /// <summary>基底色の RGB を保ったまま α だけ差し替える。</summary>
        private static Color WithAlpha(Color baseColor, float alpha)
            => new Color(baseColor.r, baseColor.g, baseColor.b, Mathf.Clamp01(alpha));

        private static void DestroyMesh(ref Mesh mesh, MeshFilter filter)
        {
            if (mesh == null) return;

            if (filter != null && filter.sharedMesh == mesh) filter.sharedMesh = null;

            DestroyObject(mesh);
            mesh = null;
        }

        private static void DestroyObject(Object target)
        {
            if (target == null) return;

            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }
    }
}
