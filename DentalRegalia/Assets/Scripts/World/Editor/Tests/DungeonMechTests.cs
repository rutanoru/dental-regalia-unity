#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace DentalRegalia.World.Tests
{
    /// <summary>
    /// ダンジョンの仕掛け(DungeonMech)の通り抜けを 幅優先探索で確かめる(画像は読まず JSON だけ)。
    ///  - 各ダンジョン(D0〜D9・U)の入口から、届いた仕掛けを順に動かしていけば 全てのボスに必ず届く
    ///  - 扉・水門は 動かす前は その先に行けず、動かすと 新しい所へ行ける
    ///  - トロッコは 乗れば 反対側へ渡れる
    /// 通行は 実行時と同じく MechInfo.PassFor と「閉じた扉の出来事は塞ぐ」で決める。
    /// </summary>
    public class DungeonMechTests
    {
        /// <summary>魔王の 1 戦目に勝っただけでは、倒したことにしない(2 戦目に負けて戻っても、また挑める)。</summary>
        [Test]
        public void FinalBossCountsOnlyAfterSecondBattle()
        {
            var st = new SaveData();
            WorldManager.RecordBossWin(st, 8, "boss8");
            Assert.IsFalse(st.HasFlag("boss8")); Assert.IsEmpty(st.beatenBosses);
            WorldManager.RecordBossWin(st, 9, "boss9");
            Assert.IsTrue(st.HasFlag("boss8")); CollectionAssert.AreEquivalent(new[] { "8", "9" }, st.beatenBosses);
            WorldManager.RecordBossWin(st, 10, "boss10"); Assert.IsTrue(st.HasFlag("boss9"));
            WorldManager.RecordBossWin(st, 3, "boss3"); Assert.IsTrue(st.HasFlag("boss3"));
        }

        static string MapsDir => Path.Combine(Application.streamingAssetsPath, "tk", "maps");
        static Dictionary<string, MapData> s_maps;

        static Dictionary<string, MapData> Maps()
        {
            if (s_maps != null) return s_maps;
            s_maps = new Dictionary<string, MapData>();
            foreach (var f in Directory.GetFiles(MapsDir, "*.drmp"))
            {
                if (f.EndsWith(WorldMapSource.AfterSuffix + ".drmp")) continue;
                var b = File.ReadAllBytes(f);
                int len = BitConverter.ToInt32(b, 8);
                var json = Encoding.UTF8.GetString(b, 12, len);
                var m = MapData.FromJson(json, WorldAssets.TkRoot);
                if (string.IsNullOrEmpty(m.id)) m.id = Path.GetFileNameWithoutExtension(f);
                s_maps[m.id] = m;
            }
            return s_maps;
        }

        static string Group(string id)
        {
            if (id == null) return null;
            if (id.Length >= 3 && id[0] == 'D' && char.IsDigit(id[1]) && id[2] == '_') return id.Substring(0, 2);
            if (id.Length == 2 && id[0] == 'U' && char.IsDigit(id[1])) return "U";
            return null;
        }

        struct Node
        {
            public string map; public int x, y;
            public Node(string m, int x, int y) { map = m; this.x = x; this.y = y; }
            public override string ToString() => map + "(" + x + "," + y + ")";
        }

        static bool Dest(MapEventData e, out string map, out int x, out int y)
        {
            map = null; x = y = 0;
            if (e.IsTransfer) { map = e.toMap; x = e.toX; y = e.toY; return true; }
            if (e.linesByStep != null)
                for (int i = e.linesByStep.Count - 1; i >= 0; i--)
                {
                    var sl = e.linesByStep[i];
                    if (sl.hasDest && !string.IsNullOrEmpty(sl.destMap)) { map = sl.destMap; x = sl.destX; y = sl.destY; return true; }
                }
            return false;
        }

        static bool IsBoss(MapEventData e) => e.IsBoss || e.kind == "boss";

        sealed class Result
        {
            public readonly HashSet<string> seen = new HashSet<string>();
            public readonly HashSet<string> levers = new HashSet<string>();   // 届いた レバーの id
            public readonly HashSet<string> bosses = new HashSet<string>();   // 届いた ボス("map:x,y")
            public readonly HashSet<string> carts = new HashSet<string>();    // 乗った トロッコ
        }

        /// <summary>入口の群れから 幅優先で歩く。on = 動いている仕掛け、useCarts = トロッコに乗るか。</summary>
        static Result Walk(string grp, IEnumerable<Node> starts, Func<string, bool> on, bool useCarts = true)
        {
            var maps = Maps();
            var passCache = new Dictionary<string, string>();
            string PassOf(MapData m)
            {
                if (passCache.TryGetValue(m.id, out var p)) return p;
                var mi = DungeonMech.Info(m);
                p = mi != null ? mi.PassFor(m.w, on) : m.pass;
                passCache[m.id] = p;
                return p;
            }
            bool Blocking(MapEventData e)
            {
                var mk = e.raw?.Obj("mech");
                if (mk != null && mk.Str("type") == "gate") return !on(mk.Str("id"));
                if (!string.IsNullOrEmpty(e.condFlag)) return false;   // 旗が立つまで 居ない
                return e.block;
            }
            var r = new Result();
            var q = new Queue<Node>();
            void Push(Node n) { if (r.seen.Add(n.ToString())) q.Enqueue(n); }
            foreach (var s in starts) Push(s);
            var dirs = new[] { new Vector2Int(0, -1), new Vector2Int(0, 1), new Vector2Int(-1, 0), new Vector2Int(1, 0) };
            while (q.Count > 0)
            {
                var n = q.Dequeue();
                if (!maps.TryGetValue(n.map, out var m)) continue;
                var mi = DungeonMech.Info(m);
                var pass = PassOf(m);
                // 立っている升の出来事(階段・出入口)で 移る
                foreach (var e in m.events)
                    if (e.x == n.x && e.y == n.y && !e.block && Dest(e, out var dm, out var dx, out var dy) && Group(dm) == grp) Push(new Node(dm, dx, dy));
                foreach (var d in dirs)
                {
                    int x = n.x + d.x, y = n.y + d.y;
                    if (!m.InBounds(x, y)) continue;
                    bool blocked = false;
                    foreach (var e in m.events)
                    {
                        if (e.x != x || e.y != y) continue;
                        var mk = e.raw?.Obj("mech");
                        if (mk != null && mk.Str("type") == "lever") r.levers.Add(mk.Str("id"));
                        if (mk != null && mk.Str("type") == "cart" && useCarts && mi != null)
                        {
                            int ci = mk.Int("cart");
                            var c = mi.carts[ci];
                            var to = mk.Str("end") == "b" ? c.a : c.b;
                            r.carts.Add(m.id + ":" + ci);
                            Push(new Node(m.id, to.landX, to.landY));
                        }
                        if (IsBoss(e)) r.bosses.Add(m.id + ":" + e.x + "," + e.y);
                        // 壁の中の扉(塞ぐ出入口)は ぶつかって移る
                        if (e.block && Dest(e, out var dm, out var dx, out var dy) && Group(dm) == grp) Push(new Node(dm, dx, dy));
                        if (Blocking(e)) blocked = true;
                    }
                    int i = y * m.w + x;
                    if (blocked || pass == null || i >= pass.Length || pass[i] != '1') continue;
                    Push(new Node(m.id, x, y));
                }
            }
            return r;
        }

        static List<Node> Entrances(string grp)
        {
            var list = new List<Node>();
            foreach (var m in Maps().Values)
            {
                if (Group(m.id) == grp) continue;
                foreach (var e in m.events)
                    if (Dest(e, out var dm, out var dx, out var dy) && Group(dm) == grp) list.Add(new Node(dm, dx, dy));
            }
            return list;
        }

        static IEnumerable<string> Groups() { for (int r = 0; r <= 9; r++) yield return "D" + r; yield return "U"; }

        static List<string> AllBosses(string grp)
        {
            var l = new List<string>();
            foreach (var m in Maps().Values) if (Group(m.id) == grp) foreach (var e in m.events) if (IsBoss(e)) l.Add(m.id + ":" + e.x + "," + e.y);
            return l;
        }

        /// <summary>届いた仕掛けを 1 つずつ動かし、動かせる物が 無くなるまで 繰り返す。動かした順を返す。</summary>
        static List<string> Solve(string grp, List<Node> starts, out Result final)
        {
            var on = new HashSet<string>();
            var order = new List<string>();
            while (true)
            {
                final = Walk(grp, starts, on.Contains);
                var next = final.levers.Where(id => !on.Contains(id)).OrderBy(x => x, StringComparer.Ordinal).FirstOrDefault();
                if (next == null) return order;
                on.Add(next); order.Add(next);
            }
        }

        [Test]
        public void EveryDungeonReachesAllBossesByActivatingInOrder()
        {
            var report = new StringBuilder();
            var fails = new List<string>();
            foreach (var grp in Groups())
            {
                var starts = Entrances(grp);
                var bosses = AllBosses(grp);
                if (starts.Count == 0) { fails.Add(grp + ": 入口が無い"); continue; }
                var order = Solve(grp, starts, out var fin);
                var missing = bosses.Where(b => !fin.bosses.Contains(b)).ToList();
                report.AppendLine(grp + ": 入口 " + starts.Count + " / 動かした順 [" + string.Join(", ", order) + "] / トロッコ " + fin.carts.Count + " / ボス " + fin.bosses.Count + "/" + bosses.Count + " / 歩けた升 " + fin.seen.Count);
                if (bosses.Count == 0) fails.Add(grp + ": ボスが無い");
                if (missing.Count > 0) fails.Add(grp + ": 届かないボス " + string.Join(",", missing));
                foreach (var m in Maps().Values.Where(mm => Group(mm.id) == grp))
                {
                    var mi = DungeonMech.Info(m);
                    if (mi == null) continue;
                    foreach (var l in mi.levers) if (!order.Contains(l.id)) fails.Add(grp + ": 届かないレバー " + m.id + " " + l.id);
                    for (int ci = 0; ci < mi.carts.Count; ci++) if (!fin.carts.Contains(m.id + ":" + ci)) fails.Add(grp + ": 乗れないトロッコ " + m.id + "#" + ci);
                }
            }
            Debug.Log("[DungeonMechTests] 到達\n" + report);
            Assert.That(fails, Is.Empty, string.Join("\n", fails) + "\n" + report);
        }

        [Test]
        public void GatesAndSluicesBlockUntilActivated()
        {
            var report = new StringBuilder();
            var fails = new List<string>();
            int checkedIds = 0;
            foreach (var grp in Groups())
            {
                var starts = Entrances(grp);
                var order = Solve(grp, starts, out _);
                for (int k = 0; k < order.Count; k++)
                {
                    var id = order[k];
                    var before = new HashSet<string>(order.Take(k));
                    var after = new HashSet<string>(order.Take(k + 1));
                    var rb = Walk(grp, starts, before.Contains);
                    var ra = Walk(grp, starts, after.Contains);
                    var gained = ra.seen.Where(s => !rb.seen.Contains(s)).ToList();
                    foreach (var m in Maps().Values.Where(mm => Group(mm.id) == grp))
                    {
                        var mi = DungeonMech.Info(m);
                        if (mi == null) continue;
                        foreach (var g in mi.gates.Where(g => g.id == id))
                        {
                            checkedIds++;
                            string cell = new Node(m.id, g.x, g.y).ToString();
                            if (rb.seen.Contains(cell)) fails.Add(m.id + " " + id + ": 開ける前に 扉の升 " + cell + " に入れる");
                            if (!ra.seen.Contains(cell)) fails.Add(m.id + " " + id + ": 開けても 扉の升 " + cell + " を通れない");
                        }
                        foreach (var f in mi.floods.Where(f => f.id == id))
                        {
                            checkedIds++;
                            int wetBefore = f.tiles.Count(t => rb.seen.Contains(new Node(m.id, t.x, t.y).ToString()));
                            int dryAfter = f.tiles.Count(t => ra.seen.Contains(new Node(m.id, t.x, t.y).ToString()));
                            if (wetBefore > 0) fails.Add(m.id + " " + id + ": 水を抜く前に 水盤へ " + wetBefore + " 升 入れる");
                            if (dryAfter == 0) fails.Add(m.id + " " + id + ": 水を抜いても 水盤に 入れない");
                            report.AppendLine("  " + m.id + " 水門 " + id + ": 抜いた後に歩ける水盤 " + dryAfter + "/" + f.tiles.Count);
                        }
                    }
                    if (gained.Count == 0) fails.Add(grp + " " + id + ": 動かしても 新しく行ける所が 無い");
                    var newBoss = ra.bosses.Where(b => !rb.bosses.Contains(b)).ToList();
                    report.AppendLine(grp + " " + id + ": 動かす前 " + rb.seen.Count + " 升 → 後 " + ra.seen.Count + " 升(+" + gained.Count + ")" + (newBoss.Count > 0 ? " このとき届いたボス " + string.Join(",", newBoss) : ""));
                }
                var withCart = Walk(grp, starts, order.Contains, true);
                if (withCart.carts.Count > 0)
                {
                    var noCart = Walk(grp, starts, order.Contains, false);
                    report.AppendLine(grp + " トロッコ: 乗らない " + noCart.seen.Count + " 升 / 乗る " + withCart.seen.Count + " 升、ボス " + noCart.bosses.Count + " → " + withCart.bosses.Count);
                    if (withCart.seen.Count <= noCart.seen.Count) fails.Add(grp + ": トロッコに乗っても 新しい所へ 行けない");
                }
            }
            Debug.Log("[DungeonMechTests] 閉じた扉\n" + report);
            Assert.That(checkedIds, Is.GreaterThanOrEqualTo(14), "確かめた扉・水門の数\n" + report);
            Assert.That(fails, Is.Empty, string.Join("\n", fails) + "\n" + report);
        }

        [Test]
        public void MechDataIsComplete()
        {
            var fails = new List<string>();
            var want = new Dictionary<string, string>
            {
                { "D2_1", "gate:tomb_gate" }, { "D3_1", "cart" }, { "D4_1", "flood:temple_sluice" }, { "D5_3", "gate:ice_bell" },
                { "D8_0", "gate:castle_gate" }, { "D8_3", "gate:castle_cell" }, { "D9_3", "gate:tower_q1" }, { "D9_4", "gate:tower_l1" },
                { "D9_5", "gate:tower_q2" }, { "U0", "gate:ura_b1" }, { "U3", "gate:ura_q1" },
            };
            foreach (var kv in want)
            {
                Assert.That(Maps().TryGetValue(kv.Key, out var m), Is.True, kv.Key);
                var mi = DungeonMech.Info(m);
                if (mi == null) { fails.Add(kv.Key + ": mech が無い"); continue; }
                var p = kv.Value.Split(':');
                if (p[0] == "gate" && !mi.gates.Any(g => g.id == p[1])) fails.Add(kv.Key + ": 扉 " + p[1] + " が無い");
                if (p[0] == "flood" && !mi.floods.Any(f => f.id == p[1] && f.tiles.Count > 0 && f.patch.width > 0)) fails.Add(kv.Key + ": 水門 " + p[1] + " が無い");
                if (p[0] == "cart" && !mi.carts.Any(c => c.path.Count > 2)) fails.Add(kv.Key + ": トロッコの道が無い");
                foreach (var g in mi.gates)
                {
                    if (!mi.levers.Any(l => l.id == g.id)) fails.Add(kv.Key + ": 扉 " + g.id + " を開けるレバーが無い");
                    if (!mi.sprites.ContainsKey(g.sprClosed ?? "") || !mi.sprites.ContainsKey(g.sprOpen ?? "")) fails.Add(kv.Key + ": 扉 " + g.id + " の絵が無い");
                }
                foreach (var l in mi.levers)
                {
                    if (!mi.sprites.ContainsKey(l.sprOff ?? "") || !mi.sprites.ContainsKey(l.sprOn ?? "")) fails.Add(kv.Key + ": レバー " + l.id + " の絵が無い");
                    if (!m.events.Any(e => e.x == l.x && e.y == l.y && e.raw?.Obj("mech") != null)) fails.Add(kv.Key + ": レバー " + l.id + " の出来事が無い");
                }
                foreach (var c in mi.carts)
                    foreach (var d in new[] { "left", "right", "up", "down" })
                        if (!mi.sprites.ContainsKey("cart_" + d) || !mi.sprites.ContainsKey("cart_" + d + "_ride")) fails.Add(kv.Key + ": トロッコの絵 " + d + " が無い");
                bool quizMap = kv.Key == "D9_3" || kv.Key == "D9_5" || kv.Key == "U3";
                if (quizMap != mi.levers.Any(l => l.quiz)) fails.Add(kv.Key + ": 問いの有無が違う");
            }
            Assert.That(fails, Is.Empty, string.Join("\n", fails));
        }
    }
}
#endif
