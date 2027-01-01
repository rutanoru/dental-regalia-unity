using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DentalRegalia.Battle;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// TK menu.js の 装備・ステータス
public static partial class GameMenu
{
    static readonly string[] ParamKeys = { "hp", "mp", "atk", "def", "int", "imm", "spd" };

    static double Param(BattleParty p, PartyMember m, string k) => k == "hp" ? p.Mhp(m) : k == "mp" ? p.Mmp(m) : p.P(m, k);
    static string Fmt(double v) => Math.Round(v).ToString("0");

    /// <summary>TK eqScore</summary>
    static double EqScore(EquipDef e)
    {
        double S(string k) => e.Stats.TryGetValue(k, out var v) ? v : 0;
        return S("atk") * 1 + S("def") * 1.2 + S("int") * 0.8 + S("imm") * 0.6;
    }

    static double Stat(string id, string k) => id != null && PartyStore.Data.Equips.TryGetValue(id, out var e) && e.Stats.TryGetValue(k, out var v) ? v : 0;

    /// <summary>TK eqGain: 今の装備より どれだけ 良いか。</summary>
    internal static double EqGain(PartyMember m, string id)
    {
        var d = PartyStore.Data; if (!d.Equips.TryGetValue(id, out var e)) return 0;
        m.Eq.TryGetValue(e.Slot, out var c);
        return EqScore(e) - (c != null && d.Equips.TryGetValue(c, out var ce) ? EqScore(ce) : 0);
    }
    internal static double EqScoreOf(string id) => PartyStore.Data.Equips.TryGetValue(id, out var e) ? EqScore(e) : 0;

    /// <summary>TK eqDiff: 今の装備との差(攻撃力・防御力・魔力・魔法防御)を ▲▼ で。差が無ければ ±0。</summary>
    internal static string EqDiff(PartyMember m, string id)
    {
        var d = PartyStore.Data; if (!d.Equips.TryGetValue(id, out var e)) return "";
        m.Eq.TryGetValue(e.Slot, out var c); var parts = new List<string>();
        foreach (var k in new[] { "atk", "def", "int", "imm" })
        {
            double v = Stat(id, k) - Stat(c, k); if (v == 0) continue;
            string s = (v > 0 ? "▲" : "▼") + (UIData.PName.TryGetValue(k, out var n) ? n : k) + " " + (v > 0 ? "+" : "") + v;
            parts.Add(v > 0 ? UIKit.Up(s) : UIKit.Down(s));
        }
        return "<size=18>" + (parts.Count > 0 ? string.Join(" ", parts) : UIKit.Dim("±0")) + "</size>";
    }

    /// <summary>TK eqCands: 持ち物の 装備できる物を 強い順に。</summary>
    static List<string> EqCands(BattleParty p, PartyMember m, string slot) =>
        p.Equips.Keys.Where(id => p.D.Equips.TryGetValue(id, out var e) && e.Slot == slot && p.CanEquip(m, id)).OrderByDescending(EqScoreOf).ToList();

    /// <summary>TK S.noEq: 〈最強装備〉で「★を のこす」と 答えた 組。</summary>
    static bool NoEq(string key, bool set)
    {
        JObject o; try { o = string.IsNullOrEmpty(GameFlow.State.extraJson) ? new JObject() : JObject.Parse(GameFlow.State.extraJson); } catch { o = new JObject(); }
        if (!(o["noEq"] is JObject n)) { n = new JObject(); o["noEq"] = n; }
        if (set) { n[key] = 1; GameFlow.State.extraJson = o.ToString(Newtonsoft.Json.Formatting.None); }
        return n[key] != null;
    }

    /// <summary>TK bestFor</summary>
    static string BestFor(BattleParty p, PartyMember m, string slot)
    {
        m.Eq.TryGetValue(slot, out var best);
        double bv = best != null && p.D.Equips.TryGetValue(best, out var be) ? EqScore(be) : -1;
        foreach (var id in p.Equips.Keys.ToList())
            if (p.D.Equips.TryGetValue(id, out var e) && e.Slot == slot && p.CanEquip(m, id) && EqScore(e) > bv) { best = id; bv = EqScore(e); }
        return best;
    }

    /// <summary>確認用(ProbeBridge): その地方までの店の品を人数分そろえ、全員に最強装備をさせる。</summary>
    public static string ProbeGear(int region)
    {
        var p = PartyStore.Current;
        for (int r = 0; r <= region; r++)
            foreach (var k in new[] { "weapon:", "armor:" })
            {
                var d = UIData.Shop(k + r); if (d == null) continue;
                foreach (var id in d.ids) if (p.D.Equips.ContainsKey(id)) p.AddEquip(id, p.Members.Count);
            }
        foreach (var m in p.Members)
            foreach (var s in UIData.Slots) { var b = BestFor(p, m, s); m.Eq.TryGetValue(s, out var cur); if (b != cur) p.SetEquip(m, s, b); }
        PartyStore.Commit();
        return "gear " + region;
    }

    static string SlotRow(BattleParty p, PartyMember m, string s)
    {
        m.Eq.TryGetValue(s, out var id);
        return UIKit.Sys(UIData.SlotName[s]) + (id != null ? "<pos=" + (70 + MenuList.IconStep) + ">" : "<pos=70>") + (id != null ? UIKit.Esc(p.ItemName(id)) + UIKit.EqStar(id) : UIKit.Dim("なし"));
    }

    /// <summary>装備の 欄の 行。横の 指の 画面は 2列で、名前を 欄の 名の 下に(TK .mslot)。</summary>
    internal static MenuEntry SlotEntry(BattleParty p, PartyMember m, string s, bool two)
    {
        m.Eq.TryGetValue(s, out var id); var ic = ItemIcon.Get(id);
        if (!two) return new MenuEntry(SlotRow(p, m, s), icon: ic, iconX: 70);
        string t = "<size=78%>" + UIKit.Sys(UIData.SlotName[s]) + "</size>\n" + (id != null ? (ic != null ? "<space=30>" : "") + UIKit.Esc(p.ItemName(id)) + UIKit.EqStar(id) : UIKit.Dim("なし"));
        return new MenuEntry(t, icon: ic) { iconY = -12, iconSize = 26, iconFree = true };
    }

    // ---------------- 装備 ----------------
    static IEnumerator EquipScene(int mi)
    {
        var p = PartyStore.Current;
        int idx = mi;
        var st = UIKit.MenuStage("Equip");
        float hh = UIKit.HelpH; var help = UIKit.HelpWin(st, 0, 0, UIKit.SW, hh);
        bool port = UILayout.Portrait;
        float W = UIKit.SW, H = UIKit.SH, ch = Mathf.Max(48f, UILayout.Hit) + 16, rh = Mathf.Max(port ? 46f : 40f, UILayout.Hit);
        float x0 = port ? 0 : 312, rw = W - x0, y0 = hh, ph = port ? 176 : H - hh;
        bool two = !port && UILayout.Touch; if (two) rh = Mathf.Max(66f, UILayout.Hit);   // 横の 指の 画面は 2列2行(下の 一覧を 広く。TK)
        float slotH = rh * (two ? 2 : UIData.Slots.Length) + 20; if (!port) slotH = Mathf.Min(slotH, H - hh - ch - 150);
        var pw = UIKit.Win(st, 0, y0, port ? W : 312, ph, "Param"); if (port) y0 += ph;
        var cw = UIKit.Win(st, x0, y0, rw, ch, "Cmd");
        var sw = UIKit.Win(st, x0, y0 + ch, rw, slotH, "Slots");
        var iw = UIKit.Win(st, x0, y0 + ch + slotH, rw, H - y0 - ch - slotH, "Cands");
        var cmenu = MenuList.Create(UIKit.Body(cw, 12, 8, 12, 8), 3, 46f, 24f);
        var smenu = MenuList.Create(UIKit.Body(sw, 12, 10, 12, 10), two ? 2 : 1, Mathf.Min(rh, (slotH - 20) / (two ? 2 : UIData.Slots.Length)), two ? 21f : 24f);
        var imenu = MenuList.Create(UIKit.Body(iw, 12, 10, 12, 10), 1, 40f, 24f);
        var now = UIKit.Body(iw, 20, 10, 20, 10); float nowH = Mathf.Min(port ? 40f : 46f, (H - y0 - ch - slotH - 20) / UIData.Slots.Length);
        RectTransform pArea = null;
        MenuList active = null;
        bool switched = false;

        Action<string, string> drawParam = null;
        Action<int> switchMember = d =>
        {
            idx = (idx + d + p.Members.Count) % p.Members.Count; switched = true; UIKit.Se("cursor");
            if (active != null) active.ForceFinish(-2);
        };
        drawParam = (testSlot, testId) =>
        {
            var m = p.Members[idx];
            if (pArea != null) UnityEngine.Object.Destroy(pArea.gameObject);
            pArea = UIStyle.NewRect("Area", pw.transform); UIStyle.Stretch(pArea, 16, 12, 16, 12);
            UIKit.Face(pArea, m.Id, 0, 0, 96);
            float nw = port ? W * 0.5f - 148 : 172;
            var nt = UIKit.Text(pArea, UIKit.Esc(p.Name(m)), 24, 108, 0, nw, 36); nt.textWrappingMode = TextWrappingModes.NoWrap; nt.enableAutoSizing = true; nt.fontSizeMax = 24; nt.fontSizeMin = 14;
            string cls = p.D.Classes.TryGetValue(m.Id, out var c) ? c.Name : "";
            var ct = UIKit.Text(pArea, "<color=#c8d0e8>" + UIKit.Esc(cls) + (port ? "\n" : " ") + "Lv" + m.Lv + "</color>", 18, 108, 34, nw, port ? 56 : 28); ct.enableAutoSizing = true; ct.fontSizeMax = 18; ct.fontSizeMin = 12; ct.lineSpacing = -10;
            float bh = Mathf.Max(34, UILayout.Hit), bw = Mathf.Max(48, UILayout.Hit);
            if (testSlot == null && p.Members.Count > 1)
            {
                float bx = port ? 0 : 108, by = port ? Mathf.Max(98, 152 - bh) : 64;
                UIKit.Button(pArea, "◀", bx, by, bw, bh, () => switchMember(-1), 18);
                UIKit.Button(pArea, "▶", bx + bw + 8, by, bw, bh, () => switchMember(1), 18);
            }
            // 数値: 横は顔の下、縦は右半分
            float px = port ? W * 0.5f - 24 : 0, colW = port ? W - 32 - px : 280, py = port ? -2 : Mathf.Max(108, 64 + bh + 8), step = port ? 21.5f : 33; int n = 0;
            foreach (var k in ParamKeys)
            {
                double v = Param(p, m, k); string val = Fmt(v); bool chg = false;
                if (testSlot != null)
                {
                    m.Eq.TryGetValue(testSlot, out var save); m.Eq[testSlot] = testId;
                    double nv = Param(p, m, k); m.Eq[testSlot] = save;
                    if (nv != v) { chg = true; val += " " + UIKit.Sys("→") + " " + (nv > v ? UIKit.Up(Fmt(nv)) : UIKit.Down(Fmt(nv))); }   // 変わる値だけ
                    else val = "<alpha=#99>" + val;
                }
                float y = py + step * n++, fs = port ? 17 : 21;
                if (chg) { var hl = UIStyle.MakeImage("Hl", pArea, UIStyle.WhiteSprite, new Color(120 / 255f, 160 / 255f, 1f, 0.09f)); UIKit.PlaceTL(hl.rectTransform, px - 4, y + (port ? 2 : 0), colW + 8, step - 1); }
                UIKit.Text(pArea, UIKit.Sys(UIData.PName[k]), fs, px, y, colW, 34).textWrappingMode = TextWrappingModes.NoWrap;
                UIKit.Text(pArea, val, fs, px, y, colW, 34, TextAlignmentOptions.TopRight).textWrappingMode = TextWrappingModes.NoWrap;
            }
        };
        // 装備を選ぶ前は、今着けている物と その力を 見せる(TK nowHTML)
        Action<PartyMember> showNow = m =>
        {
            for (int i = now.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(now.GetChild(i).gameObject);
            float w = (port ? W : rw) - 40, y = 0, isz = Mathf.Min(MenuList.IconSize, nowH - 2);
            foreach (var s in UIData.Slots)
            {
                m.Eq.TryGetValue(s, out var id);
                if (id == null) { Line(UIKit.Dim(UIData.SlotName[s] + "は 着けていない"), 19, 0, w); y += nowH; continue; }
                var ds = System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(EqDesc(id), "^[^　]*　", ""), "　装備:.*$", "");
                var ic = UIStyle.MakeImage("Icon", now, null, Color.white); ic.sprite = ItemIcon.Get(id); ic.enabled = ic.sprite != null; ic.raycastTarget = false; UIKit.PlaceTL(ic.rectTransform, 0, y + (nowH - isz) / 2, isz, isz);
                float nx = isz + 8, dx = w * 0.56f; Line(UIKit.Esc(p.ItemName(id)), 21, nx, dx - nx - 6); Line("<color=#cfe0ff>" + UIKit.Esc(ds) + "</color>", 17, dx, w - dx);
                y += nowH;
            }
            void Line(string t, float fs, float x, float lw)
            {
                var l = UIKit.Text(now, t, fs, x, y, lw, nowH, TextAlignmentOptions.Left); l.textWrappingMode = TextWrappingModes.NoWrap; l.enableAutoSizing = true; l.fontSizeMax = fs; l.fontSizeMin = 12;
            }
        };

        string keptMsg = null;
        while (true)
        {
            var m = p.Members[idx];
            drawParam(null, null); help.text = keptMsg ?? "〈装備〉で ひとつずつ 選ぶ。〈最強装備〉は 持ち物から いちばん 強い 物を 着ける。"; keptMsg = null; switched = false;
            smenu.SetItems(UIData.Slots.Select(s => SlotEntry(p, m, s, two)).ToList());
            imenu.EmptyText = ""; imenu.SetItems(new List<MenuEntry>()); showNow(m); now.gameObject.SetActive(true);
            var c = new Box<int>(-1);
            active = cmenu;
            var sel = UIKit.Select(cmenu, new[] { "装備", "最強装備", "全て外す" }.Select(t => new MenuEntry(t)).ToList(), c, new UIKit.SelectOpts { keep = true });
            // Q/E(PageUp/Down)でもメンバーを替える
            while (sel.MoveNext()) { int pd = UIKit.PageDelta(); if (pd != 0 && p.Members.Count > 1) switchMember(pd); yield return sel.Current; }
            active = null;
            if (switched) continue;
            if (c.v < 0) break;
            if (c.v == 1)
            {
                bool kept = false;
                foreach (var s in UIData.Slots)
                {
                    var b = BestFor(p, m, s); m.Eq.TryGetValue(s, out var cur); if (b == cur) continue;
                    // ★の武器は、黙って外さない
                    if (s == "w" && UIKit.EqStar(cur).Length > 0 && b != "holyImp" && b != "granzyme" && b != "perforin")
                    {
                        string key = m.Id + ":" + cur + ":" + b;
                        if (NoEq(key, false)) { kept = true; continue; }
                        double dv = Stat(b, "atk") - Stat(cur, "atk"); var a = new Box<int>(0);
                        yield return ChoiceService.AskRoutine(p.ItemName(cur) + "には ★の 性格が ある。\n" + p.ItemName(b) + "(攻撃力 " + (dv < 0 ? "" : "+") + dv + ")に 替えますか?", new[] { "★を のこす", "替える" }, 0, true, null, a);
                        if (a.v != 1) { NoEq(key, true); kept = true; continue; }   // 一度 断った 組は もう 聞かない
                    }
                    p.SetEquip(m, s, b);
                }
                UIKit.Se("equip"); PartyStore.Commit(); if (kept) keptMsg = "★の 武器は そのままに した。";
                continue;
            }
            if (c.v == 2) { foreach (var s in UIData.Slots) { m.Eq.TryGetValue(s, out var cur); if (cur != null) p.SetEquip(m, s, null); } UIKit.Se("equip"); PartyStore.Commit(); continue; }
            int si = 0;
            while (true)
            {
                Action<int> showCands = j =>
                {
                    var slot = UIData.Slots[j];
                    m.Eq.TryGetValue(slot, out var cur);
                    help.text = cur != null ? UIKit.Esc(EqDesc(cur)) : "";
                    now.gameObject.SetActive(false); imenu.EmptyText = "装備できる物が ない";
                    imenu.SetItems(EqCands(p, m, slot).Select(id => new MenuEntry(UIKit.Esc(p.ItemName(id)) + UIKit.EqStar(id), true, EqDiff(m, id), null, ItemIcon.Get(id))).ToList());
                };
                var s = new Box<int>(-1);
                yield return UIKit.Select(smenu, UIData.Slots.Select(x => SlotEntry(p, m, x, two)).ToList(), s,
                    new UIKit.SelectOpts { index = si, keep = true, onSel = showCands });
                if (s.v < 0) { imenu.SetItems(new List<MenuEntry>()); break; }
                si = s.v; var slot2 = UIData.Slots[s.v];
                var list = EqCands(p, m, slot2);
                var items = list.Select(id => new MenuEntry(UIKit.Esc(p.ItemName(id)) + UIKit.EqStar(id), true, EqDiff(m, id), null, ItemIcon.Get(id))).ToList();
                items.Add(new MenuEntry(UIKit.Dim("(外す)")));
                var pk = new Box<int>(-1);
                yield return UIKit.Select(imenu, items, pk, new UIKit.SelectOpts { tapOnce = false, onSel = j =>
                {
                    string id = j < list.Count ? list[j] : null;
                    drawParam(slot2, id); help.text = id != null ? UIKit.Esc(EqDesc(id)) : "";
                } });
                drawParam(null, null);
                if (pk.v < 0) continue;
                p.SetEquip(m, slot2, pk.v < list.Count ? list[pk.v] : null);
                UIKit.Se("equip"); PartyStore.Commit();
            }
        }
        UIKit.Destroy(st);
    }

    // ---------------- ステータス(TK statusScene: ←→↑↓・PageUp/Down でメンバー切替) ----------------
    static IEnumerator StatusScene(int mi)
    {
        var p = PartyStore.Current;
        int idx = mi;
        var st = UIKit.MenuStage("Status");
        var w = UIKit.Win(st, 0, 0, UIKit.SW, UIKit.SH, "Status");
        bool port = UILayout.Portrait; float W = UIKit.SW, H = UIKit.SH;
        RectTransform area = null;
        int pending = 0; bool close = false;
        Action draw = () =>
        {
            var m = p.Members[idx]; var d = p.D;
            if (area != null) UnityEngine.Object.Destroy(area.gameObject);
            area = UIStyle.NewRect("Area", w.transform); UIStyle.Stretch(area, 16, 12, 16, 12);
            d.Classes.TryGetValue(m.Id, out var cls);
            float bh = Mathf.Max(36, UILayout.Hit), bw = Mathf.Max(48, UILayout.Hit), ax = W - 32 - (port ? 0 : Mathf.Max(50, UILayout.Hit)) - bw * 2 - 8;
            var head = UIKit.Text(area, "<size=30>" + UIKit.Esc(p.Name(m)) + "</size>   <size=18><color=#c8d0e8>" + UIKit.Esc(cls?.Name ?? "") + "</color></size>" + (port ? "\n<size=17>" : "   ") +
                UIKit.Sys("「" + UIKit.Esc(cls?.Title ?? "") + "」"), 24, 0, port ? -4 : 0, (p.Members.Count > 1 ? ax : W - 90) - 8, port ? 70 : 46, TextAlignmentOptions.TopLeft);
            head.textWrappingMode = TextWrappingModes.NoWrap; head.lineSpacing = -20; head.overflowMode = TextOverflowModes.Ellipsis;
            if (p.Members.Count > 1)
            {
                UIKit.Button(area, "◀", ax, 0, bw, bh, () => pending = -1, 18);
                UIKit.Button(area, "▶", ax + bw + 8, 0, bw, bh, () => pending = 1, 18);
            }
            // 立ち絵(TK .stand 250×510、足元そろえ)。縦は 左上に 小さめに
            float top = Mathf.Max(port ? 72 : 54, UILayout.Hit + 10), sw0 = port ? W * 0.42f : 250, sh0 = port ? Mathf.Min(420, H * 0.46f) : H - 24 - top - 6;
            var stand = UIStyle.MakeImage("Stand", area, UIData.StandSprite(m.Id), Color.white);
            UIKit.PlaceTL(stand.rectTransform, 0, top, sw0, sh0);
            stand.preserveAspect = true; stand.enabled = stand.sprite != null;
            if (stand.sprite == null) UIKit.Face(area, m.Id, (sw0 - 128) / 2, top + (sh0 - 128) / 2, 128);

            float x1 = port ? sw0 + 14 : 272, y = top + 2, cwid = port ? W - 32 - x1 : 260;
            long nxt = m.Lv >= d.MaxLv ? -1 : BattleData.ExpTotal(m.Lv + 1) - m.Exp;
            void Line(string a, string b, float lx, float lw)
            {
                UIKit.Text(area, UIKit.Sys(a), 21, lx, y, lw, 34).textWrappingMode = TextWrappingModes.NoWrap;
                var vt = UIKit.Text(area, b, 21, lx + 50, y, lw - 50, 34, TextAlignmentOptions.TopRight);
                vt.textWrappingMode = TextWrappingModes.NoWrap; vt.overflowMode = TextOverflowModes.Ellipsis; vt.enableAutoSizing = true; vt.fontSizeMax = 21; vt.fontSizeMin = 13; y += 32;
            }
            Line("レベル", m.Lv.ToString(), x1, cwid);
            Line("経験値", m.Exp.ToString(), x1, cwid);
            Line("次のレベルまで", nxt < 0 ? "-" : nxt.ToString(), x1, cwid); y += 4;
            UIKit.Gauge.Make(area, "HP", true, x1, y, cwid).Set(m.Hp, p.Mhp(m)); y += 36;
            UIKit.Gauge.Make(area, "MP", false, x1, y, cwid).Set(m.Mp, p.Mmp(m)); y += 44;
            foreach (var k in new[] { "atk", "def", "int", "imm", "spd" }) Line(UIData.PName[k], Fmt(p.P(m, k)), x1, cwid);
            float x2 = port ? 0 : 560, w2 = port ? W - 32 : 224; y = port ? Mathf.Max(y, top + sh0) + 12 : top + 2;
            UIKit.Text(area, UIKit.Sys("装備"), 21, x2, y, w2, 34); y += 30;
            foreach (var s in UIData.Slots) { m.Eq.TryGetValue(s, out var id); Line(UIData.SlotName[s], id != null ? UIKit.Esc(p.ItemName(id)) + UIKit.EqStar(id) : "-", x2, w2); }
            y += 10;
            UIKit.Text(area, UIKit.Sys("おぼえた技"), 21, x2, y, w2, 34); y += 30;
            var names = p.KnownSpells(m).Where(x => d.Spells.ContainsKey(x)).Select(x => d.Spells[x].Name)
                .Concat(p.KnownSkills(m).Where(x => d.Skills.ContainsKey(x)).Select(x => d.Skills[x].Name)).ToList();
            var kt = UIKit.Text(area, names.Count > 0 ? UIKit.Esc(string.Join("、", names)) : "なし", 18, x2, y, w2, H - 24 - y);
            kt.enableAutoSizing = true; kt.fontSizeMax = 18; kt.fontSizeMin = 12;
        };
        draw();
        var tap = w.gameObject.AddComponent<TapCatcher>(); tap.onTap = () => close = true;
        int open = Time.frameCount;
        while (true)
        {
            yield return null;
            if (Time.frameCount == open) continue;
            int n = p.Members.Count;
            var mv = WorldInput.MoveRepeat;
            int d = pending; pending = 0;
            if (d == 0) d = UIKit.PageDelta();
            if (d == 0 && (mv.x > 0 || mv.y < 0)) d = 1;
            if (d == 0 && (mv.x < 0 || mv.y > 0)) d = -1;
            if (d != 0 && n > 1) { idx = (idx + d + n) % n; UIKit.Se("cursor"); draw(); continue; }
            if (WorldInput.ConfirmDown || WorldInput.CancelDown || close) { UIKit.Se("cancel"); WorldInput.Consume(); break; }
        }
        UIKit.Destroy(st);
    }
}
