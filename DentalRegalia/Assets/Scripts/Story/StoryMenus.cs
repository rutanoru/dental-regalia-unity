// UI の MenuBridge の 口に Story の 中身を 入れる(UI は Story を 直接 呼ばない)。
// なまえ:nk_data.js:53-77(NKD.nm / setName / nameErr)。保存は GameFlow.State.extraJson の "nkNames"(TK S.nkNames)。
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.Story
{
    public static class StoryMenus
    {
        public const int NameMax = 6;   // NKD.NAME_MAX

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void Install()
        {
            MenuBridge.IsMon = IsMon;
            MenuBridge.MonRace = id => Str("nkRace", id);
            MenuBridge.MonBaseName = id => Str("nkNames", id);
            MenuBridge.GetMonName = MonName;
            MenuBridge.SetMonName = SetMonName;
            MenuBridge.MonNameErr = (id, v) => NameErr(id, v);
            MenuBridge.MonNameMax = NameMax;
            MenuBridge.BondMenuOn = StoryBond.MenuOn;
            MenuBridge.BondRows = StoryBond.Rows;
            MenuBridge.BondTalk = StoryBond.Talk;
            MenuBridge.KzMenuOn = StoryKz.MenuOn;
            MenuBridge.KzRows = StoryKz.Rows;
            MenuBridge.KzTalk = StoryKz.MenuTalk;
            MenuBridge.QuestMenuOn = StoryQuest.MenuOn;
            MenuBridge.QuestRows = StoryQuest.Rows;
        }

        static string Str(string key, string id) => id == null ? null : (string)(StoryData.Root[key] as JObject)?[id];
        public static bool IsMon(string id) => Str("nkNames", id) != null;

        static JObject Names()
        {
            var s = GameFlow.State?.extraJson;
            if (string.IsNullOrEmpty(s)) return null;
            try { return JObject.Parse(s)["nkNames"] as JObject; } catch (System.Exception) { return null; }
        }

        /// <summary>NKD.nm:つけた 名前、無ければ もとの 名前。</summary>
        public static string MonName(string id)
        {
            var c = (string)Names()?[id ?? ""];
            return !string.IsNullOrEmpty(c) ? c : (Str("nkNames", id) ?? id);
        }

        /// <summary>つけた 名前 → 仲間の 魔物の id(nk_data.js:84 idByName の つけた 名前の 分)。無ければ null。</summary>
        public static string MonIdByName(string name)
        {
            var n = Names(); if (n == null || string.IsNullOrEmpty(name)) return null;
            foreach (var q in n.Properties()) if ((string)q.Value == name) return q.Name;
            return null;
        }

        /// <summary>NKD.setName:空か もとの 名前なら 消す。</summary>
        public static void SetMonName(string id, string v)
        {
            if (!IsMon(id) || GameFlow.State == null) return;
            v = (v ?? "").Trim();
            JObject j;
            try { j = string.IsNullOrEmpty(GameFlow.State.extraJson) ? new JObject() : JObject.Parse(GameFlow.State.extraJson); }
            catch (System.Exception) { j = new JObject(); }
            var n = j["nkNames"] as JObject ?? new JObject();
            if (v.Length == 0 || v == Str("nkNames", id)) n.Remove(id); else n[id] = v;
            j["nkNames"] = n;
            GameFlow.State.extraJson = j.ToString(Newtonsoft.Json.Formatting.None);
        }

        /// <summary>NKD.nameErr(others は 今の 仲間の 名前:主人公・人の 仲間・ほかの 魔物)。空なら つけられる。</summary>
        public static string NameErr(string id, string v)
        {
            v = (v ?? "").Trim();
            if (v.Length == 0) return "";
            if (new System.Globalization.StringInfo(v).LengthInTextElements > NameMax) return NameMax + "文字まで です";
            if (Regex.IsMatch(v, "[「」『』\n\r\f{}<>&\"'\\\\]")) return "使えない 文字が 入っています";
            // nakama.js:36 renameScene の others:ほかの 仲間(主人公の 名前と、その 魔物 以外の 表示名)
            // nakama.js nameInputMon:[S.name] + ほかの 仲間の 表示名
            var p = Battle.PartyStore.Current;
            var others = new[] { GameFlow.State?.heroName }.Concat(p.Members.Where(m => m.Id != id).Select(m => IsMon(m.Id) ? MonName(m.Id) : p.Name(m)));
            if (others.Any(o => !string.IsNullOrEmpty(o) && o == v)) return "ほかの 仲間と 同じ 名前です";
            return "";
        }
    }
}
