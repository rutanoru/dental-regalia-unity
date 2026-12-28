// 依頼(QX 24件)と 町を 歩く 人。TK nakama.js:4316-4700。
// 中身は Assets/Resources/Story/qx.json(TK 実行後)。記録は GameFlow.State.extraJson の "qx"(TK S.flags.qx と 同じ 形:{ id: {s,c,t,d,v,at} })。
// 人の 置き場所は ExtraPeople(map) で World に 渡す(World は マップを 読んだ 後に 置き、触れたら いつもの TryHandle に 来る)。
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
    public static class StoryQuest
    {
        static JObject s_root;
        static bool s_wired;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_root = null; s_wired = false; ToastHook = null; }
        public static JObject Root
        {
            get
            {
                if (s_root == null) { var ta = Resources.Load<TextAsset>("Story/qx"); s_root = ta != null ? JObject.Parse(ta.text) : new JObject(); }
                return s_root;
            }
        }
        static SaveData S => GameFlow.State;
        public static IEnumerable<JObject> Quests => (Root["quests"] as JArray ?? new JArray()).OfType<JObject>();
        public static JObject Q(string id) => Quests.FirstOrDefault(q => (string)q["id"] == id);
        static bool Kid() => S == null || S.HasFlag("kid");
        static string ItemNm(string id) => PartyStore.Data.ItemName(id);
        static string Town(int r) => (string)Root["regions"]?[r]?["town"] ?? "";

        // ---------------- 記録 ----------------
        static JObject Extra() { try { return string.IsNullOrEmpty(S.extraJson) ? new JObject() : JObject.Parse(S.extraJson); } catch (Exception) { return new JObject(); } }
        static void SaveExtra(JObject j) => S.extraJson = j.ToString(Newtonsoft.Json.Formatting.None);
        static JObject Qs(JObject ex) { if (!(ex["qx"] is JObject o)) { o = new JObject(); ex["qx"] = o; } return o; }
        static JObject St(string id) => Qs(Extra())[id] as JObject;
        /// <summary>済んだか。ch=0 は 答えを 問わない、-1 は 何か 選んだ、1・2 は その 答え。</summary>
        public static bool Done(string id, int ch)
        {
            var s = S == null ? null : St(id); if (s == null || I(s["s"]) < 2) return false;
            return ch == 0 || (ch < 0 ? I(s["ch"]) != 0 : I(s["ch"]) == ch);
        }
        static void Edit(string id, Action<JObject> f) { var ex = Extra(); var qs = Qs(ex); if (!(qs[id] is JObject o)) { o = new JObject(); qs[id] = o; } f(o); SaveExtra(ex); }
        static int I(JToken t) => t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) ? (int)t : 0;

        // ---------------- 状態(nakama.js:4380)----------------
        public static bool Avail(JObject q)
        {
            if (Kid() || !S.HasFlag("prologue")) return false;
            if (S.step < I(q["minStep"])) return false;
            var pre = (string)q["prereq"];
            if (pre != null && !(St(pre) is JObject ps && I(ps["s"]) >= 2)) return false;
            return true;
        }
        public static string Status(JObject q)
        {
            var s = St((string)q["id"]);
            if (s == null) return Avail(q) ? "offer" : "locked";
            if (I(s["s"]) >= 2) return "done";
            return Ready(q) ? "ready" : "active";
        }
        public static bool Ready(JObject q)
        {
            var s = St((string)q["id"]); if (s == null) return false; var t = q["target"];
            switch ((string)q["type"])
            {
                case "kill": return I(s["c"]) >= I(t["n"]);
                case "item": PartyStore.Current.Items.TryGetValue((string)t["item"], out var k); return k >= I(t["n"]);
                case "deliver": return I(s["d"]) != 0;
                case "visit": return I(s["v"]) != 0;
            }
            return false;
        }
        static string PlaceName(JToken t) { var R = Root["regions"]?[I(t["pr"])]; return (string)t["place"] == "dungeon" ? (string)R?["dungeon"] : (string)R?["name"]; }
        public static string Prog(JObject q)
        {
            var s = St((string)q["id"]) ?? new JObject(); var t = q["target"]; var g = (string)q["giver"]["name"];
            switch ((string)q["type"])
            {
                case "kill": return $"{(string)t["mon"]}を 倒した数 {Math.Min(I(s["c"]), I(t["n"]))} / {I(t["n"])}";
                case "item": { PartyStore.Current.Items.TryGetValue((string)t["item"], out var k); return $"{ItemNm((string)t["item"])} 持ち物 {Math.Min(k, I(t["n"]))} / {I(t["n"])}"; }
                case "deliver": return I(s["d"]) != 0 ? $"{(string)t["toName"]}に 届けた → {g}に 知らせる" : $"〈{(string)t["thing"]}〉を {(string)t["toName"]}に 届ける";
                case "visit": return I(s["v"]) != 0 ? $"見てきた → {g}に 知らせる" : $"{PlaceName(t)}へ 行く";
                case "quiz": return $"{g}の 問いに 正しく 答える";
            }
            return "";
        }
        public static string RewardText(JObject q)
        {
            var r = q["reward"] as JObject ?? new JObject(); var a = new List<string>(); var D = PartyStore.Data;
            if (I(r["g"]) > 0) a.Add($"{I(r["g"])}G");
            foreach (var it in (r["items"] as JArray ?? new JArray()).OfType<JArray>()) if (D.Items.ContainsKey((string)it[0])) a.Add($"{D.ItemName((string)it[0])}{((int)it[1] > 1 ? " ×" + (int)it[1] : "")}");
            var eq = (string)r["equip"]; if (eq != null && D.Equips.ContainsKey(eq)) a.Add(D.ItemName(eq));
            return a.Count > 0 ? string.Join("・", a) : "なし";
        }

        public static Action<string> ToastHook;   // 試験用
        static void Toast(string t)
        {
            ToastHook?.Invoke(t);
            if (!Application.isPlaying) return;
            try { UIKit.Toast(UIData.Fmt(t)); } catch (Exception) { }
        }

        // ---------------- 話す(nakama.js:4420-4460)----------------
        static IEnumerator Say(string t) { var p = StoryText.Pages(t); if (p.Length > 0) yield return StoryRunner.Stage.Say(p); }
        static IEnumerator GiveReward(JObject q)
        {
            var r = q["reward"] as JObject ?? new JObject(); var D = PartyStore.Data;
            if (I(r["g"]) > 0) PartyStore.AddGold(I(r["g"]));
            foreach (var it in (r["items"] as JArray ?? new JArray()).OfType<JArray>()) if (D.Items.ContainsKey((string)it[0])) PartyStore.AddItem((string)it[0], (int)it[1]);
            var eq = (string)r["equip"]; if (eq != null && D.Equips.ContainsKey(eq)) PartyStore.AddEquip(eq, 1);
            StoryAudio.Se("chest");
            yield return Say($"{{H}}は {RewardText(q)}を 受け取った!");
        }
        static void Accept(JObject q) { Edit((string)q["id"], o => { o["s"] = 1; o["c"] = 0; o["t"] = S.step; }); Toast($"依頼「{(string)q["title"]}」を 引き受けた"); }
        static IEnumerator Finish(JObject q)
        {
            Edit((string)q["id"], o => { o["s"] = 2; o["at"] = S.step; });
            yield return GiveReward(q);
            Toast($"依頼「{(string)q["title"]}」達成!");
            StoryRunner.Stage.Save();
        }
        public static IEnumerator TalkGiver(JObject q)
        {
            var st = Status(q); var r = new int[1]; var g = (string)q["giver"]["name"];
            if (st == "offer")
            {
                yield return Say((string)q["offer"]);
                if ((string)q["type"] == "quiz") { Accept(q); yield return QuizTalk(q); yield break; }
                yield return StoryRunner.Stage.Ask($"依頼「{(string)q["title"]}」を 引き受けますか?", new[] { "はい", "いいえ" }, 1, r);
                if (r[0] == 0) { Accept(q); StoryAudio.Se("ok"); }
                else yield return Say($"{g}「……そう。気が 向いたら、また 声を かけてね。」");
                yield break;
            }
            if (st == "active") { if ((string)q["type"] == "quiz") yield return QuizTalk(q); else yield return Say((string)q["progress"]); yield break; }
            if (st == "ready")
            {
                if ((string)q["type"] == "item") PartyStore.AddItem((string)q["target"]["item"], -I(q["target"]["n"]));
                yield return Say((string)q["complete"]); yield return Finish(q); yield break;
            }
            if (st == "done") yield return Say((string)q["after"]);
        }
        static IEnumerator QuizTalk(JObject q)
        {
            var t = q["target"]; var g = (string)q["giver"]["name"];
            var ord = ((JArray)q["ord"]).Select(x => (int)x).ToArray(); var ch = (JArray)t["choices"];
            var r = new int[1];
            yield return StoryRunner.Stage.Ask($"{g}「{(string)t["q"]}」", ord.Select(i => (string)ch[i]).ToArray(), -1, r);
            int c = r[0] < 0 ? -1 : ord[r[0]];
            if (c == I(t["a"])) { StoryAudio.Se("ok"); yield return Say($"{g}「正解!\n{(string)t["explain"]}」"); yield return Say((string)q["complete"]); yield return Finish(q); }
            else if (c < 0) yield return Say((string)q["progress"]);
            else { StoryAudio.Se("buzzer"); yield return Say($"{g}「うーん、ちがうなあ。\nゆっくり 考えて、また 答えを 聞かせて。」"); }
        }
        public static IEnumerator TalkRecv(JObject q)
        {
            var s = St((string)q["id"]); var t = q["target"]; var g = (string)q["giver"]["name"];
            if (s != null && I(s["s"]) == 1 && I(s["d"]) == 0)
            {
                Edit((string)q["id"], o => o["d"] = 1);
                yield return Say($"{{H}}は 〈{(string)t["thing"]}〉を わたした。");
                yield return Say((string)t["toLine"]);
                Toast($"{g}に 知らせよう");
                yield break;
            }
            if (s != null && I(s["d"]) != 0) { yield return Say($"{(string)t["toName"]}「{g}に よろしく 伝えてね。」"); yield break; }
            yield return Say($"{(string)t["toName"]}「……? 旅の かたかしら。\nいい 天気ね。」");
        }

        // ---------------- 町に 人を 置く(nakama.js:4510 buildEvents の 包み)----------------
        static string PH(int r) => S.HasFlag("clear") ? "p3" : S.HasFlag("fall") ? "p2" : S.HasFlag("boss" + r) ? "p1" : "p0";
        /// <summary>
        /// マップを 読んだ 後に 足す 人(出来事の JSON。drmp の 出来事と 同じ 形:x,y,dir,npc,block,spr{type,kind},sprite,wander/stroll,lines、
        /// 依頼主は qid、届け先は rq)。触れたら StoryDirector.TryHandle に そのまま 渡してよい。
        /// </summary>
        public static List<string> ExtraPeople(string mapId)
        {
            var o = new List<string>();
            if (S == null || Kid() || !S.HasFlag("prologue") || mapId == null) return o;
            var m = System.Text.RegularExpressions.Regex.Match(mapId, "^T(\\d+)$"); if (!m.Success) return o;
            int r = int.Parse(m.Groups[1].Value);
            var walkers = Root["walkers"]?[r.ToString()] as JArray ?? new JArray(); int wi = 0;
            foreach (var p in (Root["place"]?[mapId] as JArray ?? new JArray()).OfType<JObject>())
            {
                var k = (string)p["k"];
                var e = new JObject { ["x"] = p["x"], ["y"] = p["y"], ["dir"] = (string)p["dir"] ?? "down", ["kind"] = "npc", ["npc"] = true, ["block"] = true, ["onTouch"] = false,
                    ["spr"] = new JObject { ["type"] = "person", ["kind"] = p["look"] }, ["sprite"] = p["sprite"], ["story"] = "qx" };
                if (k == "giver")
                {
                    var q = Q((string)p["q"]); if (q == null || Status(q) == "locked") continue;
                    e["qid"] = (string)q["id"]; e["wander"] = true; e["name"] = q["giver"]["name"];
                }
                else if (k == "recv")
                {
                    var q = Q((string)p["q"]); if (q == null || St((string)q["id"]) == null) continue;
                    e["rq"] = (string)q["id"]; e["wander"] = true; e["name"] = q["target"]["toName"];
                }
                else
                {
                    var w = walkers.Count > wi ? walkers[wi] : null; wi++;
                    if (w == null) continue;
                    var ls = w["lines"] as JObject; var line = (string)ls?[PH(r)] ?? (string)ls?["p0"] ?? "";
                    e["stroll"] = true; e["range"] = p["range"]; e["spd"] = p["spd"]; e["name"] = w["name"];
                    e["lines"] = new JArray(line.Split('\f'));
                }
                o.Add(e.ToString(Newtonsoft.Json.Formatting.None));
            }
            return o;
        }
        /// <summary>依頼主・届け先の 頭の しるし("!" / "?")。nakama.js:4522,4530</summary>
        public static string Mark(JObject e)
        {
            if (e == null || Kid()) return null;
            if (e["qid"] != null) { var q = Q((string)e["qid"]); if (q == null) return null; var s = Status(q); return s == "offer" ? "!" : s == "ready" ? "?" : null; }
            if (e["rq"] != null) { var s = St((string)e["rq"]); return s != null && I(s["s"]) == 1 && I(s["d"]) == 0 ? "!" : null; }
            return null;
        }
        /// <summary>TryHandle から:依頼主・届け先なら 話す 流れ。</summary>
        public static IEnumerator TalkFor(JObject e)
        {
            if (e["qid"] != null) { var q = Q((string)e["qid"]); if (q != null) return TalkGiver(q); }
            if (e["rq"] != null) { var q = Q((string)e["rq"]); if (q != null) return TalkRecv(q); }
            return null;
        }

        // ---------------- 倒した 数・行ってくる(nakama.js:4545,4555)----------------
        public static void OnWin(IEnumerable<string> defeatedNames)
        {
            if (S == null || Kid()) return;
            var names = defeatedNames?.ToList() ?? new List<string>(); if (names.Count == 0) return;
            var ex = Extra(); var qs = Qs(ex); bool ch = false;
            foreach (var q in Quests)
            {
                if ((string)q["type"] != "kill") continue;
                if (!(qs[(string)q["id"]] is JObject s) || I(s["s"]) != 1) continue;
                int n = names.Count(x => x == (string)q["target"]["mon"]);
                if (n > 0) { s["c"] = I(s["c"]) + n; ch = true; }
            }
            if (ch) SaveExtra(ex);
        }
        public static IEnumerator OnEnter(string mapId)
        {
            if (S == null || Kid() || mapId == null) yield break;
            foreach (var q in Quests.ToList())
            {
                if ((string)q["type"] != "visit") continue;
                var s = St((string)q["id"]); if (s == null || I(s["s"]) != 1 || I(s["v"]) != 0) continue;
                var t = q["target"]; int pr = I(t["pr"]);
                bool hit = (string)t["place"] == "dungeon" ? System.Text.RegularExpressions.Regex.IsMatch(mapId, "^D" + pr + "_") : mapId == "F" + pr;
                if (!hit) continue;
                Edit((string)q["id"], o => o["v"] = 1);
                foreach (var fp in StoryText.Pages((string)t["findLine"])) yield return StoryRunner.Stage.Narrate(fp);
                Toast($"{(string)q["giver"]["name"]}に 知らせよう");
            }
        }
        public static bool HasVisitFor(string mapId)
        {
            if (S == null || Kid() || mapId == null) return false;
            foreach (var q in Quests)
            {
                if ((string)q["type"] != "visit") continue;
                var s = St((string)q["id"]); if (s == null || I(s["s"]) != 1 || I(s["v"]) != 0) continue;
                var t = q["target"]; int pr = I(t["pr"]);
                if ((string)t["place"] == "dungeon" ? System.Text.RegularExpressions.Regex.IsMatch(mapId, "^D" + pr + "_") : mapId == "F" + pr) return true;
            }
            return false;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void Wire()
        {
            if (s_wired) return; s_wired = true;
            GameFlow.BattleEnded += o => { if (o == BattleOutcome.Win) OnWin(PartyStore.LastDefeated); };
        }

        // ---------------- メニュー「クエスト」(nakama.js:4566-4640)----------------
        static readonly Dictionary<int, int> CrownOf = new Dictionary<int, int> { { 0, 0 }, { 2, 1 }, { 4, 2 }, { 6, 3 }, { 8, 4 }, { 10, 5 }, { 13, 6 }, { 15, 7 } };
        static List<QuestRow> MainRows()
        {
            var o = new List<QuestRow>(); var steps = StoryData.Root["steps"] as JArray ?? new JArray(); var cr = StoryData.Root["crownNames"] as JArray ?? new JArray();
            var goals = Root["goals"] as JArray ?? new JArray();
            for (int i = 0; i <= Math.Min(S.step, steps.Count - 1); i++)
            {
                var s = steps[i]; var t = s["t"] as JObject ?? new JObject();
                string where = t["dun"] != null ? (string)Root["regions"]?[(int)t["dun"]]?["dungeon"] : t["town"] != null ? Town((int)t["town"]) : t["tower"] != null && (bool)t["tower"] ? "叡智の塔" : "";
                bool done = i < S.step;
                string rw = CrownOf.TryGetValue(i, out var ci) && ci < cr.Count ? (string)cr[ci] : i == 16 ? "聖剣レガリア" : i == 18 ? "ー" : "物語が 進む";
                var sm = System.Text.RegularExpressions.Regex.Match(where ?? "", "([ァ-ヶー]+)$"); var sh = sm.Success ? sm.Groups[1].Value : where;
                string lab = t["dun"] != null ? where : t["town"] != null ? sh + "へ" : t["tower"] != null && (bool)t["tower"] ? "叡智の塔" : "";
                var ch = (string)s["ch"] ?? "";
                o.Add(new QuestRow
                {
                    cat = "本編", title = $"{ch.Split(' ')[0]} {lab}".Trim(), giver = (string)Root["stepGiver"]?[i.ToString()] ?? "ー(物語の 道すじ)",
                    where = string.IsNullOrEmpty(where) ? "ー" : where, lines = new List<string> { ch, i < goals.Count ? (string)goals[i] : (string)s["goal"] },
                    prog = done ? "達成" : "進行中", reward = rw, done = done,
                });
            }
            o.Reverse(); return o;
        }
        static List<QuestRow> SubRows()
        {
            var o = new List<QuestRow>();
            foreach (var q in Quests)
            {
                var st = Status(q); if (st == "locked" || st == "offer") continue;
                var lines = new List<string> { (string)q["summary"] }; var t = q["target"];
                if ((string)q["type"] == "deliver") lines.Add($"届け先:{(string)t["toName"]}({(string)q["recvWhere"]})");
                if ((string)q["type"] == "visit") lines.Add($"行き先:{PlaceName(t)}");
                o.Add(new QuestRow { cat = "依頼", title = (string)q["title"], giver = (string)q["giver"]["name"], where = (string)q["giverWhere"], lines = lines,
                    prog = st == "done" ? "達成" : st == "ready" ? "報告できる!" : Prog(q), reward = RewardText(q), done = st == "done", ready = st == "ready" });
            }
            return o;
        }
        /// <summary>物語(サイドストーリーの 記録)の 行。SideRowsSource は サイドストーリーが 入れる(title, tag, done, lines)。</summary>
        public static Func<List<JournalRow>> SideRowsSource;
        static List<QuestRow> SideRows()
        {
            var o = new List<QuestRow>(); List<JournalRow> rows = null;
            try { rows = SideRowsSource != null ? SideRowsSource() : StorySide.Journal(); } catch (Exception e) { Debug.LogException(e); }
            var meta = Root["sideMeta"] as JObject ?? new JObject();
            foreach (var r in rows ?? new List<JournalRow>())
            {
                var t = r.title ?? ""; var key = meta.Properties().Select(p => p.Name).FirstOrDefault(k => t.StartsWith(k));
                string[] mt = key != null ? meta[key].Select(x => (string)x).ToArray() : t.Contains("手記") ? new[] { "灰色の旅人", "各地の 町", "手記の 頁(最後に 白百合の髪飾り)" } : null;
                if (mt == null) { o.Add(new QuestRow { cat = "本編の謎", title = t, giver = "ー", where = r.tag ?? "", lines = r.lines ?? new List<string>(), prog = r.done ? "達成" : "進行中", reward = "ー", done = r.done }); continue; }
                o.Add(new QuestRow { cat = "物語", title = t, giver = mt[0], where = mt[1], lines = r.lines ?? new List<string>(), prog = r.done ? "達成" : "進行中", reward = mt[2], done = r.done });
            }
            return o;
        }
        static List<QuestRow> KzRows()
        {
            var o = new List<QuestRow>(); var p = PartyStore.Current;
            foreach (var id in StoryKz.Order)
            {
                var c = StoryKz.Root["ch"][id] as JObject; var s = StoryKz.StatusOf(id); if (s == null) continue;
                if (!(s.state == "need" || s.state == "ready" || s.state == "offer")) continue;
                if ((bool?)c["party"] == true ? p.Member(id) == null : !StoryKz.SeenPublic(id)) continue;
                o.Add(new QuestRow
                {
                    cat = "交流", title = $"{(string)c["name"]}の 頼み", giver = (string)c["name"], where = (bool?)c["npc"] == true ? (string)c["where"] ?? "" : "旅の 仲間",
                    lines = new List<string> { s.txt ?? "" }, prog = s.state == "ready" || s.state == "offer" ? "話を 聞ける" : (s.prog != "" ? s.prog : "進行中"),
                    reward = $"交流 {StoryKz.Lv(id) + 1}/10", ready = s.state == "ready", offer = s.state == "offer",
                });
            }
            return o;
        }
        static List<QuestRow> HintRows()
        {
            var o = new List<QuestRow>();
            foreach (var q in Quests)
            {
                if (Status(q) != "offer") continue; int r = I(q["r"]);
                if (r != 0 && !S.HasFlag("town:" + r)) continue;
                o.Add(new QuestRow { cat = "未受注", title = (string)q["title"], giver = (string)q["giver"]["name"], where = (string)q["giverWhere"],
                    lines = new List<string> { "この 依頼主は、頭の上に「!」が 出ている。話しかけると 引き受けられる。" }, prog = "まだ 受けていない", reward = RewardText(q), offer = true });
            }
            return o;
        }
        public static bool MenuOn() => S != null && S.HasFlag("prologue") && !Kid();
        public static List<QuestRow> Rows() => MainRows().Concat(SubRows()).Concat(SideRows()).Concat(KzRows()).Concat(HintRows()).ToList();
    }
}
