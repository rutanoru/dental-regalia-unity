// 模擬戦で ボスの 勝率を TK と 比べる。画面は 使わず BattleSystem だけを 回す。
//  Fixtures/tk_balance.json = TK の 本物の 戦闘処理で 話の 流れどおりに 進めた ときの、各ボスの 直前の 仲間・装備・道具と、
//  その 状態から 作戦「バッチリ」で 戦った 結果(勝った 数 / 回数 / 平均ターン)。道具 capture_tk_balance.js
//  1回の 戦いは TK と 同じ 条件:満タンから・毎ターン 問い(正答率 q)・言霊は KtAutoHold・80ターンで 打ち切り。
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
        internal static BattleParty MakeParty(BattleData D, JObject S)
        {
            var p = new BattleParty(D) { HeroName = "テスト", Gold = 0, StoryStep = (int?)S["step"] ?? 0 };
            foreach (var id in ((JArray)S["party"]).Select(x => (string)x))
            {
                var mj = (JObject)S["mem"][id];
                var m = new PartyMember { Id = id, Lv = (int)mj["lv"], Exp = (long?)mj["exp"] ?? 0 };
                foreach (var kv in (JObject)mj["eq"]) m.Eq[kv.Key] = kv.Value.Type == JTokenType.String ? (string)kv.Value : null;
                if (mj["seed"] is JObject sd) foreach (var kv in sd) m.Seed[kv.Key] = (int)kv.Value;
                p.Members.Add(m); p.SetTac(id, "bal");
            }
            foreach (var kv in (JObject)S["items"]) p.Items[kv.Key] = (int)kv.Value;
            if (S["kz"] is JObject kz) p.Kz = (JObject)kz.DeepClone();
            if (S["bond"] is JObject bd) p.Bond = (JObject)bd.DeepClone();
            p.HealAll(); return p;
        }

        /// <summary>TK の sim(fight)と 同じ 進め方で 1戦</summary>
        internal static (bool win, int turns) Fight(BattleData D, BattleParty p, List<Enemy> troop, int r, bool boss, string diff, double q, IBattleRandom rng)
        {
            var bs = new BattleSystem(D, p, troop, new BattleOptions { Region = r, Boss = boss, Diff = diff }, rng);
            bs.Start();
            while (bs.Result == BattleResult.None && bs.Turn <= 80)
            {
                if (diff == "patient") bs.AskNeeded("turn"); else if (boss || bs.Turn == 1) bs.KtAnswer(rng.Next() < q, false);
                bs.KtHold = bs.KtAutoHold(); bs.RunTurn(null);
            }
            return (bs.Result == BattleResult.Win, bs.Turn);
        }

        [Test]
        public void BossWinRates_MatchTk()
        {
            var D = BattleData.LoadDefault(); var rep = new List<string>(); var bad = new List<string>();
            foreach (JObject cf in JArray.Parse(File.ReadAllText(Path.Combine(UnityEngine.Application.dataPath, "Tests/Battle/Fixtures/tk_balance.json"))))
            {
                string diff = (string)cf["diff"]; double q = (double)cf["q"]; string line = $"{diff} 正答率{q}:";
                foreach (var g in ((JArray)cf["snaps"]).Cast<JObject>().GroupBy(s => (int)s["r"]))
                {
                    int n = 0, w = 0, t = 0, tn = 0, tw = 0; double tt = 0, t2 = 0; int per = int.TryParse(Environment.GetEnvironmentVariable("BAL_N"), out var bn) ? bn : 40;
                    var rng = new Mulberry32((uint)(77 + g.Key * 13 + diff.Length));
                    foreach (var s in g)
                    {
                        tn += (int)s["tk"][1]; tw += (int)s["tk"][0]; tt += (double)s["tk"][2] * (int)s["tk"][1];
                        for (int k = 0; k < per; k++) { var x = Fight(D, MakeParty(D, s), new List<Enemy> { BattleSystem.MkEnemy(D, D.Bosses[(int)s["def"]], g.Key, diff) }, g.Key, true, diff, q, rng); n++; t += x.turns; t2 += x.turns * (double)x.turns; if (x.win) w++; }
                    }
                    double a = 100.0 * tw / tn, b = 100.0 * w / n, ta = tt / tn, tb = (double)t / n;
                    // 二項分布の ばらつき(2つの 標本の 差の 標準誤差)の 4倍 + 1点 までを 同じと みる
                    double pp = (double)(tw + w) / (tn + n), se = 100 * Math.Sqrt(Math.Max(pp * (1 - pp), 0.005) * (1.0 / tn + 1.0 / n));
                    line += $"  {g.Key}[{a:0}/{b:0}% {ta:0.0}/{tb:0.0}T]";
                    double sd = Math.Sqrt(Math.Max(0, t2 / n - tb * tb)), st = sd * Math.Sqrt(1.0 / tn + 1.0 / n);   // ターン数も 同じ 考え
                    if (Math.Abs(a - b) > 4 * se + 1 || Math.Abs(ta - tb) > 4 * st + 0.2) bad.Add($"{diff} q{q} ボス{g.Key} TK {a:0.0}% {ta:0.0}T / C# {b:0.0}% {tb:0.0}T");
                }
                rep.Add(line);
            }
            UnityEngine.Debug.Log("[勝率 TK/C#]\n" + string.Join("\n", rep));
            Assert.AreEqual(0, bad.Count, string.Join("\n", bad));
        }
    }
}
