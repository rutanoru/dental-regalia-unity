// 予兆と 応手・言霊・入れ替え・ターンの 終わり(TK js/battle.js の「予兆と 応手」「言霊と 賭け」「入れ替え」「戦いの 手引き」の 移植)。
//  乱数を 引く 順番は TK と 同じ。敵ごとの 状態は Enemy に 持ち、戦闘の 外には 残さない。
using System;
using System.Collections.Generic;
using System.Linq;

namespace DentalRegalia.Battle
{
    /// <summary>BT.held:捕まった 仲間</summary>
    public sealed class HeldInfo { public PartyMember M; public Enemy E; public string Kind; public double Need; public int Until; }

    /// <summary>登場の 一芸(ENT)</summary>
    public struct EntranceDef { public string Name, Desc; }

    public sealed partial class BattleSystem
    {
        sealed class Hook { public PartyMember M; public string Kind, El; }
        Hook hk;                                   // BT._hk
        bool rel;                                  // BT._rel(予兆の 大技を 受けている)
        readonly List<PartyMember> edge = new List<PartyMember>();   // BT._edge
        HeldInfo held; Enemy numbE; int numbUntil;
        int lure, spT = -1; readonly Dictionary<string, int> sp = new Dictionary<string, int>();   // BT._spT / _sp

        bool InBT(Enemy e) => e != null && e.Alive && En.Contains(e);
        /// <summary>m が 捕まっていれば その 内容</summary>
        public HeldInfo HeldOf(PartyMember m) => held != null && held.M == m && InBT(held.E) ? held : null;
        /// <summary>「痛みを、消してあげよう」の 間は HPが わからない</summary>
        public bool HpHidden => InBT(numbE) && Turn <= numbUntil;

        // 強化・弱体:5ターンで 1段ずつ もどる
        static void AddBuf(PartyMember m, string k, int n) { m.SetBuf(k, JsMath.Clamp(m.Buf(k) + n, -2, 2)); if (k == "atk") m.TAtk = 5; else m.TDef = 5; }
        static void AddBuf(Enemy e, string k, int n) { e.SetBuf(k, JsMath.Clamp(e.Buf(k) + n, -2, 2)); if (k == "atk") e.TAtk = 5; else e.TDef = 5; }
        static bool Tick(ref int b, ref int t)
        {
            if (b == 0) return false; if (t < 0) t = 5; if (--t > 0) return false;
            b -= Math.Sign(b); t = b != 0 ? 3 : 0; return true;
        }

        // ------------------------------------------------------------------
        //  はじめの 仕込み(1度だけ)
        // ------------------------------------------------------------------
        void BossInit()
        {
            foreach (var e in En.ToList())
            {
                if (e.Inited) continue; e.Inited = true; if (e.Role != "") SquadOpen(e);
                var ai = e.Def.Ai; if (ai == null) continue;
                e.Phase = 0; e.Step = 0;
                if (ai.Heads) GrowHeads(e);
                if (ai.Eye) SetEye(e, "fire");
            }
        }
        void SquadOpen(Enemy e)
        {
            if (e.Role == "盾") { e.Cover = Turn + 2; Log($"{e.Name}が 大盾で 仲間を かくしている! 先に くずせ!", 700); }
            if (e.Role == "癒") Log($"{e.Name}は 癒やしの 言葉を つぶやいている……", 560);
            if (e.Role == "溜" && e.Open != null) StartCharge(e, e.Open);
        }
        Enemy GuardOf(Enemy e) => En.FirstOrDefault(x => x != e && x.Alive && x.Role == "盾" && x.Cover >= Turn && !x.St.Has("sleep") && !x.St.Has("paralyze"));

        static readonly (string n, string[] acts)[] HEADS = { ("炎の 首", new[] { "hydFire", "bite" }), ("毒の 首", new[] { "poisonCloud", "poisonAtk", "poisonAtk" }), ("牙の 首", new[] { "bite", "atk", "double" }) };
        /// <summary>ヒュドラの 首の 絵の 位置(体の 絵の x, y, 幅, 高さ の 割合)。HEADS の at</summary>
        public static readonly float[][] HeadRects = { new[] { .27f, 0f, .3f, .29f }, new[] { 0f, .34f, .25f, .27f }, new[] { .65f, .03f, .33f, .28f } };
        void GrowHeads(Enemy b)
        {
            var L = HEADS.Select(H =>
            {
                int hp = Math.Max(1, JsMath.RoundI(b.MHp * 0.13));
                return new Enemy
                {
                    Def = new MonsterDef { Name = H.n, Fam = "snake", Acts = H.acts, Ml = b.Ml, Weak = "fire" }, Name = H.n, Hp = hp, MHp = hp, Mp = 40, Atk = JsMath.RoundI(b.Atk * 0.52), Df = JsMath.RoundI(b.Df * 0.85),
                    Spd = b.Spd, Ml = b.Ml, Weak = "fire", Part = b, Inited = true, Alive = true
                };
            }).ToList();
            En.InsertRange(En.IndexOf(b), L); Reindex();
            foreach (var h in L) EvEnemy(BattleEventKind.EnemyJoined, h);
        }
        void Reindex() { for (int i = 0; i < En.Count; i++) En[i].Index = i; }
        public IEnumerable<Enemy> HeadsOf(Enemy b) => En.Where(x => x.Part == b);
        static void SetEye(Enemy e, string el) { e.Eye = el; e.Resist = el; e.Weak = el == "fire" ? "ice" : el == "ice" ? "fire" : "light"; }
        Enemy JoinFoe(MonsterDef d)
        {
            var n = MkEnemy(D, d, 0, Opt.Diff, En.Any(x => x.Keep)); n.Mini = true; n.Inited = true; n.Exp = JsMath.RoundI(n.Exp / 2.0); n.Gold = JsMath.RoundI(n.Gold / 2.0);
            En.Add(n); Reindex(); return n;
        }

        // ------------------------------------------------------------------
        //  次の 一手
        // ------------------------------------------------------------------
        static int PhaseOf(Enemy e) { var P = e.Def.Ai.Phases; int k = 0; for (int i = 0; i < P.Count; i++) if (e.Hp / (double)e.MHp <= P[i].Hp) k = i; return Math.Max(k, Math.Max(0, e.Phase)); }
        bool Usable(Enemy e, string id)
        {
            var A = EA0(id);
            if (A.Heal != null && e.Boss) return false;
            if (A.Spell != null && e.Mp < D.Spells[A.Spell].Mp) return false;
            if (A.Grab != null) return AliveM().Count > 1 && !(held != null && InBT(held.E));
            if (A.Gim == "swallow") return En.Any(x => x.Mini && x.Alive);
            if (A.Gim == "shell") return !e.Shell;
            if (A.Gim == "armor") return !(e.Armor >= Turn);
            return true;
        }
        string PlanE(Enemy e)
        {
            var ai = e.Def.Ai;
            if (ai == null) { var L = e.Def.Acts.Where(x => Usable(e, x)).ToList(); return L.Count > 0 ? R.Pick(L) : "atk"; }
            if (e.Phase < 0) { e.Phase = 0; e.Step = 0; }
            var seq = ai.Phases[e.Phase].Seq; string id = R.Pick(seq[e.Step++ % seq.Length].Split('|'));
            return Usable(e, id) ? id : "atk";
        }
        string PickMobAct(Enemy e)
        {
            // 同じ 隊の 大技が 1ターンに 重ならない:全体技は 1回・ほかの 特技は 2回まで
            if (spT != Turn) { spT = Turn; sp.Clear(); }
            string Kind(string id) => IsAoeAct(D, id) ? "aoe" : id; int Cnt(string id) => sp.TryGetValue(Kind(id), out var c) ? c : 0;
            var L = e.Def.Acts.Where(id => id == "atk" || Cnt(id) < (IsAoeAct(D, id) ? 1 : 2)).Where(id =>
            {
                var A = EA0(id);
                if (Turn <= 1 && IsAoeAct(D, id) && A.Ch == null) return false;       // 1ターン目に 全体技は 使わない
                if (A.Call) return !e.Called && !e.Mini && AliveE().Count < 4 && En.Count < 6;
                if (A.Cover) return AliveE().Count > 1 && !(e.Cover >= Turn);
                if (A.Pack != null) return AliveE().Count > 1 && e.BufAtk < 2;
                if (A.Grab != null) return Usable(e, id);
                if (A.Heal != null) return e.Role == "癒" ? AliveE().Any(x => x.Hp <= x.MHp * 0.7) : e.Hp <= e.MHp * 0.55;
                return true;
            }).ToList();
            string r = L.Count > 0 ? R.Pick(L) : "atk"; if (r != "atk") sp[Kind(r)] = Cnt(r) + 1; return r;
        }

        // 予兆への 答え wd:言霊 2つで 打ち消す / brk:弱点の 属性 / sw:入れ替え / edge:防御で 見切る / grd:守る
        string AnsOf(string id) { var A = EA0(id); bool mul = JsMath.Or(A.Mul, 0) != 0; return A.Spell != null || A.Wd ? "wd" : A.Brk != null ? "brk" : mul && !A.Pall && !A.Trail ? "sw" : mul || A.Guard ? "edge" : "grd"; }
        static bool CanEdge(EActDef A) => JsMath.Or(A.Mul, 0) != 0 || A.Guard;
        string AnsText(Charge c)
        {
            var A = EA0(c.Id); string k = AnsOf(c.Id); if (S.Ans.TryGetValue(k, out var n) && n >= 2) return "";   // 2度 こたえられたら もう 教えない
            if (k == "wd") return "言霊を 2つ 重ねて 放てば 打ち消せる!";
            if (k == "brk") return A.Fly ? "雷なら 打ち落とせる!" : $"{(A.Brk == "fire" ? "炎" : A.Brk == "ice" ? "氷" : A.Brk == "thunder" ? "雷" : "癒やしの 光")}を ぶつければ 打ち消せる!";
            if (k == "sw") return S.Members.Count > 4 && c.T != null && c.T.Id != "hero" ? $"大ぶりだ! {Nm(c.T)}を 入れ替えれば 空を 切る!" : $"{(c.T != null ? Nm(c.T) : "狙われた 者")}が 防御で 受けきれば 見切れる!";
            return k == "edge" ? "防御で 受けきれば 見切れる!" : "身を 守れ!";
        }
        void AnsOk(string k) { S.Ans.TryGetValue(k, out var n); S.Ans[k] = n + 1; }
        string ChText(Enemy e, string id, string t) { string c = EA0(id).Ch ?? ""; int i = c.IndexOf("{t}", StringComparison.Ordinal); return e.Name + (i < 0 ? c : c.Substring(0, i) + t + c.Substring(i + 3)); }
        void StartCharge(Enemy e, string id)
        {
            var A = EA0(id); bool single = !(A.Breath != null || A.Pall || A.All || (A.Spell != null && D.Spells[A.Spell].Tgt != "enemy"));
            var t = single ? PickPartyTarget() : null;
            e.Charge = new Charge { Id = id, T = t }; Se("up"); Flash("rgba(255,60,40,0.18)", 260); Refresh();
            e.Charge.Txt = ChText(e, id, t != null ? Nm(t) : "味方"); Log(e.Charge.Txt, 700);
            e.Charge.Hint = AnsText(e.Charge); if (e.Charge.Hint != "") Log(e.Charge.Hint, 620);
        }
        /// <summary>2つ以上 重なった 言霊は、敵の 呪文を かき消す</summary>
        void KtCut()
        {
            int n = KtN; KtN = 0; if (n < 2) return;
            foreach (var e in AliveE()) if (e.Charge != null && AnsOf(e.Charge.Id) == "wd") { AnsOk("wd"); BreakCharge(e, $"言霊が {e.Name}の 呪文を かき消した!"); }
        }
        void BreakCharge(Enemy e, string msg = null)
        {
            if (e.Charge == null) return; e.Charge = null; e.Stun = Turn; Se("crit"); PopE(e, "中断!", "#ffe040"); Refresh();
            Log(msg ?? $"{e.Name}の 体勢が くずれた! 技は 不発だ!", 520);
        }

        // ------------------------------------------------------------------
        //  ダメージの 前後
        // ------------------------------------------------------------------
        /// <summary>hitMul:守りの 仕掛けで ダメージが 何倍に なるか(作戦の 見積もりにも 使う)</summary>
        double HitMul(Enemy e, string kind, string el)
        {
            if (e.Bones != 0) return el == "light" ? 1 : 0;
            double k = GuardOf(e) != null ? 0.35 : 1;
            if (e.Armor >= Turn && kind == "phys") k *= 0.25;
            if (e.Shell && el != "fire") k *= 0.45;
            if (e.Stance >= Turn && kind == "phys") k *= 0.3;
            if (e.Charge != null && EA0(e.Charge.Id).Fly && kind == "phys") k *= 0.4;
            if (e.Def.Ai != null && e.Def.Ai.Heads && HeadsOf(e).Any(h => h.Alive)) k *= 0.5;
            return k;
        }
        const string BONE_TIP = "殴っては だめだ。〈癒やし〉の 呪文か 薬で、眠らせて やろう!";
        double? DmgHook(Enemy e, double d)
        {
            if (hk == null || d <= 0) return d;
            string kind = hk.Kind, el = hk.El; var m = hk.M; var A = e.Charge != null ? EA0(e.Charge.Id) : null;
            if (e.Bones != 0)
            {
                if (el == "light") { Log("聖なる 光が、骨を やさしく つつむ……", 420); e.Hp = 0; e.NoRise = true; return 0.6; }
                PopE(e, "Miss", "#fff"); e.BoneHits++; Log(e.BoneHits > 1 ? BONE_TIP : "骨は くだいても 寄りあつまる! 癒やしの 光なら……!", 480); return null;
            }
            d *= HitMul(e, kind, el);
            { var g = GuardOf(e); if (g != null && g.GuardT != Turn) { g.GuardT = Turn; Log($"{g.Name}の 大盾が 仲間を 守る!", 300); } }
            if (e.Armor >= Turn) { if (kind == "mag") { e.Armor = -1; Se("crit"); Log($"魔法で {e.Name}の 砂の 鎧が くずれた!", 420); } else Log("砂の 鎧が 刃を 受けながす!", 240); }
            if (e.Shell) { if (el == "fire") { e.Shell = false; Se("crit"); Log($"{e.Name}の 氷の 殻が くだけ散った!", 460); } else Log("氷の 殻が 攻撃を はばむ!", 240); }
            if (A != null && A.Brk != null && A.Brk == el) { if (AnsOf(e.Charge.Id) == "brk") AnsOk("brk"); BreakCharge(e, A.Fly ? $"雷に うたれて {e.Name}が 落ちてきた!" : $"{ELN[el]}が 技を 打ち消した! {e.Name}は ひるんでいる!"); }
            // 蝕の 膜を 穿つと、たまった 力が もれだす
            else if (A != null && e.HolyLock && PfOf(m) && R.Next() < 0.5) BreakCharge(e, "膜の 穴から、たまった 力が もれだした!");
            if (e.Stance >= Turn && kind == "phys" && m != null && m.Hp > 0) { Log($"{e.Name}の 盾が 刃を はね返す!", 300); HurtA(m, Math.Min(S.Mhp(m) * 0.3, d * 1.2)); }
            return d;
        }
        void WeakHit(Enemy e, string el)
        {
            if (ElemMul(e, el) <= 1 || e.Bones != 0) return;
            S.Wk.Add(e.Def.Name);
            int i = q != null ? q.FindIndex(a => a.E == e) : -1;
            Log(i >= 0 && !e.Boss ? $"弱点を ついた! {e.Name}は よろめいた!" : "弱点を ついた!", 200);
            if (i >= 0 && !e.Boss) { var a = q[i]; q.RemoveAt(i); q.Add(a); }    // 次の 行動が 遅れる
        }
        /// <summary>捕まえている 敵に 十分な 手傷を 負わせると 仲間が 自由に なる</summary>
        void HeldHit(Enemy e, double d)
        {
            var h = held; if (h == null || h.E != e) return; h.Need -= d; if (h.Need > 0 && e.Hp > 0) return;
            held = null; Log(h.Kind == "web" ? $"糸が 切れた! {Nm(h.M)}は 自由に なった!" : $"影が ほどけた! {Nm(h.M)}は 自由に なった!", 460);
        }
        Enemy CoverFor(Enemy t)
        {
            if (t == null || t.Part != null) return t; var c = AliveE().FirstOrDefault(x => x != t && x.Cover >= Turn && !x.St.Has("sleep") && !x.St.Has("paralyze")); if (c == null) return t;
            Log($"{c.Name}が {t.Name}を かばった!", 300); return c;
        }
        /// <summary>倒れる ところを 差しかえる(true なら まだ 倒れない)</summary>
        bool DeathHook(Enemy e)
        {
            if (JsMath.Or(e.Def.Rise, 0) != 0 && !e.NoRise && !e.Rose)
            {
                e.Rose = true; if (hk != null && hk.El == "light") return false;
                e.Hp = 1; e.Bones = Turn + 1; e.Charge = null; e.St.Clear(); e.Shell = false; Se("collapse"); Refresh();
                Log($"{e.Name}は 骨の 山に なった……", 420); Log("……骨が カタカタと 鳴っている! まだ 終わっていない!", 700); if (S.BonesSeen.Contains(e.Def.Name)) Log(BONE_TIP, 800); return true;
            }
            if (e.Bones != 0) { e.Bones = 0; Log($"{e.Name}は 静かに 灰へ 還っていった……", 520); }
            if (e.Part != null && hk != null && hk.El == "fire") e.Burnt = true;
            return false;
        }
        void AfterKill(Enemy e)
        {
            if (e.Part != null) { e.CutT = Turn; if (e.Burnt) Log("切り口が 焼けて ふさがった! もう 生えてこない!", 460); return; }
            foreach (var h in HeadsOf(e)) h.Alive = false;
            if (held != null && held.E == e) { var m = held.M; held = null; if (m.Hp > 0) Log($"{Nm(m)}は 自由に なった!", 300); }
        }
        /// <summary>癒やしの 光は 骨の 眠りも 守る(呪文でも 薬でも)</summary>
        void PurgeBones() { foreach (var e in AliveE()) if (e.Bones != 0) { Log("癒やしの 光が、骨にも ふりそそぐ……", 460); e.NoRise = true; hk = new Hook { Kind = "mag", El = "light" }; KillE(e); } }

        void PhaseUp(Enemy e, int k)
        {
            var p = e.Def.Ai.Phases[k]; e.Phase = k; e.Step = 0; if (e.Charge == null) e.Next = null; e.GateT = Turn;
            if (!string.IsNullOrEmpty(p.Say)) { Se("boss"); Shake(300); Log(e.Name + p.Say, 800); }
            if (p.On != null) SpecialAct(e, p.On, EA0(p.On));
        }
        const double GATE = 0.4;    // 段階が 変わった ターンは 気迫が 刃を おしもどす
        double GateDmg(Enemy e, double d)
        {
            if (!e.Boss || e.Def.Ai == null || e.Phase < 0) return d; var P = e.Def.Ai.Phases;
            double cap = Math.Max(1, e.Hp - Math.Ceiling(e.MHp * 0.06));
            if (e.GateT == Turn) return Math.Min(d * GATE, cap);
            if (e.Phase + 1 >= P.Count) return d; double room = e.Hp - e.MHp * P[e.Phase + 1].Hp; if (d <= room) return d;
            return Math.Min(Math.Max(1, room) + (d - Math.Max(0, room)) * GATE, cap);
        }

        // ------------------------------------------------------------------
        //  芸
        // ------------------------------------------------------------------
        void SpecialAct(Enemy e, string id, EActDef A)
        {
            if (A.Pack != null) { Log($"{e.Name}は {A.Msg}", 380); Se("up"); foreach (var x in AliveE()) if (x.Bones == 0) { AddBuf(x, A.Pack, 1); PopE(x, "攻↑", "#ffb060"); } Log("群れの 攻撃力が 上がった!", 400); return; }
            if (A.Call)
            {
                e.Called = true; Log($"{e.Name}は 指笛を 吹いた!", 420);
                if (R.Next() < 0.7) { var n = MkEnemy(D, e.Def, e.R, Opt.Diff, e.Keep); n.Mini = true; n.Inited = true; En.Add(n); Reindex(); NameEnemies(); Se("enc"); EvEnemy(BattleEventKind.EnemyJoined, n, text: "call"); Log($"{e.Def.Name}が 駆けつけた!", 460); }
                else Log("……だれも 来なかった。", 420);
                return;
            }
            if (A.Cover) { e.Cover = Turn + 1; Se("up"); Refresh(); Log($"{e.Name}は 仲間の 前に 立ちはだかった!", 460); return; }
            if (A.Grab != null)
            {
                var L = AliveM().Where(x => !x.Defend).ToList(); var m = PickPartyTarget(L.Count > 0 ? R.Pick(L) : null); if (m == null) return; bool web = A.Grab == "web";
                held = new HeldInfo { M = m, E = e, Kind = A.Grab, Need = web ? 1 : e.MHp * 0.14, Until = Turn + 2 }; m.Defend = false; Se("dark"); PopA(m, "捕"); Refresh();
                Log(web ? $"{e.Name}の 糸が {Nm(m)}を からめとった!" : $"{e.Name}の 影が {Nm(m)}を つかまえた!", 480); Log(web ? $"{e.Name}を 攻撃すれば 糸は 切れそうだ!" : "深手を 負わせれば ほどけそうだ!", 520); return;
            }
            switch (A.Gim)
            {
                case "split":
                    {
                        var d = new MonsterDef { Name = "ちびゼリー", Fam = "jelly", Pal = 0, Reg = 0, Ml = 3, Acts = new[] { "atk" }, Weak = "fire", HpM = 1 };
                        Log($"{e.Name}の 体が ちぎれて、ちびゼリーに なった!", 520); Se("sleep");
                        var a = JoinFoe(d); var b = JoinFoe(d); a.Name = "ちびゼリーA"; b.Name = "ちびゼリーB";
                        EvEnemy(BattleEventKind.EnemyJoined, a, text: "split"); EvEnemy(BattleEventKind.EnemyJoined, b, text: "split"); return;
                    }
                case "swallow":
                    {
                        var L = En.Where(y => y.Mini && y.Alive).ToList(); if (L.Count == 0) return; var x = R.Pick(L); x.Alive = false; EvEnemy(BattleEventKind.EnemyFled, x);
                        int v = JsMath.RoundI(e.MHp * 0.12), b = e.Hp; e.Hp = Math.Min(e.MHp, e.Hp + v);
                        Log($"{e.Name}は {x.Name}を のみこんだ!", 460); EvEnemy(BattleEventKind.EnemyHealed, e, e.Hp - b); Se("heal"); Log($"{e.Name}の HPが {e.Hp - b} 回復した!", 380); return;
                    }
                case "armor": e.Armor = Turn + 2; Se("up"); Refresh(); Log($"{e.Name}は 砂の 鎧を まとった!", 460); Log("刃が 通りそうに ない。魔法なら、あるいは……", 520); return;
                case "shell": e.Shell = true; Se("ice"); Refresh(); Log($"{e.Name}は ぶあつい 氷の 殻に つつまれた!", 520); return;
                case "stance": e.Stance = Turn + 1; Se("up"); Refresh(); Log($"{e.Name}は 大盾を 門のように かまえた!", 460); Log("正面からの 刃は、はね返されそうだ!", 480); return;
                case "numb":
                case "wave":
                    {
                        bool numb = A.Gim == "numb"; Se("dark"); Flash("#8a80b0", 500); Log(numb ? $"{e.Name}「……痛みを、消してあげよう」" : $"{e.Name}から 虚無の 波が ひろがった!", 620);
                        bool any = false;
                        foreach (var m in BattleM()) if (m.BufAtk > 0 || m.BufDef > 0 || m.Regen > 0 || m.Dodge > 0 || m.Wall > 0) { any = true; m.BufAtk = Math.Min(0, m.BufAtk); m.BufDef = Math.Min(0, m.BufDef); m.Regen = m.Dodge = 0; m.Wall = -1; }
                        if (e.BufAtk < 0) e.BufAtk = 0; if (e.BufDef < 0) e.BufDef = 0;
                        if (any) Log("味方に かかった 力が、かき消された!", 460);
                        if (numb) { numbE = e; numbUntil = Turn + 2; Log("傷の 痛みが わからない……! いま どれだけ 傷ついている?", 620); }
                        Refresh(); return;
                    }
            }
        }

        // ------------------------------------------------------------------
        //  ターンの 終わり
        // ------------------------------------------------------------------
        void TurnEnd()
        {
            var h = held;
            if (h != null)
            {
                if (!InBT(h.E) || h.M.Hp <= 0) held = null;
                else if (Turn >= h.Until) { held = null; if (h.Kind != "web") { Log($"影が {Nm(h.M)}を しめあげた!", 420); HurtA(h.M, S.Mhp(h.M) * 0.5, "dark"); } else Log($"{Nm(h.M)}は 糸から ぬけだした!", 380); }
            }
            bool da = false, dd = false;
            foreach (var m in BattleM())
            {
                if (m.Hp > 0 && m.Regen > 0) { m.Regen--; if (m.Hp < S.Mhp(m)) HealA(m, S.Mhp(m) * 0.1); }
                if (Tick(ref m.BufAtk, ref m.TAtk)) da = true; if (Tick(ref m.BufDef, ref m.TDef)) dd = true;
            }
            if (da) Log("味方の 攻撃力の 変化が うすれてきた。", 320); if (dd) Log("味方の 防御力の 変化が うすれてきた。", 320);
            foreach (var e in AliveE())
            {
                if (Tick(ref e.BufAtk, ref e.TAtk)) Log($"{e.Name}の 攻撃力が もとに もどっていく。", 320);
                if (Tick(ref e.BufDef, ref e.TDef)) Log($"{e.Name}の 防御力が もとに もどっていく。", 320);
            }
            foreach (var e in En.ToList())
            {
                if (e.Alive && e.Bones != 0 && Turn >= e.Bones) { e.Bones = 0; e.Hp = Math.Max(1, JsMath.RoundI(e.MHp * (e.Def.Rise ?? 0))); e.NoRise = true; S.BonesSeen.Add(e.Def.Name); Se("boss"); Shake(500); Refresh(); Log($"骨が 組みあがり、{e.Name}が 立ちあがった!", 700); }
                if (e.Part != null && !e.Alive && !e.Burnt && e.Part.Alive && Turn - e.CutT >= 4) { e.Alive = true; e.Hp = JsMath.RoundI(e.MHp * 0.7); e.St.Clear(); e.Charge = null; Se("poison"); Refresh(); Log($"切り口から {e.Name}が 生えてきた!", 560); }
            }
            // ボスの 段階・次の 一手の 予兆
            foreach (var e in AliveE())
            {
                if (!e.Boss || e.Bones != 0 || e.St.Has("sleep") || e.St.Has("paralyze")) continue;
                var ai = e.Def.Ai;
                if (ai != null)
                {
                    if (e.Phase < 0) { e.Phase = 0; e.Step = 0; }
                    if (ai.Eye && Turn % 3 == 0) { string el = e.Eye == "fire" ? "ice" : e.Eye == "ice" ? "thunder" : "fire"; SetEye(e, el); Se("magic"); Refresh(); Log($"{e.Name}の 瞳が {(el == "fire" ? "赤く 燃えあがった" : el == "ice" ? "青く 凍てついた" : "金に かがやいた")}!", 560); }
                    int k = PhaseOf(e); if (k > e.Phase) PhaseUp(e, k);
                }
                if (e.Charge != null) continue;
                e.Next = PlanE(e); if (EA0(e.Next).Ch != null) { string id = e.Next; e.Next = null; StartCharge(e, id); }
            }
        }

        // 見切り:予兆を 読んで 身を 守り、大技を 受けきると、次の 攻撃か 回復が 強くなる
        const double EDGE = 2;
        void EdgeOn(PartyMember m) { if (edge.Contains(m)) return; m.Edge = true; edge.Add(m); }
        void EdgeShow()
        {
            var L = edge.Where(m => m.Hp > 0).ToList(); edge.Clear(); if (L.Count == 0) return;
            foreach (var m in L) { m.Mp = Math.Min(S.Mmp(m), m.Mp + (int)Math.Ceiling(S.Mmp(m) * 0.06)); PopA(m, "見切り"); }
            Se("up"); Refresh(); Log($"{(L.Count > 1 ? "みんなは" : Nm(L[0]) + "は")} みごとに 見切った! 次の 手に 力が みなぎる!", 480);
        }

        // ------------------------------------------------------------------
        //  言霊と 賭け
        // ------------------------------------------------------------------
        public const int KT_MAX = 3; public const double LURE = 1.25;
        /// <summary>灯っている 言霊(0〜3)・この ターンに 放った 数</summary>
        public int Kt, KtN; public bool KtHold; public double KtBad = 1;
        int askT;
        public double KtMul(int n) => n > 0 ? Diff.Kt[Math.Min(n, KT_MAX) - 1] : 1;
        public static string KtDots(int n) => new string('●', n) + new string('○', KT_MAX - n);
        /// <summary>「叡智の問い」を 出す ターンか(quizNow)。std:雑魚は 最初の 1ターンだけ・ボスは 毎ターン</summary>
        public bool QuizNow(string mode)
        {
            if (Opt.NoQuiz || Diff.IsPatient || mode == "off") return false; if (string.IsNullOrEmpty(mode)) mode = "std";
            return mode == "turn" || (mode == "half" && Turn % 2 == 1) || (Boss && (mode == "boss" || mode == "std")) || (mode == "std" && Turn == 1);
        }
        /// <summary>askTurn の 前半:この ターンに 問うなら true(ターンに 1回だけ)。患者様は 1ターンおきに ひとりでに 灯る</summary>
        public bool AskNeeded(string mode)
        {
            if (askT == Turn) return false; askT = Turn;
            if (Diff.IsPatient) { if (Turn % 2 == 1) KtAnswer(true, false); return false; }
            return QuizNow(mode);
        }
        /// <summary>「賭ける」を 出すか(言霊の 話を 聞いた あと・2つ 灯っていない とき)</summary>
        public bool CanBet => Kt < KT_MAX - 1 && (S.Kid ? S.Tips.Contains("k_kt") : S.Tips.Contains("kt"));
        /// <summary>外した ときに この ターンの 力が 落ちるか(国試浪人)</summary>
        public double MissMul => Diff.QNg;
        /// <summary>答えた 結果。bet:当たれば 2つ、外せば 1つ 消える。消す ものが 無ければ このターンの 力が 落ちる</summary>
        public int KtAnswer(bool ok, bool bet)
        {
            int b = Kt; KtBad = 1;
            if (ok) Kt = Math.Min(KT_MAX, b + (bet ? 2 : 1));
            else { if (bet && b > 0) Kt = b - 1; else if (bet) KtBad = 0.7; KtBad = Math.Min(KtBad, Diff.QNg); }
            return Kt;
        }
        double KtFire()
        {
            int n = KtHold ? 0 : Kt; double bad = KtBad; KtBad = 1; KtN = n;
            if (n > 0) Kt = 0; lure = Kt >= KT_MAX ? Turn : 0; return KtMul(n) * bad;
        }
        void KtShow()
        {
            if (lure == Turn) { Se("dark"); Log("三つの 光が 敵を 引きよせる! 攻撃が 激しくなる!", 560); }
            int n = KtN; if (n < 2) return; Se("up"); Flash("rgba(255,236,160,0.45)", 320);
            Log(n >= KT_MAX ? "三つの 言霊が ひとつに 重なる! 光が あふれだす!" : "二つの 言霊が ひびきあう!", 520);
            if (n >= KT_MAX) { foreach (var m in AliveM()) { int v = JsMath.RoundI(S.Mhp(m) * 0.2); m.Hp = Math.Min(S.Mhp(m), m.Hp + v); EvActor(BattleEventKind.ActorHealed, m, v); } Refresh(); }
        }

        // ------------------------------------------------------------------
        //  入れ替え(1ターン 1人)
        // ------------------------------------------------------------------
        public int SwapT; readonly HashSet<string> ent = new HashSet<string>();
        public static readonly IReadOnlyDictionary<string, EntranceDef> Entrances = new Dictionary<string, EntranceDef>
        {
            { "rin", new EntranceDef { Name = "精霊の 息吹", Desc = "全員の HPを 4分の1 回復" } }, { "ganz", new EntranceDef { Name = "仁王立ち", Desc = "次の ターンまで 敵の 狙いを 引き受ける" } },
            { "salt", new EntranceDef { Name = "見ぬく 目", Desc = "敵全体の 防御力を 下げ、弱点を あばく" } }, { "nox", new EntranceDef { Name = "影わたり", Desc = "分身を まとって 現れる(次の 2回を かわす)。敵を 毒に する" } },
            { "masha", new EntranceDef { Name = "いたずら火花", Desc = "敵の 防御の 構えや 鎧・殻を はがす" } }, { "vice", new EntranceDef { Name = "黒槍の 一喝", Desc = "敵全体の 攻撃力を 下げる" } },
            { "puru", new EntranceDef { Name = "ぷるぷる しずく", Desc = "全員の 状態異常を なおす" } }, { "yata", new EntranceDef { Name = "風よみ", Desc = "敵の「ため」を ひとつ 打ち消す" } },
            { "grin", new EntranceDef { Name = "ときの 声", Desc = "全員の 攻撃力を 上げる" } }, { "pokkle", new EntranceDef { Name = "森の めぐみ", Desc = "全員の MPを 1割 回復" } },
            { "iwao", new EntranceDef { Name = "岩の 壁", Desc = "全員の 防御力を 上げる" } }, { "kohaku", new EntranceDef { Name = "竜の おたけび", Desc = "敵全体を すくませる(ボスには 効かない)" } },
            { "ciel", new EntranceDef { Name = "子守歌", Desc = "全員が 3ターン 少しずつ 回復する" } }, { "lux", new EntranceDef { Name = "灯の 誓い", Desc = "言霊が ひとつ 灯る" } },
        };
        public List<PartyMember> SwapIns() => S.Members.Skip(4).Where(m => m.Hp > 0).ToList();
        public List<PartyMember> SwapOuts() => BattleM().Where(m => m.Id != "hero" && HeldOf(m) == null).ToList();
        public bool SwapOk => SwapT != Turn && SwapIns().Count > 0 && SwapOuts().Count > 0;
        /// <summary>「だれを よぶ?」の 説明</summary>
        public string EntranceHelp(PartyMember m) => (Entrances.TryGetValue(m.Id, out var x) && !ent.Contains(m.Id) ? $"登場〈{x.Name}〉 {x.Desc}。" : "") + "入った ターンは 動けない。";

        public BattleStep Swap(PartyMember o, PartyMember n)
        {
            var st = Begin(); SwapDo(o, n);
            // 膜や 火花で 敵が いなくなることは ない。結果は 次の RunTurn で 決まる
            Refresh(); return End(st);
        }
        void SwapDo(PartyMember o, PartyMember n)
        {
            int a = S.Members.IndexOf(o), b = S.Members.IndexOf(n); if (a < 0 || b < 0) return;
            S.Members[a] = n; S.Members[b] = o; SwapT = Turn; n.EntTurn = Turn; n.Defend = o.Defend = false;
            Ev(new BattleEvent { Kind = BattleEventKind.Swap, Member = n, Other = o, HpAfter = n.Hp, MpAfter = n.Mp }); Refresh(); ClearLog(); Log($"{Nm(o)}は 下がり、{Nm(n)}が とびだした!", 480);
            foreach (var e in En) if (e.Alive && e.Charge != null && e.Charge.T == o)
                {
                    if (AnsOf(e.Charge.Id) == "sw") { e.Charge.Miss = true; e.Charge.T = null; e.Charge.Hint = ""; e.Charge.Txt = $"{e.Name}は {Nm(o)}を 見うしなった!"; Log(e.Charge.Txt, 560); }
                    else { e.Charge.T = n; e.Charge.Txt = ChText(e, e.Charge.Id, Nm(n)); e.Charge.Hint = AnsText(e.Charge); Log($"{e.Name}の 狙いは {Nm(n)}に うつった!", 560); }
                }
            if (!Entrances.TryGetValue(n.Id, out var E) || !ent.Add(n.Id)) return;
            Se("up"); Log($"{Nm(n)}の {E.Name}!", 380); Entrance(n); Refresh();
        }
        void Entrance(PartyMember m)
        {
            switch (m.Id)
            {
                case "rin": foreach (var a in AliveM()) { int b = a.Hp; a.Hp = Math.Min(S.Mhp(a), a.Hp + JsMath.RoundI(S.Mhp(a) * 0.25)); if (a.Hp > b) EvActor(BattleEventKind.ActorHealed, a, a.Hp - b); } PurgeBones(); break;
                case "ganz": m.Wall = Turn + 1; break;
                case "salt":
                    {
                        foreach (var e in AliveE()) { AddBuf(e, "def", -1); if (e.Weak != null) S.Wk.Add(e.Def.Name); }
                        var x = AliveE().FirstOrDefault(e => e.Weak != null && e.Part == null); if (x != null) Log($"{x.Name}の 弱点は {string.Join("と ", x.Weak.Split(',').Select(w => ElemName(w)))}だ!", 700); break;
                    }
                case "nox": m.Dodge = 2; foreach (var e in AliveE()) if (e.Bones == 0 && !e.Metal && (!e.Boss || R.Next() < 0.5)) e.St.Set("poison", Math.Min(3, e.St.Get("poison") + 1)); break;
                case "masha":
                    {
                        int n = 0; foreach (var e in AliveE()) { if (e.Armor >= Turn || e.Shell || e.Stance >= Turn || e.Cover >= Turn) n++; e.Armor = e.Stance = e.Cover = -1; e.Shell = false; }
                        Log(n > 0 ? "火花が 守りを はじきとばした!" : "ぱちぱちと 火花が 散った。", 420); break;
                    }
                case "vice": foreach (var e in AliveE()) AddBuf(e, "atk", -1); break;
                case "puru": foreach (var a in AliveM()) a.St.Clear(); break;
                case "yata": { var e = AliveE().FirstOrDefault(x => x.Charge != null); if (e != null) BreakCharge(e, $"ヤタの 羽音に、{e.Name}の 気が それた! 技は 不発だ!"); else Log("ヤタは 風の においを かいでいる。", 380); break; }
                case "grin": foreach (var a in AliveM()) AddBuf(a, "atk", 1); break;
                case "pokkle": foreach (var a in AliveM()) MpUp(a, 0.1); break;
                case "iwao": foreach (var a in AliveM()) AddBuf(a, "def", 1); break;
                case "kohaku": foreach (var e in AliveE()) if (!e.Boss && e.Part == null && !e.Metal) e.Stun = Turn; break;
                case "ciel": foreach (var a in AliveM()) a.Regen = Math.Max(a.Regen, 3); break;
                case "lux": Kt = Math.Min(KT_MAX, Kt + 1); break;
            }
        }
        /// <summary>前の 全員が 倒れても、後ろに 立てる 仲間が いれば ひとりでに 前へ 出る</summary>
        bool ReserveIn()
        {
            var ins = SwapIns(); if (ins.Count == 0) return false;
            // 膜の 敵には 聖剣と 聖杖が 要る:持ち主は 下がらず、剣と 杖の 光で 立ち上がる
            var keep = En.Any(e => e.Alive && e.HolyLock) ? BattleM().Where(m => m.Hp <= 0 && (GzOf(m) || PfOf(m))).ToList() : new List<PartyMember>();
            foreach (var m in keep) { m.Hp = (int)Math.Ceiling(S.Mhp(m) * 0.5); m.St.Clear(); m.Defend = false; EvActor(BattleEventKind.ActorRevived, m); }
            var outs = BattleM().Where(m => m.Hp <= 0).OrderBy(m => m.Id == "hero" ? 1 : 0).ToList(); var L = new List<string>();   // 主人公の 場所は 最後に
            while (ins.Count > 0 && outs.Count > 0)
            {
                var o = outs[0]; outs.RemoveAt(0); var n = ins[0]; ins.RemoveAt(0); int a = S.Members.IndexOf(o), b = S.Members.IndexOf(n);
                S.Members[a] = n; S.Members[b] = o; n.EntTurn = Turn; n.Defend = o.Defend = false;
                foreach (var e in En) if (e.Charge != null && e.Charge.T == o) { e.Charge.T = n; e.Charge.Txt = ChText(e, e.Charge.Id, Nm(n)); }
                Ev(new BattleEvent { Kind = BattleEventKind.Swap, Member = n, Other = o, HpAfter = n.Hp, MpAfter = n.Mp }); L.Add(Nm(n));
            }
            held = null; numbE = null; Se("up"); Refresh(); ClearLog(); Log("前の みんなが 倒れた!", 480); if (L.Count > 0) Log($"{string.Join("と ", L)}が 前へ 出た!", 760); if (keep.Count > 0) Log($"聖なる 光が、{string.Join("と ", keep.Select(Nm))}を 立ち上がらせた!", 760);
            return true;
        }

        // ------------------------------------------------------------------
        //  戦いの 手引き(はじめて 出会った 場面で 1回だけ)
        // ------------------------------------------------------------------
        int tipT, tipN;
        /// <summary>出すべき 手引きの 文(もう 読んだ・この ターンに 出した なら null)。出したら 覚える</summary>
        public string TakeTip(string k)
        {
            if (S.Kid) return BattleTips.TakeKid(S, k);
            if (S.Tips.Contains(k) || tipT == Turn || (tipN >= 2 && k != "edge")) return null;      // 1ターンに ひとつ、1戦に ふたつまで
            S.Tips.Add(k); tipT = Turn; tipN++; return BattleTips.Body(k, Diff.IsPatient);
        }
        /// <summary>敵の ための 文(手引き「敵の 予兆」の 頭に 出す)</summary>
        public string ChargeLine => AliveE().Where(e => e.Charge != null).Select(e => e.Charge.Txt).FirstOrDefault() ?? "";
        public bool AnyCharge => AliveE().Any(e => e.Charge != null && !e.St.Has("sleep"));
    }

    /// <summary>戦いの 手引き(battle.js TIPS / KID_TIP)</summary>
    public static class BattleTips
    {
        public static readonly IReadOnlyList<string> Keys = new[] { "kt", "bet", "edge", "swap", "wpn", "bag" };
        public static string Title(string k) => k == "kt" ? "言霊" : k == "bet" ? "賭ける" : k == "edge" ? "敵の 予兆" : k == "swap" ? "入れ替え" : k == "wpn" ? "武器の 性格" : k == "bag" ? "作戦で 使う 道具" : k;
        public static string Body(string k, bool patient)
        {
            switch (k)
            {
                case "kt": return (patient ? "言霊は 1ターンおきに ひとりでに 灯る。" : "問いに 正しく 答えると 言霊が 灯る。") + "放てば その ターンの 力が 上がる。\n命令の 下の「放つ|ためる」で 切りかえ。ためれば 次へ もちこせる。";
                case "bet": return "自信の ある 問いには「賭ける」。当たれば 言霊は ふたつ 灯る。\n外せば ひとつ 消える。消す ものが 無ければ、その ターンの 力が 落ちる。";
                case "edge": return "敵が 力を ためたら、次に 大技が くる。答えは 技で ちがう。\n打撃……「防御」で 受ければ〈見切り〉。次の 手が 強くなる\n呪文……言霊を 2つ 重ねて 放ち、打ち消す\n炎や 氷……反対の 属性で 打ち消す(防御は 半分)\n大ぶり……狙われた 仲間を 入れ替えて、空を 切らせる";
                case "swap": return "後ろの 仲間と 1ターンに 1人 かわれる。\n入った 仲間は 動けないが、戦いに 1度だけ〈登場の 一芸〉を する。";
                case "wpn": return "説明に ★の ある 武器は、それぞれ 性格が ちがう。\n攻撃力の 高さか、次の 相手に 合う 性格か。よく 見て 選ぼう。";
                case "bag": return "作戦を 任せた 仲間は、自分の 判断で 道具も 使う。\nとっておきたい 物は「作戦で 使う 道具」で 印を 外そう。";
            }
            return "";
        }
        public static string TakeKid(BattleParty p, string k)
        {
            string t = k == "kt" ? "正しく 答えると 言霊が 灯る。みんなの 力が 上がるぞ!" : k == "bet" ? "自信が あれば「賭ける」。当たれば 言霊が ふたつ 灯る。" : null;
            return t != null && p.Tips.Add("k_" + k) ? t : null;
        }
        /// <summary>戦闘の 外で 出す とき(装備画面の wpn・作戦画面の bag)</summary>
        public static string Take(BattleParty p, string k, bool patient) { if (p.Kid) return TakeKid(p, k); return p.Tips.Add(k) ? Body(k, patient) : null; }
        public const string Unread = "まだ 出会って いない。";
    }
}
