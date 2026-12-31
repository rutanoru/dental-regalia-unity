// 仲間の 魔物との 絆(メニュー「きずな」、10段階)。TK nk_data.js:776-893 + nakama.js:632-1192(10段階版)。
// 文と 段階は Assets/Resources/Story/bond.json(TK 実行後の NKD.BOND を 取り出した もの)。
// 記録は GameFlow.State.extraJson の "bond"(TK S.bond と 同じ 形)。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DentalRegalia.Battle;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.Story
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class StoryBond
    {
        static JObject s_root;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_root = null; s_wired = false; s_front = null; ToastHook = null; }
        public static JObject Root
        {
            get
            {
                if (s_root == null) { var ta = Resources.Load<TextAsset>("Story/bond"); s_root = ta != null ? JObject.Parse(ta.text) : new JObject(); }
                return s_root;
            }
        }
        public static int Max => (int?)Root["max"] ?? 10;
        static SaveData S => GameFlow.State;
        static bool Has(string id) => PartyStore.Current.Members.Any(m => m.Id == id);
        static string Nm(string id) => StoryMenus.MonName(id);
        static JArray Stages(string id) => Root["bond"]?[id] as JArray;
        static string Arr(string k, int i) => (string)(Root[k] as JArray)?[i];

        // ---------------- 記録 ----------------
        static JObject Extra() { try { return string.IsNullOrEmpty(S.extraJson) ? new JObject() : JObject.Parse(S.extraJson); } catch (Exception) { return new JObject(); } }
        static void SaveExtra(JObject j) => S.extraJson = j.ToString(Newtonsoft.Json.Formatting.None);
        static JObject NewCount(bool towns) { var o = new JObject { ["wins"] = 0, ["clean"] = 0, ["fam"] = new JObject() }; if (towns) o["towns"] = new JObject(); return o; }
        static JObject Bs(JObject ex, string id)
        {
            // 親の ある JToken を 代入すると 複製に なるので、新しく 作った ときだけ 入れる
            if (!(ex["bond"] is JObject b)) { b = new JObject(); ex["bond"] = b; }
            var o = b[id] as JObject;
            if (o == null) { o = new JObject { ["lv"] = 0, ["c"] = NewCount(true), ["b"] = NewCount(false) }; b[id] = o; }
            if (!(o["c"] is JObject)) o["c"] = NewCount(true);
            if (!(o["c"]["towns"] is JObject)) o["c"]["towns"] = new JObject();
            if (!(o["c"]["fam"] is JObject)) o["c"]["fam"] = new JObject();
            if (!(o["b"] is JObject)) o["b"] = NewCount(false);
            if (!(o["b"]["fam"] is JObject)) o["b"]["fam"] = new JObject();
            return o;
        }
        public static int Lv(string id) => (int?)(Extra()["bond"]?[id]?["lv"]) ?? 0;
        static JObject StageOf(JObject s, string id) { var L = Stages(id); int lv = (int)s["lv"]; return L != null && lv < L.Count ? (JObject)L[lv] : null; }
        static bool BossDone(int r) => S.HasFlag("boss" + r);

        /// <summary>TK で 関数だった 文({has,yes,no} か {v})を 今の 顔ぶれで 選ぶ。</summary>
        static JToken Val(JToken t)
        {
            if (t is JObject o)
            {
                if (o["has"] != null) return Has((string)o["has"]) ? o["yes"] : o["no"];
                if (o["v"] != null) return o["v"];
            }
            return t;
        }

        public sealed class Need { public bool done, met, gate; public string txt = "", prog = ""; }

        /// <summary>nakama.js:1119 N.bondNeed</summary>
        static Need NeedOf(JObject s, string id)
        {
            var st = StageOf(s, id);
            if (st == null) return new Need { done = true, txt = "絆は もう いちばん 深い" };
            var n = (JObject)st["need"];
            if (st["after"] != null && !BossDone((int)st["after"])) return new Need { gate = true, txt = $"物語を すすめる({Arr("dunName", (int)st["after"])}の 主を 倒す)" };
            if (st["step"] != null && S.step < (int)st["step"]) return new Need { gate = true, txt = "物語を すすめる" };
            if (st["with"] != null && !Has((string)st["with"])) { var w = (string)st["with"]; return new Need { gate = true, txt = $"{(w == "vice" ? "ある 人物" : Nm(w))}と いっしょに いる ときに" }; }
            var c = (JObject)s["c"]; var b = (JObject)s["b"]; int nn = (int?)n["n"] ?? 0;
            switch ((string)n["type"])
            {
                case "town": { int k = ((JObject)c["towns"]).Count; return new Need { met = k >= nn, txt = nn >= 8 ? "いっしょに 八つの 町を ぜんぶ 訪れる" : $"いっしょに ちがう 町を {nn}か所 訪れる", prog = $"{Math.Min(k, nn)}/{nn}" }; }
                case "visit":
                    {
                        bool ok = s["met"] != null && (int)s["met"] == (int)s["lv"]; bool pre = n["boss"] != null && !BossDone((int)n["boss"]);
                        return new Need { met = ok, txt = (n["boss"] != null ? $"{Arr("dunName", (int)n["boss"])}の 主を 倒し、" : "") + $"{Arr("townName", (int)n["town"])}を いっしょに 訪れる", prog = ok ? "済" : pre ? "主は まだ" : "" };
                    }
                case "gift": { var it = (string)n["item"]; PartyStore.Current.Items.TryGetValue(it, out var k); return new Need { met = k >= nn, txt = $"{PartyStore.Data.ItemName(it)}を {nn}つ わたす", prog = $"持ち物 {k}/{nn}" }; }
                case "gold": { long k = PartyStore.Current.Gold; return new Need { met = k >= nn, txt = $"{nn}ゴールド わたす", prog = $"所持金 {k}G" }; }
                case "wins": { int k = (int)c["wins"] - (int)b["wins"]; return new Need { met = k >= nn, txt = $"戦う 仲間に 入れて {nn}回 勝つ", prog = $"{Math.Min(k, nn)}/{nn}" }; }
                case "clean": { int k = (int)c["clean"] - (int)b["clean"]; return new Need { met = k >= nn, txt = $"戦う 仲間に 入れ、だれも 倒れずに {nn}回 勝つ", prog = $"{Math.Min(k, nn)}/{nn}" }; }
                case "fam":
                    {
                        var f = (string)n["fam"]; int k = ((int?)c["fam"][f] ?? 0) - ((int?)b["fam"][f] ?? 0);
                        return new Need { met = k >= nn, txt = $"いっしょに {(string)Root["famName"]?[f] ?? f}の 魔物を {nn}体 倒す", prog = $"{Math.Min(k, nn)}/{nn}" };
                    }
                case "boss": { bool ok = BossDone((int)n["r"]); return new Need { met = ok, txt = $"{Arr("dunName", (int)n["r"])}の 主を 倒す", prog = ok ? "済" : "" }; }
                case "lv": { var m = PartyStore.Current.Member(id); int k = m != null ? m.Lv : 0; return new Need { met = k >= nn, txt = $"{Nm(id)}の レベルを {nn}に する", prog = $"Lv{k}/{nn}" }; }
                case "talk": return new Need { met = true, txt = "話を 聞いて 答える" };
            }
            return new Need();
        }
        public static Need NeedOf(string id) { var ex = Extra(); return NeedOf(Bs(ex, id), id); }

        public static string Hearts(int lv) => new string('♥', lv) + new string('♡', Math.Max(0, Max - lv));
        static string SkillName(string k) => k == null ? null : (string)Root["skills"]?[k]?["name"];
        static bool IsSpell(string k) => k != null && (bool?)Root["skills"]?[k]?["spell"] == true;
        static string StatTxt(JObject o) => string.Join("・", o.Properties().Select(p => $"{(string)Root["statName"]?[p.Name] ?? p.Name}+{p.Value}"));

        /// <summary>nk_data.js:839 bondGot</summary>
        static List<string> Got(string id)
        {
            var L = Stages(id); int lv = Lv(id); var o = new List<string>();
            for (int i = 0; L != null && i < Math.Min(lv, L.Count); i++)
            {
                var r = L[i]["rew"]; var sk = SkillName((string)r?["sk"]); var hs = SkillName((string)r?["hsk"]);
                if (sk != null) o.Add("技「" + sk + "」");
                if (hs != null) o.Add("{H}の 技「" + hs + "」");
            }
            return o;
        }

        /// <summary>nakama.js:1140 N.bondInfo</summary>
        public static List<string> Info(string id)
        {
            int lv = Lv(id); var nd = NeedOf(id); var got = Got(id);
            var L = new List<string> { $"絆 {Hearts(lv)}(Lv{lv}/{Max})" };
            if (nd.done) L.Add("いちばん 深い 絆で 結ばれている。");
            else L.Add((nd.met ? "★話せる:" : nd.gate ? "待つ:" : "望み:") + nd.txt + (nd.prog != "" ? $"({nd.prog})" : ""));
            if (got.Count > 0) L.Add("得た 力:" + string.Join("・", got));
            return L;
        }

        /// <summary>絆で 覚えた 技の id(nk_data.js:828 bondSkills。Battle が 覚えている 技に 足す)。hero は 全員分の hsk。</summary>
        public static List<string> Skills(string memberId)
        {
            var o = new List<string>();
            foreach (var id in (Root["order"] as JArray ?? new JArray()).Select(x => (string)x))
            {
                if (memberId != "hero" && memberId != id) continue;
                var L = Stages(id); int lv = Lv(id);
                for (int i = 0; L != null && i < Math.Min(lv, L.Count); i++) { var k = (string)L[i]["rew"]?[memberId == "hero" ? "hsk" : "sk"]; if (k != null) o.Add(k); }
            }
            return o;
        }

        // ---------------- 数える ----------------
        /// <summary>nk_data.js:801 tellIfMet</summary>
        static void TellIfMet(JObject s, string id)
        {
            var nd = NeedOf(s, id); var st = StageOf(s, id);
            if (st == null || !nd.met || nd.done) return;
            var ty = (string)st["need"]["type"];
            if (s["tell"] != null && (int)s["tell"] == (int)s["lv"]) return;
            if (ty == "talk" || ty == "gift" || ty == "gold") return;
            s["tell"] = (int)s["lv"];
            Toast($"♥ {Nm(id)}が 何か 話したそうに している(メニュー →「きずな」)");
        }
        public static Action<string> ToastHook;   // 試験用
        static void Toast(string t)
        {
            ToastHook?.Invoke(t);
            if (!Application.isPlaying) return;
            try { UIKit.Toast(UIData.Fmt(t)); } catch (Exception) { }
        }

        /// <summary>nk_data.js:809 bondOnWin(front=戦った 4人、kills=種族ごとの 数、clean=だれも 倒れていない)</summary>
        public static void OnWin(IEnumerable<string> front, IDictionary<string, int> kills, bool clean)
        {
            if (S == null || S.HasFlag("kid")) return;
            var ex = Extra(); bool ch = false;
            foreach (var id in front)
            {
                if (!StoryMenus.IsMon(id)) continue; var s = Bs(ex, id); ch = true;
                var c = (JObject)s["c"]; c["wins"] = (int)c["wins"] + 1; if (clean) c["clean"] = (int)c["clean"] + 1;
                if (kills != null) foreach (var kv in kills) c["fam"][kv.Key] = ((int?)c["fam"][kv.Key] ?? 0) + kv.Value;
                TellIfMet(s, id);
            }
            if (ch) SaveExtra(ex);
        }

        /// <summary>nk_data.js:818 bondOnTown(t:町の 番号 0〜7)</summary>
        public static void OnTown(int t, IEnumerable<string> party)
        {
            if (S == null || S.HasFlag("kid") || t < 0) return;
            var ex = Extra(); bool ch = false;
            foreach (var id in party)
            {
                if (!StoryMenus.IsMon(id)) continue; var s = Bs(ex, id); ch = true;
                s["c"]["towns"][t.ToString()] = 1;
                var st = StageOf(s, id);
                if (st != null && (string)st["need"]["type"] == "visit" && (int)st["need"]["town"] == t
                    && (st["need"]["boss"] == null || BossDone((int)st["need"]["boss"])) && (st["after"] == null || BossDone((int)st["after"]))) s["met"] = (int)s["lv"];
                TellIfMet(s, id);
            }
            if (ch) SaveExtra(ex);
        }
        /// <summary>TK townOf(T か I で 始まる 地図の 番号)。</summary>
        public static int TownOf(string map)
        {
            var m = System.Text.RegularExpressions.Regex.Match(map ?? "", "^[TI](\\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : -1;
        }

        // 戦闘の 前後で 数える(TK victory の 包み)
        static bool s_wired;
        static List<string> s_front;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void Wire()
        {
            if (s_wired) return; s_wired = true;
            GameFlow.BattleStarting += _ => { s_front = PartyStore.Current.Members.Take(4).Select(m => m.Id).ToList(); };
            GameFlow.BattleEnded += o =>
            {
                if (o != BattleOutcome.Win || s_front == null) { s_front = null; return; }
                var p = PartyStore.Current;
                bool clean = s_front.All(id => { var m = p.Member(id); return m != null && m.Hp > 0; });
                OnWin(s_front, LastKillFams(), clean);
                s_front = null;
            };
        }
        /// <summary>倒した 敵の 種族ごとの 数(Battle に PartyStore.LastKillFams が あれば)。</summary>
        static IDictionary<string, int> LastKillFams()
        {
            var pi = typeof(PartyStore).GetProperty("LastKillFams");
            if (pi != null) return pi.GetValue(null) as IDictionary<string, int>;
            return typeof(PartyStore).GetField("LastKillFams")?.GetValue(null) as IDictionary<string, int>;
        }

        // ---------------- 話す(nakama.js:1153 N.bondTalk)----------------
        static IEnumerator SayAll(JToken t)
        {
            t = Val(t); if (t == null || t.Type == JTokenType.Null) yield break;
            if (t is JArray a) { foreach (var x in a) yield return SayAll(x); yield break; }
            var s = StoryState.NkRename((string)t); if (string.IsNullOrEmpty(s)) yield break;
            if (s.StartsWith("♪")) { var nt = StoryText.Final(s); if (!string.IsNullOrEmpty(nt)) yield return StoryRunner.Stage.Narrate(nt); }
            else yield return StoryRunner.Stage.Say(new[] { s });
        }
        static IEnumerator Say(string t) { var p = StoryText.Pages(t); if (p.Length > 0) yield return StoryRunner.Stage.Say(p); }

        public static IEnumerator Talk(string id)
        {
            if (!S.HasFlag("s2_tipB")) { S.SetFlag("s2_tipB", true); yield return Say("(〈きずな〉は、魔物の 仲間との 絆。\n 望みを かなえると 深まり、強く なる。\n 人の 仲間とは、〈交流〉で 話せる)"); }
            var ex = Extra(); var s = Bs(ex, id); var st = StageOf(s, id); var name = Nm(id);
            if (st == null) { yield return Say((string)Root["talk"]?[id]); yield break; }
            // いま その 町に いれば 訪れた ことに する(TK curTown:迷宮で なければ)
            int here = S.mapId != null && !S.mapId.StartsWith("D") ? TownOf(S.mapId) : -1;
            if (here >= 0 && (string)st["need"]["type"] == "visit") { OnTown(here, new[] { id }); ex = Extra(); s = Bs(ex, id); }
            var nd = NeedOf(s, id);
            if (!nd.met) { yield return Say((string)Val(st["wish"]) + $"\f({name}の {(nd.gate ? "ようす" : "望み")}:{nd.txt}{(nd.prog != "" ? " … " + nd.prog : "")})"); yield break; }
            var n = (JObject)st["need"]; var ty = (string)n["type"]; int nn = (int?)n["n"] ?? 0; var r = new int[1];
            var p = PartyStore.Current;
            if (ty == "gift")
            {
                yield return SayAll(st["wish"]);
                var it = (string)n["item"];
                yield return StoryRunner.Stage.Ask(StoryState.NkRename($"{PartyStore.Data.ItemName(it)}を {nn}つ {name}に わたしますか?"), new[] { "わたす", "やめておく" }, -1, r);
                if (r[0] != 0) yield break;
                PartyStore.AddItem(it, -nn); StoryAudio.Se("ok");
            }
            else if (ty == "gold")
            {
                yield return SayAll(st["wish"]);
                yield return StoryRunner.Stage.Ask($"{nn}ゴールドを {name}に わたしますか?(所持金 {p.Gold}G)", new[] { "わたす", "やめておく" }, -1, r);
                if (r[0] != 0) yield break;
                p.Gold = Math.Max(0, p.Gold - nn); PartyStore.Commit(); StoryAudio.Se("ok");
            }
            if (st["pre"] != null) yield return SayAll(st["pre"]);
            if (st["q"] != null)
            {
                var ch = (JArray)st["ch"];
                yield return StoryRunner.Stage.Ask(StoryState.NkRename((string)st["q"]), ch.Select(c => StoryState.NkRename((string)c["t"])).ToArray(), -1, r);
                if (r[0] < 0) yield break;
                yield return SayAll(st["reply"][r[0]]);
                if ((bool?)ch[r[0]]["ok"] != true) yield break;
            }
            yield return SayAll(st["done"]);
            // シエルと ルクスが そろい、どちらの 話も 終わった とき 一度だけ(TK story2 89_side3 HIDE)
            if (st["done"] is JObject dh && dh["hide"] is JObject hd && !S.HasFlag("s2_hide") && Has((string)hd["has"]) && Lv((string)hd["has"]) >= (int)hd["bl"])
            { S.SetFlag("s2_hide", true); yield return SayAll(hd["page"]); }
            // 絆が 深まる
            ex = Extra(); s = Bs(ex, id);
            var rw = st["rew"] as JObject ?? new JObject();
            int lv = (int)s["lv"] + 1; s["lv"] = lv;
            var c0 = (JObject)s["c"]; s["b"] = new JObject { ["wins"] = c0["wins"], ["clean"] = c0["clean"], ["fam"] = c0["fam"].DeepClone() };
            s.Remove("met");
            SaveExtra(ex);
            StoryAudio.Se("lvl");
            p = PartyStore.Current;
            var mon = p.Members.FirstOrDefault(m => m.Id == id); var hero = p.Member("hero");
            if (rw["mon"] is JObject rm && mon != null) foreach (var q in rm.Properties()) AddStat(mon, q.Name, (int)q.Value);
            if (rw["hero"] is JObject rh && hero != null) foreach (var q in rh.Properties()) AddStat(hero, q.Name, (int)q.Value);
            var lines = new List<string> { $"{name}との 絆が 深まった! {Hearts(lv)}(絆Lv{lv})" };
            if (rw["mon"] is JObject a1) lines.Add($"{name}の {StatTxt(a1)}");
            if (rw["hero"] is JObject a2) lines.Add($"{{H}}の {StatTxt(a2)}");
            var sk = (string)rw["sk"]; var hsk = (string)rw["hsk"];
            if (SkillName(sk) != null) lines.Add($"{name}は {(IsSpell(sk) ? "じゅもん" : "とくぎ")}「{SkillName(sk)}」を おぼえた!");
            if (SkillName(hsk) != null) lines.Add($"{{H}}は {(IsSpell(hsk) ? "じゅもん" : "とくぎ")}「{SkillName(hsk)}」を おぼえた!");
            Refresh(p, mon); Refresh(p, hero); PartyStore.Commit();
            yield return Say(string.Join("\n", lines));
            var eq = (string)rw["eq"];
            if (eq != null)
            {
                PartyStore.AddEquip(eq, 1); StoryAudio.Me("Fanfare1");
                yield return Say($"{{H}}は {name}から 〈{PartyStore.Data.ItemName(eq)}〉を 受け取った!\n(装備で 身に つけられる)");
            }
            if (lv >= Max) yield return Say($"({name}との 絆が いちばん 深く なった)");
            StoryRunner.Stage.Save();
        }

        /// <summary>nakama.js:329 addStat:種(seed)に 足す。hp/mp は 今の 値にも 足す。</summary>
        static void AddStat(PartyMember m, string k, int v)
        {
            m.Seed.TryGetValue(k, out var x); m.Seed[k] = x + v;
            if (k == "hp") m.Hp += v;
            if (k == "mp") m.Mp += v;
        }
        static void Refresh(BattleParty p, PartyMember m)
        {
            if (m == null) return;
            m.Hp = Math.Min(Math.Max(0, m.Hp), p.Mhp(m)); m.Mp = Math.Min(Math.Max(0, m.Mp), p.Mmp(m));
        }

        // ---------------- メニュー(UI の MenuBridge)----------------
        public static bool MenuOn() => S != null && !S.HasFlag("kid") && S.HasFlag("prologue") && PartyStore.Current.Members.Any(m => StoryMenus.IsMon(m.Id));

        public static List<BondRow> Rows()
        {
            var o = new List<BondRow>();
            foreach (var m in PartyStore.Current.Members.Where(m => StoryMenus.IsMon(m.Id)))
            {
                var nd = NeedOf(m.Id);
                o.Add(new BondRow
                {
                    id = m.Id, name = Nm(m.Id), sub = $"{(string)StoryData.Root["nkRace"]?[m.Id]}・Lv{m.Lv}",
                    lv = Lv(m.Id), max = Max, star = nd.met && !nd.done,
                    lines = Info(m.Id).Select(StoryState.NkRename).ToList(),
                    foot = "決定で 話す。望みを かなえると、絆が 深まる。",
                });
            }
            return o;
        }
    }
}
