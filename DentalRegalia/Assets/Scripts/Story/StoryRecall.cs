// 遊べる 回想「あの夜」(TK nakama.js recall):S の 写しを 使い、終わったら 元に 戻す(経験値・持ち物・記録は 動かない)。
using System.Linq;
using DentalRegalia.Battle;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.Story
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class StoryRecall
    {
        /// <summary>回想の 中(この 間は 保存しない)。</summary>
        public static bool On { get; private set; }
        static string s_party, s_extra; static int s_gold;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { On = false; s_party = s_extra = null; }

        /// <summary>TK:lux を Lv40 以上に、持ち物は ガム 5・キシリトールガム 3、S.party = ['lux']。</summary>
        public static void Begin(JToken o)
        {
            if (On) return;
            PartyStore.Commit();
            var st = GameFlow.State; s_party = st.partyJson; s_extra = st.extraJson; s_gold = st.gold; On = true;
            var p = PartyStore.Current; string id = (string)o["id"] ?? "lux"; int lv = (int?)o["lv"] ?? 40;
            var m = p.Members.FirstOrDefault(x => x.Id == id) ?? (p.Benched.TryGetValue(id, out var b) ? b : null);
            if (m == null || m.Lv < lv) { p.Members.RemoveAll(x => x.Id == id); p.Benched.Remove(id); m = p.AddMember(id, lv); }
            foreach (var q in p.Members.ToList()) if (q != m) { p.Members.Remove(q); p.Benched[q.Id] = q; }
            p.Benched.Remove(id); if (!p.Members.Contains(m)) p.Members.Add(m);
            p.Items.Clear();
            if (o["items"] is JObject it) foreach (var q in it.Properties()) p.Items[q.Name] = (int)q.Value;
            PartyStore.Commit(); PartyStore.HealAll();
        }

        public static void End()
        {
            if (!On) return;
            On = false; var st = GameFlow.State;
            st.partyJson = s_party; st.extraJson = s_extra; st.gold = s_gold; s_party = s_extra = null;
            PartyStore.Reload();
        }
    }
}
