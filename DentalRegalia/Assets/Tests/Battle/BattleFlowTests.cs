// 群れの 作り方(TK を 動かして 取った Fixtures/tk_troops.json と 照合)・パーティの 保存・蝕の 膜・叡智の問いの データ。
// fixture の 作り方: Fixtures/capture_tk_troops.js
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
    public class BattleFlowTests
    {
        static JObject fx;
        static BattleData data;

        [OneTimeSetUp]
        public void Load()
        {
            fx = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "Tests/Battle/Fixtures/tk_troops.json")));
            BattleData.ClearCache(); UraData.ClearCache();
            data = BattleData.LoadDefault();
        }

        static void SameTroop(JArray exp, List<Enemy> got, string tag)
        {
            Assert.AreEqual(exp.Count, got.Count, tag + " 数\n TK: " + string.Join(",", exp.Select(x => (string)x["name"])) + "\n C#: " + string.Join(",", got.Select(e => e.Def.Name)));
            for (int i = 0; i < exp.Count; i++)
            {
                var e = exp[i]; var g = got[i];
                Assert.AreEqual((string)e["name"], g.Def.Name, $"{tag} [{i}] 名前");
                Assert.AreEqual((int)e["hp"], g.MHp, $"{tag} [{i}] hp");
                Assert.AreEqual((int)e["atk"], g.Atk, $"{tag} [{i}] atk");
                Assert.AreEqual((int)e["exp"], g.Exp, $"{tag} [{i}] exp");
                Assert.AreEqual((int)e["gold"], g.Gold, $"{tag} [{i}] gold");
                Assert.AreEqual((double)e["ml"], g.Ml, 1e-9, $"{tag} [{i}] ml");
            }
        }

        // ---------------- 群れ ----------------
        [Test]
        public void RegionTroop_MatchesTkMakeTroop()
        {
            int n = 0;
            foreach (JObject c in (JArray)fx["region"])
            {
                var p = new BattleParty(data); p.AddMember("hero", (int)c["lv"]);
                var r = (int)c["r"]; var diff = (string)c["diff"];
                var res = TroopFactory.Make(data, p, "region" + r, null, false, false, diff, new Mulberry32((uint)(int)c["seed"]));
                SameTroop((JArray)c["troop"], res.Troop, $"region{r} lv{c["lv"]} seed{c["seed"]} {diff}");
                n++;
            }
            Assert.AreEqual(((JArray)fx["region"]).Count, n); Assert.Greater(n, 1000);
        }

        [Test]
        public void KidTroop_MatchesTk()
        {
            foreach (JObject c in (JArray)fx["kid"])
            {
                var id = (string)c["id"];
                var res = TroopFactory.Make(data, new BattleParty(data), "kid:" + id, null, true, true, (string)c["diff"], new Mulberry32((uint)(int)c["seed"]));
                SameTroop((JArray)c["troop"], res.Troop, $"kid {id} seed{c["seed"]} {c["diff"]}");
                Assert.IsTrue(res.Kid);
            }
        }

        [Test]
        public void UraTroop_MatchesTk()
        {
            foreach (JObject c in (JArray)fx["ura"])
            {
                int f = (int)c["f"];
                var res = TroopFactory.Make(data, new BattleParty(data), "ura:f" + f, null, false, true, (string)c["diff"], new Mulberry32((uint)(int)c["seed"]));
                SameTroop((JArray)c["troop"], res.Troop, $"ura f{f} seed{c["seed"]} {c["diff"]}");
                Assert.IsTrue(res.Ura); Assert.IsFalse(res.Boss);
            }
        }

        [Test]
        public void Bosses_MatchTk_IncludingBossFixAndRename()
        {
            foreach (JObject c in (JArray)fx["boss"])
            {
                string id = c["n"] != null ? "boss" + (int)c["n"] : "ura:" + (string)c["ura"];
                var res = TroopFactory.Make(data, new BattleParty(data), id, null, false, true, (string)c["diff"], new FixedBattleRandom(0.5));
                SameTroop((JArray)c["troop"], res.Troop, id + " " + c["diff"]);
                Assert.IsTrue(res.Boss, id);
                if (c["n"] != null) Assert.AreEqual((int)c["n"], res.BossIndex);
            }
            Assert.AreEqual("骨竜ボルカース", data.Bosses[6].Name);
        }

        [Test]
        public void StoryBosses_ViceAndCrow_MatchTk()
        {
            // bosses.json の extra(書き出し)を 読み、TK の mkEnemy(VX.BOSS, 7) / mkEnemy(CROW, 0) と 一致する
            foreach (JObject c in (JArray)fx["extra"])
            {
                string id = (string)c["id"], diff = (string)c["diff"];
                IBattleRandom rr = c["seed"] != null ? new Mulberry32((uint)(int)c["seed"]) : (IBattleRandom)new FixedBattleRandom(0.5);
                var res = TroopFactory.Make(data, new BattleParty(data), id, null, id.StartsWith("kid:"), true, diff, rr);
                Assert.IsNull(res.Error, id);
                SameTroop((JArray)c["troop"], res.Troop, id + " " + diff + " seed" + c["seed"]);
                // nakama.js 253:群れ(puruFoes / rot)以外は boss
                Assert.AreEqual(id != "kid:puruFoes" && id != "kid:rot", res.Boss, id);
            }
            var vice = TroopFactory.Make(data, new BattleParty(data), "vice", null, false, false, "normal", new FixedBattleRandom(0.5));
            Assert.AreEqual(3, vice.Region, "nakama.js 538 battle(..., { r: 3 })");
            Assert.AreEqual("field_3", vice.Back.Name);
            Assert.AreEqual(TroopResult.BgmDemon, vice.Bgm);
            Assert.AreEqual("dark", vice.Troop[0].Resist, "TK の resist:['dark']");
            var viceFall = TroopFactory.Make(data, new BattleParty(data), "vice", null, false, false, "normal", new FixedBattleRandom(0.5), fall: true);
            Assert.AreEqual("field_3_fall", viceFall.Back.Name);
            var crow = TroopFactory.Make(data, new BattleParty(data), "kid:crow", null, true, true, "normal", new FixedBattleRandom(0.5));
            Assert.AreEqual("ヤミガラス", crow.Troop[0].Name); Assert.IsTrue(crow.Kid); Assert.AreEqual("nbb_forest", crow.Back.Name);
            Assert.AreEqual(TroopResult.BgmBoss, crow.Bgm);
            Assert.AreEqual(TroopResult.BgmDemon, TroopFactory.Make(data, new BattleParty(data), "boss9", null, false, true, "normal", new FixedBattleRandom(0.5)).Bgm);
            Assert.AreEqual(TroopResult.BgmBoss, TroopFactory.Make(data, new BattleParty(data), "boss3", null, false, true, "normal", new FixedBattleRandom(0.5)).Bgm);
            Assert.AreEqual(TroopResult.BgmBattle, TroopFactory.Make(data, new BattleParty(data), "region3", null, false, false, "normal", new FixedBattleRandom(0.5)).Bgm);
        }

        [Test]
        public void KidScriptBattles_MatchTk()
        {
            // 序章の 台本の 戦闘(nakama.js 248-253):6種 全部が fixture に あり、森の 背景・kid 扱い
            var ids = ((JArray)fx["extra"]).Select(c => (string)c["id"]).Distinct().ToList();
            foreach (var id in new[] { "kid:puruFoes", "kid:grin", "kid:rot", "kid:iwao", "kid:lux", "kid:crow" })
            {
                Assert.Contains(id, ids, "TK から 取った 群れ");
                var res = TroopFactory.Make(data, new BattleParty(data), id, null, true, true, "normal", new Mulberry32(3));
                Assert.IsNull(res.Error, id); Assert.IsTrue(res.Kid, id); Assert.AreEqual("nbb_forest", res.Back.Name, id); Assert.AreEqual(0, res.Region, id);
                Assert.AreEqual(res.Boss ? TroopResult.BgmBoss : TroopResult.BgmBattle, res.Bgm, id);
            }
            Assert.AreEqual("grin", data.KidFoes["grin"].Nk);
            // 闇に 堕ちた 仲間 nk:<id>(nakama.js 250):8種、r = MON[id].reg、迷宮の 背景、boss の 曲、逃げられない のは 台本の canEscape:false
            foreach (var id in new[] { "puru", "pokkle", "ciel", "kohaku", "grin", "yata", "iwao", "lux" })
            {
                Assert.Contains("nk:" + id, ids);
                var res = TroopFactory.Make(data, new BattleParty(data), "nk:" + id, null, false, true, "normal", new Mulberry32(3));
                Assert.IsNull(res.Error, id); Assert.IsTrue(res.Boss); Assert.AreEqual(TroopResult.BgmBoss, res.Bgm);
                Assert.AreEqual(data.DarkFoes[id].Reg, res.Region); Assert.AreEqual(TroopFactory.BackFor(res.Region, true, false).Name, res.Back.Name);
                Assert.IsTrue(res.Troop[0].Name.StartsWith("闇の "), res.Troop[0].Name);
            }
            foreach (JObject c in (JArray)fx["extra"]) if (((string)c["id"]).StartsWith("nk:")) Assert.AreEqual((int)c["r"], data.DarkFoes[((string)c["id"]).Substring(3)].Reg);
            Assert.IsNull(data.KidFoes["rot"].Nk);
        }

        /// <summary>少しずつ 読む(Warm)途中で 問題が 要っても、残りを 読み切って 同じ 並びに なる。</summary>
        [Test]
        public void QuizBank_PartialWarmIsSame()
        {
            var F = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static; var T = typeof(QuizBank);
            var ids = QuizBank.All.Select(q => q.id + q.q.Length + "/" + q.c.Length).ToArray();
            T.GetMethod("ResetStatics", F).Invoke(null, null);
            T.GetMethod("BeginParse", F).Invoke(null, new object[] { Resources.Load<TextAsset>("BattleQuiz/quiz") });
            var it = (IEnumerator<bool>)T.GetField("parse", F).GetValue(null); for (int i = 0; i < 1234; i++) Assert.IsTrue(it.MoveNext());
            CollectionAssert.AreEqual(ids, QuizBank.All.Select(q => q.id + q.q.Length + "/" + q.c.Length).ToArray());
        }

        /// <summary>問題(オリジナル 5,013 + 国試過去問 1,906)が、数・並び・問題文・選択肢・正答・解説・文献まで TK と 同じ。</summary>
        [Test]
        public void QuizBank_MatchesTk()
        {
            var tk = File.ReadAllLines(Path.Combine(Application.dataPath, "Tests/Battle/Fixtures/tk_quiz.txt")); var all = QuizBank.All;
            Assert.AreEqual(6919, tk.Length); Assert.AreEqual(tk.Length, all.Count); Assert.AreEqual(1906, all.Count(QuizBank.IsKako));
            for (int i = 0; i < tk.Length; i++)
            {
                var q = all[i]; var s = $"id={q.id}\ns={q.s}\nt={q.t}\nq={q.q}\ne={q.e}\nr={q.r}\na={string.Join(",", q.a)}\n" + string.Concat(q.c.Select((x, k) => $"c{k}={x}\n"));
                ulong h = 0xcbf29ce484222325; foreach (var b in System.Text.Encoding.UTF8.GetBytes(s)) h = (h ^ b) * 0x100000001b3;
                Assert.AreEqual(tk[i], q.id + " " + h.ToString("x16"), q.id);
                Assert.IsTrue(q.a.Length > 0 && q.a.All(a => a >= 0 && a < q.c.Length), q.id + " 正答の 番号");
                Assert.IsTrue(QuizBank.Judge(q, q.a.Reverse().ToList()) && (q.a.Length == 1 || !QuizBank.Judge(q, q.a.Skip(1).ToList())), q.id + " 判定");
            }
        }

        [Test]
        public void KidQuiz_MatchesTk()
        {
            // kinri_story.js 564 KQ(capture_tk_bond.js → tk_kidquiz.json)と QuizBank.Kid(kid.json)が 同じ
            var tk = JArray.Parse(System.IO.File.ReadAllText(Path.Combine(Application.dataPath, "Tests/Battle/Fixtures/tk_kidquiz.json")));
            Assert.AreEqual(tk.Count, QuizBank.Kid.Count);
            for (int i = 0; i < tk.Count; i++)
            {
                var a = tk[i]; var b = QuizBank.Kid[i];
                Assert.AreEqual((string)a["id"], b.id); Assert.AreEqual((string)a["q"], b.q); Assert.AreEqual((string)a["e"], b.e);
                CollectionAssert.AreEqual(a["c"].Select(x => (string)x).ToArray(), b.c, b.id);
                CollectionAssert.AreEqual(a["a"].Select(x => (int)x).ToArray(), b.a, b.id);
            }
            for (int i = 0; i < 30; i++) Assert.IsTrue(QuizBank.PickQuestion(true).id.StartsWith("KID-"));
            Assert.AreEqual("序章", QuizBank.Tag(QuizBank.Kid[0]));
        }

        [Test]
        public void EnemyArt_NoPlaceholder_ForAllExportedNames()
        {
            // monsters.json・bosses.json(extra 含む)・ura.json・序章の 相手 の 全員に 本物の 絵が ある(代用・手続きの 仮の 絵が 0)
            // EnemyArt は 表示側(Assembly-CSharp)なので 反射で 呼ぶ
            var t = Type.GetType("DentalRegalia.Battle.EnemyArt, Assembly-CSharp");
            Assert.IsNotNull(t, "EnemyArt");
            var load = t.GetMethod("Load", new[] { typeof(MonsterDef) }); var pathFor = t.GetMethod("PathFor");
            var ovr = (System.Collections.Generic.IDictionary<string, string>)t.GetField("Override").GetValue(null);
            var names = new List<string>();
            names.AddRange(data.Monsters.Select(m => m.Name)); names.AddRange(data.Bosses.Select(m => m.Name));
            names.AddRange(data.Extra.Values.Select(m => m.Name)); names.AddRange(data.KidFoes.Values.Select(m => m.Name)); names.AddRange(data.DarkFoes.Values.Select(m => m.Name));
            var ura = JObject.Parse(Resources.Load<TextAsset>("TK/data/ura").text);
            foreach (var k in new[] { "MON", "BOSS" }) foreach (var p in ((JObject)ura[k]).Properties()) names.Add((string)p.Value["name"]);
            names = names.Distinct().ToList();
            var bad = new List<string>();
            foreach (var n in names)
            {
                var def = data.FindMonster(n) ?? new MonsterDef { Name = n };
                if (pathFor.Invoke(null, new object[] { n }) == null) bad.Add(n + "(対応なし)");
                else if (load.Invoke(null, new object[] { def }) == null) bad.Add(n + "(絵が 読めない)");
            }
            // 書き出しで procedural:true(手続きの 仮の 絵)の ものは、TK が 実際に 描く 絵(BattleArt/)に 置きかえて いること
            foreach (var file in new[] { "TK/data/monsters", "TK/data/bosses", "TK/data/ura" })
                foreach (var v in JObject.Parse(Resources.Load<TextAsset>(file).text).Descendants().OfType<JObject>())
                    if ((bool?)v["procedural"] == true && v["name"] != null && !ovr.ContainsKey((string)v["name"])) bad.Add((string)v["name"] + "(手続きの 仮の 絵)");
            Assert.AreEqual(0, bad.Count, string.Join(", ", bad));
            Assert.Greater(names.Count, 80);
            Assert.AreEqual("BattleArt/ub_gaius", pathFor.Invoke(null, new object[] { "門送りの祖 ガイウス" }));
            Assert.AreEqual("enemies/b_vice", pathFor.Invoke(null, new object[] { "黒槍のヴァイス" }));
            Assert.AreEqual("enemies/kid_crow", pathFor.Invoke(null, new object[] { "ヤミガラス" }));
        }

        [Test]
        public void NamedEnemies_EmptyTroopId_MashaRescue()
        {
            // npc2.js 150:[mkEnemy(weakest, 0) ×2] を battle(troop, { r: 0 })。F0 は フィールド → 背景は field_0(grass)
            var weakest = data.Monsters.Where(m => m.Reg == 0).OrderBy(m => m.Ml).First();
            Assert.AreEqual("プルゼリー", weakest.Name);
            var rng = new Mulberry32(9);
            var res = TroopFactory.Make(data, new BattleParty(data), "", new[] { "プルゼリー", "プルゼリー" }, false, false, "normal", rng);
            Assert.IsNull(res.Error);
            Assert.AreEqual(2, res.Troop.Count); Assert.IsTrue(res.Troop.All(e => e.Name == "プルゼリー"));
            Assert.AreEqual(BattleSystem.MkEnemy(data, weakest, 0, "normal").MHp, res.Troop[0].MHp);
            Assert.IsFalse(res.Boss); Assert.AreEqual(0, res.Region); Assert.AreEqual("field_0", res.Back.Name); Assert.AreEqual(TroopResult.BgmBattle, res.Bgm);
            Assert.AreEqual(new Mulberry32(9).Next(), rng.Next(), "名前だけの 依頼で 乱数を 使わない(TK も 群れを 作らない)");
            Assert.AreEqual("field_0_fall", TroopFactory.FallName("field_0", true));
            Assert.AreEqual("field_0", TroopFactory.FallName("field_0", false));
            Assert.AreEqual("field_7", TroopFactory.FallName("field_7", true), "mvassets.js 156: r <= 6 だけ");
            Assert.AreEqual("dungeon_2", TroopFactory.FallName("dungeon_2", true));
            Assert.AreEqual("field_6_fall", TroopFactory.BackFor(6, false, true).Name);
            Assert.AreEqual("dungeon_6", TroopFactory.BackFor(6, true, true).Name);
        }

        [Test]
        public void BossBattlebacks_FollowNbbKey()
        {
            BattlebackInfo B(string id) => TroopFactory.Make(data, new BattleParty(data), id, null, false, true, "normal", new FixedBattleRandom(0.5)).Back;
            Assert.AreEqual("dungeon_1", B("boss1").Name);
            Assert.AreEqual("nbb_throne", B("boss8").Name);
            Assert.IsTrue(B("boss9").Dark);
            Assert.AreEqual("nbb_sky", B("boss10").Name);
            Assert.AreEqual("nbb_prison", B("ura:gaius").Name);
            var c3 = B("ura:c3"); Assert.AreEqual("nbb_throne", c3.Name); Assert.IsTrue(c3.Pale);
            Assert.AreEqual("nbb_forest", B("kid:K1").Name);
        }

        // ---------------- パーティ ----------------
        [Test]
        public void PartySave_RoundTrip_WithEquipsKeysBenched()
        {
            var p = PartySave.NewGame(data, "ミオ");
            Assert.AreEqual(40, p.Gold); Assert.AreEqual(3, p.ItemCount("gum")); Assert.AreEqual(0, p.Equips.Count); Assert.AreEqual(0, p.Keys.Count);
            p.JoinParty("rin", 3); p.JoinParty("ganz", 1);
            p.AddEquip("tweezer", 2); p.AddKey("crown0"); p.AddKey("crown0"); p.LastTown = 3; p.Repel = 12;
            p.SetEquip(p.Member("rin"), "w", "tweezer");   // 元の tweezer を 外して 在庫へ → 在庫 2(+1 -1)
            Assert.AreEqual(2, p.EquipCount("tweezer"));
            p.LeaveParty("ganz");
            Assert.IsFalse(p.Has("ganz")); Assert.IsNotNull(p.Member("ganz"));
            var json = PartySave.ToJson(p, "ronin");
            var q = PartySave.FromJson(data, json, "ミオ", p.Gold, out var diff);
            Assert.AreEqual("ronin", diff);
            CollectionAssert.AreEqual(p.Members.Select(m => m.Id), q.Members.Select(m => m.Id));
            Assert.AreEqual(2, q.EquipCount("tweezer")); CollectionAssert.AreEqual(new[] { "crown0" }, q.Keys);
            Assert.AreEqual(3, q.LastTown); Assert.AreEqual(12, q.Repel);
            Assert.IsTrue(q.Benched.ContainsKey("ganz"));
            // 再加入:前に いた人は レベルを 保つ(state.js 52-58)
            int lv = q.Member("ganz").Lv; var g = q.JoinParty("ganz", 1); Assert.AreEqual(lv, g.Lv); Assert.IsTrue(q.Has("ganz"));
        }

        [Test]
        public void JoinParty_LevelRule()
        {
            var p = PartySave.NewGame(data, "ミオ");
            p.SetLevel(p.Members[0], 10);
            var r = p.JoinParty("rin", 1);                 // max(1, round(10-1)) = 9
            Assert.AreEqual(9, r.Lv);
            var s = p.JoinParty("salt", 20);               // max(20, round(9.5-1)) = 20
            Assert.AreEqual(20, s.Lv);
            Assert.AreEqual(p.Mhp(s), s.Hp);
        }

        // ---------------- 蝕の 膜(nakama.js 3391-3468) ----------------
        BattleSystem FinalBoss(bool withPf, out Enemy boss, out PartyMember hero, out PartyMember salt)
        {
            var p = new BattleParty(data) { HeroName = "ミオ" };
            hero = p.AddMember("hero", 99); salt = p.AddMember("salt", 99);
            hero.Eq["w"] = BattleSystem.GZ;
            if (withPf) salt.Eq["w"] = BattleSystem.PF;
            boss = BattleSystem.MkEnemy(data, data.Bosses[9], 8, "normal");
            var bs = new BattleSystem(data, p, new List<Enemy> { boss }, new BattleOptions { Region = 8, Boss = true }, new Mulberry32(5));
            bs.Start();
            return bs;
        }

        [Test]
        public void HolyLock_BossCannotFallWithoutPerforin()
        {
            var bs = FinalBoss(false, out var boss, out var hero, out var salt);
            Assert.IsTrue(boss.HolyLock);
            boss.Hp = 1;
            var step = bs.RunTurn(new List<BattleCommand> { BattleCommand.Attack(hero, boss), BattleCommand.Attack(salt, boss) });
            Assert.IsTrue(boss.Alive, "膜が 閉じている 間は 倒れない");
            Assert.GreaterOrEqual(boss.Hp, 1);
            var log = step.Events.Where(e => e.Kind == BattleEventKind.Log).Select(e => e.Text).ToList();
            Assert.IsTrue(log.Any(t => t.Contains("崩れない")), string.Join("\n", log));
        }

        [Test]
        public void HolyLock_PerforinOpensThenGranzymeFinishes()
        {
            var bs = FinalBoss(true, out var boss, out var hero, out var salt);
            // ソルトが 先に 動くよう 主人公は 遅く する 代わりに 2ターン 続ける
            for (int t = 0; t < 6 && boss.Alive && bs.Result == BattleResult.None; t++)
            {
                boss.Hp = Math.Min(boss.Hp, 3);
                hero.Hp = bs.S.Mhp(hero); salt.Hp = bs.S.Mhp(salt);
                bs.RunTurn(new List<BattleCommand> { BattleCommand.Attack(salt, boss), BattleCommand.Attack(hero, boss) });
            }
            Assert.IsFalse(boss.Alive, "パーフォリンで 開き グランザイムで とどめ");
            Assert.AreEqual(BattleResult.Win, bs.Result);
        }

        // ---------------- 絆・交流(戦闘で 閉じている 分) ----------------
        [Test]
        public void BondAndKz_SkillsAndWinCounts()
        {
            var p = new BattleParty(data) { HeroName = "ミオ" };
            var hero = p.AddMember("hero", 30); var puru = p.AddMember("puru", 30); var rin = p.AddMember("rin", 30);
            var baseHero = p.KnownSkills(hero).Count; var basePuru = p.KnownSkills(puru).Count;
            // 絆 Lv3:puru は 段2 の nkb_puru、主人公は 段3 の nkh_puru(nk_data.js 828)
            p.Bond["puru"] = new JObject { ["lv"] = 3 };
            CollectionAssert.Contains(p.KnownSkills(puru), "nkb_puru");
            CollectionAssert.Contains(p.KnownSkills(hero), "nkh_puru");
            CollectionAssert.DoesNotContain(p.KnownSkills(puru), "nkb2_puru");
            // ciel の nkh_ciel は じゅもん(NKD.BOND_SPELLS)
            p.Bond["ciel"] = new JObject { ["lv"] = 3 };
            CollectionAssert.Contains(p.KnownSpells(hero), "nkh_ciel"); CollectionAssert.DoesNotContain(p.KnownSkills(hero), "nkh_ciel");
            // 交流で 覚えた 技(S.kz.sk)
            p.Kz["sk"] = new JObject { ["rin"] = new JArray("kz_rin5") };
            CollectionAssert.Contains(p.KnownSkills(rin), "kz_rin5");
            // 序章は 使えない
            p.Kid = true;
            Assert.AreEqual(baseHero, p.KnownSkills(hero).Count); Assert.AreEqual(basePuru, p.KnownSkills(puru).Count);
            p.Kid = false;

            // 勝った ときの 数え
            var e1 = BattleSystem.MkEnemy(data, data.FindMonster("プルゼリー"), 2, "normal");
            var e2 = BattleSystem.MkEnemy(data, data.FindMonster("プルゼリー"), 2, "normal");
            e1.Alive = false; e1.Hp = 0; e2.Alive = false; e2.Hp = 0;
            rin.Hp = 0;   // 倒れている
            p.CountWin(p.BattleM(), new List<Enemy> { e1, e2 }, 2);
            Assert.AreEqual(1, (int)p.Kz["w"]["hero"]); Assert.IsNull(p.Kz["w"]["rin"], "倒れていた 仲間は 交流の 勝ちに 数えない(aliveM)");
            Assert.AreEqual(2, (int)p.Kz["kill"]["jelly"]); Assert.AreEqual(2, (int)p.Kz["rk"]["2"]);
            Assert.AreEqual(1, (int)p.Bond["puru"]["c"]["wins"]); Assert.AreEqual(0, (int)p.Bond["puru"]["c"]["clean"], "だれか 倒れていたら clean は 増えない");
            Assert.AreEqual(2, (int)p.Bond["puru"]["c"]["fam"]["jelly"]);
            Assert.IsNull(p.Bond["hero"], "絆は 仲間モンスターだけ");
            rin.Hp = 10;
            p.CountWin(p.BattleM(), new List<Enemy> { e1 }, 9);
            Assert.AreEqual(1, (int)p.Bond["puru"]["c"]["clean"]); Assert.AreEqual(1, (int)p.Kz["rk"]["7"], "地方は min(7, r)");
            p.Kid = true; p.CountWin(p.BattleM(), new List<Enemy> { e1 }, 0); Assert.AreEqual(2, (int)p.Kz["w"]["hero"], "序章は 数えない");
            // 保存と 読み込み
            var q = PartySave.FromJson(data, PartySave.ToJson(p), "ミオ", 0, out _);
            Assert.AreEqual(3, q.BondLv("puru")); CollectionAssert.Contains(q.KnownSkills(q.Member("rin")), "kz_rin5");
            Assert.AreEqual(2, (int)q.Kz["w"]["hero"]);
        }

        // ---------------- 叡智の問い ----------------
        [Test]
        public void QuizBank_LoadsTkQuestions()
        {
            Assert.AreEqual(5013, QuizBank.All.Count(q0 => !QuizBank.IsKako(q0)), "TK data/qb.js の QB");
            Assert.AreEqual(12, QuizBank.Kid.Count, "kinri_story.js の KQ");
            var q = QuizBank.All.First(x => x.id == "N10-C1-001");
            Assert.AreEqual(new[] { 0 }, q.a);
            Assert.IsTrue(QuizBank.Judge(q, new HashSet<int> { 0 }));
            Assert.IsFalse(QuizBank.Judge(q, new HashSet<int> { 1 }));
            var multi = QuizBank.All.First(x => x.a.Length > 1);
            Assert.IsTrue(QuizBank.Judge(multi, new HashSet<int>(multi.a)));
            Assert.IsFalse(QuizBank.Judge(multi, new HashSet<int> { multi.a[0] }));
            var pinned = QuizBank.All.FirstOrDefault(x => x.c.Any(c => c.StartsWith("いずれも") || c.StartsWith("上記")));
            if (pinned != null)
            {
                var o = QuizBank.ShuffledOrder(pinned);
                int last = o.Last(); StringAssert.IsMatch("^(いずれも|上記|以上の|すべて正しい|該当なし)", pinned.c[last]);
                CollectionAssert.AreEquivalent(Enumerable.Range(0, pinned.c.Length), o);
            }
            Assert.AreEqual("オリジナル問題", QuizBank.Tag(q));
            Assert.IsNotNull(QuizBank.PickQuestion(false)); Assert.IsTrue(QuizBank.PickQuestion(true).id.StartsWith("KID-"));
        }

        [Test]
        public void NeedsQuiz_FollowsOptQuiz()
        {
            var p = new BattleParty(data); var h = p.AddMember("hero", 5);
            var e = BattleSystem.MkEnemy(data, data.Monsters[0], 0, "normal");
            var bs = new BattleSystem(data, p, new List<Enemy> { e }, new BattleOptions { Diff = "normal" }, new Mulberry32(1));
            bs.Start();
            Assert.AreEqual(1, bs.Turn, "TK は 最初の 入力で BT.turn=1");
            Assert.IsTrue(bs.QuizNow("std"), "雑魚は 最初だけ"); Assert.IsTrue(bs.QuizNow("turn")); Assert.IsTrue(bs.QuizNow("half"));
            Assert.IsFalse(bs.QuizNow("off")); Assert.IsFalse(bs.QuizNow("boss"));
            Assert.IsTrue(bs.AskNeeded("std")); Assert.IsFalse(bs.AskNeeded("std"), "1ターンに 1回だけ");
            Assert.AreEqual(0, bs.Kt); bs.KtAnswer(true, false); Assert.AreEqual(1, bs.Kt); bs.KtAnswer(true, true); Assert.AreEqual(3, bs.Kt); bs.KtAnswer(false, true); Assert.AreEqual(2, bs.Kt);
            Assert.AreEqual(1.7, bs.KtMul(1)); Assert.AreEqual(2.3, bs.KtMul(2)); Assert.AreEqual(3, bs.KtMul(3));
            foreach (var m in p.Members) m.St.Clear(); h.Hp = p.Mhp(h); bs.KtHold = true; bs.RunTurn(new List<BattleCommand> { BattleCommand.Defend(h) });
            if (bs.Result == BattleResult.None) { Assert.AreEqual(2, bs.Kt, "ためると 残る"); Assert.IsFalse(bs.QuizNow("std"), "雑魚の 2ターン目"); }
            var pt = new BattleSystem(data, p, new List<Enemy> { e }, new BattleOptions { Diff = "patient" }, new Mulberry32(1));
            Assert.IsFalse(pt.AskNeeded("turn"));
        }

        // ---------------- 回想の 2 戦(nakama.js 5595-5650) ----------------
        [Test]
        public void Recall_ShadowAndDuel()
        {
            var p = new BattleParty(data) { HeroName = "ルクス" }; p.AddMember("lux", 40);
            var sh = TroopFactory.Make(data, p, "s2:shadow", null, false, true, "normal", new Mulberry32(1));
            Assert.IsNull(sh.Error); Assert.IsTrue(sh.Recall); Assert.IsFalse(sh.Boss); Assert.AreEqual(2, sh.Troop.Count);
            Assert.IsTrue(sh.Troop.All(e => e.Name == "おどる影" && e.Ml == 24 && e.Def.ArtName != null));
            for (int seed = 1; seed <= 10; seed++)
            {
                p.HealAll();
                var du = TroopFactory.Make(data, p, "s2:duel", null, false, true, "normal", new Mulberry32(1)); var e = du.Troop[0];
                Assert.IsTrue(du.Duel && du.Recall); Assert.AreEqual("兜の騎士", e.Name); Assert.AreEqual(99999, e.Hp); Assert.AreEqual(0, e.Exp);
                var bs = new BattleSystem(data, p, du.Troop, new BattleOptions { Region = 0, NoEscape = true, NoQuiz = true, Duel = true, Diff = "normal" }, new Mulberry32((uint)seed));
                var log = new List<string>(); void Take(BattleStep st) => log.AddRange(st.Events.Where(x => x.Kind == BattleEventKind.Log).Select(x => x.Text));
                Take(bs.Start()); Assert.IsFalse(bs.AskNeeded("turn"));
                while (bs.Result == BattleResult.None) { Assert.LessOrEqual(bs.Turn, 4); Take(bs.RunTurn(bs.AutoCommands())); }
                Assert.AreEqual(BattleResult.Lose, bs.Result);
                if (bs.Turn == 4) Assert.IsTrue(log.Contains("槍が、喉当ての すき間を 抜けた。"));
                Assert.IsFalse(log.Any(t => t.Contains("ヴァイス")), "名前は 言いかえる");
            }
        }

        // ---------------- 負けた あとの 一言 ----------------
        [Test]
        public void DefeatHint_PicksWhatApplies()
        {
            var p = PartySave.NewGame(data, "ミオ"); var hero = p.Members[0]; hero.Lv = 20; p.Gold = 500; var fl = new HashSet<string>();
            string w = data.Equips.Keys.First(k => data.Equips[k].Slot == "w" && p.CanEquip(hero, k) && !hero.Eq.ContainsValue(k));
            var shop = new[] { new KeyValuePair<string, long>(w, 500) }; double g = 9;
            List<string> L(int top, double ml) => DefeatHint.Lines(data, p, "町", shop, id => id == w ? g : 5, top, ml, fl.Contains);
            var ids = data.DarkFoes.Where(k => k.Value.Reg == 0).Select(k => k.Key).ToList(); Assert.IsNotEmpty(ids);
            var three = L(0, 24); Assert.AreEqual(2, three.Count, "2行まで"); Assert.AreEqual("町の 店に、いまより 強い 装備が ありそうだ。", three[0]); StringAssert.Contains("黒い もや", three[1]);
            p.Gold = 499; StringAssert.Contains("黒い もや", L(0, 23).Single(), "Lv20 は 23-3 に 届く"); Assert.IsEmpty(L(-1, 23), "闇の 仲間の 戦いでは 数えない");
            foreach (var id in ids) fl.Add("nkBack_" + id);
            Assert.IsEmpty(L(0, 23)); Assert.AreEqual("まだ 少し、力が 足りない。(いま Lv20　めやす Lv21)", L(0, 24).Single());
            Assert.IsNotEmpty(L(1, 23), "次の 地方の 仲間"); p.Gold = 500; Assert.AreEqual(1, L(0, 23).Count);
            p.Equips[w] = 1; Assert.IsEmpty(L(0, 23), "手持ちに 同じ 物が あれば 言わない"); p.Equips.Remove(w); g = 5; Assert.IsEmpty(L(0, 23), "得が なければ 言わない");
            g = 9; Assert.AreEqual(4, DefeatHint.Gain(data, p, shop, id => id == w ? g : 5), 1e-6, "着けている 物との 差"); p.Gold = 499; Assert.AreEqual(0, DefeatHint.Gain(data, p, shop, id => id == w ? g : 5), "買えなければ 0");
        }

        // ---------------- もう一度(箱を 保つ) ----------------
        [Test]
        public void Retry_RestoresIntoSameBoxes()
        {
            var p = PartySave.NewGame(data, "ミオ"); p.JoinParty("rin", 5); p.Items["gum"] = 4; p.SetTac("rin", "bal"); p.Members[0].Hp -= 3;
            var hero = p.Members[0]; var items = p.Items; long gold = p.Gold; var snap = PartySave.ToJson(p, "normal");
            p.Items["gum"] = 0; p.Items["aed"] = 2; hero.Lv = 9; hero.Hp = 0; hero.St.Set("poison", 1); p.Gold = 3; p.Members.Reverse();
            Assert.IsTrue(PartySave.RestoreInto(p, snap, gold, false));
            Assert.AreSame(hero, p.Members[0]); Assert.AreSame(items, p.Items); Assert.AreEqual(snap, PartySave.ToJson(p, "normal")); Assert.AreEqual(gold, p.Gold);
            Assert.AreEqual(p.Mhp(hero) - 3, hero.Hp); Assert.IsFalse(hero.St.Has("poison"));
            PartySave.RestoreInto(p, snap, gold, true); Assert.AreEqual(p.Mhp(hero), hero.Hp);
        }

        /// <summary>捕まった 輪は その場で 出て、ほどけた 知らせと いっしょに 消える(TK は 毎コマ いまの 状態で 描く)</summary>
        [Test]
        public void HeldMark_FollowsEachEvent()
        {
            int caught = 0, freed = 0;
            for (uint seed = 1; seed <= 40 && (caught == 0 || freed == 0); seed++)
            {
                var p = new BattleParty(data); p.Members.Add(new PartyMember { Id = "hero", Lv = 30 }); p.Members.Add(new PartyMember { Id = "rin", Lv = 30 }); foreach (var m in p.Members) { m.Hp = p.Mhp(m); m.Mp = p.Mmp(m); }
                var e = BattleSystem.MkEnemy(data, data.FindMonster("モリグモ"), 1); e.Hp = e.MHp = 100000; e.Atk = 1;
                var bs = new BattleSystem(data, p, new List<Enemy> { e }, new BattleOptions { Region = 1, NoQuiz = true, Diff = "normal" }, new Mulberry32(seed)); bs.Start();
                for (int t = 0; t < 12; t++)
                {
                    bool was = p.Members.Any(m => bs.ActorMarkOf(m) == 1);
                    foreach (var ev in bs.RunTurn(p.Members.Select(m => BattleCommand.Attack(m, e)).ToList()).Events)
                    {
                        Assert.IsNotNull(ev.PartyMarks); bool now = ev.PartyMarks.Contains(1); string x = ev.Kind == BattleEventKind.Log ? ev.Text : "";
                        if (x.Contains("からめとった")) { Assert.IsTrue(now, x); caught++; was = true; }
                        if (x.Contains("自由に なった")) { Assert.IsFalse(now, x); Assert.IsTrue(was); freed++; was = false; }
                    }
                }
            }
            Assert.Greater(caught, 0); Assert.Greater(freed, 0);
        }
    }
}
