namespace Mrocks.Core.Session
{
    using System;
    using UnityEngine;

    /// <summary>画面・モードの状態。設計 01 §3.1。</summary>
    public enum AppState
    {
        /// <summary>起動直後。サービス束ね・保存ディレクトリ確認・ワールド一覧取得。</summary>
        Boot,

        /// <summary>新規作成 / 保存済み読込 / 終了を選ぶ起動ウィンドウ。</summary>
        StartupMenu,

        /// <summary>ファイル読込中（一時状態）。</summary>
        WorldLoading,

        /// <summary>ワールド編集モード本体。</summary>
        WorldEditing,

        /// <summary>原子的書き込み中（一時状態）。</summary>
        Saving,

        /// <summary>終了処理中（一時状態）。</summary>
        Quitting
    }

    /// <summary>確認ダイアログを出す理由。<see cref="AppState"/> とは別レイヤ（オーバーレイ）。</summary>
    public enum ConfirmReason
    {
        /// <summary>未保存のまま編集モードを抜けようとした。</summary>
        LeaveWorldEditing,

        /// <summary>未保存のままアプリを終了しようとした。</summary>
        QuitApplication,

        /// <summary>原点を再設定しようとした（破壊的だが未保存フラグとは無関係）。</summary>
        ResetOrigin,

        /// <summary>
        /// 前回の復旧用オートセーブを復元するか尋ねる。設計 03 §5.3 の W-7。
        /// </summary>
        /// <remarks>
        /// <b>起動直後（<see cref="AppState.StartupMenu"/>）にだけ出る。</b>
        /// <see cref="ResetOrigin"/> と同じく「はい / いいえ」の 2 択で、
        /// <see cref="ResolveConfirm"/>（保存 / 破棄）は使わない。
        /// <see cref="AppStateMachine.ApproveRestoreAutosave"/> /
        /// <see cref="AppStateMachine.CancelConfirm"/> で閉じる。
        /// </remarks>
        RestoreAutosave,

        /// <summary>
        /// 「Z 軸を正面に」を実行しようとした（設計 02 §2.5.8 / Phase 24）。
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>ブロックが 1 個以上あるときだけ出る</b>（空ワールドでは見た目が 1mm も変わらないので
        /// 確認せずに適用する。判断は <c>AppRoot</c>）。理由は影響の大きさ:
        /// ブロックは <c>Origin</c> からの距離に比例して動く（5m 先を 90° 回すと約 7.07m）。
        /// 原点再設定の「最大 0.25m」より 1〜2 桁大きい。
        /// </para>
        /// <para>
        /// <b>「実行 / キャンセル」の 2 択。</b><see cref="ResolveConfirm"/>（保存 / 破棄）は使わない
        /// （データは変わらないので保存の概念が無い。不変条件 I57）。
        /// </para>
        /// </remarks>
        AlignYaw
    }

    /// <summary>確認ダイアログを閉じた後に実行する遷移。設計 01 §3.2 の「元の遷移先」。</summary>
    public enum PendingAction
    {
        None,

        /// <summary>ワールドを破棄して起動メニューへ戻る。</summary>
        GoToStartupMenu,

        /// <summary>アプリを終了する。</summary>
        Quit
    }

    /// <summary>
    /// 画面・モード遷移の状態機械。設計 01 §3.2 / §3.3。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>純ロジック。</b><see cref="UnityEngine.MonoBehaviour"/> に依存せず、副作用（画面表示・保存・終了）は
    /// すべて event で外へ出す。これにより EditMode で遷移表の全行をテストできる。
    /// </para>
    /// <para>
    /// <b>確認ダイアログはオーバーレイ。</b><see cref="Modal"/> が非 null の間も <see cref="State"/> は背面の状態
    /// （<see cref="AppState.WorldEditing"/> など）のまま。閉じれば自動的に元の状態へ戻る。
    /// </para>
    /// <para>
    /// <b>未保存かどうかは外から渡す。</b><see cref="RequestLeaveWorld"/> / <see cref="RequestQuit"/> が
    /// <c>isDirty</c> を受け取るので、状態機械が <see cref="WorldSession"/> を参照しない。
    /// </para>
    /// <para>
    /// 不正な遷移（例: <see cref="AppState.Boot"/> での <see cref="RequestSave"/>）は例外を投げず、
    /// <see cref="Debug.LogWarning"/> を出して無視する。UI の二度押しやライフサイクルイベントの重複で
    /// アプリが止まらないことを優先する。
    /// </para>
    /// </remarks>
    public sealed class AppStateMachine
    {
        /// <summary>現在の状態。確認ダイアログ表示中も背面の状態を保持する。</summary>
        public AppState State { get; private set; } = AppState.Boot;

        /// <summary>null でなければモーダル表示中。背面の状態は <see cref="State"/> に保持。</summary>
        public ConfirmReason? Modal { get; private set; }

        /// <summary>確認ダイアログを閉じた後に実行する遷移。<see cref="PendingAction.None"/> なら待機なし。</summary>
        public PendingAction Pending { get; private set; } = PendingAction.None;

        /// <summary>
        /// 直近に要求された読込対象のワールド ID。<see cref="NotifyLoadFinished"/> が成功するまで保持する。
        /// 実ファイルの存在確認は呼び出し側（App）の責務。
        /// </summary>
        public string RequestedWorldId { get; private set; }

        /// <summary>
        /// <see cref="ConfirmReason.RestoreAutosave"/> の対象ワールド ID。
        /// 承認 / 拒否で消費される。実ファイルの読み書きは購読側（App）の責務。
        /// </summary>
        public string PendingAutosaveWorldId { get; private set; }

        /// <summary>確認ダイアログ表示中か（<see cref="Modal"/> の糖衣）。</summary>
        public bool IsConfirming => Modal.HasValue;

        /// <summary>状態が変わったとき。<c>(from, to)</c>。モーダルの開閉では発火しない。</summary>
        public event Action<AppState, AppState> StateChanged;

        /// <summary>確認ダイアログを開くとき。<see cref="Modal"/> は既に設定済み。</summary>
        public event Action<ConfirmReason> ConfirmRequested;

        /// <summary>
        /// 確認ダイアログを閉じたとき（保存・破棄・キャンセルのいずれでも）。
        /// <see cref="Modal"/> は既に null。
        /// </summary>
        public event Action ConfirmClosed;

        /// <summary>アプリの終了が確定したとき（<see cref="AppState.Quitting"/> へ遷移した直後）。</summary>
        public event Action QuitRequested;

        /// <summary>原点再設定が承認されたとき。既存ブロックの再配置は購読側の責務。</summary>
        public event Action OriginResetApproved;

        /// <summary>
        /// 「Z 軸を正面に」が承認されたとき。yaw の算出と適用は購読側の責務。
        /// </summary>
        /// <remarks>
        /// <b><see cref="OriginResetApproved"/> と同型にする理由:</b> 状態機械が
        /// <c>WorldSession</c> を持たない方針を崩さないため。判断（<c>GridYaw.AlignWorld</c>）と
        /// 副作用（dirty・再描画・トースト）は <c>AppRoot</c> が担う（設計 03 §3.9）。
        /// </remarks>
        public event Action YawAlignApproved;

        /// <summary>
        /// 復旧用オートセーブの復元が承認されたとき。対象ワールド ID は
        /// <see cref="PendingAutosaveWorldId"/>（発火時点で取得できる）。読込は購読側の責務。
        /// </summary>
        public event Action<string> RestoreAutosaveApproved;

        /// <summary>
        /// 復旧用オートセーブを破棄すると決めたとき（拒否）。購読側がファイルを消す。
        /// </summary>
        public event Action<string> RestoreAutosaveDeclined;

        /// <summary>
        /// 変更の破棄が承認されたとき。保存せずに離脱・終了する経路でのみ発火する。
        /// </summary>
        /// <remarks>
        /// 状態機械は <see cref="WorldSession"/> を持たないため「破棄する」という意思だけを通知する。
        /// 購読側（App）が <c>WorldSession.DiscardChanges</c> を呼ぶ。設計 01 §3.3 のイベント一覧に無いが、
        /// <see cref="ConfirmClosed"/> だけでは「保存して閉じた」のか「破棄して閉じた」のか区別できないため追加した。
        /// </remarks>
        public event Action DiscardApproved;

        // ------------------------------------------------------------------
        // 遷移（設計 01 §3.2）
        // ------------------------------------------------------------------

        /// <summary><c>Boot</c> の初期化結果を受ける。成功で <c>StartupMenu</c>、失敗なら <c>Boot</c> に留まる。</summary>
        public void NotifyInitialized(bool success)
        {
            if (State != AppState.Boot)
            {
                Warn($"{nameof(NotifyInitialized)}: 状態 {State} では無効なため無視しました");
                return;
            }

            if (!success)
            {
                // ループしないよう Boot に留まる。再試行ボタンは UI 側の責務。
                Warn($"{nameof(NotifyInitialized)}: 初期化に失敗したため {AppState.Boot} に留まります");
                return;
            }

            Transition(AppState.StartupMenu);
        }

        /// <summary><c>StartupMenu</c> → <c>WorldEditing</c>。空ワールドの生成は購読側の責務。</summary>
        public void RequestNewWorld()
        {
            if (!CanRun(nameof(RequestNewWorld), AppState.StartupMenu)) return;

            RequestedWorldId = null;
            Transition(AppState.WorldEditing);
        }

        /// <summary><c>StartupMenu</c> → <c>WorldLoading</c>。ファイルの存在確認は呼び出し側の責務。</summary>
        public void RequestLoadWorld(string worldId)
        {
            if (!CanRun(nameof(RequestLoadWorld), AppState.StartupMenu)) return;

            if (string.IsNullOrEmpty(worldId))
            {
                Warn($"{nameof(RequestLoadWorld)}: worldId が空のため無視しました");
                return;
            }

            RequestedWorldId = worldId;
            Transition(AppState.WorldLoading);
        }

        /// <summary>
        /// 読込結果を受ける。成功で <c>WorldEditing</c>、失敗で <c>StartupMenu</c> へ戻る。
        /// </summary>
        public void NotifyLoadFinished(bool success)
        {
            if (State != AppState.WorldLoading)
            {
                Warn($"{nameof(NotifyLoadFinished)}: 状態 {State} では無効なため無視しました");
                return;
            }

            if (success)
            {
                Transition(AppState.WorldEditing);
                return;
            }

            // 破損・不在のファイルは退避済みという前提。一覧を読み直すのは購読側。
            RequestedWorldId = null;
            Transition(AppState.StartupMenu);
        }

        /// <summary><c>WorldEditing</c> → <c>Saving</c>。実際の書き込みは購読側の責務。</summary>
        public void RequestSave()
        {
            if (!CanRun(nameof(RequestSave), AppState.WorldEditing)) return;

            Transition(AppState.Saving);
        }

        /// <summary>
        /// 保存結果を受ける。成否にかかわらず <c>Saving</c> を抜ける（設計 01 §3.2）。
        /// 成功かつ <see cref="Pending"/> があれば、確認ダイアログで要求されていた遷移を実行する。
        /// </summary>
        public void NotifySaveFinished(bool success)
        {
            if (State != AppState.Saving)
            {
                Warn($"{nameof(NotifySaveFinished)}: 状態 {State} では無効なため無視しました");
                return;
            }

            if (!success)
            {
                // 保存に失敗したら「保存して続行」は成立しない。Pending を捨てて編集モードへ戻す。
                Pending = PendingAction.None;
                Transition(AppState.WorldEditing);
                return;
            }

            if (Pending == PendingAction.None)
            {
                Transition(AppState.WorldEditing);
                return;
            }

            ExecutePending();
        }

        /// <summary>
        /// 編集モードを抜ける。<c>isDirty == false</c> なら即座に <c>StartupMenu</c>、
        /// <c>true</c> なら <see cref="ConfirmReason.LeaveWorldEditing"/> の確認を開く。
        /// </summary>
        public void RequestLeaveWorld(bool isDirty)
        {
            if (!CanRun(nameof(RequestLeaveWorld), AppState.WorldEditing)) return;

            if (isDirty)
            {
                OpenConfirm(ConfirmReason.LeaveWorldEditing);
                return;
            }

            RequestedWorldId = null;
            Transition(AppState.StartupMenu);
        }

        /// <summary>
        /// アプリを終了する。<c>isDirty == true</c> の編集中なら <see cref="ConfirmReason.QuitApplication"/> の
        /// 確認を開く。起動メニューからの終了は未保存の変更が無いのでそのまま <c>Quitting</c> へ進む。
        /// </summary>
        public void RequestQuit(bool isDirty)
        {
            if (IsConfirming)
            {
                // 設計 01 §3.2: Confirming 中の QuitPressed は無視する（ダイアログの回答を優先）。
                Warn($"{nameof(RequestQuit)}: 確認ダイアログ表示中のため無視しました");
                return;
            }

            if (State == AppState.WorldEditing)
            {
                if (isDirty)
                {
                    OpenConfirm(ConfirmReason.QuitApplication);
                    return;
                }

                QuitNow();
                return;
            }

            if (State == AppState.StartupMenu)
            {
                // 起動ウィンドウの「終了」。未保存の変更は存在しない。
                QuitNow();
                return;
            }

            Warn($"{nameof(RequestQuit)}: 状態 {State} では無効なため無視しました");
        }

        /// <summary><c>WorldEditing</c> から <see cref="ConfirmReason.ResetOrigin"/> の確認を開く。</summary>
        public void RequestResetOrigin()
        {
            if (!CanRun(nameof(RequestResetOrigin), AppState.WorldEditing)) return;

            OpenConfirm(ConfirmReason.ResetOrigin);
        }

        /// <summary>
        /// <c>WorldEditing</c> から <see cref="ConfirmReason.AlignYaw"/> の確認を開く。Phase 24。
        /// </summary>
        /// <remarks>
        /// <b>空ワールドのときは呼ばない。</b>ブロックが無ければ見た目が変わらないので、
        /// <c>AppRoot.RequestAlignYaw</c> が確認を挟まずに適用する
        /// （<see cref="AppStateMachine"/> は <c>WorldSession</c> を持たないので、この判断はしない）。
        /// </remarks>
        public void RequestAlignYaw()
        {
            if (!CanRun(nameof(RequestAlignYaw), AppState.WorldEditing)) return;

            OpenConfirm(ConfirmReason.AlignYaw);
        }

        /// <summary>
        /// 起動時に復旧用オートセーブがあれば「復元しますか？」を開く。設計 03 §5.3 の W-7。
        /// </summary>
        /// <param name="worldId">オートセーブの対象ワールド ID。</param>
        /// <returns>確認を開いたら <c>true</c>。状態が違う・ID が空なら <c>false</c>。</returns>
        /// <remarks>
        /// <b>自動では復元しない。</b>ユーザーの明示操作にする（W-7）。実際の読込は
        /// <see cref="RestoreAutosaveApproved"/> の購読側が行う。
        /// </remarks>
        public bool RequestRestoreAutosave(string worldId)
        {
            if (string.IsNullOrEmpty(worldId))
            {
                Warn($"{nameof(RequestRestoreAutosave)}: worldId が空のため無視しました");
                return false;
            }

            if (!CanRun(nameof(RequestRestoreAutosave), AppState.StartupMenu)) return false;

            PendingAutosaveWorldId = worldId;
            OpenConfirm(ConfirmReason.RestoreAutosave);
            return true;
        }

        /// <summary>
        /// 離脱 / 終了の確認に対する回答。
        /// </summary>
        /// <param name="save">保存してから元の遷移先へ進む。<c>true</c> なら <c>Saving</c> を経由する。</param>
        /// <param name="discard">保存せずに元の遷移先へ進む（変更を破棄する）。</param>
        /// <remarks>
        /// <c>save == false &amp;&amp; discard == false</c> は <see cref="CancelConfirm"/> と同じ（元の状態へ戻る）。
        /// <see cref="ConfirmReason.ResetOrigin"/> には使わない（<see cref="ApproveResetOrigin"/> を使う）。
        /// </remarks>
        public void ResolveConfirm(bool save, bool discard)
        {
            if (!Modal.HasValue)
            {
                Warn($"{nameof(ResolveConfirm)}: 確認ダイアログが表示されていないため無視しました");
                return;
            }

            if (Modal.Value == ConfirmReason.ResetOrigin)
            {
                Warn($"{nameof(ResolveConfirm)}: {ConfirmReason.ResetOrigin} には使えません。" +
                     $"{nameof(ApproveResetOrigin)} か {nameof(CancelConfirm)} を使ってください");
                return;
            }

            if (Modal.Value == ConfirmReason.RestoreAutosave)
            {
                Warn($"{nameof(ResolveConfirm)}: {ConfirmReason.RestoreAutosave} には使えません。" +
                     $"{nameof(ApproveRestoreAutosave)} か {nameof(DeclineRestoreAutosave)} を使ってください");
                return;
            }

            if (Modal.Value == ConfirmReason.AlignYaw)
            {
                // 設計 02 §2.5.8 / 不変条件 I57: 保存の概念が無い。使うと状態機械が警告して無視し、
                // 「実行」を押しても何も起きずダイアログが開いたまま固まる（B-1 と同じ形）。
                Warn($"{nameof(ResolveConfirm)}: {ConfirmReason.AlignYaw} には使えません。" +
                     $"{nameof(ApproveAlignYaw)} か {nameof(CancelConfirm)} を使ってください");
                return;
            }

            if (save && discard)
            {
                // 同時指定は矛盾。どちらも実行せずキャンセル扱いにする。
                Warn($"{nameof(ResolveConfirm)}: save と discard が同時に true のためキャンセルしました");
                CancelConfirm();
                return;
            }

            ConfirmReason reason = Modal.Value;

            if (save)
            {
                Pending = ToPending(reason);
                CloseConfirm();

                if (State != AppState.WorldEditing)
                {
                    // 通常は起きない（Leave/Quit の確認は WorldEditing からしか開かない）。
                    Warn($"{nameof(ResolveConfirm)}: 状態 {State} では保存できないため要求された遷移だけ実行します");
                    ExecutePending();
                    return;
                }

                // 保存 → 元の遷移先 の 2 段階。NotifySaveFinished(true) が Pending を実行する。
                RequestSave();
                return;
            }

            if (discard)
            {
                Pending = ToPending(reason);
                CloseConfirm();
                DiscardApproved?.Invoke();
                ExecutePending();
                return;
            }

            // save も discard も false = キャンセル。
            CancelConfirm();
        }

        /// <summary>
        /// <see cref="ConfirmReason.ResetOrigin"/> を承認する。状態は <c>WorldEditing</c> のまま。
        /// 原点の更新と既存ブロックの再配置は <see cref="OriginResetApproved"/> の購読側の責務。
        /// </summary>
        public void ApproveResetOrigin()
        {
            if (Modal != ConfirmReason.ResetOrigin)
            {
                Warn($"{nameof(ApproveResetOrigin)}: {ConfirmReason.ResetOrigin} の確認が出ていないため無視しました");
                return;
            }

            CloseConfirm();
            OriginResetApproved?.Invoke();
        }

        /// <summary>
        /// <see cref="ConfirmReason.AlignYaw"/> を承認する。状態は <c>WorldEditing</c> のまま。
        /// yaw の算出と適用は <see cref="YawAlignApproved"/> の購読側の責務。
        /// </summary>
        /// <remarks>
        /// <see cref="ApproveResetOrigin"/> と同型。承認は「閉じて通知する」だけを行い、
        /// <c>WorldSession</c> には触らない（設計 02 §2.5.8）。
        /// </remarks>
        public void ApproveAlignYaw()
        {
            if (Modal != ConfirmReason.AlignYaw)
            {
                Warn($"{nameof(ApproveAlignYaw)}: {ConfirmReason.AlignYaw} の確認が出ていないため無視しました");
                return;
            }

            CloseConfirm();
            YawAlignApproved?.Invoke();
        }

        /// <summary>
        /// <see cref="ConfirmReason.RestoreAutosave"/> を承認する。状態は背面のまま（<c>StartupMenu</c>）。
        /// 実際の読込と <c>WorldEditing</c> への遷移は購読側の責務。
        /// </summary>
        public void ApproveRestoreAutosave()
        {
            if (Modal != ConfirmReason.RestoreAutosave)
            {
                Warn($"{nameof(ApproveRestoreAutosave)}: {ConfirmReason.RestoreAutosave} の確認が出ていないため無視しました");
                return;
            }

            string worldId = PendingAutosaveWorldId;
            PendingAutosaveWorldId = null;

            CloseConfirm();
            RestoreAutosaveApproved?.Invoke(worldId);
        }

        /// <summary>
        /// <see cref="ConfirmReason.RestoreAutosave"/> を拒否する（オートセーブを捨てる）。
        /// 状態は背面のまま。<b><see cref="CancelConfirm"/> との違いは「捨てる意思を通知する」こと。</b>
        /// </summary>
        public void DeclineRestoreAutosave()
        {
            if (Modal != ConfirmReason.RestoreAutosave)
            {
                Warn($"{nameof(DeclineRestoreAutosave)}: {ConfirmReason.RestoreAutosave} の確認が出ていないため無視しました");
                return;
            }

            string worldId = PendingAutosaveWorldId;
            PendingAutosaveWorldId = null;

            CloseConfirm();
            RestoreAutosaveDeclined?.Invoke(worldId);
        }

        /// <summary>確認ダイアログを閉じる。状態は変えない（背面の状態へ戻るだけ）。</summary>
        public void CancelConfirm()
        {
            if (!Modal.HasValue)
            {
                Warn($"{nameof(CancelConfirm)}: 確認ダイアログが表示されていません");
                return;
            }

            Pending = PendingAction.None;
            PendingAutosaveWorldId = null;
            CloseConfirm();
        }

        /// <summary>
        /// 復元したワールドで編集モードへ入る（<c>StartupMenu</c> → <c>WorldEditing</c>）。
        /// </summary>
        /// <remarks>
        /// <see cref="RequestNewWorld"/> と同じ遷移だが、<b>セッションの生成は購読側が先に済ませる</b>
        /// （<see cref="AppStateMachine"/> は <c>WorldSession</c> を持たない）。名前を分けて
        /// 「オートセーブの復元経由」であることを呼び出し側で明示する。
        /// </remarks>
        public void EnterEditingWithRestoredWorld()
        {
            if (!CanRun(nameof(EnterEditingWithRestoredWorld), AppState.StartupMenu)) return;

            RequestedWorldId = null;
            Transition(AppState.WorldEditing);
        }

        // ------------------------------------------------------------------
        // 内部
        // ------------------------------------------------------------------

        private void OpenConfirm(ConfirmReason reason)
        {
            Modal = reason;
            ConfirmRequested?.Invoke(reason);
        }

        private void CloseConfirm()
        {
            Modal = null;
            ConfirmClosed?.Invoke();
        }

        private void Transition(AppState to)
        {
            AppState from = State;
            if (from == to) return;

            State = to;
            StateChanged?.Invoke(from, to);
        }

        private void QuitNow()
        {
            Transition(AppState.Quitting);
            QuitRequested?.Invoke();
        }

        private void ExecutePending()
        {
            PendingAction pending = Pending;
            Pending = PendingAction.None;

            switch (pending)
            {
                case PendingAction.GoToStartupMenu:
                    RequestedWorldId = null;
                    Transition(AppState.StartupMenu);
                    break;

                case PendingAction.Quit:
                    QuitNow();
                    break;

                case PendingAction.None:
                default:
                    // 遷移先が無いなら状態は変えない。
                    break;
            }
        }

        private static PendingAction ToPending(ConfirmReason reason)
        {
            switch (reason)
            {
                case ConfirmReason.LeaveWorldEditing:
                    return PendingAction.GoToStartupMenu;

                case ConfirmReason.QuitApplication:
                    return PendingAction.Quit;

                default:
                    return PendingAction.None;
            }
        }

        /// <summary>
        /// 状態機械が受け付けてよい状態かを判定する。モーダル表示中はすべて拒否する
        /// （設計 01 §3.2: <c>Confirming</c> 中の Leave/Quit は無視）。
        /// </summary>
        private bool CanRun(string methodName, AppState allowed)
        {
            if (IsConfirming)
            {
                Warn($"{methodName}: 確認ダイアログ表示中のため無視しました");
                return false;
            }

            if (State != allowed)
            {
                Warn($"{methodName}: 状態 {State} では無効なため無視しました");
                return false;
            }

            return true;
        }

        private static void Warn(string message)
            => Debug.LogWarning("[MROCKS] AppStateMachine: " + message);
    }
}
