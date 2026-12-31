// ボスに 挑む 前の 案内(国試浪人の めやす)。出すのは ボスの 出来事を 持つ 側(StoryDirector)。計算は Core/BossPower.cs
namespace DentalRegalia.Battle
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class BossHint
    {
        /// <summary>Story の ボスの 出来事へ つなぐ(選択肢「それでも 挑む / 引き返す」は StoryDirector.StartBoss が 出す)</summary>
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Wire() => DentalRegalia.Story.StoryDirector.BossHint = Ask;

        /// <summary>地方 r(0〜9。ゼロは 9)の ボスに 挑む 前に 見せる 文。要らなければ null</summary>
        public static string Ask(int r)
        {
            try { return BossPower.Hint(PartyStore.Data, PartyStore.Current, r, PartyStore.Difficulty, GameFlow.State.HasFlag("kid"), QuizBank.Answered, QuizBank.Correct)?.Text; }
            catch (System.Exception e) { UnityEngine.Debug.LogWarning("[Battle] BossHint: " + e); return null; }   // 案内の 失敗で ボスに 挑めなく しない(TK も try)
        }
    }
}
