using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DentalRegalia.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 作戦画面(TK battle.js tacticScene)。上に 説明窓、下に 一覧(みんな+仲間ごと)。
/// 一覧を 選ぶと 7つの 作戦を 2列で 選ぶ。決めたら みんな/本人に SetTac。キャンセルで 一覧へ、もう一度で 閉じる。
/// メニュー版(GameMenu)と 戦闘中版(BattleHudBinder)で 同じ 中身を 使う。窓は 呼ぶ側が 作る。
/// </summary>
public static class TacticScene
{
    public static IEnumerator Run(BattleParty party, IList<PartyMember> ms, RectTransform helpWin, RectTransform listWin, Action changed)
    {
        if (party == null || ms == null || ms.Count == 0) yield break;
        var help = UIStyle.MakeText("Text", helpWin, "", 21);
        help.textWrappingMode = TextWrappingModes.Normal;
        UIStyle.Stretch(help.rectTransform, 20, 8, 20, 10);
        var head = UIStyle.MakeText("Head", listWin, "", 22, TextAlignmentOptions.TopLeft, UIStyle.TitleColor);
        head.textWrappingMode = TextWrappingModes.NoWrap;
        var hr = head.rectTransform; hr.anchorMin = new Vector2(0, 1); hr.anchorMax = new Vector2(1, 1); hr.pivot = new Vector2(0.5f, 1);
        hr.offsetMin = new Vector2(18, -44); hr.offsetMax = new Vector2(-18, -10);

        var keys = BattleTactics.Keys;
        Func<PartyMember, TacticDef> tac = m => BattleTactics.Get(party.TacOf(m));
        int ci = 0;
        while (true)
        {
            // 一覧(みんな + 仲間)
            head.gameObject.SetActive(false);
            var area1 = Area(listWin, 12);
            var list = MenuList.Create(area1, 1, 40f, 23f);
            var rows = new List<MenuEntry> { new MenuEntry("みんな", true, BattleTactics.SameName(party, ms)) };
            rows.AddRange(ms.Select(m => new MenuEntry(UIKit.Esc(party.Name(m)), true, tac(m).N)));
            var r = new Box<int>(-1);
            Action<int> sel = i => help.text = i <= 0 ? BattleTactics.AllHelp : tac(ms[i - 1]).D;
            sel(ci);
            yield return UIKit.Select(list, rows, r, new UIKit.SelectOpts { index = ci, onSel = sel, tapOnce = false });
            UnityEngine.Object.Destroy(area1.gameObject);
            if (r.v < 0) break;
            ci = r.v;
            var who = ci == 0 ? ms.ToList() : new List<PartyMember> { ms[ci - 1] };
            string now = ci == 0 ? BattleTactics.SameKeyOrDefault(party, ms) : party.TacOf(who[0]);

            // 作戦を 選ぶ(2列)
            head.text = (ci == 0 ? "みんな" : UIKit.Esc(party.Name(who[0]))) + "の 作戦";
            head.gameObject.SetActive(true);
            var area2 = Area(listWin, 48);
            var pick = MenuList.Create(area2, 2, 40f, 23f);
            var items = keys.Select(k => new MenuEntry(BattleTactics.Get(k).N)).ToList();
            var k2 = new Box<int>(-1);
            Action<int> sel2 = i => { if (i >= 0 && i < keys.Count) help.text = BattleTactics.Get(keys[i]).D; };
            int at = Mathf.Max(0, keys.ToList().IndexOf(now));
            sel2(at);
            yield return UIKit.Select(pick, items, k2, new UIKit.SelectOpts { index = at, onSel = sel2, tapOnce = false });
            UnityEngine.Object.Destroy(area2.gameObject);
            if (k2.v >= 0)
            {
                foreach (var m in who) party.SetTac(m.Id, keys[k2.v]);
                try { changed?.Invoke(); } catch (Exception e) { Debug.LogException(e); }
            }
        }
        UnityEngine.Object.Destroy(help.gameObject);
        UnityEngine.Object.Destroy(head.gameObject);
    }

    static RectTransform Area(RectTransform win, float top)
    {
        var a = UIStyle.NewRect("Area", win); UIStyle.Stretch(a, 12, 12, 12, top);
        return a;
    }
}
