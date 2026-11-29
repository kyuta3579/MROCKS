namespace Mrocks.Platform.Quest.Rig
{
    using UnityEngine;
    using Oculus.Interaction.Input;

    /// <summary>
    /// <c>OVRCameraRigRef._ovrCameraRig</c> が null のまま起動した場合の最後の砦。設計 01 §4.4。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ要るか:</b><c>OVRComprehensiveInteractionRig.prefab</c>（<c>Library/PackageCache</c> 配下 =
    /// 読み取り専用）の既定値が <c>_ovrCameraRig: {fileID: 0}</c> なので、Building Blocks から
    /// リグを追加し直すとシーン配線が抜けた状態で保存される。その状態で起動すると
    /// <c>TrackingToWorldTransformerOVR.get_Transform</c> が毎フレーム
    /// <c>NullReferenceException</c> を出す（Phase 1 で実測: 1963 件）。
    /// </para>
    /// <para>
    /// <b>「バグを隠す」のではなく「シーンデータの欠落を実行時に自己修復する」。</b>
    /// 修復したら必ず 1 回 <c>LogWarning</c> を出す。根本原因（シーン配線漏れ）はログに残り続ける。
    /// </para>
    /// <para>
    /// 実行順は <c>OVRCameraRigRef</c>（-90）より前の <see cref="ExecutionOrder"/>（-1000）。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(ExecutionOrder)]
    public sealed class QuestRigAutoWiring : MonoBehaviour
    {
        /// <summary>設計 01 §4.4 / §8 の実行順。<c>OVRCameraRigRef</c>（-90）より前。</summary>
        public const int ExecutionOrder = -1000;

        [SerializeField, Tooltip("修復対象の OVRCameraRigRef。未設定ならシーン内から探す")]
        private OVRCameraRigRef _rigRef;

        [SerializeField, Tooltip("代入する OVRCameraRig。未設定ならシーン内から探す")]
        private OVRCameraRig _cameraRig;

        [SerializeField, Tooltip("修復したときに警告を出す")]
        private bool _logWhenRepaired = true;

        /// <summary>このコンポーネントが配線を修復したか（テスト・診断用）。</summary>
        public bool DidRepair { get; private set; }

        // ------------------------------------------------------------------
        // Unity ライフサイクル
        // ------------------------------------------------------------------

        private void Awake()
        {
            Wire();
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        private void Wire()
        {
            if (_rigRef == null)
            {
#if UNITY_2023_1_OR_NEWER
                _rigRef = FindAnyObjectByType<OVRCameraRigRef>(FindObjectsInactive.Include);
#else
                _rigRef = FindObjectOfType<OVRCameraRigRef>(true);
#endif
            }

            if (_rigRef == null) return;

            // 既に配線済みなら何もしない（正常系。ログも出さない）。
            if (_rigRef.CameraRig != null) return;

            if (_cameraRig == null)
            {
#if UNITY_2023_1_OR_NEWER
                _cameraRig = FindAnyObjectByType<OVRCameraRig>(FindObjectsInactive.Include);
#else
                _cameraRig = FindObjectOfType<OVRCameraRig>(true);
#endif
            }

            if (_cameraRig == null)
            {
                Debug.LogError(
                    "[MROCKS] QuestRigAutoWiring: OVRCameraRigRef._ovrCameraRig が null で、" +
                    "シーンに OVRCameraRig も見つかりません。トラッキングが壊れます。" +
                    "シーンに OVRCameraRig を置いてください。");
                return;
            }

            _rigRef.InjectInteractionOVRCameraRig(_cameraRig);
            DidRepair = true;

            if (_logWhenRepaired)
            {
                Debug.LogWarning(
                    $"[MROCKS] QuestRigAutoWiring: {_rigRef.name}.OVRCameraRigRef._ovrCameraRig が null でした。" +
                    $"'{_cameraRig.name}' で実行時修復しました。シーン側の配線漏れが原因です" +
                    "（OVRComprehensiveInteractionRig プリファブの既定値が null のため）。" +
                    "`unity command component set_field` でシーンにも保存してください。");
            }
        }
    }
}
