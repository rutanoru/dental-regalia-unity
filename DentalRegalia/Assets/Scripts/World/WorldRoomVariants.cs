using System.Collections.Generic;
using DentalRegalia.Story;
using UnityEngine;

namespace DentalRegalia.World
{
    /// <summary>
    /// 物語や依頼の進み具合で変わる家具・病人・小物(TK interior.js の when / topFn / sleeperFn など)と、カストの大炉の火・森の祠・氷の玉座の間の花びら。
    /// 表は Tools/export/export_variants.js が書く。地図を読む時に 1 度だけ、もとの物を消して新しい物を置き、通れる升を直す。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class WorldRoomVariants
    {
        public const string AtlasPath = "TK/scene/room_variants_atlas";
        static Dictionary<string, object> s_all;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_all = null;

        static Dictionary<string, object> All()
        {
            if (s_all != null) return s_all;
            var ta = Resources.Load<TextAsset>("TK/scene/room_variants");
            if (ta == null) Debug.LogWarning("[World] room_variants.json が無い");
            return s_all = ta != null ? MiniJson.Parse(ta.text) as Dictionary<string, object> ?? new Dictionary<string, object>() : new Dictionary<string, object>();
        }

        /// <summary>表の 1 項目の今の値。ph: 結末の後なら 2、前なら 0 / end.x: 依頼の結び / st.x:1,3 依頼の段(1 以上・3 以上で分ける) / step:6 物語の段階 / ほかは旗。</summary>
        public static string ValueOf(string v, SaveData st)
        {
            if (v == "ph") return st != null && st.HasFlag("clear") ? "2" : "0";
            if (v.StartsWith("end.")) return (st != null ? StorySide.End(v.Substring(4)) : null) ?? "-";
            if (v.StartsWith("st.") || v.StartsWith("step:"))
            {
                int c = v.IndexOf(':'), n = st == null ? 0 : c == 4 && v[2] == 'e' ? st.step : StorySide.St(v.Substring(3, c - 3)), r = 0;
                foreach (var t in v.Substring(c + 1).Split(',')) { int k = int.Parse(t); if (n >= k && k > r) r = k; }
                return r.ToString();
            }
            return st != null && st.HasFlag(v) ? "1" : "0";
        }

        public static string KeyFor(string id, SaveData st)
        {
            if (id == null || !(All().Get(id) is Dictionary<string, object> d) || !(d.Get("vars") is List<object> vars)) return null;
            var ps = new string[vars.Count]; for (int i = 0; i < ps.Length; i++) ps[i] = ValueOf((string)vars[i], st);
            return string.Join("|", ps);
        }

        /// <summary>map を今の状態に合わせる。変えた時 true。</summary>
        public static bool Apply(MapData map, SaveData st)
        {
            if (map == null) return false;
            string key = KeyFor(map.id, st); if (key == null) return false;
            var d = (Dictionary<string, object>)All()[map.id]; var states = d.Obj("states");
            if (states == null || !states.Has(key)) return false;
            var v = (Dictionary<string, object>)d.Arr("list")[states.Int(key)];
            var hide = new List<int>(); foreach (var o in v.Arr("hide")) hide.Add(System.Convert.ToInt32(o));
            hide.Sort(); for (int i = hide.Count - 1; i >= 0; i--) if (hide[i] < map.objects.Count) map.objects.RemoveAt(hide[i]);
            foreach (var o in v.Arr("add")) { var mo = MapData.ObjectFrom((Dictionary<string, object>)o); mo.alt = true; map.objects.Add(mo); }
            var ch = map.pass != null ? map.pass.ToCharArray() : null;
            if (ch != null)
            {
                foreach (var o in v.Arr("pass")) { var q = (List<object>)o; int i = System.Convert.ToInt32(q[0]); if (i >= 0 && i < ch.Length) ch[i] = System.Convert.ToInt32(q[1]) != 0 ? '1' : '0'; }
                map.pass = new string(ch);
            }
            return true;
        }
    }
}
