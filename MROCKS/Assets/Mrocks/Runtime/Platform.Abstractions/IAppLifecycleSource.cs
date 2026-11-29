namespace Mrocks.Platform
{
    using System;

    /// <summary>
    /// アプリの入力フォーカス / 中断状態。設計 03 §2.1。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ抽象が要るか:</b><c>OVRManager</c> は Meta SDK の型であり、
    /// <c>MROCKS.App</c> の asmdef は <c>Oculus.VR</c> を参照しない（設計 01 §1.1）。
    /// フォーカス状態を interface 越しに受け取ることで、visionOS 実装を追加しても
    /// <c>InputFocusGate</c> / <c>UnsavedChangesWatcher</c> が無変更で済む。
    /// </para>
    /// <para>
    /// <b>プラットフォーム別の供給元（設計 03 §6.6）:</b>
    /// </para>
    /// <list type="table">
    /// <item><term>Quest</term><description><c>OVRManager.InputFocusLost/Acquired</c> +
    /// <c>HMDMounted/Unmounted</c> + <c>OnApplicationPause</c></description></item>
    /// <item><term>visionOS</term><description><c>OnApplicationFocus</c> / <c>OnApplicationPause</c>
    /// （OS が同等の通知を出す。実装は将来）</description></item>
    /// </list>
    /// <para>
    /// <b>Quest の重要な性質:</b>Universal Menu を開いたときは <see cref="InputFocusLost"/> だけが来て
    /// <see cref="Paused"/> は来ない（設計 W10）。アプリは動作を続けるので、未保存変更の保護は
    /// <see cref="InputFocusLost"/> にも付ける必要がある（設計 03 §5.4）。
    /// </para>
    /// <para>
    /// <b>購読解除の責務:</b>Quest 実装は <c>OVRManager</c> の <b>static</b> イベントを購読する。
    /// 実装側が <c>OnDisable</c> / <c>OnDestroy</c> で必ず解除すること（解除漏れはリークと
    /// 破棄済みオブジェクトへのコールバックになる）。
    /// </para>
    /// </remarks>
    public interface IAppLifecycleSource
    {
        /// <summary>現在入力フォーカスを持っているか。</summary>
        bool HasInputFocus { get; }

        /// <summary><c>OnApplicationPause(true)</c> 相当の中断中か。</summary>
        bool IsPaused { get; }

        /// <summary>入力フォーカスを失った（Universal Menu を開いた / 画面オフ 等）。</summary>
        event Action InputFocusLost;

        /// <summary>入力フォーカスを取り戻した。</summary>
        event Action InputFocusAcquired;

        /// <summary>アプリが中断された（<c>OnApplicationPause(true)</c>）。</summary>
        event Action Paused;

        /// <summary>アプリが再開した（<c>OnApplicationPause(false)</c>）。</summary>
        event Action Resumed;

        /// <summary>
        /// HMD が外された。設計 W10 のとおり <c>pause</c> より先に来るので、
        /// 復旧用オートセーブの契機に使える。非対応プラットフォームでは発火しない（購読しても問題ない）。
        /// </summary>
        event Action HeadsetRemoved;
    }
}
