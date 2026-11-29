namespace Mrocks.Platform
{
    using System;

    /// <summary>
    /// 現実の物体による遮蔽（オクルージョン）。設計 01 §5.2 / 03 §4.2。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>契約（テストで固定する。設計 03 §7 の I7 / I8）:</b>
    /// </para>
    /// <list type="number">
    /// <item><description><see cref="IsSupported"/> が <c>false</c> のとき <see cref="TryEnable"/> は
    /// <b>例外を投げず</b> <c>false</c> を返す。</description></item>
    /// <item><description><see cref="IsSupported"/> が <c>false</c> でも <see cref="Disable"/> は安全。</description></item>
    /// <item><description><see cref="RunningChanged"/> は<b>値が変わったときだけ</b>発火する（同じ値で連続発火しない）。</description></item>
    /// <item><description><see cref="Mode"/> は <see cref="TryEnable"/> が成功した後にだけ要求値になる。</description></item>
    /// </list>
    /// <para>
    /// <b>禁止事項:</b> この interface は「現実の深度で遮蔽する」ことだけを約束する。
    /// CG の手メッシュ・ボーンによる遮蔽は実装してはならない（<c>wants.md</c>）。
    /// Quest 実装では <c>EnvironmentDepthManager.RemoveHands = false</c> を固定する。
    /// </para>
    /// <para>
    /// <b>非対応環境は正常系。</b>macOS の Meta XR Simulator は深度を供給しない（設計 W5）。
    /// <see cref="IsSupported"/> が <c>false</c> でもアプリは全機能で動かなければならない。
    /// </para>
    /// </remarks>
    public interface IOcclusionProvider
    {
        /// <summary>
        /// この端末 / 実行環境で遮蔽が可能か。<c>false</c> でもアプリは正常動作しなければならない。
        /// </summary>
        bool IsSupported { get; }

        /// <summary>
        /// 現在実際に遮蔽が効いているか（深度テクスチャを受信済みか）。
        /// </summary>
        bool IsRunning { get; }

        /// <summary>
        /// 現在要求している遮蔽モード。<see cref="TryEnable"/> 成功後のみ要求値になる。
        /// </summary>
        OcclusionMode Mode { get; }

        /// <summary>
        /// 有効化を要求する。<b>非対応環境では <c>false</c> を返し、例外を投げない。</b>
        /// 対応環境でも深度テクスチャは非同期に届くため、この呼び出しは即座に完了しない
        /// （<see cref="IsRunning"/> と <see cref="RunningChanged"/> で受信開始を知る）。
        /// </summary>
        /// <param name="mode">要求する遮蔽モード。</param>
        /// <returns>要求を受け付けたら <c>true</c>。非対応・未設定なら <c>false</c>。</returns>
        bool TryEnable(OcclusionMode mode);

        /// <summary>
        /// 遮蔽を止める。<see cref="IsSupported"/> が <c>false</c> でも安全に呼べる。
        /// </summary>
        void Disable();

        /// <summary>
        /// <see cref="IsRunning"/> が変化したとき（深度受信の開始 / 停止）。
        /// </summary>
        event Action<bool> RunningChanged;
    }
}
