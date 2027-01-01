// 戦闘の計算(TK js/battle.js の移植)。MonoBehaviour に依存しない。
//  使い方:
//    var bs = new BattleSystem(data, party, troop, new BattleOptions{ Region = 0 }, rng);
//    var step = bs.Start();                     // 「◯◯が あらわれた!」
//    while (bs.Result == BattleResult.None) {
//      if (bs.AskNeeded(mode)) bs.KtAnswer(ok, bet); // 叡智の問い(ターンに 1回)
//      var cmds = ...;                          // CommandableMembers() の 1人ずつに BattleCommand
//      step = bs.RunTurn(cmds);                 // または bs.TryEscape()
//    }
//  乱数を引く順番は TK と同じ(同じ乱数列なら 同じ ログ・同じ 結果になる。テストで照合)。
//  行番号は js/battle.js(ツクール版 174a249)に 合わせてある。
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
        /// <summary>叡智の問いを 出さない(回想。nakama.js quizNow の RC.on)</summary>
        public bool NoQuiz;
        /// <summary>門送りとの 一騎打ち(nakama.js RC.duel):4ターン目、槍は 必ず 喉当ての すき間を 抜ける</summary>
        public bool Duel;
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
        /// <summary>BT.mul(この ターンの 味方の 力。言霊を 放った 倍率)</summary>
        public double Mul = 1;
        public BattleResult Result { get; private set; }
        public bool Boss => Opt.Boss;
        public int Region => Opt.Region;

        BattleStep cur;

        static readonly Dictionary<string, string> ST_NAME = new Dictionary<string, string> { { "poison", "毒" }, { "sleep", "眠り" }, { "paralyze", "麻痺" }, { "silence", "沈黙" } };   // 7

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
        /// <summary>nakama.js 3352 pfName(セリフの 話し手)。BattleView が 入れる(null なら 括弧書き)</summary>
        public string PfName;
        static bool PfOf(PartyMember m) => m != null && m.Eq.TryGetValue("w", out var w) && w == PF;
        static bool GzOf(PartyMember m) => m != null && m.Eq.TryGetValue("w", out var w) && w == GZ;
        bool IsOpen(Enemy e) => Turn <= e.PoreUntil;
        public bool AnyHolyLock => En.Any(e => e.HolyLock);
        void SetupHolyLock()
        {
            foreach (var e in En) if (IsLock(D, e.Def)) { e.HolyLock = true; e.PoreUntil = -1; e.LockSeq = -1; }
            if (PfName == null)
            {
                var h = S.Members.FirstOrDefault(PfOf);
                PfName = h != null ? S.Name(h) : (S.Has("salt") ? S.Name(S.Member("salt")) : null);
            }
        }

        // ------------------------------------------------------------------
        //  敵を作る(mkEnemy + kinri.js 難易度の補正)
        // ------------------------------------------------------------------
        /// <param name="keep">幼いころの 森と 裏の 迷宮:経験値と お金は 前の 量の まま(TK KIN.keep。r=9 も 同じ)</param>
        public static Enemy MkEnemy(BattleData D, MonsterDef def, int? r, string diffKey = null, bool keep = false)
        {
            var d = def;
            if (r == 9) { d = def.Clone(); d.Ml = JsMath.Or(def.Ml, 50) + (def.Boss ? 0 : 30); }
            var st = D.MonStats(d);
            var e = new Enemy
            {
                Def = d, Name = d.Name, Hp = st.Hp, MHp = st.Hp, Mp = st.Mp * (d.Boss ? 3 : 1), Atk = st.Atk, Df = st.Def, Spd = st.Spd, Exp = st.Exp, Gold = st.Gold, Ml = st.Ml,
                Boss = d.Boss, Metal = d.Metal, Weak = d.Weak, Resist = d.Resist, R = r, Keep = keep
            };
            var df = D.Diff(diffKey);
            StatFix fx = null;
            if (e.Boss) D.BossFix.TryGetValue(e.Name ?? "", out fx);
            else if (r.HasValue) D.RegFix.TryGetValue(r.Value, out fx);
            fx = fx ?? new StatFix();
            double hm = (e.Boss ? df.Bhp : df.Ehp) * JsMath.Or(fx.Hp, 1), am = (e.Boss ? df.Batk : df.Eatk) * JsMath.Or(fx.Atk, 1);
            if (!e.Metal) { e.Hp = e.MHp = Math.Max(1, JsMath.RoundI(e.MHp * hm)); }
            e.Atk = Math.Max(1, JsMath.RoundI(e.Atk * am));
            if (e.Boss) e.MagM = JsMath.Or(fx.Mag, 1) * df.Batk / 0.92;              // ボスの 息・魔法
            double ml = e.Metal ? (!r.HasValue ? 10 : 3 + 6 * Math.Min(8, Math.Max(0, r.Value))) : JsMath.Or(e.Ml, 1);
            double pr = r.HasValue && D.PaceR.TryGetValue(r.Value, out var a) ? JsMath.Or(a, 1) : 1, gr = r.HasValue && D.GoldR.TryGetValue(r.Value, out var b) ? JsMath.Or(b, 1) : 1;
            double kp = keep || r == 9 ? (e.Boss ? 1 : 1.4 / D.Pace) * (diffKey == "ronin" ? 1.25 : 1) : 1;
            e.Exp = Math.Max(1, JsMath.RoundI(e.Exp * D.ExpCurve(ml) * df.Exp * kp * (e.Boss ? 1 : D.Pace * pr)));
            e.Gold = JsMath.RoundI(e.Gold * df.Gold * kp * (e.Boss ? 1 : D.Pace * gr));
            return e;
        }

        // 役割の ある 隊(魔境・魔城)。[名前, 役割, HPの倍率, 溜の 技]
        struct SquadMan { public string N, Role, Act; public double Hp; }
        static SquadMan SM(string n, string role, double hp, string act = null) => new SquadMan { N = n, Role = role, Hp = hp, Act = act };
        static readonly SquadMan[][] SQUAD7 = {
            new[] { SM("デスナイト", "盾", 2.4), SM("ダークメイジ", "癒", 2.3), SM("ダークメイジ", "", 2.2) },
            new[] { SM("ブラックドラゴン", "溜", 3.2, "breathFire3"), SM("デーモンバット", "", 2), SM("デーモンバット", "", 2) },
            new[] { SM("ミノタウロス", "溜", 3.6, "quake"), SM("ヴァンパイア", "", 2), SM("ヴァンパイア", "", 2) } };
        static readonly SquadMan[][] SQUAD8 = {
            new[] { SM("ガーディアン", "盾", 2.1), SM("メイジロード", "癒", 2.1), SM("デスアイ", "", 2) },
            new[] { SM("ドラゴンロード", "溜", 2.3, "breathFire3"), SM("ガーディアン", "盾", 1.7) },
            new[] { SM("アークデーモン", "溜", 2.4, "power"), SM("ガーディアン", "盾", 1.6), SM("カオスゼリー", "", 1.8) } };
        const double SQUAD_P = 0.4, SQUAD_MP = 0.1;
        static List<Enemy> MakeSquad(BattleData D, int r, IBattleRandom R, string diffKey)
        {
            var list = new List<Enemy>(); bool ok = true;
            foreach (var x in R.Pick(r == 7 ? SQUAD7 : SQUAD8))
            {
                var d0 = D.Monsters.FirstOrDefault(m => m.Name == x.N); if (d0 == null) { ok = false; continue; }
                var d = d0;
                if (x.Role == "盾") { d = d0.Clone(); d.Acts = new[] { "cover", "cover", "atk", "power" }; }
                else if (x.Role == "癒") { d = d0.Clone(); d.Acts = new[] { "fussoraE", "fussoraE" }.Concat(d0.Acts.Where(a => a != "fussoraE" && a != "mageStorm")).ToArray(); }
                var e = MkEnemy(D, d, r, diffKey); e.Hp = e.MHp = JsMath.RoundI(e.MHp * x.Hp); e.Role = x.Role; e.Open = x.Act;
                if (x.Role != "") e.Exp = JsMath.RoundI(e.Exp * 1.3);
                list.Add(e);
            }
            return ok ? list : null;
        }

        /// <summary>味方 全員に 届く 技を 持つか(isAoeAct)</summary>
        static bool IsAoeAct(BattleData D, string id) =>
            id != null && D.EActs.TryGetValue(id, out var A) && (A.Breath != null || A.Pall || (A.Spell != null && D.Spells[A.Spell].Tgt != "enemy"));

        /// <summary>いちばん 最近 MakeTroop が 作った 隊。World は 名前だけを EncounterRequest に 入れるので、TroopFactory が 同じ 並びなら 役割ごと 使う</summary>
        public static List<Enemy> LastPrepared; public static int LastPreparedRegion; public static string LastPreparedDiff;
        /// <summary>討伐の 依頼で いま 探している 魔物の 名前(地方 r の もの。依頼の 並び順)。物語が 入れる</summary>
        public static Func<int, IEnumerable<string>> HuntTargets;

        /// <summary>makeTroop(ふつうの フィールド/ダンジョン)+ nakama.js 7462 討伐の 依頼の 目当て</summary>
        public static List<Enemy> MakeTroop(BattleData D, BattleParty party, int r, IBattleRandom R, string diffKey = null)
        {
            var list = MakeTroopInner(D, party, r, R, diffKey);
            if (HuntTargets != null && list.Count > 0)
            {
                IEnumerable<string> hunt = null; try { hunt = HuntTargets(r); } catch (Exception ex) { UnityEngine.Debug.LogWarning("[Battle] HuntTargets: " + ex.Message); }
                foreach (var n in hunt ?? new string[0])
                {
                    var d = D.Monsters.FirstOrDefault(m => m.Name == n);
                    if (d == null || d.Reg != r || list.Any(e => e.Name == d.Name) || R.Next() > 0.6) continue;
                    int i = list.FindIndex(e => !e.Metal && !e.Boss); if (i >= 0) list[i] = MkEnemy(D, d, r, diffKey);
                    if (list.Count > 1 && !list[1].Metal && R.Next() < 0.5) list[1] = MkEnemy(D, d, r, diffKey);
                    break;
                }
            }
            LastPrepared = list; LastPreparedRegion = r; LastPreparedDiff = diffKey;
            return list;
        }
        static List<Enemy> MakeTroopInner(BattleData D, BattleParty party, int r, IBattleRandom R, string diffKey)
        {
            if (r >= 7 && r <= 9 && R.Next() < SQUAD_P) { var q = MakeSquad(D, r, R, diffKey); if (q != null) return q; }
            int reg = r >= 9 ? 8 : r;
            var pool = D.Monsters.Where(m => m.Reg == reg).ToList();
            double lv = party != null ? party.AvgLv() : 99;
            var easy = pool.Where(m => m.Ml <= lv + 3).ToList(); if (easy.Count > 0 && r <= 1) pool = easy;
            int nmax = r == 0 ? (lv < 3 ? 2 : 3) : r <= 2 ? 3 : 4;
            List<MonsterDef> defs = null;
            var forms = (D.Forms.TryGetValue(reg, out var fs) ? fs : new List<string[]>()).Select(f => f.Select(n => pool.FirstOrDefault(m => m.Name == n)).ToList()).Where(f => f.All(x => x != null) && f.Count <= nmax).ToList();
            if (forms.Count > 0 && R.Next() < 0.3) defs = R.Pick(forms);
            if (defs == null)
            {
                int n = R.Rint(1, nmax); var sh = R.Shuffle(pool.ToList()); var kinds = sh.Take(R.Rint(1, 2)).ToList();
                defs = new List<MonsterDef>(); for (int i = 0; i < n; i++) defs.Add(R.Pick(kinds));
            }
            // 魔城・塔:全体技の 使い手は 1隊に 1体まで
            if (reg == 8)
            {
                var calm = pool.Where(m => !m.Acts.Any(a => IsAoeAct(D, a))).ToList(); int aoe = 0;
                if (calm.Count > 0) defs = defs.Select(d => d.Acts.Any(a => IsAoeAct(D, a)) && ++aoe > 1 ? R.Pick(calm) : d).ToList();
            }
            var list = defs.Select(d => MkEnemy(D, d, r, diffKey)).ToList();
            if (r >= 1 && D.Rare != null && R.Next() < 1.0 / 32) list[list.Count - 1] = MkEnemy(D, D.Rare, r, diffKey);
            return list;
        }

        // ------------------------------------------------------------------
        //  小道具
        // ------------------------------------------------------------------
        static double Bmul(int s) => 1 + 0.25 * JsMath.Clamp(s, -2, 2);
        public List<Enemy> AliveE() => En.Where(e => e.Alive).ToList();
        List<PartyMember> AliveM() => S.AliveM();
        List<PartyMember> BattleM() => S.BattleM();
        string Nm(PartyMember m) => S.Name(m);
        static readonly Dictionary<string, string> ELN = new Dictionary<string, string> { { "fire", "炎" }, { "ice", "氷" }, { "thunder", "雷" }, { "light", "光" }, { "dark", "闇" } };
        /// <summary>属性の 字(炎・氷・雷・光・闇)。無ければ null。",": いくつか ある ときは 先頭</summary>
        public static string ElemName(string el) => el != null && ELN.TryGetValue(el.Split(',')[0], out var n) ? n : null;
        static bool HasEl(string list, string el) => list != null && (list == el || list.Split(',').Contains(el));

        void Ev(BattleEvent e) { if (cur == null) return; e.PartyMarks = BattleM().Select(ActorMarkOf).ToArray(); cur.Events.Add(e); }
        void Log(string text, int ms = 520) => Ev(new BattleEvent { Kind = BattleEventKind.Log, Text = text, Ms = ms });   // blog
        void ClearLog() => Ev(new BattleEvent { Kind = BattleEventKind.ClearLog });
        void Se(string name) => Ev(new BattleEvent { Kind = BattleEventKind.Se, Text = name });
        void Wt(int ms) => Ev(new BattleEvent { Kind = BattleEventKind.Wait, Ms = ms });
        /// <summary>playAnim(敵)。ms = その あとの wait</summary>
        void Anim(Enemy e, string name, int ms = 0, float scale = 1, string fx = null, string elem = null) => Ev(new BattleEvent { Kind = BattleEventKind.Anim, Enemy = e, Text = name, Ms = ms, Scale = scale, Fx = fx, Elem = elem });
        /// <summary>actorAnim(味方)</summary>
        void Anim(PartyMember m, string name) => Ev(new BattleEvent { Kind = BattleEventKind.Anim, Member = m, Text = name, Scale = BattleAnims.ActorScale });
        void Flash(string css, int ms) => Ev(new BattleEvent { Kind = BattleEventKind.Flash, Color = css, Ms = ms });
        void Shake(int ms) => Ev(new BattleEvent { Kind = BattleEventKind.Shake, Ms = ms });
        void PopE(Enemy e, string t, string col) => Ev(new BattleEvent { Kind = BattleEventKind.Pop, Enemy = e, Text = t, Color = col });
        void PopA(PartyMember m, string t) => Ev(new BattleEvent { Kind = BattleEventKind.Pop, Member = m, Text = t });
        static readonly Dictionary<string, string> ST_ICON = new Dictionary<string, string> { { "poison", "毒" }, { "sleep", "Zz" }, { "paralyze", "痺" }, { "silence", "黙" } };
        /// <summary>refreshStatus / stMarks の 中身(状態の字・強化の矢印・盾/分身/癒/見切/捕)。bs が 無い ときは 盾と 捕を 出さない</summary>
        public static string StatusText(PartyMember m, BattleSystem bs = null)
        {
            var s = string.Concat(m.St.Active.Select(k => ST_ICON.TryGetValue(k, out var i) ? i : k));
            if (m.BufAtk != 0) s += m.BufAtk > 0 ? "攻↑" : "攻↓";
            if (m.BufDef != 0) s += m.BufDef > 0 ? "防↑" : "防↓";
            if (bs != null && m.Wall >= bs.Turn) s += "盾";
            if (m.Dodge > 0) s += "分身" + m.Dodge;
            if (m.Regen > 0) s += "癒";
            if (m.Edge) s += "見切";
            if (bs != null && bs.HeldOf(m) != null) s += "捕";
            return s;
        }
        void Refresh()
        {
            var b = BattleM();
            Ev(new BattleEvent
            {
                Kind = BattleEventKind.Refresh, Party = b.ToArray(), PartyHp = b.Select(m => m.Hp).ToArray(), PartyMp = b.Select(m => m.Mp).ToArray(), PartyMhp = b.Select(m => S.Mhp(m)).ToArray(), PartyMmp = b.Select(m => S.Mmp(m)).ToArray(), PartyStatus = b.Select(m => StatusText(m, this)).ToArray(),
                HpHidden = HpHidden, Marks = En.Select(MarkOf).ToArray()
            });
        }
        /// <summary>仲間の 印(battle.js drawAllyMarks):1 糸 / 2 影に 捕まった 輪、3 仁王立ちの 弧、0 なし</summary>
        public int ActorMarkOf(PartyMember m) { var h = HeldOf(m); return h != null ? (h.Kind == "web" ? 1 : 2) : m.Wall >= Turn ? 3 : 0; }
        /// <summary>敵の 上の 印(drawMarks)。見た目は この 写しを 使う(BattleSystem は 先の 状態まで 進んでいる)</summary>
        public EnemyMark MarkOf(Enemy e) => new EnemyMark
        {
            Enemy = e, Alive = e.Alive, Hp = e.Hp, Armor = e.Armor >= Turn, Shell = e.Shell, Guard = e.Stance >= Turn || e.Cover >= Turn, Eye = e.Eye, Bones = e.Bones != 0, Burnt = e.Burnt,
            Charge = e.Charge != null, ChargeElem = e.Charge == null ? null : EA0(e.Charge.Id).Elem ?? (EA0(e.Charge.Id).Spell != null ? D.Spells[EA0(e.Charge.Id).Spell].Elem : null),
            Status = string.Concat(e.St.Active.Select(k => ST_ICON.TryGetValue(k, out var i) ? i : k))
        };
        void EvActor(BattleEventKind k, PartyMember m, int amount = 0, string elem = null, bool mp = false, string text = null) =>
            Ev(new BattleEvent { Kind = k, Member = m, Amount = amount, Elem = elem, Mp = mp, Text = text, HpAfter = m.Hp, MpAfter = m.Mp, MhpAfter = S.Mhp(m), MmpAfter = S.Mmp(m), StatusAfter = StatusText(m, this) });
        void EvEnemy(BattleEventKind k, Enemy e, int amount = 0, bool crit = false, string text = null, string elem = null) =>
            Ev(new BattleEvent { Kind = k, Enemy = e, Amount = amount, Crit = crit, Text = text, Elem = elem, HpAfter = e.Hp, MpAfter = e.Mp, Asleep = e.Alive && e.St.Has("sleep") });

        BattleStep Begin() { cur = new BattleStep(); return cur; }
        BattleStep End(BattleStep s) { s.Result = Result; cur = null; return s; }

        // ------------------------------------------------------------------
        //  開始
        // ------------------------------------------------------------------
        List<string> order0;      // battle() の ord(入れ替えた 並びは 戦いが 終わると もどる)
        public BattleStep Start()
        {
            var s = Begin();
            Turn = 0; EscTry = 0; Result = BattleResult.None; Mul = 1;
            MaxHit = 0; Resv.Clear();
            Kt = KtN = lure = 0; KtHold = false; KtBad = 1; askT = tipT = tipN = 0; SwapT = 0; ent.Clear(); held = null; numbE = null; hk = null; rel = false; edge.Clear(); spT = -1; q = null;
            foreach (var m in S.Members) m.ResetBattle();
            order0 = S.Members.Select(m => m.Id).ToList();
            NameEnemies();
            var names = new List<string>(); var seen = new Dictionary<string, int>();
            foreach (var e in En) { if (!seen.ContainsKey(e.Def.Name)) { seen[e.Def.Name] = 0; names.Add(e.Def.Name); } seen[e.Def.Name]++; }
            Refresh();
            Log(string.Join("、", names.Select(n => n + (seen[n] > 1 ? $"×{seen[n]}" : ""))) + (Boss ? " が 立ちはだかった!" : " が あらわれた!"), 800);
            BossInit();
            NextTurn();
            return End(s);
        }

        /// <summary>battle() の ループの 頭:ターンを 進め、盾役と 予兆を 命令の 間も 見せておく。
        /// TK と 同じく、命令を 選ぶ あいだ Turn は もう その ターンの 番号</summary>
        void NextTurn()
        {
            Turn++; ClearLog();
            foreach (var e in AliveE()) if (e.Role == "盾" && e.Cover >= Turn && !e.St.Has("sleep") && !e.St.Has("paralyze") && AliveE().Count > 1) Log($"{e.Name}が 大盾で 仲間を かくしている!", 1);
            foreach (var e in AliveE()) if (e.Charge != null && e.Charge.Txt != "") { Log(e.Charge.Txt, 1); if (e.Charge.Hint != "") Log(e.Charge.Hint, 1); }
            Refresh();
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
        /// <summary>命令できる人(HP>0・眠り/麻痺でない・捕まっていない・この ターンに 入ったばかりで ない)</summary>
        public bool CanAct(PartyMember m) => Awake(m) && m.EntTurn != Turn;
        bool Awake(PartyMember m) => m.Hp > 0 && !m.St.Has("sleep") && !m.St.Has("paralyze") && HeldOf(m) == null;
        public List<PartyMember> CommandableMembers() => BattleM().Where(CanAct).ToList();
        /// <summary>inputPhase:だれも 動けず、入れ替えも できない ときは 命令を 聞かない</summary>
        public bool NobodyCanAct => !SwapOk && !BattleM().Any(Awake);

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
        /// <summary>自動戦闘(UI が無いとき):行動できる全員が いちばん前の敵を こうげき。</summary>
        public List<BattleCommand> AutoCommands()
        {
            var t = AliveE().FirstOrDefault();
            return ManualMembers().Select(m => BattleCommand.Attack(m, t)).ToList();   // 作戦の 人は WithAutos で 足す
        }

        // ------------------------------------------------------------------
        //  1ターン
        // ------------------------------------------------------------------
        /// <summary>コマンドを実行する。言霊は その前に AskNeeded / KtAnswer / KtHold で 決めておく。</summary>
        public BattleStep RunTurn(List<BattleCommand> cmds)
        {
            if (Result != BattleResult.None) return new BattleStep { Result = Result };
            if (AliveE().Count == 0) cmds = new List<BattleCommand>();          // 入れ替えの 一芸で 骨が 眠った ときなど
            else if (NobodyCanAct) { KtHold = true; cmds = new List<BattleCommand>(); }
            else { cmds = WithAutos(cmds); foreach (var m in BattleM()) m.Defend = false; }
            var s = Begin();
            ClearLog(); Mul = KtFire(); KtShow();
            Finish(ActionPhase(cmds, false));
            return End(s);
        }

        public BattleStep TryEscape()
        {
            if (Result != BattleResult.None) return new BattleStep { Result = Result };
            var s = Begin();
            ClearLog();
            Log($"{S.HeroName}たちは 逃げだした!");
            if (Boss || Opt.NoEscape) { Log("しかし まわりこまれてしまった!"); Finish(ActionPhase(new List<BattleCommand>(), false)); return End(s); }
            var am = AliveM(); var ae = AliveE();
            double pS = am.Sum(m => S.P(m, "spd")) / Math.Max(1, am.Count), eS = ae.Sum(e => (double)e.Spd) / Math.Max(1, ae.Count);
            // 逃げやすさ:難しい 難易度でも 4割は 下回らない
            if (R.Next() < Math.Max(0.4, 0.45 + Diff.Esc + (pS - eS) / 120) + EscTry * 0.15 || ae.All(e => e.Metal)) { Finish(BattleResult.Escape); return End(s); }
            EscTry++; Log("しかし まわりこまれてしまった!");
            Finish(ActionPhase(new List<BattleCommand>(), true));
            return End(s);
        }

        /// <summary>結果が出たあと。まだ 続くなら 次の ターンへ</summary>
        void Finish(BattleResult r)
        {
            if (r == BattleResult.None) { NextTurn(); return; }
            Result = r; held = null; numbE = null;
            foreach (var m in S.Members) { m.St.Clear(); m.Defend = false; }
            Refresh();
            if (r == BattleResult.Win) Victory();
            else if (r == BattleResult.Lose) Log($"{S.HeroName}たちは 全滅してしまった……", 1200);
            if (order0 != null && S.Members.Count == order0.Count && order0.All(S.Has))
            {
                var l = order0.Select(id => S.Members.First(m => m.Id == id)).ToList(); S.Members.Clear(); S.Members.AddRange(l);
            }
            foreach (var m in S.Members) m.ResetBattle();
            Ev(new BattleEvent { Kind = BattleEventKind.Result, Text = r == BattleResult.Win ? "win" : r == BattleResult.Lose ? "lose" : "escape" });
        }

        /// <summary>nakama.js 5595-5601:四ターン目の 結び(必ず 負ける)</summary>
        BattleResult DuelEnd()
        {
            var m = AliveM().FirstOrDefault() ?? S.Members[0]; ClearLog();
            Log("兜の 騎士は、左足を 半歩 引いた。", 900); Log("……教えた とおりの、構え だった。", 1000);
            Se("damage"); Ev(new BattleEvent { Kind = BattleEventKind.Shake, Ms = 500 }); Ev(new BattleEvent { Kind = BattleEventKind.Flash, Color = "rgba(255,255,255,1)", Ms = 260 });
            m.Hp = 0; Ev(new BattleEvent { Kind = BattleEventKind.ActorHit, Member = m, Amount = 999, HpAfter = 0, MpAfter = m.Mp }); Ev(new BattleEvent { Kind = BattleEventKind.ActorDown, Member = m, HpAfter = 0, MpAfter = m.Mp });
            Refresh(); Log("槍が、喉当ての すき間を 抜けた。", 1400);
            return BattleResult.Lose;
        }

        // ------------------------------------------------------------------
        //  実行(actionPhase)
        // ------------------------------------------------------------------
        sealed class Act { public bool Enemy, Extra; public Enemy E; public PartyMember M; public BattleCommand Cmd; public double Sp; }
        List<Act> q;             // BT.q(まだ 動いていない 順番)

        BattleResult ActionPhase(List<BattleCommand> cmds, bool half)
        {
            if (Opt.Duel && Turn >= 4) return DuelEnd();
            // nakama.js 膜が 閉じる
            foreach (var e in AliveE()) if (e.HolyLock && e.PoreUntil >= 0 && e.PoreUntil == Turn - 1) { ClearLog(); Log($"{e.Name}の 膜が、ふたたび 閉じた……!", 520); EvEnemy(BattleEventKind.EnemyStatus, e); }
            BossInit(); KtCut();
            var acts = new List<Act>();
            double First(BattleCommand c) => c.Type == BattleCommandType.Defend ? 9999 : c.Type == BattleCommandType.Skill && D.Skills.TryGetValue(c.Id ?? "", out var fs) && fs.First ? 9000 : 0;
            foreach (var c in cmds) acts.Add(new Act { M = c.Actor, Cmd = c, Sp = S.P(c.Actor, "spd") * R.Rnd(0.75, 1.25) + First(c) });
            foreach (var m in BattleM()) if (m.Hp > 0 && !cmds.Any(c => c.Actor == m)) acts.Add(new Act { M = m, Cmd = new BattleCommand { Type = BattleCommandType.None, Actor = m }, Sp = S.P(m, "spd") * R.Rnd(0.75, 1.25) });
            var foes = AliveE(); if (half && foes.Count > 1) foes = R.Shuffle(foes.ToList()).Take((int)Math.Ceiling(foes.Count / 2.0)).ToList();   // 逃げそこねても、襲ってくるのは 半分
            foreach (var e in foes)
            {
                double dbl = !e.Boss || e.Charge != null || half ? 0 : e.Def.Ai?.Dbl != null ? e.Def.Ai.Dbl.Value : e.Ml >= 30 ? 0.5 : 0;
                acts.Add(new Act { Enemy = true, E = e, Sp = e.Spd * R.Rnd(0.75, 1.25) });
                if (R.Next() < dbl) acts.Add(new Act { Enemy = true, E = e, Extra = true, Sp = e.Spd * R.Rnd(0.75, 1.25) - 50 });
            }
            q = acts.OrderByDescending(a => a.Sp).ToList();   // JS の sort は安定。LINQ の OrderBy も安定
            while (q.Count > 0)
            {
                var a = q[0]; q.RemoveAt(0);
                ClearLog();
                if (a.Enemy) { if (!a.E.Alive) continue; EnemyAct(a.E, a.Extra); }
                else { if (a.M.Hp <= 0) continue; if (a.Cmd.Type == BattleCommandType.None) StatusSkip(a.M); else PartyAct(a.Cmd); }
                Refresh();
                if (AliveE().Count == 0) return BattleResult.Win;
                if (AliveM().Count == 0 && !ReserveIn()) return BattleResult.Lose;
            }
            // ターン終わり:毒・沈黙・捕縛・強化の 残り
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
                if (e.St.Has("poison") && e.Bones == 0)
                {
                    int n = Math.Min(3, e.St.Get("poison")); int d = Math.Max(1, (int)Math.Floor(e.Boss ? e.MHp / 50.0 * n : e.MHp / 14.0 * n));
                    e.Hp -= d; EvEnemy(BattleEventKind.EnemyHit, e, d); Log($"{e.Name}は 毒で {d}のダメージ!", 380); if (e.Hp <= 0) KillE(e);
                }
                if (e.St.Has("silence")) { int v = e.St.Get("silence") - 1; e.St.Set("silence", v); if (v <= 0) e.St.Remove("silence"); }
            }
            if (AliveE().Count > 0 && AliveM().Count > 0) TurnEnd();
            Refresh();
            if (AliveE().Count == 0) return BattleResult.Win;
            if (AliveM().Count == 0 && !ReserveIn()) return BattleResult.Lose;
            return BattleResult.None;
        }

        /// <summary>316-319</summary>
        void StatusSkip(PartyMember m)
        {
            var h = HeldOf(m); if (h != null) { Log($"{Nm(m)}は {(h.Kind == "web" ? "糸" : "影")}に からめとられて 動けない!", 400); return; }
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
        /// <summary>elemMul:弱点 2倍・耐性 半分</summary>
        public static double ElemMul(Enemy e, string el) => string.IsNullOrEmpty(el) ? 1 : HasEl(e.Weak, el) ? 2 : HasEl(e.Resist, el) ? 0.5 : 1;
        /// <summary>eqElMul:刃に やどる 属性は 呪文ほど 極端では ない</summary>
        static double EqElMul(Enemy e, string el) { double k = ElemMul(e, el); return k > 1 ? 1.5 : k < 1 ? 0.6 : 1; }
        double WDf(PartyMember m, Enemy e) => e.Df * Bmul(e.BufDef) * (S.HasTr(m, "pierce") ? 0.5 : 1);

        void KillE(Enemy e)
        {
            // nakama.js 蝕の 膜
            if (e.HolyLock && !gz)
            {
                e.Hp = 1; e.Alive = true;
                EvEnemy(BattleEventKind.EnemyHealed, e, 0);
                if (e.LockSeq != seq)
                {
                    e.LockSeq = seq;
                    Log($"しかし {e.Name}は 崩れない! 黒い 膿が 傷口を ふさいでいく……", 700);
                    if (e.HintT == int.MinValue || Turn - e.HintT >= 3)   // とどめを 待つ あいだ、3ターンごとに
                    {
                        e.HintT = Turn;
                        var up = AliveM(); var who = up.FirstOrDefault(PfOf) ?? up.FirstOrDefault(m => m.Id != "hero");
                        string msg = !IsOpen(e) ? "パーフォリンで 膜を 開いて、グランザイムで とどめを!" : up.Any(GzOf) ? "いまだ! グランザイムで、内側から!" : "グランザイムの 持ち主を 起こして!";
                        Log(who != null ? $"{Nm(who)}「{msg}」" : $"({msg})", 900);
                    }
                }
                return;
            }
            if (e.HolyLock) Log("聖剣グランザイムが、膜の 内へ 届いた!\n蝕が 内側から、静かに ほどけていく……", 900);
            if (DeathHook(e)) return;
            e.Charge = null;
            e.Alive = false; e.Hp = 0; S.Kills++; Se(e.Boss ? "bossCollapse" : "collapse");
            EvEnemy(BattleEventKind.EnemyKilled, e);
            Log(e.Part != null ? $"{e.Name}を 切りおとした!" : $"{e.Name}を たおした!", 420);
            AfterKill(e);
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
                    EvEnemy(BattleEventKind.Effect, e, text: "burst", elem: "pore"); PopE(e, "穿孔", "#bfe8ff"); Se("magic");
                    if (!was) Log($"聖杖パーフォリンが {e.Name}の 膜に 穴を うがった!", 520);
                }
                if (!IsOpen(e) && !PfOf(a))
                {
                    d = d * 0.12;
                    if (e.AbsSeq != seq) { e.AbsSeq = seq; Log("黒い 膜が、衝撃を 呑みこんだ……!", 300); }
                }
                gz = GzOf(a) && IsOpen(e);
                if (gz && d > 0 && e.Hp - d <= 0) { Se("holy"); EvEnemy(BattleEventKind.Effect, e, text: "burst", elem: "holy"); }
                DmgEInner(e, d, crit);
            }
            finally { gz = false; }
        }

        void DmgEInner(Enemy e, double d, bool crit)
        {
            if (e.Metal) d = Math.Min(d, R.Next() < 0.4 ? 1 : 0);
            var dh = DmgHook(e, d); if (dh == null) return;
            int di = Math.Max(0, JsMath.RoundI(GateDmg(e, dh.Value))); e.Hp -= di;
            Se(crit ? "crit" : di > 0 ? "hit" : "miss"); EvEnemy(BattleEventKind.EnemyHit, e, di, crit);
            if (crit) Log("会心の一撃!", 300);
            Log(di > 0 ? $"{e.Name}に {di}のダメージ!" : $"{e.Name}に ダメージを あたえられない!", 380);
            if (di > 0) HeldHit(e, di);
            if (e.Hp > 0 && e.Alive && e.Boss && e.Phase >= 0 && e.Def.Ai != null && e.Bones == 0) { int k = PhaseOf(e); if (k > e.Phase) PhaseUp(e, e.Phase + 1); }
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
            int b = m.Hp; m.Hp = Math.Min(S.Mhp(m), m.Hp + JsMath.RoundI(amt)); EvActor(BattleEventKind.ActorHealed, m, m.Hp - b); Se("heal"); Anim(m, "Cure1");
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
            if (HeldOf(m) != null) { StatusSkip(m); return; }
            // 作戦:順番が 来た ときに 決める / 道具の 取り置きを 返す
            if (c.Type == BattleCommandType.Auto) { if (m.St.Has("sleep") || m.St.Has("paralyze")) { StatusSkip(m); return; } c = TacDecide(m); }
            else if (c.Type == BattleCommandType.Item && c.Id != null && Resv.TryGetValue(c.Id, out var rv) && rv != 0) Resv[c.Id] = rv - 1;
            hk = null;
            if (m.St.Has("sleep") || m.St.Has("paralyze")) { StatusSkip(m); return; }
            if (m.Edge)
            {
                string k0 = c.Type == BattleCommandType.Attack ? "phys" : c.Type == BattleCommandType.Item ? (D.Items.TryGetValue(c.Id ?? "", out var i0) ? i0.Kind : null)
                    : c.Type == BattleCommandType.Skill ? (D.Skills.TryGetValue(c.Id ?? "", out var s0) ? s0.Kind : null) : c.Type == BattleCommandType.Spell ? (D.Spells.TryGetValue(c.Id ?? "", out var s1) ? s1.Kind : null) : null;
                if (k0 == "phys" || k0 == "multi" || k0 == "dmg" || k0 == "heal" || k0 == "healp") { m.Edge = false; mul += EDGE - 1; }
            }
            EvActor(BattleEventKind.ActorAct, m, text: c.Type.ToString().ToLowerInvariant());
            if (c.Type == BattleCommandType.Defend)
            {
                m.Defend = true; bool bul = S.HasTr(m, "bulwark"); if (bul) m.Wall = Turn;
                if (S.HasTr(m, "calm")) MpUp(m, 0.08);
                Log(bul ? $"{nm}は 仲間を 背に かばい、身を 守っている。" : $"{nm}は 身を守っている。", 360); return;
            }
            if (c.Type == BattleCommandType.Attack)
            {
                var t = LiveTarget(c.TargetEnemy); if (t == null) return;
                Log($"{nm}の 攻撃!", 260); t = CoverFor(t); hk = new Hook { M = m, Kind = "phys" }; Se("sword"); Anim(t, BattleAnims.Attack(m.Id), 160, 1, "slash");
                bool crit = R.Next() < (S.HasTr(m, "keen") ? 0.24 : 0.06);
                string el = S.EqEl(m); int n = S.HasTr(m, "dbl") ? 2 : 1; hk.El = el;
                for (int h = 0; h < n && t.Alive && m.Hp > 0; h++)
                {
                    if (h > 0) { Se("sword"); Anim(t, BattleAnims.Attack(m.Id), 120, 1, "slash"); }
                    double atk = S.P(m, "atk") * Bmul(m.BufAtk);
                    double d = PhysCalc(atk, WDf(m, t)) * mul * (n > 1 ? 0.65 : 1) * EqElMul(t, el); if (crit) d = Math.Max(d, atk * 0.9 * mul);
                    if (el != null && h == 0) WeakHit(t, el);
                    DmgE(t, d, crit && h == 0);
                }
                if (S.HasTr(m, "venom") && t.Alive && t.Bones == 0 && !t.Metal && R.Next() < (t.Boss ? 0.15 : 0.35)) { t.St.Set("poison", Math.Min(3, t.St.Get("poison") + 1)); EvEnemy(BattleEventKind.EnemyStatus, t); Log($"{t.Name}に 刃の 毒が まわった!", 300); }
                if (S.HasTr(m, "sip")) MpUp(m, 0.05);
                return;
            }
            if (c.Type == BattleCommandType.Item) { UseItem(c, m, nm, mul); return; }

            var s = c.Type == BattleCommandType.Skill ? (D.Skills.TryGetValue(c.Id ?? "", out var a1) ? a1 : null) : (D.Spells.TryGetValue(c.Id ?? "", out var a2) ? a2 : null);
            if (s == null) return;
            bool spell = c.Type == BattleCommandType.Spell;
            if (spell && m.St.Has("silence")) { Log($"{nm}は 呪文を となえようとしたが 声が出ない!"); return; }
            if (m.Mp < s.Mp) { Log($"{nm}は {S.ActName(s)}を 使おうとしたが MPが たりない!"); return; }
            m.Mp -= s.Mp; Refresh(); Se(spell ? "chant" : "skill"); string anim = BattleAnims.Act(s);
            Log(spell ? $"{nm}は {S.ActName(s)}を となえた!" : $"{nm}の {S.ActName(s)}!", 320);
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
            double intM = 1 + S.P(m, "int") / 220;
            hk = new Hook { M = m, Kind = s.Kind == "dmg" ? "mag" : "phys", El = s.Elem };
            switch (s.Kind)
            {
                case "dmg":
                    Se(BattleAnims.ElemSe(s.Elem)); int aw = BattleAnims.DmgWait(anim);
                    foreach (var e in TE())
                    {
                        Anim(e, anim, aw, s.Tgt == "enemies" ? 1.1f : 1, s.Elem == "thunder" ? "bolt" : "burst", s.Elem); aw = 0;
                        double d = R.Rint(s.Pw[0], s.Pw[1]) * intM * mul * ElemMul(e, s.Elem);
                        if (e.Metal) d = R.Next() < 0.25 ? 1 : 0;
                        if (e.Alive) { WeakHit(e, s.Elem); DmgE(e, d); }
                    }
                    break;
                case "heal":
                    {
                        var ts = s.Tgt == "allies" ? AliveM() : new List<PartyMember> { c.TargetAlly ?? m };
                        foreach (var a in ts)
                        {
                            if (a.Hp <= 0) continue;
                            if (s.Tgt == "allies" && a.Hp >= S.Mhp(a) && ts.Any(x => x.Hp < S.Mhp(x))) { if (s.CureAll) { a.St.Clear(); EvActor(BattleEventKind.ActorStatus, a); } continue; }
                            double amt = s.Pw[0] >= 999 ? S.Mhp(a) : R.Rint(s.Pw[0], s.Pw[1]) * (1 + S.P(m, "int") / 600) * mul * (S.HasTr(m, "mercy") ? 1.25 : 1);
                            if (s.CureAll) { a.St.Clear(); EvActor(BattleEventKind.ActorStatus, a); }
                            if (s.Regen > 0) a.Regen = s.Regen;
                            HealA(a, amt);
                        }
                        PurgeBones();
                        break;
                    }
                case "healp":
                    {
                        var hurt = AliveM().Where(a => a.Hp < S.Mhp(a)).ToList();
                        foreach (var a in hurt.Count > 0 ? hurt : AliveM()) HealA(a, R.Rint(s.Pw[0], s.Pw[1]) * mul);
                        PurgeBones(); break;
                    }
                case "cure":
                    {
                        var a = c.TargetAlly ?? m; bool any = false;
                        foreach (var k in s.Cure ?? new string[0]) if (a.St.Has(k)) { a.St.Remove(k); any = true; }
                        if (any) EvActor(BattleEventKind.ActorStatus, a); Se("heal");
                        Log(any ? $"{Nm(a)}の 状態異常が なおった!" : "しかし 何も起こらなかった。");
                        break;
                    }
                case "revive":
                    {
                        var a = c.TargetAlly; if (a == null || a.Hp > 0) { Log("しかし 何も起こらなかった。"); break; }
                        if (R.Next() < JsMath.Or(s.Rate, 1)) { a.Hp = Math.Max(1, JsMath.RoundI(S.Mhp(a) * JsMath.Or(s.Ratio, 0))); a.St.Clear(); EvActor(BattleEventKind.ActorRevived, a); Se("heal"); Log($"{Nm(a)}は 生き返った!"); }
                        else Log("しかし 生き返らなかった……");
                        break;
                    }
                case "status":
                    {
                        foreach (var e in TE()) Anim(e, anim, 0, 1, "sparkle"); Se(s.St == "sleep" || s.St == "silence" || s.St == "paralyze" ? s.St : "poison"); Wt(450);
                        foreach (var e in TE())
                        {
                            bool stop = e.Charge != null && (s.St != "silence" || EA0(e.Charge.Id).Spell != null);
                            double rate = e.Bones != 0 ? 0 : (e.Boss ? (stop ? 0.4 : JsMath.Or(s.Rate, 0.5) * 0.3) : JsMath.Or(s.Rate, 0.5)) * Math.Min(1.4, mul);
                            if (R.Next() < rate) { if (stop) BreakCharge(e); e.St.Set(s.St, s.St == "silence" ? 3 : 1); EvEnemy(BattleEventKind.EnemyStatus, e); Log($"{e.Name}は {StName(s.St)}状態に なった!", 380); }
                            else Log($"{e.Name}には 効かなかった!", 380);
                        }
                        if (JsMath.Or(s.Mul, 0) != 0) foreach (var e in TE()) DmgE(e, PhysCalc(S.P(m, "atk"), e.Df) * s.Mul.Value * mul);
                        break;
                    }
                case "buff":
                    {
                        int n = s.Twice ? 2 : 1; Se("up"); foreach (var a in AliveM()) Anim(a, "StateUp1");
                        foreach (var a in AliveM()) { AddBuf(a, s.Buff, n); EvActor(BattleEventKind.ActorStatus, a, text: s.Buff == "atk" ? "攻↑" : "防↑"); }
                        Log($"味方全員の {(s.Buff == "atk" ? "攻撃力" : "防御力")}が 上がった!");
                        break;
                    }
                case "selfbuff":
                    AddBuf(m, s.Stat, 2); Se("up"); Anim(m, "StateUp1"); EvActor(BattleEventKind.ActorStatus, m, text: s.Stat == "atk" ? "攻↑↑" : "防↑↑");
                    Log($"{nm}の {(s.Stat == "atk" ? "攻撃力" : "防御力")}が ぐーんと上がった!");
                    break;
                case "wall": m.Wall = Turn + 1; Se("up"); Anim(m, "StateUp1"); EvActor(BattleEventKind.ActorStatus, m, text: "盾"); Log($"{nm}は 仲間の 前に 仁王立ちした!"); break;
                case "dodge": m.Dodge = 2; Se("up"); Anim(m, "StateUp1"); EvActor(BattleEventKind.ActorStatus, m, text: "分身"); Log($"{nm}の 姿が ふたつに ぶれた!"); break;
                case "debuff":
                    Se("down"); foreach (var e in TE()) Anim(e, "StateDown1"); Wt(400);
                    foreach (var e in TE()) { AddBuf(e, s.Stat, -1); EvEnemy(BattleEventKind.EnemyStatus, e); Log($"{e.Name}の {(s.Stat == "atk" ? "攻撃力" : "防御力")}が 下がった!", 380); }
                    break;
                case "drain":
                    {
                        var t = LiveTarget(c.TargetEnemy); if (t == null) break; Se("drain"); Anim(t, "Absorb"); Wt(500);
                        int v = Math.Min(t.Mp, JsMath.RoundI(R.Rint(s.Pw[0], s.Pw[1]) * intM)); t.Mp -= v; m.Mp = Math.Min(S.Mmp(m), m.Mp + v);
                        Log(v > 0 ? $"{t.Name}の MPを {v} 吸いとった!" : "しかし MPを 吸いとれなかった!");
                        break;
                    }
                case "scan":
                    {
                        var t = LiveTarget(c.TargetEnemy); if (t == null) break;
                        if (t.Weak != null) S.Wk.Add(t.Def.Name);
                        string weak = t.Weak != null && ELN.TryGetValue(t.Weak, out var w) ? w : "なし";
                        string res = !string.IsNullOrEmpty(t.Resist) ? "　耐性 " + (ElemName(t.Resist) ?? "") : "";
                        Log($"{t.Name}: HP {t.Hp}/{t.MHp}　弱点 {weak}{res}", 1200);
                        break;
                    }
                case "steal":
                    {
                        var t = LiveTarget(c.TargetEnemy); if (t == null) break;
                        if (t.Stolen || t.Part != null || t.Mini) { Log($"{t.Name}は もう 何も 持っていない!"); break; }
                        if (R.Next() < 0.55 * mul)
                        {
                            t.Stolen = true; int bi = D.Bosses.IndexOf(t.Def); var L = D.Steal.TryGetValue(t.Def.Fam ?? "", out var l0) ? l0 : D.Steal["jelly"]; string l2 = L.Length > 2 ? L[2] : null;
                            Se("buy");
                            string it = bi >= 0 ? D.Steal["boss"][bi] : l2 != null && R.Next() < 0.08 ? l2 : L[Region >= 4 || R.Next() < 0.25 ? 1 : 0];
                            if (bi < 0 && !(l2 != null && it == l2) && R.Next() < 0.35) { long g = Math.Max(5, t.Gold); S.Gold += g; Log($"{t.Name}から {g}G 盗んだ!"); }
                            else { S.AddItem(it); Log($"{t.Name}から {D.ItemName(it)}を 盗んだ!"); }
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
                            else { targets = TE(); if (s.Tgt == "enemy" && targets.Count > 0) targets = new List<Enemy> { CoverFor(targets[0]) }; }
                            foreach (var e in targets)
                            {
                                if (!e.Alive) continue; if (m.Hp <= 0) break;
                                Se("slash"); Anim(e, h == 0 && anim != null ? anim : "Slash", 140, 1, "slash", s.Elem);
                                if (JsMath.Or(s.Ko, 0) != 0 && !e.Boss && e.Part == null && e.Bones == 0 && !e.Metal && R.Next() < s.Ko.Value * Math.Min(1.3, mul)) { Se("crit"); Log($"{e.Name}を 一刀両断!", 300); e.Hp = 0; KillE(e); continue; }
                                bool prey = s.Prey && (e.St.Has("poison") || e.St.Has("sleep"));
                                string el = s.Elem ?? S.EqEl(m); hk.El = el; if (el != null && h == 0) WeakHit(e, el);
                                DmgE(e, PhysCalc(atk, WDf(m, e)) * JsMath.Or(s.Mul, 1) * mul * (prey ? 1.4 : 1) * EqElMul(e, el), prey);
                                if (s.St != null && e.Alive && e.Bones == 0 && R.Next() < (e.Boss ? JsMath.Or(s.BossRate, JsMath.Or(s.Rate, 0.5) * 0.3) : JsMath.Or(s.Rate, 0.5)))
                                {
                                    int n = e.St.Get(s.St); e.St.Set(s.St, s.St == "poison" ? Math.Min(3, n + 1) : 1); EvEnemy(BattleEventKind.EnemyStatus, e);
                                    Log(n > 0 && s.St == "poison" ? $"{e.Name}の 毒が 深くなった!" : $"{e.Name}は {StName(s.St)}状態に なった!", 320);
                                }
                            }
                        }
                        break;
                    }
            }
        }
        void MpUp(PartyMember m, double k)
        {
            int v = Math.Min(S.Mmp(m) - m.Mp, (int)Math.Ceiling(S.Mmp(m) * k)); if (v > 0) { m.Mp += v; EvActor(BattleEventKind.ActorHealed, m, v, mp: true); }
        }

        void UseItem(BattleCommand c, PartyMember m, string nm, double mul)
        {
            if (!D.Items.TryGetValue(c.Id ?? "", out var it)) return;
            if (S.ItemCount(c.Id) <= 0) { Log($"{nm}は {it.Name}を 探したが みつからない!"); return; }
            S.AddItem(c.Id, -1); Se("item"); Log($"{nm}は {it.Name}を 使った!", 300);
            var t = c.TargetAlly ?? m;
            switch (it.Kind)
            {
                case "heal":
                    if (t.Hp <= 0) { Log("しかし 効果がなかった。"); return; }
                    HealA(t, JsMath.Or(it.Pw, 0) >= 9999 ? S.Mhp(t) : JsMath.Or(it.Pw, 0) * mul); PurgeBones(); break;
                case "mp":
                    if (t.Hp <= 0) return;
                    HealA(t, JsMath.Or(it.Pw, 0), true); break;
                case "elixir":
                    if (t.Hp <= 0) return;
                    t.Hp = S.Mhp(t); t.Mp = S.Mmp(t); EvActor(BattleEventKind.ActorHealed, t, text: "全回復"); Se("heal"); Log($"{Nm(t)}の HPとMPが 全回復した!"); break;
                case "cure":
                    {
                        bool any = false; foreach (var k in it.Cure ?? new string[0]) if (t.St.Has(k)) { t.St.Remove(k); any = true; }
                        if (any) EvActor(BattleEventKind.ActorStatus, t); Se("heal");
                        Log(any ? $"{Nm(t)}の 状態異常が なおった!" : "しかし 何も起こらなかった。"); break;
                    }
                case "revive":
                    if (t.Hp > 0) { Log("しかし 何も起こらなかった。"); return; }
                    t.Hp = Math.Max(1, JsMath.RoundI(S.Mhp(t) * JsMath.Or(it.Ratio, 0))); t.St.Clear(); EvActor(BattleEventKind.ActorRevived, t); Se("heal"); Log($"{Nm(t)}は 生き返った!"); break;
            }
        }

        static string StName(string st) => st != null && ST_NAME.TryGetValue(st, out var n) ? n : st;

        // ------------------------------------------------------------------
        //  敵の行動(414-455)
        // ------------------------------------------------------------------
        /// <summary>pickPartyTarget:てっぺきの 人が いれば その人。次に 狙っていた 人。いなければ だれか</summary>
        PartyMember PickPartyTarget(PartyMember want = null)
        {
            var al = AliveM(); var w = al.FirstOrDefault(m => m.Wall >= Turn); if (w != null) return w;
            return want != null && want.Hp > 0 ? want : al.Count > 0 ? R.Pick(al) : null;
        }

        void HurtA(PartyMember m, double d, string el = null)
        {
            if (!string.IsNullOrEmpty(el)) d *= 1 - S.ResOf(m, el);
            if (d > 0 && string.IsNullOrEmpty(el) && m.Dodge > 0) { m.Dodge--; d = 0; }
            if (lure == Turn) d *= LURE;
            if (m.Defend) { d /= rel ? 3 : 2; if (rel) EdgeOn(m); }
            if (m.Wall >= Turn) d /= 2;
            int di = Math.Max(0, JsMath.RoundI(d));
            MaxHit = Math.Max(MaxHit, di);
            m.Hp = Math.Max(0, m.Hp - di);
            EvActor(BattleEventKind.ActorHit, m, di, el); if (di > 0) Anim(m, BattleAnims.Hurt(el)); Se(di > 0 ? "hurt" : "evade");
            Ev(new BattleEvent { Kind = BattleEventKind.Shake, Ms = 220 }); Ev(new BattleEvent { Kind = BattleEventKind.Flash, Color = "rgba(255,40,40,0.35)", Ms = 160 });
            Log(di > 0 ? $"{Nm(m)}は {di}のダメージを 受けた!" : $"{Nm(m)}は ひらりと 身をかわした!", 400);
            if (m.Hp <= 0) { m.St.Clear(); Se("actorCollapse"); EvActor(BattleEventKind.ActorDown, m); Log($"{Nm(m)}は 倒れてしまった……", 500); }
            else if (di > 0 && m.St.Has("sleep") && R.Next() < 0.4) { m.St.Remove("sleep"); EvActor(BattleEventKind.ActorStatus, m); Log($"{Nm(m)}は 目をさました!", 300); }
        }

        EActDef EA(string id) => id != null && D.EActs.TryGetValue(id, out var a) ? a : D.EActs["atk"];
        static string FlashCol(string elem) => elem == "fire" ? "rgba(255,120,40,0.4)" : elem == "ice" ? "rgba(160,220,255,0.4)" : "rgba(255,255,160,0.4)";

        /// <summary>GD.EACTS[id] || {}</summary>
        EActDef EA0(string id) => id != null && D.EActs.TryGetValue(id, out var a) ? a : NO_ACT;
        static readonly EActDef NO_ACT = new EActDef();

        void EnemyAct(Enemy e, bool extra)
        {
            if (e.Bones != 0) { Log($"{e.Name}の 骨が カタカタと 鳴っている……", 380); return; }
            if (e.Stun >= Turn) { e.Stun = -1; Log($"{e.Name}は 体勢を 立てなおしている。", 350); return; }
            if (e.St.Has("sleep")) { if (R.Next() < 0.34) { e.St.Remove("sleep"); EvEnemy(BattleEventKind.EnemyStatus, e); Log($"{e.Name}は 目をさました!", 350); } else Log($"{e.Name}は 眠っている。", 300); return; }
            if (e.St.Has("paralyze")) { if (R.Next() < 0.4) { e.St.Remove("paralyze"); EvEnemy(BattleEventKind.EnemyStatus, e); Log($"{e.Name}の しびれが とれた。", 350); } else Log($"{e.Name}は しびれて 動けない!", 300); return; }
            string id; Charge rl = null;
            if (e.Charge != null) { rl = e.Charge; id = rl.Id; e.Charge = null; }
            else if (extra) { id = R.Pick((e.Def.Ai?.Ex ?? "atk").Split('|')); if (!Usable(e, id)) id = "atk"; }
            else if (e.Boss) { id = e.Next ?? PlanE(e); e.Next = null; }
            else id = PickMobAct(e);
            var A = EA(id);
            if ((A.Spell != null || A.Heal != null) && e.St.Has("silence")) { id = "atk"; A = EA("atk"); rl = null; }
            if (A.Spell != null && e.Mp < D.Spells[A.Spell].Mp) { Log($"{e.Name}の 魔力は 尽きている!", 380); id = "atk"; A = EA("atk"); rl = null; }
            if (rl != null && rl.Miss) { AnsOk("sw"); Se("evade"); Log($"{e.Name}の 一撃は、むなしく 空を 切った!", 620); return; }
            if (A.Ch != null && rl == null) { StartCharge(e, id); return; }    // ため:予兆を 見せて、次の ターンに 放つ
            rel = rl != null && CanEdge(A); edge.Clear();
            try { EnemyDo(e, id, A, rl); } finally { rel = false; }
            EdgeShow();
        }

        void EnemyDo(Enemy e, string id, EActDef A, Charge rl)
        {
            double pw = rl != null ? 1.25 : 1; var hit = PickPartyTarget(rl?.T);
            EvEnemy(BattleEventKind.EnemyAct, e);
            double mlM = (1 + e.Ml / 300) * (e.MagM == 0 ? 1 : e.MagM); double atkE = e.Atk * Bmul(e.BufAtk);
            if (A.Flee) { if (R.Next() < 0.6) { e.Alive = false; EvEnemy(BattleEventKind.EnemyFled, e); Log($"{e.Name}は 逃げだした!"); return; } id = "atk"; A = EA("atk"); }
            if (A.Spell != null)
            {
                var s = D.Spells[A.Spell]; e.Mp -= s.Mp; Log($"{e.Name}は {s.Name}を となえた!", 360);
                Se(BattleAnims.ElemSe(s.Elem)); Flash(FlashCol(s.Elem), 250);
                var ts = (s.Tgt == "enemies" || s.Tgt == "group") ? AliveM() : new List<PartyMember> { hit };
                foreach (var m in ts)
                {
                    if (m == null || m.Hp <= 0) continue;
                    double d = R.Rint(s.Pw[0], s.Pw[1]) * pw * mlM * (s.Tgt == "enemies" ? 0.75 : s.Tgt == "group" ? 0.85 : 1) * (1 - Math.Min(0.4, S.P(m, "imm") / 600));
                    HurtA(m, d, s.Elem);
                }
                return;
            }
            if (A.Heal != null)
            {
                int v = JsMath.RoundI(R.Rint(A.Heal[0], A.Heal[1]) * mlM); var x = e.Role == "癒" ? AliveE().OrderBy(p => p.Hp / (double)p.MHp).FirstOrDefault() ?? e : e;
                int b = x.Hp; x.Hp = Math.Min(x.MHp, x.Hp + v);
                Log($"{e.Name}は {A.Msg ?? "回復した!"}", 300); EvEnemy(BattleEventKind.EnemyHealed, x, x.Hp - b); Se("heal");
                Log($"{x.Name}の HPが {x.Hp - b} 回復した!", 360); return;
            }
            if (A.Selfbuff != null) { AddBuf(e, A.Selfbuff, 1); EvEnemy(BattleEventKind.EnemyStatus, e); Log($"{e.Name}は {A.Msg}", 420); return; }
            if (A.Pack != null || A.Call || A.Cover || A.Grab != null || A.Gim != null) { SpecialAct(e, id, A); return; }
            if (A.Breath != null)
            {
                Log($"{e.Name}は {A.Msg}", 360);
                Se(A.Elem == "ice" ? "ice" : "fire"); Flash(A.Elem == "ice" ? "rgba(160,220,255,0.45)" : "rgba(255,120,40,0.45)", 300);
                foreach (var m in AliveM()) HurtA(m, R.Rint(A.Breath[0], A.Breath[1]) * mlM * pw, A.Elem);
                return;
            }
            if (A.Pall)
            {
                Log($"{e.Name}は {A.Msg}", 360); Se("crit"); Shake(500);
                foreach (var m in AliveM()) HurtA(m, PhysCalc(atkE, S.P(m, "def") * Bmul(m.BufDef)) * (A.Mul ?? 0) * pw);
                return;
            }
            if (A.St != null && A.All)
            {
                Log($"{e.Name}は {A.Msg}", 380);
                foreach (var m in AliveM())
                {
                    if (A.Guard && m.Defend) { EdgeOn(m); Log($"{Nm(m)}は 目を ふせて やりすごした!", 300); continue; }
                    if (R.Next() < JsMath.Or(A.Rate, 0) * (1 - Math.Min(0.5, S.P(m, "imm") / 400))) { m.St.Set(A.St, A.St == "silence" ? 3 : 1); EvActor(BattleEventKind.ActorStatus, m, text: StName(A.St)); Log($"{Nm(m)}は {StName(A.St)}状態に なった!", 360); }
                    else Log($"{Nm(m)}は 耐えた!", 280);
                }
                return;
            }
            if (A.St != null && JsMath.Or(A.Mul, 0) == 0)
            {
                var m = hit; if (m == null) return;
                Log($"{e.Name}は {A.Msg}", 360);
                if (R.Next() < JsMath.Or(A.Rate, 0) * (1 - Math.Min(0.5, S.P(m, "imm") / 400))) { m.St.Set(A.St, 1); EvActor(BattleEventKind.ActorStatus, m, text: StName(A.St)); Log($"{Nm(m)}は {StName(A.St)}状態に なった!", 360); }
                else Log($"{Nm(m)}は 耐えた!", 280);
                return;
            }
            int hits = id == "double" ? 2 : 1;
            if (A.Msg != null) Log($"{e.Name}は {A.Msg}", 340); else Log($"{e.Name}の 攻撃!", 300);
            for (int h = 0; h < hits; h++)
            {
                var m = h > 0 ? PickPartyTarget() : hit; if (m == null) return;
                double d = PhysCalc(atkE, S.P(m, "def") * Bmul(m.BufDef)) * JsMath.Or(A.Mul, 1) * pw;
                if (id == "power") d = Math.Max(d, atkE * R.Rnd(0.5, 0.6) * pw);
                if (rl == null && R.Next() < 0.04) { d = 0; }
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
        /// <summary>レベルアップの 札の 能力の 並び(lvStats)</summary>
        public static readonly string[] CardStats = { "hp", "mp", "atk", "def", "int", "imm", "spd" };
        Dictionary<string, int> LvStats(PartyMember m) => CardStats.ToDictionary(k => k, k => k == "hp" ? S.Mhp(m) : k == "mp" ? S.Mmp(m) : (int)S.P(m, k));
        LevelCard.Skill LearnedOf(string name)
        {
            var a = D.Spells.Values.Concat(D.Skills.Values).FirstOrDefault(x => S.ActName(x) == name);
            return new LevelCard.Skill { Name = name, Desc = a?.Desc ?? "", Mp = a?.Mp };
        }

        void Victory()
        {
            long exp = En.Sum(e => (long)e.Exp), gold = En.Sum(e => (long)e.Gold);
            WonExp = exp; WonGold = gold; Ev(new BattleEvent { Kind = BattleEventKind.Won });
            S.Gold = Math.Min(BattleData.MAXP, S.Gold + gold); S.Battles++;
            ClearLog();
            Log($"{S.HeroName}たちの 勝利!", 600);
            Log($"経験値 {exp} と {gold}G を 手に入れた!", 700);
            if (En.Any(e => e.Role != ""))   // 隊を 崩したら 気力が もどる(squadRest)
            {
                foreach (var m in AliveM()) m.Mp = Math.Min(S.Mmp(m), m.Mp + (int)Math.Ceiling(S.Mmp(m) * SQUAD_MP));
                Se("heal"); Refresh(); Log("陣形を くずした! みんなの MPが 少し もどった!", 700);
            }
            var ups = new List<LevelCard>();
            foreach (var m in AliveM())
            {
                var b = LvStats(m); int lv0 = m.Lv; var r = S.GainExp(m, exp);
                if (!r.Up) continue;
                // lvRest:レベルが 上がると、HPと MPが 最大の 2割 もどる
                m.Hp = Math.Min(S.Mhp(m), m.Hp + (int)Math.Ceiling(S.Mhp(m) * 0.2)); m.Mp = Math.Min(S.Mmp(m), m.Mp + (int)Math.Ceiling(S.Mmp(m) * 0.2));
                ups.Add(new LevelCard { Member = m, LvFrom = lv0, LvTo = r.Lv, Before = b, After = LvStats(m), Learned = r.Learned.Select(LearnedOf).ToList() });
            }
            if (ups.Count > 0) { Ev(new BattleEvent { Kind = BattleEventKind.Pause, Ms = 600 }); ClearLog(); Refresh(); foreach (var u in ups) Ev(new BattleEvent { Kind = BattleEventKind.LevelUp, Member = u.Member, Amount = u.LvTo, HpAfter = u.Member.Hp, MpAfter = u.Member.Mp, Card = u, Text = "LEVEL UP" }); }
            if (R.Next() < (Boss ? 1 : 0.15))
            {
                int tier = Math.Min(7, Region);
                var it = Boss ? R.Pick(new[] { "xgum", "fgel", "asaliva", "aed" }) : R.Pick(tier >= 4 ? new[] { "xgum", "asaliva", "fgel" } : new[] { "gum", "gum", "gargle", "xgum" });
                S.AddItem(it); WonItem = it; Se("chest"); Log($"{D.ItemName(it)}を 手に入れた!", 700);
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
