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
    /// <b>床ポリゴンが無い（矩形の）とき</b>は <see cref="Rebuild(GridFrame)"/> で yaw が変わっても
    /// メッシュを作り直さない（±10m の正方形はフレームローカルで固定。Transform の回転だけで正しい）。
    /// </para>
    /// <para>
    /// <b>床ポリゴンが与えられたら、その内側にクリップする</b>（設計 03 §1.6.5。2026-12-01）。
    /// 作り直すのは<b>ポリゴンの指紋が変わったとき</b>と、<b>ポリゴンがある状態で yaw が変わったとき</b>
    /// （不変条件 I41）。原点だけの変更では作り直さない。
    /// </para>
    /// <para>
    /// <b>なぜ「ポリゴンがあるときだけ」yaw で作り直すか（設計 02 §2.5.7 / 不変条件 D38）:</b>
    /// クリップ形状はワールドの床ポリゴンを <see cref="GridFrame.WorldToLocal"/> でローカルへ落として
    /// 作るので、<b>yaw が変わればローカル形状も回る</b>。指紋はワールド座標で取るため yaw の変化を
    /// 見ておらず、以前は「回してもクリップ形状が古いまま残る = グリッドが現実の床からずれる」バグだった。
    /// 矩形はローカルで固定なので該当しない（作り直すと押すたびに 162 本を再生成する無駄になる）。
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

        /// <summary>
        /// 直近にメッシュを作ったときの床ポリゴンの指紋（ワールド XZ）。
        /// <see cref="FloorPolygonFingerprint.None"/>（0）= 矩形（床未検出）。
        /// </summary>
        /// <remarks>
        /// <b>指紋が変わったときだけメッシュを作り直す</b>（設計 03 §1.6.5.4 / 不変条件 I41）。
        /// 原点再設定のたびに 162 本を再生成すると、原点を動かす操作が重くなる。
        /// <b>yaw はワールド座標の指紋に出ない</b>ので、ポリゴンがあるときは別に
        /// <see cref="_builtYawDegrees"/> で判定する（設計 02 §2.5.7）。
        /// </remarks>
        private int _polygonFingerprint = FloorPolygonFingerprint.None;

        /// <summary>
        /// 直近にメッシュを作ったときの yaw（度）。<b>ポリゴンがあるときだけ意味を持つ。</b>
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>クリップ形状は yaw に依存する</b>（<see cref="ToLocalPolygon"/> が
        /// <see cref="GridFrame.WorldToLocal"/> でローカルへ落とすため）。ワールド座標の指紋だけを見ると
        /// yaw の変化を見落とし、<b>グリッドが現実の床からずれる</b>（設計 02 §2.5.7）。
        /// </para>
        /// <para>
        /// <b>作り直したときだけ更新する。</b>毎回更新すると、矩形のときに「yaw が変わった」と
        /// 判定し続ける状態が残り、次にポリゴンが来たときの判定が読めなくなる。
        /// 初期値 <c>0</c> は <see cref="GridFrame.Default"/> の yaw と同じで、
        /// 初回は <c>_majorMesh == null</c> で必ず作るので問題ない。
        /// </para>
        /// </remarks>
        private float _builtYawDegrees;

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
        /// Transform で表現でき、作り直しが要らない（この経路は<b>矩形</b>に戻すので、
        /// yaw の変化でも作り直さない。設計 02 §2.5.7）。
        /// <b>床ポリゴンを渡したい場合は
        /// <see cref="Rebuild(GridFrame, IReadOnlyList{Vector2})"/> を使う</b>。
        /// </remarks>
        public void Rebuild(GridFrame frame) => RebuildInternal(frame, null);

        /// <summary>
        /// 座標系に合わせて再生成し、グリッドを<b>床ポリゴンの内側にクリップ</b>する。設計 03 §1.6.5.4。
        /// </summary>
        /// <param name="frame">採用する座標系。</param>
        /// <param name="floorPolygonWorldXZ">
        /// 床のポリゴン（<b>ワールド XZ</b>）。<c>null</c> / 3 点未満なら矩形のグリッドへ戻す。
        /// </param>
        /// <remarks>
        /// <para>
        /// <b>ポリゴンの指紋が変わったときだけメッシュを作り直す</b>（不変条件 I41）。
        /// 原点だけの変更では Transform だけが動く（既存の設計意図を維持）。
        /// </para>
        /// <para>
        /// <b>ポリゴンがある状態で yaw が変わったときも作り直す</b>（設計 02 §2.5.7 / D38）。
        /// ローカルへ落としてからクリップするので、yaw が変わればクリップ形状も回る。
        /// </para>
        /// <para>
        /// <b>ワールド → ローカルの変換は入口で 1 回だけ。</b>出力はこれまでどおりフレームローカル座標で、
        /// Transform が原点・yaw を表現する（不変条件 I43）。
        /// </para>
        /// <para>
        /// <b>線が 0 本でも正常</b>（<see cref="LineCount"/> が 0・例外なし・トーストなし。不変条件 I42）。
        /// 狭い床に立っても異常ではないので、矩形へフォールバックしない（設計 03 §1.6.5.5）。
        /// </para>
        /// </remarks>
        public void Rebuild(GridFrame frame, IReadOnlyList<Vector2> floorPolygonWorldXZ)
            => RebuildInternal(frame, floorPolygonWorldXZ);

        /// <summary>両方の <see cref="Rebuild(GridFrame)"/> が通る共通経路。</summary>
        private void RebuildInternal(GridFrame frame, IReadOnlyList<Vector2> polygonWorldXZ)
        {
            EnsureComponents();

            // テスト用の失敗注入（実運用では null）。WorldRenderer の隔離を検証するために使う。
            if (RebuildFailureForTest != null) throw RebuildFailureForTest;

            _frame = frame;
            transform.position = frame.Origin;
            transform.rotation = Quaternion.Euler(0f, frame.YawDegrees, 0f);

            // ★ここが「床に合わせる」の変更点。指紋が変わったときだけメッシュを作り直す。
            // ワールド座標のまま指紋を取るのは、原点再設定で無駄に作り直さないため（§1.6.5.4）。
            int fingerprint = FloorPolygonFingerprint.Of(polygonWorldXZ);
            bool polygonChanged = fingerprint != _polygonFingerprint;

            // クリップ形状は yaw に依存する（ToLocalPolygon が WorldToLocal を掛ける）。
            // ただし矩形はフレームローカルで固定なので、Transform の回転だけで正しくなる。
            // → yaw で作り直すのは「ポリゴンがあるときだけ」（設計 02 §2.5.7 / D38）。
            bool hasPolygon = polygonWorldXZ != null && polygonWorldXZ.Count >= 3;
            bool yawChanged = hasPolygon && !Mathf.Approximately(_builtYawDegrees, frame.YawDegrees);

            if (_majorMesh == null || polygonChanged || yawChanged)
            {
                BuildMeshes(polygonWorldXZ);
                _polygonFingerprint = fingerprint;

                // 作り直したときだけ更新する（矩形のときは触らない）。
                if (hasPolygon) _builtYawDegrees = frame.YawDegrees;
            }

            // 補助線の GameObject も原点・yaw に追従させる（子なので Transform は自動だが、
            // 生成直後は親の Transform を継承しないため明示的に合わせる）。
            SyncMinorTransform();

            // 線が 0 本でもマテリアルは用意する（次に床が広がったとき作り直さないため。§1.6.5.5）。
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

        /// <summary>
        /// 主線・補助線の 2 メッシュを作る。床ポリゴンがあればその内側にクリップする。
        /// </summary>
        /// <param name="polygonWorldXZ">
        /// 床のポリゴン（ワールド XZ）。<c>null</c> / 3 点未満なら矩形（従来どおり）。
        /// </param>
        /// <remarks>
        /// <b>ワールド → フレームローカルの変換はここで行う。</b>変換規則は <see cref="GridFrame"/> に
        /// 任せ（<see cref="GridFrame.WorldToLocal"/>）、このクラスは 2 か所目の変換式を持たない。
        /// 高さは <c>frame.Origin.y</c> に落とす（クリップは XZ の 2D 判定。1mm の浮かせは
        /// <see cref="GridMeshBuilder.CreateRibbon"/> が担う）。
        /// </remarks>
        private void BuildMeshes(IReadOnlyList<Vector2> polygonWorldXZ = null)
        {
            List<Vector2> polygonLocalXZ = ToLocalPolygon(polygonWorldXZ);

            List<Vector3> majorSegments = GridLineClipper.BuildClippedSegments(
                polygonLocalXZ,
                GridLineSpec.HalfSizeMetersX,
                GridLineSpec.HalfSizeMetersZ,
                GridSpec.DisplayLineStepMeters,
                majorOnly: true);

            List<Vector3> minorSegments = GridLineClipper.BuildClippedSegments(
                polygonLocalXZ,
                GridLineSpec.HalfSizeMetersX,
                GridLineSpec.HalfSizeMetersZ,
                GridSpec.DisplayLineStepMeters,
                majorOnly: false);

            DestroyMesh(ref _majorMesh, _meshFilter);
            DestroyMesh(ref _minorMesh, _minorMeshFilter);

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

        /// <summary>ワールド XZ のポリゴンをフレームローカル XZ へ落とす。<c>null</c> なら <c>null</c>。</summary>
        private List<Vector2> ToLocalPolygon(IReadOnlyList<Vector2> polygonWorldXZ)
        {
            if (polygonWorldXZ == null || polygonWorldXZ.Count < 3) return null;

            float height = _frame.Origin.y;
            var local = new List<Vector2>(polygonWorldXZ.Count);

            for (int i = 0; i < polygonWorldXZ.Count; i++)
            {
                Vector2 world = polygonWorldXZ[i];
                Vector3 point = _frame.WorldToLocal(new Vector3(world.x, height, world.y));
                local.Add(new Vector2(point.x, point.z));
            }

            return local;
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
