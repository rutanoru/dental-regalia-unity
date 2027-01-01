// 戦いの 音・アニメ・待ちが TK と 同じ 順で 出るか(Fixtures/tk_cues.json。capture_tk_cues.js が TK を 動かして 取った)
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace DentalRegalia.Battle.Tests
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class BattleCueTests
    {
        static JObject s_fx;
        [OneTimeSetUp] public void Fresh() => s_fx = null;   // 記録を 取り直した 時に、前の 物を 使わない
        static JObject Fx => s_fx ??= JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "Tests/Battle/Fixtures/tk_cues.json")));

        [Test]
        public void Table_MatchesTk()
        {
            var t = Fx["table"]; var D = BattleData.LoadDefault();
            CollectionAssert.AreEquivalent(((JObject)t["animN"]).Properties().Select(p => p.Name + p.Value), BattleAnims.N.Select(k => k.Key + k.Value));
            CollectionAssert.AreEquivalent(((JObject)t["atk"]).Properties().Select(p => p.Name + p.Value), BattleAnims.Atk.Select(k => k.Key + k.Value));
            int n = 0;
            foreach (var p in ((JObject)t["act"]).Properties()) { var q = p.Name.Split(':'); Assert.AreEqual((string)p.Value, BattleAnims.Act((q[0] == "skill" ? D.Skills : D.Spells)[q[1]]), p.Name); n++; }
            Assert.AreEqual(n, D.Skills.Count + D.Spells.Count, "TK に 無い 技");
        }

        /// <summary>技・呪文・道具・敵の 技を 1つずつ。+ 丸ごとの 再生 全部</summary>
        [Test]
        public void EveryCue_MatchesTk()
        {
            var bad = new List<string>(); int n = 0, cues = 0;
            foreach (JObject r in (JArray)Fx["replays"])
            {
                Assert.IsNull((string)r["error"]); string name = (string)r["name"];
                var exp = Clean(((string)r["log"]).Split('\n')); if (exp.Count > 1 && exp[0] == "*se heal") exp.RemoveAt(0);   // 裏の 部屋の 前置き(BattleView.healSe が 鳴らす)
                var got = Clean(r["sc"] is JObject sc ? One(sc) : BattleTkParityTests.Cues(name)); n++; cues += exp.Count(x => x[0] == '*');
                int i = 0; while (i < exp.Count && i < got.Count && exp[i] == got[i]) i++;
                if (i < exp.Count || i < got.Count) bad.Add($"{name} {i}: 前「{string.Join(" | ", exp.Take(i).Reverse().Take(4).Reverse())}」 TK「{string.Join(" | ", exp.Skip(i).Take(4))}」 C#「{string.Join(" | ", got.Skip(i).Take(4))}」");
            }
            Debug.Log($"[Cue] {n} 戦、印 {cues} 件、ちがい {bad.Count}");
            Assert.IsEmpty(bad, string.Join("\n", bad.Take(12)) + "\n計 " + bad.Count);
        }

        /// <summary>素材が ある ときは 39枚 全部 読める 大きさか(無ければ 前の 光で 動くので 飛ばす)</summary>
        [Test]
        public void Images_MatchFrames()
        {
            if (Resources.Load<TextAsset>("TK/rtp/anim/Slash") == null) Assert.Ignore("素材なし");
            foreach (var k in BattleAnims.N)
            {
                var t = new Texture2D(2, 2, TextureFormat.RGB24, false, true); Assert.IsTrue(ImageConversion.LoadImage(t, Resources.Load<TextAsset>("TK/rtp/anim/" + k.Key).bytes), k.Key);
                Assert.AreEqual(0, t.width % 192, k.Key); Assert.GreaterOrEqual(t.width, Mathf.Min(5, k.Value) * 192, k.Key); Assert.GreaterOrEqual(t.height, (k.Value + 4) / 5 * 192, k.Key); Object.DestroyImmediate(t);
            }
        }

        // TK の 記録には、字を 消す 時計(1100・900)や 始めの 読みこみ(6000)など 進行を 待たせない ものも 入る → 進行の 待ちだけを 比べる
        static readonly HashSet<string> Waits = new HashSet<string> { "120", "140", "160", "180", "220", "360", "400", "450", "500", "630", "700" };
        static List<string> Clean(IEnumerable<string> L) => L.Where(x => !(x.StartsWith("*wait ") && !Waits.Contains(x.Substring(6))) && !x.StartsWith("*pause") && x != "*se cursor" && x != "*se lvl" && x != "").ToList();

        static List<string> One(JObject sc)
        {
            var D = BattleData.LoadDefault(); var p = new BattleParty(D) { HeroName = "ミオ", Gold = 40 };
            foreach (var pm in (JArray)sc["party"]) p.AddMember((string)pm[0], (int)pm[1]);
            if (sc["items"] is JObject its) foreach (var kv in its.Properties()) p.Items[kv.Name] = (int)kv.Value; else p.Items["gum"] = 3;
            string one = (string)sc["one"], eact = (string)sc["eact"];
            var mob = D.Monsters.Where(m => m.Reg == 3 && !m.Metal).ToList();
            var en = new[] { mob[0], mob[0], mob[1] }.Select(d => { var q = d; if (eact != null) { q = d.Clone(); q.Acts = new[] { eact }; } return BattleSystem.MkEnemy(D, q, 3, "normal"); }).ToList();
            if (sc["dead"] != null) p.Member((string)sc["dead"]).Hp = 0;
            var bs = new BattleSystem(D, p, en, new BattleOptions { Region = 3, Diff = "normal" }, new Mulberry32((uint)(int)sc["seed"]));
            var esc = ((JArray)sc["escape"]).Select(x => (int)x).ToHashSet(); var log = new List<string> { "*se enc" }; var party = p.BattleM();
            Take(log, bs, bs.Start(), ref party);
            while (bs.Result == BattleResult.None)
            {
                int T = bs.Turn; log.Add("#" + T); if (T > 80) break;
                if (esc.Contains(T)) { Take(log, bs, bs.TryEscape(), ref party); continue; }
                if (bs.NobodyCanAct) { Take(log, bs, bs.RunTurn(new List<BattleCommand>()), ref party); continue; }
                Take(log, bs, bs.RunTurn(bs.CommandableMembers().Select(m =>
                {
                    if (one == null || m.Id != "hero") return BattleCommand.Defend(m);
                    var q = one.Split(':'); m.Mp = 400; var c = new BattleCommand { Actor = m, Id = q[1], Type = q[0] == "item" ? BattleCommandType.Item : q[0] == "skill" ? BattleCommandType.Skill : BattleCommandType.Spell };
                    string kind, tgt = null; if (q[0] == "item") kind = D.Items[q[1]].Kind; else { var a = (q[0] == "skill" ? D.Skills : D.Spells)[q[1]]; kind = a.Kind; tgt = a.Tgt; }
                    var al = p.AliveM(); var low = al[0]; foreach (var x in al) if (x.Hp < low.Hp) low = x;
                    if (kind == "revive") c.TargetAlly = p.BattleM().FirstOrDefault(x => x.Hp <= 0); else if (q[0] == "item" || tgt == "ally") c.TargetAlly = low; else if (tgt == "group") c.TargetGroup = bs.EnemyGroups()[0]; else if (tgt == "enemy" || tgt == "random") c.TargetEnemy = bs.AliveE().First();
                    return c;
                }).ToList()), ref party);
            }
            return log;
        }

        /// <param name="party">画面の 並び(ステップの 中で 入れかわる)</param>
        internal static void Take(List<string> log, BattleSystem bs, BattleStep st, ref List<PartyMember> party)
        {
            foreach (var e in st.Events)
                switch (e.Kind)
                {
                    case BattleEventKind.Log: log.Add("."); break;
                    case BattleEventKind.Swap: party = party.Select(m => m == e.Other ? e.Member : m).ToList(); break;
                    case BattleEventKind.Refresh: if (e.Party != null) party = e.Party.ToList(); break;
                    case BattleEventKind.Se: log.Add("*se " + e.Text); break;
                    case BattleEventKind.Won: log.Add("*me Victory1"); break;
                    case BattleEventKind.Wait: log.Add("*wait " + e.Ms); break;
                    case BattleEventKind.ActorAct: if (e.Text != "defend") log.Add("*wait 220"); break;
                    case BattleEventKind.EnemyAct: log.Add("*wait 160"); break;
                    case BattleEventKind.Effect: log.Add("*fx " + e.Text + " e" + bs.En.IndexOf(e.Enemy)); break;
                    case BattleEventKind.Result: if (e.Text == "escape") log.Add("*se escape"); else if (e.Text == "lose") log.Add("*me Gameover1"); break;
                    case BattleEventKind.Anim:
                        if (e.Text != null) log.Add($"*anim {e.Text} {(e.Enemy != null ? "e" + bs.En.IndexOf(e.Enemy) : "a" + party.IndexOf(e.Member))} {e.Scale.ToString(System.Globalization.CultureInfo.InvariantCulture)}"); else log.Add($"*fx {e.Fx} e{bs.En.IndexOf(e.Enemy)}");
                        if (e.Ms > 0) log.Add("*wait " + e.Ms); break;
                }
        }
    }
}
