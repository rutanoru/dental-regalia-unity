// 模擬戦で 戦闘の 強さを TK と 比べる(統括の 依頼)。画面は 使わず BattleSystem だけを 回す。
// 入力:TK を 動かした 道具 scratchpad/bal/sim_tk_snap.js(sim_tk.js の 写し)が 書き出す snap_<diff>.json
//   = 各地方の ボスの 直前の TK の 状態 S(仲間・レベル・装備・道具・難易度)と、その 状態から TK で 回した 結果 cmp。
// ここでは 同じ 状態から、sim_tk.js の ai()(呪文・特技・回復・道具の 選び方)と 問いの 正解率 ACC を そのまま
// C# に 写して、ボス・雑魚を 回し、scratchpad/bal/cmp_unity_<diff>.json に 書く。
// [Explicit]:ふだんの 試験では 回さない(名前を 指定して 回す)。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace DentalRegalia.Battle.Tests
{
    public class BattleBalanceSim
    {
        const string Dir = "/tmp/claude-0/s/961023552967/scratchpad/bal/";
        const int BossN = 2000, RandN = 1000;

        [Explicit, Test] public void Balance_Normal() => Run("normal");
        [Explicit, Test] public void Balance_Easy() => Run("easy");
        [Explicit, Test] public void Balance_Ronin() => Run("ronin");

        static double Bmul(int s) => 1 + 0.25 * Math.Max(-2, Math.Min(2, s));

        void Run(string diff)
        {
            var sub = File.Exists(Dir + "big/snap_" + diff + ".json") ? "big/" : ""; var path = Dir + sub + "snap_" + diff + ".json";
            if (!File.Exists(path)) Assert.Ignore(path + " が ない");
            var D = BattleData.LoadDefault();
            var snaps = JArray.Parse(File.ReadAllText(path));
            var outArr = new JArray();
            foreach (JObject sn in snaps)
            {
                int r = (int)sn["r"]; double acc = (double)sn["acc"];
                var S = (JObject)sn["S"];
                var bossDef = BattleData.ParseMonsterToken(sn["bossDef"]);
                var rng = new Mulberry32((uint)(1000 + r * 7 + diff.Length));
                var res = new JObject { ["r"] = r, ["boss"] = (string)sn["bossName"], ["tk"] = sn["cmp"] };
                // ボス
                int bw = 0, bt = 0, btw = 0;
                for (int k = 0; k < BossN; k++)
                {
                    var p = MakeParty(D, S);
                    var o = Fight(D, p, new List<Enemy> { BattleSystem.MkEnemy(D, bossDef, r, diff) }, r, true, diff, acc, rng);
                    bt += o.turns; if (o.win) { bw++; btw += o.turns; }
                }
                // 雑魚(毎回 満タンから)
                int zw = 0, zt = 0; double loss = 0;
                for (int k = 0; k < RandN; k++)
                {
                    var p = MakeParty(D, S);
                    double maxh = p.BattleM().Sum(m => (double)p.Mhp(m));
                    var troop = BattleSystem.MakeTroop(D, p, r, rng, diff);
                    var o = Fight(D, p, troop, r, false, diff, acc, rng);
                    zt += o.turns; if (o.win) zw++;
                    loss += Math.Max(0, maxh - p.BattleM().Sum(m => (double)Math.Max(0, m.Hp))) / maxh;
                }
                res["unity"] = new JObject
                {
                    ["boss"] = new JObject { ["n"] = BossN, ["win"] = bw, ["turns"] = bt, ["turnsWin"] = btw },
                    ["rand"] = new JObject { ["n"] = RandN, ["win"] = zw, ["turns"] = zt, ["loss"] = loss },
                    ["party"] = string.Join(" ", MakeParty(D, S).BattleM().Select(m => m.Id + m.Lv + ":" + MakeParty(D, S).Mhp(m))),
                };
                outArr.Add(res);
            }
            File.WriteAllText(Dir + sub + "cmp_unity_" + diff + ".json", outArr.ToString());
        }

        static BattleParty MakeParty(BattleData D, JObject S)
        {
            var p = new BattleParty(D) { Gold = (long?)S["gold"] ?? 0 };
            foreach (var id in ((JArray)S["party"]).Select(x => (string)x))
            {
                var mj = (JObject)S["mem"][id];
                var m = new PartyMember { Id = id, Lv = (int)mj["lv"], Exp = (long?)mj["exp"] ?? 0 };
                foreach (var kv in (JObject)mj["eq"]) m.Eq[kv.Key] = kv.Value.Type == JTokenType.String ? (string)kv.Value : null;
                if (mj["seed"] is JObject sd) foreach (var kv in sd) m.Seed[kv.Key] = (int)kv.Value;
                p.Members.Add(m);
            }
            if (S["items"] is JObject it) foreach (var kv in it) p.Items[kv.Key] = (int)kv.Value;
            if (S["equips"] is JObject eqs) foreach (var kv in eqs) p.Equips[kv.Key] = (int)kv.Value;
            if (S["kz"] is JObject kz) p.Kz = (JObject)kz.DeepClone();
            if (S["bond"] is JObject bd) p.Bond = (JObject)bd.DeepClone();
            p.HealAll();
            foreach (var m in p.Members) { m.St = new StatusSet(); m.Defend = false; m.BufAtk = m.BufDef = 0; }
            return p;
        }

        struct FightResult { public bool win; public int turns; }

        static FightResult Fight(BattleData D, BattleParty p, List<Enemy> troop, int r, bool boss, string diff, double acc, IBattleRandom rng)
        {
            var sys = new BattleSystem(D, p, troop, new BattleOptions { Region = r, Boss = boss, Diff = diff }, rng);
            // sim_tk.js fight():BT を 直に 組み、battle() の 開始処理は 通らない(C# でも Start は 呼ばない。Start は 表示と 名前付けだけ)
            foreach (var m in p.Members) { m.BufAtk = 0; m.BufDef = 0; m.Defend = false; }
            while (sys.Result == BattleResult.None && sys.Turn < 80)
            {
                var cmds = Ai(sys, boss);
                double mul = cmds.Any(c => c.Type != BattleCommandType.Defend) ? (rng.Next() < acc ? sys.Diff.QOk : sys.Diff.QNg) : 1;
                sys.RunTurn(cmds, mul);
            }
            return new FightResult { win = sys.Result == BattleResult.Win, turns = sys.Turn };
        }

        // ---- sim_tk.js ai() の 写し ----
        static double EstPhys(BattleSystem sys, PartyMember m, Enemy e, double mul = 1) =>
            Math.Max(0.5, (sys.S.P(m, "atk") * Bmul(m.BufAtk)) / 2 - e.Df * Bmul(e.BufDef) / 4) * mul;

        internal static List<BattleCommand> Ai(BattleSystem sys, bool boss)
        {
            var S = sys.S; var D = sys.D;
            var cmds = new List<BattleCommand>(); var al = sys.AliveE();
            foreach (var m in S.BattleM())
            {
                if (m.Hp <= 0 || m.St.Has("sleep") || m.St.Has("paralyze")) continue;
                var sp = S.KnownSpells(m).Where(id => D.Spells.ContainsKey(id) && !D.Spells[id].FieldOnly).Select(id => D.Spells[id]).ToList();
                var sk = S.KnownSkills(m).Where(id => D.Skills.ContainsKey(id)).Select(id => D.Skills[id]).ToList();
                var dead = S.BattleM().Where(a => a.Hp <= 0).ToList();
                var hurt = S.AliveM().Where(a => a.Hp < S.Mhp(a) * 0.42).OrderBy(a => a.Hp / (double)S.Mhp(a)).ToList();
                bool canSpell = !m.St.Has("silence");
                var rv = sp.Where(s => s.Kind == "revive" && m.Mp >= s.Mp && canSpell).OrderByDescending(s => s.Ratio ?? 0).ToList();
                if (dead.Count > 0 && rv.Count > 0) { cmds.Add(new BattleCommand { Type = BattleCommandType.Spell, Actor = m, Id = rv[0].Id, TargetAlly = dead[0] }); continue; }
                if (dead.Count > 0 && S.Items.TryGetValue("aed", out var na) && na > 0 && !cmds.Any(c => c.Type == BattleCommandType.Item && c.Id == "aed")) { cmds.Add(new BattleCommand { Type = BattleCommandType.Item, Actor = m, Id = "aed", TargetAlly = dead[0] }); continue; }
                var hl = sp.Where(s => (s.Kind == "heal" || s.Kind == "healp") && m.Mp >= s.Mp && canSpell).ToList();
                if (hurt.Count > 0)
                {
                    bool groupHurt = S.AliveM().Count(a => a.Hp < S.Mhp(a) * 0.6) >= 2;
                    var all = hl.Where(s => s.Tgt == "allies" || s.Kind == "healp").OrderByDescending(s => s.Pw[0]).ToList();
                    var one = hl.Where(s => !(s.Tgt == "allies" || s.Kind == "healp")).OrderByDescending(s => s.Pw[0]).ToList();
                    if (groupHurt && all.Count > 0) { cmds.Add(new BattleCommand { Type = BattleCommandType.Spell, Actor = m, Id = all[0].Id }); continue; }
                    if (one.Count > 0) { double need = S.Mhp(hurt[0]) - hurt[0].Hp; var fit = one.FirstOrDefault(s => s.Pw[0] * 0.9 >= Math.Min(need, 300)) ?? one[0]; cmds.Add(new BattleCommand { Type = BattleCommandType.Spell, Actor = m, Id = fit.Id, TargetAlly = hurt[0] }); continue; }
                    if (hurt[0].Hp < S.Mhp(hurt[0]) * 0.3)
                    {
                        var its = new[] { "hap", "fgel", "xgum", "gum" }.Where(i => S.Items.TryGetValue(i, out var n) && n > 0 && !cmds.Any(c => c.Type == BattleCommandType.Item && c.Id == i)).ToList();
                        if (its.Count > 0) { cmds.Add(new BattleCommand { Type = BattleCommandType.Item, Actor = m, Id = its.Contains("xgum") && S.Mhp(hurt[0]) > 120 ? "xgum" : its[its.Count - 1], TargetAlly = hurt[0] }); continue; }
                    }
                }
                double mpReserve = hl.Count > 0 ? hl.Max(s => s.Mp) * 2 : 0;
                double bestScore = 0; BattleCommand best = null;
                var weakest = al.OrderBy(a => a.Hp).First();   // JS の sort は 安定
                foreach (var e in al) { double d = EstPhys(sys, m, e); if (d > bestScore) { bestScore = d * (e == weakest ? 1.05 : 1); best = BattleCommand.Attack(m, e); } }
                double intM = 1 + S.P(m, "int") / 400; double extra = boss ? 1.25 : 1.6;
                foreach (var s in sp)
                {
                    if (s.Kind != "dmg" || m.Mp < s.Mp || !canSpell) continue; if (m.Mp - s.Mp < mpReserve && !boss) continue;
                    double per = (s.Pw[0] + s.Pw[1]) / 2 * intM;
                    var ts = s.Tgt == "enemies" ? al : s.Tgt == "group" ? al.Where(e => e.Def.Name == al[0].Def.Name).ToList() : new List<Enemy> { weakest };
                    double tot = ts.Sum(e => Math.Min(e.Hp, per * BattleSystem.ElemMul(e, s.Elem)));
                    if (tot > bestScore * extra) { bestScore = tot / extra; best = new BattleCommand { Type = BattleCommandType.Spell, Actor = m, Id = s.Id, TargetEnemy = weakest, TargetGroup = s.Tgt == "group" ? ts : null }; }
                }
                foreach (var s in sk)
                {
                    if (!(s.Kind == "phys" || s.Kind == "multi") || m.Mp < s.Mp) continue; if (m.Mp - s.Mp < mpReserve && !boss) continue;
                    double hits = s.Hits != null ? (s.Hits[0] + s.Hits[1]) / 2.0 : 1;
                    var ts = s.Tgt == "enemies" ? al : s.Tgt == "random" ? new List<Enemy> { weakest } : s.Tgt == "group" ? al.Where(e => e.Def.Name == al[0].Def.Name).ToList() : new List<Enemy> { weakest };
                    double tot = ts.Sum(e => Math.Min(e.Hp * 1.2, EstPhys(sys, m, e) * (s.Mul ?? 1) * hits));
                    double cost = s.Mp != 0 ? extra : 1;
                    if (tot > bestScore * cost) { bestScore = tot / cost; best = new BattleCommand { Type = BattleCommandType.Skill, Actor = m, Id = s.Id, TargetEnemy = weakest, TargetGroup = s.Tgt == "group" ? ts : null }; }
                }
                cmds.Add(best ?? BattleCommand.Attack(m, weakest));
            }
            return cmds;
        }
    }
}

namespace DentalRegalia.Battle.Tests
{
    /// <summary>1手の 突き合わせ(統括の 実測 boss7 Lv88)。TK 側は scratchpad/bal/dmg_tk.js → dmg_tk_&lt;diff&gt;.json</summary>
    public class BattleOneHandCheck
    {
        [Explicit, Test] public void OneHand_Normal() => Run("normal");
        [Explicit, Test] public void OneHand_Easy() => Run("easy");
        [Explicit, Test] public void OneHand_Ronin() => Run("ronin");

        static void Run(string diff)
        {
            var path = "/tmp/claude-0/s/961023552967/scratchpad/bal/dmg_tk_" + diff + ".json";
            if (!System.IO.File.Exists(path)) Assert.Ignore("no " + path);
            var tk = JObject.Parse(System.IO.File.ReadAllText(path));
            var D = BattleData.LoadDefault();
            int R = 7;
            // ゲームと 同じ 道:新しい ゲーム → 主人公を SetLevel、仲間を JoinParty(Lv)
            var p = PartySave.NewGame(D, "テスト");
            p.SetLevel(p.Members[0], 88);
            foreach (var id in new[] { "ganz", "nox", "salt" }) p.JoinParty(id, 88);
            var bad = new List<string>(); var rep = new List<string>();
            foreach (JObject st in (JArray)tk["stats"])
            {
                var m = p.Member((string)st["id"]);
                foreach (var kv in (JObject)st["eq"]) m.Eq[kv.Key] = (string)kv.Value;
                foreach (var k in new[] { "hp", "mp", "atk", "def", "int", "spd", "imm" })
                {
                    double u = k == "hp" ? p.Mhp(m) : k == "mp" ? p.Mmp(m) : p.P(m, k), t = (double)st[k];
                    if (Math.Abs(u - t) > 1e-6) bad.Add($"{m.Id}.{k} TK {t} U {u}");
                }
                rep.Add($"{m.Id} Lv{m.Lv} atk{p.P(m, "atk")} def{p.P(m, "def")} hp{p.Mhp(m)}");
            }
            p.HealAll();
            var bossDef = D.Bosses[R];
            var en = BattleSystem.MkEnemy(D, bossDef, R, diff);
            var te = (JObject)tk["enemy"];
            if (en.Hp != (int)te["hp"] || en.Atk != (int)te["atk"] || en.Df != (int)te["df"] || en.Spd != (int)te["spd"]) bad.Add($"敵 TK hp{te["hp"]} atk{te["atk"]} df{te["df"]} spd{te["spd"]} / U hp{en.Hp} atk{en.Atk} df{en.Df} spd{en.Spd}");
            foreach (JObject h in (JArray)tk["hits"])
            {
                var m = p.Member((string)h["id"]); double mul = (double)h["mul"];
                var e = BattleSystem.MkEnemy(D, bossDef, R, diff); e.St.Set("sleep", 9);
                var sys = new BattleSystem(D, p, new List<Enemy> { e }, new BattleOptions { Region = R, Boss = true, Diff = diff }, new FixedBattleRandom(0.5));
                foreach (var a in p.Members) { a.BufAtk = a.BufDef = 0; a.Defend = false; }
                int h0 = e.Hp; sys.RunTurn(new List<BattleCommand> { BattleCommand.Attack(m, e) }, mul);
                int dmg = h0 - e.Hp;
                if (dmg != (int)h["dmg"]) bad.Add($"{m.Id} ×{mul} TK {h["dmg"]} U {dmg}");
                rep.Add($"{m.Id}×{mul}={dmg}");
            }
            foreach (JObject t in (JArray)tk["taken"])
            {
                var m = p.Member((string)t["id"]);
                var sys = new BattleSystem(D, p, new List<Enemy> { en }, new BattleOptions { Region = R, Boss = true, Diff = diff }, new FixedBattleRandom(0.5));
                int d = (int)Math.Round(sys.PhysCalc(en.Atk, p.P(m, "def")));
                if (d != (int)t["atk"]) bad.Add($"受け {m.Id} TK {t["atk"]} U {d}");
            }
            UnityEngine.Debug.Log("[1手] " + diff + " " + string.Join(" / ", rep));
            Assert.AreEqual(0, bad.Count, string.Join("\n", bad));
        }
    }
}

namespace DentalRegalia.Battle.Tests
{
    static class BattleBalanceSimAccess { public static List<BattleCommand> Ai(BattleSystem s, bool b) => BattleBalanceSim.Ai(s, b); }
    /// <summary>統括の 実測(boss7・Lv88・地方7までの 最強装備)を 模擬戦で:ai の 違い・問いの 正解率で 勝率が どう 変わるか</summary>
    public class BattleAbyss88
    {
        [Explicit, Test]
        public void Abyss88_Variants()
        {
            var tk = JObject.Parse(System.IO.File.ReadAllText("/tmp/claude-0/s/961023552967/scratchpad/bal/dmg_tk_normal.json"));
            var D = BattleData.LoadDefault(); int R = 7; var rep = new List<string>();
            foreach (var (name, attackOnly, acc) in new[] { ("ai+acc0.6", false, 0.6), ("ai+acc0.25", false, 0.25), ("attack+acc0.25", true, 0.25), ("attack+acc0", true, 0.0), ("attack+acc1", true, 1.0) })
            {
                var rng = new Mulberry32(77); int win = 0, turns = 0; const int N = 2000;
                for (int k = 0; k < N; k++)
                {
                    var p = PartySave.NewGame(D, "テスト"); p.SetLevel(p.Members[0], 88);
                    foreach (var id in new[] { "ganz", "nox", "salt" }) p.JoinParty(id, 88);
                    foreach (JObject st in (JArray)tk["stats"]) { var m = p.Member((string)st["id"]); foreach (var kv in (JObject)st["eq"]) m.Eq[kv.Key] = (string)kv.Value; }
                    p.Items["xgum"] = 6; p.Items["aed"] = 1; p.HealAll();
                    var sys = new BattleSystem(D, p, new List<Enemy> { BattleSystem.MkEnemy(D, D.Bosses[R], R, "normal") }, new BattleOptions { Region = R, Boss = true, Diff = "normal" }, rng);
                    while (sys.Result == BattleResult.None && sys.Turn < 80)
                    {
                        var cmds = attackOnly ? sys.CommandableMembers().Select(m => BattleCommand.Attack(m, sys.AliveE()[0])).ToList() : BattleBalanceSimAccess.Ai(sys, true);
                        double mul = cmds.Count > 0 ? (rng.Next() < acc ? sys.Diff.QOk : sys.Diff.QNg) : 1;
                        sys.RunTurn(cmds, mul);
                    }
                    if (sys.Result == BattleResult.Win) win++; turns += sys.Turn;
                }
                rep.Add($"{name}: {win * 100.0 / N:0.0}% 平均{turns / (double)N:0.0}ターン");
            }
            System.IO.File.WriteAllText("/tmp/claude-0/s/961023552967/scratchpad/bal/abyss88.txt", string.Join("\n", rep));
        }
    }
}
