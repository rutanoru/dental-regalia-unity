using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

/// <summary>
/// TK menu.js optionScene(+ kinri.js の「難易度」)。左右で値を替え、決定で次の値へ。
/// Unity 版に無い項目(仲間の歩行の形式・戦闘の表示・叡智の問い・出題範囲・制限時間・出題科目・画面パッドの細かな設定)は出さない。
/// </summary>
public static class OptionScreen
{
    sealed class Def { public string name; public Func<string> show; public Action<int> step; public string help; }

    static readonly int[] Vol = { 0, 20, 40, 60, 80, 100 };
    static readonly float[] Enc = { 0.5f, 1f, 1.5f };
    static int Cycle(int v, int[] vals, int d) { int j = Array.IndexOf(vals, v); if (j < 0) j = 0; return vals[(j + d + vals.Length) % vals.Length]; }

    /// <summary>inGame=true なら 難易度 も出す(TK: ゲーム中のみ)。</summary>
    public static IEnumerator Run(bool inGame)
    {
        var o = GameOptions.Data;
        var defs = new List<Def>
        {
            new Def { name = "BGM 音量", show = () => o.bgm + "%", step = d => o.bgm = Cycle(o.bgm, Vol, d) },
            new Def { name = "環境音 音量", show = () => o.bgs + "%", step = d => o.bgs = Cycle(o.bgs, Vol, d) },
            new Def { name = "効果音 音量", show = () => o.se + "%", step = d => o.se = Cycle(o.se, Vol, d) },
            new Def { name = "常時ダッシュ", show = () => o.dash ? "ON" : "OFF", step = d => o.dash = !o.dash, help = "移動を最初から走りにします(Shiftで歩く)" },
            new Def { name = "文章の速さ", show = () => new[] { "おそい", "ふつう", "はやい", "瞬間" }[Mathf.Clamp(o.msgSpd, 0, 3)], step = d => o.msgSpd = (o.msgSpd + d + 4) % 4 },
            new Def { name = "エンカウント", show = () => o.enc < 0.75f ? "少なめ" : o.enc > 1.25f ? "多め" : "ふつう",
                step = d => { int j = Array.FindIndex(Enc, x => Mathf.Approximately(x, o.enc)); if (j < 0) j = 1; o.enc = Enc[(j + d + Enc.Length) % Enc.Length]; } },
        };
        if (inGame) defs.Add(new Def { name = "難易度", show = () => DifficultyPicker.Name(GameFlow.State.difficulty), step = null,
            help = "いまは《" + DifficultyPicker.Name(GameFlow.State.difficulty) + "》。決定で 説明を見ながら選べます" });

        var st = UIKit.MenuStage("Option");
        var help = UIKit.HelpWin(st, 0, 0, UIKit.SW, 72);
        var w = UIKit.Win(st, 0, 72, UIKit.SW, UIKit.SH - 72, "Options");
        var menu = MenuList.Create(UIKit.Body(w, 12, 10, 12, 10), 1, 42f, 24f);
        Func<List<MenuEntry>> items = () => defs.Select(x => new MenuEntry(x.name, true, x.show())).ToList();
        int ci = 0;
        while (true)
        {
            var c = new Box<int>(-1);
            yield return UIKit.Select(menu, items(), c, new UIKit.SelectOpts
            {
                index = ci,
                onSel = i => { help.text = defs[i].name == "難易度" ? "いまは《" + DifficultyPicker.Name(GameFlow.State.difficulty) + "》。決定で 説明を見ながら選べます" : (defs[i].help ?? ""); },
                lr = (d, i) =>
                {
                    if (defs[i].step != null) { defs[i].step(d); GameOptions.Save(); UIKit.Se("cursor"); }
                    else if (defs[i].name == "難易度") { DifficultyPicker.Set(DifficultyPicker.Next(GameFlow.State.difficulty, d)); UIKit.Se("cursor"); }
                    int cur = menu.Cursor; menu.SetItems(items()); menu.SetCursor(cur);
                }
            });
            if (c.v < 0) break;
            ci = c.v;
            if (defs[ci].step != null) { defs[ci].step(1); GameOptions.Save(); }
            else
            {
                var k = new Box<string>(null);
                yield return DifficultyPicker.Pick(false, k);
                if (k.v != null) DifficultyPicker.Set(k.v);
            }
        }
        UIKit.Destroy(st);
    }
}

