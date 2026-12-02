namespace Mrocks.App.Localization
{
    /// <summary>
    /// 選択言語の保存先（設計 05 §4.2）。<b>実装は例外を投げない</b>契約。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ抽象するか:</b><c>PlayerPrefs</c> は端末の実ストレージに触るため、
    /// EditMode テストで使うと<b>開発機の設定を汚す</b>（テストの実行順で結果が変わる）。
    /// 保存先を差し替え可能にし、テストはメモリ実装を注入する。
    /// </para>
    /// <para>
    /// <b>「保存できないこと」で言語切替を失敗させない。</b>この層は最善努力であり、
    /// 例外を投げない（<see cref="UiLanguageService"/> 側も保険で <c>try/catch</c> する）。
    /// </para>
    /// </remarks>
    public interface ILanguagePreferenceStore
    {
        /// <summary>保存値を読む。<b>未保存・未知の値は false</b>（例外を投げない）。</summary>
        bool TryLoad(out UiLanguage language);

        /// <summary>保存する。<b>例外を投げない</b>（保存できなくてもセッション内は切り替わる）。</summary>
        void Save(UiLanguage language);

        /// <summary>保存値を消す（端末言語追従へ戻す）。</summary>
        void Clear();
    }
}
