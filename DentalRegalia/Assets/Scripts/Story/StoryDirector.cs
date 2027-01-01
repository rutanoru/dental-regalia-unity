// 物語の 進行役。World から 呼ばれる 窓口(統括が 決めた 署名)。
// 台本は Assets/Resources/Story/story_events.json(TK を 実際に 動かして 記録した もの。STORY_FLOW.md 参照)。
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
    public static class StoryDirector
    {
        /// <summary>演出中(World は 入力と 次の 出来事を 止める)。</summary>
        public static bool IsBusy => StoryRunner.IsRunning && !StoryRoam.Free;
        /// <summary>場面の 途中で 操作を 返して いる 間の「いま する こと」(TK の goalPill)。無ければ null。</summary>
        public static string RoamGoal => StoryRoam.Active ? StoryRoam.Goal : null;
        /// <summary>メニューを 開かせない(場面の 途中で 操作を 返して いる 間)。</summary>
        public static bool MenuBlocked => StoryRoam.Active;
        /// <summary>段の 目的の 代わりに 出す 文(王城の 地下を 歩く あいだ)。無ければ null。</summary>
        public static string GoalOverride => StoryWalk.GoalText();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void HookWorld() { World.WorldManager.MenuBlocked = () => { if (!MenuBlocked) return false; UIKit.Toast("メニューは、この ひとときの あとで 開ける"); return true; }; }

        static SaveData S => GameFlow.State;

        // ================= 条件 =================

        static bool FlagsOk(JToken t)
        {
            if (t["flags"] is JArray f && f.Any(k => !S.HasFlag((string)k))) return false;
            if (t["notFlags"] is JArray nf && nf.Any(k => S.HasFlag((string)k))) return false;
            if (t["step"] != null && t["step"].Type == JTokenType.Integer && S.step != (int)t["step"]) return false;
            if (t["minStep"] != null && t["minStep"].Type == JTokenType.Integer && S.step < (int)t["minStep"]) return false;
            if (t["maxStep"] != null && t["maxStep"].Type == JTokenType.Integer && S.step > (int)t["maxStep"]) return false;
            if (t["cond"] != null && !StoryText.Cond(t["cond"])) return false;
            if (t["party"] is JArray p && p.Any(id => !StoryState.InParty((string)id))) return false;
            return true;
        }

        static bool MapOk(JToken t, string mapId)
        {
            var m = (string)t["map"];
            if (m != null && m != mapId) return false;
            var pre = (string)t["mapPrefix"];
            if (pre != null && (mapId == null || !mapId.StartsWith(pre))) return false;
            return true;
        }

        static bool Inside(JToken b, int x, int y)
        {
            int bx = (int)b["x"], by = (int)b["y"];
            int w = b["w"] != null ? (int)b["w"] : 1, h = b["h"] != null ? (int)b["h"] : 1;
            return x >= bx && x < bx + w && y >= by && y < by + h;
        }

        /// <summary>main.js:33 の 結界(r&lt;7 で ボス 未撃破)・main.js:112 の 魔城(聖剣 なし)・main.js:113 の 白の塔(step&lt;18)。</summary>
        static JToken ActiveBlock(string mapId, int x, int y)
        {
            foreach (var b in StoryData.Blocks)
            {
                if ((string)b["map"] != mapId || !Inside(b, x, y)) continue;
                var uf = (string)b["unlessFlag"];
                if (uf != null && S.HasFlag(uf)) continue;
                if (b["minStep"] != null && S.step >= (int)b["minStep"]) continue;
                return b;
            }
            return null;
        }

        // ================= World からの 窓口 =================

        public static bool IsBlocked(string mapId, int x, int y) => ActiveBlock(mapId, x, y) != null;

        public static string BlockedMessage(string mapId, int x, int y)
        {
            var b = ActiveBlock(mapId, x, y);
            if (b == null) return null;
            var t = (string)b["text"];
            if (t != null) return t;
            var sid = (string)b["script"];
            var ops = sid != null ? StoryData.Script(sid) : null;
            if (ops == null) return null;
            var says = ops.Where(o => (string)o["op"] == "say").Select(o => (string)o["t"]).ToArray();
            return says.Length > 0 ? string.Join("\f", says) : null;
        }

        /// <summary>マップに 入った(読み込み 後)。TK の onMapEnter / townArrival / 地下の arrive / DIRECTOR.check。</summary>
        static string s_lastMap;
        public static void OnMapEnter(string mapId)
        {
            if (string.IsNullOrEmpty(mapId)) return;
            if (!StoryRunner.IsRunning) StoryState.SoloEnd();   // ひとりの 場面の 途中で 終わった 記録を 読んだ とき
            // 幼いころの 迷宮:階段で 次の 地図へ 移ると ひと休み(nakama.js:4912)
            bool k0 = s_lastMap != null && s_lastMap.Length > 0 && s_lastMap[0] == 'K', k1 = mapId[0] == 'K';
            if (k0 && k1 && s_lastMap != mapId && !IsNewGame) { PartyStore.HealAll(); PartyStore.Commit(); if (Application.isPlaying) UIKit.Toast("階段で ひと休み。みんなの 元気が 戻った"); }
            s_lastMap = mapId;
            // 町に 入った(nakama.js:345 setMap の 包み:T<n> だけ)→ 絆の「町を 訪れる」
            StoryKz.OnMapEnter(mapId);   // nakama.js:1380(T・I の 地図)
            if (System.Text.RegularExpressions.Regex.IsMatch(mapId, "^T\\d+$")) StoryBond.OnTown(StoryBond.TownOf(mapId), PartyStore.Current.Members.Select(m => m.Id).ToList());
            StoryWalk.OnMapEnter(mapId);
            if (StoryRunner.IsRunning) return;
            if (IsNewGame) { StartNewGame(); return; }
            if (!S.HasFlag("prologue") && !S.HasFlag("kid") && S.step == 0) { StoryRunner.Start("opening"); return; }
            var id = PickEnter(mapId, out var setFlag);
            // 行ってくる 依頼(nakama.js:4555 QX.onEnter):入った 時の 台本の 後に
            Action visit = () => { if (StoryQuest.HasVisitFor(mapId)) StoryRunner.StartRoutine("qx_visit", StoryQuest.OnEnter(mapId)); };
            if (id == null) { visit(); return; }
            if (setFlag != null) S.SetFlag(setFlag, true);
            bool low = setFlag != null;
            StoryRunner.Start(id, () => { if (low) SafeSave(); visit(); });
        }

        /// <summary>入った ときに 走る 台本(TK の 順:最初の 物語、普通の 出来事、無ければ DIRECTOR)。</summary>
        public static string PickEnter(string mapId, out string setFlag)
        {
            setFlag = null;
            if (IsNewGame) return KinriSeenNow ? "newgame_choice" : "kid_opening";
            if (!S.HasFlag("prologue") && !S.HasFlag("kid") && S.step == 0) return "opening";   // 序章は 済み/飛ばした、本編の 朝が まだ
            JToken low = null;
            foreach (var t in StoryData.Triggers)
            {
                if ((string)t["on"] != "enter" || !MapOk(t, mapId) || !FlagsOk(t)) continue;
                if ((bool?)t["low"] == true) { if (low == null) low = t; continue; }
                return (string)t["script"];
            }
            if (low != null) { setFlag = (string)low["setFlag"]; return (string)low["script"]; }
            return null;
        }

        /// <summary>はじめから(本編の 序章も 幼いころの 序章も まだ):kinri_story.js:875。</summary>
        static bool IsNewGame => !S.HasFlag("prologue") && !S.HasFlag("kid") && !S.HasFlag("kinri") && S.step == 0;

        /// <summary>試験用:「幼いころの 序章を 見た」(null なら PlayerPrefs)。</summary>
        public static bool? KinriSeenOverride;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { KinriSeenOverride = null; s_elder = null; s_vary = null; s_lastMap = null; }
        static bool KinriSeenNow => KinriSeenOverride ?? StoryState.KinriSeen;

        /// <summary>kinri_story.js:875 prologue:初めては 幼いころの 序章から。2回目からは 聞く(いいえなら 本編の 朝から)。</summary>
        static void StartNewGame()
        {
            if (!KinriSeenNow) { StoryRunner.Start("kid_opening"); return; }
            var ops = new JArray(new JObject
            {
                ["op"] = "choice", ["q"] = StoryData.Text("kinriAsk"), ["opts"] = new JArray("はい", "いいえ"), ["cancelIdx"] = 1,
                ["branches"] = new JArray(
                    new JArray(new JObject { ["op"] = "run", ["id"] = "kid_opening" }),
                    new JArray(new JObject { ["op"] = "flag", ["k"] = "kinri", ["v"] = true }, new JObject { ["op"] = "run", ["id"] = "opening" })),
            });
            StoryRunner.StartOps("newgame_choice", ops);
        }

        /// <summary>出来事を 調べた/触れた。Story が 受け持てば true(以後 IsBusy の 間 World は 待つ)。</summary>
        public static bool TryHandle(string eventJson, string mapId)
        {
            if (IsBusy) return true;
            JObject e;
            try { e = JObject.Parse(eventJson ?? "{}"); } catch (Exception ex) { Debug.LogWarning("[Story] 出来事の JSON が 読めない: " + ex.Message); return false; }
            if (StoryRoam.Free) return StoryRoam.Handle(e, mapId);
            int x = e["x"] != null && e["x"].Type == JTokenType.Integer ? (int)e["x"] : -999;
            int y = e["y"] != null && e["y"].Type == JTokenType.Integer ? (int)e["y"] : -999;
            string kind = (string)e["kind"] ?? "";
            string spr = e["spr"] is JObject so ? (string)so["type"] : null;

            // 0) サイドストーリーの 人(sidestory.js:496。StorySide.ExtraPeople で 置いた もの)
            if (e["ss"] != null)
            {
                var body = StorySide.Talk((string)e["ss"]);
                if (body != null) return StoryRunner.StartRoutine("ss_" + (string)e["ss"], body);
            }

            // 0) 依頼主・届け先(nakama.js:4420 talkGiver / talkRecv。人は StoryQuest.ExtraPeople で 置いた もの)
            if (e["s2"] != null) return StoryWalk.Handle(e);
            if (e["qid"] != null || e["rq"] != null || e["pole"] != null || e["prop"] != null)
            {
                var body = StoryQuest.TalkFor(e);
                if (body != null) return StoryRunner.StartRoutine("qx_" + (string)(e["qid"] ?? e["rq"] ?? "prop"), body);
            }

            // 0) 王妃の 肖像画(壁):文を 差しかえ、絵を 大きく 見せる(nakama.js:3570-3589)
            if (kind == "examine" && e["lines"] is JArray pl && pl.Count > 0 && StoryText.IsPortrait((string)pl[0]))
                return ShowText(StoryText.Portrait(string.Join("\f", LinesFor(eventJson, mapId) ?? pl.Select(z => (string)z).ToArray())));

            // 0) 交流:仲間でない 人(王・女王・隊長・巫女・ルナ)に 町で 話しかけた(nakama.js:1391)
            {
                var cid = StoryKz.NpcOf(e, mapId);
                if (cid != null && StoryKz.WantsTalk(cid, out var linesFirst))
                {
                    var pre = linesFirst ? (LinesFor(eventJson, mapId) ?? e["lines"]?.Select(z => (string)z).ToArray()) : null;
                    return StoryRunner.StartRoutine("kz_" + cid, KzInPerson(pre, cid));
                }
            }

            // 0') 町の 長老役:礼は 1度だけ、二度目からは 次の 行き先
            {
                var el = ElderLine(e, mapId, true);
                if (el != null) return StoryRunner.StartRoutine("elder", SayLines(el));
            }

            // 1) ボス(main.js bossEvent / shinen.js:725 / nakama.js 黒槍・地下)
            if (kind == "boss" && e["boss"] != null && e["boss"].Type == JTokenType.Integer)
            {
                int n = (int)e["boss"]; int r = n == 10 ? 9 : n;
                var t = StoryData.Triggers.FirstOrDefault(q => (string)q["on"] == "boss" && (int?)q["boss"] == r);
                if (t != null && FlagsOk(t)) return StartBoss((string)t["script"], r);
                return false;
            }

            // 2) 調べる 出来事(王城の 階段・地下の ガイウス/リリア/王・地下の 出口)
            foreach (var t in StoryData.Triggers)
            {
                if ((string)t["on"] != "event" || !MapOk(t, mapId)) continue;
                if (t["x"] != null && t["x"].Type == JTokenType.Integer && ((int)t["x"] != x || (int)t["y"] != y)) continue;
                if (t["spr"] != null && (string)t["spr"] != spr) continue;
                if ((bool?)t["boss"] == true && kind != "boss") continue;
                if ((bool?)t["circle"] == true && kind != "circle") continue;
                if (t["x"] == null || t["x"].Type != JTokenType.Integer)
                    if (t["spr"] == null && (bool?)t["boss"] != true && (bool?)t["circle"] != true) continue;
                if (!FlagsOk(t)) continue;
                if (t["text"] != null) return ShowText((string)t["text"]);
                return StoryRunner.Start((string)t["script"]);
            }

            // 3) 門(魔城の 門:初回は 聖剣で 結界を 断つ。main.js:421 castleGate)
            foreach (var g in StoryData.Gates)
            {
                if ((string)g["map"] != mapId || !Inside(g, x, y)) continue;
                if (IsBlocked(mapId, x, y)) return ShowText(BlockedMessage(mapId, x, y));
                var fs = (string)g["firstScript"]; var ff = (string)g["firstFlag"];
                bool first = fs != null && ff != null && !S.HasFlag(ff);
                // 移るのも Story が する(drmp の 段ごとの 台詞「結界を 切り裂いた!」は 初回だけの もの。World に 任せると 毎回 出る)
                var gops = first ? new JArray(StoryData.Script(fs).Select(o => o.DeepClone())) : new JArray();
                var gto = g["to"];
                gops.Add(new JObject { ["op"] = "map", ["id"] = gto["map"], ["x"] = gto["x"], ["y"] = gto["y"], ["dir"] = gto["dir"] });
                return StoryRunner.StartOps(first ? fs : "gate", gops);
            }

            // 4) ダンジョンの 出口の 魔法陣(main.js:70,125 leaveDungeon)
            foreach (var x0 in StoryData.Exits)
            {
                if ((string)x0["map"] != mapId || (int)x0["x"] != x || (int)x0["y"] != y) continue;
                var fl = (string)x0["flag"];
                if (fl != null && !S.HasFlag(fl)) return true;   // まだ 光って いない(TK: cond)
                var to = x0["to"];
                var ops = new JArray(new JObject
                {
                    ["op"] = "choice", ["q"] = x0["q"], ["opts"] = new JArray("はい", "いいえ"), ["cancelIdx"] = 1,
                    ["branches"] = new JArray(
                        new JArray(new JObject { ["op"] = "map", ["id"] = to["map"], ["x"] = to["x"], ["y"] = to["y"], ["dir"] = to["dir"] }),
                        new JArray()),
                });
                return StoryRunner.StartOps("dunExit", ops);
            }

            // 5) 結界・塔の 扉(調べた/ぶつかった)
            if (kind == "barrier" || IsBlocked(mapId, x, y))
            {
                var msg = BlockedMessage(mapId, x, y);
                if (msg == null && kind == "barrier") msg = StoryData.Text("barrier");
                return ShowText(msg);
            }
            return false;
        }

        /// <summary>
        /// 物語で 消える 出来事(幼いころの 序章:仲間に なった 魔物、倒した しずく、かえった たまご、ヤミガラス。kinri_story.js:423 kinEvents)。
        /// false=出さない、true=出す、null=Story は 関わらない(World の 決まりの まま)。
        /// </summary>
        /// <summary>国試浪人の めやす(TK nakama.js:7880。戦闘が 入れる)。番号 0〜9 → 問いの 文。要らない ときは null。</summary>
        public static Func<int, string> BossHint;
        static bool StartBoss(string id, int r)
        {
            bool kid = S.HasFlag("kid"), again = !kid && StoryState.BossSeen(r);
            string hint = null; try { hint = kid ? null : BossHint?.Invoke(r); } catch (Exception ex) { Debug.LogException(ex); }
            if (StoryRunner.IsRunning) return false;
            if (!again && string.IsNullOrEmpty(hint)) { StoryRunner.CurBoss = r; if (StoryRunner.Start(id)) return true; StoryRunner.CurBoss = -1; return false; }
            bool go = true, skip = false;
            return StoryRunner.StartAsk(Ask(), () => { if (!go) return null; StoryRunner.CurBoss = r; StoryRunner.SkipPre = skip; return id; });
            IEnumerator Ask()
            {
                var c = new int[1];
                if (again)
                {
                    // nakama.js:10289 一度 挑んだ ボスに 話しかけ直した とき
                    yield return StoryRunner.Stage.Ask("ふたたび 相まみえた。どうしますか?", new[] { "前口上を 飛ばして 挑む", "はじめから 聞く", "やめておく" }, 2, c);
                    if (c[0] == 2) { go = false; yield break; }
                    skip = c[0] == 0;
                }
                if (string.IsNullOrEmpty(hint)) yield break;
                yield return StoryRunner.Stage.Ask(hint, new[] { "それでも 挑む", "引き返す" }, 1, c);
                if (c[0] == 1) go = false;
            }
        }
        public static bool? IsEventVisible(string eventJson, string mapId)
        {
            if (string.IsNullOrEmpty(mapId)) return null;
            JObject e;
            try { e = JObject.Parse(eventJson ?? "{}"); } catch (Exception) { return null; }
            var spr = e["spr"] as JObject;
            string type = spr != null ? (string)spr["type"] : null, k = spr != null ? (string)spr["k"] : null;
            // 本編の 迷宮:闇に 堕ちた 仲間(nakama.js:303 nkBack_<id> か 仲間に いれば 出ない。幼いころは 出ない)
            if (mapId.StartsWith("D") && type == "nk" && spr["id"] != null)
            {
                var id = (string)spr["id"];
                return !S.HasFlag("nkBack_" + id) && !S.HasFlag("kid") && !StoryState.InParty(id);
            }
            // 地下の 鎧の 騎士:送った 後は いない(nakama.js:3016。後は 台本が 立てる 人だけ)
            if (mapId == "U2" && type == "vx" && e["uraBoss"] != null) return !S.HasFlag("ura_gaius");
            if (!mapId.StartsWith("K")) return null;
            int x = e["x"] != null && e["x"].Type == JTokenType.Integer ? (int)e["x"] : -999, y = e["y"] != null && e["y"].Type == JTokenType.Integer ? (int)e["y"] : -999;
            if (type == "nk" && spr["id"] != null) return !S.HasFlag("nk_" + (string)spr["id"]);
            if (k == "crow") return !S.HasFlag("kinCrow");
            if (k == "egg") return !S.HasFlag("nk_kohaku");
            if (k == "rot")
            {
                if (S.HasFlag("nk_pokkle")) return false;
                int i = 0;
                foreach (var t in StoryData.Triggers.Where(t => (string)t["script"] == "kid_rot_look"))
                {
                    if ((string)t["map"] == mapId && (int)t["x"] == x && (int)t["y"] == y) return !S.HasFlag("nk_rot_" + i);
                    i++;
                }
                return true;
            }
            // ルクスの 2マス目(門の 鎧)
            if (StoryData.Triggers.Any(t => (string)t["script"] == "kid_lux" && (string)t["map"] == mapId && (int)t["x"] == x && (int)t["y"] == y)) return !S.HasFlag("nk_lux");
            return null;
        }

        static bool ShowText(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            var ops = new JArray(text.Split('\f').Select(p => (JToken)new JObject { ["op"] = "say", ["t"] = p }));
            return StoryRunner.StartOps("text", ops);
        }

        /// <summary>段階に 合う 台詞(linesByStep の S.step を 含む もの)。無ければ null。</summary>
        static System.Collections.IEnumerator SayLines(string[] l) { yield return StoryRunner.Stage.Say(l); }
        static System.Collections.IEnumerator KzInPerson(string[] pre, string cid)
        {
            if (pre != null && pre.Length > 0) yield return StoryRunner.Stage.Say(pre);
            yield return StoryKz.Talk(cid, true);
        }

        /// <summary>
        /// マップを 読んだ 後に 足す 人(サイドストーリーの 人・依頼主・届け先・町を 歩く 人)。出来事の JSON(drmp と 同じ 形)。
        /// TK の 順(sidestory の extraEvents → nakama の 依頼の buildEvents)。話して 顔ぶれが 変わったら PeopleChanged が 鳴る。
        /// </summary>
        public static List<string> ExtraPeople(string mapId)
        {
            var o = new List<string>();
            if (StoryRecall.On || StoryRoam.Active) { o.AddRange(StoryRoam.People(mapId)); return o; }
            o.AddRange(StoryWalk.People(mapId));
            try { o.AddRange(StorySide.ExtraPeople(mapId)); } catch (Exception ex) { Debug.LogException(ex); }
            try { o.AddRange(StoryQuest.ExtraPeople(mapId)); } catch (Exception ex) { Debug.LogException(ex); }
            return o;
        }
        public static event Action PeopleChanged { add { StorySide.PeopleChanged += value; } remove { StorySide.PeopleChanged -= value; } }

        /// <summary>出来事の 頭の 上の しるし(交流で 話せる 人は "♥"。nakama.js:1399)。無ければ null。</summary>
        public static string EventMark(string eventJson, string mapId)
        {
            try
            {
                var e = JObject.Parse(eventJson ?? "{}");
                if (e["roam"] != null) return StoryRoam.Mark(e);
                if (e["s2"] != null) return StoryWalk.Mark(e);
                var qm = StoryQuest.Mark(e); if (qm != null) return qm;
                var cid = StoryKz.NpcOf(e, mapId);
                return cid != null && StoryKz.Mark(cid) ? "♥" : null;
            }
            catch (Exception) { return null; }
        }

        // ---- 顔ぶれ・旗で 変わる 地図の 文(台本の 外)。TK の 出来事を 仲間を 入れ替えて 動かして 取った 表 Resources/Story/vary.json(Tools~/dump_vary.js)----
        //  {"地図|x,y":[{from,to,k:[条件の 名],t:[[その 値, [差しかえ 前の 文]]…]}]}
        static JObject s_vary;
        static JObject Vary { get { if (s_vary == null) { var ta = Resources.Load<TextAsset>("Story/vary"); s_vary = ta != null ? JObject.Parse(ta.text) : new JObject(); } return s_vary; } }
        public static string[] VaryLines(JObject e, string mapId)
        {
            if (mapId == null || S == null || S.HasFlag("kid") && mapId[0] != 'K' || e["x"] == null || !(Vary[mapId + "|" + (int)e["x"] + "," + (int)e["y"]] is JArray rows)) return null;
            foreach (var r in rows)
            {
                if (S.step < (int)r["from"] || S.step > (int)r["to"]) continue;
                var now = ((JArray)r["k"]).Select(k => StoryState.FlagValue((string)k)).ToArray(); JToken loose = null;
                foreach (var t in (JArray)r["t"])
                {
                    var v = ((JArray)t[0]).Select(VaryVal).ToArray();
                    if (v.SequenceEqual(now)) { loose = t; break; }
                    if (loose == null && v.Select(x => x != "false").SequenceEqual(now.Select(x => x != "false"))) loose = t;
                }
                if (loose == null) return null;
                var o = ((JArray)loose[1]).SelectMany(x => StoryText.Pages((string)x)).ToArray();
                return o.Length > 0 ? o : null;
            }
            return null;
        }
        static string VaryVal(JToken x) => x.Type == JTokenType.Boolean ? ((bool)x ? "true" : "false") : x.ToString();

        // ---- 町の 長老役(TK elderLine:main.js:88 → shinen.js:639 → nakama.js:7174〜)と 王(kingLine)。表は Resources/Story/elder.json ----
        static JObject s_elder;
        static JObject Elder { get { if (s_elder == null) { var ta = Resources.Load<TextAsset>("Story/elder"); s_elder = ta != null ? JObject.Parse(ta.text) : new JObject(); } return s_elder; } }
        /// <summary>その 人が 長老役・王なら いまの 文。ちがう・地図の 文の ままで よい とき null。
        /// 救った 直後の 礼・黒い 空の 最初の 文は 1度だけ(talk = 話しかけた ときに 旗を 立てる)。</summary>
        public static string[] ElderLine(JObject e, string mapId, bool talk)
        {
            var at = mapId != null ? Elder["at"]?[mapId] as JArray : null;
            if (at == null || e["x"] == null || (int)e["x"] != (int)at[0] || (int)e["y"] != (int)at[1] || S == null || S.HasFlag("kid")) return null;
            string t = mapId == "I0_castle" ? KingText() : ElderText(int.Parse(mapId.Substring(1)), talk);
            if (t == null) return null;
            var o = StoryText.Pages(t); return o.Length > 0 ? o : null;
        }
        static string KingText()
        {
            var k = Elder["king"];
            if (S.HasFlag("clear")) return (string)k[S.HasFlag("ura_clear") ? "uraClear" : !S.HasFlag("ura_intro") ? "ura" : "clear"];
            return S.HasFlag("fall") ? (string)k[S.HasFlag("oath") ? "oath" : "fall"] : null;
        }
        static string ElderText(int r, bool talk)
        {
            string rs = r.ToString(); int step = S.step, q = step == 16 && S.HasFlag("sword") ? 17 : step;
            string Go() { string v = null; int best = -1; if ((Elder["go"] as JArray)?[r] is JObject g) foreach (var p in g.Properties()) { int n = int.Parse(p.Name); if (n <= q && n > best) { best = n; v = (string)p.Value; } } return v; }
            string Base() { if (Elder["base"]?[rs] is not JObject b) return null; if (S.HasFlag("clear")) return (string)b["clear"]; string v = null; int best = -1; foreach (var p in b.Properties()) if (int.TryParse(p.Name, out int n) && n <= step && n > best) { best = n; v = (string)p.Value; } return v; }
            if (S.HasFlag("clear")) return (string)Elder["free"]?[rs] ?? Base();
            if (r == 0 && q >= 1) return Go();
            if (r == 3 && q == 16) return null;
            if (r >= 1 && r <= 4 && S.HasFlag("boss" + r))
            {
                if (!S.HasFlag("eldT" + r)) { if (talk) S.SetFlag("eldT" + r, true); if (!S.HasFlag("fall")) return (string)Elder["thx"][rs]; }
                if (S.HasFlag("fall") && q < 16 && !S.HasFlag("eldF" + r)) { if (talk) S.SetFlag("eldF" + r, true); return (string)Elder["fall"][rs]; }
                return Go();
            }
            if (r >= 5 && q >= 12 && !(r == 5 && q < 17)) return Go() ?? Base();
            return Base();
        }

        public static string[] LinesFor(string eventJson, string mapId = null)
        {
            JObject e;
            try { e = JObject.Parse(eventJson ?? "{}"); } catch (Exception) { return null; }
            mapId = mapId ?? StoryText.MapId ?? StoryWorldBridge.CurrentMapId;
            var el = ElderLine(e, mapId, false); if (el != null) return el;
            var vl = VaryLines(e, mapId); if (vl != null) return vl;
            if (e["linesByStep"] is JArray arr)
            {
                foreach (var en in arr)
                {
                    int from = en["from"] != null ? (int)en["from"] : 0, to = en["to"] != null ? (int)en["to"] : 99;
                    if (S.step < from || S.step > to) continue;
                    if (en["lines"] is JArray l && l.Count > 0) return StoryText.Folk(l.Select(z => (string)z).ToArray());
                }
            }
            return null;
        }

        /// <summary>World が 自分で ボス戦を 起こして 勝った とき(Story の 台本の 外)。勝った 後の 物語だけ 流す。</summary>
        public static void OnBossBeaten(string bossId)
        {
            if (IsBusy || string.IsNullOrEmpty(bossId)) return;
            string script = null;
            if (bossId.StartsWith("boss") && int.TryParse(bossId.Substring(4), out int n))
            {
                int r = n == 10 ? 9 : n;
                if (n == 9) return;   // 蝕神カリオストロ(boss8 の 2戦目)は boss8 の 台本の 中
                script = "boss" + r;
            }
            else if (bossId == "ura:gaius") script = "ura_U2_vx";
            else if (bossId == "ura:c1") script = "ura_U5_king";
            else if (bossId == "vice") script = "vx_road";
            if (script == null || !StoryData.HasScript(script)) return;
            // 台本の 戦闘の 後から(勝ったので 旗の 判定は しない:World が 先に boss<n> を 立てる)
            StoryRunner.Start(script, null, 1);
        }

        static void SafeSave()
        {
            try { StoryRunner.Stage.Save(); } catch (Exception ex) { Debug.LogException(ex); }
        }

        // ================= 画面(UI)向けの 補助 =================

        /// <summary>今の 章名(TK STORY.STEPS[step].ch)。</summary>
        public static string ChapterTitle => StoryData.Chapter(S.step);
        /// <summary>今の 目的(TK STORY.STEPS[step].goal)。</summary>
        public static string Goal => StoryData.Goal(S.step);
    }
}
