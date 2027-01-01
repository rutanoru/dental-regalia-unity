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
//  1ターンの 流れ(battle.js inputPhase):OnCommandRequest を 受けた 側(BattleHudBinder)が、手引き・おまかせ・3択・問い(AskTurn)・命令を
//  順に 出して Submit / Escape を 呼ぶ。入れ替えは PlaySwap。
//  負けたら その場で「もう一度 挑む」を 聞く(nakama.js BATTLE2 / ui3)。パーティの 箱は そのまま、中身だけ 戦う 前へ 戻す。
//  回想の 戦い(s2:shadow / s2:duel)だけは 何も 聞かず EndBattle(Lose)。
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
        public CommandRequest(BattleSystem s) { System = s; }
        /// <summary>全員分の コマンド(作戦の 人は 足さなくて よい)</summary>
        public void Submit(List<BattleCommand> cmds) { if (Done) return; Commands = cmds ?? new List<BattleCommand>(); Done = true; }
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
        public event Action<int, int, int> OnMaxChanged;   // 最大HP / 最大MP(レベルアップ・入れ替え)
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
        /// <summary>負けた あとの「もう一度」を 聞いているか</summary>
        public bool WaitingGameOver { get; private set; }
        /// <summary>テスト用:負けた ときの 答え(-1 = 人が 選ぶ)</summary>
        public int autoRetryAnswer { get; set; } = -1;
        /// <summary>画面に 出ている 4人(計算は 先に 進んでいるので、入れ替えは 出来事を 見せた ところで かわる)</summary>
        public List<PartyMember> Shown { get; private set; } = new List<PartyMember>();
        public bool HpHidden { get; private set; }
        public event Action<List<PartyMember>> OnPartyChanged;
        public event Action<bool> OnHpHidden;
        /// <summary>レベルアップの 札を 見せる(BattleHudBinder)。無ければ 頭上の 字だけ</summary>
        public Func<BattleEvent, IEnumerator> ShowLevelCard;
        /// <summary>逃げられない 訳(決闘)。null なら ふつう</summary>
        public string NoEscapeText => Troop != null && Troop.Duel ? "扉の 前を、離れる わけには いかない" : null;

        // ---- 速さ(TK OPT.bspd と 早送り) ----
        /// <summary>戦闘の速さ 1 / 2 / 4(設定と 画面の「速さ ▶」)</summary>
        public static int Speed { get => Mathf.Clamp(GameOptions.Data.bspd, 1, 4); set { GameOptions.Data.bspd = value; GameOptions.Save(); } }
        /// <summary>決定か 画面を 0.38 秒より 長く 押している 間は 3倍(core.js ffOn)</summary>
        public static bool FastForward => s_hold > 0.38f;
        public static float Rate => Speed * (FastForward ? 3 : 1);
        static float s_hold;
        void Update()
        {
            var p = UnityEngine.InputSystem.Pointer.current;
            bool on = WorldInput.ConfirmHeld || (p != null && p.press.isPressed);
            s_hold = on ? s_hold + Time.unscaledDeltaTime : 0;
        }
        IEnumerator Wait(float sec) { for (float t = 0; t < sec; t += Time.deltaTime * Rate) yield return null; }
        public static BattleView Current { get; private set; }

        string diffKey = "normal";
        bool fromFlow, kid;
        EncounterRequest req;
        readonly List<string> logLines = new List<string>();
        /// <summary>この戦闘の ログ(テスト用。TK の blog に 出た 順)</summary>
        public IReadOnlyList<string> LogHistory => logLines;

        void Awake() { Current = this; }
        void OnDestroy() { if (Current == this) Current = null; s_hold = 0; }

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
            if (req.isBoss && !Troop.Recall) Troop.Boss = true;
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

            // カリエス〈冠〉の 前:子守歌が 傷を 癒やす(nakama.js BATTLE2。1度だけ)
            if (req.troopId == "ura:c2") { Party.HealAll(); healSe = true; pre.Add("どこかで、細い 子守歌が 聞こえた。\n……一行の 傷が、癒えていく。"); }

            // 戦う 直前の 写し(「もう一度」で 戻す)
            snap = PartySave.ToJson(Party, diffKey); snapGold = Party.Gold;
            foreach (var m in Party.Members.Concat(Party.Benched.Values)) snapSt[m.Id] = (m.Hp, m.Mp, m.St.Active.ToDictionary(k => k, k => m.St.Get(k)));
            proto = Troop.Troop.Select(e => e.Fresh()).ToList();

            opt = new BattleOptions { Region = Troop.Region, Boss = Troop.Boss, Dungeon = dungeon, Diff = diffKey, NoEscape = !req.canEscape, NoQuiz = Troop.Recall, Duel = Troop.Duel };
            // 背景:王墓・象牙の迷宮・魔王城は 最後の 階だけ 別の 絵(TK mvBattleBack の vkey / nbbKey)
            string lastName = fromFlow && ((back.Name == "dungeon_2" && GameFlow.State.mapId == "D2_2") || (back.Name == "dungeon_6" && GameFlow.State.mapId == "D6_4") || (back.Name == "dungeon_8" && GameFlow.State.mapId == "D8_5")) ? back.Name + "_last" : null;
            backInfo = back; backTex = (lastName != null ? LoadTex("battlebacks/" + lastName) : null) ?? LoadTex("battlebacks/" + back.Name) ?? LoadTex("battlebacks/" + (dungeon ? "dungeon_" : "field_") + Mathf.Clamp(Troop.Region, 0, 9));
            this.rng = rng;
            Setup();
            Quiz = BattleQuizView.Create(transform);
            StartCoroutine(Main(pre));
        }
        string snap; long snapGold; List<Enemy> proto; BattleOptions opt; BattlebackInfo backInfo; Texture2D backTex; IBattleRandom rng; bool healSe;
        readonly Dictionary<string, (int hp, int mp, Dictionary<string, int> st)> snapSt = new Dictionary<string, (int, int, Dictionary<string, int>)>();

        /// <summary>計算と 舞台を 作る(もう一度の ときも ここから)</summary>
        void Setup()
        {
            System = new BattleSystem(Data, Party, Troop.Troop, opt, rng);
            Shown = Party.BattleM().ToList(); HpHidden = false;
            if (Stage != null) DestroyImmediate(Stage.gameObject);
            Stage = new GameObject("BattleStage").AddComponent<BattleStage>();
            Stage.transform.SetParent(transform, false);
            Stage.Init(spriteMaterial, shadowMaterial, overlayMaterial, backdropMaterial, volumeProfile);
            Stage.BuildBackground(backTex, backInfo.Pale, backInfo.Dark);
            Stage.BuildEnemies(Troop.Troop, e => EnemyArt.Load(e.Def));
            bool dun = req.battleback != null && req.battleback.StartsWith("dungeon"), fl = GameFlow.State.HasFlag("fall") && !GameFlow.State.HasFlag("clear");
            Stage.SetAir(SvMotion.AirKey(backInfo.Dark, Troop.Ura, Troop.Kid, dun, fl, Troop.Region));
            Stage.BuildParty(Shown, SheetOf, m => kid && (m.Id == "hero" || m.Id == "ganz") ? "kid_" + m.Id : m.Id);
            SyncMarks();
        }
        /// <summary>歩行シート。幼いころ(旗 kid)は 主人公と ガンツを 子どもの 絵で(TK kinri_story.js:44 / drawSV)</summary>
        Texture2D SheetOf(PartyMember m) => (kid && (m.Id == "hero" || m.Id == "ganz") ? LoadTex("chars/kid_" + m.Id) : null) ?? LoadTex("chars/party_" + m.Id) ?? LoadTex("chars/" + m.Id);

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


        IEnumerator Main(List<string> pre)
        {
            while (true)
            {
                yield return Run(pre); pre = null;
                var result = System.Result;
                if (result != BattleResult.Lose || Troop.Recall) { Leave(result); yield break; }
                if (!fromFlow) { Debug.Log("[Battle] 全滅"); yield break; }
                var again = new Box<bool>();
                yield return AfterLose(again);
                if (!again.v) yield break;
                Troop.Troop = proto.Select(e => e.Fresh()).ToList();
                OnLogClear?.Invoke(); Setup();
            }
        }

        void Leave(BattleResult result)
        {
            if (fromFlow && result != BattleResult.Lose) PartyStore.Commit();
            if (fromFlow && returnToWorld) GameFlow.EndBattle(result == BattleResult.Win ? BattleOutcome.Win : result == BattleResult.Lose ? BattleOutcome.Lose : BattleOutcome.Escape);
            else Debug.Log($"[Battle] 結果: {result}  経験値 {System.WonExp} / {System.WonGold}G  ターン {System.Turn}");
        }

        IEnumerator Run(List<string> pre)
        {
            IsRunning = true;
            OnBattleStart?.Invoke(this);
            PushAllHp();
            // 遭遇の 演出(battle.js 170:白く 3回 点滅)
            for (int i = 0; i < 3; i++) { Stage.Flash(new Color(1, 1, 1, 0.85f), 0.12f); yield return Wait(0.14f); }
            yield return Wait(0.25f);
            if (pre != null && healSe) Sfx.Play("heal");
            yield return Talk(pre);
            yield return Play(System.Start().Events);
            while (System.Result == BattleResult.None)
            {
                BattleStep step; SyncMarks();
                if (!forceAuto && (OnCommandRequest != null || !autoBattleWhenNoUI))
                {
                    var r = new CommandRequest(System);
                    PendingRequest = r;
                    OnCommandRequest?.Invoke(r);
                    while (!r.Done && !forceAuto) yield return null;
                    PendingRequest = null; OnRequestClosed?.Invoke();
                    if (!r.Done) { System.KtHold = System.KtAutoHold(); r.Submit(System.AutoCommands()); }
                    if (r.IsEscape) step = System.TryEscape();
                    else { yield return AskTurn(); step = System.RunTurn(r.Commands); }
                }
                else
                {
                    yield return Wait(0.25f);
                    if (autoQuizAnswer >= 0) yield return AskTurn();
                    System.KtHold = System.KtAutoHold();
                    step = System.RunTurn(System.AutoCommands());
                }
                yield return Play(step.Events);
            }
            OnActiveMember?.Invoke(-1);
            yield return Wait(0.3f);   // battle.js 474 wait(300)
            IsRunning = false;
            PartyStore.LastDefeated = System.En.Where(e => !e.Alive || e.Hp <= 0).Select(e => e.Def?.Name ?? e.Name).ToList();
            PartyStore.LastKillFams = System.En.Where(e => (!e.Alive || e.Hp <= 0) && e.Def?.Fam != null).GroupBy(e => e.Def.Fam).ToDictionary(g => g.Key, g => g.Count());
            OnBattleEnd?.Invoke(System.Result);
        }
        /// <summary>入力の 依頼が 片づいた(窓を 閉じる 合図)</summary>
        public event Action OnRequestClosed;

        // ------------------------------------------------------------------
        //  叡智の問いと 言霊(battle.js askTurn)
        // ------------------------------------------------------------------
        static string FmtMul(double v) { var s = (Math.Floor(v * 10 + 0.5) / 10).ToString("0.0", global::System.Globalization.CultureInfo.InvariantCulture); return (s.EndsWith(".0") ? s.Substring(0, s.Length - 2) : s) + "倍"; }
        /// <summary>手引きを 出す(BattleHudBinder)。引数は BattleTips の 鍵</summary>
        public Func<string, IEnumerator> ShowTip;

        /// <summary>ターンの はじめ(戦うと 決めた あと、手を 選ぶ 前)に 問う。1ターンに 1度だけ</summary>
        public IEnumerator AskTurn()
        {
            var bs = System;
            if (!bs.AskNeeded(QuizBank.Mode)) { PushAllHp(); yield break; }
            if (ShowTip != null && !forceAuto && Party.Tips.Contains(kid ? "k_kt" : "kt")) yield return ShowTip("bet");   // 言霊の 話が 先、賭けるは その あと
            var q = QuizBank.PickQuestion(kid);
            if (q == null) yield break;
            const int MAX = BattleSystem.KT_MAX; int b = bs.Kt; double bad = bs.MissMul;
            int Next(bool ok, bool bet) => ok ? Math.Min(MAX, b + (bet ? 2 : 1)) : bet ? Math.Max(0, b - 1) : b;
            string lead = (b >= MAX ? "言霊は 満ちている。いまが 放ちどき!" : "正解で 言霊が ひとつ 灯る") + (bad < 1 ? $"<size=80%>(外すと このターン {FmtMul(bad)})</size>" : "");
            var bo = !bs.CanBet ? null : new QuizBet { Lead = "賭けた! 正解で 言霊が ふたつ 灯る", Desc = "当たれば 言霊 ふたつ／外せば " + (b > 0 ? "ひとつ 消える" : "このターン " + FmtMul(Math.Min(0.7, bad))) };
            bool fin = false, rok = false, rbet = false;
            Quiz.Show(q, (kid ? "こどもの問い" : "叡智の問い") + (bs.Boss ? "(ボス戦)" : ""), $"言霊 {BattleSystem.KtDots(b)}　ターン {bs.Turn}", lead, QuizBank.Timer,
                (ok, bet) =>
                {
                    int n = Next(ok, bet);
                    return ok ? $"言霊が 灯った! {BattleSystem.KtDots(n)}　放てば {FmtMul(bs.KtMul(n))}" : bet ? (b > 0 ? $"言霊が ひとつ 消えた…… {BattleSystem.KtDots(n)}" : "心が 乱れた……") : bad < 1 ? "心が 乱れた……" : $"言霊は 灯らなかった…… {BattleSystem.KtDots(n)}";
                },
                (ok, bet) => { rok = ok; rbet = bet; fin = true; }, bo, (ok, bet) => $"言霊 {BattleSystem.KtDots(Next(ok, bet))}　ターン {bs.Turn}");
            if (autoQuizAnswer >= 0) { yield return new WaitForSeconds(0.3f); Quiz.AutoAnswer(autoQuizAnswer == 1); }
            while (!fin) yield return null;
            bs.KtAnswer(rok, rbet); PushAllHp();
        }
        /// <summary>テスト用:今 出ている 問いに 答えて 閉じる</summary>
        public void AutoAnswer(QuizQuestion q, bool right) => Quiz.AutoAnswer(right);

        /// <summary>入れ替え(1ターン 1人)。登場の 一芸まで 見せる</summary>
        public IEnumerator PlaySwap(PartyMember o, PartyMember n) { yield return Play(System.Swap(o, n).Events); SyncMarks(); }

        // ------------------------------------------------------------------
        //  負けた あと(nakama.js BATTLE2・ui3 の「もう一度」、bossRetreat、uraBack / 序章 kinri_story.js 527-534)
        // ------------------------------------------------------------------
        /// <summary>負けた あとの 一言(計算は Core/DefeatHint)。迷宮の ボスと 闇の 仲間の 戦いだけ。幼いころと 裏では 出さない</summary>
        string LoseHint(bool boss, bool ura)
        {
            if (!boss || ura || kid || Troop.Ura || Troop.Kid || Troop.Recall || Troop.Troop.Count == 0) return null;
            try
            {
                // 行った 町の うち、いちばん 強く なれる 店の 町を 言う(同じなら 最後に 寄った 町)
                int t = Party.LastTown; var shop = new List<KeyValuePair<string, long>>(); double gain = 0;
                foreach (int r in new[] { t }.Concat(Enumerable.Range(0, 8).Reverse().Where(r => r != t && GameFlow.State.HasFlag("town:" + r))))
                {
                    var l = new List<KeyValuePair<string, long>>();
                    foreach (var k in new[] { "weapon:", "armor:" })
                    {
                        var sd = UIData.Shop(k + r); if (sd == null) continue;
                        foreach (var id in sd.ids) if (PartyStore.Data.Equips.TryGetValue(id, out var e)) l.Add(new KeyValuePair<string, long>(id, sd.price.TryGetValue(id, out var pr) ? pr : (long)e.Price));
                    }
                    double g = DefeatHint.Gain(PartyStore.Data, Party, l, GameMenu.EqScoreOf); if (g > gain + 1e-9) { gain = g; t = r; shop = l; }
                }
                int top = Troop.BossIndex;   // 闇の 仲間の 戦いなどは -1(TK GD.BOSSES.indexOf(def))
                var L = DefeatHint.Lines(PartyStore.Data, Party, UIData.TownName(t), shop, GameMenu.EqScoreOf, top, Troop.Troop[0].Def.Ml, GameFlow.State.HasFlag);
                return L.Count == 0 ? null : string.Join("\n", L);
            }
            catch (Exception e) { Debug.LogWarning("[Battle] LoseHint: " + e); return null; }   // 一言の 失敗で 先へ 進めなく しない
        }

        IEnumerator AfterLose(Box<bool> again)
        {
            var st = GameFlow.State; bool boss = Troop.Boss, ura = st.mapId != null && st.mapId.StartsWith("U"), rest = st.HasFlag("ura_rest");
            string inn = kid ? "森の 道に 戻る" : ura ? (rest ? "花の 泉へ 戻る" : "王の間へ 戻る") : !boss && System.Diff.Lose > 0 ? "宿へ 戻る(所持金 半分)" : "宿へ 戻る";
            var ops = new List<string> { "もう一度 挑む" }; bool aca = boss && !kid && diffKey != "patient" && st.flags != null && st.flags.Any(f => f.StartsWith("town:"));
            if (aca) ops.Add("学院で 学び直す"); ops.Add(inn);
            WaitingGameOver = true; var c = new Box<int>(-1);
            var hud = BattleHud.Current; if (hud != null) hud.SetVisible(false);
            if (autoRetryAnswer >= 0) { yield return new WaitForSeconds(0.4f); c.v = Mathf.Min(autoRetryAnswer, ops.Count - 1); }
            else
            {
                string hint = LoseHint(boss, ura);
                if (hint != null) { bool said = false; DialogueService.Show(hint, () => said = true); while (!said) yield return null; }
                yield return ChoiceService.AskRoutine("……まだ、終わりじゃない。\nどう しますか?", ops.ToArray(), -1, false, null, c);
            }
            if (hud != null) hud.SetVisible(true);
            WaitingGameOver = false;
            if (boss) { PartySave.RestoreInto(Party, snap, snapGold, true); PartyStore.Commit(); }      // お金・経験値・道具・記録は 増えも 減りも しない
            if (c.v <= 0)
            {
                if (!boss)
                {
                    // 雑魚は 戦う 直前の 姿(減った HP の まま)から
                    PartySave.RestoreInto(Party, snap, snapGold, false);
                    foreach (var m in Party.Members.Concat(Party.Benched.Values)) if (snapSt.TryGetValue(m.Id, out var x)) { m.Hp = x.hp; m.Mp = x.mp; m.St.Clear(); foreach (var k in x.st) m.St.Set(k.Key, k.Value); }
                    PartyStore.Commit();
                }
                again.v = true; yield break;
            }
            string H = Party.HeroName; const string Keep = "(持ち物も 所持金も、そのままだ)"; string how = aca && c.v == 1 ? "academy" : "inn"; double lose = System.Diff.Lose;
            if (!boss && !ura && !kid) Party.Gold = (long)Math.Floor(Party.Gold * (1 - lose));
            Party.HealAll(); PartyStore.Commit();
            if (kid)
            {
                // 子どもの 間は、倒れても その 階の 入口で 起きあがる。kinri_story.js 531:CUR.kin ? CUR.id : 'K1'(ヤミガラス戦 kid:crow も その 階)
                bool IsK(string x) => x != null && global::System.Text.RegularExpressions.Regex.IsMatch(x, @"^K\d+$");
                string tk = req.troopId != null && req.troopId.StartsWith("kid:") ? req.troopId.Substring(4) : null;
                st.mapId = IsK(st.mapId) ? st.mapId : IsK(tk) ? tk : "K1"; st.x = -1; st.y = -1; st.dir = 3;
                PartyStore.PendingWakeMessage = "……気がつくと、森の 道ばたに 倒れていた。\fガンツ「いってえ……。\n……くそっ、もういっぺんだ! お守りを 取り返すまで、帰れねえ!」";
            }
            else if (ura && how == "inn")
            {
                if (rest) { how = "spring"; st.mapId = "U4"; st.x = -1; st.y = -1; st.dir = 3; PartyStore.PendingWakeMessage = "……白い 花びらが 舞っている。\n気が つくと、花の 泉の ほとりに いた。\n" + Keep; }
                else { how = "castle"; st.mapId = "I0_castle"; st.x = 16; st.y = 8; st.dir = 1; PartyStore.PendingWakeMessage = $"……{H}たちは 王の間の 階段の 前で\n目を 覚ました。\n" + Keep; }
            }
            else
            {
                st.mapId = "T" + Party.LastTown; st.x = -1; st.y = -1; st.dir = 0;
                PartyStore.PendingWakeMessage = how == "academy" ? $"{H}たちは 学院の 門を くぐった。\n" + Keep
                    : $"……{H}たちは 宿屋で 目を覚ました。\n" + (boss ? Keep : lose <= 0 ? "(イージー:所持金は そのまま)" : lose >= 0.5 ? "(所持金が 半分に なった)" : $"(所持金が {Math.Floor(lose * 100 + 0.5)}% 減った)");
            }
            PartyStore.PendingWakeAt = how;
            GameFlow.EndBattle(BattleOutcome.Lose);
        }

        void EmitLog(string t) { logLines.Add(t); OnLog?.Invoke(t); }

        int IndexOf(PartyMember m) => Shown.IndexOf(m);
        /// <summary>敵と 味方の 印を いまの 計算に 合わせる(命令を 待つ 間・はじめ)</summary>
        void SyncMarks()
        {
            Stage.ApplyMarks(System.En.Select(System.MarkOf)); foreach (var e in System.En) Stage.SetEnemyStatus(e);
            for (int i = 0; i < Shown.Count; i++) Stage.SetActorState(i, Shown[i].Hp, Party.Mhp(Shown[i]), BattleSystem.StatusText(Shown[i], System), true);
            for (int i = 0; i < Shown.Count; i++) Stage.SetActorMark(i, System.ActorMarkOf(Shown[i]));
        }
        void PushAllHp()
        {
            for (int i = 0; i < Shown.Count; i++) { OnMaxChanged?.Invoke(i, Party.Mhp(Shown[i]), Party.Mmp(Shown[i])); OnHpChanged?.Invoke(i, Shown[i].Hp, Shown[i].Mp); OnStatusChanged?.Invoke(i, BattleSystem.StatusText(Shown[i], System)); }
        }

        IEnumerator Play(List<BattleEvent> evs)
        {
            Stage.PrepareAnims(evs);
            foreach (var ev in evs)
            {
                OnEvent?.Invoke(ev);
                int mi = ev.Member != null ? IndexOf(ev.Member) : -1;
                if (mi >= 0 && ev.StatusAfter != null) { OnMaxChanged?.Invoke(mi, ev.MhpAfter, ev.MmpAfter); OnStatusChanged?.Invoke(mi, ev.StatusAfter); Stage.SetActorState(mi, ev.HpAfter, ev.MhpAfter, ev.StatusAfter); }
                if (ev.PartyMarks != null && ev.Kind != BattleEventKind.Swap) for (int i = 0; i < ev.PartyMarks.Length; i++) Stage.SetActorMark(i, ev.PartyMarks[i]);   // 輪と 弧は その場で 出て、ほどけたら すぐ 消える
                switch (ev.Kind)
                {
                    case BattleEventKind.Log:
                        EmitLog(BattleData.Rename(ev.Text));
                        yield return Wait(Sec(ev.Ms));
                        break;
                    case BattleEventKind.Pause: yield return Wait(ev.Ms / 1000f); break;
                    case BattleEventKind.ClearLog: OnLogClear?.Invoke(); break;
                    case BattleEventKind.EnemyAct: OnActiveMember?.Invoke(-1); Stage.BlinkEnemy(ev.Enemy); yield return Wait(0.16f); break;
                    case BattleEventKind.EnemyHit: Stage.HitEnemy(ev.Enemy, ev.Amount, ev.Crit); break;
                    case BattleEventKind.EnemyKilled: Stage.KillEnemy(ev.Enemy, ev.Enemy.Boss); break;
                    case BattleEventKind.EnemyFled: Stage.RemoveEnemy(ev.Enemy); break;
                    case BattleEventKind.EnemyHealed: Stage.HealEnemy(ev.Enemy, ev.Amount); break;
                    case BattleEventKind.EnemyStatus: Stage.SetEnemyStatus(ev.Enemy, ev.Asleep); break;
                    case BattleEventKind.ActorAct:
                        OnActiveMember?.Invoke(mi);
                        Stage.ActorAct(mi, ev.Text);
                        yield return Wait(ev.Text == "defend" ? 0 : 0.22f);   // battle.js 900
                        Stage.ActorGo(mi, ev.Text);
                        break;
                    case BattleEventKind.ActorHit:
                        Stage.HitActor(mi, ev.Amount, ev.Elem); OnHpChanged?.Invoke(mi, ev.HpAfter, ev.MpAfter); break;
                    case BattleEventKind.ActorHealed:
                        Stage.HealActor(mi, ev.Amount, ev.Mp, ev.Text); OnHpChanged?.Invoke(mi, ev.HpAfter, ev.MpAfter); break;
                    case BattleEventKind.ActorDown: Stage.SetActorDown(mi, true); OnHpChanged?.Invoke(mi, ev.HpAfter, ev.MpAfter); break;
                    case BattleEventKind.ActorRevived: Stage.SetActorDown(mi, false); Stage.HealActor(mi, 0, false, "復活"); OnHpChanged?.Invoke(mi, ev.HpAfter, ev.MpAfter); break;
                    case BattleEventKind.ActorStatus: if (!string.IsNullOrEmpty(ev.Text)) Stage.HealActor(mi, 0, false, ev.Text); break;
                    case BattleEventKind.LevelUp: Stage.HealActor(mi, 0, false, "LEVEL UP"); OnHpChanged?.Invoke(mi, ev.HpAfter, ev.MpAfter);
                        if (ev.Card != null && ShowLevelCard != null && !forceAuto) yield return ShowLevelCard(ev);
                        break;
                    case BattleEventKind.Se: Sfx.Play(ev.Text); break;
                    case BattleEventKind.Pop:
                        if (ev.Enemy != null) Stage.PopText(ev.Enemy, ev.Text, string.IsNullOrEmpty(ev.Color) ? Color.white : CssColor(ev.Color)); else Stage.HealActor(mi, 0, false, ev.Text);
                        break;
                    case BattleEventKind.Won: Stage.SetWon(); break;
                    case BattleEventKind.EnemyJoined: Stage.AddEnemy(ev.Enemy); break;
                    case BattleEventKind.Swap:
                        { int k = IndexOf(ev.Other); if (k >= 0) { Shown[k] = ev.Member; Stage.ReplaceActor(k, ev.Member); Stage.SetActorState(k, ev.Member.Hp, Party.Mhp(ev.Member), BattleSystem.StatusText(ev.Member, System), true); OnPartyChanged?.Invoke(Shown); } break; }
                    case BattleEventKind.Anim:
                        {
                            bool shown = ev.Enemy != null ? Stage.PlayAnim(ev.Text, ev.Enemy, ev.Scale) : Stage.PlayAnim(ev.Text, mi, ev.Scale);
                            if (!shown && ev.Fx != null) Stage.Effect(ev.Fx, ev.Enemy, ev.Elem);
                            if (ev.Ms > 0 && (shown || ev.Fx == "slash")) yield return Wait(ev.Ms / 1000f);   // TK の 呪文の 待ちは 絵が 出た ときだけ
                            break;
                        }
                    case BattleEventKind.Wait: yield return Wait(ev.Ms / 1000f); break;
                    case BattleEventKind.Effect:
                        Stage.Effect(ev.Text, ev.Enemy, ev.Elem);
                        break;
                    case BattleEventKind.Shake: Stage.Shake(ev.Ms / 1000f); break;
                    case BattleEventKind.Flash: Stage.Flash(CssColor(ev.Color), ev.Ms / 1000f); break;
                    case BattleEventKind.Refresh:
                        if (ev.Marks != null) { foreach (var k in ev.Marks) if (k.Alive) Stage.ReviveEnemy(k.Enemy); Stage.ApplyMarks(ev.Marks); }
                        if (ev.HpHidden != HpHidden) { HpHidden = ev.HpHidden; OnHpHidden?.Invoke(HpHidden); }
                        if (ev.PartyHp != null)
                            for (int i = 0; i < ev.PartyHp.Length; i++) { OnMaxChanged?.Invoke(i, ev.PartyMhp[i], ev.PartyMmp[i]); OnHpChanged?.Invoke(i, ev.PartyHp[i], ev.PartyMp[i]); OnStatusChanged?.Invoke(i, ev.PartyStatus[i]); Stage.SetActorState(i, ev.PartyHp[i], ev.PartyMhp[i], ev.PartyStatus[i]); Stage.SetActorDown(i, ev.PartyHp[i] <= 0); }
                        break;
                }
            }
        }

        /// <summary>"rgba(r,g,b,a)" を 色に</summary>
        static Color CssColor(string s)
        {
            if (string.IsNullOrEmpty(s)) return new Color(1, 1, 1, 0.5f);
            if (s[0] == '#' && ColorUtility.TryParseHtmlString(s, out var hex)) return hex;
            int a = s.IndexOf('('), b = s.IndexOf(')');
            if (a < 0 || b < a) return new Color(1, 1, 1, 0.5f);
            var p = s.Substring(a + 1, b - a - 1).Split(',').Select(x => float.Parse(x.Trim(), global::System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            return new Color(p[0] / 255f, p[1] / 255f, p[2] / 255f, p.Length > 3 ? p[3] : 1);
        }
    }
}
