namespace Mrocks.App.Interaction
{
    using UnityEngine;
    using Mrocks.App.World;
    using Mrocks.Core.Contracts;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>
    /// 削除モードの「中指し」表示（レイ先端のポインタ + 削除対象の赤い輪郭）。2026-11-30 のユーザー要望。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>解いていた問題:</b>削除モードで「何が消えるか」が分からない。配置モードには
    /// <see cref="BlockPreviewVisual"/> の配置プレビューがあるが、削除モードでは
    /// 配置プレビューを出さない（「ここに置く」と誤解させないため）ので、
    /// <b>レイがどこを指しているか・何に当たっているかが一切見えなかった</b>。
    /// </para>
    /// <list type="table">
    /// <item>
    /// <term>ポインタ</term>
    /// <description>
    /// レイ先端の小さな赤い球（直径 <see cref="PointerDiameterMeters"/>）。
    /// 何も無い空間を指しているときも出す。
    /// </description>
    /// </item>
    /// <item>
    /// <term>輪郭</term>
    /// <description>
    /// 削除対象のブロックを <see cref="DeleteHighlightPlanner.OutlineScale"/>（1.05）倍した
    /// 赤い加算合成の箱。対象が決まっているときだけ出す。
    /// </description>
    /// </item>
    /// </list>
    /// <para>
    /// <b>表示の有無は毎フレーム <see cref="DeleteHighlightPlanner"/> に決めさせる。</b>
    /// モードが配置へ戻った瞬間に <see cref="DeleteHighlightState.Hidden"/> が返り、
    /// <see cref="Hide"/> が呼ばれるので<b>消し忘れが構造的に起きない</b>。
    /// イベント購読ではなくポーリングにしたのは、モード変更の経路が
    /// パレット UI・<see cref="BlockPlacementController.Mode"/> の直接代入・テストの 3 つあり、
    /// イベントだと経路を 1 つ足したときに購読が漏れるため。
    /// </para>
    /// <para>
    /// <b>シェーダは <c>Resources/</c> 配下のものだけを使う</b>（`findings.md` §22）。
    /// <list type="bullet">
    /// <item><description>
    /// 輪郭: <c>MROCKS/PreviewGlow</c>（加算合成・<c>Cull Front</c>）。箱の輪郭に適している。
    /// </description></item>
    /// <item><description>
    /// ポインタ: <c>MROCKS/Unlit</c>（<c>Cull Off</c>）。<b>球に <c>Cull Front</c> を使うと
    /// 手前半球が捨てられ、対象ブロックの内側に隠れて見えなくなる</b>（実測）。
    /// </description></item>
    /// </list>
    /// URP 標準の Unlit は実機ビルドで <c>Shader.Find</c> が <c>null</c> を返すため
    /// <b>使わない</b>（受け入れ条件 6）。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class DeleteHighlightVisual : MonoBehaviour
    {
        /// <summary>削除モードのポインタの直径（m）。1〜2cm のうち 2cm。</summary>
        /// <remarks>
        /// <b>実機で見て調整する前提の値</b>。小さすぎると見えず、大きすぎるとブロックを隠す。
        /// </remarks>
        public const float PointerDiameterMeters = 0.02f;

        /// <summary>ポインタの加算量（0..1）。輪郭より強くして「ここを指している」を優先する。</summary>
        public const float PointerAlpha = 0.85f;

        [SerializeField, Tooltip("配置コントローラ。未設定ならシーン内から探す")]
        private BlockPlacementController _placement;

        [SerializeField, Tooltip("レイの供給元を束ねるルーター。未設定ならシーン内から探す")]
        private BlockRayRouter _router;

        private BlockViewPool _pool;
        private BlockView _outline;
        private Transform _pointer;
        private MeshRenderer _pointerRenderer;
        private Material _pointerMaterial;

        /// <summary>ポインタが表示中か（テスト・診断用）。</summary>
        public bool IsPointerVisible => _pointer != null && _pointer.gameObject.activeSelf;

        /// <summary>輪郭が表示中か（テスト・診断用）。</summary>
        public bool IsOutlineVisible => _outline != null && _outline.gameObject.activeSelf;

        /// <summary>ポインタの Transform（テスト・診断用）。</summary>
        public Transform Pointer => _pointer;

        /// <summary>輪郭の Transform（テスト・診断用）。</summary>
        public Transform Outline => _outline != null ? _outline.transform : null;

        /// <summary>使用中のポインタのシェーダ名（受け入れ条件 6 の確認用）。</summary>
        public string ShaderName => _pointerMaterial != null && _pointerMaterial.shader != null
            ? _pointerMaterial.shader.name
            : BlockMaterials.GridShaderName;

        private void Awake()
        {
            ResolveReferences();
            EnsureViews();
            Hide();
        }

        private void OnDestroy()
        {
            _pool?.Materials?.Dispose();
            _pool = null;
            _outline = null;
            _pointer = null;

            DestroyObject(_pointerMaterial);
            _pointerMaterial = null;
            _pointerRenderer = null;
        }

        private void Update()
        {
            ResolveReferences();

            // モードは毎フレーム読み直す（イベント購読より漏れない・遅延しない）。
            PlacementMode mode = _placement != null ? _placement.Mode : PlacementMode.Place;
            PlacementTarget target = _placement != null ? _placement.LastTarget : PlacementTarget.None;

            IBlockRaySource source = _router != null ? _router.ActivePrimary : null;
            Ray ray = source != null ? source.Ray : default;
            bool hasRay = source != null && BlockPlacementPlanner.IsRayUsable(ray);

            WorldData world = _placement?.Session?.World;

            DeleteHighlightState state = DeleteHighlightPlanner.Resolve(
                mode,
                target,
                world?.Frame ?? default,
                world,
                ray,
                hasRay);

            Apply(state);
        }

        /// <summary>状態をそのまま反映する（テストから直接呼べる）。</summary>
        public void Apply(in DeleteHighlightState state)
        {
            EnsureViews();

            if (state.ShowPointer)
            {
                ShowPointer(state.PointerPosition);
            }
            else
            {
                SetActiveSafe(_pointer != null ? _pointer.gameObject : null, false);
            }

            if (state.ShowOutline && _outline != null)
            {
                Transform t = _outline.transform;
                t.position = state.OutlineCenter;
                t.rotation = state.OutlineRotation;
                t.localScale = state.OutlineScale;

                // 削除は「取り消せない」ので、ブロックの色に依らず必ず赤で示す。
                _pool.ApplyAppearance(_outline, BlockAppearanceResolver.ResolvePreviewOutline(BlockColorId.Red));
                SetActiveSafe(_outline.gameObject, true);
            }
            else
            {
                SetActiveSafe(_outline != null ? _outline.gameObject : null, false);
            }
        }

        /// <summary>ポインタと輪郭の両方を隠す。<b>削除モードを抜けたら必ずここへ来る</b>。</summary>
        public void Hide()
        {
            SetActiveSafe(_pointer != null ? _pointer.gameObject : null, false);
            SetActiveSafe(_outline != null ? _outline.gameObject : null, false);
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        private void ShowPointer(Vector3 position)
        {
            if (_pointer == null) return;

            _pointer.position = position;
            _pointer.rotation = Quaternion.identity;

            // 球は 1m 直径のプリミティブなので、スケール = 直径。
            _pointer.localScale = Vector3.one * PointerDiameterMeters;

            SetActiveSafe(_pointer.gameObject, true);
        }

        private void ResolveReferences()
        {
            if (_placement == null) _placement = FindAnyObjectByType<BlockPlacementController>();
            if (_router == null) _router = FindAnyObjectByType<BlockRayRouter>();
        }

        private void EnsureViews()
        {
            _pool ??= new BlockViewPool(transform)
            {
                // プレビューと同じレイヤ。配置レイのヒット対象にしない。
                Layer = MrocksLayers.PreviewIndex
            };

            _outline ??= RentOutline();

            if (_pointer == null) CreatePointer();
        }

        private BlockView RentOutline()
        {
            BlockView view = _pool.Rent();
            view.name = "DeleteHighlightOutline";
            view.SourceIndex = -1;

            // 輪郭は当たり判定を持たない（削除レイが自分の輪郭に当たると対象がずれる）。
            Collider collider = view.GetComponent<Collider>();
            if (collider != null) DestroyObject(collider);

            return view;
        }

        /// <summary>
        /// ポインタ（小さな球）を作る。<see cref="BlockViewPool"/> は立方体を貸すので、
        /// ポインタだけは専用に作る（点を指す用途に箱は向かない）。
        /// </summary>
        private void CreatePointer()
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "DeleteHighlightPointer";
            go.transform.SetParent(transform, worldPositionStays: false);
            go.layer = MrocksLayers.PreviewIndex;

            // 当たり判定は不要（削除レイが自分のポインタに当たらないようにする）。
            Collider collider = go.GetComponent<Collider>();
            if (collider != null) DestroyObject(collider);

            _pointerRenderer = go.GetComponent<MeshRenderer>();
            if (_pointerRenderer != null)
            {
                _pointerRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _pointerRenderer.receiveShadows = false;

                _pointerMaterial = CreatePointerMaterial();
                if (_pointerMaterial != null) _pointerRenderer.sharedMaterial = _pointerMaterial;
                else _pointerRenderer.enabled = false;
            }

            _pointer = go.transform;
            go.SetActive(false);
        }

        /// <summary>
        /// ポインタのマテリアルを作る。<b><c>MROCKS/Unlit</c>（両面・通常 α ブレンド）を使う</b>。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b><c>MROCKS/PreviewGlow</c> をポインタに使ってはいけない（実測）。</b>あのシェーダは
        /// <c>Cull Front</c> で「わずかに大きい箱の裏面」だけを描く。箱の輪郭には正しいが、
        /// <b>球では手前半球が捨てられ、奥半球だけが描かれる</b>。奥半球は対象ブロックの内側にあり
        /// <c>ZTest LEqual</c> で深度に負けるため、<b>ポインタが完全に見えなくなる</b>。
        /// </para>
        /// <para>
        /// <c>MROCKS/Unlit</c> は <c>Cull Off</c> なので手前半球が描かれ、当たった面の上に
        /// 赤い点として見える。<c>Resources/</c> 配下なのでビルドにも必ず含まれる。
        /// </para>
        /// </remarks>
        private static Material CreatePointerMaterial()
        {
            Color linear = PaletteSpec.Linear(BlockColorId.Red);

            var color = new Color(
                Mathf.Min(1f, linear.r + BlockAppearanceResolver.PreviewGlowFloor),
                linear.g,
                linear.b,
                PointerAlpha);

            return BlockMaterials.Create(
                BlockMaterials.GridShaderName, BlockViewPool.UnlitColorProperty, color, "DeletePointer",
                transparent: true);
        }

        private static void SetActiveSafe(GameObject go, bool active)
        {
            if (go == null) return;
            if (go.activeSelf != active) go.SetActive(active);
        }

        private static void DestroyObject(Object target)
        {
            if (target == null) return;

            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }
    }
}
