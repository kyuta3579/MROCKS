namespace Mrocks.App.Localization
{
    using UnityEngine;

    /// <summary>
    /// 選択言語を <c>PlayerPrefs</c> に保存する本番実装（設計 05 §4.2）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b><c>Save()</c> を明示的に呼ぶ理由:</b>Quest は OS 都合で予期せず kill される
    /// （<c>UnsavedChangesWatcher</c> が扱うのと同じ事情）。<c>SetString</c> だけでは
    /// ディスクへ書かれない可能性があるため、直後に <c>PlayerPrefs.Save()</c> を呼ぶ。
    /// </para>
    /// <para>
    /// <b><c>PlayerPrefs</c> の実体は <c>&lt;applicationId&gt;</c> 配下の SharedPreferences。</b>
    /// <c>applicationId</c> を変えると保存値は消えるが、消えれば端末言語に戻るだけで破綻しない
    /// （設計 05 §6 / <c>06</c> §1.4）。キー名は固定でよい。
    /// </para>
    /// <para>
    /// <b>ここは EditMode テストから生成しない。</b>テストは
    /// <c>InMemoryLanguagePreferenceStore</c> を注入する（開発機の設定を汚さない）。
    /// </para>
    /// </remarks>
    public sealed class PlayerPrefsLanguagePreferenceStore : ILanguagePreferenceStore
    {
        /// <summary>既定のキー名。<b>applicationId を変えても衝突しない固定名</b>。</summary>
        public const string PrefsKey = "mrocks.language";

        private readonly string _prefsKey;

        /// <summary>保存キーを指定して作る（テスト・将来の名前空間分離用）。</summary>
        public PlayerPrefsLanguagePreferenceStore()
            : this(PrefsKey)
        {
        }

        /// <summary>保存キーを指定して作る。</summary>
        /// <param name="prefsKey">PlayerPrefs のキー。<c>null</c> / 空なら既定キー。</param>
        public PlayerPrefsLanguagePreferenceStore(string prefsKey)
        {
            _prefsKey = string.IsNullOrEmpty(prefsKey) ? PrefsKey : prefsKey;
        }

        /// <summary>実際に使っているキー。</summary>
        public string Key => _prefsKey;

        /// <inheritdoc />
        /// <remarks>
        /// <b>未知の値は false。</b>保存値が壊れていても端末言語へ落ちる（例外にしない）。
        /// </remarks>
        public bool TryLoad(out UiLanguage language)
        {
            return LanguageResolver.TryParse(PlayerPrefs.GetString(_prefsKey, string.Empty), out language);
        }

        /// <inheritdoc />
        public void Save(UiLanguage language)
        {
            PlayerPrefs.SetString(_prefsKey, LanguageResolver.CodeOf(language));
            PlayerPrefs.Save();
        }

        /// <inheritdoc />
        /// <remarks>
        /// <b><c>DeleteKey</c> の後に <c>Save()</c>。</b>削除も永続化しないと、
        /// 「端末言語へ戻した」のに次回起動で前の選択が復活する。
        /// </remarks>
        public void Clear()
        {
            PlayerPrefs.DeleteKey(_prefsKey);
            PlayerPrefs.Save();
        }
    }
}
