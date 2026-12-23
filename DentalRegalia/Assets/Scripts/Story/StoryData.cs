// 物語の 台本データ(Assets/Resources/Story/story_events.json)。
// TK(dr_tk)を Playwright で 実際に 動かし、say/narrate/選択/加入/段階/旗 を 記録した もの(作り話は 入れない)。
// 形: { crownNames, steps, synopsis, partyTalk, bossNames, texts, triggers[], blocks[], gates[], exits[], scripts{ id: { ops[] } } }
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.Story
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class StoryData
    {
        public const string ResourcePath = "Story/story_events";
        static JObject s_root;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_root = null; }

        /// <summary>台本全体(初回に Resources から 読む)。読めなければ 空。</summary>
        public static JObject Root
        {
            get
            {
                if (s_root != null) return s_root;
                var ta = Resources.Load<TextAsset>(ResourcePath);
                if (ta == null) { Debug.LogError("[Story] " + ResourcePath + " が無い"); s_root = new JObject(); return s_root; }
                try { s_root = JObject.Parse(ta.text); }
                catch (System.Exception e) { Debug.LogError("[Story] 台本の 読み込みに 失敗: " + e.Message); s_root = new JObject(); }
                return s_root;
            }
        }

        public static JArray Triggers => Root["triggers"] as JArray ?? new JArray();
        public static JArray Blocks => Root["blocks"] as JArray ?? new JArray();
        public static JArray Gates => Root["gates"] as JArray ?? new JArray();
        public static JArray Exits => Root["exits"] as JArray ?? new JArray();

        /// <summary>台本(操作の 列)。無ければ null。</summary>
        public static JArray Script(string id)
        {
            var s = Root["scripts"]?[id];
            return s?["ops"] as JArray;
        }
        public static bool HasScript(string id) => Script(id) != null;

        public static IEnumerable<string> ScriptIds
        {
            get { if (Root["scripts"] is JObject o) foreach (var p in o.Properties()) yield return p.Name; }
        }

        /// <summary>STORY.CROWN_NAMES[i]</summary>
        public static string CrownName(int i)
        {
            var a = Root["crownNames"] as JArray;
            return a != null && i >= 0 && i < a.Count ? (string)a[i] : null;
        }

        /// <summary>STORY.STEPS[step] の ch(章)と goal(目的)。</summary>
        public static string Chapter(int step) => (string)(Root["steps"] as JArray)?[Mathf.Clamp(step, 0, 18)]?["ch"] ?? "";
        public static string Goal(int step) => (string)(Root["steps"] as JArray)?[Mathf.Clamp(step, 0, 18)]?["goal"] ?? "";
        public static string Synopsis(int step) => (string)(Root["synopsis"] as JArray)?[Mathf.Clamp(step, 0, 18)] ?? "";

        /// <summary>仲間の 魔物の もとの 名前(id → 名前)。</summary>
        public static System.Collections.Generic.Dictionary<string, string> NkNames
        {
            get
            {
                var d = new System.Collections.Generic.Dictionary<string, string>();
                if (Root["nkNames"] is JObject o) foreach (var q in o.Properties()) d[q.Name] = (string)q.Value;
                return d;
            }
        }
        public static string Text(string key) => (string)Root["texts"]?[key]?["text"];
    }
}
