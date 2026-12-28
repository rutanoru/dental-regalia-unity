using System.Collections.Generic;
using System.Text.RegularExpressions;

/// <summary>1つの土地で鳴らす物。bgm/bgs は ツクール版(TK)の名前。cut は高い音を切る高さ(Hz)。</summary>
public struct MusicTrack
{
    public string bgm, bgs;
    public float rate, cut;
    public bool HasTone => rate != 1f || cut < 20000f;
}

/// <summary>
/// 曲の割り当て。TK の js/nakama.js「土地の 曲」(FIELD / TOWN / DUN / DARK・tuneMap・dawnBgm・darkBgm・fallTone)と
/// 場面・戦闘の曲の決まりを写した表。名前はすべて TK の名前で書き、鳴らすファイルへは <see cref="File"/> だけで直す。
/// </summary>
public static class MusicMap
{
    /// <summary>
    /// 差しかえ表:出どころと配布の可否を確かめていない曲 → この作品のために書いた代役。
    /// 許可が出た曲は、StreamingAssets/audio に TK と同じ名前の mp3 を置き、ここの行を消せば TK と同じ曲が鳴る
    /// (音量・くり返しの位置は DrAudio.jslib の表に TK の値が入っている)。値が "" の物は鳴らさない。
    /// </summary>
    public static readonly Dictionary<string, string> Substitute = new Dictionary<string, string>
    {
        // 曲
        { "Theme1", "title" }, { "Theme2", "or_memory" },
        { "Town1", "or_town" }, { "Town2", "or_town" }, { "Town3", "or_town3" }, { "town", "or_town2" }, { "Castle1", "or_castle" },
        { "Field1", "or_field" }, { "Field2", "or_field2" }, { "field", "or_field" },
        { "Dungeon1", "or_dungeon" }, { "Dungeon2", "or_dungeon2" }, { "Dungeon3", "or_dungeon3" }, { "dungeon", "or_dungeon3" },
        { "battle", "or_battle" }, { "boss", "or_boss" }, { "03_Battle_Against_the_Demon", "or_lastboss" },
        { "03_Fountain_of_Solace", "or_solace" }, { "03_Otherworldly_Corridor", "or_abyss" }, { "03_Party_at_the_Royal_Palace", "or_castle" },
        // 短い曲
        { "Victory1", "or_victory" }, { "Fanfare1", "or_fanfare" }, { "Inn", "inn" }, { "Gameover1", "gameover" }, { "Mystery", "" },
        // 環境音
        { "Wind", "wind" }, { "River", "river" }, { "Night", "night" }, { "Darkness", "darkness" }, { "Drips", "drips" }, { "Quake", "quake" },
        { "Fire", "~fire" },
    };

    /// <summary>TK の名前(.mp3 つきでも可)→ 鳴らすファイルの名前。</summary>
    public static string File(string tk)
    {
        tk = Key(tk);
        return Substitute.TryGetValue(tk, out var f) ? f : tk;
    }

    /// <summary>TK auKey。旧 Unity 版の名前(town・battle など)は TK の名前とぶつかるので使わない。</summary>
    public static string Key(string n)
    {
        if (string.IsNullOrEmpty(n)) return "";
        return n.EndsWith(".mp3") ? n.Substring(0, n.Length - 4) : n;
    }

    static MusicTrack T(string b, string s = null, float rate = 1f, float cut = 20000f) => new MusicTrack { bgm = b, bgs = s, rate = rate, cut = cut };

    static readonly MusicTrack[] Field =
    {
        T("Field1", "~birds"), T("Field1", "River", 0.98f), T("or_field2", "Wind"), T("or_field", "~fire"), T("Field2", "Night", 0.98f, 5200),
        T("field", "Wind"), T("field", "Wind", 0.98f, 7000), T("Field2", "Darkness", 0.97f, 3200), T("Field2", "Darkness", 0.97f, 3200),
    };
    static readonly MusicTrack[] Town =
    {
        T("Town1", "~birds"), T("town", "River"), T("Town2", "Wind"), T("or_town2", "~fire"), T("Town3", "Night"),
        T("Castle1", "Wind"), T("or_castle", "Wind", 1f, 5200), T("or_town3", "Night", 1f, 5200),
    };
    static readonly Dictionary<int, MusicTrack> Dun = new Dictionary<int, MusicTrack>
    {
        { 1, T("or_dungeon", "Wind") }, { 2, T("dungeon", "Drips") }, { 3, T("or_dungeon2", "~fire") }, { 9, T("or_dungeon3") }, { 5, T("dungeon", "Wind", 0.98f) },
    };

    /// <summary>
    /// 土地の曲。rawBgm/rawBgs は地図のファイル(.drmp)の値。旧い書き出しでも、割り当て後の書き出しでも同じ答えになる。
    /// fall=黒い太陽が昇った(旗 fall)、clear=夜が明けた(旗 clear)。
    /// </summary>
    public static MusicTrack ForMap(string id, int region, string rawBgm, string rawBgs, bool fall, bool clear)
    {
        id = id ?? "";
        var t = T(Key(rawBgm), rawBgs ?? "");
        bool ura = Regex.IsMatch(id, @"^U\d"), kin = id.StartsWith("K"), dark = fall && !clear;
        if (ura)
        {
            if (id == "U1" || id == "U2") t.bgm = "or_abyss"; else if (id == "U4") t.bgm = "or_solace";
        }
        else if (kin) t.bgm = "or_memory";
        else if (Regex.IsMatch(id, @"^F\d$")) { if (region >= 0 && region < Field.Length) Set(ref t, Field[region]); }
        else if (Regex.IsMatch(id, @"^T\d$")) { if (region >= 0 && region < Town.Length) Set(ref t, Town[region]); }
        else if (Regex.IsMatch(id, @"^D\d_\d+$")) { if (Dun.TryGetValue(region, out var d)) Set(ref t, d); }
        else if (Regex.IsMatch(id, @"^I\d_") && region >= 0 && region < Town.Length)
        {
            var town = Town[region];
            if (t.bgm.Contains("Party_at") || t.bgm == "Castle1" && region != 5) t.bgm = "Castle1";
            else if (Regex.IsMatch(t.bgm, @"^(Town\d|or_town\d?|or_memory|town)$") || t.bgm == town.bgm) { t.bgm = town.bgm; t.rate = town.rate; t.cut = town.cut; }
        }
        if (!ura && !kin)
        {
            bool t0 = id.StartsWith("T0") || id.StartsWith("I0");
            // 夜明けのあとの王都:幼い日の曲(or_memory)と同じ旋律の朝の曲
            if (t0 && (t.bgm == "Town1" || t.bgm == "or_town")) t.bgm = clear ? "or_town" : "Town1";
            // 黒い太陽の下だけ替わる曲
            bool swapped = false;
            if (dark && (t.bgm == "Town1" || t.bgm == "Field1") && (t0 || id == "F0" || id == "F1"))
            {
                swapped = true;
                if (t0) { t.bgm = "or_memory"; t.rate = 0.97f; t.cut = 2600; }
                else { t.bgm = id == "F0" ? "or_dungeon3" : "or_dungeon"; t.rate = 0.97f; t.cut = 4200; }
            }
            // ほかの町と野:いつもの曲を少し遅く、くぐもらせる(もとから暗い土地はそのまま)
            if (dark && !swapped && Regex.IsMatch(id, @"^[TFI]\d") && !Regex.IsMatch(t.bgm, "Fountain|Otherworldly") && t.cut > 5200)
            { t.rate = t.rate < 0.97f ? t.rate : 0.97f; t.cut = 3600; }
        }
        // 黒い太陽の下では、鳥は鳴かない
        if (dark && t.bgs == "~birds") t.bgs = "Wind";
        return t;
    }

    static void Set(ref MusicTrack t, MusicTrack v) { t.bgm = v.bgm; if (v.bgs != null) t.bgs = v.bgs; t.rate = v.rate; t.cut = v.cut; }

    /// <summary>場面の曲:裏の世界と、あの夜の王妃の回想では「安らぎの泉」を専用の曲に替える。</summary>
    public static string Scene(string bgm, string mapId, bool recollection)
    {
        if (Key(bgm) != "03_Fountain_of_Solace") return Key(bgm);
        if (mapId != null && Regex.IsMatch(mapId, @"^U\d")) return "or_solace";
        return recollection ? "or_memory" : "03_Fountain_of_Solace";
    }

    /// <summary>戦闘の曲。bgm は battle() に渡された名前(無ければ boss / battle)。names は敵の名前。</summary>
    public static string Battle(string bgm, bool boss, string names, string mapId, int region)
    {
        bgm = Key(bgm); names = names ?? "";
        bool ura = mapId != null && Regex.IsMatch(mapId, @"^U\d"), tower = region == 9 && mapId != null && mapId.StartsWith("D");
        bool given = bgm != "" && bgm != "battle" && bgm != "boss";
        if (boss && Regex.IsMatch(names, "ヴァイス|ガイウス")) return "or_boss";
        if (names.Contains("カリエス")) return "or_lastboss";
        if (!given && !boss && (ura || tower)) return "or_battle";
        if (boss && !given && names.StartsWith("闇")) return "or_boss";
        return given ? bgm : boss ? "boss" : "battle";
    }
}
