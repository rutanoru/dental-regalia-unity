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
        // TK menu.js shopService: 薬草屋・ゴルドの薬屋(娘を 亡くした 後は 口ぶりが 変わる)は 自分の 言葉で 迎える
        var cur = DentalRegalia.World.WorldManager.Instance != null ? DentalRegalia.World.WorldManager.Instance.Current : null;
        string map = cur != null ? cur.id : "";
        bool herb = map.EndsWith("_herb"), gord = map.StartsWith("I4_gord"), mourn = gord && Mourning();
        string greet = kind == "item" ? (gord ? (mourn ? "「……ああ。薬だな。\n棚の ものは、好きに 見てくれ。」" : "「薬なら、ひととおり ある。見ていけ。」") : herb ? "「いらっしゃい。薬草屋だよ。\nよく 効くのを そろえてあるよ。」" : "いらっしゃいませ! 道具屋へ ようこそ。")
            : kind == "weapon" ? "ここは武器屋だ。何か 買っていくかい?" : "防具屋へ ようこそ。旅の守りは 大事ですよ。";
        yield return Say(greet, true);
        DialogueService.Hide();
        if (def == null) Debug.LogWarning("[UI] 店の品ぞろえが見つからない: " + shopId);
        var ids = def?.ids ?? new List<string>();
        s_sold.Clear(); int at = 0;
        while (true)
        {
            var st = UIKit.MenuStage("Shop");
            bool port = UILayout.Portrait; float ch = Mathf.Max(52f, UILayout.Hit) + 20;
            // 縦は 所持金の 下に 命令(4つに なっても 幅が 足りる)
            var gw = port ? UIKit.GoldWin(st, 0, 0, UIKit.SW, 60) : UIKit.GoldWin(st, UIKit.SW - 240, 0, 240, 72);
            var cw = port ? UIKit.Win(st, 0, 60, UIKit.SW, ch, "Cmd") : UIKit.Win(st, 0, 0, UIKit.SW - 240, Mathf.Max(72, ch), "Cmd");
            var names = s_sold.Count > 0 ? new[] { "買う", "売る", "買い戻す", "やめる" } : new[] { "買う", "売る", "やめる" };
            var cm = MenuList.Create(UIKit.Body(cw, 12, 10, 12, 10), names.Length, 46f, 24f);
            var c = new Box<int>(-1);
            yield return UIKit.Select(cm, names.Select(t => new MenuEntry(t)).ToList(), c, new UIKit.SelectOpts { index = at });
            UIKit.Destroy(cw);
            if (c.v < 0 || c.v == names.Length - 1) { UIKit.Destroy(st); break; }
            at = c.v;
            if (c.v == 0) yield return BuyLoop(st, ids, def, gw);
            else if (c.v == 1) yield return SellLoop(st, gw);
            else { yield return BuyBack(st, gw); if (s_sold.Count == 0) at = 1; }
            UIKit.Destroy(st);
        }
        s_sold.Clear();
        yield return Say(kind == "item" ? (gord ? (mourn ? "「……気を つけてな。」" : "「無理は するなよ。」") : herb ? "「体に 気を つけるんだよ。」" : "また どうぞ!") : kind == "armor" ? "お気を つけて。よい 旅を。" : "また 来てくれよな!");
        PartyStore.Commit();
        IsOpen = false;
        UIModal.End(typeof(ShopService));
        onClose?.Invoke();
    }

    /// <summary>この店で売った物(店を出るまで、同じ値段で買い戻せる)。</summary>
    sealed class SoldItem { public string id; public int n; }
    static readonly List<SoldItem> s_sold = new List<SoldItem>();

    /// <summary>TK IN_E('sera') が mimi か late(ゴルドの娘の 話の 結末)。Story が 登録する。無ければ ふだんの 言葉。</summary>
    public static Func<bool> GordMourning;
    static bool Mourning() { try { return GordMourning != null && GordMourning(); } catch (Exception e) { Debug.LogException(e); return false; } }

    static float HeadH => UILayout.Portrait ? 60 : 0;
    /// <summary>説明の窓: 横は所持金の左、縦は所持金の下。</summary>
    static TextMeshProUGUI Help(RectTransform st) => UILayout.Portrait ? UIKit.HelpWin(st, 0, 60, UIKit.SW, UIKit.HelpH) : UIKit.HelpWin(st, 0, 0, UIKit.SW - 240, 72);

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
        var help = Help(st); bool port = UILayout.Portrait; float y0 = HeadH + UIKit.HelpH, H = UIKit.SH - y0;
        // 縦: 上に 品物、下に くわしく
        float ih = port ? Mathf.Min(H * 0.42f, 60 + p.Members.Count * 34) : H;
        var lw = port ? UIKit.Win(st, 0, y0, UIKit.SW, H - ih, "List") : UIKit.Win(st, 0, y0, 440, H, "List");
        var sw = port ? UIKit.Win(st, 0, y0 + H - ih, UIKit.SW, ih, "Info") : UIKit.Win(st, 440, y0, UIKit.SW - 440, H, "Info");
        var info = UIStyle.MakeText("Info", sw.transform, "", 21); UIStyle.Stretch(info.rectTransform, 16, 12, 16, 12);
        info.lineSpacing = 6; info.enableAutoSizing = true; info.fontSizeMax = 21; info.fontSizeMin = 13;
        var menu = MenuList.Create(UIKit.Body(lw, 12, 10, 12, 10), 1, 40f, 24f);
        Action<string> showInfo = id =>
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(UIKit.Sys("持っている数 ")).Append(p.OwnCount(id));
            if (d.Equips.TryGetValue(id, out var e))
            {
                foreach (var m in p.Members)
                {
                    m.Eq.TryGetValue(e.Slot, out var ce);
                    string nm = UIKit.Esc(p.Name(m)), rt = !p.CanEquip(m, id) ? null : ce == id ? "装備中" : GameMenu.EqDiff(m, id);
                    sb.Append('\n').Append(rt == null ? UIKit.Dim(nm) : nm).Append("<line-height=0>\n<align=right>").Append(rt ?? UIKit.Dim("<size=18>装備できない</size>")).Append("</align><line-height=100%>");
                }
            }
            else if (d.Items.TryGetValue(id, out var it)) sb.Append("\n<size=19>").Append(DialogueWindow.KeepAll(it.Desc ?? "")).Append("</size>");
            info.text = sb.ToString();
        };
        int ci = 0;
        while (true)
        {
            UIKit.SetGold(gold);
            var items = ids.Select(id => new MenuEntry(UIKit.Esc(p.ItemName(id)) + UIKit.EqStar(id), p.Gold >= PriceOf(id, def), UIKit.Num(PriceOf(id, def)) + "G", null, ItemIcon.Get(id))).ToList();
            var s = new Box<int>(-1);
            yield return UIKit.Select(menu, items, s, new UIKit.SelectOpts { index = ci, tapOnce = false,
                onSel = j => { if (j < 0 || j >= ids.Count) return; help.text = UIKit.Esc(GameMenu.ItemDesc(ids[j])); showInfo(ids[j]); } });
            if (s.v < 0) break;
            ci = s.v;
            var id = ids[s.v]; long price = PriceOf(id, def);
            if (d.Equips.TryGetValue(id, out var eq))
            {
                // 装備品は 個数を 聞かず、その場で 誰が 着けるかを 選ぶ(得な 順)
                var good = p.Members.Where(m => { m.Eq.TryGetValue(eq.Slot, out var x); return p.CanEquip(m, id) && x != id; }).OrderByDescending(m => GameMenu.EqGain(m, id)).ToList();
                var c = new Box<int>(good.Count + 1);
                yield return ChoiceService.AskRoutine(p.ItemName(id) + "(" + price + "G)を 買いますか?", good.Select(m => "買って " + p.Name(m) + "が 装備").Concat(new[] { "買うだけ", "やめる" }).ToArray(), good.Count + 1, true, null, c);
                if (c.v < 0 || c.v > good.Count) continue;
                p.Gold -= price; p.AddEquip(id, 1); UIKit.Se("buy");
                if (c.v < good.Count) { p.SetEquip(good[c.v], eq.Slot, id); UIKit.Se("equip"); }
                PartyStore.Commit(); continue;
            }
            var n = new Box<int>(0);
            yield return UIKit.NumberInput(price, (int)Math.Min(99, price > 0 ? p.Gold / price : 99), n);
            if (n.v <= 0) continue;
            p.Gold -= price * n.v; p.AddItem(id, n.v);
            PartyStore.Commit(); UIKit.Se("buy");
        }
        UIKit.Destroy(help.transform.parent); UIKit.Destroy(lw); UIKit.Destroy(sw);
    }

    static long Half(string id) { var d = PartyStore.Data; return (d.Items.TryGetValue(id, out var it) ? it.Price : d.Equips[id].Price) / 2; }
    static bool Keep(string id) { var k = UIData.Gd?["ITEMS"]?[id]?["keep"]; return k != null && k.Type != Newtonsoft.Json.Linq.JTokenType.Null && k.ToString() != "False" && k.ToString() != "0"; }

    static IEnumerator SellLoop(RectTransform st, TextMeshProUGUI gold)
    {
        var p = PartyStore.Current; var d = p.D;
        var help = Help(st); float y0 = HeadH + UIKit.HelpH;
        var lw = UIKit.Win(st, 0, y0, UIKit.SW, UIKit.SH - y0, "List");
        var menu = MenuList.Create(UIKit.Body(lw, 12, 10, 12, 10), UILayout.Portrait ? 1 : 2, 40f, 24f);
        menu.EmptyText = "売れる物が ない";
        int ci = 0;
        Func<string, bool> better = id => d.Equips.ContainsKey(id) && p.Members.Any(m => p.CanEquip(m, id) && GameMenu.EqGain(m, id) > 0);
        while (true)
        {
            UIKit.SetGold(gold);
            var ids = p.Items.Keys.Where(id => d.Items.TryGetValue(id, out var it) && it.Price > 0 && !Keep(id))
                .Concat(p.Equips.Keys.Where(id => d.Equips.TryGetValue(id, out var e) && e.Price > 0).OrderBy(GameMenu.EqScoreOf)).ToList();
            Func<string, int> have = id => d.Items.ContainsKey(id) ? p.ItemCount(id) : p.EquipCount(id);
            var items = ids.Select(id => new MenuEntry(UIKit.Esc(p.ItemName(id)) + UIKit.EqStar(id) + (better(id) ? " <size=80%>" + UIKit.Up("▲") + "</size>" : ""), true, "×" + have(id) + "　" + UIKit.Num(Half(id)) + "G", null, ItemIcon.Get(id))).ToList();
            var s = new Box<int>(-1);
            yield return UIKit.Select(menu, items, s, new UIKit.SelectOpts { index = Mathf.Min(ci, Mathf.Max(0, ids.Count - 1)), tapOnce = false,
                onSel = j => { if (j >= 0 && j < ids.Count) { ci = j; help.text = (better(ids[j]) ? "▲いまの 装備より 強い。 " : "") + UIKit.Esc(GameMenu.ItemDesc(ids[j])); } } });
            if (s.v < 0) break;
            var id = ids[s.v];
            if (better(id))
            {
                var y = new Box<int>(1);
                yield return ChoiceService.AskRoutine(p.ItemName(id) + "は いまの 装備より 強い 品です。\n売っても よろしいですか?", new[] { "はい", "いいえ" }, 1, true, null, y);
                if (y.v != 0) continue;
            }
            var n = new Box<int>(0);
            yield return UIKit.NumberInput(Half(id), have(id), n, true);
            if (n.v <= 0) continue;
            if (d.Items.ContainsKey(id)) p.AddItem(id, -n.v); else p.AddEquip(id, -n.v);
            p.Gold = Math.Min(BattleData.MAXP, p.Gold + Half(id) * n.v);
            var h = s_sold.Find(x => x.id == id); if (h != null) h.n += n.v; else s_sold.Add(new SoldItem { id = id, n = n.v });
            PartyStore.Commit();
            UIKit.Se("buy");
        }
        UIKit.Destroy(help.transform.parent); UIKit.Destroy(lw);
    }

    static IEnumerator BuyBack(RectTransform st, TextMeshProUGUI gold)
    {
        var p = PartyStore.Current; var d = p.D;
        var help = Help(st); float y0 = HeadH + UIKit.HelpH;
        var lw = UIKit.Win(st, 0, y0, UIKit.SW, UIKit.SH - y0, "List");
        UIKit.Text(lw.transform, "売った時と 同じ 値段で 買い戻せます(店を 出るまで)", 18, 20, 12, UIKit.SW - 40, 30, TextAlignmentOptions.TopLeft, UIStyle.TitleColor);
        var menu = MenuList.Create(UIKit.Body(lw, 12, 46, 12, 10), UILayout.Portrait ? 1 : 2, 40f, 24f);
        int ci = 0;
        while (s_sold.Count > 0)
        {
            UIKit.SetGold(gold);
            var s = new Box<int>(-1);
            yield return UIKit.Select(menu, s_sold.Select(x => new MenuEntry(UIKit.Esc(p.ItemName(x.id)), p.Gold >= Half(x.id), "×" + x.n + "　" + UIKit.Num(Half(x.id)) + "G", null, ItemIcon.Get(x.id))).ToList(), s,
                new UIKit.SelectOpts { index = Mathf.Min(ci, s_sold.Count - 1), tapOnce = false, onSel = j => { if (j >= 0 && j < s_sold.Count) { ci = j; help.text = UIKit.Esc(GameMenu.ItemDesc(s_sold[j].id)); } } });
            if (s.v < 0) break;
            var it = s_sold[s.v]; long pr = Half(it.id); var n = new Box<int>(1);
            if (it.n > 1) yield return UIKit.NumberInput(pr, (int)Math.Min(it.n, p.Gold / Math.Max(1, pr)), n);
            if (n.v <= 0) continue;
            p.Gold -= pr * n.v; if (d.Items.ContainsKey(it.id)) p.AddItem(it.id, n.v); else p.AddEquip(it.id, n.v);
            PartyStore.Commit(); UIKit.Se("buy");
            it.n -= n.v; if (it.n <= 0) s_sold.RemoveAt(s.v);
        }
        UIKit.Destroy(help.transform.parent); UIKit.Destroy(lw);
    }

    internal static void ResetState() { IsOpen = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { IsOpen = false; GordMourning = null; s_sold.Clear(); }
}
