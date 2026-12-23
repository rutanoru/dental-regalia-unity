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

    /// <summary>行の領域 area に m の行を作る。width はその行の幅(ゲージの位置を決める)。</summary>
    public static void Build(RectTransform area, PartyMember m, float width, bool noExp = false, bool compact = false)
    {
        var p = PartyStore.Current; var d = p.D;
        bool dead = m.Hp <= 0;
        float gw = compact ? 172 : 190;
        float top = (Height - 96) * 0.5f;
        var face = UIKit.Face(area, m.Id, 10, top, 96);
        if (dead) face.color = new Color(0.35f, 0.35f, 0.35f, 1f);   // .mitem.dead .fc: grayscale + brightness .6

        string cls = d.Classes.TryGetValue(m.Id, out var c) && c.Name != null ? c.Name : "";
        float cx = 122, cw = compact ? width - 122 - gw - 22 : 210;
        var name = UIKit.Text(area, UIKit.Esc(MenuBridge.DisplayName(m.Id, p.Name(m))) + (compact || cls == "" ? "" : "<size=18><color=#c8d0e8>  " + UIKit.Esc(cls) + "</color></size>"),
            24, cx, top + 6, cw + (compact ? 0 : 60), 40);   // 行の高さ(MPLUS は 1.485em)より 低いと Ellipsis で 消える
        name.textWrappingMode = TextWrappingModes.NoWrap; name.overflowMode = TextOverflowModes.Ellipsis;

        string lv = UIKit.Sys("Lv") + " " + m.Lv;
        if (!noExp)
        {
            long nxt = m.Lv >= d.MaxLv ? 0 : BattleData.ExpTotal(m.Lv + 1) - m.Exp;
            lv += "  " + UIKit.Sys("次まで") + " " + nxt;
        }
        var sts = string.Join(" ", m.St.Active.Select(k => UIData.StName.TryGetValue(k, out var n) ? n : k));
        if (sts.Length > 0) lv += "  <size=18><color=#ffb060>" + sts + "</color></size>";
        var lvT = UIKit.Text(area, lv, 20, cx, top + 50, cw + 80, 30);
        lvT.textWrappingMode = TextWrappingModes.NoWrap;

        float gx = width - gw - 12;
        var hp = UIKit.Gauge.Make(area, "HP", true, gx, top + 14, gw); hp.Set(m.Hp, p.Mhp(m));
        var mp = UIKit.Gauge.Make(area, "MP", false, gx, top + 50, gw); mp.Set(m.Mp, p.Mmp(m));
    }
}
