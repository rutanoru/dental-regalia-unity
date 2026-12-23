// 本編 step 0→18 と 後日譚(白の塔・王城の地下)を、World の 歩き なしで 順に 進める EditMode 試験。
// 文は 出さず(HeadlessStage)、選択は いつも 最初、戦闘は 勝ち。台本の 後ごとに TK の 記録(StoryTkExpect)と 比べる。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using DentalRegalia.Battle;
using NUnit.Framework;
using UnityEngine;

namespace DentalRegalia.Story.Tests
{
    public class StoryScenarioTests
    {
        SaveData m_oldState;
        IStoryStage m_oldStage;
        HeadlessStage m_stage;
        readonly List<string> m_bad = new List<string>();
        readonly List<string> m_ran = new List<string>();

        static FieldInfo StateField => typeof(GameFlow).GetField("s_state", BindingFlags.NonPublic | BindingFlags.Static);

        [SetUp]
        public void SetUp()
        {
            // Editor で 別の 確かめ(Play など)が 残した 台本の 状態を 消す
            typeof(StoryRunner).GetMethod("ResetStatics", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            m_oldState = (SaveData)StateField.GetValue(null);
            StateField.SetValue(null, new SaveData { heroName = "{H}" });
            PartyStore.Clear();
            PartyStore.NewGame();
            m_oldStage = StoryRunner.Stage;
            m_stage = new HeadlessStage();
            StoryRunner.Stage = m_stage;
            StoryRunner.RunSync = true;
            StoryRunner.ScriptFinished += OnFinished;
            StoryDirector.KinriSeenOverride = true;    // 2回目からの はじめから(幼いころの 序章を 飛ばせる)
            StoryState.PersistKinriSeen = false;
            m_bad.Clear(); m_ran.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            StoryRunner.ScriptFinished -= OnFinished;
            StoryDirector.KinriSeenOverride = null;
            StoryState.PersistKinriSeen = true;
            StoryState.GanzCarryText = null;
            StoryRunner.RunSync = false;
            StoryRunner.Stage = m_oldStage;
            StateField.SetValue(null, m_oldState);
            PartyStore.Clear();
        }

        void OnFinished(string id) => m_ran.Add(id);

        static SaveData S => GameFlow.State;

        // ---------------- 手順 ----------------

        void Enter(string map, string expectScript)
        {
            int n = m_ran.Count;
            StoryDirector.OnMapEnter(map);
            Assert.IsFalse(StoryDirector.IsBusy, "台本が 終わらない: " + StoryRunner.CurrentScript);
            string got = m_ran.Count > n ? m_ran[n] : null;
            if (got != expectScript) m_bad.Add($"{map} に 入った: 期待 {expectScript ?? "(なし)"} / 実際 {got ?? "(なし)"}");
        }

        /// <summary>はじめから →「幼いころの 序章から 遊びますか?」→ いいえ → 本編の 朝。</summary>
        void NewGameSkipKid()
        {
            m_stage.Answers.Enqueue(1);
            Enter("T0", "newgame_choice");
            Assert.IsTrue(S.HasFlag("kinri")); Assert.IsTrue(S.HasFlag("prologue"));
        }

        void Touch(string map, string json, string expectScript, bool expectHandled = true)
        {
            int n = m_ran.Count;
            bool h = StoryDirector.TryHandle(json, map);
            Assert.IsFalse(StoryDirector.IsBusy, "台本が 終わらない: " + StoryRunner.CurrentScript);
            string got = m_ran.Count > n ? m_ran[n] : null;
            if (h != expectHandled || got != expectScript) m_bad.Add($"{map} {json}: 期待 {expectScript ?? "(なし)"}/{expectHandled} / 実際 {got ?? "(なし)"}/{h}");
        }

        void Boss(string map, int x, int y, int gdIndex, string expectScript) =>
            Touch(map, "{\"kind\":\"boss\",\"x\":" + x + ",\"y\":" + y + ",\"boss\":" + gdIndex + "}", expectScript);

        void Blocked(string map, int x, int y, bool expect)
        {
            if (StoryDirector.IsBlocked(map, x, y) != expect) m_bad.Add($"通行止め {map}({x},{y}) step{S.step}: 期待 {expect}");
            if (expect && string.IsNullOrEmpty(StoryDirector.BlockedMessage(map, x, y))) m_bad.Add($"通行止めの 文が ない {map}({x},{y})");
        }

        void Check(string tkScript)
        {
            var row = StoryTkExpect.AfterScript.FirstOrDefault(r => r.script == tkScript);
            Assert.IsNotNull(row, "期待値が ない: " + tkScript);
            var p = PartyStore.Current;
            if (S.step != row.step) m_bad.Add($"{tkScript}: step 期待 {row.step} / 実際 {S.step}");
            var party = p.Members.Select(m => m.Id).ToArray();
            if (!party.SequenceEqual(row.party)) m_bad.Add($"{tkScript}: 仲間 期待 [{string.Join(",", row.party)}] / 実際 [{string.Join(",", party)}]");
            var flags = new HashSet<string>(S.flags);
            var miss = row.flags.Where(f => !flags.Contains(f)).ToArray();
            var extra = flags.Where(f => !row.flags.Contains(f)).ToArray();
            if (miss.Length > 0) m_bad.Add($"{tkScript}: 旗 足りない [{string.Join(",", miss)}]");
            if (extra.Length > 0) m_bad.Add($"{tkScript}: 旗 余分 [{string.Join(",", extra)}]");
            var keys = new HashSet<string>(p.Keys);
            if (!keys.SetEquals(row.keys)) m_bad.Add($"{tkScript}: だいじなもの 期待 [{string.Join(",", row.keys)}] / 実際 [{string.Join(",", keys)}]");
            if (StoryDirector.Goal != StoryTkExpect.Goals[Mathf.Clamp(S.step, 0, 18)]) m_bad.Add($"{tkScript}: 目的が TK と 違う step{S.step}");
            if (StoryDirector.ChapterTitle != StoryTkExpect.Chapters[Mathf.Clamp(S.step, 0, 18)]) m_bad.Add($"{tkScript}: 章名が TK と 違う step{S.step}");
            foreach (var j in StoryTkExpect.Joins.Where(j => j[0] == (tkScript == "boss5" ? "boss5" : tkScript)))
            {
                var m = p.Member(j[1]);
                if (m == null) m_bad.Add($"{tkScript}: {j[1]} が いない");
                else if (m.Lv != int.Parse(j[2])) m_bad.Add($"{tkScript}: {j[1]} の Lv 期待 {j[2]} / 実際 {m.Lv}");
            }
        }

        void Done()
        {
            var sb = new StringBuilder();
            sb.AppendLine("走った 台本: " + string.Join(" → ", m_ran));
            sb.AppendLine($"文 {m_stage.Log.Count(l => l.StartsWith("say") || l.StartsWith("narr"))} 件 / 選択 {m_stage.Log.Count(l => l.StartsWith("ask"))} 回 / 戦闘 {m_stage.Battles.Count} 回: " + string.Join(",", m_stage.Battles.Select(b => string.IsNullOrEmpty(b.troopId) ? string.Join("+", b.enemies) : b.troopId)));
            Debug.Log("[StoryScenario]\n" + sb);
            if (m_bad.Count > 0) Assert.Fail(string.Join("\n", m_bad) + "\n" + sb);
        }

        // ---------------- 試験 ----------------

        [Test]
        public void MainStory_Step0To18_MatchesTk()
        {
            // 序章
            NewGameSkipKid();
            Assert.AreEqual(0, S.step);
            Blocked("F0", 36, 18, true);
            Blocked("F0", 3, 10, true);
            Enter("F0", "enter_F0_masha");
            Boss("D0_1", 30, 13, 0, "boss0"); Check("boss0");
            Blocked("F0", 36, 18, false);
            // 第一章〜第五章
            Enter("T1", "town1_s1"); Check("town1_s1");
            Blocked("F1", 36, 18, true);
            Boss("D1_2", 18, 7, 1, "boss1"); Check("boss1");
            Blocked("F1", 36, 18, false);
            Enter("T2", "town2_s3"); Check("town2_s3");
            Boss("D2_2", 19, 10, 2, "boss2"); Check("boss2");
            Enter("T3", "town3_s5"); Check("town3_s5");
            Boss("D3_3", 21, 12, 3, "boss3"); Check("boss3");
            Enter("T4", "town4_s7"); Check("town4_s7");
            Boss("D4_3", 19, 11, 4, "boss4"); Check("boss4");
            Enter("T5", "town5_s9"); Check("town5_s9");
            // 蝕の日:台本の 中で 王都へ 移り(World の OnMapEnter は 演出中なので 何も しない)、国王との 再会まで 続く
            Boss("D5_4", 20, 10, 5, "boss5"); Check("boss5");
            Assert.AreEqual("T0", S.mapId, "蝕の日の 後は 王都");
            Enter("T6", "town6_s12"); Check("town6_s12");
            Boss("D6_4", 21, 15, 6, "boss6"); Check("boss6");
            Enter("T7", "town7_s14"); Check("town7_s14");
            Boss("D7_5", 21, 24, 7, "boss7"); Check("boss7");
            Enter("T3", "town3_s16"); Check("town3_s16");
            // 終章:魔城の 門(初回は 聖剣で 結界を 断つ → D8_0 へ)
            Blocked("F7", 32, 8, false);
            Touch("F7", "{\"kind\":\"transfer\",\"x\":32,\"y\":8,\"to\":{\"map\":\"D8_0\",\"x\":20,\"y\":28,\"dir\":\"down\"}}", "castle_gate");
            Assert.AreEqual("D8_0", S.mapId);
            Touch("F7", "{\"kind\":\"transfer\",\"x\":32,\"y\":8,\"to\":{\"map\":\"D8_0\",\"x\":20,\"y\":28,\"dir\":\"down\"}}", null, false);
            Enter("D8_0", null);
            Enter("D8_2", "enter_D8_2");
            Assert.IsTrue(PartyStore.Current.Member("hero").Eq["w"] == "granzyme", "聖剣グランザイムを 装備");
            Boss("D8_5", 20, 11, 8, "boss8"); Check("boss8");
            Assert.AreEqual("T0", S.mapId);
            Done();
        }

        [Test]
        public void AfterEnding_TowerAndUnderground()
        {
            MainToEnding();
            // TK の 記録は 地下を 先に 通した ので、同じ 順に
            // 王城の 地下
            Touch("I0_castle", "{\"x\":17,\"y\":8}", "castle_stairs");
            Assert.AreEqual("U0", S.mapId);
            foreach (var u in new[] { "U0", "U1", "U2" }) Enter(u, "enter_" + u);
            Touch("U2", "{\"kind\":\"other\",\"x\":20,\"y\":7,\"spr\":{\"type\":\"vx\"},\"uraBoss\":\"gaius\"}", "ura_U2_vx");
            Enter("U3", "enter_U3"); Enter("U4", "enter_U4");
            Touch("U4", "{\"kind\":\"other\",\"x\":18,\"y\":13,\"spr\":{\"type\":\"ura\",\"kind\":\"luna\"}}", "ura_U4_luna");
            Enter("U5", "enter_U5");
            Touch("U5", "{\"kind\":\"boss\",\"x\":18,\"y\":9,\"uraBoss\":\"c1\"}", "ura_U5_king");
            Check("ura_U5_king");
            Touch("U5", "{\"kind\":\"circle\",\"x\":18,\"y\":16}", "ura_exit");
            Assert.AreEqual("I0_castle", S.mapId);
            Touch("I0_castle", "{\"x\":17,\"y\":8}", "castle_stairs_again");
            // 白の塔(step 18 で 開く)
            Blocked("F0", 3, 10, false);
            Touch("F0", "{\"kind\":\"transfer\",\"x\":3,\"y\":10,\"to\":{\"map\":\"D9_0\",\"x\":20,\"y\":29,\"dir\":\"down\"}}", null, false);
            Boss("D9_7", 20, 12, 10, "boss9");
            if (!S.HasFlag("towerClear")) m_bad.Add("虚無の王ゼロの 後に towerClear が ない");
            Touch("D9_7", "{\"kind\":\"circle\",\"x\":20,\"y\":15}", "dunExit");
            Assert.AreEqual("F0", S.mapId);
            Done();
        }

        /// <summary>地下の 階段は クリア前は 鎖。DIRECTOR の 小さな 出来事は 他が 無い ときだけ・1回だけ。
        /// World が 自分で ボス戦を した ときは OnBossBeaten で 勝った 後の 場面だけ 流れる。</summary>
        [Test]
        public void Extras_StairsLocked_Director_BossFallback()
        {
            NewGameSkipKid();
            Touch("I0_castle", "{\"x\":17,\"y\":8}", "castle_stairs_locked");
            Enter("T0", "dir_ev_t0_morning_lullaby");
            Assert.IsTrue(S.HasFlag("evd_ev_t0_morning_lullaby"));
            Enter("T0", null);
            // World の BossRoutine → 勝ち → AfterBattle が boss0 を 立てて OnBossBeaten("boss0")
            S.SetFlag("boss0", true);
            int n = m_ran.Count; int b = m_stage.Battles.Count;
            StoryDirector.OnBossBeaten("boss0");
            Assert.AreEqual(b, m_stage.Battles.Count, "戦闘は もう 済んで いる");
            Assert.AreEqual("boss0", m_ran.Skip(n).FirstOrDefault());
            Assert.AreEqual(1, S.step); Assert.IsTrue(S.HasFlag("crown0")); Assert.IsTrue(PartyStore.Current.HasKey("黎明の聖冠"));
            // 演出中の 呼び出しは 無視(boss8 の 2戦目 "boss9" も 無視)
            StoryDirector.OnBossBeaten("boss9");
            Assert.AreEqual(1, S.step);
            Done();
        }

        // ---------------- 幼いころの 序章 ----------------

        void CheckKid(string script)
        {
            var row = StoryTkExpect.AfterKid.FirstOrDefault(r => r.script == script);
            Assert.IsNotNull(row, "期待値が ない: " + script);
            var p = PartyStore.Current;
            var party = p.Members.Select(m => m.Id).ToArray();
            if (!party.SequenceEqual(row.party)) m_bad.Add($"{script}: 仲間 期待 [{string.Join(",", row.party)}] / 実際 [{string.Join(",", party)}]");
            else for (int i = 0; i < party.Length; i++) if (p.Members[i].Lv != row.lv[i]) m_bad.Add($"{script}: {party[i]} の Lv 期待 {row.lv[i]} / 実際 {p.Members[i].Lv}");
            var flags = new HashSet<string>(S.flags);
            var miss = row.flags.Where(f => !flags.Contains(f)).ToArray();
            var extra = flags.Where(f => !row.flags.Contains(f)).ToArray();
            if (miss.Length > 0) m_bad.Add($"{script}: 旗 足りない [{string.Join(",", miss)}]");
            if (extra.Length > 0) m_bad.Add($"{script}: 旗 余分 [{string.Join(",", extra)}]");
            if (S.mapId != row.map) m_bad.Add($"{script}: 居場所 期待 {row.map} / 実際 {S.mapId}");
        }

        void Ev(string map, int x, int y, string expect, string checkRow = null, string kind = "other")
        {
            Touch(map, "{\"kind\":\"" + kind + "\",\"x\":" + x + ",\"y\":" + y + "}", expect);
            if (checkRow != null) CheckKid(checkRow);
        }

        /// <summary>はじめて 遊ぶ ときは 幼いころの 序章〈禁裏の森〉から。K1→K2→K3→K0 の 出来事を TK の 順に 進め、記録と 比べる。</summary>
        [Test]
        public void KidPrologue_KinriForest_MatchesTk()
        {
            StoryDirector.KinriSeenOverride = false;
            Enter("T0", "kid_opening"); CheckKid("kid_opening");
            Assert.IsTrue(S.HasFlag("kid"));
            // K1:階段は 出来事が 済むまで 通さない
            Touch("K1", "{\"kind\":\"stairs\",\"x\":2,\"y\":3,\"gated\":true}", "text");
            Ev("K1", 18, 14, "kid_puru", "kid_puru");
            if (StoryDirector.IsEventVisible("{\"spr\":{\"type\":\"nk\",\"id\":\"puru\"}}", "K1") != false) m_bad.Add("仲間に なった プルルが まだ 見える");
            Touch("K1", "{\"kind\":\"stairs\",\"x\":2,\"y\":3,\"gated\":true}", "text");
            Ev("K1", 6, 6, "kid_yata", "kid_yata");
            Touch("K1", "{\"kind\":\"stairs\",\"x\":2,\"y\":3,\"gated\":true}", null, false);
            S.mapId = "K2"; Enter("K2", "kid_arrive_K2"); CheckKid("kid_K1_down");
            // K2
            Ev("K2", 7, 19, "kid_grin", "kid_grin");
            Ev("K2", 3, 3, "kid_rot_look", "kid_rot_look");
            Ev("K2", 18, 11, "kid_pokkleTalk", "kid_pokkleTalk");
            Ev("K2", 3, 3, "kid_rot_n1_i0", "kid_rot_n1");
            if (StoryDirector.IsEventVisible("{\"x\":3,\"y\":3,\"spr\":{\"type\":\"kin\",\"k\":\"rot\"}}", "K2") != false) m_bad.Add("倒した しずくが まだ 見える");
            Ev("K2", 18, 4, "kid_rot_n2_i1", "kid_rot_n2");
            Ev("K2", 5, 14, "kid_rot_n3_i2", "kid_rot_n3");
            Ev("K2", 18, 11, "kid_pokkle", "kid_pokkle");
            Touch("K2", "{\"kind\":\"stairs\",\"x\":27,\"y\":3,\"gated\":true}", null, false);
            S.mapId = "K3"; Enter("K3", "kid_arrive_K3"); CheckKid("kid_K2_down");
            // K3
            Ev("K3", 10, 11, "kid_iwao_sleep", "kid_iwao_sleep");
            Ev("K3", 4, 19, "kid_egg_cold", "kid_egg_cold");
            Ev("K3", 22, 6, "kid_rune_n1_i0", "kid_rune_n1");
            Ev("K3", 22, 6, "kid_rune_lit", "kid_rune_lit");
            Ev("K3", 27, 20, "kid_rune_n2_i1", "kid_rune_n2");
            Ev("K3", 1, 17, "kid_rune_n3_i2", "kid_rune_n3");
            Ev("K3", 10, 11, "kid_iwao", "kid_iwao");
            Ev("K3", 4, 19, "kid_egg", "kid_egg");
            Touch("K3", "{\"kind\":\"stairs\",\"x\":27,\"y\":3,\"gated\":true}", null, false);
            S.mapId = "K0"; Enter("K0", "kid_arrive_K0"); CheckKid("kid_K3_down");
            // K0
            Ev("K0", 14, 8, "kid_lux_wait", "kid_lux_wait");
            Ev("K0", 10, 17, "kid_ciel", "kid_ciel");
            Ev("K0", 15, 8, "kid_lux", "kid_lux");
            Ev("K0", 12, 5, "kid_crow", "kid_crow", "boss");
            Assert.IsFalse(S.HasFlag("kid")); Assert.IsTrue(S.HasFlag("prologue")); Assert.AreEqual("T0", S.mapId);
            Assert.IsNull(PartyStore.Current.Member("ganz"), "ガンツは 本編で 加わる まで いない");
            if (!m_stage.Log.Any(l => l.Contains("幼いころの 冒険を 引きついだ:Lv"))) m_bad.Add("引きつぎの 文が 出ていない");
            // 本編:もう 序章は 始まらない
            Enter("T0", "dir_ev_t0_morning_lullaby");
            // 本編で ガンツが 加わると 森の 経験を 足す(kinri_story.js:640)
            StoryState.Join("ganz", 16);
            if (StoryState.GanzCarryText == null || !StoryState.GanzCarryText.Contains("幼いころの 経験値")) m_bad.Add("ガンツの 引きつぎの 文が ない");
            Done();
        }

        // ---------------- 本編:闇に 堕ちた 仲間 ----------------

        static IEnumerable<string> NkScripts() => StoryTkExpect.Nk.Select(r => r.script);

        /// <summary>迷宮の 闇に 堕ちた 仲間に 触れる → 口上 → 戦闘(nk:&lt;id&gt;)→ 加わる。TK の 記録と 仲間の 並び・Lv・装備・旗を 比べる。</summary>
        [TestCaseSource(nameof(NkScripts))]
        public void DarkNakama_Reunion_MatchesTk(string script)
        {
            var row = StoryTkExpect.Nk.First(r => r.script == script);
            var id = script.Split('_')[1];
            S.SetFlag("kinri", true); S.SetFlag("prologue", true); S.SetFlag("bondTut", true);
            if (!script.EndsWith("_new")) S.SetFlag("nkMem", true);
            if (script.EndsWith("_memganz")) StoryState.Join("ganz", 16);
            var json = "{\"kind\":\"other\",\"x\":" + row.x + ",\"y\":" + row.y + ",\"spr\":{\"type\":\"nk\",\"id\":\"" + id + "\",\"dark\":true}}";
            Assert.AreEqual(true, StoryDirector.IsEventVisible(json, row.map), "加わる 前は 見える");
            Touch(row.map, json, script);
            var bt = m_stage.Battles.LastOrDefault();
            if (bt == null || bt.troopId != "nk:" + id) m_bad.Add($"{script}: 戦闘 nk:{id} が ない(実際 {bt?.troopId})");
            var p = PartyStore.Current;
            var party = p.Members.Select(m => m.Id).ToArray();
            if (!party.SequenceEqual(row.party)) m_bad.Add($"{script}: 仲間 期待 [{string.Join(",", row.party)}] / 実際 [{string.Join(",", party)}]");
            var mem = p.Members.FirstOrDefault(m => m.Id == id);
            if (mem == null) m_bad.Add($"{script}: {id} が 加わっていない");
            else
            {
                if (mem.Lv != row.lv) m_bad.Add($"{script}: Lv 期待 {row.lv} / 実際 {mem.Lv}");
                foreach (var (sl, want) in new[] { ("w", row.eqW), ("s", row.eqS), ("h", row.eqH), ("a", row.eqA) })
                { mem.Eq.TryGetValue(sl, out var got); if (got != want) m_bad.Add($"{script}: 装備 {sl} 期待 {want} / 実際 {got}"); }
            }
            var flags = new HashSet<string>(S.flags);
            var miss = row.flags.Where(f => !flags.Contains(f)).ToArray(); var extra = flags.Where(f => !row.flags.Contains(f)).ToArray();
            if (miss.Length > 0) m_bad.Add($"{script}: 旗 足りない [{string.Join(",", miss)}]");
            if (extra.Length > 0) m_bad.Add($"{script}: 旗 余分 [{string.Join(",", extra)}]");
            if (StoryDirector.IsEventVisible(json, row.map) != false) m_bad.Add($"{script}: 加わった 後も 見える");
            Touch(row.map, json, null, false);   // もう 起きない
            Done();
        }

        /// <summary>初めて 仲間の 魔物が もどった ときだけ 絆の 手引き。名前を つけていれば 台詞も その 名前に(nk_data.js renameText)。</summary>
        [Test]
        public void DarkNakama_BondTutorialOnce_AndRename()
        {
            S.SetFlag("kinri", true); S.SetFlag("prologue", true);
            S.extraJson = "{\"nkNames\":{\"puru\":\"ぷにお\"}}";
            Touch("D0_0", "{\"kind\":\"other\",\"x\":26,\"y\":13,\"spr\":{\"type\":\"nk\",\"id\":\"puru\",\"dark\":true}}", "nk_puru_new");
            int tut = m_stage.Log.Count(l => l.Contains("メニューの「きずな」"));
            if (tut != 1) m_bad.Add("絆の 手引きが 1回で ない: " + tut);
            if (!m_stage.Log.Any(l => l.Contains("ぷにおが 仲間に なった!"))) m_bad.Add("つけた 名前に 置きかわっていない");
            if (m_stage.Log.Any(l => l.Contains("プルルが 仲間に"))) m_bad.Add("もとの 名前が 残っている");
            Touch("D1_1", "{\"kind\":\"other\",\"x\":6,\"y\":17,\"spr\":{\"type\":\"nk\",\"id\":\"pokkle\",\"dark\":true}}", "nk_pokkle_new");
            tut = m_stage.Log.Count(l => l.Contains("メニューの「きずな」"));
            if (tut != 1) m_bad.Add("2体目でも 手引きが 出た: " + tut);
            Done();
        }

        // ---------------- 仲間の 魔物の 絆(10段階)----------------

        static IEnumerable<string> NkIds() => new[] { "puru", "yata", "grin", "pokkle", "iwao", "kohaku", "ciel", "lux" };

        /// <summary>
        /// 絆を 1〜10段階 すべて 進める。段階ごとに 条件を 満たす 前は 進まない(望みの 文だけ)こと、
        /// 満たして 話すと Lv が 1 上がり、ほうびの 種・技・形見が TK の 表どおり 付くことを 確かめる。
        /// </summary>
        [TestCaseSource(nameof(NkIds))]
        public void MonsterBond_AllTenStages(string id)
        {
            S.SetFlag("kinri", true); S.SetFlag("prologue", true);
            StoryState.Join(id, 10);
            var toasts = new List<string>(); StoryBond.ToastHook = t => toasts.Add(t);
            var stages = (Newtonsoft.Json.Linq.JArray)StoryBond.Root["bond"][id];
            Assert.AreEqual(10, stages.Count, "10段階");
            Assert.IsTrue(StoryBond.MenuOn());
            var p = PartyStore.Current;
            var seed0 = new Dictionary<string, int>(p.Member(id).Seed); var hseed0 = new Dictionary<string, int>(p.Member("hero").Seed);
            var want = new Dictionary<string, int>(); var hwant = new Dictionary<string, int>();
            for (int lv = 0; lv < 10; lv++)
            {
                var st = (Newtonsoft.Json.Linq.JObject)stages[lv]; var n = st["need"]; var ty = (string)n["type"];
                Assert.AreEqual(lv, StoryBond.Lv(id));
                // 満たす 前(talk 以外)は 進まない
                if (ty != "talk" && st["after"] == null && !(ty == "visit" && n["boss"] == null))
                {
                    m_stage.Answers.Clear(); m_stage.Answers.Enqueue(1);
                    StoryRunner.Drive(StoryBond.Talk(id));
                    if (StoryBond.Lv(id) != lv && ty != "gold" && ty != "gift") m_bad.Add($"{id} 段階{lv + 1}({ty}): 満たす 前に 進んだ");
                }
                // 満たす
                if (st["after"] != null) S.SetFlag("boss" + (int)st["after"], true);
                if (st["step"] != null) S.step = Math.Max(S.step, (int)st["step"]);
                if (st["with"] != null && !StoryState.InParty((string)st["with"])) StoryState.Join((string)st["with"], 10);
                int nn = (int?)n["n"] ?? 0;
                switch (ty)
                {
                    case "town": for (int t = 0; t < nn; t++) StoryBond.OnTown(t, new[] { id }); break;
                    case "visit": if (n["boss"] != null) S.SetFlag("boss" + (int)n["boss"], true); S.mapId = "T" + (int)n["town"]; break;
                    case "gift": PartyStore.AddItem((string)n["item"], nn); break;
                    case "gold": p.Gold = nn + 5; break;
                    case "wins": case "clean": for (int k = 0; k < nn; k++) StoryBond.OnWin(new[] { id }, null, true); break;
                    case "fam": StoryBond.OnWin(new[] { id }, new Dictionary<string, int> { [(string)n["fam"]] = nn }, true); break;
                    case "boss": S.SetFlag("boss" + (int)n["r"], true); break;
                    case "lv": PartyStore.Current.SetLevel(p.Member(id), nn); break;
                }
                var nd = StoryBond.NeedOf(id);
                if (!nd.met) { m_bad.Add($"{id} 段階{lv + 1}({ty}): 満たしたのに met でない:{nd.txt} {nd.prog}"); break; }
                // 話す(gift/gold は「わたす」、問いは ok の 答え)
                m_stage.Answers.Clear();
                if (ty == "gift" || ty == "gold") m_stage.Answers.Enqueue(0);
                if (st["ch"] is Newtonsoft.Json.Linq.JArray ch) m_stage.Answers.Enqueue(ch.ToList().FindIndex(c => (bool?)c["ok"] == true));
                StoryRunner.Drive(StoryBond.Talk(id));
                if (StoryBond.Lv(id) != lv + 1) { m_bad.Add($"{id} 段階{lv + 1}({ty}): 話しても 進まない"); break; }
                var rw = st["rew"];
                foreach (var q in (rw?["mon"] as Newtonsoft.Json.Linq.JObject)?.Properties() ?? Enumerable.Empty<Newtonsoft.Json.Linq.JProperty>()) { want.TryGetValue(q.Name, out var x); want[q.Name] = x + (int)q.Value; }
                foreach (var q in (rw?["hero"] as Newtonsoft.Json.Linq.JObject)?.Properties() ?? Enumerable.Empty<Newtonsoft.Json.Linq.JProperty>()) { hwant.TryGetValue(q.Name, out var x); hwant[q.Name] = x + (int)q.Value; }
                if (rw?["eq"] != null && !p.Equips.ContainsKey((string)rw["eq"])) m_bad.Add($"{id}: 形見 {(string)rw["eq"]} が 袋に ない");
            }
            foreach (var kv in want) { p.Member(id).Seed.TryGetValue(kv.Key, out var v); seed0.TryGetValue(kv.Key, out var v0); if (v - v0 != kv.Value) m_bad.Add($"{id}: 種 {kv.Key} 期待 +{kv.Value} / 実際 +{v - v0}"); }
            foreach (var kv in hwant) { p.Member("hero").Seed.TryGetValue(kv.Key, out var v); hseed0.TryGetValue(kv.Key, out var v0); if (v - v0 != kv.Value) m_bad.Add($"{id}: 主人公の 種 {kv.Key} 期待 +{kv.Value} / 実際 +{v - v0}"); }
            if (StoryBond.Lv(id) == 10)
            {
                if (!StoryBond.NeedOf(id).done) m_bad.Add($"{id}: 10 で done でない");
                if (!m_stage.Log.Any(l => l.Contains("絆が いちばん 深く なった"))) m_bad.Add($"{id}: 最後の 文が ない");
                if (StoryBond.Skills(id).Count == 0) m_bad.Add($"{id}: 絆の 技が ない");
            }
            StoryBond.ToastHook = null;
            Done();
        }

        /// <summary>step 11 の まま 保存して 続きから 始めた とき(boss5 の 途中の save):王都に 入れば 再会の 場面。</summary>
        [Test]
        public void Step11Resume_KingReunion()
        {
            S.SetFlag("prologue", true); S.step = 11;
            Enter("T0", "town0_s11");
            Assert.AreEqual(12, S.step);
            Assert.IsNotNull(PartyStore.Current.Member("nox"));
            Done();
        }

        void MainToEnding()
        {
            NewGameSkipKid(); Enter("F0", "enter_F0_masha");
            var seq = new (string town, string tScript, string dun, int b)[]
            {
                (null, null, "D0_1", 0), ("T1", "town1_s1", "D1_2", 1), ("T2", "town2_s3", "D2_2", 2), ("T3", "town3_s5", "D3_3", 3),
                ("T4", "town4_s7", "D4_3", 4), ("T5", "town5_s9", "D5_4", 5),
            };
            foreach (var s in seq) { if (s.town != null) Enter(s.town, s.tScript); Boss(s.dun, 0, 0, s.b, "boss" + s.b); }
            Enter("T6", "town6_s12"); Boss("D6_4", 0, 0, 6, "boss6");
            Enter("T7", "town7_s14"); Boss("D7_5", 0, 0, 7, "boss7"); Enter("T3", "town3_s16");
            Touch("F7", "{\"kind\":\"transfer\",\"x\":32,\"y\":8}", "castle_gate");
            Enter("D8_2", "enter_D8_2"); Boss("D8_5", 0, 0, 8, "boss8");
            Assert.AreEqual(18, S.step);
            m_bad.Clear();
        }
    }
}
