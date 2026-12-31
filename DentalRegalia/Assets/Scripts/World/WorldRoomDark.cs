using System.Collections.Generic;
using UnityEngine;

namespace DentalRegalia.World
{
    /// <summary>黒い月の間(flags.fall かつ未 clear)の部屋の絵。窓を夜の色に塗り、差しこむ光を引いた床と壁の絵を作る(TK interior.js の ph === 1)。</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class WorldRoomDark
    {
        struct Win { public Vector4 x; public bool cold, paper; }
        static Dictionary<string, Win> s_win;
        static Material s_mat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_win = null; s_mat = null; }

        public static bool IsDark(SaveData st) => st != null && st.HasFlag("fall") && !st.HasFlag("clear");

        /// <summary>書き出した窓の表(Tools/export/export_windows.js)にある部屋か。</summary>
        public static bool Knows(string id) { Read(); return id != null && s_win.ContainsKey(id); }

        static void Read()
        {
            if (s_win != null) return;
            s_win = new Dictionary<string, Win>();
            var ta = Resources.Load<TextAsset>("TK/scene/room_windows");
            if (ta == null) { Debug.LogWarning("[World] room_windows.json が無い"); return; }
            if (!(MiniJson.Parse(ta.text) is Dictionary<string, object> d)) return;
            foreach (var kv in d)
            {
                if (!(kv.Value is Dictionary<string, object> o) || !(o.Get("x") is List<object> l) || l.Count == 0) continue;
                var w = new Win { x = new Vector4(-99, -99, -99, -99), cold = System.Convert.ToInt32(o.Get("cold")) != 0, paper = System.Convert.ToInt32(o.Get("paper")) != 0 };
                for (int i = 0; i < l.Count && i < 4; i++) w.x[i] = System.Convert.ToSingle(l[i]);
                s_win[kv.Key] = w;
            }
        }

        /// <summary>夜の窓の絵。当てはまらない地図・作れない時は null(元の絵のまま)。返した絵は呼んだ側が破棄する。</summary>
        public static RenderTexture Make(MapData m, Texture ground, SaveData st)
        {
            if (m == null || ground == null || m.kind != "room" || !IsDark(st)) return null;
            Read(); if (!s_win.TryGetValue(m.id, out var w)) return null;
            if (s_mat == null)
            {
                var sh = Resources.Load<Shader>("TK/scene/RoomDark"); if (sh == null || !sh.isSupported) return null;
                s_mat = new Material(sh) { hideFlags = HideFlags.DontSave };
            }
            var rt = new RenderTexture(ground.width, ground.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "RoomDark_" + m.id, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, useMipMap = false };
            s_mat.SetVector("_Size", new Vector4(m.w * 48f, m.h * 48f)); s_mat.SetVector("_Win", w.x); s_mat.SetVector("_Opt", new Vector4(w.paper ? 1 : 0, w.cold ? 1 : 0));
            var was = RenderTexture.active; Graphics.Blit(ground, rt, s_mat); RenderTexture.active = was;
            return rt;
        }
    }
}
