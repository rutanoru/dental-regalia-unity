using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DentalRegalia.Battle;
using TMPro;
using UnityEngine;

// TK menu.js の アイテム・スキル(フィールドで使う)
public static partial class GameMenu
{
    static readonly string[] FieldKinds = { "heal", "mp", "elixir", "cure", "revive", "seed", "warp", "escape", "repel" };
    static bool FieldUsable(ItemDef it) => it != null && FieldKinds.Contains(it.Kind);

    /// <summary>依頼の 礼の 品の ひとこと(TK nakama.js の eq / eq2 の note。性能の 説明の 後に 付く)。</summary>
    static readonly Dictionary<string, string> EqNote = new Dictionary<string, string> {
        { "s2Knife", "見習いタクが ひとりで 打った 一本目" },
        { "s2Lamp", "渡した人の 字が 底に 彫ってある" },
        { "s2Button", "取りもどした ボタンを つないだもの" },
        { "s2Apron", "パン屋の 母ゆずり。粉も ゼリーも はじく" },
        { "s2Hood", "カヤの おばあちゃんが 編んだ" },
        { "s2Saddle", "ラクダの 歯形つき。蛇も よけて 通る" },
        { "s2Board", "雪の中で 三十年。まだ 割れない" },
        { "s2Sling", "ロルフの 妻が 縫った。よだれの 跡つき" },
        { "s2Chisel", "柄に 毛糸が 巻いて ある" },
        { "s2Coin", "向こう岸で 受けとった 最初の 一枚" },
        { "s2Shell", "内がわが まだ ほんのり 温かい" },
        { "s2Lid", "最後の ひと晩を ともした つぼの" },
    };

    /// <summary>TK eqDesc: 「武器　攻撃力+4　装備:アリア・リン…」</summary>
    internal static string EqDesc(string id)
    {
        var p = PartyStore.Current; var d = p.D;
        if (!d.Equips.TryGetValue(id, out var e)) return "";
        var parts = new List<string>();
        foreach (var k in new[] { "atk", "def", "int", "imm" }) if (e.Stats.TryGetValue(k, out var v) && v != 0) parts.Add(UIData.PName[k] + "+" + v);
        var who = new List<string>();
        foreach (var c in new[] { "hero", "rin", "ganz", "salt", "nox", "masha" })   // core.js CHAR_IDS
            if (d.EqLetter.TryGetValue(c, out var l) && !string.IsNullOrEmpty(l) && (e.Eq ?? "").Contains(l) && (c == "hero" || p.Members.Any(m => m.Id == c)))
                who.Add(c == "hero" ? GameFlow.HeroName : (d.MemberNames.TryGetValue(c, out var n) && n != null ? n : c));
        return (UIData.SlotName.TryGetValue(e.Slot ?? "", out var sn) ? sn : "") + "　" + string.Join(" ", parts) + "　装備:" + (who.Count > 0 ? string.Join("・", who) : "今の 仲間には いない") + (EqNote.TryGetValue(id, out var note) ? "　" + note : "");
    }

    /// <summary>TK healPrev: 使うとどうなるか。pw2 は幅のある回復の上。</summary>
    static string HealPrev(PartyMember m, string kind, int pw, double ratio, int pw2)
    {
        var p = PartyStore.Current; int mh = p.Mhp(m), mm = p.Mmp(m);
        string To(int v, int mx) => pw2 > 0 && pw2 != pw && v + pw < mx ? v + " → " + Math.Min(mx, v + pw) + "〜" + Math.Min(mx, v + pw2) : v + " → " + Math.Min(mx, v + pw);
        switch (kind)
        {
            case "heal": return m.Hp <= 0 ? UIKit.Dim("たおれている") : m.Hp >= mh ? UIKit.Dim("HP まんたん") : "HP " + To(m.Hp, mh);
            case "mp": return m.Hp <= 0 ? UIKit.Dim("たおれている") : m.Mp >= mm ? UIKit.Dim("MP まんたん") : "MP " + To(m.Mp, mm);
            case "elixir": return m.Hp <= 0 ? UIKit.Dim("たおれている") : "HP・MP 全回復";
            case "revive": return m.Hp > 0 ? UIKit.Dim("元気") : "HP 0 → " + Math.Max(1, (int)Math.Round(mh * (ratio > 0 ? ratio : 1), MidpointRounding.AwayFromZero));
        }
        return "";
    }

    /// <summary>対象を選ぶ窓。横は右側、縦持ちは一覧の上に重ねて幅いっぱい。</summary>
    static UnityEngine.UI.Image ActorWin(RectTransform st, float y)
    {
        float w = UILayout.Portrait ? UIKit.SW : 480;
        return UIKit.Win(st, UIKit.SW - w, y, w, UIKit.SH - y, "Actor", true);
    }

    /// <summary>TK KEY_DESC</summary>
    static string KeyDesc(string k) => k.Contains("聖冠") ? "世界の封印を支える 八つの聖冠のひとつ。" : k == "ミラの手紙" ? "白百合の封蝋が押された手紙。" : "";

    internal static string ItemDesc(string id)
    {
        var d = PartyStore.Data;
        if (d.Items.TryGetValue(id, out var it) && !string.IsNullOrEmpty(it.Desc)) return it.Desc;
        return EqDesc(id);
    }

    // ---------------- アイテム ----------------
    static IEnumerator ItemScene()
    {
        var st = UIKit.MenuStage("Item");
        float hh = UIKit.HelpH; var help = UIKit.HelpWin(st, 0, 0, UIKit.SW, hh);
        float ch = Mathf.Max(48f, UILayout.Hit) + 16, ly = hh + ch;
        var cat = UIKit.Win(st, 0, hh, UIKit.SW, ch, "Category");
        var lw = UIKit.Win(st, 0, ly, UIKit.SW, UIKit.SH - ly, "List");
        var cmenu = MenuList.Create(UIKit.Body(cat, 12, 8, 12, 8), 4, 46f, 24f);
        var lmenu = MenuList.Create(UIKit.Body(lw, 12, 10, 12, 10), UILayout.Portrait ? 1 : 2, 40f, 24f);
        lmenu.EmptyText = "なにも ない";
        var cats = new[] { "アイテム", "武器", "防具", "だいじなもの" }.Select(t => new MenuEntry(t)).ToList();
        int ci = s_catAt;
        while (true)
        {
            help.text = "";
            lmenu.SetItems(new List<MenuEntry>());
            var c = new Box<int>(-1);
            yield return UIKit.Select(cmenu, cats, c, new UIKit.SelectOpts { index = ci, keep = true });
            if (c.v < 0) break;
            s_catAt = ci = c.v;
            while (true)
            {
                var p = PartyStore.Current; var d = p.D;
                List<string> ids;
                if (ci == 0) ids = p.Items.Keys.Where(id => d.Items.ContainsKey(id)).ToList();
                else if (ci == 1 || ci == 2) ids = p.Equips.Keys.Where(id => d.Equips.TryGetValue(id, out var e) && ((ci == 1) == (e.Slot == "w"))).ToList();
                else ids = p.Keys.ToList();
                int cat2 = ci;
                var items = ids.Select(id => cat2 == 3 ? new MenuEntry(UIKit.Esc(id), icon: ItemIcon.Get("#key"))
                    : new MenuEntry(UIKit.Esc(p.ItemName(id)), cat2 == 0 && FieldUsable(d.Items[id]), "×" + (cat2 == 0 ? p.ItemCount(id) : p.EquipCount(id)), null, ItemIcon.Get(id))).ToList();
                var s = new Box<int>(-1);
                yield return UIKit.Select(lmenu, items, s, new UIKit.SelectOpts { index = Mathf.Clamp(s_itemAt[cat2], 0, Mathf.Max(0, ids.Count - 1)), tapOnce = false,
                    onSel = j => { if (j >= 0 && j < ids.Count) s_itemAt[cat2] = j; if (j >= 0 && j < ids.Count) help.text = UIKit.Esc(cat2 == 3 ? KeyDesc(ids[j]) : ItemDesc(ids[j])); } });
                if (s.v < 0) break;
                yield return UseItemField(st, ly, ids[s.v], d.Items[ids[s.v]]);
                if (s_close) break;
            }
            if (s_close) break;
        }
        UIKit.Destroy(st);
    }

    /// <summary>TK useItemField</summary>
    static IEnumerator UseItemField(RectTransform st, float top, string id, ItemDef it)
    {
        var p = PartyStore.Current;
        if (it.Kind == "warp")
        {
            var t = new Box<string>(null);
            yield return WarpMenu(t);
            if (t.v != null) { PartyStore.AddItem(id, -1); var dest = t.v; s_after = () => RunWarp(dest); s_close = true; }
            yield break;
        }
        if (it.Kind == "escape")
        {
            if (!IsInDungeon()) { UIKit.Se("buzzer"); UIKit.Toast("ダンジョンの中でしか使えない"); yield break; }
            PartyStore.AddItem(id, -1); s_after = RunEscape; s_close = true; yield break;
        }
        if (it.Kind == "repel") { PartyStore.AddItem(id, -1); p.Repel = 120; PartyStore.Commit(); UIKit.Se("magic"); UIKit.Toast("せいすいを ふりまいた"); yield break; }

        var aw = ActorWin(st, top);
        var ml = MemberMenu(aw, true, true, 12, () => UIKit.Esc(p.ItemName(id)) + " のこり " + p.ItemCount(id),
            m => HealPrev(m, it.Kind, (int)Math.Min(9999, it.Pw ?? 0), it.Ratio ?? 0, 0));
        int idx = 0;
        while (p.ItemCount(id) > 0)
        {
            var t = new Box<int>(-1);
            yield return PickMember(ml, t, idx);
            if (t.v < 0) break;
            idx = t.v;
            var m = p.Members[t.v]; bool ok = true;
            int mh = p.Mhp(m), mm = p.Mmp(m);
            switch (it.Kind)
            {
                case "heal": if (m.Hp <= 0 || m.Hp >= mh) ok = false; else m.Hp = Math.Min(mh, m.Hp + ((it.Pw ?? 0) >= 9999 ? mh : (int)(it.Pw ?? 0))); break;
                case "mp": if (m.Hp <= 0 || m.Mp >= mm) ok = false; else m.Mp = Math.Min(mm, m.Mp + (int)(it.Pw ?? 0)); break;
                case "elixir": if (m.Hp <= 0) ok = false; else { m.Hp = mh; m.Mp = mm; } break;
                case "cure":
                    ok = it.Cure != null && it.Cure.Any(x => m.St.Has(x));
                    if (it.Cure != null) foreach (var x in it.Cure) m.St.Remove(x);
                    break;
                case "revive": if (m.Hp > 0) ok = false; else { m.Hp = Math.Max(1, (int)Math.Round(mh * (it.Ratio ?? 0), MidpointRounding.AwayFromZero)); m.St.Clear(); } break;
                case "seed":
                    {
                        var k = it.Stat ?? "";
                        int v = k == "hp" ? UIKit.Rint(4, 8) : k == "mp" ? UIKit.Rint(2, 5) : UIKit.Rint(1, 3);
                        m.Seed.TryGetValue(k, out var cur); m.Seed[k] = cur + v;
                        if (k == "hp") m.Hp += v;
                        if (k == "mp") m.Mp += v;
                        UIKit.Toast(p.Name(m) + "の " + (UIData.PName.TryGetValue(k, out var pn) ? pn : k) + "が " + v + " 上がった!");
                        break;
                    }
            }
            if (!ok) { UIKit.Se("buzzer"); continue; }
            UIKit.Se(it.Kind == "seed" ? "lvl" : "heal");
            PartyStore.AddItem(id, -1);
            RefreshMembers(ml);
        }
        UIKit.Destroy(aw);
    }

    static bool IsInDungeon() { try { return InDungeon != null && InDungeon(); } catch (Exception e) { Debug.LogException(e); return false; } }
    static IEnumerator RunWarp(string dest) { UIKit.Se("escape"); try { WarpTo?.Invoke(dest); } catch (Exception e) { Debug.LogException(e); } yield break; }
    static IEnumerator RunEscape() { UIKit.Se("escape"); try { EscapeDungeon?.Invoke(); } catch (Exception e) { Debug.LogException(e); } yield break; }

    /// <summary>TK warpMenu: 行き先を選ぶ。使えなければ r.v = null。</summary>
    static IEnumerator WarpMenu(Box<string> r)
    {
        r.v = null;
        IList<KeyValuePair<string, string>> opts = null;
        if (!IsInDungeon()) { try { opts = WarpTargets?.Invoke(); } catch (Exception e) { Debug.LogException(e); } }
        if (opts == null || opts.Count == 0) { UIKit.Se("buzzer"); UIKit.Toast("ここでは 使えない"); yield break; }
        var st = UIKit.Stage(UIRoot.Instance.OverlayLayer, "Warp"); UIModal.Track(st);
        float h = Mathf.Min(UIKit.SH - 80, 30 + 40 + opts.Count * Mathf.Max(40, UILayout.Hit) + 24), wx = UILayout.Portrait ? 8 : 200;
        var w = UIKit.Win(st, wx, 40, UIKit.SW - wx * 2, h, "WarpList");
        UIKit.Text(w.transform, "どこへ 飛びますか?", 22, 16, 12, UIKit.SW - wx * 2 - 32, 30, TextAlignmentOptions.TopLeft, UIStyle.TitleColor);
        var area = UIStyle.NewRect("Area", w.transform); UIStyle.Stretch(area, 12, 12, 12, 48);
        var ml = MenuList.Create(area, 1, 40f, 24f);
        var c = new Box<int>(-1);
        yield return UIKit.Select(ml, opts.Select(o => new MenuEntry(UIKit.Esc(o.Key))).ToList(), c);
        UIKit.Destroy(st);
        r.v = c.v < 0 ? null : opts[c.v].Value;
    }

    // ---------------- スキル ----------------
    static IEnumerator SkillScene(int mi)
    {
        var st = UIKit.MenuStage("Skill");
        var help = UIKit.HelpWin(st, 0, 0, UIKit.SW, 72);
        var top = UIKit.Win(st, 0, 72, UIKit.SW, 120, "Top");
        var lw = UIKit.Win(st, 0, 192, UIKit.SW, UIKit.SH - 192, "List");
        var lmenu = MenuList.Create(UIKit.Body(lw, 12, 10, 12, 10), UILayout.Portrait ? 1 : 2, 40f, 24f);
        lmenu.EmptyText = "おぼえている技は ない";
        var p = PartyStore.Current; var d = p.D;
        var m = p.Members[mi];
        RectTransform topArea = null;
        Action drawTop = () =>
        {
            if (topArea != null) UnityEngine.Object.Destroy(topArea.gameObject);
            topArea = UIStyle.NewRect("Row", top.transform); UIStyle.Stretch(topArea, 12, 3, 12, 3);
            MemberRow.Build(topArea, m, UIKit.SW - 24, false, false);
        };
        drawTop();
        s_skillAt.TryGetValue(m.Id, out int li);
        while (true)
        {
            var ids = p.KnownSpells(m).Where(id => d.Spells.ContainsKey(id)).Select(id => d.Spells[id])
                .Concat(p.KnownSkills(m).Where(id => d.Skills.ContainsKey(id)).Select(id => d.Skills[id])).ToList();
            var items = ids.Select(a => new MenuEntry(
                (a.IsSpell ? "<size=15><mark=#5060c0ff> 魔 </mark></size> " : "<size=15><mark=#a06030ff> 技 </mark></size> ") + UIKit.Esc(a.Name),
                a.IsSpell && (a.Field || a.FieldOnly) && m.Mp >= a.Mp && m.Hp > 0, "MP " + a.Mp)).ToList();
            var s = new Box<int>(-1);
            yield return UIKit.Select(lmenu, items, s, new UIKit.SelectOpts { index = li, tapOnce = false,
                onSel = j => { if (j >= 0 && j < ids.Count) help.text = UIKit.Esc(ids[j].Desc ?? ""); } });
            if (s.v < 0) break;
            s_skillAt[m.Id] = li = s.v;
            var sp = ids[s.v];
            if (sp.Kind == "warp")
            {
                var t = new Box<string>(null);
                yield return WarpMenu(t);
                if (t.v != null) { m.Mp -= sp.Mp; PartyStore.Commit(); var dest = t.v; s_after = () => RunWarp(dest); s_close = true; break; }
                continue;
            }
            if (sp.Kind == "escape")
            {
                if (!IsInDungeon()) { UIKit.Se("buzzer"); UIKit.Toast("ダンジョンの中でしか使えない"); continue; }
                m.Mp -= sp.Mp; PartyStore.Commit(); s_after = RunEscape; s_close = true; break;
            }
            var aw = ActorWin(st, 192);
            double ik = 1 + p.P(m, "int") / 600.0, q0 = sp.Pw != null && sp.Pw.Length > 0 ? sp.Pw[0] : 0, q1 = sp.Pw != null && sp.Pw.Length > 1 ? sp.Pw[1] : q0;
            if (sp.Tgt == "allies") ik = 1;   // 全員の 回復は 知力の 幅が つかない(下の 計算と 同じ)
            int pv = q0 >= 999 ? 9999 : (int)Math.Round(q0 * ik, MidpointRounding.AwayFromZero), pv2 = q0 >= 999 ? 0 : (int)Math.Round(q1 * ik, MidpointRounding.AwayFromZero);
            var ml = MemberMenu(aw, true, true, 12, () => UIKit.Esc(sp.Name) + " MP " + sp.Mp + "(のこり " + m.Mp + ")", x => HealPrev(x, sp.Tgt == "allies" ? "heal" : sp.Kind, pv, sp.Ratio ?? 0, pv2));
            int idx = 0;
            while (m.Mp >= sp.Mp)
            {
                double pw0 = sp.Pw != null && sp.Pw.Length > 0 ? sp.Pw[0] : 0, pw1 = sp.Pw != null && sp.Pw.Length > 1 ? sp.Pw[1] : pw0;
                if (sp.Tgt == "allies")
                {
                    var c = new Box<int>(1);
                    yield return ChoiceService.AskRoutine(sp.Name + "を 使いますか?", new[] { "使う", "やめる" }, 1, true, null, c);
                    if (c.v != 0) break;
                    foreach (var a in p.Members) if (a.Hp > 0) a.Hp = Math.Min(p.Mhp(a), a.Hp + (pw0 >= 999 ? p.Mhp(a) : UIKit.Rint((int)pw0, (int)pw1)));
                    m.Mp -= sp.Mp; UIKit.Se("heal"); PartyStore.Commit(); drawTop(); RefreshMembers(ml);
                    break;
                }
                var t = new Box<int>(-1);
                yield return PickMember(ml, t, idx);
                if (t.v < 0) break;
                idx = t.v;
                var tg = p.Members[t.v]; bool ok = true;
                if (sp.Kind == "heal")
                {
                    int mh = p.Mhp(tg);
                    if (tg.Hp <= 0 || tg.Hp >= mh) ok = false;
                    else tg.Hp = Math.Min(mh, tg.Hp + (pw0 >= 999 ? mh : (int)Math.Round(UIKit.Rint((int)pw0, (int)pw1) * (1 + p.P(m, "int") / 600.0), MidpointRounding.AwayFromZero)));
                }
                else if (sp.Kind == "cure")
                {
                    ok = sp.Cure != null && sp.Cure.Any(x => tg.St.Has(x));
                    if (sp.Cure != null) foreach (var x in sp.Cure) tg.St.Remove(x);
                }
                else if (sp.Kind == "revive")
                {
                    if (tg.Hp > 0) ok = false;
                    else if (UnityEngine.Random.value < (sp.Rate ?? 1)) tg.Hp = Math.Max(1, (int)Math.Round(p.Mhp(tg) * (sp.Ratio ?? 0), MidpointRounding.AwayFromZero));
                    else { m.Mp -= sp.Mp; PartyStore.Commit(); UIKit.Toast("しかし 生き返らなかった……"); UIKit.Se("buzzer"); drawTop(); continue; }
                }
                else ok = false;
                if (!ok) { UIKit.Se("buzzer"); continue; }
                m.Mp -= sp.Mp; UIKit.Se("heal"); PartyStore.Commit(); drawTop(); RefreshMembers(ml);
            }
            UIKit.Destroy(aw);
        }
        UIKit.Destroy(st);
    }
}
