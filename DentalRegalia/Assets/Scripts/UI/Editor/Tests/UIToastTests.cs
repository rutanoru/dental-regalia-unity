using System.Collections.Generic;
using NUnit.Framework;
using TMPro;
using UnityEngine;

/// <summary>知らせが 右上の 釦・目的の 札・画面の 端と 重ならない ことを 矩形で 確かめる(Play なし)。</summary>
public class UIToastTests
{
    static readonly (int w, int h, int touch)[] Sizes = { (390, 844, 1), (360, 640, 1), (640, 360, 1), (844, 390, 1), (1366, 768, -1), (1366, 768, 1), (820, 1180, 1), (320, 568, 1) };
    static readonly string[] Texts = { "セーブしました", "♥ リンが 話したそうに している\n(メニュー →「きずな」)", "依頼「崖の 巣の たまご」を 終えた! 120G を 手に入れた。" };
    static readonly string[] Goals = { null, "▶ 目的", "▶ 王都デンティアで、国王の話を聞く", "▶ 「砂の王墓」の最奥で、砂陽の聖冠を守る古王に会い、その 名を 学院長に 知らせる" };
    RectTransform m_root;

    [SetUp] public void Up() { var go = new GameObject("ToastTest", typeof(RectTransform), typeof(Canvas)); m_root = (RectTransform)go.transform; }
    [TearDown] public void Down() { Object.DestroyImmediate(m_root.gameObject); UILayout.SetTest(0, 0, 0, 0); }

    [Test]
    public void ToastNeverTouchesButtonsOrGoal()
    {
        int n = 0; var bad = new List<string>();
        foreach (var (w, h, touch) in Sizes)
        {
            UILayout.SetTest(w, h, touch, 1f);
            Assert.AreEqual(h > w, UILayout.Portrait, w + "x" + h);
            var menu = UIStyle.NewRect("Menu", m_root); StageButtons.PlaceMenu(menu); var back = UIStyle.NewRect("Back", m_root); StageButtons.PlaceBack(back);
            var pill = UIStyle.NewRect("Pill", m_root); var text = UIStyle.MakeText("T", pill, "", 18, TextAlignmentOptions.Left);
            foreach (var g in Goals) foreach (var mid in new[] { true, false }) foreach (var first in Texts) foreach (var second in Texts)
            {
                float pb = 0; if (g != null) { GoalHud.PlacePill(pill, text, g); pb = pill.sizeDelta.y - pill.anchoredPosition.y; }
                var layer = UIStyle.NewRect("Layer", m_root);
                // 窓が 開いて いる 間に 出て、閉じてから 札が 出る(宿の 記録の 後)。続けて 2つ目
                UIToast.Make(layer, first, mid).Place(0); var t = UIToast.Make(layer, second, mid); t.Place(0); t.Place(pb);
                string at = $"{w}x{h} 指{touch} 札[{g}] まん中{mid} [{second.Replace("\n", "/")}] ";
                Assert.AreEqual(1, layer.GetComponentsInChildren<UIToast>(true).Length, at + "残った 知らせ");
                var r = UIToast.Box((RectTransform)t.transform);
                foreach (var (k, o) in new[] { ("メニュー", menu), ("×", back), ("札", g != null ? pill : null) })
                    if (o != null && UIToast.Overlap(r, UIToast.Box(o)) > 0) bad.Add(at + k + " " + r + " と " + UIToast.Box(o));
                if (r.xMin < 0 || r.yMin < 0 || r.xMax > UILayout.FullW || r.yMax > UILayout.FullH * 0.5f) bad.Add(at + "はみ出し " + r);
                n++; Object.DestroyImmediate(layer.gameObject);
            }
            foreach (var o in new[] { menu, back, pill }) Object.DestroyImmediate(o.gameObject);
        }
        Assert.IsEmpty(bad, string.Join("\n", bad)); Assert.AreEqual(Sizes.Length * Goals.Length * 2 * 9, n);
    }

    /// <summary>装備の 説明(全員の 名前+礼の 品の ひとこと)が、説明の 窓に どの 画面でも 収まる。</summary>
    [Test]
    public void EquipHelpFits()
    {
        var bad = new List<string>(); int n = 0; float min = 99;
        foreach (var (w, h, touch) in Sizes)
        {
            UILayout.SetTest(w, h, touch, 1f);
            foreach (var wide in new[] { UIKit.SW, UILayout.Portrait ? UIKit.SW : UIKit.SW - 240 })   // メニュー / 店
            foreach (var id in DentalRegalia.Battle.PartyStore.Data.Equips.Keys)
            {
                var t = UIKit.HelpWin(m_root, 0, 0, wide, UIKit.HelpH, "");
                t.text = System.Text.RegularExpressions.Regex.Replace(GameMenu.EqDesc(id), "装備:[^　]*", "装備:アリア・リン・ガンツ・ソルト・ノクス"); t.ForceMeshUpdate();
                float room = t.rectTransform.rect.height; if (room < 20 || t.textBounds.size.y > room + 1 || t.isTextOverflowing) bad.Add($"{w}x{h} {id} {t.fontSize} {t.textBounds.size.y}/{room} {t.text}");
                min = Mathf.Min(min, t.fontSize); n++; Object.DestroyImmediate(t.transform.parent.gameObject);
            }
        }
        Assert.IsEmpty(bad, string.Join("\n", bad)); Assert.Greater(n, 500); Debug.Log("[EquipHelpFits] " + n + " 最小の 字 " + min);
    }

    /// <summary>印の 絵が、道具・装備の 全部に ある。</summary>
    [Test]
    public void EveryItemHasIcon()
    {
        var d = DentalRegalia.Battle.PartyStore.Data; var none = new List<string>();
        foreach (var k in d.Items.Keys) if (ItemIcon.Get(k) == null) none.Add(k);
        foreach (var k in d.Equips.Keys) if (ItemIcon.Get(k) == null) none.Add(k);
        Assert.IsNotNull(ItemIcon.Get("#key")); Assert.IsEmpty(none, string.Join(" ", none));
    }

    /// <summary>重なりを 測る 物差しが 働いて いる こと(前の 置き方は 引っかかる)。</summary>
    [Test]
    public void OldPlaceIsCaught()
    {
        UILayout.SetTest(640, 360, 1, 1f);
        var menu = UIStyle.NewRect("Menu", m_root); StageButtons.PlaceMenu(menu);
        var t = (RectTransform)UIToast.Make(m_root, "セーブしました", false).transform; t.anchoredPosition = new Vector2(-16, -16);
        Assert.Greater(UIToast.Overlap(UIToast.Box(t), UIToast.Box(menu)), 0);
    }
}
