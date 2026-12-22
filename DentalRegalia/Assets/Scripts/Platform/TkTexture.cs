using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ツクール版から書き出した絵を読む。Resources.Load&lt;Texture2D&gt; の代わりに使う(path は拡張子なしで同じ)。
/// 絵は &lt;path&gt;.bytes(Tools/export/pack_textures.py が作る)に入っていて、無ければ普通のテクスチャを探す。
/// 形式: "DRTX" | u8 種類(1=PNG / 2=JPG+透明度PNG / 3=JPG) | u8 点描画か | u8 縮小用の段を作るか | u8 予備 | i32 長さ | 本体 | (種類2だけ)i32 長さ | 透明度
/// 参照が無くなった絵はシーン切り替え時の Resources.UnloadUnusedAssets で消える(ここでは弱い参照しか持たない)。
/// </summary>
#if UNITY_6000_0_OR_NEWER
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
public static class TkTexture
{
    static readonly Dictionary<string, WeakReference<Texture2D>> s_cache = new Dictionary<string, WeakReference<Texture2D>>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => s_cache.Clear();

    public static Texture2D Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (s_cache.TryGetValue(path, out var w) && w.TryGetTarget(out var t) && t != null) return t;
        var ta = Resources.Load<TextAsset>(path);
        if (ta == null) return Resources.Load<Texture2D>(path);
        try { t = Decode(ta.bytes); }
        catch (Exception e) { Debug.LogError("[TkTexture] " + path + ": " + e.Message); t = null; }
        Resources.UnloadAsset(ta);
        if (t == null) return null;
        t.name = path;
        s_cache[path] = new WeakReference<Texture2D>(t);
        return t;
    }

    public static bool Exists(string path) => Load(path) != null;

    static Texture2D Decode(byte[] b)
    {
        if (b.Length < 12 || b[0] != 'D' || b[1] != 'R' || b[2] != 'T' || b[3] != 'X') return null;
        int kind = b[4]; bool point = b[5] == 1, mips = b[6] == 1;
        int n = BitConverter.ToInt32(b, 8);
        var body = new byte[n]; Buffer.BlockCopy(b, 12, body, 0, n);
        Texture2D t;
        if (kind == 2)
        {
            int m = BitConverter.ToInt32(b, 12 + n);
            var mask = new byte[m]; Buffer.BlockCopy(b, 16 + n, mask, 0, m);
            var c = new Texture2D(2, 2, TextureFormat.RGB24, false); c.LoadImage(body);
            var a = new Texture2D(2, 2, TextureFormat.RGB24, false); a.LoadImage(mask);
            var pc = c.GetPixels32(); var pa = a.GetPixels32();
            if (pc.Length != pa.Length) throw new Exception("色と透明度の大きさが違う");
            for (int i = 0; i < pc.Length; i++) pc[i].a = pa[i].r;
            t = new Texture2D(c.width, c.height, TextureFormat.RGBA32, mips);
            t.SetPixels32(pc); t.Apply(mips, true);
            Destroy(c); Destroy(a);
        }
        else
        {
            t = new Texture2D(2, 2, TextureFormat.RGBA32, mips);
            t.LoadImage(body, true);
        }
        t.wrapMode = TextureWrapMode.Clamp;
        t.filterMode = point ? FilterMode.Point : mips ? FilterMode.Trilinear : FilterMode.Bilinear;
        return t;
    }

    static void Destroy(UnityEngine.Object o) { if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o); }
}
