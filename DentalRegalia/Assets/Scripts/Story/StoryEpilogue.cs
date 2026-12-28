// 「それぞれの その後」:話の 場所の 景色を 見せる(TK story2 98b の EPAT / epiTo)。
//  文に 合う 場所(story_events.json の epi.pat)へ、記録した 操作列(epi.views)で 移り、終わったら もとの 地図へ 戻す。
using System.Collections;
using System.Linq;
using DentalRegalia.Battle;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.Story
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class StoryEpilogue
    {
        static string s_at, s_map; static int s_x, s_y, s_dir;
        static System.Collections.Generic.List<string> s_flags; static int s_town;
        /// <summary>いま 見せて いる 場所(試験・確認用)。</summary>
        public static string At => s_at;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_at = null; }

        public static string KeyOf(string page)
        {
            foreach (var p in StoryData.Root["epi"]?["pat"] as JArray ?? new JArray())
                if (((JArray)p[0]).Any(k => page.IndexOf((string)k, System.StringComparison.Ordinal) >= 0)) return (string)p[1];
            return null;
        }
        public static void Begin()
        {
            s_at = null; var S = GameFlow.State; s_map = S.mapId; s_x = S.x; s_y = S.y; s_dir = S.dir; s_flags = S.flags?.ToList(); s_town = PartyStore.Current.LastTown;
            if (!StoryRunner.RunSync && Application.isPlaying) World.SceneArt.Epilogue = true;
        }
        /// <summary>この 一枚の 前に、場所を 移る。</summary>
        public static IEnumerator Before(string page)
        {
            var k = KeyOf(page); if (k == null || k == s_at) yield break;
            if (!(StoryData.Root["epi"]?["views"]?[k] is JArray v)) yield break;
            s_at = k;
            yield return StoryRunner.Play(v);
        }
        public static IEnumerator End()
        {
            if (s_at != null)
            {
                yield return StoryRunner.Play(JArray.Parse("[{\"op\":\"fade\",\"a\":1,\"ms\":420},{\"op\":\"unart\"},{\"op\":\"view\",\"pan\":null},{\"op\":\"camTint\",\"c\":\"#000\",\"to\":0,\"ms\":0}]"));
                if (!string.IsNullOrEmpty(s_map)) yield return StoryRunner.Stage.Transfer(s_map, s_x, s_y, new[] { "down", "left", "right", "up" }[Mathf.Clamp(s_dir, 0, 3)]);
                GameFlow.State.flags.RemoveAll(f => f.StartsWith("town:") && s_flags != null && !s_flags.Contains(f)); PartyStore.Current.LastTown = s_town; PartyStore.Commit();   // 景色を 見せただけ:訪れた 記録・最後の 町は 変えない
                yield return StoryRunner.Play(JArray.Parse("[{\"op\":\"fade\",\"a\":0,\"ms\":500}]"));
                s_at = null;
            }
            if (!StoryRunner.RunSync && Application.isPlaying) World.SceneArt.Epilogue = false;
        }
    }
}
