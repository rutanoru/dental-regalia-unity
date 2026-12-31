using System;
using System.Collections;
using System.Linq;
using TMPro;
using UnityEngine;

/// <summary>
/// TK kinri.js の 難易度(KIN.DIFFS / KIN.pickDiff / KIN.setDiff)。名前・ひとこと・説明は kinri.js の文そのまま。
/// 値は GameFlow.State.difficulty(patient / easy / normal / ronin)。戦闘の倍率は Battle の BattleData.Diffs が使う。
/// </summary>
public static class DifficultyPicker
{
    public static readonly string[] Order = { "patient", "easy", "normal", "ronin" };

    static readonly string[] Names = { "患者様", "イージー", "ノーマル", "国試浪人" };
    static readonly string[] Tags = { "問題なしの RPG", "物語を楽しむ", "おすすめ", "学びで強くなる" };
    static readonly string[][] Descs =
    {
        new[] { "歯科医師国家試験の 問題を いっさい 出さない、ふつうの RPGとして 遊ぶ モード", "敵の 強さは ノーマルと 同じ", "戦闘:問いの 代わりに 毎ターン 味方の 威力が 約1.2倍(ノーマルの 平均と 同じ)", "学院の 修練・学習記録・試問の扉の 問題も 出ない", "修練が ない ぶん、戦闘の 経験値と お金が 少し 多め", "全滅すると 所持金が半分になる" },
        new[] { "敵のHP・攻撃力が ノーマルより 1割ほど低い", "戦闘の経験値 ノーマルの約1.3倍/お金も多め", "叡智の問い:正解 1.5倍/不正解でも 0.9倍", "全滅しても 所持金は減らない", "学院:1問正解ごとに 次のレベルまでの5%" },
        new[] { "戦闘と 学院での学びで 無理なく進める 標準の強さ", "叡智の問い:正解 1.5倍/不正解 0.7倍", "全滅すると 所持金が半分になる", "学院:1問正解ごとに 次のレベルまでの4%" },
        new[] { "敵のHPが ノーマルの約1.2倍・攻撃力 約1.1倍", "戦闘の経験値は ノーマルの半分", "叡智の問い:不正解だと 0.5倍", "逃げにくく、全滅で 所持金が半分", "学院:1問正解ごとに 次のレベルまでの5%。学ぶほど強くなる" },
    };

    static int Index(string key) { int i = Array.IndexOf(Order, key); return i < 0 ? 2 : i; }
    public static string Name(string key) => Names[Index(key)];
    public static string Next(string key, int d) => Order[(Index(key) + d + Order.Length) % Order.Length];

    /// <summary>KIN.setDiff: 替えたら通知。</summary>
    public static void Set(string key)
    {
        if (Array.IndexOf(Order, key) < 0) return;
        var was = GameFlow.State.difficulty;
        GameFlow.State.difficulty = key;
        try { DentalRegalia.Battle.PartyStore.Commit(); } catch (Exception e) { Debug.LogException(e); }
        if (was != key) UIKit.Toast("難易度:《" + Name(key) + "》");
    }

    /// <summary>KIN.pickDiff(first): はじめ(first=true)・オプション共通。r.v にキー、やめたら null。</summary>
    public static IEnumerator Pick(bool first, Box<string> r)
    {
        string cur = string.IsNullOrEmpty(GameFlow.State.difficulty) ? "normal" : GameFlow.State.difficulty;
        var st = UIKit.Stage(UIRoot.Instance.OverlayLayer, "Difficulty"); UIModal.Track(st);
        bool port = UILayout.Portrait; float SW = UIKit.SW, mx = port ? 6 : 60, hh = port ? 118 : 92, rh = Mathf.Max(50f, UILayout.Hit), lh = Order.Length * rh + 26;
        var head = UIKit.Win(st, mx, port ? 8 : 34, SW - mx * 2, hh, "Head");
        UIKit.Text(head.transform, "難易度を えらんでください", 22, 16, 12, SW - mx * 2 - 32, 32, TextAlignmentOptions.TopLeft, UIStyle.TitleColor);
        var sub = UIKit.Text(head.transform, first ? "あとから いつでも オプションで 変えられます。" : "いまの難易度:<b>" + Name(cur) + "</b>(変えても 進み具合は そのまま)",
            19, 16, 46, SW - mx * 2 - 32, hh - 54);
        sub.textWrappingMode = TextWrappingModes.Normal;
        float ly = port ? 8 + hh + 6 : 132, iy = port ? ly + lh + 6 : 132, ix = port ? mx : 392;
        var w = UIKit.Win(st, mx, ly, port ? SW - mx * 2 : 324, lh, "List");
        var info = UIKit.Win(st, ix, iy, SW - ix - mx, UIKit.SH - iy - (port ? 6 : 20), "Info");
        var infoT = UIStyle.MakeText("Text", info.transform, "", 21); UIStyle.Stretch(infoT.rectTransform, 16, 12, 16, 12);
        infoT.textWrappingMode = TextWrappingModes.Normal; infoT.enableAutoSizing = true; infoT.fontSizeMin = 14; infoT.fontSizeMax = 21;
        var menu = MenuList.Create(UIKit.Body(w, 12, 12, 12, 12), 1, rh, 24f);
        var items = Order.Select(k => new MenuEntry((k == cur && !first ? "▶ " : "") + Name(k), true, "<size=17>" + Tags[Index(k)] + "</size>")).ToList();
        var c = new Box<int>(-1);
        yield return UIKit.Select(menu, items, c, new UIKit.SelectOpts
        {
            index = Index(first ? "normal" : cur),
            onSel = i => { infoT.text = "<color=#ffe9a0><size=110%>《" + Names[i] + "》</size></color>\n" + string.Join("\n", Descs[i].Select(s => "<indent=1em><space=-1em>・" + DialogueWindow.KeepAll(s) + "</indent>")); },
        });
        UIKit.Destroy(st);
        r.v = c.v < 0 ? null : Order[c.v];
    }
}
