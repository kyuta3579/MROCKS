namespace Mrocks.App.World
{
    using UnityEngine;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>
    /// 原点マーカー（床の十字）を <see cref="GridFrame.Origin"/> に置く。設計 04 T7-5。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>wants.md</c> の「ユーザーが立つ床の位置を (x, y, z) = (0, 0, 0) とする」を可視化する。
    /// 原点が動いたことが一目で分かることが目的なので、4 本の腕を持つ十字にする。
    /// </para>
    /// <para>
    /// グリッド線と同じメッシュ方式（<see cref="MeshTopology.Lines"/> を 1 ドローコール）を使う。
    /// 線の色はグリッドより濃く（α 0.9）して原点を強調する。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class OriginMarkerRenderer : MonoBehaviour
    {
        /// <summary>十字の色。グリッド線より濃くして原点を強調する。</summary>
        public static readonly Color MarkerColor = new Color(1f, 1f, 1f, 0.9f);

        /// <summary>十字 1 本の腕の長さ（セル数）。0.5m * 2 = 1.0m。</summary>
        private const int ArmCells = 2;

        private const string ColorProperty = "_BaseColor";

        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private Mesh _mesh;
        private Material _material;

        private void Awake()
        {
            Ensure();
        }

        private void OnDestroy()
        {
            if (_meshFilter != null && _meshFilter.sharedMesh == _mesh) _meshFilter.sharedMesh = null;

            if (_mesh != null)
            {
                if (Application.isPlaying) Destroy(_mesh);
                else DestroyImmediate(_mesh);
            }

            if (_material != null)
            {
                if (Application.isPlaying) Destroy(_material);
                else DestroyImmediate(_material);
            }
        }

        /// <summary>
        /// テスト用の失敗注入。<b><c>null</c> 以外なら <see cref="Rebuild"/> がその例外を投げる</b>。
        /// 実運用では常に <c>null</c>（<see cref="WorldRenderer"/> の隔離の検証専用）。
        /// </summary>
        internal System.Exception RebuildFailureForTest { get; set; }

        /// <summary>原点に置く。y は床（<see cref="GridFrame.Origin"/> の y = 0）に合わせる。</summary>
        public void Rebuild(GridFrame frame)
        {
            // テスト用の失敗注入（実運用では null）。
            if (RebuildFailureForTest != null) throw RebuildFailureForTest;

            Ensure();

            transform.position = frame.Origin;
            transform.rotation = Quaternion.Euler(0f, frame.YawDegrees, 0f);

            if (_mesh == null)
            {
                _mesh = GridMeshBuilder.Create(BuildCross(), "MROCKS/OriginMarker");
                _meshFilter.sharedMesh = _mesh;
            }
        }

        /// <summary>十字の線分（フレームローカル）。</summary>
        public static Vector3[] BuildCross()
        {
            float arm = ArmCells * GridSpec.CellSizeMeters;

            return new[]
            {
                new Vector3(-arm, 0f, 0f), new Vector3(arm, 0f, 0f),
                new Vector3(0f, 0f, -arm), new Vector3(0f, 0f, arm)
            };
        }

        private void Ensure()
        {
            if (_meshFilter == null) _meshFilter = GetComponent<MeshFilter>();
            if (_meshRenderer == null) _meshRenderer = GetComponent<MeshRenderer>();

            if (_meshRenderer == null) return;

            if (_material == null)
            {
                _material = BlockMaterials.Create(
                    BlockMaterials.GridShaderName, ColorProperty, MarkerColor, "OriginMarker");

                _meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _meshRenderer.receiveShadows = false;
            }

            // マテリアルを作れなければ十字は描かない（例外にしない・他を止めない）。
            // 実機 2026-11-29: ここで null を sharedMaterial に入れると
            // 以降の描画経路が壊れるため、Renderer ごと無効にして諦める。
            if (_material == null)
            {
                _meshRenderer.enabled = false;
                return;
            }

            _meshRenderer.sharedMaterial = _material;
        }
    }
}
