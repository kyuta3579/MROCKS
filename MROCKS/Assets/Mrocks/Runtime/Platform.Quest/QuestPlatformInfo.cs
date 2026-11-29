namespace Mrocks.Platform.Quest
{
    using UnityEngine;

    /// <summary>
    /// Quest（Android）向けの <see cref="IPlatformInfo"/>。設計 01 §5.1。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Editor と実機を区別する。</b>Editor 上で Meta XR Simulator を動かしているときは
    /// <c>UNITY_EDITOR</c> が真で <c>UNITY_ANDROID</c> は偽（Editor のプラットフォームが Android でも
    /// 実行は Editor）。したがって <see cref="IsEditor"/> を併記し、ログでは
    /// <c>quest(editor)</c> のように出す。<c>UNITY_EDITOR</c> と プラットフォーム define を
    /// 混同しないための明示的な区別。
    /// </para>
    /// <para>
    /// この値でゲームロジックを分岐させてはならない（分岐は asmdef の <c>includePlatforms</c> と
    /// interface 差し替えで行う。設計 01 §5.6）。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class QuestPlatformInfo : MonoBehaviour, IPlatformInfo
    {
        /// <summary>プラットフォーム識別子。</summary>
        public const string QuestPlatformId = "quest";

        /// <inheritdoc />
        public string PlatformId => QuestPlatformId;

        /// <inheritdoc />
        public string DisplayName
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return "Meta Quest (Android)";
#elif UNITY_EDITOR
                return "Meta Quest (Editor / Simulator)";
#else
                return "Meta Quest (unknown build target)";
#endif
            }
        }

        /// <inheritdoc />
        public bool IsEditor
        {
            get
            {
#if UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }
    }
}
