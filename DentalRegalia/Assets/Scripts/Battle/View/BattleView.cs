// 戦闘シーンの 進行役(TK js/battle.js battle() の 流れ)。BattleSystem(計算)の 出来事を 順に 見せ、UI 担当に イベントで 知らせる。
//  UI(uGUI)は 次のイベントに つなぐ(BattleHudBinder が 自動で つなぐ):
//    OnBattleStart(view)            … 戦闘開始(view.System / view.Party で 中身を読む)
//    OnLog(text) / OnLogClear()     … ログ窓(TK の blog / blogClear と 同じ 文言)
//    OnCommandRequest(req)          … コマンド入力の 依頼。req.Submit(cmds) か req.Escape() を 呼ぶ
//                                     (だれも つないでいなければ 自動戦闘 = 全員こうげき)
//    OnHpChanged(index, hp, mp)     … 戦う4人の HP / MP が 変わった(index は 隊列の 0〜3)
//    OnStatusChanged(index, text)   … 状態異常・強化の 字(毒 Zz 痺 黙 攻↑ 防↓ …)
//    OnActiveMember(index)          … コマンド入力中 / 行動中の 人(-1 で なし)
//    OnEvent(ev)                    … すべての 出来事(細かい 演出を 自前で やるとき)
//    OnBattleEnd(result)            … 結果(勝ち/負け/逃げ)。この後 GameFlow.EndBattle を 呼ぶ
//  叡智の問い(battle.js 187-195 + kinri.js 82-91)は コマンドを 受けとった あと ここで 出す。
//  全滅(main.js 161 gameOver + kinri.js 93 / 序章は kinri_story.js 527)も ここで 済ませてから EndBattle(Lose)。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace DentalRegalia.Battle
{
    /// <summary>コマンド入力の依頼。UI は 1人ずつ 選ばせ、全員分を Submit する。</summary>
    public sealed class CommandRequest
    {
        public BattleSystem System { get; }
        /// <summary>コマンドを 選ばせる 人(battle.js 222:行動できて 作戦が めいれいさせろ)。この順に 選ばせる。
        /// 作戦画面で 変わるので 毎回 読みなおす。0人なら「戦う」で そのまま Submit(空) してよい(作戦の 人は 自動で 足す)</summary>
        public List<PartyMember> Members => System.ManualMembers();
        /// <summary>作戦で 動く 人(バッジ「ガンガン」等は Party.TacOf と BattleTactics.Get(k).S)</summary>
        public List<PartyMember> AutoMembers => System.AutoMembers();
        public bool Done { get; private set; }
        public bool IsEscape { get; private set; }
        public List<BattleCommand> Commands { get; private set; }
        public double? QuizMul { get; private set; }
        public CommandRequest(BattleSystem s) { System = s; }
        /// <summary>全員分の コマンド。quizMul を 渡すと 叡智の問いを 出さずに その倍率を 使う(ふつうは null)</summary>
        public void Submit(List<BattleCommand> cmds, double? quizMul = null) { if (Done) return; Commands = cmds ?? new List<BattleCommand>(); QuizMul = quizMul; Done = true; }
        public void Escape() { if (Done) return; IsEscape = true; Done = true; }
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]   // 読み込み済みの データの キャッシュ等。再生を またいで 残ってよい
    public class BattleView : MonoBehaviour
    {
        [Header("材質(WebGL の シェーダの 取りこぼしを 防ぐため アセットを 割り当てる)")]
        public Material spriteMaterial;     // URP/Lit 切り抜き・両面・発光
        public Material shadowMaterial;     // URP/Unlit 半透明
        public Material overlayMaterial;    // URP/Unlit 半透明
        public Material backdropMaterial;   // URP/Unlit
        public VolumeProfile volumeProfile; // HD2D_Profile

        [Header("進行")]
        [Tooltip("UI が つながっていない ときは 全員こうげきで 最後まで 進める")]
        public bool autoBattleWhenNoUI = true;
        [Tooltip("GameFlow から来たとき、終わったら World に戻る")]
        public bool returnToWorld = true;
        [Tooltip("テスト用:コマンド入力を 待たずに 全員こうげき(script eval から 切りかえる)")]
        public bool forceAuto = false;
        [Tooltip("テスト用:叡智の問いを 自動で 答える(-1 = しない / 0 = まちがえる / 1 = 正解)")]
        public int autoQuizAnswer = -1;

        [Header("単独で 動かす ときの 戦い(GameFlow の 依頼が 無いとき)")]
        public string testTroopId = "region0";
        public string[] testEnemies = new string[0];
        public string[] testParty = { "hero:5" };
        public string testDifficulty = "normal";
        [Tooltip("-1 なら 毎回 ちがう")]
        public int testSeed = -1;

        public event Action<BattleView> OnBattleStart;
        public event Action<string> OnLog;
        public event Action OnLogClear;
        public event Action<CommandRequest> OnCommandRequest;
        public event Action<int, int, int> OnHpChanged;
        public event Action<int, string> OnStatusChanged;
        public event Action<int> OnActiveMember;
        public event Action<BattleEvent> OnEvent;
        public event Action<BattleResult> OnBattleEnd;

        public BattleSystem System { get; private set; }
        public BattleParty Party { get; private set; }
        public BattleData Data { get; private set; }
        public BattleStage Stage { get; private set; }
        public TroopResult Troop { get; private set; }
        public bool IsRunning { get; private set; }
        /// <summary>流す BGM(TK battle() の o.bgm || 'boss' / 'battle')。依頼に bgm が あれば それ</summary>
        public string Bgm { get; private set; }
        /// <summary>いま コマンド入力を 待っているか(テストの 自動入力用)</summary>
        public CommandRequest PendingRequest { get; private set; }
        public BattleQuizView Quiz { get; private set; }
        /// <summary>全滅画面で キーを 待っているか</summary>
        public bool WaitingGameOver { get; private set; }
        public static BattleView Current { get; private set; }

        string diffKey = "normal";
        bool fromFlow, kid;
        EncounterRequest req;
        readonly List<string> logLines = new List<string>();
        /// <summary>この戦闘の ログ(テスト用。TK の blog に 出た 順)</summary>
        public IReadOnlyList<string> LogHistory => logLines;

        void Awake() { Current = this; }
        void OnDestroy() { if (Current == this) Current = null; }

        void Start()
        {
            Data = BattleData.LoadDefault();
            req = GameFlow.PendingEncounter;
            fromFlow = req != null;
            kid = GameFlow.State.HasFlag("kid");
            IBattleRandom rng;
            if (fromFlow)
            {
                Party = PartyStore.Current;
                Party.Kid = kid;
                diffKey = PartyStore.Difficulty;
                rng = new SystemBattleRandom();
            }
            else
            {
                Party = new BattleParty(Data) { HeroName = GameFlow.HeroName, Gold = 40, Kid = kid };
                foreach (var s in testParty) { var p = s.Split(':'); Party.AddMember(p[0], p.Length > 1 ? int.Parse(p[1]) : 1); }
                Party.Items["gum"] = 3;
                diffKey = testDifficulty;
                rng = testSeed >= 0 ? new SystemBattleRandom(testSeed) : new SystemBattleRandom();
                req = new EncounterRequest { troopId = testTroopId, enemies = testEnemies };
            }

            // 群れ
            bool dungeon = req.battleback != null && req.battleback.StartsWith("dungeon");
            bool fall = GameFlow.State.HasFlag("fall") && !GameFlow.State.HasFlag("clear");   // mvassets.js 113/156
            Troop = TroopFactory.Make(Data, Party, req.troopId, req.enemies, kid, dungeon, diffKey, rng, fall);
            Bgm = !string.IsNullOrEmpty(req.bgm) ? req.bgm : Troop.Bgm;
            if (Troop.Error != null) Debug.LogWarning("[Battle] " + Troop.Error);
            if (req.isBoss) Troop.Boss = true;
            PartyStore.LastTroopId = req.troopId ?? "";
            PartyStore.LastBossIndex = Troop.BossIndex;

            // 背景(依頼に 名前が あれば それ。ボス・裏・序章は 決まった 背景)
            var back = Troop.Back;
            var bb = TroopFactory.ParseBattleback(req.battleback, out bool numeric, out int bbRegion);
            if (!Troop.Boss && !Troop.Ura && !Troop.Kid)
            {
                if (bb != null) back = new BattlebackInfo { Name = TroopFactory.FallName(bb, fall) };
                else if (numeric) back = TroopFactory.BackFor(bbRegion, false, fall);
            }

            // 蝕の 膜(nakama.js 3391-3410 ensureHoly)
            var pre = new List<string>();   // 戦いの 前の 会話(TK は battle() の 前に say)
            bool locked = Troop.Troop.Any(e => BattleSystem.IsLock(Data, e.Def));
            if (locked)
            {
                var st0 = GameFlow.State;
                // nakama.js 3369 ensureHoly:まだ 生まれ変わって いなければ(古い セーブ)ここで 鍛える(会話は Story の enter_D8_2 が 受け持つ)
                if (fromFlow && !st0.HasFlag("gzm")) { DentalRegalia.Story.StoryState.HolyForge(); st0.SetFlag("gzm"); Party = PartyStore.Current; }
                var note = EnsureHoly(); if (note != null) pre.Add(note);
            }
            pre.AddRange(PreBattleTalk(locked));

            System = new BattleSystem(Data, Party, Troop.Troop, new BattleOptions { Region = Troop.Region, Boss = Troop.Boss, Dungeon = dungeon, Diff = diffKey, NoEscape = !req.canEscape }, rng);

            // 見た目
            Stage = new GameObject("BattleStage").AddComponent<BattleStage>();
            Stage.transform.SetParent(transform, false);
            Stage.Init(spriteMaterial, shadowMaterial, overlayMaterial, backdropMaterial, volumeProfile);
            var bbTex = LoadTex("battlebacks/" + back.Name) ?? LoadTex("battlebacks/" + (dungeon ? "dungeon_" : "field_") + Mathf.Clamp(Troop.Region, 0, 9));
            Stage.BuildBackground(bbTex, back.Pale, back.Dark);
            backName = back.Name;
            Stage.BuildEnemies(Troop.Troop, e => EnemyArt.Load(e.Def));
            Stage.BuildParty(Party.BattleM(), m => LoadTex("chars/party_" + m.Id) ?? LoadTex("chars/" + m.Id));

            Quiz = BattleQuizView.Create(transform);
            StartCoroutine(Run(pre));
        }

        /// <summary>Resources/TK/ を先に、無ければ Resources/BattleTest/</summary>
        static Texture2D LoadTex(string rel) => TkTexture.Load("TK/" + rel) ?? TkTexture.Load("BattleTest/" + rel);

        /// <summary>
        /// nakama.js 3352-3385 ensureHoly:聖剣グランザイムを 主人公に、聖杖パーフォリンを ソルト(か リン)に 持たせ、戦う4人へ。
        /// (研究帳の 場面〈awaken〉は Story 側。ここでは 武器が そろって いなければ 足す)
        /// </summary>
        string EnsureHoly()
        {
            const string GZ = BattleSystem.GZ, PF = BattleSystem.PF;
            if (!Data.Equips.ContainsKey(GZ) || !Data.Equips.ContainsKey(PF)) return null;
            var notes = new List<string>();
            PartyMember Holder(string id) => Party.Members.Concat(Party.Benched.Values).FirstOrDefault(m => m.Eq.TryGetValue("w", out var w) && w == id);
            bool InBattle(PartyMember m) => Party.BattleM().Contains(m);
            void Bring(string id)
            {
                int i = Party.Members.FindIndex(m => m.Id == id); if (i < 4) return;
                int j = 3; while (j > 0 && (Party.Members[j].Id == "hero" || (Party.Members[j].Eq.TryGetValue("w", out var w) && w == GZ))) j--;
                (Party.Members[i], Party.Members[j]) = (Party.Members[j], Party.Members[i]);
            }
            var g = Holder(GZ);
            if (g == null || !InBattle(g) || g.Hp <= 0)
            {
                var hero = Party.Member("hero");
                if (hero != null && Party.Has("hero"))
                {
                    if (g != null && g != hero) Party.SetEquip(g, "w", null);
                    if (Party.EquipCount(GZ) == 0 && !(hero.Eq.TryGetValue("w", out var hw) && hw == GZ)) Party.AddEquip(GZ, 1);
                    Bring("hero");
                    if (!(hero.Eq.TryGetValue("w", out var hw2) && hw2 == GZ)) Party.SetEquip(hero, "w", GZ);
                    if (hero.Hp <= 0) hero.Hp = 1;
                    notes.Add($"聖剣グランザイムを {Party.Name(hero)}に");
                }
            }
            var p = Holder(PF);
            if (p == null || !InBattle(p) || p.Hp <= 0)
            {
                var cand = new[] { "salt", "rin" }.Where(Party.Has).Select(Party.Member).ToList();
                var w = cand.FirstOrDefault(m => InBattle(m) && m.Hp > 0) ?? cand.FirstOrDefault();
                if (w != null)
                {
                    if (p != null && p != w) Party.SetEquip(p, "w", null);
                    if (Party.EquipCount(PF) == 0 && !(w.Eq.TryGetValue("w", out var ww) && ww == PF)) Party.AddEquip(PF, 1);
                    Bring(w.Id);
                    if (!(w.Eq.TryGetValue("w", out var ww2) && ww2 == PF)) Party.SetEquip(w, "w", PF);
                    if (w.Hp <= 0) w.Hp = 1;
                    notes.Add($"聖杖パーフォリンを {Party.Name(w)}に");
                }
            }
            if (notes.Count == 0) return null;
            if (fromFlow) PartyStore.Commit();
            return "聖剣と 聖杖が 呼びあい、戦う 者の 手へと 還った……!\n(" + string.Join("、", notes) + " 装備させました)";
        }

        static float MsgSpeed => new[] { 0.8f, 1f, 1.25f, 1.6f }[Mathf.Clamp(GameOptions.Data.msgSpd, 0, 3)];   // battle.js 113
        float Sec(int ms) => ms / 1000f / MsgSpeed;

        /// <summary>nakama.js 3396-3408:蝕神(BOSSES[9])の 前の 会話・魔王カリオストロ(BOSSES[8])の 前の 会話(1回だけ)</summary>
        List<string> PreBattleTalk(bool locked)
        {
            var r = new List<string>();
            if (!fromFlow) return r;
            var st = GameFlow.State;
            bool Is(int i) => Data.Bosses.Count > i && Troop.Troop.Any(e => e.Def == Data.Bosses[i]);
            if (locked && !st.HasFlag("gzmTalk9") && Is(9))
            {
                st.SetFlag("gzmTalk9");
                string n = PfNameForTalk();
                r.Add(string.Join("\f", new[] { "聖剣グランザイムと 聖杖パーフォリンが、\n呼びあうように 光った。", "蝕神の 体を、黒く ぬめる 膜が 覆っている。",
                    n != null ? $"{n}「あれが 蝕の 膜……! 外から 叩いても、膿で ふさがれて しまう!」\f{n}「わたしが パーフォリンで 穴を あけます。\n{{H}}、グランザイムで 内側から!」" : null }.Where(x => x != null)));
            }
            if (Is(8) && st.HasFlag("gzm") && !st.HasFlag("gzmTalk8"))
            {
                st.SetFlag("gzmTalk8");
                r.Add("カリオス「……その 剣と 杖。\nぼくの 書斎に 入ったね。」\fカリオス「パーフォリンと グランザイム。\n……姉さんと ふたりで 名前だけ つけた、出来そこないの 夢だ。」\fカリオス「間に 合わなかった 答えに、今さら 何の 意味が ある。」");
            }
            return r;
        }
        /// <summary>nakama.js 3325 pfName</summary>
        string PfNameForTalk()
        {
            var m = Party.Members.Concat(Party.Benched.Values).FirstOrDefault(x => x.Eq.TryGetValue("w", out var w) && w == BattleSystem.PF);
            if (m != null && Party.Has(m.Id)) return Party.Name(m);
            return Party.Has("salt") ? Party.Name(Party.Member("salt")) : null;
        }

        /// <summary>戦いの 前の 会話を 出して 待つ(UI の DialogueService。無ければ ログに)</summary>
        IEnumerator Talk(List<string> pages)
        {
            if (pages == null || pages.Count == 0) yield break;
            if (UIRoot.Instance == null) { foreach (var t in pages) EmitLog(t.Replace("\\f", "\n").Replace("\f", "\n")); yield return new WaitForSeconds(Sec(1400)); OnLogClear?.Invoke(); yield break; }
            bool done = false;
            // 会話の 間は 戦闘の 窓(コマンド・HP・文章)を 隠す(会話窓の うしろに 透けて 重ならない よう)
            var hud = BattleHud.Current; if (hud != null) hud.SetVisible(false);
            DialogueService.Show(pages.ToArray(), () => done = true);
            float t0 = 0;
            while (!done && t0 < 900f) { if (forceAuto) { DialogueService.CloseImmediate(); break; } t0 += Time.unscaledDeltaTime; yield return null; }
            if (hud != null) hud.SetVisible(true);
        }

        /// <summary>battlebacks/index.json で nbbKey の ない 迷宮の 背景(TK が 簡易な 図形で 描く もの)</summary>
        string backName;
        public static bool UsesDungeonSet(string backName) => backName == "dungeon_0" || backName == "dungeon_2" || backName == "dungeon_3" || backName == "dungeon_4" || backName == "dungeon_5" || backName == "dungeon_6" || backName == "dungeon_7";

        IEnumerator Run(List<string> pre)
        {
            IsRunning = true;
            OnBattleStart?.Invoke(this);
            PushAllHp();
            // 専用の 背景絵が ない 迷宮(dungeon_0,2..7)は、その 迷宮の マップの 絵で 立体の 舞台を 組む
            if (UsesDungeonSet(backName))
                yield return Stage.BuildDungeonSet(Troop.Region, fromFlow ? GameFlow.State.mapId : null);
            // 遭遇の 演出(battle.js 170:白く 3回 点滅)
            for (int i = 0; i < 3; i++) { Stage.Flash(new Color(1, 1, 1, 0.85f), 0.12f); yield return new WaitForSeconds(0.14f); }
            yield return new WaitForSeconds(0.25f);
            yield return Talk(pre);
            yield return Play(System.Start().Events);
            while (System.Result == BattleResult.None)
            {
                BattleStep step;
                if (!forceAuto && (OnCommandRequest != null || !autoBattleWhenNoUI))
                {
                    var r = new CommandRequest(System);
                    PendingRequest = r;
                    OnCommandRequest?.Invoke(r);
                    while (!r.Done && !forceAuto) yield return null;
                    PendingRequest = null;
                    if (!r.Done) { r.Submit(System.AutoCommands()); }
                    if (r.IsEscape) step = System.TryEscape();
                    else
                    {
                        double? mul = r.QuizMul;
                        var cmds = System.WithAutos(r.Commands);   // battle.js 257-258 作戦の 人を 足してから 問いの 要否を 見る
                        if (mul == null && System.NeedsQuiz(cmds, QuizBank.Mode))
                        {
                            bool? res = null;
                            yield return AskQuiz(v => res = v);
                            mul = System.QuizMul(res == true);
                            PushAllHp();
                        }
                        step = System.RunTurn(cmds, mul);
                    }
                }
                else
                {
                    yield return new WaitForSeconds(0.25f);
                    var cmds = System.WithAutos(System.AutoCommands());
                    double? mul = null;
                    if (autoQuizAnswer >= 0 && System.NeedsQuiz(cmds, QuizBank.Mode)) { bool? res = null; yield return AskQuiz(v => res = v); mul = System.QuizMul(res == true); }
                    step = System.RunTurn(cmds, mul);
                }
                yield return Play(step.Events);
            }
            OnActiveMember?.Invoke(-1);
            yield return new WaitForSeconds(0.3f);   // battle.js 474 wait(300)
            IsRunning = false;
            var result = System.Result;
            PartyStore.LastDefeated = System.En.Where(e => !e.Alive || e.Hp <= 0).Select(e => e.Def?.Name ?? e.Name).ToList();
            PartyStore.LastKillFams = System.En.Where(e => (!e.Alive || e.Hp <= 0) && e.Def?.Fam != null).GroupBy(e => e.Def.Fam).ToDictionary(g => g.Key, g => g.Count());
            OnBattleEnd?.Invoke(result);
            if (result == BattleResult.Lose) { yield return GameOver(); yield break; }
            if (fromFlow) PartyStore.Commit();
            if (fromFlow && returnToWorld)
                GameFlow.EndBattle(result == BattleResult.Win ? BattleOutcome.Win : BattleOutcome.Escape);
            else Debug.Log($"[Battle] 結果: {result}  経験値 {System.WonExp} / {System.WonGold}G  ターン {System.Turn}");
        }

        // ------------------------------------------------------------------
        //  叡智の問い(battle.js 189-195 / kinri.js 58-60 qLead・qEff)
        // ------------------------------------------------------------------
        static string FmtMul(double v) { var s = (Math.Floor(v * 10 + 0.5) / 10).ToString("0.0", global::System.Globalization.CultureInfo.InvariantCulture); return (s.EndsWith(".0") ? s.Substring(0, s.Length - 2) : s) + "倍"; }

        IEnumerator AskQuiz(Action<bool> done)
        {
            var q = QuizBank.PickQuestion(kid);
            if (q == null) { done(false); yield break; }
            var d = System.Diff;
            string lead = $"正解すると このターンの 味方の行動が <b>{FmtMul(d.QOk)}</b> に!" + (d.QNg != 0.7 ? $"<size=80%>(不正解だと {FmtMul(d.QNg)})</size>" : "");
            string title = (kid ? "こどもの問い" : "叡智の問い") + (System.Boss ? "(ボス戦)" : "");
            bool fin = false, ok = false;
            Quiz.Show(q, title, $"ターン {System.Turn + 1}", lead, QuizBank.Timer,
                v => v ? $"言霊の力が みなぎる! 威力 {FmtMul(d.QOk)}!" : $"集中が乱れた… 威力 {FmtMul(d.QNg)}",
                v => { ok = v; fin = true; });
            if (autoQuizAnswer >= 0) { yield return new WaitForSeconds(0.3f); AutoAnswer(q, autoQuizAnswer == 1); }
            while (!fin) yield return null;
            done(ok);
        }

        /// <summary>テスト用:今 出ている 問いに 答えて 閉じる</summary>
        public void AutoAnswer(QuizQuestion q, bool right)
        {
            var f = typeof(BattleQuizView);
            var picked = (HashSet<int>)f.GetField("picked", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance).GetValue(Quiz);
            picked.Clear();
            if (right) foreach (var a in q.a) picked.Add(a);
            else picked.Add(Enumerable.Range(0, q.c.Length).First(i => !q.a.Contains(i)));
            f.GetMethod("Judge", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance).Invoke(Quiz, new object[] { false });
            f.GetMethod("Finish", global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance).Invoke(Quiz, null);
        }

        // ------------------------------------------------------------------
        //  全滅(main.js 161-168 gameOver + kinri.js 93-96 / 序章 kinri_story.js 527-534)
        // ------------------------------------------------------------------
        IEnumerator GameOver()
        {
            if (!fromFlow) { Debug.Log("[Battle] 全滅"); yield break; }
            var st = GameFlow.State;
            if (kid)
            {
                // 子どもの 間は、倒れても その 階の 入口で 起きあがる(所持金は そのまま)
                Party.HealAll(); PartyStore.Commit();
                // kinri_story.js 531:CUR.kin ? CUR.id : 'K1'(いまの 森の 階。ヤミガラス戦 kid:crow も その 階)
                bool IsK(string x) => x != null && global::System.Text.RegularExpressions.Regex.IsMatch(x, @"^K\d+$");
                string tk = req.troopId != null && req.troopId.StartsWith("kid:") ? req.troopId.Substring(4) : null;
                string floor = IsK(st.mapId) ? st.mapId : IsK(tk) ? tk : "K1";
                st.mapId = floor; st.x = -1; st.y = -1; st.dir = 3;
                PartyStore.PendingWakeMessage = "……気がつくと、森の 道ばたに 倒れていた。\fガンツ「いってえ……。\n……くそっ、もういっぺんだ! お守りを 取り返すまで、帰れねえ!」";
                GameFlow.EndBattle(BattleOutcome.Lose);
                yield break;
            }
            // GAME OVER の 画面 → キー
            WaitingGameOver = true;
            var go = GameOverScreen.Create(transform);
            yield return go.FadeIn(0.6f);
            float t = 0;
            while (!(WorldInput.ConfirmDown || WorldInput.CancelDown || go.Tapped) && t < 600f) { t += Time.unscaledDeltaTime; yield return null; }
            WorldInput.Consume();
            WaitingGameOver = false;
            // お金・全快・宿屋
            double lose = System.Diff.Lose;
            Party.Gold = (long)Math.Floor(Party.Gold * (1 - lose));
            Party.HealAll();
            PartyStore.Commit();
            int r = Party.LastTown;
            st.mapId = "T" + r; st.x = -1; st.y = -1; st.dir = 0;
            string loseMsg = lose <= 0 ? "(イージー:所持金は そのまま)" : lose >= 0.5 ? "(所持金が 半分に なった)" : $"(所持金が {Math.Floor(lose * 100 + 0.5)}% 減った)";
            PartyStore.PendingWakeMessage = $"……{Party.HeroName}たちは 宿屋で 目を覚ました。\n{loseMsg}";
            GameFlow.EndBattle(BattleOutcome.Lose);
        }

        void EmitLog(string t) { logLines.Add(t); OnLog?.Invoke(t); }

        int IndexOf(PartyMember m) => Party.BattleM().IndexOf(m);
        void PushAllHp()
        {
            var b = Party.BattleM();
            for (int i = 0; i < b.Count; i++) { OnHpChanged?.Invoke(i, b[i].Hp, b[i].Mp); OnStatusChanged?.Invoke(i, BattleSystem.StatusText(b[i])); }
        }

        IEnumerator Play(List<BattleEvent> evs)
        {
            foreach (var ev in evs)
            {
                OnEvent?.Invoke(ev);
                int mi = ev.Member != null ? IndexOf(ev.Member) : -1;
                switch (ev.Kind)
                {
                    case BattleEventKind.Log:
                        EmitLog(BattleData.Rename(ev.Text));
                        yield return new WaitForSeconds(Sec(ev.Ms));
                        break;
                    case BattleEventKind.ClearLog: OnLogClear?.Invoke(); break;
                    case BattleEventKind.EnemyAct: OnActiveMember?.Invoke(-1); Stage.BlinkEnemy(ev.Enemy); yield return new WaitForSeconds(0.16f); break;
                    case BattleEventKind.EnemyHit: Stage.HitEnemy(ev.Enemy, ev.Amount, ev.Crit); break;
                    case BattleEventKind.EnemyKilled: Stage.KillEnemy(ev.Enemy, ev.Enemy.Boss); break;
                    case BattleEventKind.EnemyFled: Stage.RemoveEnemy(ev.Enemy); break;
                    case BattleEventKind.EnemyHealed: Stage.HealEnemy(ev.Enemy, ev.Amount); break;
                    case BattleEventKind.EnemyStatus: Stage.SetEnemyStatus(ev.Enemy); break;
                    case BattleEventKind.ActorAct:
                        OnActiveMember?.Invoke(mi);
                        Stage.ActorAct(mi, ev.Text == "attack");
                        yield return new WaitForSeconds(ev.Text == "defend" ? 0 : 0.22f);   // battle.js 339
                        break;
                    case BattleEventKind.ActorHit:
                        Stage.HitActor(mi, ev.Amount, ev.Elem); OnHpChanged?.Invoke(mi, ev.HpAfter, ev.MpAfter); break;
                    case BattleEventKind.ActorHealed:
                        Stage.HealActor(mi, ev.Amount, ev.Mp, ev.Text); OnHpChanged?.Invoke(mi, ev.HpAfter, ev.MpAfter); break;
                    case BattleEventKind.ActorDown: Stage.SetActorDown(mi, true); OnHpChanged?.Invoke(mi, ev.HpAfter, ev.MpAfter); break;
                    case BattleEventKind.ActorRevived: Stage.SetActorDown(mi, false); Stage.HealActor(mi, 0, false, "復活"); OnHpChanged?.Invoke(mi, ev.HpAfter, ev.MpAfter); break;
                    case BattleEventKind.ActorStatus: if (!string.IsNullOrEmpty(ev.Text)) Stage.HealActor(mi, 0, false, ev.Text); break;
                    case BattleEventKind.LevelUp: Stage.HealActor(mi, 0, false, "LEVEL UP"); OnHpChanged?.Invoke(mi, ev.HpAfter, ev.MpAfter); break;
                    case BattleEventKind.Effect:
                        Stage.Effect(ev.Text, ev.Enemy, ev.Elem);
                        if (ev.Text == "slash") yield return new WaitForSeconds(0.16f);   // battle.js 345 wait(160)
                        break;
                    case BattleEventKind.Shake: Stage.Shake(ev.Ms / 1000f); break;
                    case BattleEventKind.Flash: Stage.Flash(CssColor(ev.Color), ev.Ms / 1000f); break;
                    case BattleEventKind.Refresh:
                        if (ev.PartyHp != null)
                            for (int i = 0; i < ev.PartyHp.Length; i++) { OnHpChanged?.Invoke(i, ev.PartyHp[i], ev.PartyMp[i]); OnStatusChanged?.Invoke(i, ev.PartyStatus[i]); Stage.SetActorDown(i, ev.PartyHp[i] <= 0); }
                        break;
                }
            }
        }

        /// <summary>"rgba(r,g,b,a)" を 色に</summary>
        static Color CssColor(string s)
        {
            if (string.IsNullOrEmpty(s)) return new Color(1, 1, 1, 0.5f);
            int a = s.IndexOf('('), b = s.IndexOf(')');
            if (a < 0 || b < a) return new Color(1, 1, 1, 0.5f);
            var p = s.Substring(a + 1, b - a - 1).Split(',').Select(x => float.Parse(x.Trim(), global::System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            return new Color(p[0] / 255f, p[1] / 255f, p[2] / 255f, p.Length > 3 ? p[3] : 1);
        }
    }
}
