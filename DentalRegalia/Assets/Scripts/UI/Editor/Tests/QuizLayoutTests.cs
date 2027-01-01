using System.Collections.Generic;
using System.Linq;
using DentalRegalia.Battle;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>叡智の問い(BattleQuizView)が、全部の 問題で どの 画面でも 溢れず、指で 押せる。</summary>
public class QuizLayoutTests
{
    static readonly (int w, int h, int touch)[] Sizes = { (844, 390, 1), (390, 844, 1), (1366, 768, -1), (640, 360, 1), (360, 640, 1), (768, 1024, 1), (1024, 768, 1) };
    BattleQuizView m_v;
    /// <summary>学院・試問の扉の 問いは、背景や 窓を 持つ UIRoot より 手前に 出る(裏に 隠れて 見えなかった)。</summary>
    [Test] public void AcademyQuizIsInFront()
    {
        var root = UIStyle.CreateCanvas("TestRoot", UIRoot.SortingOrder); var layer = UIStyle.NewRect("Layer", root.transform); var v = BattleQuizView.Create(layer);
        try { Assert.Greater(v.GetComponentInChildren<Canvas>(true).sortingOrder, UIRoot.SortingOrder); }
        finally { Object.DestroyImmediate(v.gameObject); Object.DestroyImmediate(root.gameObject); }
    }

    [SetUp] public void Up() => m_v = BattleQuizView.Create(null);
    [TearDown] public void Down() { Object.DestroyImmediate(m_v.gameObject); UILayout.SetTest(0, 0, 0, 0); }

    void Show(QuizQuestion q, bool bet = false, int timer = 0) => m_v.Show(q, "叡智の問い(ボス戦)", "言霊 ●○○　ターン 1", "正解で 言霊が ひとつ 灯る<size=80%>(外すと このターン 0.7倍)</size>", timer, (ok, b) => "言霊が ひとつ 消えた…… ○○○", null, bet ? new QuizBet { Lead = "賭けた! 正解で 言霊が ふたつ 灯る", Desc = "当たれば 言霊 ふたつ／外せば このターン 0.7倍" } : null);
    static IEnumerable<QuizQuestion> Hard()
    {
        var a = QuizBank.All; System.Func<QuizQuestion, int> n = q => q.q.Length + q.c.Sum(x => x.Length);
        return a.OrderByDescending(n).Take(60).Concat(a.OrderByDescending(q => q.c.Max(x => x.Length)).Take(30)).Concat(a.OrderByDescending(q => (q.e ?? "").Length + (q.r ?? "").Length).Take(30)).Concat(a.Where(q => q.a.Length > 1 || q.c.Length < 5)).Distinct();
    }

    /// <summary>問いの 間:字が 枠の 外へ 出ない・重ならない・選択肢と 釦は 44px 以上。</summary>
    [Test]
    public void QuestionsFit()
    {
        var bad = new List<string>(); var scr = new Dictionary<string, int>(); var minF = new Dictionary<string, float>(); int cnt = 0;
        foreach (var (w, h, touch) in Sizes)
        {
            UILayout.SetTest(w, h, touch, 1f); string sz = w + "x" + h; scr[sz] = 0; minF[sz] = 99;
            foreach (var q in Hard())
                foreach (var ans in new[] { 0, 1, 2 })   // 問い / 正解(解説を 出す) / 不正解
                {
                    Show(q, ans == 0 && cnt % 2 == 0, cnt % 3 == 0 ? 30 : 0); if (ans > 0) m_v.TestAnswer(ans == 1, true); cnt++;
                    if (ans == 0 && !m_v.Fits) scr[sz]++;
                    minF[sz] = Mathf.Min(minF[sz], m_v.FontPx); Check(sz + " " + q.id + " 答" + ans, touch == 1, bad); if (bad.Count > 20) Assert.Fail(string.Join("\n", bad));
                }
        }
        Assert.IsEmpty(bad, string.Join("\n", bad));
        Debug.Log("[QuizLayout] " + cnt + " 通り 送る 問い: " + string.Join(" ", scr.Select(k => k.Key + "=" + k.Value)) + " 最小の 字px: " + string.Join(" ", minF.Select(k => k.Key + "=" + k.Value)));
        Assert.LessOrEqual(scr["844x390"] + scr["390x844"] + scr["1366x768"], 0, "主な 画面では 送らずに 全部 見える");
    }

    /// <summary>ゲームの 文の 字は 主フォントか 補いの 字の どちらかに 必ず ある(無ければ「欠け字フォールバックを作り直す」)。</summary>
    [Test]
    public void EveryCharHasGlyph()
    {
        var fb = Resources.Load<TMP_FontAsset>(FontFallback.ResPath); var have = new HashSet<uint>(fb.characterTable.Select(c => c.unicode));
        Assert.AreEqual("", string.Concat(FallbackFontBuilder.CollectMissing().Where(c => !have.Contains(c) && c != '\u141F')), "絵の 無い 字");   // U+141F は UIKit.Esc が / に する
    }

    /// <summary>国試過去問の 全部(1,906問)× 主な 3 画面 × 問い・正解・不正解。</summary>
    [TestCase(844, 390, 1)] [TestCase(390, 844, 1)] [TestCase(1366, 768, -1)]
    public void AllKakoFit(int w, int h, int touch)
    {
        var bad = new List<string>(); int n = 0, scr = 0; float min = 99; string sz = w + "x" + h; UILayout.SetTest(w, h, touch, 1f);
        foreach (var q in QuizBank.All.Where(QuizBank.IsKako))
        {
            n++;
            for (int ans = 0; ans < 3; ans++)
            {
                Show(q); if (ans > 0) m_v.TestAnswer(ans == 1, true); else if (!m_v.Fits) scr++;
                min = Mathf.Min(min, m_v.FontPx); Check(sz + " " + q.id + " 答" + ans, touch == 1, bad);
            }
            if (bad.Count > 20) break;
        }
        Debug.Log("[QuizLayout] 過去問 " + sz + " " + n + "問 送る 問い=" + scr + " 最小の 字px=" + min);
        Assert.IsEmpty(bad, string.Join("\n", bad)); Assert.AreEqual(1906, n); Assert.AreEqual(0, scr, "送らずに 全部 見える");
    }

    static Rect R(RectTransform rt) { var c = new Vector3[4]; rt.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }
    void Check(string tag, bool touch, List<string> bad)
    {
        var win = (RectTransform)m_v.transform.Find("QuizCanvas/Window"); var wr = R(win); float k = win.lossyScale.x, u = UILayout.Px;
        if (win.rect.width > UILayout.FullW + 0.5f || win.rect.height > UILayout.FullH + 0.5f) bad.Add(tag + " 窓が 画面より 大きい");
        var ink = new List<(string n, Rect r)>();
        foreach (var t in win.GetComponentsInChildren<TextMeshProUGUI>())
        {
            if (t.text.Length == 0 || t.name == "More") continue; t.ForceMeshUpdate(); var b = t.textBounds; if (b.size.x <= 0) continue;
            var a = t.transform.TransformPoint(b.min); var c = t.transform.TransformPoint(b.max); var r = Rect.MinMaxRect(a.x, a.y, c.x, c.y);
            var box = t.transform.parent == win ? wr : t.transform.parent.name == "Content" ? R((RectTransform)t.transform.parent) : R((RectTransform)t.transform.parent); float e = 2.5f * k;
            if (r.xMin < box.xMin - e || r.xMax > box.xMax + e || r.yMin < box.yMin - e || r.yMax > box.yMax + e) bad.Add(tag + " 字が 枠の 外 " + t.transform.parent.name + "/" + t.name + " " + r + " 箱 " + box);
            if (t.transform.parent.name == "Content" || t.name == "T" && t.transform.parent.name.StartsWith("C") || t.transform.parent == win) ink.Add((t.transform.parent.name + "/" + t.name, r));
        }
        for (int i = 0; i < ink.Count; i++) for (int j = i + 1; j < ink.Count; j++) { if (ink[i].n.StartsWith("Window") != ink[j].n.StartsWith("Window")) continue; var x = ink[i].r; var y = ink[j].r; float ox = Mathf.Min(x.xMax, y.xMax) - Mathf.Max(x.xMin, y.xMin), oy = Mathf.Min(x.yMax, y.yMax) - Mathf.Max(x.yMin, y.yMin); if (ox > 1 * k && oy > 3 * k) bad.Add(tag + " 字が 重なる " + ink[i].n + " と " + ink[j].n); }
        if (touch) foreach (var img in win.GetComponentsInChildren<Image>()) if (img.raycastTarget && (img.name.StartsWith("Btn_") || img.name.Length == 2 && img.name[0] == 'C' && !m_v.Answered) && img.rectTransform.rect.height < 43.5f * u) bad.Add(tag + " 押す 所が 低い " + img.name + " " + img.rectTransform.rect.height / u + "px");
    }

    /// <summary>縦の 戦闘中の 道具(2列)で、名前が 15 より 小さくならず 切れない。</summary>
    [Test]
    public void BattleItemsFitTwoColumns()
    {
        var d = PartyStore.Data; var root = new GameObject("R", typeof(RectTransform), typeof(Canvas)).GetComponent<RectTransform>(); float min = 99;
        try
        {
            foreach (var (w, h) in new[] { (390, 844), (360, 640), (430, 932) })
            {
                UILayout.SetTest(w, h, 1, 1f); var area = UIStyle.NewRect("A", root); UIStyle.Place(area, new Vector2(0, 1), Vector2.zero, new Vector2(UILayout.FullW - 8 - 28, 300));
                var l = MenuList.Create(area, 2, 40, 19); l.RightMin = 0;
                var ids = d.Items.Where(x => new[] { "heal", "mp", "elixir", "revive", "cure" }.Contains(x.Value.Kind)).Select(x => x.Key).ToList(); Assert.Greater(ids.Count, 4);
                l.SetItems(ids.Select(id => new MenuEntry(UIKit.Esc(d.Items[id].Name), true, "×99", null, ItemIcon.Get(id))).ToList());
                for (int i = 0; i < ids.Count; i++) { var t = l.GetComponentsInChildren<TextMeshProUGUI>().Where(x => x.name == "Label").ElementAt(i); t.ForceMeshUpdate(); Assert.IsFalse(t.isTextOverflowing || t.isTextTruncated, w + " " + t.text); min = Mathf.Min(min, t.fontSize); }
                Object.DestroyImmediate(area.gameObject);
            }
            Debug.Log("[BattleItems] 最小の 字 " + min); Assert.GreaterOrEqual(min, 15.5f);
        }
        finally { Object.DestroyImmediate(root.gameObject); }
    }
}
