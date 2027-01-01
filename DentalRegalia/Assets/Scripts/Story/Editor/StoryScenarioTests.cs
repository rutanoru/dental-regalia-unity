// 本編 step 0→18 と 後日譚(白の塔・王城の地下)を、World の 歩き なしで 順に 進める EditMode 試験。
// 文は 出さず(HeadlessStage)、選択は いつも 最初、戦闘は 勝ち。台本の 後ごとに TK の 記録(StoryTkExpect)と 比べる。
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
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
            var flags = new HashSet<string>(S.flags.Where(f => f.IndexOf('#') < 0));   // 値の ある 旗(s2_kr#2)の 値の 分は 別に 見る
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
            S.mapId = "F7"; int nGate = m_stage.Log.Count;
            Touch("F7", "{\"kind\":\"transfer\",\"x\":32,\"y\":8,\"to\":{\"map\":\"D8_0\",\"x\":20,\"y\":28,\"dir\":\"down\"}}", "gate");
            Assert.AreEqual("D8_0", S.mapId, "2回目も 門を 通れる");
            if (m_stage.Log.Skip(nGate).Any(l => l.Contains("切り裂いた"))) m_bad.Add("結界を 断つ 文が 2回目にも 出た");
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
            Touch("F0", "{\"kind\":\"transfer\",\"x\":3,\"y\":10,\"to\":{\"map\":\"D9_0\",\"x\":20,\"y\":29,\"dir\":\"down\"}}", "gate");
            Assert.AreEqual("D9_0", S.mapId, "白の塔に 入れる");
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
            // 地下 U4 の 下り階段:リリアの 話を 聞くまでは 戻す(nakama.js:3169)。聞いた 後は World が 通す
            Touch("U4", "{\"x\":18,\"y\":3,\"kind\":\"stairs\",\"gated\":true}", "text");
            if (!m_stage.Log.Any(l => l.Contains("先に、話を 聞いて あげよう"))) m_bad.Add("U4 の 階段の 文が ない");
            S.SetFlag("ura_lilia", true);
            Touch("U4", "{\"x\":18,\"y\":3,\"kind\":\"stairs\",\"gated\":true}", null, false);
            S.SetFlag("ura_lilia", false);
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
                    case "visit": if (n["boss"] != null) S.SetFlag("boss" + (int)n["boss"], true); S.mapId = "T" + (int)n["town"]; StoryBond.OnTown((int)n["town"], new[] { id }); break;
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

        // ---------------- 交流(KZ、11人 × 10段)----------------

        static IEnumerable<string> KzIds() => StoryKz.Order.ToList();

        /// <summary>交流を 1〜10段 すべて 進める(仲間でない 人は 町で 話しかけて 頼みを 受け、果たして もう一度)。ほうびの 種・技・品を TK の 表と 比べる。</summary>
        [TestCaseSource(nameof(KzIds))]
        public void Kz_AllTenStages(string id)
        {
            S.SetFlag("kinri", true); S.SetFlag("prologue", true);
            var c = (Newtonsoft.Json.Linq.JObject)StoryKz.Root["ch"][id];
            bool npc = (bool?)c["npc"] == true;
            if (!npc) StoryState.Join(id, 10);
            if (c["seen"] is Newtonsoft.Json.Linq.JObject sn) { if ((string)sn["c"] == "step") S.step = (int)sn["n"]; else S.SetFlag((string)sn["k"], true); }
            var p = PartyStore.Current; var kz = p.Kz;
            var wantHero = new Dictionary<string, int>(); var wantMem = new Dictionary<string, int>();
            var hero0 = new Dictionary<string, int>(p.Member("hero").Seed); var mem0 = npc ? null : new Dictionary<string, int>(p.Member(id).Seed);
            var st = (Newtonsoft.Json.Linq.JArray)c["st"];
            Assert.AreEqual(10, st.Count);
            for (int lv = 0; lv < 10; lv++)
            {
                var sg = st[lv]; var g = sg["g"] as Newtonsoft.Json.Linq.JObject; var n = sg["need"] as Newtonsoft.Json.Linq.JObject;
                if (g != null)
                {
                    if (g["q"] != null) S.step = Math.Max(S.step, (int)g["q"]);
                    if (g["b"] != null) S.SetFlag("boss" + (int)g["b"], true);
                    if (g["f"] != null) S.SetFlag((string)g["f"], true);
                    if (g["with"] is Newtonsoft.Json.Linq.JArray w) foreach (var x in w) if (!StoryState.InParty((string)x)) StoryState.Join((string)x, 10);
                }
                if (npc && n != null) { m_stage.Answers.Clear(); StoryRunner.Drive(StoryKz.Talk(id, true)); }   // 頼みを 受ける
                bool at1 = StoryKz.Lv(id) == lv + 1;   // 頼まれた 品を もう 持って いれば、受けた その場で わたす(TK も 同じ)
                if (n != null && !at1)
                {
                    int nn = (int?)n["n"] ?? 0; var t = (string)n["t"];
                    Newtonsoft.Json.Linq.JObject box(string k) => (Newtonsoft.Json.Linq.JObject)kz[k];
                    int get(Newtonsoft.Json.Linq.JObject o, string k) => o[k] != null ? (int)o[k] : 0;
                    if (t == "wins") box("w")[id] = get(box("w"), id) + nn;
                    if (t == "kill") box("kill")[(string)n["fam"]] = get(box("kill"), (string)n["fam"]) + nn;
                    if (t == "rk") box("rk")[((int)n["r"]).ToString()] = get(box("rk"), ((int)n["r"]).ToString()) + nn;
                    if (t == "item") PartyStore.AddItem((string)n["id"], nn);
                    if (t == "gold") p.Gold += nn;
                    if (t == "visit") StoryKz.OnMapEnter("T" + (int)n["town"]);
                }
                var stt = StoryKz.StatusOf(id);
                if (!at1 && stt.state != "ready") { m_bad.Add($"{id} 段{lv + 1}: 満たしたのに {stt.state}:{stt.txt} {stt.prog}"); break; }
                m_stage.Answers.Clear();
                if (!at1) StoryRunner.Drive(StoryKz.Talk(id, npc));
                if (StoryKz.Lv(id) != lv + 1) { m_bad.Add($"{id} 段{lv + 1}: 話しても 進まない"); break; }
                var rw = sg["rew"];
                foreach (var q in (rw?["hero"] as Newtonsoft.Json.Linq.JObject)?.Properties() ?? Enumerable.Empty<Newtonsoft.Json.Linq.JProperty>()) { wantHero.TryGetValue(q.Name, out var v); wantHero[q.Name] = v + (int)q.Value; }
                if (!npc) foreach (var q in (rw?["mem"] as Newtonsoft.Json.Linq.JObject)?.Properties() ?? Enumerable.Empty<Newtonsoft.Json.Linq.JProperty>()) { wantMem.TryGetValue(q.Name, out var v); wantMem[q.Name] = v + (int)q.Value; }
                if (rw?["sk"] != null && !npc && !p.KzLearned(id).Contains((string)rw["sk"])) m_bad.Add($"{id}: 技 {(string)rw["sk"]} を 覚えていない");
                if (rw?["eq"] != null && !p.Equips.ContainsKey((string)rw["eq"])) m_bad.Add($"{id}: 品 {(string)rw["eq"]} が 袋に ない");
            }
            foreach (var kv in wantHero) { p.Member("hero").Seed.TryGetValue(kv.Key, out var v); hero0.TryGetValue(kv.Key, out var v0); if (v - v0 != kv.Value) m_bad.Add($"{id}: 主人公の 種 {kv.Key} 期待 +{kv.Value} / 実際 +{v - v0}"); }
            if (!npc) foreach (var kv in wantMem) { p.Member(id).Seed.TryGetValue(kv.Key, out var v); mem0.TryGetValue(kv.Key, out var v0); if (v - v0 != kv.Value) m_bad.Add($"{id}: 種 {kv.Key} 期待 +{kv.Value} / 実際 +{v - v0}"); }
            if (StoryKz.Lv(id) == 10 && StoryKz.StatusOf(id).state != "done") m_bad.Add($"{id}: 10 で done でない");
            if (m_stage.Log.Any(l => l == "say: n")) m_bad.Add($"{id}: 「n」が そのまま 出た");
            Done();
        }

        /// <summary>女王に 町で 話しかける:段が 来ていれば ♥ が 付き、話すと 頼みを 聞く(TryHandle で 交流に なる)。</summary>
        [Test]
        public void Kz_NpcInPerson_ViaTryHandle()
        {
            S.SetFlag("kinri", true); S.SetFlag("prologue", true); S.step = 18;
            for (int b = 0; b < 10; b++) S.SetFlag("boss" + b, true);
            var json = "{\"x\":21,\"y\":11,\"kind\":\"npc\",\"npc\":true,\"spr\":{\"type\":\"person\",\"kind\":\"queen\"},\"lines\":[\"女王「……」\"]}";
            Assert.AreEqual("♥", StoryDirector.EventMark(json, "T5"));
            Assert.IsNull(StoryDirector.EventMark(json, "T6"), "ほかの 町の 女王の 絵は 交流で ない");
            Touch("T5", json, "kz_queen");
            Done();
        }

        // ---------------- 依頼(QX 24件)----------------

        /// <summary>24件 すべて:町に 人が 置かれ、話して 受け、果たし(倒す・持つ・届ける・行く・答える)、報告して ほうびを 受け取る。</summary>
        [Test]
        public void Quests_All24_AcceptFulfillReport()
        {
            S.SetFlag("kinri", true); S.SetFlag("prologue", true); S.step = 18;
            var p = PartyStore.Current;
            int n = 0;
            for (int r = 0; r < 8; r++) S.SetFlag("town:" + r, true);
            var people = StoryQuest.ExtraPeople("T0").Select(Newtonsoft.Json.Linq.JObject.Parse).ToList();
            if (!people.Any(e => e["qid"] != null)) m_bad.Add("T0 に 依頼主が 置かれない");
            if (!people.Any(e => e["stroll"] != null && ((Newtonsoft.Json.Linq.JArray)e["lines"]).Count > 0)) m_bad.Add("T0 に 歩く 人が 置かれない");
            foreach (var q in StoryQuest.Quests.ToList())
            {
                var id = (string)q["id"]; var t = q["target"]; var type = (string)q["type"];
                if (StoryQuest.Status(q) != "offer") { m_bad.Add($"{id}: 受ける 前が {StoryQuest.Status(q)}"); continue; }
                var giver = "{\"x\":1,\"y\":1,\"npc\":true,\"qid\":\"" + id + "\"}";
                if (StoryDirector.EventMark(giver, "T" + (int)q["r"]) != "!") m_bad.Add($"{id}: 受ける 前に「!」が ない");
                long g0 = p.Gold;
                m_stage.Answers.Clear();
                if (type == "quiz") { var ord = ((Newtonsoft.Json.Linq.JArray)q["ord"]).Select(x => (int)x).ToList(); m_stage.Answers.Enqueue(ord.IndexOf((int)t["a"])); }
                Touch("T" + (int)q["r"], giver, "qx_" + id);
                if (type != "quiz")
                {
                    // 持ち物の 依頼は 初めから 持っていれば すぐ 報告できる(TK も 同じ)
                    bool have = type == "item" && StoryQuest.Status(q) == "ready";
                    if (StoryQuest.Status(q) != "active" && !have) { m_bad.Add($"{id}: 受けた 後が {StoryQuest.Status(q)}"); continue; }
                    if (have) { } else if (type == "kill") StoryQuest.OnWin(Enumerable.Repeat((string)t["mon"], (int)t["n"]));
                    else if (type == "item") PartyStore.AddItem((string)t["item"], (int)t["n"]);
                    if (type == "deliver") { if (StoryDirector.EventMark("{\"rq\":\"" + id + "\"}", "T0") != "!") m_bad.Add($"{id}: 届け先に「!」が ない"); Touch("T" + (int)t["toR"], "{\"x\":2,\"y\":2,\"npc\":true,\"rq\":\"" + id + "\"}", "qx_" + id); }
                    if (id == "q_r4_3")
                    {
                        // 道しるべの 杭 3本(TK story2):平原の 杭を 1本ずつ 塗る。迷宮に 入っただけでは 果たせない
                        StoryRunner.Drive(StoryQuest.OnEnter("D4_1")); if (StoryQuest.Status(q) != "active") m_bad.Add("杭を 塗る 前に 果たした ことに なる");
                        var poles = StoryQuest.ExtraPeople("F4").Where(j => j.Contains("\"pole\"")).ToList(); if (poles.Count != 3) m_bad.Add($"F4 の 杭が {poles.Count} 本");
                        foreach (var pj in poles) { if (StoryDirector.EventMark(pj, "F4") != "!") m_bad.Add("塗る 前の 杭に「!」が ない"); Touch("F4", pj, "qx_prop"); if (StoryDirector.EventMark(pj, "F4") != null) m_bad.Add("塗った 杭に「!」が 残る"); }
                    }
                    else if (type == "visit") StoryRunner.Drive(StoryQuest.OnEnter((string)t["place"] == "dungeon" ? "D" + (int)t["pr"] + "_1" : "F" + (int)t["pr"]));
                    if (StoryQuest.Status(q) != "ready") { m_bad.Add($"{id}: 果たしたのに {StoryQuest.Status(q)} ({StoryQuest.Prog(q)})"); continue; }
                    if (StoryDirector.EventMark(giver, "T0") != "?") m_bad.Add($"{id}: 報告 前に「?」が ない");
                    Touch("T" + (int)q["r"], giver, "qx_" + id);
                }
                if (StoryQuest.Status(q) != "done") { m_bad.Add($"{id}: 報告 後が {StoryQuest.Status(q)}"); continue; }
                int wantG = (int?)q["reward"]?["g"] ?? 0;
                if (p.Gold - g0 != wantG) m_bad.Add($"{id}: ゴールド 期待 +{wantG} / 実際 +{p.Gold - g0}");
                if (!m_stage.Log.Any(l => l.Contains("を 受け取った!"))) m_bad.Add($"{id}: ほうびの 文が ない");
                n++;
            }
            Assert.AreEqual(24, StoryQuest.Quests.Count());
            if (!StoryQuest.Rows().Any(x => x.cat == "依頼" && x.done)) m_bad.Add("メニューに 達成の 依頼が ない");
            Done();
        }

        // ---------------- サイドストーリー・手記・夜話・旅の記録 ----------------

        bool Said(string part) => m_stage.Log.Any(l => l.Contains(part));
        string SidePerson(string map, string key) => StoryDirector.ExtraPeople(map).FirstOrDefault(j => j.Contains("\"ss\":\"" + key + "\""));

        /// <summary>乳歯の小箱(王都のエマ → 峡谷の砦のトビアス → エマ):人が 置かれ、話が 進み、ほうび・旅の記録・その後の 語りが 変わる。</summary>
        [Test]
        public void Side_Emma_FullLine_JournalAndEpilogue()
        {
            S.SetFlag("kinri", true); S.SetFlag("prologue", true); S.step = 12;
            var emma = SidePerson("T0", "emma");
            if (emma == null) { m_bad.Add("T0 に エマが いない"); Done(); return; }
            Touch("T0", emma, "ss_emma");
            if (StorySide.St("emma") != 1) m_bad.Add("引き受けても 進まない");
            if (!Said("〈乳歯の小箱〉を あずかった")) m_bad.Add("小箱の 文が ない");
            var tob = SidePerson("T6", "tobias"); if (tob == null) m_bad.Add("T6 に トビアスが いない");
            else Touch("T6", tob, "ss_tobias");
            if (StorySide.St("emma") != 2) m_bad.Add("トビアスに わたしても 進まない");
            Touch("T0", emma, "ss_emma");
            if (StorySide.St("emma") != 3 || StorySide.End("emma") != "good") m_bad.Add("エマに 手紙を わたしても 結末に ならない");
            if (!PartyStore.Current.Items.ContainsKey("elixir")) m_bad.Add("エリクサーを もらっていない");
            if (SidePerson("T6", "tobias") != null) m_bad.Add("終わった 後も トビアスが 砦に いる");
            var row = StorySide.Journal().FirstOrDefault(r => r.title == "乳歯の小箱");
            if (row == null || !row.done || !row.lines.Any(l => l.Contains("待つのが 楽しい"))) m_bad.Add("旅の記録に 乳歯の小箱の 結末が ない");
            if (!StoryQuest.Rows().Any(r => r.cat == "物語" && r.title == "乳歯の小箱" && r.giver == "エマ")) m_bad.Add("クエストの 物語の 行が ない");
            S.SetFlag("clear", true);
            m_stage.Log.Clear(); StoryRunner.Drive(StorySide.Epilogue());
            if (!Said("―― それぞれの その後 ――") || !Said("母と 息子が") || !Said("〈セレネ〉")) m_bad.Add("その後の 語りに エマの 結末が ない");
            Done();
        }

        /// <summary>カリオスの手記:灰色の旅人から 頁を 受け取り、読み、手記の 一覧に 出る。</summary>
        [Test]
        public void Side_KariosPages_Traveler()
        {
            S.SetFlag("kinri", true); S.SetFlag("prologue", true); S.step = 1;
            var tr = SidePerson("T1", "traveler");
            if (tr == null) { m_bad.Add("T1 に 灰色の旅人が いない"); Done(); return; }
            Touch("T1", tr, "ss_traveler");
            if (StorySide.PageCount() != 1) m_bad.Add("頁が 増えない");
            // TK は 表示の 直前(nakama.js:3503 fmt)で 名を 改めるので、画面に 出るのは「カリオストロの手記」
            if (!Said("〈カリオストロの手記・第一頁 入学の日〉を 受け取った") || !Said("首席だった。")) m_bad.Add("頁の 文が ない");
            if (StorySide.PageTitle(0) != "第一頁 入学の日") m_bad.Add("頁の 題");
            if (SidePerson("T1", "traveler") != null) m_bad.Add("頁を 渡した 後も 旅人が 残る");
            m_stage.Log.Clear(); StoryRunner.Drive(StorySide.ReadPage(0));
            if (!Said("首席だった。")) m_bad.Add("読み返せない");
            Done();
        }

        /// <summary>宿の夜話:その 段階・その 仲間で 一度だけ。</summary>
        [Test]
        public void Side_NightTalk_OncePerScene()
        {
            S.SetFlag("prologue", true); S.step = 2; StoryState.Join("rin", 5);
            var n = StorySide.NightTalk();
            if (n == null) { m_bad.Add("夜話が ない"); Done(); return; }
            StoryRunner.Drive(n);
            if (!Said("リン「……起きてる? なんだか、眠れなくて。」")) m_bad.Add("リンの 夜話の 文");
            if (StorySide.NightTalk() != null) m_bad.Add("同じ 夜話が 2度 出る");
            Done();
        }

        /// <summary>サイドストーリーの 人 全員に、いろいろな 段階で 話しかけても 解釈器が 止まらない(TK の 関数を すべて 動かす)。</summary>
        [Test]
        public void Side_AllPeople_AllPhases_NoError()
        {
            S.SetFlag("kinri", true); S.SetFlag("prologue", true);
            foreach (var id in new[] { "rin", "ganz", "salt", "nox" }) StoryState.Join(id, 10);
            PartyStore.Current.Gold = 5000;
            int talks = 0;
            foreach (var step in new[] { 1, 3, 5, 7, 9, 11, 12, 13, 14, 15, 16, 18 })
            {
                S.step = step;
                for (int b = 0; b < 8; b++) S.SetFlag("boss" + b, step > b * 2 + 1);
                if (step == 18) S.SetFlag("clear", true);
                if (step == 13) S.SetFlag("fall", true);
                for (int r = 0; r < 8; r++)
                    foreach (var j in StorySide.ExtraPeople("T" + r))
                    {
                        var key = (string)Newtonsoft.Json.Linq.JObject.Parse(j)["ss"];
                        if (key == "bolt") { m_stage.Answers.Clear(); for (int k = 0; k < 3; k++) m_stage.Answers.Enqueue(4); }   // 「わからない」で 休む
                        try { StoryRunner.Drive(StorySide.Talk(key)); talks++; }
                        catch (Exception ex) { m_bad.Add($"step{step} T{r} {key}: {ex.Message}"); }
                        m_stage.Answers.Clear();
                    }
                try { var n = StorySide.NightTalk(); if (n != null) StoryRunner.Drive(n); } catch (Exception ex) { m_bad.Add($"夜話 step{step}: {ex.Message}"); }
                try { StorySide.Journal(); StorySide.Keepsakes(); StoryQuest.Rows(); } catch (Exception ex) { m_bad.Add($"記録 step{step}: {ex.Message}"); }
            }
            try { StoryRunner.Drive(StorySide.Epilogue()); } catch (Exception ex) { m_bad.Add("その後: " + ex.Message); }
            if (talks < 40) m_bad.Add($"話しかけた 回数が 少ない({talks})");
            if (m_stage.Log.Any(l => l.Contains("[side]"))) m_bad.Add("解釈器の 失敗が 出た");
            Done();
        }

        /// <summary>step 11 の まま 保存して 続きから 始めた とき(boss5 の 途中の save):王都に 入れば 再会の 場面。</summary>
        // ---------------- 作り直した 物語(TK story2)----------------

        /// <summary>迷宮の 掛け合い:顔ぶれに 合う ものを 一度だけ。ボスの 広間は 遠くから 見える 所で だけ。</summary>
        [Test]
        public void Story2_WalkTalk_OnceAndByParty()
        {
            S.SetFlag("kinri", true); S.SetFlag("prologue", true); StoryState.Join("rin", 10);
            Assert.AreEqual(30, StoryText.Walk.Count);
            var c = new Vector2Int(5, 5);
            Assert.IsNull(StoryWalk.Pick("D1_1", c, 11, false), "12歩までは 話さない");
            Assert.IsNull(StoryWalk.Pick("D1_1", c, 12, true), "階段の そばでは 話さない");
            var t = StoryWalk.Pick("D1_1", c, 12, false); Assert.IsNotNull(t);
            StoryRunner.Drive(StoryWalk.Talk(t));
            if (!Said("リン「この 根っこ、道みたいに")) m_bad.Add("リンの 掛け合いが 出ない");
            Assert.IsNull(StoryWalk.Pick("D1_1", c, 30, false), "二度は 話さない");
            var b = StoryText.Walk.First(x => (string)x["m"] == "D1_2" && x["boss"] is Newtonsoft.Json.Linq.JArray);
            int bx = (int)b["boss"][0], by = (int)b["boss"][1];
            Assert.IsNull(StoryWalk.Pick("D1_2", new Vector2Int(bx, by + 8), 40, false), "近すぎる");
            Assert.IsNotNull(StoryWalk.Pick("D1_2", new Vector2Int(bx, by + 9), 1, true));
            S.SetFlag("boss1", true); Assert.IsNull(StoryWalk.Pick("D1_2", new Vector2Int(bx, by + 9), 1, true), "倒した 後");
            foreach (var w in StoryText.Walk) { m_stage.Log.Clear(); S.flags.RemoveAll(f => f.StartsWith("s2t_")); StoryRunner.Drive(StoryWalk.Talk(w)); if (m_stage.Log.Count == 0 && ((Newtonsoft.Json.Linq.JArray)w["v"]).Any(v => (string)v[0]?[0] == "t")) m_bad.Add("文が 出ない " + w["id"]); if (Said("(語)")) m_bad.Add("印が 残る " + w["id"]); }
            Done();
        }

        /// <summary>調べもの:条件に 合う ときだけ 現れ、状態で 台本が 変わる。</summary>
        [Test]
        public void Story2_Spots_PortraitFudaClinic()
        {
            S.SetFlag("kinri", true); S.SetFlag("prologue", true); S.step = 18;
            string One(string map, string id) => StoryDirector.ExtraPeople(map).FirstOrDefault(j => j.Contains("\"s2\":\"" + id + "\""));
            Assert.IsNull(One("I0_castle", "portrait"));
            StoryState.Join("vice", 40); S.SetFlag("vxJoin", true);
            var po = One("I0_castle", "portrait"); Assert.IsNotNull(po);
            Assert.AreEqual("!", StoryDirector.EventMark(po, "I0_castle"));
            var before = PartyStore.Current.Members.Select(m => m.Id + m.Lv).ToArray();
            Touch("I0_castle", po, "s2_portrait_first");
            if (!before.SequenceEqual(PartyStore.Current.Members.Select(m => m.Id + m.Lv))) m_bad.Add("回想の 後で 仲間が 変わった");
            if (StoryState.FlagValue("s2_recall") != "2") m_bad.Add("たどった 印が ない");
            Assert.IsNull(StoryDirector.EventMark(po, "I0_castle"));
            Touch("I0_castle", po, "s2_portrait_again");
            S.SetFlag("clear", true); S.SetFlag("evd_ev_f0_epilogue_picnic", true);
            var fu = One("T4", "fuda"); Assert.IsNotNull(fu); Touch("T4", fu, "s2_fuda_plain");
            Assert.IsNull(One("I0_academy", "clinic")); S.SetFlag("evd_ev_t0_epilogue_song", true);
            var cl = One("I0_academy", "clinic"); Assert.IsNotNull(cl); Touch("I0_academy", cl, "s2_clinic_card");
            Assert.IsNull(One("I0_academy", "clinic"), "一度だけ");
            Done();
        }

        /// <summary>三度とも 許さなかった ときだけ、結末の 王妃の 文が 足される。</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void Story2_NeverForgive_QueenLine(bool never)
        {
            S.SetFlag("kinri", true); S.SetFlag("prologue", true); S.step = 17; S.SetFlag("sword", true);
            foreach (var id in new[] { "masha", "rin", "ganz", "salt", "nox" }) StoryState.Join(id, 40);
            foreach (var k in new[] { "s2_kr", "s2_king", "s2_nox" }) StoryState.Apply(new Newtonsoft.Json.Linq.JObject { ["op"] = "flag", ["k"] = k, ["v"] = never ? 2 : 1 });
            m_stage.Answers.Enqueue(never ? 1 : 0);   // カリオストロを 許しますか?
            Assert.IsTrue(StoryRunner.Start("boss8"));
            if (Said("……怒って いいのよ。") != never) m_bad.Add("王妃の 文が ちがう never=" + never);
            if (!Said("王妃セレネ「……泣いて、いいのよ。」")) m_bad.Add("もとの 文が ない");
            Done();
        }

        /// <summary>先に 済ませて おく 依頼(受けて、果たして、報告する)。</summary>
        void Finish(string id)
        {
            var q = StoryQuest.Quests.First(x => (string)x["id"] == id); var t = q["target"]; var type = (string)q["type"];
            if (StoryQuest.Status(q) == "done") return; if ((string)q["prereq"] != null) Finish((string)q["prereq"]);
            var giver = "{\"x\":1,\"y\":1,\"npc\":true,\"qid\":\"" + id + "\"}"; var map = "T" + (int)q["r"];
            m_stage.Answers.Clear(); Touch(map, giver, "qx_" + id);
            if (type == "kill") StoryQuest.OnWin(Enumerable.Repeat((string)t["mon"], (int)t["n"]));
            else if (type == "item") PartyStore.AddItem((string)t["item"], (int)t["n"]);
            else if (type == "deliver") Touch("T" + (int)t["toR"], "{\"x\":2,\"y\":2,\"npc\":true,\"rq\":\"" + id + "\"}", "qx_" + id);
            else if (type == "visit") StoryRunner.Drive(StoryQuest.OnEnter((string)t["place"] == "dungeon" ? "D" + (int)t["pr"] + "_1" : "F" + (int)t["pr"]));
            Touch(map, giver, "qx_" + id); Assert.AreEqual("done", StoryQuest.Status(q), id);
        }

        /// <summary>選ぶ 依頼:選んだ 結果が 残り、品の 行き先・町に 残る 物・クエストの 行が 変わる。</summary>
        [TestCase(0)]
        [TestCase(1)]
        public void Story2_ChooseQuest_OutcomeStays(int pick)
        {
            S.SetFlag("kinri", true); S.SetFlag("prologue", true); S.step = 18;
            foreach (var pr in ((Newtonsoft.Json.Linq.JObject)StoryQuest.Root["choose"]).Properties())
            {
                var q = StoryQuest.Quests.First(x => (string)x["id"] == pr.Name); var t = q["target"]; var type = (string)q["type"];
                var giver = "{\"x\":1,\"y\":1,\"npc\":true,\"qid\":\"" + pr.Name + "\"}"; var map = "T" + (int)q["r"];
                if ((string)q["prereq"] != null) Finish((string)q["prereq"]);
                m_stage.Answers.Clear(); Touch(map, giver, "qx_" + pr.Name);
                if (type == "kill") StoryQuest.OnWin(Enumerable.Repeat((string)t["mon"], (int)t["n"]));
                else if (type == "item") PartyStore.AddItem((string)t["item"], (int)t["n"]);
                else if (type == "visit") StoryRunner.Drive(StoryQuest.OnEnter((string)t["place"] == "dungeon" ? "D" + (int)t["pr"] + "_1" : "F" + (int)t["pr"]));
                if (StoryQuest.Status(q) == "done") { m_bad.Add(pr.Name + ": 選ぶ 前に 終わった"); continue; }
                m_stage.Answers.Clear(); m_stage.Answers.Enqueue(pick); Touch(map, giver, "qx_" + pr.Name);
                if (!StoryQuest.Done(pr.Name, pick + 1)) m_bad.Add(pr.Name + ": 結果が 残らない");
                if (StoryQuest.Done(pr.Name, 2 - pick)) m_bad.Add(pr.Name + ": 選ばなかった 方も 済み");
                var row = StoryQuest.Rows().FirstOrDefault(r => r.done && r.lines.Any(l => l.Contains((string)pr.Value["out"][pick])));
                if (row == null) m_bad.Add(pr.Name + ": クエストの 行に 結末が ない");
            }
            int props = 0; for (int r = 0; r < 8; r++) props += StoryQuest.ExtraPeople("T" + r).Count(j => j.Contains("\"prop\""));
            if (props == 0) m_bad.Add("町に 物が 残らない");
            Done();
        }

        /// <summary>「それぞれの その後」:場所を 見せて、終わったら 訪れた 記録と 最後の 町を 元に 戻す。</summary>
        [Test]
        public void Story2_Epilogue_Views()
        {
            S.SetFlag("kinri", true); S.SetFlag("prologue", true); S.SetFlag("clear", true); S.step = 18; S.mapId = "T0";
            var pat = (Newtonsoft.Json.Linq.JArray)StoryData.Root["epi"]["pat"]; Assert.AreEqual(12, pat.Count);
            Assert.AreEqual("5", StoryEpilogue.KeyOf("ホワイトニアの 大聖堂。千年ぶんの 名を 刻んだ 壁。")); Assert.AreEqual("n0", StoryEpilogue.KeyOf("月食の 季節の ひと夜は〈門守の日〉と 呼ばれる。"));
            var f0 = S.flags.ToArray(); int town = PartyStore.Current.LastTown;
            StoryRunner.Drive(StorySide.Epilogue());
            CollectionAssert.AreEquivalent(f0, S.flags); Assert.AreEqual(town, PartyStore.Current.LastTown);
            Done();
        }

        /// <summary>人物の 出し入れを 書きとめる 舞台(ほかは 試験の 舞台へ)。</summary>
        sealed class ActorSpy : IStoryStage, IStoryActorStage
        {
            readonly IStoryStage m; public readonly HashSet<string> Up = new HashSet<string>(); public int Put, Max;
            public ActorSpy(IStoryStage s) { m = s; }
            public System.Collections.IEnumerator Say(string[] pages) => m.Say(pages);
            public System.Collections.IEnumerator Narrate(string text) => m.Narrate(text);
            public System.Collections.IEnumerator Ask(string q, string[] o, int c, int[] r) => m.Ask(q, o, c, r);
            public System.Collections.IEnumerator Curtain(bool on) => m.Curtain(on);
            public System.Collections.IEnumerator Transfer(string map, int x, int y, string dir) => m.Transfer(map, x, y, dir);
            public System.Collections.IEnumerator Battle(EncounterRequest req, bool[] r) => m.Battle(req, r);
            public void Save() => m.Save();
            public System.Collections.IEnumerator Wait(float sec) { yield break; }
            public System.Collections.IEnumerator Act(Newtonsoft.Json.Linq.JToken op)
            {
                var k = (string)op["op"]; var id = (string)op["a"];
                if (k == "actor") { Up.Add(id); Put++; Max = System.Math.Max(Max, Up.Count); } else if (k == "exit") Up.Remove(id);
                yield break;
            }
        }

        /// <summary>「その後」の 景色の 人:次の 景色へ 移る ときと 終わる ときに 片づく(前の 場所の 人が 残らない)。</summary>
        [Test]
        public void Story2_Epilogue_PeopleLeave()
        {
            S.SetFlag("prologue", true); S.SetFlag("clear", true); S.step = 18; S.mapId = "T0";
            var spy = new ActorSpy(m_stage); StoryRunner.Stage = spy;
            var views = (Newtonsoft.Json.Linq.JObject)StoryData.Root["epi"]["views"]; int most = 0, all = 0;
            foreach (var v in views.Properties()) { int n = v.Value.Count(o => (string)o["op"] == "actor"); most = System.Math.Max(most, n); all += n; }
            Assert.Greater(most, 0);
            StoryRunner.Drive(StorySide.Epilogue());
            Assert.AreEqual(all, spy.Put); Assert.LessOrEqual(spy.Max, most, "前の 景色の 人が 残った"); Assert.IsEmpty(spy.Up);
            Done();
        }

        /// <summary>クリア後、連れて いない ノクスだけが 霧の 町に いる(main.js:45)。</summary>
        [Test]
        public void Story2_ClearNox_InMistTown()
        {
            S.step = 18; bool Here(string m) => StoryDirector.ExtraPeople(m).Any(j => j.Contains("……なんだ、来たのか。"));
            if (StoryState.InParty("nox")) PartyStore.RemoveMember("nox");
            Assert.IsFalse(Here("T4"), "クリア前"); S.SetFlag("clear", true);
            Assert.IsTrue(Here("T4")); Assert.IsFalse(Here("T3"));
            var e = Newtonsoft.Json.Linq.JObject.Parse(StoryDirector.ExtraPeople("T4").First(j => j.Contains("……なんだ、来たのか。")));
            Assert.AreEqual(26, (int)e["x"]); Assert.AreEqual(14, (int)e["y"]);
            StoryState.Join("nox", 40); Assert.IsFalse(Here("T4"), "仲間に いる とき");
            Done();
        }

        /// <summary>倒した U2 の 騎士と、仲間に した 迷宮の 魔物は 消える(判断の 側。地図が 呼ぶかは World の 試験)。</summary>
        [Test]
        public void Story2_Beaten_Gone()
        {
            const string vx = "{\"x\":20,\"y\":7,\"uraBoss\":\"gaius\",\"spr\":{\"type\":\"vx\"}}", nk = "{\"x\":26,\"y\":13,\"spr\":{\"type\":\"nk\",\"id\":\"puru\"}}";
            Assert.AreEqual(true, StoryDirector.IsEventVisible(vx, "U2")); S.SetFlag("ura_gaius", true); Assert.AreEqual(false, StoryDirector.IsEventVisible(vx, "U2"));
            Assert.AreEqual(true, StoryDirector.IsEventVisible(nk, "D0_0")); S.SetFlag("nkBack_puru", true); Assert.AreEqual(false, StoryDirector.IsEventVisible(nk, "D0_0"));
            Done();
        }

        /// <summary>一度 挑んだ ボス:問いが 出て、飛ばす / はじめから / やめる が 選べる。めやすは その 後(nakama.js:7880・10286)。</summary>
        [Test]
        public void Story2_BossAgain_AskAndSkip()
        {
            S.SetFlag("kinri", true); S.SetFlag("prologue", true); S.step = 4;
            const string ev = "{\"kind\":\"boss\",\"x\":0,\"y\":0,\"boss\":1}"; var old = StoryDirector.BossHint; StoryDirector.BossHint = null;
            int Pre() { int k = m_stage.Log.FindIndex(l => l.StartsWith("battle:")); return m_stage.Log.Take(k < 0 ? m_stage.Log.Count : k).Count(l => l.StartsWith("say:") || l.StartsWith("narr:")); }
            void Go(params int[] a) { S.SetFlag("boss1", false); S.beatenBosses?.Clear(); S.step = 2; m_stage.Log.Clear(); m_stage.Battles.Clear(); m_stage.Answers.Clear(); foreach (var x in a) m_stage.Answers.Enqueue(x); m_ran.Clear(); StoryDirector.TryHandle(ev, "D1_2"); }
            try
            {
                Go(); Assert.AreEqual(1, m_stage.Battles.Count, "1回目"); int full = Pre(); Assert.Greater(full, 0); Assert.IsFalse(m_stage.Log.Any(l => l.Contains("ふたたび")));
                Go(0); Assert.AreEqual(0, Pre(), "前口上を 飛ばす"); Assert.AreEqual(1, m_stage.Battles.Count); Assert.IsTrue(m_stage.Log.Last(l => l.StartsWith("say:") || l.StartsWith("narr:")).Length > 0, "戦いの 後の 文は 出る");
                Go(1); Assert.AreEqual(full, Pre(), "はじめから"); Go(2); Assert.AreEqual(0, m_stage.Battles.Count, "やめておく"); CollectionAssert.DoesNotContain(m_ran, "boss1");
                StoryDirector.BossHint = r => r == 1 ? "めやす" : null;
                Go(1, 1); Assert.AreEqual(0, m_stage.Battles.Count, "引き返す"); int i = m_stage.Log.FindIndex(l => l.Contains("ふたたび")), j = m_stage.Log.FindIndex(l => l.Contains("めやす")); Assert.IsTrue(i >= 0 && j > i, "順番");
                Go(0, 0); Assert.AreEqual(1, m_stage.Battles.Count); Assert.AreEqual(0, Pre());
            }
            finally { StoryDirector.BossHint = old; }
            m_bad.Clear(); Done();
        }

        /// <summary>「三日の あいだ」眠った あと:控えも 含めて 全快する(nakama.js:10787)。</summary>
        [Test]
        public void Story2_ThreeDays_Heals()
        {
            foreach (var id in new[] { "boss5", "town0_s11" })
            {
                var ops = (JArray)StoryData.Script(id); int k = Enumerable.Range(0, ops.Count).First(i => ((string)ops[i]["t"] ?? "").StartsWith("――三日の あいだ、")), h = Enumerable.Range(0, k).Last(i => (string)ops[i]["op"] == "heal");
                Assert.IsFalse(ops.Skip(h).Take(k - h).Any(o => (string)o["op"] == "say" || (string)o["op"] == "narr"), id + ": 文の 直前");
                PartyStore.AddMember("ganz", 5); PartyStore.AddMember("nox", 5); PartyStore.RemoveMember("nox"); var p = PartyStore.Current;
                var all = p.Members.Concat(p.Benched.Values).ToList(); Assert.IsTrue(all.Any(m => m.Id == "nox"));
                foreach (var m in all) { m.Hp = 1; m.Mp = 0; }
                PartyStore.Commit(); StoryRunner.Stage = m_stage; StoryRunner.Drive(StoryRunner.Play(new JArray(ops[h])));
                p = PartyStore.Current; foreach (var m in p.Members.Concat(p.Benched.Values)) { Assert.AreEqual(p.Mhp(m), m.Hp, id + " " + m.Id); Assert.AreEqual(p.Mmp(m), m.Mp, id + " " + m.Id); }
            }
        }

        /// <summary>ひとりで 歩く 場面:顔ぶれは 主人公だけに なり、終われば 並びごと 戻る。途中の 保存・読みこみでも 壊れない。</summary>
        [Test]
        public void Story2_Solo_Party()
        {
            foreach (var id in new[] { "ganz", "salt", "nox", "masha", "rin" }) PartyStore.AddMember(id, 10);
            List<string> P() => PartyStore.Current.Members.Select(m => m.Id).ToList();
            JObject Op(params string[] ids) => new JObject { ["op"] = "party", ["ids"] = new JArray(ids) };
            var all = P(); Assert.AreEqual(6, all.Count); long gold = PartyStore.Current.Gold;
            StoryState.Apply(Op("hero")); CollectionAssert.AreEqual(new[] { "hero" }, P()); Assert.IsTrue(StoryState.Solo);
            StoryState.Apply(Op("hero")); CollectionAssert.AreEqual(new[] { "hero" }, P());   // 重ねても 控えは 動かない
            string pj = S.partyJson, ej = S.extraJson;
            StoryState.Apply(Op("hero", "ganz")); CollectionAssert.AreEqual(all, P(), "記録の 顔ぶれでは なく、その人の 並びへ"); Assert.IsFalse(StoryState.Solo); Assert.AreEqual(gold, PartyStore.Current.Gold);
            Assert.IsEmpty(PartyStore.Current.Benched.Keys.Intersect(all));
            // 途中で 保存した ものを 読んだ とき
            S.partyJson = pj; S.extraJson = ej; PartyStore.Reload(); CollectionAssert.AreEqual(new[] { "hero" }, P());
            S.SetFlag("prologue", true); S.SetFlag("mashaJoin", true); StoryDirector.OnMapEnter("T0"); CollectionAssert.AreEqual(all, P(), "読みこみの 後"); Assert.IsFalse(StoryState.Solo);
            // 台本が 途中で 終わった とき
            StoryRunner.StartOps("solo", new JArray(Op("hero"))); CollectionAssert.AreEqual(all, P(), "台本の 終わり");
            // ひとりの 間には 戦いも 保存も ない(全滅で 顔ぶれが 失われる 道が ない)
            int pairs = 0;
            foreach (var id in StoryData.ScriptIds)
            {
                bool solo = false; var flat = new List<JToken>(); void Flat(JToken L) { foreach (var o in (JArray)L) { if ((string)o["op"] == "case") { foreach (var b in ((JObject)o["of"]).Properties()) Flat(b.Value); if (o["ops"] is JArray e) Flat(e); } else flat.Add(o); } } Flat(StoryData.Script(id));
                foreach (var o in flat)
                {
                    string op = (string)o["op"];
                    if (op == "party") { solo = ((JArray)o["ids"]).Count == 1; if (solo) pairs++; continue; }
                    if (solo) foreach (var q in new[] { (JObject)o }.Concat(((JObject)o).Descendants().OfType<JObject>())) { string x = (string)q["op"]; Assert.IsFalse(x == "battle" || x == "save" || x == "join" || x == "leave", id + " " + x); }
                }
                Assert.IsFalse(solo, id + ": 戻して いない");
            }
            Assert.AreEqual(5, pairs);
        }

        /// <summary>台本の 中の 戦いから 逃げる(npc2.js:150・nk_data.js:326・nakama.js:5634)。</summary>
        [Test]
        public void Story2_Flee()
        {
            S.SetFlag("kinri", true); S.SetFlag("prologue", true); S.step = 1;
            m_stage.Flee = 1; StoryDirector.OnMapEnter("F0");
            Assert.AreEqual(1, m_stage.Battles.Count); Assert.IsTrue(m_stage.Log.Last(l => l.StartsWith("say:")).Contains("もう一度 助けて")); Assert.IsFalse(S.HasFlag("mashaJoin")); Assert.IsFalse(S.HasFlag("rura")); Assert.IsFalse(PartyStore.Current.Members.Any(m => m.Id == "masha"));
            StoryDirector.OnMapEnter("F0"); Assert.AreEqual(2, m_stage.Battles.Count, "もう一度 会える"); Assert.IsTrue(S.HasFlag("mashaJoin")); Assert.IsTrue(PartyStore.Current.Members.Any(m => m.Id == "masha"));
            // 森:逃げると そこで 終わり、出来事は 残る
            m_stage.Flee = 1; m_stage.Log.Clear(); int n = PartyStore.Current.Members.Count; StoryRunner.Start("kid_puru"); Assert.IsTrue(m_stage.Log.Last().StartsWith("battle:")); Assert.AreEqual(n, PartyStore.Current.Members.Count); Assert.IsFalse(S.HasFlag("nk_puru"));
            foreach (var id in StoryData.ScriptIds) foreach (var o in ((JToken)StoryData.Script(id)).SelectTokens("$..*").OfType<JObject>().Where(x => (string)x["op"] == "battle"))
                Assert.AreEqual(!((bool?)o["boss"] ?? false) && (string)o["troopId"] != "s2:duel", o["esc"] != null, id + " " + o["troopId"]);
        }

        /// <summary>台本の 挿絵の 頁:鍵は どれも 絵が あり、出した 絵は 台本の 終わりまでに 片づく。</summary>
        [Test]
        public void Story2_ArtKeysExist()
        {
            var keys = new HashSet<string>();
            void W(Newtonsoft.Json.Linq.JToken t) { if (t is Newtonsoft.Json.Linq.JObject o) { if ((string)(o["op"] as Newtonsoft.Json.Linq.JValue) == "art") keys.Add((string)o["key"]); foreach (var p in o.Properties()) W(p.Value); } else if (t is Newtonsoft.Json.Linq.JArray a) foreach (var x in a) W(x); }
            W(StoryData.Root["scripts"]); W(StoryData.Root["epi"]);
            Assert.Greater(keys.Count, 15);
            foreach (var k in keys) if (!World.SceneArt.Has(k)) m_bad.Add("絵が ない: " + k);
            Done();
        }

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

        /// <summary>町の 長老役と 王:段・主・黒い 空・閉幕の 全部の 状態で、1度目と 2度目の 文が TK の 関数の 答えと 同じ(正解 tk_elder.json は TK の elderLine / kingLine を 動かした もの)。</summary>
        [Test]
        public void Story2_Elder_King()
        {
            var fx = JArray.Parse(System.IO.File.ReadAllText(Application.dataPath + "/Scripts/Story/Editor/tk_elder.json"));
            var at = JObject.Parse(Resources.Load<TextAsset>("Story/elder").text)["at"]; int n = 0; var bad = new List<string>();
            var all = fx.SelectMany(x => ((string)x[2]).Split(',')).Distinct().ToArray();
            foreach (JArray x in fx)
            {
                int r = (int)x[0]; string map = r < 0 ? "I0_castle" : "T" + r; S.step = (int)x[1];
                foreach (var k in all) S.SetFlag(k, false); foreach (var k in ((string)x[2]).Split(',')) if (k != "") S.SetFlag(k, true);
                S.SetFlag("eldT" + r, false); S.SetFlag("eldF" + r, false);
                var e = new JObject { ["x"] = at[map][0], ["y"] = at[map][1] };
                for (int i = 3; i < 5; i++)
                {
                    string tk = string.Join("\f", StoryText.Pages((string)x[i])); var look = StoryDirector.ElderLine(e, map, false); var u = StoryDirector.ElderLine(e, map, true);
                    // null = 地図の 文の まま(主を 倒す 前・ガンツの 打ち直し)
                    if (u == null) { if (r >= 5 || r < 0 || r == 0 || (S.HasFlag("boss" + r) && !(r == 3 && S.step == 16))) bad.Add($"{map} 段{S.step} {i - 2}度目:文が 無い"); continue; }
                    n++; if (string.Join("\f", u) != tk || string.Join("\f", look) != tk) bad.Add($"{map} 段{S.step} {i - 2}度目 U:{u[0]} TK:{tk}");
                }
            }
            Assert.IsEmpty(bad, string.Join("\n", bad.Take(8))); Assert.Greater(n, 180);
        }

        /// <summary>「風に 乗る うた」は、白い 月が 戻った 後だけ 文が ぜんぶ 変わる(nakama.js:5366)。</summary>
        [Test]
        public void Story2_Quest_AfterMoon()
        {
            var q = StoryQuest.Quests.First(x => (string)x["id"] == "q_r7_1");
            foreach (var (k, a, b) in new[] { ("offer", "まだ 聞こえるか 確かめて", "ぴたりと 止んで"), ("progress", "歌が 聞こえたら 十分さ", "何も 聞こえなくても"), ("complete", "聞こえたかい", "静かだったかい"), ("after", "先に はずしたねえ", "いい お客でねえ"), ("summary", "まだ聞こえるか", "どうなったか") })
            {
                S.SetFlag("clear", false); StringAssert.Contains(a, StoryQuest.Tx(q, k)); S.SetFlag("clear", true); StringAssert.Contains(b, StoryQuest.Tx(q, k));
            }
            StringAssert.Contains("もう 歌って", StoryQuest.Tx(q, "findLine"));
        }

        /// <summary>幼いころの 森:階段で 次の 地図へ 移ると 全快する(nakama.js:4912)。同じ 地図の 読み直し・ほかの 地図では しない。</summary>
        [Test]
        public void Story2_KidStairs_Heal()
        {
            S.SetFlag("prologue", true); var m = PartyStore.Current.Members[0];
            void Go(string id, bool healed) { m.Hp = 1; StoryDirector.OnMapEnter(id); Assert.AreEqual(healed, m.Hp > 1, id); }
            Go("F0", false); Go("K1", false); Go("K1", false); Go("K2", true); Go("F0", false);
        }

        /// <summary>調べ物・町の 人の 文が、顔ぶれ・旗で TK と 同じに 変わる(正解 tk_vary.json は TK の 出来事を 仲間を 入れ替えて 動かして 取った 画面の 文)。</summary>
        [Test]
        public void Story2_Map_VaryLines()
        {
            var fx = JArray.Parse(System.IO.File.ReadAllText(Application.dataPath + "/Scripts/Story/Editor/tk_vary.json")); var bad = new List<string>(); int n = 0;
            foreach (JArray x in fx)
            {
                S.flags.Clear(); foreach (var f in new[] { "prologue", "mashaJoin", "boss0", "boss1", "boss2", "boss3", "boss4", "boss5", "boss6", "boss7", "fall" }) S.SetFlag(f, true);
                S.step = (int)x[2]; if (S.step >= 18) foreach (var f in new[] { "clear", "boss8", "sword", "broken", "selene", "ura_intro" }) S.SetFlag(f, true);
                var want = ((JArray)x[7]).Select(z => (string)z).ToList(); var k = (JArray)x[3]; var v = (JArray)x[4];
                for (int i = 0; i < k.Count; i++) { var key = (string)k[i]; if (key[0] == '@') { want.Remove(key.Substring(1)); if ((bool)v[i]) want.Add(key.Substring(1)); } else StoryState.Apply(new JObject { ["op"] = "flag", ["k"] = key, ["v"] = v[i] }); }
                foreach (var id in PartyStore.Current.Members.Select(m => m.Id).ToList()) if (id != "hero" && !want.Contains(id)) PartyStore.RemoveMember(id);
                foreach (var id in want) if (!PartyStore.Current.Members.Any(m => m.Id == id)) PartyStore.AddMember(id, 10);
                var at = ((string)x[1]).Split(','); var e = new JObject { ["x"] = int.Parse(at[0]), ["y"] = int.Parse(at[1]) };
                var u = StoryDirector.VaryLines(e, (string)x[0]); string a = u == null ? "(無い)" : string.Join("\f", u), b = string.Join("\f", ((JArray)x[6]).Select(z => (string)z)); n++;
                if (a != b) bad.Add($"{x[0]} {x[1]} 段{x[2]} {k.ToString(Newtonsoft.Json.Formatting.None)}={v.ToString(Newtonsoft.Json.Formatting.None)}\n U:{a}\n T:{b}");
            }
            Assert.IsEmpty(bad, bad.Count + "/" + n + "\n" + string.Join("\n", bad.Take(6))); Assert.Greater(n, 30);
        }

        /// <summary>王妃の 肖像画:絵に 合わせた 文に 差しかわる(nakama.js:3582)。入れ子の「 」は『 』に(6556)。</summary>
        [Test]
        public void Story2_Portrait_Text()
        {
            Assert.AreEqual("王妃セレネの 肖像画。\n膝の 本に 手を 添えて、静かに ほほえんでいる。", StoryText.Final("王妃セレネの 肖像画。\n白百合を 抱いて、静かに ほほえんでいる。"));
            Assert.AreEqual("ソルト「先生は『はい』と。」", StoryText.Kagi("ソルト「先生は「はい」と。」"));
            Assert.IsNotNull(Resources.Load<TextAsset>("TK/pic/P_sel"), "肖像画の 絵");
        }
        // <combo>
        sealed class ComboStage : IStoryStage
        {
            readonly IStoryStage m; public readonly List<string> T = new List<string>(); int k; static readonly int[] Plan = { 0, 0, 1, 1, 2 }; public int[] Ans; int a;
            public ComboStage(IStoryStage s) { m = s; }
            public System.Collections.IEnumerator Say(string[] p) { T.AddRange(p.SelectMany(x => x.Split('\f'))); yield break; }
            public System.Collections.IEnumerator Narrate(string t) { T.AddRange(t.Split('\f')); yield break; }
            public System.Collections.IEnumerator Ask(string q, string[] o, int c, int[] r) { if (q == "どうする?") r[0] = Plan[k++ % 5]; else { r[0] = Ans != null && a < Ans.Length ? Ans[a] : 0; a++; T.Add("?" + q); } yield break; }
            public System.Collections.IEnumerator Curtain(bool on) => m.Curtain(on);
            public System.Collections.IEnumerator Transfer(string map, int x, int y, string dir) => m.Transfer(map, x, y, dir);
            public System.Collections.IEnumerator Battle(EncounterRequest req, bool[] r) => m.Battle(req, r);
            public void Save() => m.Save();
            public System.Collections.IEnumerator Wait(float sec) { yield break; }
        }
        /// <summary>台本の 文が、仲間・旗の どの 組でも TK と 同じ(正解 tk_combo.json は、TK の 場面を 組ごとに 動かして 取った 画面の 文)。</summary>
        [Test]
        public void Story2_Combos_MatchTk() => RunCombos(JArray.Parse(System.IO.File.ReadAllText(Application.dataPath + "/Scripts/Story/Editor/tk_combo.json")), null, 60);
        /// <summary>選択肢の 2つ目以降の 答えも:TK で 流した 回から、台本の 枝を 残らず 通す 分を 選んだ もの(ust/cmp_all.js)。</summary>
        [Test]
        public void Story2_Answers_MatchTk() { var j = JObject.Parse(System.IO.File.ReadAllText(Application.dataPath + "/Scripts/Story/Editor/tk_answers.json")); RunCombos((JArray)j["fx"], j["tab"].Select(t => (string)t).ToArray(), 100); }
        void RunCombos(JArray fx, string[] tab, int min)
        {
            var bad = new List<string>(); int n = 0;
            foreach (JObject x in fx)
            {
                S.flags.Clear(); S.extraJson = ""; PartyStore.Clear(); PartyStore.NewGame();
                foreach (var f in new[] { "prologue", "mashaJoin" }) S.SetFlag(f, true); S.step = 17;
                foreach (var f in ((JObject)x["f"]).Properties()) StoryState.Apply(new JObject { ["op"] = "flag", ["k"] = f.Name, ["v"] = f.Value });
                if (x["f"]["ss"] is JObject xs) S.extraJson = new JObject { ["ss"] = xs.DeepClone() }.ToString(Newtonsoft.Json.Formatting.None);   // 手元に 残した 品(髪飾り)
                var want = ((JArray)x["party"]).Select(z => (string)z).ToList();
                foreach (var id in PartyStore.Current.Members.Select(m => m.Id).ToList()) if (id != "hero" && !want.Contains(id)) PartyStore.RemoveMember(id);
                foreach (var id in want) if (!PartyStore.Current.Members.Any(m => m.Id == id)) PartyStore.AddMember(id, 40);
                var st = new ComboStage(m_stage) { Ans = x["ans"]?.Select(q => (int)q).ToArray() }; StoryRunner.Stage = st; StoryRoam.SyncAgain = true; try { StoryRunner.Start((string)x["id"]); } finally { StoryRoam.SyncAgain = false; } n++;
                var a = st.T; int e0 = a.IndexOf("―― それぞれの その後 ――"), e1 = a.FindIndex(t => t.StartsWith("ひとつの 旅が 終わった。"));
                if (e0 >= 0 && e1 > e0) { a.RemoveRange(e0, e1 - e0 + 1); a.Insert(e0, "#EPI"); }
                var b = ((JArray)x["t"]).Select(t => StoryText.Kagi(tab == null ? (string)t : tab[(int)t])).ToList(); if (b.Remove("#KC")) { int kc = a.FindIndex(t => t.StartsWith("……森で 過ごした あの日の ことは")); if (kc >= 0) a.RemoveRange(kc, 2); else if (S.HasFlag("kid")) bad.Add("引きつぎの 文が 無い"); } int i = 0; while (i < a.Count && i < b.Count && a[i] == b[i]) i++;
                if (i < a.Count || i < b.Count) bad.Add($"{x["id"]} 旗{x["f"].ToString(Newtonsoft.Json.Formatting.None)} 顔ぶれ{string.Join(",", want)} {i}/{a.Count}/{b.Count}\n U:{(i < a.Count ? a[i] : "(終わり)")}\n T:{(i < b.Count ? b[i] : "(終わり)")}");
            }
            Assert.IsEmpty(bad, bad.Count + "/" + n + "\n" + string.Join("\n", bad.Take(8))); Assert.Greater(n, min);
        }
        /// <summary>聖剣の 後からの 回想(nakama.js:3334・3335)/リリアの 2回目(3044)/ガンツ再会で 挙げる 森の 仲間(nk_data.js:567)。</summary>
        [Test]
        public void Story2_LateHoly_LiliaAgain_NkGot()
        {
            void New(int step, params string[] fl) { S.flags.Clear(); S.extraJson = ""; PartyStore.Clear(); PartyStore.NewGame(); S.step = step; foreach (var f in new[] { "prologue", "mashaJoin" }.Concat(fl)) S.SetFlag(f, true); }
            List<string> Run(string id) { var st = new ComboStage(m_stage); StoryRunner.Stage = st; StoryRunner.Start(id); return st.T; }
            New(17, "sword"); Assert.AreEqual("awaken_late", StoryDirector.PickEnter("D8_3", out _)); Assert.AreEqual("enter_D8_2", StoryDirector.PickEnter("D8_2", out _));
            foreach (var id in new[] { "ganz", "salt", "nox", "rin" }) if (!PartyStore.Current.Members.Any(m => m.Id == id)) PartyStore.AddMember(id, 40);
            var a = Run("awaken_late"); Assert.IsTrue(a[0].StartsWith("ソルト「{H}、これを 見てください。"), a[0]); Assert.IsTrue(S.HasFlag("gzm")); Assert.AreNotEqual("awaken_late", StoryDirector.PickEnter("D8_3", out _));
            New(18, "clear", "ura_in_U1"); Assert.AreEqual("awaken_late", StoryDirector.PickEnter("U1", out _)); S.SetFlag("gzm", true); Assert.IsNull(StoryDirector.PickEnter("U1", out _));
            New(18, "clear", "gzm", "ura_lilia"); Assert.IsTrue(Run("ura_U4_again")[0].StartsWith("リリア「この 下に、")); S.SetFlag("ura_iwao", true); Assert.IsTrue(Run("ura_U4_again")[0].StartsWith("リリア「イワオ、また 大きく"));
            New(5, "nkMem"); Assert.IsTrue(Run("town3_s5").Any(t => t.StartsWith("ガンツ「おれ、旅の 鍛冶屋から")));
            New(5, "nkMem", "nkBack_puru", "nkBack_grin"); a = Run("town3_s5"); Assert.Contains("ガンツ「……え? プルルと グリンが、もう おまえと いっしょに いる!?」", a); Assert.IsTrue(a.Any(t => t.StartsWith("ガンツ「……だったら、残りの"))); Assert.IsFalse(a.Any(t => t.StartsWith("ガンツ「おれ、旅の 鍛冶屋から")));
        }
        /// <summary>場面の 途中で 同じ 旗が 立っても、at0 の 付いた 枝は 始まりの 値で 選ぶ(記録の 枝は 始まりの 旗の 違い)。付いて いない 枝は その場の 値。</summary>
        [Test]
        public void Story2_CaseAt0_UsesFlagAtScriptStart()
        {
            var sc = (JObject)StoryData.Root["scripts"];
            JObject C(string t, bool at0) { var c = JObject.Parse("{\"op\":\"case\",\"flag\":\"vxBone\",\"of\":{\"true\":[{\"op\":\"say\",\"t\":\"" + t + "後\"}]},\"ops\":[{\"op\":\"say\",\"t\":\"" + t + "前\"}]}"); if (at0) c["at0"] = 1; return c; }
            sc["zz_at0"] = new JObject { ["id"] = "zz_at0", ["ops"] = new JArray { JObject.Parse("{\"op\":\"flag\",\"k\":\"vxBone\",\"v\":1}"), C("始", true), C("今", false) } };
            try
            {
                foreach (bool had in new[] { false, true })
                {
                    S.flags.Clear(); S.extraJson = ""; if (had) S.SetFlag("vxBone", true);
                    var st = new ComboStage(m_stage); StoryRunner.Stage = st; StoryRunner.Start("zz_at0"); Assert.AreEqual(had ? "始後|今後" : "始前|今後", string.Join("|", st.T));
                }
            }
            finally { sc.Remove("zz_at0"); }
        }
        /// <summary>王の間の 肖像画:文は 絵(膝の 本)に 合わせて 出る(nakama.js:3582)。</summary>
        [Test]
        public void Story2_Portrait_TextMatchesPicture()
        {
            S.flags.Clear(); S.extraJson = ""; var st = new ComboStage(m_stage); StoryRunner.Stage = st;
            Assert.IsTrue(StoryDirector.TryHandle("{\"kind\":\"examine\",\"x\":15,\"y\":1,\"lines\":[\"王妃セレネの 肖像画。\\n白百合を 抱いて、静かに ほほえんでいる。\"]}", "I0_castle"));
            StringAssert.Contains("膝の 本に 手を 添えて、静かに ほほえんでいる。", string.Join("|", st.T));
        }
        /// <summary>差しかえの 規則を、交流・絆・依頼・サイドストーリー・旗・顔ぶれ・地図を 変えた 60 状態で TK(STORY2.fix)と 比べる。</summary>
        [Test]
        public void Story2_FixRules_MatchTk()
        {
            var j = JObject.Parse(System.IO.File.ReadAllText(Application.dataPath + "/Scripts/Story/Editor/tk_fix.json")); var keys = j["keys"].Select(k => (string)k).ToArray(); var tab = j["tab"].Select(k => (string)k).ToArray(); var sts = (JArray)j["sts"]; var bad = new List<string>(); int n = 0;
            try
            {
                for (int si = 0; si < sts.Count; si++)
                {
                    var x = sts[si]; S.flags.Clear(); PartyStore.Clear(); PartyStore.NewGame(); S.step = (int)x["step"]; S.extraJson = ""; foreach (var f in new[] { "prologue", "mashaJoin" }) S.SetFlag(f, true);
                    foreach (var f in ((JObject)x["f"]).Properties()) StoryState.Apply(new JObject { ["op"] = "flag", ["k"] = f.Name, ["v"] = f.Value });
                    var want = x["party"].Select(z => (string)z).ToList(); foreach (var id in PartyStore.Current.Members.Select(m => m.Id).ToList()) if (id != "hero" && !want.Contains(id)) PartyStore.RemoveMember(id);
                    foreach (var id in want) if (!PartyStore.Current.Members.Any(m => m.Id == id)) PartyStore.AddMember(id, 40);
                    var ex = string.IsNullOrEmpty(S.extraJson) ? new JObject() : JObject.Parse(S.extraJson); var qs = new JObject(); foreach (var q in ((JObject)x["q"]).Properties()) qs[q.Name] = new JObject { ["s"] = 2, ["ch"] = q.Value };
                    ex["qx"] = qs; ex["bond"] = new JObject { ["lux"] = new JObject { ["lv"] = x["bl"]["lux"] } }; var ss = new JObject { ["st"] = x["ss"].DeepClone(), ["pg"] = x["pg"], ["keep"] = new JObject() }; if ((bool)x["keep"]) ss["keep"]["hairpin"] = true; ex["ss"] = ss; S.extraJson = ex.ToString(Newtonsoft.Json.Formatting.None);
                    PartyStore.Current.Kz = new JObject { ["lv"] = x["kl"].DeepClone() }; StoryText.MapId = (string)x["map"]; var rs = ((JArray)j["res"][si]).Select(q => (int)q).ToArray();
                    for (int k = 0; k < keys.Length; k++) { n++; var t = StoryText.Fix(keys[k]); var w = tab[rs[k]]; if (t != w) bad.Add($"状態{si} {keys[k]}\n U:{t}\n T:{w}"); }
                }
            }
            finally { StoryText.MapId = null; }
            Assert.IsEmpty(bad, bad.Count + "/" + n + "\n" + string.Join("\n", bad.Take(10))); Assert.Greater(n, 40000);
        }
        // </combo>
    }
}
