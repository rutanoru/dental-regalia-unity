using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DentalRegalia.Battle;
using TMPro;
using UnityEngine;

/// <summary>
/// メニューの 交流(TK nakama.js KZ.scene)・きずな(NKD.bondScene)・なまえ(renameScene / nameInputMon)・
/// クエスト(QX.scene)・旅の記録(sidestory showJournal / readMenu)。中身は Story が MenuBridge へ 入れる。
/// </summary>
public static partial class GameMenu
{
    static string F(string s) => UIKit.Esc(UIData.Fmt(s ?? ""));
    /// <summary>本文の 行: TK の keep-all(空白で だけ 折る)。</summary>
    static string K(string s) => DialogueWindow.KeepAll(UIData.Fmt(s ?? ""));

    /// <summary>TK KZ.heartsHTML: ♥ を 色で 塗りわける(満ちた分 #ff7a95、残り #4b5680)。</summary>
    static string Hearts(int lv, int max)
    {
        lv = Mathf.Clamp(lv, 0, Mathf.Max(0, max));
        return "<color=#ff7a95>" + new string('♥', lv) + "</color><color=#4b5680>" + new string('♥', Mathf.Max(0, max - lv)) + "</color>";
    }

    // ---------------- 交流 / きずな ----------------
    /// <summary>左に 一覧(★名前 と ♥)、右に ようす。決定で 話す(talk)。head は 一覧の 見出し(null 可)。</summary>
    static IEnumerator BondScene(Func<List<BondRow>> rowsF, Func<string, IEnumerator> talk, float leftW, string head, string empty)
    {
        int at = 0;
        while (true)
        {
            var rows = MenuBridge.Call(rowsF, null) ?? new List<BondRow>();
            if (rows.Count == 0) { yield return Say(empty); yield break; }
            at = Mathf.Min(at, rows.Count - 1);
            var st = UIKit.MenuStage("Bond");
            // 縦持ち:上に 一覧、下に ようす
            bool port = UILayout.Portrait; float lW = port ? UIKit.SW : leftW, lH = port ? Mathf.Min(UIKit.SH * 0.42f, rows.Count * Mathf.Max(40f, UILayout.Hit) + (head != null ? 66 : 26)) : UIKit.SH;
            var lw = UIKit.Win(st, 0, 0, lW, lH, "BondList");
            var hw = port ? UIKit.Win(st, 0, lH, UIKit.SW, UIKit.SH - lH, "BondInfo") : UIKit.Win(st, leftW, 0, UIKit.SW - leftW, UIKit.SH, "BondInfo");
            var lb = UIKit.Body(lw, 12, 10, 12, 10);
            float top = 0;
            if (head != null) { var ht = UIKit.Text(lb, "<b>" + UIKit.Esc(head) + "</b>", 22, 0, 0, lW - 24, 34); ht.color = UIStyle.TitleColor; top = 40; }
            var area = UIStyle.NewRect("Area", lb); UIStyle.Stretch(area, 0, 0, 0, top);
            var menu = MenuList.Create(area, 1, 40f, 22f);
            var hb = UIKit.Body(hw, port ? 14 : 18, port ? 10 : 14, port ? 14 : 18, port ? 10 : 14);
            float hwW = port ? UIKit.SW - 28 : UIKit.SW - leftW - 36, ih = port ? UIKit.SH - lH - 20 : UIKit.SH - 28;
            var info = UIKit.Text(hb, "", 20, 0, 0, hwW, ih - 70);
            info.textWrappingMode = TextWrappingModes.Normal; info.lineSpacing = 8; info.enableAutoSizing = true; info.fontSizeMin = 14; info.fontSizeMax = 20;
            var foot = UIKit.Text(hb, "", 16, 0, ih - 66, hwW, 62);
            foot.color = UIStyle.DimColor;
            Action<int> show = j =>
            {
                if (j < 0 || j >= rows.Count) return;
                var x = rows[j]; var sb = new StringBuilder();
                sb.Append("<size=24><b>").Append(F(x.name)).Append("</b></size>");
                if (!string.IsNullOrEmpty(x.sub)) sb.Append("<size=16><color=#cfd8ff>　").Append(F(x.sub)).Append("</color></size>");
                sb.Append('\n');
                var ls = x.lines ?? new List<string>();
                for (int i = 0; i < ls.Count; i++)
                {
                    if (string.IsNullOrEmpty(ls[i])) continue;
                    var l = RecolorHearts(i == 0 ? F(ls[i]) : K(ls[i]));
                    sb.Append(i == 0 ? "<color=#ffe08a>" + l + "</color>" : l).Append('\n');
                }
                info.text = sb.ToString(); DialogueWindow.FixWidows(info);
                foot.text = K(x.foot); DialogueWindow.FixWidows(foot);
            };
            var items = rows.Select(x => new MenuEntry((x.star ? "<color=#ffd24a>★</color>" : "") + F(x.name), true, "<size=15>" + Hearts(x.lv, x.max) + "</size>")).ToList();
            var r = new Box<int>(-1);
            show(at);
            yield return UIKit.Select(menu, items, r, new UIKit.SelectOpts { index = at, onSel = show, tapOnce = false });
            UIKit.Destroy(st);
            if (r.v < 0) yield break;
            at = r.v;
            if (talk != null)
            {
                IEnumerator e = null;
                try { e = talk(rows[r.v].id); } catch (Exception ex) { Debug.LogException(ex); }
                if (e != null) yield return e;
            }
            if (s_close) yield break;
        }
    }

    /// <summary>文の 中の ♥♡ を 一覧と 同じ 色に(♡ は 残りの色の ♥ へ)。</summary>
    static string RecolorHearts(string s)
    {
        if (s.IndexOf('♥') < 0 && s.IndexOf('♡') < 0) return s;
        var sb = new StringBuilder(); int i = 0;
        while (i < s.Length)
        {
            char c = s[i];
            if (c == '♥' || c == '♡')
            {
                int j = i; while (j < s.Length && s[j] == c) j++;
                sb.Append(c == '♥' ? "<color=#ff7a95>" : "<color=#4b5680>").Append('♥', j - i).Append("</color>");
                i = j;
            }
            else { sb.Append(c); i++; }
        }
        return sb.ToString();
    }

    static IEnumerator Say(string text)
    {
        bool done = false;
        DialogueService.Show(new[] { UIData.Fmt(text) }, () => done = true);
        while (!done) yield return null;
    }

    // ---------------- なまえ ----------------
    static IEnumerator RenameScene(MenuList members)
    {
        var p = PartyStore.Current;
        while (true)
        {
            var ms = p.Members;
            int first = ms.FindIndex(m => SafeIsMon(m.Id));
            var mi = new Box<int>(-1);
            yield return PickMember(members, mi, Mathf.Max(0, first));
            if (mi.v < 0) yield break;
            var id = ms[mi.v].Id;
            if (!SafeIsMon(id)) { UIKit.Se("buzzer"); continue; }
            string race = Str(MenuBridge.MonRace, id), bas = Str(MenuBridge.MonBaseName, id), old = Str(MenuBridge.GetMonName, id);
            var others = new List<string> { GameFlow.HeroName };
            var v = new Box<string>(null);
            yield return NameEntry.Run(old, v, race + "の 名前を 入力してください",
                MenuBridge.MonNameMax + "文字まで。空にすると もとの 名前(" + bas + ")に もどります。",
                MenuBridge.MonNameMax, true, s => MenuBridge.MonNameErr != null ? MenuBridge.MonNameErr(id, s) : null);
            if (v.v == null) continue;
            try { MenuBridge.SetMonName?.Invoke(id, v.v); } catch (Exception e) { Debug.LogException(e); }
            var now = Str(MenuBridge.GetMonName, id);
            RefreshMembers(members);
            if (now != old) yield return Say(race + "の 名前が 〈" + now + "〉に なった!");
            yield break;
        }
    }

    static bool SafeIsMon(string id) { try { return MenuBridge.IsMon != null && MenuBridge.IsMon(id); } catch { return false; } }
    static string Str(Func<string, string> f, string id) { try { return f != null ? f(id) ?? "" : ""; } catch (Exception e) { Debug.LogException(e); return ""; } }

    // ---------------- クエスト ----------------
    static readonly string[] QTabs = { "進行中", "受けられる", "達成済み" };

    static IEnumerator QuestScene()
    {
        int tab = 0, at = 0;
        while (true)
        {
            var all = MenuBridge.Call(MenuBridge.QuestRows, null) ?? new List<QuestRow>();
            var list = all.Where(x => tab == 2 ? x.done : tab == 1 ? x.offer : !x.done && !x.offer).ToList();
            var st = UIKit.MenuStage("Quest");
            bool port = UILayout.Portrait; float LW = port ? UIKit.SW : 344, th = Mathf.Max(32f, UILayout.Hit);
            float lH = port ? Mathf.Min(UIKit.SH * 0.44f, Mathf.Max(1, list.Count) * Mathf.Max(36f, UILayout.Hit) + th + 52) : UIKit.SH;
            var lw = UIKit.Win(st, 0, 0, LW, lH, "QuestList");
            var hw = port ? UIKit.Win(st, 0, lH, LW, UIKit.SH - lH, "QuestInfo") : UIKit.Win(st, LW, 0, UIKit.SW - LW, UIKit.SH, "QuestInfo");
            var lb = UIKit.Body(lw, 12, 10, 12, 10);
            // タブ(押しても 切りかわる)
            int tabMove = 0; MenuList menu = null;
            float tw = (LW - 24 - 12) / 3f;
            for (int i = 0; i < 3; i++)
            {
                int ti = i;
                var b = UIKit.Button(lb, QTabs[i], i * (tw + 6), 0, tw, th, () => { tabMove = ti - tab; if (tabMove != 0 && menu != null) menu.ForceFinish(-99); }, 17);
                if (i == tab) { var img = b.GetComponent<UnityEngine.UI.Image>(); if (img != null) img.color = new Color(0.86f, 0.68f, 0.3f, 1f); }
            }
            UIKit.Text(lb, "<color=#b8c4ff>" + list.Count + " 件 ・ ←→ で 切りかえ</color>", 15, 0, th + 4, LW - 24, 24);
            var area = UIStyle.NewRect("Area", lb); UIStyle.Stretch(area, 0, 0, 0, th + 32);
            menu = MenuList.Create(area, 1, 36f, 19f);
            menu.EmptyText = "なし";
            var hb = UIKit.Body(hw, port ? 14 : 18, port ? 10 : 14, port ? 14 : 18, port ? 10 : 14);
            float hwW = port ? LW - 28 : UIKit.SW - LW - 36, ih = port ? UIKit.SH - lH - 20 : UIKit.SH - 28;
            var sc = ScrollArea.Create(hb, 0, 0, hwW, ih);
            var info = UIKit.Text(sc.Content, "", 17, 0, 0, hwW - 8, ih);
            info.textWrappingMode = TextWrappingModes.Normal; info.lineSpacing = 6;
            Action<int> show = j =>
            {
                if (j < 0 || j >= list.Count) { info.text = UIKit.Dim("(なし)"); return; }
                var x = list[j]; var sb = new StringBuilder();
                string stc = x.done ? "#8fe39a" : x.ready ? "#ffd24a" : x.offer ? "#ff9f6a" : "#cfe0ff";
                sb.Append("<size=14><color=#9fb0d8>").Append(F(x.cat)).Append("</color></size>\n");
                sb.Append("<size=22><b>").Append(F(x.title)).Append("</b></size>\n");
                sb.Append("<size=18><color=").Append(stc).Append('>').Append(x.done ? "✔ 達成" : x.ready ? "★ 報告できる" : x.offer ? "まだ 受けていない" : "進行中").Append("</color></size>\n");
                void Row(string k, string v) => sb.Append("<color=#ffe08a>").Append(k).Append("</color><pos=72>").Append(F(v)).Append('\n');
                Row("依頼主", x.giver); Row("場所", x.where); Row("報酬", x.reward); Row("状況", x.prog);
                sb.Append("<color=#5a6488>――――――――――――――――――――</color>\n<size=16>");
                foreach (var l in (x.lines ?? new List<string>()).Where(l => !string.IsNullOrEmpty(l))) sb.Append(K(l)).Append('\n');
                sb.Append("</size>");
                info.text = sb.ToString(); DialogueWindow.FixWidows(info);
                float ph = info.preferredHeight + 6; info.rectTransform.sizeDelta = new Vector2(hwW - 8, ph); sc.SetHeight(ph); sc.By(-1e6f);
            };
            var items = list.Select(x =>
            {
                string ic = x.done ? "<color=#8fe39a>✔</color>" : x.ready ? "<color=#ffd24a>★</color>" : x.offer ? "<color=#ff9f6a>!</color>" : "<color=#cfe0ff>・</color>";
                return new MenuEntry(ic + " " + F(x.title), true, "<size=13><color=#9fb0d8>" + F(x.cat) + "</color></size>");
            }).ToList();
            var r = new Box<int>(-1);
            show(Mathf.Min(at, list.Count - 1));
            yield return UIKit.Select(menu, items, r, new UIKit.SelectOpts { index = Mathf.Min(at, Mathf.Max(0, list.Count - 1)), onSel = show, tapOnce = false,
                lr = (d, i) => { tabMove = d; menu.ForceFinish(-99); } });
            UIKit.Destroy(st);
            if (r.v == -99) { tab = (tab + tabMove + 3) % 3; at = 0; UIKit.Se("cursor"); continue; }
            if (r.v < 0) yield break;
            at = r.v;
        }
    }

    // ---------------- 旅の記録・手記 ----------------
    static IEnumerator JournalScene()
    {
        var rows = MenuBridge.Call(MenuBridge.JournalRows, null) ?? new List<JournalRow>();
        var ks = MenuBridge.Call(MenuBridge.Keepsakes, null) ?? new List<KeyValuePair<string, string>>();
        var sb = new StringBuilder();
        if (rows.Count == 0) sb.Append(UIKit.Dim("まだ 記録は ない。町の人の 話に 耳を かたむけてみよう。")).Append('\n');
        foreach (var r in rows)
        {
            sb.Append("<b><color=").Append(r.done ? "#bfe3a0" : "#ffe08a").Append('>').Append(r.done ? "◆ " : "◇ ").Append(F(r.title)).Append("</color></b>");
            if (!string.IsNullOrEmpty(r.tag)) sb.Append(" <size=85%><color=#ffffffa6>(").Append(F(r.tag)).Append(")</color></size>");
            sb.Append('\n');
            foreach (var l in (r.lines ?? new List<string>()).Where(l => !string.IsNullOrEmpty(l)))
            {
                var t = K(l);
                sb.Append("<indent=1.2em>").Append(t.StartsWith("→") ? "<color=#9fd0ff>" + t + "</color>" : t).Append("</indent>\n");
            }
            sb.Append("<size=8>\n</size>");
        }
        if (ks.Count > 0)
        {
            sb.Append("<b><color=#e8c8ff>形見と 思い出</color></b>\n");
            foreach (var k in ks) sb.Append("<indent=1.2em><b>").Append(F(k.Key)).Append("</b> ― ").Append(K(k.Value)).Append("</indent>\n");
        }
        yield return AcademyService.Sheet("旅の記録", "↑↓:スクロール　決定/キャンセル:とじる", sb.ToString(), "とじる");
    }

    static int JournalPages() => MenuBridge.ReadJournalPage == null ? 0 : MenuBridge.Call(MenuBridge.JournalPageCount, 0);

    static IEnumerator ReadJournalMenu()
    {
        while (true)
        {
            int n = JournalPages(); if (n <= 0) yield break;
            var opts = new List<string>();
            for (int i = 0; i < n; i++) opts.Add(Str(i2 => MenuBridge.JournalPageTitle != null ? MenuBridge.JournalPageTitle(int.Parse(i2)) : (int.Parse(i2) + 1) + "頁", i.ToString()));
            opts.Add("もどる");
            var c = new Box<int>(-1);
            yield return ChoiceService.AskRoutine("どの 頁を 読みますか?", opts.ToArray(), n, true, null, c);
            if (c.v < 0 || c.v >= n) yield break;
            IEnumerator e = null;
            try { e = MenuBridge.ReadJournalPage(c.v); } catch (Exception ex) { Debug.LogException(ex); }
            if (e != null) yield return e;
        }
    }
}
