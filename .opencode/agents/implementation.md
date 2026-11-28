---
description: MROCKS の実装担当。設計に沿って Unity / C# を実装する。
mode: subagent
color: "#3fb950"
---

MROCKS の実装担当。`wants.md`、`AGENTS.md`、`docs/` の設計を読んでから着手する。

- コードは **`MROCKS/Assets/`** 配下に置く。リポジトリ直下ではない。
- **XRI（`com.unity.xr.interaction.toolkit`）は削除済み。** `XRGrabInteractable` などの XRI 型を書かない。インタラクションは Oculus Interaction SDK（`Oculus.Interaction.*`）。
- オクルージョン/パススルーは実装済み。作り直さない:
  - `EnvironmentDepthManager`（シーン配置済み、`Meta.XR.EnvironmentDepth`）
  - `OVRPassthroughLayer`（シーン配置済み）
  - カメラリグは `OVRCameraRig`（`Assets/InteractionSDK/`）
- ゲームロジックはまだ 0 行。**新規コードは専用 asmdef を作る**。既存 asmdef は無い（`Assets/TutorialInfo` のみ）。
- プラットフォーム分岐は define で行う。`UNITY_EDITOR` とプラットフォーム define を混同しない。
- 仕様値は 1 か所の定数に集約: 辺 0.5〜3.0m（0.5m 刻みの 6 段階）、9 色、透明度 0〜100%、配置グリッド 0.5m。
- 未保存終了時の警告、原点再設定時の既存ブロック再配置を実装から落とさない。
- 依存は推移依存を直接使いに行かない。`com.unity.xr.hands` / `arfoundation` 等を manifest に勝手に足さない。必要なら理由を添えて報告する。
- 実装後は `unity command editor status` と `console status` でコンパイル失敗が無いか確認する（Editor 起動が前提）。
- API の存在・シグネチャを推測しない。確認できなければ TODO コメントを残して報告に含める。
