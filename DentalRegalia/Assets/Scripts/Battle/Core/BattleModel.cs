// 戦う者の 状態(TK の S.mem[id] と mkEnemy の戻り値)と、パーティの能力値の式(js/state.js)。
using System;
using System.Collections.Generic;
using System.Linq;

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
        public int Buf(string k) => k == "atk" ? BufAtk : BufDef;
        public void SetBuf(string k, int v) { if (k == "atk") BufAtk = v; else BufDef = v; }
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
        public int Kills, Battles;

        public BattleParty(BattleData d) { D = d; }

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
                if (m.Eq.TryGetValue(s, out var id) && id != null && D.Equips.TryGetValue(id, out var e) && e.Stats.TryGetValue(k, out var x) && x != 0) v += x;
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
        public List<string> KnownSpells(PartyMember m) => D.Learn.TryGetValue(m.Id, out var l) ? l.Spells.Where(x => m.Lv >= x.Key).Select(x => x.Value).ToList() : new List<string>();
        /// <summary>state.js 50</summary>
        public List<string> KnownSkills(PartyMember m) => D.Learn.TryGetValue(m.Id, out var l) ? l.Skills.Where(x => m.Lv >= x.Key).Select(x => x.Value).ToList() : new List<string>();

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
                    foreach (var x in l.Skills) if (x.Key == m.Lv && D.Skills.TryGetValue(x.Value, out var s)) learned.Add(s.Name);
                }
            }
            return new ExpResult { Up = m.Lv > before, Lv = m.Lv, Learned = learned };
        }
        /// <summary>state.js 72 addItem</summary>
        public void AddItem(string id, int n = 1)
        {
            Items.TryGetValue(id, out var c); c += n;
            if (c <= 0) Items.Remove(id); else Items[id] = c;
        }
        public int ItemCount(string id) => Items.TryGetValue(id, out var c) ? c : 0;
    }
}
