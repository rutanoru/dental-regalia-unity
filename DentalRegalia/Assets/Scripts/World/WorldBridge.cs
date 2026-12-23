using System;
using System.Collections.Generic;
using DentalRegalia.Battle;
using DentalRegalia.Story;
using UnityEngine;

namespace DentalRegalia.World
{
    /// <summary>
    /// 他担当の API への窓口。PartyStore(Battle)は直接呼ぶ。
    /// Story の StoryDirector、UI の ShopService/InnService/ChurchService/AcademyService/GameMenu/ChoiceService も直接呼ぶ
    /// (反射は使わない。IL2CPP のストリップに耐える)。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class WorldBridge
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_equipIds = null; }

        // ---------------- Story(StoryDirector、直接) ----------------
        public static bool HasStory => true;

        /// <summary>Story が演出中(World は入力を止める)。</summary>
        public static bool StoryBusy => StoryDirector.IsBusy;

        public static void OnMapEnter(string mapId) { try { StoryDirector.OnMapEnter(mapId); } catch (Exception ex) { Debug.LogException(ex); } }

        public static bool TryHandle(string eventJson, string mapId)
        {
            try { return StoryDirector.TryHandle(eventJson, mapId); }
            catch (Exception ex) { Debug.LogException(ex); return false; }
        }

        /// <summary>段階に合う台詞。Story が該当なし(null)なら linesByStep → lines。</summary>
        public static string[] LinesFor(MapEventData e)
        {
            string[] l = null;
            try { l = StoryDirector.LinesFor(e.Json); } catch (Exception ex) { Debug.LogException(ex); }
            if (l != null && l.Length > 0) return l;
            return e.LinesForStep(GameFlow.State.step);
        }

        /// <summary>Story が マップを読んだ後に 足す人(出来事の JSON)。</summary>
        public static List<string> ExtraPeople(string mapId)
        {
            try { return StoryDirector.ExtraPeople(mapId); } catch (Exception ex) { Debug.LogException(ex); return null; }
        }

        /// <summary>頭の上のしるし("!" "?" "♥")。無ければ null。</summary>
        public static string EventMark(string eventJson, string mapId)
        {
            try { return StoryDirector.EventMark(eventJson, mapId); } catch (Exception ex) { Debug.LogException(ex); return null; }
        }

        /// <summary>Story が出し消しを決める出来事か(null なら World の決まりのまま)。</summary>
        public static bool? IsEventVisible(string eventJson, string mapId)
        {
            try { return StoryDirector.IsEventVisible(eventJson, mapId); } catch (Exception ex) { Debug.LogException(ex); return null; }
        }

        public static bool IsBlocked(string mapId, int x, int y)
        {
            try { return StoryDirector.IsBlocked(mapId, x, y); } catch (Exception ex) { Debug.LogException(ex); return false; }
        }

        public static string BlockedMessage(string mapId, int x, int y)
        {
            try { return StoryDirector.BlockedMessage(mapId, x, y); } catch (Exception ex) { Debug.LogException(ex); return null; }
        }

        public static void OnBossBeaten(string bossId) { try { StoryDirector.OnBossBeaten(bossId); } catch (Exception ex) { Debug.LogException(ex); } }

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

        /// <summary>学院(TK academyService(r, fromCircle))。</summary>
        public static bool OpenAcademy(int region, bool fromCircle, Action onClose)
        {
            AcademyService.Open(region, fromCircle, onClose);
            return true;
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
