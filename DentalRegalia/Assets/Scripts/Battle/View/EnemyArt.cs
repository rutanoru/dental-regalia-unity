// 敵の 名前 → 戦闘絵(Resources/TK/enemies/<key>、右向き。TK enemyImage の 結果を 書き出し担当が 出した もの)。
//  対応は Resources/TK/data/monsters.json / bosses.json(/ ura.json)の name → image。
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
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
            AddFile("TK/data/bosses", "bosses", "BOSSES");
            AddFile("TK/data/ura", "MON", "BOSS", "monsters", "bosses");
            foreach (var kv in UraData.Load().Image) map[kv.Key] = kv.Value;
        }

        /// <summary>Resources/TK/ からの パス(拡張子なし)。分からなければ null</summary>
        public static string PathFor(string name) { Ensure(); return name != null && map.TryGetValue(name, out var p) ? p : null; }

        public static Texture2D Load(MonsterDef def)
        {
            if (def == null) return null;
            var p = PathFor(def.Name);
            Texture2D t = null;
            if (p != null) t = Resources.Load<Texture2D>(p.StartsWith("TK/") ? p : "TK/" + p);
            if (t == null) t = Resources.Load<Texture2D>("TK/enemies/" + def.Name) ?? Resources.Load<Texture2D>("BattleTest/enemies/" + def.Name);
            return t;
        }
    }
}
