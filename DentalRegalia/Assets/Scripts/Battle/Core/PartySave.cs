// パーティの保存形式(GameFlow.State.partyJson に入れる中身)。TK の S のうち 戦闘に要る分。
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace DentalRegalia.Battle
{
    public sealed class PartySave
    {
        public sealed class Member
        {
            public string id; public int lv; public long exp; public int hp, mp;
            public Dictionary<string, string> eq = new Dictionary<string, string>();
            public Dictionary<string, int> seed = new Dictionary<string, int>();
        }
        public int v = 1;
        public List<Member> members = new List<Member>();
        public Dictionary<string, int> items = new Dictionary<string, int>();
        /// <summary>S.equips(装備品の在庫)</summary>
        public Dictionary<string, int> equips = new Dictionary<string, int>();
        /// <summary>S.keys(だいじなもの)</summary>
        public List<string> keys = new List<string>();
        /// <summary>S.mem のうち パーティに いない 仲間</summary>
        public List<Member> benched = new List<Member>();
        public int kills, battles, lastTown, repel;
        public string diff = "normal";
        /// <summary>S.kz(交流)・S.bond(絆)。中身は TK と 同じ 形の まま</summary>
        public Newtonsoft.Json.Linq.JObject kz, bond;
        /// <summary>S.tac(作戦)。古い 記録には 無い → 全員 めいれいさせろ</summary>
        public Dictionary<string, string> tac;
        /// <summary>S.ans・S.wk・S.tips・S.nouse(古い 記録には 無い)</summary>
        public Dictionary<string, int> ans;
        public List<string> wk, tips, nouse;

        /// <summary>state.js 21-28 newGame: 主人公 Lv1・40G・ポーション3・装備の在庫なし・だいじなものなし</summary>
        public static BattleParty NewGame(BattleData d, string heroName)
        {
            var p = new BattleParty(d) { HeroName = string.IsNullOrEmpty(heroName) ? "アリア" : heroName, Gold = 40 };
            p.AddMember("hero", 1);
            p.Items["gum"] = 3;
            return p;
        }

        public static string ToJson(BattleParty p, string diff = "normal")
        {
            var s = new PartySave
            {
                items = new Dictionary<string, int>(p.Items), equips = new Dictionary<string, int>(p.Equips), keys = new List<string>(p.Keys),
                kills = p.Kills, battles = p.Battles, lastTown = p.LastTown, repel = p.Repel, diff = diff,
                kz = (Newtonsoft.Json.Linq.JObject)p.Kz.DeepClone(), bond = (Newtonsoft.Json.Linq.JObject)p.Bond.DeepClone(),
                tac = new Dictionary<string, string>(p.Tac), ans = new Dictionary<string, int>(p.Ans), wk = new List<string>(p.Wk), tips = new List<string>(p.Tips), nouse = new List<string>(p.NoUse)
            };
            foreach (var m in p.Members) s.members.Add(ToSave(m));
            foreach (var m in p.Benched.Values) s.benched.Add(ToSave(m));
            return JsonConvert.SerializeObject(s);
        }

        static Member ToSave(PartyMember m) =>
            new Member { id = m.Id, lv = m.Lv, exp = m.Exp, hp = m.Hp, mp = m.Mp, eq = new Dictionary<string, string>(m.Eq), seed = new Dictionary<string, int>(m.Seed) };
        static PartyMember FromSave(Member x)
        {
            var m = new PartyMember { Id = x.id, Lv = x.lv, Exp = x.exp, Hp = x.hp, Mp = x.mp };
            if (x.eq != null) foreach (var kv in x.eq) m.Eq[kv.Key] = kv.Value;
            if (x.seed != null) foreach (var kv in x.seed) m.Seed[kv.Key] = kv.Value;
            return m;
        }

        /// <summary>json が空・壊れていれば null。</summary>
        public static BattleParty FromJson(BattleData d, string json, string heroName, long gold, out string diff)
        {
            diff = "normal";
            if (string.IsNullOrEmpty(json)) return null;
            PartySave s;
            try { s = JsonConvert.DeserializeObject<PartySave>(json); } catch { return null; }
            if (s == null || s.members == null || s.members.Count == 0) return null;
            diff = s.diff ?? "normal";
            var p = new BattleParty(d) { HeroName = string.IsNullOrEmpty(heroName) ? "アリア" : heroName, Gold = gold, Kills = s.kills, Battles = s.battles, LastTown = s.lastTown, Repel = s.repel };
            if (s.items != null) foreach (var kv in s.items) p.Items[kv.Key] = kv.Value;
            if (s.equips != null) foreach (var kv in s.equips) p.Equips[kv.Key] = kv.Value;
            if (s.keys != null) p.Keys.AddRange(s.keys);
            if (s.kz != null) p.Kz = s.kz;
            if (s.bond != null) p.Bond = s.bond;
            if (s.tac != null) foreach (var kv in s.tac) p.SetTac(kv.Key, kv.Value);
            if (s.ans != null) foreach (var kv in s.ans) p.Ans[kv.Key] = kv.Value;
            if (s.wk != null) p.Wk.UnionWith(s.wk);
            if (s.tips != null) p.Tips.UnionWith(s.tips);
            if (s.nouse != null) p.NoUse.UnionWith(s.nouse);
            foreach (var x in s.members) p.Members.Add(FromSave(x));
            if (s.benched != null) foreach (var x in s.benched) if (x != null && x.id != null) p.Benched[x.id] = FromSave(x);
            return p;
        }

        /// <summary>
        /// 敗北の あとの「もう一度」:戦う 直前の 写し json へ 中身だけ 戻す(battle2.js restore / sync)。
        /// 箱(BattleParty・仲間 PartyMember・各 Dictionary)は 同じ 実体の まま。読んだ 手引き(Tips)は 覚えている。
        /// heal=true(ボス)は 全快、false(雑魚)は 戦う 直前の HP・MP の まま。
        /// GameFlow の 旗・物語の 状態には さわらない。
        /// </summary>
        public static bool RestoreInto(BattleParty p, string json, long gold, bool heal)
        {
            var q = FromJson(p.D, json, p.HeroName, gold, out _);
            if (q == null) return false;
            var box = new Dictionary<string, PartyMember>();
            foreach (var m in p.Members) box[m.Id] = m;
            foreach (var kv in p.Benched) if (!box.ContainsKey(kv.Key)) box[kv.Key] = kv.Value;
            PartyMember Put(PartyMember x)
            {
                if (!box.TryGetValue(x.Id, out var m)) return x;
                m.Lv = x.Lv; m.Exp = x.Exp; m.Hp = x.Hp; m.Mp = x.Mp; Sync(m.Eq, x.Eq); Sync(m.Seed, x.Seed); m.St.Clear(); m.ResetBattle(); return m;
            }
            var mem = q.Members.Select(Put).ToList(); p.Members.Clear(); p.Members.AddRange(mem);
            var ben = q.Benched.ToDictionary(k => k.Key, k => Put(k.Value)); Sync(p.Benched, ben);
            Sync(p.Items, q.Items); Sync(p.Equips, q.Equips); p.Keys.Clear(); p.Keys.AddRange(q.Keys);
            Sync(p.Tac, q.Tac); Sync(p.Ans, q.Ans); p.Wk.Clear(); p.Wk.UnionWith(q.Wk); p.NoUse.Clear(); p.NoUse.UnionWith(q.NoUse);
            p.Kz.RemoveAll(); p.Kz.Merge(q.Kz); p.Bond.RemoveAll(); p.Bond.Merge(q.Bond);
            p.Gold = gold; p.Kills = q.Kills; p.Battles = q.Battles; p.LastTown = q.LastTown; p.Repel = q.Repel;
            if (heal) p.HealAll();
            return true;
        }
        static void Sync<K, V>(IDictionary<K, V> a, IDictionary<K, V> b) { a.Clear(); foreach (var kv in b) a[kv.Key] = kv.Value; }
    }
}
