// 台本の 状態操作(段階・旗・仲間・持ち物・冠)を GameFlow.State と PartyStore へ。
using System;
using System.Linq;
using DentalRegalia.Battle;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.Story
{
    public static class StoryState
    {
        public static SaveData S => GameFlow.State;

        public static bool Flag(string k) => S.HasFlag(k);

        public static void SetFlag(string k, bool on) => S.SetFlag(k, on);

        static bool Truthy(JToken v)
        {
            if (v == null) return false;
            switch (v.Type)
            {
                case JTokenType.Boolean: return (bool)v;
                case JTokenType.Integer: return (long)v != 0;
                case JTokenType.Float: return Math.Abs((double)v) > 1e-9;
                case JTokenType.String: return !string.IsNullOrEmpty((string)v);
                case JTokenType.Null: case JTokenType.Undefined: return false;
                default: return true;
            }
        }

        /// <summary>main.js gainCrown: S.flags['crown'+i]=true、だいじなものに 冠。</summary>
        public static void GainCrown(int i)
        {
            SetFlag("crown" + i, true);
            var n = StoryData.CrownName(i);
            if (!string.IsNullOrEmpty(n)) PartyStore.AddKey(n);
        }

        /// <summary>state.js joinParty + npc2.js:135(マーシャは 5人目以降なら 控えの 後ろへ)。</summary>
        public static void Join(string id, int lvMin)
        {
            PartyStore.AddMember(id, Math.Max(1, lvMin));
            var p = PartyStore.Current; var ms = p.Members;
            int mi = ms.FindIndex(m => m.Id == "masha");
            if (id != "masha" && mi >= 0 && ms.Count > 4 && mi < 4) { var m = ms[mi]; ms.RemoveAt(mi); ms.Add(m); PartyStore.Commit(); }
        }

        public static bool InParty(string id) => PartyStore.Current.Members.Any(m => m.Id == id);

        /// <summary>nakama.js forge():レガリア(holyImp)を グランザイムへ(装備中でも 袋でも)、星の杖を パーフォリンに して ソルト(いなければ リン)へ。</summary>
        public static void HolyForge()
        {
            const string GZ = "granzyme", PF = "perforin";
            var p = PartyStore.Current;
            var all = p.Members.Concat(p.Benched.Values).ToList();
            bool found = false;
            foreach (var m in all) if (m.Eq.TryGetValue("w", out var w) && w == "holyImp") { m.Eq["w"] = GZ; found = true; }
            int n = p.EquipCount("holyImp");
            if (n > 0) { p.AddEquip("holyImp", -n); p.AddEquip(GZ, n); found = true; }
            if (!found) p.AddEquip(GZ, 1);
            var hero = p.Member("hero");
            if (hero != null && !all.Any(m => m.Eq.TryGetValue("w", out var w2) && w2 == GZ) && p.EquipCount(GZ) > 0) p.SetEquip(hero, "w", GZ);
            p.AddEquip(PF, 1);
            var who = InParty("salt") ? p.Member("salt") : InParty("rin") ? p.Member("rin") : null;
            if (who != null) p.SetEquip(who, "w", PF);
            PartyStore.Commit();
        }

        /// <summary>台本の 状態操作 1つ。</summary>
        public static void Apply(JToken o)
        {
            string op = (string)o["op"];
            switch (op)
            {
                case "step": S.step = (int)o["n"]; break;
                case "flag": SetFlag((string)o["k"], Truthy(o["v"])); break;
                case "crown": GainCrown((int)o["i"]); break;
                case "join": Join((string)o["id"], o["lv"] != null && o["lv"].Type == JTokenType.Integer ? (int)o["lv"] : 1); break;
                case "leave": PartyStore.RemoveMember((string)o["id"]); break;
                case "item": PartyStore.AddItem((string)o["id"], (int)o["n"]); break;
                case "equip": PartyStore.AddEquip((string)o["id"], (int)o["n"]); break;
                case "key": PartyStore.AddKey((string)o["k"]); break;
                case "unkey": PartyStore.Current.RemoveKey((string)o["k"]); PartyStore.Commit(); break;
                case "gold": PartyStore.AddGold((long)o["d"]); break;
                case "heal": PartyStore.HealAll(); break;
                case "holyForge": HolyForge(); break;
                case "save": break;   // StoryRunner が Stage.Save を 呼ぶ
                // 見た目・音(TK の bgm/me/flash/shake)は ここでは 扱わない
                case "bgm": case "me": case "flash": case "shake": case "gameover": case "party": break;
                default: Debug.LogWarning("[Story] 知らない 操作: " + op); break;
            }
        }
    }
}
