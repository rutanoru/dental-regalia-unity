using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DentalRegalia.Battle;
using TMPro;
using UnityEngine;

/// <summary>
/// TK menu.js optionScene(+ kinri.js の「難易度」と説明文)。左右で値を替え、決定で次の値へ。
/// Unity 版に無い項目は出さない: 仲間の歩行・戦闘の表示(絵が1種類)、画面の広さ・縦持ちの操作面(いつも画面いっぱい・大きいボタン)。
/// </summary>
public static class OptionScreen
{
    sealed class Def { public string name; public Func<string> show; public Action<int> step; public Func<IEnumerator> open; public Func<string> help; }

    static readonly int[] Vol = { 0, 20, 40, 60, 80, 100 }, Spd = { 1, 2, 4 }, Tim = { 0, 60, 30, 20 };
    static readonly float[] Enc = { 0.5f, 1f, 1.5f };
    static readonly string[] QMode = { "std", "turn", "half", "boss", "off" }, QModeN = { "雑魚は 最初だけ", "毎ターン", "2ターンに1回", "ボス戦のみ", "なし" };
    static readonly string[] QPool = { "all", "kako", "orig" }, QPoolN = { "全問題", "国試過去問のみ", "オリジナルのみ" };
    static T Cycle<T>(T v, T[] vals, int d) { int j = Array.IndexOf(vals, v); if (j < 0) j = 0; return vals[(j + d + vals.Length) % vals.Length]; }
    static string NameOf(string v, string[] vals, string[] names) { int j = Array.IndexOf(vals, v); return names[j < 0 ? 0 : j]; }

    static List<Def> Defs(bool inGame)
    {
        var o = GameOptions.Data; var L = new List<Def>();
        void Add(string n, Func<string> show, Action<int> step, string help = "") => L.Add(new Def { name = n, show = show, step = step, help = () => help });
        if (inGame) L.Add(new Def { name = "難易度", show = () => DifficultyPicker.Name(GameFlow.State.difficulty), open = PickDiff,
            step = d => DifficultyPicker.Set(DifficultyPicker.Next(GameFlow.State.difficulty, d)),
            help = () => "いまは《" + DifficultyPicker.Name(GameFlow.State.difficulty) + "》。決定で 説明を見ながら選べます" });
        L.Add(new Def { name = "画面パッドの設定", show = () => "▶", open = PadScene, help = () => "ボタンの大きさ・濃さ・位置などを 細かく変えます" });
        Add("BGM 音量", () => o.bgm + "%", d => o.bgm = Cycle(o.bgm, Vol, d));
        Add("環境音 音量", () => o.bgs + "%", d => o.bgs = Cycle(o.bgs, Vol, d));
        Add("効果音 音量", () => o.se + "%", d => o.se = Cycle(o.se, Vol, d));
        Add("常時ダッシュ", () => o.dash ? "ON" : "OFF", d => o.dash = !o.dash, "移動を最初から走りにします(Shiftで歩く)");
        Add("文章の速さ", () => new[] { "おそい", "ふつう", "はやい", "瞬間" }[Mathf.Clamp(o.msgSpd, 0, 3)], d => o.msgSpd = (o.msgSpd + d + 4) % 4, "決定・Shift・画面を 押しつづけると、会話も 戦闘も 早送りします");
        Add("戦闘の速さ", () => o.bspd >= 4 ? "最速" : o.bspd == 2 ? "はやい" : "ふつう", d => o.bspd = Cycle(o.bspd, Spd, d), "戦闘の 文章と 動きの 速さ。");
        Add("画面の光とゆれ", () => o.fx == "calm" ? "ひかえめ" : "ふつう", d => o.fx = o.fx == "calm" ? "full" : "calm", "「ひかえめ」:強い光を 弱め、画面を ゆらしません");
        Add("目的の案内", () => o.guide ? "表示する" : "表示しない", d => o.guide = !o.guide, "次の 目的地を、町に 入ったときと 画面の 端の 矢印で 知らせます");
        Add("エンカウント", () => o.enc < 0.75f ? "少なめ" : o.enc > 1.25f ? "多め" : "ふつう",
            d => { int j = Array.FindIndex(Enc, x => Mathf.Approximately(x, o.enc)); if (j < 0) j = 1; o.enc = Enc[(j + d + Enc.Length) % Enc.Length]; });
        if (!inGame || GameFlow.State.difficulty != "patient")   // 患者様:出題の 設定は 出さない
        {
            Add("戦闘中の出題", () => NameOf(QuizBank.Mode, QMode, QModeN), d => QuizBank.Mode = Cycle(QuizBank.Mode, QMode, d), "問いを 出す 頻度。おすすめは「雑魚は 最初だけ」");
            Add("出題範囲", () => NameOf(QuizBank.Pool, QPool, QPoolN), d => QuizBank.Pool = Cycle(QuizBank.Pool, QPool, d), "戦闘で出す問題の範囲");
            Add("制限時間", () => QuizBank.Timer > 0 ? QuizBank.Timer + "秒" : "なし", d => QuizBank.Timer = Cycle(QuizBank.Timer, Tim, d), "戦闘の出題に制限時間をつける");
            L.Add(new Def { name = "出題科目", show = () => QuizBank.Subjects.Count > 0 ? QuizBank.Subjects.Count + "科目" : "全科目", open = SubjPicker, help = () => "戦闘で出す科目をしぼります" });
        }
        return L;
    }

    /// <summary>inGame=true なら 難易度 も出す(TK: ゲーム中のみ)。</summary>
    public static IEnumerator Run(bool inGame)
    {
        int ci = 0;
        while (true)   // 難易度を 替えると 出題の 項目が 出入りするので、そのつど 作り直す
        {
            var defs = Defs(inGame);
            float hh = UILayout.Portrait ? 92 : 72;
            var st = UIKit.MenuStage("Option");
            var help = UIKit.HelpWin(st, 0, 0, UIKit.SW, hh); help.textWrappingMode = TextWrappingModes.Normal; help.enableAutoSizing = true; help.fontSizeMin = 14; help.fontSizeMax = 21;
            var w = UIKit.Win(st, 0, hh, UIKit.SW, UIKit.SH - hh, "Options");
            var menu = MenuList.Create(UIKit.Body(w, 12, 10, 12, 10), 1, 42f, 24f);
            Func<List<MenuEntry>> items = () => defs.Select(x => new MenuEntry(x.name, true, x.show())).ToList();
            var c = new Box<int>(-1); bool again = false;
            while (!again)
            {
                c.v = -1; ci = Mathf.Min(ci, defs.Count - 1);
                yield return UIKit.Select(menu, items(), c, new UIKit.SelectOpts
                {
                    index = ci,
                    onSel = i => help.text = defs[i].help(),
                    lr = (d, i) =>
                    {
                        if (defs[i].step == null) return;
                        defs[i].step(d); GameOptions.Save(); UIKit.Se("cursor");
                        int cur = menu.Cursor; menu.SetItems(items()); menu.SetCursor(cur); help.text = defs[i].help();
                    }
                });
                if (c.v < 0) break;
                ci = c.v;
                if (defs[ci].open != null) again = true;
                else { defs[ci].step(1); GameOptions.Save(); }
            }
            UIKit.Destroy(st);
            if (!again) yield break;
            yield return defs[ci].open();
        }
    }

    static IEnumerator PickDiff()
    {
        var k = new Box<string>(null);
        yield return DifficultyPicker.Pick(false, k);
        if (k.v != null) DifficultyPicker.Set(k.v);
    }

    static int Near(float v, float[] vals) { int b = 0; for (int i = 1; i < vals.Length; i++) if (Mathf.Abs(vals[i] - v) < Mathf.Abs(vals[b] - v)) b = i; return b; }
    static float Turn(float v, float[] vals, int d) => vals[(Near(v, vals) + d + vals.Length) % vals.Length];

    /// <summary>TK kinri.js KIN.padScene。見本を見ながら、左右か決定で値を替える。</summary>
    static IEnumerator PadScene()
    {
        float[] all = { 0.6f, 0.7f, 0.8f, 0.9f, 1f, 1.1f, 1.2f, 1.3f, 1.4f, 1.5f, 1.6f }, part = { 0.7f, 0.8f, 0.9f, 1f, 1.1f, 1.2f, 1.3f, 1.4f, 1.5f }, gap = { 1f, 1.25f, 1.5f, 1.75f, 2f },
            op = { 0.3f, 0.4f, 0.5f, 0.6f, 0.7f, 0.8f, 0.9f, 1f }, xs = { 0, 8, 16, 24, 32, 48, 64 }, ys = { 0, 10, 20, 30, 40, 60, 80, 100, 130, 160 };
        string[] md = { "auto", "always", "off" }, mdN = { "自動(タッチ端末)", "常に表示", "表示しない" }, lay = { "diag", "row", "col" }, layN = { "ななめ(Aが上)", "横一列", "たて一列(Aが上)" }, gapN = { "標準", "少し広い", "広い", "かなり広い", "いちばん広い" };
        var o = GameOptions.Data; var L = new List<Def>(); string Pct(float v) => Mathf.RoundToInt(v * 100) + "%";
        void Add(string n, Func<string> show, Action<int> step, string help) => L.Add(new Def { name = n, show = show, step = step, help = () => help });
        Add("表示", () => NameOf(o.padMode, md, mdN), d => o.padMode = Cycle(o.padMode, md, d), "自動:スマホで 表示。横持ちは 画面に 重ねて 出します");
        Add("方向キーの形", () => o.padType == "cross" ? "十字キー" : "円形パッド", d => o.padType = o.padType == "cross" ? "stick" : "cross", "円形パッド:指を置いたまま すべらせて 歩けます");
        Add("全体の大きさ", () => Pct(o.padScale), d => o.padScale = Turn(o.padScale, all, d), "パッド全体の大きさ(画面に入らない分は 自動で縮めます)");
        Add("方向キーの大きさ", () => Pct(o.padD), d => o.padD = Turn(o.padD, part, d), "方向キーだけの大きさ(全体の大きさに 掛け合わせます)");
        Add("A・Bボタンの大きさ", () => Pct(o.padAB), d => o.padAB = Turn(o.padAB, part, d), "A・Bボタンだけの大きさ(全体の大きさに 掛け合わせます)");
        Add("ボタンの間隔", () => gapN[Near(o.padGap, gap)], d => o.padGap = Turn(o.padGap, gap, d), "押しまちがいが多いときは 広げてください");
        Add("A・Bの並び", () => NameOf(o.padABLay, lay, layN), d => o.padABLay = Cycle(o.padABLay, lay, d), "A・Bボタンの 並べ方");
        Add("不透明度", () => Pct(o.padOp), d => o.padOp = Turn(o.padOp, op, d), "うすくすると 後ろの画面が 見えます");
        Add("左右の余白", () => o.padX + "px", d => o.padX = (int)Turn(o.padX, xs, d), "画面の端から ボタンまでの 距離");
        Add("高さ(持ち上げ)", () => o.padY + "px", d => o.padY = (int)Turn(o.padY, ys, d), "ボタンを 下の端から 持ち上げます");
        Add("左右の入れかえ", () => o.padSwap ? "方向キーを右に" : "方向キーを左に", d => o.padSwap = !o.padSwap, "方向キーと A・B の 左右を入れかえます");
        L.Add(new Def { name = "初期設定にもどす", show = () => "", help = () => "すべての項目を はじめの値に もどします" });
        L.Add(new Def { name = "もどる", show = () => "", help = () => "設定を終えて もどります" });

        VirtualPad.Preview = true; int ci = 0;
        float hh = UILayout.Portrait ? 92 : 72, H = UILayout.Portrait ? Mathf.Clamp(UIKit.SH + UILayout.BackBar - hh - 262f, 240f, 580f) : UIKit.SH - hh;   // 縦は 下に 見本の 場所を 残す
        var st = UIKit.MenuStage("PadOption");
        try
        {
            var help = UIKit.HelpWin(st, 0, 0, UIKit.SW, hh); help.textWrappingMode = TextWrappingModes.Normal; help.enableAutoSizing = true; help.fontSizeMin = 14; help.fontSizeMax = 21;
            var w = UIKit.Win(st, 0, hh, UIKit.SW, H, "Options");
            var menu = MenuList.Create(UIKit.Body(w, 12, 10, 12, 10), 1, 42f, 24f);
            Func<List<MenuEntry>> items = () => L.Select(x => new MenuEntry(x.name, true, x.show())).ToList();
            void Step(int i, int d) { L[i].step(d); GameOptions.Save(); UIKit.Se("cursor"); int cur = menu.Cursor; menu.SetItems(items()); menu.SetCursor(cur); help.text = L[i].help(); }
            var c = new Box<int>(-1);
            while (true)
            {
                c.v = -1;
                yield return UIKit.Select(menu, items(), c, new UIKit.SelectOpts { index = ci, onSel = i => help.text = L[i].help(), lr = (d, i) => { if (L[i].step != null) Step(i, d); } });
                if (c.v < 0 || c.v == L.Count - 1) break;
                ci = c.v;
                if (ci == L.Count - 2)
                {
                    var n = new GameOptionsData(); o.padMode = n.padMode; o.padType = n.padType; o.padScale = n.padScale; o.padD = n.padD; o.padAB = n.padAB; o.padGap = n.padGap; o.padOp = n.padOp;
                    o.padX = n.padX; o.padY = n.padY; o.padSwap = n.padSwap; o.padABLay = n.padABLay; GameOptions.Save();
                }
                else { L[ci].step(1); GameOptions.Save(); }
            }
        }
        finally { VirtualPad.Preview = false; UIKit.Destroy(st); }
    }

    /// <summary>TK subjPicker: 出題する科目(複数可)。</summary>
    static IEnumerator SubjPicker()
    {
        var o = GameOptions.Data; var subs = AcademyService.Subjects(); int ci = 0;
        var st = UIKit.MenuStage("Subjects");
        var w = UIKit.Win(st, 0, 0, UIKit.SW, UIKit.SH, "Subjects");
        var b = UIKit.Body(w, 12, 10, 12, 10);
        var t = UIKit.Text(b, "出題する科目を選んでください(複数可)", 21, 4, 0, UIKit.SW - 32, 34); t.color = UIStyle.TitleColor;
        var area = UIStyle.NewRect("Area", b); UIStyle.Stretch(area, 0, 0, 0, 42);
        var menu = MenuList.Create(area, UILayout.Portrait ? 1 : 2, 40f, 21f);
        while (true)
        {
            var set = QuizBank.Subjects;
            var items = new List<MenuEntry> { new MenuEntry((set.Count == 0 ? "<color=#8fe39a>✔</color> " : "　 ") + "<b>すべての科目(しぼらない)</b>") };
            items.AddRange(subs.Select(s => new MenuEntry((set.Contains(s.Key) ? "<color=#8fe39a>✔</color> " : "　 ") + UIKit.Esc(s.Key), true, s.Value + "問")));
            var c = new Box<int>(-1);
            yield return UIKit.Select(menu, items, c, new UIKit.SelectOpts { index = ci });
            if (c.v < 0) break;
            ci = c.v;
            var next = new List<string>(set);
            if (ci == 0) next.Clear(); else { var s = subs[ci - 1].Key; if (!next.Remove(s)) next.Add(s); }
            o.subj = string.Join("\t", next); GameOptions.Save();
        }
        UIKit.Destroy(st);
    }
}
