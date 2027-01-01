// 台詞と 台詞の 間(人の 動き・溶暗・絵・待ち)の 長さを、TK の 記録の 時刻(at)と 比べる(Play 中に script eval から 呼ぶ)
//   StoryTimeProbe.Start("boss8,kid_crow"); … return StoryTimeProbe.Status;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using DentalRegalia.Battle;
using DentalRegalia.World;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.Story.Tests
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class StoryTimeProbe
    {
        public static bool Running { get; private set; }
        static readonly StringBuilder s_log = new StringBuilder();
        public static string Status => (Running ? "RUNNING\n" : "DONE\n") + s_log;
        static readonly FieldInfo VT = typeof(StoryRunner).GetField("s_vt", BindingFlags.NonPublic | BindingFlags.Static);
        static float Vt => (float)VT.GetValue(null);
        static float s_v0 = float.NaN, s_t0; static int s_n; static string s_last;
        static readonly List<(float u, float tk, string a, string b)> s_rows = new List<(float, float, string, string)>();

        sealed class TimeStage : IStoryStage
        {
            readonly IStoryStage m; public TimeStage(IStoryStage s) { m = s; }
            // TK の 間 = 今の 台詞の 時刻 − (前の 台詞の 時刻 + 読む 時間 3 秒)。前の 台詞の 時刻は s_v0 に 取って おく
            // 続けて 話す 頁は 1 まとめ(時刻は 動かない)なので、時刻が 変わった 時だけ 1 つの 間と 数える
            static void In(string t)
            {
                if (!float.IsNaN(s_v0) && Vt == s_v0) { s_n++; return; }
                if (!float.IsNaN(s_v0) && !float.IsNaN(Vt)) s_rows.Add((Time.time - s_t0, (Vt - s_v0) / 1000f - s_n * StoryRunner.ReadMs / 1000f, s_last, t));
                s_v0 = Vt; s_n = 1;
            }
            static void Out(string t) { s_t0 = Time.time; s_last = t; }
            static string Cut(string t) { t = (t ?? "").Replace("\n", " ").Replace("\f", " "); return t.Length > 22 ? t.Substring(0, 22) : t; }
            public IEnumerator Say(string[] p) { In(Cut(p[0])); Out(Cut(p[p.Length - 1])); yield break; }
            public IEnumerator Narrate(string t) { In(Cut(t)); Out(Cut(t.Split('\f').Last())); yield break; }
            public IEnumerator Ask(string q, string[] o, int c, int[] r) { In("?" + Cut(q)); r[0] = q == "どうする?" ? o.Length - 1 : 0; s_v0 = float.NaN; yield break; }
            public IEnumerator Curtain(bool on) => m.Curtain(on);
            public IEnumerator Transfer(string map, int x, int y, string dir) => m.Transfer(map, x, y, dir);
            public IEnumerator Battle(EncounterRequest req, bool[] r) { r[0] = true; s_v0 = float.NaN; yield break; }
            public void Save() { }
        }
        public static string Start(string ids)
        {
            if (!Application.isPlaying || WorldStoryStage.Active == null) return "Play で World を 開いてから";
            if (Running) return "already";
            Running = true; s_log.Length = 0; CoreRunner.Run(Go(ids.Split(','))); return "started";
        }
        static JObject See(JToken t)
        {
            if (t is JArray a) { foreach (var x in a) { var r = See(x); if (r != null) return r; } return null; }
            if (t is JObject o) { if ((string)o["op"] == "see" && o["fl"] != null) return o; foreach (var p in o.Properties()) { var r = See(p.Value); if (r != null) return r; } }
            return null;
        }
        static IEnumerator Go(string[] ids)
        {
            var wm = WorldManager.Instance; var st = WorldStoryStage.Active; var inner = st.Inner; st.Inner = new TimeStage(inner);
            foreach (var id in ids)
            {
                var see = See(StoryData.Script(id)); if (see == null) { s_log.AppendLine(id + ": 始まりの 状態が 無い"); continue; }
                var g = GameFlow.State; g.flags = new List<string>(); foreach (var f in see["fl"]) g.flags.Add((string)f); g.step = (int?)see["step"] ?? g.step; g.heroName = "ハル";
                foreach (var m in PartyStore.Current.Members.Select(q => q.Id).ToList()) if (m != "hero" && !see["pt"].Any(z => (string)z == m)) PartyStore.RemoveMember(m);
                foreach (var m in see["pt"]) if (!PartyStore.Current.Members.Any(q => q.Id == (string)m)) PartyStore.AddMember((string)m, 45);
                yield return wm.LoadRoutine((string)see["m"], (int)see["x"], (int)see["y"], DirUtil.Parse((string)see["dir"] ?? "down"), false); wm.GatherFollowers();
                yield return new WaitForSecondsRealtime(1f);
                s_rows.Clear(); s_v0 = float.NaN; bool done = false; void Fin(string s) { if (s == id) done = true; }
                StoryRunner.ScriptFinished += Fin; if (!StoryRunner.Start(id)) { s_log.AppendLine(id + ": 始められない"); StoryRunner.ScriptFinished -= Fin; continue; }
                float r0 = Time.realtimeSinceStartup;
                while (!done && Time.realtimeSinceStartup - r0 < 400f)
                {
                    if (StoryRoam.Active && StoryRoam.Free) { s_v0 = float.NaN; yield return StoryPlayProbe.Roam(); s_v0 = float.NaN; continue; }
                    yield return null;
                }
                StoryRunner.ScriptFinished -= Fin;
                var far = s_rows.Where(q => Mathf.Abs(q.u - q.tk) > 0.35f).ToList();
                s_log.AppendLine($"{id}: {(done ? "" : "終わらない ")}間 {s_rows.Count} / TK の 合計 {s_rows.Sum(q => q.tk):0.0}秒 Unity {s_rows.Sum(q => q.u):0.0}秒 / 0.35秒より ずれた 所 {far.Count}");
                foreach (var q in far.Take(40)) s_log.AppendLine($"  TK {q.tk:0.00} Unity {q.u:0.00} | {q.a} → {q.b}");
            }
            st.Inner = inner; Running = false;
        }
    }
}
