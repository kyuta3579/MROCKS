# 03 — 入力抽象 / UI / オクルージョン / 未保存警告 / Web 調査詳細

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

### 1.5 ルーター（複数レイの調停）

```csharp
namespace Mrocks.App.Interaction
{
    /// 右手コントローラーと右手ハンドの 2 本を束ね、
    /// 「現在アクティブな 1 本」だけを配置に使う。
    public sealed class BlockRayRouter : UnityEngine.MonoBehaviour
    {
        [UnityEngine.SerializeField] private IsdkBlockRaySource[] _rightHandSources;
        [UnityEngine.SerializeField] private IsdkBlockRaySource[] _leftHandSources;
        [UnityEngine.SerializeField] private bool _isInputEnabled = true;

        public Mrocks.Core.Contracts.IBlockRaySource ActivePrimary { get; private set; }
        public Mrocks.Core.Contracts.IBlockRaySource ActiveSecondary { get; private set; }

        public void SetInputEnabled(bool enabled);  // InputFocusLost で false にする
    }
}
```

**選択規則（一意に決める）:**

| 順位 | 条件 | 採用 |
|---|---|---|
| 1 | `IsAvailable == true` かつ `RayInteractor.State != Disabled` かつ **最後にトリガー/移動があった** | その source |
| 2 | 両方 `IsAvailable` なら **直近 0.3 秒でレイの向きが変化したほう**（ハンドとコントローラーを同時に持てる構成のため） | 動いたほう |
| 3 | どちらも動かない | 前回の `ActivePrimary` を維持 |
| 4 | どちらも `IsAvailable == false` | `null`（配置できない。UI に「手をかざしてください」） |

> Quest 3 は「コントローラーとハンドの同時使用」が既定で無効（`OculusProjectConfig.asset` の `handTrackingSupport: 1` = ControllersAndHands だが、`OVRManager.SimultaneousHandsAndControllersEnabled: 0`）。実質どちらか一方なので、規則 1 で足りる。規則 2 は将来の同時使用に備えた保険。

左手は**ブロック配置に使わない**（要件は「右手位置にそのブロックが表示され」= 右手が配置の主）。左手は UI 操作専用。

### 1.6 配置フロー（1 フレーム）

```
1. BlockRayRouter が ActivePrimary を決定
2. ActivePrimary == null → プレビュー非表示、終了
3. ActivePrimary.IsOverUI == true → プレビュー非表示（UI 操作を優先）、終了
4. RaycastHit を取得:
     a. Physics.Raycast(ray, out hit, maxDistance, blockLayerMask | defaultLayer)    … 既存ブロック/床
     b. 当たらなければ「レイ上で Y=0 平面と交差する点」を仮ヒットとする（床）
     c. それも無ければ「レイ上 origin + forward * 3.0m」を仮ヒットとする（空中配置）
5. cell = GridSnapper.SnapMinCell(Frame, hitPoint, clampToFloor: true)
6. BlockPreviewVisual.Show(Frame, cell, currentSize, currentColor, currentAlpha)
7. ActivePrimary.ConsumeTrigger() == true →
     BlockPlacementController.TryPlace(cell)   … セル重複チェック → WorldSession.TryAddBlock
8. 成功でプレビューを次セルへ（同じフレームでは動かさない。次フレームで再計算）
```

**仮ヒットのフォールバックが必要な理由:** `wants.md` は「任意のサイズの直方体を配置」「現実空間上に指定した長さの直方体を配置」であり、「空中に浮かべる」ことを禁止していない。床だけに限定すると要件を狭める。ただし既定は床（`Y=0` 平面）優先とし、レイが上を向いているときだけ空中へ置ける。

### 1.7 「ユーザーの右手位置にそのブロックが表示され」の実装

`wants.md` の原文: 「配置する直方体を設定すると、ユーザーの右手位置にそのブロックが表示され、それを、ユーザーの位置を原点として、0.5m刻みで配置することが出来ます」

読み方は 2 通りある。

| 解釈 | 実装 |
|---|---|
| (A) ブロックの**プレビューが右手に追従**し、トリガーでグリッドに確定配置される | `BlockPreviewVisual` を「右手（`RayInteractor` の原点 + forward × 0.3m）に保持し、レイがグリッドを指したらそのセルへ移動する」2 段階表示にする |
| (B) ブロックが右手の位置にそのまま現れ、その位置がスナップされる | レイを使わない。手の位置をスナップする |

**採用: (A) を基本にし、右手の近くに常時「持ち手プレビュー」を出す。**

```
右手に常時表示（持ち手プレビュー）:
  position = rayOrigin + forward * 0.30m
  scale    = size * 0.5
  material = 半透明（α 0.5）+ 発光
  → 「設定すると右手位置にブロックが表示される」を直接満たす

レイがグリッド上を指したら（配置プレビュー）:
  position = Frame.CellCenterToWorld(snapCell, size)
  material = 半透明（α 0.35）+ 輪郭線
  → 「0.5m 刻みで配置する」を満たす

トリガー時:
  配置プレビューのセルに確定配置
```

- **持ち手プレビューは必ず出す**（右手が下がっていてレイがグリッドを指していない場合でも「右手にブロックがある」状態を保つ）。
- レイがグリッドを指していない（空を向いている）ときは **持ち手プレビューのみ** 表示し、トリガーは無効。UI に「0.5m グリッドを指してください」と出す。
- **設計判断:** (B) のみだと「0.5m 刻みで配置」と「右手位置」が同時に成立しない（手は 0.5m グリッド上に無い）。(A) の 2 段階表示なら両方を満たせる。**この解釈は `00-index.md` Q9 として要確認に追加する。**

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
    /// OVRManager を直接触らない（asmdef の参照に Oculus.VR が無い）。
    public sealed class InputFocusGate : UnityEngine.MonoBehaviour
    {
        [UnityEngine.SerializeField, Oculus.Interaction.Interface(typeof(Mrocks.Platform.IAppLifecycleSource))]
        private UnityEngine.Object _lifecycleSource;

        [UnityEngine.SerializeField] private BlockRayRouter _router;
        [UnityEngine.SerializeField] private GameObject[] _inputVisualRoots;   // 手/コントローラーの見た目

        private Mrocks.Platform.IAppLifecycleSource _source;

        // InputFocusLost  → router.SetInputEnabled(false);  visuals SetActive(false)
        // InputFocusAcquired → router.SetInputEnabled(true); visuals SetActive(true)
        // Paused           → 同上（false 側）
        // Resumed          → 同上（true 側）
    }
}
```

**設計判断:** `MROCKS.App` は `Oculus.VR` を参照しない。`OVRManager` に触るのは `MROCKS.Platform.Quest` の中だけ。これにより visionOS 実装を追加するとき `InputFocusGate` は無変更で済む。

---

## 3. UI 設計

### 3.1 流用する既存資産（実測）

| 資産 | 内容 | 流用方法 |
|---|---|---|
| `UIContainer`（シーン root） | `Rigidbody`( kinematic, useGravity 0 ) + `Grabbable` + `SphereCollider`(radius 0.1, isTrigger) | **`ToolPanel` の親**として流用。`_throwWhenUnselected` を `0` に変更 |
| `EmptyUIBackplateWithCanvas.prefab`（`Assets/InteractionSDK/`, guid `7895d74dfbeec4ffe9def86b93d8be97`） | `ISDK_PokeInteraction` / `ISDK_PokeCanvasInteraction` / `ISDK_RayCanvasInteraction` の 3 系統。`PointableCanvas` + `PokeInteractable` + `RayInteractable` + `PlaneSurface` | **全パネルの土台**。中身（Canvas の子）だけ差し替える |
| `Pointable Canvas Module`（シーン root） | `PointableCanvasModule` + `EventSystem` | そのまま。**シーンに 1 つだけ**という制約（W9）を守る |
| `PrimaryButton_IconAndLabel_UnityUIButton.prefab` | ボタンの見た目 | パレットのボタンに流用 |

**`UIContainer` の `_throwWhenUnselected: 1` を 0 にする理由:** 投げると UI が行方不明になり、`wants.md` の「画面遷移」「設定操作」が成立しなくなる。`Grabbable` で掴んで動かせることは維持する。

### 3.2 パネル一覧

| パネル | 表示状態 | 寸法（Canvas px → world） | 内容 |
|---|---|---|---|
| `StartupPanel` | `StartupMenu` | 480×420 px, scale 0.0005 → 0.24×0.21 m | タイトル、`新規作成`、`保存済みを読み込む`（一覧）、`終了`、エラー表示 |
| `BlockPalettePanel` | `WorldEditing` | 480×360 px, scale 0.0005 → 0.24×0.18 m | 9 色スウォッチ（3×3）、サイズ X/Y/Z の 3 行（6 段階）、透明度スライダー |
| `ToolPanel` | `WorldEditing` | 480×520 px, scale 0.0005 → 0.24×0.26 m | `グリッド表示` トグル、`原点を再設定`、`保存`、`編集モードを終了`、`終了` |
| `ConfirmDialog` | `Confirming` | 400×240 px, scale 0.0006 → 0.24×0.144 m | メッセージ、`保存して続行`、`破棄して続行`、`キャンセル` |
| `StatusBanner` | 常駐 | 600×80 px, scale 0.0005 → 0.30×0.04 m | トースト。3 秒でフェード |

> 寸法は「`Canvas` の `RectTransform` を 480×720 / scale 0.0005 にする」という Meta 公式の推奨値（W9 の Pokeable UI 手順）に合わせた。0.24m 幅はパレットとして指で押せるサイズ。

### 3.3 パレットの UI 構成（`wants.md` の操作要件を 1 画面に集約）

```
BlockPalettePanel (EmptyUIBackplateWithCanvas ベース)
└── Canvas (World Space, 480x360, scale 0.0005)
    ├── Header "[MROCKS] ブロック"
    ├── ColorGrid (GridLayoutGroup 3x3)
    │   └── ColorSwatchButton x9   ← BlockColorId 順
    ├── SizeRows (VerticalLayoutGroup)
    │   ├── "X" + SegmentedControl(0.5/1.0/1.5/2.0/2.5/3.0)  ← 6 個の Toggle
    │   ├── "Y" + SegmentedControl(...)
    │   └── "Z" + SegmentedControl(...)
    ├── AlphaRow
    │   ├── Label "透明度"
    │   ├── Slider (0..100, step 1)   ← uGUI Slider は Poke でドラッグ可
    │   └── ValueText "60%"
    └── PreviewSwatch  （選択中の色 × 透明度の見本）
```

- `ColorSwatchButton` は `Button` + `Image`。押下で `BlockPaletteView.SelectedColorId`（= `BlockColorId`）を更新する。選択状態は `BlockPaletteView` が保持し、`BlockPlacementController` が `BlockData` を組み立てるときに読む。
- `SegmentedControl` は `Toggle` の `ToggleGroup`。**6 段階しかないので Slider は使わない**（0.5m 刻みを強制するため）。
- `Slider` は uGUI 標準。`PointableCanvas` 経由で `PokeInteractor` のドラッグが届く。
- **値の正典は `BlockSpec`。** 選択肢の生成は `for (int i = BlockSpec.MinCellsPerAxis; i <= BlockSpec.MaxCellsPerAxis; i++)` で行い、リテラルを書かない。

### 3.4 `ToolPanel` の UI 構成

```
ToolPanel (= UIContainer の子)
└── EmptyUIBackplateWithCanvas
    └── Canvas
        ├── "グリッド表示"  [Toggle]           → GridLineRenderer.SetVisible(bool)
        ├── "原点を再設定"  [Button]           → OriginResetController.Request()
        ├── "保存"          [Button]           → AppRoot.RequestSave()
        ├── "編集モードを終了" [Button]         → AppRoot.RequestLeaveWorld()
        └── "終了"          [Button]           → AppRoot.RequestQuit()
```

**「原点を再設定」は破壊的操作なので確認を挟む:** 押下 → `ConfirmDialog`（「原点を現在位置に設定し直します。ブロックは最大 0.25m 移動します。よろしいですか？」）。`Confirming` の `ConfirmReason` に `ResetOrigin` を追加する。

### 3.5 `StartupPanel` の UI 構成

```
StartupPanel
└── EmptyUIBackplateWithCanvas
    └── Canvas (480x420)
        ├── Title "MROCKS"
        ├── "新規にワールドを作成"  [Button]
        ├── "保存済みのワールドを読み込む"  [Section]
        │   └── ScrollRect > 一覧（WorldSummary ごとに Button）
        │       └── 各項目: "World 1   2026-11-28 17:30   ブロック 12 個"
        ├── "終了"  [Button]
        └── ErrorText （StatusBanner と別。パネル内に出す）
```

- 一覧が空のときは `新規作成` を強調し、一覧ラベルに「保存済みのワールドはありません」。
- ワールド数が 0 件でも `終了` は常に出す。

### 3.6 パネルの配置（`PanelPlacement`）

```csharp
namespace Mrocks.App.UI
{
    public static class PanelPlacement
    {
        /// ユーザーの目の前に配置する。距離は m。
        /// 目線の高さは CenterEyeAnchor の Y を使い、パネル中心を目線 - 0.05m に置く。
        public static void PlaceInFront(Transform panel, Transform eye, float distance = 1.5f, float yOffset = -0.05f)
        {
            Vector3 forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            panel.position = eye.position + forward * distance + Vector3.up * yOffset;
            panel.rotation = Quaternion.LookRotation(forward, Vector3.up);
        }
    }
}
```

- 起動時・読込完了時に `PlaceInFront(1.5m)`。
- `StartupPanel` は**ユーザーが振り向いたら追従**する（`StartupMenu` 中のみ、0.5 秒スロットルで「目線との角度が 50° を超えたら再配置」）。
- 編集モード中は追従しない（勝手に動くと作業の邪魔）。

> `wants.md`「ユーザーの目の前へ表示します」を満たす。1.5m は Quest の推奨 UI 距離（0.5–2.0m）内。

### 3.7 入力の競合解決

| 競合 | 解決 |
|---|---|
| レイが UI の上にある | `IsOverUI == true` ならブロック配置しない（§1.6 手順 3）。UI は `PointableCanvas` が処理 |
| Poke 中にレイで配置 | `PokeInteractor` が選択中の間は `BlockRayRouter` が配置を止める（`AnyPokeSelecting` を監視） |
| 確認ダイアログ表示中 | `Confirming` 中は `BlockRayRouter.SetInputEnabled(false)`（ダイアログのボタンだけ Poke/Ray で操作可能にするため、ダイアログ自身の `PointableCanvas` は残す） |
| フォーカス喪失中 | `InputFocusGate` が全入力を止める（§2） |

---

## 4. オクルージョン

### 4.1 決定事項の再掲（詳細は `01-architecture.md` §5）

| 項目 | 決定 |
|---|---|
| Quest の遮蔽 | **`Meta.XR.EnvironmentDepth.EnvironmentDepthManager` 一本**。シーン既存インスタンス（`_occlusionShadersMode: 2` = SoftOcclusion）をそのまま使う |
| `AROcclusionFeature` | **有効のまま維持**（`m_enabled: 1` / Android）。これは `MetaOpenXROcclusionSubsystem` の供給元であり、`EnvironmentDepthManager` の下位依存。無効化すると `EnvironmentDepthManager.IsSupported` が false になる |
| 追加禁止 | `AROcclusionManager` / `ARShaderOcclusion` コンポーネント（AR Foundation 側の二重管理） |
| `RemoveHands` | **`false` 固定。** `true` は「深度から手を除去して CG 手メッシュで置き換える」機能で、`wants.md` の禁止事項そのもの |
| Simulator | depth 非供給を正常系として扱う。`IsSupported == false` で例外なく動作 |
| visionOS | 別 provider（ARKit シーン再構成 + `OcclusionMaterial`）。MVP 対象外 |

### 4.2 初期化シーケンス

```
AppRoot.Awake
  └ PlatformServices.Awake
       ├ OcclusionProvider = PlatformServices が解決した IOcclusionProvider
       └ OcclusionProvider.TryEnable(Soft)
            ├ IsSupported == false → 警告ログ1回、"Occlusion unavailable" を DebugOverlay に出す
            └ IsSupported == true  → _depthManager.enabled = true
                                      → コルーチンで IsDepthAvailable を待つ（最大 5 秒）
                                      → OcclusionShadersMode = SoftOcclusion
                                      → RemoveHands = false
                                      → IsRunning = true を通知
```

**重要:** `TryEnable` を `Awake` で同期的に完了させない。`IsDepthAvailable` は非同期（`EnvironmentDepthManager` のドキュメント: "depth textures will be available from the system asynchronously", W1）。コルーチンで待つ間もアプリは通常動作する（遮蔽が後から効き始める）。

### 4.3 マテリアルと描画

| 対象 | マテリアル | 遮蔽 |
|---|---|---|
| 配置済みブロック | `EnvironmentDepth/OcclusionLit`（不透明） | される |
| 配置済みブロック（`AlphaPercent < 100`） | 同シェーダ + `_BaseColor.a` | される（描画順は要検証。`01-architecture.md` §7.2） |
| 配置済みブロック（`AlphaPercent == 0`） | 輪郭用に `EnvironmentDepth/URP/OcclusionUnlit` を α 0.15 で | される |
| プレビュー | `EnvironmentDepth/URP/OcclusionUnlit` + 発光 | される |
| グリッド線 | URP Unlit（遮蔽なし） | されない（意図的） |
| UI パネル | `EmptyUIBackplateWithCanvas` 標準 | されない（UI は常に手前） |
| 手 / コントローラー | ISDK 標準 | **手は現実の手が深度に写ることで遮蔽される。CG 手メッシュによる遮蔽は行わない** |

**「CG の手で遮蔽しない」の実装上の意味:**
- `EnvironmentDepthManager.RemoveHands = false` により、現実の手が深度マップに含まれる → 現実の手がブロックを隠す。これが要件の「現実の手を表示する仕組み」。
- ISDK の手モデルは**レンダリングされる**が、これは「手の見た目」であり遮蔽には寄与しない。要件が禁止しているのは「CG の手やボーンでオクルージョンする」ことなので、`RemoveHands = true` + CG 手メッシュでの遮蔽を禁止する。
- `OVRManager` の `HandTrackingSupport` は `1`（ControllersAndHands）で、手モデルは ISDK が描画する。**これは維持する**（手が見えないと操作できない）。

### 4.4 Simulator / Editor のフォールバック詳細

| 確認項目 | 期待 | 検証方法 |
|---|---|---|
| `EnvironmentDepthManager.IsSupported` | macOS Simulator で `false`（W5: depth は Windows のみ） | `script eval` で `Debug.Log(EnvironmentDepthManager.IsSupported)` |
| 例外 | 0 件 | `console get --level error` |
| ブロック描画 | 通常描画（遮蔽なし）。ピンク/黒にならない | `capture game_view` |
| `TryEnable` の戻り値 | `false` | EditMode テスト（`IOcclusionProvider` 契約テスト） |
| `IsRunning` | `false` のまま | 同上 |

> **Windows の Simulator を使う場合:** depth が供給されるため遮蔽の見た目も検証可能（W5）。ただし開発機は macOS なので、遮蔽の最終確認は **Quest 3 実機**が必要（`00-index.md` E1）。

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

`DirtyChanged` イベントで UI のインジケータ（`StatusBanner` に「未保存」バッジ）を更新する。

### 5.3 警告を出す契機（すべて列挙）

| # | 契機 | 実装 | 期待動作 |
|---|---|---|---|
| W-1 | **編集モード離脱ボタン** | `ToolPanel` の「編集モードを終了」→ `AppRoot.RequestLeaveWorld()` | `IsDirty` なら `ConfirmDialog`（保存して続行 / 破棄して続行 / キャンセル）。`IsDirty` でなければ即 `StartupMenu` |
| W-2 | **アプリ終了ボタン** | `ToolPanel` の「終了」→ `AppRoot.RequestQuit()` | 同上。`保存して続行` なら保存後に `Application.Quit()` |
| W-3 | **`OnApplicationPause(true)`** | `UnsavedChangesWatcher`（`MonoBehaviour`） | **ダイアログは出さない**（ポーズ中は UI を操作できない）。代わりに **復旧用オートセーブ**を書く。`ResumeNoticePending = true` |
| W-4 | **`OnApplicationFocus(false)` / 入力フォーカス喪失（`IAppLifecycleSource.InputFocusLost`）** | `InputFocusGate` | 警告は出さない。入力だけ止める（Universal Menu を開いただけで「未保存です」と出るのは煩わしい） |
| W-5 | **HMD 脱着（`IAppLifecycleSource.HeadsetRemoved`）** | `UnsavedChangesWatcher` | W-3 と同じくオートセーブ（HMD を外した直後はまだ pause していないので、先に書ける） |
| W-6 | **`OnApplicationQuit`** | `UnsavedChangesWatcher` | **Quest ではほぼ呼ばれない**（`00-index.md` E10）。呼ばれた場合はオートセーブのみ（ダイアログ不可） |
| W-7 | **アプリ再開でオートセーブがあった** | `AppRoot` 起動時 / `OnApplicationPause(false)` | `StatusBanner` に「前回の変更は自動保存されていません。復元しますか？」+ ボタン（**自動では復元しない**。ユーザーの明示操作にする） |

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

### 5.5 `UnsavedChangesWatcher`

`UnsavedChangesWatcher` は `IAppLifecycleSource` の `Paused` / `HeadsetRemoved` を購読する（`OVRManager` を直接触らない。`MROCKS.App` の参照制約）。

```csharp
namespace Mrocks.App.Lifecycle
{
    /// 未保存変更の保護。ダイアログは出さず、復旧ファイルだけを書く。
    public sealed class UnsavedChangesWatcher : UnityEngine.MonoBehaviour
    {
        [UnityEngine.SerializeField, Oculus.Interaction.Interface(typeof(Mrocks.Platform.IAppLifecycleSource))]
        private UnityEngine.Object _lifecycleSource;

        [UnityEngine.SerializeField] private Mrocks.Core.Session.WorldSession _session;
        [UnityEngine.SerializeField] private Mrocks.Core.Storage.WorldRepository _repository;

        [UnityEngine.SerializeField, UnityEngine.Tooltip("オートセーブの最短間隔(秒)")]
        private float _autosaveThrottleSeconds = 5f;

        private float _lastAutosaveTime = float.NegativeInfinity;

        // OnEnable で Paused / HeadsetRemoved を購読、OnDisable で解除
        // 加えて OnApplicationPause / OnApplicationFocus / OnApplicationQuit も自前で受ける
        //   （プラットフォーム非依存の保険。IAppLifecycleSource が発火しない環境でも動く）

        public bool TryAutosave(string reason)
        {
            if (_session == null || !_session.IsDirty) return false;
            if (UnityEngine.Time.realtimeSinceStartup - _lastAutosaveTime < _autosaveThrottleSeconds) return false;

            bool ok = _repository.SaveAutosave(_session.World, out string error);
            _lastAutosaveTime = UnityEngine.Time.realtimeSinceStartup;
            if (!ok) UnityEngine.Debug.LogWarning($"[MROCKS] autosave failed ({reason}): {error}");
            return ok;
        }
    }
}
```

### 5.6 警告ダイアログの文言

| 契機 | 文言 |
|---|---|
| 編集モード終了（未保存） | 「保存していない変更があります。保存しますか？」 / `保存して終了` `保存せずに終了` `キャンセル` |
| アプリ終了（未保存） | 「保存していない変更があります。保存してから終了しますか？」 / `保存して終了` `保存せずに終了` `キャンセル` |
| 再開時の復旧 | 「前回、保存せずに中断しました。変更を復元しますか？」 / `復元する` `破棄する` |
| 原点再設定 | 「原点を現在位置に設定し直します。ブロックは最大 0.25m 移動します。」 / `実行` `キャンセル` |

---

## 6. Web 調査の詳細メモ（設計判断の根拠）

`00-index.md` §3 の出典に対応する、設計に効いた具体的な内容。

### 6.1 `EnvironmentDepthManager`（W1, W2）

- `IsSupported` は **static**。インスタンス不要で環境判定できる → `IOcclusionProvider.IsSupported` の実装にそのまま使える。
- `enabled = true` だけでは遮蔽は効かない。**`OcclusionShadersMode` を設定する必要がある**。設定すると「深度テクスチャ受信後にグローバルシェーダーキーワードを有効化する」。
- キーワードは `HARD_OCCLUSION` / `SOFT_OCCLUSION`。マテリアル側のシェーダがこのキーワードに対応している必要がある → `EnvironmentDepth/OcclusionLit` を必ず使う理由。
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

→ 本プロジェクトは `Pointable Canvas Module` が 1 つだけ存在し、**`_exclusiveMode: 1` が設定済み**（実測 `SampleScene.unity` L1648 / L1668）。他モジュールとの競合は無い。**追加の `PointableCanvasModule` を置かないこと。**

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
