// 戦闘の計算(TK js/battle.js の移植)。MonoBehaviour に依存しない。
//  使い方:
//    var bs = new BattleSystem(data, party, troop, new BattleOptions{ Region = 0 }, rng);
//    var step = bs.Start();                     // 「◯◯が あらわれた!」
//    while (bs.Result == BattleResult.None) {
//      var cmds = ...;                          // CommandableMembers() の 1人ずつに BattleCommand
//      step = bs.RunTurn(cmds);                 // または bs.TryEscape()
//    }
//  乱数を引く順番は TK と同じ(同じ乱数列なら 同じ ログ・同じ 結果になる。テストで照合)。
//  行番号は /home/user/work/dr_tk/js/battle.js のもの。
using System;
using System.Collections.Generic;
using System.Linq;

namespace DentalRegalia.Battle
{
    public enum BattleCommandType { Attack, Skill, Spell, Defend, Item, None, Auto }   // Auto = 作戦(battle.js 258 {type:'auto'})。順番が 来たら TacDecide で 決める

    /// <summary>1人分のコマンド(battle.js 232-250 の cmd)。</summary>
    public sealed class BattleCommand
    {
        public BattleCommandType Type;
        public PartyMember Actor;
        /// <summary>呪文・特技・道具の id</summary>
        public string Id;
        /// <summary>敵1体を選ぶとき</summary>
        public Enemy TargetEnemy;
        /// <summary>敵1グループを選ぶとき(pickGroup)</summary>
        public List<Enemy> TargetGroup;
        /// <summary>味方1人を選ぶとき(pickAlly)</summary>
        public PartyMember TargetAlly;

        public static BattleCommand Attack(PartyMember m, Enemy t) => new BattleCommand { Type = BattleCommandType.Attack, Actor = m, TargetEnemy = t };
        public static BattleCommand Defend(PartyMember m) => new BattleCommand { Type = BattleCommandType.Defend, Actor = m };
        public static BattleCommand Auto(PartyMember m) => new BattleCommand { Type = BattleCommandType.Auto, Actor = m };
    }

    /// <summary>コマンド窓に出す1行(battle.js 224-227)。</summary>
    public struct CommandOption
    {
        public string Label;            // 攻撃/特技/魔法/防御/アイテム
        public BattleCommandType Type;
        public bool Enabled;
    }

    public sealed class BattleOptions
    {
        /// <summary>BT.r(地方。戦闘背景・盗む・勝利の落とし物に使う)</summary>
        public int Region;
        public bool Boss;
        public bool Dungeon;
        /// <summary>難易度(S.diff)。null なら ノーマル</summary>
        public string Diff;
        /// <summary>EncounterRequest.canEscape=false(イベント戦など)。TK の ボス戦と 同じく 逃げられない</summary>
        public bool NoEscape;
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]   // 読み込み済みの データの キャッシュ等。再生を またいで 残ってよい
    public sealed partial class BattleSystem
    {
        public readonly BattleData D;
        public readonly BattleParty S;
        public readonly IBattleRandom R;
        public readonly List<Enemy> En;
        public readonly BattleOptions Opt;
        public readonly DiffDef Diff;
        public int Turn, EscTry;
        /// <summary>BT.mul(叡智の問いの倍率。患者様は毎ターン qFix)</summary>
        public double Mul = 1;
        public BattleResult Result { get; private set; }
        public bool Boss => Opt.Boss;
        public int Region => Opt.Region;

        BattleStep cur;

        static readonly Dictionary<string, string> ST_NAME = new Dictionary<string, string> { { "poison", "毒" }, { "sleep", "眠り" }, { "paralyze", "麻痺" }, { "silence", "沈黙" } };   // 7
        static readonly Dictionary<string, string> ELEM_JA = new Dictionary<string, string> { { "fire", "炎" }, { "ice", "氷" }, { "thunder", "雷" } };   // 393

        public BattleSystem(BattleData d, BattleParty party, List<Enemy> troop, BattleOptions opt, IBattleRandom rng)
        {
            D = d; S = party; En = troop; Opt = opt ?? new BattleOptions(); R = rng ?? new SystemBattleRandom();
            Diff = D.Diff(Opt.Diff);
            for (int i = 0; i < En.Count; i++) En[i].Index = i;
            SetupHolyLock();
        }

        // ------------------------------------------------------------------
        //  蝕の 膜(nakama.js 3227-3468)
        // ------------------------------------------------------------------
        public const string GZ = "granzyme", PF = "perforin";
        static readonly string[] LOCK_NAMES = { "蝕神カリオス", "蝕神カリオストロ", "齲蝕神カリエス〈真〉" };
        /// <summary>nakama.js 3236 isLock</summary>
        public static bool IsLock(BattleData D, MonsterDef d) =>
            d != null && D.Equips.ContainsKey(GZ) && ((D.Bosses.Count > 9 && d.Name == D.Bosses[9].Name) || LOCK_NAMES.Contains(d.Name));
        PartyMember act;          // BT._act(いま 行動中の 味方)
        int seq;                  // BT._seq
        bool gz;                  // BT._gz
        int holyHint;             // BT._holyHint
        /// <summary>nakama.js 3352 pfName(セリフの 話し手)。BattleView が 入れる(null なら 括弧書き)</summary>
        public string PfName;
        static bool PfOf(PartyMember m) => m != null && m.Eq.TryGetValue("w", out var w) && w == PF;
        static bool GzOf(PartyMember m) => m != null && m.Eq.TryGetValue("w", out var w) && w == GZ;
        bool IsOpen(Enemy e) => Turn <= e.PoreUntil;
        public bool AnyHolyLock => En.Any(e => e.HolyLock);
        void SetupHolyLock()
        {
            bool any = false;
            foreach (var e in En) if (IsLock(D, e.Def)) { e.HolyLock = true; e.PoreUntil = -1; e.LockSeq = -1; any = true; }
            if (any) holyHint = 0;
            if (PfName == null)
            {
                var h = S.Members.FirstOrDefault(PfOf);
                PfName = h != null ? S.Name(h) : (S.Has("salt") ? S.Name(S.Member("salt")) : null);
            }
        }

        // ------------------------------------------------------------------
        //  敵を作る(54-61 mkEnemy + kinri.js 64-79 難易度の補正)
        // ------------------------------------------------------------------
        public static Enemy MkEnemy(BattleData D, MonsterDef def, int? r, string diffKey = null)
        {
            var d = def;
            if (r == 9) { d = def.Clone(); d.Ml = JsMath.Or(def.Ml, 50) + (def.Boss ? 0 : 30); }
            var st = D.MonStats(d);
            var e = new Enemy
            {
                Def = d, Name = d.Name, Hp = st.Hp, MHp = st.Hp, Mp = st.Mp, Atk = st.Atk, Df = st.Def, Spd = st.Spd, Exp = st.Exp, Gold = st.Gold, Ml = st.Ml,
                Boss = d.Boss, Metal = d.Metal, Weak = d.Weak, Resist = d.Resist
            };
            // kinri.js 67-78
            var df = D.Diff(diffKey);
            StatFix fx = null;
            if (e.Boss) D.BossFix.TryGetValue(e.Name ?? "", out fx);
            else if (r.HasValue) D.RegFix.TryGetValue(r.Value, out fx);
            fx = fx ?? new StatFix();
            double hm = (e.Boss ? df.Bhp : df.Ehp) * JsMath.Or(fx.Hp, 1), am = (e.Boss ? df.Batk : df.Eatk) * JsMath.Or(fx.Atk, 1);
            if (!e.Metal) { e.Hp = e.MHp = Math.Max(1, JsMath.RoundI(e.MHp * hm)); }
            e.Atk = Math.Max(1, JsMath.RoundI(e.Atk * am));
            double ml = e.Metal ? (!r.HasValue ? 10 : 3 + 6 * Math.Min(8, Math.Max(0, r.Value))) : JsMath.Or(e.Ml, 1);
            e.Exp = Math.Max(1, JsMath.RoundI(e.Exp * D.ExpCurve(ml) * df.Exp));
            e.Gold = JsMath.RoundI(e.Gold * df.Gold);
            return e;
        }

        /// <summary>62-72 makeTroop(ふつうの フィールド/ダンジョン)</summary>
        public static List<Enemy> MakeTroop(BattleData D, BattleParty party, int r, IBattleRandom R, string diffKey = null)
        {
            int reg = r >= 9 ? 8 : r;
            var pool = D.Monsters.Where(m => m.Reg == reg).ToList();
            double lv = party != null ? party.AvgLv() : 99;
            var easy = pool.Where(m => m.Ml <= lv + 3).ToList(); if (easy.Count > 0 && r <= 1) pool = easy;
            int nmax = r == 0 ? (lv < 3 ? 2 : 3) : r <= 2 ? 3 : 4;
            int n = R.Rint(1, nmax);
            var sh = R.Shuffle(pool.ToList());
            var kinds = sh.Take(R.Rint(1, 2)).ToList();
            var list = new List<Enemy>();
            for (int i = 0; i < n; i++) list.Add(MkEnemy(D, R.Pick(kinds), r, diffKey));
            if (r >= 1 && D.Rare != null && R.Next() < 1.0 / 32) list[list.Count - 1] = MkEnemy(D, D.Rare, r, diffKey);
            return list;
        }

        // ------------------------------------------------------------------
        //  小道具
        // ------------------------------------------------------------------
        static double Bmul(int s) => 1 + 0.25 * JsMath.Clamp(s, -2, 2);   // 6
        public List<Enemy> AliveE() => En.Where(e => e.Alive).ToList();   // 90
        List<PartyMember> AliveM() => S.AliveM();
        List<PartyMember> BattleM() => S.BattleM();
        string Nm(PartyMember m) => S.Name(m);

        void Ev(BattleEvent e) { cur?.Events.Add(e); }
        void Log(string text, int ms = 520) => Ev(new BattleEvent { Kind = BattleEventKind.Log, Text = text, Ms = ms });   // 111 blog
        void ClearLog() => Ev(new BattleEvent { Kind = BattleEventKind.ClearLog });
        static readonly Dictionary<string, string> ST_ICON = new Dictionary<string, string> { { "poison", "毒" }, { "sleep", "Zz" }, { "paralyze", "痺" }, { "silence", "黙" } };   // 8
        /// <summary>101-110 refreshStatus の中身(状態の字・強化の矢印)</summary>
        public static string StatusText(PartyMember m)
        {
            var s = string.Concat(m.St.Active.Select(k => ST_ICON.TryGetValue(k, out var i) ? i : k));
            if (m.BufAtk != 0) s += m.BufAtk > 0 ? "攻↑" : "攻↓";
            if (m.BufDef != 0) s += m.BufDef > 0 ? "防↑" : "防↓";
            return s;
        }
        void Refresh()
        {
            var b = BattleM();
            Ev(new BattleEvent { Kind = BattleEventKind.Refresh, PartyHp = b.Select(m => m.Hp).ToArray(), PartyMp = b.Select(m => m.Mp).ToArray(), PartyStatus = b.Select(StatusText).ToArray() });
        }
        void EvActor(BattleEventKind k, PartyMember m, int amount = 0, string elem = null, bool mp = false, string text = null) =>
            Ev(new BattleEvent { Kind = k, Member = m, Amount = amount, Elem = elem, Mp = mp, Text = text, HpAfter = m.Hp, MpAfter = m.Mp });
        void EvEnemy(BattleEventKind k, Enemy e, int amount = 0, bool crit = false, string text = null, string elem = null) =>
            Ev(new BattleEvent { Kind = k, Enemy = e, Amount = amount, Crit = crit, Text = text, Elem = elem, HpAfter = e.Hp, MpAfter = e.Mp });

        BattleStep Begin() { cur = new BattleStep(); return cur; }
        BattleStep End(BattleStep s) { s.Result = Result; cur = null; return s; }

        // ------------------------------------------------------------------
        //  開始(163-175)
        // ------------------------------------------------------------------
        public BattleStep Start()
        {
            var s = Begin();
            Turn = 0; EscTry = 0; Result = BattleResult.None;
            MaxHit = 0; Resv.Clear();                                              // 166
            foreach (var m in S.Members) { m.BufAtk = 0; m.BufDef = 0; m.Defend = false; }
            NameEnemies();
            var names = new List<string>(); var seen = new Dictionary<string, int>();
            foreach (var e in En) { if (!seen.ContainsKey(e.Def.Name)) { seen[e.Def.Name] = 0; names.Add(e.Def.Name); } seen[e.Def.Name]++; }
            Refresh();
            Log(string.Join("、", names.Select(n => n + (seen[n] > 1 ? $"×{seen[n]}" : ""))) + (Boss ? " が 立ちはだかった!" : " が あらわれた!"), 800);
            return End(s);
        }

        /// <summary>86-88: 同名に A,B…</summary>
        void NameEnemies()
        {
            var cnt = new Dictionary<string, int>(); foreach (var e in En) { cnt.TryGetValue(e.Def.Name, out var c); cnt[e.Def.Name] = c + 1; }
            var idx = new Dictionary<string, int>();
            foreach (var e in En)
            {
                if (cnt[e.Def.Name] > 1) { idx.TryGetValue(e.Def.Name, out var i); i++; idx[e.Def.Name] = i; e.Name = e.Def.Name + "ABCDEFGH"[i - 1]; }
                else e.Name = e.Def.Name;
            }
        }

        // ------------------------------------------------------------------
        //  コマンド入力の材料(217-256)
        // ------------------------------------------------------------------
        /// <summary>219: 行動できる人(HP>0・眠り/麻痺でない)</summary>
        public static bool CanAct(PartyMember m) => m.Hp > 0 && !m.St.Has("sleep") && !m.St.Has("paralyze");
        public List<PartyMember> CommandableMembers() => BattleM().Where(CanAct).ToList();

        /// <summary>224-227: コマンドの並び</summary>
        public List<CommandOption> CommandsFor(PartyMember m)
        {
            var l = new List<CommandOption> { new CommandOption { Label = "攻撃", Type = BattleCommandType.Attack, Enabled = true } };
            if (S.KnownSkills(m).Count > 0) l.Add(new CommandOption { Label = "特技", Type = BattleCommandType.Skill, Enabled = true });
            if (BattleSpells(m).Count > 0) l.Add(new CommandOption { Label = "魔法", Type = BattleCommandType.Spell, Enabled = !m.St.Has("silence") });
            l.Add(new CommandOption { Label = "防御", Type = BattleCommandType.Defend, Enabled = true });
            l.Add(new CommandOption { Label = "アイテム", Type = BattleCommandType.Item, Enabled = true });
            return l;
        }
        public List<string> BattleSpells(PartyMember m) => S.KnownSpells(m).Where(id => D.Spells.TryGetValue(id, out var s) && !s.FieldOnly).ToList();
        public List<string> BattleSkills(PartyMember m) => S.KnownSkills(m).Where(id => D.Skills.ContainsKey(id)).ToList();
        /// <summary>244: 戦闘で使える道具(種・聖水・フィールド専用を除く)</summary>
        public List<string> BattleItems() => S.Items.Keys.Where(id => D.Items.TryGetValue(id, out var it) && !it.FieldOnly && it.Kind != "seed" && it.Kind != "repel").ToList();
        /// <summary>273: 敵のグループ(同じ名前ごと)</summary>
        public List<List<Enemy>> EnemyGroups()
        {
            var gs = new List<List<Enemy>>();
            foreach (var e in AliveE()) { var g = gs.FirstOrDefault(x => x[0].Def.Name == e.Def.Name); if (g == null) gs.Add(g = new List<Enemy>()); g.Add(e); }
            return gs;
        }
        /// <summary>叡智の問いを出すか(189-190)。quizMode は OPT.quiz(turn/boss/half/off)</summary>
        public bool NeedsQuiz(List<BattleCommand> cmds, string quizMode)
        {
            if (Diff.IsPatient) return false;
            bool doQuiz = quizMode == "turn" || (quizMode == "boss" && Boss) || (quizMode == "half" && (Turn + 1) % 2 == 1);   // TK は 入力の 前に BT.turn++ 済み
            return doQuiz && cmds.Any(c => c.Type != BattleCommandType.Defend);
        }
        /// <summary>193 + kinri.js 85: 問いの 正解/不正解の 倍率</summary>
        public double QuizMul(bool ok) => ok ? Diff.QOk : Diff.QNg;

        /// <summary>自動戦闘(UI が無いとき):行動できる全員が いちばん前の敵を こうげき。</summary>
        public List<BattleCommand> AutoCommands()
        {
            var t = AliveE().FirstOrDefault();
            return ManualMembers().Select(m => BattleCommand.Attack(m, t)).ToList();   // 作戦の 人は WithAutos で 足す
        }

        // ------------------------------------------------------------------
        //  1ターン(177-197)
        // ------------------------------------------------------------------
        /// <summary>コマンドを実行する。quizMul は 叡智の問いの倍率(問わなかったら null)。</summary>
        public BattleStep RunTurn(List<BattleCommand> cmds, double? quizMul = null)
        {
            if (Result != BattleResult.None) return new BattleStep { Result = Result };
            cmds = WithAutos(cmds);                                                // 257-258(済みなら そのまま)
            var s = Begin();
            Turn++; ClearLog();
            foreach (var m in BattleM()) m.Defend = false;                         // 221
            Mul = Diff.IsPatient ? JsMath.Or(Diff.QFix, 1) : 1;                    // 188 + kinri.js 87
            if (quizMul.HasValue) Mul = quizMul.Value;                             // 193
            var r = ActionPhase(cmds ?? new List<BattleCommand>());
            Finish(r);
            return End(s);
        }

        /// <summary>180-186 逃げる(+ kinri.js 86 の 難易度 esc)</summary>
        public BattleStep TryEscape()
        {
            if (Result != BattleResult.None) return new BattleStep { Result = Result };
            var s = Begin();
            Turn++; ClearLog();
            Log($"{S.HeroName}たちは 逃げだした!");
            if (Boss || Opt.NoEscape) { Log("しかし まわりこまれてしまった!"); Finish(ActionPhase(new List<BattleCommand>())); return End(s); }
            var am = AliveM(); var ae = AliveE();
            double pS = am.Sum(m => S.P(m, "spd")) / Math.Max(1, am.Count), eS = ae.Sum(e => (double)e.Spd) / Math.Max(1, ae.Count);
            if (R.Next() < 0.45 + Diff.Esc + (pS - eS) / 120 + EscTry * 0.15 || ae.All(e => e.Metal)) { Finish(BattleResult.Escape); return End(s); }
            EscTry++; Log("しかし まわりこまれてしまった!");
            Finish(ActionPhase(new List<BattleCommand>()));
            return End(s);
        }

        /// <summary>198-202: 結果が出たあと</summary>
        void Finish(BattleResult r)
        {
            if (r == BattleResult.None) return;
            Result = r;
            foreach (var m in S.Members) { m.St.Clear(); m.Defend = false; }
            Refresh();
            if (r == BattleResult.Win) Victory();
            else if (r == BattleResult.Lose) Log($"{S.HeroName}たちは 全滅してしまった……", 1200);
            Ev(new BattleEvent { Kind = BattleEventKind.Result, Text = r == BattleResult.Win ? "win" : r == BattleResult.Lose ? "lose" : "escape" });
        }

        // ------------------------------------------------------------------
        //  実行(293-315)
        // ------------------------------------------------------------------
        sealed class Act { public bool Enemy; public Enemy E; public PartyMember M; public BattleCommand Cmd; public double Sp; }

        BattleResult ActionPhase(List<BattleCommand> cmds)
        {
            // nakama.js 3419-3426:膜が 閉じる
            foreach (var e in AliveE()) if (e.HolyLock && e.PoreUntil >= 0 && e.PoreUntil == Turn - 1) { ClearLog(); Log($"{e.Name}の 膜が、ふたたび 閉じた……!", 520); EvEnemy(BattleEventKind.EnemyStatus, e); }
            var acts = new List<Act>();
            foreach (var c in cmds) acts.Add(new Act { M = c.Actor, Cmd = c, Sp = S.P(c.Actor, "spd") * R.Rnd(0.75, 1.25) + (c.Type == BattleCommandType.Defend ? 9999 : 0) });
            foreach (var m in BattleM()) if (m.Hp > 0 && !cmds.Any(c => c.Actor == m)) acts.Add(new Act { M = m, Cmd = new BattleCommand { Type = BattleCommandType.None, Actor = m }, Sp = S.P(m, "spd") * R.Rnd(0.75, 1.25) });
            foreach (var e in AliveE())
            {
                int n = e.Boss && e.Ml >= 30 && R.Next() < 0.35 ? 2 : 1;
                for (int k = 0; k < n; k++) acts.Add(new Act { Enemy = true, E = e, Sp = e.Spd * R.Rnd(0.75, 1.25) - k * 50 });
            }
            acts = acts.OrderByDescending(a => a.Sp).ToList();   // JS の sort は安定。LINQ の OrderBy も安定
            foreach (var a in acts)
            {
                ClearLog();
                if (a.Enemy) { if (!a.E.Alive) continue; EnemyAct(a.E); }
                else { if (a.M.Hp <= 0) continue; if (a.Cmd.Type == BattleCommandType.None) StatusSkip(a.M); else PartyAct(a.Cmd); }
                Refresh();
                if (AliveE().Count == 0) return BattleResult.Win;
                if (AliveM().Count == 0) return BattleResult.Lose;
            }
            // ターン終わり:毒・沈黙(310-311)
            ClearLog();
            foreach (var m in AliveM())
            {
                if (m.St.Has("poison"))
                {
                    int d = Math.Max(1, (int)Math.Floor(S.Mhp(m) / 12.0)); m.Hp = Math.Max(0, m.Hp - d); EvActor(BattleEventKind.ActorHit, m, d);
                    Log($"{Nm(m)}は 毒で {d}のダメージ!", 380); if (m.Hp <= 0) { EvActor(BattleEventKind.ActorDown, m); Log($"{Nm(m)}は 倒れた……"); }
                }
                if (m.St.Has("silence")) { int v = m.St.Get("silence") - 1; m.St.Set("silence", v); if (v <= 0) { m.St.Remove("silence"); EvActor(BattleEventKind.ActorStatus, m); Log($"{Nm(m)}の 沈黙が とけた。", 380); } }
            }
            foreach (var e in AliveE())
            {
                if (e.St.Has("poison")) { int d = Math.Max(1, (int)Math.Floor(e.MHp / 14.0)); e.Hp -= d; EvEnemy(BattleEventKind.EnemyHit, e, d); Log($"{e.Name}は 毒で {d}のダメージ!", 380); if (e.Hp <= 0) KillE(e); }
                if (e.St.Has("silence")) { int v = e.St.Get("silence") - 1; e.St.Set("silence", v); if (v <= 0) e.St.Remove("silence"); }
            }
            Refresh();
            if (AliveE().Count == 0) return BattleResult.Win;
            if (AliveM().Count == 0) return BattleResult.Lose;
            return BattleResult.None;
        }

        /// <summary>316-319</summary>
        void StatusSkip(PartyMember m)
        {
            if (m.St.Has("sleep")) { if (R.Next() < 0.4) { m.St.Remove("sleep"); EvActor(BattleEventKind.ActorStatus, m); Log($"{Nm(m)}は 目をさました!"); } else Log($"{Nm(m)}は 眠っている……", 400); }
            else if (m.St.Has("paralyze")) { if (R.Next() < 0.4) { m.St.Remove("paralyze"); EvActor(BattleEventKind.ActorStatus, m); Log($"{Nm(m)}の しびれが とれた!"); } else Log($"{Nm(m)}は しびれて 動けない!", 400); }
        }

        /// <summary>320: 物理ダメージ</summary>
        public double PhysCalc(double atk, double def)
        {
            double b = atk / 2 - def / 4;
            if (b < 1) return R.Next() < 0.5 ? 0 : 1;
            return Math.Max(1, JsMath.Round(b * R.Rnd(0.875, 1.125)));
        }
        /// <summary>321: 属性の倍率</summary>
        public static double ElemMul(Enemy e, string el)
        {
            if (string.IsNullOrEmpty(el) || el == "light") return 1;
            if (e.Weak == el) return 1.5;
            if (e.Resist == el) return 0.5;
            return 1;
        }
        /// <summary>322</summary>
        void KillE(Enemy e)
        {
            // nakama.js 3447-3467
            if (e.HolyLock && !gz)
            {
                e.Hp = 1; e.Alive = true;
                EvEnemy(BattleEventKind.EnemyHealed, e, 0);
                if (e.LockSeq != seq)
                {
                    e.LockSeq = seq;
                    Log($"しかし {e.Name}は 崩れない! 黒い 膿が 傷口を ふさいでいく……", 700);
                    if (holyHint < 2)
                    {
                        holyHint++;
                        string msg = !IsOpen(e) ? "パーフォリンで 膜を 開いて、グランザイムで とどめを!" : "いまです! グランザイムで、内側から!";
                        Log(PfName != null ? $"{PfName}「{msg}」" : $"({msg})", 900);
                    }
                }
                return;
            }
            if (e.HolyLock) Log("聖剣グランザイムが、膜の 内へ 届いた!\n蝕が 内側から、静かに ほどけていく……", 900);
            e.Alive = false; e.Hp = 0; S.Kills++;
            EvEnemy(BattleEventKind.EnemyKilled, e);
            Log($"{e.Name}を たおした!", 420);
        }
        /// <summary>323-331</summary>
        void DmgE(Enemy e, double d, bool crit = false)
        {
            // nakama.js 3428-3445
            if (!e.HolyLock || !e.Alive) { DmgEInner(e, d, crit); return; }
            var a = act;
            try
            {
                if (PfOf(a) && d > 0)
                {
                    bool was = IsOpen(e); e.PoreUntil = Turn + 2;
                    EvEnemy(BattleEventKind.Effect, e, text: "burst", elem: "pore");
                    if (!was) Log($"聖杖パーフォリンが {e.Name}の 膜に 穴を うがった!", 520);
                }
                if (!IsOpen(e) && !PfOf(a))
                {
                    d = d * 0.12;
                    if (e.AbsSeq != seq) { e.AbsSeq = seq; Log("黒い 膜が、衝撃を 呑みこんだ……!", 300); }
                }
                gz = GzOf(a) && IsOpen(e);
                if (gz && d > 0 && e.Hp - d <= 0) EvEnemy(BattleEventKind.Effect, e, text: "burst", elem: "holy");
                DmgEInner(e, d, crit);
            }
            finally { gz = false; }
        }

        void DmgEInner(Enemy e, double d, bool crit)
        {
            if (e.Metal) d = Math.Min(d, R.Next() < 0.4 ? 1 : 0);
            int di = Math.Max(0, JsMath.RoundI(d)); e.Hp -= di;
            EvEnemy(BattleEventKind.EnemyHit, e, di, crit);
            if (crit) Log("会心の一撃!", 300);
            Log(di > 0 ? $"{e.Name}に {di}のダメージ!" : $"{e.Name}に ダメージを あたえられない!", 380);
            if (e.Hp <= 0 && e.Alive) KillE(e);
            else if (di > 0 && e.St.Has("sleep") && R.Next() < 0.5) { e.St.Remove("sleep"); EvEnemy(BattleEventKind.EnemyStatus, e); Log($"{e.Name}は 目をさました!", 300); }
        }
        /// <summary>332-335</summary>
        void HealA(PartyMember m, double amt, bool mpMode = false)
        {
            if (mpMode)
            {
                int b0 = m.Mp; m.Mp = (int)Math.Min(S.Mmp(m), m.Mp + amt); EvActor(BattleEventKind.ActorHealed, m, m.Mp - b0, mp: true);
                Log($"{Nm(m)}の MPが {m.Mp - b0} 回復した!", 380); return;
            }
            int b = m.Hp; m.Hp = Math.Min(S.Mhp(m), m.Hp + JsMath.RoundI(amt)); EvActor(BattleEventKind.ActorHealed, m, m.Hp - b);
            Log($"{Nm(m)}の HPが {m.Hp - b} 回復した!", 380);
        }
        /// <summary>336</summary>
        Enemy LiveTarget(Enemy t) { if (t != null && !t.Alive) return AliveE().FirstOrDefault(); return t; }

        // ------------------------------------------------------------------
        //  味方の行動(337-412)
        // ------------------------------------------------------------------
        /// <summary>nakama.js 3414-3417:BT._act / BT._seq</summary>
        void PartyAct(BattleCommand c)
        {
            var prev = act; act = c.Actor; seq++;
            try { PartyActInner(c); } finally { act = prev; }
        }

        void PartyActInner(BattleCommand c)
        {
            var m = c.Actor; double mul = Mul; string nm = Nm(m);
            // 343-344 作戦:順番が 来た ときに 決める / 道具の 取り置きを 返す
            if (c.Type == BattleCommandType.Auto) { if (m.St.Has("sleep") || m.St.Has("paralyze")) { StatusSkip(m); return; } c = TacDecide(m); }
            else if (c.Type == BattleCommandType.Item && c.Id != null && Resv.TryGetValue(c.Id, out var rv) && rv != 0) Resv[c.Id] = rv - 1;
            if (m.St.Has("sleep") || m.St.Has("paralyze")) { StatusSkip(m); return; }
            EvActor(BattleEventKind.ActorAct, m, text: c.Type.ToString().ToLowerInvariant());
            if (c.Type == BattleCommandType.Defend) { m.Defend = true; Log($"{nm}は 身を守っている。", 360); return; }
            if (c.Type == BattleCommandType.Attack)
            {
                var t = LiveTarget(c.TargetEnemy); if (t == null) return;
                Log($"{nm}の 攻撃!", 260); EvEnemy(BattleEventKind.Effect, t, text: "slash");
                bool crit = R.Next() < 0.06;
                double atk = S.P(m, "atk") * Bmul(m.BufAtk);
                double d = PhysCalc(atk, t.Df * Bmul(t.BufDef)) * mul; if (crit) d = Math.Max(d, atk * 0.9 * mul);
                DmgE(t, d, crit); return;
            }
            if (c.Type == BattleCommandType.Item) { UseItem(c, m, nm, mul); return; }

            var s = c.Type == BattleCommandType.Skill ? (D.Skills.TryGetValue(c.Id ?? "", out var a1) ? a1 : null) : (D.Spells.TryGetValue(c.Id ?? "", out var a2) ? a2 : null);
            if (s == null) return;
            bool spell = c.Type == BattleCommandType.Spell;
            if (spell && m.St.Has("silence")) { Log($"{nm}は 呪文を となえようとしたが 声が出ない!"); return; }
            if (m.Mp < s.Mp) { Log($"{nm}は {s.Name}を 使おうとしたが MPが たりない!"); return; }
            m.Mp -= s.Mp; Refresh();
            Log(spell ? $"{nm}は {s.Name}を となえた!" : $"{nm}の {s.Name}!", 320);
            // 365 tE()
            List<Enemy> TE()
            {
                if (s.Tgt == "enemies") return AliveE();
                if (s.Tgt == "group")
                {
                    var g = (c.TargetGroup ?? new List<Enemy>()).Where(e => e.Alive).ToList(); if (g.Count > 0) return g;
                    var f = AliveE().FirstOrDefault(); return f != null ? AliveE().Where(e => e.Def.Name == f.Def.Name).ToList() : new List<Enemy>();
                }
                var lt = LiveTarget(c.TargetEnemy); return lt != null ? new List<Enemy> { lt } : new List<Enemy>();
            }
            double intM = 1 + S.P(m, "int") / 400;
            switch (s.Kind)
            {
                case "dmg":
                    foreach (var e in TE())
                    {
                        EvEnemy(BattleEventKind.Effect, e, text: s.Elem == "thunder" ? "bolt" : "burst", elem: s.Elem);
                        double d = R.Rint(s.Pw[0], s.Pw[1]) * intM * mul * ElemMul(e, s.Elem);
                        if (e.Metal) d = R.Next() < 0.25 ? 1 : 0;
                        if (ElemMul(e, s.Elem) > 1) Log("弱点を ついた!", 200);
                        DmgE(e, d);
                    }
                    break;
                case "heal":
                    {
                        var ts = s.Tgt == "allies" ? AliveM() : new List<PartyMember> { c.TargetAlly ?? m };
                        foreach (var a in ts)
                        {
                            if (a.Hp <= 0) continue;
                            double amt = s.Pw[0] >= 999 ? S.Mhp(a) : R.Rint(s.Pw[0], s.Pw[1]) * (1 + S.P(m, "int") / 600) * mul;
                            if (s.CureAll) { a.St.Clear(); EvActor(BattleEventKind.ActorStatus, a); }
                            HealA(a, amt);
                        }
                        break;
                    }
                case "healp":
                    foreach (var a in AliveM()) HealA(a, R.Rint(s.Pw[0], s.Pw[1]) * mul);
                    break;
                case "cure":
                    {
                        var a = c.TargetAlly ?? m; bool any = false;
                        foreach (var k in s.Cure ?? new string[0]) if (a.St.Has(k)) { a.St.Remove(k); any = true; }
                        if (any) EvActor(BattleEventKind.ActorStatus, a);
                        Log(any ? $"{Nm(a)}の 状態異常が なおった!" : "しかし 何も起こらなかった。");
                        break;
                    }
                case "revive":
                    {
                        var a = c.TargetAlly; if (a == null || a.Hp > 0) { Log("しかし 何も起こらなかった。"); break; }
                        if (R.Next() < JsMath.Or(s.Rate, 1)) { a.Hp = Math.Max(1, JsMath.RoundI(S.Mhp(a) * JsMath.Or(s.Ratio, 0))); a.St.Clear(); EvActor(BattleEventKind.ActorRevived, a); Log($"{Nm(a)}は 生き返った!"); }
                        else Log("しかし 生き返らなかった……");
                        break;
                    }
                case "status":
                    {
                        foreach (var e in TE()) EvEnemy(BattleEventKind.Effect, e, text: "sparkle");
                        foreach (var e in TE())
                        {
                            double rate = JsMath.Or(s.Rate, 0.5) * (e.Boss ? 0.3 : 1) * Math.Min(1.4, mul);
                            if (R.Next() < rate) { e.St.Set(s.St, s.St == "silence" ? 3 : 1); EvEnemy(BattleEventKind.EnemyStatus, e); Log($"{e.Name}は {StName(s.St)}状態に なった!", 380); }
                            else Log($"{e.Name}には 効かなかった!", 380);
                        }
                        if (JsMath.Or(s.Mul, 0) != 0) foreach (var e in TE()) DmgE(e, PhysCalc(S.P(m, "atk"), e.Df) * s.Mul.Value * mul);
                        break;
                    }
                case "buff":
                    {
                        int n = s.Twice ? 2 : 1;
                        foreach (var a in AliveM()) { a.SetBuf(s.Buff, JsMath.Clamp(a.Buf(s.Buff) + n, -2, 2)); EvActor(BattleEventKind.ActorStatus, a, text: s.Buff == "atk" ? "攻↑" : "防↑"); }
                        Log($"味方全員の {(s.Buff == "atk" ? "攻撃力" : "防御力")}が 上がった!");
                        break;
                    }
                case "selfbuff":
                    m.SetBuf(s.Stat, JsMath.Clamp(m.Buf(s.Stat) + 2, -2, 2)); EvActor(BattleEventKind.ActorStatus, m, text: s.Stat == "atk" ? "攻↑↑" : "防↑↑");
                    Log($"{nm}の {(s.Stat == "atk" ? "攻撃力" : "防御力")}が ぐーんと上がった!");
                    break;
                case "debuff":
                    foreach (var e in TE()) { e.SetBuf(s.Stat, JsMath.Clamp(e.Buf(s.Stat) - 1, -2, 2)); EvEnemy(BattleEventKind.EnemyStatus, e); Log($"{e.Name}の {(s.Stat == "atk" ? "攻撃力" : "防御力")}が 下がった!", 380); }
                    break;
                case "drain":
                    {
                        var t = LiveTarget(c.TargetEnemy); if (t == null) break;
                        int v = Math.Min(t.Mp, R.Rint(s.Pw[0], s.Pw[1])); t.Mp -= v; m.Mp = Math.Min(S.Mmp(m), m.Mp + v);
                        Log(v > 0 ? $"{t.Name}の MPを {v} 吸いとった!" : "しかし MPを 吸いとれなかった!");
                        break;
                    }
                case "scan":
                    {
                        var t = LiveTarget(c.TargetEnemy); if (t == null) break;
                        string weak = t.Weak != null && ELEM_JA.TryGetValue(t.Weak, out var w) ? w : "なし";
                        string res = t.Resist != null ? "　耐性 " + (ELEM_JA.TryGetValue(t.Resist.Trim('[', ']'), out var rr) ? rr : "undefined") : "";
                        Log($"{t.Name}: HP {t.Hp}/{t.MHp}　弱点 {weak}{res}", 1200);
                        break;
                    }
                case "steal":
                    {
                        var t = LiveTarget(c.TargetEnemy); if (t == null) break;
                        if (R.Next() < 0.45 * mul)
                        {
                            if (R.Next() < 0.5) { long g = Math.Max(5, t.Gold * 2); S.Gold += g; Log($"{t.Name}から {g}G 盗んだ!"); }
                            else { var it = R.Pick(Region >= 5 ? new[] { "xgum", "fgel", "asaliva" } : new[] { "gum", "xgum", "gargle" }); S.AddItem(it); Log($"{t.Name}から {D.ItemName(it)}を 盗んだ!"); }
                        }
                        else Log("しかし 何も盗めなかった!");
                        break;
                    }
                case "phys":
                case "multi":
                    {
                        double atk = S.P(m, "atk") * Bmul(m.BufAtk);
                        int hits = s.Hits != null ? R.Rint(s.Hits[0], s.Hits[1]) : 1;
                        for (int h = 0; h < hits; h++)
                        {
                            List<Enemy> targets;
                            if (s.Tgt == "random") { var al = AliveE(); if (al.Count == 0) break; targets = new List<Enemy> { R.Pick(al) }; }
                            else targets = TE();
                            foreach (var e in targets)
                            {
                                if (!e.Alive) continue;
                                EvEnemy(BattleEventKind.Effect, e, text: "slash");
                                if (JsMath.Or(s.Ko, 0) != 0 && !e.Boss && R.Next() < s.Ko.Value * Math.Min(1.3, mul)) { Log($"{e.Name}を 一刀両断!", 300); e.Hp = 0; KillE(e); continue; }
                                DmgE(e, PhysCalc(atk, e.Df * Bmul(e.BufDef)) * JsMath.Or(s.Mul, 1) * mul);
                                if (s.St != null && e.Alive && R.Next() < JsMath.Or(s.Rate, 0.5) * (e.Boss ? 0.3 : 1)) { e.St.Set(s.St, 1); EvEnemy(BattleEventKind.EnemyStatus, e); Log($"{e.Name}は {StName(s.St)}状態に なった!", 320); }
                            }
                        }
                        break;
                    }
            }
        }

        void UseItem(BattleCommand c, PartyMember m, string nm, double mul)
        {
            if (!D.Items.TryGetValue(c.Id ?? "", out var it)) return;
            if (S.ItemCount(c.Id) <= 0) { Log($"{nm}は {it.Name}を 探したが みつからない!"); return; }
            S.AddItem(c.Id, -1); Log($"{nm}は {it.Name}を 使った!", 300);
            var t = c.TargetAlly ?? m;
            switch (it.Kind)
            {
                case "heal":
                    if (t.Hp <= 0) { Log("しかし 効果がなかった。"); return; }
                    HealA(t, JsMath.Or(it.Pw, 0) >= 9999 ? S.Mhp(t) : JsMath.Or(it.Pw, 0) * mul); break;
                case "mp":
                    if (t.Hp <= 0) return;
                    HealA(t, JsMath.Or(it.Pw, 0), true); break;
                case "elixir":
                    if (t.Hp <= 0) return;
                    t.Hp = S.Mhp(t); t.Mp = S.Mmp(t); EvActor(BattleEventKind.ActorHealed, t, text: "全回復"); Log($"{Nm(t)}の HPとMPが 全回復した!"); break;
                case "cure":
                    {
                        bool any = false; foreach (var k in it.Cure ?? new string[0]) if (t.St.Has(k)) { t.St.Remove(k); any = true; }
                        if (any) EvActor(BattleEventKind.ActorStatus, t);
                        Log(any ? $"{Nm(t)}の 状態異常が なおった!" : "しかし 何も起こらなかった。"); break;
                    }
                case "revive":
                    if (t.Hp > 0) { Log("しかし 何も起こらなかった。"); return; }
                    t.Hp = Math.Max(1, JsMath.RoundI(S.Mhp(t) * JsMath.Or(it.Ratio, 0))); t.St.Clear(); EvActor(BattleEventKind.ActorRevived, t); Log($"{Nm(t)}は 生き返った!"); break;
            }
        }

        static string StName(string st) => st != null && ST_NAME.TryGetValue(st, out var n) ? n : st;

        // ------------------------------------------------------------------
        //  敵の行動(414-455)
        // ------------------------------------------------------------------
        PartyMember PickPartyTarget() { var al = AliveM(); return al.Count > 0 ? R.Pick(al) : null; }   // 414

        /// <summary>415-422</summary>
        void HurtA(PartyMember m, double d, string el = null)
        {
            if (!string.IsNullOrEmpty(el)) d *= 1 - S.ResOf(m, el);
            if (m.Defend) d /= 2;
            int di = Math.Max(0, JsMath.RoundI(d));
            MaxHit = Math.Max(MaxHit, di);                                         // 424 BT.maxHit
            m.Hp = Math.Max(0, m.Hp - di);
            EvActor(BattleEventKind.ActorHit, m, di, el);
            Ev(new BattleEvent { Kind = BattleEventKind.Shake, Ms = 220 }); Ev(new BattleEvent { Kind = BattleEventKind.Flash, Color = "rgba(255,40,40,0.35)", Ms = 160 });
            Log(di > 0 ? $"{Nm(m)}は {di}のダメージを 受けた!" : $"{Nm(m)}は ひらりと 身をかわした!", 400);
            if (m.Hp <= 0) { m.St.Clear(); EvActor(BattleEventKind.ActorDown, m); Log($"{Nm(m)}は 倒れてしまった……", 500); }
            else if (di > 0 && m.St.Has("sleep") && R.Next() < 0.4) { m.St.Remove("sleep"); EvActor(BattleEventKind.ActorStatus, m); Log($"{Nm(m)}は 目をさました!", 300); }
        }

        EActDef EA(string id) => id != null && D.EActs.TryGetValue(id, out var a) ? a : D.EActs["atk"];
        static string FlashCol(string elem) => elem == "fire" ? "rgba(255,120,40,0.4)" : elem == "ice" ? "rgba(160,220,255,0.4)" : "rgba(255,255,160,0.4)";

        /// <summary>423-455</summary>
        void EnemyAct(Enemy e)
        {
            if (e.St.Has("sleep")) { if (R.Next() < 0.34) { e.St.Remove("sleep"); EvEnemy(BattleEventKind.EnemyStatus, e); Log($"{e.Name}は 目をさました!", 350); } else Log($"{e.Name}は 眠っている。", 300); return; }
            if (e.St.Has("paralyze")) { if (R.Next() < 0.4) { e.St.Remove("paralyze"); EvEnemy(BattleEventKind.EnemyStatus, e); Log($"{e.Name}の しびれが とれた。", 350); } else Log($"{e.Name}は しびれて 動けない!", 300); return; }
            string id = R.Pick(e.Def.Acts); var A = EA(id);
            if (A.Heal != null && e.Boss) { var alt = e.Def.Acts.Where(x => !(D.EActs.TryGetValue(x, out var q) && q.Heal != null)).ToList(); id = alt.Count > 0 ? R.Pick(alt) : "atk"; A = EA(id); }
            if (A.Heal != null && e.Hp > e.MHp * 0.55) { id = "atk"; A = EA("atk"); }
            if ((A.Spell != null || A.Heal != null) && e.St.Has("silence")) { id = "atk"; A = EA("atk"); }
            EvEnemy(BattleEventKind.EnemyAct, e);
            double mlM = 1 + e.Ml / 300; double atkE = e.Atk * Bmul(e.BufAtk);
            if (A.Flee) { if (R.Next() < 0.6) { e.Alive = false; EvEnemy(BattleEventKind.EnemyFled, e); Log($"{e.Name}は 逃げだした!"); return; } id = "atk"; A = EA("atk"); }
            if (A.Spell != null)
            {
                var s = D.Spells[A.Spell]; Log($"{e.Name}は {s.Name}を となえた!", 360);
                Ev(new BattleEvent { Kind = BattleEventKind.Flash, Color = FlashCol(s.Elem), Ms = 250 });
                var ts = (s.Tgt == "enemies" || s.Tgt == "group") ? AliveM() : new List<PartyMember> { PickPartyTarget() };
                foreach (var m in ts)
                {
                    if (m == null || m.Hp <= 0) continue;
                    double d = R.Rint(s.Pw[0], s.Pw[1]) * mlM * (s.Tgt == "enemies" ? 0.75 : s.Tgt == "group" ? 0.85 : 1) * (1 - Math.Min(0.4, S.P(m, "imm") / 600));
                    HurtA(m, d, s.Elem);
                }
                return;
            }
            if (A.Heal != null)
            {
                int v = JsMath.RoundI(R.Rint(A.Heal[0], A.Heal[1]) * mlM); int b = e.Hp; e.Hp = Math.Min(e.MHp, e.Hp + v);
                Log($"{e.Name}は {A.Msg ?? "回復した!"}", 300); EvEnemy(BattleEventKind.EnemyHealed, e, e.Hp - b);
                Log($"{e.Name}の HPが {e.Hp - b} 回復した!", 360); return;
            }
            if (A.Selfbuff != null) { e.SetBuf(A.Selfbuff, JsMath.Clamp(e.Buf(A.Selfbuff) + 1, -2, 2)); EvEnemy(BattleEventKind.EnemyStatus, e); Log($"{e.Name}は {A.Msg}", 420); return; }
            if (A.Breath != null)
            {
                Log($"{e.Name}は {A.Msg}", 360);
                Ev(new BattleEvent { Kind = BattleEventKind.Flash, Color = A.Elem == "ice" ? "rgba(160,220,255,0.45)" : "rgba(255,120,40,0.45)", Ms = 300 });
                foreach (var m in AliveM()) HurtA(m, R.Rint(A.Breath[0], A.Breath[1]) * mlM, A.Elem);
                return;
            }
            if (A.St != null && A.All)
            {
                Log($"{e.Name}は {A.Msg}", 380);
                foreach (var m in AliveM())
                {
                    if (R.Next() < JsMath.Or(A.Rate, 0) * (1 - Math.Min(0.5, S.P(m, "imm") / 400))) { m.St.Set(A.St, A.St == "silence" ? 3 : 1); EvActor(BattleEventKind.ActorStatus, m, text: StName(A.St)); Log($"{Nm(m)}は {StName(A.St)}状態に なった!", 360); }
                    else Log($"{Nm(m)}は 耐えた!", 280);
                }
                return;
            }
            if (A.St != null && JsMath.Or(A.Mul, 0) == 0)
            {
                var m = PickPartyTarget(); if (m == null) return;
                Log($"{e.Name}は {A.Msg}", 360);
                if (R.Next() < JsMath.Or(A.Rate, 0) * (1 - Math.Min(0.5, S.P(m, "imm") / 400))) { m.St.Set(A.St, 1); EvActor(BattleEventKind.ActorStatus, m, text: StName(A.St)); Log($"{Nm(m)}は {StName(A.St)}状態に なった!", 360); }
                else Log($"{Nm(m)}は 耐えた!", 280);
                return;
            }
            int hits = id == "double" ? 2 : 1;
            if (A.Msg != null) Log($"{e.Name}は {A.Msg}", 340); else Log($"{e.Name}の 攻撃!", 300);
            for (int h = 0; h < hits; h++)
            {
                var m = PickPartyTarget(); if (m == null) return;
                double d = PhysCalc(atkE, S.P(m, "def") * Bmul(m.BufDef)) * JsMath.Or(A.Mul, 1);
                if (id == "power") d = Math.Max(d, atkE * R.Rnd(0.5, 0.6));
                if (R.Next() < 0.04) { d = 0; }
                HurtA(m, d);
                if (A.Drain && d > 0 && !e.Boss) { e.Hp = Math.Min(e.MHp, e.Hp + JsMath.RoundI(d / 2)); EvEnemy(BattleEventKind.EnemyHealed, e); }
                if (A.St != null && m.Hp > 0 && R.Next() < JsMath.Or(A.Rate, 0.4)) { m.St.Set(A.St, 1); EvActor(BattleEventKind.ActorStatus, m, text: StName(A.St)); Log($"{Nm(m)}は {StName(A.St)}状態に なった!", 320); }
            }
        }

        // ------------------------------------------------------------------
        //  勝利(458-475)+ 控えの経験値(nakama.js 176-189)
        // ------------------------------------------------------------------
        public long WonExp { get; private set; }
        public long WonGold { get; private set; }
        public string WonItem { get; private set; }

        void Victory()
        {
            long exp = En.Sum(e => (long)e.Exp), gold = En.Sum(e => (long)e.Gold);
            WonExp = exp; WonGold = gold;
            S.Gold = Math.Min(BattleData.MAXP, S.Gold + gold); S.Battles++;
            ClearLog();
            Log($"{S.HeroName}たちの 勝利!", 600);
            Log($"経験値 {exp} と {gold}G を 手に入れた!", 700);
            foreach (var m in AliveM())
            {
                var r = S.GainExp(m, exp);
                if (r.Up)
                {
                    Ev(new BattleEvent { Kind = BattleEventKind.LevelUp, Member = m, Amount = r.Lv, HpAfter = m.Hp, MpAfter = m.Mp });
                    Log($"{Nm(m)}は レベル {r.Lv} に 上がった!", 700);
                    foreach (var l in r.Learned) Log($"{Nm(m)}は {l}を おぼえた!", 600);
                    Refresh();
                }
            }
            if (R.Next() < (Boss ? 1 : 0.1))
            {
                int tier = Math.Min(7, Region);
                var it = Boss ? R.Pick(new[] { "xgum", "fgel", "asaliva", "aed" }) : R.Pick(tier >= 4 ? new[] { "xgum", "asaliva", "fgel" } : new[] { "gum", "gum", "gargle", "xgum" });
                S.AddItem(it); WonItem = it; Log($"{D.ItemName(it)}を 手に入れた!", 700);
            }
            // nakama.js 338-343 / 1367-1372:絆・交流の 数え(乱数も ログも 使わない)
            S.CountWin(S.BattleM(), En, Region);
            // nakama.js 176-189:控え(5人目から)にも 経験値の 半分
            long half = exp / 2; var res = S.Members.Skip(4).Where(m => m.Hp > 0).ToList();
            if (half > 0 && res.Count > 0)
            {
                bool said = false;
                foreach (var m in res)
                {
                    var g = S.GainExp(m, half);
                    if (g.Up)
                    {
                        if (!said) { said = true; Log($"控えの 仲間も 経験値 {half} を 手に入れた。", 500); }
                        Log($"{Nm(m)}は レベル {g.Lv} に 上がった!", 600); foreach (var l in g.Learned) Log($"{Nm(m)}は {l}を おぼえた!", 500);
                    }
                }
            }
        }
    }
}
