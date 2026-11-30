namespace Mrocks.App.Interaction
{
    using UnityEngine;
    using Mrocks.Core.Contracts;

    /// <summary>
    /// 複数の <see cref="IBlockRaySource"/> から「いま使う 1 本」を選ぶ純ロジック。設計 03 §1.5。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b><see cref="MonoBehaviour"/> に依存しない。</b><see cref="BlockRayRouter"/> が <c>Update</c> から
    /// <see cref="Tick"/> を呼ぶだけの薄いラッパーになるため、選択規則を EditMode でテストできる。
    /// </para>
    /// <para>選択規則（設計 03 §1.5 の表をこの順で評価する）:</para>
    /// <list type="number">
    /// <item><description>
    /// <c>IsAvailable == true</c> のうち、直近 <see cref="MovementWindowSeconds"/> でレイが動いたもの。
    /// 複数動いたら最も新しいもの、同着は配列の先頭。
    /// </description></item>
    /// <item><description>どれも動いていなければ前回の選択を維持する。</description></item>
    /// <item><description><c>IsAvailable == true</c> が 1 本も無ければ <c>null</c>。</description></item>
    /// </list>
    /// <para>
    /// <b>設計からの逸脱:</b> 設計 §1.5 の規則 1 は「最後にトリガー/移動があった」だが、ここでは
    /// <b>移動だけ</b>を見る。<see cref="IBlockRaySource.ConsumeTrigger"/> を覗くとトリガーを消費してしまい、
    /// 配置処理（Phase 4-B）が同じフレームでトリガーを拾えなくなるため。移動は
    /// <see cref="IBlockRaySource.Ray"/> の向き・原点の変化で観測できる。
    /// </para>
    /// <para>
    /// <b>初回 <see cref="Tick"/> と使用不可からの復帰</b>は「動いた」ものとして扱う（動き出しを待たずに
    /// 配置できるようにするため）。同着は配列の先頭を優先するので、シーンで右手コントローラーを先に、
    /// 右手ハンドを後に並べればコントローラーが初期選択になる。
    /// </para>
    /// </remarks>
    public sealed class BlockRaySelector
    {
        /// <summary>「直近で動いた」と見なす時間窓（秒）。設計 03 §1.5 の 0.3 秒。</summary>
        public const float MovementWindowSeconds = 0.3f;

        /// <summary>レイの方向が「動いた」と判定する閾値（単位ベクトルの差の二乗）。</summary>
        private const float DirectionDeltaSqr = 1e-8f;

        /// <summary>レイの原点が「動いた」と判定する閾値（m の二乗）。1mm 未満は無視する。</summary>
        private const float PositionDeltaSqr = 1e-6f;

        private readonly IBlockRaySource[] _primarySources;
        private readonly IBlockRaySource[] _secondarySources;

        private readonly Track[] _primaryTracks;
        private readonly Track[] _secondaryTracks;

        private float _time;
        private bool _isInputEnabled = true;

        private IBlockRaySource _lastPrimary;
        private IBlockRaySource _lastSecondary;

        /// <summary>ブロック配置に使うレイ（右手）。無ければ null。</summary>
        public IBlockRaySource ActivePrimary { get; private set; }

        /// <summary>UI 操作に使うレイ（左手）。無ければ null。</summary>
        public IBlockRaySource ActiveSecondary { get; private set; }

        /// <summary>入力が有効か。false の間は <see cref="ActivePrimary"/> / <see cref="ActiveSecondary"/> が null。</summary>
        public bool IsInputEnabled => _isInputEnabled;

        /// <summary>最後に <see cref="Tick"/> した時刻（テスト用）。</summary>
        public float Time => _time;

        /// <summary>コンストラクタ。</summary>
        /// <param name="primarySources">配置に使うレイ（右手）。null 可。</param>
        /// <param name="secondarySources">UI に使うレイ（左手）。null 可。</param>
        public BlockRaySelector(IBlockRaySource[] primarySources, IBlockRaySource[] secondarySources)
        {
            _primarySources = primarySources ?? System.Array.Empty<IBlockRaySource>();
            _secondarySources = secondarySources ?? System.Array.Empty<IBlockRaySource>();

            _primaryTracks = CreateTracks(_primarySources.Length);
            _secondaryTracks = CreateTracks(_secondarySources.Length);
        }

        /// <summary>
        /// 入力の受付を切り替える。<c>false</c> で即座に選択を解除する（InputFocusLost）。
        /// 前回の選択は記憶しておき、再有効化時に規則 2（前回維持）で再利用する。
        /// </summary>
        public void SetInputEnabled(bool isEnabled)
        {
            _isInputEnabled = isEnabled;

            if (!isEnabled)
            {
                ActivePrimary = null;
                ActiveSecondary = null;
            }
        }

        /// <summary>毎フレーム呼ぶ。経過時間を進めて選択を更新する。</summary>
        public void Tick(float deltaTime)
        {
            if (deltaTime > 0f) _time += deltaTime;

            if (!_isInputEnabled)
            {
                ActivePrimary = null;
                ActiveSecondary = null;
                return;
            }

            ActivePrimary = Choose(_primarySources, _primaryTracks, ref _lastPrimary);
            ActiveSecondary = Choose(_secondarySources, _secondaryTracks, ref _lastSecondary);
        }

        /// <summary>
        /// 配置用トリガーを取り出す。設計 03 §1.6 の手順 3 と 7 を 1 か所にまとめたもの。
        /// </summary>
        /// <param name="source">トリガーを出した供給元。取れなければ null。</param>
        /// <returns>このフレームで配置してよいなら true。</returns>
        /// <remarks>
        /// <para>
        /// <see cref="IBlockRaySource.IsOverUI"/> が true の間は <b>配置しない</b>（UI 操作を優先）。
        /// ただしトリガーは<b>消費して捨てる</b>。捨てないと「UI 上で押したトリガー」が、
        /// レイが UI を外れた後に遅れて配置されてしまう。
        /// </para>
        /// <para>
        /// 返り値は最大 1 回。同じフレームで 2 回呼ぶと 2 回目は false になる（消費セマンティクス）。
        /// </para>
        /// </remarks>
        public bool TryConsumePlacementTrigger(out IBlockRaySource source)
        {
            source = ActivePrimary;

            if (source == null) return false;

            bool triggered = source.ConsumeTrigger();
            if (!triggered)
            {
                source = null;
                return false;
            }

            if (source.IsOverUI)
            {
                // 消費済みだが配置はしない（UI 操作として扱う）。
                source = null;
                return false;
            }

            return true;
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        /// <summary>1 本ぶんの観測状態。</summary>
        private struct Track
        {
            public Ray LastRay;
            public bool HasLastRay;
            public float LastMovedAt;
        }

        private static Track[] CreateTracks(int count)
        {
            var tracks = new Track[count];
            for (int i = 0; i < count; i++)
            {
                tracks[i] = new Track { LastMovedAt = float.NegativeInfinity };
            }

            return tracks;
        }

        private IBlockRaySource Choose(IBlockRaySource[] sources, Track[] tracks, ref IBlockRaySource previous)
        {
            IBlockRaySource best = null;
            float bestMovedAt = float.NegativeInfinity;
            int bestIndex = int.MaxValue;

            for (int i = 0; i < sources.Length; i++)
            {
                IBlockRaySource source = sources[i];

                if (!IsAlive(source))
                {
                    tracks[i] = ResetTrack();
                    continue;
                }

                if (!source.IsAvailable)
                {
                    // 使えなくなったら観測を忘れる。復帰時に「動いた」として扱うため。
                    tracks[i] = ResetTrack();
                    continue;
                }

                Ray current = source.Ray;

                if (!tracks[i].HasLastRay)
                {
                    // 初回観測 / 使用不可からの復帰。動いたものとして扱う。
                    tracks[i].LastRay = current;
                    tracks[i].HasLastRay = true;
                    tracks[i].LastMovedAt = _time;
                }
                else if (HasMoved(tracks[i].LastRay, current))
                {
                    tracks[i].LastRay = current;
                    tracks[i].LastMovedAt = _time;
                }
                else
                {
                    tracks[i].LastRay = current;
                }

                // 規則 1: 直近 MovementWindowSeconds で動いたもののうち、最も新しいもの。
                // 同着は配列の先頭（＝Inspector の並び順）を優先する。
                if (!IsWithinWindow(tracks[i].LastMovedAt)) continue;

                bool newer = tracks[i].LastMovedAt > bestMovedAt;
                bool sameTimeAndEarlier = Mathf.Approximately(tracks[i].LastMovedAt, bestMovedAt) && i < bestIndex;

                if (best == null || newer || sameTimeAndEarlier)
                {
                    best = source;
                    bestMovedAt = tracks[i].LastMovedAt;
                    bestIndex = i;
                }
            }

            if (best != null)
            {
                previous = best;
                return best;
            }

            // 規則 2: どれも動いていないなら前回を維持する（まだ使える場合のみ）。
            if (IsAlive(previous) && previous.IsAvailable)
            {
                return previous;
            }

            // 前回が無い / 使えなくなった → 先頭の使えるものへ。規則 3 の「どれも不可」はその次。
            for (int i = 0; i < sources.Length; i++)
            {
                IBlockRaySource source = sources[i];
                if (IsAlive(source) && source.IsAvailable)
                {
                    previous = source;
                    return source;
                }
            }

            // 規則 3: どれも使えない。
            previous = null;
            return null;
        }

        private static Track ResetTrack()
            => new Track { HasLastRay = false, LastMovedAt = float.NegativeInfinity };

        private bool IsWithinWindow(float movedAt)
            => _time - movedAt <= MovementWindowSeconds;

        private static bool HasMoved(Ray previous, Ray current)
        {
            if ((current.direction - previous.direction).sqrMagnitude > DirectionDeltaSqr) return true;
            if ((current.origin - previous.origin).sqrMagnitude > PositionDeltaSqr) return true;
            return false;
        }

        /// <summary>
        /// 破棄済みの <see cref="UnityEngine.Object"/>（<see cref="MonoBehaviour"/> 実装）を弾く。
        /// 純 C# のフェイクは <see cref="UnityEngine.Object"/> ではないので常に生きている扱い。
        /// </summary>
        private static bool IsAlive(IBlockRaySource source)
        {
            if (source == null) return false;
            if (source is UnityEngine.Object unityObject) return unityObject != null;
            return true;
        }
    }
}
