// TK(ツクール版)を Playwright で 実際に 動かして 取った 値(Fixtures/tk_expected.json)と 照合する。
// fixture の 作り方: /tmp/.../scratchpad/battle/fixtures.js(報告書を参照)。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace DentalRegalia.Battle.Tests
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]   // 読み込み済みの データの キャッシュ等。再生を またいで 残ってよい
    public class BattleTkParityTests
    {
        static JObject fx;
        static BattleData data;

        [OneTimeSetUp]
        public void Load()
        {
            fx = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "Tests/Battle/Fixtures/tk_expected.json")));
            // 実際に 使う データ(書き出しの Resources/TK/data/gd.json + bosses.json の extra)で 照合する
            BattleData.ClearCache();
            data = BattleData.LoadDefault();
            StringAssert.Contains("TK/data", data.Source, "書き出しの gd.json を 読めていない");
        }

        // ---------------- 1. 乱数(core.js srand)----------------
        [Test]
        public void Mulberry32_MatchesTkSrand()
        {
            var r = new Mulberry32(12345);
            foreach (var v in (JArray)fx["tables"]["srand12345"]) Assert.AreEqual((double)v, r.Next(), 0, "srand(12345)");
        }

        // ---------------- 2. 経験値・成長(gd.js 13, 30 / state.js 43-50)----------------
        [Test]
        public void ExpTotal_AllLevels()
        {
            var a = (JArray)fx["tables"]["expTotal"];
            for (int L = 1; L <= 99; L++) Assert.AreEqual((long)a[L - 1], BattleData.ExpTotal(L), $"expTotal({L})");
        }

        [Test]
        public void ClassStat_AllClasses()
        {
            var lvs = ((JArray)fx["tables"]["classLvs"]).Select(x => (int)x).ToArray();
            int n = 0;
            foreach (var c in ((JObject)fx["tables"]["classStat"]).Properties())
                foreach (var k in ((JObject)c.Value).Properties())
                {
                    var arr = (JArray)k.Value;
                    for (int i = 0; i < lvs.Length; i++) { Assert.AreEqual((int)arr[i], data.ClassStat(c.Name, k.Name, lvs[i]), $"{c.Name}.{k.Name} Lv{lvs[i]}"); n++; }
                }
            Assert.Greater(n, 500);
        }

        [Test]
        public void PartyStats_WithStartEquipment()
        {
            foreach (JObject m in (JArray)fx["tables"]["members"])
            {
                var p = new BattleParty(data) { HeroName = "ミオ" };
                var pm = p.AddMember((string)m["id"], (int)m["lv"]);
                string tag = $"{m["id"]} Lv{m["lv"]}";
                Assert.AreEqual((int)m["hp"], p.Mhp(pm), tag + " mhp");
                Assert.AreEqual((int)m["mp"], p.Mmp(pm), tag + " mmp");
                foreach (var k in new[] { "atk", "def", "spd", "int", "imm" }) Assert.AreEqual((double)m[k], p.P(pm, k), 1e-9, tag + " " + k);
                Assert.AreEqual((double)m["resFire"], p.ResOf(pm, "fire"), 1e-9, tag + " resFire");
                Assert.AreEqual((double)m["resIce"], p.ResOf(pm, "ice"), 1e-9, tag + " resIce");
                Assert.AreEqual((long)m["exp"], pm.Exp, tag + " exp");
                var bs = new BattleSystem(data, p, new List<Enemy>(), null, new FixedBattleRandom(0));
                CollectionAssert.AreEqual(((JArray)m["spells"]).Select(x => (string)x).ToList(), bs.BattleSpells(pm), tag + " spells");
                CollectionAssert.AreEqual(((JArray)m["skills"]).Select(x => (string)x).ToList(), bs.BattleSkills(pm), tag + " skills");
            }
        }

        // ---------------- 3. 敵の能力値(gd.js 283-293 monStats + battle.js 54-61 + kinri.js 64-79 難易度)----------------
        [Test]
        public void EnemyStats_AllMonsters_AllDifficulties()
        {
            int n = 0;
            foreach (JObject e in (JArray)fx["tables"]["enemies"])
            {
                var def = data.FindMonster((string)e["name"]);
                Assert.IsNotNull(def, (string)e["name"]);
                string tag = $"{e["name"]} r{e["r"]} {e["diff"]}";
                var st = data.MonStats(def);
                var raw = e["raw"];
                Assert.AreEqual((int)raw["hp"], st.Hp, tag + " raw.hp"); Assert.AreEqual((int)raw["atk"], st.Atk, tag + " raw.atk");
                Assert.AreEqual((int)raw["def"], st.Def, tag + " raw.def"); Assert.AreEqual((int)raw["spd"], st.Spd, tag + " raw.spd");
                Assert.AreEqual((int)raw["exp"], st.Exp, tag + " raw.exp"); Assert.AreEqual((int)raw["gold"], st.Gold, tag + " raw.gold");
                var en = BattleSystem.MkEnemy(data, def, (int)e["r"], (string)e["diff"]);
                Assert.AreEqual((int)e["hp"], en.Hp, tag + " hp"); Assert.AreEqual((int)e["mhp"], en.MHp, tag + " mhp");
                Assert.AreEqual((int)e["mp"], en.Mp, tag + " mp"); Assert.AreEqual((int)e["atk"], en.Atk, tag + " atk");
                Assert.AreEqual((int)e["df"], en.Df, tag + " df"); Assert.AreEqual((int)e["spd"], en.Spd, tag + " spd");
                Assert.AreEqual((int)e["exp"], en.Exp, tag + " exp"); Assert.AreEqual((int)e["gold"], en.Gold, tag + " gold");
                Assert.AreEqual((double)e["ml"], en.Ml, 1e-9, tag + " ml");
                n++;
            }
            Assert.Greater(n, 400);
        }

        // ---------------- 4. 物理ダメージ(battle.js 320 physCalc。乱数を固定)----------------
        [Test]
        public void PhysCalc_FixedRandom()
        {
            foreach (JObject c in (JArray)fx["tables"]["phys"])
            {
                var bs = new BattleSystem(data, new BattleParty(data), new List<Enemy>(), null, new FixedBattleRandom((double)c["r"]));
                Assert.AreEqual((double)c["v"], bs.PhysCalc((double)c["atk"], (double)c["def"]), 0, $"physCalc({c["atk"]},{c["def"]}) r={c["r"]}");
            }
        }

        // ---------------- 5. 戦闘を 丸ごと(同じ乱数列で ログ・結果・経験値・お金が 一致)----------------
        static IEnumerable<string> ReplayNames()
        {
            var f = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "Tests/Battle/Fixtures/tk_expected.json")));
            return ((JArray)f["replays"]).Select(r => (string)r["scenario"]["name"]);
        }

        /// <summary>同じ 再生の 音・アニメ・待ちの 並び(BattleCueTests が 使う)</summary>
        internal static List<string> Cues(string name) { var L = new List<string>(); var me = new BattleTkParityTests(); if (fx == null) me.Load(); me.Replay(name, L); return L; }

        [TestCaseSource(nameof(ReplayNames))]
        public void FullBattleReplay(string name) => Replay(name, null);
        void Replay(string name, List<string> cues)
        {
            var rep = ((JArray)fx["replays"]).First(r => (string)r["scenario"]["name"] == name);
            Assert.IsNull(rep["error"], "TK 側の 取り込みが しくじっている");
            var sc = rep["scenario"];
            var p = new BattleParty(data) { HeroName = (string)sc["hero"] ?? "ミオ", Gold = sc["gold"] != null ? (long)sc["gold"] : 40, StoryStep = (int?)sc["step"] ?? 0 };
            foreach (var pm in (JArray)sc["party"]) p.AddMember((string)pm[0], (int)pm[1]);
            if (sc["eq"] is JObject eqs) foreach (var kv in eqs.Properties())
                {
                    var m = p.Member(kv.Name); foreach (var w in ((JObject)kv.Value).Properties()) { m.Eq[w.Name] = (string)w.Value; if ((string)w.Value == BattleSystem.GZ) p.Gzm = true; }
                    m.Hp = p.Mhp(m); m.Mp = p.Mmp(m);
                }
            if (sc["tac"] != null) foreach (var m in p.Members) p.SetTac(m.Id, (string)sc["tac"]);
            if (sc["sk"] is JObject sk) p.Kz["sk"] = sk.DeepClone();
            if (sc["items"] is JObject its) foreach (var kv in its.Properties()) p.Items[kv.Name] = (int)kv.Value; else p.Items["gum"] = 3;
            string diff = (string)sc["diff"] ?? "normal"; int r = (int)sc["r"]; int seed = (int)sc["seed"];
            int mr = sc["mr"] != null ? (int)sc["mr"] : r;   // ヴァイス:mkEnemy(VX.BOSS, 7)・戦闘は r:3
            var ura = UraData.Load();
            MonsterDef Find(string n) => data.FindMonster(n) ?? ura.Boss.Values.FirstOrDefault(m => m.Name == n) ?? ura.Mon.Values.FirstOrDefault(m => m.Name == n) ?? throw new Exception("敵が ない: " + n);
            var troop = (bool?)sc["gen"] == true ? BattleSystem.MakeTroop(data, p, r, new Mulberry32((uint)(seed + 5000)), diff) : ((JArray)sc["enemies"]).Select(n => BattleSystem.MkEnemy(data, Find((string)n), mr, diff)).ToList();
            var bs = new BattleSystem(data, p, troop, new BattleOptions { Region = r, Boss = (bool?)sc["boss"] ?? false, Diff = diff }, new Mulberry32((uint)seed));
            var escape = sc["escape"] is JArray ea ? ea.Select(x => (int)x).ToList() : new List<int>();
            string policy = (string)sc["policy"], ask = (string)sc["ask"] ?? "-", hold = (string)sc["hold"]; int swap = (int?)sc["swap"] ?? 0;

            var log = new List<string>();
            var party = p.BattleM(); void Take(BattleStep s) { log.AddRange(s.Events.Where(e => e.Kind == BattleEventKind.Log).Select(e => e.Text)); if (cues != null) BattleCueTests.Take(cues, bs, s, ref party); }
            cues?.Add((bool?)sc["boss"] == true ? "*se boss" : "*se enc"); Take(bs.Start());
            while (bs.Result == BattleResult.None)
            {
                int T = bs.Turn; cues?.Add("#" + T);
                Assert.LessOrEqual(T, 80, "長すぎる");
                log.Add($"#{T} kt{bs.Kt} {string.Join(" ", p.Members.Select(m => $"{m.Id}:{m.Hp}/{m.Mp}"))} | {string.Join(" ", bs.En.Select(e => $"{e.Name}:{e.Hp}{(e.Alive ? "" : "x")}"))}");
                if (escape.Contains(T)) { Take(bs.TryEscape()); continue; }
                if (bs.NobodyCanAct) { Take(bs.RunTurn(new List<BattleCommand>())); continue; }
                if (swap > 0 && T % swap == 0 && bs.SwapOk) { var o = bs.SwapOuts(); var n = bs.SwapIns(); Take(bs.Swap(o.FirstOrDefault(m => m.Hp <= 0) ?? o[T % o.Count], n[T % n.Count])); if (bs.AliveE().Count == 0) { Take(bs.RunTurn(null)); continue; } }
                if (diff == "patient") Assert.IsFalse(bs.AskNeeded("turn"));
                else { char a = ask[(T - 1) % ask.Length]; if (a != '-') bs.KtAnswer(a == 'o' || a == 'O', a == 'O' || a == 'X'); }
                if (hold != null) bs.KtHold = hold[(T - 1) % hold.Length] == 'h'; else if (policy == "tac") bs.KtHold = bs.KtAutoHold();
                Take(bs.RunTurn(policy == "tac" ? null : bs.CommandableMembers().Select(m => Policy.Decide(bs, m, T, policy)).ToList()));
            }
            if (cues != null) return;
            var exp = ((JArray)rep["log"]).Select(x => (string)x).ToList();
            for (int i = 0; i < Math.Min(exp.Count, log.Count); i++)
                if (exp[i] != log[i]) Assert.Fail($"{name}: {i}行目が ちがう\n TK : {exp[i]}\n C# : {log[i]}\n--- それまで ---\n{string.Join("\n", exp.Take(i).Skip(Math.Max(0, i - 6)))}");
            Assert.AreEqual(exp.Count, log.Count, $"{name}: ログの 行数\n TK 最後: {exp.LastOrDefault()}\n C# 最後: {log.LastOrDefault()}");
            string res = bs.Result == BattleResult.Win ? "win" : bs.Result == BattleResult.Lose ? "lose" : "escape";
            Assert.AreEqual((string)rep["result"], res, name + " 結果");
            Assert.AreEqual((int)rep["turns"], bs.Turn, name + " ターン数");
            Assert.AreEqual((long)rep["gold"], p.Gold, name + " お金");
            var items = (JObject)rep["items"];
            CollectionAssert.AreEquivalent(items.Properties().Select(x => x.Name + "=" + (int)x.Value), p.Items.Select(x => x.Key + "=" + x.Value), name + " 道具");
            foreach (JObject m in (JArray)rep["members"])
            {
                var pm = p.Members.First(x => x.Id == (string)m["id"]);
                Assert.AreEqual((int)m["lv"], pm.Lv, $"{name} {pm.Id} lv"); Assert.AreEqual((long)m["exp"], pm.Exp, $"{name} {pm.Id} exp");
                Assert.AreEqual((int)m["hp"], pm.Hp, $"{name} {pm.Id} hp"); Assert.AreEqual((int)m["mp"], pm.Mp, $"{name} {pm.Id} mp");
            }
            foreach (var kv in ((JObject)rep["ans"]).Properties()) Assert.AreEqual((int)kv.Value, p.Ans.TryGetValue(kv.Name, out var an) ? an : 0, name + " 応手 " + kv.Name);
            CollectionAssert.AreEquivalent(((JArray)rep["wk"]).Select(x => (string)x).ToList(), p.Wk.ToList(), name + " 弱点の 覚え");
            var en = (JArray)rep["enemies"]; Assert.AreEqual(en.Count, bs.En.Count, name + " 敵の 数");
            for (int i = 0; i < en.Count; i++) { Assert.AreEqual((string)en[i]["name"], bs.En[i].Name); Assert.AreEqual((int)en[i]["hp"], bs.En[i].Hp, $"{name} 敵{i} hp"); Assert.AreEqual((bool)en[i]["alive"], bs.En[i].Alive); }
        }

        /// <summary>fixtures.js の policy() と 同じ 選び方</summary>
        static class Policy
        {
            public static BattleCommand Decide(BattleSystem bs, PartyMember m, int T, string policy)
            {
                var S = bs.S;
                Enemy first = bs.AliveE().FirstOrDefault();
                var atk = BattleCommand.Attack(m, first);
                if (policy == "attack") return atk;
                PartyMember Low() { var al = S.AliveM(); var b = al[0]; foreach (var x in al) if (x.Hp < b.Hp) b = x; return b; }
                bool Has(string id, bool skill) => (skill ? S.KnownSkills(m) : S.KnownSpells(m)).Contains(id) && m.Mp >= (skill ? bs.D.Skills[id].Mp : bs.D.Spells[id].Mp);
                BattleCommand Sk(string id, Enemy t = null, PartyMember a = null, List<Enemy> g = null) => new BattleCommand { Type = BattleCommandType.Skill, Actor = m, Id = id, TargetEnemy = t, TargetAlly = a, TargetGroup = g };
                BattleCommand Sp(string id, Enemy t = null, PartyMember a = null, List<Enemy> g = null) => new BattleCommand { Type = BattleCommandType.Spell, Actor = m, Id = id, TargetEnemy = t, TargetAlly = a, TargetGroup = g };
                if (policy == "wide")
                {
                    var dead = S.BattleM().FirstOrDefault(x => x.Hp <= 0);
                    var ill = S.BattleM().FirstOrDefault(x => x.Hp > 0 && x.St.Active.Any());
                    BattleCommand SK(string id, Enemy t = null, List<Enemy> g = null) => Has(id, true) ? Sk(id, t, null, g) : atk;
                    BattleCommand SP(string id, Enemy t = null, PartyMember a = null, List<Enemy> g = null) => Has(id, false) ? Sp(id, t, a, g) : atk;
                    BattleCommand IT(string id, PartyMember t) => S.ItemCount(id) > 0 ? new BattleCommand { Type = BattleCommandType.Item, Actor = m, Id = id, TargetAlly = t } : atk;
                    switch (m.Id)
                    {
                        case "hero":
                            {
                                int k = T % 4;
                                if (k == 0) return SK("extract", first);
                                if (k == 1) return SK("rootplane", first);
                                if (k == 2)
                                {
                                    if (dead != null && S.ItemCount("aed") > 0) return IT("aed", dead);
                                    if (S.ItemCount("elixir") > 0) return IT("elixir", Low());
                                    if (ill != null && S.ItemCount("asaliva") > 0) return IT("asaliva", ill);
                                    return IT("fgel", S.BattleM().FirstOrDefault(x => x.Id == "salt" && x.Hp > 0) ?? m);
                                }
                                return SK("turbine");
                            }
                        case "rin":
                            {
                                int k = T % 4;
                                if (dead != null) return SP("revasc", a: dead);
                                if (k == 1) { if (ill != null) return SP("saliva", a: ill); return SK("pmtc"); }
                                if (k == 2) return SP("suction", first);
                                if (k == 3) return SP("sealant");
                                return SP(T % 8 == 0 ? "oral" : "adrena");
                            }
                        case "ganz": { int k = T % 3; if (k == 1) return SK("occlus", g: bs.EnemyGroups()[0]); if (k == 2) return SK("metalbond"); return SK("denture"); }
                        case "salt": { int k = T % 3; if (k == 1) return SP("gamma"); if (k == 2) return SP("mouthlock", g: bs.EnemyGroups()[0]); return SP("denmesra"); }
                        case "nox": { int k = T % 3; if (k == 1) return SK("venom", first); if (k == 2) return SK("assassin", first); return SK("oboro"); }
                    }
                    return atk;
                }
                switch (m.Id)
                {
                    case "hero":
                        if (T == 2 && S.ItemCount("gum") > 0) return new BattleCommand { Type = BattleCommandType.Item, Actor = m, Id = "gum", TargetAlly = m };
                        if (T % 3 == 2 && Has("scaling", true)) return Sk("scaling", first);
                        if (T % 3 == 0) { var a = Low(); if (a != null && a.Hp < S.Mhp(a) / 2.0 && Has("fusso", false)) return Sp("fusso", a: a); return BattleCommand.Defend(m); }
                        return atk;
                    case "rin":
                        if (T % 2 == 1) { if (Has("fusso", false)) return Sp("fusso", a: Low()); return atk; }
                        if (Has("xylo", false)) return Sp("xylo", g: bs.EnemyGroups()[0]);
                        if (Has("brushing", true)) return Sk("brushing");
                        return atk;
                    case "ganz":
                        if (T % 3 == 1 && Has("casting", true)) return Sk("casting", first);
                        if (T % 3 == 2 && Has("polish", true)) return Sk("polish");
                        if (T == 3 && Has("impress", true)) return Sk("impress", first);
                        return atk;
                    case "salt":
                        if (T % 2 == 1 && Has("yagra", false)) return Sp("yagra", g: bs.EnemyGroups()[0]);
                        if (Has("cryo", false)) return Sp("cryo", first);
                        return atk;
                    case "nox":
                        if (T == 1) return Sk("steal", first);
                        if (Has("shuriken", true) && T % 2 == 0) return Sk("shuriken");
                        if (Has("dual", true)) return Sk("dual", first);
                        return atk;
                }
                return atk;
            }
        }
    }
}
