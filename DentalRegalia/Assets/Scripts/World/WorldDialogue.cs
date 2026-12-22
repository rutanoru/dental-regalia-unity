using System;
using UnityEngine;

namespace DentalRegalia.World
{
    /// <summary>
    /// 会話の起動口(UI の DialogueService.Show)。会話中は WorldGate をブロックする。
    /// {H} の置き換えや改ページ(\f)は DialogueService 側が行う。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class WorldDialogue
    {
        public static bool IsOpen { get; private set; }

        public static void Show(string[] lines, Action onDone)
        {
            if (lines == null || lines.Length == 0) { onDone?.Invoke(); return; }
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
            try { DialogueService.Show(lines, done); }
            catch (Exception ex) { Debug.LogException(ex); done(); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { IsOpen = false; }
    }
}
