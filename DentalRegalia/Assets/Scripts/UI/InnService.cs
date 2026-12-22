using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DentalRegalia.Battle;
using UnityEngine;

/// <summary>
/// TK menu.js innService(宿屋)。泊まる → お金を払い、暗転して全回復 →「おはようございます」→ 冒険の記録(セーブ)を勧める。
/// price=0 は TK の「王女さまから お代は いただけません!」(S.flags.fall の王都)。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class InnService
{
    public static bool IsOpen { get; private set; }
    /// <summary>朝の前に差しこむ夜の会話(TK sidestory の nightTalk)。Story が登録。無ければ何もしない。</summary>
    public static Func<IEnumerator> NightTalk;
    /// <summary>TK innPrice(r)(地方ごとの宿代)。World が地方番号から値段を出すのに使える。</summary>
    public static int PriceForRegion(int r) { int[] t = { 6, 12, 20, 32, 45, 60, 80, 100 }; return r >= 0 && r < t.Length ? t[r] : 50; }

    public static void Open(int price, Action onClose)
    {
        if (IsOpen) return;
        IsOpen = true;
        UIModal.Begin(typeof(InnService));
        UIModal.Run(Routine(price, onClose));
    }

    internal static IEnumerator Say(string text)
    {
        bool done = false;
        DialogueService.Show(new[] { text }, () => done = true);
        while (!done) yield return null;
    }

    static IEnumerator Routine(int p, Action onClose)
    {
        var c = new Box<int>(1);
        yield return ChoiceService.AskRoutine(p > 0 ? "旅の宿へ ようこそ。\n一晩 " + p + "G ですが、お泊まりに なりますか?" : "王女さまから お代は いただけません!\nどうぞ ゆっくり お休みください。",
            new[] { "泊まる", "やめる" }, 1, true, null, c);
        var party = PartyStore.Current;
        if (c.v != 0) yield return Say("またの お越しを お待ちしております。");
        else if (party.Gold < p) { UIKit.Se("buzzer"); yield return Say("おや、お金が 足りないようですね……。"); }
        else
        {
            party.Gold -= p; PartyStore.Commit();
            yield return Wait(0.9f);
            yield return ScreenFader.FadeTo(1f, 0.5f);
            PartyStore.HealAll(); UIKit.Se("heal");
            yield return Wait(2.6f);
            yield return ScreenFader.FadeTo(0f, 0.5f);
            if (NightTalk != null) { IEnumerator n = null; try { n = NightTalk(); } catch (Exception e) { Debug.LogException(e); } if (n != null) yield return n; }
            yield return Say("おはようございます。\nよく お休みに なれましたか?");
            var y = new Box<int>(1);
            yield return ChoiceService.AskRoutine("冒険の記録を つけますか?", new[] { "はい", "いいえ" }, 1, true, null, y);
            if (y.v == 0) yield return SaveScreen.Run(false, null);
        }
        IsOpen = false;
        UIModal.End(typeof(InnService));
        onClose?.Invoke();
    }

    internal static IEnumerator Wait(float s) { for (float t = 0; t < s; t += Time.unscaledDeltaTime) yield return null; }
    internal static void ResetState() { IsOpen = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { IsOpen = false; NightTalk = null; }
}

/// <summary>
/// TK menu.js churchService(教会: 生き返らせる・毒の治療・冒険の記録)。聖職者の呼び名と口ぶりは町ごと(TK CH_TALK)。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class ChurchService
{
    public static bool IsOpen { get; private set; }

    sealed class Talk
    {
        public string n, hi, ok, poor, nopo, cure, bye;
        public Func<string, int, string> fee; public Func<string, string> rev;
    }

    // TK menu.js 362-371 CH_TALK(文はそのまま)
    static readonly Dictionary<int, Talk> T = new Dictionary<int, Talk>
    {
        { 0, new Talk { n = "神父", hi = "迷える子よ。今日は どのような ご用ですか?", ok = "みな 元気なようですね。", fee = (a, p) => a + "を 生き返らせるには " + p + "G の寄付が 必要です。", poor = "寄付が 足りないようです……。", rev = a => a + "よ、目覚めなさい!", nopo = "毒に 侵された者は いないようです。", cure = "毒を 清めました。", bye = "あなたに 光の 加護が ありますように。" } },
        { 1, new Talk { n = "祭司", hi = "精霊樹の 葉陰へ ようこそ。\n今日は どのような ご用かな?", ok = "みな 森の 気に 満ちておる。", fee = (a, p) => a + "を 呼び戻すには、" + p + "G の 供物が 要る。", poor = "供物が 足りぬようじゃ……。", rev = a => "精霊樹よ、" + a + "に 息吹を!", nopo = "毒に 侵された者は おらぬようじゃ。", cure = "毒は 森の 土に 還した。", bye = "森の 加護が ありますように。" } },
        { 2, new Talk { n = "神官", hi = "太陽の 御前へ ようこそ。\n何を 望まれる?", ok = "みな 陽の 力に 満ちている。", fee = (a, p) => a + "を 呼び戻すには、" + p + "G の 喜捨が 要る。", poor = "喜捨が 足りぬようだ……。", rev = a => "太陽よ、" + a + "の 魂を 照らしたまえ!", nopo = "毒に 侵された者は おらぬようだ。", cure = "毒は 陽の 熱で 焼き清めた。", bye = "太陽が 道を 照らしますように。" } },
        { 3, new Talk { n = "司祭", hi = "炉の 火に 守られし 聖堂へ ようこそ。\nどのような ご用ですかな?", ok = "みな、よく 鍛えた 鉄のように 丈夫ですな。", fee = (a, p) => a + "を 呼び戻すには、" + p + "G の 寄進が 要ります。", poor = "寄進が 足りないようですな……。", rev = a => "炉の 火よ、" + a + "の 胸に ふたたび 灯れ!", nopo = "毒に 侵された者は おらんようですな。", cure = "毒は 炉の 火で 祓いました。", bye = "炉の 火が あなたを 守りますように。" } },
        { 4, new Talk { n = "神父", hi = "霧の 中を よく 来られました。\n今日は どのような ご用ですか?", ok = "みな 元気なようですね。", fee = (a, p) => a + "を 生き返らせるには " + p + "G の寄付が 必要です。", poor = "寄付が 足りないようです……。", rev = a => a + "よ、目覚めなさい!", nopo = "毒に 侵された者は いないようです。", cure = "毒を 清めました。\n……この 町では、いちばん 多い 仕事です。", bye = "霧の 向こうにも、光は ありますよ。" } },
        { 5, new Talk { n = "修道院長", hi = "雪の 修道院へ ようこそ。\n凍えた 体で 無理は なさらないで。ご用は?", ok = "みなさん、お元気そうで なによりです。", fee = (a, p) => a + "さんを 呼び戻すには、" + p + "G の 寄付を いただきます。", poor = "寄付が 足りないようですね……。", rev = a => a + "さん、目を 覚まして。\n……まだ 雪解けを 見ていないでしょう?", nopo = "毒に 侵された方は いないようですね。", cure = "毒を 清めました。温かい お茶も どうぞ。", bye = "雪の 道に、お気を つけて。" } },
        { 6, new Talk { n = "軍医", hi = "けが人か? それとも 死にかけか?\n……どっちでも 診てやる。", ok = "全員 ぴんぴん してるじゃないか。\n次の 患者が 待ってるんだ。", fee = (a, p) => a + "を 呼び戻すには、" + p + "G かかる。\n薬代だ。まけられん。", poor = "金が 足りん。\n……ここは 砦だ。ただで 配れる 薬は ない。", rev = a => a + "! 起きろ! ……よし、脈が 戻った。", nopo = "毒に やられた 奴は いないな。", cure = "解毒剤を 打った。しばらく 安静に しろ。\n……と 言っても、聞かんのだろうな。", bye = "死ぬなよ。\n……ここに 運ばれてくるのは、もう たくさんだ。" } },
        { 7, new Talk { n = "神主", hi = "ようこそ お参りで。\n何か お困りごとですか?", ok = "みなさん、息災で なによりです。", fee = (a, p) => a + "さまを 呼び戻すには、" + p + "G の 初穂料を 頂戴します。", poor = "初穂料が 足りぬようで……。", rev = a => "祓え給い、清め給え……。\n" + a + "さま、お戻りなされ!", nopo = "毒に 侵された 方は、おられぬようです。", cure = "毒を 祓い清めました。", bye = "星の 導きが ありますように。" } },
    };

    /// <summary>region: 町の地方番号(TK churchService(r))。</summary>
    public static void Open(int region, Action onClose)
    {
        if (IsOpen) return;
        IsOpen = true;
        UIModal.Begin(typeof(ChurchService));
        UIModal.Run(Routine(region, onClose));
    }

    static IEnumerator Routine(int r, Action onClose)
    {
        var t = T.TryGetValue(r, out var x) ? x : T[0];
        Func<string, string> Q = s => t.n + "「" + s + "」";
        var p = PartyStore.Current;
        while (true)
        {
            var c = new Box<int>(3);
            yield return ChoiceService.AskRoutine(Q(t.hi), new[] { "生き返らせる", "毒の治療", "冒険の記録", "やめる" }, 3, true, null, c);
            if (c.v == 0)
            {
                var dead = p.Members.Where(m => m.Hp <= 0).ToList();
                if (dead.Count == 0) { yield return InnService.Say(Q(t.ok)); continue; }
                foreach (var m in dead)
                {
                    int price = m.Lv * 10;
                    var y = new Box<int>(1);
                    yield return ChoiceService.AskRoutine(Q(t.fee(p.Name(m), price)), new[] { "はい", "いいえ" }, 1, true, null, y);
                    if (y.v != 0) continue;
                    if (p.Gold < price) { yield return InnService.Say(Q(t.poor)); break; }
                    p.Gold -= price; m.Hp = p.Mhp(m); m.St.Clear(); PartyStore.Commit(); UIKit.Se("heal");
                    yield return InnService.Say(Q(t.rev(p.Name(m))) + "\f" + p.Name(m) + "は 生き返った!");
                }
            }
            else if (c.v == 1)
            {
                var ps = p.Members.Where(m => m.St.Has("poison")).ToList();
                if (ps.Count == 0) { yield return InnService.Say(Q(t.nopo)); continue; }
                foreach (var m in ps) m.St.Remove("poison");
                PartyStore.Commit(); UIKit.Se("heal");
                yield return InnService.Say(Q(t.cure));
            }
            else if (c.v == 2) yield return SaveScreen.Run(false, null);
            else { yield return InnService.Say(Q(t.bye)); break; }
        }
        IsOpen = false;
        UIModal.End(typeof(ChurchService));
        onClose?.Invoke();
    }

    internal static void ResetState() { IsOpen = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { IsOpen = false; }
}
