# 03 — 入力抽象 / UI / オクルージョン / 未保存警告 / Web 調査詳細

> **本書の状態:** Phase 8（設計書同期）で実装に合わせて更新済み。**Phase 10〜15（2026-11-30）の変更を反映済み。**
> **2026-12-01 追加（Phase 17 設計）:** §1.6.4（床面の供給と配信）/ §1.6.5（グリッドのポリゴンクリップ）/
> §1.6.6（配置可否の判定）/ §1.6.7（アプリ全体の流れ）/ §3.8（パネルの重なり回避）/ §7 の I30〜I45 / §8 の IU11〜IU16。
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
  床平面 y = frame.Origin.y との交点があれば → FloorPlane    ← ★Phase 23: Origin.y は床の高さ
  それも無ければ None（旧 Air は廃止）
```

> **★Phase 23（`findings.md` §30）: 「床平面」の高さは `frame.Origin.y` であり、`0` ではない。**
> `BlockPlacementPlanner.Resolve` は**既に `frame.Origin.y` を使っている**（`BlockPlacementPlanner.cs` L358:
> `TryIntersectHorizontalPlane(ray, frame.Origin.y, out floorPoint)`）。**コードを変える必要は無い。**
> `Origin.y` の中身が「検出した床の高さ」になれば、**レイと床の交点も現実の床の高さになる**（自動で直る）。
> **もし `0f` をハードコードしていたら、床が 18cm 下がった部屋で「レイが床と交わらず `None` になる」**
> （`PlacementTargetKind.None` = プレビューが出ない）不具合になっていた。**現状のコードは正しい。**


> **2026-12-01 変更: `Air` は廃止し、その後に「配置可否の判定」を挟む。** 上の表は**「レイからセルを決める」まで**の話であり、
> **「そのセルに置けるか」は別の純ロジック（`PlacementReachability`）が決める**（§1.6.4〜§1.6.7）。
> 変更点だけ先に示す:
>
> | 変更 | 内容 |
> |---|---|
> | `PlacementTargetKind.Air` | **廃止**（`PlacementTargetKind.Air = 3` は残すが**生成しない**。「床にも当たらない」は `None` になる） |
> | `PlacementTargetKind.NotPlaceable` | **新規**（`= 6`）。セルは決まったが置けない（床の外・接していない）。**種類を残すことで UI が理由を出せる** |
> | `PlacementTarget.Kind` の `None` | 「レイが使えない / 削除対象が無い / 何にも当たらない」だけになる |
> | `BlockPlacementPlanner.Resolve` | 引数に `FloorRegion floor` と `blocks` を足し、セル確定後に `PlacementReachability` を呼ぶ |
> | `BlockPlacementController` | `PlacementTargetKind.Air` の分岐を削除。`NotPlaceable` はプレビューを出さず、トーストを出す |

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

### 1.6.4 床面の供給と配信（`FloorSurfaceService`）— 2026-12-01 追加

**要求:** 「表示するグリッドを、検知した床面に合わせる」「ブロックを置ける場所を、検知した床面と配置したブロックに接する場所に限定する」

**型の分担:**

| 層 | 型 | 責務 | 実体 |
|---|---|---|---|
| `Platform.Abstractions` | `IFloorSurfaceProvider` / `FloorSurfaceSnapshot` / `FloorSurfaceStatus` | 床を供給する契約（`01` §5.8.2） | interface のみ |
| `Platform.Quest` | `MrukFloorSurfaceProvider` / `MrukFloorGeometryMapper` / `MrukFloorSelectionPlanner` | MRUK から床を読む（`01` §5.8.3） | MRUK 依存はここだけ |
| `App/World` | **`FloorSurfaceService`**（新規・`MonoBehaviour`） | provider を保持し、**フォールバックのトースト理由**を決め、グリッドと配置可否へ配信する | 薄い層 |
| `Core/Grid` | `FloorRegion` / `PlacementReachability` | 幾何と判定（`02` §2.4） | 純ロジック |

```csharp
namespace Mrocks.App.World
{
    /// <summary>
    /// 床の供給元を保持し、グリッドと配置可否へ配信する。設計 03 §1.6.4。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>フォールバックの「知らせ」を 1 回だけ出す責任を持つ。</b>
    /// 検出成功 → フォールバック → 検出成功 と何度も切り替わるとトーストが連発するので、
    /// <see cref="FloorSurfaceStatus"/> が<b>変わったときだけ</b>知らせる（<see cref="NotifyOnStatusChanged"/>）。
    /// </para>
    /// <para>
    /// <b>provider が未設定でも動く。</b>その場合は <see cref="FloorRegion.Fallback"/> を作って
    /// 「この環境では床検出が使えません」を知らせる（<c>LogWarning</c> 1 回）。
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(ExecutionOrder)]
    public sealed class FloorSurfaceService : MonoBehaviour
    {
        /// <summary>設計 01 §8 の実行順（-420）。AppRoot(-450) の後・ルーター(-400) の前。</summary>
        public const int ExecutionOrder = -420;

        /// <summary>足下フォールバックの元にする Transform。未設定なら CenterEyeAnchor を名前で探す。</summary>
        [SerializeField] private Transform _feetReference;
        [SerializeField, Tooltip("状態が変わったときだけ知らせる")]
        private bool _notifyOnStatusChanged = true;

        /// <summary>配置可否の判定が参照する現在の床（必ず非 null・必ず IsValid）。</summary>
        public FloorRegion Floor { get; }

        /// <summary>現在の状態（トーストの文言に使う）。</summary>
        public FloorSurfaceStatus Status { get; }

        /// <summary>状態の理由（診断ログ用）。</summary>
        public string Reason { get; }

        /// <summary>届いたスナップショットの数（テスト・診断用）。</summary>
        public int ReceivedCount { get; }

        /// <summary>トーストを出した回数（テスト用）。</summary>
        public int NotifiedCount { get; }

        /// <summary>provider を差し込む（テスト・実行時）。</summary>
        public void SetProvider(IFloorSurfaceProvider provider, Transform feetReference);

        /// <summary>今すぐ取り直して配信する（起動時・原点再設定の直後）。</summary>
        public void RefreshNow();

        /// <summary>床が変わったときに発火する（グリッドと配置がこれを購読する）。</summary>
        public event System.Action<FloorRegion> FloorChanged;

        /// <summary>トーストで知らせるための文言。空文字なら何も出さない。</summary>
        public event System.Action<string> NotifyRequested;
    }
}
```

**状態遷移とトースト文言（`FloorStatusLabel`（新規・`App/UI`）に集約）:**

| 状態 | 文言（日本語） | 出す条件 |
|---|---|---|
| `Detected` | （出さない） | — |
| `Fallback` | `「床が未検出です。足下（±10m）に配置できます。」` | **初回だけ**（`_autosavePromptShown` と同じ「1 回だけ」の流儀） |
| `Unavailable` | `「この環境では床の検出が使えません。足下（±10m）に配置できます。」` | **初回だけ**（`Fallback` と同じトースト経路。文言だけ違う） |
| `Detected` へ復帰 | `「床を検出しました。」` | 状態が `Fallback` / `Unavailable` から `Detected` に変わったときだけ |

- **`wants.md` との整合:** 要件は「検出した床面に合わせる」であり、未検出時の扱いは書かれていない。
  ユーザー決定 2026-11-30「足下平面にフォールバックし、トーストで知らせる。**配置を禁止しない**」に従う。
- **`Fallback` の正方形は `GridSpec.DisplayHalfStepsX/Z`（±10m）と一致させる。** グリッドがクリップされずに全幅で出るので、
  「見えているグリッド＝置ける範囲」が保たれる（§1.6.5）。
- **`RefreshNow` を呼ぶ契機:** ① `AppRoot.Start`（起動時）② 原点再設定の承認直後（足下が変わる）③ `provider.Changed`（MRUK の `SceneLoadedEvent` / `RoomUpdatedEvent`）。
  **毎フレームは呼ばない**（§`01` §5.8.3 の「MRUK の配列を毎フレーム変換しない」）。
- **`Floor` は「無効な床」を返さない。** provider が無効な `FloorRegion` を返したら、`FloorSurfaceService` が
  `FloorRegion.Fallback(feet)` に差し替えて `Status = Fallback` として配信する（`IFloorSurfaceProvider.Current` の契約を強制する番人）。
- **`BlockPlacementController` との接続:** `FloorSurfaceService.FloorChanged` を購読し、`placement.Floor = floor` に代入する
  （`AppRoot` が配線する。`FloorSurfaceService` が `BlockPlacementController` を直接知らない）。
- **★Phase 23: `FloorSurfaceService` は `GridFrame.Origin.y` を書かない。** `Floor.HeightMeters` は
  **診断用の観測値**であり、ワールドの基準高さは `GridFrame.Origin.y` が持つ（§`02` §2.1.2 (g) / `DM8`）。
  床が変わっても**ワールドは上下しない**（勝手に動くと `wants.md` の「原点再設定」の意味が薄れる）。
  `AppRoot.OnFloorChanged` も `_worldRenderer.SetFloor(floor)` を呼ぶだけで、`Frame` を触らない。
  → **不変条件 `I46`（§7）で固定する。**


### 1.6.5 グリッドのポリゴンクリップ（`GridLineClipper`）— 2026-12-01 追加

**要求:** 「表示するグリッドを、検知した床面に合わせる」。ユーザー決定 2026-11-30「**床ポリゴンの内側にクリップ**する（矩形 ±10m のまま床の位置・向きだけ合わせる、は不可）」。

#### 1.6.5.1 現状と、変える点・変えない点

| 項目 | 現状 | 変更 |
|---|---|---|
| 線分の生成 | `GridLineSpec.BuildMajorSegments()` / `BuildMinorSegments()` が**フレームローカルで固定矩形 ±10m** を返す | **残す**（フォールバック時はこのまま使う）。**ポリゴンでクリップした版を別メソッドとして足す** |
| 線の刻み | 0.25m（`GridSpec.DisplayLineStepMeters`） | **変えない** |
| 主線 / 補助線の区別 | 主線 = 0.5m の倍数（α 0.55 / 幅 6mm）/ 補助線 = それ以外（α 0.12 / 幅 2.5mm） | **変えない** |
| 床からの浮かせ | `DisplayLineLiftMeters = 1mm`（`GridMeshBuilder.CreateRibbon` の既定引数） | **変えない** |
| 原点・yaw の表現 | **Transform**（`GridLineRenderer.Rebuild` が `transform.position` / `rotation` を書く） | **変えない**（既存の設計意図。`findings.md` §27.2） |
| メッシュの再生成 | `Rebuild(frame)` が `_majorMesh == null` のときだけ作る（= 1 度だけ） | **「ポリゴンの指紋が変わったときだけ作り直す」に変える**（§1.6.5.3） |

> **「原点・yaw は Transform で表現する」を壊さない理由:** クリップした線分も**フレームローカル座標**で持つ。
> ワールドのポリゴンをフレームローカルへ落とすのは**クリップの入力を作るとき**だけで、出力はローカル。
> したがって原点再設定（`Rebuild(frame)` で Transform が動く）でもメッシュを作り直す必要は**原点移動だけなら無い**。
> 作り直すのは**床の形が変わったとき**だけ。

#### 1.6.5.2 純関数（`App/World/GridLineClipper.cs`・新規）

```csharp
namespace Mrocks.App.World
{
    /// <summary>
    /// 矩形のグリッド線を床ポリゴンでクリップする（純関数）。設計 03 §1.6.5。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>入出力はどちらもフレームローカル座標。</b>呼び出し側（<see cref="GridLineRenderer"/>）が
    /// <see cref="Mrocks.Core.Grid.GridFrame.WorldToLocal"/> で床ポリゴンをローカルへ落としてから渡し、
    /// 出力をそのままメッシュにする。原点・yaw は Transform が表現する（既存の前提を壊さない）。
    /// </para>
    /// <para>
    /// <b>線は「軸に平行な直線」ではなく「矩形の走査線」として扱う。</b>
    /// X 方向の線は <c>z = k * 0.25</c> の水平線、Z 方向の線は <c>x = k * 0.25</c> の垂直線。
    /// ポリゴンの辺は任意方向なので、<b>線分とポリゴン辺の交差</b>で切る。
    /// </para>
    /// </remarks>
    public static class GridLineClipper
    {
        /// <summary>
        /// 矩形の走査線をポリゴンでクリップする。
        /// </summary>
        /// <param name="polygonLocalXZ">
        /// クリップに使うポリゴン（<b>フレームローカルの XZ</b>）。3 点未満なら何もクリップしない（矩形のまま）。
        /// </param>
        /// <param name="halfSizeX">矩形の X 半径（m）。<see cref="GridLineSpec.HalfSizeMetersX"/>。</param>
        /// <param name="halfSizeZ">矩形の Z 半径（m）。<see cref="GridLineSpec.HalfSizeMetersZ"/>。</param>
        /// <param name="stepMeters">線の刻み（m）。<see cref="GridSpec.DisplayLineStepMeters"/>。</param>
        /// <param name="majorOnly">
        /// <c>true</c> なら主線だけ、<c>false</c> なら補助線だけ、<c>null</c> なら全部。
        /// <see cref="GridLineSpec"/> と同じ意味。
        /// </param>
        /// <param name="segments">追加先。null なら新しく作る。</param>
        /// <returns>始点・終点の並び（要素数は偶数）。<b>クリップで 0 本になれば空リスト</b>。</returns>
        public static List<Vector3> BuildClippedSegments(
            IReadOnlyList<Vector2> polygonLocalXZ,
            float halfSizeX,
            float halfSizeZ,
            float stepMeters,
            bool? majorOnly,
            List<Vector3> segments = null);

        /// <summary>
        /// 1 本の走査線（軸に平行）をポリゴンで切った区間のリストを返す。
        /// </summary>
        /// <param name="axis">走査線の向き。<c>X</c> なら「X 方向に伸びる線」。</param>
        /// <param name="coordinate">走査線の固定座標（<c>axis == X</c> なら <c>z</c>）。</param>
        /// <param name="min">走査線が伸びる範囲の下限（矩形の端）。</param>
        /// <param name="max">同上限。</param>
        /// <param name="polygonLocalXZ">ポリゴン（ローカル XZ）。</param>
        /// <param name="intervals">結果（<c>[t0, t1]</c> の並び）。</param>
        public static void ClipScanLine(
            ScanAxis axis,
            float coordinate,
            float min,
            float max,
            IReadOnlyList<Vector2> polygonLocalXZ,
            List<Vector2> intervals);

        public enum ScanAxis { X = 0, Z = 1 }
    }
}
```

#### 1.6.5.3 アルゴリズム（実装者が写せる形）

```
BuildClippedSegments(polygonLocalXZ, halfX, halfZ, step, majorOnly):
  1. polygon が null / 3 点未満 → 矩形のまま（クリップしない）:
       majorOnly == true  → GridLineSpec.BuildMajorSegments() と同じ結果
       majorOnly == false → GridLineSpec.BuildMinorSegments() と同じ結果
       majorOnly == null  → GridLineSpec.BuildSegments() と同じ結果
     ※ 既存メソッドを呼んでもよい（クリップしない経路は挙動を変えない）。ただし
       主線/補助線の判定は GridLineSpec.IsMajorCoordinate を共有する（2 か所に書かない）
  2. for i = -halfStepsZ .. +halfStepsZ:              (GridSpec.DisplayHalfStepsZ)
       z = i * step
       if !Matches(z, majorOnly) continue              (GridLineSpec.IsMajorCoordinate を共有)
       intervals.Clear()
       ClipScanLine(X, z, -halfX, +halfX, polygonLocalXZ, intervals)
       foreach (t0, t1) in intervals:
         if (t1 - t0) >= MinVisibleSegmentMeters:      ← 新規定数 1e-3f（1mm）
           segments.Add(new Vector3(t0, 0, z))
           segments.Add(new Vector3(t1, 0, z))
  3. Z 方向も同様（x = i * step、y は 0、走査範囲は -halfZ..+halfZ）
  4. return segments
```

```
ClipScanLine(axis, c, min, max, polygon, intervals):
  1. t = min。intervals を空にする。
  2. ポリゴンの各辺 (a, b) について、走査線との交点のパラメータ（軸座標）を集める:
       axis == X のとき走査線は z = c。辺が z = c を跨ぐ（(a.y - c) と (b.y - c) の符号が異なる or どちらかが 0）なら
         tCross = a.x + (c - a.y) * (b.x - a.x) / (b.y - a.y)
         tCross が [min, max] に入っていれば交差リストへ
     同様に軸の端点 c がちょうど頂点に一致する場合（水平な辺）は、
       「走査線が辺と重なる」ので区間の端として両端を交差リストへ入れる（重複は後で潰す）
  3. 交差リストを昇順ソートし、重複（差 < OnBoundaryEpsilonMeters）を潰す
  4. 交差が 2 未満なら何も返さない（線がポリゴンに触れない）
  5. 交差を [t0,t1], [t2,t3], ... と 2 個ずつ組にする。
       その中点 (axis == X なら (t0+t1)/2, c) が polygon の内側かを ContainsXZ で判定し、
       内側の区間だけ intervals へ入れる（偶奇だけに頼らないのは、走査線がポリゴンの頂点を
       通るときに交差数が奇数になる場合があるため）
  6. return intervals
```

**定数（新規）:**

| 定数 | 値 | 置き場所 | 理由 |
|---|---|---|---|
| `GridLineClipper.MinVisibleSegmentMeters` | `1e-3f`（1mm） | `GridLineClipper` | 長さ 1mm 未満の線分は画面上で見えないうえ、板ポリゴンが潰れて Z ファイティングを起こす。**`DisplayLineLiftMeters`（1mm）と同じ桁**に揃える |
| `GridLineClipper.OnBoundaryEpsilonMeters` | `1e-4f`（0.1mm） | `GridLineClipper` | 交差の重複除去。`FloorRegion.OnBoundaryEpsilonMeters` と同じ値だが**別の定数として持つ**（片方の都合で他方が動かないように） |

#### 1.6.5.4 `GridLineRenderer` の変更（メッシュを作り直す条件）

```csharp
// 既存の Rebuild(GridFrame frame) を次の形に拡張する（オーバーロードを足す）
public void Rebuild(GridFrame frame);                                   // 既存: ポリゴン無し = 矩形
public void Rebuild(GridFrame frame, IReadOnlyList<Vector2> floorPolygonWorldXZ);  // 新規

// 内部状態（新規）
private int _polygonFingerprint;      // 0 = 未設定（矩形）

private void RebuildInternal(GridFrame frame, IReadOnlyList<Vector2> polygonWorldXZ)
{
    EnsureComponents();

    if (RebuildFailureForTest != null) throw RebuildFailureForTest;   // 既存の失敗注入は残す

    _frame = frame;
    transform.position = frame.Origin;
    transform.rotation = Quaternion.Euler(0f, frame.YawDegrees, 0f);

    // --- ここが変更点: ポリゴンの指紋が変わったときだけメッシュを作り直す ---
    int fingerprint = FloorPolygonFingerprint.Of(polygonWorldXZ);   // 新規ヘルパ（0 = 矩形）
    bool polygonChanged = fingerprint != _polygonFingerprint;

    if (_majorMesh == null || polygonChanged)
    {
        BuildMeshes(polygonWorldXZ);      // ローカルへ落としてクリップ → メッシュ
        _polygonFingerprint = fingerprint;
    }

    SyncMinorTransform();
    EnsureMaterials();
}
```

| 状況 | メッシュ | 理由 |
|---|---|---|
| 初回 `Rebuild` | 作る | 従来どおり |
| 原点だけ動いた（`Origin` 変更・yaw 変更） | **作らない**（Transform だけ） | 既存の設計意図を維持 |
| **床ポリゴンが変わった** | **作る** | 見た目を床に合わせる要求。指紋の比較で「変わったときだけ」 |
| `SetVisible(false→true)` | 作らない | 既存の `Renderer.enabled` 方式を維持（`GridLineRendererTests.SetVisible_DoesNotRebuildMesh`） |
| 床が未検出に戻った | 作る（`fingerprint = 0`） | 矩形へ戻す |

**指紋の計算（新規ヘルパ `FloorPolygonFingerprint`）:**

```
Of(polygonWorldXZ):
  null / 3 点未満 → 0
  それ以外 → FNV-1a(64bit) に「頂点数」+ 各点の x / z を BitConverter.SingleToInt32Bits で混ぜる
  ※ WorldSession.IsDirty の指紋方式（02 §4）と同じ考え方。float を == で比較しない
```

> **ワールド座標のまま指紋を取る理由:** フレームローカルへ落としてから指紋を取ると、
> **原点再設定で指紋が変わって無駄にメッシュを作り直す**。床は現実に固定なので、ワールド座標の指紋は原点再設定で変わらない。

**`BuildMeshes(polygonWorldXZ)` の中身（ワールド → ローカルの落とし方）:**

```
BuildMeshes(polygonWorldXZ):
  1. polygonLocalXZ = null
     if polygonWorldXZ != null:
         polygonLocalXZ = new Vector2[n]
         for i: local = frame.WorldToLocal(new Vector3(p.x, frame.Origin.y, p.y))
                polygonLocalXZ[i] = new Vector2(local.x, local.z)
  2. majorSegments = GridLineClipper.BuildClippedSegments(
                         polygonLocalXZ, HalfSizeMetersX, HalfSizeMetersZ,
                         GridSpec.DisplayLineStepMeters, majorOnly: true)
     minorSegments = （同上・majorOnly: false）
  3. GridMeshBuilder.CreateRibbon(majorSegments, DisplayMajorLineWidthMeters)
     GridMeshBuilder.CreateRibbon(minorSegments,  DisplayLineWidthMeters)
  4. _lineCount = major 本数 + minor 本数
```

> **`frame.WorldToLocal` を使う理由:** 原点・yaw の変換規則を 1 か所（`GridFrame`）に保つ。
> **y は `frame.Origin.y` に落とす**（クリップは XZ の 2D なので高さは使わない。`GridMeshBuilder` が 1mm 浮かせる）。

#### 1.6.5.5 クリップで線が 0 本になった場合

**ユーザー決定 2026-11-30 は「極端に狭い床」を明示していない。設計判断:**

| 案 | 内容 | 判定 |
|---|---|---|
| **A（採用）** | **線が 0 本でも正常**として扱う（メッシュは空、`LineCount = 0`、`Renderer.enabled = true`）。トーストは出さない | **採用。** 「床が狭い」は異常ではない。線が無いこと自体が「ここには置けない」の視覚情報になる |
| B | 0 本なら矩形のグリッドへフォールバック | 却下。床の外に線が出る（ユーザー決定に反する） |
| C | 0 本ならトーストで知らせる | 却下。狭い部屋に立つたびに警告が出る |

- **空メッシュでも `EnsureMaterials()` は呼ぶ**（次に床が広がったときマテリアルを用意し直さないため）。
- `GridLineRendererTests` の `GridLineSpec.TotalLineCount` 系は**クリップ前の仕様**を固定するテストとして残す（§1.6.5.6）。

#### 1.6.5.6 既存テストへの影響（`GridLineRendererTests` / `SceneSmokeTests`）

| テスト | 期待している内容 | 影響 | 対処 |
|---|---|---|---|
| `GridLineRendererTests.GridSpec_DisplayLineStep_IsQuarterMeter` | 刻み 0.25m | **なし** | そのまま |
| `GridLineRendererTests.GridSpec_DisplayRange_IsTenMeters` | ±10m | **なし**（矩形の上限として残る） | そのまま |
| `GridLineRendererTests.GridLineSpec_Floor_HasOneHundredSixtyTwoLines` / `..._Total_IsOneHundredSixtyTwo` | 矩形で 162 本 | **なし**（`BuildSegments` は矩形のまま） | そのまま |
| `GridLineRendererTests.GridLineSpec_MajorAndMinor_AddUpToTotal` | 82 + 80 | **なし** | そのまま |
| `GridLineRendererTests.GridLineSpec_MajorSegments_AreOnHalfMeterMultiples` | 主線が 0.5m の倍数 | **なし** | そのまま |
| `GridLineRendererTests.GridMeshBuilder_*` | メッシュ生成 | **なし** | そのまま |
| `GridLineRendererTests.GridLineRenderer_SetVisible_DoesNotRebuildMesh` | `Rebuild(frame)` を 2 回呼んでも `BuildCount` が増えない | **あり（条件付き）** | **`Rebuild(frame)`（ポリゴン無し）のオーバーロードは指紋 0 のままなので増えない。テストは通る。** テストに「ポリゴンを渡したら作り直す」ケースを**追加**する |
| `GridLineRendererTests.GridLineRenderer_RebuildFollowsFrame` | 162 本 | **あり** | **`Rebuild(frame)`（矩形）なら 162 本のまま。テストは通る。** ポリゴン版の本数は**新規テスト**で固定 |
| `GridLineRendererTests.GridLineRenderer_DefaultsToRibbonTopology` | 板ポリゴン | **なし** | そのまま |
| **`SceneSmokeTests.GridRoot_Mesh_IsFloorOnlyAndTwentyMetersWide`** | `LineCount == 162` かつ `bounds.x/z == 20m` | **あり（大）** | **シーンで MRUK が床を返すとクリップされて 162 本にならない。** → テストを **2 本に分割**: ① `GridRoot_Mesh_IsFloorOnly_WhenFloorUnavailable`（`MRUK` を無効化した状態で 162 本・20m）② `GridRoot_Mesh_IsClipped_InsideFloorPolygon`（`FloorRegion` を注入して全頂点がポリゴン内） |

### 1.6.6 配置可否の判定（`PlacementReachability`）— 2026-12-01 追加

**要求:** 「ブロックの置ける場所を、検知した床面と、配置したブロックに接する場所に限定する」

#### 1.6.6.1 置き場所の決定（`Core` か `App` か）

| 案 | 内容 | 判定 |
|---|---|---|
| **A（採用）** | **`Mrocks.Core.Grid.PlacementReachability`**（純ロジック・`Core`） | **採用。** 判定は「幾何 + データ」だけで閉じる。`Core` は既に `GridSnapper` / `GridRebase`（座標の純ロジック）を持っており、同じ層に置くのが自然。`BlockPlacementPlanner`（`App`）は「レイ → セル」の変換だけを持つ |
| B | `Mrocks.App.Interaction.PlacementReachability` | 却下。`App` に置くと「床の内側か」の判定が UI / 入力の層に漏れる。`Core` のテストで固定できない |
| C | `BlockPlacementPlanner` の中に書く | 却下。既存テスト 24 件（`BlockPlacementTests`）の意味が変わり、積み上げ（B-2 の修正）の回帰が読みにくくなる |

**責務分担（重要）:**

```
① レイ → セル         BlockPlacementPlanner.Resolve（App・既存）
                        SurfaceOffsetMeters / FacingNormal はここ
② セル → 置けるか      PlacementReachability.Evaluate（Core・新規）
                        床の内側 / 面で接する / 重ならない
③ 置ける → 実行        BlockPlacementController.TryPlace（App・既存）
```

**この 2 段構えが既存仕様を壊さない理由:** `SurfaceOffsetMeters = 1e-3f` と `FacingNormal` は ① の話であり、
② は「決まったセル」だけを見る。**積み上げ（上面ヒット → `cell + (0,1,0)`）は ② で `adjacent == true` になる**ので通る。

#### 1.6.6.2 `BlockPlacementPlanner` の変更（どの分岐をどう変えるか）

```csharp
// 変更後のシグネチャ
public static PlacementTarget Resolve(
    in Ray ray,
    in PlacementProbe probe,
    GridFrame frame,
    PlacementMode mode = PlacementMode.Place,
    FloorRegion floor = null,                                   // ★追加
    IReadOnlyList<BlockData> blocks = null,                     // ★追加
    float airDistance = DefaultAirDistance)                     // ★残すが未使用（互換のため）
{
    ...
}
```

| 分岐（現状） | 変更後 | 備考 |
|---|---|---|
| `!IsRayUsable(ray)` → `None` | **変えない** | 既存テスト `Resolve_RejectsUninitializedRay` |
| `probe.HasHit && mode == Delete && isBlock` → `ExistingBlock` | **変えない** | 削除は床判定を通さない（床の外にあるブロックも消せるべき） |
| `probe.HasHit && mode == Delete && !isBlock` → `None` | **変えない** | 既存テスト `Resolve_DeleteMode_NoBlockHit_DoesNothing` |
| `probe.HasHit && mode == Place` → `BlockFace` / `WorldSurface`（スナップ） | **セル確定後に `PlacementReachability` を呼び、`None` 以外なら `NotPlaceable` を返す** | 既存テストは `floor` / `blocks` を渡さない（= null）ので、**`floor == null` は「床判定をスキップ」**にして後方互換を保つ（§1.6.6.5） |
| `!probe.HasHit && mode == Delete` → `None` | **変えない** | — |
| `!probe.HasHit && 床平面と交差` → `FloorPlane` | **`PlacementReachability` を通す**。床の内側でなければ `NotPlaceable` | 既存テスト `Resolve_FallsBackToFloorPlane_WhenNoHit` は `floor == null` なので通る |
| `!probe.HasHit && 床平面と交差しない` → **`Air`** | **`None` を返す（`Air` を生成しない）** | 既存テスト `Resolve_FallsBackToAir_WhenRayPointsUpward` は**書き換える**（§1.6.6.5） |

#### 1.6.6.3 `PlacementTargetKind` の変更と `NotPlaceable`

```csharp
public enum PlacementTargetKind
{
    None = 0,
    WorldSurface = 1,
    FloorPlane = 2,
    Air = 3,              // ★廃止（残すが生成しない。値は詰めない = 保存・ログ互換のため）
    ExistingBlock = 4,
    BlockFace = 5,
    NotPlaceable = 6      // ★新規: セルは決まったが置けない（床の外 / 接していない / はみ出す / 重なる）
}
```

- **`Air = 3` の値を詰めない理由:** ログ・診断の文字列に `PlacementTargetKind` の名前が出る。値を詰めるとログの意味が過去と変わる。
- **enum 件数を数えるテストは無い**（`grep` で `PlacementTargetKind` を `Enum.GetValues` に渡しているテストは 0 件）。
  `ConfirmReason` のように `EnumCounts_*` で固定している enum ではないので、`NotPlaceable` の追加で落ちるテストは無い。
- **`csc.rsp` の CS8509 は `PlacementTargetKind` には効かない（実測）。** `Runtime/` に `PlacementTargetKind` を網羅 switch **式**で分岐している箇所は無く、
  すべて `==` / `!=` の比較（`grep` で 12 箇所）。**将来 `Kind` を switch 式で分岐するコードを書くときは `NotPlaceable` を忘れると CS8509 で止まる**（`App/csc.rsp` の効果）。
- **`BlockPlacementController` の `tooClose` 判定（現行 L225–226）は `PlacementTargetKind.Air` を除外している。**
  `Air` を生成しなくなればこの除外は不要になる（`target.Kind != PlacementTargetKind.None` だけで足りる）。**T22-4 で整理する。**
- **`PlacementTarget` に `Rejection` を足す:**

```csharp
public readonly struct PlacementTarget
{
    public PlacementTargetKind Kind { get; }
    public Vector3 Point { get; }
    public Int3 Cell { get; }
    public int ExistingBlockIndex { get; }
    public PlacementRejection Rejection { get; }   // ★新規（Kind != NotPlaceable なら None）

    public bool IsDeletion => Kind == PlacementTargetKind.ExistingBlock;
    public bool HasPlacement => Kind != PlacementTargetKind.None
                             && Kind != PlacementTargetKind.NotPlaceable
                             && !IsDeletion;
    public bool IsBlockedByRule => Kind == PlacementTargetKind.NotPlaceable;  // ★新規
}
```

#### 1.6.6.4 「床の内側か」「ブロックに接するか」の判定式

**§`02` §2.4.4 / §2.4.5 が正典。** 要点のみ再掲:

| 判定 | 式 | 境界 | 定数 |
|---|---|---|---|
| 床の内側（セル） | `floor.ContainsCellFootprint(frame, cell, sizeCells)` = **セルの水平 4 隅すべてが `ContainsXZ` を満たす** | **境界上は内側** | `FloorRegion.OnBoundaryEpsilonMeters = 1e-4f` |
| ブロックに接する | **6 方向の面**（`cell ± 1` を軸ごとに動かした位置に既存ブロックの面がある） | — | — |
| 重ならない | 既存ブロックとの AABB が交差しない（`HasSameBounds` の完全一致も含む） | — | — |
| 一部だけはみ出す | `floor.CountFootprintCornersInside(...)` が **1〜3** → `FootprintOutOfFloor`（置けない）。**0（全部が外）は「床の外の接面配置」として許可**する | — | — |

> **「一部だけはみ出す」と「全部が外」を分ける理由:** ユーザー決定 2026-11-30 は
> 「床ポリゴンの外にはみ出す**ブロックに接する配置**は許可する」であり、**床の上で半分だけ浮くブロックを許す意味ではない**。
> 「全部が外 + 面で接している」（＝既存ブロックの外側に張り出す）は許可し、「床の内側と外にまたがる」は
> `FootprintOutOfFloor` で拒否する。判定式は §`02` §2.4.5 の手順 4。

**`SnapEpsilonCells` を共有しない理由:** §`02` §2.4.4 の注記を参照（量子化と幾何で許容値の意味が違う）。

#### 1.6.6.5 既存テストへの影響（`BlockPlacementTests` / `PlacementPlayModeTests`）

**`Assets/Mrocks/Tests/EditMode/BlockPlacementTests.cs`（24 件）:**

| テスト | 期待 | 影響 | 対処 |
|---|---|---|---|
| `Resolve_UsesColliderHit_WhenHitExists` | `WorldSurface` / `cell (0,0,4)` | **なし**（`floor == null` で従来どおり） | そのまま |
| `Resolve_FallsBackToFloorPlane_WhenNoHit` | `FloorPlane` / `cell.Z == 3` | **なし**（`floor == null`） | そのまま |
| **`Resolve_FallsBackToAir_WhenRayPointsUpward`** | **`Air`** / `point.y == 1.5 + 3.0` | **あり（破壊的）** | **書き換え:** `Resolve_NoHitNoFloorIntersection_ReturnsNone`（`Kind == None`）。「空中に置ける」は要件から外れた（ユーザー決定 2026-11-30） |
| `Resolve_RejectsUninitializedRay` / `Resolve_RejectsZeroDirection` | `None` | **なし** | そのまま |
| `TryIntersectHorizontalPlane_*` | 交点計算 | **なし** | そのまま |
| `Resolve_UsesFrameOrigin` | 新原点でスナップ | **なし**（`floor == null`） | そのまま |
| `Ray_Hit_Snap_Then_Add_AddsOneBlock` | 配置 | **なし** | そのまま |
| `Add_SameCell_Twice_IsRejected` | 重複拒否 | **なし**（`WorldSession` の責務） | そのまま |
| `Resolve_ClampsToFloor` | `cell.Y == 0` | **なし** | そのまま |
| `Add_MultiCellBlock_UsesMinCorner` | 最小コーナー | **なし** | そのまま |
| `Resolve_BlockTopFace_PlacesOneCellAbove` | `BlockFace` / `(0,1,0)` / 積める | **なし**（`floor == null`）。**追加:** `floor` を渡して `adjacent` で通ることも固定する | そのまま + 追加 |
| `Resolve_BlockSideFace_PlacesBeside` | `(0,0,-1)` | **なし** | そのまま |
| `FacingNormal_FlipsWhenRayAndNormalAgree` | 反転規則 | **なし** | そのまま |
| `Resolve_DeleteMode_BlockHit_IsDeletion` / `..._NoBlockHit_DoesNothing` | 削除 | **なし** | そのまま |
| `Resolve_DefaultsToPlace_NotDelete` | `BlockFace` | **なし** | そのまま |
| `Resolve_SurfaceHit_StaysOnSameCell` | `WorldSurface` / `(0,0,4)` | **なし** | そのまま |
| `Delete_RemovesBlock` | 削除 | **なし** | そのまま |
| `TriggerOverUI_DoesNotAddBlock` / `TriggerOffUI_AddsOneBlock` / `ConsumeTrigger_IsSingleUse` | トリガー | **なし**（最後は `Resolve(..., PlacementProbe.Miss, frame)` で `floor == null`） | そのまま |

**`Assets/Mrocks/Tests/PlayMode/PlacementPlayModeTests.cs`（4 件）:**

| テスト | 期待 | 影響 | 対処 |
|---|---|---|---|
| `Placement_AddsOneBlock` | 1 ブロック増える | **あり** | スタブのレイが `forward = (0,-0.4,1)` で**床平面と交差する**ので `FloorPlane` で置ける。ただし**`floor` を渡す場合はフォールバック床が必要** → テストで `FloorRegion.Fallback` を渡す |
| **`Placement_AddsOneBlock` の `Air` 分岐（L122–133）** | `Kind == Air` を期待 | **あり（破壊的）** | **分岐ごと削除。** `target.HasPlacement` が false なら `Assert.Fail` にする（「置けない」は異常ではなく正常な結果なので、テストでは明示的に床を渡す） |
| `Placement_ConsumesTriggerOnce` / `Placement_OverUi_DoesNotPlace` / `InputDisabled_SuppressesTrigger` | トリガー | **なし** | そのまま |

**`Assets/Mrocks/Tests/EditMode/DeleteHighlightTests.cs`（18 件）:**

| 影響 | 対処 |
|---|---|
| `PlacementTarget` を直接組み立てている（L49: `new PlacementTarget(PlacementTargetKind.ExistingBlock, ...)`） | **コンストラクタに `PlacementRejection` を足すと引数が増える。** → **オプション引数にする**（`PlacementRejection rejection = PlacementRejection.None`）か、**既存の 4 引数コンストラクタを残す**（内部で `None` を渡す）。**前者を採用**（呼び出し側の変更を最小にする） |

#### 1.6.6.6 配置不可のときに UI へどう伝えるか

| 状況 | プレビュー | トースト | 理由 |
|---|---|---|---|
| `NotPlaceable`（床の外 / 接していない） | **出さない** | **出さない**（既定） | レイを動かせば置ける場所に入る。毎フレームのトーストは煩わしい |
| `NotPlaceable` で**トリガーを引いた** | 出さない | **`「そこには置けません（床の上か、ブロックに接する場所に置いてください）」`** | 明示操作の結果なので 1 回だけ知らせる |
| `OverlapsExistingBlock` でトリガー | 出さない | **`「そこには置けません（ブロックが重なります）」`** | 同上 |
| `FootprintOutOfFloor` でトリガー | 出さない | **`「そこには置けません（ブロックが床からはみ出します）」`** | 同上 |
| 床が `Fallback` | 通常どおり出す | **起動時に 1 回だけ**「床が未検出です。足下（±10m）に配置できます。」 | ユーザー決定 2026-11-30 |

**文言は `PlacementRejectionLabel`（新規・`App/UI`）に集約する**（`OcclusionModeLabel` / `FloorStatusLabel` と同じ流儀）。

```csharp
namespace Mrocks.App.UI
{
    /// <summary>配置できない理由の文言。設計 03 §1.6.6.6。</summary>
    public static class PlacementRejectionLabel
    {
        public static string Describe(Mrocks.Core.Grid.PlacementRejection rejection);   // 空文字 = 出さない
    }
}
```

> **`BlockPlacementController` のログ分岐（`_logOperations`）も同じ文言を使う。**
> 既存の `「配置先がありませんでした」` は残すが、`NotPlaceable` は `Rejection` を添えて出す。

#### 1.6.6.7 新しい不変条件（§7 に追記）

| ID | 不変条件 |
|---|---|
| **I30** | `PlacementTargetKind.Air` は**生成されない**（`Resolve` のどの経路も返さない） |
| **I31** | 床ポリゴンの外にあるセルは、既存ブロックに面で接していなければ `NotPlaceable` |
| **I32** | 既存ブロックに**辺・頂点だけで接する**セルは `NotPlaceable`（面で接する 6 方向のみ許可） |
| **I33** | 床が `Fallback` のときは ±10m の正方形の内側が「床の内側」になる（配置を禁止しない） |
| **I34** | `PlacementReachability.Evaluate` は例外を投げない（`floor == null` は「全拒否」、`blocks == null` は「空」） |

### 1.6.7 アプリ全体の流れ（床が加わった後）

```
起動
  AppRoot.Start
    ├ MrukFloorSurfaceProvider.Start（-500）: MRUK.EnableWorldLock = false
    ├ AppRoot.Awake（-450）: IFloorSurfaceProvider を interface として解決
    ├ FloorSurfaceService（-420）: provider.Changed を購読 + RefreshNow()
    │     └ provider が床を返す → FloorChanged(FloorRegion)
    │           ├ GridLineRenderer.Rebuild(frame, floor.BoundaryXZ)   ← ポリゴンでクリップ
    │           └ BlockPlacementController.Floor = floor              ← 配置可否に使う
    └ NotifyInitialized → StartupMenu

ワールド編集
  BlockPlacementController.Update
    ├ Probe(ray) → PlacementProbe
    ├ BlockPlacementPlanner.Resolve(ray, probe, frame, mode, floor, blocks)   ← ② まで含む
    ├ target.IsBlockedByRule → プレビューを出さない（トリガー時だけトースト）
    └ target.HasPlacement → プレビュー → トリガーで TryPlace

原点再設定
  GridRebase.RebaseWorld(world, newOrigin)       ← ★Phase 23: newOrigin.y は「そのときの床の高さ」
    ├ world.Frame を差し替え、全ブロックのセルを一様に移動（X / Y / Z）
    ├ δY = Quantize(oldOrigin.y - newOrigin.y)  ← 階段を上れば負になる
    ├ WorldRenderer.RefreshFrame(frame) → GridLineRenderer.Rebuild(frame, floor.BoundaryXZ)
    │     ※ ポリゴンは変わらないのでメッシュは作り直さない（Transform だけ動く。Y も追従）
    └ FloorSurfaceService.RefreshNow()   ← 足下が変わったので床の再選択
```

> **★Phase 23: `newOrigin` は `AppRoot.GetHeadPosition()` が作る。** その `y` は
> `_floorService.Floor.HeightMeters`（検出した床の高さ）。未検出なら `0`。
> 以前はここで `y = 0` に落としていたため、床が y=0 に無い部屋では**原点の高さが現実と合わなかった**。


---

### 1.6.8 床の高さが配置・描画・再配置へ伝わる経路（Phase 23）— 2026-12-01 追加

**不具合:** 「ブロックを置ける床面が実際の床より下になっていて、最初のブロックが沈む」（`findings.md` §30）。
**原因:** `FloorRegion.HeightMeters` は取得されていたが、`GridFrame.Origin.y` を含む配置・描画の
どこからも使われていなかった（`GetHeadPosition` / `AtFeet` / `RebaseWorld` がすべて `y = 0` をハードコード）。

**修正の方針: `GridFrame.Origin.y` に 1 回だけ入れ、あとは既存の経路に任せる。**
下の表が「どこを変えて、どこを変えないか」の全量。**変えるのは 4 か所だけ**。

| # | 経路 | 現状 | Phase 23 の変更 | 変更 |
|---|---|---|---|---|
| 1 | `MrukFloorGeometryMapper.ToFloorRegion` | `floorAnchor.position.y` を取得 | **変えない**（取得は既に正しい） | **なし** |
| 2 | `MrukFloorSurfaceProvider.BuildSnapshot` | `FloorRegion.Create(candidate.AnchorPosition.y, ...)` | **変えない** | **なし** |
| 3 | `FloorSurfaceService.Floor` | 配信するだけ | **変えない。`GridFrame` を書かない**（D32） | **なし** |
| 4 | **`AppRoot.GetHeadPosition`** | `return new Vector3(position.x, 0f, position.z);`（L1239） | **`y` に床の高さを入れる**（下記 (a)） | **★変更** |
| 5 | **`AppRoot.CreateNewWorld`** | `Frame = GridFrame.AtFeet(head)`（L726） | **`GridFrame.AtFeetOnFloor(head, head.y)`** | **★変更** |
| 6 | `GridFrame.AtFeet` | `y = 0` | **変えない**（tracking space の床。テスト用） | **なし** |
| 7 | **`GridFrame.AtFeetOnFloor`** | （無い） | **新規追加** | **★追加** |
| 8 | **`GridRebase.RebaseWorld`** | `new Vector3(newOrigin.x, 0f, newOrigin.z)`（L69） | **`newOrigin` をそのまま使う** | **★変更** |
| 9 | `GridRebase.CellDelta` / `Quantize` / `RebaseCell` | `y` も量子化する（L32） | **変えない**（既に 3 軸対応） | **なし** |
| 10 | `GridSnapper.SnapMinCell` | `cell.Y < 0` を 0 にクランプ（フレームローカル） | **変えない**（`Origin.y` が床なので意味が正しくなる） | **なし** |
| 11 | `BlockPlacementPlanner.Resolve`（床平面） | `frame.Origin.y`（L358） | **変えない**（既に正しい） | **なし** |
| 12 | `WorldRenderPlanner.Build` | `Frame.CellCenterToWorld(...)` | **変えない**（`Origin` を足すので自動追随） | **なし** |
| 13 | `GridLineRenderer.Rebuild` | `transform.position = frame.Origin`（L238） | **変えない**（自動追随） | **なし** |
| 14 | `OriginMarkerRenderer.Rebuild` | `transform.position = frame.Origin`（L74） | **変えない**（自動追随） | **なし** |
| 15 | `GridLineRenderer.ToLocalPolygon` | `height = _frame.Origin.y` でワールド→ローカル（L405） | **変えない**（既に `Origin.y` を使っている） | **なし** |
| 16 | `WorldFileMapper` | `originMm` は 3 成分（x/y/z） | **変えない**（既に往復する） | **なし** |
| 17 | `WorldSession.RecalculateFingerprintOf` | `Origin.y` を既にハッシュ（L253） | **変えない** | **なし** |
| 18 | `BlockData.IsValid` の `Cell.Y >= 0` | 負の Y を不正とする | **`H12` としてユーザー確認中**（§`02` §5.6 例 7） | **判断待ち** |

#### (a) `AppRoot.GetHeadPosition` の変更（4 の詳細）

```csharp
/// <summary>
/// 足元の点。<b>y は「検出した床の高さ」</b>（設計 02 §2.1.2）。
/// </summary>
/// <remarks>
/// <para>
/// <b>なぜ <c>0f</c> をやめるか:</b> tracking space の y=0 は「アプリ起動時の基準の床」であり、
/// MRUK が返す床アンカーの y と一致する保証が無い（実測で数十 cm ずれる）。
/// 0 をハードコードすると、<see cref="GridFrame.Origin"/> が現実の床より下/上になり、
/// ブロックが沈む / 浮く（<c>findings.md</c> §30）。
/// </para>
/// <para>
/// <b>床が未検出なら 0</b>（<see cref="FloorRegion.Fallback"/> の高さ）。
/// フォールバックで「tracking space の床」を採用する既存の決定（ユーザー決定 2026-11-30）と一致する。
/// </para>
/// <para>
/// <b>床サービスが未配線でも落ちない。</b><c>_floorService</c> が <c>null</c> なら 0 を返す
/// （＝従来と同じ挙動。床が無い環境でアプリはフル機能で動く）。
/// </para>
/// </remarks>
private Vector3 GetHeadPosition()
{
    Transform eye = ResolveEye();
    if (eye == null) return Vector3.zero;

    Vector3 position = eye.position;

    // ★Phase 23: y は「検出した床の高さ」。未検出なら 0（tracking space の床）。
    float floorHeight = _floorService?.Floor?.HeightMeters ?? 0f;

    return new Vector3(position.x, floorHeight, position.z);
}
```

| 論点 | 決定 |
|---|---|
| `ResolveEye()` を使う（`_uiFollow.Eye` → `CenterEyeAnchor` → `Camera.main`） | **採用。** 既存の `GetHeadPosition` は同名の 3 段構えを自前で書いていたが、`ResolveEye()` と**同じ処理が 2 か所**にある。`GetHeadPosition` を `ResolveEye()` 経由に寄せる（挙動は同じ。`_uiFollow` が null のときだけ差が出るが、その場合も `CenterEyeAnchor` を探すので結果は同じ） |
| 床の高さの取得元 | **`_floorService.Floor.HeightMeters`**（`FloorSurfaceService` が「必ず非 null・必ず `IsValid`」を保証している）。`_floorProvider.Current.Region.HeightMeters` を直接読まない（provider の契約チェックを迂回しない） |
| 床が無効だった場合 | `FloorSurfaceService` が `FloorRegion.Fallback` に差し替えているので `HeightMeters == 0` になる。**`GetHeadPosition` は追加のチェックをしない** |
| `_floorService` が null（シーン未配線） | `0`。**`AppRoot.Awake` の警告どおり「足下で動作」** |

#### (b) 原点再設定の高さ（8 の詳細）

`AppRoot.OnOriginResetApproved` は `Vector3 head = GetHeadPosition();` を渡すだけ（**コードは変えない**）。
`GetHeadPosition` が床の高さを返すようになるので、**階段を上って原点を再設定すると `delta.Y` が出る**（§`02` §5.6 例 7）。

**`OriginResetApplier.Apply` のシグネチャも変えない**（`Vector3 headPosition` を受けて `RebaseWorld` に渡すだけ）。
**順序（再配置 → 再描画 → 床の取り直し）も変えない**（`OriginResetFloorRefreshTests` 5 件が固定）。

#### (c) 描画が自動で追随することの確認（12〜15）

`WorldRenderPlanner.Build` は `plan.Frame.CellCenterToWorld(block.Cell, block.SizeCells)` を使い、
`CellCenterToWorld` は `LocalToWorld` → `Origin + R(yaw) * local`（`GridFrame.cs` L48–53）。
したがって **`Origin.y` を変えるだけでブロックの描画位置が変わる。`WorldRenderer` は無変更。**
同様に `GridLineRenderer` / `OriginMarkerRenderer` は `transform.position = frame.Origin` なので無変更。

> **`findings.md` §30.3 の確認 3 の答え: 「`OriginMarkerRenderer` は `frame.Origin` を使っている」。**
> したがって原点十字も自動で床の高さに来る。**`GridLineRenderer` の `ToLocalPolygon` は
> `_frame.Origin.y` を床の高さとして使っている**（L405）ので、ポリゴンのワールド→ローカル変換も
> `Origin.y` が変われば自動で正しくなる。

#### (d) 床の高さが「実行中に変わる」ケースの扱い（重要）

| ケース | `GridFrame.Origin.y` | 理由 |
|---|---|---|
| 起動時、床が検出できた | **その高さ**（新規ワールド作成時） | 要求どおり |
| 起動時、床が未検出 → 後から検出 | **変わらない**（`0` のまま） | 検出は**起動後に非同期で届く**（`SceneLoadedEvent` → `LateUpdate`）。ここで `Origin` を書き換えると、**すでに置いたブロックが勝手に上下する**。ユーザーが「原点を再設定」すれば反映される |
| 検出成功 → セッション中断 → フォールバックへ | **変わらない** | 同上。**ワールド全体が勝手に上下しない**（`DM8`） |
| 保存済みワールドを読む | **保存値**（`originMm.y`） | 「保存したときの現実の床の点」を再現する（§`02` §2.1.2 (f)）。別の tracking space で読むと浮く/沈むのは `x` / `z` と同じ既知の制約（`DM10`） |
| 原点再設定 | **そのときの床の高さ** | 明示操作なので動いてよい（`wants.md` の操作） |

> **「検出できた瞬間にワールドを床へ合わせる」案を採らなかった理由:**
> ユーザーが配置を始めた後に床が届くと、**ブロックが数十 cm テレポートする**。
> `wants.md` は「ワールドを動かす操作」を**原点再設定だけ**と定義している（「現在のユーザーの位置を原点として設定し直す操作」）。
> 自動で合わせると、その操作の意味が薄れる。
> **ただし起動直後（`WorldEditing` に入る前）に床が届いていれば、`CreateNewWorld` の時点で拾える**ので、
> 通常の Quest 3（Space Setup 済み）では**最初から正しい高さで始まる**。

---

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
| `StartupPanel` | `StartupMenu` | 480×420 | **0.0014** | **0.672×0.588 m** / 視角 25° | タイトル、`新規にワールドを作成`、保存済み一覧（`ScrollRect`）、`終了`、エラー文 |
| `BlockPalettePanel` | `WorldEditing` | 480×**400** | **0.0006** | 0.29×0.24 m / 視角 30° | **配置/削除モードトグル**、9 色スウォッチ（3×3）、サイズ X/Y/Z の 3 行（6 段階）、透明度スライダー、見本 |
| `ToolPanel` | `WorldEditing` | 480×520 | **0.0006** | 0.29×0.31 m / 視角 30° | 未保存バッジ、`グリッド表示` トグル、**`遮蔽: ソフト` / `遮蔽: ハード` の 2 択**、`原点を再設定`、**`Z 軸を正面に`（Phase 24）**、`保存`、`編集モードを終了`、`終了` |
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
    ├── "Z 軸を正面に"  [Button]   → YawAlignRequested    → 空でなければ ConfirmDialog 経由  ★Phase 24
    ├── "保存"          [Button]   → SaveRequested
    ├── "編集モードを終了" [Button] → LeaveRequested
    └── "終了"          [Button]   → QuitRequested
```

**`YawAlignRequested`（Phase 24 で追加）:**

```csharp
/// <summary>
/// 「Z 軸を正面に」が押された。<b>確認は呼び出し側（AppRoot）が挟む</b>。
/// </summary>
/// <remarks>
/// <b>View はブロック数を知らない。</b>「空ワールドなら確認しない」判断は
/// <c>AppRoot</c>（<c>_session.World.BlockCount</c> を持つ）が行う。
/// <see cref="OriginResetRequested"/> と同じ流儀（View は要求だけ投げる）。
/// </remarks>
public event Action YawAlignRequested;
```

**ボタンの文言 — 3 案から 1 つを選ぶ:**

| 案 | 文言 | 判定 |
|---|---|---|
| **A（採用）** | **「Z 軸を正面に」** | **採用。** ① パネル幅 456px（左右 12px マージン込み）に 20pt で**余裕を持って収まる**（実測の既存最長「編集モードを終了」9 文字 = 20pt で約 180px。本候補は 7 文字） ② 「正面」が「HMD が向いている方向」を指すことが文脈で分かる ③ `wants.md` の「Z 軸を HMD が向いている方向と平行に」を短く言い切っている |
| B | 「Z 軸を正面に合わせる」 | 却下。11 文字。既存の最長より長く、**レイアウトの検算をやり直す必要がある**。得るものが無い |
| C | 「軸の向きを合わせる」 | 却下。「Z 軸」が消えるので、**何が変わるのか**が分からない（`wants.md` は「Z 軸」を明示している） |

**レイアウト（`top` の px 値。既存の `BuildUi` の変数の使い方に合わせる）:**

```csharp
const float buttonHeight = 52f;
const float gap = 10f;
float top = 52f;

// グリッド表示トグル
PlaceTop(toggleRect, top, buttonHeight, 24f, 24f);          // top = 52
top += buttonHeight + gap;                                   // top = 114

// 遮蔽モード（SOFT / HARD）の 2 択。occlusionHeight = 40
PlaceTop(occlusionRow, top, occlusionHeight, 24f, 24f);      // top = 114
top += occlusionHeight + gap;                                // top = 164

// 原点を再設定
PlaceTop(reset, top, buttonHeight, 24f, 24f);                // top = 164
top += buttonHeight + gap;                                   // top = 226

// ★Phase 24: Z 軸を正面に（「原点を再設定」の直後 = 同じ「座標系を操作する」機能の隣）
Button yawAlign = UiFactory.CreateButton(Body, "YawAlignButton", "Z 軸を正面に", 20);
PlaceTop(yawAlign.GetComponent<RectTransform>(), top, buttonHeight, 24f, 24f);   // top = 226
yawAlign.onClick.AddListener(() => YawAlignRequested?.Invoke());
top += buttonHeight + gap;                                   // top = 288

// 保存
PlaceTop(save, top, buttonHeight, 24f, 24f);                 // top = 288
top += buttonHeight + gap;                                   // top = 350

// 編集モードを終了
PlaceTop(leave, top, buttonHeight, 24f, 24f);                // top = 350
top += buttonHeight + gap;                                   // top = 412

// 終了
PlaceTop(quit, top, buttonHeight, 24f, 24f);                 // top = 412
```

| 項目 | 値 | 検算 |
|---|---|---|
| 追加ボタンの `top` | **`226`** | 現状の「原点を再設定」が `164`、その `+52+10` |
| 追加ボタンの下端 | **`278`**（`226 + 52`） | — |
| 「終了」ボタンの `top` | **`412`**（現状 `350` から `+62` シフト） | — |
| 「終了」ボタンの下端 | **`464`**（`412 + 52`） | **パネル高 520px に対して余裕 56px。** 収まる |
| 追加前の「終了」下端 | `402`（`350 + 52`） | 余裕 118px = 52 + 10 + **56px の残り**。`findings.md` §31.3 の見積りどおり |

> **`top` を「原点を再設定」と「保存」の間に挿す理由:** `wants.md` の操作一覧で
> 「原点を再設定」の直後に「保存」があるが、**両者は性質が違う**（座標系の操作 / ファイル操作）。
> 「原点を再設定」と「Z 軸を正面に」を隣接させることで「**座標系を操作する 2 つのボタン**」という
> まとまりが読める（ユーザー決定「ToolPanel の『原点を再設定』の隣」に一致）。
> **既存ボタンの相対順序（原点 → 保存 → 離脱 → 終了）は変えない。**

**確認ダイアログ（`02` §2.5.8 の決定）:**

| 条件 | 動作 |
|---|---|
| ブロックが 1 個以上（`BlockCount > 0`） | **`ConfirmReason.AlignYaw` の確認を挟む** |
| ブロックが 0 個 | **確認せずに即適用**（見た目が 1mm も変わらないため。`AppRoot` が判断） |

`ConfirmReason` を 1 つ増やすので、**`ConfirmDialogView` の 4 つの網羅 switch と
`ConfirmResponsePlanner.Resolve` の 1 つ、計 5 か所を埋める**。
**`csc.rsp` の `-warnaserror:CS8509` により、書き忘れるとコンパイルが止まる**（意図した安全網）。

```csharp
// ConfirmDecisionKind に 1 つ追加する
/// <summary><c>ApproveAlignYaw()</c>。</summary>
ApproveAlignYaw = 7,

// ConfirmResponsePlanner.Resolve の switch に 1 節追加
ConfirmReason.AlignYaw =>
    button == ConfirmButton.Primary
        ? ConfirmDecisionKind.ApproveAlignYaw
        : ConfirmDecisionKind.None,   // 副ボタンは出さない（ResetOrigin と同じ）
```

**この 1 追加で触るファイル（実装者向けの完全リスト）:**

| ファイル | 追加内容 | 書き忘れると |
|---|---|---|
| `Core/Session/AppStateMachine.cs` | `ConfirmReason.AlignYaw` の enum 値、`event Action YawAlignApproved`、`RequestAlignYaw()`（`WorldEditing` で開く）、`ApproveAlignYaw()`（`Modal == AlignYaw` を確認して閉じ `YawAlignApproved` を発火） | — |
| `App/UI/ConfirmResponse.cs` | `ConfirmDecisionKind.ApproveAlignYaw = 7`、`Resolve` の `AlignYaw` 節 | **CS8509 でコンパイルが止まる** |
| `App/UI/ConfirmDecisionApplier.cs` | `Execute` の switch に `ApproveAlignYaw => ApproveAlignYaw(machine)` | **CS8509 でコンパイルが止まる** |
| `App/UI/ConfirmDialogView.cs` | `HasSecondaryButton` / `PrimaryLabelFor` / `SecondaryLabelFor` / `MessageFor` の 4 つの switch | **CS8509 でコンパイルが止まる** |
| `App/UI/ToolPanelView.cs` | `YawAlignRequested` イベント + ボタン（`top = 226`） | ボタンが出ない |
| `App/Bootstrap/AppRoot.cs` | `_toolPanel.YawAlignRequested += RequestAlignYaw;`（購読 / 解除の両方）、`RequestAlignYaw()`（`BlockCount > 0` なら状態機械へ、0 なら即適用）、`OnYawAlignApproved()`（`GridYaw.AlignWorld` → `NotifyWorldMutated` → `Render` → トースト） | 動かない |
| `Core/Grid/GridYaw.cs` | **新規**（`02` §2.5.2 のシグネチャ） | — |
| `App/World/GridLineRenderer.cs` | `_builtYawDegrees` と作り直し条件（`02` §2.5.7） | **グリッドが床からずれる** |

> **`AppStateMachine` に `YawAlignApproved` を足す理由:** `ResetOrigin` と同型にするため。
> `AppRoot` が「承認」だけを受け取り、`GridYaw` の呼び出し・dirty・再描画・トーストを担う
> （`OriginResetApproved` → `OnOriginResetApproved` と同じ分担）。
> **`WorldSession` を状態機械に持たせない**方針を崩さない。

**`RequestAlignYaw` の分岐（空ワールドの扱い）:**

```csharp
// AppRoot
public void RequestAlignYaw()
{
    if (_stateMachine == null) return;

    // ブロックが無ければ見た目が変わらないので確認しない（02 §2.5.8）。
    // グリッド線と原点マーカーだけが回る = 「向きの設定」そのもの。
    int blockCount = _session?.World?.BlockCount ?? 0;
    if (blockCount == 0)
    {
        ApplyYawAlign();
        return;
    }

    _stateMachine.RequestAlignYaw();   // WorldEditing でなければ警告して無視される
}
```

> **`BlockCount` を見るのは `AppRoot` だけ。** `ToolPanelView` は `Session` を持たない
> （既存の分担を崩さない）。`AppStateMachine` も `WorldSession` を持たない。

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

### 3.8 パネルの重なり回避（`PanelSlotPlanner`）— 2026-12-01 追加

**要求:** 「操作によって配置される UI ウィンドウの位置を、既に表示されているウィンドウの裏に行かないようにする」
（例: 保存せずに終了しようとしたときの確認、起動時の未保存ワールド復元確認）

#### 3.8.1 実害（`findings.md` §27.1 の実測）

| # | 場面 | 実測した状態 | 問題 |
|---|---|---|---|
| 1 | 起動直後の復元確認 | `StartupPanel`（1.5m・**0.672m 幅**・視角 25°。`findings.md` は 0.48m と書いているが実装は 0.672m。§3.8.7）を置いた直後に、復元確認を **0.7m** に出す | 復元確認（0.36m 幅・視角 29°）が **StartupPanel の中央を覆う** |
| 2 | 編集モードの「終了」確認 | `ToolPanel`（手元 0.45m・0.29m 幅・視角 36°）が残っている。確認は **0.7m** | 確認（視角 29°）より **ToolPanel のほうが視角が大きい**。ToolPanel がダイアログの**左右に被る** |
| 3 | 原点再設定の確認 | 同上（編集モード中なので ToolPanel が残る） | 同上 |

**根本原因:** `PanelPlacement.PlaceInFront(panel, eye, distance)` が**目の水平前方 `distance` に置くだけ**で、他のパネルを見ない（`PanelPlacement.cs` L42–53）。
`UIFollow` は `StartupPanel` と `StatusBanner` だけ追従し、`ConfirmDialog` は誰も追従しない。

#### 3.8.2 なぜ「距離を変えるだけ」では足りないか

| 案 | 内容 | 判定 |
|---|---|---|
| **A** | 確認ダイアログをより手前に出す（0.7m → 0.4m） | 却下。0.4m は Depth API の有効距離（0.2m）に近く、Quest の快適距離（0.5–2.0m）を下回る。**手前に出すほど視角が大きくなり、余計に覆う**（0.36m 幅 @ 0.35m = 視角 54°） |
| **B** | 確認ダイアログをより奥に出す（0.7m → 2.0m） | 却下。`StartupPanel`（1.5m）の**裏**に入る。ユーザーが「裏に行かないように」と言った問題そのもの |
| **C（採用）** | **水平方向へずらす**（目線の左右に逃がす） | **採用。** 視角の大小に関係なく、角度が離れていれば重ならない。`PanelPlacement.HorizontalForward` が既に左右の基底を作れる |

#### 3.8.3 重なり判定は「視角（角度）ベース」

| 案 | 内容 | 判定 |
|---|---|---|
| **A（採用）** | **目の位置から見た「水平角の区間」と「上下角の区間」の重なり**で判定する | **採用。** パネルの見え方は距離で変わる。視角の区間で比べれば「遠くの大きいパネル」と「近くの小さいパネル」を正しく比較できる |
| B | ワールド空間の矩形（AABB）の重なり | 却下。距離が違うパネル同士を比べると誤判定する（1.5m 先の 0.48m 幅と 0.7m 先の 0.36m 幅は、ワールドでは重ならないが**見た目では重なる**） |
| C | パネル同士の奥行き（z バッファ）で判定 | 却下。奥行きが違えば「重ならない」ことになり、覆っているのに通る |

**「視角の矩形」の定義（`PanelSlot`）:**

```csharp
namespace Mrocks.App.UI
{
    /// <summary>
    /// パネル 1 枚が「目の前でどれだけの角度を占めるか」。<b>Transform に依存しない</b>。
    /// 設計 03 §3.8.3。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ角度か:</b>パネルの見え方は距離で変わる。ワールドの矩形で比べると
    /// 「1.5m 先の 0.48m 幅」と「0.7m 先の 0.36m 幅」の重なりを取り違える（§3.8.1 の実害 1）。
    /// </para>
    /// <para>
    /// <b>水平角は「目の前方」を 0° とした符号付きの角度</b>（右が正）。上下角は「水平面」を 0° とした符号付きの角度（上が正）。
    /// <see cref="PanelPlacement.HorizontalForward"/> を基準にするので、見下ろしていても破綻しない。
    /// </para>
    /// </remarks>
    public readonly struct PanelSlot
    {
        /// <summary>どのパネルか（診断・ログ用）。</summary>
        public string Id { get; }

        /// <summary>水平角の中心（度）。</summary>
        public float CenterYawDegrees { get; }

        /// <summary>水平角の半幅（度）。</summary>
        public float HalfYawDegrees { get; }

        /// <summary>上下角の中心（度）。</summary>
        public float CenterPitchDegrees { get; }

        /// <summary>上下角の半高（度）。</summary>
        public float HalfPitchDegrees { get; }

        /// <summary>このパネルが目からどれだけ離れているか（m）。候補の距離と比較する。</summary>
        public float DistanceMeters { get; }

        /// <summary>2 つの視角矩形が重なるか（境界は<b>重ならない</b>側に倒す）。</summary>
        public bool Overlaps(in PanelSlot other);

        /// <summary>
        /// パネルの配置（目の位置・向き・距離・ワールドの幅/高さ）から視角矩形を作る。
        /// </summary>
        /// <param name="panelWidthMeters">パネルのワールド幅（m）。<c>PanelWidth * PanelScale</c>。</param>
        /// <param name="panelHeightMeters">パネルのワールド高さ（m）。</param>
        public static PanelSlot Create(
            string id,
            UnityEngine.Vector3 eyePosition,
            UnityEngine.Vector3 eyeForward,
            UnityEngine.Vector3 panelPosition,
            float panelWidthMeters,
            float panelHeightMeters);
    }
}
```

**視角の計算式（実装者が写せる形）:**

```
forward = HorizontalForward(eyeForward)                    // 既存（真上・真下なら +Z）
right   = Vector3.Cross(Vector3.up, forward).normalized
toPanel = panelPosition - eyePosition
d       = Vector3.Dot(toPanel, forward)                    // 前方成分（距離）
if d <= 0.01 → 「後ろにある」= 常に重ならない（Overlaps は false。候補からも除外）

lateral = Vector3.Dot(toPanel, right)                      // 右が正
vertical= toPanel.y                                        // 上を向いたパネルは無いので y 差分
                                                           // ※ 2026-12-01 訂正: 旧記述 `toPanel.y - eyePosition.y` は誤り。
                                                           //   toPanel は既に「パネル − 目」の差分なので、目の高さを二重に引いていた。

centerYaw   = Atan2(lateral, d) * Rad2Deg
halfYaw     = Atan2(panelWidthMeters  * 0.5f, d) * Rad2Deg
centerPitch = Atan2(vertical, d) * Rad2Deg
halfPitch   = Atan2(panelHeightMeters * 0.5f, d) * Rad2Deg
distance    = sqrt(d*d + lateral*lateral + vertical*vertical)
```

**重なり判定（`Overlaps`。境界は「重ならない」側に倒す）:**

```
Overlaps(a, b):
    if a.DistanceMeters <= 0.01 || b.DistanceMeters <= 0.01 → false
    yawGap   = Abs(a.CenterYawDegrees   - b.CenterYawDegrees)
    pitchGap = Abs(a.CenterPitchDegrees - b.CenterPitchDegrees)
    yawOverlap   = yawGap   < (a.HalfYawDegrees   + b.HalfYawDegrees   - PanelSlotPlanner.OverlapEpsilonDegrees)
    pitchOverlap = pitchGap < (a.HalfPitchDegrees + b.HalfPitchDegrees - PanelSlotPlanner.OverlapEpsilonDegrees)
    return yawOverlap && pitchOverlap
```

| 定数（新規） | 値 | 置き場所 | 理由 |
|---|---|---|---|
| `PanelSlotPlanner.OverlapEpsilonDegrees` | `0.5f`（0.5°） | `PanelSlotPlanner` | ぴったり接する配置を「重ならない」と判定する。「1 px も重ならない」を要求すると、隣接候補が全部落ちて選択肢が尽きる |
| `PanelSlotPlanner.MinCandidateDistanceMeters` | `0.5f` | `PanelSlotPlanner` | Quest の快適距離の下限（Depth API の 0.2m に余裕を取る） |
| `PanelSlotPlanner.MaxCandidateDistanceMeters` | `2.0f` | `PanelSlotPlanner` | 快適距離の上限。これを超えると文字が読めない |

#### 3.8.4 候補位置の生成順と選択規則（`PanelSlotPlanner`）

```csharp
namespace Mrocks.App.UI
{
    /// <summary>
    /// 新しいパネルを「表示中のパネルと重ならない位置」に決める（純関数）。設計 03 §3.8.4。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Transform を受け取らない。</b>目の位置・向きと、表示中パネルの視角矩形（<see cref="PanelSlot"/>）だけを入力にする。
    /// これで EditMode で全候補を検証できる（<see cref="PlacementReachability"/> と同じ流儀）。
    /// </para>
    /// </remarks>
    public static class PanelSlotPlanner
    {
        public const float OverlapEpsilonDegrees = 0.5f;
        public const float MinCandidateDistanceMeters = 0.5f;
        public const float MaxCandidateDistanceMeters = 2.0f;

        /// <summary>候補の水平オフセット（度）。この順で試す。§3.8.4</summary>
        public static System.Collections.Generic.IReadOnlyList<float> CandidateYawOffsetsDegrees { get; }

        /// <summary>候補の距離の<b>倍率</b>。希望距離に掛けて使う。この順で試す。</summary>
        /// <remarks>
        /// 既定は <c>{ 1.0, 1.4, 0.85 }</c>。<c>1.0</c> が Phase 1 に対応する。
        /// 掛けた結果は <see cref="MinCandidateDistanceMeters"/>..<see cref="MaxCandidateDistanceMeters"/> でクランプする。
        /// </remarks>
        public static System.Collections.Generic.IReadOnlyList<float> CandidateDistanceMultipliers { get; }

        /// <summary>1 つの候補位置。</summary>
        public readonly struct Candidate
        {
            public float YawOffsetDegrees { get; }
            public float DistanceMeters { get; }
            public UnityEngine.Vector3 Position { get; }
            public UnityEngine.Quaternion Rotation { get; }
        }

        public readonly struct Result
        {
            /// <summary>採用した候補。見つからなければ <see cref="FallbackUsed"/> が true。</summary>
            public Candidate Chosen { get; }
            /// <summary>重ならない候補が見つかったか。</summary>
            public bool Found { get; }
            /// <summary>どの候補も重なったのでフォールバックしたか。</summary>
            public bool FallbackUsed { get; }
            /// <summary>重なった相手の Id（FallbackUsed のときだけ非 null。診断用）。</summary>
            public string OverlappedWith { get; }
        }

        /// <summary>
        /// 重ならない位置を選ぶ。
        /// </summary>
        /// <param name="eyePosition">目の位置。</param>
        /// <param name="eyeForward">目の forward。</param>
        /// <param name="panelWidthMeters">置きたいパネルのワールド幅。</param>
        /// <param name="panelHeightMeters">置きたいパネルのワールド高さ。</param>
        /// <param name="preferredDistanceMeters">希望距離（呼び出し側の既定。例: 確認ダイアログは 0.7m）。</param>
        /// <param name="preferredYawOffsetDegrees">希望の水平オフセット（通常 0 = 正面）。</param>
        /// <param name="occupied">表示中のパネルの視角矩形。</param>
        public static Result Resolve(
            UnityEngine.Vector3 eyePosition,
            UnityEngine.Vector3 eyeForward,
            float panelWidthMeters,
            float panelHeightMeters,
            float preferredDistanceMeters,
            float preferredYawOffsetDegrees,
            System.Collections.Generic.IReadOnlyList<PanelSlot> occupied);
    }
}
```

**候補の生成順（この順で試し、最初に「どの表示中パネルとも重ならない」候補を採用する）:**

```
Phase 1: 希望距離 × 水平オフセット
  distanceMultiplier = 1.0
  yawOffset ∈ { 0, +12, -12, +24, -24, +36, -36 }（度）        ← CandidateYawOffsetsDegrees
  ※ 0 が希望（正面）。左右対称に広げる（右を先にするのは、右手が主入力だから視線も右に寄る）

Phase 2: 距離を変えつつ水平オフセット
  distanceMultiplier ∈ { 1.4, 0.85 }（この順。倍率は CandidateDistanceMultipliers の 1.0 を除いた残り）
  yawOffset ∈ 同じ集合
  ※ 実距離 = Clamp(preferredDistance * multiplier, Min..Max)
  ※ 1.4 を先に試すのは「奥に動かすと視角が小さくなる」ため（手前は視角が増える）

Phase 3: フォールバック
  どの候補も重なる → 「希望距離・希望オフセット」を採用し、FallbackUsed = true
  理由: 「重なるが読める位置」＞「どこにも出さない」。加えて AppRoot がログ警告を 1 回出す
```

**なぜ「Phase 1 で ±12° 刻み」か:**

| 値 | 根拠 |
|---|---|
| 12° | **実測の視角から置いた初期値。** `ToolPanel`（0.45m・幅 0.288m）の半幅は `atan2(0.144, 0.45) ≈ 17.7°`、`ConfirmDialog`（0.7m・幅 0.36m）は `atan2(0.18, 0.7) ≈ 14.4°`。**半幅の和 ≈ 32°** なので、中心を 24° 離せば確実に外れるが、12° 刻みで段階的に試せば「できるだけ正面に近い」位置で済むことが多い（`ToolPanel` は既に左 0.30m に寄っているので中心角が約 -34° で、ダイアログの右端 -14.4° とは既に離れている場合がある）。**候補の採否は `Overlaps` が決める**（この表は「候補をいくつ作るか」の話であり、当たり判定を仮定しない） |
| 36°（最大） | これを超えると「正面の UI」として認識しにくい（Meta の FOV ガイドは視線移動なしで 30° 程度を快適域とする）。**右 36° / 左 36° まで** |
| 1.4 倍 / 0.85 倍 | 0.7m の確認を 0.98m / 0.595m にする。**`MaxCandidateDistanceMeters = 2.0m` でクランプするが、0.7m の確認では 0.98m にしかならない**（`StartupPanel` の 1.5m より手前のまま） |

> **距離を「奥」に動かす候補を主にしない理由:** 奥に動かすと `StartupPanel`（1.5m）の裏に入りやすい。
> Phase 2 で `1.4 倍` を先に試すのは、**手前（0.85 倍）より先に**「視角が小さくなる」方を好むため（覆う面積が減る）。

#### 3.8.5 どの距離でも重ならない場合のフォールバック（詳細）

**採用: 「希望位置に置き、`FallbackUsed = true` を返す。`AppRoot` が 1 回だけログ警告を出す。」**

| 案 | 内容 | 判定 |
|---|---|---|
| **A（採用）** | 希望位置（正面・希望距離）に置く。UI は必ず出る | **採用。** `wants.md` は「警告を発すること」「選択させるウィンドウを表示」を求めており、**出さない選択肢は無い**。「重なるが読める」＞「出ない」 |
| B | 画面の端（左右 60°）へ強制的に逃がす | 却下。視野外に出る可能性があり、ユーザーが気づかない |
| C | 表示中パネルを一時的に隠す | 却下。`StartupPanel` を隠すと「新規 / 読込」の選択ができなくなる（復元確認の背後が消える） |

**実装上の扱い:**

```csharp
// AppRoot.OnConfirmRequested（変更後）
private void OnConfirmRequested(ConfirmReason reason)
{
    if (_palettePanel != null) _palettePanel.SetVisible(false);

    if (_confirmDialog != null)
    {
        _confirmDialog.SetVisible(true);
        _confirmDialog.Show(reason);

        // ★変更: 0.7m 固定をやめ、表示中のパネルと重ならない位置を選ぶ
        PlacePanelAvoidingOverlap(_confirmDialog, 0.7f);
    }

    if (_router != null) _router.SetInputEnabled(false);
    if (_placement != null) _placement.IsEnabled = false;
}
```

#### 3.8.6 `AppRoot` の変更点（`OnConfirmRequested` / `EnterStartupMenu` / `PlaceHandsPanels` / `UIFollow`）

**新しいヘルパを `AppRoot` に 1 つ置く（`PlaceInFront(PanelView, float)` の隣）:**

```csharp
/// <summary>
/// 表示中のパネルと重ならない位置へ置く。設計 03 §3.8。
/// </summary>
/// <param name="panel">置くパネル。</param>
/// <param name="preferredDistance">希望距離（m）。</param>
/// <param name="preferredYawOffsetDegrees">希望の水平オフセット（度）。</param>
private void PlacePanelAvoidingOverlap(
    PanelView panel,
    float preferredDistance,
    float preferredYawOffsetDegrees = 0f)
{
    Transform eye = ResolveEye();                          // 既存の解決（_uiFollow.Eye → CenterEyeAnchor → Camera.main）
    if (eye == null || panel == null) return;

    IReadOnlyList<PanelSlot> occupied = CollectOccupiedSlots(panel);   // ★新規
    PanelSlotPlanner.Result result = PanelSlotPlanner.Resolve(
        eye.position, eye.forward,
        panel.WorldWidthMeters, panel.WorldHeightMeters,   // ★PanelView に追加（§3.8.7）
        preferredDistance, preferredYawOffsetDegrees,
        occupied);

    panel.transform.position = result.Chosen.Position;
    panel.transform.rotation = result.Chosen.Rotation;

    if (result.FallbackUsed && _logOperations)
    {
        Debug.LogWarning(
            $"[MROCKS] パネル '{panel.name}' を重ならない位置に置けませんでした。" +
            $" '{result.OverlappedWith}' と重なります。");
    }
}

/// <summary>表示中のパネルの視角矩形を集める（置こうとしているパネル自身は除く）。</summary>
private IReadOnlyList<PanelSlot> CollectOccupiedSlots(PanelView exclude)
{
    var slots = new List<PanelSlot>(4);
    Transform eye = ResolveEye();
    if (eye == null) return slots;

    void Add(PanelView p)
    {
        if (p == null || p == exclude || !p.IsVisible) return;          // ★「表示中」だけ
        slots.Add(PanelSlot.Create(p.name, eye.position, eye.forward, p.transform.position,
            p.WorldWidthMeters, p.WorldHeightMeters));
    }

    Add(_startupPanel);
    Add(_palettePanel);
    Add(_toolPanel);
    Add(_confirmDialog);
    // StatusBanner は含めない: 視界下 15° のトーストで、ダイアログと重なって当然（§3.8.8）

    return slots;
}

private Transform ResolveEye()
{
    Transform eye = _uiFollow != null ? _uiFollow.Eye : null;
    if (eye == null)
    {
        GameObject anchor = GameObject.Find("/OVRCameraRig/TrackingSpace/CenterEyeAnchor");
        if (anchor != null) eye = anchor.transform;
    }
    if (eye == null && Camera.main != null) eye = Camera.main.transform;
    return eye;
}
```

**各呼び出し元の変更:**

| 呼び出し元 | 現状 | 変更後 | 期待 |
|---|---|---|---|
| `EnterStartupMenu` | `PlaceInFront(_startupPanel, _startupPanelDistance)` | **変えない** | 起動時は他にパネルが無い（`ConfirmDialog` は閉じている） |
| **`PromptRestoreAutosaveIfAny` → `OnConfirmRequested`** | `PlaceInFront(_confirmDialog, 0.7f)` | **`PlacePanelAvoidingOverlap(_confirmDialog, 0.7f)`** | `StartupPanel`（視角 25°）の隣（±12°以上）に出る |
| **`OnConfirmRequested`（編集モードの終了 / 原点再設定）** | 同上 | **同上** | `ToolPanel`（視角 36°）と重ならない位置（`_palettePanel` は既に隠している） |
| `EnterWorldEditing` | `PlaceHandsPanels(_uiFollow.Eye)` | **変えない** | 編集モード進入時は `ConfirmDialog` が閉じている |
| **`UIFollow.Update` の `StartupPanel` 再配置** | `PanelPlacement.NeedsReposition(...)` → `PlaceInFront(DefaultDistance)` | **`PlaceInFront` のまま**（重なり判定を入れない） | 再配置のたびに位置が動くと落ち着かない。**重なり回避は「新しく出すとき」だけ** |
| **`UIFollow` の `StatusBanner`** | `PlaceInFront(BannerDistance, -BannerDropMeters)` | **変えない** | トーストは他のパネルと重なって当然（視界下 15° の短時間表示） |

> **`UIFollow` に重なり回避を入れない理由:** 追従は 0.5 秒ごとに走る。ここに重なり回避を入れると、
> ユーザーが首を振るたびに `StartupPanel` が左右に飛ぶ。**「新しく出すときだけ」**が正しい（要件の「操作によって配置されるウィンドウ」）。
> 編集モードの `ToolPanel` / `BlockPalettePanel` は追従しないので、`ConfirmDialog` を出すときに
> `CollectOccupiedSlots` が現在位置を読めば足りる。

#### 3.8.7 `PanelView` の API 追加

```csharp
// PanelView に足す（既存の PlaceInFront の隣）
/// <summary>このパネルのワールド幅（m）。<c>CanvasRoot.sizeDelta.x * PanelScale</c>。</summary>
public float WorldWidthMeters { get; }

/// <summary>このパネルのワールド高さ（m）。</summary>
public float WorldHeightMeters { get; }
```

**計算式:** `WorldWidthMeters => CanvasRoot.sizeDelta.x * PanelScale`。`CanvasRoot` を触るので `PrepareCanvas()` 済みが前提
（`SetCanvasSize` の後）。**`PanelScale` は `protected` なので、幅の計算は `PanelView` の中で行う**（サブクラスに計算を書かせない）。

| パネル | `PanelWidth(px)` | `PanelScale` | ワールド幅 | 実測（`findings.md` §27.1）との一致 |
|---|---|---|---|---|
| `StartupPanel` | 480 | 0.0014 | **0.672m** | 0.48m と書かれているが**実装は 0.672m**。実装を正とする |
| `ConfirmDialog` | 400 | 0.0009 | **0.36m** | 一致 |
| `ToolPanel` | 480 | 0.0006 | **0.288m** | 0.29m と一致 |
| `BlockPalettePanel` | 480 | 0.0006 | **0.288m** | 0.29m と一致 |
| `StatusBanner` | 600 | 0.0006 | **0.36m** | 一致 |

> **`findings.md` の「StartupPanel 0.48m 幅」は誤り。** `StartupPanelView.PanelScale = 0.0014f`（実測）で 480px × 0.0014 = **0.672m**。
> 実装を正とする（`00-index.md` §5.6 に記録する）。

#### 3.8.8 なぜ `StatusBanner` を重なり判定に含めないか

| 理由 | 内容 |
|---|---|
| 位置が固定 | 視界下 15°（`UIFollow.BannerDropMeters = 0.28m` / 1.2m）。パネルの中心より**十分下**にあり、上下角で重なりにくい |
| 短命 | 3 秒保持 + 0.35 秒フェード（`StatusBannerView.HoldSeconds` / `FadeSeconds`）。重なっても一瞬 |
| トーストは「邪魔しない」ことが役目 | トーストのせいで確認ダイアログが左右に飛ぶのは本末転倒 |

> **ただし `PanelSlot` の上下角で自然に除外される。** `StatusBanner` の中心は目線から 0.28m 下、距離 1.2m なので
> `centerPitch ≈ -13°`、半高 ≈ 1.4°。`ConfirmDialog`（0.7m・中心 -0.05m・半高 9°）とは `pitchGap ≈ 8.8° < 1.4 + 9 = 10.4°` で**重なる判定になる**。
> → **明示的に除外する**（`CollectOccupiedSlots` に含めない）。上の「重ならない」は偶然に頼らない。

#### 3.8.9 既存テストへの影響（`PanelPlacementTests`）

**`Assets/Mrocks/Tests/EditMode/PanelPlacementTests.cs`（13 件）:**

| テスト | 期待 | 影響 | 対処 |
|---|---|---|---|
| `PlaceInFront_PutsPanel_AtDefaultDistance` | 1.5m | **なし**（`PlaceInFront` のシグネチャを変えない） | そのまま |
| `PlaceInFront_AppliesYOffset` | -0.05m | **なし** | そのまま |
| `PlaceInFront_RespectsCustomDistance` | 0.6m | **なし** | そのまま |
| `PlaceInFront_FacesTheEye` | 正対 | **なし** | そのまま |
| `PlaceInFront_IsHorizontal_EvenWhenEyeLooksDown` / `..._Up` | 垂直 | **なし** | そのまま |
| `PlaceInFront_IsWithin30Degrees_ForYawRotation` | 正面 0° | **なし** | そのまま |
| `HorizontalForward_FallsBackToWorldZ_WhenLookingStraightUp` | +Z | **なし**（`PanelSlot.Create` も同じ関数を使う） | そのまま |
| `NeedsReposition_*` / `AngleFromView_*` | 再配置判定 | **なし** | そのまま |
| `PlaceInFront_IgnoresNullArguments` | 例外なし | **なし** | そのまま |

**→ `PanelPlacementTests` は 1 件も変更しない。** 新規クラスを 2 つ足す:

| 新規テスト | 件数の目安 | 内容 |
|---|---|---|
| `PanelSlotTests` | 8 | 視角の計算（正面・左右・上下） / `Overlaps` の境界（`OverlapEpsilonDegrees`）/ 真後ろは重ならない / 幅 0 で例外なし |
| `PanelSlotPlannerTests` | 12 | Phase 1 で正面が空いていれば正面 / `StartupPanel` があるときに ±12° へ逃げる / `ToolPanel` があるときに右へ逃げる / Phase 2 で距離を変える / 全部埋まったらフォールバック / 候補の順序が固定 |

**PlayMode:** `SceneSmokeTests` に 1 件追加 — `RestoreAutosaveDialog_DoesNotOverlapStartupPanel`（`PanelSlot.Overlaps` で検証）。

#### 3.8.10 不変条件（§7 に追記）

| ID | 不変条件 |
|---|---|
| **I35** | 新しく表示するパネルは、**表示中のパネルのいずれとも視角矩形が重ならない**位置に置かれる（フォールバック時を除く） |
| **I36** | `PanelSlotPlanner.Resolve` は候補を **Phase 1（希望距離 × 水平オフセット）→ Phase 2（距離変更）→ Phase 3（フォールバック）** の順で試す |
| **I37** | `PanelSlot.Overlaps` は `DistanceMeters <= 0.01` のパネルと**重ならない**（目の後ろ・真横） |
| **I38** | `StatusBanner` は重なり判定の対象に含めない（トーストは重なって当然） |
| **I39** | `UIFollow` の自動再配置は重なり回避を行わない（新しく出すときだけ） |
| **I40** | フォールバックしたときは `LogWarning` を **1 回だけ**出す（毎フレーム出さない） |

### 3.9 「Z 軸を正面に」の適用とトースト（Phase 24）

`02` §2.5 の決定を UI/App 層から見た手順。**`GridYaw`（Core）が判断し、`AppRoot` が副作用を行う。**

#### 3.9.1 `AppRoot` の処理順

```
ToolPanelView.YawAlignRequested
  → AppRoot.RequestAlignYaw()
        blockCount = _session?.World?.BlockCount ?? 0
        blockCount == 0 → ApplyYawAlign()（確認なし）
        それ以外       → _stateMachine.RequestAlignYaw()   → 確認ダイアログ
  → （承認）AppStateMachine.YawAlignApproved
  → AppRoot.OnYawAlignApproved() → ApplyYawAlign()

ApplyYawAlign():
  1. eye = ResolveEye()                       ← 既存の 3 段構え（UIFollow → CenterEyeAnchor → Camera.main）
     eye == null → ShowToast("正面の向きが取れません。") / return
  2. float previousYaw = _session.World.Frame.YawDegrees
  3. bool applied = GridYaw.AlignWorld(_session.World, eye.forward, out outcome, out yaw)
  4. applied == false:
       outcome == DegenerateForward → ShowToast("正面の向きが取れません。水平方向を向いてから押してください。")
       outcome == AlreadyAligned    → ShowToast("Z 軸は既に正面を向いています。")
       その他                        → ShowToast("Z 軸を合わせられませんでした。")
       return（★world も dirty も触らない）
  5. applied == true:
       _session.NotifyWorldMutated()            ← I55
       _worldRenderer.Render(_session.World)    ← 全描画が追随（§3.9.2）
       UpdateDirtyBadge()
       float delta = GridYaw.DeltaDegrees(previousYaw, yaw)
       ShowToast($"Z 軸を正面に合わせました（回転 {delta:+0.0;-0.0;0.0}°）")
       Log($"Z 軸を正面に合わせました: yaw {previousYaw:0.0}° → {yaw:0.0}° " +
           $"origin={_session.World.Frame.Origin} blocks={_session.World.BlockCount}")
```

- **`NotifyWorldMutated` を `Render` より先に呼ぶ。** `UpdateDirtyBadge` が
  `DirtyChanged` 経由で走るため、**バッジと描画が同じ状態を見る**順序にする。
- **`Render` だけ呼び、`RefreshFrame` は呼ばない。** `Render` は内部で
  `ApplyFrameDecorations` を呼ぶので、重ねると `GridLineRenderer.Rebuild` が 2 回走る
  （`OnOriginResetApproved` は既存の重複。新規経路では真似しない）。
- **例外を外へ出さない。** `GridYaw.AlignWorld` は `world == null` でも投げない（`02` §2.5.2）。
  `Render` は既に「グリッドの失敗でブロック描画を止めない」防御を持つ（`findings.md` §22）。

#### 3.9.2 何が追随し、何が追随しないか（実測）

| 対象 | `YawDegrees` の変更に追随するか | 根拠 |
|---|---|---|
| ブロックの Transform（位置・回転） | **追随する** | `WorldRenderPlanner.Build` が `CellCenterToWorld` + `Quaternion.Euler(0, yaw, 0)` |
| グリッド線の Transform | **追随する** | `GridLineRenderer.RebuildInternal` の `transform.rotation` |
| グリッド線の**クリップ形状** | **追随しない（`02` §2.5.7 のバグ）** | ポリゴンの指紋だけを見ており、`YawDegrees` を見ていない |
| 原点マーカー | **追随する** | `OriginMarkerRenderer.Rebuild` の `transform.rotation` |
| 配置プレビュー | **追随する**（次フレーム） | `BlockPreviewVisual.ShowPlacement` が `frame.YawDegrees` を読む |
| 持ち手プレビュー | **追随しない（意図的）** | `t.rotation = Quaternion.identity`（手元の箱は世界の向きに依らない） |
| 削除ハイライト | **追随する**（次フレーム） | `DeleteHighlightPlanner` が `Quaternion.Euler(0, yaw, 0)` |
| 配置先セルの計算 | **追随する**（次フレーム） | `BlockPlacementController` が毎フレーム `_session.World.Frame` を読む |

> **「プレビューが古い向きで残る」ことは無い。** `BlockPlacementController.Update` が
> **毎フレーム `_session.World.Frame` を読み直す**（L257）ので、`ApplyYawAlign` の直後のフレームで
> 新しい yaw が使われる。`Render` を待たない。
>
> **唯一の要注意はグリッドのクリップ形状**（`02` §2.5.7）。**`GridLineRenderer` の修正を
> 同じコミットに含めること。** 別コミットにすると「yaw を変えるとグリッドが床からずれる」状態が
> 一時的に存在する。

#### 3.9.3 トースト文言（`StatusBanner` 経由）

| `YawAlignOutcome` | トースト | 備考 |
|---|---|---|
| `Applied` | `Z 軸を正面に合わせました（回転 +37.5°）` | **符号付き 0.1° 精度**（`{delta:+0.0;-0.0;0.0}`）。`180°` を超える差は `DeltaDegrees` が最短側へ畳むので `±180` に収まる |
| `AlreadyAligned` | `Z 軸は既に正面を向いています。` | 何も起きていないことを伝える（無反応にしない） |
| `DegenerateForward` | `正面の向きが取れません。水平方向を向いてから押してください。` | **次の行動を書く**（`OcclusionModeLabel` の「この環境では使えません」と同じ方針） |
| `NoWorld` | （出さない。`Log` のみ） | 編集モード外では到達しない |

- **回転角を出す理由:** 「思ったより回った / 回らなかった」を**数値で確認できる**ようにする。
  軸合わせは取り消せないので、**結果を定量的に返す**ことに意味がある。
- **`+0.0°` を出さない:** `Applied` は `!IsSameYaw` のときだけ到達するので、`|delta| > 0.1°` が保証される。
- `Log` は `Log(string)`（既存のヘルパ）を使う。**`Debug.Log` を直接呼ばない**（テストで観測できるように）。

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
| `AlignYaw`（Phase 24） | 「Z 軸を正面に合わせます。\n置いたブロックは回転して動きます。\n元に戻すボタンはありません。」 | `実行` | **なし（2 択）** | あり |
| `RestoreAutosave` | 「前回の未保存の変更が自動保存されています。\n復元して編集を続けますか？\n「復元しない」を選ぶと破棄されます。」 | `復元する` | `復元しない` | あり |

**文言はすべて `ConfirmDialogView` に集約する。** 呼び出し側（`AppRoot`）は理由だけを渡す。
`PrimaryLabelFor` / `SecondaryLabelFor` / `MessageFor` / `HasSecondaryButton` は**すべて網羅 switch 式**で、
既定ラベルを書かない（理由を増やすと CS8509 でコンパイルが止まる。`01` §2.2.1 / §3.7）。

> **副ボタンの有無:** `ResetOrigin` と `AlignYaw` だけが副ボタンを出さない（`HasSecondaryButton(...)  == false`）。
> `RestoreAutosave` は「復元する / 復元しない」の 2 択だが、**両方とも意思表示**なので副ボタンを出す
> （`Cancel` は「何もしない = ファイルを残す」で、`復元しない` とは別物）。

> **`AlignYaw` の文言で「ブロックは回転して動きます」と書く理由（Phase 24）:**
> 「セル座標は変わりません」だけだと**ユーザーは「何も動かない」と誤解する**。
> 実際には `Origin` からの距離に比例して動く（90° で 5m 先のブロックは 7.07m 動く。`02` §2.5.5 / 例 8）。
> **「データは変わらないが、見た目は動く」を短く伝える**必要がある。
> これは `ResetOrigin` の「ブロックは最大 0.25m 移動します」と対になる説明である。
>
> **文言を 3 行（72px）に抑える理由:** `ConfirmDialogView` のメッセージ欄は
> `PlaceTop(20, 92)`（幅 360px / 20pt）で、**日本語 18 文字 ≒ 1 行、24px 行高で最大 3.8 行**。
> `ResetOrigin` の文言（16 文字 + 28 文字 = 3 行 / 72px）と同じに収める。
> **「元に戻すボタンはありません」を入れるのは、取り消せないことが実行前に分かるようにするため。**

> **1 つの理由に 2 つの文言を書かない:** `AlignYaw` の文言は
> **「いま向いている方向」を使う**。`HMD` という略語は `wants.md` にはあるが、
> エンドユーザー向けの `manual.md` では使っていない（§`manual` の用語と揃える）。
> **設計書の要求文は「HMD」、UI の文言は「向いている方向」**と書き分ける。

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
| **I30** | `PlacementTargetKind.Air` は生成されない（`Resolve` のどの経路も返さない） |
| **I31** | 床ポリゴンの外にあるセルは、既存ブロックに面で接していなければ `NotPlaceable` |
| **I32** | 既存ブロックに辺・頂点だけで接するセルは `NotPlaceable`（面で接する 6 方向のみ許可） |
| **I33** | 床が `Fallback` のときは ±10m の正方形の内側が「床の内側」になる（配置を禁止しない） |
| **I34** | `PlacementReachability.Evaluate` は例外を投げない（`floor == null` は全拒否、`blocks == null` は空） |
| **I35** | 新しく表示するパネルは、表示中のパネルのいずれとも視角矩形が重ならない位置に置かれる（フォールバック時を除く） |
| **I36** | `PanelSlotPlanner.Resolve` は Phase 1（希望距離 × 水平オフセット）→ Phase 2（距離変更）→ Phase 3（フォールバック）の順で試す |
| **I37** | `PanelSlot.Overlaps` は `DistanceMeters <= 0.01` のパネルと重ならない |
| **I38** | `StatusBanner` は重なり判定の対象に含めない |
| **I39** | `UIFollow` の自動再配置は重なり回避を行わない（新しく出すときだけ） |
| **I40** | パネルのフォールバックは `LogWarning` を 1 回だけ出す（毎フレーム出さない） |
| **I41** | グリッドのメッシュは**床ポリゴンの指紋が変わったときだけ**作り直す。**原点の変更では作り直さない。`YawDegrees` の変更では、床ポリゴンがあるときだけ作り直す**（★Phase 24 で後半を追加。`02` §2.5.7） |
| **I42** | グリッドのクリップで線が 0 本になっても正常（例外を投げない・トーストを出さない） |
| **I43** | `GridLineClipper` は入出力とも**フレームローカル**（原点・yaw は Transform が表現する） |
| **I44** | `IFloorSurfaceProvider.Current` は **null を返さない**（未検出でも `FloorRegion.Fallback` を返す） |
| **I45** | 床の状態が `Fallback` / `Unavailable` のときのトーストは**初回だけ**（毎フレーム出さない） |
| **I46**（Phase 23） | **`FloorSurfaceService` / `IFloorSurfaceProvider` / `WorldRenderer` は `GridFrame.Origin` を書かない。** `Origin` を書くのは `AppRoot.CreateNewWorld` / `GridRebase.RebaseWorld` / 読込の復元の 3 か所だけ。**床が検出されてもワールドは上下しない** |
| **I47**（Phase 23） | **`GridFrame.Origin.y` は「検出した床の高さ」。** 未検出（`FloorRegion.Fallback`）なら `0`。非有限値は `0` に落とす（`AtFeetOnFloor` の `SanitizeHeight`） |
| **I48**（Phase 23） | **`GridRebase.RebaseWorld` は `newOrigin.y` を保持する**（`0` に落とさない）。`delta.Y = Quantize(oldY - newY)` を全ブロックに一様に適用する |
| **I49**（Phase 23） | **`GridSnapper.SnapMinCell` の `clampToFloor` の基準は `frame.Origin.y`（フレームローカル y=0）。** `FloorRegion.HeightMeters` を参照しない |
| **I50**（Phase 23） | **`BlockPlacementPlanner.Resolve` の「床平面」は `frame.Origin.y`。** `0f` をハードコードしない（`Origin.y == 0` の部屋では区別できないので、テストで `Origin.y != 0` を通す） |
| **I51**（Phase 24） | **「Z 軸を正面に」は `Frame.YawDegrees` だけを書き換える。`Frame.Origin` と `Blocks[].Cell` を 1 つも変えない**（`GridYaw.AlignWorld` にブロックのループが無い）。**原点再設定とは意味が逆**（`02` §2.5.5） |
| **I52**（Phase 24） | **yaw は `GridYaw.TryFromForward` / `Atan2(h.x, h.z)` で求める。`Quaternion.Euler(0, yaw, 0) * Vector3.forward` が元の水平 forward に一致する**（符号の意味論的固定） |
| **I53**（Phase 24） | **水平から `MaxTiltFromHorizontalDegrees`（80°）を超える / 非有限値の forward では yaw を変えない**（`DegenerateForward`。取り返しのつかない変更をしない） |
| **I54**（Phase 24） | **既に同じ向き（`SameYawEpsilonDegrees = 0.1°` 以内）なら何も書かない**（`AlignWorld` が `false`）→ 呼び出し側は `NotifyWorldMutated` を呼ばない → **`IsDirty` が変わらない** |
| **I55**（Phase 24） | **yaw が実際に変わったら `NotifyWorldMutated` を呼ぶ**（`YawDegrees` は指紋に含まれ、**保存される値**なので未保存として扱う。`02` §2.5.6） |
| **I56**（Phase 24） | **`GridRebase.RebaseCell` の yaw 変化の拒否（`ArgumentException`）は維持する。**`AlignWorld` は `GridRebase` を通らない別経路（`02` §2.5.9） |
| **I57**（Phase 24） | **`ConfirmReason.AlignYaw` は「実行 / キャンセル」の 2 択。**`ConfirmResponsePlanner.Resolve` は `ApproveAlignYaw` か `None` か `Cancel` を返し、**`SaveAndContinue` / `DiscardAndContinue` に落ちない**（B-1 の再発防止） |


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
| **IU11** | **床の検出が実機でしか検証できない** | Simulator は `MRUK.prefab` の `DataSource: 2`（`DeviceWithPrefabFallback`）で Prefab のサンプル部屋に落ちる。**実機の Space Setup が返す床の輪郭でしか「クリップが正しい」「配置制限が体感で妥当」を判定できない**（`01` H9） |
| **IU12** | **`MRUK.IsSupported` が SDK に存在しない** | `findings.md` §27.4 と公式ドキュメントは `MRUK.IsSupported` を推奨しているが、`com.meta.xr.mrutilitykit@26f06c35cd18` を `grep` して **0 件**。`MRUK.Instance != null` で代用している（`01` §5.8.3）。SDK 更新で追加されたら差し替える |
| **IU13** | **`MRUK.EnableWorldLock = false` の副作用が未計測** | 長時間セッションのドリフト量が実機でしか測れない（`01` H10）。「原点を再設定」で対処できる設計だが、頻度が高すぎるなら再検討する |
| **IU14** | **パネルの候補角度（±12° 刻み）は実測値に基づく初期値** | `ToolPanel` の視角 36° / `ConfirmDialog` 29° から逆算したが、**実機で見て「読みやすい / 遠すぎる」を調整する前提**。定数は `PanelSlotPlanner.CandidateYawOffsetsDegrees` の 1 か所 |
| **IU15** | **`StartupPanel` のワールド幅がドキュメントと実装で違う** | `findings.md` §27.1 は「0.48m 幅」としているが、実装は `480px × 0.0014 = 0.672m`。**実装を正**とした（§3.8.7）。パネルの寸法表（`03` §3.2）も「0.67×0.59m」と書いており、こちらが正しい |
| **IU16** | **`PanelView.WorldWidthMeters` は `PrepareCanvas` 後でなければ正しくない** | `CanvasRoot.sizeDelta` を読むので、`SetCanvasSize` より前に呼ぶと 0 になる。`PlacePanelAvoidingOverlap` は `SetVisible(true)` の後（= `EnsureBuilt` → `BuildUi` → `SetCanvasSize` の後）に呼ぶ順序を守る |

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
