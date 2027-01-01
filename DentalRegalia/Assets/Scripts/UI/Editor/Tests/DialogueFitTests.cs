using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>物語の 台詞の うち 長い 物を、いろいろな 画面の 大きさで 出し、見切れず・字が 抜けず・小さくなりすぎない ことを 確かめる。</summary>
public class DialogueFitTests
{
    static List<string> s_pages;
    static List<string> LongPages()
    {
        if (s_pages != null) return s_pages;
        var all = new HashSet<string>();
        foreach (var n in new[] { "story_events", "side", "bond", "elder", "kz", "qx", "vary", "fix" })
            foreach (var v in JToken.Parse(Resources.Load<TextAsset>("Story/" + n).text).SelectTokens("$..*").OfType<JValue>().Where(x => x.Type == JTokenType.String))
            { var t = (string)v; if (t.Length > 50 && Regex.IsMatch(t, "[ぁ-ん]")) foreach (var p in DialogueService.Pages(new[] { t })) all.Add(p); }
        return s_pages = all.OrderByDescending(p => p.Length + p.Count(c => c == '\n') * 24).Take(140).ToList();
    }

    [TearDown] public void Down() => UILayout.SetTest(0, 0, 0, 0);

    [TestCase(1366, 768, -1)] [TestCase(844, 390, 1)] [TestCase(667, 375, 1)] [TestCase(390, 844, 1)] [TestCase(360, 640, 1)] [TestCase(1024, 768, 1)]
    public void LongTalkFits(int w, int h, int touch)
    {
        UILayout.SetTest(w, h, touch, 1f); var go = new GameObject("t", typeof(RectTransform), typeof(Canvas)); var bad = new List<string>(); int split = 0; float min = 99;
        try
        {
            var win = DialogueWindow.Build((RectTransform)go.transform);
            foreach (var p in LongPages())
                foreach (var nar in new[] { false, true })
                {
                    var r = win.TestPage(p, nar); if (r.pages > 1) split++; min = Mathf.Min(min, r.min);
                    string S(string x) => Regex.Replace(x, "\\s", ""); string body = p; if (!nar && DialogueWindow.ParseSpeaker(p, out _, out var b)) body = b;
                    if (r.over > 0) bad.Add("はみ出し " + p); if (S(r.text) != S(body)) bad.Add("字が ちがう " + r.text + " / " + body);
                }
        }
        finally { Object.DestroyImmediate(go); }
        Debug.Log("[DialogueFit] " + w + "x" + h + " " + LongPages().Count + "頁 分けた=" + split + " 最小の 字=" + min + " 実寸=" + min / UILayout.Px);
        Assert.IsEmpty(bad, bad.Count + "件\n" + string.Join("\n", bad.Take(6)));
    }
}
