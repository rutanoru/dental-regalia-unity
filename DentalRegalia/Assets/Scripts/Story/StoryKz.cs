// 交流(人の 仲間 6人+仲間でない 人 5人、各 10段)。TK nakama.js:1197-1445(仕組み)と 1447〜(KZ.def の 中身)。
// 中身は Assets/Resources/Story/kz.json(TK 実行後の KZ.CH)。記録は PartyStore.Current.Kz(TK S.kz と 同じ 形。
// 戦闘の 数え w/kill/rk と 技 sk は Battle が 使う)。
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
    public static class StoryKz
    {
        static JObject s_root;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_root = null; }
        public static JObject Root
        {
            get
            {
                if (s_root == null) { var ta = Resources.Load<TextAsset>("Story/kz"); s_root = ta != null ? JObject.Parse(ta.text) : new JObject(); }
                return s_root;
            }
        }
        static SaveData S => GameFlow.State;
        static JObject Ch(string id) => Root["ch"]?[id] as JObject;
        public static IEnumerable<string> Order => (Root["order"] as JArray ?? new JArray()).Select(x => (string)x);
        static bool Has(string id) => PartyStore.Current.Members.Any(m => m.Id == id);
        static string Arr(string k, int i) => (string)(Root[k] as JArray)?[i];
        static string Name(string id) => (string)Ch(id)?["name"] ?? id;

        // ---------------- 記録(S.kz)----------------
        static readonly string[] Keys = { "lv", "acc", "base", "vis", "sk", "w", "kill", "rk", "f" };
        /// <summary>nakama.js:1218 D():足りない 箱を 作る(親の ある JToken は 代入で 複製に なるので、無い ときだけ 入れる)。</summary>
        static JObject D()
        {
            var p = PartyStore.Current; if (p.Kz == null) p.Kz = new JObject();
            foreach (var k in Keys) if (!(p.Kz[k] is JObject)) p.Kz[k] = new JObject();
            return p.Kz;
        }
        static int I(JToken t) => t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) ? (int)t : 0;
        public static int Lv(string id) => I(D()["lv"][id]);
        public static JToken KzFlag(string k) => D()["f"][k];
        public static void SetKzFlag(string k, JToken v) { D()["f"][k] = v; }
        static bool Truthy(JToken t) => t != null && t.Type != JTokenType.Null && !(t.Type == JTokenType.Boolean && !(bool)t) && !(t.Type == JTokenType.Integer && (int)t == 0) && !(t.Type == JTokenType.String && (string)t == "");

        static int Cnt(JObject need, string id)
        {
            var d = D(); var t = (string)need["t"];
            if (t == "wins") return I(d["w"][id]);
            if (t == "kill") return I(d["kill"][(string)need["fam"]]);
            if (t == "rk") return I(d["rk"][((int)need["r"]).ToString()]);
            return 0;
        }
        static JObject StOf(string id) { var c = Ch(id); if (c == null) return null; int L = Lv(id); var st = (JArray)c["st"]; return L < st.Count ? (JObject)st[L] : null; }

        // ---------------- 条件と 文 ----------------
        /// <summary>TK の 関数を 直した 条件 {c:has|fl|flag|step}。</summary>
        static bool Cond(JToken t)
        {
            if (t is JObject o && o["c"] != null)
            {
                switch ((string)o["c"])
                {
                    case "has": return Has((string)o["id"]);
                    case "fl": return S.HasFlag((string)o["k"]) || Truthy(KzFlag((string)o["k"]));
                    case "flag": return S.HasFlag((string)o["k"]);
                    case "step": return S.step >= (int)o["n"];
                    case "x": return StoryText.Cond(o["x"]);
                }
            }
            return Truthy(Val(t));
        }
        /// <summary>評価済みの 文を 今の 状態で 選ぶ。</summary>
        static JToken Val(JToken t)
        {
            if (t is JObject o)
            {
                if (o["has"] != null) return Has((string)o["has"]) ? o["yes"] : o["no"];
                if (o["cases"] is JArray cs) { foreach (var c in cs) if (StoryText.Cond(c[0])) return c[1]; return null; }
                if (o["kzflag"] != null) { var v = (JArray)o["v"]; int i = I(KzFlag((string)o["kzflag"])); return v[Mathf.Clamp(i, 0, v.Count - 1)]; }
                if (o["bondLv"] != null) return StoryBond.Lv((string)o["bondLv"]) >= (int)o["min"] ? o["yes"] : o["no"];
                if (o["v"] != null) return o["v"];
            }
            return t;
        }

        static bool GateOk(JToken g)
        {
            if (!(g is JObject o)) return true;
            if (o["q"] != null && S.step < (int)o["q"]) return false;
            if (o["b"] != null && !S.HasFlag("boss" + (int)o["b"])) return false;
            if (o["f"] != null && !S.HasFlag((string)o["f"]) && !Truthy(KzFlag((string)o["f"]))) return false;
            if (o["with"] is JArray w && !w.All(x => Has((string)x))) return false;
            return true;
        }
        static string GateTxt(JToken g)
        {
            if (!(g is JObject o)) return "";
            if (o["q"] != null && S.step < (int)o["q"]) return "物語を すすめる";
            if (o["b"] != null && !S.HasFlag("boss" + (int)o["b"])) return $"物語を すすめる({Arr("dun", (int)o["b"])}の 主を 倒す)";
            if (o["f"] != null && !S.HasFlag((string)o["f"]) && !Truthy(KzFlag((string)o["f"]))) return (string)o["ft"] ?? "物語を すすめる";
            if (o["with"] is JArray w)
            {
                var miss = w.Select(x => (string)x).Where(x => !Has(x)).ToList();
                if (miss.Count > 0) return string.Join("・", miss.Select(x => Ch(x) != null ? Name(x) : StoryMenus.IsMon(x) ? StoryMenus.MonName(x) : x)) + "が いっしょの ときに";
            }
            return "";
        }
        static string NeedTxt(JToken n)
        {
            if (!(n is JObject o)) return "";
            int nn = I(o["n"]);
            switch ((string)o["t"])
            {
                case "wins": return $"いっしょに 戦って {nn}回 勝つ";
                case "kill": return $"{(string)Root["famName"]?[(string)o["fam"]] ?? (string)o["fam"]}の 魔物を {nn}体 倒す";
                case "rk": return $"{Arr("reg", (int)o["r"])}の 魔物を {nn}体 倒す";
                case "item": return $"{PartyStore.Data.ItemName((string)o["id"])}を {nn}つ 届ける";
                case "gold": return $"{nn}ゴールドを 用意する";
                case "visit": return $"{Arr("town", (int)o["town"])}へ 行く";
            }
            return "";
        }
        static (bool ok, string p) NeedProg(string id, JToken n)
        {
            var d = D();
            if (!(n is JObject o)) return (true, "");
            var t = (string)o["t"]; int nn = I(o["n"]);
            if (t == "wins" || t == "kill" || t == "rk") { int k = Cnt(o, id) - I(d["base"][id]); return (k >= nn, $"{Math.Max(0, Math.Min(k, nn))}/{nn}"); }
            if (t == "item") { PartyStore.Current.Items.TryGetValue((string)o["id"], out var k); return (k >= nn, $"持ち物 {k}/{nn}"); }
            if (t == "gold") { long k = PartyStore.Current.Gold; return (k >= nn, $"所持金 {k}G"); }
            if (t == "visit") { bool ok = d["vis"][id] != null && I(d["vis"][id]) == Lv(id); return (ok, ok ? "済" : ""); }
            return (true, "");
        }

        public sealed class Status { public string state, txt, prog = ""; }
        /// <summary>nakama.js:1266 KZ.status</summary>
        public static Status StatusOf(string id)
        {
            var c = Ch(id); var st = StOf(id); if (c == null) return null;
            if (st == null) return new Status { state = "done", txt = "いちばん 深く 心が 通じあっている。" };
            if (!GateOk(st["g"])) return new Status { state = "gate", txt = GateTxt(st["g"]) };
            bool npc = (bool?)c["npc"] == true;
            if ((bool?)c["party"] == true && !Has(id)) return new Status { state = "away", txt = "いまは 仲間に いない" };
            if (npc && st["need"] != null && (D()["acc"][id] == null || I(D()["acc"][id]) != Lv(id))) return new Status { state = "offer", txt = $"{(string)c["where"]}で 頼みごとを 聞く" };
            var np = NeedProg(id, st["need"]);
            if (!np.ok) return new Status { state = "need", txt = (npc ? "依頼:" : "") + NeedTxt(st["need"]), prog = np.p };
            return new Status { state = "ready", txt = npc ? $"{(string)c["where"]}へ 会いに 行こう" : "話せる" };
        }

        // ---------------- 台本(nakama.js:1287 run)----------------
        static IEnumerator Say(string t) { var p = StoryText.Pages(t); if (p.Length > 0) yield return StoryRunner.Stage.Say(p); }
        static IEnumerator Narr(string t) { t = StoryText.Final(t); if (!string.IsNullOrEmpty(t)) yield return StoryRunner.Stage.Narrate(t); }

        /// <summary>結果は ok[0](false で 打ち切り)。</summary>
        static IEnumerator Run(JToken seq0, bool[] ok)
        {
            ok[0] = true;
            if (!(seq0 is JArray seq)) yield break;
            for (int i = 0; i < seq.Count; i++)
            {
                var x = Val(seq[i]);
                if (x == null || x.Type == JTokenType.Null || (x.Type == JTokenType.Boolean && !(bool)x)) continue;
                if (x.Type == JTokenType.String)
                {
                    var s = (string)x;
                    // TK の 書きもれ:列の 頭に 置いた 'n'(語りの しるし)が そのまま「n」と 表示される。次の 文を 語りに する
                    if (s == "n" && i + 1 < seq.Count && Val(seq[i + 1])?.Type == JTokenType.String) { yield return Narr((string)Val(seq[++i])); continue; }
                    yield return Say(s); continue;
                }
                if (!(x is JArray a) || a.Count == 0) continue;
                if (a[0] is JArray) { var r0 = new bool[1]; yield return Run(a, r0); if (!r0[0]) { ok[0] = false; yield break; } continue; }
                var k = (string)a[0];
                switch (k)
                {
                    case "n": yield return Narr((string)Val(a[1])); break;
                    case "pic": case "unpic": break;   // TK にも 絵が 無い(黒幕は 出さない)
                    case "se": StoryAudio.Se((string)a[1]); break;
                    case "me": StoryAudio.Me((string)a[1]); break;
                    case "flag": SetKzFlag((string)a[1], a.Count > 2 ? a[2] : 1); break;
                    case "if":
                        {
                            var r1 = new bool[1]; yield return Run(Cond(a[1]) ? (a.Count > 2 ? a[2] : null) : (a.Count > 3 ? a[3] : null), r1);
                            if (!r1[0]) { ok[0] = false; yield break; }
                            break;
                        }
                    case "ask":
                        {
                            var opts = ((JArray)a[2]).Select(t => StoryText.Final((string)Val(t))).ToArray();
                            var r = new int[1];
                            yield return StoryRunner.Stage.Ask(StoryText.Final((string)Val(a[1])), opts, -1, r);
                            int pick = r[0] < 0 ? 0 : r[0];
                            var rep = a.Count > 3 && a[3] is JArray reps && pick < reps.Count ? reps[pick] : null;
                            if (rep != null && rep.Type != JTokenType.Null)
                            {
                                var r2 = new bool[1]; yield return Run(rep is JArray ? rep : new JArray(rep), r2);
                                if (!r2[0]) { ok[0] = false; yield break; }
                            }
                            if (a.Count > 4 && a[4] is JArray oks && pick < oks.Count && oks[pick].Type == JTokenType.Boolean && !(bool)oks[pick]) { ok[0] = false; yield break; }
                            if (a.Count > 5 && a[5].Type == JTokenType.String) SetKzFlag((string)a[5], pick);
                            break;
                        }
                }
            }
        }

        // ---------------- 段が 上がる(nakama.js:1316 levelUp)----------------
        static string StatTxt(JObject o) => string.Join("・", o.Properties().Select(p => $"{(string)Root["statName"]?[p.Name] ?? p.Name}+{p.Value}"));
        public static string Hearts(int L) => new string('♥', L) + new string('♡', 10 - L);
        static IEnumerator LevelUp(string id)
        {
            var st = StOf(id); var d = D(); var rw = st["rew"] as JObject ?? new JObject(); var name = Name(id);
            d["lv"][id] = Lv(id) + 1; ((JObject)d["acc"]).Remove(id); ((JObject)d["vis"]).Remove(id);
            var nx = StOf(id); d["base"][id] = nx != null && nx["need"] is JObject nn ? Cnt(nn, id) : 0;
            StoryAudio.Se("lvl");
            var L = new List<string> { $"{name}との 交流が 深まった! {Hearts(Lv(id))}({Lv(id)}/10)" };
            var p = PartyStore.Current; var mem = p.Member(id); var hero = p.Member("hero");
            if (rw["mem"] is JObject rm && mem != null) { foreach (var q in rm.Properties()) AddSeed(mem, q.Name, (int)q.Value); L.Add($"{name}の {StatTxt(rm)}"); }
            if (rw["hero"] is JObject rh) { foreach (var q in rh.Properties()) AddSeed(hero, q.Name, (int)q.Value); L.Add($"{{H}}の {StatTxt(rh)}"); }
            var sk = (string)rw["sk"];
            if (sk != null && mem != null)
            {
                if (!(d["sk"][id] is JArray arr)) { arr = new JArray(); d["sk"][id] = arr; }
                if (!arr.Any(x => (string)x == sk)) arr.Add(sk);
                var nm = (string)Root["skills"]?[sk]?["name"];
                if (nm != null) L.Add($"{name}は {((bool?)Root["skills"]?[sk]?["spell"] == true ? "じゅもん" : "とくぎ")}「{nm}」を おぼえた!");
            }
            Refresh(p, mem); Refresh(p, hero); PartyStore.Commit();
            yield return Say(string.Join("\n", L));
            var got = new List<string>();
            if (rw["item"] is JArray it) { int n = it.Count > 1 ? (int)it[1] : 1; PartyStore.AddItem((string)it[0], n); got.Add($"〈{PartyStore.Data.ItemName((string)it[0])}〉{(n > 1 ? "×" + n : "")}"); }
            if (rw["eq"] != null && PartyStore.Data.Equips.ContainsKey((string)rw["eq"])) { PartyStore.AddEquip((string)rw["eq"], 1); got.Add($"〈{PartyStore.Data.ItemName((string)rw["eq"])}〉"); }
            if (rw["gold"] != null) { PartyStore.AddGold((long)rw["gold"]); got.Add($"{(long)rw["gold"]}ゴールド"); }
            if (got.Count > 0) { StoryAudio.Me("Fanfare1"); yield return Say($"{{H}}は {name}から {string.Join("と ", got)}を 受け取った!"); }
            if (Lv(id) >= 10) yield return Say($"({name}との 交流が いちばん 深く なった)");
            StoryRunner.Stage.Save();
        }
        static void AddSeed(PartyMember m, string k, int v)
        {
            if (m == null) return;
            m.Seed.TryGetValue(k, out var x); m.Seed[k] = x + v;
            if (k == "hp") m.Hp += v;
            if (k == "mp") m.Mp += v;
        }
        static void Refresh(BattleParty p, PartyMember m)
        {
            if (m == null) return;
            m.Hp = Math.Min(Math.Max(0, m.Hp), p.Mhp(m)); m.Mp = Math.Min(Math.Max(0, m.Mp), p.Mmp(m));
        }

        // ---------------- 話す(nakama.js:1342 KZ.talk)----------------
        public static IEnumerator Talk(string id, bool inPerson)
        {
            var c = Ch(id); var st = StOf(id); if (c == null) yield break;
            var s = StatusOf(id); var name = Name(id); bool npc = (bool?)c["npc"] == true; var ok = new bool[1];
            if (s.state == "done") { if (c["idle"] != null) yield return Run(new JArray(Val(c["idle"])), ok); else yield return Say($"{name}「……」"); yield break; }
            if (s.state == "gate") { if (inPerson) yield break; yield return Say($"({name}との 次の 話は、まだ 先の ようだ。\n{s.txt})"); yield break; }
            if (npc && !inPerson)
            {
                yield return Say(s.state == "offer" ? $"({name}は {(string)c["where"]}に いる。会いに 行って 話を 聞こう)"
                    : s.state == "need" ? $"({name}の 依頼:{System.Text.RegularExpressions.Regex.Replace(s.txt, "^依頼:", "")}{(s.prog != "" ? " … " + s.prog : "")})"
                    : $"({name}は {(string)c["where"]}に いる。会いに 行こう)");
                yield break;
            }
            if (s.state == "away") { yield return Say($"({name}は いま、仲間に いない)"); yield break; }
            var need = st["need"] as JObject; var r = new int[1];
            if (s.state == "offer")
            {
                yield return Run(st["req"] ?? new JArray(), ok);
                if (!ok[0]) yield break;
                yield return StoryRunner.Stage.Ask($"{name}の 頼みを 引き受けますか?", new[] { "引き受ける", "あとで" }, -1, r);
                if (r[0] != 0) { yield return Say((string)st["no"] ?? $"{name}「……そう。気が 向いたら、また 声を かけて。」"); yield break; }
                D()["acc"][id] = Lv(id); D()["base"][id] = need != null ? Cnt(need, id) : 0;
                StoryAudio.Se("ok");
                yield return Say($"(依頼:{NeedTxt(need)}。メニューの「交流」で 進みぐあいを 見られる)");
                StoryRunner.Stage.Save();
                if (!NeedProg(id, need).ok) yield break;
            }
            if (s.state == "need")
            {
                if (st["wait"] != null) yield return Run(new JArray(Val(st["wait"])), ok); else yield return Say($"{name}「{NeedTxt(need)}――頼んだよ。」");
                if (!npc) yield return Say($"({NeedTxt(need)}{(s.prog != "" ? " … " + s.prog : "")})");
                yield break;
            }
            // ここから 本番
            if (need != null && (string)need["t"] == "item")
            {
                var it = (string)need["id"]; int n = I(need["n"]);
                yield return StoryRunner.Stage.Ask($"{PartyStore.Data.ItemName(it)}を {n}つ {name}に わたしますか?", new[] { "わたす", "やめておく" }, -1, r);
                if (r[0] != 0) yield break;
                PartyStore.AddItem(it, -n);
            }
            if (need != null && (string)need["t"] == "gold")
            {
                int n = I(need["n"]); var p = PartyStore.Current;
                yield return StoryRunner.Stage.Ask($"{n}ゴールドを {name}に わたしますか?(所持金 {p.Gold}G)", new[] { "わたす", "やめておく" }, -1, r);
                if (r[0] != 0) yield break;
                p.Gold -= n; PartyStore.Commit(); StoryAudio.Se("buy");
            }
            if (st["title"] != null) { StoryAudio.Se("chapter"); yield return Say($"―― {name}との 交流 {Lv(id) + 1}「{(string)st["title"]}」 ――"); }
            yield return Run(st["sc"] ?? new JArray(), ok);
            if (!ok[0]) yield break;
            yield return LevelUp(id);
        }

        // ---------------- 町に 入った(nakama.js:1380 setMap の 包み)----------------
        public static void OnMapEnter(string mapId)
        {
            if (S == null || S.HasFlag("kid")) return;
            int t = StoryBond.TownOf(mapId); if (t < 0) return;
            var d = D();
            foreach (var cid in Order)
            {
                var c = Ch(cid); var st = StOf(cid); var n = st?["need"] as JObject;
                if (n == null || (string)n["t"] != "visit" || (int)n["town"] != t || !GateOk(st["g"])) continue;
                bool npc = (bool?)c["npc"] == true;
                if (npc ? (d["acc"][cid] != null && I(d["acc"][cid]) == Lv(cid)) : Has(cid)) d["vis"][cid] = Lv(cid);
            }
        }

        // ---------------- 仲間でない 人に 町で 話しかけた(nakama.js:1391)----------------
        /// <summary>出来事(spr.type person・spr.kind)が 交流の 人なら その id。</summary>
        public static string NpcOf(JObject e, string mapId)
        {
            var spr = e["spr"] as JObject; if (spr == null || (string)spr["type"] != "person" || e["npc"] == null || !(bool)e["npc"]) return null;
            if (mapId == null || !(mapId.StartsWith("T") || mapId.StartsWith("I"))) return null;
            int r = StoryBond.TownOf(mapId); var kind = (string)spr["kind"];
            foreach (var cid in Order)
            {
                var c = Ch(cid);
                if ((bool?)c["npc"] != true || (string)c["kind"] != kind) continue;
                if (c["town"] != null && c["town"].Type != JTokenType.Null && (int)c["town"] != r) continue;
                return cid;
            }
            return null;
        }
        static bool Seen(JObject c) => c["seen"] == null || Cond(c["seen"]);
        public static bool SeenPublic(string id) { var c = Ch(id); return c != null && Seen(c); }
        /// <summary>その 人を 交流で 扱うか(ready / offer / need)。</summary>
        public static bool WantsTalk(string cid, out bool showLinesFirst)
        {
            showLinesFirst = false;
            if (S == null || S.HasFlag("kid")) return false;
            var c = Ch(cid); if (c == null || !Seen(c)) return false;
            var st = StatusOf(cid);
            if (st == null || (st.state != "ready" && st.state != "offer" && st.state != "need")) return false;
            showLinesFirst = st.state == "need";
            return true;
        }
        /// <summary>頭の 上の ♥(ready / offer)。</summary>
        public static bool Mark(string cid)
        {
            if (S == null || S.HasFlag("kid")) return false;
            var c = Ch(cid); if (c == null || !Seen(c)) return false;
            var st = StatusOf(cid); return st != null && (st.state == "ready" || st.state == "offer");
        }

        // ---------------- メニュー「交流」----------------
        public static List<string> List()
        {
            var o = new List<string>(); var p = PartyStore.Current;
            foreach (var id in Order)
            {
                var c = Ch(id);
                if ((bool?)c["party"] == true ? p.Member(id) != null : Seen(c)) o.Add(id);
            }
            return o;
        }
        public static bool MenuOn() => S != null && !S.HasFlag("kid") && S.HasFlag("prologue") && List().Count > 0;
        public static List<BondRow> Rows()
        {
            var o = new List<BondRow>();
            foreach (var id in List())
            {
                var c = Ch(id); var s = StatusOf(id); var st = StOf(id); bool npc = (bool?)c["npc"] == true;
                var head = s.state == "ready" ? "★" + s.txt : s.state == "done" ? s.txt : s.state == "gate" ? "待つ:" + s.txt : s.state == "away" ? s.txt : s.state == "offer" ? "★" + s.txt : s.txt + (s.prog != "" ? $"({s.prog})" : "");
                var lines = new List<string> { $"交流 {Hearts(Lv(id))}({Lv(id)}/10)", StoryState.NkRename(head) };
                if (st != null && st["title"] != null && s.state != "gate") lines.Add($"次の 話:「{(string)st["title"]}」");
                o.Add(new BondRow
                {
                    id = id, name = Name(id), sub = (string)c["title"] ?? "", lv = Lv(id), max = 10,
                    star = s.state == "ready" || s.state == "offer", lines = lines,
                    foot = npc ? "仲間でない 人とは、その 人の いる 場所で 話す。頼みごとを 果たすと 話が 進む。" : "決定で 話す。物語が 進むと、新しい 話が 生まれる。",
                });
            }
            return o;
        }
        public static IEnumerator MenuTalk(string id)
        {
            // はじめて 開いた ときに ひとこと(98b_stage2.js)
            if (!S.HasFlag("s2_tipK")) { S.SetFlag("s2_tipK", true); yield return Say("(〈交流〉は、人との 絆。旅が 進むと\n 新しい 話が 生まれ、話すと 深まる。\n 魔物の 仲間の ぶんは、〈きずな〉に ある)"); }
            yield return Talk(id, false);
        }
    }
}
