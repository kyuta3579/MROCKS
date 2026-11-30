namespace Mrocks.App.Visuals
{
    using System.Reflection;
    using System.Collections.Generic;
    using UnityEngine;
    using Oculus.Interaction;

    /// <summary>
    /// ハンドトラッキング時に実機の手へ重ねて描かれる <b>CG の手（3D ポリゴン）</b>を隠す。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ必要か。</b>Quest 3 のパススルーでは現実の手がそのまま見える。そこへ Interaction SDK の
    /// <see cref="HandVisual"/> がボーンに追従する手のメッシュを重ねるため、
    /// 「現実の手の上に 3D ポリゴンの手が二重に見える」状態になる。
    /// <c>wants.md</c> の「現実の手を表示する仕組みを取り、CG の手でのオクルージョンは採用しない」に合わせ、
    /// 既定で CG の手を消す。
    /// </para>
    /// <para>
    /// <b>なぜ <see cref="HandVisual.ForceOffVisibility"/> だけでは足りないか。</b>
    /// <see cref="HandVisual"/> が実際に面倒を見るのは 1 つの <see cref="SkinnedMeshRenderer"/> だけで、
    /// どちらを見るかは <c>ISDK_OPENXR_HAND</c>（ビルド時の define）で
    /// <c>_skinnedMeshRenderer</c> / <c>_openXRSkinnedMeshRenderer</c> が切り替わる。
    /// シーンには両系統（<c>OculusHand_L/R</c> と <c>OpenXRLeftHand/RightHand</c>）が同居しているため、
    /// <b>両方を明示的に無効化する</b>（二重の防御）。
    /// </para>
    /// <para>
    /// <b>毎フレーム適用しない。</b><see cref="HandVisual.ForceOffVisibility"/> を立てておけば、
    /// <c>HandVisual.UpdateVisibility()</c> は追跡中でも自前で <c>enabled = false</c> を維持する。
    /// ここは <c>Awake</c> / <c>OnEnable</c> と、<c>HandVisual.Start()</c>（実行順 0）の後に 1 度だけ適用する。
    /// 実行中に切り替えたいときは <see cref="SetVisualsHidden"/> を呼ぶ（将来 UI から呼ぶ想定）。
    /// </para>
    /// <para>
    /// <b>反射を使う理由。</b>上記 2 つのフィールドは private で、どちらが「有効」かはコンパイル define 依存。
    /// ランタイム側からは <c>UnityEditor.SerializedObject</c> が使えないため
    /// <see cref="System.Reflection"/> で読む。両フィールドは <see cref="HandVisual"/> 自身が
    /// プロパティ経由で参照しているので、IL2CPP のストリッピングでも消えない。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(ExecutionOrder)]
    public sealed class HandVisualVisibility : MonoBehaviour
    {
        /// <summary><see cref="HandVisual"/>（実行順 0）の後に <c>Awake</c> / <c>Start</c> を走らせる。</summary>
        public const int ExecutionOrder = 100;

        /// <summary><see cref="HandVisual"/> が管理する Oculus 系レンダラの private フィールド名。</summary>
        public const string PrimaryRendererFieldName = "_skinnedMeshRenderer";

        /// <summary><see cref="HandVisual"/> が管理する OpenXR 系レンダラの private フィールド名。</summary>
        public const string OpenXRRendererFieldName = "_openXRSkinnedMeshRenderer";

        private const BindingFlags PrivateInstance =
            BindingFlags.Instance | BindingFlags.NonPublic;

        [SerializeField, Tooltip("CG の手を隠す。既定で ON（wants.md の「CG の手は使わない」）")]
        private bool _hideHandVisuals = true;

        [SerializeField, Tooltip("左手の HandVisual。未設定ならシーンから自動解決する")]
        private HandVisual _leftHandVisual;

        [SerializeField, Tooltip("右手の HandVisual。未設定ならシーンから自動解決する")]
        private HandVisual _rightHandVisual;

        private readonly List<HandVisual> _targets = new List<HandVisual>();
        private readonly List<RendererEntry> _renderers = new List<RendererEntry>();

        private bool _captured;

        /// <summary>いま CG の手を隠す設定か（<see cref="SetVisualsHidden"/> で変更する）。</summary>
        /// <remarks>
        /// <b>適用結果ではなく設定値</b>を返す。EditMode では <c>Awake</c> が走らないため
        /// （<c>ExecuteAlways</c> ではない）、適用結果を返すと「まだ適用していない」を
        /// 「表示する設定」と誤読する。呼び出し側が知りたいのは設定のほう。
        /// </remarks>
        public bool AreVisualsHidden
        {
            get { return _hideHandVisuals; }
        }

        /// <summary>
        /// 実行中に CG の手の表示を切り替える。UI から呼ぶ想定。
        /// </summary>
        /// <param name="hidden"><c>true</c> で隠す（既定）。<c>false</c> で元の表示へ戻す。</param>
        public void SetVisualsHidden(bool hidden)
        {
            _hideHandVisuals = hidden;
            Apply();
        }

        /// <summary>左手の <see cref="HandVisual"/> を差し替えて再適用する。<b>テスト用</b>。</summary>
        internal void SetLeftHandForTest(HandVisual hand)
        {
            _leftHandVisual = hand;
            Rebuild();
        }

        /// <summary>右手の <see cref="HandVisual"/> を差し替えて再適用する。<b>テスト用</b>。</summary>
        internal void SetRightHandForTest(HandVisual hand)
        {
            _rightHandVisual = hand;
            Rebuild();
        }

        /// <summary><c>_hideHandVisuals</c> に保存されている値。<b>テスト用</b>。</summary>
        internal bool IsHideHandVisualsForTest
        {
            get { return _hideHandVisuals; }
        }

        /// <summary>対象を集め直す（<see cref="SetLeftHandForTest"/> 等の後）。</summary>
        private void Rebuild()
        {
            _captured = false;
            Apply();
        }

        private void Awake()
        {
            Capture();
            Apply();
        }

        private void OnEnable()
        {
            Apply();
        }

        private void Start()
        {
            // HandVisual.Start() が UpdateVisibility() でレンダラを触るため、その後に 1 度だけ適用し直す。
            // 毎フレームは回さない（ForceOffVisibility が追跡中も維持する）。
            Apply();
        }

        /// <summary>対象とレンダラを集める。レンダラの元の <c>enabled</c> は<b>最初に見た値</b>を保持する。</summary>
        private void Capture()
        {
            if (_captured)
            {
                return;
            }

            _targets.Clear();

            if (_leftHandVisual != null)
            {
                _targets.Add(_leftHandVisual);
            }

            if (_rightHandVisual != null && _rightHandVisual != _leftHandVisual)
            {
                _targets.Add(_rightHandVisual);
            }

            // 配線漏れで動かなくならないよう、シーンの HandVisual を全て足す。
            // カメラリグ直下の左右に加え、HandReticle 配下にも CG の手（SyntheticHand）が居るため、
            // 「指定が無ければ」ではなく<b>常に</b>拾う（二重に隠しても害はない）。
            HandVisual[] found =
                UnityEngine.Object.FindObjectsByType<HandVisual>(FindObjectsInactive.Include);
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] != null && !_targets.Contains(found[i]))
                {
                    _targets.Add(found[i]);
                }
            }

            for (int i = 0; i < _targets.Count; i++)
            {
                CaptureRenderers(_targets[i]);
            }

            _captured = true;
        }

        /// <summary>
        /// 1 つの <see cref="HandVisual"/> 配下のレンダラを集める。
        /// <b>HandVisual が管理する 2 つは専用フィールドで扱い</b>、子の走査からは除く（二重に触らない）。
        /// </summary>
        private void CaptureRenderers(HandVisual hand)
        {
            if (hand == null)
            {
                return;
            }

            SkinnedMeshRenderer primary = GetRenderer(hand, PrimaryRendererFieldName);
            SkinnedMeshRenderer openXR = GetRenderer(hand, OpenXRRendererFieldName);

            AddRenderer(primary, managedByHandVisual: true);
            AddRenderer(openXR, managedByHandVisual: true);

            SkinnedMeshRenderer[] children =
                hand.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < children.Length; i++)
            {
                SkinnedMeshRenderer child = children[i];
                if (child == null || child == primary || child == openXR)
                {
                    continue;
                }

                AddRenderer(child);
            }
        }

        private static SkinnedMeshRenderer GetRenderer(HandVisual hand, string fieldName)
        {
            FieldInfo field = typeof(HandVisual).GetField(fieldName, PrivateInstance);
            return field == null ? null : field.GetValue(hand) as SkinnedMeshRenderer;
        }

        private void AddRenderer(SkinnedMeshRenderer renderer, bool managedByHandVisual = false)
        {
            if (renderer == null)
            {
                return;
            }

            for (int i = 0; i < _renderers.Count; i++)
            {
                if (_renderers[i].Renderer == renderer)
                {
                    return;
                }
            }

            _renderers.Add(new RendererEntry
            {
                Renderer = renderer,
                Enabled = renderer.enabled,
                ManagedByHandVisual = managedByHandVisual,
            });
        }

        /// <summary>現在の設定を <see cref="HandVisual"/> とレンダラへ反映する。</summary>
        /// <remarks>
        /// <b>レンダラを先、<see cref="HandVisual.ForceOffVisibility"/> を後に書く。</b>
        /// 後者はセッターの中で <c>UpdateVisibility()</c> を走らせるので、順番が逆だと
        /// 「隠すのをやめた瞬間に未追跡で <c>false</c> になった」直後にこちらが <c>true</c> を
        /// 書き戻してしまう。SDK に最後の判断をさせる。
        /// </remarks>
        private void Apply()
        {
            Capture();

            bool hide = _hideHandVisuals;

            for (int i = 0; i < _renderers.Count; i++)
            {
                RendererEntry entry = _renderers[i];
                if (entry.Renderer == null)
                {
                    continue;
                }

                entry.Renderer.enabled = hide ? false : RestoreValue(entry);
            }

            for (int i = 0; i < _targets.Count; i++)
            {
                HandVisual hand = _targets[i];
                if (hand == null)
                {
                    continue;
                }

                hand.ForceOffVisibility = hide;
            }
        }

        /// <summary>
        /// 隠すのをやめたときの <c>enabled</c>。
        /// </summary>
        /// <remarks>
        /// <b><see cref="HandVisual"/> が持つ 2 つは「元の値」を信用しない。</b>
        /// 起動直後は未追跡で <c>enabled = false</c> のことが多く、その値を復元すると
        /// 手が追跡されても二度と表示されない。<c>true</c> へ戻して
        /// <c>HandVisual.UpdateVisibility()</c>（<c>ForceOffVisibility = false</c> で即座に走る）に
        /// 追跡状態から決め直させる。それ以外（子のレンダラ）は元の値をそのまま戻す。
        /// </remarks>
        private static bool RestoreValue(RendererEntry entry)
        {
            return entry.ManagedByHandVisual ? true : entry.Enabled;
        }

        /// <summary>対象レンダラと、隠す前の <c>enabled</c>（戻すときの基準）。</summary>
        private struct RendererEntry
        {
            public SkinnedMeshRenderer Renderer;

            public bool Enabled;

            /// <summary><see cref="HandVisual"/> が直接 <c>enabled</c> を操作する 2 つのどちらか。</summary>
            public bool ManagedByHandVisual;
        }
    }
}
