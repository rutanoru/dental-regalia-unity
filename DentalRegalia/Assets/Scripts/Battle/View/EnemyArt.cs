// 敵の 名前 → 戦闘絵(Resources/TK/enemies/<key>、右向き。TK enemyImage の 結果を 書き出し担当が 出した もの)。
//  対応は Resources/TK/data/monsters.json / bosses.json(/ ura.json)の name → image。
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using System.Linq;
using UnityEngine;

namespace DentalRegalia.Battle
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]   // 読み込み済みの データの キャッシュ等。再生を またいで 残ってよい
    public static class EnemyArt
    {
        static Dictionary<string, string> map;

        static void Add(JToken v)
        {
            if (v == null) return;
            var n = (string)v["name"]; var im = v["image"]; var f = v["file"];
            string path = im != null && im.Type == JTokenType.String ? (string)im : f != null && f.Type == JTokenType.String ? "enemies/" + (string)f : null;
            if (string.IsNullOrEmpty(n) || path == null) return;
            map[n] = path; map[BattleData.Rename(n)] = path;
        }
        static void AddFile(string res, params string[] arrays)
        {
            var ta = Resources.Load<TextAsset>(res);
            if (ta == null) return;
            try
            {
                var o = JToken.Parse(ta.text);
                if (o is JArray a0) { foreach (var v in a0) Add(v); return; }
                foreach (var k in arrays)
                {
                    var t = o[k];
                    if (t is JArray a) foreach (var v in a) Add(v);
                    else if (t is JObject ob) { if (ob["name"] != null) Add(ob); else foreach (var p in ob.Properties()) if (p.Value is JObject pv) Add(pv); }
                }
            }
            catch (System.Exception e) { Debug.LogWarning($"[Battle] {res} を 読めない: {e.Message}"); }
        }
        static void Ensure()
        {
            if (map != null) return;
            map = new Dictionary<string, string>();
            AddFile("TK/data/monsters", "monsters", "rare", "MONSTERS", "RARE");
            AddFile("TK/data/bosses", "bosses", "BOSSES", "extra");
            AddFile("TK/data/ura", "MON", "BOSS", "monsters", "bosses");
            foreach (var kv in UraData.Load().Image) map[kv.Key] = kv.Value;
            // 書き出しが 手続きの 仮の 絵(procedural)だった もの → TK が 実際に 描く 絵(capture_tk_art.js)
            foreach (var kv in Override) map[kv.Key] = kv.Value;
            // 闇に 堕ちた 仲間(nakama.js foeCanvas の 闇の 姿。TK は 毎コマ 描きなおす。capture_tk_art.js で 1コマ 取った もの)
            foreach (var kv in BattleData.LoadDefault().DarkFoes) map[kv.Value.Name] = "BattleArt/dark_" + kv.Key;
        }
        /// <summary>名前 → Resources の パス(TK/ の 外)。ガイウスは nakama.js 2650 ensureArt の 絵</summary>
        public static readonly Dictionary<string, string> Override = new Dictionary<string, string> {
            { "門送りの祖 ガイウス", "BattleArt/ub_gaius" },
            // 序章の 相手(nk_data.js KID_FOES):TK の enemyImage の 結果(grin/iwao/lux = nakama.js foeCanvas、蝕の しずく = 種族の 絵 jelly の 色相 282°)
            { "ゴブリンの子", "BattleArt/kid_grin" }, { "目覚めの ゴーレム", "BattleArt/kid_iwao" }, { "亡霊騎士", "BattleArt/kid_lux" }, { "蝕の しずく", "BattleArt/kid_rot" },
        };
        static string Res(string p) => p.StartsWith("TK/") || p.StartsWith("BattleArt/") ? p : "TK/" + p;

        /// <summary>Resources/TK/ からの パス(拡張子なし)。分からなければ null</summary>
        public static string PathFor(string name) { Ensure(); return name != null && map.TryGetValue(name, out var p) ? p : null; }

        public static Texture2D Load(MonsterDef def)
        {
            if (def == null) return null;
            string name = def.ArtName ?? def.Name;   // 名前だけ 変えた 敵(おどる影 など)は もとの 絵
            if (def.Nk != null && PathFor(name) == null)
            {
                // nakama.js 140-165 foeCanvas:仲間モンスターの 歩行シート(3列×4段:下・左・右・上)の 右向き・真ん中の コマ
                var sh = TkTexture.Load("TK/chars/nk_" + def.Nk);
                if (sh != null)
                {
                    try
                    {
                        int fw = sh.width / 3, fh = sh.height / 4;
                        var px = sh.GetPixels(fw, sh.height - fh * 3, fw, fh);
                        var t2 = new Texture2D(fw, fh, TextureFormat.RGBA32, false) { name = "nk_" + def.Nk + "_R" }; t2.SetPixels(px); t2.Apply();
                        return t2;
                    }
                    catch (System.Exception) { return sh; }
                }
            }
            var p = PathFor(name);
            Texture2D t = null;
            if (p != null) t = TkTexture.Load(Res(p));
            if (t == null) t = TkTexture.Load("TK/enemies/" + name) ?? TkTexture.Load("BattleTest/enemies/" + name);
            // 絵の ない 敵(序章の 蝕の しずく):TK は 種族の 絵(FAM_IMG)を 色相 pal*47° で 使う。ここでは 同じ 種族の いちばん 弱い 魔物の 絵で 代える
            if (t == null && def.Fam != null)
            {
                var same = BattleData.LoadDefault().Monsters.Where(m => m.Fam == def.Fam).OrderBy(m => m.Ml).FirstOrDefault(m => PathFor(m.Name) != null);
                if (same != null) t = TkTexture.Load(Res(PathFor(same.Name)));
            }
            return t;
        }
    }
}
