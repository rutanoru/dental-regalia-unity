// 群れを作る(EncounterRequest.troopId → 敵の並び・地方・戦闘背景)。
//  region<n>  … battle.js 62-72 makeTroop(r)
//  kid:<K?>   … kinri_story.js 511-520(序章の森。NKD.FLOORS の ml / n)
//  boss<n>    … main.js 77 bossDef / 298 mkEnemy(b, r)・428-432(GD.BOSSES[8]/[9] は r=8、[10] は r=9)
//  ura:f<n>   … nakama.js 3182-3190(裏ダンジョンの 階 n の 群れ)
//  ura:<key>  … nakama.js 3026・3082-3096(ガイウス / カリエス 三形態。r=0)
//  乱数を引く順番は TK と同じ。
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.Battle
{
    /// <summary>裏ダンジョン〈白の揺籃〉の データ(TK window.URA)。</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]   // 読み込み済みの データの キャッシュ等。再生を またいで 残ってよい
    public sealed class UraData
    {
        public List<string> FloorNames = new List<string>();
        public List<string> FloorBg = new List<string>();
        public Dictionary<string, MonsterDef> Mon = new Dictionary<string, MonsterDef>();
        public List<List<string>> Pool = new List<List<string>>();
        public int[] Lvup = new int[0];
        public Dictionary<string, MonsterDef> Boss = new Dictionary<string, MonsterDef>();
        public Dictionary<string, int> BossFloor = new Dictionary<string, int>();
        public double RareChance = 1.0 / 24;
        /// <summary>名前 → 戦闘絵のパス(Resources/ 以下。分かれば)</summary>
        public Dictionary<string, string> Image = new Dictionary<string, string>();
        public string Source = "";

        static UraData cached;
        public static UraData Load()
        {
            if (cached != null) return cached;
            foreach (var path in new[] { "TK/data/ura", "BattleData/ura_fallback" })
            {
                var ta = Resources.Load<TextAsset>(path);
                if (ta == null) continue;
                try
                {
                    var u = Parse(JObject.Parse(ta.text));
                    if (u.Mon.Count == 0 || u.Pool.Count == 0) { Debug.LogWarning($"[Battle] {path} に 裏の 魔物が ない"); continue; }
                    u.Source = path; return cached = u;
                }
                catch (Exception e) { Debug.LogWarning($"[Battle] {path} を 読めない: {e.Message}"); }
            }
            return cached = new UraData { Source = "(なし)" };
        }
        public static void ClearCache() => cached = null;

        static JToken K(JObject o, params string[] keys)
        {
            foreach (var k in keys) foreach (var p in o.Properties()) if (string.Equals(p.Name, k, StringComparison.OrdinalIgnoreCase)) return p.Value;
            return null;
        }

        public static UraData Parse(JObject o)
        {
            var u = new UraData();
            if (K(o, "FLOORS") is JArray fl) foreach (var f in fl) { u.FloorNames.Add((string)f["name"]); u.FloorBg.Add((string)f["bg"] ?? "prison"); }
            var mon = K(o, "MON", "monsters");
            if (mon is JObject mo) foreach (var p in mo.Properties()) { var m = BattleData.ParseMonsterToken(p.Value); m.Name = m.Name ?? p.Name; u.Mon[m.Name] = m; ReadImage(u, m.Name, p.Value); }
            else if (mon is JArray ma) foreach (var v in ma) { var m = BattleData.ParseMonsterToken(v); u.Mon[m.Name] = m; ReadImage(u, m.Name, v); }
            if (K(o, "POOL", "pools") is JArray pl) foreach (var x in pl) u.Pool.Add(x.Select(n => (string)n).ToList());
            if (K(o, "LVUP") is JArray lv) u.Lvup = lv.Select(x => (int)x).ToArray();
            if (K(o, "BOSS", "bosses") is JObject bo) foreach (var p in bo.Properties()) { var m = BattleData.ParseMonsterToken(p.Value); u.Boss[p.Name] = m; ReadImage(u, m.Name, p.Value); }
            if (K(o, "BOSS_FLOOR") is JObject bf) foreach (var p in bf.Properties()) u.BossFloor[p.Name] = (int)p.Value;
            if (K(o, "RARE_CHANCE") is JValue rc) u.RareChance = (double)rc;
            if (K(o, "IMAGES", "image") is JObject im) foreach (var p in im.Properties()) u.Image[p.Name] = (string)p.Value;
            return u;
        }
        static void ReadImage(UraData u, string name, JToken v)
        {
            var im = v?["image"];
            if (im != null && im.Type == JTokenType.String) u.Image[name] = (string)im;
        }
    }

    /// <summary>戦闘背景の 決め方の 結果(mvassets.js 140-158 nbbKey)。</summary>
    public struct BattlebackInfo
    {
        /// <summary>Resources/TK/battlebacks/ の 中の 名前(field_3 / dungeon_8 / nbb_throne …)</summary>
        public string Name;
        /// <summary>白亜(hallP / forestP / throneP:色を 抜く)</summary>
        public bool Pale;
        /// <summary>throneF(変身後の 玉座の間:黒い月の 影)</summary>
        public bool Dark;
    }

    public sealed class TroopResult
    {
        public List<Enemy> Troop = new List<Enemy>();
        public int Region;
        public bool Boss;
        /// <summary>GD.BOSSES の 番号(boss&lt;n&gt;)。それ以外 -1</summary>
        public int BossIndex = -1;
        public bool Kid, Ura;
        /// <summary>物語2の 回想の 戦い(s2:shadow / s2:duel)。負けても「もう一度」も 宿戻りも 出さず World へ 返す</summary>
        public bool Recall, Duel;
        public int UraFloor = -1;
        public BattlebackInfo Back;
        /// <summary>TK battle() の o.bgm || (boss ? 'boss' : 'battle')。音担当(AudioDirector)向け</summary>
        public string Bgm = BgmBattle;
        public string Error;
        public const string BgmBattle = "battle", BgmBoss = "boss", BgmDemon = "03_Battle_Against_the_Demon.mp3";
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]   // 読み込み済みの データの キャッシュ等。再生を またいで 残ってよい
    public static class TroopFactory
    {
        // ---------------- 序章の森 ----------------
        sealed class KidFloor { public int[] Ml = { 1, 4 }, N = { 1, 2 }; }
        static Dictionary<string, KidFloor> kidFloors;
        static KidFloor KidFloorOf(string id)
        {
            if (kidFloors == null)
            {
                kidFloors = new Dictionary<string, KidFloor>();
                var ta = Resources.Load<TextAsset>("BattleData/kid_floors");
                if (ta != null)
                {
                    var o = JObject.Parse(ta.text);
                    foreach (var p in ((JObject)o["FLOORS"]).Properties())
                        kidFloors[p.Name] = new KidFloor { Ml = p.Value["ml"].Select(x => (int)x).ToArray(), N = p.Value["n"].Select(x => (int)x).ToArray() };
                }
            }
            return id != null && kidFloors.TryGetValue(id, out var f) ? f : new KidFloor();
        }

        /// <summary>kinri_story.js 511-520</summary>
        public static List<Enemy> KidTroop(BattleData D, string floorId, IBattleRandom R, string diff)
        {
            var F = KidFloorOf(floorId);
            int lo = F.Ml[0], hi = F.Ml[1], n0 = F.N[0], n1 = F.N[1];
            var pool = D.Monsters.Where(m => m.Reg <= 1 && m.Ml >= lo && m.Ml <= hi).ToList();
            if (pool.Count == 0) pool = D.Monsters.Where(m => m.Reg == 0 && m.Ml <= 4).ToList();
            var kinds = R.Shuffle(pool.ToList()).Take(R.Rint(1, 2)).ToList();
            int n = R.Rint(n0, n1); var list = new List<Enemy>();
            for (int i = 0; i < n; i++) list.Add(BattleSystem.MkEnemy(D, R.Pick(kinds), 0, diff, true));
            return list;
        }

        /// <summary>nakama.js 3182-3190</summary>
        public static List<Enemy> UraTroop(BattleData D, UraData U, int f, IBattleRandom R, string diff)
        {
            f = Math.Max(0, Math.Min(U.Pool.Count - 1, f));
            var pool = U.Pool[f].Where(U.Mon.ContainsKey).Select(n => U.Mon[n]).ToList();
            var kinds = R.Shuffle(pool.ToList()).Take(R.Rint(1, 2)).ToList();
            int n = R.Rint(f == 0 ? 1 : 2, f >= 4 ? 3 : 4); var list = new List<Enemy>();
            int up = f < U.Lvup.Length ? U.Lvup[f] : 0;
            for (int i = 0; i < n; i++)
            {
                var d = R.Pick(kinds);
                if (up != 0) { d = d.Clone(); d.Ml = d.Ml + up; }
                list.Add(BattleSystem.MkEnemy(D, d, 0, diff, true));
            }
            if (R.Next() < U.RareChance && D.Rare != null) list[list.Count - 1] = BattleSystem.MkEnemy(D, D.Rare, 0, diff, true);
            return list;
        }

        static Enemy Alias(BattleData D, MonsterDef d, string name, int ml, string[] acts, string diff)
        {
            d = d.Clone(); d.Ml = ml; d.Acts = acts;
            var e = BattleSystem.MkEnemy(D, d, 7, diff); e.Def = e.Def.Clone(); e.Def.ArtName = d.Name; e.Def.Name = e.Name = name; return e;
        }

        /// <summary>main.js 77:bossDef(r) の 逆。GD.BOSSES[n] を 出す 地方</summary>
        public static int BossRegion(int n) => n >= 10 ? 9 : n >= 8 ? 8 : n;

        static readonly string[] NBB_FIELD = { "grass", "forest", "desert", "volcano", null, "snow", "cliff", null, null, "sky" };

        /// <summary>
        /// troopId から 群れを 作る。names(EncounterRequest.enemies)が あれば そちらを 優先。
        /// kidFlag は TK の S.flags.kid(序章の間は region でも 森の 群れ)。dungeon は 今の マップが ダンジョンか。
        /// </summary>
        /// <param name="fall">TK の S.flags.fall &amp;&amp; !S.flags.clear(世界が 蝕まれている 間。地方0〜6の フィールドは 荒野の 背景)</param>
        public static TroopResult Make(BattleData D, BattleParty party, string troopId, string[] names, bool kidFlag, bool dungeon, string diff, IBattleRandom R, bool fall = false)
        {
            var res = new TroopResult(); var lp = BattleSystem.LastPrepared; int lpR = BattleSystem.LastPreparedRegion; string lpD = BattleSystem.LastPreparedDiff;
            troopId = (troopId ?? "").Trim();
            bool named = names != null && names.Any(x => !string.IsNullOrEmpty(x));
            int n;
            if (troopId == "vice")
            {
                // nakama.js 538: battle([mkEnemy(VX.BOSS, 7)], { boss: true, r: 3, bgm: '03_Battle_Against_the_Demon.mp3' })
                res.Boss = true; res.Region = 3; res.Bgm = TroopResult.BgmDemon;
                if (D.Extra.TryGetValue("vice", out var vx)) res.Troop.Add(BattleSystem.MkEnemy(D, vx, 7, diff));
                else res.Error = "bosses.json の extra.vice が ない";
                res.Back = BackFor(3, dungeon, fall);
            }
            else if (troopId == "s2:shadow" || troopId == "s2:duel")
            {
                // nakama.js 5628-5650(月食の夜の 回想):名前は RC.alias の 言いかえ。能力は もとの 名前で 作る
                res.Recall = true; res.Region = 0; res.Back = BackFor(0, true, fall);
                if (troopId == "s2:shadow")
                {
                    var pool = D.Monsters.Where(m => m.Reg == 7).ToList();
                    var d = pool.FirstOrDefault(m => new[] { "シャドウ", "カゲ", "影", "ダーク" }.Any(m.Name.Contains)) ?? pool[0];
                    for (int i = 0; i < 2; i++)
                    {
                        var e = Alias(D, d, "おどる影", 24, new[] { "atk", "atk", "double" }, diff);
                        e.Hp = e.MHp = JsMath.RoundI(e.MHp * 0.8); res.Troop.Add(e);
                    }
                }
                else if (D.Extra.TryGetValue("vice", out var vd))
                {
                    var e = Alias(D, vd, "兜の騎士", 30, new[] { "atk", "vxThrust", "atk" }, diff);
                    e.Exp = 0; e.Hp = e.MHp = 99999; e.Atk = JsMath.RoundI(e.Atk * 0.7); res.Troop.Add(e);
                    res.Duel = true; res.Bgm = TroopResult.BgmDemon;
                }
                else res.Error = "bosses.json の extra.vice が ない";
            }
            else if (troopId == "kid:crow")
            {
                // kinri_story.js 720: battle([mkEnemy(CROW, 0)], { boss: true, r: 0 })。禁裏の森(CUR.kin)なので 背景は forest
                res.Boss = true; res.Kid = true; res.Region = 0; res.Bgm = TroopResult.BgmBoss;
                if (D.Extra.TryGetValue("kidCrow", out var cr)) res.Troop.Add(BattleSystem.MkEnemy(D, cr, 0, diff, true));
                else res.Error = "bosses.json の extra.kidCrow が ない";
                res.Back = new BattlebackInfo { Name = "nbb_forest" };
            }
            else if (troopId.StartsWith("nk:"))
            {
                // nakama.js 250 adapter.battle('dark:'+id):[mkEnemy(darkDef(id), ctx.r)]、boss、bgm 'boss'。r = 迷宮の 地域 = MON[id].reg
                if (!D.DarkFoes.TryGetValue(troopId.Substring(3), out var dd)) res.Error = "kid_foes.json の DARK に " + troopId + " が ない";
                else
                {
                    res.Region = dd.Reg; res.Boss = true; res.Bgm = TroopResult.BgmBoss;
                    res.Troop.Add(BattleSystem.MkEnemy(D, dd, dd.Reg, diff));
                    res.Back = BackFor(dd.Reg, dungeon, fall);
                }
            }
            else if (troopId == "kid:puruFoes" || troopId == "kid:rot" || (troopId.StartsWith("kid:") && D.KidFoes.ContainsKey(troopId.Substring(4))))
            {
                // nakama.js 248-253 adapter.battle(序章の 台本):battle(troop, { r: ctx.r || 0 })。森(CUR.kin)なので 背景は forest
                string key = troopId.Substring(4);
                res.Kid = true; res.Region = 0; res.Back = new BattlebackInfo { Name = "nbb_forest" };
                if (key == "puruFoes")
                {
                    var pool = D.Monsters.Where(m => m.Reg == 0 && m.Ml >= 1 && m.Ml <= 2).ToList();
                    res.Troop.Add(BattleSystem.MkEnemy(D, R.Pick(pool), 0, diff, true)); res.Troop.Add(BattleSystem.MkEnemy(D, R.Pick(pool), 0, diff, true));
                }
                else if (!D.KidFoes.TryGetValue(key, out var kf)) res.Error = "kid_foes.json に " + key + " が ない";
                else if (key == "rot") { res.Troop.Add(BattleSystem.MkEnemy(D, kf, 0, diff, true)); res.Troop.Add(BattleSystem.MkEnemy(D, kf, 0, diff, true)); }
                else { res.Troop.Add(BattleSystem.MkEnemy(D, kf, 0, diff, true)); res.Boss = true; res.Bgm = TroopResult.BgmBoss; }
            }
            else if (troopId.StartsWith("boss") && int.TryParse(troopId.Substring(4), out n))
            {
                if (n < 0 || n >= D.Bosses.Count) { res.Error = "ボスの 番号が ない: " + troopId; n = Math.Max(0, Math.Min(D.Bosses.Count - 1, n)); }
                int r = BossRegion(n);
                res.Boss = true; res.BossIndex = n; res.Region = r;
                res.Bgm = n >= 8 ? TroopResult.BgmDemon : TroopResult.BgmBoss;   // main.js 298(r===9)/ 428・432
                res.Troop.Add(BattleSystem.MkEnemy(D, D.Bosses[n], r, diff));
                res.Back = n == 9 ? new BattlebackInfo { Name = "nbb_throne", Dark = true }
                         : n == 8 ? new BattlebackInfo { Name = "nbb_throne" }
                         : n == 10 ? new BattlebackInfo { Name = "nbb_sky" }
                         : new BattlebackInfo { Name = "dungeon_" + r };
            }
            else if (troopId.StartsWith("ura:"))
            {
                var U = UraData.Load(); var key = troopId.Substring(4);
                res.Ura = true; res.Region = 0;
                int f;
                if (key.StartsWith("f") && int.TryParse(key.Substring(1), out f))
                {
                    res.UraFloor = f;
                    if (U.Pool.Count > 0) res.Troop = UraTroop(D, U, f, R, diff);
                    else { res.Error = "裏の 魔物の データが ない"; res.Troop = BattleSystem.MakeTroop(D, party, 8, R, diff); }
                }
                else if (U.Boss.TryGetValue(key, out var b))
                {
                    res.Boss = true; res.Bgm = TroopResult.BgmDemon; res.UraFloor = U.BossFloor.TryGetValue(key, out var bf) ? bf : Math.Max(0, U.FloorBg.Count - 1);
                    res.Troop.Add(BattleSystem.MkEnemy(D, b, 0, diff, true));
                }
                else { res.Error = "裏の 群れが ない: " + key; res.Troop = BattleSystem.MakeTroop(D, party, 8, R, diff); }
                string bg = res.UraFloor >= 0 && res.UraFloor < U.FloorBg.Count ? U.FloorBg[res.UraFloor] : "prison";
                bool pale = bg.EndsWith("P");
                res.Back = new BattlebackInfo { Name = "nbb_" + (pale ? bg.Substring(0, bg.Length - 1) : bg), Pale = pale };
            }
            else if (troopId.StartsWith("kid:") || (kidFlag && troopId.StartsWith("region")))
            {
                res.Kid = true; res.Region = 0;
                res.Troop = KidTroop(D, troopId.StartsWith("kid:") ? troopId.Substring(4) : null, R, diff);
                res.Back = new BattlebackInfo { Name = "nbb_forest" };   // kinri_story.js 524 / nbbKey 147
            }
            else
            {
                int r = 0;
                if (troopId.StartsWith("region") && !int.TryParse(troopId.Substring(6), out r)) { res.Error = "地方の 番号が 読めない: " + troopId; r = 0; }
                else if (!troopId.StartsWith("region") && troopId.Length > 0) res.Error = "知らない troopId: " + troopId;
                res.Region = r;
                // 名前だけの 依頼(npc2.js 150 マーシャを 助ける 戦闘など:battle(troop, { r: 0 }))は 群れを 作らない
                if (!(named && troopId.Length == 0)) res.Troop = BattleSystem.MakeTroop(D, party, r, R, diff);
                res.Back = BackFor(r, dungeon, fall);
            }
            // 名前で 指定された 敵(EncounterRequest.enemies)
            if (named && lp != null && lp.Count == names.Length && lpR == res.Region && lpD == diff && !res.Boss && !res.Ura && !res.Kid && lp.Select(e => e.Def.Name).SequenceEqual(names) && lp.All(e => !e.Inited))
            {
                res.Troop = lp; BattleSystem.LastPrepared = null;   // World が MakeTroop で 作った 隊(役割・HPの 倍率つき)を そのまま 使う
            }
            else if (names != null && names.Length > 0)
            {
                var list = new List<Enemy>();
                foreach (var nm in names)
                {
                    var def = D.FindMonster(nm) ?? (UraData.Load().Mon.TryGetValue(nm ?? "", out var um) ? um : null);
                    if (def == null) { Debug.LogWarning("[Battle] 敵が 見つからない: " + nm); continue; }
                    list.Add(BattleSystem.MkEnemy(D, def, res.Region, diff, res.Ura || res.Kid));
                    if (def.Boss) { res.Boss = true; if (res.Bgm == TroopResult.BgmBattle) res.Bgm = TroopResult.BgmBoss; }
                }
                if (list.Count > 0) res.Troop = list;
            }
            return res;
        }

        /// <summary>mvassets.js 140-158 nbbKey(ふつうの 戦闘)→ 書き出された 背景の 名前</summary>
        public static BattlebackInfo BackFor(int r, bool dungeon, bool fall = false)
        {
            int rr = Math.Max(0, Math.Min(9, r));
            // mvassets.js 113 / 156:蝕まれた 世界(fall で まだ clear 前)は 地方0〜6の フィールドが 荒野(field_r_fall)
            if (!dungeon && fall && rr <= 6) return new BattlebackInfo { Name = "field_" + rr + "_fall" };
            return new BattlebackInfo { Name = (dungeon ? "dungeon_" : "field_") + rr };
        }

        /// <summary>EncounterRequest.battleback の 解釈("field_3" / "dungeon_8" / "nbb_hall" / "3")。読めなければ null</summary>
        /// <summary>依頼の 背景名が "field_0".."field_6" で 世界が 蝕まれている 間なら "_fall" を 付ける</summary>
        public static string FallName(string bb, bool fall)
        {
            if (!fall || bb == null || !bb.StartsWith("field_") || bb.EndsWith("_fall")) return bb;
            return int.TryParse(bb.Substring(6), out int r) && r >= 0 && r <= 6 ? bb + "_fall" : bb;
        }

        public static string ParseBattleback(string s, out bool numeric, out int region)
        {
            numeric = false; region = 0;
            if (string.IsNullOrEmpty(s)) return null;
            if (int.TryParse(s, out region)) { numeric = true; return null; }
            return s.StartsWith("battlebacks/") ? s.Substring(12) : s;
        }
    }
}
