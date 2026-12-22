using System;
using System.Collections.Generic;
using System.Reflection;
using DentalRegalia.Battle;
using UnityEngine;

namespace DentalRegalia.World
{
    /// <summary>
    /// 他担当の API への窓口。PartyStore(Battle)は直接呼ぶ。
    /// Story の StoryDirector、UI の ShopService/InnService/GameMenu/ChoiceService は、統括が決めた署名の名前で探して呼ぶ
    /// 薄い仮の層(相手がまだ無い間はログなど TK に近い代わりの動き)。相手ができたら直接呼びに差し替える。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class WorldBridge
    {
        // ---------------- 型と関数の探索 ----------------
        static readonly Dictionary<string, Type> s_types = new Dictionary<string, Type>();
        static readonly Dictionary<string, MethodInfo> s_methods = new Dictionary<string, MethodInfo>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_types.Clear(); s_methods.Clear(); s_equipIds = null; }

        static Type FindType(string fullName)
        {
            if (s_types.TryGetValue(fullName, out var t)) return t;
            t = null;
            try { t = typeof(WorldBridge).Assembly.GetType(fullName, false) ?? Type.GetType(fullName, false); } catch (Exception) { t = null; }
            s_types[fullName] = t;
            return t;
        }

        static MethodInfo FindMethod(string typeName, string method, params Type[] args)
        {
            string key = typeName + "." + method + "(" + args.Length + ")";
            if (s_methods.TryGetValue(key, out var m)) return m;
            m = null;
            var t = FindType(typeName);
            if (t != null)
            {
                m = t.GetMethod(method, BindingFlags.Public | BindingFlags.Static, null, args, null);
                if (m == null)
                {
                    foreach (var c in t.GetMethods(BindingFlags.Public | BindingFlags.Static))
                    {
                        if (c.Name != method) continue;
                        var ps = c.GetParameters();
                        if (ps.Length < args.Length) continue;
                        bool ok = true;
                        for (int i = 0; i < ps.Length; i++)
                        {
                            if (i < args.Length) { if (!ps[i].ParameterType.IsAssignableFrom(args[i])) { ok = false; break; } }
                            else if (!ps[i].IsOptional) { ok = false; break; }
                        }
                        if (ok) { m = c; break; }
                    }
                }
            }
            s_methods[key] = m;
            return m;
        }

        static object Call(MethodInfo m, params object[] args)
        {
            if (m == null) return null;
            var ps = m.GetParameters();
            object[] full = args;
            if (ps.Length > args.Length)
            {
                full = new object[ps.Length];
                Array.Copy(args, full, args.Length);
                for (int i = args.Length; i < ps.Length; i++) full[i] = ps[i].DefaultValue;
            }
            try { return m.Invoke(null, full); }
            catch (TargetInvocationException ex) { Debug.LogException(ex.InnerException ?? ex); return null; }
        }

        static object GetStaticProp(string typeName, string prop)
        {
            var t = FindType(typeName);
            if (t == null) return null;
            try
            {
                var p = t.GetProperty(prop, BindingFlags.Public | BindingFlags.Static);
                if (p != null) return p.GetValue(null);
                var f = t.GetField(prop, BindingFlags.Public | BindingFlags.Static);
                if (f != null) return f.GetValue(null);
            }
            catch (TargetInvocationException ex) { Debug.LogException(ex.InnerException ?? ex); }
            return null;
        }

        // ---------------- Story ----------------
        const string Story = "DentalRegalia.Story.StoryDirector";

        public static bool HasStory => FindType(Story) != null;

        /// <summary>Story が演出中(World は入力を止める)。</summary>
        public static bool StoryBusy => GetStaticProp(Story, "IsBusy") is bool b && b;

        public static void OnMapEnter(string mapId) => Call(FindMethod(Story, "OnMapEnter", typeof(string)), mapId);

        public static bool TryHandle(string eventJson, string mapId)
            => Call(FindMethod(Story, "TryHandle", typeof(string), typeof(string)), eventJson, mapId) is bool b && b;

        /// <summary>段階に合う台詞。Story が無い/該当なし(null)なら linesByStep → lines。</summary>
        public static string[] LinesFor(MapEventData e)
        {
            var m = FindMethod(Story, "LinesFor", typeof(string));
            if (m != null && Call(m, e.Json) is string[] l && l.Length > 0) return l;
            return e.LinesForStep(GameFlow.State.step);
        }

        public static bool IsBlocked(string mapId, int x, int y)
            => Call(FindMethod(Story, "IsBlocked", typeof(string), typeof(int), typeof(int)), mapId, x, y) is bool b && b;

        public static string BlockedMessage(string mapId, int x, int y)
            => Call(FindMethod(Story, "BlockedMessage", typeof(string), typeof(int), typeof(int)), mapId, x, y) as string;

        public static void OnBossBeaten(string bossId) => Call(FindMethod(Story, "OnBossBeaten", typeof(string)), bossId);

        // ---------------- UI ----------------
        /// <summary>選択(UI の ChoiceService)。cancelIndex は取消で選ばれる番号。</summary>
        public static void Ask(string question, string[] options, Action<int> onPick, int cancelIndex = -1)
            => ChoiceService.Ask(question, options, onPick, cancelIndex, cancelIndex >= 0);

        public static bool OpenShop(string shopId, Action onClose)
        {
            if (string.IsNullOrEmpty(shopId)) return false;
            ShopService.Open(shopId, onClose);
            return true;
        }

        public static bool OpenInn(int price, Action onClose)
        {
            InnService.Open(price, onClose);
            return true;
        }

        /// <summary>メニュー(GameMenu.Open(onClose))。</summary>
        public static bool OpenMenu(Action onClose)
        {
            if (GameMenu.IsOpen) return false;
            GameMenu.Open(onClose);
            return true;
        }

        /// <summary>教会(ChurchService.Open(region, onClose))。</summary>
        public static bool OpenChurch(int region, Action onClose)
        {
            ChurchService.Open(region, onClose);
            return true;
        }

        /// <summary>学院(TK academyService(r, fromCircle))。UI に AcademyService.Open(int,bool,Action) が出来るまでは false。</summary>
        public static bool OpenAcademy(int region, bool fromCircle, Action onClose)
        {
            var m = FindMethod("AcademyService", "Open", typeof(int), typeof(bool), typeof(Action));
            if (m != null) { Call(m, region, fromCircle, onClose); return true; }
            m = FindMethod("AcademyService", "Open", typeof(int), typeof(Action));
            if (m != null) { Call(m, region, onClose); return true; }
            return false;
        }

        /// <summary>UI の窓(メニュー・店・宿・会話・選択・幕)が開いているか。</summary>
        public static bool UiOpen => UIModal.AnyOpen;

        // ---------------- Battle(PartyStore、直接) ----------------
        public static void AddItem(string id, int n) => PartyStore.AddItem(id, n);
        public static void AddEquip(string id, int n) => PartyStore.AddEquip(id, n);
        public static void AddGold(long n) => PartyStore.AddGold(n);

        /// <summary>今のパーティの並び(先頭が主人公)。</summary>
        public static List<string> PartyIds()
        {
            var ids = new List<string>();
            try
            {
                var p = PartyStore.Current;
                if (p != null) foreach (var m in p.Members) if (m != null && !string.IsNullOrEmpty(m.Id)) ids.Add(m.Id);
            }
            catch (Exception ex) { Debug.LogWarning("[World] PartyStore.Current: " + ex.Message); }
            if (ids.Count == 0) ids.Add("hero");
            return ids;
        }

        /// <summary>道具か装備か(gd.json の EQUIPS に載っていれば装備)。</summary>
        public static bool IsEquip(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            if (s_equipIds == null)
            {
                s_equipIds = new HashSet<string>();
                try
                {
                    var d = PartyStore.Data;
                    if (d != null && d.Equips != null) foreach (var k in d.Equips.Keys) s_equipIds.Add(k);
                }
                catch (Exception ex) { Debug.LogWarning("[World] 装備一覧: " + ex.Message); }
            }
            return s_equipIds.Contains(id);
        }
        static HashSet<string> s_equipIds;
    }
}
