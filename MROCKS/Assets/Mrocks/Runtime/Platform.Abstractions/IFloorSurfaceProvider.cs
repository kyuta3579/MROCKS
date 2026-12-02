namespace Mrocks.Platform
{
    using System;

    /// <summary>
    /// 床面の供給元。実装はプラットフォームごとに別 asmdef。設計 01 §5.8.2。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>契約（テストで固定する。設計 03 §7 の I44 / I45）:</b>
    /// </para>
    /// <list type="number">
    /// <item><description>
    /// <see cref="Current"/> は<b>必ず非 null</b> を返す（<see cref="FloorSurfaceSnapshot"/> は値型）。
    /// </description></item>
    /// <item><description>
    /// <see cref="Current"/> の <see cref="FloorSurfaceSnapshot.Status"/> が
    /// <see cref="FloorSurfaceStatus.Detected"/> 以外なら <see cref="FloorSurfaceSnapshot.Region"/> は
    /// <b>足下フォールバック</b>（±10m の正方形）である。
    /// </description></item>
    /// <item><description>
    /// <see cref="Refresh"/> は<b>例外を投げない</b>（MRUK が未初期化でも落ちない）。
    /// </description></item>
    /// <item><description>
    /// <see cref="Changed"/> は<b>ポリゴンが実際に変わったときだけ</b>発火する（毎フレーム発火しない）。
    /// </description></item>
    /// <item><description>
    /// 実装は <b>MRUK の room / anchor を削除・変更しない</b>（読むだけ）。
    /// </description></item>
    /// </list>
    /// <para>
    /// <b><c>wants.md</c> との対応:</b>「ハンドオクルージョンは各プラットフォームごとに個別実装し、
    /// ビルド時に切り分けられる形で実装する」と同じ形を床にも適用する
    /// （<see cref="IOcclusionProvider"/> と同じ差し替え方。設計 01 §5.6 / §5.8.1）。
    /// </para>
    /// <para>
    /// <b>非対応環境は正常系。</b><see cref="IsSupported"/> が <c>false</c> でも
    /// アプリは全機能で動かなければならない（足下平面で配置できる）。
    /// </para>
    /// </remarks>
    public interface IFloorSurfaceProvider
    {
        /// <summary>
        /// 現在の床。起動直後（未検出）でもフォールバックを返す（<b>null を返さない</b>）。
        /// </summary>
        FloorSurfaceSnapshot Current { get; }

        /// <summary>
        /// この端末 / 実行環境で床検出が可能か。<c>false</c> でもアプリは動かなければならない。
        /// </summary>
        bool IsSupported { get; }

        /// <summary>
        /// 床を取り直す。呼び出し頻度は呼び出し側（<c>FloorSurfaceService</c>）が決める。
        /// <b>例外を投げない。</b>
        /// </summary>
        /// <remarks>
        /// <b>毎フレーム呼ばない。</b>MRUK の <c>PlaneBoundary2D</c> は数十点の配列なので、
        /// 毎フレーム変換すると無駄（設計 01 §5.8.3）。
        /// </remarks>
        void Refresh();

        /// <summary>
        /// 床ポリゴンが変わったとき（検出成功 / フォールバックへの切替 / 再検出）。
        /// </summary>
        /// <remarks>
        /// <b>値が変わったときだけ発火する。</b><see cref="FloorSurfaceSnapshot.Fingerprint"/> で
        /// 比較し、同じ内容なら発火しない（毎フレーム発火するとグリッドのメッシュ再構築が走り続ける。
        /// 設計 03 §1.6.5.3 の I41）。
        /// </remarks>
        event Action<FloorSurfaceSnapshot> Changed;
    }
}
