// 作戦(battle.js 484-646)の 照合。TK を 動かして 取った Fixtures/tk_tactics.json(capture_tk_tactics.js)の
//  270 の 状態 × 6 の 作戦 で、仲間ごとに TK の tacDecide / tacWantsGuard と C# の TacDecide / TacWantsGuard が 同じ 行動を 選ぶか。
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace DentalRegalia.Battle.Tests
{
    public class BattleTacticsTests
    {
        static BattleData D => BattleData.LoadDefault();

        static BattleParty MakeParty(BattleData d, JObject S, JObject eqOv)
        {
            var p = new BattleParty(d);
            foreach (var id in ((JArray)S["party"]).Select(x => (string)x))
            {
                var mj = (JObject)S["mem"][id];
                var m = new PartyMember { Id = id, Lv = (int)mj["lv"], Exp = (long?)mj["exp"] ?? 0 };
                foreach (var kv in (JObject)mj["eq"]) m.Eq[kv.Key] = kv.Value.Type == JTokenType.String ? (string)kv.Value : null;
                if (mj["seed"] is JObject sd) foreach (var kv in sd) m.Seed[kv.Key] = (int)kv.Value;
                if (eqOv != null && eqOv[id] is JObject ov) foreach (var kv in ov) m.Eq[kv.Key] = (string)kv.Value;
                p.Members.Add(m);
            }
            if (S["kz"] is JObject kz) p.Kz = (JObject)kz.DeepClone();
            if (S["bond"] is JObject bd) p.Bond = (JObject)bd.DeepClone();
            return p;
        }

        static string Describe(BattleCommand c, List<Enemy> en)
        {
            string t = c.TargetGroup != null ? "g" + string.Join(",", c.TargetGroup.Select(e => en.IndexOf(e)))
                : c.TargetEnemy != null ? "e" + en.IndexOf(c.TargetEnemy)
                : c.TargetAlly != null ? "a" + c.TargetAlly.Id : "-";
            return c.Type.ToString().ToLowerInvariant() + ":" + (c.Id ?? "") + ":" + t;
        }
        static string Describe(JObject x)
        {
            var t = x["t"] as JObject;
            string ts = t == null ? "-" : t["g"] != null ? "g" + string.Join(",", ((JArray)t["g"]).Select(v => (int)v)) : t["e"] != null ? "e" + (int)t["e"] : "a" + (string)t["a"];
            return (string)x["type"] + ":" + ((string)x["id"] ?? "") + ":" + ts;
        }

        [Test]
        public void TacDecide_MatchesTk()
        {
            var d = D;
            var fx = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "Tests/Battle/Fixtures/tk_tactics.json")));
            var snaps = (JArray)fx["snaps"]; var states = (JArray)fx["states"];
            Assert.GreaterOrEqual(states.Count, 200);
            int n = 0, bad = 0; var msg = new List<string>(); var kinds = new HashSet<string>();
            foreach (JObject st in states)
            {
                var sn = (JObject)snaps[(int)st["snap"]];
                var p = MakeParty(d, (JObject)sn["S"], st["eq"] as JObject);
                foreach (var kv in (JObject)st["items"]) p.Items[kv.Key] = (int)kv.Value;
                foreach (JObject mj in (JArray)st["mem"])
                {
                    var m = p.Members.First(x => x.Id == (string)mj["id"]);
                    m.Hp = (int)mj["hp"]; m.Mp = (int)mj["mp"]; m.BufAtk = (int)mj["ba"]; m.BufDef = (int)mj["bd"];
                    foreach (var kv in (JObject)mj["st"]) m.St.Set(kv.Key, (int)kv.Value);
                }
                var en = new List<Enemy>();
                foreach (JObject ej in (JArray)st["en"])
                {
                    var e = new Enemy
                    {
                        Def = d.FindMonster((string)ej["dn"]) ?? new MonsterDef { Name = (string)ej["dn"] }, Role = (string)ej["role"], Mini = (bool)ej["mini"], MagM = (double)ej["magM"], Name = (string)ej["n"], Hp = (int)ej["hp"], MHp = (int)ej["mhp"], Mp = (int)ej["mp"], Atk = (int)ej["atk"], Df = (int)ej["df"],
                        BufAtk = (int)ej["ba"], BufDef = (int)ej["bd"], Boss = (bool)ej["boss"], Metal = (bool)ej["metal"], Weak = (string)ej["weak"], Resist = (string)ej["resist"], Alive = (bool)ej["alive"]
                    };
                    foreach (var kv in (JObject)ej["st"]) e.St.Set(kv.Key, (int)kv.Value);
                    en.Add(e);
                }
                var sys = new BattleSystem(d, p, en, new BattleOptions { Region = (int)st["r"], Boss = (bool)st["boss"], Diff = (string)sn["diff"] }, new SystemBattleRandom(1));
                for (int i = 0; i < en.Count; i++) { var ej = (JObject)st["en"][i]; en[i].HolyLock = (bool)ej["hl"]; en[i].PoreUntil = (int)ej["pu"]; }
                p.Wk.Clear(); foreach (var w in (JArray)st["wk"]) p.Wk.Add((string)w); p.NoUse.Clear(); foreach (var w in (JArray)st["nouse"]) p.NoUse.Add((string)w);
                sys.Turn = (int)st["turn"]; sys.Kt = (int)st["kt"]; sys.MaxHit = (int)st["maxHit"];
                sys.Resv.Clear(); foreach (var kv in (JObject)st["resv"]) sys.Resv[kv.Key] = (int)kv.Value;
                foreach (var m in p.Members) p.SetTac(m.Id, "bal"); n++; if (sys.KtAutoHold() != (bool)st["hold"]) { bad++; msg.Add($"state{states.IndexOf(st)} 言霊を ためるか"); }
                foreach (var tp in (JObject)st["dec"])
                {
                    p.Tac.Clear(); foreach (var m in p.Members) p.SetTac(m.Id, tp.Key);
                    foreach (var mv in (JObject)tp.Value)
                    {
                        var m = p.Members.First(x => x.Id == mv.Key); var x0 = (JObject)mv.Value;
                        string want = Describe(x0) + (((bool)x0["guard"]) ? " guard" : "");
                        string got = Describe(sys.TacDecide(m), en) + (sys.TacWantsGuard(m) ? " guard" : "");
                        n++; kinds.Add(tp.Key + ":" + (string)x0["type"]);
                        if (want != got) { bad++; if (msg.Count < 25) msg.Add($"state{states.IndexOf(st)} r{st["r"]} {tp.Key} {m.Id}: TK {want} / C# {got}"); }
                    }
                }
            }
            Debug.Log($"[作戦] 照合 {n} 件 ちがい {bad}(種類 {kinds.Count})\n" + string.Join("\n", msg));
            Assert.AreEqual(0, bad, string.Join("\n", msg));
            Assert.Greater(n, 6 * 200);
        }

        [Test]
        public void Tactics_SaveRoundTrip_OldSaveIsManual()
        {
            var d = D;
            var p = PartySave.NewGame(d, "テスト"); p.JoinParty("masha", 5);
            Assert.AreEqual("man", p.TacOf(p.Members[0]));
            p.SetTac("hero", "life"); p.SetTac("masha", "all"); p.SetTac("masha", "man");
            var q = PartySave.FromJson(d, PartySave.ToJson(p), "テスト", 0, out _);
            Assert.AreEqual("life", q.TacOf(q.Member("hero")));
            Assert.AreEqual("man", q.TacOf(q.Member("masha")));
            Assert.IsFalse(q.Tac.ContainsKey("masha"));
            // 作戦の 無い 古い 記録 → 全員 めいれいさせろ
            var o = JObject.Parse(PartySave.ToJson(p)); o.Remove("tac");
            var r = PartySave.FromJson(d, o.ToString(), "テスト", 0, out _);
            Assert.IsTrue(r.Members.All(m => r.TacOf(m) == "man"));
            // 知らない キーも めいれいさせろ
            o["tac"] = new JObject { ["hero"] = "zzz" };
            Assert.AreEqual("man", PartySave.FromJson(d, o.ToString(), "テスト", 0, out _).TacOf(r.Members[0]));
            Assert.AreEqual(7, BattleTactics.Keys.Count);
            Assert.AreEqual("ばらばら", BattleTactics.SameName(p, p.Members));
        }

        [Test]
        public void Tactics_AutoBattle_RunsToEnd()
        {
            var d = D;
            foreach (var tk in BattleTactics.Keys.Where(k => k != "man"))
                for (int seed = 1; seed <= 4; seed++)
                {
                    var p = PartySave.NewGame(d, "テスト"); p.SetLevel(p.Members[0], 12); p.JoinParty("masha", 12); p.JoinParty("rin", 12); p.HealAll();
                    p.Items["gum"] = 3; p.Items["aed"] = 1;
                    foreach (var m in p.Members) p.SetTac(m.Id, tk);
                    var rng = new SystemBattleRandom(seed);
                    var sys = new BattleSystem(d, p, BattleSystem.MakeTroop(d, p, 1, rng), new BattleOptions { Region = 1 }, rng);
                    sys.Start();
                    Assert.AreEqual(0, sys.ManualMembers().Count);
                    int turns = 0;
                    while (sys.Result == BattleResult.None && turns++ < 60)
                    {
                        var cmds = sys.WithAutos(new List<BattleCommand>());
                        Assert.AreEqual(sys.CommandableMembers().Count, cmds.Count);
                        var step = sys.RunTurn(cmds);
                        Assert.IsFalse(step.Events.Any(e => e.Kind == BattleEventKind.ActorAct && e.Text == "auto"), "auto が 決まらずに 動いた");
                    }
                    Assert.AreNotEqual(BattleResult.None, sys.Result, tk + " seed" + seed);
                }
        }

        [Test]
        public void Tactics_ItemReserve_CountsManualItems()
        {
            var d = D;
            var p = PartySave.NewGame(d, "テスト"); p.JoinParty("masha", 5); p.Items["gum"] = 1; p.SetTac("masha", "life");
            var rng = new SystemBattleRandom(3);
            var sys = new BattleSystem(d, p, BattleSystem.MakeTroop(d, p, 0, rng), new BattleOptions { Region = 0 }, rng);
            sys.Start();
            var hero = p.Members[0];
            var cmds = sys.WithAutos(new List<BattleCommand> { new BattleCommand { Type = BattleCommandType.Item, Actor = hero, Id = "gum", TargetAlly = hero } });
            Assert.AreEqual(2, cmds.Count);
            Assert.AreEqual(1, sys.Resv["gum"]);
            Assert.AreEqual(BattleCommandType.Auto, cmds[1].Type);
            Assert.AreEqual(1, sys.ManualMembers().Count);
        }

        /// <summary>国試浪人の めやす:TK の bossEvent を 全ボス・11通りの 隊・7通りの 学習記録・全難易度・序章で 呼んだ 記録(capture_tk_hint.js)と、出る/出ない・文・選択肢が 同じ</summary>
        [Test]
        public void BossPower_MatchesTk()
        {
            var d = D; int n = 0, shown = 0; var bad = new List<string>(); var ids = new[] { "hero", "rin", "ganz", "salt", "nox" };
            foreach (Newtonsoft.Json.Linq.JObject c in Newtonsoft.Json.Linq.JArray.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(UnityEngine.Application.dataPath, "Tests/Battle/Fixtures/tk_hint.json"))))
            {
                var p = new BattleParty(d); int i = 0; foreach (var lv in c["lv"]) p.Members.Add(new PartyMember { Id = ids[i++], Lv = (int)lv });
                var h = BossPower.Hint(d, p, (int)c["r"], (string)c["diff"], (bool)c["kid"], (int)c["n"], (int)c["c"]);
                var ask = c["ask"] as Newtonsoft.Json.Linq.JObject; string want = ask == null ? null : (string)ask["q"]; n++; if (h != null) shown++;
                if (want != h?.Text) bad.Add($"{c["diff"]} ボス{c["r"]} Lv{c["lv"].ToString(Newtonsoft.Json.Formatting.None)} {c["n"]}/{c["c"]} TK {want} / C# {h?.Text}");
            }
            Assert.IsEmpty(bad, string.Join("\n", bad.Take(8))); Assert.AreEqual(1610, n); Assert.AreEqual(413, shown);
        }

        /// <summary>勝って レベルが 上がる 戦い:上がる 前の 出来事は、前の 最大HP を 運ぶ(窓に 先の 値が 出ない)</summary>
        [Test]
        public void Events_CarryValuesOfTheirMoment()
        {
            var d = D; int ups = 0;
            for (int seed = 0; seed < 12; seed++)
            {
                var p = PartySave.NewGame(d, "テスト"); p.JoinParty("rin", 1); p.SetTac("hero", "bal"); p.SetTac("rin", "bal"); p.HealAll();
                var rng = new SystemBattleRandom(seed); var sys = new BattleSystem(d, p, BattleSystem.MakeTroop(d, p, 2, rng), new BattleOptions { Region = 2 }, rng); sys.Start();
                foreach (var e in sys.En) { e.Hp = 1; }
                int m0 = p.Mhp(p.Members[0]), guard = 0;
                while (sys.Result == BattleResult.None && guard++ < 30)
                {
                    var step = sys.RunTurn(sys.WithAutos(new List<BattleCommand>())); int up = step.Events.FindIndex(e => e.Kind == BattleEventKind.Pause);
                    for (int i = 0; i < step.Events.Count; i++)
                    {
                        var e = step.Events[i]; bool before = up < 0 || i < up;
                        if (e.Kind == BattleEventKind.Refresh) { Assert.AreEqual(e.PartyHp.Length, e.PartyMhp.Length); Assert.AreEqual(e.PartyMp.Length, e.PartyMmp.Length); if (before) Assert.AreEqual(m0, e.PartyMhp[0], "seed" + seed); }
                        if (e.Kind == BattleEventKind.ActorHit && before && e.Member == p.Members[0]) { Assert.IsNotNull(e.StatusAfter); Assert.AreEqual(m0, e.MhpAfter); }
                    }
                    if (up >= 0) { ups++; Assert.Greater(step.Events[up + 2].PartyMhp[0], m0); }
                }
            }
            Assert.Greater(ups, 0);
        }
    }
}
