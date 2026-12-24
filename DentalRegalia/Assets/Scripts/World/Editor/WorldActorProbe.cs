using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DentalRegalia.Story;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.World.EditorTools
{
    /// <summary>
    /// 物語の舞台の人物の試験(Play モードで World シーンを開いて script eval から呼ぶ)。
    ///   WorldActorProbe.Start();  …  return WorldActorProbe.Status;
    /// story_events.json の actor 命令を持つ台本を すべて 頭から流す(文・選択・戦闘は 試験の 舞台で 素通り。選択は 0 番)。
    /// 確かめること:
    ///   ・TK で人物が立つ所で 同じシートの人物が出る(シートが読める)/ 通れるマス / 主人公と重ならない / 人物どうし重ならない
    ///   ・場所移りの直前・台本の終わりに 人物が残らない(主人公・仲間の 表示も 戻る)
    ///   ・早送り(待ちを飛ばす)/ 普通の速さ(opening)/ 途中終了(戦闘に負け)でも 残らない
    /// </summary>
    public static class WorldActorProbe
    {
        public static bool Running { get; private set; }
        static readonly StringBuilder s_rep = new StringBuilder();
        public static string Status => (Running ? "RUNNING\n" : "DONE\n") + s_rep;
        public static int Fails { get; private set; }

        sealed class ProbeStage : IStoryStage
        {
            readonly WorldManager m_w; public bool Lose; public readonly List<string> Bad = new List<string>();
            public ProbeStage(WorldManager w) { m_w = w; }
            public IEnumerator Say(string[] pages) { yield break; }
            public IEnumerator Narrate(string text) { yield break; }
            public IEnumerator Ask(string q, string[] o, int c, int[] r) { r[0] = 0; yield break; }
            public IEnumerator Curtain(bool on) { yield break; }
            public IEnumerator Transfer(string map, int x, int y, string dir)
            {
                var st = WorldStoryStage.Active;
                if (st != null && st.ActorCount > 0) Bad.Add("場所移りの前に人物が残った " + st.ActorCount + " → " + map);
                yield return m_w.LoadRoutine(map, x, y, DirUtil.Parse(dir ?? "down"), false);
            }
            public IEnumerator Battle(EncounterRequest req, bool[] r)
            {
                r[0] = !Lose;
                // 本番は 勝つと World を 読み直し、倒した ボスの 出来事は 消えている。試験では ここで 隠す
                if (r[0] && req.isBoss) foreach (var n in m_w.Npcs) if (n != null && n.Data != null && n.Data.IsBoss) n.SetActive(false);
                yield break;
            }
            public void Save() { }
        }

        public static string Start(string only = null)
        {
            var wm = WorldManager.Instance;
            if (!Application.isPlaying || wm == null) return "Play モードで World シーンを開いてから呼ぶこと";
            if (Running) return "already running";
            Running = true; s_rep.Length = 0; Fails = 0;
            wm.StartCoroutine(Run(wm, only));
            return "started";
        }

        static void Line(string s) { s_rep.AppendLine(s); }
        static void Fail(string s) { Fails++; s_rep.AppendLine("NG " + s); }

        static List<JObject> Actors(JToken ops)
        {
            var l = new List<JObject>();
            void W(JToken t)
            {
                if (t is JArray a) { foreach (var x in a) W(x); return; }
                if (t is JObject o) { if ((string)o["op"] == "actor") l.Add(o); foreach (var p in o.Properties()) if (p.Value is JArray) W(p.Value); }
            }
            W(ops); return l;
        }

        static IEnumerator Run(WorldManager wm, string only)
        {
            var root = JObject.Parse(Resources.Load<TextAsset>("Story/story_events").text);
            var scripts = (JObject)root["scripts"];
            var stage = WorldStoryStage.Active;
            if (stage == null) { Fail("WorldStoryStage が入っていない"); Running = false; yield break; }
            var inner0 = stage.Inner; var probe = new ProbeStage(wm);
            var map0 = wm.Current != null ? wm.Current.id : "T0"; var cell0 = wm.player.Cell;
            int nScripts = 0, nActors = 0, nTkSame = 0;
            var notSame = new List<string>();
            try { stage.Inner = probe; } catch { }
            // 流れている 台本(新しい ゲームの 序章 など)を 閉じきる: 開いている 文を 閉じれば 残りは 試験の 舞台で 素通り
            { float tw = Time.realtimeSinceStartup; while (StoryRunner.IsRunning && Time.realtimeSinceStartup - tw < 60f) { if (ChoiceService.IsOpen) WorldInput.PressPadConfirm(); else DialogueService.CloseImmediate(); for (int k = 0; k < 6; k++) yield return null; } }
            if (StoryRunner.IsRunning) Fail("流れている 台本(" + StoryRunner.CurrentScript + ")が 終わらない");
            if (stage.ActorCount > 0) Fail("前の 台本の 人物が 残った " + stage.ActorCount);
            var runs = new List<(string id, bool instant, bool lose)>();
            foreach (var p in scripts.Properties())
            {
                if (only != null && !only.Split(',').Contains(p.Name)) continue;
                if (Actors(p.Value["ops"]).Count == 0) continue;
                runs.Add((p.Name, true, false));
            }
            if (only == null) { runs.Add(("opening", false, false)); runs.Add(("enter_F0_masha", true, true)); }
            foreach (var (id, instant, lose) in runs)
            {
                var ops = (JArray)scripts[id]["ops"]; var acts = Actors(ops);
                // 始めの場所: 最初の人物が立った時の TK の 地図と 主人公の 位置(台本が 自分で 移る ときは それに 任せる)
                var a0 = acts[0]; string m = (string)a0["m"];
                int hx = (int)a0["x"] - (int)a0["rx"], hy = (int)a0["y"] - (int)a0["ry"];
                if (!string.IsNullOrEmpty(m)) yield return wm.LoadRoutine(m, hx, hy, Dir.Up, false);
                WorldStoryStage.PlaceLog.Clear(); probe.Bad.Clear(); probe.Lose = lose;
                WorldStoryStage.ForceInstant = instant;
                bool done = false; StoryRunner.ScriptFinished += OnFin;
                void OnFin(string s) { if (s == id) done = true; }
                float t0 = Time.realtimeSinceStartup;
                if (!StoryRunner.Start(id)) { Fail(id + ": 始められない"); StoryRunner.ScriptFinished -= OnFin; continue; }
                while (!done && Time.realtimeSinceStartup - t0 < 120f) yield return null;
                StoryRunner.ScriptFinished -= OnFin;
                WorldStoryStage.ForceInstant = false;
                string tag = id + (instant ? "" : "(普通の速さ)") + (lose ? "(戦闘に負けて途中終了)" : "");
                if (!done) { Fail(tag + ": 120 秒で終わらない"); continue; }
                yield return null;
                nScripts++;
                var st = WorldStoryStage.Active;
                if (st == null) { Fail(tag + ": 舞台が外れた"); continue; }
                if (st.ActorCount > 0) Fail(tag + ": 終わりに人物が残った " + st.ActorCount);
                if (!wm.player.Character.Visible) Fail(tag + ": 主人公が消えたまま");
                if (wm.followers != null) foreach (var fm in wm.followers.Members) if (fm != null && !fm.Visible) { Fail(tag + ": 仲間が消えたまま"); break; }
                foreach (var b in probe.Bad) Fail(tag + ": " + b);
                int placed = 0;
                foreach (var l in WorldStoryStage.PlaceLog)
                {
                    var f = l.Split('\t'); if (f.Length < 15) continue;
                    placed++; nActors++;
                    string chk = f[14]; // 通れる / 主人公と重なる / 人物と重なる数 / シート
                    string who = $"{tag} {f[1]} {f[2]} ({f[3]},{f[4]}) 主人公({f[5]},{f[6]}) {f[7]} @{f[12]}";
                    if (chk[0] != '1') Fail(who + ": 通れないマス");
                    if (chk[1] != '0') Fail(who + ": 主人公と重なる");
                    if (chk[2] != '0') Fail(who + ": 人物と重なる");
                    if (chk[3] != '1') Fail(who + ": シートが無い");
                    if (f[12] != f[13] && !string.IsNullOrEmpty(f[13])) Fail(who + ": 地図が TK(" + f[13] + ")と違う");
                    bool same = f[3] == f[8] && f[4] == f[9];
                    if (same) nTkSame++; else notSame.Add($"{who} TK({f[8]},{f[9]}) TK主人公({f[10]},{f[11]})");
                }
                // 置かれる はずの 数(選択は 0 番の 道。台本の 中の 人物 全部が 出たか)
                int want = acts.Count(o => true);
                if (placed < want && !lose) Line($"  注: {tag} 置いた {placed} / 台本の actor {want}(選択の 他の 道に ある 分)");
                Line($"{tag}: 人物 {placed}");
            }
            try { stage.Inner = inner0; } catch { }
            yield return wm.LoadRoutine(map0, cell0.x, cell0.y, Dir.Down, false);
            Line($"台本 {nScripts} / 置いた人物 {nActors} / TK と 同じ マス {nTkSame} / NG {Fails}");
            foreach (var s in notSame) Line("  TK と違うマス: " + s);
            Running = false;
        }
    }
}
