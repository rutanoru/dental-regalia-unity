using System.Collections;
using System.Collections.Generic;
using DentalRegalia.World;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>ちず(TK ui2 の mapScene)。いまの地方の大きな絵に、町・洞窟・目的・依頼・いまいる所を重ね、8地方を切り替える。</summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class MapScreen
{
    static readonly Color Gold = new Color32(0xff, 0xd2, 0x4a, 0xff);

    /// <summary>M キー。</summary>
    public static bool KeyDown => Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame;

    /// <summary>地図だけを開く(歩いている時に M)。</summary>
    public static void Open()
    {
        UIModal.Begin(typeof(MapScreen)); UIModal.Run(OpenRoutine());
    }
    static IEnumerator OpenRoutine() { yield return Run(); UIModal.End(typeof(MapScreen)); }

    public static IEnumerator Run()
    {
        int here = GoalInfo.HereRegion(), r = here; bool port = UILayout.Portrait;
        var st = UIKit.MenuStage("Map"); float W = UIKit.SW, H = UIKit.SH;
        var w = UIKit.Win(st, 0, 0, W, H, "Map");
        var ttl = UIKit.Text(w.transform, "", 24, 18, 10, W - 100, 38, TextAlignmentOptions.TopLeft, UIStyle.TitleColor);
        // 並べ方: 縦は 絵→地方(4×2)→文。横は 左に絵、右に地方(2×4)、下に文
        float infoH = 76, bx, by, bw, bh, sx, sy, sw, sh; int cols;
        if (port)
        {
            bx = 10; by = 52; bw = W - 20; bh = bw * 28f / 38f; cols = 4; sx = 10; sy = by + bh + 10; sw = W - 20;
            sh = Mathf.Min(H - sy - 130 - 12, 2 * (sw / 4 * 0.74f + 34)); infoH = H - sy - sh - 20;
        }
        else
        {
            by = 52; bh = H - by - infoH - 12; bw = Mathf.Min(bh * 38f / 28f, W - 250); bh = bw * 28f / 38f; bx = 14;
            cols = 2; sx = bx + bw + 10; sw = W - sx - 12; sy = Mathf.Max(by, UILayout.Hit + 14); sh = H - sy - infoH - 12;
        }
        var pic = UIStyle.MakeImage("Big", w.transform, UIStyle.WhiteSprite, Color.black); UIKit.PlaceTL(pic.rectTransform, bx, by, bw, bh);
        var raw = UIStyle.NewRect("Pic", pic.transform).gameObject.AddComponent<RawImage>(); UIStyle.Stretch(raw.rectTransform); raw.raycastTarget = false;
        var marks = UIStyle.NewRect("Marks", pic.transform); UIStyle.Stretch(marks);
        var info = UIStyle.MakeText("Info", w.transform, "", 19); UIKit.PlaceTL(info.rectTransform, 18, H - infoH - 6, W - 36, infoH); info.enableAutoSizing = true; info.fontSizeMax = 19; info.fontSizeMin = 13; info.lineSpacing = 4;

        int pick = -1; var goal = GoalInfo.Target(); var frames = new Image[8]; int rows = 8 / cols; float cw = sw / cols, chh = sh / rows;
        for (int i = 0; i < 8; i++)
        {
            int ii = i; bool known = GoalInfo.Known(i);
            var cell = UIStyle.MakeImage("R" + i, w.transform, UIStyle.SelectSprite, new Color(0.45f, 0.54f, 0.95f, 0.7f)); cell.type = Image.Type.Sliced; cell.raycastTarget = true;
            UIKit.PlaceTL(cell.rectTransform, sx + (i % cols) * cw + 2, sy + (i / cols) * chh + 2, cw - 4, chh - 4); frames[i] = cell;
            cell.gameObject.AddComponent<TapCatcher>().onTap = () => pick = ii;
            float ph = Mathf.Max(20, chh - 4 - 28), pw = Mathf.Min(cw - 12, ph * 38f / 28f);
            if (known)
            {
                var t = UIStyle.NewRect("P", cell.transform).gameObject.AddComponent<RawImage>(); t.texture = GoalInfo.Picture(i); t.raycastTarget = false;
                UIKit.PlaceTL(t.rectTransform, (cw - 4 - pw) / 2, 4, pw, pw * 28f / 38f);
            }
            else UIKit.Text(cell.transform, "?", 30, 0, 0, cw - 4, chh - 30, TextAlignmentOptions.Center);
            var nt = UIKit.Text(cell.transform, (goal != null && goal.Value.r == i ? "<color=#ffd24a>★</color>" : "") + (known ? UIKit.Esc(GoalInfo.RegionName(i)) : "まだ 見ぬ 土地"), 15, 2, chh - 4 - 26, cw - 8, 26, TextAlignmentOptions.Center);
            nt.textWrappingMode = TextWrappingModes.NoWrap; nt.enableAutoSizing = true; nt.fontSizeMax = 15; nt.fontSizeMin = 9;
        }
        void Paint()
        {
            ttl.text = UIKit.Esc(GoalInfo.RegionName(r)) + (r == here ? "<size=18>(いまいる ところ)</size>" : "");
            for (int i = 0; i < 8; i++) frames[i].color = i == r ? new Color(Gold.r, Gold.g, Gold.b, 1f) : new Color(0.45f, 0.54f, 0.95f, 0.7f);
            raw.texture = GoalInfo.Picture(r); raw.color = new Color(0.93f, 0.93f, 0.95f);
            foreach (Transform t in marks) Object.Destroy(t.gameObject);
            DrawMarks(marks, r, here, bw, bh, goal);
            GoalInfo.Quests(r, out int off, out int rdy);
            info.text = "<color=#ffd24a>★</color> " + UIKit.Esc(GoalInfo.Text()) + "\n<color=#ff9f6a>!</color> " + (off + rdy > 0
                ? UIKit.Esc(UIData.TownName(r)) + "の 依頼:受けられる " + off + "件" + (rdy > 0 ? "・報告できる " + rdy + "件" : "") : "この 地方に、新しい 依頼は ない");
        }
        void Go(int i) { if (i < 0 || i > 7 || !GoalInfo.Known(i)) { UIKit.Se("buzzer"); return; } if (i == r) return; r = i; UIKit.Se("cursor"); Paint(); }
        UIKit.Se("ok"); Paint(); int open = Time.frameCount;
        while (true)
        {
            yield return null;
            if (Time.frameCount == open) continue;
            if (pick >= 0) { int k = pick; pick = -1; Go(k); }
            var mv = WorldInput.MoveRepeat; if (mv != Vector2Int.zero) Go(r + (mv.x != 0 ? mv.x : -mv.y));
            if (WorldInput.ConfirmDown || WorldInput.CancelDown || KeyDown) break;
        }
        UIKit.Se("cancel"); WorldInput.Consume(); UIKit.Destroy(st);
    }

    static void DrawMarks(RectTransform root, int r, int here, float bw, float bh, GoalInfo.Spot? goal)
    {
        var size = GoalInfo.Size(r); float kx = bw / size.x, ky = bh / size.y, fs = UILayout.Portrait ? 17 : 15;
        var labels = new List<(string t, float x, float y, Color c)>(); var used = new List<Rect>();
        void Dot(float x, float y, float d, Color c, string text = null)
        {
            var o = UIStyle.MakeImage("Dot", root, UIStyle.CircleSprite, new Color32(0x14, 0x12, 0x30, 0xff)); UIKit.PlaceTL(o.rectTransform, x - d / 2 - 2, y - d / 2 - 2, d + 4, d + 4);
            var i = UIStyle.MakeImage("In", o.transform, UIStyle.CircleSprite, c); UIStyle.Stretch(i.rectTransform, 2, 2, 2, 2);
            if (text != null) { var t = UIStyle.MakeText("T", i.transform, "<b>" + text + "</b>", 15, TextAlignmentOptions.Center); UIStyle.Stretch(t.rectTransform, -6, -6, -6, -6); }
        }
        void Pin(string key, Color c, string name)
        {
            var p = GoalInfo.At(r, key); if (p == null) return;
            float x = p.Value.x * kx, y = p.Value.y * ky; used.Add(new Rect(x - 16, y - 34, 32, 44)); bool on = goal != null && goal.Value.r == r && goal.Value.key == key;
            Dot(x, y, on ? 24 : 16, on ? Gold : c); labels.Add(((on ? "★ " : "") + name, x, y + 16, on ? Gold : Color.white));
            if (key != "town") return;
            GoalInfo.Quests(r, out int o, out int q); if (o + q > 0) Dot(x + 16, y - 14, 20, new Color32(0xff, 0x7a, 0x3c, 0xff), "!");
        }
        Pin("town", new Color32(0x7f, 0xd6, 0xff, 0xff), UIData.TownName(r));
        Pin("dun", new Color32(0xb9, 0x8c, 0xff, 0xff), GoalInfo.DungeonName(r));
        Pin("castle", new Color32(0xff, 0x6a, 0x7a, 0xff), "魔城");
        Pin("tower", Color.white, "叡智の塔");
        void Side(string key, string text, bool fwd)
        {
            var p = GoalInfo.At(r, key); if (p == null) return;
            bool on = goal != null && goal.Value.r != r && (goal.Value.r > r) == fwd;
            labels.Add(((fwd ? "" : "← ") + text + (fwd ? " →" : ""), p.Value.x * kx, p.Value.y * ky - fs, on ? Gold : new Color32(0xcf, 0xe0, 0xff, 0xff)));
        }
        if (r > 0) Side("entry", GoalInfo.RegionName(r - 1), false);
        if (r < 7) Side("exit", GoalInfo.Known(r + 1) ? GoalInfo.RegionName(r + 1) : "? ? ?", true);
        // 字は 重ならない 高さへ ずらす
        foreach (var l in labels)
        {
            var bg = UIStyle.MakeImage("Label", root, UIStyle.WhiteSprite, new Color(8 / 255f, 12 / 255f, 36 / 255f, 0.86f));
            var t = UIStyle.MakeText("T", bg.transform, "<b>" + UIKit.Esc(l.t) + "</b>", fs, TextAlignmentOptions.Center, l.c); t.textWrappingMode = TextWrappingModes.NoWrap;
            float w = t.GetPreferredValues(l.t).x * 1.06f + 14, h = fs * 1.5f + 4, x = Mathf.Clamp(l.x - w / 2, 3, bw - w - 3), y = l.y;
            foreach (var d in new[] { 0f, -h - 38, h + 3, -2 * h - 41, 2 * h + 6, 3 * h + 9 })
            {
                y = Mathf.Clamp(l.y + d, 3, bh - h - 3); var rc = new Rect(x, y, w, h + 2); bool hit = false; foreach (var u in used) if (u.Overlaps(rc)) hit = true;
                if (!hit) break;
            }
            used.Add(new Rect(x, y, w, h + 2)); UIKit.PlaceTL(bg.rectTransform, x, y, w, h); UIStyle.Stretch(t.rectTransform);
        }
        if (r != here) return;
        var wm = WorldManager.Instance; Vector2? me = null;
        if (wm != null && wm.Current != null)
        {
            if (wm.Current.id == "F" + r && wm.player != null) me = new Vector2(wm.player.Cell.x + 0.5f, wm.player.Cell.y + 0.5f);
            else me = GoalInfo.At(r, wm.Current.region == 8 ? "castle" : wm.Current.kind == "dungeon" ? "dun" : "town");
        }
        if (me == null) return;
        var a = UIStyle.NewRect("Me", root).gameObject.AddComponent<ArrowMark>(); a.raycastTarget = false; a.color = Color.white;
        a.rectTransform.anchorMin = a.rectTransform.anchorMax = new Vector2(0, 1); a.rectTransform.pivot = new Vector2(0.5f, 0.5f); a.rectTransform.sizeDelta = new Vector2(10, 10);
        a.Fill = new Color32(0xff, 0x3b, 0x4e, 0xff); a.Edge = Color.white;
        a.Set(me.Value.x * kx, -(me.Value.y * ky - 20), -90, 13);
    }
}
