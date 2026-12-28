using System;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// 物語の言葉に合わせて音を置く(TK js/nakama.js の CUE と、場面の曲の表)。会話窓が1ページ出すたびに呼ぶ。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class MusicCue
{
    const string Sol = "03_Fountain_of_Solace", Eve = "03_Otherworldly_Corridor";
    /// <summary>蝕の日のあと、目覚めの言葉まで静かなままにしている間。</summary>
    public static bool Hush;
    static float s_mystery = -999f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Hush = false; s_mystery = -999f; }

    static bool F(string k) => GameFlow.State != null && GameFlow.State.HasFlag(k);
    static int Step => GameFlow.State != null ? GameFlow.State.step : 0;
    static void Soft(string n, float fin = 1.6f, float fout = -1f) => AudioDirector.CueBgm(n, fin, fout, true);
    static void Ly(string mode, int reps = 1, bool back = true, float wait = -1f) => MusicOut.Lullaby(mode, reps, back, wait);

    struct Cue { public Regex re; public Action<string, string> act; }
    static Cue C(string re, Action<string, string> act) => new Cue { re = new Regex(re, RegexOptions.CultureInvariant), act = act };

    static readonly Cue[] Cues =
    {
        // 子守唄(王家の主題)
        C(@"石の 奥から、かすかな 歌声", (t, n) => Ly("box", 6, false, 0.2f)),
        C(@"歌声が、ふっと 途切れた", (t, n) => MusicOut.LullabyStop(0.06f)),
        C(@"風に まじって、かすかな 歌声", (t, n) => Ly("far")),
        C(@"広場の すみで、老婆が 小さく\s*歌を", (t, n) => Ly("hum", 2)),
        C(@"子守唄", (t, n) => { if (n == "砦の隊長") Ly("box"); }),
        C(@"ずっと 子守唄を 歌ってる", (t, n) => Ly("voice")),
        C(@"知らねえ 鼻歌", (t, n) => Ly("humlow")),
        C(@"大地の 底から、歌が 聞こえてきた", (t, n) => Ly("voice", 4, false, 0.2f)),
        C(@"子守唄を 歌わせて", (t, n) => Ly("voice")),
        C(@"広場の すみから、なつかしい 歌が", (t, n) => Ly("full", 2)),
        C(@"♪ ねむれ", (t, n) => Ly(F("broken") ? "full" : "voice")),
        C(@"♪ 泣いても", (t, n) => MusicOut.LullabyVerse2()),
        // 王妃の手紙・ミラの別れ
        C(@"白百合の封蝋の手紙を ひらいた", (t, n) => Soft("Theme2", 1.5f)),
        C(@"星の光の中に、ミラの姿が 浮かびあがった", (t, n) => Soft("Theme2", 1.5f)),
        C(@"^― DENTAL REGALIA ―", (t, n) => { if (F("clear") || Step >= 17) Soft("or_ending", 1.2f); }),
        C(@"^―― それぞれの その後 ――", (t, n) => { if (AudioDirector.LastCue != "or_ending") Soft("Theme2", 1.5f); }),
        // 白の門:宰相が名乗ってから転移まで
        C(@"ご苦労でしたね。……エリシア王女殿下", (t, n) => { AudioDirector.CueBgs("Darkness"); Soft("Dungeon3", 1.8f); }),
        C(@"^……光が、すべてを 包みこんだ", (t, n) => { if (F("fall") && !F("clear")) { AudioDirector.CueBgm("", -1f, 1.6f, false); Hush = true; } }),
        C(@"やっぱり、ここでしたか。|目が覚めましたか。", (t, n) => { if (!Hush) return; Hush = false; Soft(Sol, 2f); }),
        C(@"音を 立てて、砕けた", (t, n) => Sfx.Play("collapse")),
        // 旅立ちの朝:日が翳ってから宰相が去るまで
        C(@"そのとき、空が 急に 暗くなった", (t, n) => { AudioDirector.CueBgs(""); Soft(Eve, 1.2f); }),
        C(@"学院長ミラ?「?聖冠は、世界の封印を支える|^「?聖冠は、世界の封印を支える", (t, n) => { if (!F("prologue")) Soft(Sol, 2f); }),
        // ペリに父の死を伝える・ゴルド
        C(@"青い石の お守りを、ペリの 手に|遠くの町で 働いてるの\?", (t, n) => Soft(Sol)),
        C(@"女房は、最後に 笑ってたよ|迷ってる うちに、女房は|女房の 墓に、毎日", (t, n) => Soft(Sol)),
        C(@"みんな……来てくれたのね", (t, n) => Soft("or_memory")),
        // 王の告白 → 剣を打つ夜/兜の外れたヴァイス/ひとり歌う王
        C(@"娘に 会いに 来るのに、理由が 要るか", (t, n) => Soft("or_memory", 2f)),
        C(@"王妃さまが 願った 剣。", (t, n) => Soft("Theme1", 1.4f)),
        C(@"^兜が 外れた。", (t, n) => Soft("or_memory", 2.4f)),
        C(@"^白い 王が、揺り籠に 手を かけて", (t, n) => Soft("or_memory", 2.4f)),
        C(@"^王の 胸から、黒い 霧が", (t, n) => AudioDirector.CueBgm("", -1f, -1f, false)),
        // 幕間(遠くの夜の場面):足もとの迷宮の音や昼の鳥を残さない
        C(@"^―― 幕間 ――", (t, n) => AudioDirector.CueBgs(Regex.IsMatch(t, @"^―― 幕間 ――\s*\S*(門|深淵)") ? "Darkness" : "Night")),
        // 冠の内側の言葉
        C(@"^『[\s\S]*』$", (t, n) => {
            if (Time.unscaledTime - s_mystery < 60f || F("selene") || !IsInscription(t)) return;
            s_mystery = Time.unscaledTime; AudioDirector.PlayMe("Mystery"); }),
    };

    // 聖王デンタルの内銘(TK js/shinen.js INS)
    static readonly string[] Ins =
    {
        "白き冠もて 傷を覆えど", "覆いし傷は 癒えず", "蝕は 外より来たらず", "呑みこみし 悲しみの 膿むなり",
        "我 ひとりの子に 皆の痛みを 負わせたり", "これ 我が罪なり", "いつか 冠を砕く者あらば", "痛みを 皆に返し 共に負え",
    };
    static bool IsInscription(string t) { foreach (var x in Ins) if (t.Contains(x)) return true; return false; }

    /// <summary>会話・語りの1ページ。text は本文(名前の札は除く)、name は話し手。</summary>
    public static void OnPage(string text, string name)
    {
        if (string.IsNullOrEmpty(text)) return;
        foreach (var c in Cues)
            if (c.re.IsMatch(text)) { try { c.act(text, name ?? ""); } catch (Exception ex) { Debug.LogException(ex); } }
    }

    /// <summary>近くで使う歌の節を、先に裏で作っておく(TK setMap)。</summary>
    public static string WarmList(string mapId)
    {
        int st = Step;
        if (F("kid") || (mapId ?? "").StartsWith("K")) return "box";
        if (st == 0) return "hum";
        if (st >= 17) return F("clear") ? (st == 18 && mapId == "T0" ? "full0,full1,full2,full3" : "") : "voice,full0,full1,full2,full3";
        return st == 16 ? "voice" : st == 15 ? "humlow,voice" : st == 12 ? "box" : "";
    }
}
