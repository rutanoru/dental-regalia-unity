using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// UI の窓(メニュー・店・宿・選択肢・語り・会話)が開いているかの共通口。
/// World は <see cref="AnyOpen"/> が true の間 プレイヤーを止める。
/// メニュー類はコルーチンで動き、<see cref="Begin"/> / <see cref="End"/> で開閉を知らせる。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class UIModal
{
    static readonly List<GameObject> s_roots = new List<GameObject>();
    static readonly List<object> s_owners = new List<object>();
    static readonly List<Coroutine> s_routines = new List<Coroutine>();

    /// <summary>問いの 窓(戦闘・学院・試問の扉)。TK の #ov と 同じく、出ている間は パッド・目的・戻るの 上を 覆う。</summary>
    public static bool QuizOpen => s_quiz != null || Time.frameCount <= s_quizEnd;   // 次の問いへ 替わる 間に パッドが 一瞬 出ないよう、閉じた 次のコマまで
    static Component s_quiz; static int s_quizEnd = -1;
    public static void BeginQuiz(Component c) => s_quiz = c;
    public static void EndQuiz(Component c) { if (s_quiz == c) { s_quiz = null; s_quizEnd = Time.frameCount + 1; } }

    /// <summary>メニュー類(会話・語り以外)が開いているか。</summary>
    public static bool MenuOpen => s_owners.Count > 0;
    /// <summary>何かの UI の窓が開いているか(会話窓・選択肢・語りを含む)。World はこの間 動かさない。</summary>
    public static bool AnyOpen => s_owners.Count > 0 || QuizOpen || DialogueService.IsOpen || ChoiceService.IsOpen || StoryScreen.IsOpen;

    public static void Begin(object owner) { if (owner != null && !s_owners.Contains(owner)) s_owners.Add(owner); }
    public static void End(object owner) { s_owners.Remove(owner); }

    /// <summary>コルーチンを走らせ、シーンが替わったら止める。</summary>
    public static Coroutine Run(System.Collections.IEnumerator routine)
    {
        var c = CoreRunner.Run(routine);
        s_routines.Add(c);
        return c;
    }

    /// <summary>窓の GameObject を登録(CloseAll でまとめて消す)。</summary>
    public static T Track<T>(T c) where T : Component { if (c != null) s_roots.Add(c.gameObject); return c; }
    public static void Untrack(GameObject go) { s_roots.Remove(go); }

    /// <summary>シーン切り替え時: 走っている窓を全部閉じる(コールバックは呼ばない)。</summary>
    public static void CloseAll()
    {
        foreach (var c in s_routines) if (c != null && CoreRunner.Instance != null) CoreRunner.Instance.StopCoroutine(c);
        s_routines.Clear();
        foreach (var go in s_roots) if (go != null) Object.Destroy(go);
        s_roots.Clear();
        s_owners.Clear();
        GameMenu.ResetState(); ShopService.ResetState(); InnService.ResetState(); ChurchService.ResetState(); AcademyService.ResetState();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { s_roots.Clear(); s_owners.Clear(); s_routines.Clear(); s_quiz = null; s_quizEnd = -1; }
}
