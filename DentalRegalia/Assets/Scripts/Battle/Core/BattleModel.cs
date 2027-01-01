// 戦う者の 状態(TK の S.mem[id] と mkEnemy の戻り値)と、パーティの能力値の式(js/state.js)。
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DentalRegalia.Battle
{
    /// <summary>状態異常(battle.js 7: poison/sleep/paralyze/silence)。値は 1、沈黙だけ残りターン数。</summary>
    public sealed class StatusSet
    {
        readonly Dictionary<string, int> d = new Dictionary<string, int>();
        public bool Has(string k) => k != null && d.TryGetValue(k, out var v) && v != 0;
        public int Get(string k) => k != null && d.TryGetValue(k, out var v) ? v : 0;
        public void Set(string k, int v) { if (k != null) d[k] = v; }
        public bool Remove(string k) => k != null && d.Remove(k);
        public void Clear() => d.Clear();
        public IEnumerable<string> Active => d.Where(p => p.Value != 0).Select(p => p.Key);
    }

    /// <summary>仲間1人(state.js mkMember)。</summary>
    public sealed class PartyMember
    {
        public string Id;
        public int Lv = 1;
        public long Exp;
        public int Hp, Mp;
        /// <summary>w/s/h/a → 装備id</summary>
        public Dictionary<string, string> Eq = new Dictionary<string, string> { { "w", null }, { "s", null }, { "h", null }, { "a", null } };
        /// <summary>みなもと(種)で 上がった分</summary>
        public Dictionary<string, int> Seed = new Dictionary<string, int>();
        public StatusSet St = new StatusSet();
        public bool Defend;
        /// <summary>BT.pbuf[id].atk / def(-2..2)</summary>
        public int BufAtk, BufDef;
        /// <summary>強化・弱体の 残り ターン(battle.js addBuf/tickBuf。-1=未設定)</summary>
        public int TAtk = -1, TDef = -1;
        /// <summary>pbuf の 残り:盾(この ターンまで 狙いを 引き受ける)・分身の 残り・回復の 残り・見切り</summary>
        public int Wall = -1, Dodge, Regen;
        public bool Edge;
        /// <summary>_ent:前へ 出た ターン(その ターンは 動けない)</summary>
        public int EntTurn = -1;
        public int Buf(string k) => k == "atk" ? BufAtk : BufDef;
        public void SetBuf(string k, int v) { if (k == "atk") BufAtk = v; else BufDef = v; }
        /// <summary>戦いの はじめ・終わりに 戦闘だけの 値を 消す(BT.pbuf)</summary>
        public void ResetBattle() { BufAtk = BufDef = 0; TAtk = TDef = -1; Wall = -1; Dodge = Regen = 0; Edge = false; EntTurn = -1; Defend = false; }
    }

    /// <summary>ため(battle.js startCharge の e.charge)</summary>
    public sealed class Charge
    {
        public string Id, Txt = "", Hint = "";
        public PartyMember T;
        public bool Miss;
    }

    /// <summary>敵1体(battle.js 54-61 mkEnemy の戻り値)。</summary>
    public sealed class Enemy
    {
        public MonsterDef Def;
        public string Name;
        public int Hp, MHp, Mp, Atk, Df, Spd, Exp, Gold;
        public double Ml;
        public StatusSet St = new StatusSet();
        public int BufAtk, BufDef;
        public bool Alive = true, Boss, Metal;
        public string Weak, Resist;
        /// <summary>戦場に並んだ順(BT.en の添字)。</summary>
        public int Index;
        /// <summary>nakama.js 3391-3468 蝕の 膜(聖杖パーフォリンで 開き、聖剣グランザイムで とどめ)</summary>
        public bool HolyLock;
        public int PoreUntil = -1, LockSeq = -1, AbsSeq = -1, HintT = int.MinValue;
        /// <summary>息・魔法の 倍率(kinri.js e.magM。ボスだけ)</summary>
        public double MagM = 1;
        /// <summary>mkEnemy の r(仲間を 呼ぶ ときに 使う)</summary>
        public int? R;
        /// <summary>幼いころ・裏の 敵(経験値と お金が 前の 量)。呼ばれて 来る 敵も 同じに する</summary>
        public bool Keep;
        /// <summary>役割つきの 隊:盾 / 溜 / 癒 と、はじめから ためている 技</summary>
        public string Role = "", Open;
        /// <summary>途中で 増えた 敵・ヒュドラの 首(体は Part)</summary>
        public bool Mini, Burnt, Stolen, Called, Shell, Rose, NoRise, Inited;
        public Enemy Part;
        /// <summary>この ターンまで:砂の鎧・構え・かばう・気絶。Bones は 立ちあがる ターン(0=骨では ない)</summary>
        public int Armor = -1, Stance = -1, Cover = -1, Stun = -1, Bones, BoneHits, CutT, GateT = -1, GuardT = -1;
        public int Phase = -1, Step;     // e.ai {ph, i}(-1=まだ 無い)
        public string Eye, Next;
        public Charge Charge;
        public int TAtk = -1, TDef = -1;
        /// <summary>戦う 前の 姿の 写し(「もう一度」)</summary>
        public Enemy Fresh() { var e = (Enemy)MemberwiseClone(); e.St = new StatusSet(); e.BufAtk = e.BufDef = 0; e.Charge = null; return e; }
        public int Buf(string k) => k == "atk" ? BufAtk : BufDef;
        public void SetBuf(string k, int v) { if (k == "atk") BufAtk = v; else BufDef = v; }
    }

    /// <summary>パーティ(TK の S のうち 戦闘に要る分)と 能力値の式。</summary>
    public sealed class BattleParty
    {
        public readonly BattleData D;
        public string HeroName = "アリア";
        /// <summary>S.party の順(先頭4人が戦う)。</summary>
        public List<PartyMember> Members = new List<PartyMember>();
        public long Gold;
        public Dictionary<string, int> Items = new Dictionary<string, int>();
        /// <summary>S.equips(装備品の在庫 id→数。身につけている物は含まない)</summary>
        public Dictionary<string, int> Equips = new Dictionary<string, int>();
        /// <summary>S.keys(だいじなもの。加えた順)</summary>
        public List<string> Keys = new List<string>();
        /// <summary>S.mem のうち 今 パーティに いない 仲間(leaveParty で 抜けた人。再加入で 戻る)</summary>
        public Dictionary<string, PartyMember> Benched = new Dictionary<string, PartyMember>();
        public int Kills, Battles;
        /// <summary>S.lastTown(全滅したとき 目を覚ます町の 番号)</summary>
        public int LastTown;
        /// <summary>S.repel(聖水の 残り歩数)</summary>
        public int Repel;
        /// <summary>S.flags.kid(序章:絆・交流の 技は 使えず、勝っても 数えない)。保存しない(PartyStore が 旗から 入れる)</summary>
        public bool Kid;
        /// <summary>S.kz(nakama.js 1213 交流の 記録 lv/acc/base/vis/sk/w/kill/rk/f)。戦闘は w・kill・rk を 数え、sk を 技として 使う。他の 項目は そのまま 保つ</summary>
        public JObject Kz = new JObject();
        /// <summary>S.bond(nk_data.js 781 絆の 記録 {id:{lv,c:{towns,wins,clean,fam},b,met,tell}})。戦闘は c.wins・c.clean・c.fam を 数え、lv で 技を 決める</summary>
        public JObject Bond = new JObject();
        /// <summary>絆の 技の 出どころ(本編では Story の StoryBond.Skills。記録は Story が extraJson "bond" に 持つ)。
        /// 置かれて いれば Bond(PartySave 側)は 使わず、勝ちの 絆の 数えも Story に 任せる</summary>
        public Func<string, IList<string>> BondSkillSource;

        public BattleParty(BattleData d) { D = d; }

        /// <summary>S.tac(作戦。仲間の id → TAC の キー)。'man'(めいれいさせろ)は 持たない</summary>
        public Dictionary<string, string> Tac = new Dictionary<string, string>();
        /// <summary>battle.js 499 tacOf</summary>
        public string TacOf(PartyMember m) => m != null && m.Id != null && Tac.TryGetValue(m.Id, out var k) && BattleTactics.Get(k) != null ? k : BattleTactics.Man;
        /// <summary>battle.js 500 setTac</summary>
        public void SetTac(string id, string k) { if (id == null) return; if (k == BattleTactics.Man || BattleTactics.Get(k) == null) Tac.Remove(id); else Tac[id] = k; }

        /// <summary>S.ans(予兆に こたえた 回数 wd/brk/sw/edge/grd)・S.wk(弱点を 知った 敵の 名前)・S.tips(読んだ 手引き)・S.nouse(作戦で 使わない 道具)</summary>
        public Dictionary<string, int> Ans = new Dictionary<string, int>();
        public HashSet<string> Wk = new HashSet<string>(), Tips = new HashSet<string>(), NoUse = new HashSet<string>();
        /// <summary>S.step(物語の 章。守り刃が なじむ)・S.flags.gzm(聖剣が 生まれ変わった → 技の 名)。PartyStore が 入れる。保存しない</summary>
        public int StoryStep;
        /// <summary>battle.js BONES:一度 起きあがられた 骨の 名前(次からは はっきり 教える)。保存しない</summary>
        public HashSet<string> BonesSeen = new HashSet<string>();
        public bool Gzm;
        /// <summary>battle2.js:剣が 生まれ変わったら 技の 名も</summary>
        public string ActName(ActionDef s) => s == null ? "" : Gzm && s.Id == "implant" ? "聖剣技グランザイム" : s.Name;
        /// <summary>gd.js boltBlade の get atk()</summary>
        public double EquipStat(EquipDef e, string k)
        {
            if (e == null) return 0;
            if (e.Id == "boltBlade" && k == "atk") return Math.Min(80, 36 + 3 * Math.Max(0, (StoryStep == 0 ? 5 : StoryStep) - 5));
            return e.Stats.TryGetValue(k, out var x) ? x : 0;
        }
        /// <summary>battle.js eqEl / hasTr(武器の 属性・性格)</summary>
        public string EqEl(PartyMember m) => m.Eq.TryGetValue("w", out var w) && w != null && D.Equips.TryGetValue(w, out var e) ? e.El : null;
        public bool HasTr(PartyMember m, string t)
        {
            foreach (var s in SLOTS) if (m.Eq.TryGetValue(s, out var id) && id != null && D.Equips.TryGetValue(id, out var e) && e.Tr == t) return true;
            return false;
        }

        static readonly string[] SLOTS = { "w", "s", "h", "a" };   // state.js 8

        // state.js 21-35 newGame / mkMember
        public PartyMember AddMember(string id, int lv)
        {
            var m = new PartyMember { Id = id };
            SetLevel(m, lv);
            if (D.StartEq.TryGetValue(id, out var se)) foreach (var kv in se) m.Eq[kv.Key] = kv.Value;
            m.Hp = Mhp(m); m.Mp = Mmp(m);
            Members.Add(m);
            return m;
        }
        /// <summary>state.js 36</summary>
        public void SetLevel(PartyMember m, int lv) { m.Lv = JsMath.Clamp(lv, 1, D.MaxLv); m.Exp = Math.Max(m.Exp, BattleData.ExpTotal(m.Lv)); }

        /// <summary>state.js 37 mname</summary>
        public string Name(PartyMember m)
        {
            if (m.Id == "hero") return HeroName;
            if (D.MemberNames.TryGetValue(m.Id, out var n) && n != null) return n;
            return D.Classes.TryGetValue(m.Id, out var c) && c.Name != null ? c.Name : m.Id;
        }
        /// <summary>state.js 40 battleM(先頭4人)</summary>
        public List<PartyMember> BattleM() => Members.Take(4).ToList();
        /// <summary>state.js 41 aliveM</summary>
        public List<PartyMember> AliveM() => BattleM().Where(m => m.Hp > 0).ToList();
        /// <summary>state.js 61 avgLv(控えも含む)</summary>
        public double AvgLv() => Members.Count == 0 ? 0 : Members.Sum(m => (double)m.Lv) / Math.Max(1, Members.Count);

        /// <summary>state.js 43</summary>
        public int BaseP(PartyMember m, string k) => D.ClassStat(m.Id, k, m.Lv) + (m.Seed.TryGetValue(k, out var s) ? s : 0);
        /// <summary>state.js 44</summary>
        public double EqBonus(PartyMember m, string k)
        {
            double v = 0;
            foreach (var s in SLOTS)
                if (m.Eq.TryGetValue(s, out var id) && id != null && D.Equips.TryGetValue(id, out var e)) v += EquipStat(e, k);
            return v;
        }
        /// <summary>state.js 45 P(m,k)</summary>
        public double P(PartyMember m, string k) => Math.Max(1, BaseP(m, k) + EqBonus(m, k));
        /// <summary>state.js 46</summary>
        public int Mhp(PartyMember m) => (int)Math.Min(9999, BaseP(m, "hp") + EqBonus(m, "hp"));
        /// <summary>state.js 47</summary>
        public int Mmp(PartyMember m) => (int)Math.Min(999, BaseP(m, "mp") + EqBonus(m, "mp"));
        /// <summary>state.js 48 resOf</summary>
        public double ResOf(PartyMember m, string elem)
        {
            if (string.IsNullOrEmpty(elem)) return 0;
            double r = 0;
            foreach (var s in SLOTS)
                if (m.Eq.TryGetValue(s, out var id) && id != null && D.Equips.TryGetValue(id, out var e) && e.Res.Count > 0)
                    r += (e.Res.TryGetValue(elem, out var a) ? a : 0) + (e.Res.TryGetValue("all", out var b) ? b : 0);
            return Math.Min(0.75, r);
        }
        /// <summary>state.js 49(テレポの旗 S.flags.rura は 戦闘では使えないので見ない)</summary>
        /// <summary>+ nakama.js 336 絆の じゅもん・1387 交流で 覚えた じゅもん</summary>
        public List<string> KnownSpells(PartyMember m)
        {
            var r = D.Learn.TryGetValue(m.Id, out var l) ? l.Spells.Where(x => m.Lv >= x.Key).Select(x => x.Value).ToList() : new List<string>();
            if (Kid) return r;
            foreach (var k in BondSkills(m.Id, true)) if (!r.Contains(k)) r.Add(k);
            foreach (var k in KzLearned(m.Id)) if (D.Spells.ContainsKey(k) && !r.Contains(k)) r.Add(k);
            return r;
        }
        /// <summary>state.js 50 + nakama.js 335 絆の 技・1386 交流で 覚えた 技</summary>
        public List<string> KnownSkills(PartyMember m)
        {
            var r = D.Learn.TryGetValue(m.Id, out var l) ? l.Skills.Where(x => m.Lv >= x.Key).Select(x => x.Value).ToList() : new List<string>();
            if (Kid) return r;
            foreach (var k in BondSkills(m.Id, false)) if (!r.Contains(k)) r.Add(k);
            foreach (var k in KzLearned(m.Id)) if (D.Skills.ContainsKey(k) && !r.Contains(k)) r.Add(k);
            return r;
        }

        // ---------------- 絆・交流(戦闘で 閉じている 分) ----------------
        /// <summary>nk_data.js 782 NKD.bondLv</summary>
        public int BondLv(string id) => Bond[id] is JObject o && o["lv"] != null && o["lv"].Type == JTokenType.Integer ? (int)o["lv"] : 0;
        /// <summary>nakama.js 1214 KZ.lv</summary>
        public int KzLv(string id) => Kz["lv"] is JObject o && o[id] != null && o[id].Type == JTokenType.Integer ? (int)o[id] : 0;
        /// <summary>S.kz.sk[id](交流の 段で 覚えた 技の id)</summary>
        public List<string> KzLearned(string id) => Kz["sk"] is JObject o && o[id] is JArray a ? a.Select(x => (string)x).Where(x => x != null).ToList() : new List<string>();
        /// <summary>nk_data.js 828 NKD.bondSkills(spells=true で じゅもんの 方)</summary>
        public List<string> BondSkills(string memberId, bool spells)
        {
            var r = new List<string>();
            if (BondSkillSource != null)
            {
                foreach (var k in BondSkillSource(memberId) ?? new List<string>())
                    if (k != null && (spells ? D.Spells.ContainsKey(k) : D.Skills.ContainsKey(k)) && !r.Contains(k)) r.Add(k);
                return r;
            }
            void Take(string k) { if (k != null && D.BondSpells.Contains(k) == spells) r.Add(k); }
            if (D.BondTable.TryGetValue(memberId, out var L)) { int lv = BondLv(memberId); for (int i = 0; i < Math.Min(lv, L.Count); i++) Take(L[i].Key); }
            else if (memberId == "hero")
                foreach (var id in D.BondOrder)
                    if (D.BondTable.TryGetValue(id, out var L2)) { int lv = BondLv(id); for (int i = 0; i < Math.Min(lv, L2.Count); i++) Take(L2[i].Value); }
            return r;
        }
        static JObject Obj(JObject parent, string key) { if (!(parent[key] is JObject o)) parent[key] = o = new JObject(); return o; }
        static void Inc(JObject o, string key, int n) { var t = o[key]; o[key] = (t != null && t.Type == JTokenType.Integer ? (int)t : 0) + n; }
        /// <summary>
        /// 勝った ときの 数え(TK victory の 差しこみ 2つ。どちらも 序章では 数えない)。
        /// 交流 nakama.js 1367-1372:生きている 戦う 仲間 w+1・敵 全部の 種族 kill・地方 min(7,r) の rk に 敵の 数。
        /// 絆 nakama.js 338-343 + nk_data.js 809:戦った 仲間モンスター(倒れていても)の c.wins+1・だれも 倒れていなければ c.clean+1・倒した 敵の 種族 c.fam。
        /// </summary>
        public void CountWin(IList<PartyMember> battleM, IList<Enemy> en, int region)
        {
            if (Kid) return;
            var alive = battleM.Where(m => m.Hp > 0).ToList();
            var w = Obj(Kz, "w"); var kill = Obj(Kz, "kill"); var rk = Obj(Kz, "rk");
            foreach (var m in alive) Inc(w, m.Id, 1);
            foreach (var e in en) if (e.Def?.Fam != null) Inc(kill, e.Def.Fam, 1);
            if (region >= 0) Inc(rk, Math.Min(7, region).ToString(), en.Count);
            bool clean = battleM.All(m => m.Hp > 0);
            if (BondSkillSource != null) return;   // 絆の 数えは Story(StoryBond.OnWin)
            foreach (var m in battleM)
            {
                if (!D.BondTable.ContainsKey(m.Id)) continue;
                var s = Obj(Bond, m.Id); if (s["lv"] == null) s["lv"] = 0;
                var c = Obj(s, "c"); Obj(c, "towns"); var fam = Obj(c, "fam");
                Inc(c, "wins", 1); if (clean) Inc(c, "clean", 1); else if (c["clean"] == null) c["clean"] = 0;
                foreach (var e in en) if ((!e.Alive || e.Hp <= 0) && e.Def?.Fam != null) Inc(fam, e.Def.Fam, 1);
            }
        }

        public struct ExpResult { public bool Up; public int Lv; public List<string> Learned; }
        /// <summary>state.js 62-71 gainExp</summary>
        public ExpResult GainExp(PartyMember m, long n)
        {
            var learned = new List<string>(); int before = m.Lv; m.Exp = Math.Min(BattleData.MAXP, m.Exp + n);
            while (m.Lv < D.MaxLv && m.Exp >= BattleData.ExpTotal(m.Lv + 1))
            {
                int hp0 = Mhp(m), mp0 = Mmp(m); m.Lv++;
                m.Hp += Mhp(m) - hp0; m.Mp += Mmp(m) - mp0;
                if (D.Learn.TryGetValue(m.Id, out var l))
                {
                    foreach (var x in l.Spells) if (x.Key == m.Lv && D.Spells.TryGetValue(x.Value, out var s)) learned.Add(s.Name);
                    foreach (var x in l.Skills) if (x.Key == m.Lv && D.Skills.TryGetValue(x.Value, out var s)) learned.Add(ActName(s));
                }
            }
            return new ExpResult { Up = m.Lv > before, Lv = m.Lv, Learned = learned };
        }
        // ---------------- 仲間の 出入り(state.js 52-60)----------------
        public bool Has(string id) => Members.Any(m => m.Id == id);
        public PartyMember Member(string id) => Members.FirstOrDefault(m => m.Id == id) ?? (Benched.TryGetValue(id ?? "", out var b) ? b : null);
        /// <summary>state.js 52 joinParty:はじめてなら Lv = max(lvMin, round(平均Lv-1))、前に いた人は lvMin まで 上げる。HP/MP 全快</summary>
        public PartyMember JoinParty(string id, int lvMin = 1)
        {
            var cur = Members.FirstOrDefault(x => x.Id == id);
            if (cur != null) return cur;
            if (!Benched.TryGetValue(id, out var m))
            {
                int lv = Math.Max(lvMin, (int)JsMath.Round(AvgLv() - 1));
                m = new PartyMember { Id = id };
                SetLevel(m, lv);
                if (D.StartEq.TryGetValue(id, out var se)) foreach (var kv in se) m.Eq[kv.Key] = kv.Value;
            }
            else { Benched.Remove(id); if (m.Lv < lvMin) SetLevel(m, lvMin); }
            m.Hp = Mhp(m); m.Mp = Mmp(m); m.St.Clear();
            Members.Add(m);
            return m;
        }
        /// <summary>state.js 60 leaveParty(主人公=先頭は 抜けない)</summary>
        public void LeaveParty(string id)
        {
            int i = Members.FindIndex(x => x.Id == id);
            if (i <= 0) return;
            var m = Members[i]; Members.RemoveAt(i); Benched[id] = m;
        }
        /// <summary>state.js 74 healAll(控え・抜けた人も)</summary>
        public void HealAll()
        {
            foreach (var m in Members.Concat(Benched.Values)) { m.Hp = Mhp(m); m.Mp = Mmp(m); m.St.Clear(); }
        }
        /// <summary>state.js 51 canEquip</summary>
        public bool CanEquip(PartyMember m, string eid) =>
            eid != null && D.Equips.TryGetValue(eid, out var e) && D.EqLetter.TryGetValue(m.Id, out var l) && !string.IsNullOrEmpty(l) && (e.Eq ?? "").Contains(l);
        /// <summary>menu.js 145 setEquip:外した物は 在庫へ、付けた物は 在庫から</summary>
        public void SetEquip(PartyMember m, string slot, string id)
        {
            m.Eq.TryGetValue(slot, out var old);
            if (old != null) AddEquip(old, 1);
            if (id != null) AddEquip(id, -1);
            m.Eq[slot] = id;
            m.Hp = Math.Min(m.Hp, Mhp(m)); m.Mp = Math.Min(m.Mp, Mmp(m));
        }
        /// <summary>state.js 73 addEquip</summary>
        public void AddEquip(string id, int n = 1)
        {
            Equips.TryGetValue(id, out var c); c += n;
            if (c <= 0) Equips.Remove(id); else Equips[id] = c;
        }
        public int EquipCount(string id) => Equips.TryGetValue(id, out var c) ? c : 0;
        /// <summary>state.js 75-76 hasKey / addKey</summary>
        public bool HasKey(string k) => Keys.Contains(k);
        public void AddKey(string k) { if (!HasKey(k)) Keys.Add(k); }
        public void RemoveKey(string k) => Keys.Remove(k);
        /// <summary>menu.js 304 ownCount(道具+在庫+身につけている数)</summary>
        public int OwnCount(string id)
        {
            int n = ItemCount(id) + EquipCount(id);
            foreach (var m in Members.Concat(Benched.Values)) foreach (var kv in m.Eq) if (kv.Value == id) n++;
            return n;
        }
        /// <summary>state.js 74 itemName</summary>
        public string ItemName(string id) => D.ItemName(id);

        /// <summary>state.js 72 addItem</summary>
        public void AddItem(string id, int n = 1)
        {
            Items.TryGetValue(id, out var c); c += n;
            if (c <= 0) Items.Remove(id); else Items[id] = c;
        }
        public int ItemCount(string id) => Items.TryGetValue(id, out var c) ? c : 0;
    }
}
