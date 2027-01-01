using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>
/// UI が読む TK の書き出しデータ(Resources/TK/)。
///  - faces/<key>.png・faces/index.json(名前→顔)・faces/stand_<id>.png(立ち絵)
///  - data/story.json(STORY: STEPS/SYNOPSIS/CROWN_NAMES/PARTY_TALK)
///  - data/shops.json(無ければ data/items.json の shops と data/regions.json)
///  - maps/index.json(マップの名前)
/// 無い物は null / 空で返す(作り話で埋めない)。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class UIData
{
    // ---------------- TK の固定の言葉(state.js / battle.js) ----------------
    public static readonly string[] Slots = { "w", "s", "h", "a" };
    public static readonly Dictionary<string, string> SlotName = new Dictionary<string, string> { { "w", "武器" }, { "s", "盾" }, { "h", "頭" }, { "a", "体" } };
    public static readonly Dictionary<string, string> PName = new Dictionary<string, string> {
        { "hp", "最大HP" }, { "mp", "最大MP" }, { "atk", "攻撃力" }, { "def", "防御力" }, { "int", "魔力" }, { "imm", "魔法防御" }, { "spd", "敏捷性" } };
    public static readonly Dictionary<string, string> StName = new Dictionary<string, string> { { "poison", "毒" }, { "sleep", "眠り" }, { "paralyze", "麻痺" }, { "silence", "沈黙" } };
    /// <summary>core.js 178 NAME_FACE(仲間の名前→顔)。faces/index.json があればそちらが優先。</summary>
    static readonly Dictionary<string, string> NameFaceBase = new Dictionary<string, string> { { "リン", "rin" }, { "ガンツ", "ganz" }, { "ソルト", "salt" }, { "ノクス", "nox" } };

    // ---------------- 顔 ----------------
    static readonly Dictionary<string, Sprite> s_faces = new Dictionary<string, Sprite>();
    static Dictionary<string, string> s_faceIndex;

    /// <summary>faces/<key>.png を Sprite で。無ければ null。</summary>
    public static Sprite FaceSprite(string key) { key = KidKey(key); return LoadSprite("TK/faces/" + key, key); }
    /// <summary>立ち絵(TK IMG['stand_'+id])。</summary>
    public static Sprite StandSprite(string id) { id = KidKey(id); return LoadSprite("TK/faces/stand_" + id, "stand_" + id); }

    /// <summary>会話中に右側へ出す立ち絵(TK npc2.js・nakama.js の BUST_BY_NAME)。無ければ null。</summary>
    public static string BustKeyForName(string name)
    {
        var s = GameFlow.State;
        switch (name)
        {
            case "魔女マーシャ": case "マーシャ": return "mashaB";
            case "シスター・ナタリア": case "ナタリア": return "nataria";
            case "森の案内人エルフィア": case "エルフィア": return "elfia";
            case "かぼちゃのジャック": case "ジャック": return "pumpkin";
            case "王妃セレネ": case "セレネ": return name == GameFlow.HeroName ? null : s != null && s.HasFlag("broken") ? "sel" : "selw";
            case "ドリュアス": case "樹海の番人ドリュアス": return s != null && s.HasFlag("boss1") ? "dr" : "drd";
            case "神父": return "priest";
            case "リリア": return "lilia";
            case "女の子": { var w = DentalRegalia.World.WorldManager.Instance; return w != null && w.Current != null && w.Current.id == "U4" ? "lilia" : null; }
        }
        return null;
    }

    /// <summary>幼いころ(旗 kid)の 間は 主人公と ガンツの 顔・立ち絵を 子どもの 絵に(TK kinri_story.js:28 kidSync)。</summary>
    public static bool KidOn { get { try { return GameFlow.State != null && GameFlow.State.HasFlag("kid"); } catch { return false; } } }
    static string KidKey(string key) => (key == "hero" || key == "ganz") && KidOn ? "kid_" + key : key;

    /// <summary>Resources/TK の絵(.bytes)を TkTexture で読んで Sprite に(キャッシュする)。無ければ null。</summary>
    public static Sprite TkSprite(string path) => LoadSprite(path, path);

    static Sprite LoadSprite(string path, string cacheKey)
    {
        if (string.IsNullOrEmpty(cacheKey)) return null;
        if (s_faces.TryGetValue(path, out var sp)) return sp;
        var tex = TkTexture.Load(path);
        sp = tex == null ? null : Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        s_faces[path] = sp;
        return sp;
    }

    /// <summary>話者名から顔のキー(core.js parseSpeaker: NAME_FACE / FACE_BY_NAME、主人公名なら hero)。無ければ null。</summary>
    public static string FaceKeyForName(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (name == GameFlow.HeroName) return "hero";
        if (s_faceIndex == null)
        {
            s_faceIndex = new Dictionary<string, string>(NameFaceBase);
            var ta = Resources.Load<TextAsset>("TK/faces/index");
            if (ta != null)
            {
                try
                {
                    var o = JObject.Parse(ta.text);
                    var src = o["faces"] as JObject ?? o;   // {"名前":"キー"} か {"faces":{...}}
                    foreach (var p in src.Properties()) if (p.Value.Type == JTokenType.String) s_faceIndex[p.Name] = (string)p.Value;
                }
                catch (Exception e) { Debug.LogWarning("[UI] faces/index.json を読めない: " + e.Message); }
            }
        }
        if (s_faceIndex.TryGetValue(name, out var k)) return k;
        // 幼いころの 序章で 名を 知る 前の ガンツ(TK では 顔なし。統括の 指示で 子どもの ガンツの 顔を 出す)
        if (name == "茶色い髪の少年" && KidOn) return "ganz";
        return DentalRegalia.Story.StoryMenus.MonIdByName(name);   // つけた 名前(TK nk_data.js:84 idByName)
    }

    // ---------------- 物語 ----------------
    static JObject s_story; static bool s_storyTried;
    public static JObject Story
    {
        get
        {
            if (!s_storyTried)
            {
                s_storyTried = true;
                var ta = Resources.Load<TextAsset>("TK/data/story");
                if (ta != null) { try { var o = JObject.Parse(ta.text); s_story = (o["STORY"] as JObject) ?? o; } catch (Exception e) { Debug.LogWarning("[UI] story.json を読めない: " + e.Message); } }
            }
            return s_story;
        }
    }

    static JToken StoryKey(string k) => Story == null ? null : (Story[k] ?? Story[k.ToLowerInvariant()]);

    /// <summary>STORY.STEPS[step].ch(章の名前)。</summary>
    public static string StepChapter(int step) => (string)(StepObj(step)?["ch"]) ?? "";
    /// <summary>いま出す目的の文。王城の地下などで物語が文だけを差しかえる時はそちら。</summary>
    public static string GoalNow(int step) { var o = DentalRegalia.Story.StoryDirector.GoalOverride; return string.IsNullOrEmpty(o) ? StepGoal(step) : Fmt(o); }
    /// <summary>STORY.STEPS[step].goal(目的)。{H} は置き換え済み。</summary>
    public static string StepGoal(int step) => Fmt(Sword((string)(StepObj(step)?["goal"]) ?? ""));
    // story.json は 剣が 生まれ変わった 後の 呼び名で 書き出されている。TK と 同じく、その前は もとの 名で 呼ぶ
    internal static string Sword(string t) => t == null || DentalRegalia.Story.StoryState.Flag("gzm") ? t : t.Replace("聖剣グランザイム", "聖剣レガリア");
    /// <summary>STORY.STEPS[step].t(目的の場所。{town:n} / {dun:n} / {tower:1})。</summary>
    public static JToken StepTarget(int step) { var t = StepObj(step)?["t"]; return t is JObject ? t : null; }
    static JToken StepObj(int step)
    {
        if (!(StoryKey("STEPS") is JArray a) || a.Count == 0) return null;
        return step >= 0 && step < a.Count ? a[step] : a[0];
    }
    /// <summary>STORY.SYNOPSIS[step]。</summary>
    public static string Synopsis(int step)
    {
        if (!(StoryKey("SYNOPSIS") is JArray a) || step < 0 || step >= a.Count) return "";
        return Fmt(Sword((string)a[step] ?? ""));
    }
    public static string[] CrownNames
    {
        get
        {
            if (StoryKey("CROWN_NAMES") is JArray a) { var r = new string[a.Count]; for (int i = 0; i < a.Count; i++) r[i] = (string)a[i]; return r; }
            return new string[0];
        }
    }
    /// <summary>STORY.PARTY_TALK[id](段階→台詞、def)。</summary>
    public static JObject PartyTalk(string id) => (StoryKey("PARTY_TALK") as JObject)?[id] as JObject;

    /// <summary>TK fmt: {H} を主人公名に。</summary>
    public static string Fmt(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("{H}", GameFlow.HeroName);

    // ---------------- マップの名前 ----------------
    static Dictionary<string, string> s_mapNames;
    public static string MapName(string id)
    {
        if (string.IsNullOrEmpty(id)) return "";
        if (s_mapNames == null)
        {
            s_mapNames = new Dictionary<string, string>();
            var ta = Resources.Load<TextAsset>("TK/maps/index");
            if (ta != null)
            {
                try
                {
                    var o = JToken.Parse(ta.text);
                    var arr = (o as JObject)?["maps"] as JArray ?? o as JArray;
                    if (arr != null) foreach (var m in arr) { var mid = (string)m["id"]; if (mid != null) s_mapNames[mid] = (string)m["name"] ?? ""; }
                }
                catch (Exception e) { Debug.LogWarning("[UI] maps/index.json を読めない: " + e.Message); }
            }
        }
        return s_mapNames.TryGetValue(id, out var n) ? n : "";
    }
    /// <summary>今いる場所の名前(World が入れた名前、無ければマップ一覧から)。</summary>
    public static string CurrentPlace()
    {
        var st = GameFlow.State;
        if (!string.IsNullOrEmpty(st.placeName)) return st.placeName;
        return MapName(st.mapId);
    }

    // ---------------- 地方(GD.REGIONS) ----------------
    static JArray s_regions; static bool s_regTried;
    public static JArray Regions
    {
        get
        {
            if (!s_regTried)
            {
                s_regTried = true;
                var ta = Resources.Load<TextAsset>("TK/data/regions");
                if (ta != null) { try { var o = JToken.Parse(ta.text); s_regions = (o as JObject)?["regions"] as JArray ?? o as JArray; } catch { } }
                if (s_regions == null)
                {
                    var g = Gd; if (g != null) s_regions = (g["REGIONS"] ?? g["regions"]) as JArray;
                }
            }
            return s_regions;
        }
    }
    /// <summary>GD.REGIONS[r].town(町の名前)。</summary>
    public static string TownName(int r) => (string)(Regions != null && r >= 0 && r < Regions.Count ? Regions[r]["town"] : null) ?? "";

    // ---------------- gd.json(あれば) ----------------
    static JObject s_gd; static bool s_gdTried;
    public static JObject Gd
    {
        get
        {
            if (!s_gdTried)
            {
                s_gdTried = true;
                var ta = Resources.Load<TextAsset>("TK/data/gd");
                if (ta != null) { try { var o = JObject.Parse(ta.text); s_gd = (o["GD"] as JObject) ?? o; } catch (Exception e) { Debug.LogWarning("[UI] gd.json を読めない: " + e.Message); } }
            }
            return s_gd;
        }
    }

    // ---------------- 店 ----------------
    public sealed class ShopDef { public string kind = "item"; public int region = -1; public List<string> ids = new List<string>(); public Dictionary<string, long> price = new Dictionary<string, long>(); }

    static JObject s_shops; static bool s_shopsTried;
    /// <summary>shopId("item:<r>" / "weapon:<r>" / "armor:<r>"、または shops.json のキー)の品ぞろえ。無ければ null。</summary>
    public static ShopDef Shop(string shopId)
    {
        if (string.IsNullOrEmpty(shopId)) return null;
        string kind = "item"; int r = -1;
        int c = shopId.IndexOf(':');
        if (c > 0) { kind = shopId.Substring(0, c); int.TryParse(shopId.Substring(c + 1), out r); }
        else int.TryParse(shopId, out r);

        // 1) shops.json(Export: TK の関数で求めた最終の品ぞろえ)
        if (!s_shopsTried)
        {
            s_shopsTried = true;
            var ta = Resources.Load<TextAsset>("TK/data/shops");
            if (ta != null) { try { var t = JToken.Parse(ta.text); s_shops = t as JObject ?? new JObject { ["list"] = t }; } catch (Exception e) { Debug.LogWarning("[UI] shops.json を読めない: " + e.Message); } }
        }
        if (s_shops != null)
        {
            var entry = s_shops[shopId] ?? (s_shops["shops"] as JObject)?[shopId];
            if (entry is JObject eo) return FromEntry(eo, kind, r);
            // 地方番号で並んだ配列(GD.SHOPS と同じ形)なら、下の 2) と同じ絞り込み
            var arr = (s_shops["SHOPS"] ?? s_shops["shops"] ?? s_shops["list"]) as JArray;
            if (arr != null && r >= 0) { var sh = RegionShop(arr, r); if (sh != null) return FromRegionShop(sh, kind, r); }
        }
        // 2) items.json の shops と regions.json(menu.js shopService と同じ: GD.SHOPS[GD.REGIONS[r].shop])
        if (r < 0) return null;
        JArray shops = null;
        var gd = Gd; if (gd != null) shops = gd["SHOPS"] as JArray;
        if (shops == null)
        {
            var it = Resources.Load<TextAsset>("TK/data/items");
            if (it != null) { try { shops = JObject.Parse(it.text)["shops"] as JArray; } catch { } }
        }
        if (shops == null) return null;
        var s = RegionShop(shops, r);
        return s == null ? null : FromRegionShop(s, kind, r);
    }

    static JObject RegionShop(JArray shops, int r)
    {
        int si = r;
        if (Regions != null && r < Regions.Count && Regions[r]["shop"] != null && Regions[r]["shop"].Type == JTokenType.Integer) si = (int)Regions[r]["shop"];
        return si >= 0 && si < shops.Count ? shops[si] as JObject : null;
    }

    static ShopDef FromRegionShop(JObject sh, string kind, int r)
    {
        var d = new ShopDef { kind = kind, region = r };
        var data = DentalRegalia.Battle.PartyStore.Data;
        if (kind == "item") AddIds(d, sh["items"]);
        else
        {
            var tmp = new ShopDef(); AddIds(tmp, sh["equips"]);
            foreach (var id in tmp.ids)
            {
                if (!data.Equips.TryGetValue(id, out var e)) continue;
                bool weapon = e.Slot == "w";
                if ((kind == "weapon") == weapon) { d.ids.Add(id); if (tmp.price.TryGetValue(id, out var p)) d.price[id] = p; }
            }
        }
        return d;
    }

    static ShopDef FromEntry(JObject o, string kind, int r)
    {
        var d = new ShopDef { kind = (string)o["kind"] ?? kind, region = o["region"] != null ? (int)o["region"] : r };
        AddIds(d, o["items"]); AddIds(d, o["equips"]); AddIds(d, o["goods"]);
        return d;
    }

    static void AddIds(ShopDef d, JToken t)
    {
        if (!(t is JArray a)) return;
        foreach (var x in a)
        {
            if (x.Type == JTokenType.String) d.ids.Add((string)x);
            else if (x is JObject xo && xo["id"] != null)
            {
                var id = (string)xo["id"]; d.ids.Add(id);
                if (xo["price"] != null && xo["price"].Type != JTokenType.Null) d.price[id] = (long)xo["price"];
            }
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        s_faces.Clear(); s_faceIndex = null; s_story = null; s_storyTried = false; s_mapNames = null;
        s_regions = null; s_regTried = false; s_gd = null; s_gdTried = false; s_shops = null; s_shopsTried = false;
    }
}
