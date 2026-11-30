namespace Mrocks.App.Interaction
{
    using UnityEngine;
    using Mrocks.Core.Grid;
    using Mrocks.Core.Model;

    /// <summary>
    /// 削除モードで「何が出ているか」の 1 フレーム分の判断（純ロジック）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>ユーザー要望（2026-11-30）:</b>削除モードで「何が消えるか」が分からない。
    /// レイの先端にポインタを出し、削除対象のブロックを赤い輪郭で強調する。
    /// </para>
    /// <para>
    /// <see cref="MonoBehaviour"/> から切り離してあるので、EditMode テストで
    /// 「配置モードでは出さない」「削除モードを抜けたら消える」「対象の位置・スケールが正しい」を
    /// GameObject 無しで固定できる。
    /// </para>
    /// </remarks>
    public readonly struct DeleteHighlightState
    {
        private DeleteHighlightState(
            bool showPointer,
            Vector3 pointerPosition,
            bool showOutline,
            Vector3 outlineCenter,
            Vector3 outlineScale,
            Quaternion outlineRotation)
        {
            ShowPointer = showPointer;
            PointerPosition = pointerPosition;
            ShowOutline = showOutline;
            OutlineCenter = outlineCenter;
            OutlineScale = outlineScale;
            OutlineRotation = outlineRotation;
        }

        /// <summary>1 フレーム分の表示内容を組み立てる（<see cref="DeleteHighlightPlanner"/> が使う）。</summary>
        public static DeleteHighlightState Create(
            bool showPointer,
            Vector3 pointerPosition,
            bool showOutline,
            Vector3 outlineCenter,
            Vector3 outlineScale,
            Quaternion outlineRotation)
            => new DeleteHighlightState(
                showPointer, pointerPosition, showOutline, outlineCenter, outlineScale, outlineRotation);

        /// <summary>レイ先端のポインタを出すか。</summary>
        public bool ShowPointer { get; }

        /// <summary>ポインタを置くワールド座標。</summary>
        public Vector3 PointerPosition { get; }

        /// <summary>削除対象の輪郭を出すか。</summary>
        public bool ShowOutline { get; }

        /// <summary>輪郭の中心（ワールド座標）。</summary>
        public Vector3 OutlineCenter { get; }

        /// <summary>輪郭のワールドスケール（既に拡大済み）。</summary>
        public Vector3 OutlineScale { get; }

        /// <summary>輪郭の回転（フレームの yaw）。ブロック本体と同じ向きに合わせる。</summary>
        public Quaternion OutlineRotation { get; }

        /// <summary>何も出さない。</summary>
        public static DeleteHighlightState Hidden
            => new DeleteHighlightState(false, default, false, default, default, Quaternion.identity);
    }

    /// <summary>
    /// 削除モードのポインタ・輪郭をどこに出すか決める（純ロジック）。
    /// </summary>
    /// <remarks>
    /// <b>削除モード以外では必ず <see cref="DeleteHighlightState.Hidden"/> を返す。</b>
    /// モードを抜けた瞬間に消し忘れるのを、状態の決定を 1 か所に集約することで防ぐ。
    /// </remarks>
    public static class DeleteHighlightPlanner
    {
        /// <summary>
        /// 削除対象の輪郭を対象ブロックの何倍の大きさで描くか。
        /// </summary>
        /// <remarks>
        /// <see cref="BlockPreviewVisual.PlacementOutlineScale"/>（1.04）より少し大きくする。
        /// 削除は「取り消せない操作」なので、配置プレビューより目立たせる。
        /// </remarks>
        public const float OutlineScale = 1.05f;

        /// <summary>輪郭の帯の最小幅（m）。小さいブロックでも輪郭が見えるようにする。</summary>
        public const float OutlineMinBandMeters = 0.004f;

        /// <summary>
        /// 何も当たっていないときにポインタを置く距離（m）。レイに沿ってこの距離に出す。
        /// </summary>
        public const float PointerFallbackDistanceMeters = 1.5f;

        /// <summary>
        /// 1 フレーム分の見え方を決める。
        /// </summary>
        /// <param name="mode">現在のモード。削除以外なら何も出さない。</param>
        /// <param name="target">そのフレームの削除・配置対象。</param>
        /// <param name="frame">ワールドの座標系。</param>
        /// <param name="world">ブロック一覧（削除対象の寸法を引く）。null 可。</param>
        /// <param name="ray">レイ（ポインタの位置に使う）。</param>
        /// <param name="hasUsableRay">レイが使えるか（未初期化の原点を弾く）。</param>
        public static DeleteHighlightState Resolve(
            PlacementMode mode,
            in PlacementTarget target,
            GridFrame frame,
            WorldData world,
            in Ray ray,
            bool hasUsableRay)
        {
            // 配置モードでは削除用の表示を一切出さない（既存のプレビューがある）。
            if (mode != PlacementMode.Delete) return DeleteHighlightState.Hidden;

            // ポインタ: レイが使えれば常に出す（何も無い空間を指していても「ここを指している」）。
            bool showPointer = hasUsableRay;
            Vector3 pointer = default;

            if (showPointer)
            {
                pointer = target.Kind != PlacementTargetKind.None
                    ? target.Point
                    : ray.origin + ray.direction.normalized * PointerFallbackDistanceMeters;
            }

            // 輪郭: 削除対象のブロックが決まっているときだけ。
            if (!target.IsDeletion)
            {
                return DeleteHighlightState.Create(
                    showPointer, pointer, false, default, default, Quaternion.identity);
            }

            BlockData block = FindBlock(world, target.ExistingBlockIndex);
            if (block == null)
            {
                return DeleteHighlightState.Create(
                    showPointer, pointer, false, default, default, Quaternion.identity);
            }

            Vector3 bodyScale = GridFrame.ScaleFor(block.SizeCells);

            return DeleteHighlightState.Create(
                showPointer,
                pointer,
                showOutline: true,
                frame.CellCenterToWorld(block.Cell, block.SizeCells),
                OutlineScaleFor(bodyScale),
                Quaternion.Euler(0f, frame.YawDegrees, 0f));
        }

        /// <summary>
        /// 輪郭のスケールを決める。<see cref="OutlineScale"/> 倍したときの帯が
        /// <see cref="OutlineMinBandMeters"/> より細ければ、帯が最低幅になるまで広げる。
        /// </summary>
        /// <remarks>
        /// 帯の太さは片側 <c>(scale - 1) / 2 * 辺</c>。0.5m のブロックを 1.05 倍すると 12.5mm なので
        /// 既定では発動しないが、将来もっと小さいブロックを許すときにも輪郭が消えないようにする。
        /// </remarks>
        public static Vector3 OutlineScaleFor(Vector3 bodyScale)
        {
            float minSide = Mathf.Min(bodyScale.x, Mathf.Min(bodyScale.y, bodyScale.z));
            if (minSide <= 0f) return bodyScale * OutlineScale;

            float band = (OutlineScale - 1f) * 0.5f * minSide;
            if (band >= OutlineMinBandMeters) return bodyScale * OutlineScale;

            float required = 1f + 2f * OutlineMinBandMeters / minSide;
            return bodyScale * required;
        }

        private static BlockData FindBlock(WorldData world, int index)
        {
            if (world?.Blocks == null) return null;
            if (index < 0 || index >= world.Blocks.Count) return null;

            return world.Blocks[index];
        }
    }
}
