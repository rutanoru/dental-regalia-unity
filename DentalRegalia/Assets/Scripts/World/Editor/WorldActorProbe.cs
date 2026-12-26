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
            readonly WorldManager m_w; public bool Lose; public int Pick, Asked; public readonly List<string> Bad = new List<string>();
            public ProbeStage(WorldManager w) { m_w = w; }
            public IEnumerator Say(string[] pages) { yield break; }
            public IEnumerator Narrate(string text) { yield break; }
            // 選ぶ 道: 1 度目は Pick 番、続く 問い(menu の くり返し)は 1 つずつ 進める(いつか 抜ける 道に 当たる)
            public IEnumerator Ask(string q, string[] o, int c, int[] r) { r[0] = o.Length == 0 ? 0 : (Pick + Asked++) % o.Length; yield break; }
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

        /// <summary>alt: 選択の 全ての 道と、主人公の 入り方を 変えた(TK と 違う 位置・移り口の そば)始まりでも 流す。</summary>
        public static string Start(string only = null, bool alt = false)
        {
            s_alt = alt;
            var wm = WorldManager.Instance;
            if (!Application.isPlaying || wm == null) return "Play モードで World シーンを開いてから呼ぶこと";
            if (Running) return "already running";
            Running = true; s_rep.Length = 0; Fails = 0;
            wm.StartCoroutine(Run(wm, only));
            return "started";
        }

        /// <summary>目で 確かめる 用: 台本を 本番の 舞台で 普通の 速さで 流す(始めの 場所は 最初の 人物の TK の 地図と 主人公の 位置)。</summary>
        public static string Show(string id)
        {
            var wm = WorldManager.Instance;
            if (!Application.isPlaying || wm == null) return "Play モードで";
            wm.StartCoroutine(ShowCo(wm, id));
            return "started";
        }
        static IEnumerator ShowCo(WorldManager wm, string id)
        {
            var root = JObject.Parse(Resources.Load<TextAsset>("Story/story_events").text);
            var ops = (JArray)root["scripts"][id]["ops"]; var acts = Actors(ops);
            if (acts.Count > 0)
            {
                var a0 = acts[0]; string m = (string)a0["m"];
                if (!string.IsNullOrEmpty(m) && m != WorldVoidStage.Id) yield return wm.LoadRoutine(m, (int)a0["x"] - (int)a0["rx"], (int)a0["y"] - (int)a0["ry"], Dir.Up, false);
            }
            StoryRunner.Start(id);
        }

        static bool s_alt;
        static void Line(string s) { s_rep.AppendLine(s); }

        static int MaxOpts(JToken t)
        {
            int n = 1;
            if (t is JArray a) foreach (var x in a) n = Mathf.Max(n, MaxOpts(x));
            else if (t is JObject o)
            {
                if (((string)o["op"] == "choice" || (string)o["op"] == "menu") && o["opts"] is JArray op) n = Mathf.Max(n, op.Count);
                foreach (var p in o.Properties()) if (p.Value is JArray) n = Mathf.Max(n, MaxOpts(p.Value));
            }
            return n;
        }

        // 主人公の 別の 入り方: TK の 位置から 2 マス ずれた 通れる マス / マップの 移り口の となり
        static List<Vector2Int> AltStarts(WorldManager wm, int hx, int hy)
        {
            var l = new List<Vector2Int>(); var m = wm.Current; if (m == null) return l;
            foreach (var d in new[] { new Vector2Int(0, 2), new Vector2Int(2, 0), new Vector2Int(-2, 0), new Vector2Int(0, -2), new Vector2Int(1, 1), new Vector2Int(-1, 1) })
            { int x = hx + d.x, y = hy + d.y; if (m.InBounds(x, y) && m.IsPassable(x, y) && wm.EventAt(x, y) == null) { l.Add(new Vector2Int(x, y)); break; } }
            foreach (var e in m.events)
            {
                if (!e.IsTransfer) continue;
                foreach (var d in new[] { new Vector2Int(0, -1), new Vector2Int(0, 1), new Vector2Int(1, 0), new Vector2Int(-1, 0) })
                { int x = e.x + d.x, y = e.y + d.y; if (m.InBounds(x, y) && m.IsPassable(x, y) && wm.EventAt(x, y) == null && (x != hx || y != hy)) { l.Add(new Vector2Int(x, y)); goto done; } }
            }
            done:
            return l;
        }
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
            var runs = new List<(string id, bool instant, bool lose, int pick, int alt)>();
            foreach (var p in scripts.Properties())
            {
                if (only != null && !only.Split(',').Contains(p.Name)) continue;
                if (Actors(p.Value["ops"]).Count == 0) continue;
                if (!s_alt) { runs.Add((p.Name, true, false, 0, 0)); continue; }
                int n = MaxOpts(p.Value["ops"]);
                for (int k = 1; k < n; k++) runs.Add((p.Name, true, false, k, 0));
                runs.Add((p.Name, true, false, 0, 1)); runs.Add((p.Name, true, false, 0, 2));
            }
            if (only == null && !s_alt) { runs.Add(("opening", false, false, 0, 0)); runs.Add(("enter_F0_masha", true, true, 0, 0)); }
            int nAlt = 0;
            foreach (var (id, instant, lose, pick, alt) in runs)
            {
                var ops = (JArray)scripts[id]["ops"]; var acts = Actors(ops);
                // 始めの場所: 最初の人物が立った時の TK の 地図と 主人公の 位置(台本が 自分で 移る ときは それに 任せる)
                var a0 = acts[0]; string m = (string)a0["m"];
                int hx = (int)a0["x"] - (int)a0["rx"], hy = (int)a0["y"] - (int)a0["ry"];
                if (!string.IsNullOrEmpty(m)) yield return wm.LoadRoutine(m, hx, hy, Dir.Up, false);
                string altTag = "";
                if (alt > 0)
                {
                    var alts = AltStarts(wm, hx, hy);
                    if (alts.Count < alt) continue;
                    var c = alts[alt - 1];
                    wm.player.Character.Place(c.x, c.y, Dir.Up); wm.GatherFollowers();
                    altTag = $"(入り方 {alt}: 主人公 {c.x},{c.y})"; nAlt++;
                }
                WorldStoryStage.PlaceLog.Clear(); probe.Bad.Clear(); probe.Lose = lose; probe.Pick = pick; probe.Asked = 0;
                WorldStoryStage.ForceInstant = instant;
                bool done = false; StoryRunner.ScriptFinished += OnFin;
                void OnFin(string s) { if (s == id) done = true; }
                float t0 = Time.realtimeSinceStartup;
                if (!StoryRunner.Start(id)) { Fail(id + ": 始められない"); StoryRunner.ScriptFinished -= OnFin; continue; }
                while (!done && Time.realtimeSinceStartup - t0 < 120f) yield return null;
                StoryRunner.ScriptFinished -= OnFin;
                WorldStoryStage.ForceInstant = false;
                string tag = id + (instant ? "" : "(普通の速さ)") + (lose ? "(戦闘に負けて途中終了)" : "") + (pick > 0 ? $"(選択 {pick} 番)" : "") + altTag;
                if (!done) { Fail(tag + ": 120 秒で終わらない"); continue; }
                yield return null;
                nScripts++;
                var st = WorldStoryStage.Active;
                if (st == null) { Fail(tag + ": 舞台が外れた"); continue; }
                if (st.ActorCount > 0) Fail(tag + ": 終わりに人物が残った " + st.ActorCount);
                if (!wm.player.Character.Visible) Fail(tag + ": 主人公が消えたまま");
                if (wm.followers != null) foreach (var fm in wm.followers.Members) if (fm != null && !fm.Visible) { Fail(tag + ": 仲間が消えたまま"); break; }
                foreach (var b in probe.Bad) Fail(tag + ": " + b);
                // 演出が 元へ 戻ったか(カメラ・帯・色味・溶暗・白の 門の 底・主人公の 透け)
                var cam = wm.worldCamera; var fx = cam != null ? cam.GetComponent<WorldScreenFx>() : null;
                if (cam != null && (cam.storyW.b != 0f || cam.storyZoom.b != 1f || cam.storyPitch.b != 0f || cam.storyFocusTarget != null && cam.storyW.b > 0f)) Fail(tag + ": カメラが 戻らない");
                if (fx != null && (fx.lb.b != 0f || fx.tint.b != 0f || fx.fade.b != 0f)) Fail(tag + $": 画面の 効果が 残った lb {fx.lb.b} tint {fx.tint.b} fade {fx.fade.b}");
                if (st.InVoid) Fail(tag + ": 白の 門の 底に 残った");
                if (wm.player.Character.Alpha < 1f) Fail(tag + ": 主人公が 透けたまま");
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
                    if (alt > 0 || pick > 0) continue;   // 入り方・道を 変えた ときは TK と 同じ マスとは 限らない(壁・重なりだけ 見る)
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
            Line($"台本 {nScripts}(うち 入り方を 変えた {nAlt}) / 置いた人物 {nActors} / TK と 同じ マス {nTkSame} / NG {Fails}");
            foreach (var s in notSame) Line("  TK と違うマス: " + s);
            Running = false;
        }
    }
}
