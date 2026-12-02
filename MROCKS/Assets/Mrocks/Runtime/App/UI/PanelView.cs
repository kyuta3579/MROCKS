namespace Mrocks.App.UI
{
    using UnityEngine;
    using UnityEngine.UI;

    /// <summary>
    /// 全パネル共通の土台。<c>EmptyUIBackplateWithCanvas</c> のインスタンス 1 つ = パネル 1 枚。
    /// 設計 03 §3.1 / §3.2。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>土台を流用する理由（設計 03 §3.1）:</b>ISDK の <c>PointableCanvas</c> +
    /// <c>PokeInteractable</c> + <c>RayInteractable</c> + <c>PlaneSurface</c> が既に組まれている。
    /// これを<b>作り直さない</b>。各パネルは <see cref="CanvasRoot"/> の中身だけを差し替える。
    /// </para>
    /// <para>
    /// <b>起動時の後片付け（<see cref="PrepareCanvas"/>）:</b>土台のプレハブはサンプルとして
    /// 板ポリゴン + 「PrimaryButton」を持つ。そのままだと (a) サンプルボタンが残り、
    /// (b)<c>CanvasRoot</c> の <c>HorizontalLayoutGroup</c> がこちらの要素を横並びにして座標を壊す。
    /// よって<b>サンプルの板と <c>HorizontalLayoutGroup</c> だけ</b>を外す。
    /// <c>PointableCanvas</c>/<c>PokeInteractable</c>/<c>RayInteractable</c> と、その
    /// <c>Surface</c> 子（<c>ClippedPlaneSurface</c>）は残す（これが入力の受け皿）。
    /// </para>
    /// <para>
    /// <b>寸法:</b><see cref="SetCanvasSize"/> で <c>CanvasRoot</c> の <c>sizeDelta</c> を決める。
    /// スケールは 0.0005 固定（設計 03 §3.2 の Meta 推奨値）。480px × 0.0005 = 0.24m。
    /// </para>
    /// <para>
    /// <b>レイヤ:</b>パネルは <c>UI</c>（5）。配置レイの <c>IsOverUI</c> がこの層への
    /// <c>Physics.Raycast</c> で判定する（設計 03 §1.4）。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(ExecutionOrder)]
    public abstract class PanelView : MonoBehaviour
    {
        /// <summary>設計 01 §8 の View（0）。</summary>
        public const int ExecutionOrder = 0;

        /// <summary>
        /// パネルの基準スケール（1px = 0.5mm）。設計 03 §3.2 の Meta 推奨値。
        /// </summary>
        /// <remarks>
        /// <b>これは「手に持つパネル」の値。</b>1.5m 先に置く起動ウィンドウでは、この値だと
        /// 480px × 0.0005 = 0.24m 幅しかなく視角 9° になって読めない（Play Mode で実測）。
        /// 各 View は <see cref="PanelScale"/> を上書きして、そのパネルの想定距離に合った
        /// 大きさにする。
        /// </remarks>
        public const float CanvasScale = 0.0005f;

        /// <summary>
        /// このパネルのスケール（1px あたりのメートル）。既定は <see cref="CanvasScale"/>。
        /// </summary>
        /// <remarks>
        /// 想定距離と視角の目安（設計 03 §3.2 の寸法 × ここで決めたスケール）:
        /// <list type="table">
        /// <item><term>StartupPanel</term><description>1.5m 先。480px × 0.0010 = 0.48m → 視角 18°</description></item>
        /// <item><term>ConfirmDialog</term><description>0.7m 先。400px × 0.0009 = 0.36m → 視角 29°</description></item>
        /// <item><term>ToolPanel / BlockPalette</term><description>手元 0.55m。480px × 0.0006 = 0.29m → 視角 30°</description></item>
        /// <item><term>StatusBanner</term><description>1.2m 先。600px × 0.0006 = 0.36m → 視角 17°</description></item>
        /// </list>
        /// </remarks>
        protected virtual float PanelScale => CanvasScale;

        private RectTransform _canvasRoot;
        private RectTransform _body;
        private bool _prepared;
        private bool _built;

        /// <summary>パネルの <c>CanvasRoot</c>（ワールド空間 Canvas）。</summary>
        protected RectTransform CanvasRoot
        {
            get
            {
                PrepareCanvas();
                return _canvasRoot;
            }
        }

        /// <summary>パネルの中身を入れる領域（<c>CanvasRoot</c> いっぱい）。</summary>
        protected RectTransform Body
        {
            get
            {
                PrepareCanvas();
                EnsureBuilt();
                return _body;
            }
        }

        /// <summary>このパネルが表示されているか。</summary>
        public bool IsVisible => isActiveAndEnabled && gameObject.activeInHierarchy;

        /// <summary><c>Awake</c> で 1 回だけ UI を組み立てる。</summary>
        /// <remarks>
        /// <b>ここで自分を非アクティブにしない。</b>シーンで最初から非アクティブの GameObject は
        /// <c>Awake</c> が走らないため、「<c>Awake</c> で隠す」と初回 <see cref="SetVisible"/>(true) の
        /// 直後に <c>Awake</c> が走って再び隠れてしまう。表示制御は <c>AppRoot</c> が一手に握る。
        /// </remarks>
        protected virtual void Awake()
        {
            EnsureBuilt();
        }

        /// <summary>
        /// UI を 1 回だけ組み立てる。非アクティブで置かれたパネルは <c>Awake</c> が走らないので、
        /// 公開 API からも呼べるようにしておく（<c>AppRoot</c> が先に <c>Show</c> を呼ぶ経路がある）。
        /// </summary>
        protected void EnsureBuilt()
        {
            if (_built) return;

            PrepareCanvas();
            if (_body == null) return;

            _built = true;
            BuildUi();
        }

        // ------------------------------------------------------------------
        // 公開 API
        // ------------------------------------------------------------------

        /// <summary>表示 / 非表示を切り替える。</summary>
        public void SetVisible(bool visible)
        {
            if (visible) EnsureBuilt();

            if (gameObject.activeSelf == visible) return;

            gameObject.SetActive(visible);

            // 非アクティブから戻した直後は Canvas の再構築がまだ走っていないので、
            // 表示直後に位置を合わせ直せるよう子の RectTransform を強制更新する。
            if (visible) Canvas.ForceUpdateCanvases();
        }

        /// <summary>ユーザーの目の前へ配置する（設計 03 §3.6）。</summary>
        public void PlaceInFront(Transform eye, float distance = PanelPlacement.DefaultDistance)
        {
            PanelPlacement.PlaceInFront(transform, eye, distance);
        }

        /// <summary>
        /// このパネルのワールド幅（m）。<c>CanvasRoot.sizeDelta.x * PanelScale</c>。設計 03 §3.8.7。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b><see cref="PanelScale"/> が <c>protected</c> なので、この計算は <see cref="PanelView"/> の中で行う。</b>
        /// サブクラスに「幅 × スケール」を書かせると、スケールを変えたパネルで片方だけ直し忘れる。
        /// </para>
        /// <para>
        /// <b>まだ組み立てていないパネルでも例外を投げない。</b><see cref="PrepareCanvas"/> は土台が無ければ
        /// 最小構成の Canvas を作る（<c>AddComponent</c> しただけのテスト用 GameObject）。
        /// その場合の寸法は RectTransform の既定値（100×100px）になる。<b>表示中のパネルは必ず
        /// <c>SetVisible(true)</c> → <c>EnsureBuilt</c> → <c>SetCanvasSize</c> を通っている</b>ので、
        /// <c>CollectOccupiedSlots</c> が読む値は常に実寸。
        /// </para>
        /// </remarks>
        public float WorldWidthMeters => MeasureCanvas().x * PanelScale;

        /// <summary>このパネルのワールド高さ（m）。設計 03 §3.8.7。</summary>
        public float WorldHeightMeters => MeasureCanvas().y * PanelScale;

        /// <summary>
        /// <c>CanvasRoot</c> の現在の <c>sizeDelta</c>（px）。未構築でも 0 を返す。
        /// </summary>
        /// <remarks>
        /// <see cref="PrepareCanvas"/> は土台が無ければ自分で作るので、<c>_prepared</c> を
        /// 見てから呼ぶ（測定だけのために GameObject を増やさない）。
        /// </remarks>
        private Vector2 MeasureCanvas()
        {
            if (!_prepared) PrepareCanvas();
            return _canvasRoot != null ? _canvasRoot.sizeDelta : Vector2.zero;
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        /// <summary>
        /// 土台の後片付けと <see cref="Body"/> の用意。何度呼んでも 1 回しか走らない。
        /// </summary>
        protected void PrepareCanvas()
        {
            if (_prepared) return;

            RectTransform rect = FindCanvasRoot();

            if (rect != null)
            {
                _canvasRoot = rect;
            }
            else
            {
                // 土台が無い（テスト用に素の GameObject へ付けた）場合は自分で作る。
                _canvasRoot = CreateFallbackCanvas();
            }

            _canvasRoot.localScale = Vector3.one * PanelScale;

            // 土台の RectTransform が「潰れた」状態（sizeDelta = 0）なら、localScale を書いても
            // 見た目が出ない。サイズは各 View が SetCanvasSize で必ず設定する。

            // HorizontalLayoutGroup が残っていると、こちらが置いた座標を上書きされる。
            // Destroy はフレーム末まで効かないので、先に無効化して 1 フレームの破綻も避ける。
            var layout = _canvasRoot.GetComponent<HorizontalLayoutGroup>();
            if (layout != null)
            {
                layout.enabled = false;
                Destroy(layout);
            }

            // サンプルの板（PrimaryButton 付き）は**破棄する**。非アクティブ化だけだと
            // インスタンス化の時点で TMP（TextMeshProUGUI）が初期化され、
            // TMP Essentials 未インポートのこのプロジェクトでは "TMP Importer" ダイアログが出る。
            // 中身はすべて UiFactory（レガシー Text）で作り直すので、残す理由が無い。
            Transform sample = _canvasRoot.Find("UIBackplate");
            if (sample != null)
            {
                sample.gameObject.SetActive(false);
                Destroy(sample.gameObject);
            }

            // 土台の Surface 系は CanvasRoot いっぱいに広がっているので触らない。
            _body = UiFactory.CreateStretch(_canvasRoot, "Body");
            _prepared = true;
        }

        /// <summary>
        /// パネルの 3D コライダーを用意する。設計 03 §1.4 の <c>IsOverUI</c> が
        /// <c>Physics.Raycast</c> で UI 層を見るため、uGUI の <c>Graphic</c> だけでは拾えない。
        /// </summary>
        /// <remarks>
        /// <b>uGUI 側のレイ判定は既存の <c>Surface</c>（<c>ClippedPlaneSurface</c>）が担う。</b>
        /// このコライダーは「ブロック配置レイが UI を指しているか」の判定専用で、
        /// ISDK の RayInteractor は <c>RayInteractable</c> 経由で uGUI を触る（Physics を使わない）。
        /// </remarks>
        protected void EnsureUiCollider()
        {
            EnsureBuilt();

            if (_canvasRoot.GetComponent<BoxCollider>() != null) return;

            var collider = _canvasRoot.gameObject.AddComponent<BoxCollider>();
            collider.isTrigger = true;

            _canvasRoot.gameObject.layer = UiFactory.UiLayer;

            // Canvas 上の 1px は <see cref="PanelScale"/> メートル。
            // コライダーは CanvasRoot のローカル空間なので、ワールドで 2cm になる厚みを px で指定する。
            float thicknessPx = 0.02f / PanelScale;
            collider.size = new Vector3(_canvasRoot.sizeDelta.x, _canvasRoot.sizeDelta.y, thicknessPx);
            collider.center = Vector3.zero;

            // 子も UI レイヤに揃える（GraphicRaycaster はレイヤを見ないが、
            // Physics.Raycast の対象に含めるためと、デバッグ時の識別のため）。
            var children = GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < children.Length; i++) children[i].gameObject.layer = UiFactory.UiLayer;
        }

        /// <summary>
        /// <c>CanvasRoot</c> のサイズ（px）を決める。設計 03 §3.2 の寸法表。
        /// </summary>
        protected void SetCanvasSize(float width, float height)
        {
            PrepareCanvas();
            _canvasRoot.sizeDelta = new Vector2(width, height);

            // XR の Game View（--source screen / Simulator）では、worldCamera が null や
            // 「無効なカメラ」の World Space Canvas が描画されないことがある（Play Mode で実測:
            // 土台のプレハブは無効な 'Pointable Canvas Module' カメラを指していて、パネルが消えた）。
            // 有効なカメラを明示する。
            EnsureWorldCamera();
        }

        /// <summary>
        /// <c>Canvas.worldCamera</c> を有効なカメラへ直す。
        /// </summary>
        /// <remarks>
        /// <b>毎フレームではなく、無効なときだけ直す。</b>土台の <c>PointableCanvas</c> は
        /// 自分の <c>_canvas.worldCamera</c> を OnEnable で上書きするため、一度直しても
        /// 戻されることがある。安い判定（null チェックと <c>isActiveAndEnabled</c>）なので
        /// <c>LateUpdate</c> から呼んで整合を保つ。
        /// </remarks>
        private void EnsureWorldCamera()
        {
            if (_canvasRoot == null) return;

            var canvas = _canvasRoot.GetComponent<Canvas>();
            if (canvas == null) return;
            if (IsUsableCamera(canvas.worldCamera)) return;

            Camera resolved = ResolveWorldCamera();
            if (resolved != null) canvas.worldCamera = resolved;
        }

        private void LateUpdate()
        {
            EnsureWorldCamera();
        }

        /// <summary>Canvas の描画に使えるカメラか（非 null かつ有効）。</summary>
        private static bool IsUsableCamera(Camera camera)
            => camera != null && camera.isActiveAndEnabled;

        /// <summary>
        /// UI を描くカメラ。<b>有効なカメラだけを選ぶ</b>。
        /// </summary>
        /// <remarks>
        /// <see cref="Camera.main"/> は「有効かつ MainCamera タグ」のカメラを返すが、
        /// このシーンには <c>Pointable Canvas Module</c> という無効なカメラも存在する。
        /// 無効なカメラを <c>Canvas.worldCamera</c> に入れると World Space Canvas が
        /// 描画されなくなる（Play Mode で実測: パネルがまったく見えない）。
        /// </remarks>
        private static Camera ResolveWorldCamera()
        {
            GameObject anchor = GameObject.Find("/OVRCameraRig/TrackingSpace/CenterEyeAnchor");
            if (anchor != null)
            {
                var camera = anchor.GetComponent<Camera>();
                if (camera != null && camera.isActiveAndEnabled) return camera;
            }

            Camera main = Camera.main;
            if (main != null && main.isActiveAndEnabled) return main;

            // 最後の手段: 有効なカメラを 1 つ。
            Camera[] cameras = Camera.allCameras;
            for (int i = 0; i < cameras.Length; i++)
            {
                if (cameras[i] != null && cameras[i].isActiveAndEnabled) return cameras[i];
            }

            return null;
        }

        /// <summary>パネル上部を基準に置く（<see cref="UiFactory.PlaceTop"/> の糖衣）。</summary>
        protected static RectTransform PlaceTop(
            RectTransform rect, float top, float height, float left = 12f, float right = 12f)
            => UiFactory.PlaceTop(rect, top, height, left, right);

        /// <summary>サブクラスが UI を組み立てる。</summary>
        protected abstract void BuildUi();

        /// <summary>
        /// ワールド空間 Canvas（<c>CanvasRoot</c>）を探す。プレハブインスタンスでも
        /// 素の子でも動くよう、名前一致で子孫を探す。
        /// </summary>
        private RectTransform FindCanvasRoot()
        {
            var direct = transform.Find("CanvasRoot") as RectTransform;
            if (direct != null) return direct;

            RectTransform[] children = GetComponentsInChildren<RectTransform>(includeInactive: true);
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i].name != "CanvasRoot") continue;
                if (children[i].GetComponent<Canvas>() == null) continue;
                return children[i];
            }

            return null;
        }

        /// <summary>土台が無いときに最小構成の Canvas を作る（EditMode / PlayMode テスト用）。</summary>
        private RectTransform CreateFallbackCanvas()
        {
            var go = new GameObject("CanvasRoot", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            go.layer = UiFactory.UiLayer;

            var rect = (RectTransform)go.transform;
            rect.SetParent(transform, worldPositionStays: false);
            rect.localPosition = Vector3.zero;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one * CanvasScale;

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;

            return rect;
        }
    }
}
