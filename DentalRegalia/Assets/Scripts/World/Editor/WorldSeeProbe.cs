using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DentalRegalia.Battle;
using DentalRegalia.Story;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.World.EditorTools
{
    /// <summary>
    /// 「その時に 見えている 人」の 突き合わせ(Play モードで World シーンを開いて script eval から呼ぶ)。
    ///   WorldSeeProbe.Start();  …  return WorldSeeProbe.Status;
    /// story_events.json の 全ての 台本を、TK で 記録した 最初の see(地図・主人公の 位置・旗・段階・仲間)から 流し、
    /// 文(say)の たびに TK の see(見えていた 台本の 人物・地図の 出来事・後ろの 仲間・主人公の 隠れ)と
    /// Unity で 見えている 人を 比べる。同じ 人が 二人 / いるはずの 人が いない / いないはずの 人が いる を 数える。
    /// </summary>
    public static class WorldSeeProbe
    {
        public static bool Running { get; private set; }
        static readonly StringBuilder s_rep = new StringBuilder();
        public static string Status => (Running ? "RUNNING\n" : "DONE\n") + s_rep;
        public static int Fails { get; private set; }
        static readonly HashSet<string> NotPerson = new HashSet<string> { "chest", "barrier", "glow", "crown" };

        sealed class ProbeStage : IStoryStage
        {
            readonly WorldManager m_w; public System.Action OnSay;
            public ProbeStage(WorldManager w) { m_w = w; }
            public IEnumerator Say(string[] pages) { OnSay?.Invoke(); yield break; }
            public IEnumerator Narrate(string text) { OnSay?.Invoke(); yield break; }
            public IEnumerator Ask(string q, string[] o, int c, int[] r) { OnSay?.Invoke(); r[0] = 0; yield break; }
            public IEnumerator Curtain(bool on) { yield break; }
            public IEnumerator Transfer(string map, int x, int y, string dir) { yield return m_w.LoadRoutine(map, x, y, DirUtil.Parse(dir ?? "down"), false); }
            public IEnumerator Battle(EncounterRequest req, bool[] r)
            {
                r[0] = true;
                if (req.isBoss) foreach (var n in m_w.Npcs) if (n != null && n.Data != null && n.Data.IsBoss) n.SetActive(false);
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

        static JObject FirstSee(JToken t)
        {
            if (t is JArray a) { foreach (var x in a) { var r = FirstSee(x); if (r != null) return r; } return null; }
            if (t is JObject o)
            {
                if ((string)o["op"] == "see" && o["fl"] != null) return o;
                foreach (var p in o.Properties()) if (p.Value is JArray) { var r = FirstSee(p.Value); if (r != null) return r; }
            }
            return null;
        }
        static void SheetsOfActors(JToken t, Dictionary<string, string> d)
        {
            if (t is JArray a) { foreach (var x in a) SheetsOfActors(x, d); return; }
            if (t is JObject o)
            {
                if ((string)o["op"] == "actor" && o["a"] != null) d[(string)o["a"]] = (string)o["sheet"];
                foreach (var p in o.Properties()) if (p.Value is JArray) SheetsOfActors(p.Value, d);
            }
        }
        static string Norm(string sheet) => string.IsNullOrEmpty(sheet) ? "?" : sheet.Replace("chars/kid_", "chars/party_");

        static IEnumerator Run(WorldManager wm, string only)
        {
            var root = JObject.Parse(Resources.Load<TextAsset>("Story/story_events").text);
            var scripts = (JObject)root["scripts"];
            var stage = WorldStoryStage.Active;
            if (stage == null) { Fails++; s_rep.AppendLine("NG WorldStoryStage が入っていない"); Running = false; yield break; }
            var inner0 = stage.Inner; var probe = new ProbeStage(wm);
            var map0 = wm.Current != null ? wm.Current.id : "T0"; var cell0 = wm.player.Cell;
            string state0 = JsonUtility.ToJson(GameFlow.State);
            { float tw = Time.realtimeSinceStartup; while (StoryRunner.IsRunning && Time.realtimeSinceStartup - tw < 60f) { if (ChoiceService.IsOpen) WorldInput.PressPadConfirm(); else DialogueService.CloseImmediate(); for (int k = 0; k < 6; k++) yield return null; } }
            stage.Inner = probe;
            int nScripts = 0, nSays = 0, nNoSee = 0, nOkScripts = 0;
            var noSee = new List<string>();
            foreach (var p in scripts.Properties())
            {
                string id = p.Name;
                if (only != null && !only.Split(',').Contains(id)) continue;
                var ops = (JArray)p.Value["ops"];
                var see0 = FirstSee(ops);
                if (see0 == null) { nNoSee++; noSee.Add(id); continue; }
                var actSheets = new Dictionary<string, string>(); SheetsOfActors(ops, actSheets);
                // 状態を TK の その時に(旗・段階・仲間)
                JsonUtility.FromJsonOverwrite(state0, GameFlow.State);
                var st = GameFlow.State; st.flags = new List<string>();
                foreach (var f in see0["fl"]) st.flags.Add((string)f);
                st.step = (int?)see0["step"] ?? st.step;
                SetParty(see0["pt"] as JArray ?? see0["f"] as JArray);
                string m = (string)see0["m"];
                if (!string.IsNullOrEmpty(m) && m != WorldVoidStage.Id) yield return wm.LoadRoutine(m, (int)see0["x"], (int)see0["y"], DirUtil.Parse((string)see0["dir"] ?? "down"), false);
                wm.GatherFollowers();
                var bad = new List<string>(); int says = 0;
                probe.OnSay = () =>
                {
                    says++;
                    var tk = stage.TkSee; if (tk == null || tk["m"] == null || tk["m"].Type == JTokenType.Null) return;   // TK の 地図が まだ 無い(題名の 画面)
                    if ((string)tk["m"] != (wm.Current != null ? wm.Current.id : null) && !stage.InVoid) { bad.Add($"地図が違う TK {tk["m"]} / Unity {wm.Current?.id}"); return; }
                    Compare(wm, stage, tk, actSheets, bad);
                };
                WorldStoryStage.ForceInstant = true;
                bool done = false; StoryRunner.ScriptFinished += OnFin;
                void OnFin(string s) { if (s == id) done = true; }
                float t0 = Time.realtimeSinceStartup;
                if (!StoryRunner.Start(id)) { StoryRunner.ScriptFinished -= OnFin; Fails++; s_rep.AppendLine("NG " + id + ": 始められない"); continue; }
                while (!done && Time.realtimeSinceStartup - t0 < 120f) yield return null;
                StoryRunner.ScriptFinished -= OnFin;
                WorldStoryStage.ForceInstant = false;
                probe.OnSay = null;
                if (!done) { Fails++; s_rep.AppendLine("NG " + id + ": 120 秒で 終わらない"); continue; }
                yield return null;
                nScripts++; nSays += says;
                var uniq = bad.Distinct().ToList();
                if (uniq.Count == 0) { nOkScripts++; continue; }
                Fails += uniq.Count;
                foreach (var b in uniq.Take(8)) s_rep.AppendLine($"NG {id}: {b}");
                if (uniq.Count > 8) s_rep.AppendLine($"NG {id}: ほか {uniq.Count - 8}");
            }
            stage.Inner = inner0;
            JsonUtility.FromJsonOverwrite(state0, GameFlow.State);
            try { PartyStore.Reload(); } catch { }
            yield return wm.LoadRoutine(map0, cell0.x, cell0.y, Dir.Down, false);
            s_rep.AppendLine($"台本 {nScripts}(see の 無い 台本 {nNoSee}: {string.Join(" ", noSee)}) / 比べた 文 {nSays} / 全て 合った 台本 {nOkScripts} / NG {Fails}");
            Running = false;
        }

        static void SetParty(JArray fol)
        {
            try
            {
                var p = PartyStore.Current; if (p == null) return;
                var want = new List<string> { "hero" };
                if (fol != null) foreach (var f in fol) if ((string)f != "hero") want.Add((string)f);
                foreach (var mm in p.Members.ToList()) if (mm != null && !want.Contains(mm.Id)) PartyStore.RemoveMember(mm.Id);
                foreach (var w in want) if (!p.Members.Any(mm => mm != null && mm.Id == w)) PartyStore.AddMember(w);
            }
            catch (System.Exception e) { s_rep.AppendLine("注: 仲間を 合わせられない " + e.Message); }
        }

        static void Compare(WorldManager wm, WorldStoryStage stage, JObject tk, Dictionary<string, string> actSheets, List<string> bad)
        {
            // 台本の 人物
            var ua = stage.VisibleActors();
            var uaIds = new HashSet<string>(ua.Select(kv => kv.Key));
            var tkA = new HashSet<string>((tk["a"] as JArray ?? new JArray()).Select(x => (string)x));
            foreach (var a in tkA) if (!uaIds.Contains(a)) bad.Add($"いるはずの 人物が いない {a}({actSheets.GetValueOrDefault(a)}) Unity: {stage.ActorState(a)}");
            foreach (var a in uaIds) if (!tkA.Contains(a)) bad.Add($"いないはずの 人物が いる {a}({actSheets.GetValueOrDefault(a)})");
            // 地図の 出来事(元の マスで 比べる)
            var tkEv = new Dictionary<Vector2Int, JArray>();
            foreach (JArray e in tk["ev"] as JArray ?? new JArray())
            {
                string kind = (string)e[4] ?? "";
                if (kind.StartsWith("dgGate:") || kind.StartsWith("dgLever:") || kind.StartsWith("dgCart:")) continue;   // 迷宮の 仕掛け(DungeonMech が 描く。人では ない)
                if (kind == "kin:rot") continue;   // 腐った しずく: 記録は いつも 最初の しずくを 調べ、旗の 番号だけ 枝で 変える(TK と 同じ しずくは 比べられない)
                tkEv[new Vector2Int((int)e[0], (int)e[1])] = e;
            }
            var uEv = new Dictionary<Vector2Int, WorldNpc>();
            foreach (var n in wm.Npcs)
            {
                if (n == null || n.Data == null || !n.Active || n.Character == null || !n.Character.Visible || !n.gameObject.activeInHierarchy) continue;
                if (n.IsChest || NotPerson.Contains(n.Data.sprType ?? "") || string.IsNullOrEmpty(n.Data.sprite) || n.Data.sprite == "chars/kin_rot") continue;
                uEv[n.Home] = n;
            }
            foreach (var kv in tkEv)
            {
                if (!uEv.TryGetValue(kv.Key, out var n))
                {
                    bool any = wm.Npcs.Any(q => q != null && q.Home == kv.Key);
                    bad.Add($"いるはずの 出来事が いない ({kv.Key.x},{kv.Key.y}) {kv.Value[4]}" + (any ? "" : "(Unity の 地図に その 出来事が 無い)"));
                    continue;
                }
            }
            // 台本が 動かした 出来事の 位置(歩きまわる 人の 位置は 比べない)
            if (stage.TkEvs != null && stage.TkEvs["moved"] is JArray mv)
                foreach (JArray m in mv)
                {
                    var h = new Vector2Int((int)m[0], (int)m[1]);
                    if (!uEv.TryGetValue(h, out var n)) continue;
                    if (n.Data.wander) continue;
                    var c = n.Character.Cell;
                    if (c.x != (int)m[2] || c.y != (int)m[3]) bad.Add($"動いた 出来事の 位置が 違う ({h.x},{h.y}) TK ({m[2]},{m[3]}) / Unity ({c.x},{c.y})");
                }
            foreach (var kv in uEv) if (!tkEv.ContainsKey(kv.Key)) bad.Add($"いないはずの 出来事が いる ({kv.Key.x},{kv.Key.y}) {kv.Value.Data.sprite}");
            // 後ろの 仲間
            var tkF = (tk["f"] as JArray ?? new JArray()).Select(x => (string)x).ToList();
            var uF = new List<string>();
            var fw = wm.followers;
            if (fw != null) for (int i = 0; i < fw.Members.Count && i < fw.Ids.Count; i++) if (fw.Members[i] != null && fw.Members[i].Visible) uF.Add(fw.Ids[i]);
            if (fw != null) foreach (var kv in fw.Extras) if (kv.Value != null && kv.Value.Visible) uF.Add(kv.Key);
            if (string.Join(",", tkF.OrderBy(x => x, System.StringComparer.Ordinal)) != string.Join(",", uF.OrderBy(x => x, System.StringComparer.Ordinal)))   // 控えの 人(4 人目から)も 比べる
                bad.Add($"後ろの 仲間が 違う TK [{string.Join(",", tkF)}] / Unity [{string.Join(",", uF)}](仲間 {string.Join(",", WorldBridge.PartyIds())} / 作った {string.Join(",", fw != null ? fw.Ids : new List<string>())})");
            // 主人公の 隠れ
            bool tkHid = (bool?)tk["hid"] ?? false, uHid = !wm.player.Character.Visible || wm.player.Character.Alpha <= 0.01f;
            if (tkHid != uHid) bad.Add($"主人公の 見え方が 違う TK {(tkHid ? "隠れ" : "見え")} / Unity {(uHid ? "隠れ" : "見え")}");
            // 同じ 人が 二人(Unity の 見えている シートの 数が TK より 多い)
            var uCnt = new Dictionary<string, int>(); var tCnt = new Dictionary<string, int>();
            void Add(Dictionary<string, int> d, string s) { s = Norm(s); d[s] = d.GetValueOrDefault(s) + 1; }
            foreach (var kv in ua) Add(uCnt, kv.Value);
            foreach (var n in uEv.Values) Add(uCnt, n.Data.sprite);
            foreach (var f in uF) Add(uCnt, "chars/party_" + f);
            if (!uHid) Add(uCnt, "chars/party_hero");
            foreach (var a in tkA) Add(tCnt, actSheets.GetValueOrDefault(a));
            foreach (var k in tkEv.Keys) if (uEv.TryGetValue(k, out var n)) Add(tCnt, n.Data.sprite);
            foreach (var f in tkF) Add(tCnt, "chars/party_" + f);
            if (!tkHid) Add(tCnt, "chars/party_hero");
            foreach (var kv in uCnt) if (kv.Value >= 2 && kv.Value > tCnt.GetValueOrDefault(kv.Key)) bad.Add($"同じ 人が {kv.Value} 人 {kv.Key}(TK {tCnt.GetValueOrDefault(kv.Key)})");
        }
    }
}
