// 歩いて いる あいだに 起きる こと(TK story2)。
//  掛け合い … 大きな 迷宮で、いっしょに 歩く 人が 話す(84_town.js TK2)。1つの 階に 1回まで、それぞれ 一生に 一度
//  調べもの … 王の間の 肖像画(あの夜を もう 一度)・薬屋の 戸口の 札・学院の 診療室の 札(75_recall.js / 90_crit4.js)
//  ろうそく … 蝕の 日の あと、目を さました 王都を そのまま 歩いて いる 人にも(92_reach.js)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DentalRegalia.Battle;
using DentalRegalia.World;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.Story
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class StoryWalk
    {
        static SaveData S => GameFlow.State;
        static int s_step, s_calm, s_candle; static string s_map;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            s_step = s_calm = s_candle = 0; s_map = null;
            WorldManager.Stepped += OnStep;
            WorldManager.EventActivated += _ => s_calm = 0;
            GameFlow.BattleEnded += _ => s_calm = 0;
            StoryRunner.ScriptFinished += _ => s_calm = 0;
            ShopService.GordMourning = () => { var e = StorySide.End("sera"); return e == "mimi" || e == "late"; };   // ゴルドの 店の 言葉(TK IN_E('sera'))
        }

        // ---------------- 掛け合い ----------------
        static int Far(JToken p, Vector2Int c) => Math.Abs((int)p[0] - c.x) + Math.Abs((int)p[1] - c.y);

        /// <summary>この 階で いま 話す 掛け合い(無ければ null)。quiet = 階段や 仕掛けの そば。</summary>
        public static JToken Pick(string mapId, Vector2Int c, int steps, bool quiet)
        {
            foreach (var t in StoryText.Walk)
            {
                if ((string)t["m"] != mapId || S.HasFlag("s2t_" + (string)t["id"])) continue;
                if (t["boss"] is JArray b)
                {
                    int d = Far(b, c); var f = (string)b[2];
                    if (d < 9 || d > 16 || (f != null && S.HasFlag(f))) continue;   // ボスの いる 広間:入って すぐ、遠くから 見て
                }
                else if (steps < 12 || quiet) continue;
                if (Lines(t) == null) continue;
                return t;
            }
            return null;
        }
        static JArray Lines(JToken t) => (t["v"] as JArray)?.OfType<JArray>().FirstOrDefault(v => StoryText.Cond(v[0]));

        public static IEnumerator Talk(JToken t)
        {
            var l = Lines(t); if (l == null) yield break;
            S.SetFlag("s2t_" + (string)t["id"], true);
            foreach (var x in l.Skip(1))
            {
                var s = (string)x; bool narr = s.StartsWith("(語)", StringComparison.Ordinal);
                var p = StoryText.Pages(narr ? s.Substring(3) : s); if (p.Length == 0) continue;
                if (narr) yield return StoryRunner.Stage.Narrate(string.Join("\f", p)); else yield return StoryRunner.Stage.Say(p);
            }
        }

        static void OnStep(MapData m, Vector2Int c)
        {
            if (m == null || S == null) return;
            if (s_map != m.id) { s_map = m.id; s_step = s_calm = s_candle = 0; }
            if (StoryRunner.IsRunning || StoryRoam.Active || S.HasFlag("kid")) return;
            if (m.id == "T0") { Candles(); return; }
            if (m.kind != "dungeon" && m.id != "U5") return;
            s_step++; s_calm++;
            if ((s_calm < 8 && s_step != s_calm) || s_calm < 5) return;
            var wm = WorldManager.Instance; if (wm == null) return;
            for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++)
                if (Math.Abs(dx) + Math.Abs(dy) <= 2) { var e = wm.EventAt(c.x + dx, c.y + dy); if (e != null && e.Active && e.Data.kind != "boss" && !(e.Data.kind is "torch" or "light" or "glow")) return; }
            var t = Pick(m.id, c, s_step, wm.EncQuiet()); if (t == null) return;
            if (StoryRunner.StartRoutine("walk_" + (string)t["id"], Talk(t))) s_calm = 0;
        }

        // ---------------- 蝕の 日の あとの ろうそく ----------------
        static void Candles()
        {
            if (S.step != 12 || S.HasFlag("evd_ev_t0_candles")) { s_candle = 0; return; }
            if (++s_candle < 10) return;
            var id = StoryDirector.PickEnter("T0", out var flag); if (id != "dir_ev_t0_candles") return;
            s_candle = 0; if (flag != null) S.SetFlag(flag, true);
            StoryRunner.Start(id, () => StoryRunner.Stage.Save());
        }

        // ---------------- 調べもの ----------------
        static string Json(int x, int y, string id, string col, string text) => new JObject
        {
            ["x"] = x, ["y"] = y, ["dir"] = "down", ["kind"] = "npc", ["npc"] = true, ["block"] = false, ["onTouch"] = false,
            ["spr"] = new JObject { ["type"] = "glow", ["col"] = col }, ["s2"] = id, ["story"] = "s2",
        }.ToString(Newtonsoft.Json.Formatting.None);
        static bool HasMem(string id) { var p = PartyStore.Current; return p.Member(id) != null || p.Benched.ContainsKey(id); }
        static bool Fuda7 => StoryState.InParty("vice") && StoryKz.Lv("vice") >= 7 && !S.HasFlag("s2_fuda");

        public static void OnMapEnter(string mapId)
        {
            if (S == null || StoryState.FlagValue("s2_fuda") != "1") return;
            // 札の つづきは、町を いちど 出て 戻ってから
            if (mapId != "T4") S.SetFlag("s2_fudaOut", true);
            else if (S.HasFlag("s2_fudaOut")) StoryState.Apply(new JObject { ["op"] = "flag", ["k"] = "s2_fuda", ["v"] = 2 });
        }
        public static IEnumerable<string> People(string mapId)
        {
            if (S == null || S.HasFlag("kid")) yield break;
            // クリア後、連れて いない ノクスは 妹の いる 霧の 町に いる(main.js:45。書き出しは 仲間に いる 状態で 取って いるので、ここで 置く)
            if (mapId == "T4" && S.HasFlag("clear") && !StoryState.InParty("nox"))
                yield return new JObject
                {
                    ["x"] = 26, ["y"] = 14, ["dir"] = "down", ["kind"] = "npc", ["npc"] = true, ["block"] = true, ["onTouch"] = false,
                    ["spr"] = new JObject { ["type"] = "char", ["id"] = "nox" }, ["sprite"] = "chars/party_nox", ["name"] = "ノクス",
                    ["lines"] = new JArray(StoryText.Pages("ノクス「……なんだ、来たのか。\nルナが あんたに会いたがってた。……ゆっくりしていけ。」")),
                }.ToString(Newtonsoft.Json.Formatting.None);
            foreach (var t in StoryData.Root["s2spots"] as JArray ?? new JArray())
            {
                if ((string)t["map"] != mapId) continue;
                var id = (string)t["id"];
                if (id == "portrait" && !(S.HasFlag("vxJoin") && HasMem("vice"))) continue;
                if (id == "fuda" && !(S.HasFlag("clear") && S.HasFlag("evd_ev_f0_epilogue_picnic"))) continue;
                if (id == "clinic" && !(S.HasFlag("clear") && S.HasFlag("evd_ev_t0_epilogue_song") && !S.HasFlag("s2_clinic"))) continue;
                yield return Json((int)t["x"], (int)t["y"], id, (string)t["col"], null);
            }
        }
        public static string Mark(JObject e)
        {
            switch ((string)e["s2"])
            {
                case "portrait": return StoryState.FlagValue("s2_recall") == "2" ? null : "!";
                case "fuda": return Fuda7 ? "!" : null;
                case "clinic": return "!";
            }
            return null;
        }
        /// <summary>いまの 状態で 流す 台本。</summary>
        public static string ScriptOf(string id)
        {
            switch (id)
            {
                case "portrait":
                    if (!StoryState.InParty("vice")) return "s2_portrait_alone";
                    if (StoryState.FlagValue("s2_recall") == "2") return "s2_portrait_again";
                    return !StoryState.InParty("lux") ? "s2_portrait_first" : S.HasFlag("vxLuxMet") ? "s2_portrait_luxmet" : "s2_portrait_lux";
                case "fuda": return StoryState.FlagValue("s2_fuda") == "2" ? "s2_fuda_done" : !Fuda7 ? "s2_fuda_plain" : StoryState.InParty("nox") ? "s2_fuda_nox" : "s2_fuda_alone";
                case "clinic": return "s2_clinic_card";
            }
            return null;
        }
        public static bool Handle(JObject e)
        {
            var id = ScriptOf((string)e["s2"]);
            return id != null && StoryRunner.Start(id, () => { if (id != "s2_fuda_plain" && id != "s2_fuda_done") StoryRunner.Stage.Save(); StorySide.RaisePeopleChanged(); });
        }

        // ---------------- 裏を 歩く あいだの 目的(98b_stage2.js)----------------
        /// <summary>段の 目的の 代わりに 出す 文(王城の 地下。無ければ null)。</summary>
        public static string GoalText()
        {
            if (S == null || S.step != 18 || S.mapId == null || S.mapId.Length != 2 || S.mapId[0] != 'U') return null;
            int f = S.mapId[1] - '0';
            return S.HasFlag("ura_clear") ? "地鳴りは 止んだ。王の間へ 戻ろう。" : f <= 1 ? "地鳴りの 元を 探して、地下の 底へ 降りよう。"
                : f == 2 && !S.HasFlag("ura_gaius") ? "霊廟の 奥に、鎧の 騎士が 立ちふさがっている。" : f == 4 && !S.HasFlag("ura_lilia") ? "白い 木の 下の 女の子に、話を 聞こう。"
                : f == 5 ? "揺り籠の そばの 王に、リリアの 言葉を 届けよう。" : "底へ。もっと 底へ。";
        }
    }
}
