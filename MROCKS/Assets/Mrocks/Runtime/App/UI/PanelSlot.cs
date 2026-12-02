namespace Mrocks.App.UI
{
    using UnityEngine;

    /// <summary>
    /// パネル 1 枚が「目の前でどれだけの角度を占めるか」。<b>Transform に依存しない</b>。
    /// 設計 03 §3.8.3。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ角度か:</b>パネルの見え方は距離で変わる。ワールドの矩形で比べると
    /// 「1.5m 先の 0.672m 幅」と「0.7m 先の 0.36m 幅」の重なりを取り違える
    /// （設計 03 §3.8.1 の実害 1。実測では復元確認が起動パネルの中央を覆っていた）。
    /// </para>
    /// <para>
    /// <b>水平角は「目の前方」を 0° とした符号付きの角度</b>（右が正）。上下角は「目の高さ」を
    /// 0° とした符号付きの角度（上が正）。<see cref="PanelPlacement.HorizontalForward"/> を
    /// 基準にするので、見下ろしていても破綻しない。
    /// </para>
    /// <para>
    /// <b><see cref="Transform"/> を受け取らない理由:</b>値型にして目の位置・向きだけを入力にすると、
    /// <see cref="PanelSlotPlanner"/> と同じく EditMode で全候補を検証できる
    /// （<c>PlacementReachability</c> と同じ流儀）。<c>PanelView</c> から
    /// <see cref="PanelView.WorldWidthMeters"/> を受け取って作るのは呼び出し側の責務。
    /// </para>
    /// </remarks>
    public readonly struct PanelSlot
    {
        /// <summary>
        /// 「目の後ろ」とみなす前方距離（m）。これ以下は視角を持たない（不変条件 I37）。
        /// </summary>
        /// <remarks>
        /// <b>0.01m を選んだ理由:</b>目の位置とパネル中心が一致すると <c>atan2(w/2, 0) = 90°</c> に
        /// なって「そのパネルは視界全部を覆う」と判定され、候補が全部落ちる。実際には
        /// 「目の位置にあるパネル」は見えないので、重ならない側へ倒す。
        /// </remarks>
        public const float MinForwardDistanceMeters = 0.01f;

        /// <summary>どのパネルか（診断・ログ用）。</summary>
        public string Id { get; }

        /// <summary>水平角の中心（度）。右が正。</summary>
        public float CenterYawDegrees { get; }

        /// <summary>水平角の半幅（度）。</summary>
        public float HalfYawDegrees { get; }

        /// <summary>上下角の中心（度）。上が正。</summary>
        public float CenterPitchDegrees { get; }

        /// <summary>上下角の半高（度）。</summary>
        public float HalfPitchDegrees { get; }

        /// <summary>このパネルが目からどれだけ離れているか（m）。</summary>
        /// <remarks>
        /// <b><see cref="MinForwardDistanceMeters"/> 以下なら 0。</b>「目の後ろ・真横」を表し、
        /// <see cref="Overlaps"/> は必ず <c>false</c> を返す（I37）。
        /// </remarks>
        public float DistanceMeters { get; }

        /// <summary>
        /// 視角矩形を角度から直接作る。<b>境界のテストと診断のためだけに公開している</b>。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>通常は <see cref="Create"/> を使う。</b>位置から作る経路が本番で、こちらは
        /// 「<c>halfA + halfB - ε</c> ちょうど」のような<b>境界を狙って作る</b>ために要る
        /// （位置からその角度を作ると丸め誤差で境界を跨ぐ）。
        /// </para>
        /// <para>
        /// <b>採らなかった案:</b><see cref="Create"/> だけを公開し、境界テストを位置で作る。
        /// 実際に試すと <c>atan2</c> の丸めで「1e-4° だけ内側」を作れず、境界の検証ができない。
        /// </para>
        /// </remarks>
        public PanelSlot(
            string id,
            float centerYawDegrees,
            float halfYawDegrees,
            float centerPitchDegrees,
            float halfPitchDegrees,
            float distanceMeters)
        {
            Id = id;
            CenterYawDegrees = centerYawDegrees;
            HalfYawDegrees = halfYawDegrees;
            CenterPitchDegrees = centerPitchDegrees;
            HalfPitchDegrees = halfPitchDegrees;
            DistanceMeters = distanceMeters;
        }

        /// <summary>
        /// 2 つの視角矩形が重なるか（<b>境界は重ならない側に倒す</b>）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>判定式（設計 03 §3.8.3）:</b>中心角の差が「半幅の和 −
        /// <see cref="PanelSlotPlanner.OverlapEpsilonDegrees"/>」より<b>小さい</b>ときだけ重なる。
        /// ぴったり接する配置を「重なる」にすると、隣接候補が全部落ちて選択肢が尽きる。
        /// </para>
        /// <para>
        /// <b>0.5° の余裕を入れる理由:</b>角度は <c>atan2</c> 由来で、目線のわずかな回転や
        /// トラッキングの揺れで 0.1° 単位で動く。ぴったり接する位置を「重なる」と判定すると
        /// 再配置のたびに結果が変わる（ちらつく）。
        /// </para>
        /// <para>
        /// <b>水平と上下の<b>両方</b>が重なったときだけ重なりとする。</b>片方だけなら
        /// パネル同士は上下または左右に離れて見える（例: 目線下のトーストと正面のダイアログ）。
        /// </para>
        /// </remarks>
        public bool Overlaps(in PanelSlot other)
        {
            // I37: 目の後ろ・真横のパネルは視角を持たない。
            if (DistanceMeters <= MinForwardDistanceMeters) return false;
            if (other.DistanceMeters <= MinForwardDistanceMeters) return false;

            float epsilon = PanelSlotPlanner.OverlapEpsilonDegrees;

            float yawGap = Mathf.Abs(CenterYawDegrees - other.CenterYawDegrees);
            float pitchGap = Mathf.Abs(CenterPitchDegrees - other.CenterPitchDegrees);

            bool yawOverlap = yawGap < HalfYawDegrees + other.HalfYawDegrees - epsilon;
            bool pitchOverlap = pitchGap < HalfPitchDegrees + other.HalfPitchDegrees - epsilon;

            return yawOverlap && pitchOverlap;
        }

        /// <summary>
        /// パネルの配置（目の位置・向き・パネルの位置・ワールドの幅/高さ）から視角矩形を作る。
        /// </summary>
        /// <param name="id">パネルの識別子（診断用。<c>null</c> でもよい）。</param>
        /// <param name="eyePosition">目の位置。</param>
        /// <param name="eyeForward">目の forward。真上・真下でもよい（水平へ射影する）。</param>
        /// <param name="panelPosition">パネル中心のワールド位置。</param>
        /// <param name="panelWidthMeters">パネルのワールド幅（m）。<c>PanelWidth * PanelScale</c>。</param>
        /// <param name="panelHeightMeters">パネルのワールド高さ（m）。</param>
        /// <remarks>
        /// <para>
        /// <b>半幅は「前方距離 <c>d</c>」で割る（ユークリッド距離ではない）。</b>スクリーン上の
        /// 見かけの幅は「視線に直交する方向の実寸 ÷ 前方距離」で決まる。設計 03 §3.8.3 の式どおり。
        /// </para>
        /// <para>
        /// <b>上下角だけ設計の式を訂正している。</b>設計は <c>toPanel.y - eyePosition.y</c> と
        /// 書いているが、<c>toPanel</c> は既に「パネル − 目」の差分なので、そのまま実装すると
        /// 目の高さを二重に引く（目が y=1.6 なら常に 1.6m 下に見える）。設計の意図は
        /// 「y の差分」なので <c>toPanel.y</c> を採る。実装を正とする。
        /// </para>
        /// <para>
        /// <b>幅・高さが負や <c>NaN</c> なら 0 として扱う。</b>未構築のパネル
        /// （<c>sizeDelta == 0</c>）を渡しても例外を投げない。
        /// </para>
        /// </remarks>
        public static PanelSlot Create(
            string id,
            Vector3 eyePosition,
            Vector3 eyeForward,
            Vector3 panelPosition,
            float panelWidthMeters,
            float panelHeightMeters)
        {
            Vector3 forward = PanelPlacement.HorizontalForward(eyeForward);
            if (!IsFinite(forward)) forward = Vector3.forward;

            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;

            Vector3 toPanel = panelPosition - eyePosition;
            float forwardMeters = Vector3.Dot(toPanel, forward);

            // 目の後ろ（または目の上に重なっている）。視角を持たない = 重ならない。
            if (!IsFinite(forwardMeters) || forwardMeters <= MinForwardDistanceMeters)
            {
                return new PanelSlot(id, 0f, 0f, 0f, 0f, 0f);
            }

            float lateralMeters = Vector3.Dot(toPanel, right);
            float verticalMeters = toPanel.y;

            float width = SanitizeSize(panelWidthMeters);
            float height = SanitizeSize(panelHeightMeters);

            float centerYaw = Mathf.Atan2(lateralMeters, forwardMeters) * Mathf.Rad2Deg;
            float halfYaw = Mathf.Atan2(width * 0.5f, forwardMeters) * Mathf.Rad2Deg;
            float centerPitch = Mathf.Atan2(verticalMeters, forwardMeters) * Mathf.Rad2Deg;
            float halfPitch = Mathf.Atan2(height * 0.5f, forwardMeters) * Mathf.Rad2Deg;

            float distance = Mathf.Sqrt(
                forwardMeters * forwardMeters + lateralMeters * lateralMeters + verticalMeters * verticalMeters);

            if (!IsFinite(distance))
            {
                return new PanelSlot(id, 0f, 0f, 0f, 0f, 0f);
            }

            return new PanelSlot(id, centerYaw, halfYaw, centerPitch, halfPitch, distance);
        }

        /// <summary>幅・高さとして使える値へ丸める（負・<see cref="float.NaN"/> は 0）。</summary>
        private static float SanitizeSize(float meters)
            => IsFinite(meters) && meters > 0f ? meters : 0f;

        /// <summary><c>NaN</c> / <c>∞</c> でないか。</summary>
        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        /// <summary><see cref="Vector3"/> の全成分が有限か。</summary>
        private static bool IsFinite(Vector3 value)
            => IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
    }
}
