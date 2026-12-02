using System;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEngine;

namespace Mrocks.Editor.Art
{
    /// <summary>Android のランチャーアイコンを 1024 の派生 PNG から割り当てる。設計 06 §2.4。</summary>
    /// <remarks>
    /// 原画（1024×1024 PNG）はユーザーが用意する。派生 PNG（432/324/216/162/108/81）は
    /// <c>sips</c> で事前に生成しておく（設計 06 §2.3）。本クラスは生成済み PNG を読んで
    /// <see cref="PlayerSettings.SetPlatformIcons"/> で割り当てるだけで、画像処理はしない。
    ///
    /// <para>
    /// <b>スロット数をコードに焼き込まない。</b>Unity のバージョンでスロット数・サイズが変わり得るため、
    /// <see cref="PlayerSettings.GetPlatformIcons"/> が返した配列の <see cref="PlatformIcon.width"/> から
    /// 派生 PNG のパスを組み立てる。
    /// </para>
    /// <para>
    /// <b>Adaptive は 2 層必須</b>（実測: <see cref="PlatformIcon.minLayerCount"/> ==
    /// <see cref="PlatformIcon.maxLayerCount"/> == 2、初期 <see cref="PlatformIcon.layerCount"/> == 0）。
    /// 層数はスロットの値から決め、同じ画像を必要枚数ぶん入れる。
    /// </para>
    /// <para><c>Legacy</c> / <c>Round</c> は obsolete なので使わない（<c>Adaptive</c> 固定）。</para>
    /// </remarks>
    public static class AndroidIconApplier
    {
        /// <summary>派生元の 1024 PNG。ストア提出用も兼ねる（設計 06 §2.2）。</summary>
        public const string SourceIconPath = "Assets/Mrocks/Art/AppIcon/MrocksIcon_1024.png";

        /// <summary>派生 PNG のディレクトリ。</summary>
        public const string DerivedDirectory = "Assets/Mrocks/Art/AppIcon/Android";

        /// <summary>メニュー項目のパス。</summary>
        public const string MenuPath = "MROCKS/Art/Android アイコンを割り当てる";

        /// <summary>派生 PNG のファイル名（例: <c>MrocksIcon_432.png</c>）。</summary>
        const string DerivedFileFormat = "MrocksIcon_{0}.png";

        /// <summary>割り当てを実行する。<b>失敗しても例外を投げず理由を返す</b>（Editor メニュー用）。</summary>
        /// <param name="kind">
        /// 割り当てる種別。<see cref="AndroidPlatformIconKind.Adaptive"/> を渡すのが既定。
        /// <para>
        /// 引数の型が <see cref="PlatformIconKind"/> なのは、Unity 6 の
        /// <see cref="PlayerSettings.GetPlatformIcons(NamedBuildTarget, PlatformIconKind)"/> /
        /// <see cref="PlayerSettings.SetPlatformIcons(NamedBuildTarget, PlatformIconKind, PlatformIcon[])"/>
        /// が <see cref="PlatformIconKind"/> を取るため。<c>AndroidPlatformIconKind</c> は enum ではなく
        /// 「<see cref="PlatformIconKind"/> を返す静的フィールドを持つクラス」で、そのままでは引数型にできない
        /// （設計 06 §2.4 のシグネチャからの逸脱。報告済み）。
        /// </para>
        /// </param>
        /// <param name="error">失敗した理由。成功時は <c>null</c>。</param>
        /// <returns>割り当てたスロット数。0 なら失敗（理由は <paramref name="error"/>）。</returns>
        public static int Apply(PlatformIconKind kind, out string error)
        {
            if (kind == null)
            {
                error = "アイコン種別が null です。";
                return 0;
            }

            if (!HasSourceIcon())
            {
                error = MissingSourceMessage();
                return 0;
            }

            var target = NamedBuildTarget.Android;
            PlatformIcon[] icons;
            try
            {
                icons = PlayerSettings.GetPlatformIcons(target, kind);
            }
            catch (Exception ex)
            {
                error = $"アイコンスロットを取得できませんでした（{kind}）: {ex.Message}";
                return 0;
            }

            if (icons == null || icons.Length == 0)
            {
                error = $"Android のアイコンスロットが取得できませんでした（{kind}）。"
                        + "Unity のバージョンと Android ビルドサポートの導入状況を確認してください。";
                return 0;
            }

            // スロットごとの期待層数。割り当て後の読み返し検証に使う。
            var expectedLayers = new int[icons.Length];

            for (var i = 0; i < icons.Length; i++)
            {
                var icon = icons[i];
                if (icon == null)
                {
                    error = $"アイコンスロット {i} が null です（{kind}）。";
                    return 0;
                }

                var size = icon.width > 0 ? icon.width : icon.height;
                if (size <= 0)
                {
                    error = $"アイコンスロット {i} のサイズが不明です（width={icon.width}, height={icon.height}）。";
                    return 0;
                }

                var path = DerivePath(size);
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (texture == null)
                {
                    error = $"{path} が見つかりません。{SourceIconPath} から派生 PNG を生成してください。"
                            + "\n\ncd MROCKS/Assets/Mrocks/Art/AppIcon\n"
                            + "for s in 432 324 216 162 108 81; do\n"
                            + "  sips -z $s $s MrocksIcon_1024.png --out Android/MrocksIcon_$s.png\n"
                            + "done";
                    return 0;
                }

                var layers = ResolveLayerCount(icon);
                var textures = new Texture2D[layers];
                for (var layer = 0; layer < layers; layer++)
                    textures[layer] = texture;

                try
                {
                    icon.SetTextures(textures);
                }
                catch (Exception ex)
                {
                    error = $"アイコンスロット {size}px に画像を設定できませんでした: {ex.Message}";
                    return 0;
                }

                expectedLayers[i] = layers;
            }

            try
            {
                PlayerSettings.SetPlatformIcons(target, kind, icons);
                AssetDatabase.SaveAssets();
            }
            catch (Exception ex)
            {
                error = $"アイコンを保存できませんでした（{kind}）: {ex.Message}";
                return 0;
            }

            // 割り当て後に読み返し、層数が期待どおりか検証する（設計 06 §2.4）。
            PlatformIcon[] saved;
            try
            {
                saved = PlayerSettings.GetPlatformIcons(target, kind);
            }
            catch (Exception ex)
            {
                error = $"割り当て結果を読み返せませんでした（{kind}）: {ex.Message}";
                return 0;
            }

            for (var i = 0; i < saved.Length; i++)
            {
                var actual = saved[i] == null ? 0 : saved[i].GetTextures().Length;
                var expected = i < expectedLayers.Length ? expectedLayers[i] : 0;
                if (actual != expected)
                {
                    error = $"割り当ての検証に失敗しました: スロット {i}"
                            + $"（{saved[i]?.width}px）の層数が {actual} で、期待値 {expected} と一致しません。"
                            + "ビルドプロファイルがアクティブな場合、プロファイル側の設定が優先される可能性があります。";
                    return 0;
                }
            }

            error = null;
            return saved.Length;
        }

        /// <summary>1024 の派生元が存在するか（メニューの Validate 用）。</summary>
        public static bool HasSourceIcon()
        {
            return AssetDatabase.LoadAssetAtPath<Texture2D>(SourceIconPath) != null;
        }

        /// <summary>派生 PNG のパスを組み立てる。</summary>
        static string DerivePath(int size)
        {
            return DerivedDirectory + "/" + string.Format(DerivedFileFormat, size);
        }

        /// <summary>
        /// スロットが要求する層数を決める。2 層必須なら 2、そうでなければ少なくとも 1。
        /// </summary>
        static int ResolveLayerCount(PlatformIcon icon)
        {
            if (icon.maxLayerCount > 0)
                return icon.maxLayerCount;

            return Mathf.Max(1, icon.minLayerCount);
        }

        static string MissingSourceMessage()
        {
            return $"{SourceIconPath} を置いてください（1024×1024 の PNG）。"
                   + "\n\n原画が無いためアイコンの割り当ては行いませんでした。";
        }

        [MenuItem(MenuPath, priority = 200)]
        static void ApplyAdaptiveFromMenu()
        {
            var kind = AndroidPlatformIconKind.Adaptive;
            var count = Apply(kind, out var error);

            if (count > 0)
            {
                EditorUtility.DisplayDialog(
                    "MROCKS",
                    $"Android のアイコンを {count} スロットに割り当てました（{kind}）。",
                    "OK");
                return;
            }

            EditorUtility.DisplayDialog("MROCKS", string.IsNullOrEmpty(error) ? "割り当てに失敗しました。" : error, "OK");
        }

        [MenuItem(MenuPath, true)]
        static bool ValidateApplyAdaptiveFromMenu()
        {
            return HasSourceIcon();
        }
    }
}
