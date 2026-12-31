using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using DentalRegalia.World;

namespace DentalRegalia.Battle
{
    /// <summary>
    /// 通しの検査が 画面を 読むための 口。読むだけで、遊びの 中身は 何も 変えない(動かすのは 検査の 側の 鍵盤だけ)。
    /// ページの URL に #probe が 付いた 時だけ 作られる。SendMessage("ProbeLook", "Look", "x y" か "") → [Look] で 始まる 1 行の JSON。
    /// </summary>
    public class ProbeLook : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Application.absoluteURL == null || Application.absoluteURL.IndexOf("#probe", StringComparison.Ordinal) < 0) return;
            var go = new GameObject("ProbeLook"); DontDestroyOnLoad(go); go.AddComponent<ProbeLook>();
        }

        public void Look(string arg) { try { Debug.Log("[Look] " + Read(arg)); } catch (Exception e) { Debug.LogError("[Look] " + e); } }

        /// <summary>"" = 画面だけ、"x y" = そこまでの 歩き方も、"t" = 出ている 字も、"g 品名" = だれに 何の 得が あるか。</summary>
        public static string Read(string arg)
        {
            var o = new JObject(); var s = GameFlow.State; var w = WorldManager.Instance; var a = (arg ?? "").Split(new[] { ' ' }, 2);
            string scene = SceneManager.GetActiveScene().name;
            bool world = w != null && w.Current != null && w.player != null && scene == "World";
            o["scene"] = scene; o["step"] = s.step; o["flags"] = new JArray(s.flags); o["map"] = world ? w.Current.id : ""; o["kind"] = world ? w.Current.kind : "";
            o["free"] = world && !w.Busy && !UIModal.AnyOpen && !GameFlow.IsTransitioning;
            if (world)
            {
                var c = w.player.Cell; o["x"] = c.x; o["y"] = c.y; o["face"] = w.player.Facing.ToString(); o["enc"] = w.HasEncounter && w.encountersEnabled;
                if (a.Length == 2 && int.TryParse(a[0], out int gx) && int.TryParse(a[1], out int gy)) { o["path"] = Path(w, c, new Vector2Int(gx, gy), out bool adj); o["adj"] = adj; }
            }
            var party = PartyStore.Current; o["gold"] = party.Gold;
            o["party"] = new JArray(party.Members.Select(m => new JObject { ["id"] = m.Id, ["name"] = party.Name(m), ["lv"] = m.Lv, ["hp"] = m.Hp, ["mhp"] = party.Mhp(m), ["mp"] = m.Mp, ["mmp"] = party.Mmp(m), ["tac"] = party.TacOf(m) }));
            o["talk"] = DialogueService.IsOpen; o["choice"] = ChoiceService.IsOpen;
            var lists = new JArray();
            foreach (var l in FindObjectsByType<MenuList>())
            {
                if (!l.IsOpen || !l.isActiveAndEnabled) continue;
                var rows = new JArray(); var content = l.transform.Find("Content");
                if (content != null)
                    foreach (Transform r in content)
                        if (r.gameObject.activeSelf && rows.Count < l.Count) rows.Add(string.Join(" ", r.GetComponentsInChildren<TextMeshProUGUI>().Where(t => !string.IsNullOrEmpty(t.text)).Select(t => (t.alpha < 0.9f ? "×" : "") + Plain(t.text))));
                lists.Add(new JObject { ["cur"] = l.Cursor, ["cols"] = l.Columns, ["n"] = l.Count, ["rows"] = rows });
            }
            o["lists"] = lists;
            foreach (var q in FindObjectsByType<BattleQuizView>())
                if (q.IsOpen && q.Question != null) o["quiz"] = new JObject { ["id"] = q.Question.id, ["n"] = q.Question.c.Length, ["done"] = q.Answered, ["ans"] = new JArray(q.Question.a.Select(k => q.IndexOf(k))) };
            int h = 17; var sb = new StringBuilder(); bool all = a[0] == "t";
            foreach (var t in FindObjectsByType<TextMeshProUGUI>())
            {
                if (!t.isActiveAndEnabled || string.IsNullOrEmpty(t.text)) continue;
                foreach (char ch in t.text) h ^= ch * 31 + t.text.Length;   // 並び順に よらない 印
                h ^= t.maxVisibleCharacters < 9999 ? t.maxVisibleCharacters << 16 : 0;
                if (all && sb.Length < 4000) sb.Append(Plain(t.text)).Append('|');
                else if (!all && t.GetComponentInParent<DialogueWindow>() != null && sb.Length < 400) sb.Append(Plain(t.text)).Append('|');
            }
            o["h"] = h; o["text"] = sb.ToString();
            var bv = scene == "Battle" ? BattleView.Current : null;
            if (bv != null && bv.System != null && bv.System.En != null)
            {
                o["turn"] = bv.System.Turn;
                o["foes"] = new JArray(bv.System.En.Select(e => new JObject { ["name"] = e.Name, ["hp"] = e.Hp, ["boss"] = e.Def != null && e.Def.Boss }));
            }
            if (a[0] == "g" && a.Length == 2)
            {
                var id = PartyStore.Data.Equips.Keys.FirstOrDefault(k => party.ItemName(k) == a[1]);
                var g = new JObject(); if (id != null) foreach (var m in party.Members) if (party.CanEquip(m, id)) g[party.Name(m)] = GameMenu.EqGain(m, id);
                o["gain"] = g;
            }
            o["roam"] = Story.StoryRoam.Active; o["goal"] = Story.StoryRoam.Goal ?? GoalInfo.Text();
            if (a[0] == "n" && world) o["npcs"] = new JArray(w.Npcs.Where(n => n != null && n.Active && (n.Data.npc || HasRoam(n) || n.IsChest)).Select(n => new JObject { ["x"] = n.Cell.x, ["y"] = n.Cell.y, ["roam"] = HasRoam(n), ["chest"] = n.IsChest, ["open"] = n.IsOpenedChest() }));
            if (a[0] == "n" && world && Story.StoryRoam.Active)
            {
                // 場面の 途中で 歩く 所:踏む 所(まだの もの)と、出来事の 無い 出口の マス
                var ex = new JArray(); for (int y = 0; y < w.Current.h; y++) for (int x = 0; x < w.Current.w; x++)
                    { var n = w.Current.TileName(x, y); if (n == "TEXIT" || n == "DOOR" || n == "MAT" || n == "STAIRD" || n == "STAIRU") ex.Add(new JArray(x, y)); }
                o["exits"] = ex; o["zones"] = Zones();
            }
            if (a[0] == "ml") o["ml"] = new JArray(PartyStore.Data.Bosses.Select(b => b.Ml));
            return o.ToString(Newtonsoft.Json.Formatting.None);
        }

        static bool HasRoam(WorldNpc n) => n.Data.raw != null && n.Data.raw.ContainsKey("roam");
        static JArray Zones()
        {
            const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static; var r = new JArray(); var t = typeof(Story.StoryRoam);
            var z = t.GetField("s_zones", F)?.GetValue(null) as JArray; var hit = t.GetField("s_hit", F)?.GetValue(null) as bool[];
            if (z != null) for (int i = 0; i < z.Count; i++) if (hit == null || i >= hit.Length || !hit[i]) r.Add(new JArray((int)z[i]["x0"], (int)z[i]["y0"], (int)z[i]["x1"], (int)z[i]["y1"]));
            return r;
        }
        static string Plain(string t) => System.Text.RegularExpressions.Regex.Replace(t, "<[^>]*>", "").Replace("\n", "/");

        /// <summary>いま 歩ける 道(UDLR の 並び)。adj = 目的の 1 つ 手前まで(そこを 向いて 決定)。届かなければ null。</summary>
        static string Path(WorldManager w, Vector2Int s, Vector2Int goal, out bool adj)
        {
            int W = w.Current.w, H = w.Current.h; bool open = w.CanEnter(goal.x, goal.y, null); adj = !open;
            var avoid = new HashSet<int>(); foreach (var e in w.Current.events) if ((e.onTouch || e.IsTransfer) && w.EventVisible(e, w.Current)) avoid.Add(e.y * W + e.x);
            var from = new Dictionary<int, (int k, char d)> { [s.y * W + s.x] = (-1, ' ') }; var q = new Queue<Vector2Int>(); q.Enqueue(s); int best = -1; char last = ' ';
            var dirs = new[] { ('D', Dir.Down), ('L', Dir.Left), ('R', Dir.Right), ('U', Dir.Up) };
            while (q.Count > 0 && best < 0)
            {
                var c = q.Dequeue(); int ck = c.y * W + c.x;
                if (open && c == goal) { best = ck; break; }
                foreach (var (ch, d) in dirs)
                {
                    var n = c + DirUtil.Delta(d); int k = n.y * W + n.x;
                    if (!open && n == goal) { best = ck; last = ch; break; }
                    if (n.x < 0 || n.y < 0 || n.x >= W || n.y >= H || from.ContainsKey(k) || (n != goal && avoid.Contains(k)) || !w.CanEnter(n.x, n.y, null)) continue;
                    from[k] = (ck, ch); q.Enqueue(n);
                }
            }
            if (best < 0) return null;
            var sb = new StringBuilder(); if (!open) sb.Append(last);
            for (int k = best; from[k].k >= 0; k = from[k].k) sb.Insert(0, from[k].d);
            return sb.ToString();
        }
    }
}
