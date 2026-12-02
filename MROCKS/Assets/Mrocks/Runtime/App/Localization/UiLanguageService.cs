namespace Mrocks.App.Localization
{
    using System;
    using UnityEngine;

    /// <summary>
    /// 言語の解決・保存・変更通知（設計 05 §2 / §4.3）。<b><see cref="MonoBehaviour"/> ではない</b>。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ純クラスか:</b>言語の決定は「保存値と端末言語のどちらを採るか」という判断だけで、
    /// フレームにも GameObject にも依存しない。<c>ScenePermissionGate</c> / <c>GridSnapper</c> と
    /// 同じ流儀で EditMode から全分岐を固定できるようにする。
    /// </para>
    /// <para>
    /// <b>端末言語はコンストラクタで受け取る。</b><c>Application.systemLanguage</c> を内部で読むと、
    /// テストが開発機の言語設定に依存する。<see cref="DetectDeviceLanguage"/> は本番の配線
    /// （<c>AppRoot</c>）だけが呼ぶ。
    /// </para>
    /// <para>
    /// <b>保存の失敗で言語切替を止めない。</b>ストレージが壊れていても、その場の表示は変わる。
    /// 「保存できなかったので言語が変わりません」は、ユーザーにとって何も救わない。
    /// </para>
    /// </remarks>
    public sealed class UiLanguageService
    {
        private readonly ILanguagePreferenceStore _store;

        /// <summary>言語サービスを作る。<b><see cref="Initialize"/> を呼ぶまで <see cref="UiStrings"/> は変わらない</b>。</summary>
        /// <param name="store">保存先。テストはメモリ実装を渡す。</param>
        /// <param name="deviceLanguage">端末言語（起動時に 1 回だけ渡す）。</param>
        public UiLanguageService(ILanguagePreferenceStore store, UiLanguage deviceLanguage)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            DeviceLanguage = deviceLanguage;
            Current = deviceLanguage;
            IsExplicit = false;
        }

        /// <summary>端末言語（起動時に 1 回だけ渡す。テストは任意の値を注入できる）。</summary>
        public UiLanguage DeviceLanguage { get; }

        /// <summary>現在の言語。</summary>
        public UiLanguage Current { get; private set; }

        /// <summary>保存値（アプリ内セレクタ）で決まっているか。端末追従中は false。</summary>
        public bool IsExplicit { get; private set; }

        /// <summary>言語が変わった。<b>同じ値への <see cref="SetLanguage"/> では発火しない</b>。</summary>
        /// <remarks>
        /// <b>同じ値で発火しない理由:</b><c>ToolPanelView.SetOcclusionMode</c> と同じ。
        /// 全パネルの文言差し替えは無駄な再描画であり、購読側がまた切り替えを呼ぶと無限ループになる。
        /// </remarks>
        public event Action<UiLanguage> Changed;

        /// <summary>保存値を読んで解決し、<see cref="UiStrings.Language"/> へ反映する。</summary>
        /// <remarks>
        /// <b><see cref="Changed"/> は発火しない。</b>起動時は購読者がまだパネルを組み終えておらず、
        /// 通知しても差し替える先が無い（呼び出し側は <see cref="Initialize"/> の後に通常の構築を行う）。
        /// </remarks>
        public void Initialize()
        {
            bool hasStored = TryLoadStored(out var stored);
            IsExplicit = hasStored;

            // 保存値は enum で受け取るが、規則（保存値 > 端末言語 > 英語）は
            // LanguageResolver の 1 か所に保ちたいので、コードへ戻してから通す。
            // ここで三項演算子を書くと、同じ規則が 2 か所に育つ。
            string storedCode = hasStored ? LanguageResolver.CodeOf(stored) : null;
            Current = LanguageResolver.Resolve(DeviceLanguage, storedCode);

            UiStrings.Language = Current;
        }

        /// <summary>明示的に切り替える（保存 → 反映 → <see cref="Changed"/>）。</summary>
        /// <remarks>
        /// <b>同じ値でも保存は行い、通知はしない。</b>「一度端末言語へ戻した後に、同じ値を選び直した」
        /// 場合に保存値が無いままになるのを防ぐ（<see cref="IsExplicit"/> も true へ戻す）。
        /// </remarks>
        public void SetLanguage(UiLanguage language)
        {
            TrySave(language);

            IsExplicit = true;
            Apply(language);
        }

        /// <summary>保存値を消して端末言語へ戻す（削除 → 再解決 → <see cref="Changed"/>）。</summary>
        public void UseDeviceLanguage()
        {
            TryClear();

            IsExplicit = false;
            Apply(DeviceLanguage);
        }

        /// <summary><c>Application.systemLanguage</c> から端末言語を求める。設計 05 §2.2。</summary>
        /// <remarks>
        /// <b>日本語以外はすべて英語。</b><c>SystemLanguage.Unknown</c> を返す端末でも
        /// 英語に落ちる（安全側）。Platform SDK の locale 取得へ差し替える場合は
        /// <b>この 1 か所だけ</b>を変える（設計 05 §12 K4）。
        /// </remarks>
        public static UiLanguage DetectDeviceLanguage()
        {
            return Application.systemLanguage == SystemLanguage.Japanese
                ? UiLanguage.Ja
                : UiLanguage.En;
        }

        private void Apply(UiLanguage language)
        {
            bool changed = Current != language;
            Current = language;

            UiStrings.Language = language;

            if (changed) Changed?.Invoke(language);
        }

        /// <summary>保存値を読む。<b>実装が例外を投げても「保存なし」として扱う。</b></summary>
        private bool TryLoadStored(out UiLanguage language)
        {
            try
            {
                return _store.TryLoad(out language);
            }
            catch (Exception)
            {
                // 保存先の故障でアプリが起動しない、という失敗を作らない。
                language = UiLanguage.En;
                return false;
            }
        }

        /// <summary>保存する。<b>失敗しても言語切替は続行する</b>（設計 05 §4.3）。</summary>
        private void TrySave(UiLanguage language)
        {
            try
            {
                _store.Save(language);
            }
            catch (Exception)
            {
                // 保存できなくてもその場の表示は変える。次回起動時に端末言語へ戻るだけ。
            }
        }

        /// <summary>保存値を消す。<b>失敗しても端末言語への切替は続行する</b>。</summary>
        private void TryClear()
        {
            try
            {
                _store.Clear();
            }
            catch (Exception)
            {
                // 消せなくても表示は端末言語へ戻す（次回起動で前の選択が復活しうるだけ）。
            }
        }
    }
}
