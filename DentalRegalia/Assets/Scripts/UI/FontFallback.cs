// 主フォント(MPLUS1p)に無い字を 出すための フォールバックを 起動時に つなぐ。
// アトラスは Editor/FallbackFontBuilder で 作る(Resources/UIFonts/DR_Fallback SDF)。
using TMPro;
using UnityEngine;

public static class FontFallback
{
    public const string ResPath = "UIFonts/DR_Fallback SDF";
    static TMP_FontAsset s_fallback;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        if (s_fallback == null) s_fallback = Resources.Load<TMP_FontAsset>(ResPath);
        if (s_fallback == null) return;
        // 主フォントの 表に 足す(TMP_Settings の 全体の表は アセットなので 触らない。実行中だけの 変更)。
        var main = TMP_Settings.defaultFontAsset;
        if (main != null)
        {
            if (main.fallbackFontAssetTable == null) main.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset>();
            main.fallbackFontAssetTable.RemoveAll(x => x == null);   // 作り直した 後の 抜けがらが あると、TMP は そこで 探すのを やめる
            if (!main.fallbackFontAssetTable.Contains(s_fallback))
            {
                main.fallbackFontAssetTable.Add(s_fallback);
#if UNITY_EDITOR
                // Editor では アセットの中身が 残るので、Play を 抜けるときに 外す(Assets/Fonts を 書き換えないため)。
                Application.quitting -= Uninstall;
                Application.quitting += Uninstall;
#endif
            }
        }
    }

    static void Uninstall()
    {
        var main = TMP_Settings.defaultFontAsset;
        if (main != null && main.fallbackFontAssetTable != null && s_fallback != null)
            main.fallbackFontAssetTable.Remove(s_fallback);
    }

    /// <summary>確かめ用: 文の中で 主フォントにもフォールバックにも 無い字を 返す。</summary>
    public static string MissingIn(string text)
    {
        Install();
        var main = TMP_Settings.defaultFontAsset;
        if (main == null || string.IsNullOrEmpty(text)) return "";
        var sb = new System.Text.StringBuilder();
        foreach (var c in text)
        {
            if (char.IsSurrogate(c) || char.IsControl(c) || c == '\uFEFF') continue;
            if (!main.HasCharacter(c, true, true) && sb.ToString().IndexOf(c) < 0) sb.Append(c);
        }
        return sb.ToString();
    }
}
