// パーティの保存形式(GameFlow.State.partyJson に入れる中身)。TK の S のうち 戦闘に要る分。
using System.Collections.Generic;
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
        public int kills, battles;
        public string diff = "normal";

        /// <summary>state.js 21-28 newGame: 主人公 Lv1・40G・ポーション3</summary>
        public static BattleParty NewGame(BattleData d, string heroName)
        {
            var p = new BattleParty(d) { HeroName = string.IsNullOrEmpty(heroName) ? "アリア" : heroName, Gold = 40 };
            p.AddMember("hero", 1);
            p.Items["gum"] = 3;
            return p;
        }

        public static string ToJson(BattleParty p, string diff = "normal")
        {
            var s = new PartySave { items = new Dictionary<string, int>(p.Items), kills = p.Kills, battles = p.Battles, diff = diff };
            foreach (var m in p.Members)
                s.members.Add(new Member { id = m.Id, lv = m.Lv, exp = m.Exp, hp = m.Hp, mp = m.Mp, eq = new Dictionary<string, string>(m.Eq), seed = new Dictionary<string, int>(m.Seed) });
            return JsonConvert.SerializeObject(s);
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
            var p = new BattleParty(d) { HeroName = string.IsNullOrEmpty(heroName) ? "アリア" : heroName, Gold = gold, Kills = s.kills, Battles = s.battles };
            if (s.items != null) foreach (var kv in s.items) p.Items[kv.Key] = kv.Value;
            foreach (var x in s.members)
            {
                var m = new PartyMember { Id = x.id, Lv = x.lv, Exp = x.exp, Hp = x.hp, Mp = x.mp };
                if (x.eq != null) foreach (var kv in x.eq) m.Eq[kv.Key] = kv.Value;
                if (x.seed != null) foreach (var kv in x.seed) m.Seed[kv.Key] = kv.Value;
                p.Members.Add(m);
            }
            return p;
        }
    }
}
