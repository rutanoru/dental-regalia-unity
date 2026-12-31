using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DentalRegalia.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 作戦画面(TK battle.js tacticScene / tacBagScene / tipBook)。上に 説明窓、下に 一覧(みんな+仲間ごと)。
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
        bool patient = PartyStore.Difficulty == "patient";
        if (BattleTactics.Bag(party).Count > 0)
        {
            string body = BattleTips.Take(party, "bag", patient);
            if (body != null) { Sfx.Play("up"); yield return Tip(listWin, help, BattleTips.Title("bag"), body); }
        }
        int ci = 0, tips = ms.Count + 2;
        while (true)
        {
            // 一覧(みんな + 仲間)
            head.gameObject.SetActive(false);
            var area1 = Area(listWin, 12);
            var list = MenuList.Create(area1, 1, 40f, 23f);
            var rows = new List<MenuEntry> { new MenuEntry("みんな", true, BattleTactics.SameName(party, ms)) };
            rows.AddRange(ms.Select(m => new MenuEntry(UIKit.Esc(party.Name(m)), true, tac(m).N)));
            rows.Add(new MenuEntry(UIKit.Sys("作戦で 使う 道具"), true, BattleTactics.Bag(party).Count(id => !party.NoUse.Contains(id)) + "種"));
            rows.Add(new MenuEntry(UIKit.Sys("戦いの 手引き"), true, BattleTips.Keys.Count(party.Tips.Contains) + " / " + BattleTips.Keys.Count));
            var r = new Box<int>(-1);
            Action<int> sel = i => help.text = i <= 0 ? BattleTactics.AllHelp : i == tips ? "戦いで 教わった ことを 読み返す。" : i > ms.Count ? "仲間が 自分の 判断で 使ってよい 道具を 決める。とっておきたい ものは 印を 外す。" : tac(ms[i - 1]).D;
            sel(ci);
            yield return UIKit.Select(list, rows, r, new UIKit.SelectOpts { index = ci, onSel = sel, tapOnce = false });
            UnityEngine.Object.Destroy(area1.gameObject);
            if (r.v < 0) break;
            ci = r.v;
            if (ci == tips) { yield return TipBook(party, patient, listWin, help, head); continue; }
            if (ci > ms.Count) { yield return Bag(party, listWin, help, head); try { changed?.Invoke(); } catch (Exception e) { Debug.LogException(e); } continue; }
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

    /// <summary>TK tacBagScene:高い薬を 任せて 楽を するか、自分の 手まで とっておくか</summary>
    static IEnumerator Bag(BattleParty party, RectTransform win, TextMeshProUGUI help, TextMeshProUGUI head)
    {
        head.text = "○ 作戦で 使ってよい　× とっておく"; head.gameObject.SetActive(true); int i = 0;
        while (true)
        {
            var ids = BattleTactics.Bag(party); help.text = "";
            var area = Area(win, 48); var l = MenuList.Create(area, UILayout.Portrait ? 1 : 2, 40f, 23f); l.EmptyText = "道具が ない";
            var r = new Box<int>(-1); Action<int> sel = j => help.text = j >= 0 && j < ids.Count ? party.D.Items[ids[j]].Desc ?? "" : "";
            sel(i);
            yield return UIKit.Select(l, ids.Select(id => new MenuEntry((party.NoUse.Contains(id) ? UIKit.Dim("×") : UIKit.Sys("○")) + $"<pos={l.FontSize + 6 + MenuList.IconStep:0}px>" + UIKit.Esc(party.D.Items[id].Name), true, "×" + party.Items[id], null, ItemIcon.Get(id), l.FontSize + 6)).ToList(), r, new UIKit.SelectOpts { index = i, onSel = sel, tapOnce = true });
            UnityEngine.Object.Destroy(area.gameObject);
            if (r.v < 0 || r.v >= ids.Count) yield break;
            i = r.v; if (!party.NoUse.Remove(ids[i])) party.NoUse.Add(ids[i]);
        }
    }

    /// <summary>TK tipBook:教わった 手引きを 読み返す(まだの 物は ？？？)</summary>
    static IEnumerator TipBook(BattleParty party, bool patient, RectTransform win, TextMeshProUGUI help, TextMeshProUGUI head)
    {
        int i = 0; var keys = BattleTips.Keys;
        while (true)
        {
            head.text = "戦いの 手引き"; head.gameObject.SetActive(true);
            var area = Area(win, 48); var l = MenuList.Create(area, UILayout.Portrait ? 1 : 2, 40f, 23f);
            var r = new Box<int>(-1); Action<int> sel = j => help.text = j < 0 || j >= keys.Count || party.Tips.Contains(keys[j]) ? "" : BattleTips.Unread;
            sel(i);
            yield return UIKit.Select(l, keys.Select(k => party.Tips.Contains(k) ? new MenuEntry(BattleTips.Title(k)) : new MenuEntry("？？？", false)).ToList(), r, new UIKit.SelectOpts { index = i, onSel = sel, tapOnce = true });
            UnityEngine.Object.Destroy(area.gameObject);
            if (r.v < 0) yield break;
            i = r.v; yield return Tip(win, head, BattleTips.Title(keys[i]), BattleTips.Body(keys[i], patient));
        }
    }

    /// <summary>一覧の 窓の 中に 手引きを 出して「わかった」を 待つ</summary>
    static IEnumerator Tip(RectTransform win, TextMeshProUGUI hide, string title, string body)
    {
        hide.gameObject.SetActive(false);
        var page = Area(win, 12); float row = Mathf.Max(42, UILayout.Hit);
        var t = UIStyle.MakeText("Title", page, "戦いの 手引き:" + title, 22, TextAlignmentOptions.TopLeft, UIStyle.TitleColor); UIStyle.Stretch(t.rectTransform, 12, 0, 12, 2);
        var b = UIStyle.MakeText("Body", page, body, UILayout.Portrait ? 19 : 21); b.lineSpacing = 12; b.textWrappingMode = TextWrappingModes.Normal; UIStyle.Stretch(b.rectTransform, 12, row + 8, 12, 40);
        b.enableAutoSizing = true; b.fontSizeMin = 14; b.fontSizeMax = UILayout.Portrait ? 19 : 21;
        var a = UIStyle.NewRect("Ok", page); a.anchorMin = Vector2.zero; a.anchorMax = new Vector2(1, 0); a.pivot = new Vector2(0.5f, 0); a.offsetMin = Vector2.zero; a.offsetMax = new Vector2(0, row);
        var l = MenuList.Create(a, 1, row, 22, true); l.Boxed = l.Center = UILayout.Portrait || UILayout.Touch; var r = new Box<int>(-1);
        yield return UIKit.Select(l, new List<MenuEntry> { new MenuEntry("わかった") }, r);
        UnityEngine.Object.Destroy(page.gameObject); hide.gameObject.SetActive(true);
    }

    static RectTransform Area(RectTransform win, float top)
    {
        var a = UIStyle.NewRect("Area", win); UIStyle.Stretch(a, 12, 12, 12, top);
        return a;
    }
}
