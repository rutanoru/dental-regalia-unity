// 作戦(仲間ごとの オート戦闘)。TK js/battle.js「作戦」の 移植。
//  行動は 順番が 回ってきた ときに 決める(TacDecide)。だから 直前に 誰かが 傷ついたら 治し、倒れた 敵は 狙わない。
//  道具は〈いのちだいじに〉と〈いろいろやろうぜ〉だけが 使う(〈バッチリ〉は ボス戦の 灯もどしだけ)。乱数は 使わない(期待値で 見積もる)。
//  並べ替えは JS の sort と 同じく 安定(LINQ の OrderBy)。
using System;
using System.Collections.Generic;
using System.Linq;

namespace DentalRegalia.Battle
{
    /// <summary>TAC の 1行。heal: 回復に まわる HPの割合 / cost: MPを 惜しむ 強さ / buff: 強化・弱体 / st: 状態異常 / item: 道具 / grd: 予兆の 一撃で HPの この割合を こえて 減りそうなら 身を 守る / tail: ボス戦で 灯もどしを 使う</summary>
    public sealed class TacticDef
    {
        public string Key, N, S, D;
        public double Heal, Cost, Grd;
        public int Buff, St, Item, Rev, Cure, Tail;
        public bool NoMp;
    }

    public static class BattleTactics
    {
        public const string Man = "man";
        /// <summary>battle.js 489-497 TAC(この 順が TAC_KEYS)</summary>
        public static readonly IReadOnlyList<TacticDef> All = new[]
        {
            new TacticDef { Key = "man", N = "めいれいさせろ", S = "", D = "行動を ひとつずつ 自分で 選ぶ。" },
            new TacticDef { Key = "all", N = "ガンガンいこうぜ", S = "ガンガン", D = "MPを 惜しまず 強い 技で 攻める。回復は 危ない ときだけ。倒れた 仲間は 起こす。", Heal = 0.22, Cost = 0, Rev = 1, Grd = 1 },
            new TacticDef { Key = "bal", N = "バッチリがんばれ", S = "バッチリ", D = "攻撃・回復・補助を ほどよく。倒れた 仲間は 起こす(ボス戦では 道具も 使う)。", Heal = 0.45, Cost = 1, Buff = 1, Rev = 1, Cure = 1, Tail = 1, Grd = 0.9 },
            new TacticDef { Key = "sav", N = "MPせつやく", S = "せつやく", D = "ふだんは 通常攻撃。回復と 大事な 技にだけ MPを 使う。", Heal = 0.35, Cost = 5, Rev = 1, Cure = 1, Grd = 0.9 },
            new TacticDef { Key = "nomp", N = "MPつかうな", S = "MPなし", D = "MPを まったく 使わずに 戦う。", Heal = 0, Cost = 0, NoMp = true, Grd = 0.9 },
            new TacticDef { Key = "life", N = "いのちだいじに", S = "いのち", D = "回復と 守りを 最優先。道具も 使い、危なければ 身を 守る。", Heal = 0.7, Cost = 1.5, Buff = 2, Item = 1, Rev = 1, Cure = 2, Grd = 0.45 },
            new TacticDef { Key = "any", N = "いろいろやろうぜ", S = "いろいろ", D = "状態異常や 弱体、強化を 積極的に。敵の「ため」も つぶしに いく。道具も 使う。", Heal = 0.45, Cost = 0.7, Buff = 2, St = 1, Item = 1, Rev = 1, Cure = 2, Grd = 0.9 },
        };
        public static readonly IReadOnlyList<string> Keys = All.Select(t => t.Key).ToArray();
        public static TacticDef Get(string k) => k == null ? null : All.FirstOrDefault(t => t.Key == k);
        /// <summary>作戦画面「みんな」の 右:全員 同じなら その名前、ちがえば「ばらばら」(battle.js 505 same)</summary>
        public static string SameName(BattleParty p, IList<PartyMember> ms)
        {
            if (ms == null || ms.Count == 0) return Get(Man).N;
            var k = p.TacOf(ms[0]); return ms.All(m => p.TacOf(m) == k) ? Get(k).N : "ばらばら";
        }
        /// <summary>battle.js 511:「みんな」を 選んだ ときの 初めの カーソル(ばらばらなら バッチリ)</summary>
        public static string SameKeyOrDefault(BattleParty p, IList<PartyMember> ms)
        {
            if (ms == null || ms.Count == 0) return Man;
            var k = p.TacOf(ms[0]); return ms.All(m => p.TacOf(m) == k) ? k : "bal";
        }
        public const string AllHelp = "全員の 作戦を まとめて 決める。", BagHelp = "仲間が 自分の 判断で 使ってよい 道具を 決める。とっておきたい ものは 印を 外す。", BookHelp = "戦いで 教わった ことを 読み返す。";
        static readonly string[] BAG_KINDS = { "heal", "mp", "elixir", "revive", "cure" };
        /// <summary>tacBag:作戦の 仲間が 使える 道具(持っている 物)</summary>
        public static List<string> Bag(BattleParty p) => p.Items.Where(kv => kv.Value > 0 && p.D.Items.TryGetValue(kv.Key, out var it) && BAG_KINDS.Contains(it.Kind)).Select(kv => kv.Key).ToList();
    }

    public sealed partial class BattleSystem
    {
        /// <summary>BT.maxHit(この 戦いで 味方が 受けた いちばん 重い 一撃)</summary>
        public int MaxHit;
        /// <summary>BT.resv(このターン、命令で 使う 予定の 道具の 数)</summary>
        public readonly Dictionary<string, int> Resv = new Dictionary<string, int>();

        /// <summary>222:コマンドを 選ばせる 人(行動できて めいれいさせろ)</summary>
        public List<PartyMember> ManualMembers() => CommandableMembers().Where(m => S.TacOf(m) == BattleTactics.Man).ToList();
        /// <summary>222:作戦で 動く 人</summary>
        public List<PartyMember> AutoMembers() => CommandableMembers().Where(m => S.TacOf(m) != BattleTactics.Man).ToList();

        /// <summary>257-258:命令の あとに 道具の 取り置きを 数え、作戦の 人の 分(身を守る か オート)を 足す。
        /// 何度 呼んでも 同じ(コマンドが ある 人には 足さない)</summary>
        public List<BattleCommand> WithAutos(List<BattleCommand> cmds)
        {
            var l = new List<BattleCommand>(cmds ?? new List<BattleCommand>());
            Resv.Clear();
            foreach (var c in l) if (c.Type == BattleCommandType.Item && c.Id != null) { Resv.TryGetValue(c.Id, out var n); Resv[c.Id] = n + 1; }
            foreach (var m in AutoMembers()) if (!l.Any(c => c.Actor == m)) l.Add(TacWantsGuard(m) ? BattleCommand.Defend(m) : BattleCommand.Auto(m));
            return l;
        }

        // ---- 見積もり(乱数を 使わない 期待値) ----
        sealed class TacEntry { public BattleCommandType Type; public string Id; public ActionDef S; }
        struct Scored { public double Sc; public BattleCommand Cmd; public int Mp; }

        /// <summary>519</summary>
        static double TacPhys(double atk, Enemy e, double mul)
        {
            if (e.Metal) return 0.45;
            double b = atk / 2 - e.Df * Bmul(e.BufDef) / 4; return (b < 1 ? 0.5 : b) * (mul == 0 ? 1 : mul);
        }
        /// <summary>524 蝕神の 膜</summary>
        double TacLockMul(PartyMember m, Enemy e)
        {
            if (!e.HolyLock) return 1;
            bool open = Turn <= e.PoreUntil;
            if (PfOf(m)) return 1;
            if (!open) return 0.12;
            return e.Hp <= 1 && !GzOf(m) ? 0 : 1;
        }
        /// <summary>532</summary>
        static double TacGain(Enemy e, double d) { double v = Math.Min(d, e.Hp); return v + (d >= e.Hp ? Math.Max(e.Atk * 0.5, e.MHp * 0.25) : 0); }

        /// <summary>535</summary>
        List<TacEntry> TacSkills(PartyMember m)
        {
            var o = new List<TacEntry>();
            foreach (var id in S.KnownSkills(m)) if (D.Skills.TryGetValue(id, out var s) && s != null && m.Mp >= s.Mp) o.Add(new TacEntry { Type = BattleCommandType.Skill, Id = id, S = s });
            if (!m.St.Has("silence")) foreach (var id in S.KnownSpells(m)) if (D.Spells.TryGetValue(id, out var s) && s != null && !s.FieldOnly && m.Mp >= s.Mp) o.Add(new TacEntry { Type = BattleCommandType.Spell, Id = id, S = s });
            return o;
        }
        static BattleCommand Cmd(TacEntry x, PartyMember m) => new BattleCommand { Type = x.Type, Actor = m, Id = x.Id };

        /// <summary>542 攻撃の 候補(得点の 高い 順。同じなら MPの 少ない 方)</summary>
        List<Scored> TacAttacks(PartyMember m, TacticDef T, List<TacEntry> list)
        {
            var E = AliveE(); double atk = S.P(m, "atk") * Bmul(m.BufAtk), intM = 1 + S.P(m, "int") / 220;
            string wel = S.EqEl(m); double prc = S.HasTr(m, "pierce") ? 1.15 : 1, dbl = S.HasTr(m, "dbl") ? 1.3 : 1; Func<Enemy, double> wk = e => EqElMul(e, wel) * prc;
            var o = new List<Scored>();
            foreach (var e in E) o.Add(new Scored { Sc = TacGain(e, TacPhys(atk, e, 1) * TacLockMul(m, e) * HitMul(e, "phys", wel) * wk(e) * dbl), Cmd = BattleCommand.Attack(m, e), Mp = 0 });
            double bse = Math.Max(1, o.Count > 0 ? o.Max(x => x.Sc) : 1);
            bool boss = E.Any(e => e.Boss); double mmax = Math.Max(1, S.Mmp(m));
            double low = boss ? 1 : 1 + 1.6 * Math.Max(0, 0.6 - m.Mp / mmax) / 0.6;   // 雑魚戦では、残りが 少ないほど 惜しむ
            Func<ActionDef, double> pay = s => T.Cost * bse * (boss ? 3 : 7) * low * s.Mp / mmax;
            if (!T.NoMp) foreach (var x in list)
                {
                    var s = x.S;
                    if (s.Kind != "dmg" && s.Kind != "phys" && s.Kind != "multi") continue;
                    Func<Enemy, double> one = e =>
                    {
                        if (s.Kind == "dmg") return (e.Metal ? 0.25 : (s.Pw[0] + s.Pw[1]) / 2 * intM * ElemMul(e, s.Elem)) * TacLockMul(m, e) * HitMul(e, "mag", s.Elem);
                        double hits = s.Hits != null && s.Hits.Length >= 2 ? (s.Hits[0] + s.Hits[1]) / 2.0 : 1;
                        double sm = s.Mul ?? 0;
                        double d = TacPhys(atk, e, e.Metal ? 1 : (sm == 0 ? 1 : sm)) * hits * TacLockMul(m, e) * HitMul(e, "phys", wel) * wk(e) * (s.Prey && (e.St.Has("poison") || e.St.Has("sleep")) ? 1.4 : 1);
                        double ko = s.Ko ?? 0;
                        if (ko != 0 && !e.Boss && e.Part == null && e.Bones == 0) d += ko * e.Hp;
                        return d;
                    };
                    if (s.Tgt == "enemy") foreach (var e in E) { var c = Cmd(x, m); c.TargetEnemy = e; o.Add(new Scored { Sc = TacGain(e, one(e)) - pay(s), Cmd = c, Mp = s.Mp }); }
                    else if (s.Tgt == "group") foreach (var g in EnemyGroups()) { var c = Cmd(x, m); c.TargetGroup = g; o.Add(new Scored { Sc = g.Sum(e => TacGain(e, one(e))) - pay(s), Cmd = c, Mp = s.Mp }); }
                    else if (s.Tgt == "random") o.Add(new Scored { Sc = E.Sum(e => TacGain(e, one(e) / E.Count)) * 0.95 - pay(s), Cmd = Cmd(x, m), Mp = s.Mp });
                    else if (s.Tgt == "enemies") o.Add(new Scored { Sc = E.Sum(e => TacGain(e, one(e))) - pay(s), Cmd = Cmd(x, m), Mp = s.Mp });
                }
            return o.OrderByDescending(x => x.Sc).ThenBy(x => x.Mp).ToList();
        }
        /// <summary>567 手を うつべき 人(割合が 低い、または 今までの いちばん 重い 一撃で 倒れる)</summary>
        List<PartyMember> TacHurt(double heal) =>
            AliveM().Where(a => { double r = a.Hp / (double)S.Mhp(a); return r < heal || (heal >= 0.4 && r < 0.8 && a.Hp <= MaxHit * 1.05); }).ToList();
        /// <summary>570</summary>
        List<string> TacFreeItems(string kind) =>   // 雑魚戦では 600G以上の 薬と 灯もどしを 使わない
            S.Items.Keys.Where(id => D.Items.TryGetValue(id, out var it) && it != null && !S.NoUse.Contains(id) && (TacBig || (kind != "revive" && (it.Price == 0 ? 999 : it.Price) < 600)) && it.Kind == kind && S.Items[id] - (Resv.TryGetValue(id, out var r) ? r : 0) > 0).ToList();

        bool TacBig => Boss || AliveE().Any(e => e.Boss);
        /// <summary>tacHealCmd</summary>
        BattleCommand TacHealCmd(PartyMember m, TacticDef T, List<TacEntry> list)
        {
            var hurt = TacHurt(T.Heal); if (hurt.Count == 0) return null;
            var A = AliveM(); double int6 = 1 + S.P(m, "int") / 600;
            var cand = new List<Scored>();
            Func<PartyMember, double, double> val = (a, amt) => Math.Min(S.Mhp(a) - a.Hp, amt) / S.Mhp(a) * (hurt.Contains(a) ? 100 : 20);
            if (!T.NoMp) foreach (var x in list)
                {
                    var s = x.S;
                    if (s.Kind != "heal" && s.Kind != "healp") continue;
                    Func<PartyMember, double> amt = a => s.Pw[0] >= 999 ? S.Mhp(a) : (s.Pw[0] + s.Pw[1]) / 2 * (s.Kind == "heal" ? int6 : 1);
                    double cost = s.Mp / (double)Math.Max(1, S.Mmp(m)) * 60 * (T.Cost != 0 ? 1 : 0.5);
                    if (s.Tgt == "allies") cand.Add(new Scored { Sc = A.Sum(a => val(a, amt(a))) - cost, Cmd = Cmd(x, m) });
                    else foreach (var a in hurt) { var c = Cmd(x, m); c.TargetAlly = a; cand.Add(new Scored { Sc = val(a, amt(a)) - cost, Cmd = c }); }
                }
            if (T.Item != 0) foreach (var id in TacFreeItems("heal")) foreach (var a in hurt)
                    {
                        if (!TacBig && a.Hp >= S.Mhp(a) * 0.35) continue;
                        double pw = D.Items[id].Pw ?? 0;
                        cand.Add(new Scored { Sc = val(a, pw >= 9999 ? S.Mhp(a) : pw) - 12 - (pw >= 9999 ? 25 : 0), Cmd = new BattleCommand { Type = BattleCommandType.Item, Actor = m, Id = id, TargetAlly = a } });
                    }
            var best = cand.OrderByDescending(c => c.Sc).ToList();
            return best.Count > 0 && best[0].Sc > 8 ? best[0].Cmd : null;
        }
        /// <summary>588</summary>
        BattleCommand TacReviveCmd(PartyMember m, TacticDef T, List<TacEntry> list)
        {
            var dead = BattleM().Where(a => a.Hp <= 0).ToList(); if (T.Rev == 0 || dead.Count == 0) return null;
            var pri = new[] { "rin", "salt", "hero" };
            dead = dead.OrderBy(a => (Array.IndexOf(pri, a.Id) + 9) % 9).ToList();
            var sp = list.Where(x => x.S.Kind == "revive").OrderByDescending(x => { double r = x.S.Rate ?? 0; return r == 0 ? 1 : r; }).FirstOrDefault();
            if (sp != null) { var c = Cmd(sp, m); c.TargetAlly = dead[0]; return c; }
            bool other = AliveM().Any(a => a != m && !a.St.Has("silence") && S.TacOf(a) != "nomp" && S.KnownSpells(a).Any(x => D.Spells.TryGetValue(x, out var sx) && sx.Kind == "revive" && a.Mp >= sx.Mp));
            if (T.Item != 0 || (T.Tail != 0 && TacBig && !other)) { var id = TacFreeItems("revive").FirstOrDefault(); if (id != null) return new BattleCommand { Type = BattleCommandType.Item, Actor = m, Id = id, TargetAlly = dead[0] }; }
            return null;
        }
        /// <summary>596</summary>
        BattleCommand TacCureCmd(PartyMember m, TacticDef T, List<TacEntry> list)
        {
            if (T.Cure == 0) return null;
            Func<string, bool> bad = k => k == "sleep" || k == "paralyze" || k == "silence" || (k == "poison" && T.Cure > 1);
            foreach (var a in AliveM())
            {
                var ks = a.St.Active.Where(k => bad(k) && !(k == "silence" && !S.KnownSpells(a).Any(x => D.Spells.TryGetValue(x, out var sx) && !sx.FieldOnly))).ToList();
                if (ks.Count == 0) continue;
                var sp = list.FirstOrDefault(x => x.S.Kind == "cure" && ks.Any(k => x.S.Cure != null && x.S.Cure.Contains(k)));
                if (sp != null) { var c = Cmd(sp, m); c.TargetAlly = a; return c; }
                if (T.Item != 0)
                {
                    var id = TacFreeItems("cure").Where(i => ks.Any(k => D.Items[i].Cure != null && D.Items[i].Cure.Contains(k))).OrderBy(i => D.Items[i].Price).FirstOrDefault();
                    if (id != null) return new BattleCommand { Type = BattleCommandType.Item, Actor = m, Id = id, TargetAlly = a };
                }
            }
            return null;
        }
        /// <summary>608 戦いが まだ 長びくか(敵の 残りHP ÷ 味方の 通常攻撃)</summary>
        double TacLong()
        {
            var E = AliveE(); if (E.Count == 0) return 0;
            double hp = E.Sum(e => (double)e.Hp);
            double d = AliveM().Sum(m => E.Max(e => TacPhys(S.P(m, "atk"), e, 1.3)));
            return hp / Math.Max(1, d);
        }
        /// <summary>612</summary>
        BattleCommand TacSupportCmd(PartyMember m, TacticDef T, List<TacEntry> list)
        {
            if (T.Buff == 0 && T.St == 0) return null;
            var E = AliveE(); var A = AliveM(); bool boss = E.Any(e => e.Boss); double lng = TacLong();
            var o = new List<Scored>();
            bool locked = E.Any(e => TacLockMul(m, e) < 0.2);
            if (T.Buff != 0 && (lng > (T.Buff > 1 ? 2 : 3) || locked)) foreach (var x in list)
                {
                    var s = x.S;
                    if (s.Kind == "buff")
                    {
                        double avg = A.Sum(a => (double)a.Buf(s.Buff)) / A.Count;
                        if (avg < 0.75) o.Add(new Scored { Sc = (s.Buff == "def" ? (T.Key == "life" ? 9 : 6) : 7) + (s.Twice ? 1 : 0) - s.Mp * 0.05, Cmd = Cmd(x, m) });
                    }
                    else if (s.Kind == "debuff" && boss)
                        foreach (var e in E) if (e.Boss && e.Buf(s.Stat) > (T.Buff > 1 ? -2 : -1))
                            {
                                var c = Cmd(x, m);
                                if (s.Tgt == "group") c.TargetGroup = E.Where(y => y.Def.Name == e.Def.Name).ToList(); else c.TargetEnemy = e;
                                o.Add(new Scored { Sc = (s.Stat == "atk" ? 6.5 : 6) + e.Buf(s.Stat), Cmd = c });
                            }
                }
            if (T.St != 0) foreach (var x in list)
                {
                    var s = x.S; if (s.Kind != "status") continue;
                    // 力を ためている 敵は、眠らせる・転ばせて つぶす
                    var ce = E.FirstOrDefault(e => e.Charge != null && e.Bones == 0 && !e.St.Has(s.St) && (s.St != "silence" || EA0(e.Charge.Id).Spell != null));
                    if (ce != null)
                    {
                        var c = Cmd(x, m); if (s.Tgt == "enemy") c.TargetEnemy = ce; else if (s.Tgt == "group") c.TargetGroup = E.Where(y => y.Def.Name == ce.Def.Name).ToList();
                        o.Add(new Scored { Sc = 8 + (s.Rate ?? 0), Cmd = c }); continue;
                    }
                    Func<Enemy, bool> ok = e => !e.Boss && e.Part == null && e.Bones == 0 && !e.Metal && !e.St.Has(s.St) && !(e.St.Has("sleep") || e.St.Has("paralyze")) && !(s.St == "silence" && !(e.Mp > 0));
                    double rate = s.Rate ?? 0;
                    if (s.Tgt == "enemy")
                    {
                        var e = E.Where(ok).OrderByDescending(y => y.Hp).FirstOrDefault();
                        if (e != null && lng > 1.2) { var c = Cmd(x, m); c.TargetEnemy = e; o.Add(new Scored { Sc = 3 + rate, Cmd = c }); }
                    }
                    else
                    {
                        var gs = s.Tgt == "group" ? EnemyGroups() : new List<List<Enemy>> { E };
                        var g = gs.OrderByDescending(y => y.Count(ok)).First(); int n = g.Count(ok);
                        if (n >= 2 && lng > 1.2) { var c = Cmd(x, m); if (s.Tgt == "group") c.TargetGroup = g; o.Add(new Scored { Sc = 3 + n * rate, Cmd = c }); }
                    }
                }
            var best = o.OrderByDescending(y => y.Sc).ToList();
            return best.Count > 0 ? best[0].Cmd : null;
        }
        /// <summary>chargeEst:予兆の 技で 受けそうな 被害(防御なしの 見積もり)</summary>
        double ChargeEst(Enemy e, PartyMember m)
        {
            var c = e.Charge; if (c == null || !D.EActs.TryGetValue(c.Id, out var A) || c.Miss || e.St.Has("sleep") || e.St.Has("paralyze") || e.Stun >= Turn) return 0;
            if (AnsOf(c.Id) == "wd" && !KtHold && (Kt >= 2 || KtN >= 2)) return 0;
            var one = AliveM().FirstOrDefault(a => a.Wall >= Turn) ?? c.T; double mlM = (1 + e.Ml / 300) * (e.MagM == 0 ? 1 : e.MagM), atkE = e.Atk * Bmul(e.BufAtk), d;
            if (A.Spell != null) { var s = D.Spells[A.Spell]; if (s.Tgt == "enemy" && one != m) return 0; d = (s.Pw[0] + s.Pw[1]) / 2 * mlM * (s.Tgt == "enemies" ? 0.75 : s.Tgt == "group" ? 0.85 : 1) * (1 - Math.Min(0.4, S.P(m, "imm") / 600)) * (1 - S.ResOf(m, s.Elem)); }
            else if (A.Breath != null) d = (A.Breath[0] + A.Breath[1]) / 2 * mlM * (1 - S.ResOf(m, A.Elem));
            else if (JsMath.Or(A.Mul, 0) != 0) { if (!A.Pall && one != m) return 0; d = Math.Max(1, atkE / 2 - S.P(m, "def") * Bmul(m.BufDef) / 4) * A.Mul.Value; if (c.Id == "power") d = Math.Max(d, atkE * 0.55); }
            else if (A.Guard) return S.Mhp(m) * 0.5;
            else d = 0;
            return d * 1.25 * (m.Wall >= Turn ? 0.5 : 1);
        }
        /// <summary>tacBreakCmd:ためている 技を 弱点の 属性で 打ち消せる 手</summary>
        BattleCommand TacBreakCmd(PartyMember m)
        {
            var T = BattleTactics.Get(S.TacOf(m));
            foreach (var e in AliveE())
            {
                var A = e.Charge != null ? EA0(e.Charge.Id) : null; if (A == null || A.Brk == null || e.Bones != 0 || e.St.Has("sleep") || e.St.Has("paralyze")) continue;
                if (S.EqEl(m) == A.Brk) return BattleCommand.Attack(m, e); if (T.NoMp) continue;
                var L = TacSkills(m).Where(x => x.S.Kind == "dmg" && x.S.Elem == A.Brk).OrderBy(x => x.S.Mp).FirstOrDefault(); if (L == null) continue;
                var c = Cmd(L, m); if (L.S.Tgt == "enemy") c.TargetEnemy = e; else if (L.S.Tgt == "group") c.TargetGroup = En.Where(x => x.Alive && x.Def.Name == e.Def.Name).ToList(); return c;
            }
            return null;
        }
        PartyMember TacBreaker()
        {
            var E = AliveE().FirstOrDefault(e => e.Charge != null); if (E == null) return null;
            return AliveM().Where(m => S.TacOf(m) != BattleTactics.Man && !m.St.Has("sleep") && !m.St.Has("paralyze") && HeldOf(m) == null && S.P(m, "spd") > E.Spd * 0.9 && TacBreakCmd(m) != null).OrderByDescending(m => S.P(m, "spd")).FirstOrDefault();
        }
        /// <summary>tacWantsGuard:予兆の 一撃が 重い とき・いのちだいじに で 危ない とき 身を守るか</summary>
        public bool TacWantsGuard(PartyMember m)
        {
            if (HeldOf(m) != null || TacBreaker() == m) return false;
            var T = BattleTactics.Get(S.TacOf(m)); if (T.Grd != 0) { double d = AliveE().Sum(e => ChargeEst(e, m)); if (d > 0 && d >= m.Hp * T.Grd) return true; }
            if (S.TacOf(m) != "life") return false;
            double r = m.Hp / (double)S.Mhp(m); if (r >= 0.3) return false;
            return TacHealCmd(m, BattleTactics.Get("life"), TacSkills(m)) == null;
        }
        /// <summary>tacAllAuto:動ける 全員が 作戦で 動く</summary>
        public bool AllAuto { get { var f = BattleM().Where(Awake).ToList(); return f.Count > 0 && f.All(m => S.TacOf(m) != BattleTactics.Man); } }
        /// <summary>ktAutoHold:作戦に まかせた ときの 言霊の 使いどき(true=ためる)</summary>
        public bool KtAutoHold()
        {
            var F = AliveE(); var L = AliveM(); if (!Boss || F.Count == 0) return false;
            if (F.All(e => e.Bones != 0 || e.Stance >= Turn || e.Shell || e.Armor >= Turn)) return true;
            if (F.Any(e => e.Charge != null && AnsOf(e.Charge.Id) == "wd")) return Kt < 2;      // 呪文は 2つ 重ねて 打ち消す
            if (F.Any(e => e.Stun >= Turn)) return false;
            if (Kt >= KT_MAX) return false;
            if (L.Count(TacWantsGuard) * 2 >= L.Count) return true;
            bool Hit(BattleCommand c)
            {
                if (c == null) return false; if (c.Type == BattleCommandType.Attack) return true;
                string k = c.Type == BattleCommandType.Skill ? (D.Skills.TryGetValue(c.Id ?? "", out var a) ? a.Kind : null) : c.Type == BattleCommandType.Spell ? (D.Spells.TryGetValue(c.Id ?? "", out var b) ? b.Kind : null) : null;
                return k == "dmg" || k == "phys" || k == "multi";
            }
            return L.All(m => S.TacOf(m) != BattleTactics.Man) && !L.Any(m => Hit(TacDecide(m)));            // だれも 攻めない ターンには 放たない
        }
        /// <summary>633 作戦の 人の 行動を 決める</summary>
        public BattleCommand TacDecide(PartyMember m)
        {
            var T = BattleTactics.Get(S.TacOf(m)); var fall = BattleCommand.Attack(m, AliveE().FirstOrDefault());
            try
            {
                var list = TacSkills(m);
                // 蝕神の 膜は 杖の 持ち主が 開けつづける(どの 作戦でも)
                if (PfOf(m))
                {
                    var e = AliveE().FirstOrDefault(x => x.HolyLock);
                    if (e != null && Turn >= e.PoreUntil && TacHurt(Math.Min(T.Heal, 0.3)).Count == 0) return BattleCommand.Attack(m, e);
                }
                // 膜の 内へ とどめを 入れられるのは 聖剣だけ:届く ときは 迷わず 斬る
                if (GzOf(m)) { var e = AliveE().FirstOrDefault(x => x.HolyLock && Turn <= x.PoreUntil); if (e != null && e.Hp <= TacPhys(S.P(m, "atk") * Bmul(m.BufAtk), e, 1) * 0.9) return BattleCommand.Attack(m, e); }
                { var bc = TacBreakCmd(m); if (bc != null) return bc; }
                var c = TacReviveCmd(m, T, list) ?? TacHealCmd(m, T, list) ?? TacCureCmd(m, T, list); if (c != null) return c;
                var atk = TacAttacks(m, T, list);
                // とどめを させるなら 補助より 先に
                var E = AliveE(); bool kill = E.Count == 1 && atk.Count > 0 && !E[0].HolyLock && atk[0].Sc > E[0].Hp;
                if (!kill) { var s = TacSupportCmd(m, T, list); if (s != null) return s; }
                if (!T.NoMp && T.Cost != 0 && m.Mp < S.Mmp(m) * 0.25)
                {
                    var dr = list.FirstOrDefault(x => x.S.Kind == "drain"); var e = dr != null ? AliveE().FirstOrDefault(x => x.Mp > 6) : null;
                    if (e != null) { var d = Cmd(dr, m); d.TargetEnemy = e; return d; }
                }
                return atk.Count > 0 ? atk[0].Cmd : fall;
            }
            catch (Exception ex) { UnityEngine.Debug.LogError("[作戦] " + ex); return fall; }
        }
    }
}
