namespace Mrocks.Core.Grid
{
    using System;
    using UnityEngine;
    using Mrocks.Core.Model;
    using Mrocks.Core.Spec;

    /// <summary>
    /// ワールドの座標系。
    /// Origin は「ユーザーが立つ床の位置」= 頭の XZ を床 (y=0) へ落とした点。
    /// YawDegrees は MVP では 0 固定（ワールド軸 = アプリ起動時の正面）。
    /// </summary>
    [Serializable]
    public struct GridFrame
    {
        public Vector3 Origin;
        public float YawDegrees;

        public static GridFrame Default => new GridFrame
        {
            Origin = Vector3.zero,
            YawDegrees = 0f
        };

        public static GridFrame AtFeet(Vector3 headPosition, float yawDegrees = 0f)
            => new GridFrame
            {
                // 床は tracking space の y=0（OVRManager._trackingOriginType = FloorLevel）
                Origin = new Vector3(headPosition.x, 0f, headPosition.z),
                YawDegrees = yawDegrees
            };

        /// <summary>ワールド座標 → フレームローカル座標（回転のみ打ち消す）。</summary>
        public Vector3 WorldToLocal(Vector3 world)
            => Quaternion.Euler(0f, -YawDegrees, 0f) * (world - Origin);

        /// <summary>フレームローカル座標 → ワールド座標。</summary>
        public Vector3 LocalToWorld(Vector3 local)
            => Origin + Quaternion.Euler(0f, YawDegrees, 0f) * local;

        /// <summary>セル座標 → そのセルの最小コーナーのワールド座標。</summary>
        public Vector3 CellMinToWorld(Int3 cell)
            => LocalToWorld(new Vector3(
                cell.X * GridSpec.CellSizeMeters,
                cell.Y * GridSpec.CellSizeMeters,
                cell.Z * GridSpec.CellSizeMeters));

        /// <summary>セル座標 + セル数 → 直方体の中心のワールド座標（描画 Transform 用）。</summary>
        public Vector3 CellCenterToWorld(Int3 cell, Int3 sizeCells)
            => LocalToWorld(new Vector3(
                (cell.X + sizeCells.X * 0.5f) * GridSpec.CellSizeMeters,
                (cell.Y + sizeCells.Y * 0.5f) * GridSpec.CellSizeMeters,
                (cell.Z + sizeCells.Z * 0.5f) * GridSpec.CellSizeMeters));

        /// <summary>直方体のワールドスケール（1 セル = 1m の Cube プレハブ前提）。</summary>
        public static Vector3 ScaleFor(Int3 sizeCells)
            => new Vector3(
                sizeCells.X * GridSpec.CellSizeMeters,
                sizeCells.Y * GridSpec.CellSizeMeters,
                sizeCells.Z * GridSpec.CellSizeMeters);

        public override string ToString() => $"origin={Origin} yaw={YawDegrees}";
    }
}
