// 文の 差しかえ(TK story2 の 00_core.js fix)。もとの 文は そのまま 持ち、表示の 直前に、いまの 旗・仲間・交流の 段・依頼の 答えで 直す。
//  WHOLE(鍵を 含む 台詞を 頁ごと ぜんぶ)→ LIST(rp 一枚を 丸ごと / r 一部 / a あとに 足す / b 前に 足す / x 出さない)→ post(TK の fmt の 残りの 層。頁 → 頁)
//  規則は Resources/Story/fix.json(Tools~/build_fix.js)。本編の 台本(story_events.json)は 直した あとの 文なので、ここは 通さない。
using System;
using System.Collections.Generic;
using System.Linq;
using DentalRegalia.Battle;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.Story
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class StoryText
    {
        sealed class Rule { public string t, k, v; public JToken w; }
        static List<Rule> s_whole, s_list;
        static Dictionary<string, string> s_post;
        static Dictionary<string, string[]> s_folk;
        static JArray s_walk;
        /// <summary>迷宮の 掛け合い(StoryWalk)。</summary>
        public static JArray Walk { get { Load(); return s_walk ?? new JArray(); } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_whole = s_list = null; s_post = null; s_folk = null; s_walk = null; InEpilogue = false; MapId = null; }

        /// <summary>「それぞれの その後」を 流して いる あいだ。</summary>
        public static bool InEpilogue;
        /// <summary>試験用:いまの 地図の 代わり。</summary>
        public static string MapId;

        static void Load()
        {
            if (s_list != null) return;
            s_whole = new List<Rule>(); s_list = new List<Rule>(); s_post = new Dictionary<string, string>(StringComparer.Ordinal); s_folk = new Dictionary<string, string[]>(StringComparer.Ordinal);
            var ta = Resources.Load<TextAsset>("Story/fix"); if (ta == null) { Debug.LogError("[Story] Story/fix が無い"); return; }
            var j = JObject.Parse(ta.text);
            foreach (var e in (JArray)j["whole"]) s_whole.Add(new Rule { k = (string)e[0], v = (string)e[1], w = e[2] });
            foreach (var e in (JArray)j["list"]) s_list.Add(new Rule { t = (string)e[0], k = (string)e[1], v = (string)e[2], w = e[3] });
            s_walk = j["walk"] as JArray;
            foreach (var p in ((JObject)j["post"]).Properties()) s_post[p.Name] = (string)p.Value;
            foreach (var p in ((JObject)j["folk"]).Properties()) s_folk[p.Name] = p.Value.Select(x => (string)x).ToArray();
        }

        static SaveData S => GameFlow.State;
        static bool Kid => S.HasFlag("kid");
        static int Stp => S.step == 16 && S.HasFlag("sword") ? 17 : S.step;

        /// <summary>条件の 式(fix_patch.js が 付けた 札)。null は いつでも。</summary>
        public static bool Cond(JToken c)
        {
            if (c == null || c.Type == JTokenType.Null) return true;
            if (S == null) return false;
            var a = (JArray)c; string A(int i) => (string)a[i]; int N(int i) => (int)a[i];
            switch ((string)a[0])
            {
                case "t": return true;
                case "f": return S.HasFlag(A(1));
                case "has": return !Kid && StoryState.InParty(A(1));
                case "mem": { var p = PartyStore.Current; return p.Member(A(1)) != null || p.Benched.ContainsKey(A(1)); }
                case "not": return !Cond(a[1]);
                case "and": return a.Skip(1).All(Cond);
                case "or": return a.Skip(1).Any(Cond);
                case "xor": return Cond(a[1]) != Cond(a[2]);
                case "kl": return StoryKz.Lv(A(1)) >= N(2);
                case "bl": return StoryBond.Lv(A(1)) >= N(2);
                case "q": return StoryQuest.Done(A(1), a.Count > 2 ? N(2) : 0);
                case "qany": return StoryQuest.Done(A(1), -1);
                case "val": return StoryState.FlagValue(A(1)) == a[2].ToString();
                case "ss": return StorySide.St(A(1)) >= N(2);
                case "keep": return StorySide.Kept(A(1));
                case "pg": return StorySide.Pg() >= N(1);
                case "stp": return Stp >= N(1) && Stp <= N(2) && !S.HasFlag("clear");
                case "stpge": return Stp >= N(1);
                case "stpeq": return Stp == N(1);
                case "epi": return InEpilogue;
                case "nkgot": return NkGot().Count >= N(1);
                case "alone": return PartyStore.Current.Members.Count <= 1;
                case "map": { var id = MapId ?? S.mapId; return id != null && System.Text.RegularExpressions.Regex.IsMatch(id, A(1)); }
            }
            return false;   // mur(壁画の 何枚目か)は 書き出しの 文が すでに 直って いる
        }

        /// <summary>取りもどした 森の 仲間の 名前(nk_data.js:567 payoffGanz。nkBack_<id> か いま いっしょに いる)。</summary>
        public static List<string> NkGot() => StoryData.NkNames.Where(q => S.HasFlag("nkBack_" + q.Key) || StoryState.InParty(q.Key)).Select(q => q.Value).ToList();

        static string Nm(string s) => S == null || string.IsNullOrEmpty(S.heroName) ? s : s.Replace("{H}", S.heroName);
        static bool In(string p, string k) => p.IndexOf(k, StringComparison.Ordinal) >= 0;
        static string Find(string p, string k)
        {
            if (In(p, k)) return k;
            if (In(k, "{H}")) { var n = Nm(k); if (In(p, n)) return n; }
            return null;
        }

        /// <summary>差しかえた 文(頁は \f)。"" は「その 一枚を 出さない」。</summary>
        public static string Fix(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 4) return s;
            Load();
            foreach (var r in s_whole) if (Find(s, r.k) != null && !In(s, r.v) && !In(Nm(s), Nm(r.v)) && Cond(r.w)) { s = r.v; break; }
            foreach (var e in s_list)
            {
                if (Find(s, e.k) == null || !Cond(e.w)) continue;
                if (e.t != "x" && In(Nm(s), Nm(e.v)) && !In(Nm(e.k), Nm(e.v))) continue;   // すでに 直した 文
                var o = new List<string>(); bool hit = false;
                foreach (var p in s.Split('\f'))
                {
                    var k = hit ? null : Find(p, e.k);
                    if (k == null) { o.Add(p); continue; }
                    hit = true;
                    switch (e.t)
                    {
                        case "x": break;
                        case "rp": o.Add(e.v); break;
                        case "r": o.Add(p.Replace(k, e.v)); break;
                        case "a": o.Add(p); o.Add(e.v); break;
                        default: o.Add(e.v); o.Add(p); break;
                    }
                }
                if (hit) s = string.Join("\f", o);
            }
            return s;
        }
        static string Post(string p)
        {
            if (s_post.TryGetValue(p, out var v)) return v;
            if (S != null && !string.IsNullOrEmpty(S.heroName) && In(p, S.heroName) && s_post.TryGetValue(p.Replace(S.heroName, "{H}"), out v)) return v;
            return p;
        }
        static readonly System.Text.RegularExpressions.Regex KariosRe = new System.Text.RegularExpressions.Regex("カリオス(?!トロ|タット)");
        /// <summary>改めた 名前(nakama.js:3480 カリオストロ・3807 ボルカース)。TK は 文にも メニューの 字にも かける。</summary>
        public static string Rn(string s) => string.IsNullOrEmpty(s) ? s : KariosRe.Replace(s, "カリオストロ").Replace("ボーンドラゴン", "ボルカース");
        /// <summary>画面に 出す 文(差しかえ → 残りの 層 → 仲間に つけた 名前)。"" は 出さない。</summary>
        public static string Final(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            Load();
            s = Fix(s); if (s == "") return s;
            s = Portrait(s);
            return Kagi(Rn(StoryState.NkRename(string.Join("\f", s.Split('\f').SelectMany(p => Post(p).Split('\f'))))));
        }
        /// <summary>大きく 出す 絵(書斎の 椅子で 本を 膝に)に 合わせて 文を 改める(nakama.js:3582 PDESC)。</summary>
        public static string Portrait(string s) => IsPortrait(s) ? s.Replace("白百合を 抱いて、静かに ほほえんでいる。", "膝の 本に 手を 添えて、静かに ほほえんでいる。") : s;
        /// <summary>王妃の 肖像画の 前の 文か(nakama.js:3584。絵を 大きく 見せる)。</summary>
        public static bool IsPortrait(string s) => s != null && (s.StartsWith("王妃セレネの 肖像画。", StringComparison.Ordinal) || s.StartsWith("国王と ふたり、肖像画の 前に 立った。", StringComparison.Ordinal));
        /// <summary>話し手の「 」の 中の「 」は『 』に(nakama.js:6556 kagi)。頁ごとに 数えなおす。</summary>
        public static string Kagi(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('「') < 0) return s;
            var c = s.ToCharArray(); int d = 0;
            for (int i = 0; i < c.Length; i++)
            {
                if (c[i] == '\f') d = 0;
                else if (c[i] == '「') { if (d > 0) c[i] = '『'; d++; }
                else if (c[i] == '」') { d = Math.Max(0, d - 1); if (d > 0) c[i] = '』'; }
            }
            return new string(c);
        }
        public static string[] Pages(string s) { s = Final(s); return string.IsNullOrEmpty(s) ? new string[0] : s.Split('\f'); }

        /// <summary>地図に 書き出した 台詞(その 段の ふつうの 状態で 直した 文)を、いまの 状態で 直しなおす。</summary>
        public static string[] Folk(string[] lines)
        {
            if (lines == null || lines.Length == 0) return lines;
            Load();
            if (!s_folk.TryGetValue(string.Join("\f", lines), out var raw)) return lines;
            var o = raw.SelectMany(Pages).ToArray();
            return o.Length > 0 ? o : lines;
        }
    }
}
