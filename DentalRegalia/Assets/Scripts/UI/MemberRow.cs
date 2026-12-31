using System.Linq;
using DentalRegalia.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// TK menu.js memberRow: 顔96・名前と職業・Lv と次まで・状態異常・HP/MP ゲージ。
/// MenuList の RowDecorator から行の中に作る。
/// </summary>
public static class MemberRow
{
    public const float Height = 114f;

    /// <summary>行の高さ: 4人までは114。多い時は、入りきるように詰める(最小84。残りは送る)。</summary>
    public static float RowHeight(int count, float room) => count <= 4 ? Mathf.Min(Height, Mathf.Max(96f, room / Mathf.Max(1, count))) : Mathf.Clamp(Mathf.Floor(room / count), 84f, Height);

    /// <summary>
    /// 行の領域 area に m の行を作る。width はその行の幅(ゲージの位置を決める)、h は行の高さ。
    /// note=使うとどうなるか(TK .mpv。Lv の行の代わりに出す)。reserve=控え(5人目から)の札。
    /// </summary>
    public static void Build(RectTransform area, PartyMember m, float width, bool noExp = false, bool compact = false, float h = Height, string note = null, bool reserve = false)
    {
        var p = PartyStore.Current; var d = p.D;
        bool dead = m.Hp <= 0;
        if (width < 520) compact = true;
        float fs = Mathf.Min(96, h - 10), gw = compact ? Mathf.Clamp(width * 0.36f, 140, 176) : 190, k = h >= 104 ? 36 : 32;
        float top = (h - 80) * 0.5f;
        var face = UIKit.Face(area, m.Id, 8, (h - fs) * 0.5f, fs);
        if (dead) face.color = new Color(0.35f, 0.35f, 0.35f, 1f);   // .mitem.dead .fc: grayscale + brightness .6

        string cls = d.Classes.TryGetValue(m.Id, out var c) && c.Name != null ? c.Name : "";
        float cx = 8 + fs + 12, cw = Mathf.Max(60, width - cx - gw - 20);
        var name = UIKit.Text(area, UIKit.Esc(MenuBridge.DisplayName(m.Id, p.Name(m))) + (compact || cls == "" ? "" : "<size=18><color=#c8d0e8>  " + UIKit.Esc(cls) + "</color></size>")
            + (reserve ? " <size=15><color=#ffd9a0>控え</color></size>" : ""), 24, cx, top - 2, cw, 40);   // 行の高さ(MPLUS は 1.485em)より 低いと Ellipsis で 消える
        name.textWrappingMode = TextWrappingModes.NoWrap; name.overflowMode = TextOverflowModes.Ellipsis;
        name.enableAutoSizing = true; name.fontSizeMax = 24; name.fontSizeMin = 15;

        string lv = UIKit.Sys("Lv") + " " + m.Lv;
        if (!noExp)
        {
            long nxt = m.Lv >= d.MaxLv ? 0 : BattleData.ExpTotal(m.Lv + 1) - m.Exp;
            lv += (compact ? "\n<size=17>" : "  ") + UIKit.Sys("次まで") + " " + nxt + (compact ? "</size>" : "");
        }
        var sts = string.Join(" ", m.St.Active.Select(x => UIData.StName.TryGetValue(x, out var n) ? n : x));
        if (sts.Length > 0) lv += (noExp || !compact ? "  " : " ") + "<size=18><color=#ffb060>" + sts + "</color></size>";
        if (!string.IsNullOrEmpty(note)) lv = "<size=18><color=#8fffa0>" + note + "</color></size>" + (sts.Length > 0 ? " <size=16><color=#ffb060>" + sts + "</color></size>" : "");
        var lvT = UIKit.Text(area, lv, 20, cx, top + 34, cw + 6, 52);
        lvT.textWrappingMode = TextWrappingModes.NoWrap; lvT.enableAutoSizing = true; lvT.fontSizeMax = 20; lvT.fontSizeMin = 13; lvT.lineSpacing = -6;

        float gx = width - gw - 10;
        var hp = UIKit.Gauge.Make(area, "HP", true, gx, top + 6, gw); hp.Set(m.Hp, p.Mhp(m));
        var mp = UIKit.Gauge.Make(area, "MP", false, gx, top + 6 + k, gw); mp.Set(m.Mp, p.Mmp(m));
    }
}
