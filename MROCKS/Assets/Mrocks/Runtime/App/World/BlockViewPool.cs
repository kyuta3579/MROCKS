namespace Mrocks.App.World
{
    using System.Collections.Generic;
    using UnityEngine;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>
    /// 配置済みブロックの GameObject プール。設計 02 §6 手順 1 と 4、設計 04 T7-1。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>1 セル = 1m の立方体を <see cref="Transform.localScale"/> で拡縮する</b>（設計 02 §2.3）。
    /// メッシュは共有なので、寸法ごとにメッシュを作らない。
    /// </para>
    /// <para>
    /// <b>プレハブは Inspector / シーンから渡す</b>（<see cref="Prefab"/>）。未設定なら
    /// <see cref="GameObject.CreatePrimitive"/> で立方体を作る。これにより EditMode テストと
    /// Simulator 検証がシーン配線に依存しない（プレハブが無くても描画が止まらない）。
    /// </para>
    /// <para>
    /// <b>色はマテリアルで持つ（プロパティブロックは使わない）。</b>
    /// SRP Batcher 有効時（<c>GraphicsSettings.useScriptableRenderPipelineBatching == true</c>、
    /// 実測）はプロパティブロックによる <c>UnityPerMaterial</c> プロパティの上書きが
    /// 無効になり、全ブロックが白くなる不具合が出た。
    /// 代わりに <see cref="BlockMaterialCache"/>（色 × 透明度ごとの遅延生成キャッシュ）を使う。
    /// </para>
    /// </remarks>
    public sealed class BlockViewPool
    {
        /// <summary>不透明ブロックの色プロパティ（<c>MROCKS/BlockOccluded</c>）。</summary>
        public const string LitColorProperty = "_BaseColor";

        /// <summary>輪郭・プレビューの色プロパティ（<c>MROCKS/BlockOutline</c> 系）。</summary>
        public const string UnlitColorProperty = "_BaseColor";

        private readonly Transform _root;
        private readonly Stack<BlockView> _idle = new Stack<BlockView>();
        private readonly List<BlockView> _rented = new List<BlockView>();
        private readonly BlockMaterialCache _materials = new BlockMaterialCache();

        /// <summary>コンストラクタ。</summary>
        /// <param name="root">貸し出す GameObject の親。null ならルート直下に作る。</param>
        /// <param name="prefab">1m 立方体のプレハブ。<c>null</c> なら実行時生成する。</param>
        public BlockViewPool(Transform root, GameObject prefab = null)
        {
            _root = root;
            Prefab = prefab;
        }

        /// <summary>1m 立方体のプレハブ。設定すると以降の <see cref="Rent"/> が使う。</summary>
        public GameObject Prefab { get; set; }

        /// <summary>
        /// 貸し出す GameObject のレイヤ。既定は <c>MrocksBlock</c>（配置レイのヒット対象）。
        /// </summary>
        /// <remarks>
        /// プレビューは <c>MrocksPreview</c> にすること。<c>MrocksBlock</c> にすると
        /// 自分自身のプレビューへ配置レイが当たり、意図しない位置に吸着する。
        /// </remarks>
        public int Layer { get; set; } = -1;

        /// <summary>貸出中の数。</summary>
        public int ActiveCount => _rented.Count;

        /// <summary>未使用（プール内で待機中）の数。</summary>
        public int IdleCount => _idle.Count;

        /// <summary>貸出中のビュー（描画対象）。</summary>
        public IReadOnlyList<BlockView> Active => _rented;

        /// <summary>このプールが作ったマテリアルのキャッシュ（テスト・診断用）。</summary>
        public BlockMaterialCache Materials => _materials;

        /// <summary>1 個借りる。<see cref="BlockView.SourceIndex"/> は -1 で返る。</summary>
        public BlockView Rent()
        {
            BlockView view = _idle.Count > 0 ? _idle.Pop() : Create();

            view.SourceIndex = -1;
            view.gameObject.SetActive(true);
            _rented.Add(view);
            return view;
        }

        /// <summary>
        /// 返却する。プールが作っていない <see cref="BlockView"/> は<b>壊さず無視する</b>
        /// （二重返却や、外部が作ったビューを渡された場合に例外を出さない）。
        /// </summary>
        public void Return(BlockView view)
        {
            if (view == null) return;

            int index = _rented.IndexOf(view);
            if (index < 0) return;

            _rented.RemoveAt(index);
            Recycle(view);
        }

        /// <summary>借りているものをすべて返す（設計 02 §6 手順 1）。</summary>
        public void ReturnAll()
        {
            for (int i = _rented.Count - 1; i >= 0; i--)
            {
                Recycle(_rented[i]);
            }

            _rented.Clear();
        }

        /// <summary>ブロックの位置・回転・スケール・見た目をまとめて設定する（設計 02 §6 手順 4）。</summary>
        public void Apply(BlockView view, BlockData block, GridFrame frame)
        {
            if (view == null || block == null) return;

            Transform t = view.transform;
            t.position = frame.CellCenterToWorld(block.Cell, block.SizeCells);
            t.rotation = Quaternion.Euler(0f, frame.YawDegrees, 0f);
            t.localScale = GridFrame.ScaleFor(block.SizeCells);

            ApplyAppearance(view, block.Color, block.AlphaPercent);
        }

        /// <summary>色と透明度（%）だけを適用する（プレビューからの再利用に備えて分離してある）。</summary>
        public void ApplyAppearance(BlockView view, BlockColorId color, int alphaPercent)
            => ApplyAppearance(view, BlockAppearanceResolver.Resolve(color, alphaPercent));

        /// <summary>色と透明度（0..1）だけを適用する。</summary>
        public void ApplyAppearance(BlockView view, BlockColorId color, float alpha01)
            => ApplyAppearance(view, BlockAppearanceResolver.Resolve(color, alpha01));

        /// <summary>解決済みの見た目を適用する（<see cref="WorldRenderPlanner"/> の結果をそのまま渡せる）。</summary>
        /// <remarks>
        /// <b>マテリアルを作れなかったら、その 1 個を描かないだけにする。</b>
        /// シェーダがビルドに含まれていない（実機 2026-11-29）と
        /// <see cref="BlockMaterials.Create"/> は <c>null</c> を返す。
        /// ここで例外を投げると <see cref="WorldRenderer.Render"/> のブロックループごと止まり、
        /// <b>1 個も描かれない</b>状態になる。したがってレンダラを無効化して先へ進む。
        /// </remarks>
        public void ApplyAppearance(BlockView view, BlockAppearance appearance)
        {
            if (view == null) return;

            Material material = _materials.Get(appearance);
            Renderer renderer = view.Renderer;

            if (material == null)
            {
                if (renderer != null) renderer.enabled = false;
                return;
            }

            // 以前に失敗したビューをプールから再利用したときに描画が戻るようにする。
            if (renderer != null && !renderer.enabled) renderer.enabled = true;

            view.SetMaterial(material);
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        private void Recycle(BlockView view)
        {
            if (view == null) return;

            view.SourceIndex = -1;
            view.gameObject.SetActive(false);
            _idle.Push(view);
        }

        private BlockView Create()
        {
            GameObject instance = Prefab != null
                ? Object.Instantiate(Prefab)
                : GameObject.CreatePrimitive(PrimitiveType.Cube);

            if (_root != null) instance.transform.SetParent(_root, worldPositionStays: false);

            instance.name = "Block";
            instance.layer = Layer >= 0 ? Layer : MrocksLayers.BlockIndex;

            var view = instance.GetComponent<BlockView>();
            if (view == null) view = instance.AddComponent<BlockView>();

            // 削除（レイヒット）と配置レイのヒット対象にするため当たり判定が要る。
            // CreatePrimitive は Cube の BoxCollider を自分で付けるので二重にならない。
            if (instance.GetComponent<Collider>() == null) instance.AddComponent<BoxCollider>();

            return view;
        }
    }

    /// <summary>MROCKS が使うシェーダ名とマテリアル生成。</summary>
    /// <remarks>
    /// <para>
    /// <b>遮蔽は SDK の標準経路（<c>OcclusionShadersMode = SoftOcclusion</c>）に乗る。</b>
    /// 遮蔽の種類（SOFT / HARD）は SDK のグローバルキーワードが決め、
    /// <c>MROCKS/BlockOccluded</c> / <c>MROCKS/BlockOutline</c> は
    /// <c>multi_compile</c> で両方のバリアントを持つ。
    /// </para>
    /// <para>
    /// <b>安全弁として <c>_OcclusionEnabled</c> も見る。</b>SDK のマクロはキーワードが立っていれば
    /// 無条件に <c>output *= occlusionValue</c> するため、深度が未準備の瞬間に
    /// 遮蔽率 0 を返すと<b>ブロックが完全に消える</b>。
    /// <c>_OcclusionEnabled</c> は「MROCKS 側が深度を受信済みと判断したか」を表し、
    /// これが 0 の間はマクロを呼ばない。
    /// </para>
    /// <para>
    /// どちらのシェーダも <c>Resources/</c> 配下なのでビルドに必ず含まれる。
    /// </para>
    /// </remarks>
    public static class BlockMaterials
    {
        /// <summary>配置済みブロック本体。<c>Assets/Mrocks/Resources/MrocksBlockOccluded.shader</c>。</summary>
        public const string LitShaderName = "MROCKS/BlockOccluded";

        /// <summary>透明度 0% の輪郭。<c>Assets/Mrocks/Resources/MrocksBlockOutline.shader</c>。</summary>
        public const string UnlitShaderName = "MROCKS/BlockOutline";

        /// <summary>グリッド線。<c>Assets/Mrocks/Resources/MrocksUnlit.shader</c>（遮蔽なし・設計 04 T7）。</summary>
        /// <remarks>
        /// <b>URP 標準の Unlit を使わない（実機 2026-11-29）。</b>
        /// URP 標準の Unlit は <see cref="Shader.Find"/> が<b>実機ビルドで <c>null</c></b> を返す。
        /// どのマテリアルからも参照されず
        /// <c>GraphicsSettings.m_AlwaysIncludedShaders</c> にも入っていないため、
        /// プレイヤービルドから<b>除外される</b>。エディタでは全シェーダを検索できるので
        /// 再現しない（これが「エディタでは正常・実機だけ描画されない」の真因）。
        /// 自前シェーダは <c>Resources/</c> 配下なので常にビルドへ含まれる。
        /// </remarks>
        public const string GridShaderName = "MROCKS/Unlit";

        /// <summary>
        /// プレビューの輪郭（発光）。<c>Assets/Mrocks/Resources/MrocksPreviewGlow.shader</c>（加算合成）。
        /// </summary>
        /// <remarks>
        /// <b>URP 標準の Unlit では実現できない</b>（<c>_EmissionColor</c> が無く、加算合成の切り替えが
        /// <c>shader_feature_local</c> なのでビルドで剥がれ得る）。詳細は
        /// <see cref="CreatePreviewGlow"/> を参照。
        /// </remarks>
        public const string PreviewGlowShaderName = "MROCKS/PreviewGlow";

        /// <summary>
        /// シェーダが見つからないときの代替。<c>Assets/Mrocks/Resources/MrocksUnlit.shader</c>。
        /// </summary>
        /// <remarks>
        /// <b>必ずビルドに含まれるシェーダでなければ意味が無い。</b>以前は URP 標準の Unlit を
        /// 代替にしていたが、これも同じ理由でビルドから除外されるため
        /// <b>代替も <c>null</c> になる</b>という循環に陥っていた（実機 2026-11-29）。
        /// <c>Resources/</c> 配下は常にビルドへ含まれる。
        /// </remarks>
        public const string FallbackShaderName = "MROCKS/Unlit";

        /// <summary>半透明の描画順（<c>UnityEngine.Rendering.RenderQueue.Transparent</c> = 3000）。</summary>
        public const int TransparentRenderQueue = 3000;

        /// <summary>
        /// 遮蔽を ON/OFF するグローバル float の名前。<c>MROCKS/BlockOccluded</c> と
        /// <c>MROCKS/BlockOutline</c> が読む。
        /// </summary>
        /// <remarks>
        /// <b>意味は「深度テクスチャを受信済みか」であり、遮蔽の種類ではない。</b>
        /// 種類（SOFT / HARD）は SDK のグローバルキーワードが決める。
        /// <b>制御するのは <c>MROCKS.Platform.Quest</c> の <c>EnvironmentDepthOcclusionProvider</c>
        /// だけ</b>（<c>App</c> からは触らない）。深度が準備できた後に 1、それ以外は 0。
        /// 定数の正典は <see cref="Mrocks.Platform.OcclusionGlobals"/>（依存の向きを守るため）。
        /// </remarks>
        public const string OcclusionEnabledKeyword = Mrocks.Platform.OcclusionGlobals.OcclusionEnabledProperty;

        /// <summary>見た目に対応するマテリアルを新規作成する。</summary>
        /// <param name="appearance">色・透明度・種別。</param>
        public static Material CreateFor(BlockAppearance appearance)
        {
            switch (appearance.Kind)
            {
                case BlockSurfaceKind.PreviewOutline:
                    return CreatePreviewGlow(appearance.Color);

                case BlockSurfaceKind.TransparentOutline:
                    return Create(
                        UnlitShaderName,
                        UnlitColorProperty,
                        appearance.Color,
                        $"Outline_{appearance.ColorId}",
                        transparent: true);

                default:
                    return Create(
                        LitShaderName,
                        LitColorProperty,
                        appearance.Color,
                        $"Lit_{appearance.ColorId}_{appearance.AlphaPercent}",
                        transparent: appearance.AlphaPercent < BlockSpec.MaxAlphaPercent);
            }
        }

        /// <summary>ブロックの色プロパティ名（<c>MROCKS/BlockOccluded</c>）。</summary>
        public const string LitColorProperty = BlockViewPool.LitColorProperty;

        /// <summary>輪郭の色プロパティ名（<c>MROCKS/BlockOutline</c>）。</summary>
        public const string UnlitColorProperty = BlockViewPool.UnlitColorProperty;

        /// <summary>
        /// 実行時マテリアルを作る。<b>シェーダが見つからなければ <c>null</c> を返す</b>
        /// （呼び出し側は描画をスキップする）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b><c>new Material(null)</c> を絶対に呼ばない（実機 2026-11-29）。</b>
        /// <see cref="Shader.Find"/> は<b>プレイヤービルドでビルドに含まれないシェーダ</b>に対して
        /// <c>null</c> を返す（エディタでは全シェーダを検索できるので再現しない）。
        /// 以前は代替シェーダも同じくビルド外の URP Unlit だったため両方 <c>null</c> になり、
        /// <see cref="Material"/> のコンストラクタが <see cref="System.ArgumentNullException"/> を投げ、
        /// <see cref="WorldRenderer.Render"/> のブロック描画ループまで巻き添えで止まっていた。
        /// </para>
        /// <para>
        /// 色はマテリアル自体に設定する（プロパティブロックは SRP Batcher で無効になるため使わない）。
        /// </para>
        /// </remarks>
        /// <param name="shaderName">シェーダ名。見つからなければ <see cref="FallbackShaderName"/>。</param>
        /// <param name="colorProperty">色プロパティ名。</param>
        /// <param name="color">設定する色。</param>
        /// <param name="label">マテリアル名の接尾辞。</param>
        /// <param name="transparent">
        /// 半透明として描くか。URP シェーダは <c>Surface Type</c> がキーワードで決まるため、
        /// <c>_Surface</c> / <c>_Blend</c> とキーワードを明示する（自前シェーダは
        /// ブレンド式がシェーダに固定なので影響しない）。
        /// </param>
        public static Material Create(
            string shaderName,
            string colorProperty,
            Color color,
            string label,
            bool transparent = false)
        {
            Shader shader = ResolveShader(shaderName);
            if (shader == null) return null;

            var material = new Material(shader)
            {
                name = $"MROCKS/{label}",
                hideFlags = HideFlags.HideAndDontSave,
                enableInstancing = true
            };

            if (material.HasProperty(colorProperty)) material.SetColor(colorProperty, color);

            if (transparent)
            {
                // URP シェーダ向けのキーワード。自前シェーダには無いプロパティなので影響しない。
                if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
                if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
                material.SetOverrideTag("RenderType", "Transparent");
                material.renderQueue = TransparentRenderQueue;
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }

            return material;
        }

        /// <summary>
        /// シェーダ解決の差し替え口。<b>テスト専用</b>（実運用では常に <c>null</c>）。
        /// </summary>
        /// <remarks>
        /// <b>なぜ要るか。</b>「シェーダが 1 つも見つからない」状況は、ビルドからの除外
        /// （実機 2026-11-29）でしか起こらない。エディタでは <c>Resources/</c> のシェーダが
        /// 必ず見つかるため、<c>null</c> を返す経路をテストから再現できない。
        /// ここだけ差し替えて「例外を投げず <c>null</c> を返す」ことを固定する。
        /// </remarks>
        internal static System.Func<string, Shader> ShaderResolverForTest { get; set; }

        /// <summary>
        /// 名前からシェーダを解決する。<b>見つからなければ <c>null</c></b>（例外は投げない）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// 指定名 → <see cref="FallbackShaderName"/> の順に探す。
        /// どちらも無ければ <see cref="Debug.LogError"/> を<b>1 回だけ</b>出して <c>null</c> を返す。
        /// </para>
        /// <para>
        /// <b>1 回だけにした理由:</b>この経路はブロック 1 個ごと・色ごとに通るので、
        /// 毎回出すとログが埋まって他の情報（<c>[MROCKS][DIAG]</c>）が読めなくなる。
        /// 同一名の再報告は抑制し、別名なら報告する。
        /// </para>
        /// </remarks>
        public static Shader ResolveShader(string shaderName)
        {
            Shader shader = FindShader(shaderName);
            if (shader != null) return shader;

            if (!string.Equals(shaderName, FallbackShaderName, System.StringComparison.Ordinal))
            {
                Shader fallback = FindShader(FallbackShaderName);
                if (fallback != null)
                {
                    ReportMissingShader(shaderName, resolved: true);
                    return fallback;
                }
            }

            ReportMissingShader(shaderName, resolved: false);
            return null;
        }

        /// <summary>1 段の解決（差し替え口を経由する）。</summary>
        private static Shader FindShader(string shaderName)
        {
            if (string.IsNullOrEmpty(shaderName)) return null;

            System.Func<string, Shader> resolver = ShaderResolverForTest;
            return resolver != null ? resolver(shaderName) : Shader.Find(shaderName);
        }

        /// <summary>
        /// シェーダが見つからなかったことを 1 回だけ記録する。
        /// </summary>
        /// <remarks>
        /// <see cref="Debug.LogError"/> を使うのは、これが<b>実機でブロックが描かれない</b>に
        /// 直結する不具合だから（警告だと見落とす）。
        /// </remarks>
        private static void ReportMissingShader(string shaderName, bool resolved)
        {
            if (_reportedMissingShaders.Contains(shaderName)) return;

            _reportedMissingShaders.Add(shaderName);

            if (resolved)
            {
                Debug.LogError(
                    $"[MROCKS] シェーダ '{shaderName}' が見つかりません。" +
                    $"'{FallbackShaderName}' で代用します。" +
                    "（ビルドに含まれていない可能性があります）");
                return;
            }

            Debug.LogError(
                $"[MROCKS] シェーダ '{shaderName}' も代替 '{FallbackShaderName}' も見つかりません。" +
                "マテリアルを作れないため、この見た目は描画しません" +
                "（アプリは停止しません）。Resources/ 配下のシェーダがビルドに含まれているか確認してください。");
        }

        /// <summary>報告済みのシェーダ名（同じエラーを繰り返さない）。</summary>
        private static readonly System.Collections.Generic.HashSet<string> _reportedMissingShaders
            = new System.Collections.Generic.HashSet<string>();

        /// <summary>
        /// 「シェーダが見つからない」を報告した<b>種類数</b>（テスト・診断用）。
        /// </summary>
        /// <remarks>
        /// ブロック 1 個ごとに通る経路なので、<b>同じ失敗を繰り返し出さない</b>ことを
        /// ログ本文ではなくこの数で固定できるようにしてある。
        /// </remarks>
        internal static int MissingShaderReportCount => _reportedMissingShaders.Count;

        /// <summary>
        /// 報告済みの記録を消す（テスト用）。実運用では呼ばない。
        /// </summary>
        internal static void ResetMissingShaderReports() => _reportedMissingShaders.Clear();

        /// <summary>
        /// <b>加算合成</b>のプレビュー用マテリアルを作る（輪郭を「発光して見える」ようにする）。
        /// <b>シェーダが見つからなければ <c>null</c></b>（例外は投げない）。
        /// </summary>
        /// <param name="color">マテリアルの色。</param>
        /// <remarks>
        /// <para>
        /// <b>URP Unlit は使わない。</b>理由は 2 つ（どちらも実測）:
        /// </para>
        /// <list type="number">
        /// <item><description>
        /// URP Unlit に <c>_EmissionColor</c> は無い（<c>Unlit.shader</c> の Properties は
        /// <c>_BaseMap</c> / <c>_BaseColor</c> / <c>_Cutoff</c> と内部プロパティのみ）。
        /// </description></item>
        /// <item><description>
        /// 透明パスは <c>#pragma shader_feature_local_fragment _SURFACE_TYPE_TRANSPARENT</c> で切り替わる。
        /// <c>shader_feature_local</c> は「ビルドに含まれるマテリアルがそのキーワードを使って
        /// いなければ剥がされる」ため、<b>実行時にマテリアルプロパティを書き換えて加算合成に
        /// する方式は、ビルドでマゼンタ（シェーダエラー色）になり得る</b>。
        /// 実際に Play Mode の再入でプロパティが既定値へ戻り、マゼンタで描かれるのを観測した。
        /// </description></item>
        /// </list>
        /// <para>
        /// そこで <c>Assets/Mrocks/Resources/MrocksPreviewGlow.shader</c>（<c>Blend SrcAlpha One</c> /
        /// <c>ZWrite Off</c> / <c>Cull Front</c> の専用 URP シェーダ）を使う。
        /// <c>Resources/</c> 配下なのでビルドに必ず含まれ、キーワード剥がれの影響も受けない。
        /// </para>
        /// </remarks>
        public static Material CreatePreviewGlow(Color color)
        {
            Shader shader = FindShader(PreviewGlowShaderName);

            if (shader == null)
            {
                ReportMissingShader(PreviewGlowShaderName, resolved: true);

                // 代用時は「明るくした色の Unlit」。加算にはできないので光っては見えない。
                return Create(
                    FallbackShaderName,
                    BlockViewPool.UnlitColorProperty,
                    color,
                    "PreviewOutlineFallback",
                    transparent: true);
            }

            var material = new Material(shader)
            {
                name = "MROCKS/PreviewOutline",
                hideFlags = HideFlags.HideAndDontSave,
                enableInstancing = true
            };

            if (material.HasProperty(BlockViewPool.UnlitColorProperty))
            {
                material.SetColor(BlockViewPool.UnlitColorProperty, color);
            }

            return material;
        }
    }
}
