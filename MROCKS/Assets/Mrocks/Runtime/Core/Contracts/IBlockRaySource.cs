namespace Mrocks.Core.Contracts
{
    using UnityEngine;

    /// <summary>
    /// 「ブロックを置くためのレイ」を供給するもの。設計 03 §1.3。
    /// </summary>
    /// <remarks>
    /// <para>
    /// コントローラー / ハンド / 将来の visionOS 視線ピンチを、この 1 本に吸収する。
    /// <b>ISDK 型を一切出さないこと</b>（<c>MROCKS.Core</c> が ISDK を参照しないため）。
    /// </para>
    /// <para>
    /// <b><see cref="ConsumeTrigger"/> は消費セマンティクス。</b>読んだら false に戻る。
    /// <c>bool WasTriggered</c> プロパティにすると、複数の購読者が同じフレームで二重に配置してしまう。
    /// </para>
    /// </remarks>
    public interface IBlockRaySource
    {
        /// <summary>この供給元が現在有効か（ハンドトラッキング中でコントローラーが無い、等）。</summary>
        bool IsAvailable { get; }

        /// <summary>レイ。<see cref="IsAvailable"/> が false のときの値は不定。</summary>
        Ray Ray { get; }

        /// <summary>
        /// ユーザーが「決定」した瞬間か。トリガー押下 or ピンチ成立。
        /// true を返したフレームで 1 回だけ配置が走る（返した後は false に戻る）。
        /// </summary>
        bool ConsumeTrigger();

        /// <summary>
        /// UI がそのレイを掴んでいるか（PointableCanvas 上にポインタがある）。
        /// true の間はブロック配置を行わない。
        /// </summary>
        bool IsOverUI { get; }

        /// <summary>識別子（ログ用）。<c>"right-controller"</c> / <c>"right-hand"</c> など。</summary>
        string SourceId { get; }
    }
}
