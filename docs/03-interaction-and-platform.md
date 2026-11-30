# 03 — 入力抽象 / UI / オクルージョン / 未保存警告 / Web 調査詳細

> **本書の状態:** Phase 8（設計書同期）で実装に合わせて更新済み。**Phase 10〜15（2026-11-30）の変更を反映済み。**
> 設計時の想定と実装が違う箇所は
> **「設計時の想定 → 実装 → 理由」** を `> **逸脱:**` として明記する。実装の実体は `MROCKS/Assets/Mrocks/Runtime/App/`。
> **実機（Meta Quest 3）で動作確認済み。**

---

## 1. 入力抽象（コントローラーとハンドの共通化）

### 1.1 要件の分解

| 要件（`wants.md`） | 設計 |
|---|---|
| 「各種操作は、コントローラーとハンドインタラクションどちらにも対応」 | ISDK の `RayInteractor` を両方で使う。差分は `_rayOrigin`（コントローラー先端 / `HandPointerPose`）と `ISelector`（トリガー / ピンチ）だけ |
| 「どちらでも、レイを出して操作する形を想定」 | 右手レイをブロック配置の主入力。左手レイはサブ（UI のみ） |
| 「ハンドインタラクションは、出来うる限り、各プラットフォームで共通化」 | 抽象は `IBlockRaySource` 1 本。Quest 実装は ISDK、visionOS 実装は独自 Interactor（将来） |
| Poke（指先での直接操作） | 既存 `HandPokeInteractor` / `ControllerPokeInteractor` を UI にだけ使う。**ブロック配置には使わない**（セル面が小さく誤操作が多い） |

### 1.2 既存 ISDK 構成の実測

`OVRComprehensiveInteractionRig`（`Library/PackageCache/com.meta.xr.sdk.interaction.ovr@4e70c9a29106/Runtime/Prefabs/OVRComprehensiveInteractionRig.prefab`）の中に `ComprehensiveInteractorsLeft` / `ComprehensiveInteractorsRight` があり、以下が既に配置されている（`findings.md` および実ファイルで確認）:

| プレハブ名 | コンポーネント | 用途 |
|---|---|---|
| `ControllerRayInteractor` | `Oculus.Interaction.RayInteractor` | コントローラーのレイ |
| `HandRayInteractor` | `Oculus.Interaction.RayInteractor` + `ActiveStateGroup` + `InteractorActiveState` | ハンドのレイ（アクティブ状態で切替） |
| `HandPokeInteractor` | `Oculus.Interaction.PokeInteractor` | 指先 |
| `ControllerPokeInteractor` | `Oculus.Interaction.PokeInteractor` | コントローラー先端 |

**重要な実測事実:** `HandRayInteractor` / `ControllerRayInteractor` という **C# 型は存在しない**。これらはプレハブの GameObject 名であり、コンポーネント型は `Oculus.Interaction.RayInteractor`（`Runtime/Scripts/Interaction/Models/Ray/RayInteractor.cs` L31）。**型として参照してはいけない。**

`RayInteractor` の公開 API（実測・v205 リファレンス一致）:

| メンバ | 型 | 用途 |
|---|---|---|
| `Origin` | `Vector3` | レイの原点（ワールド） |
| `Forward` | `Vector3` | レイの方向（ワールド） |
| `Ray` | `Ray` | `Origin` + `Forward` |
| `End` | `Vector3` | レイの終点（ヒット点 or 最大長） |
| `CollisionInfo` | `SurfaceHit?` | 最後のレイキャスト結果（`RayInteractable` に当たった場合のみ） |
| `MaxRayLength` | `float` | 最大長（既定 5m） |
| `WhenStateChanged` | `event Action<InteractorStateChangeArgs>` | 状態変化（**推奨の監視方法**, W7） |
| `State` | `InteractorState` | `Normal/Hover/Select/Disabled`（直接ポーリング非推奨） |

### 1.3 `IBlockRaySource`（抽象）

```csharp
namespace Mrocks.Core.Contracts
{
    using UnityEngine;

    /// 「ブロックを置くためのレイ」を供給するもの。
    /// コントローラー / ハンド / 将来の visionOS 視線ピンチを、この 1 本に吸収する。
    /// ISDK 型を一切出さないこと（Core が Oculus.Interaction を参照しないため）。
    public interface IBlockRaySource
    {
        /// この供給元が現在有効か（ハンドトラッキング中でコントローラーが無い、等）。
        bool IsAvailable { get; }

        /// レイ。IsAvailable == false のときの値は不定。
        Ray Ray { get; }

        /// ユーザーが「決定」した瞬間か。トリガー押下 or ピンチ成立。
        /// true を返したフレームで 1 回だけ配置が走る。
        bool ConsumeTrigger();

        /// UI がそのレイを掴んでいるか（PointableCanvas 上にポインタがある）。
        /// true の間はブロック配置を行わない。
        bool IsOverUI { get; }

        /// 識別子（ログ用）。"right-controller" / "right-hand" など。
        string SourceId { get; }
    }
}
```

**設計上の判断:** `ConsumeTrigger()` を「消費」セマンティクスにする。`bool WasTriggered` プロパティだと、複数の購読者が同じフレームで二重に配置してしまう。消費は 1 回だけ。

### 1.4 ISDK 実装（`IsdkBlockRaySource`）

```csharp
namespace Mrocks.App.Interaction
{
    /// Oculus.Interaction.RayInteractor を IBlockRaySource に適合させる。
    /// 1 インスタンス = 1 本のレイ（右手コントローラー / 右手ハンド で 2 つ）。
    public sealed class IsdkBlockRaySource : UnityEngine.MonoBehaviour, Mrocks.Core.Contracts.IBlockRaySource
    {
        [UnityEngine.SerializeField]
        private Oculus.Interaction.RayInteractor _rayInteractor;

        [UnityEngine.SerializeField, UnityEngine.Tooltip("UI 上にあるかを判定する層")]
        private UnityEngine.LayerMask _uiLayerMask;

        [UnityEngine.SerializeField, UnityEngine.Tooltip("UI 判定のレイ長(m)")]
        private float _uiProbeDistance = 5f;

        [UnityEngine.SerializeField, UnityEngine.Tooltip("配置の最大距離(m)")]
        private float _placementMaxDistance = 6f;

        [UnityEngine.SerializeField]
        private string _sourceId = "right-hand";

        public string SourceId => _sourceId;
        public bool IsAvailable { get; private set; }
        public UnityEngine.Ray Ray => new UnityEngine.Ray(_rayInteractor.Origin, _rayInteractor.Forward);

        public bool IsOverUI { get; private set; }

        public bool ConsumeTrigger() { /* 後述 */ }
    }
}
```

**`ConsumeTrigger()` の実装方針:**

ISDK には「トリガーが押された瞬間」を直接返す API が無い。`RayInteractor.State` が `Normal → Select` へ遷移した瞬間を `WhenStateChanged` で捕まえるのが正しい（W7）。

```
OnEnable:
  _rayInteractor.WhenStateChanged += OnStateChanged

OnStateChanged(args):
  if (args.NewState == InteractorState.Select && args.PreviousState != InteractorState.Select)
      _triggerLatched = true;      // 立ち上がりエッジ
```

ただし `Select` は **`RayInteractable` に当たっているときしか発生しない**（`RayInteractor` の仕様）。ブロック配置は「何も無い空間（グリッド）」を指してトリガーするので、`RayInteractable` が無いと `Select` にならない。

→ **対策:** 配置用の見えない `RayInteractable` を 1 枚だけ置く（「配置サーフェス」）。実装は:

```csharp
// WorldRoot 配下に置く GameObject（レイヤ MrocksPreview、非表示）
//   - Oculus.Interaction.RayInteractable
//   - Oculus.Interaction.Surfaces.PlaneSurface（法線 = Frame の -Y ではなく +Y の双方向）
// ただし平面だと「空中に置く」ができないため、実際には BoxCollider ベースの
// Oculus.Interaction.Surfaces.ColliderSurface を、カメラ前方 6m の広い箱に使う。
```

**より単純で確実な代替（採用）:** `RayInteractor` の `Select` を使わず、**ISDK の `ISelector` 実装（`ControllerSelector` / `IndexPinchSelector`）を直接購読する**。

```csharp
// RayInteractor が使っているのと同じ Selector を、配置判定用に別途参照する
[UnityEngine.SerializeField, Oculus.Interaction.Interface(typeof(Oculus.Interaction.ISelector))]
private UnityEngine.Object _selectorSource;

private Oculus.Interaction.ISelector _selector;

void Awake()
{
    _selector = _selectorSource as Oculus.Interaction.ISelector;
    _selector.WhenSelected += OnSelected;
    _selector.WhenUnselected += OnUnselected;
}

void OnDispose()
{
    if (_selector != null)
    {
        _selector.WhenSelected -= OnSelected;
        _selector.WhenUnselected -= OnUnselected;
    }
}

void OnSelected()   { _triggerLatched = true; }
void OnUnselected() { /* 何もしない（次の WhenSelected まで待つ） */ }
```

`ISelector` は `WhenSelected` / `WhenUnselected` を公開する（**実測確定**: `Runtime/Scripts/Interaction/Core/ISelector.cs` L33–58）

```csharp
public interface Oculus.Interaction.ISelector
{
    event System.Action WhenSelected;      // 押下の立ち上がり
    event System.Action WhenUnselected;    // 押下の立ち下がり
}
```

`ControllerSelector`（コントローラーのボタン, `Selection/Controllers/ControllerSelector.cs` L39）と `IndexPinchSelector`（ハンドのピンチ, `Selection/Hands/IndexPinchSelector.cs` L32）の両方が実装している。**Ray のヒット有無に依存しない**ので、空中を指してもトリガーを拾える。

契約（SDK のドキュメントコメントに明記）: `WhenSelected` と `WhenUnselected` は **1:1** で対応する。`WhenSelected` の後に必ず `WhenUnselected` が来る。したがって `_triggerLatched` が立ちっぱなしになることはない（保険として `Update` で `IsAvailable == false` ならクリアする）。

`ConsumeTrigger()`:

```csharp
private bool _triggerLatched;

public bool ConsumeTrigger()
{
    if (!_triggerLatched) return false;
    _triggerLatched = false;
    return true;
}

void Update()
{
    // 手持ちの RayInteractor が無効化されている間はトリガーを捨てる
    if (!IsAvailable) _triggerLatched = false;

    // UI 上かどうかは、UI レイヤに対する Physics.Raycast で判定（RayInteractor の
    // CollisionInfo は RayInteractable 専用なので使えない）
    IsOverUI = UnityEngine.Physics.Raycast(Ray, out _, _uiProbeDistance, _uiLayerMask);
}
```

**`IsOverUI` を `Physics.Raycast` で判定する理由:**
`RayInteractor.CollisionInfo` は `RayInteractable` に当たった場合のみ非 null（`RayInteractor.cs` L111–115）。UI バックプレートは `RayInteractable` を持つので拾えるが、その判定は「RayInteractor 自身が選択状態にあるか」に依存し、タイミングが 1 フレームずれる。UI レイヤへの `Physics.Raycast` は独立して評価でき、テストもしやすい。

> **逸脱（前提条件）:** この判定が成立するには **uGUI のパネルに 3D コライダーが必要**。
> `Graphic` は `Physics` の当たり判定を持たないので、`PanelView.EnsureUiCollider()` が
> `CanvasRoot` に **`BoxCollider`（isTrigger, 厚み ワールド 2cm）** を付け、子も Layer 5 (UI) に揃える（§3.2.3）。
> これが無いと `IsOverUI` が永久に false になり、**UI の上でトリガーを引いてもブロックが置ける**。

### 1.5 ルーター（複数レイの調停）

`BlockRaySelector`（純ロジック）が選択規則を持ち、`BlockRayRouter`（`MonoBehaviour`）は薄いラッパー。

```csharp
namespace Mrocks.App.Interaction
{
    /// 複数の IBlockRaySource から「いま使う 1 本」を選ぶ純ロジック。
    public sealed class BlockRaySelector
    {
        public const float MovementWindowSeconds = 0.3f;

        public BlockRaySelector(IBlockRaySource[] primarySources, IBlockRaySource[] secondarySources);

        public IBlockRaySource ActivePrimary { get; private set; }    // 配置（右手）
        public IBlockRaySource ActiveSecondary { get; private set; }  // UI（左手）
        public bool IsInputEnabled { get; }

        public void SetInputEnabled(bool isEnabled);
        public void Tick(float deltaTime);
        public bool TryConsumePlacementTrigger(out IBlockRaySource source);
    }

    /// シーンからの参照束ねと Tick の呼び出しだけを行う。
    [DefaultExecutionOrder(-400)]
    public sealed class BlockRayRouter : MonoBehaviour
    {
        [SerializeField] private MonoBehaviour[] _primarySources;    // IBlockRaySource の配列
        [SerializeField] private MonoBehaviour[] _secondarySources;
        public IBlockRaySource ActivePrimary { get; }
        public bool TryConsumePlacementTrigger(out IBlockRaySource source);
        public void SetInputEnabled(bool isEnabled);
        public void SetSources(MonoBehaviour[] primary, MonoBehaviour[] secondary);   // テスト用
    }
}
```

**選択規則（`BlockRaySelector.Choose` の実体。この順で評価する）:**

| 順位 | 条件 | 採用 |
|---|---|---|
| 1 | `IsAvailable == true` のうち、**直近 0.3 秒でレイが動いた**もの（最も新しい）。同着は**配列の先頭** | その source |
| 2 | どれも動いていない | 前回の選択を維持（まだ `IsAvailable` なら） |
| 3 | 前回が無い / 使えなくなった | 配列の先頭で `IsAvailable` なもの |
| 4 | どれも `IsAvailable == false` | `null`（配置できない） |

> **逸脱（規則 1・重要）:** 設計時は「`IsAvailable == true` かつ `RayInteractor.State != Disabled` かつ
> **最後にトリガー/移動があった**」だったが、実装は **移動だけ**を見る。
> **理由:** `IBlockRaySource.ConsumeTrigger()` を選択のために覗くと**トリガーを消費してしまい**、
> 同じフレームで配置処理がトリガーを拾えなくなる（`BlockRaySelector` の XML doc に明記）。
> 移動は `IBlockRaySource.Ray` の向き・原点の変化で観測できる（方向 1e-8、位置 1e-6 m² の閾値）。
> **初回 `Tick` と使用不可からの復帰は「動いた」ものとして扱う**（動き出しを待たずに配置できるようにするため）。

**`TryConsumePlacementTrigger` の意味（設計 03 §1.6 の手順 3 と 7 を 1 か所にまとめたもの）:**

1. `ActivePrimary == null` → `false`
2. `ActivePrimary.ConsumeTrigger()` が `false` → `false`
3. **`ActivePrimary.IsOverUI == true` → トリガーは消費済みだが `false` を返す**（UI 操作として捨てる）
4. それ以外 → `true` + source

> 3 が重要: 捨てないと「UI 上で押したトリガー」が、レイが UI を外れた後に遅れて配置されてしまう。

左手（`ActiveSecondary`）は**ブロック配置に使わない**（要件は「右手位置にそのブロックが表示され」= 右手が配置の主）。
実装でも `_secondarySources` は空配列で、`ActiveSecondary` は UI 用に予約されているだけ。

### 1.6 配置フロー（1 フレーム・実装後の実体）

`BlockPlacementController.Update` が担当する。判定は `BlockPlacementPlanner.Resolve`（純ロジック）に追い出してある。

```
1. _isEnabled == false || session?.World == null → プレビュー非表示、終了
2. source = router.ActivePrimary。null → プレビュー非表示、終了
3. source.IsOverUI == true → プレビュー非表示、終了（UI 操作を優先）
4. BlockPlacementPlanner.IsRayUsable(ray) が false → プレビュー非表示、終了
     （原点が Vector3.zero / 方向がゼロ = 起動直後の未初期化 RayInteractor）
5. probe = Probe(ray):
     Physics.Raycast(ray, maxDistance: 6m, PlacementHitMask = Default | MrocksBlock,
                     QueryTriggerInteraction.Ignore)
       当たった collider の GetComponentInParent<BlockView>() が取れ、SourceIndex >= 0
         → PlacementProbe.Block(hit.point, hit.normal, view.SourceIndex)
       それ以外
         → PlacementProbe.Surface(hit.point, hit.normal)
     当たらなければ PlacementProbe.Miss
6. target = BlockPlacementPlanner.Resolve(ray, probe, frame, mode, airDistance: 3m)
7. 近すぎるヒットは無視: target.Point が origin から 0.3m 未満 → target = None
     （Depth API の有効距離 0.2m 対策）
8. プレビュー更新:
     showPlacement = target.HasPlacement && mode == Place
       （削除モードでは配置プレビューを出さない = 「ここに置く」と誤解させない）
9. router.TryConsumePlacementTrigger(out triggered) が false → 終了
10. target.Kind == None / tooClose → ログのみで終了
11. target.IsDeletion → TryRemove(target.ExistingBlockIndex)（_allowDeletion が false なら何もしない）
12. それ以外 → TryPlace(target.Cell, spec) → WorldSession.TryAddBlock → WorldRenderer.Render
```

**`Resolve` の判定規則（`PlacementMode` ごと）:**

```
probe.HasHit == true:
  mode == Delete:
      probe.ExistingBlockIndex >= 0 → PlacementTargetKind.ExistingBlock（削除対象）
      それ以外                        → None（床や壁を指しても削除しない）
  mode == Place:
      normal = FacingNormal(ray, probe.Normal)
      kind   = ExistingBlockIndex >= 0 ? BlockFace : WorldSurface
      cell   = SnapMinCell(frame, probe.Point + normal * SurfaceOffsetMeters(1mm))
      → PlacementTarget(kind, point, cell)

probe.HasHit == false:
  mode == Delete → None（削除対象が無い）
  床平面 y = frame.Origin.y との交点があれば → FloorPlane
  それも無ければ origin + forward * 3.0m     → Air
```

### 1.6.1 配置 / 削除モードトグル（ユーザー決定 2026-11-29・設計から追加）

**問題（レビュー B-2 の実障害）:** 旧実装は「既存ブロックに当たったら必ず削除」だったため、
**ブロックの上に積むことができず、積もうとすると既存ブロックが消えた**。Minecraft の中核操作が不可能だった。

**決定:** **パレットに「配置 / 削除」のモードトグルを置く。** トリガーは常に配置。既存ブロックヒットは
「ヒット面の法線方向の隣セルへ配置」＝積み上げられる。削除はパレットで「削除」を選んだときだけ。

```csharp
public enum PlacementMode
{
    Place  = 0,   // 配置。既存ブロックに当たったら「当たった面の隣のセル」へ置く（積み上げ）
    Delete = 1    // 削除。既存ブロックに当たったときだけ削除する。何も無ければ何もしない
}
```

- `BlockPlacementController.Mode` が保持し、`BlockPalettePanelView.PlacementModeChanged` → `AppRoot.OnPalettePlacementModeChanged` → `placement.Mode` で伝播する。
- UI は `ToggleGroup` で 1 つだけ選択。**削除が選ばれている間は「削除」トグルの背景を `UiFactory.ErrorColor`（赤）**にして誤操作を減らす（`RefreshModeSelection`）。
- **設計からの逸脱:** 設計時は削除機能そのものが要件外（`00-index.md` Q2「MVP では削除のみ追加を推奨」）だった。ユーザー承認を得て削除を実装し、さらに**モードで分離**した。

### 1.6.1.1 削除モードの視覚フィードバック（2026-11-30・設計から追加）

**問題（レビュー Non-blocking 8 / `00-index.md` N9）:** 削除モードでは配置プレビューを出さない設計なので、
**レイがどこを指しているか・何に当たっているかが一切見えない**。誤削除のリスクがあった。

**対策:** `DeleteHighlightPlanner`（純ロジック）+ `DeleteHighlightVisual`（MonoBehaviour）。

| 要素 | 値 |
|---|---|
| レイ先端のポインタ | **赤い球・直径 2cm**（`PointerDiameterMeters = 0.02f`）/ 加算 α **0.85**（`PointerAlpha`） |
| ポインタの位置 | 対象があればそのヒット点。無ければ `rayOrigin + forward * 1.5m`（`PointerFallbackDistanceMeters`）。**何も無い空間を指していても出す** |
| 削除対象の輪郭 | **赤い加算合成の箱・1.05 倍**（`DeleteHighlightPlanner.OutlineScale`）。配置プレビュー（1.04）より大きく、取り消せない操作を目立たせる |
| 輪郭の最小帯幅 | **4mm**（`OutlineMinBandMeters`） |
| 出す条件 | `mode == Delete` かつレイが使えるとき。`Place` モードでは必ず `Hidden` を返す |
| 使うシェーダ | 輪郭 = `MROCKS/PreviewGlow`（加算合成・`Cull Front`）/ ポインタ = `MROCKS/Unlit`（`Cull Off`）。**URP 標準 Unlit は使わない**（実機でビルド除外 → `null`） |

**なぜイベント購読ではなくポーリングか:** モード変更の経路が「パレット UI」「`BlockPlacementController.Mode` の直接代入」「テスト」の 3 つあり、
イベントだと経路を 1 つ足したときに購読が漏れる。`DeleteHighlightPlanner.Resolve` を毎フレーム呼び、
`Place` に戻った瞬間に `DeleteHighlightState.Hidden` → `Hide()` になるので**消し忘れが構造的に起きない**。

> **ポインタに `Cull Off` を使う理由（実測）:** 球に `Cull Front` を使うと手前半球が捨てられ、
> **対象ブロックの内側に隠れて見えなくなる**。輪郭（箱）は `Cull Front` が適している。

### 1.6.2 `FacingNormal` の仕様（設計から追加）

```csharp
public static Vector3 FacingNormal(in Ray ray, Vector3 surfaceNormal)
{
    if (surfaceNormal.sqrMagnitude < MinimumDirectionSqrMagnitude) return Vector3.up;  // ゼロ法線
    Vector3 n = surfaceNormal.normalized;
    return Vector3.Dot(ray.direction, n) > 0f ? -n : n;   // 内積が正なら反転
}
```

| 状況 | 返る法線 |
|---|---|
| 正しい外側からのヒット（`Dot(ray.direction, n) <= 0`） | `n`（そのまま） |
| **内積が正**（裏面に当たった: コライダーの裏返り・厚みゼロの板・プレビュー残骸） | `-n`（反転） |
| **ゼロ法線**（`sqrMagnitude < 1e-8`） | `Vector3.up`（上として扱う） |

**ゼロ法線を `Vector3.up` にする理由:** `PlacementProbe.Surface(point)`（法線なしの旧ファクトリ）が `Vector3.up` を
既定にしているため。ゼロベクトルをそのまま足すとオフセットが効かず、面ちょうどの点が `floor(4.0) = 4` で
**壁の中**に入る。

**`SurfaceOffsetMeters = 1e-3f`（1mm）の根拠:**

| 値 | セル換算 | 役割 |
|---|---|---|
| `GridSpec.SnapEpsilonCells = 1e-4` | 0.05mm | 「ちょうど境界」を救う許容値 |
| `BlockPlacementPlanner.SurfaceOffsetMeters = 1e-3` | **0.002 セル（1mm）** | 面の**外側**へ確実に出して隣セルへ落とす |

1mm は `SnapEpsilonCells` より 1 桁大きく、**「面ちょうどを手前のセルへ落とす」のに必要十分**。
オフセット無しだと「上面 `y=0.5` のヒット → `floor(0.5/0.5) = 1`」で正しく積めるが、
「`y=0.49999997`（浮動小数誤差）→ `floor = 0`」で**既存ブロックの中**に入ってしまう。
1mm 足すと `0.501 / 0.5 = 1.002 → floor = 1` で確実に 1 つ上になる。

**積み上げの検証:** `BlockPlacementTests.Resolve_BlockTopFace_PlacesOneCellAbove` が
「上面ヒット → delta `(0,1,0)` を assert し、実際に `TryAddBlock` して 2 個になることまで確認」している。
`FacingNormal_FlipsWhenRayAndNormalAgree` が反転規則を固定。

### 1.6.3 3 軸独立のサイズ（設計から追加）

| 項目 | 設計時の想定 | 実装 |
|---|---|---|
| `BlockPlacementController` の現在サイズ | `CurrentSizeCells: int`（1 辺） | **`CurrentSizeCells: Int3`**。`_currentSizeX` / `_currentSizeY` / `_currentSizeZ` の 3 フィールドでシリアライズし、`Int3` で get/set |
| 「最大軸に潰す」処理 | `ToUniformCells` があった | **削除。3 軸独立を維持**（ユーザー決定 2026-11-29） |
| パレットの UI | X/Y/Z 独立の記述はあったが配置は潰れる旨の注記なし | `BlockPalettePanelView` が `Int3 SizeCells` を保持し、`BlockSizeChanged(Int3)` で通知 |

**理由:** `wants.md` は「**直方体**」であり立方体に限らない。各軸 1..6 セルにクランプする
（`BlockSpec.MinCellsPerAxis`..`MaxCellsPerAxis`）。クランプは `BlockPlacementController.ClampSize` と
`BlockPalettePanelView.ClampCells` の両方にある（UI からも外からも仕様外が入らないようにするため）。

> **シーンに残る未知キー:** `SampleScene.unity` の `BlockPlacementController` に
> `_currentSizeCells: 1`（旧 int フィールド）が残っている（L335）。Unity は未知キーを無視するので実害は無く、
> 次回シーン保存で消える。**シーンを手で編集して消さない**（保存以外の経路で触ると他が壊れる）。

### 1.7 「ユーザーの右手位置にそのブロックが表示され」の実装

`wants.md` の原文: 「配置する直方体を設定すると、ユーザーの右手位置にそのブロックが表示され、それを、ユーザーの位置を原点として、0.5m刻みで配置することが出来ます」

読み方は 2 通りある。

| 解釈 | 実装 |
|---|---|
| (A) ブロックの**プレビューが右手に追従**し、トリガーでグリッドに確定配置される | `BlockPreviewVisual` を「右手（`RayInteractor` の原点 + forward × 0.3m）に保持し、レイがグリッドを指したらそのセルへ移動する」2 段階表示にする |
| (B) ブロックが右手の位置にそのまま現れ、その位置がスナップされる | レイを使わない。手の位置をスナップする |

**採用: (A) を基本にし、右手の近くに常時「持ち手プレビュー」を出す。**（ユーザー決定 2026-11-29 で確定）

```
右手に常時表示（持ち手プレビュー）:
  position = rayOrigin + forward * 0.30m       （BlockPreviewVisual.HandOffsetMeters）
  scale    = GridFrame.ScaleFor(sizeCells) * HAND_PREVIEW_SCALE  ← 原寸の 1/10
  appearance = BlockAppearanceResolver.Resolve(color, alpha 0.5) + 発光輪郭
  → 「設定すると右手位置にブロックが表示される」を直接満たす

レイがグリッド上を指したら（配置プレビュー。Place モードのみ）:
  position = Frame.CellCenterToWorld(snapCell, size)
  scale    = ScaleFor(size)。輪郭だけ 1.04 倍（帯が細すぎる場合は最低 3mm まで拡大）
  appearance = BlockAppearanceResolver.Resolve(color, spec.AlphaPercent)  ← 設定された透明度そのまま
  → 「0.5m 刻みで配置する」を満たす

トリガー時:
  配置プレビューのセルに確定配置
```

| 定数 | 値 | 定義 |
|---|---|---|
| `HandOffsetMeters` | **0.30m** | `BlockPreviewVisual` |
| `HandPreviewScale` | **0.1**（原寸の 1/10） | 同上 |
| `HandAlpha` | **0.5** | 同上 |
| `PlacementOutlineScale` | **1.04** | 同上 |
| `HandOutlineMinBandMeters` | **0.003m** | 同上（小さいブロックでも輪郭が見えるよう倍率を上げる） |
| `PreviewGlowMultiplier` / `PreviewGlowFloor` / `PreviewOutlineAlpha` | **1.5 / 0.05 / 0.55** | `BlockAppearanceResolver` |

- **持ち手プレビューを 1/10 にした理由（ユーザー決定 2026-11-29）:** 原寸だと 3.0m のブロックが手元（眼前 30cm）を塞ぎ、何も見えなくなる。比率を保ったまま縮小し、選択中の寸法が分かるようにする。0.5m のブロックは 5cm になるが、**実際の大きさは原寸の配置プレビューで確認できる**。
- **配置プレビューは設定された透明度そのまま（固定 α ではない）。** 透明度 100% なら「本番と同じ見た目」で確認できる。0% なら `BlockAppearanceResolver` が輪郭のみ（`TransparentOutline`）へ倒す。
- **輪郭は常に発光（加算合成）で重ねる。** 持ち手プレビューは 1/10 で小さいので、輪郭がないと「何色のブロックか」が読めない。
- **持ち手プレビューは必ず出す**（右手が下がっていてレイがグリッドを指していない場合でも「右手にブロックがある」状態を保つ）。
- レイが使えない（未初期化 / null）ときだけ `Hide()` する。
- プレビューは **`MrocksPreview` レイヤ**に置く（`BlockViewPool.Layer = MrocksLayers.PreviewIndex`）。`MrocksBlock` にすると自分自身のプレビューへ配置レイが当たり、意図しない位置に吸着する。
- **設計判断:** (B) のみだと「0.5m 刻みで配置」と「右手位置」が同時に成立しない（手は 0.5m グリッド上に無い）。(A) の 2 段階表示なら両方を満たせる。**解決済み（2026-11-29 ユーザー決定。旧 Q9）。**

> **逸脱（`HandPaletteFollow`）:** 設計時はパレット自体を右手に追従させる `HandPaletteFollow` を想定していたが、
> 実装していない。理由は §3.6（`01` の §3.4）— 手の Transform を `MROCKS.App` から型参照できないため、
> 目線基準で左右に振り分ける方式にした。

### 1.8 Poke の扱い

| 用途 | 使うか | 理由 |
|---|---|---|
| UI ボタン（パレット、ツール） | **使う** | `EmptyUIBackplateWithCanvas` に `PokeInteractable` が既にある。指で直接押せるのは要件の「ハンドインタラクション対応」に合致 |
| ブロック配置 | 使わない | セル面が 0.5m 角で、指先の Poke 判定（半径 1.5cm 程度）では意図しないセルに入る。レイのほうが正確 |
| ブロックの直接選択・移動 | 使わない | MVP に移動機能が無い |

既存の `HandPokeInteractor` / `ControllerPokeInteractor` は**そのまま維持**し、UI の `PokeInteractable` に向ける。追加実装は不要。

---

## 2. 入力の有効/無効（フォーカス連動）

Quest はフォーカス喪失時に **追跡コントローラー/ハンドの描画停止と入力無視が必須**（W10: VRC.Quest.Input.4）。

### 2.1 抽象（`MROCKS.Platform.Abstractions`）

`OVRManager` は Meta SDK の型なので **`MROCKS.App` から参照できない**（asmdef の参照に `Oculus.VR` が無い）。フォーカス状態もインターフェース越しに受け取る。

```csharp
namespace Mrocks.Platform
{
    /// アプリの入力フォーカス / 中断状態。
    /// Quest: OVRManager.InputFocusLost/Acquired + HMDMounted/Unmounted + OnApplicationPause
    /// visionOS: OnApplicationFocus / OnApplicationPause（OS が同等の通知を出す）
    public interface IAppLifecycleSource
    {
        bool HasInputFocus { get; }
        bool IsPaused { get; }

        event System.Action InputFocusLost;
        event System.Action InputFocusAcquired;
        event System.Action Paused;
        event System.Action Resumed;

        /// HMD 脱着は「pause より先に来る」ので、復旧セーブの契機に使える（W10）。
        /// 非対応プラットフォームでは発火しない（購読しても問題ない）。
        event System.Action HeadsetRemoved;
    }
}
```

### 2.2 Quest 実装（`MROCKS.Platform.Quest`）

```csharp
namespace Mrocks.Platform.Quest
{
    /// OVRManager の static イベントと Unity のライフサイクルを IAppLifecycleSource に変換する。
    /// OVRManager のイベントは static なので、購読解除を OnDestroy で必ず行う。
    public sealed class QuestAppLifecycleSource
        : UnityEngine.MonoBehaviour, Mrocks.Platform.IAppLifecycleSource
    {
        public bool HasInputFocus => OVRManager.hasInputFocus;
        public bool IsPaused { get; private set; }

        public event System.Action InputFocusLost;
        public event System.Action InputFocusAcquired;
        public event System.Action Paused;
        public event System.Action Resumed;
        public event System.Action HeadsetRemoved;

        // OnEnable で OVRManager.InputFocusLost/Acquired/HMDUnmounted を購読
        // OnDisable で解除
        // OnApplicationPause(bool) → IsPaused 更新 + Paused/Resumed 発火
    }
}
```

### 2.3 App 側（`MROCKS.App`）

```csharp
namespace Mrocks.App.Lifecycle
{
    /// フォーカス喪失で入力とレイ表示を一括停止する。
    [DefaultExecutionOrder(-350)]
    public sealed class InputFocusGate : MonoBehaviour
    {
        [SerializeField, Oculus.Interaction.Interface(typeof(IAppLifecycleSource))]
        private Object _lifecycleSource;
        [SerializeField] private BlockRayRouter _router;
        [SerializeField] private BlockPlacementController _placement;
        [SerializeField] private GameObject[] _inputVisualRoots;
        [SerializeField] private bool _hideVisualsOnFocusLost = true;
        [SerializeField] private AppRoot _appRoot;    // ★追加: 状態機械を見るため

        public bool IsGateOpen { get; }
        public int CloseCount { get; }
        public int OpenCount { get; }

        public void SetGateOpen(bool isOpen);
        public void RefreshPlacementPermission();      // ★追加
    }
}
```

**設計判断:** `MROCKS.App` は `Oculus.VR` を参照しない。`OVRManager` に触るのは `MROCKS.Platform.Quest` の中だけ。これにより visionOS 実装を追加するとき `InputFocusGate` は無変更で済む。

**購読するイベント:** `InputFocusLost` / `InputFocusAcquired` / `Paused` / `Resumed`（`Paused` は `OnFocusLost` に、`Resumed` は `OnFocusAcquired` に向ける）。
`HeadsetRemoved` は購読しない（`UnsavedChangesWatcher` の担当）。

### 2.3.1 `PlacementGate` によるモーダル中の配置防止（設計から追加）

**壊れていた挙動（レビュー N-1）:** `SetGateOpen(true)` が無条件に `BlockPlacementController.IsEnabled = true` にしていた。
起動メニューで Universal Menu を開いて閉じる（フォーカスが往復する）だけで配置が有効になり、**背後でブロックが置けた**。

**対策:** 判定を純ロジック `PlacementGate` に切り出す。

```csharp
namespace Mrocks.App.Lifecycle
{
    public static class PlacementGate
    {
        /// ゲートが開いていて、かつ編集モードのときだけ許可する。
        public static bool ShouldEnablePlacement(AppState state, bool isConfirming, bool isGateOpen)
        {
            if (!isGateOpen) return false;
            if (isConfirming) return false;              // 確認ダイアログ中は背面を止める
            return state == AppState.WorldEditing;       // Saving / StartupMenu でも止まる
        }
    }
}
```

| 呼び出し元 | 使う場面 |
|---|---|
| `InputFocusGate.SetGateOpen` | フォーカスが戻ったとき、状態機械を見て「配置だけ」止める/再開する |
| `InputFocusGate.RefreshPlacementPermission` | `AppRoot` が状態を変えた直後に呼ぶ（ゲートは開けたまま配置だけ更新） |
| `AppRoot.OnStateChanged` | 遷移ごとに `_inputFocusGate.RefreshPlacementPermission()` を呼ぶ |

- `InputFocusGate` が未設定なら `AppRoot.IsInputGateOpen` は **true**（ゲートが無い環境で操作不能にしないため）。
- `AppRoot.StateMachine` が null なら `PlacementGate` は true（テスト・別シーンで止めない）。
- テスト: `PlacementGateTests`（6 件）+ PlayMode `PlacementPlayModeTests.InputDisabled_SuppressesTrigger`。

---

## 3. UI 設計

### 3.1 流用する既存資産（実測）

| 資産 | 内容 | 流用方法 |
|---|---|---|
| `UIContainer`（シーン root） | `Rigidbody`( kinematic, useGravity 0 ) + `Grabbable` + `SphereCollider`(radius 0.1, isTrigger) | シーンに残す。**`_throwWhenUnselected` を `0` に変更済み**（L2312）。`ToolPanel` の親にはしていない |
| `EmptyUIBackplateWithCanvas.prefab`（`Assets/InteractionSDK/`, guid `7895d74dfbeec4ffe9def86b93d8be97`） | `ISDK_PokeInteraction` / `ISDK_PokeCanvasInteraction` / `ISDK_RayCanvasInteraction` の 3 系統。`PointableCanvas` + `PokeInteractable` + `RayInteractable` + `PlaneSurface` | **全パネルの土台**。シーンにインスタンス化済み。中身（`CanvasRoot` の子）だけ `PanelView.PrepareCanvas` が差し替える |
| `Pointable Canvas Module`（シーン root） | `PointableCanvasModule` + `EventSystem` | そのまま。**シーンに 1 つだけ**（W9）。`_exclusiveMode: 1`（L2373） |
| `PrimaryButton_IconAndLabel_UnityUIButton.prefab` | ボタンの見た目 | **使わない**。`UiFactory.CreateButton`（レガシー uGUI `Button` + `Text`）で作る |

**`UIContainer` の `_throwWhenUnselected: 0`:** 投げると UI が行方不明になり、`wants.md` の「画面遷移」「設定操作」が成立しなくなる。`Grabbable` で掴んで動かせることは維持する。

**`EmptyUIBackplateWithCanvas` の後片付け（`PanelView.PrepareCanvas`）:**
- `HorizontalLayoutGroup` を無効化 → `Destroy`（こちらの座標を上書きされるため）
- サンプルの板 `UIBackplate`（`PrimaryButton` 付き）を **`Destroy`**
  — 非アクティブ化だけだとインスタンス化の時点で TMP（`TextMeshProUGUI`）が初期化され、
  **TMP Essentials 未インポートのこのプロジェクトでは "TMP Importer" ダイアログが出る**
- `PointableCanvas` / `PokeInteractable` / `RayInteractable` と `Surface`（`ClippedPlaneSurface`）は**残す**（入力の受け皿）

### 3.2 パネル一覧（実装後の値）

| パネル | 表示状態 | 寸法（px） | `PanelScale` | ワールド寸法 / 視角 | 内容 |
|---|---|---|---|---|---|
| `StartupPanel` | `StartupMenu` | 480×420 | **0.0014** | 0.67×0.59 m / 視角 25° | タイトル、`新規にワールドを作成`、保存済み一覧（`ScrollRect`）、`終了`、エラー文 |
| `BlockPalettePanel` | `WorldEditing` | 480×**400** | **0.0006** | 0.29×0.24 m / 視角 30° | **配置/削除モードトグル**、9 色スウォッチ（3×3）、サイズ X/Y/Z の 3 行（6 段階）、透明度スライダー、見本 |
| `ToolPanel` | `WorldEditing` | 480×520 | **0.0006** | 0.29×0.31 m / 視角 30° | 未保存バッジ、`グリッド表示` トグル、**`遮蔽: ソフト` / `遮蔽: ハード` の 2 択**、`原点を再設定`、`保存`、`編集モードを終了`、`終了` |
| `ConfirmDialog` | `Confirming` | 400×240 | **0.0009** | 0.36×0.22 m / 視角 29° | メッセージ、`保存して終了` / `保存せずに終了` / `キャンセル`（理由で見出しが変わる） |
| `StatusBanner` | 常駐 | 600×80 | **0.0006** | 0.36×0.048 m / 視角 17° | トースト。3 秒保持 + 0.35 秒フェード |

> **逸脱（`PanelScale`）:** 設計時は「全パネル `scale 0.0005` 固定（Meta 推奨値）」だったが、**パネルごとに変える**。
> 理由: 1.5m 先に置く `StartupPanel` を 0.0005 にすると 480px × 0.0005 = 0.24m 幅で **視角 9°** になり読めない（Play Mode で実測）。
> `PanelView.CanvasScale`（0.0005）は「手に持つパネル」の基準値として残し、各 View が `protected override float PanelScale` で上書きする。
> `StartupPanel` は 0.0014（0.67m 幅 / 視角 25°）、`ConfirmDialog` は 0.0009（目前 0.7m で視角 29°）、手元 2 枚は 0.0006。

### 3.2.1 UI をコードで構築する理由（設計から追加・重要）

| 項目 | 設計時の想定 | 実装 |
|---|---|---|
| パネルの中身 | プレハブに手で並べる（T8-1 `MrocksPanel.prefab`） | **`PanelView.EnsureBuilt` → `BuildUi()` がコードで構築** |
| テキスト | TextMeshPro 前提 | **レガシー uGUI `Text`**（理由は §3.2.2） |
| 要素の生成 | 手作業 | `UiFactory`（`CreatePanel` / `CreateText` / `CreateButton` / `CreateToggle` / `CreateSlider` / `CreateScroll`） |

**コードで組む理由:**
1. **要素数が仕様値と実行時データに依存する。** 色 9 個、サイズ 3 軸 × 6 段階 = 18 個、ワールド一覧の行数は可変。
   プレハブに手で並べると `BlockSpec` を変えたときに UI だけ追随せず、`03` §3.3 の「リテラルを書かない」規約に反する。
2. **レイアウトは `LayoutGroup` を使わず、アンカー + `anchoredPosition` で明示配置。**
   `LayoutGroup` は再構築が 1 フレーム遅れ、PlayMode テストで位置検証が不安定になる。パネル寸法は固定なので手計算で足りる
   （例外: ワールド一覧の `ScrollRect` の中身だけは `VerticalLayoutGroup` + `ContentSizeFitter`）。
3. すべて `Layer 5 (UI)` に置く（配置レイの `IsOverUI` 判定がこの層を見る）。

**冪等性:** `PanelView` は `_prepared` / `_built` の二段ガードで、`Awake` と公開 API のどちらから呼ばれても 1 回しか構築しない。
**シーンで最初から非アクティブの GameObject は `Awake` が走らない**ので、`SetVisible(true)` → `EnsureBuilt()` の順で構築する
（`Awake` で自分を非アクティブにすると、初回表示直後に `Awake` が走って再び隠れる）。

### 3.2.2 UI がレガシー uGUI `Text` である理由（設計から追加）

| 事実（実測） | 帰結 |
|---|---|
| `TMP_Settings` アセットが存在しない（`TMP_Settings.instance == null`） | `TextMeshProUGUI` を置くと TMP が「Settings asset not found」で描画を止める |
| `Assets/TextMesh Pro/` が未生成 | TMP Essentials の生成はアセット追加を伴い、MVP のスコープ外 |
| `EmptyUIBackplateWithCanvas` のサンプルボタンが TMP を使っている | インスタンス化した時点で **TMP Importer ダイアログが開き、Editor が止まる**。→ `PanelView` がサンプルの板を即 `Destroy` する |

**日本語フォントの動的生成（`UiFont`）:**

```csharp
Font.CreateDynamicFontFromOSFont(new[] {
    "Hiragino Sans",        // macOS（Editor）
    "HiraginoSans-W3",
    "Noto Sans CJK JP",     // Linux / Android 系
    "Noto Sans JP",
    "Droid Sans Fallback",  // Android の日本語フォールバック
    "sans-serif",
    "Arial"
}, 24);
```

- 返るフォントはアセットではないので**プレハブへ保存できない**（実行時に必ず差し替える）。
- **解決に失敗したらキャッシュしない**（`_cached` が null のまま次回リトライ）。
  シーン読み込み直後は `null` を返すことがあり（Editor で実測）、一度掴むと全パネルの文字が永久に消える。
- フォールバック: `Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")` → `Resources.FindObjectsOfTypeAll<Font>()` の先頭。
- **Quest(Android) で CJK が解決できる保証は無い**（豆腐の可能性）。→ `01` §10 H1。

### 3.2.3 `PanelView` の BoxCollider が必要な理由（設計から追加）

`IsOverUI` は **`Physics.Raycast(ray, ..., _uiLayerMask)`** で判定する（§1.4）。uGUI の `Graphic` は
`Physics` の当たり判定を持たないので、**パネルに 3D コライダーが無いと `IsOverUI` が永久に false** になり、
UI の上でトリガーを引いてもブロックが置けてしまう。

```csharp
// PanelView.EnsureUiCollider()
var collider = _canvasRoot.gameObject.AddComponent<BoxCollider>();
collider.isTrigger = true;
_canvasRoot.gameObject.layer = UiFactory.UiLayer;   // 5
float thicknessPx = 0.02f / PanelScale;             // ワールドで 2cm
collider.size = new Vector3(sizeDelta.x, sizeDelta.y, thicknessPx);
// 子も UI レイヤに揃える（デバッグ時の識別のため）
```

- **uGUI 側のレイ判定は既存の `Surface`（`ClippedPlaneSurface`）が担う。** このコライダーは
  「ブロック配置レイが UI を指しているか」の判定専用。ISDK の `RayInteractor` は `RayInteractable` 経由で uGUI を触る（`Physics` を使わない）。
- 厚みは `0.02f / PanelScale` px（ワールドで 2cm）。Canvas のローカル空間なので px 指定になる。

### 3.2.4 `Canvas.worldCamera` の `LateUpdate` 補正（設計から追加）

**症状（Play Mode で実測）:** 土台のプレハブは**無効な** `Pointable Canvas Module` カメラを `worldCamera` に指しており、
World Space Canvas が**まったく描画されなかった**。

**対策:** `PanelView.LateUpdate` で「**無効なときだけ**」有効なカメラへ差し替える。

```csharp
private void EnsureWorldCamera()
{
    var canvas = _canvasRoot.GetComponent<Canvas>();
    if (IsUsableCamera(canvas.worldCamera)) return;   // 有効なら触らない
    canvas.worldCamera = ResolveWorldCamera();        // CenterEyeAnchor → Camera.main → Camera.allCameras
}
```

- **毎フレーム無条件に代入しない。** 土台の `PointableCanvas` が `OnEnable` で `worldCamera` を上書きするので、
  「無効なときだけ直す」で整合を保つ（安い判定なので `LateUpdate` から呼んでよい）。
- 上書き元は `PointableCanvasModule.UpdateRaycasts`（`PanelView` のコメントが「土台の OnEnable」と書いているのは誤り。レビューで指摘済み）。
  **実害は小さい**（補正が効くので描画される）が、根本原因はプレハブ側の参照。→ `01` §10 H5。

### 3.3 パレットの UI 構成（`wants.md` の操作要件を 1 画面に集約）

```
BlockPalettePanel (EmptyUIBackplateWithCanvas ベース。480×400 px / scale 0.0006)
└── CanvasRoot
    └── Body
        ├── Header "[MROCKS] ブロック"
        ├── ModeGroup                  ★配置 / 削除（ToggleGroup。2 択）
        ├── Swatch_Green .. Swatch_Black   ← BlockSpec.ColorCount 個（3 列）
        ├── AxisX / AxisY / AxisZ + Size_1..Size_6  ← 3 行 × 6 段階の Toggle
        ├── AlphaLabel + AlphaSlider (0..100, wholeNumbers) + AlphaValue "100%"
        └── PreviewLabel + PreviewSwatch
```

- 色スウォッチは `Button` + `Image`。押下で `BlockPalettePanelView.SelectedColor` を更新し `ColorChanged` を発火。
  選択状態は**枠の色**で表す（中身の `Fill` は常に色そのもの）。
- サイズは `Toggle` の `ToggleGroup` を**軸ごとに 3 つ**。**6 段階しかないので Slider は使わない**（0.5m 刻みを強制するため）。
  `Toggle.graphic = null` にして背景 Image の色で選択を表す（`Button` と `Toggle` を同じ GameObject に載せると `Selectable` が二重になる）。
- **透明は `Slider`（`wholeNumbers = true`）**。`PointableCanvas` 経由で `PokeInteractor` のドラッグが届く。
- **値の正典は `BlockSpec`。** 選択肢の生成は `for (int i = BlockSpec.MinCellsPerAxis; i <= BlockSpec.MaxCellsPerAxis; i++)` で行い、リテラルを書かない。
- `PreviewSwatch` は α 0% でも選んだ色が分かるよう **最低 0.15 の不透明度を残す**（§4.3 の輪郭と同じ考え方）。

### 3.4 `ToolPanel` の UI 構成

```
ToolPanel (480×520 px / scale 0.0006)
└── Body
    ├── Header "[MROCKS] ツール" + DirtyBadge "● 未保存"（既定は非表示）
    ├── "グリッド表示"  [Toggle]   → GridVisibilityChanged → AppRoot.SetGridVisible
    ├── "遮蔽: ソフト"  [Toggle] ┐ 2 択（ToggleGroup ではない）→ OcclusionModeChanged
    ├── "遮蔽: ハード"  [Toggle] ┘                              → AppRoot.SetOcclusionMode
    ├── "原点を再設定"  [Button]   → OriginResetRequested → ConfirmDialog 経由
    ├── "保存"          [Button]   → SaveRequested
    ├── "編集モードを終了" [Button] → LeaveRequested
    └── "終了"          [Button]   → QuitRequested
```

**遮蔽モードの 2 択（Phase 14 で追加）:**

| 項目 | 実装 |
|---|---|
| 文言 | `OcclusionModeLabel` に集約（`SoftText = "遮蔽: ソフト"` / `HardText = "遮蔽: ハード"` / `OffText` / `UnavailableText`） |
| 選択の表現 | `UiFactory.CreateToggle` の checkmark（`Toggle.graphic`）。`ToggleGroup` は**使わない**（他を自動 OFF にすると押していない方の通知が混ざる） |
| 表示の同期 | `AppRoot` が `ToolPanelView.SetOcclusionMode(mode)` を呼び、**`SetIsOnWithoutNotify`** で反映する（`OcclusionModeChanged` の再発火を防ぐ） |
| 成否の伝達 | `SetOcclusionMode` は要求値を保持し、`OcclusionEnableResult` を `OcclusionModeLabel.Describe(mode, applied)` のトーストで伝える。Simulator では「この環境では使えません」 |
| `Off` | UI に無い（コードからのみ） |

**「原点を再設定」は破壊的操作なので確認を挟む:** 押下 → `ConfirmDialog`（「原点を現在位置に設定し直します。ブロックは最大 0.25m 移動します。よろしいですか？」）。`ConfirmReason.ResetOrigin`。

**未保存バッジ:** `WorldSession.DirtyChanged` → `AppRoot.UpdateDirtyBadge` → `ToolPanel.SetDirty(bool)`。`"● 未保存"` の表示/非表示だけ。

### 3.5 `StartupPanel` の UI 構成

```
StartupPanel (480×420 px / scale 0.0014)
└── Body
    ├── Title "MROCKS"
    ├── "新規にワールドを作成"  [Button]
    ├── "保存済みのワールドを読み込む"  [Section]
    │   └── ScrollRect > Content（VerticalLayoutGroup + ContentSizeFitter）
    │       └── 行 Button（WorldSummary ごと）: "World 1 / 2026-11-28 17:30 / ブロック 12 個"
    ├── "終了"  [Button]
    └── ErrorText （パネル内。StatusBanner とは別）
```

- 一覧は `SetWorlds(IReadOnlyList<WorldSummary>)` で**毎回作り直す**（行の Button を `Destroy` して再生成）。
- 一覧が空のときは `新規作成` を強調し、「保存済みのワールドはありません」を出す。
- ワールド数が 0 件でも `終了` は常に出す。

### 3.6 パネルの配置（`PanelPlacement`）

```csharp
namespace Mrocks.App.UI
{
    public static class PanelPlacement
    {
        public const float DefaultDistance = 1.5f;
        public const float DefaultYOffset = -0.05f;
        public const float RepositionAngleDegrees = 60f;
        public const float DefaultPositionTolerance = 0.35f;

        public static void PlaceInFront(Transform panel, Transform eye,
            float distance = DefaultDistance, float yOffset = DefaultYOffset);

        public static Vector3 HorizontalForward(Vector3 eyeForward);   // 真上・真下なら世界 +Z
        public static float AngleFromView(Transform panel, Transform eye);
        public static bool NeedsReposition(Transform panel, Transform eye, float maxDegrees = RepositionAngleDegrees);
        public static bool NeedsRepositionByPosition(Transform panel, Transform eye,
            float distance = DefaultDistance, float yOffset = DefaultYOffset,
            float toleranceMeters = DefaultPositionTolerance);
    }
}
```

- 水平方向だけを使う（見下ろしていてもパネルは垂直に立つ）。
- 起動時・読込完了時に `PlaceInFront(1.5m)`。
- **`NeedsReposition`（角度 60°）だけでは足りない → `NeedsRepositionByPosition` を追加。**
  XR のトラッキングは Play Mode 開始直後しばらく `CenterEyeAnchor` を既定の高さに置き、その後で実際の頭の位置へ飛ぶ
  （Editor / Simulator で実測: 配置時 y=0.98 → 数秒後 y=2.68）。**角度が変わらなくても目線の高さが変わるとパネルが視界外へ外れる。**
- 0.5 秒スロットルで判定（`UIFollow.RepositionIntervalSeconds`）。
- 編集モード中は `ToolPanel` / `BlockPalettePanel` を追従させない（勝手に動くと作業の邪魔）。

> `wants.md`「ユーザーの目の前へ表示します」を満たす。1.5m は Quest の推奨 UI 距離（0.5–2.0m）内。

### 3.7 入力の競合解決

| 競合 | 解決 | 実装 |
|---|---|---|
| レイが UI の上にある | `IsOverUI == true` ならブロック配置しない（§1.6 手順 3）。UI は `PointableCanvas` が処理 | `IsdkBlockRaySource.Update` の `Physics.Raycast` + `BlockRayRouter.TryConsumePlacementTrigger` |
| 確認ダイアログ表示中 | 背面の入力とレイを止める。ダイアログ自身の `PointableCanvas` は残す | `AppRoot.OnConfirmRequested` が `SetInputEnabled(false)` + `_placement.IsEnabled = false` |
| フォーカス喪失中 | 全入力を止める | `InputFocusGate`（§2） |
| **モーダル中にフォーカスが戻った** | **配置だけは再開しない** | `PlacementGate`（§2.3.1） |

> 設計時の「Poke 中にレイで配置 → `AnyPokeSelecting` を監視」は**実装していない**。
> `PokeInteractor` の選択状態を `MROCKS.App` から観測する経路が無いため。実害は `IsOverUI` で大半が防げる。
> **課題:** パネルの外側（空中）で Poke している間にレイのトリガーが入るケースは未検証。

---

## 4. オクルージョン

### 4.1 決定事項の再掲（詳細は `01-architecture.md` §5）

| 項目 | 決定 |
|---|---|
| Quest の遮蔽 | **`Meta.XR.EnvironmentDepth.EnvironmentDepthManager` 一本**。シーン既存インスタンス（`_occlusionShadersMode: 2` = SoftOcclusion）をそのまま使う |
| `AROcclusionFeature` | **有効のまま維持**（`m_enabled: 1` / Android）。これは `MetaOpenXROcclusionSubsystem` の供給元であり、`EnvironmentDepthManager` の下位依存。無効化すると `EnvironmentDepthManager.IsSupported` が false になる |
| 追加禁止 | `AROcclusionManager` / `ARShaderOcclusion` コンポーネント（AR Foundation 側の二重管理） |
| **`USE_SCENE` 権限** | **実行時に要求する**（`OVRPermissionsRequester.Request`）。`ScenePermissionGate` が生涯 1 回だけ要求。拒否確定後も 2 秒間隔で観測を続ける（§4.2.1） |
| **ブロックのシェーダ** | **自前 4 本**（`MROCKS/BlockOccluded` / `MROCKS/BlockOutline` / `MROCKS/PreviewGlow` / `MROCKS/Unlit`）。SDK の `OcclusionLit` / `OcclusionUnlit` と URP 標準 Unlit は**使わない**（§4.3） |
| **遮蔽の種類** | `ToolPanel` の「遮蔽: ソフト / ハード」で切替（§4.2.2）。`EnvironmentDepthOcclusionProvider.TryEnable(mode)` が `OcclusionShadersMode` を設定 |
| `RemoveHands` | **`false` 固定。** `true` は「深度から手を除去して CG 手メッシュで置き換える」機能で、`wants.md` の禁止事項そのもの |
| **CG の手** | **`HandVisualVisibility` で既定非表示**（§4.3.1）。描画しないので「CG 手による遮蔽」は構造的に起こらない |
| Simulator | depth 非供給を正常系として扱う。`IsSupported == false` で例外なく動作 |
| visionOS | 別 provider（ARKit シーン再構成 + `OcclusionMaterial`）。MVP 対象外 |

### 4.2 初期化シーケンス（実装後の実体）

```
AppRoot.Awake  (ExecutionOrder = -450)
  ├ OcclusionProvider = _occlusionProviderSource as IOcclusionProvider   ← Interface 属性の参照を実行時キャスト
  │    null なら LogWarning「遮蔽なしで動作します」（LogError ではない）
  ├ _repository = new WorldRepository(Application.persistentDataPath, SystemWorldClock.Instance)
  └ _stateMachine = new AppStateMachine()  + 全イベント購読

AppRoot.Start
  ├ _stateMachine.NotifyInitialized(_repository.EnsureDirectories(...))    Boot → StartupMenu
  └ if (_enableOcclusionOnStart) TryEnableOcclusion()
       └ OcclusionProvider.TryEnable(_occlusionMode)   （既定 = OcclusionMode.Soft）
            ├ _depthManager == null          → LogError, false
            ├ IsSupported == false           → 警告ログ **1 回だけ**、false（正常系）
            ├ USE_SCENE 権限が無い           → ScenePermissionGate.BeginRequest
            │                                   → OVRPermissionsRequester.Request(Permission.Scene)
            │                                   → コルーチンで Poll（0.5s → 拒否確定後は 2s）
            │                                   → Granted で TryEnable をやり直す
            ├ mode == Off                    → Disable(), true
            ├ OcclusionShadersMode = ToShadersMode(mode)  ← enabled = true の前
            ├ RemoveHands = false                          ← enabled = true の直前
            ├ enabled = true（DidEnableDepthManager = true）
            ├ IsDepthAvailable が既に true   → ApplyOcclusion(mode): _OcclusionEnabled = 1 + SetRunning(true)
            └ まだ false                     → DepthWaitScheduler で待つ（0.1 → 0.5 → 2 秒と間引く）
                                                 ├ 受信      → ApplyOcclusion(mode)
                                                 └ タイムアウト（既定 5 秒）
                                                       → 警告 1 回だけ。**待機は継続。Mode は要求値のまま**
```

**重要:** `TryEnable` を `Awake` で同期的に完了させない。`IsDepthAvailable` は非同期（`EnvironmentDepthManager` のドキュメント: "depth textures will be available from the system asynchronously", W1）。コルーチンで待つ間もアプリは通常動作する（遮蔽が後から効き始める）。

**`Awake` でも `RemoveHands = false` を強制する:** Inspector の値を信用しない（設計 P6）。
`TryEnable` の直前でも再代入する（二重の安全）。

> **逸脱（初期化の持ち主）:** 設計時は `PlatformServices.Awake` が `TryEnable` を呼ぶ前提だったが、
> **`AppRoot.Start` が呼ぶ**（`PlatformServices` は存在しない。`01` §5.7）。
> `Awake` ではなく `Start` にした理由: `EnvironmentDepthManager` など他の `MonoBehaviour` の `Awake` が
> 終わってから遮蔽を有効化する（`enabled = true` を早すぎるタイミングで書かない）。

> **逸脱（タイムアウトの扱い・Phase 15）:** 設計時は「5 秒で `Mode = Off` にして諦める」だったが、
> **待機を継続する**。深度は後から届く（実機で権限許可後に届いた）。タイムアウトは「まだ届かない」警告を 1 回出す合図に格下げした。

### 4.2.1 `USE_SCENE` 権限の実行時要求（Phase 15）

**実機で確定した必須要件（`findings.md` §26）。** Quest 3 の `dumpsys package` で
`com.oculus.permission.USE_SCENE: granted=false` / `horizonos.permission.USE_SCENE: granted=false` だった。
`EnvironmentDepthManager.OnEnable` は権限が無いと `SetDepthEnabled` を呼ばないため、**深度が永遠に届かない**。

| 型 | 実装 | 責務 |
|---|---|---|
| `ScenePermissionGate` | `Platform.Quest/Occlusion/ScenePermissionGate.cs`（純ロジック） | `Unknown → Requesting → Granted / Denied`。`ShouldRequest` は `Unknown` のときだけ true（**二重要求しない**）。`Poll(isGranted, now)` は**常に Granted を優先**（Denied からの復帰を許す）。`PollIntervalSeconds = 0.5` / `RequestTimeoutSeconds = 30` |
| `DepthWaitScheduler` | `Platform.Quest/Occlusion/DepthWaitScheduler.cs`（純ロジック） | ポーリング間隔 `Initial = 0.1` → `Medium = 0.5`（10 秒後）→ `Slow = 2`（30 秒後）。`Step` は `Ready / Pending / StillWaitingAfterTimeout` を返す。**タイムアウトしても待機は終わらない** |
| `EnvironmentDepthOcclusionProvider` | `Platform.Quest/Occlusion/` | `IsScenePermissionGranted()` → `ShouldRequest` なら `OVRPermissionsRequester.Request(new[] { Permission.Scene })` → `WaitForScenePermissionRoutine` で `Poll` → Granted で `TryEnable` をやり直す |

- **拒否確定後も 2 秒間隔で観測を続ける。** 権限ダイアログがタイムアウト後も開いたまま／設定画面から後で許可、のどちらでも拾えるようにする。
- **`Mode` は要求値を保持し続ける。** タイムアウトで `Off` に戻すと「後から深度が届いたときにどちらで動くか」が分からなくなる。
- 実機検証: 権限ダイアログが出る → セッション中に `pm grant` → **30 秒待たずに許可を検知して深度を受信**（`[MROCKS] USE_SCENE 権限が許可されました。環境深度の有効化をやり直します。`）。
- テスト: `ScenePermissionGateTests`（12 件）/ `DepthWaitSchedulerTests`（18 件、`EnvironmentDepthProviderWaitPolicyTests` を含むクラスファイル）。

### 4.2.2 SOFT / HARD の切り替え（Phase 14）

`ToolPanelView.OcclusionModeChanged` → `AppRoot.SetOcclusionMode(mode)` → `IOcclusionProvider.TryEnable(mode)`。
**新しい下位実装は不要**（`TryEnable` は既にモードを受け取っていた）。詳細は `01` §5.4.2。

```
ToolPanel の「遮蔽: ハード」を押す
  → ToolPanelView.OcclusionModeChanged(Hard)
  → AppRoot.SetOcclusionMode(Hard)
       ├ _occlusionMode = Hard                        ← 要求値は成否に関わらず保持
       ├ _occlusionProvider.TryEnable(Hard)
       │     ├ 権限 OK / 深度受信済み → OcclusionShadersMode = HardOcclusion → ApplyOcclusion
       │     └ Simulator            → IsSupported == false で false（例外を投げない）
       ├ OcclusionEnableResult = applied
       ├ _toolPanel.SetOcclusionMode(Hard)            ← SetIsOnWithoutNotify（再発火しない）
       └ ShowToast(OcclusionModeLabel.Describe(Hard, applied))
```

**`_OcclusionEnabled` と SDK キーワードの役割分担（混同しないこと）:**

| 名前 | 意味 | 誰が書くか |
|---|---|---|
| `SOFT_OCCLUSION` / `HARD_OCCLUSION`（グローバルキーワード） | **遮蔽の種類** | `EnvironmentDepthManager.OcclusionShadersMode`（SDK） |
| `_OcclusionEnabled`（グローバル float） | **深度テクスチャを受信済みか**（ラッチ） | `EnvironmentDepthOcclusionProvider` **だけ** |

MROCKS のシェーダは**両方が揃ったときだけ**遮蔽を掛ける。これで「キーワードは立っているが前処理テクスチャが未生成」という
SDK の初回フレーム（`SetOcclusionShaderKeywords` が `PreprocessDepthTexture` より先に走る）でもブロックが消えない。

- テスト: `OcclusionModeToggleTests`（10 件）/ `OcclusionGlobalFlagTests`（6 件）/ `OcclusionShaderKeywordTests`（4 件）。

### 4.3 マテリアルと描画（実装後の実体）

**シェーダは自前 4 本だけ。** すべて `Assets/Mrocks/Resources/` 配下（ビルドに必ず含まれる）。

| 対象 | マテリアル（シェーダ名） | 色プロパティ | 遮蔽 |
|---|---|---|---|
| 配置済みブロック（`AlphaPercent > 0`） | `MROCKS/BlockOccluded` | `_BaseColor` | **される**（`_OcclusionEnabled == 1` かつ SDK キーワードが立っているとき）。**乗算済みブレンドなので RGB も α 倍する** |
| 配置済みブロック（`AlphaPercent == 0`） | `MROCKS/BlockOutline`（α = `OutlineAlpha = 0.15f`） | `_BaseColor` | される（輪郭だけ） |
| 持ち手プレビュー | `MROCKS/BlockOccluded`（α 0.5、**原寸の 1/10**）+ `MROCKS/PreviewGlow` の輪郭 | `_BaseColor` | される |
| 配置プレビュー | `MROCKS/BlockOccluded`（**設定された透明度**、原寸）+ `MROCKS/PreviewGlow` の輪郭（1.04 倍） | `_BaseColor` | される |
| 削除モードのポインタ | `MROCKS/Unlit`（赤・α 0.85・`Cull Off`・直径 2cm） | `_BaseColor` | されない |
| 削除対象の輪郭 | `MROCKS/PreviewGlow`（赤・加算合成・1.05 倍） | `_BaseColor` | されない |
| グリッド線（主線） | `MROCKS/Unlit`（α 0.55・幅 6mm） | `_BaseColor` | されない（意図的） |
| グリッド線（補助線） | `MROCKS/Unlit`（α 0.12・幅 2.5mm） | `_BaseColor` | されない（意図的） |
| 原点マーカー | `MROCKS/Unlit` | `_BaseColor` | されない（意図的） |
| フォールバック | `MROCKS/Unlit` | `_BaseColor` | されない |
| UI パネル | `EmptyUIBackplateWithCanvas` 標準（`UiFactory` の `Image`） | — | されない（UI は常に手前） |
| 手 | **描画しない**（`HandVisualVisibility` が既定で非表示。§4.3.1） | — | 現実の手が深度に写ることで遮蔽される |
| コントローラー | ISDK 標準 | — | — |

**使わないシェーダとその理由（重要）:**

| シェーダ | 理由 |
|---|---|
| **`EnvironmentDepth/OcclusionLit`** | SDK 標準の遮蔽シェーダ。**使わない。** `_OcclusionEnabled` による「深度未準備なら遮蔽しない」安全弁を自分で持つため、同じブレンド規約で自前実装（`MROCKS/BlockOccluded`）に置き換えた |
| **`EnvironmentDepth/URP/OcclusionUnlit`** | 同上。輪郭は `MROCKS/BlockOutline` |
| **`Universal Render Pipeline/Unlit`** | **実機不具合の真因。** どのマテリアルからも参照されず `m_AlwaysIncludedShaders` にも無いため**ビルドから除外**され、`Shader.Find` が `null` を返す。`new Material(null)` の例外が `WorldRenderer.Render` を中断して**ブロックが 1 個も描かれなかった**（`findings.md` §22） |

**乗算済みブレンドの扱い（実測で確定）:**

```csharp
// BlockAppearanceResolver.Resolve(color, alphaPercent)
if (percent <= 0) {
    linear.a = OutlineAlpha;   // 0.15
    return (TransparentOutline /* MROCKS/BlockOutline */, linear, color, 0);
}

// MROCKS/BlockOccluded は Blend One OneMinusSrcAlpha（乗算済み）。
// RGB をそのまま渡すと加算されて明るく飛ぶので、α を掛けてから渡す。
float alpha = percent / 100f;
return (Lit /* MROCKS/BlockOccluded */,
        new Color(linear.r * alpha, linear.g * alpha, linear.b * alpha, alpha), color, percent);
```

`MROCKS/BlockOutline` は `Blend SrcAlpha OneMinusSrcAlpha`（通常）なので **α を掛けない**。
この違いを間違えると半透明ブロックが白飛びする（`WorldRendererTests.Appearance_SemiTransparent_PremultipliesRgb` で固定）。

**`MaterialPropertyBlock` を使わない理由:** `GraphicsSettings.useScriptableRenderPipelineBatching == true`（実測）のとき、
`MaterialPropertyBlock` による `CBUFFER_START(UnityPerMaterial)` 内プロパティの上書きは**無効**になる
（全ブロックがマテリアル初期値の白になった）。`BlockMaterialCache` が **色 × 透明度（% の整数）× 種別** ごとに
マテリアルを 1 個ずつ遅延生成する。**`null` はキャッシュしない**（シェーダが後から解決できた場合に再試行するため）。

### 4.3.1 CG の手の非表示（`HandVisualVisibility`・Phase 13）

**既定で CG の手を非表示**（`_hideHandVisuals = true`）。パススルーで現実の手が見えているところへ ISDK の
`HandVisual` がボーン追従メッシュを重ねるため、手が二重に見えていた。

| 項目 | 内容 |
|---|---|
| 実装 | `App/Visuals/HandVisualVisibility.cs` |
| 単独 API で足りない理由 | `HandVisual.ForceOffVisibility` が面倒を見るのは 1 つの `SkinnedMeshRenderer` だけで、どちらかは `#if ISDK_OPENXR_HAND` で `_skinnedMeshRenderer` / `_openXRSkinnedMeshRenderer` が切り替わる。シーンには両系統（`OculusHand_L/R` と `OpenXRLeftHand/RightHand`）が同居 |
| 対策 | `ForceOffVisibility = true` **+ 両方の `SkinnedMeshRenderer` を明示的に `enabled = false`**。private フィールドは `System.Reflection` で読む |
| 適用順序 | レンダラを先、`ForceOffVisibility` を後（後者のセッターが `UpdateVisibility()` を走らせるため、SDK に最後の判断をさせる） |
| 適用タイミング | `Awake` / `OnEnable` / `Start`。**毎フレームは回さない** |
| 切替 API | `SetVisualsHidden(bool)`。`AreVisualsHidden` は**設定値**を返す |
| シーン | `MrocksRoot/HandVisualVisibility`（`_hideHandVisuals: 1`） |
| テスト | `HandVisualVisibilityTests`（9 件） |

> **`wants.md` との関係:** CG の手を**描画しない**ので、「CG の手やボーンを用いてのオクルージョン」は構造的に起こり得ない。
> `RemoveHands = false` により現実の手は深度に含まれ、ブロックを隠す。**実機で SOFT 遮蔽が動くことを確認済み。**

**「現実の手を表示する仕組み」の実装上の意味:**
- `EnvironmentDepthManager.RemoveHands = false` により、現実の手が深度マップに含まれる → 現実の手がブロックを隠す。
- ISDK の手モデルは**描画しない**（`HandVisualVisibility`）。要件が禁止しているのは「CG の手やボーンでオクルージョンする」ことであり、その経路自体を持たない。
- `OVRManager` の `HandTrackingSupport` は `1`（ControllersAndHands）。**維持する**。

### 4.4 Simulator / Editor のフォールバック詳細（実測）

| 確認項目 | 期待 | 検証方法 | 結果 |
|---|---|---|---|
| `EnvironmentDepthManager.IsSupported` | macOS Simulator で `false`（W5: depth は Windows のみ） | PlayMode `OcclusionProvider_Enable_DoesNotThrow` / `script eval` | 期待どおり |
| 例外 | 0 件 | `console get --level error` | **既知の 2 件のみ**（SDK が `IsSupported == false` で出す警告。`LogAssert` で吸収） |
| ブロック描画 | 通常描画（遮蔽なし）。ピンク/黒にならない | `capture game_view` | 期待どおり（`FallbackShaderName` も `MROCKS/Unlit`） |
| `TryEnable` の戻り値 | `false` | EditMode の契約テスト（`FakeOcclusionProvider`） | 期待どおり |
| `IsRunning` | `false` のまま（**深度が届かないので待機は継続**） | `BlockRenderPlayModeTests.OcclusionProvider_KeepsOcclusionDisabled_WithoutDepth` | 期待どおり |
| `_OcclusionEnabled` | `0` のまま | `BlockRenderPlayModeTests.OcclusionEnabled_IsZero_WhenDepthUnavailable` | 期待どおり |
| `AppRoot.OcclusionEnableResult` | `false` | PlayMode / 診断プロパティ | 期待どおり |
| 遮蔽モードのトグル | 「この環境では使えません」のトースト。トグルは押した方のまま | `OcclusionModeToggleTests` | 期待どおり |

> **`DebugOverlay` は作らなかった。** 設計時は「`Occlusion: unavailable (no depth)` を DebugOverlay に出す」としていたが、
> 実装では **`Debug.LogWarning` を 1 回だけ**出すに留めた（`_logUnsupportedOnce`）。MVP で別 Overlay を作る価値が無いため。
> 代わりに `BlockRenderDiagnostics`（`[MROCKS][DIAG]`）が起動時に 1 回、レイヤ・カリングマスク・URP 設定・
> 深度の有無・遮蔽キーワード・`_OcclusionEnabled`・GPU 深度テクスチャの実測値をまとめて出す（Phase 11）。

> **Windows の Simulator を使う場合:** depth が供給されるため遮蔽の見た目も検証可能（W5）。ただし開発機は macOS なので、遮蔽の最終確認は **Quest 3 実機**が必要（`00-index.md` E1）。**実機での確認は完了済み**（§4.2.1 / H4）。

### 4.5 既知の制約（設計に織り込む）

| 制約 | 影響 | 対策 |
|---|---|---|
| Depth API の有効距離は約 0.2m 以上（W4） | 顔の近くに置いたブロックは遮蔽が不安定 | UI を 1.5m に置く。ブロックの最小距離を 0.3m にする（レイの `_placementMaxDistance` とは別に、ヒット点が 0.3m 未満ならプレビューを出さない） |
| 手の遮蔽精度は近距離で低下（W4） | 指先の遮蔽がガタつく | 仕様。SoftOcclusion（既存設定）で軽減 |
| Link でビューをリセットすると遮蔽がずれる（W4) | PC Link 検証時のみ | 既知の問題として記録。Simulator では depth が無いので影響なし |

---

## 5. 未保存警告

### 5.1 要件

`wants.md`: 「保存せずにゲームを終了・もしくはワールド編集モードを終了する場合は警告を発すること」

### 5.2 フラグ管理

`WorldSession.IsDirty`（`02-data-model.md` §4）が唯一の判定源。**bool フィールドを持たず、保存済み指紋との比較で導出する。** これにより:

- 「配置 → 削除」で元に戻った場合に警告を出さない（誤警告の削減）。
- `MarkSaved()` の呼び忘れで「保存したのに未保存扱い」になる事故が起きない（保存時に指紋を更新する 1 箇所だけ）。

`DirtyChanged` イベントで UI のインジケータを更新する。実装では **`ToolPanel` の `DirtyBadge`（`"● 未保存"`）** を表示/非表示する
（`AppRoot.UpdateDirtyBadge` → `ToolPanelView.SetDirty`）。`StatusBanner` はトースト専用で、未保存バッジは持たない。

### 5.3 警告を出す契機（すべて列挙）

| # | 契機 | 実装 | 期待動作 |
|---|---|---|---|
| W-1 | **編集モード離脱ボタン** | `ToolPanel` の「編集モードを終了」→ `AppRoot.RequestLeaveWorld()` | `IsDirty` なら `ConfirmDialog`（保存して続行 / 破棄して続行 / キャンセル）。`IsDirty` でなければ即 `StartupMenu` |
| W-2 | **アプリ終了ボタン** | `ToolPanel` の「終了」→ `AppRoot.RequestQuit()` | 同上。`保存して続行` なら保存後に `Application.Quit()` |
| W-3 | **`OnApplicationPause(true)`** | `UnsavedChangesWatcher.OnApplicationPause`（Unity コールバック）+ `IAppLifecycleSource.Paused` | **ダイアログは出さない**（ポーズ中は UI を操作できない）。代わりに **復旧用オートセーブ**を書く（5 秒スロットル） |
| W-4 | **`OnApplicationFocus(false)` / 入力フォーカス喪失（`IAppLifecycleSource.InputFocusLost`）** | `InputFocusGate`（入力停止）+ `UnsavedChangesWatcher`（オートセーブ） | ダイアログは出さない。**入力だけ止める**（Universal Menu を開いただけで「未保存です」と出るのは煩わしい）。ただし**オートセーブは書く**（§5.4） |
| W-5 | **HMD 脱着（`IAppLifecycleSource.HeadsetRemoved`）** | `UnsavedChangesWatcher` | W-3 と同じくオートセーブ（HMD を外した直後はまだ pause していないので、先に書ける） |
| W-6 | **`OnApplicationQuit`** | `UnsavedChangesWatcher` | **Quest ではほぼ呼ばれない**（`00-index.md` E10）。呼ばれた場合はオートセーブのみ（ダイアログ不可） |
| W-7 | **アプリ再開 / 起動時にオートセーブがあった** | `AppRoot.PromptRestoreAutosaveIfAny`（`StartupMenu` 進入時） | **`ConfirmReason.RestoreAutosave` の確認ダイアログ**を 1 回だけ出す。「復元する」で `TryLoadAutosave` → `WorldSession.BeginRestored`（`IsDirty = true`）→ `WorldEditing`。「復元しない」で**そのオートセーブを削除** |

**W-7 の実装（設計から追加。実装済み）:**

```
起動 → AppRoot.Start → NotifyInitialized(true) → StateChanged(StartupMenu)
  → EnterStartupMenu → PromptRestoreAutosaveIfAny()
       1. _autosavePromptShown が true なら何もしない（1 回だけ）
       2. FindLatestAutosaveWorldId(): autosave/*.autosave.json のうち最終更新が最も新しい 1 件
       3. _stateMachine.RequestRestoreAutosave(worldId)   ← StartupMenu でなければ false（フラグは立てない）
  → ConfirmRequested(RestoreAutosave) → ConfirmDialogView.Show(RestoreAutosave)
       「前回の未保存の変更が自動保存されています。復元して編集を続けますか？
        「復元しない」を選ぶと破棄されます。」
       主 = 「復元する」 / 副 = 「復元しない」 / キャンセル = キャンセル（ファイルは残る）
  → 主: ApproveRestoreAutosave → AppRoot.OnRestoreAutosaveApproved(worldId)
       TryLoadAutosave 失敗 → トースト「読み込めませんでした。破棄しました。」+ DeleteAutosave
       成功 → SetSession(new WorldSession()) → BeginRestored(restored) → DeleteAutosave
              → WorldRenderer.Render → StateMachine.EnterEditingWithRestoredWorld()
  → 副: DeclineRestoreAutosave → AppRoot.OnRestoreAutosaveDeclined(worldId) → DeleteAutosave
```

- **自動では復元しない。** ユーザーの明示操作にする（`wants.md` の「警告を発する」を、OS 中断という
  ダイアログを出せない局面で**次回起動時の確認**として満たす）。
- **複数件あれば最新 1 件だけ提示する。** ワールドは 1 つしか開けないので候補を並べても選びようがない。
- **`_autosavePromptShown` は「尋ねた」時点で立てる。** 編集モードから戻るたびに聞き直すと、
  「復元しない」を選んだ直後にまた同じ問いが出る。起動時の 1 回に限る。
- **旧 `TryNotifyAutosave` は残っているが呼び出し 0 件**（死んだ API）。トーストだけ出す実装で、
  「復元する」手段が無かったため確認ダイアログ方式に置き換えた。**課題:** 削除するか、`AppRoot` から呼ぶ。

**破棄時のオートセーブ削除（設計から追加。実装済み。レビュー FIX-D）:**

```
「保存せずに終了 / 離脱」を確定
  → AppStateMachine.ResolveConfirm(discard: true)
       Pending = ToPending(reason) → CloseConfirm() → DiscardApproved?.Invoke() → ExecutePending()
  → AppRoot.OnDiscardApproved
       1. worldId = _session?.World?.Id     ← この時点では _session は【まだ旧ワールド】
       2. _session?.DiscardChanges()
       3. AutosaveCleanup.TryDeleteForWorld(worldId, _repository, out error)   ← 1 件だけ削除
       4. WorldRenderer.Render / UpdateDirtyBadge
```

- **消さないと:** 「編集 → オートセーブ → 保存せずに終了 → 起動メニュー」の後で
  `PromptRestoreAutosaveIfAny` が**いま破棄した変更**を「復元しますか？」と提示する。ユーザーは捨てたつもりなのに戻ってくる。
- **消すのは 1 件だけ。** ディレクトリごと消したり「最新の 1 件」を推測で消したりすると、別の作業中の内容が黙って失われる。
- **`AppRoot` から `AutosaveCleanup`（純ロジック）へ出した理由:** `AppRoot` は `MonoBehaviour` で EditMode では `Awake` が走らない。
  本番とテストが**同じ実装**を通すために切り出す（B-1 の教訓）。
- **順序依存（重要）:** `DiscardApproved` の発火時点では `_session` はまだ旧ワールド。
  `AppStateMachine.ResolveConfirm` は `DiscardApproved?.Invoke()` → `ExecutePending()` の順なので安全だが、
  **購読者を増やすときは順序に注意**。テストは `AppRoot` 経由の実シーンで固定済み（PlayMode `DiscardAutosaveFlowTests`）。

### 5.4 Quest のホームボタン離脱の扱い（重要）

Quest の Universal Menu は **Input Focus Lost のみ**で、アプリは pause しない（W10）。つまり:

```
ユーザーがホームボタン（≡）を押す
  → 入力フォーカス喪失（`OVRManager.InputFocusLost` → `IAppLifecycleSource.InputFocusLost`）
  → アプリは動作継続（pause しない）
  → ユーザーが「終了」を選ぶとアプリは即座に kill される（コールバック無し）
```

**設計上の帰結:**
- ホームボタン押下の時点で**未保存の変更は失われる可能性がある**。
- 対策として、**`InputFocusLost` でも復旧用オートセーブを書く**（W-4 の「入力だけ止める」に加えて）。
  - コスト: ブロック 20000 個で数百 KB の書き込み。InputFocusLost は頻繁ではないので許容。
  - スロットル: 前回のオートセーブから **5 秒以内なら書かない**（連打対策）。
- W-3/W-5 も同じオートセーブ経路を使う。
- ダイアログによる警告は **W-1 / W-2（アプリ内の明示操作）でのみ**保証する。これは「OS からの強制終了には UI で介入できない」という物理的制約であり、要件の「警告を発する」を **「明示操作時はダイアログ + 暗黙の終了時は復旧ファイル」** の二段構えで満たす設計判断である。**この解釈は `00-index.md` Q7 として要確認に上げる。**

### 5.5 `UnsavedChangesWatcher`（実装後）

`UnsavedChangesWatcher` は `IAppLifecycleSource` の `Paused` / `HeadsetRemoved` / `InputFocusLost` を購読する
（`OVRManager` を直接触らない。`MROCKS.App` の参照制約）。加えて Unity の `OnApplicationPause` / `OnApplicationQuit` も自前で受ける。

```csharp
[DefaultExecutionOrder(100)]
public sealed class UnsavedChangesWatcher : MonoBehaviour
{
    [SerializeField, Oculus.Interaction.Interface(typeof(IAppLifecycleSource))]
    private Object _lifecycleSource;
    [SerializeField] private float _autosaveThrottleSeconds = AutosaveThrottle.DefaultIntervalSeconds;  // 5
    [SerializeField] private bool _logAutosave = true;

    public WorldSession Session { get; set; }        // AppRoot が差し替える
    public WorldRepository Repository { get; set; }
    public AutosaveThrottle Throttle { get; }
    public string LastReason { get; }
    public int WrittenCount { get; }
    public int ThrottledCount { get; }

    public void SetSession(WorldSession session, WorldRepository repository);  // スロットルもリセット
    public bool TryAutosave(string reason);
}
```

**スロットル判定は `AutosaveThrottle`（純ロジック）に切り出してある:**

```csharp
public sealed class AutosaveThrottle
{
    public const float DefaultIntervalSeconds = 5f;
    public bool ShouldWrite(bool isDirty, float nowSeconds);   // !isDirty なら常に false（I12）
    public void MarkWritten(float nowSeconds);
    public void Reset();
}
```

`UnsavedChangesWatcher` は `MonoBehaviour` なので EditMode で `OnApplicationPause` を発火できない。
判定だけを純ロジックに出し、**I11（未保存なら書く）/ I12（未保存でないなら書かない）を EditMode で固定**する。

**契機（すべて）:**

| 契機 | 経路 | 実装 |
|---|---|---|
| W-3 `OnApplicationPause(true)` | Unity コールバック | `OnApplicationPause` |
| W-3' `Paused`（`IAppLifecycleSource`） | `QuestAppLifecycleSource.OnApplicationPause` | `OnPaused`（Unity コールバックと**二重に来る**が、スロットルで 1 回に落ちる） |
| W-5 `HeadsetRemoved` | `OVRManager.HMDUnmounted` | `OnHeadsetRemoved` |
| W-4 `InputFocusLost` | `OVRManager.InputFocusLost`（Universal Menu。pause しない） | `OnInputFocusLost` |
| W-6 `OnApplicationQuit` | Unity コールバック | `OnApplicationQuit`（書いた後に購読解除） |

> **二重発火について:** `OnApplicationPause` と `IAppLifecycleSource.Paused` は同じ事象で両方来る。
> `AutosaveThrottle`（5 秒）が 2 回目を弾くので、ファイル書き込みは 1 回で済む（`ThrottledCount` に記録される）。

### 5.6 警告ダイアログの文言（`ConfirmDialogView` の実装値）

| 契機（`ConfirmReason`） | メッセージ | 主ボタン | 副ボタン | キャンセル |
|---|---|---|---|---|
| `LeaveWorldEditing` | 「保存していない変更があります。\n保存しますか？」 | `保存して終了` | `保存せずに終了` | あり |
| `QuitApplication` | 「保存していない変更があります。\n保存してから終了しますか？」 | `保存して終了` | `保存せずに終了` | あり |
| `ResetOrigin` | 「原点を現在位置に設定し直します。\nブロックは最大 0.25m 移動します。よろしいですか？」 | `実行` | **なし（2 択）** | あり |
| `RestoreAutosave` | 「前回の未保存の変更が自動保存されています。\n復元して編集を続けますか？\n「復元しない」を選ぶと破棄されます。」 | `復元する` | `復元しない` | あり |

**文言はすべて `ConfirmDialogView` に集約する。** 呼び出し側（`AppRoot`）は理由だけを渡す。
`PrimaryLabelFor` / `SecondaryLabelFor` / `MessageFor` / `HasSecondaryButton` は**すべて網羅 switch 式**で、
既定ラベルを書かない（理由を増やすと CS8509 でコンパイルが止まる。`01` §2.2.1 / §3.7）。

> **副ボタンの有無:** `ResetOrigin` だけが副ボタンを出さない（`HasSecondaryButton(ResetOrigin) == false`）。
> `RestoreAutosave` は「復元する / 復元しない」の 2 択だが、**両方とも意思表示**なので副ボタンを出す
> （`Cancel` は「何もしない = ファイルを残す」で、`復元しない` とは別物）。

### 5.7 未保存警告の不変条件（実装で追加）

| ID | 不変条件 |
|---|---|
| W7-1 | `IsDirty == true` のとき `TryAutosave` は（スロットル内でなければ）ファイルを書く |
| W7-2 | `IsDirty == false` のとき `TryAutosave` は**何も書かない**（I12） |
| W7-3 | 5 秒以内の連続要求は 1 回に落ちる（`ThrottledCount` が増える） |
| W7-4 | 「破棄して終了」で**そのワールドのオートセーブだけ**が消える。他のワールドは残る |
| W7-5 | 「復元しない」でそのオートセーブが消える。「キャンセル」では消えない |
| W7-6 | `BeginRestored` した直後は `IsDirty == true`（ブロック 0 個なら false） |
| W7-7 | 起動時の復元確認はセッション中 1 回だけ（`_autosavePromptShown`） |

---

## 6. Web 調査の詳細メモ（設計判断の根拠）

`00-index.md` §3 の出典に対応する、設計に効いた具体的な内容。

### 6.1 `EnvironmentDepthManager`（W1, W2）

- `IsSupported` は **static**。インスタンス不要で環境判定できる → `IOcclusionProvider.IsSupported` の実装にそのまま使える。
- `enabled = true` だけでは遮蔽は効かない。**`OcclusionShadersMode` を設定する必要がある**。設定すると「深度テクスチャ受信後にグローバルシェーダーキーワードを有効化する」。
- キーワードは `HARD_OCCLUSION` / `SOFT_OCCLUSION`。マテリアル側のシェーダがこのキーワードに対応している必要がある。**MROCKS は自前の `MROCKS/BlockOccluded` / `MROCKS/BlockOutline` が `multi_compile` で両方のバリアントを持つ**（SDK の `EnvironmentDepth/OcclusionLit` は使わない。§4.3）。
- Depth API の前提: Vulkan / Multiview / Passthrough / Scene Support = Required。**本プロジェクトはすべて満たしている**（`00-index.md` §4 の実測表）。
- 実装ファイルで確認: `OcclusionShadersMode` の enum 値は `None=0, HardOcclusion=1, SoftOcclusion=2`（`EnvironmentDepthOcclusionShadersMode.cs` L26–31）。**シーンの `_occlusionShadersMode: 2` は SoftOcclusion。**

### 6.2 手の除去は「やってはいけない機能」（W3）

公式ドキュメントの記述:

> "The depth sensor captures hands at lower resolution than tracked hand meshes. Setting `EnvironmentDepthManager.RemoveHands = true` removes hands from the depth map, allowing the application to render tracked OVRHand meshes instead. This produces sharper occlusion boundaries at fingertips and between fingers."

→ **`wants.md` が明示的に禁止している「CG の手・ボーンによるオクルージョン」そのもの。** `RemoveHands = false` を設計の不変条件にする（`04-implementation-plan.md` のテスト T0-4）。

### 6.3 Simulator の depth 対応（W5）

> "Synthetic environments ... Environment Depth data: Distance data. **Windows only**, on the Meta Quest 3, Meta Quest 3S, and Meta VR Glasses profiles."

→ macOS では depth が無い。**「depth が無くても壊れない」を必須要件にする**（`01-architecture.md` §5.5）。

> "Meta XR Simulator versions that are older than v69 do not work with Environment Depth."（W4）

→ 本プロジェクトの SDK は 209 なので該当しない。

### 6.4 ISDK の Ray と Selector（W7, W8）

> "A `RayInteractor` defines the origin and direction of raycasts for a ray interaction, as well as a max distance for the interaction. **It does not provide a selection mechanism and hence it must be paired with a Selector.**"

→ **`ISelector` を独立して参照できる**という設計の根拠。`RayInteractor` の `Select` 状態に依存せず、`ControllerSelector` / `IndexPinchSelector` を直接購読してよい。

> "For hands, we recommend using the `HandPointerPose` component for specifying the origin and direction of the `RayInteractor`. ... the pointer pose origin lies close to the wrist root and is not the same as the visual position."

→ ハンドレイの原点は「手首付近」。プレビューが手の位置とずれて見えるのは仕様。UX 上気になる場合は `HandPointerPose` の子にオフセット Transform を挟む（実装時の調整項目）。

`IInteractorView.State` の直接ポーリングは非推奨で、`WhenStateChanged` を使う（W7）。→ `IsdkBlockRaySource` は `ISelector` のイベントと `RayInteractor` のプロパティ読み取りだけに留め、`State` を毎フレーム読まない。

### 6.5 UI Canvas 統合（W9）

> "One `PointableCanvasModule` must exist in the scene. It handles all the event propagation required for all `PointableCanvas`es in the scene. On the `EventSystem` object, `PointableCanvasModule` should either be the highest-pri (first) module, or have exclusive mode enabled, otherwise you may run into input conflict."

→ 本プロジェクトは `Pointable Canvas Module` が 1 つだけ存在し、**`_exclusiveMode: 1` が設定済み**（実測 `SampleScene.unity` L2353 / L2373）。他モジュールとの競合は無い。**追加の `PointableCanvasModule` を置かないこと。**

> "Each canvas must have a `PointableCanvas` and `GraphicRaycaster`."

→ `EmptyUIBackplateWithCanvas` に含まれている（実測）。追加パネルもこのプレハブを複製して作る。

### 6.6 ライフサイクル（W10）

| 出来事 | 発火するイベント |
|---|---|
| Universal Menu を開く | `InputFocusLost` **のみ**（pause しない） |
| Universal Menu で「再開」 | `InputFocusAcquired` |
| HMD を外す | `HMDUnmounted` → （Auto Sleep 後）`InputFocusLost` → `OnApplicationPause(true)` |
| 電源ボタンで画面オフ | `OnApplicationPause(true)` → `InputFocusLost` |
| アプリ内で `Application.Quit()` | `OnApplicationQuit`（Quest では信頼できない） |

→ §5.3 の表はこの表に基づく。**ホームボタン離脱（Universal Menu）で pause しない**ことが、オートセーブを `InputFocusLost` にも付ける理由。

### 6.7 `AROcclusionFeature` と `EnvironmentDepthManager` の関係（W11, W12）

`DepthProviderOpenXR` のコード（`Library/PackageCache/com.meta.xr.sdk.core@614f80947fc6/Scripts/EnvironmentDepth/DepthProviderOpenXR.cs`）を読んで確定:

```csharp
_occlusionSubsystem = loader.GetLoadedSubsystem<XROcclusionSubsystem>() as MetaOpenXROcclusionSubsystem;
if (_occlusionSubsystem == null) {
    var occlusionFeature = OpenXRSettings.Instance?.GetFeature<AROcclusionFeature>();
    if (occlusionFeature == null || !occlusionFeature.enabled)
        Debug.LogError("Please enable 'Meta Quest: Occlusion' feature ...");
    else
        Debug.LogError("Failed to load the occlusion subsystem.");
}
...
bool IDepthProvider.IsSupported => _occlusionSubsystem != null && _displaySubsystem != null;
```

→ **`AROcclusionFeature` が無効だと `IsSupported == false` になる。** 「2 つから選ぶ」のではなく「`AROcclusionFeature` が下、`EnvironmentDepthManager` が上」という依存関係。**`AROcclusionFeature` を無効化してはいけない。**

（`findings.md` は Android 側が `0` としていたが、実ファイルは `1`。`00-index.md` §4 の表を参照。）

### 6.8 visionOS の将来像（W13, W14）

- ARKit は**深度マップを公開しない**（プライバシー）。遮蔽は `SceneReconstructionProvider` のメッシュ + RealityKit の `OcclusionMaterial`。
- Unity からは PolySpatial 経由で `AR/Basic Occlusion` シェーダを使う（W13 の Qiita 記事 + Unity サポート記事）。
- 手の遮蔽は OS 機能（`upperLimbVisibility`）で既定有効（WWDC23 "Meet ARKit for spatial computing"）。
- **`SceneReconstructionProvider.isSupported` はシミュレータで false**（W14）。実機必須。
- 細い物体は再構成メッシュに乗らず遮蔽されない（W14）。Quest の Depth API より遮蔽品質は低い領域がある。

→ `IOcclusionProvider` の 2 実装目として設計可能。`MROCKS.App` / `MROCKS.Core` は無変更（`01-architecture.md` §5.6）。

---

## 7. 入力・UI・遮蔽の不変条件（テストで固定する）

| ID | 不変条件 |
|---|---|
| I1 | `IBlockRaySource.ConsumeTrigger()` を同じフレームで 2 回呼ぶと、2 回目は `false` |
| I2 | `IsOverUI == true` のフレームではブロックが追加されない |
| I3 | `BlockRayRouter.ActivePrimary` は `IsAvailable == true` の source のみ |
| I4 | `ActivePrimary == null` でトリガーが来ても例外を投げない |
| I5 | 配置先セルが既存ブロックと完全一致する場合、`WorldSession.TryAddBlock` は `false` を返し `Blocks` が増えない |
| I6 | `InputFocusGate` が無効化した後、`ConsumeTrigger()` は `false` を返し続ける |
| I7 | `IOcclusionProvider.TryEnable` は `IsSupported == false` で例外を投げず `false` を返す |
| I8 | `IOcclusionProvider.IsRunning` は同じ値で `RunningChanged` を 2 回発火しない |
| I9 | `EnvironmentDepthManager._removeHands` が `false` であること（シーンのシリアライズ値） |
| I10 | `SampleScene` に `AROcclusionManager` コンポーネントが存在しないこと |
| I11 | `OnApplicationPause(true)` で `IsDirty == true` ならオートセーブファイルが生成される |
| I12 | `IsDirty == false` のとき `OnApplicationPause(true)` でオートセーブを書かない |
| I13 | `Confirming` 中の `RequestQuit` は無視される（二重ダイアログ防止） |
| **I14** | `TryConsumePlacementTrigger` は UI 上で押されたトリガーを**消費して `false`** を返す（遅延配置しない） |
| **I15** | `BlockRaySelector` は**直近 0.3 秒で動いた** source を選ぶ。トリガーは選択に使わない（消費しない） |
| **I16** | `PlacementGate.ShouldEnablePlacement` は `WorldEditing` かつ `!isConfirming` かつ `isGateOpen` のときだけ true |
| **I17** | `FacingNormal` は「レイと法線の内積が正なら反転」「ゼロ法線は `Vector3.up`」 |
| **I18** | 配置モードで既存ブロックの上面に当たると **1 セル上**（`delta (0,1,0)`）、側面なら隣セル |
| **I19** | 削除モードでブロックに当たらなければ**何もしない**（床・壁を指しても削除しない） |
| **I20** | 配置プレビューは `Place` モードでのみ表示する（`Delete` モードでは出さない） |
| **I21** | `PanelView` は `Awake` と公開 API のどちらから呼ばれても UI を 1 回しか構築しない（冪等） |
| **I22** | `Canvas.worldCamera` は「無効なときだけ」有効なカメラへ差し替える（毎フレーム無条件代入しない） |
| **I23** | 遮蔽モードのトグルは `SetOcclusionMode` で `SetIsOnWithoutNotify` して反映する（`OcclusionModeChanged` を再発火させない） |
| **I24** | `AppRoot.SetOcclusionMode` は**成否に関わらず要求値を保持する**（Simulator で `false` でもトグルを戻さない） |
| **I25** | `_OcclusionEnabled` は「深度受信済み」のラッチ。`EnvironmentDepthOcclusionProvider` だけが書き、深度未受信の間は 0 |
| **I26** | `ScenePermissionGate` は `Unknown` のときだけ要求する（**二重要求しない**）。`Poll` は常に `Granted` を優先する（`Denied` から復帰できる） |
| **I27** | `DepthWaitScheduler` はタイムアウトしても待機を終えない。`Mode` は要求値のまま |
| **I28** | 削除モードでは**レイ先端の赤球（直径 2cm）と削除対象の赤い輪郭（1.05 倍）**が出る。`Place` モードでは必ず消える |
| **I29** | `HandVisualVisibility` は既定で CG の手を非表示にする（`ForceOffVisibility` + 両系統の `SkinnedMeshRenderer.enabled = false`） |

---

## 8. インタラクション / UI / オクルージョンの課題（未解決）

### 8.1 実装上の未解決

| # | 課題 | 現状 / 影響 |
|---|---|---|
| ~~IU1~~ | ~~削除モードに「何が消えるか」の視覚フィードバックが無い~~ | **解決済み（2026-11-30）**: `DeleteHighlightPlanner` / `DeleteHighlightVisual` が**レイ先端の赤球（直径 2cm / α 0.85）**と**削除対象の赤い加算輪郭（1.05 倍）**を出す。`DeleteHighlightTests`（18 件）が固定。詳細は §1.6.1.1 |
| IU2 | **`OnConfirmCancel` の経路が `Applier` 経由であることをソース走査でしか保証していない** | `ConfirmDecisionCentralizationTests.Runtime_OnlyTheApplierCallsTheStateMachineConfirmMethods` が `Runtime/` の `.cs` を読んで `.Method(` を探す。型では表現できない |
| IU3 | **`BlockPlacementController.Update` の実経路が PlayMode で薄い** | `PlacementPlayModeTests` はフェイクの `IBlockRaySource` を注入する。**`RayInteractor` → `ISelector` → `IsdkBlockRaySource` の実配線は PlayMode で通っていない**（レビュー N-5 / 残 Non-blocking 7）。**実機での手動確認は完了している** |
| IU4 | **`PokeInteractor` の選択中にレイで配置するケースが未検証** | `AnyPokeSelecting` を監視する実装を入れていない（§3.7）。`IsOverUI` で大半は防げるが、パネル外で Poke 中は穴 |
| IU5 | **`AppRoot.TryNotifyAutosave` が呼び出し 0 件の死んだ API** | 確認ダイアログ方式（W-7）に置き換えた残骸。削除するか `AppRoot` から呼ぶか決める |
| IU6 | **`WorldSurface`（床・壁などの非ブロック面）の水平法線経路にテストが無い** | `BlockPlacementTests.Resolve_SurfaceHit_StaysOnSameCell` は `Surface(point)`（法線 `Vector3.up`）だけ。壁面（法線が水平）の回帰はノーガード（レビュー Non-blocking 6） |
| IU7 | **`LoadResult.Message` のスキップ件数を UI に出していない** | `WorldRenderer.SkippedIndices` にも残るが `StatusBanner` へ流していない（`02` DM4） |
| IU8 | **`Unity.TextMeshPro` の asmdef 参照が未使用** | レガシー `Text` に切り替えたので参照は不要。将来 TMP へ移す前提で残している |
| IU9 | **`_autosavePromptShown` が「尋ねた」時点で立つため、キャンセルすると次の起動まで聞かれない** | 「キャンセル = ファイルは残る」なので実害は小さいが、ユーザーが復元の機会を失う可能性。**意図的な仕様**として明記 |
| IU10 | **`com.oculus.vrshell` が「MR ホームワールドでない」としてシェル側の深度レイヤを pause する** | `findings.md` §26 の「原因 2」。**アプリ側のプロバイダは止まらず `IsDepthAvailable` は true のままなので遮蔽は動く**。シェル側レイヤの扱いは未調査 |

### 8.2 実機確認が必要（Simulator では判定できない）

`01-architecture.md` §10 の表（H1〜H8）を参照。要点:

- **H1 日本語フォント**（Quest(Android) で CJK が解決できる保証なし。豆腐の可能性）→ **実機で日本語表示を確認済み**
- ~~**H2 グリッド 1px 線**（`MeshTopology.Lines`）の視認性~~ → **板ポリゴン化で対処済み**
- **H3 半透明ブロックの描画順**（`MROCKS/BlockOccluded` は透明パスで描く）→ **実機で SOFT 遮蔽つきの描画を確認済み**
- ~~**H4 遮蔽そのもの**~~ → **実機で確認済み**（`USE_SCENE` 許可後に深度が届き SOFT 遮蔽が動作）
- **H5 `Canvas.worldCamera` の `LateUpdate` 補正**が実機で安定するか
- **H6 フォーカス往復時に配置が復活しないか**
- **H7 Depth API の近距離精度**と `_minimumPlacementDistance = 0.3m` の妥当性
- ~~**H8 削除モードの誤削除**~~ → **ハイライト実装でリスク低減**（IU1 解決済み）

> **`wants.md` との関係:** 「ハンドオクルージョンは現実の手を表示する仕組み」「CG の手・ボーンでのオクルージョンは禁止」は
> `EnvironmentDepthManager.RemoveHands = false`（`Awake` で強制 + `TryEnable` 直前で再代入 + シーン値 0）と
> **`HandVisualVisibility` による CG の手の非表示**で満たしている。**実機で SOFT 遮蔽が動作することを確認済み**（H4）。
> **矛盾する記述は無い。**
