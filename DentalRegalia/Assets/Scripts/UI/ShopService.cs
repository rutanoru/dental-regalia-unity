using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DentalRegalia.Battle;
using TMPro;
using UnityEngine;

/// <summary>
/// TK menu.js shopService / buyLoop / sellLoop / numberInput。
/// shopId: "item:&lt;地方&gt;" / "weapon:&lt;地方&gt;" / "armor:&lt;地方&gt;"(品ぞろえは UIData.Shop: shops.json、無ければ items.json の shops)。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class ShopService
{
    public static bool IsOpen { get; private set; }

    public static void Open(string shopId, Action onClose)
    {
        if (IsOpen) return;
        IsOpen = true;
        UIModal.Begin(typeof(ShopService));
        UIModal.Run(Routine(shopId, onClose));
    }

    static IEnumerator Say(string text, bool keep = false)
    {
        bool done = false;
        DialogueService.Show(new[] { text }, () => done = true, keep);
        while (!done) yield return null;
    }

    static IEnumerator Routine(string shopId, Action onClose)
    {
        var def = UIData.Shop(shopId);
        string kind = def?.kind ?? "item";
        string greet = kind == "item" ? "いらっしゃいませ! 道具屋へ ようこそ。" : kind == "weapon" ? "ここは武器屋だ。何か 買っていくかい?" : "防具屋へ ようこそ。旅の守りは 大事ですよ。";
        yield return Say(greet, true);
        DialogueService.Hide();
        if (def == null) Debug.LogWarning("[UI] 店の品ぞろえが見つからない: " + shopId);
        var ids = def?.ids ?? new List<string>();
        while (true)
        {
            var st = UIKit.MenuStage("Shop");
            var gw = UIKit.GoldWin(st, UIKit.SW - 240, 0, 240, 72);
            var cw = UIKit.Win(st, 0, 0, UIKit.SW - 240, 72, "Cmd");
            var cm = MenuList.Create(UIKit.Body(cw, 12, 10, 12, 10), 3, 46f, 24f);
            var c = new Box<int>(-1);
            yield return UIKit.Select(cm, new[] { "買う", "売る", "やめる" }.Select(t => new MenuEntry(t)).ToList(), c);
            UIKit.Destroy(cw);
            if (c.v < 0 || c.v == 2) { UIKit.Destroy(st); break; }
            if (c.v == 0) yield return BuyLoop(st, ids, def, gw); else yield return SellLoop(st, gw);
            UIKit.Destroy(st);
        }
        yield return Say(kind == "item" ? "また どうぞ!" : "また 来てくれよな!");
        PartyStore.Commit();
        IsOpen = false;
        UIModal.End(typeof(ShopService));
        onClose?.Invoke();
    }

    static long PriceOf(string id, UIData.ShopDef def)
    {
        if (def != null && def.price.TryGetValue(id, out var p)) return p;
        var d = PartyStore.Data;
        if (d.Items.TryGetValue(id, out var it)) return it.Price;
        if (d.Equips.TryGetValue(id, out var e)) return e.Price;
        return 0;
    }

    static IEnumerator BuyLoop(RectTransform st, List<string> ids, UIData.ShopDef def, TextMeshProUGUI gold)
    {
        var p = PartyStore.Current; var d = p.D;
        ids = ids.Where(id => d.Items.ContainsKey(id) || d.Equips.ContainsKey(id)).ToList();
        var help = UIKit.HelpWin(st, 0, 0, UIKit.SW - 240, 72);
        var lw = UIKit.Win(st, 0, 72, 456, UIKit.SH - 72, "List");
        var sw = UIKit.Win(st, 456, 72, UIKit.SW - 456, UIKit.SH - 72, "Info");
        var info = UIStyle.MakeText("Info", sw.transform, "", 21); UIStyle.Stretch(info.rectTransform, 16, 12, 16, 12);
        info.lineSpacing = 10;
        var menu = MenuList.Create(UIKit.Body(lw, 12, 10, 12, 10), 1, 40f, 24f);
        Action<string> showInfo = id =>
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(UIKit.Sys("持っている数 ")).Append(p.OwnCount(id));
            if (d.Equips.TryGetValue(id, out var e))
            {
                string k = e.Slot == "w" ? "atk" : "def";
                foreach (var m in p.Members)
                {
                    sb.Append('\n');
                    if (!p.CanEquip(m, id)) { sb.Append(UIKit.Dim(UIKit.Esc(p.Name(m)) + "<pos=55%>装備できない")); continue; }
                    double cur = 0;
                    if (m.Eq.TryGetValue(e.Slot, out var ce) && ce != null && d.Equips.TryGetValue(ce, out var cd) && cd.Stats.TryGetValue(k, out var cv)) cur = cv;
                    double dv = (e.Stats.TryGetValue(k, out var nv) ? nv : 0) - cur;
                    string s = UIData.PName[k] + " " + (dv >= 0 ? "+" : "") + dv;
                    sb.Append(UIKit.Esc(p.Name(m))).Append("<align=right>").Append(dv > 0 ? UIKit.Up(s) : dv < 0 ? UIKit.Down(s) : s).Append("</align>");
                }
            }
            info.text = sb.ToString();
        };
        int ci = 0;
        while (true)
        {
            UIKit.SetGold(gold);
            var items = ids.Select(id => new MenuEntry(UIKit.Esc(p.ItemName(id)), p.Gold >= PriceOf(id, def), UIKit.Num(PriceOf(id, def)) + "G")).ToList();
            var s = new Box<int>(-1);
            yield return UIKit.Select(menu, items, s, new UIKit.SelectOpts { index = ci, tapOnce = false,
                onSel = j => { if (j < 0 || j >= ids.Count) return; help.text = UIKit.Esc(GameMenu.ItemDesc(ids[j])); showInfo(ids[j]); } });
            if (s.v < 0) break;
            ci = s.v;
            var id = ids[s.v]; long price = PriceOf(id, def);
            var n = new Box<int>(0);
            yield return UIKit.NumberInput(price, (int)Math.Min(99, price > 0 ? p.Gold / price : 99), n);
            if (n.v <= 0) continue;
            p.Gold -= price * n.v;
            if (d.Items.ContainsKey(id)) p.AddItem(id, n.v); else p.AddEquip(id, n.v);
            PartyStore.Commit();
            UIKit.Se("buy"); UIKit.SetGold(gold); showInfo(id);
            if (d.Equips.TryGetValue(id, out var eq))
            {
                // その場で装備するか
                var can = p.Members.Where(m => p.CanEquip(m, id)).ToList();
                if (can.Count > 0)
                {
                    var c = new Box<int>(can.Count);
                    yield return ChoiceService.AskRoutine("今すぐ 装備しますか?", can.Select(m => p.Name(m)).Concat(new[] { "しない" }).ToArray(), can.Count, true, null, c);
                    if (c.v >= 0 && c.v < can.Count) { p.SetEquip(can[c.v], eq.Slot, id); UIKit.Se("equip"); PartyStore.Commit(); showInfo(id); }
                }
            }
        }
        UIKit.Destroy(help); UIKit.Destroy(lw); UIKit.Destroy(sw);
    }

    static IEnumerator SellLoop(RectTransform st, TextMeshProUGUI gold)
    {
        var p = PartyStore.Current; var d = p.D;
        var help = UIKit.HelpWin(st, 0, 0, UIKit.SW - 240, 72);
        var lw = UIKit.Win(st, 0, 72, UIKit.SW, UIKit.SH - 72, "List");
        var menu = MenuList.Create(UIKit.Body(lw, 12, 10, 12, 10), 2, 40f, 24f);
        menu.EmptyText = "売れる物が ない";
        int ci = 0;
        while (true)
        {
            UIKit.SetGold(gold);
            var ids = p.Items.Keys.Where(id => d.Items.TryGetValue(id, out var it) && it.Price > 0)
                .Concat(p.Equips.Keys.Where(id => d.Equips.TryGetValue(id, out var e) && e.Price > 0)).ToList();
            Func<string, long> half = id => (d.Items.TryGetValue(id, out var it) ? it.Price : d.Equips[id].Price) / 2;
            Func<string, int> have = id => d.Items.ContainsKey(id) ? p.ItemCount(id) : p.EquipCount(id);
            var items = ids.Select(id => new MenuEntry(UIKit.Esc(p.ItemName(id)), true, "×" + have(id) + "　" + UIKit.Num(half(id)) + "G")).ToList();
            var s = new Box<int>(-1);
            yield return UIKit.Select(menu, items, s, new UIKit.SelectOpts { index = Mathf.Min(ci, Mathf.Max(0, ids.Count - 1)), tapOnce = false,
                onSel = j => { if (j >= 0 && j < ids.Count) help.text = UIKit.Esc(GameMenu.ItemDesc(ids[j])); } });
            if (s.v < 0) break;
            ci = s.v;
            var id = ids[s.v];
            var n = new Box<int>(0);
            yield return UIKit.NumberInput(half(id), have(id), n);
            if (n.v <= 0) continue;
            if (d.Items.ContainsKey(id)) p.AddItem(id, -n.v); else p.AddEquip(id, -n.v);
            p.Gold = Math.Min(BattleData.MAXP, p.Gold + half(id) * n.v);
            PartyStore.Commit();
            UIKit.Se("buy");
        }
        UIKit.Destroy(help); UIKit.Destroy(lw);
    }

    internal static void ResetState() { IsOpen = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { IsOpen = false; }
}
