namespace Mrocks.Core.Grid
{
    using UnityEngine;
    using Mrocks.Core.Model;

    /// <summary>
    /// ワールド軸の Y 回転（yaw）の算出と適用。設計 02 §2.5。
    /// <b>ブロックのセル座標は一切変更しない</b>（原点再設定とは意味が逆。設計 02 §2.5.5）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b><see cref="MonoBehaviour"/> に埋めない理由:</b>「HMD の向き → yaw」も「yaw の適用」も
    /// 純粋な計算とデータの書き換えだけで、フレームや入力に依存しない。分離しておくと
    /// EditMode で境界値（真上・真下・誤差）を固定できる（<see cref="GridRebase"/> と同じ流儀）。
    /// </para>
    /// <para>
    /// <b>符号の確定（設計 02 §2.5.1）:</b> <c>Quaternion.Euler(0, θ, 0)</c> は
    /// <c>R_y(θ)·(0,0,1) = (sinθ, 0, cosθ)</c> なので、<c>yaw = Atan2(h.x, h.z)</c>（度）でよい。
    /// <c>Atan2(h.z, h.x)</c> は 90° ずれる。検算用の恒等式
    /// <c>Quaternion.Euler(0, yaw, 0) * Vector3.forward ≈ h</c> をテストで固定してある。
    /// </para>
    /// <para>
    /// <b>このクラスは <c>Blocks</c> を 1 度も触らない。</b><see cref="AlignWorld"/> にブロックの
    /// ループが無いことがそのまま「セル座標を保持する」の実装（設計 02 §2.5.5 / 不変条件 I51）。
    /// 「一様性のために delta を……」と考えて足してはいけない。
    /// </para>
    /// </remarks>
    public static class GridYaw
    {
        /// <summary>
        /// 目線が水平から何度以上傾いたら「射影が潰れた」とみなすか（度）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// 射影の水平成分は <c>cos(傾き)</c>。傾きが大きいほど yaw の誤差が
        /// <c>1/cos(傾き)</c> 倍に増幅される（80° で 5.8 倍、85° で 11.5 倍）。
        /// 80° を上限にすると、HMD の角度ジッタ 0.1° は最大 0.58° の yaw 誤差に収まる
        /// （10m 先で 10cm。セル 0.5m より十分小さい）。
        /// </para>
        /// <para>
        /// <b>パネル配置の閾値（<c>PanelPlacement.HorizontalForward</c> の <c>0.001</c> ≒ 88°）と
        /// 共有しない。</b>パネル配置は「パネルが垂直に立っていればよい」が、yaw はグリッド全体の
        /// 向きなので誤差が距離に比例して増える。値が違うことは意図（層も違う）。
        /// </para>
        /// </remarks>
        public const float MaxTiltFromHorizontalDegrees = 80f;

        /// <summary>
        /// 射影の水平成分の二乗の下限。<c>cos(MaxTiltFromHorizontalDegrees)²</c>。
        /// </summary>
        /// <remarks>
        /// <b>リテラルで書かない。</b><see cref="MaxTiltFromHorizontalDegrees"/> を変えたら自動で追随させる
        /// （<c>const</c> は <c>Mathf</c> を呼べないので式形式のプロパティにしてある）。
        /// 実測値: <c>cos²(79.5°) = 0.033210</c> / <c>cos²(80°) = 0.030154</c> / <c>cos²(80.5°) = 0.027241</c>。
        /// </remarks>
        public static float MinimumHorizontalSqrMagnitude
        {
            get
            {
                float cos = Mathf.Cos(MaxTiltFromHorizontalDegrees * Mathf.Deg2Rad);
                return cos * cos;
            }
        }

        /// <summary>「同じ yaw」とみなす許容値（度）。0.1°。</summary>
        /// <remarks>
        /// 知覚できる向きの差は約 0.5° なので、0.1° は「見て分からない差」。
        /// <b>ここを小さくしすぎると、押すたびに極小の回転が蓄積して毎回 dirty になる。</b>
        /// 実機のジッタ量は未測定なので、足りなければここ 1 か所を上げる。
        /// </remarks>
        public const float SameYawEpsilonDegrees = 0.1f;

        /// <summary>
        /// 目線の前方から yaw（度）を求める。<b>射影が潰れたら <c>false</c></b>。
        /// </summary>
        /// <param name="eyeForward">目の前方（<c>CenterEyeAnchor.forward</c>）。</param>
        /// <param name="yawDegrees">
        /// 求めた yaw（度）。<c>(-180, 180]</c>。<b><c>false</c> を返したときは <c>0</c></b>。
        /// </param>
        /// <remarks>
        /// <para>
        /// <b>y 成分を捨てる</b>（水平面へ射影する）。うつむいていても yaw は変わらない。
        /// </para>
        /// <para>
        /// <b>入力を正規化してから判定する理由:</b> 閾値
        /// <see cref="MinimumHorizontalSqrMagnitude"/> は「単位ベクトルの水平成分の二乗」を前提にした
        /// <c>cos²</c> なので、長さが 1 でないベクトルをそのまま渡されると傾きの判定が狂う。
        /// 正規化は単位ベクトルに対しては恒等なので、設計の検算値をそのまま使える。
        /// </para>
        /// <para>
        /// <b>非有限値（NaN / ±Infinity）は「潰れた」と同じ扱い</b>（<c>false</c>）。
        /// 壊れたトラッキング値でワールドの向きを変えない
        /// （<see cref="GridFrame.AtFeetOnFloor"/> の <c>SanitizeHeight</c> と同じ方針）。
        /// <b>例外は投げない。</b>
        /// </para>
        /// </remarks>
        public static bool TryFromForward(Vector3 eyeForward, out float yawDegrees)
        {
            yawDegrees = 0f;

            if (!IsFinite(eyeForward.x) || !IsFinite(eyeForward.y) || !IsFinite(eyeForward.z))
                return false;

            if (eyeForward.sqrMagnitude <= 0f) return false;

            Vector3 normalized = eyeForward.normalized;

            // 水平面（y = 0）へ射影する。真上・真下を向くとここが潰れる。
            var horizontal = new Vector3(normalized.x, 0f, normalized.z);

            // <= にしているのは「閾値ちょうどは潰れた側」と読めるから（挙動は < と変わらない）。
            if (horizontal.sqrMagnitude <= MinimumHorizontalSqrMagnitude) return false;

            // Atan2(第1引数 = y成分, 第2引数 = x成分) なので (x, z) を渡す。
            // 「+Z から +X へ測る角度」= Quaternion.Euler(0, θ, 0) の θ そのもの（設計 02 §2.5.1）。
            yawDegrees = Normalize(Mathf.Atan2(horizontal.x, horizontal.z) * Mathf.Rad2Deg);
            return true;
        }

        /// <summary>
        /// 目線の前方から yaw（度）を求める。<paramref name="fallbackYawDegrees"/> は
        /// 射影が潰れたとき・非有限値のときに返す値（<b>現状の yaw を渡す</b>）。
        /// </summary>
        /// <remarks>
        /// <b>フォールバックに「現在の yaw」を渡す</b>のが設計の決定（設計 02 §2.5.3）。
        /// <c>0</c> に落とすと、保存済みワールドで誤って押したときにアプリ起動時の向きへ
        /// テレポートし、取り消せない（<c>0</c> に戻すボタンは無い）。
        /// </remarks>
        public static float FromForward(Vector3 eyeForward, float fallbackYawDegrees)
            => TryFromForward(eyeForward, out float yaw) ? yaw : fallbackYawDegrees;

        /// <summary>度を <c>(-180, 180]</c> へ畳む。<c>0</c> は <c>0</c> のまま。</summary>
        /// <remarks>
        /// <b><c>180</c> と <c>-180</c> はどちらも <c>180</c> にする。</b>
        /// 範囲を半開区間ではなく「両端を含む形」に寄せると、保存値の比較で
        /// <c>180</c> と <c>-180</c> が別物として dirty になってしまう。
        /// 非有限値は <c>0</c> に落とす（<c>NaN</c> を保存しない）。
        /// </remarks>
        public static float Normalize(float yawDegrees)
        {
            if (!IsFinite(yawDegrees)) return 0f;

            // Repeat は [0, 360) を返すので、-180 して [-180, 180) にする。
            float folded = Mathf.Repeat(yawDegrees + 180f, 360f) - 180f;

            // [-180, 180) の下端を上端へ寄せる（-180 と 180 を同一視する）。
            if (folded <= -180f) folded += 360f;

            return folded;
        }

        /// <summary><paramref name="from"/> → <paramref name="to"/> の最短符号付き差（度）。</summary>
        /// <remarks>
        /// <b>最短側へ畳む理由:</b> <c>170° → -170°</c> は「+20° 回る」であって「-340°」ではない。
        /// トーストに <c>-340.0°</c> と出すと、ユーザーは逆方向へ大回転したと誤解する。
        /// </remarks>
        public static float DeltaDegrees(float from, float to) => Normalize(to - from);

        /// <summary>2 つの yaw が <see cref="SameYawEpsilonDegrees"/> 以内で同じか。</summary>
        /// <remarks>
        /// <b><see cref="Mathf.Approximately"/> を使わない。</b>あちらは「再配置の前提が崩れていないか」の
        /// 厳密チェック（<see cref="GridRebase.RebaseCell"/>）用であり、
        /// こちらは「押した結果が同じか」の UX 判定。混ぜると、押すたびに極小の回転が
        /// 蓄積して毎回 dirty になる（設計 02 §2.5.9）。
        /// </remarks>
        public static bool IsSameYaw(float a, float b)
            => Mathf.Abs(DeltaDegrees(a, b)) <= SameYawEpsilonDegrees;

        /// <summary>
        /// ワールドの軸を目線の水平前方へ合わせる。<b>書き換えるのは <c>Frame.YawDegrees</c> だけ。</b>
        /// </summary>
        /// <param name="world">対象。<c>null</c> は <see cref="YawAlignOutcome.NoWorld"/>。</param>
        /// <param name="eyeForward">目の前方（<c>CenterEyeAnchor.forward</c>）。</param>
        /// <param name="outcome">結果の理由。<c>AppRoot</c> がトーストを選ぶのに使う。</param>
        /// <param name="appliedYawDegrees">適用後の yaw（適用しなかった場合は現在値）。</param>
        /// <returns><c>true</c> = 実際に書き換えた。</returns>
        /// <remarks>
        /// <para>
        /// <b>処理順（副作用の順序を 1 か所に閉じ込める。<see cref="GridRebase.RebaseWorld"/> と同じ流儀）:</b>
        /// </para>
        /// <list type="number">
        /// <item><description><c>world == null</c> → <see cref="YawAlignOutcome.NoWorld"/>（例外を投げない）</description></item>
        /// <item><description><see cref="TryFromForward"/> が <c>false</c> →
        /// <see cref="YawAlignOutcome.DegenerateForward"/>（<b><c>YawDegrees</c> を触らない</b>）</description></item>
        /// <item><description>既に同じ向き（<see cref="IsSameYaw"/>）→
        /// <see cref="YawAlignOutcome.AlreadyAligned"/>（<b>書かないので dirty にならない</b>）</description></item>
        /// <item><description><c>Origin</c> をそのまま写し <c>YawDegrees</c> だけ差し替える</description></item>
        /// </list>
        /// <para>
        /// <b><c>Origin</c> を動かさない理由:</b> 動かすと「回転 + 平行移動」になり、
        /// <see cref="GridRebase"/> の一様性（設計 02 §5.4）と混ざって「どこが基準か」を
        /// 説明できなくなる。回転の中心は常に <c>Origin</c>（設計 02 §2.5.5）。
        /// </para>
        /// <para>
        /// <b>ブロックのループが無いことが設計そのもの。</b>「セル座標を保持する」という
        /// ユーザー決定（2026-12-02）の実装はこれで全部（不変条件 I51）。
        /// </para>
        /// </remarks>
        public static bool AlignWorld(
            WorldData world,
            Vector3 eyeForward,
            out YawAlignOutcome outcome,
            out float appliedYawDegrees)
        {
            if (world == null)
            {
                outcome = YawAlignOutcome.NoWorld;
                appliedYawDegrees = 0f;
                return false;
            }

            float current = world.Frame.YawDegrees;

            if (!TryFromForward(eyeForward, out float target))
            {
                // 向きの情報が実際に無いので、何もしない（設計 02 §2.5.3 の案 A）。
                outcome = YawAlignOutcome.DegenerateForward;
                appliedYawDegrees = current;
                return false;
            }

            if (IsSameYaw(current, target))
            {
                // ★ここで止まるので dirty にならない（設計 02 §2.5.6）。
                outcome = YawAlignOutcome.AlreadyAligned;
                appliedYawDegrees = current;
                return false;
            }

            world.Frame = new GridFrame
            {
                // Origin は 1mm も動かさない（不変条件 I51）。
                Origin = world.Frame.Origin,
                YawDegrees = target
            };

            outcome = YawAlignOutcome.Applied;
            appliedYawDegrees = target;
            return true;
        }

        /// <summary>非有限値か（NaN / ±Infinity）。</summary>
        private static bool IsFinite(float value)
            => !float.IsNaN(value) && !float.IsInfinity(value);
    }

    /// <summary>
    /// 「Z 軸を正面に」の結果。<c>AppRoot</c> がトーストを選ぶのに使う（設計 03 §3.9.3）。
    /// </summary>
    public enum YawAlignOutcome
    {
        /// <summary>書き換えた。</summary>
        Applied = 0,

        /// <summary>既に同じ向き（<see cref="GridYaw.SameYawEpsilonDegrees"/> 以内）。何もしない。</summary>
        AlreadyAligned = 1,

        /// <summary>真上・真下を向いていて水平成分が取れない。<b>yaw は変えない。</b></summary>
        DegenerateForward = 2,

        /// <summary><c>world</c> が <c>null</c>。</summary>
        NoWorld = 3
    }
}
