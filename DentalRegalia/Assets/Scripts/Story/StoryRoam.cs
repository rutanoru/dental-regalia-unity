// 場面の 途中で 操作を 返す(TK nakama.js ROAM)。台本の 操作 {op:"roam"} の 間だけ プレイヤーが 歩ける。
//   spots … 調べる 所(光・人)。ExtraPeople の JSON で World に 置いて もらい、TryHandle で 受ける。初めては first、2度目からは again
//   zones … 踏む 所。WorldManager.Stepped で 受ける。一度だけ
//   終わり … 数える spots が need に 足り、end の zones を すべて 踏み、out なら 出口に 乗った とき
// 出口・扉・階段は lock の 文を 出して 1歩 戻す。敵・メニューは 止める(StoryDirector.MenuBlocked)。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DentalRegalia.World;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.Story
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class StoryRoam
    {
        /// <summary>ROAM の 中(歩いて いる 間も、調べた 物の 文が 出て いる 間も)。</summary>
        /// <summary>試験用:その場で 済ませる とき、2回目に 話した 文も 流す。</summary>
        public static bool SyncAgain;
        public static bool Active { get; private set; }
        /// <summary>いま プレイヤーが 動かせる(World は 物語の 演出中と 見なさない)。</summary>
        public static bool Free { get; private set; }
        /// <summary>いま する こと(TK の goalPill)。無ければ null。</summary>
        public static string Goal { get; private set; }

        static JArray s_spots, s_zones;
        static string s_map, s_lock;
        static bool[] s_done, s_gone, s_hit;
        static bool s_out, s_left, s_locked;
        static int s_need, s_seen, s_spot, s_zone;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Active = Free = false; Goal = null; s_spots = s_zones = null; s_spot = s_zone = -1; s_locked = false; }

        static bool Finished
        {
            get
            {
                if (s_seen < s_need) return false;
                for (int i = 0; i < s_zones.Count; i++) if ((bool?)s_zones[i]["end"] == true && !s_hit[i]) return false;
                return !s_out || s_left;
            }
        }

        static List<JToken> Ops(JToken t) => t is JArray a ? a.ToList() : new List<JToken>();
        static void Count(int i) { if (s_done[i]) return; s_done[i] = true; if ((bool?)s_spots[i]["count"] != false) s_seen++; if ((bool?)s_spots[i]["gone"] == true) s_gone[i] = true; }

        public static IEnumerator Run(JToken o, Func<List<JToken>, IEnumerator> runOps)
        {
            s_spots = o["spots"] as JArray ?? new JArray(); s_zones = o["zones"] as JArray ?? new JArray();
            s_done = new bool[s_spots.Count]; s_gone = new bool[s_spots.Count]; s_hit = new bool[s_zones.Count];
            s_need = (int?)o["need"] ?? s_spots.Count; s_out = (bool?)o["out"] == true; s_lock = (string)o["lock"]; s_map = (string)o["map"];
            s_left = false; s_locked = false; s_seen = 0; s_spot = s_zone = -1;

            // 試験の 同期実行・World の 無い 舞台:その場で すべて 済ませる(TK STORY2.auto と 同じ)
            var wm = WorldManager.Instance;
            if (StoryRunner.RunSync || WorldStoryStage.ForceInstant || !(StoryRunner.Stage is IStoryActorStage) || wm == null)
            {
                for (int i = 0; i < s_spots.Count; i++) { Count(i); yield return runOps(Ops(s_spots[i]["first"])); if (SyncAgain) yield return runOps(Ops(s_spots[i]["again"])); }
                for (int i = 0; i < s_zones.Count; i++) { s_hit[i] = true; yield return runOps(Ops(s_zones[i]["ops"])); }
                yield break;
            }

            bool enc = wm.encountersEnabled; wm.encountersEnabled = false;
            Active = true; Goal = StoryState.NkRename((string)o["goal"]);
            WorldManager.Stepped += OnStep;
            try
            {
                SetFree(true);
                while (true)
                {
                    yield return null;
                    if (s_locked)
                    {
                        s_locked = false;
                        yield return StoryRunner.Stage.Say((s_lock ?? "いまは、ここを 離れられない。").Split('\f'));
                        yield return StepBack();
                        SetFree(true); continue;
                    }
                    if (s_spot >= 0)
                    {
                        int i = s_spot; s_spot = -1; bool first = !s_done[i]; Count(i);
                        yield return runOps(Ops(s_spots[i][first ? "first" : "again"]));
                        if (!Finished) { SetFree(true); continue; }
                    }
                    if (s_zone >= 0)
                    {
                        int i = s_zone; s_zone = -1;
                        yield return runOps(Ops(s_zones[i]["ops"]));
                        if (!Finished) { SetFree(true); continue; }
                    }
                    if (!Finished) continue;
                    // 歩き終わるのを 待つ
                    var pc = wm != null && wm.player != null ? wm.player.Character : null;
                    if (pc != null && pc.IsMoving) continue;
                    break;
                }
            }
            finally
            {
                WorldManager.Stepped -= OnStep;
                Active = Free = false; Goal = null; s_spots = s_zones = null;
                if (wm != null) wm.encountersEnabled = enc;
            }
            if (WorldManager.Instance != null) WorldManager.Instance.RefreshEvents();   // 光を 片づける
        }

        static void SetFree(bool v)
        {
            Free = v;
            if (v) StoryRunner.HideArt();
            if (v && WorldManager.Instance != null) WorldManager.Instance.RefreshEvents();
        }

        static void OnStep(MapData m, Vector2Int c)
        {
            if (!Free || m == null) return;
            for (int i = 0; i < s_zones.Count; i++)
            {
                if (s_hit[i]) continue;
                var z = s_zones[i];
                if (c.x < (int)z["x0"] || c.x > (int)z["x1"] || c.y < (int)z["y0"] || c.y > (int)z["y1"]) continue;
                s_hit[i] = true; s_zone = i; Free = false; return;
            }
            // 出口の タイル(出来事の 無い もの)と 平原の 左右の 端
            var tn = m.TileName(c.x, c.y);
            if (tn == "TEXIT" || tn == "DOOR" || tn == "MAT" || tn == "STAIRD" || tn == "STAIRU" || (m.kind == "field" && (c.x == 0 || c.x == m.w - 1))) Exit();
        }

        static void Exit()
        {
            Free = false;
            if (s_out && s_seen >= s_need) { s_left = true; return; }
            s_locked = true;
        }

        static IEnumerator StepBack()
        {
            var wm = WorldManager.Instance; var pc = wm != null && wm.player != null ? wm.player.Character : null;
            if (pc == null) yield break;
            while (pc != null && pc.IsMoving) yield return null;
            // 壁の 中の 扉に ぶつかった だけ(まだ 乗って いない)なら 戻さない
            var tn = wm.Current.TileName(pc.Cell.x, pc.Cell.y); var on = wm.EventAt(pc.Cell.x, pc.Cell.y);
            bool edge = wm.Current.kind == "field" && (pc.Cell.x == 0 || pc.Cell.x == wm.Current.w - 1);
            if (!edge && on == null && tn != "TEXIT" && tn != "DOOR" && tn != "MAT" && tn != "STAIRD" && tn != "STAIRU") yield break;
            var to = pc.Cell - DirUtil.Delta(pc.Facing);
            if (wm.CanEnter(to.x, to.y, null) && StoryRunner.Stage is IStoryActorStage a)
                yield return a.Act(new JObject { ["op"] = "heroAt", ["x"] = to.x, ["y"] = to.y });
        }

        /// <summary>出来事を 調べた/触れた(StoryDirector.TryHandle から。Free の 間だけ)。false なら World の いつもの 受け答え。</summary>
        public static bool Handle(JObject e, string mapId)
        {
            if (e["roam"] != null)
            {
                int i = (int)e["roam"];
                if (s_spots != null && i < s_spots.Count && !s_gone[i]) { Free = false; s_spot = i; }
                return true;
            }
            // 場所を 移る 出来事・扉は 止める
            bool move = e["to"] is JObject || (string)e["kind"] == "stairs" || (string)e["kind"] == "door" || (string)e["kind"] == "exit" || (string)e["kind"] == "gate"
                || (e["linesByStep"] is JArray l && l.Any(x => x["dest"] is JObject));
            if (move) { Exit(); return true; }
            return false;
        }

        /// <summary>置いて ある 調べる 所(StoryDirector.ExtraPeople から)。</summary>
        public static IEnumerable<string> People(string mapId)
        {
            if (!Active || s_spots == null || (s_map != null && s_map != mapId)) yield break;
            for (int i = 0; i < s_spots.Count; i++)
            {
                if (s_gone[i]) continue;
                var s = s_spots[i]; var spr = (s_done[i] ? s["sprAfter"] as JObject : null) ?? s["spr"] as JObject;
                string sheet = (string)(s_done[i] && s["sheetAfter"] != null ? s["sheetAfter"] : s["sheet"]);
                yield return new JObject
                {
                    ["x"] = s["x"], ["y"] = s["y"], ["dir"] = (string)s["dir"] ?? "down", ["kind"] = "npc", ["npc"] = true, ["block"] = (bool?)s["block"] != false, ["onTouch"] = false,
                    ["fixDir"] = (bool?)s["face"] != true, ["spr"] = spr != null ? spr.DeepClone() : null, ["sprite"] = sheet, ["name"] = s["name"], ["roam"] = i, ["story"] = "roam",
                }.ToString(Newtonsoft.Json.Formatting.None);
            }
        }

        /// <summary>頭の 上の しるし(まだ 調べて いない 所の mark)。</summary>
        public static string Mark(JObject e)
        {
            if (!Active || s_spots == null || e["roam"] == null) return null;
            int i = (int)e["roam"];
            return i < s_spots.Count && !s_done[i] ? (string)s_spots[i]["mark"] : null;
        }
    }
}
