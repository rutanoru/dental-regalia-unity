using System;
using System.Reflection;
using UnityEngine;

namespace DentalRegalia.World
{
    /// <summary>
    /// 会話の起動口。UI 担当の静的 API <c>DialogueService.Show(string[] lines, Action onDone)</c> を
    /// 名前で探して呼ぶ(UI 側のアセンブリ/名前空間に依存しないため)。見つからない間は Debug.Log で代用する。
    /// 会話中は WorldGate をブロックする。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class WorldDialogue
    {
        static MethodInfo s_show;
        static bool s_searched;

        public static bool IsOpen { get; private set; }

        /// <summary>UI 側の DialogueService が見つかったか(未実装なら false)。</summary>
        public static bool HasService
        {
            get { Find(); return s_show != null; }
        }

        public static void Show(string[] lines, Action onDone)
        {
            if (lines == null || lines.Length == 0) { onDone?.Invoke(); return; }
            Find();
            IsOpen = true;
            WorldGate.PushBlock();
            bool finished = false;
            Action done = () =>
            {
                if (finished) return;
                finished = true;
                IsOpen = false;
                WorldGate.PopBlock();
                onDone?.Invoke();
            };
            if (s_show != null)
            {
                try
                {
                    s_show.Invoke(null, new object[] { lines, done });
                    return;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[World] DialogueService.Show failed, fallback to log: " + (ex.InnerException ?? ex).Message);
                }
            }
            Debug.Log("[World] 会話: " + string.Join(" / ", lines));
            done();
        }

        static void Find()
        {
            if (s_searched) return;
            s_searched = true;
            // UI 担当の DialogueService は同じ Assembly-CSharp(グローバル名前空間)にある想定
            var t = typeof(WorldDialogue).Assembly.GetType("DialogueService") ?? Type.GetType("DialogueService");
            if (t == null) return;
            s_show = t.GetMethod("Show", BindingFlags.Public | BindingFlags.Static, null,
                new[] { typeof(string[]), typeof(Action) }, null);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_show = null; s_searched = false; IsOpen = false; }
    }
}
