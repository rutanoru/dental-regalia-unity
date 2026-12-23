using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>交流(KZ)・きずな(NKD)の 一覧の 1行。文は fmt 前の生の文(UI が UIData.Fmt をかける)。</summary>
public sealed class BondRow
{
    public string id, name, sub;      // sub: 右の見出しの小さい字(KZ: 肩書き、魔物: 種族・LvN)
    public int lv, max;               // ♥ の数
    public bool star;                 // 一覧の ★
    public List<string> lines;        // 右の欄の行(1行目は強調)
    public string foot;               // 右下の小さい説明
}

/// <summary>クエストの 1行(TK QX.rows)。</summary>
public sealed class QuestRow
{
    public string cat, title, giver, where, prog, reward;
    public List<string> lines;
    public bool done, ready, offer;
}

/// <summary>旅の記録の 1行(TK sidestory journalHTML の rows)。</summary>
public sealed class JournalRow
{
    public string title, tag;
    public bool done;
    public List<string> lines;
}

/// <summary>
/// メニューの 交流・きずな・なまえ・クエスト・旅の記録 の 受け渡し口。Story が 関数を 入れる。
/// 口が null の 間(や 例外を 投げたとき)は、その 項目を 出さない。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class MenuBridge
{
    // 交流(人)
    public static Func<bool> KzMenuOn;
    public static Func<List<BondRow>> KzRows;
    public static Func<string, IEnumerator> KzTalk;
    // きずな(魔物)
    public static Func<bool> BondMenuOn;
    public static Func<List<BondRow>> BondRows;
    public static Func<string, IEnumerator> BondTalk;
    // なまえ
    public static Func<string, bool> IsMon;
    public static Func<string, string> MonRace;
    public static Func<string, string> MonBaseName;
    public static Func<string, string> GetMonName;
    public static Action<string, string> SetMonName;
    public static Func<string, string, string> MonNameErr;
    public static int MonNameMax = 6;
    // クエスト
    public static Func<bool> QuestMenuOn;
    public static Func<List<QuestRow>> QuestRows;
    // 旅の記録・手記
    public static Func<List<JournalRow>> JournalRows;
    public static Func<List<KeyValuePair<string, string>>> Keepsakes;
    public static Func<int> JournalPageCount;
    public static Func<int, string> JournalPageTitle;
    public static Func<int, IEnumerator> ReadJournalPage;

    /// <summary>口を 安全に 呼ぶ(null・例外なら def)。</summary>
    public static T Call<T>(Func<T> f, T def = default)
    {
        if (f == null) return def;
        try { return f(); } catch (Exception e) { Debug.LogException(e); return def; }
    }

    public static bool On(Func<bool> menuOn, params Delegate[] need)
    {
        foreach (var d in need) if (d == null) return false;
        return Call(menuOn, false);
    }

    /// <summary>名前(つけた 名前が あれば それ)。</summary>
    public static string DisplayName(string id, string fallback)
    {
        if (GetMonName == null || IsMon == null) return fallback;
        try { if (IsMon(id)) { var n = GetMonName(id); if (!string.IsNullOrEmpty(n)) return n; } } catch (Exception e) { Debug.LogException(e); }
        return fallback;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        // Story が AfterAssembliesLoaded 以降に 入れ直す
        KzMenuOn = null; KzRows = null; KzTalk = null; BondMenuOn = null; BondRows = null; BondTalk = null;
        IsMon = null; MonRace = null; MonBaseName = null; GetMonName = null; SetMonName = null; MonNameErr = null; MonNameMax = 6;
        QuestMenuOn = null; QuestRows = null;
        JournalRows = null; Keepsakes = null; JournalPageCount = null; JournalPageTitle = null; ReadJournalPage = null;
    }
}
