// Play モードで、台本を 本物の 画面(会話窓・挿絵・World)で 流す 確かめの 道具(script eval から 呼ぶ)。
//   StoryPlayProbe.Start("town3_s16", 0.05f)  …  StoryPlayProbe.Status
// 文と 選択は ひとりでに 送る。操作を 返された 所では、実際に 歩いて 調べる 所・踏む 所へ 行く。戦闘は 数秒 見せて 勝ちに する。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using DentalRegalia.Battle;
using DentalRegalia.World;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DentalRegalia.Story.Tests
{
    public static class StoryPlayProbe
    {
        public static bool Running { get; private set; }
        /// <summary>true の 間は 送らずに 待つ(画面を 撮る)。</summary>
        public static bool Hold;
        /// <summary>選択の 答え(無くなれば 0)。</summary>
        public static readonly Queue<int> Answers = new Queue<int>();
        static readonly StringBuilder s_log = new StringBuilder(); static readonly List<string> s_err = new List<string>();
        public static string Status => (Running ? "RUNNING " : "DONE ") + Now() + "\n" + s_log + (s_err.Count > 0 ? "\nエラー " + s_err.Count + ": " + string.Join(" / ", s_err.Distinct().Take(8)) : "\nエラーなし");
        public static string Now() => StoryRunner.CurrentScript + " map=" + WorldManager.Instance?.Current?.id + " cell=" + WorldManager.Instance?.player?.Cell + " art=" + SceneArt.Current + " roam=" + StoryRoam.Active + "/" + StoryRoam.Goal + " recall=" + StoryRecall.On;

        static void OnLog(string m, string st, LogType t) { if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) s_err.Add(m.Split('\n')[0] + " @" + (st ?? "").Split('\n').FirstOrDefault(l => l.Contains("DentalRegalia") || l.Contains("Assets/"))); }

        public static string Start(string id, float delay = 0.05f)
        {
            if (!Application.isPlaying || WorldManager.Instance == null) return "Play で World を 開いてから";
            if (Running) return "already";
            Running = true; s_log.Length = 0; s_err.Clear(); Application.logMessageReceived += OnLog;
            CoreRunner.Run(Go(id, delay)); return "started";
        }

        static IEnumerator Go(string id, float delay)
        {
            bool done = false; void Fin(string s) { if (s == id) done = true; }
            StoryRunner.ScriptFinished += Fin;
            if (!(StoryRunner.IsRunning && StoryRunner.CurrentScript == id) && !StoryRunner.Start(id)) { s_log.AppendLine("始められない"); done = true; }
            float t0 = Time.realtimeSinceStartup, tb = -1; string last = null;
            while (!done && Time.realtimeSinceStartup - t0 < 460f)
            {
                yield return new WaitForSecondsRealtime(delay);
                if (Hold) continue;
                var now = SceneArt.Current + "|" + StoryRoam.Goal + "|" + StoryRecall.On + "|" + WorldManager.Instance?.Current?.id + "|" + SceneManager.GetActiveScene().name;
                if (now != last) { last = now; s_log.AppendLine($"{Time.realtimeSinceStartup - t0:0}s {now}"); }
                if (SceneManager.GetActiveScene().name == GameFlow.BattleScene)
                {
                    if (tb < 0) { tb = Time.realtimeSinceStartup; s_log.AppendLine("  戦闘 " + PartyStore.LastTroopId); }
                    else if (Time.realtimeSinceStartup - tb > 4f && !GameFlow.IsTransitioning) { GameFlow.EndBattle(PartyStore.LastTroopId == "s2:duel" ? BattleOutcome.Lose : BattleOutcome.Win); tb = Time.realtimeSinceStartup + 6; }
                    continue;
                }
                tb = -1;
                if (ChoiceService.IsOpen)
                {
                    int n = Answers.Count > 0 ? Answers.Dequeue() : 0;
                    for (int i = 0; i < n; i++) { WorldInput.SetPadDirection(Vector2Int.down); yield return null; yield return null; WorldInput.SetPadDirection(Vector2Int.zero); yield return new WaitForSecondsRealtime(0.1f); }
                    WorldInput.PressPadConfirm(); yield return new WaitForSecondsRealtime(0.15f); continue;
                }
                if (DialogueService.IsOpen) { WorldInput.PressPadConfirm(); continue; }
                if (StoryRoam.Active && StoryRoam.Free) { yield return Roam(); continue; }
            }
            if (!done) s_log.AppendLine("時間切れ " + Now());
            StoryRunner.ScriptFinished -= Fin; Application.logMessageReceived -= OnLog; Running = false;
            s_log.AppendLine($"終わり {Time.realtimeSinceStartup - t0:0}s 段{GameFlow.State.step} 仲間 {string.Join(",", PartyStore.Current.Members.Select(m => m.Id))} 地図 {GameFlow.State.mapId}");
        }

        /// <summary>いま 流れて いる 台本(はじめからの 問いなど)を 打ち切る。</summary>
        public static string Abort()
        {
            typeof(StoryRunner).GetField("s_aborted", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, true);
            if (ChoiceService.IsOpen || DialogueService.IsOpen) WorldInput.PressPadConfirm();
            return StoryRunner.IsRunning ? "RUN" : "END";
        }

        static object F(string n) => typeof(StoryRoam).GetField(n, BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        internal static IEnumerator Roam()
        {
            var wm = WorldManager.Instance; var c = wm.player.Cell; var done = (bool[])F("s_done"); var hit = (bool[])F("s_hit"); var zones = (JArray)F("s_zones");
            Dictionary<Vector2Int, Vector2Int> from = new Dictionary<Vector2Int, Vector2Int> { [c] = c }; var q = new Queue<Vector2Int>(); q.Enqueue(c);
            while (q.Count > 0) { var a = q.Dequeue(); foreach (var d in new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right }) { var b = a + d; if (from.ContainsKey(b) || !wm.CanEnter(b.x, b.y, null)) continue; from[b] = a; q.Enqueue(b); } }
            Vector2Int? goal = null; Vector2Int face = c; string what = null; int best = int.MaxValue;
            int Len(Vector2Int p) { int n = 0; while (from[p] != p) { p = from[p]; n++; } return n; }
            foreach (var j in StoryRoam.People(wm.Current.id).Select(JObject.Parse))
            {
                int i = (int)j["roam"]; if (done[i]) continue; var p = new Vector2Int((int)j["x"], (int)j["y"]); bool ok = false;
                foreach (var d in new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right }) if (from.ContainsKey(p + d)) { ok = true; int n = Len(p + d); if (n < best) { best = n; goal = p + d; face = p; what = "調べる所" + i; } }
                if (!ok) s_log.AppendLine($"  届かない 調べる所{i} {p}");
            }
            if (goal == null)
                for (int i = 0; i < zones.Count; i++) { if (hit[i]) continue; var z = zones[i]; foreach (var p in from.Keys) if (p != c && p.x >= (int)z["x0"] && p.x <= (int)z["x1"] && p.y >= (int)z["y0"] && p.y <= (int)z["y1"]) { int n = Len(p); if (n < best) { best = n; goal = p; face = p; what = "踏む所" + i; } } if (goal == null) s_log.AppendLine($"  届かない 踏む所{i}"); else break; }
            if (goal == null && (bool)F("s_out"))   // 用が 済んだら 出口へ
                foreach (var p in from.Keys)
                {
                    var tn = wm.Current.TileName(p.x, p.y); bool ex = tn == "TEXIT" || tn == "DOOR" || tn == "MAT" || tn == "STAIRD" || tn == "STAIRU" || (wm.Current.kind == "field" && (p.x == 0 || p.x == wm.Current.w - 1));
                    if (ex && p != c && Len(p) < best) { best = Len(p); goal = p; face = p; what = "出口 " + tn; }
                }
            if (goal == null) { s_log.AppendLine("  行き先が ない " + Now()); yield return new WaitForSecondsRealtime(2f); yield break; }
            s_log.AppendLine($"  〔{StoryRoam.Goal}〕{what} へ {best}歩");
            var path = new List<Vector2Int>(); for (var p = goal.Value; p != c; p = from[p]) path.Insert(0, p);
            foreach (var p in path)
            {
                if (!StoryRoam.Free) yield break;
                yield return Step(wm, p - wm.player.Cell); if (wm.player.Cell != p) yield break;
            }
            if (face != goal.Value && StoryRoam.Free)
            {
                yield return Step(wm, face - wm.player.Cell);   // 物は 塞ぐので、向くだけ(block:false なら 上に 乗る)
                yield return null; if (!StoryRoam.Free) yield break;
                WorldInput.PressPadConfirm(); yield return new WaitForSecondsRealtime(0.4f);
            }
        }
        static IEnumerator Step(WorldManager wm, Vector2Int d)
        {
            Dir? dir = d == Vector2Int.up ? Dir.Up : d == Vector2Int.down ? Dir.Down : d == Vector2Int.left ? Dir.Left : d == Vector2Int.right ? Dir.Right : (Dir?)null;
            if (dir == null) yield break;
            dir = d.y > 0 ? Dir.Down : d.y < 0 ? Dir.Up : dir;   // 升の y は 下向き
            wm.player.ScriptedOnce = true; wm.player.ScriptedMove = dir;
            float t = 0; while (t < 0.6f) { yield return null; t += Time.unscaledDeltaTime; if (!wm.player.Character.IsMoving && t > 0.05f && wm.player.ScriptedMove == null) break; }
            while (wm != null && wm.player.Character.IsMoving) yield return null;
            wm.player.ScriptedMove = null;
        }
    }
}
