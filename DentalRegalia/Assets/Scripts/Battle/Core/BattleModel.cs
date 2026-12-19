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
        /// <summary>nakama.js 3391-3468 蝕の 膜(聖杖パーフォリンで 開き、聖剣グランザイムで とどめ)</summary>
        public bool HolyLock;
        public int PoreUntil = -1, LockSeq = -1, AbsSeq = -1;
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
