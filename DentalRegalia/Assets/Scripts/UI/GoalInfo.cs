using System;
using System.Collections.Generic;
using System.Linq;
using DentalRegalia.Battle;
using DentalRegalia.Story;
using DentalRegalia.World;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>目的の文と場所(TK ui2 の goalTxt・goalAt・knownR・offers)。地図の絵と座標は TK から書き出した UI/Resources/drmap。</summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class GoalInfo
{
    public struct Spot { public int r; public string key; }

    static JArray s_maps;
    static JArray Maps { get { if (s_maps == null) { var ta = Resources.Load<TextAsset>("drmap/spots"); s_maps = ta != null ? (JArray)JObject.Parse(ta.text)["maps"] : new JArray(); } return s_maps; } }
    public static Texture2D Picture(int r) => TkTexture.Load("drmap/F" + r);
    public static Vector2 Size(int r) => new Vector2((float)Maps[r]["w"], (float)Maps[r]["h"]);
    /// <summary>その地方の town / dun / castle / tower / entry / exit の座標(マス)。無ければ null。</summary>
    public static Vector2? At(int r, string key) { var a = r >= 0 && r < Maps.Count ? Maps[r][key] as JArray : null; return a == null ? (Vector2?)null : new Vector2((float)a[0], (float)a[1]); }
    public static string RegionName(int r) => (string)UIData.Regions?[r]?["name"] ?? "";
    public static string DungeonName(int r) => (string)UIData.Regions?[r]?["dungeon"] ?? "";

    static JToken StepT(int i) => UIData.StepTarget(i);
    public static string Text() => GameFlow.State == null ? "" : UIData.StepGoal(GameFlow.State.step).Replace("\n", " ");

    public static Spot? Target()
    {
        if (GameFlow.State == null) return null;
        var t = StepT(GameFlow.State.step); if (t == null) return null;
        if (t["tower"] != null) return new Spot { r = 0, key = "tower" };
        if (t["town"] != null) return new Spot { r = (int)t["town"], key = "town" };
        if (t["dun"] != null) { int d = (int)t["dun"]; return d == 8 ? new Spot { r = 7, key = "castle" } : new Spot { r = d, key = "dun" }; }
        return null;
    }

    /// <summary>案内を出してよい時か(TK guideOn: 序章のあと・幼いころではない)。</summary>
    public static bool Ready => GameFlow.State != null && GameFlow.State.HasFlag("prologue") && !GameFlow.State.HasFlag("kid");

    public static int HereRegion()
    {
        var wm = WorldManager.Instance; if (wm == null || wm.Current == null) return 0;
        int r = wm.Current.region; return r == 8 ? 7 : r >= 0 && r < 8 ? r : 0;
    }

    public static bool Known(int r)
    {
        var s = GameFlow.State; if (s == null) return false;
        if (r <= HereRegion() || s.HasFlag("town:" + r)) return true;
        int mx = 0;
        for (int i = 0; i < s.step; i++)
        {
            var t = StepT(i); if (t == null) continue;
            if (t["town"] != null) mx = Mathf.Max(mx, (int)t["town"]);
            if (t["dun"] != null) mx = Mathf.Max(mx, Mathf.Min(7, (int)t["dun"]));
        }
        return r <= mx;
    }

    /// <summary>その町の、受けられる依頼と報告できる依頼の数。</summary>
    public static void Quests(int r, out int offer, out int ready)
    {
        offer = ready = 0;
        try
        {
            foreach (var q in StoryQuest.Quests)
            {
                if (q["r"] == null || q["r"].Type != JTokenType.Integer || (int)q["r"] != r) continue;
                var s = StoryQuest.Status(q); if (s == "offer") offer++; else if (s == "ready") ready++;
            }
        }
        catch (Exception e) { Debug.LogException(e); }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { s_maps = null; }
}
