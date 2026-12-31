using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>道具・装備の 印(TK nakama.js の ICOF。16x16 の 絵と 対応は TK から 書き出した drmap/icons・iconmap)。</summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class ItemIcon
{
    static JObject s_map; static Texture2D s_tex; static readonly Dictionary<int, Sprite> s_sp = new Dictionary<int, Sprite>();

    /// <summary>印。無ければ null。「だいじなもの」は "#key"。</summary>
    public static Sprite Get(string id)
    {
        if (id == null) return null;
        if (s_tex == null)
        {
            s_sp.Clear(); var ta = Resources.Load<TextAsset>("drmap/icons"); var mp = Resources.Load<TextAsset>("drmap/iconmap");
            if (ta == null || mp == null) return null;
            s_map = JObject.Parse(mp.text);
            s_tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave }; s_tex.LoadImage(ta.bytes, true);
            s_tex.filterMode = FilterMode.Point; s_tex.wrapMode = TextureWrapMode.Clamp;
        }
        if (s_map[id] == null) return null;
        int k = (int)s_map[id];
        if (!s_sp.TryGetValue(k, out var sp) || sp == null)   // 場面の 切りかえで 絵だけ 消える ことがある
        {
            s_sp[k] = sp = Sprite.Create(s_tex, new Rect(k % 16 * 16, s_tex.height - 16 - k / 16 * 16, 16, 16), new Vector2(0.5f, 0.5f), 16, 0, SpriteMeshType.FullRect);
            sp.hideFlags = HideFlags.DontSave;
        }
        return sp;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { s_tex = null; s_map = null; s_sp.Clear(); }
}
