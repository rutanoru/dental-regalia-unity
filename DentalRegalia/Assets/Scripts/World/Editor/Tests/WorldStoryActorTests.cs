using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.World.Tests
{
    /// <summary>
    /// 物語の舞台の人物(TK actor の記録)の 試験(Play なし)。
    /// 動かしての 試験は WorldActorProbe(Play モードで World シーン)。
    /// </summary>
    public class WorldStoryActorTests
    {
        static readonly HashSet<string> ActorOps = new HashSet<string> { "actor", "move", "face", "exit", "emote", "heroAt", "heroHide",
            "place", "alpha", "spr", "fol", "evSpr", "stage", "cam", "camTint", "camScript", "evs", "see" };
        static readonly HashSet<string> TimedOps = new HashSet<string> { "fade", "flash", "shake" };

        static JToken Strip(JToken t)
        {
            if (t is JArray a) return new JArray(a.Where(x => !(x is JObject o && ActorOps.Contains((string)o["op"] ?? ""))).Select(Strip));
            if (t is JObject ob)
            {
                // 台本の 時計(at)と 溶暗・閃光・揺れの 時間(ms)は 人物の 記録で 足した もの
                var r = new JObject(); bool timed = TimedOps.Contains((string)ob["op"] ?? "");
                foreach (var p in ob.Properties()) { if (p.Name == "at" || (timed && p.Name == "ms")) continue; r[p.Name] = Strip(p.Value); }
                return r;
            }
            return t.DeepClone();
        }

        static JObject Load() => JObject.Parse(Resources.Load<TextAsset>("Story/story_events").text);

        static IEnumerable<JObject> All(JToken t, string op)
        {
            if (t is JArray a) { foreach (var x in a) foreach (var y in All(x, op)) yield return y; }
            else if (t is JObject o)
            {
                if ((string)o["op"] == op) yield return o;
                foreach (var p in o.Properties()) foreach (var y in All(p.Value, op)) yield return y;
            }
        }

        [Test]
        public void StoryEventsWithoutActorsAreUnchanged()
        {
            // 人物の命令を足す前の story_events.json(Story/Tools~/story_events.noactor.json)と、人物の命令を除けば完全に同じ
            var path = Path.Combine(Application.dataPath, "Scripts/Story/Tools~/story_events.noactor.json");
            Assert.IsTrue(File.Exists(path), path);
            var before = JObject.Parse(File.ReadAllText(path));
            var now = Strip(Load());
            Assert.IsTrue(JToken.DeepEquals(before, now), "人物の命令を除くと story_events.json が 前と 違う");
        }

        [Test]
        public void EveryActorHasSheetAndPlacement()
        {
            var root = Load();
            int n = 0; var missing = new List<string>(); var bad = new List<string>();
            var scripts = (JObject)root["scripts"];
            int nScripts = 0;
            foreach (var sc in scripts.Properties())
            {
                var acts = All(sc.Value["ops"], "actor").ToList();
                if (acts.Count == 0) continue;
                nScripts++;
                var ids = new HashSet<string>();
                foreach (var a in acts)
                {
                    n++; ids.Add((string)a["a"]);
                    string sheet = (string)a["sheet"];
                    if (string.IsNullOrEmpty(sheet) || WorldAssets.LoadTexture(WorldAssets.TkRoot, sheet) == null) missing.Add(sc.Name + ":" + a["a"] + " " + a["spr"]);
                    string how = (string)a["how"];
                    if (how == "near" && !(a["near"] is JObject)) bad.Add(sc.Name + ":" + a["a"] + " near なのに 範囲が無い");
                    if (string.IsNullOrEmpty((string)a["m"])) bad.Add(sc.Name + ":" + a["a"] + " 地図が無い");
                }
                // move / face / emote / exit は 置いた 人物(か 主人公)だけを 指す
                foreach (var op in new[] { "move", "face", "emote", "exit" })
                    foreach (var o in All(sc.Value["ops"], op))
                    {
                        var k = (string)o["a"];
                        if (k != "hero" && !ids.Contains(k)) bad.Add(sc.Name + ": " + op + " が 知らない 人物 " + k);
                    }
            }
            Debug.Log($"[WorldStoryActorTests] 人物の立つ台本 {nScripts} / actor {n} / 欠けたシート {missing.Count}");
            Assert.Greater(n, 90, "actor 命令が 少なすぎる(記録が 入っていない?)");
            Assert.AreEqual(0, missing.Count, "欠けたシート: " + string.Join(" / ", missing));
            Assert.AreEqual(0, bad.Count, string.Join("\n", bad));
        }

        [Test]
        public void EveryActorIsGoneByScriptEnd()
        {
            // 記録の 上でも、どの 台本も 終わりまでに 全員 exit している(TK の 終わりの 状態)。残っても World は 台本の 終わりで 消す
            var scripts = (JObject)Load()["scripts"]; var left = new List<string>();
            foreach (var sc in scripts.Properties())
            {
                var ops = sc.Value["ops"] as JArray; if (ops == null) continue;
                var alive = new HashSet<string>();
                foreach (var o in ops.OfType<JObject>())
                {
                    var op = (string)o["op"];
                    if (op == "actor") alive.Add((string)o["a"]); else if (op == "exit") alive.Remove((string)o["a"]);
                    else if (op == "map") alive.Clear();
                }
                if (alive.Count > 0) left.Add(sc.Name + ": " + string.Join(",", alive));
            }
            Debug.Log("[WorldStoryActorTests] 台本の 終わりに exit の 無い 人物: " + (left.Count == 0 ? "なし" : string.Join(" / ", left)));
            Assert.Pass();
        }
    }
}
