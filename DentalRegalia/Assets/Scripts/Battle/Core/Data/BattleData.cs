// 戦闘データ(TK の GD・KIN を JSON にしたもの)の読み込みと、データだけで決まる式。
//  読み込み順:
//   1. Resources/TK/data/*.json(書き出し担当のもの。monsters/bosses/party/items/skills/...)
//   2. Resources/BattleTest/gd.json(戦闘担当が TK の実行時の GD をそのまま書き出した開発用)
//  どちらも「GD のキー名(MONSTERS, SPELLS …)を持つ JSON オブジェクト」として扱う。
//  ファイルの中身が配列だけなら、ファイル名からキーを決める(monsters.json → MONSTERS)。
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.Battle
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]   // 読み込み済みの データの キャッシュ等。再生を またいで 残ってよい
    public sealed class BattleData
    {
        public int MaxLv = 99;
        public Dictionary<string, ClassDef> Classes = new Dictionary<string, ClassDef>();
        public Dictionary<string, LearnDef> Learn = new Dictionary<string, LearnDef>();
        public Dictionary<string, ActionDef> Spells = new Dictionary<string, ActionDef>();
        public Dictionary<string, ActionDef> Skills = new Dictionary<string, ActionDef>();
        public Dictionary<string, ItemDef> Items = new Dictionary<string, ItemDef>();
        public Dictionary<string, EquipDef> Equips = new Dictionary<string, EquipDef>();
        public Dictionary<string, FamilyDef> Family = new Dictionary<string, FamilyDef>();
        public List<MonsterDef> Monsters = new List<MonsterDef>();
        public List<MonsterDef> Bosses = new List<MonsterDef>();
        public MonsterDef Rare;
        /// <summary>bosses.json の extra(GD に 無い 物語の ボス:vice = nakama.js VX.BOSS、kidCrow = kinri_story.js CROW)</summary>
        public Dictionary<string, MonsterDef> Extra = new Dictionary<string, MonsterDef>();
        /// <summary>nk_data.js NKD.BOND:仲間モンスターの 絆の 段ごとの 技(sk:本人 / hsk:主人公)。BattleData/bond_skills.json</summary>
        public Dictionary<string, List<KeyValuePair<string, string>>> BondTable = new Dictionary<string, List<KeyValuePair<string, string>>>();
        /// <summary>nk_data.js 43 ORDER(主人公の 絆の 技を 集める 順)</summary>
        public List<string> BondOrder = new List<string>();
        /// <summary>NKD.BOND_SPELLS(絆の 技の うち じゅもん 扱いの もの)</summary>
        public HashSet<string> BondSpells = new HashSet<string>();
        /// <summary>nk_data.js 172 NKD.KID_FOES(序章の 台本の 相手 grin / iwao / lux / rot)。BattleData/kid_foes.json</summary>
        public Dictionary<string, MonsterDef> KidFoes = new Dictionary<string, MonsterDef>();
        /// <summary>nk_data.js 167 NKD.darkDef(id)(闇に 堕ちた 仲間。本編の 迷宮)。kid_foes.json の DARK</summary>
        public Dictionary<string, MonsterDef> DarkFoes = new Dictionary<string, MonsterDef>();
        public Dictionary<string, EActDef> EActs = new Dictionary<string, EActDef>();
        public Dictionary<string, DiffDef> Diffs = new Dictionary<string, DiffDef>();
        public double ExpKA = 0.66, ExpKB = 0.68;
        public Dictionary<string, StatFix> BossFix = new Dictionary<string, StatFix>();
        public Dictionary<int, StatFix> RegFix = new Dictionary<int, StatFix>();
        /// <summary>KIN.PACE / PACE_R / GOLD_R(kinri.js):遭遇を 減らした ぶん、ふつうの敵 1戦の 経験値・お金を 増やす</summary>
        public double Pace = 1.75;
        public Dictionary<int, double> PaceR = new Dictionary<int, double> { { 2, 1.2 }, { 3, 1.45 }, { 4, 1.5 }, { 5, 2 }, { 6, 1.5 }, { 7, 2.3 }, { 8, 1.7 } };
        public Dictionary<int, double> GoldR = new Dictionary<int, double> { { 2, 2.3 }, { 3, 1.5 }, { 4, 1.8 }, { 5, 2.4 }, { 6, 1.2 }, { 7, 0.95 }, { 8, 0.9 } };
        /// <summary>GD.FORMS:地方ごとの 決まった 組</summary>
        public Dictionary<int, List<string[]>> Forms = new Dictionary<int, List<string[]>>();
        /// <summary>GD.STEAL:系統ごとの 盗める 品(boss は GD.BOSSES の 順)</summary>
        public Dictionary<string, string[]> Steal = new Dictionary<string, string[]>();
        /// <summary>GD.EQTR:武器の 性格の 説明</summary>
        public Dictionary<string, string> EqTr = new Dictionary<string, string>();
        public Dictionary<string, string> MemberNames = new Dictionary<string, string>();
        public Dictionary<string, Dictionary<string, string>> StartEq = new Dictionary<string, Dictionary<string, string>>();
        /// <summary>state.js 6 EQ_LETTER(+ nakama.js / npc2.js の 追加分)。装備できる字</summary>
        public Dictionary<string, string> EqLetter = new Dictionary<string, string> { { "hero", "h" }, { "rin", "r" }, { "ganz", "g" }, { "salt", "s" }, { "nox", "n" }, { "masha", "s" }, { "vice", "v" } };
        /// <summary>どこから読んだか(ログ用)。</summary>
        public string Source = "";

        public const long MAXP = 99999999;   // state.js 19

        // ------------------------------------------------------------------
        //  データだけで決まる式
        // ------------------------------------------------------------------
        /// <summary>gd.js 13: 累計経験値</summary>
        public static long ExpTotal(int L)
        {
            if (L <= 1) return 0;
            return (long)Math.Floor(9 * Math.Pow(L - 1, 2.62) + 6 * (L - 1));
        }

        /// <summary>gd.js 30: classStat</summary>
        public int ClassStat(string cls, string key, int L)
        {
            if (!Classes.TryGetValue(cls, out var c) || !c.G.TryGetValue(key, out var g)) return 0;
            int n = L - 1;
            return JsMath.RoundI(g[0] + g[1] * n + g[2] * Math.Pow(n, 1.5));
        }

        /// <summary>gd.js 283-293: monStats</summary>
        public MonStatBlock MonStats(MonsterDef m)
        {
            if (m.Metal)
            {
                double ml = JsMath.Or(m.Ml, 10);
                return new MonStatBlock
                {
                    Hp = 5 + (int)Math.Floor(ml / 12), Mp = 20, Atk = JsMath.RoundI(10 + ml * 2.2), Def = 1200,
                    Spd = JsMath.RoundI(40 + ml * 3), Exp = JsMath.RoundI(12 * Math.Pow(ml, 1.15) + 300), Gold = JsMath.RoundI(10 + ml * 2), Ml = ml
                };
            }
            var f = Family.TryGetValue(m.Fam ?? "", out var ff) ? ff : new FamilyDef();
            double L = m.Ml;
            return new MonStatBlock
            {
                Hp = JsMath.RoundI((6 + L * 2.9 + Math.Pow(L, 1.5) * 0.36) * f.Hp * JsMath.Or(m.HpM, 1)),
                Atk = JsMath.RoundI((4 + L * 3.5) * f.Atk * JsMath.Or(m.AtkM, m.Boss ? 1.45 : 1)),
                Def = JsMath.RoundI((2 + L * 1.55) * f.Def * JsMath.Or(m.DefM, m.Boss ? 1.1 : 1)),
                Spd = JsMath.RoundI((3 + L * 1.75) * f.Spd),
                Exp = JsMath.RoundI((1 + 3.5 * Math.Pow(L, 0.8)) * JsMath.Or(m.ExpM, 1)),
                Gold = JsMath.RoundI((1 + 0.04 * L * L) * JsMath.Or(m.GoldM, 1)),
                Mp = JsMath.RoundI(10 + L * 2),
                Ml = L
            };
        }

        /// <summary>kinri.js 54: KIN.expCurve</summary>
        public double ExpCurve(double ml) => Math.Max(1, ExpKA * Math.Pow(Math.Max(1, ml), ExpKB));

        public DiffDef Diff(string key) => key != null && Diffs.TryGetValue(key, out var d) ? d : (Diffs.TryGetValue("normal", out var n) ? n : new DiffDef { Key = "normal" });

        public MonsterDef FindMonster(string name) =>
            Monsters.FirstOrDefault(m => m.Name == name) ?? Bosses.FirstOrDefault(m => m.Name == name) ?? (Rare != null && Rare.Name == name ? Rare : null)
            ?? Extra.Values.FirstOrDefault(m => m.Name == name) ?? KidFoes.Values.FirstOrDefault(m => m.Name == name) ?? DarkFoes.Values.FirstOrDefault(m => m.Name == name);

        public string ItemName(string id) => Items.TryGetValue(id, out var it) ? it.Name : (Equips.TryGetValue(id, out var e) ? e.Name : id);

        // ------------------------------------------------------------------
        //  読み込み
        // ------------------------------------------------------------------
        static BattleData cached;
        /// <summary>既定の場所から読む(1回だけ)。</summary>
        public static BattleData LoadDefault()
        {
            if (cached != null) return cached;
            var tk = TryLoadTkExport();
            if (tk == null)
            {
                var ta = Resources.Load<TextAsset>("BattleTest/gd");
                if (ta == null) throw new Exception("[Battle] 戦闘データが ありません(Resources/TK/data/ も Resources/BattleTest/gd.json も 無い)");
                tk = FromJson(ta.text);
                tk.Source = "Resources/BattleTest/gd.json";
            }
            AugmentFromTkParty(tk);
            LoadExtraBosses(tk);
            LoadBondTable(tk);
            LoadKidFoes(tk);
            tk.ApplyRenames();
            return cached = tk;
        }
        public static void ClearCache() { cached = null; }

        static readonly string[] TkFiles = { "monsters", "bosses", "party", "items", "skills", "spells", "equips", "classes", "learn", "family", "eacts", "rare", "diffs", "battle", "gd" };

        public static void LoadKidFoes(BattleData d)
        {
            var ta = Resources.Load<TextAsset>("BattleData/kid_foes");
            if (ta == null) return;
            try { var o = JObject.Parse(ta.text); if (o["KID_FOES"] is JObject k) foreach (var p in k.Properties()) d.KidFoes[p.Name] = ParseMonster(p.Value);
                  if (o["DARK"] is JObject dk) foreach (var p in dk.Properties()) d.DarkFoes[p.Name] = ParseMonster(p.Value); }
            catch (Exception e) { Debug.LogWarning("[Battle] kid_foes.json を 読めない: " + e.Message); }
        }

        /// <summary>BattleData/bond_skills.json(capture_tk_bond.js で TK から 取った 絆の 技の 表)</summary>
        public static void LoadBondTable(BattleData d)
        {
            var ta = Resources.Load<TextAsset>("BattleData/bond_skills");
            if (ta == null) return;
            try
            {
                var o = JObject.Parse(ta.text);
                if (o["bond"] is JObject b)
                    foreach (var p in b.Properties())
                        d.BondTable[p.Name] = ((JArray)p.Value).Select(x => new KeyValuePair<string, string>(S(x, "sk"), S(x, "hsk"))).ToList();
                if (o["order"] is JArray od) d.BondOrder = od.Select(x => (string)x).ToList();
                if (o["BOND_SPELLS"] is JArray bs) foreach (var x in bs) d.BondSpells.Add((string)x);
            }
            catch (Exception e) { Debug.LogWarning("[Battle] bond_skills.json を 読めない: " + e.Message); }
        }

        /// <summary>Resources/TK/data/bosses.json の extra(vice / kidCrow)を 読む。無ければ BattleData/extra_fallback.json</summary>
        public static void LoadExtraBosses(BattleData d)
        {
            foreach (var path in new[] { "TK/data/bosses", "BattleData/extra_fallback" })
            {
                var ta = Resources.Load<TextAsset>(path);
                if (ta == null) continue;
                try
                {
                    var o = JObject.Parse(ta.text);
                    if (o["extra"] is JObject ex)
                        foreach (var p in ex.Properties()) if (!d.Extra.ContainsKey(p.Name) && p.Value is JObject) d.Extra[p.Name] = ParseMonster(p.Value);
                }
                catch (Exception e) { Debug.LogWarning($"[Battle] {path}.json の extra を 読めない: " + e.Message); }
                if (d.Extra.ContainsKey("vice") && d.Extra.ContainsKey("kidCrow")) return;
            }
        }

        /// <summary>Resources/TK/data/*.json を集めて 1つの GD として読む。必要なキーが そろわなければ null。</summary>
        public static BattleData TryLoadTkExport()
        {
            // 書き出し担当の gd.json(TK の GD を 丸ごと + KIN の 補正)が あれば それだけで 足りる
            var gd = Resources.Load<TextAsset>("TK/data/gd");
            if (gd != null)
            {
                try
                {
                    var g = FromJObject(JObject.Parse(gd.text));
                    if (g.Monsters.Count > 0 && g.Classes.Count > 0 && g.Spells.Count > 0) { g.Source = "Resources/TK/data/gd.json"; return g; }
                }
                catch (Exception e) { Debug.LogWarning("[Battle] TK/data/gd.json を 読めない: " + e.Message); }
            }
            var root = new JObject();
            int found = 0;
            foreach (var f in TkFiles)
            {
                var ta = Resources.Load<TextAsset>("TK/data/" + f);
                if (ta == null) continue;
                found++;
                JToken t;
                try { t = JToken.Parse(ta.text); } catch (Exception e) { Debug.LogWarning($"[Battle] TK/data/{f}.json を読めない: {e.Message}"); continue; }
                if (t is JObject o)
                {
                    // GD のキー(大文字)を持つなら そのまま混ぜる。持たなければ ファイル名のキーとして扱う
                    bool hasGdKeys = o.Properties().Any(p => p.Name.ToUpperInvariant() == p.Name && p.Name.Length > 1);
                    if (hasGdKeys) foreach (var p in o.Properties()) root[p.Name.ToUpperInvariant()] = p.Value;
                    else root[KeyForFile(f)] = o;
                }
                else if (t is JArray a) root[KeyForFile(f)] = a;
            }
            if (found == 0) return null;
            string[] need = { "CLASSES", "SPELLS", "SKILLS", "LEARN", "ITEMS", "EQUIPS", "FAMILY", "MONSTERS", "EACTS" };
            var miss = need.Where(k => root[k] == null).ToArray();
            if (miss.Length > 0)
            {
                Debug.LogWarning("[Battle] Resources/TK/data に 戦闘に要る キーが 足りないので BattleTest を使う: " + string.Join(",", miss));
                return null;
            }
            // 難易度などは TK の GD に無い(kinri.js)ので、無ければ BattleTest から補う
            if (root["DIFFS"] == null)
            {
                var ta = Resources.Load<TextAsset>("BattleTest/gd");
                if (ta != null)
                {
                    var bt = JObject.Parse(ta.text);
                    foreach (var k in new[] { "DIFFS", "EXPK", "BOSS_FIX", "REG_FIX", "PACE", "PACE_R", "GOLD_R", "MEMBER_NAME", "START_EQ" })
                        if (root[k] == null && bt[k] != null) root[k] = bt[k];
                }
            }
            var d = FromJObject(root);
            d.Source = "Resources/TK/data";
            return d;
        }

        /// <summary>Resources/TK/data/party.json(書き出し担当)の 装備の字・仲間の名前・初期装備で 補う。</summary>
        static void AugmentFromTkParty(BattleData d)
        {
            var ta = Resources.Load<TextAsset>("TK/data/party");
            if (ta == null) return;
            try
            {
                var o = JObject.Parse(ta.text);
                if (o["equipLetter"] is JObject el) foreach (var p in el.Properties()) if (p.Value.Type == JTokenType.String) d.EqLetter[p.Name] = (string)p.Value;
                if (o["memberName"] is JObject mn) foreach (var p in mn.Properties()) if (!d.MemberNames.ContainsKey(p.Name)) d.MemberNames[p.Name] = p.Value.Type == JTokenType.String ? (string)p.Value : null;
                if (o["startEquip"] is JObject se)
                    foreach (var p in se.Properties())
                        if (!d.StartEq.ContainsKey(p.Name) && p.Value is JObject q)
                        { var m = new Dictionary<string, string>(); foreach (var x in q.Properties()) m[x.Name] = (string)x.Value; d.StartEq[p.Name] = m; }
            }
            catch (Exception e) { Debug.LogWarning("[Battle] TK/data/party.json を 読めない: " + e.Message); }
        }

        /// <summary>nakama.js 3801-3816:骨竜ボーンドラゴン → 骨竜ボルカース(KIN.BOSS_FIX は 両方の 名前で 引ける)</summary>
        public void ApplyRenames()
        {
            const string OLD = "ボーンドラゴン", NEW = "ボルカース";
            foreach (var b in Bosses) if (b.Name != null && b.Name.Contains(OLD)) b.Name = b.Name.Replace(OLD, NEW);
            foreach (var k in BossFix.Keys.ToList()) if (k.Contains(OLD)) { var n = k.Replace(OLD, NEW); if (!BossFix.ContainsKey(n)) BossFix[n] = BossFix[k]; }
        }
        public static string Rename(string s) => s == null ? null : s.Replace("ボーンドラゴン", "ボルカース");

        static string KeyForFile(string f)
        {
            switch (f)
            {
                case "party": return "CLASSES";
                case "diffs": return "DIFFS";
                default: return f.ToUpperInvariant();
            }
        }

        public static BattleData FromJson(string json) => FromJObject(JObject.Parse(json));

        static JToken K(JObject o, string key)
        {
            if (o == null) return null;
            var t = o[key]; if (t != null) return t;
            foreach (var p in o.Properties()) if (string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase)) return p.Value;
            return null;
        }
        /// <summary>属性(weak/resist)。配列(VX.BOSS の resist:['dark'])は「,」で つなぐ(battle.js elemMul の [].concat(..).includes)</summary>
        static string SE(JToken o, string k) { var t = o?[k]; if (t == null || t.Type == JTokenType.Null) return null; if (t is JArray a) return string.Join(",", a.Select(x => (string)x)); return (string)t; }
        static string S(JToken o, string k) { var t = o?[k]; return t == null || t.Type == JTokenType.Null ? null : (string)t; }
        static double? Dn(JToken o, string k) { var t = o?[k]; if (t == null || t.Type == JTokenType.Null) return null; if (t.Type == JTokenType.Boolean) return (bool)t ? 1 : 0; return (double)t; }
        static double D(JToken o, string k, double d) => Dn(o, k) ?? d;
        static bool B(JToken o, string k) { var t = o?[k]; if (t == null || t.Type == JTokenType.Null) return false; if (t.Type == JTokenType.Boolean) return (bool)t; if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) return (double)t != 0; return true; }
        static double[] DA(JToken o, string k) { var t = o?[k] as JArray; return t?.Select(x => (double)x).ToArray(); }
        static string[] SA(JToken o, string k) { var t = o?[k] as JArray; return t?.Select(x => (string)x).ToArray(); }

        public static BattleData FromJObject(JObject r)
        {
            var d = new BattleData();
            var ml = K(r, "MAX_LV"); if (ml != null) d.MaxLv = (int)ml;

            if (K(r, "CLASSES") is JObject cls)
                foreach (var p in cls.Properties())
                {
                    var c = new ClassDef { Id = p.Name, Name = S(p.Value, "name"), Title = S(p.Value, "title") };
                    if (p.Value["g"] is JObject g) foreach (var q in g.Properties()) c.G[q.Name] = q.Value.Select(x => (double)x).ToArray();
                    d.Classes[p.Name] = c;
                }
            if (K(r, "LEARN") is JObject le)
                foreach (var p in le.Properties())
                {
                    var l = new LearnDef();
                    if (p.Value["spells"] is JArray sp) foreach (var x in sp) l.Spells.Add(new KeyValuePair<int, string>((int)x[0], (string)x[1]));
                    if (p.Value["skills"] is JArray sk) foreach (var x in sk) l.Skills.Add(new KeyValuePair<int, string>((int)x[0], (string)x[1]));
                    d.Learn[p.Name] = l;
                }
            if (K(r, "SPELLS") is JObject sps) foreach (var p in sps.Properties()) d.Spells[p.Name] = ParseAction(p.Name, p.Value, true);
            if (K(r, "SKILLS") is JObject sks) foreach (var p in sks.Properties()) d.Skills[p.Name] = ParseAction(p.Name, p.Value, false);
            if (K(r, "ITEMS") is JObject its)
                foreach (var p in its.Properties())
                {
                    var v = p.Value;
                    d.Items[p.Name] = new ItemDef { Id = p.Name, Name = S(v, "name"), Kind = S(v, "kind"), Stat = S(v, "stat"), Desc = S(v, "desc"), Price = (int)D(v, "price", 0), Pw = Dn(v, "pw"), Ratio = Dn(v, "ratio"), Cure = SA(v, "cure"), FieldOnly = B(v, "fieldOnly"), Keep = B(v, "keep") };
                }
            if (K(r, "EQUIPS") is JObject eqs)
                foreach (var p in eqs.Properties())
                {
                    var v = p.Value;
                    var e = new EquipDef { Id = p.Name, Name = S(v, "name"), Slot = S(v, "slot"), Eq = S(v, "eq") ?? "", Tr = S(v, "tr"), El = S(v, "el"), Price = (int)D(v, "price", 0) };
                    foreach (var k in new[] { "hp", "mp", "atk", "def", "int", "imm", "spd" }) { var n = Dn(v, k); if (n.HasValue) e.Stats[k] = n.Value; }
                    if (v["res"] is JObject res) foreach (var q in res.Properties()) e.Res[q.Name] = (double)q.Value;
                    d.Equips[p.Name] = e;
                }
            if (K(r, "FAMILY") is JObject fam)
                foreach (var p in fam.Properties())
                    d.Family[p.Name] = new FamilyDef { Hp = D(p.Value, "hp", 1), Atk = D(p.Value, "atk", 1), Def = D(p.Value, "def", 1), Spd = D(p.Value, "spd", 1) };
            if (K(r, "MONSTERS") is JArray mons) foreach (var x in mons) d.Monsters.Add(ParseMonster(x));
            if (K(r, "BOSSES") is JArray bos) foreach (var x in bos) d.Bosses.Add(ParseMonster(x));
            if (K(r, "RARE") is JObject rare) d.Rare = ParseMonster(rare);
            if (K(r, "EACTS") is JObject ea)
                foreach (var p in ea.Properties())
                {
                    var v = p.Value;
                    d.EActs[p.Name] = new EActDef
                    {
                        Id = p.Name, Name = S(v, "name"), Msg = S(v, "msg"), St = S(v, "st"), Selfbuff = S(v, "selfbuff"), Elem = S(v, "elem"), Spell = S(v, "spell"),
                        Mul = Dn(v, "mul"), Rate = Dn(v, "rate"), Drain = B(v, "drain"), All = B(v, "all"), Flee = B(v, "flee"), Breath = DA(v, "breath"), Heal = DA(v, "heal"),
                        Ch = S(v, "ch"), Brk = S(v, "brk"), Pack = S(v, "pack"), Grab = S(v, "grab"), Gim = S(v, "gim"),
                        Wd = B(v, "wd"), Pall = B(v, "pall"), Trail = B(v, "trail"), Fly = B(v, "fly"), Guard = B(v, "guard"), Call = B(v, "call"), Cover = B(v, "cover")
                    };
                }
            if (K(r, "DIFFS") is JObject df)
                foreach (var p in df.Properties())
                {
                    var v = p.Value;
                    d.Diffs[p.Name] = new DiffDef
                    {
                        Key = p.Name, Name = S(v, "name"), Tag = S(v, "tag"), Ehp = D(v, "ehp", 1), Eatk = D(v, "eatk", 1), Bhp = D(v, "bhp", 1), Batk = D(v, "batk", 1),
                        Exp = D(v, "exp", 1), Gold = D(v, "gold", 1), Study = D(v, "study", 0), QNg = D(v, "qNg", 1), Kt = DA(v, "kt") ?? new[] { 1.7, 2.3, 3 },
                        Esc = D(v, "esc", 0), Lose = D(v, "lose", 0), NoQuiz = B(v, "noQuiz")
                    };
                }
            if (K(r, "EXPK") is JObject ek) { d.ExpKA = D(ek, "a", 0.66); d.ExpKB = D(ek, "b", 0.68); }
            if (K(r, "BOSS_FIX") is JObject bf) foreach (var p in bf.Properties()) d.BossFix[p.Name] = new StatFix { Hp = Dn(p.Value, "hp"), Atk = Dn(p.Value, "atk"), Mag = Dn(p.Value, "mag") };
            if (K(r, "REG_FIX") is JObject rf) foreach (var p in rf.Properties()) d.RegFix[int.Parse(p.Name)] = new StatFix { Hp = Dn(p.Value, "hp"), Atk = Dn(p.Value, "atk"), Mag = Dn(p.Value, "mag") };
            if (K(r, "PACE") is JValue pc) d.Pace = (double)pc;
            if (K(r, "PACE_R") is JObject pr) { d.PaceR.Clear(); foreach (var p in pr.Properties()) d.PaceR[int.Parse(p.Name)] = (double)p.Value; }
            if (K(r, "GOLD_R") is JObject gr) { d.GoldR.Clear(); foreach (var p in gr.Properties()) d.GoldR[int.Parse(p.Name)] = (double)p.Value; }
            if (K(r, "FORMS") is JObject fo) foreach (var p in fo.Properties()) d.Forms[int.Parse(p.Name)] = p.Value.Select(f => f.Select(x => (string)x).ToArray()).ToList();
            if (K(r, "STEAL") is JObject stl) foreach (var p in stl.Properties()) d.Steal[p.Name] = p.Value.Select(x => (string)x).ToArray();
            if (K(r, "EQTR") is JObject et) foreach (var p in et.Properties()) d.EqTr[p.Name] = (string)p.Value;
            if (K(r, "MEMBER_NAME") is JObject mn) foreach (var p in mn.Properties()) d.MemberNames[p.Name] = p.Value.Type == JTokenType.Null ? null : (string)p.Value;
            if (K(r, "EQ_LETTER") is JObject el) foreach (var p in el.Properties()) d.EqLetter[p.Name] = (string)p.Value;
            if (K(r, "START_EQ") is JObject se)
                foreach (var p in se.Properties())
                {
                    var m = new Dictionary<string, string>();
                    foreach (var q in ((JObject)p.Value).Properties()) m[q.Name] = (string)q.Value;
                    d.StartEq[p.Name] = m;
                }
            return d;
        }

        static ActionDef ParseAction(string id, JToken v, bool spell)
        {
            var hits = v["hits"] as JArray;
            return new ActionDef
            {
                Id = id, IsSpell = spell, Name = S(v, "name"), Kind = S(v, "kind"), Tgt = S(v, "tgt"), Elem = S(v, "elem"), St = S(v, "st"), Buff = S(v, "buff"), Stat = S(v, "stat"), Desc = S(v, "desc"),
                Mp = (int)D(v, "mp", 0), Pw = DA(v, "pw"), Hits = hits?.Select(x => (int)x).ToArray(),
                Rate = Dn(v, "rate"), Mul = Dn(v, "mul"), Ko = Dn(v, "ko"), Ratio = Dn(v, "ratio"),
                Twice = B(v, "twice"), CureAll = B(v, "cureAll"), FieldOnly = B(v, "fieldOnly"), Field = B(v, "field"), Fixed = B(v, "fixed"), Cure = SA(v, "cure"),
                First = B(v, "first"), Prey = B(v, "prey"), Regen = (int)D(v, "regen", 0), BossRate = Dn(v, "bossRate")
            };
        }

        public static MonsterDef ParseMonsterToken(JToken v) => ParseMonster(v);
        static MonsterDef ParseMonster(JToken v) => new MonsterDef
        {
            Name = S(v, "name"), Fam = S(v, "fam"), Weak = SE(v, "weak"), Resist = SE(v, "resist"), Nk = S(v, "nk"), Pal = (int)D(v, "pal", 0), Reg = (int)D(v, "reg", 0), Ml = D(v, "ml", 0),
            Acts = SA(v, "acts") ?? new string[0], Boss = B(v, "boss"), Metal = B(v, "metal"),
            HpM = Dn(v, "hpM"), AtkM = Dn(v, "atkM"), DefM = Dn(v, "defM"), ExpM = Dn(v, "expM"), GoldM = Dn(v, "goldM"), Size = Dn(v, "size"), Rise = Dn(v, "rise"), Ai = ParseAi(v?["ai"] as JObject)
        };
        static BossAi ParseAi(JObject o)
        {
            if (o == null) return null;
            var a = new BossAi { Dbl = Dn(o, "dbl"), Ex = S(o, "ex"), Heads = B(o, "heads"), Eye = B(o, "eye") };
            if (o["phases"] is JArray ph) foreach (var x in ph) a.Phases.Add(new BossAi.Phase { Hp = D(x, "hp", 1), On = S(x, "on"), Say = S(x, "say"), Seq = SA(x, "seq") ?? new string[0] });
            return a.Phases.Count > 0 ? a : null;
        }
    }
}
