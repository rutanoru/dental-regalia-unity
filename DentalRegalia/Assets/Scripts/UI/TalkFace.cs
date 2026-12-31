using System.Collections.Generic;
using DentalRegalia.World;
using UnityEngine;

/// <summary>町の人の 顔:名前が 役目だけの 人は、話しかけた 相手の 歩き絵から 顔を 決める(TK nakama.js big_fix face)。</summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class TalkFace
{
    static readonly HashSet<string> Generic = new HashSet<string> { "学生", "兵士", "学院生", "寮生", "騎士", "近衛騎士", "古参兵", "負傷兵" };
    static readonly string[] Roles = { "非番の", "新入りの", "見張りの", "年寄りの" };
    // TK MV_CHAR の うち SF_Actor1〜3 の もの
    static readonly Dictionary<string, string> KindFace = new Dictionary<string, string> {
        { "student1", "SF_Actor1_0" }, { "student2", "SF_Actor1_1" }, { "student3", "SF_Actor1_6" }, { "student4", "SF_Actor1_4" },
        { "t1", "SF_Actor2_0" }, { "t2", "SF_Actor2_1" }, { "t3", "SF_Actor2_2" }, { "t4", "SF_Actor2_4" }, { "t5", "SF_Actor2_0" },
        { "t6", "SF_Actor2_7" }, { "t7", "SF_Actor3_0" }, { "t8", "SF_Actor3_1" }, { "t9", "SF_Actor3_2" }, { "t10", "SF_Actor3_6" } };
    static bool s_talk; static string s_kind, s_first;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        End();
        WorldManager.EventActivated += e =>
        {
            End(); if (e == null || !e.npc) return;
            s_kind = e.raw?.Obj("spr")?.Str("kind"); s_talk = !string.IsNullOrEmpty(s_kind);
        };
        WorldManager.Stepped += (_, __) => End();   // 話が 終わって 歩き出したら 忘れる
    }
    static void End() { s_talk = false; s_kind = s_first = null; }

    /// <summary>face=名前で 決まる 顔。TK と 同じ 順で 差し替える。</summary>
    public static string For(string name, string face)
    {
        if (string.IsNullOrEmpty(name) || name == GameFlow.HeroName || name == "リン" || name == "ガンツ" || name == "ソルト" || name == "ノクス") return face;
        var wm = WorldManager.Instance; if (s_talk && wm != null && wm.BusyCount == 0) End();   // その人の 話が 終わって いる(TK は 話の 間だけ 覚える)
        bool generic = Generic.Contains(name);
        if (!s_talk) return generic ? null : face;
        s_first ??= name;
        KindFace.TryGetValue(s_kind, out var k);
        if (generic) return k;
        foreach (var r in Roles) if (name.StartsWith(r)) return k;
        return face ?? (name == s_first ? k : null);
    }
}
