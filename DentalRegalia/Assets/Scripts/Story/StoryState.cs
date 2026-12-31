// 台本の 状態操作(段階・旗・仲間・持ち物・冠)を GameFlow.State と PartyStore へ。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DentalRegalia.Battle;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.Story
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class StoryState
    {
        public static SaveData S => GameFlow.State;

        public static bool Flag(string k) => S.HasFlag(k);

        public static void SetFlag(string k, bool on)
        {
            bool was = S.HasFlag(k);
            S.SetFlag(k, on);
            // 幼いころの 序章の 入りと 終わり(kinri_story.js:613 kidStart / :622 kidEnd)
            if (k == "kid" && on && !was) KidStart();
            else if (k == "kid" && !on && was) KidEnd();
        }

        // 値の ある 旗(どう 答えたか:s2_kr = 1/2/3 など)。旗 "s2_kr#2" の 形で 残す(保存の 形は 変えない)
        static void SetValue(string k, JToken v)
        {
            for (int i = 0; i <= 9; i++) if (S.HasFlag(k + "#" + i)) S.SetFlag(k + "#" + i, false);
            if (v != null && v.Type == JTokenType.Integer) S.SetFlag(k + "#" + (int)v, true);
        }
        /// <summary>旗の 値("1" "2"… / 値の 無い 旗は "true"、立って いなければ "false")。</summary>
        /// <summary>"@id" は「その 仲間が いるか」(TK has(id))。</summary>
        public static string FlagValue(string k)
        {
            if (k.Length > 1 && k[0] == '@') { string id = k.Substring(1); if (Extra()["solo"] is JArray sl) return sl.Any(z => (string)z == id) ? "true" : "false"; /* ひとりの 場面では、もとの 顔ぶれで */ return PartyStore.Current.Members.Any(m => m.Id == id) ? "true" : "false"; }
            for (int i = 0; i <= 9; i++) if (S.HasFlag(k + "#" + i)) return i.ToString();
            return S.HasFlag(k) ? "true" : "false";
        }

        // ================= 幼いころの 序章 =================
        static readonly string[] NkIds = { "puru", "yata", "grin", "pokkle", "iwao", "kohaku", "ciel", "lux" };
        /// <summary>試験用:PlayerPrefs に「序章を 見た」を 書かない。</summary>
        public static bool PersistKinriSeen = true;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { PersistKinriSeen = true; GanzCarryText = null; }
        const string KinriSeenKey = "dr_kinri_seen";
        public static bool KinriSeen => SaveStore.GetInt(KinriSeenKey, 0) == 1;

        static JObject Extra()
        {
            try { var j = string.IsNullOrEmpty(S.extraJson) ? null : JObject.Parse(S.extraJson); return j ?? new JObject(); }
            catch (Exception) { return new JObject(); }
        }
        /// <summary>一度 挑んだ ボス(TK S.seenBoss。extraJson の "seenBoss" {番号:1})。</summary>
        internal static bool BossSeen(int r) => Extra()["seenBoss"] is JObject s && s[r.ToString()] != null;
        internal static void MarkBossSeen(int r)
        {
            var j = Extra(); if (!(j["seenBoss"] is JObject s)) j["seenBoss"] = s = new JObject();
            if (s[r.ToString()] == null) { s[r.ToString()] = 1; SaveExtra(j); }
        }
        /// <summary>ひとりで 歩く 場面(TK S.party = ['hero'] → 終わりに p0 へ)。もとの 並びは extraJson の "solo" に 控えるので、途中で 保存・中断しても 戻せる。</summary>
        public static bool Solo => Extra()["solo"] is JArray;
        static void SoloBegin(string id)
        {
            var j = Extra(); if (j["solo"] is JArray) return;
            var p = PartyStore.Current; var m = p.Members.FirstOrDefault(x => x.Id == id); if (m == null) return;
            j["solo"] = new JArray(p.Members.Select(x => x.Id)); SaveExtra(j);
            foreach (var q in p.Members.ToList()) if (q != m) { p.Members.Remove(q); p.Benched[q.Id] = q; }
            PartyStore.Commit();
        }
        /// <summary>もとの 顔ぶれと 並びへ。控えが 無ければ 何も しない。</summary>
        public static void SoloEnd()
        {
            var j = Extra(); if (!(j["solo"] is JArray a)) return;
            var p = PartyStore.Current; var ids = a.Select(x => (string)x).ToList(); var add = p.Members.Where(x => !ids.Contains(x.Id)).ToList();
            var list = new List<PartyMember>();
            foreach (var id in ids)
            {
                var m = p.Members.FirstOrDefault(x => x.Id == id) ?? (p.Benched.TryGetValue(id, out var b) ? b : null);
                if (m != null) { list.Add(m); p.Benched.Remove(id); }
            }
            list.AddRange(add); p.Members.Clear(); p.Members.AddRange(list);
            j.Remove("solo"); SaveExtra(j); PartyStore.Commit();
        }
        static void SaveExtra(JObject j) => S.extraJson = j.ToString(Newtonsoft.Json.Formatting.None);

        /// <summary>kidStart(kinri_story.js:613):今の お金を 覚え、主人公と ガンツを Lv1 で 作りなおす(顔ぶれと 並びは 台本の kparty)。</summary>
        static void KidStart()
        {
            var p = PartyStore.Current;
            var j = Extra(); j["kidGold0"] = p.Gold; SaveExtra(j);
            foreach (var id in new[] { "hero", "ganz" })
            {
                int at = p.Members.FindIndex(m => m.Id == id);
                p.Members.RemoveAll(m => m.Id == id); p.Benched.Remove(id);
                var nm = p.AddMember(id, 1);   // mkMember(id, 1)
                if (at >= 0) { p.Members.Remove(nm); p.Members.Insert(Math.Min(at, p.Members.Count), nm); }
                else if (id == "ganz") { p.Members.Remove(nm); p.Benched[id] = nm; }   // kparty で 加わる
            }
            PartyStore.Commit();
        }

        /// <summary>kidEnd:主人公は 森の 経験の まま。ガンツの 経験は 本編で 加わる ときに 足す。森の 魔物たちは いなくなる。</summary>
        static void KidEnd()
        {
            var p = PartyStore.Current; var j = Extra();
            var kg = p.Member("ganz");
            if (kg != null)
            {
                PartyStore.Data.StartEq.TryGetValue("ganz", out var se);
                foreach (var slot in new[] { "w", "s", "h", "a" })
                {
                    kg.Eq.TryGetValue(slot, out var e); string s0 = null; se?.TryGetValue(slot, out s0);
                    if (e != null && e != s0) p.AddEquip(e, 1);
                }
                j["kidGanz"] = new JObject { ["exp"] = kg.Exp, ["lv"] = kg.Lv, ["seed"] = JObject.FromObject(kg.Seed) };
            }
            var hero = p.Member("hero");
            long g0 = j["kidGold0"] != null ? (long)j["kidGold0"] : p.Gold;
            j["kidCarry"] = new JObject { ["lv"] = hero != null ? hero.Lv : 1, ["gold"] = Math.Max(0, p.Gold - g0) };
            j.Remove("kidGold0");
            foreach (var id in new[] { "ganz" }.Concat(NkIds)) { p.Members.RemoveAll(m => m.Id == id); p.Benched.Remove(id); }
            if (hero != null) { hero.Hp = p.Mhp(hero); hero.Mp = p.Mmp(hero); hero.St.Clear(); }
            SaveExtra(j); PartyStore.Commit();
            if (PersistKinriSeen) { SaveStore.SetInt(KinriSeenKey, 1); SaveStore.Save(); }
        }

        /// <summary>kinri_story.js:902 の 引きつぎの 文(無ければ null)。読んだら 消す。</summary>
        public static string TakeKidCarryText()
        {
            var j = Extra(); var c = j["kidCarry"] as JObject; if (c == null) return null;
            j.Remove("kidCarry"); SaveExtra(j);
            var t = StoryData.Text("kidCarry"); if (t == null) return null;
            long gold = (long)c["gold"];
            t = Regex.Replace(t, @"\$\{c\.gold \? `(.*?)\$\{c\.gold\}(.*?)` : ''\}", m => gold > 0 ? m.Groups[1].Value + gold + m.Groups[2].Value : "");
            return t.Replace("${c.lv}", ((int)c["lv"]).ToString());
        }

        /// <summary>本編で ガンツが 加わった とき 足した 経験の 文(kinri_story.js:658)。runner が「ガンツが 仲間に くわわった!」の 頁に 付ける。</summary>
        public static string GanzCarryText;

        /// <summary>kinri_story.js:640 本編で ガンツが 仲間に なった とき、森での 経験を 足す。</summary>
        static void GanzCarry()
        {
            var j = Extra(); var kg = j["kidGanz"] as JObject; if (kg == null) return;
            var p = PartyStore.Current; var m = p.Members.FirstOrDefault(x => x.Id == "ganz"); if (m == null) return;
            j.Remove("kidGanz"); SaveExtra(j);
            int lv0 = m.Lv; long exp = (long?)kg["exp"] ?? 0;
            p.GainExp(m, exp);
            if (kg["seed"] is JObject sd) foreach (var q in sd.Properties()) { m.Seed.TryGetValue(q.Name, out var v); m.Seed[q.Name] = v + (int)q.Value; }
            m.Hp = p.Mhp(m); m.Mp = p.Mmp(m);
            PartyStore.Commit();
            var t = StoryData.Text("ganzCarry");
            if (t != null)
            {
                int up = m.Lv - lv0;
                t = Regex.Replace(t, @"\$\{c\.up > 0 \? `(.*?)\$\{c\.lv\}(.*?)` : ''\}", mm => up > 0 ? mm.Groups[1].Value + m.Lv + mm.Groups[2].Value : "");
                GanzCarryText = t.Replace("${c.exp}", exp.ToString());
            }
        }

        /// <summary>nakama.js:202 bestGear の 結果(TK で 記録した 装備)を 仲間の 魔物に 着せる。</summary>
        static void NkEq(JToken o)
        {
            var p = PartyStore.Current;
            var m = p.Members.FirstOrDefault(x => x.Id == (string)o["id"]); if (m == null) return;
            if (o["eq"] is JObject eq) foreach (var q in eq.Properties()) if (q.Value.Type == JTokenType.String) m.Eq[q.Name] = (string)q.Value;
            m.Hp = p.Mhp(m); m.Mp = p.Mmp(m); m.St.Clear();
            PartyStore.Commit();
        }

        /// <summary>
        /// 仲間の 魔物に つけた 名前(GameFlow.State.extraJson の "nkNames" {id:名前}。TK S.nkNames)で 台詞の 名前を 置きかえる。
        /// nk_data.js:78 renameText と 同じ:カタカナ語の 一部や「〜族」は かえない。
        /// </summary>
        public static string NkRename(string t)
        {
            if (t != null && t.Contains("{nkGot}")) t = t.Replace("{nkGot}", string.Join("と ", StoryText.NkGot()));
            if (string.IsNullOrEmpty(t) || S == null || string.IsNullOrEmpty(S.extraJson) || !S.extraJson.Contains("nkNames")) return t;
            var names = Extra()["nkNames"] as JObject; if (names == null) return t;
            var orig = StoryData.NkNames;
            foreach (var q in names.Properties())
            {
                var v = (string)q.Value; if (string.IsNullOrEmpty(v) || !orig.TryGetValue(q.Name, out var o) || v == o) continue;
                t = Regex.Replace(t, "(^|[^ァ-ヶー])" + Regex.Escape(o) + "(?![ァ-ヶー族])", m => m.Groups[1].Value + v);
            }
            return t;
        }

        /// <summary>幼いころの 場面で S.party を 直接 書きかえた 所(顔ぶれと 並び。初めての 者は その Lv で)。</summary>
        public static void KParty(JToken o)
        {
            var p = PartyStore.Current;
            var ids = ((JArray)o["ids"]).Select(x => (string)x).ToList();
            var lv = o["lv"] as JArray;
            for (int i = 0; i < ids.Count; i++)
            {
                var id = ids[i];
                if (p.Members.Any(m => m.Id == id)) continue;
                if (p.Benched.TryGetValue(id, out var b)) { p.Benched.Remove(id); p.Members.Add(b); continue; }
                int l = lv != null && i < lv.Count && lv[i].Type == JTokenType.Integer ? (int)lv[i] : 1;
                p.AddMember(id, l);   // mkMember(id, lv)
            }
            foreach (var m in p.Members.Where(m => !ids.Contains(m.Id) && m.Id != "hero").ToList()) { p.Members.Remove(m); p.Benched[m.Id] = m; }
            p.Members.Sort((a, c) => ids.IndexOf(a.Id).CompareTo(ids.IndexOf(c.Id)));
            PartyStore.Commit();
        }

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
            if (id == "ganz") GanzCarry();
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
                case "flag":
                    SetFlag((string)o["k"], Truthy(o["v"]));
                    if (((string)o["k"]).StartsWith("s2_")) SetValue((string)o["k"], o["v"]);
                    break;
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
                case "kparty": KParty(o); break;
                case "nkEq": NkEq(o); break;
                case "save": break;   // StoryRunner が Stage.Save を 呼ぶ
                // 見た目・音(TK の bgm/me/flash/shake)は ここでは 扱わない
                case "bgm": case "me": case "flash": case "shake": case "gameover": case "toast": break;
                case "party": if (((JArray)o["ids"]).Count == 1) SoloBegin((string)o["ids"][0]); else SoloEnd(); break;
                default: Debug.LogWarning("[Story] 知らない 操作: " + op); break;
            }
        }
    }
}
