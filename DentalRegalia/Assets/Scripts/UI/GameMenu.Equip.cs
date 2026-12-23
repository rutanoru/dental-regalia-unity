using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DentalRegalia.Battle;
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
        return UIKit.Sys(UIData.SlotName[s]) + "<pos=70>" + (id != null ? UIKit.Esc(p.ItemName(id)) : UIKit.Dim("なし"));
    }

    // ---------------- 装備 ----------------
    static IEnumerator EquipScene(int mi)
    {
        var p = PartyStore.Current;
        int idx = mi;
        var st = UIKit.MenuStage("Equip");
        var help = UIKit.HelpWin(st, 0, 0, UIKit.SW, 72);
        var pw = UIKit.Win(st, 0, 72, 312, UIKit.SH - 72, "Param");
        var cw = UIKit.Win(st, 312, 72, UIKit.SW - 312, 64, "Cmd");
        var sw = UIKit.Win(st, 312, 136, UIKit.SW - 312, 196, "Slots");
        var iw = UIKit.Win(st, 312, 332, UIKit.SW - 312, UIKit.SH - 332, "Cands");
        var cmenu = MenuList.Create(UIKit.Body(cw, 12, 8, 12, 8), 3, 46f, 24f);
        var smenu = MenuList.Create(UIKit.Body(sw, 12, 10, 12, 10), 1, 42f, 24f);
        var imenu = MenuList.Create(UIKit.Body(iw, 12, 10, 12, 10), 2, 40f, 24f);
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
            UIKit.Text(pArea, UIKit.Esc(p.Name(m)), 24, 108, 4, 172, 32).textWrappingMode = TextWrappingModes.NoWrap;
            string cls = p.D.Classes.TryGetValue(m.Id, out var c) ? c.Name : "";
            UIKit.Text(pArea, "<color=#c8d0e8>" + UIKit.Esc(cls) + " Lv" + m.Lv + "</color>", 18, 108, 38, 172, 26).textWrappingMode = TextWrappingModes.NoWrap;
            if (testSlot == null && p.Members.Count > 1)
            {
                UIKit.Button(pArea, "◀", 108, 66, 44, 30, () => switchMember(-1), 18);
                UIKit.Button(pArea, "▶", 160, 66, 44, 30, () => switchMember(1), 18);
            }
            float y = 108;
            foreach (var k in ParamKeys)
            {
                double v = Param(p, m, k);
                string line = UIKit.Sys(UIData.PName[k]);
                string val = Fmt(v);
                if (testSlot != null)
                {
                    m.Eq.TryGetValue(testSlot, out var save); m.Eq[testSlot] = testId;
                    double nv = Param(p, m, k); m.Eq[testSlot] = save;
                    string ns = nv > v ? UIKit.Up(Fmt(nv)) : nv < v ? UIKit.Down(Fmt(nv)) : Fmt(nv);
                    val += " " + UIKit.Sys("→") + " " + ns;
                }
                UIKit.Text(pArea, line, 21, 0, y, 140, 32);
                UIKit.Text(pArea, val, 21, 110, y, 170, 32, TextAlignmentOptions.TopRight);
                y += 33;
            }
        };

        while (true)
        {
            var m = p.Members[idx];
            drawParam(null, null); help.text = ""; switched = false;
            smenu.SetItems(UIData.Slots.Select(s => new MenuEntry(SlotRow(p, m, s))).ToList());
            imenu.SetItems(new List<MenuEntry>());
            var c = new Box<int>(-1);
            active = cmenu;
            var sel = UIKit.Select(cmenu, new[] { "装備", "最強装備", "全て外す" }.Select(t => new MenuEntry(t)).ToList(), c, new UIKit.SelectOpts { keep = true });
            // Q/E(PageUp/Down)でもメンバーを替える
            while (sel.MoveNext()) { int pd = UIKit.PageDelta(); if (pd != 0 && p.Members.Count > 1) switchMember(pd); yield return sel.Current; }
            active = null;
            if (switched) continue;
            if (c.v < 0) break;
            if (c.v == 1) { foreach (var s in UIData.Slots) { var b = BestFor(p, m, s); m.Eq.TryGetValue(s, out var cur); if (b != cur) p.SetEquip(m, s, b); } UIKit.Se("equip"); PartyStore.Commit(); continue; }
            if (c.v == 2) { foreach (var s in UIData.Slots) { m.Eq.TryGetValue(s, out var cur); if (cur != null) p.SetEquip(m, s, null); } UIKit.Se("equip"); PartyStore.Commit(); continue; }
            int si = 0;
            while (true)
            {
                Action<int> showCands = j =>
                {
                    var slot = UIData.Slots[j];
                    m.Eq.TryGetValue(slot, out var cur);
                    help.text = cur != null ? UIKit.Esc(EqDesc(cur)) : "";
                    var cands = p.Equips.Keys.Where(id => p.D.Equips.TryGetValue(id, out var e) && e.Slot == slot && p.CanEquip(m, id)).ToList();
                    imenu.EmptyText = "装備できる物が ない";
                    imenu.SetItems(cands.Select(id => new MenuEntry(UIKit.Esc(p.ItemName(id)), true, "×" + p.EquipCount(id))).ToList());
                };
                var s = new Box<int>(-1);
                yield return UIKit.Select(smenu, UIData.Slots.Select(x => new MenuEntry(SlotRow(p, m, x))).ToList(), s,
                    new UIKit.SelectOpts { index = si, keep = true, onSel = showCands });
                if (s.v < 0) { imenu.SetItems(new List<MenuEntry>()); break; }
                si = s.v; var slot2 = UIData.Slots[s.v];
                var list = p.Equips.Keys.Where(id => p.D.Equips.TryGetValue(id, out var e) && e.Slot == slot2 && p.CanEquip(m, id)).ToList();
                var items = list.Select(id => new MenuEntry(UIKit.Esc(p.ItemName(id)), true, "×" + p.EquipCount(id))).ToList();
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
        RectTransform area = null;
        int pending = 0; bool close = false;
        Action draw = () =>
        {
            var m = p.Members[idx]; var d = p.D;
            if (area != null) UnityEngine.Object.Destroy(area.gameObject);
            area = UIStyle.NewRect("Area", w.transform); UIStyle.Stretch(area, 16, 12, 16, 12);
            d.Classes.TryGetValue(m.Id, out var cls);
            var head = UIKit.Text(area, "<size=30>" + UIKit.Esc(p.Name(m)) + "</size>   <size=18><color=#c8d0e8>" + UIKit.Esc(cls?.Name ?? "") + "</color></size>   " +
                UIKit.Sys("「" + UIKit.Esc(cls?.Title ?? "") + "」"), 24, 0, 0, 640, 44, TextAlignmentOptions.BottomLeft);
            head.textWrappingMode = TextWrappingModes.NoWrap;
            if (p.Members.Count > 1)
            {
                UIKit.Button(area, "◀", 640, 8, 44, 32, () => pending = -1, 18);
                UIKit.Button(area, "▶", 692, 8, 44, 32, () => pending = 1, 18);
            }
            // 立ち絵(TK .stand 250×510、足元そろえ)
            var stand = UIStyle.MakeImage("Stand", area, UIData.StandSprite(m.Id), Color.white);
            UIKit.PlaceTL(stand.rectTransform, 0, 54, 250, 530);
            stand.preserveAspect = true; stand.enabled = stand.sprite != null;
            if (stand.sprite == null) { var f = UIKit.Face(area, m.Id, 61, 200, 128); }

            float x1 = 272, y = 56;
            long nxt = m.Lv >= d.MaxLv ? -1 : BattleData.ExpTotal(m.Lv + 1) - m.Exp;
            UIKit.Text(area, UIKit.Sys("レベル") + " " + m.Lv, 21, x1, y, 260, 30); y += 30;
            UIKit.Text(area, UIKit.Sys("経験値") + " " + m.Exp, 21, x1, y, 260, 30); y += 30;
            UIKit.Text(area, UIKit.Sys("次のレベルまで") + " " + (nxt < 0 ? "-" : nxt.ToString()), 21, x1, y, 260, 30); y += 34;
            UIKit.Gauge.Make(area, "HP", true, x1, y, 260).Set(m.Hp, p.Mhp(m)); y += 36;
            UIKit.Gauge.Make(area, "MP", false, x1, y, 260).Set(m.Mp, p.Mmp(m)); y += 46;
            foreach (var k in new[] { "atk", "def", "int", "imm", "spd" })
            {
                UIKit.Text(area, UIKit.Sys(UIData.PName[k]), 21, x1, y, 160, 32);
                UIKit.Text(area, Fmt(p.P(m, k)), 21, x1 + 100, y, 160, 32, TextAlignmentOptions.TopRight);
                y += 32;
            }
            float x2 = 560; y = 56;
            UIKit.Text(area, UIKit.Sys("装備"), 21, x2, y, 224, 30); y += 30;
            foreach (var s in UIData.Slots)
            {
                m.Eq.TryGetValue(s, out var id);
                UIKit.Text(area, UIKit.Sys(UIData.SlotName[s]), 21, x2, y, 70, 32);
                var t = UIKit.Text(area, id != null ? UIKit.Esc(p.ItemName(id)) : "-", 21, x2 + 50, y, 174, 34, TextAlignmentOptions.TopRight);
                t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Ellipsis;
                y += 32;
            }
            y += 14;
            UIKit.Text(area, UIKit.Sys("おぼえた技"), 21, x2, y, 224, 30); y += 30;
            var names = p.KnownSpells(m).Where(x => d.Spells.ContainsKey(x)).Select(x => d.Spells[x].Name)
                .Concat(p.KnownSkills(m).Where(x => d.Skills.ContainsKey(x)).Select(x => d.Skills[x].Name)).ToList();
            UIKit.Text(area, names.Count > 0 ? UIKit.Esc(string.Join("、", names)) : "なし", 18, x2, y, 224, 600 - y);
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
