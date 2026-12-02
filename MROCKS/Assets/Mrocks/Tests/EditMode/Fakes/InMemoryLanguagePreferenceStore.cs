namespace Mrocks.Tests.EditMode.Fakes
{
    using System;
    using Mrocks.App.Localization;

    /// <summary>
    /// <see cref="ILanguagePreferenceStore"/> のテスト用フェイク。設計 05 §4.2。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>なぜ必要か:</b><see cref="PlayerPrefsLanguagePreferenceStore"/> は
    /// <c>PlayerPrefs</c>（＝端末の実ストレージ）に書く。EditMode テストで使うと
    /// <b>開発機の設定を汚し、テストの実行順で結果が変わる</b>。保存先を注入できるようにしてあるのは
    /// このためで、テストは本番実装を 1 度も生成しない。
    /// </para>
    /// <para>
    /// <b>本物と同じ失敗の仕方をする。</b><see cref="TryLoad"/> は未知の値を
    /// <c>false</c> で返し、<see cref="Save"/> の失敗は例外ではなく
    /// <see cref="ThrowOnSave"/> で明示的に作る（本番は例外を投げない契約だが、
    /// <see cref="UiLanguageService"/> が保険の <c>try/catch</c> を持っていることを固定するため）。
    /// </para>
    /// </remarks>
    public sealed class InMemoryLanguagePreferenceStore : ILanguagePreferenceStore
    {
        /// <summary>保存値。<c>null</c> は未保存。</summary>
        public UiLanguage? Stored { get; set; }

        /// <summary><see cref="Save"/> が呼ばれた回数。</summary>
        public int SaveCount { get; private set; }

        /// <summary><see cref="Clear"/> が呼ばれた回数。</summary>
        public int ClearCount { get; private set; }

        /// <summary>最後に <see cref="Save"/> へ渡された言語。</summary>
        public UiLanguage? LastSaved { get; private set; }

        /// <summary><c>true</c> にすると <see cref="Save"/> が例外を投げる（本番の失敗を模す）。</summary>
        public bool ThrowOnSave { get; set; }

        /// <summary><c>true</c> にすると <see cref="TryLoad"/> が例外を投げる（保存先の故障を模す）。</summary>
        public bool ThrowOnLoad { get; set; }

        /// <summary>指定した言語が保存済みの状態で作る。</summary>
        public InMemoryLanguagePreferenceStore()
        {
        }

        /// <summary>保存済みの状態で作る。</summary>
        public InMemoryLanguagePreferenceStore(UiLanguage stored)
        {
            Stored = stored;
        }

        /// <inheritdoc />
        public bool TryLoad(out UiLanguage language)
        {
            if (ThrowOnLoad) throw new InvalidOperationException("保存先の読込に失敗した（テスト用）");

            if (Stored.HasValue)
            {
                language = Stored.Value;
                return true;
            }

            language = UiLanguage.En;
            return false;
        }

        /// <inheritdoc />
        public void Save(UiLanguage language)
        {
            if (ThrowOnSave) throw new InvalidOperationException("保存先の書込に失敗した（テスト用）");

            SaveCount++;
            LastSaved = language;
            Stored = language;
        }

        /// <inheritdoc />
        public void Clear()
        {
            ClearCount++;
            Stored = null;
        }
    }
}
