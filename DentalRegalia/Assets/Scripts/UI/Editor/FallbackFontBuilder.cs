// 日本語の欠け字を補う 静的フォールバック(TMP)を作る。
// 主フォント MPLUS1p に無い字(齲・嗽・瘻 など 歯科の字)を、ゲームの文から集めて
// IPAゴシック(Assets/UI/Fonts/ipag.ttf、IPAフォントライセンスv1.0)で 静的アトラスに焼く。
// 静的なので ビルドには ttf を入れない(WebGL の容量を増やさない)。
// 文が増えたら メニュー「DentalRegalia/UI/欠け字フォールバックを作り直す」を 実行する。
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

public static class FallbackFontBuilder
{
    public const string MainTtf = "Assets/Fonts/MPLUS1p-Regular.ttf";
    public const string FallbackTtf = "Assets/UI/Fonts/ipag.ttf";
    public const string OutPath = "Assets/UI/Resources/UIFonts/DR_Fallback SDF.asset";

    // TK の文にあって まだ Unity 側の資料に 来ていない字(interior.js の「茣蓙」)。
    const string Extra = "茣蓙";

    static readonly string[] TextExts = { ".json", ".txt", ".cs", ".csv", ".bytes" };

    [MenuItem("DentalRegalia/UI/欠け字フォールバックを作り直す")]
    public static void BuildMenu()
    {
        Debug.Log("[UI] " + Build());
    }

    /// <summary>ゲームの文で使う字のうち 主フォントに無いものを 集める。</summary>
    public static string CollectMissing()
    {
        var chars = new HashSet<char>();
        foreach (var path in Directory.GetFiles("Assets", "*.*", SearchOption.AllDirectories))
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (!TextExts.Contains(ext)) continue;
            var p = path.Replace('\\', '/');
            if (p.Contains("/TextMesh Pro/") || p.Contains("/Editor/") || p.StartsWith("Assets/UI/Fonts/")) continue;
            string s;
            try { s = new UTF8Encoding(false, true).GetString(File.ReadAllBytes(p)); } catch { continue; }   // 絵などの 中身(UTF-8 で ない .bytes)は 飛ばす
            if (s.IndexOf('\0') >= 0) continue;
            foreach (var c in s)
                if (c >= 0x3000 || (c >= 0x2000 && c < 0x3000) || (c >= 0xA0 && c < 0x2000)) chars.Add(c);
        }
        // マップ(StreamingAssets/tk/maps/*.drmp)の 頭の JSON(会話・看板・名前)
        foreach (var path in Directory.Exists("Assets/StreamingAssets") ? Directory.GetFiles("Assets/StreamingAssets", "*.drmp", SearchOption.AllDirectories) : new string[0])
        {
            string s = DrmpJson(path);
            if (s == null) continue;
            foreach (var c in s)
                if (c >= 0x3000 || (c >= 0x2000 && c < 0x3000) || (c >= 0xA0 && c < 0x2000)) chars.Add(c);
        }
        foreach (var c in Extra) chars.Add(c);
        var main = AssetDatabase.LoadAssetAtPath<Font>(MainTtf);
        var probe = TMP_FontAsset.CreateFontAsset(main, 48, 6, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
        var sb = new StringBuilder();
        foreach (var c in chars.OrderBy(c => c))
        {
            if (char.IsSurrogate(c) || c == '\uFEFF' || char.IsControl(c)) continue;
            if (!probe.HasCharacter(c, false, true)) sb.Append(c);
        }
        Object.DestroyImmediate(probe, true);
        return sb.ToString();
    }

    /// <summary>drmp: "DRMP" + 版(u32) + JSON の長さ(u32) + JSON(UTF-8) + 以下 バイナリ。</summary>
    public static string DrmpJson(string path)
    {
        try
        {
            var b = File.ReadAllBytes(path);
            if (b.Length < 12 || b[0] != 'D' || b[1] != 'R' || b[2] != 'M' || b[3] != 'P') return null;
            int len = System.BitConverter.ToInt32(b, 8);
            if (len <= 0 || 12 + len > b.Length) return null;
            return Encoding.UTF8.GetString(b, 12, len);
        }
        catch { return null; }
    }

    /// <summary>フォールバックを作る(あれば作り直す)。結果の説明を返す。</summary>
    public static string Build()
    {
        var missing = CollectMissing().Replace("\u141F", "");   // IPA にも 無い(UIKit.Esc が / に する)
        var ipa = AssetDatabase.LoadAssetAtPath<Font>(FallbackTtf);
        if (ipa == null) return "IPAゴシックが 見つからない: " + FallbackTtf;

        var dir = Path.GetDirectoryName(OutPath).Replace('\\', '/');
        if (!AssetDatabase.IsValidFolder(dir))
        {
            Directory.CreateDirectory(dir);
            AssetDatabase.Refresh();
        }
        if (AssetDatabase.LoadAssetAtPath<Object>(OutPath) != null) AssetDatabase.DeleteAsset(OutPath);

        // 主フォントと 同じ 48pt・余白6・SDFAA。字が少ないので 512 で足りる(足りなければ 広げる)。
        int size = 512;
        TMP_FontAsset fa = null;
        string notIn = "";
        int prevLeft = int.MaxValue;
        for (; ; size *= 2)
        {
            if (fa != null) Object.DestroyImmediate(fa, true);
            fa = TMP_FontAsset.CreateFontAsset(ipa, 48, 6, GlyphRenderMode.SDFAA, size, size, AtlasPopulationMode.Dynamic, false);
            fa.TryAddCharacters(missing, out notIn, false);
            // アトラスに入りきらなかった字と IPA に無い字が notIn に残る。広げても減らなければ IPA に無い字だけ。
            if (notIn.Length == 0 || notIn.Length >= prevLeft || size >= 2048) break;
            prevLeft = notIn.Length;
        }
        fa.name = "DR_Fallback SDF";
        AssetDatabase.CreateAsset(fa, OutPath);
        var tex = fa.atlasTexture;
        tex.name = fa.name + " Atlas";
        AssetDatabase.AddObjectToAsset(tex, fa);
        var mat = fa.material;
        mat.name = fa.name + " Material";
        AssetDatabase.AddObjectToAsset(mat, fa);
        fa.atlasPopulationMode = AtlasPopulationMode.Static; // ttf の参照を外す
        EditorUtility.SetDirty(fa);
        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(OutPath);
        return "フォールバック " + OutPath + " : 主フォントに無い字 " + missing.Length + " 字 (" + missing + ")、入れた字 "
               + fa.characterTable.Count + " 字、アトラス " + size + "、どちらにも無い字: " + (notIn.Length == 0 ? "なし" : notIn);
    }
}
