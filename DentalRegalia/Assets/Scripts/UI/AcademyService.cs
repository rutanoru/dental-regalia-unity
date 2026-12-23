using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DentalRegalia.Battle;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;

/// <summary>
/// TK menu.js academyService / academyInner(叡智の学院)と studyRecord(学習記録)、quiz.js quizSession / showResult。
/// 出題窓は Battle の BattleQuizView(quiz.js showQuiz の移植)をそのまま使う。
/// region: 町の地方番号(褒賞 = 正解数 ×(4 + r×3)G と 経験値)。r &lt; 0(タイトルの学院)は 褒賞なし。
/// fromCircle: 魔法陣から入った(あいさつを出さない)。
/// 患者様(難易度 patient)で r &gt;= 0 は 修練の代わりに あいさつだけ(TK kinri.js 114-121)。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class AcademyService
{
    public static bool IsOpen { get; private set; }

    public static void Open(int region, bool fromCircle, Action onClose)
    {
        if (IsOpen) return;
        IsOpen = true;
        UIModal.Begin(typeof(AcademyService));
        UIModal.Run(Routine(region, fromCircle, onClose));
    }

    static IEnumerator Routine(int r, bool fromCircle, Action onClose)
    {
        GameObject back = null;
        try
        {
            if (PartyStore.Difficulty == "patient" && r >= 0)
            {
                // TK kinri.js 116-120
                if (fromCircle) yield return InnService.Say("魔法陣が 淡く 光っている。\n……あたたかい 光だ。旅の 無事を 祈ってくれている ような 気がする。");
                else yield return InnService.Say("叡智の学院へ ようこそ。\n旅の 疲れは ありませんか?\fここは 学ぶ 者の 家。\nいつでも 立ち寄って くださいね。");
            }
            else
            {
                back = BuildBackdrop();
                yield return Inner(r, fromCircle);
            }
        }
        finally
        {
            if (back != null) UIKit.Destroy(back);
            IsOpen = false;
            UIModal.End(typeof(AcademyService));
        }
        onClose?.Invoke();
    }

    // TK index.html #ov.acad(bg33 の上に 半透明の紺)と #acaCrest(校章 +「王立叡智学院 Dental Academy」)。
    // 絵(TK/pic/bg33・TK/deco/crest)は TkTexture で読む。無ければ 紺の幕だけ。
    static GameObject BuildBackdrop()
    {
        var st = UIKit.Stage(UIRoot.Instance.StoryLayer, "AcademyBack");
        UIModal.Track(st);
        var bgSp = UIData.TkSprite("TK/pic/bg33");
        if (bgSp != null)
        {
            var bg = UIStyle.MakeImage("Bg", st, bgSp, Color.white); UIStyle.Stretch(bg.rectTransform); bg.preserveAspect = false; bg.raycastTarget = false;
        }
        var dim = UIStyle.MakeImage("Dim", st, UIStyle.WhiteSprite, new Color(0, 0, 16f / 255f, bgSp != null ? 0.5f : 0.85f)); UIStyle.Stretch(dim.rectTransform); dim.raycastTarget = false;
        var crest = UIData.TkSprite("TK/deco/crest");
        float tx = 18;
        if (crest != null)
        {
            var ci = UIStyle.MakeImage("Crest", st, crest, Color.white); ci.preserveAspect = true; ci.raycastTarget = false;
            UIKit.PlaceTL(ci.rectTransform, 18, 14, 92, 92); tx = 18 + 92 + 10;
            var t = UIKit.Text(st, "<color=#f4e2a0>王立叡智学院</color>\n<size=12><color=#c8d0f0>Dental Academy</color></size>", 20, tx, 14, 300, 92, TextAlignmentOptions.MidlineLeft);
            t.characterSpacing = 12;
        }
        return st.gameObject;
    }

    static readonly Regex KaiRe = new Regex(@"^K(\d+)-");
    static int KaiOf(QuizQuestion q) { var m = KaiRe.Match(q.id ?? ""); return m.Success ? int.Parse(m.Groups[1].Value) : 0; }

    /// <summary>state.js subjects(): 科目と 問題数(多い順)</summary>
    static List<KeyValuePair<string, int>> Subjects()
    {
        var d = new Dictionary<string, int>(); var order = new List<string>();
        foreach (var q in QuizBank.All) { var s = q.s ?? ""; if (!d.ContainsKey(s)) { d[s] = 0; order.Add(s); } d[s]++; }
        // JS の sort は 安定(同数なら 最初に出た順)
        return order.Select((k, i) => (k, i)).OrderByDescending(x => d[x.k]).ThenBy(x => x.i).Select(x => new KeyValuePair<string, int>(x.k, d[x.k])).ToList();
    }

    static List<T> Shuffle<T>(List<T> a)
    {
        for (int i = a.Count - 1; i > 0; i--) { int j = UnityEngine.Random.Range(0, i + 1); var t = a[i]; a[i] = a[j]; a[j] = t; }
        return a;
    }

    static IEnumerator Inner(int r, bool fromCircle)
    {
        bool kept = false;
        if (!fromCircle)
        {
            bool done = false;
            DialogueService.Show(new[] { "叡智の学院へ ようこそ。\n学んだ言霊は、あなたの 力になります。" }, () => done = true, true);
            while (!done) yield return null;
            kept = true;
        }
        while (true)
        {
            var all = QuizBank.All;
            var kaiN = new Dictionary<int, int>();
            foreach (var q in all) if (QuizBank.IsKako(q)) { int k = KaiOf(q); kaiN.TryGetValue(k, out var n); kaiN[k] = n + 1; }
            var c = new Box<int>(5);
            yield return ChoiceService.AskRoutine("どの 修練を しますか?", new[] { "国試過去問(20問)", "科目別演習(10問)", "苦手の復習(10問)", "ランダム演習(10問)", "学習記録", "やめる" }, 5, true, null, c);
            if (c.v < 0 || c.v == 5) break;
            List<QuizQuestion> list = null; string title = "";
            if (c.v == 0)
            {
                var ks = kaiN.Keys.OrderByDescending(k => k).ToList();
                var items = new List<MenuEntry> { new MenuEntry("全回から", true, kaiN.Values.Sum() + "問") };
                items.AddRange(ks.Select(k => new MenuEntry("第" + k + "回", true, kaiN[k] + "問")));
                var s = new Box<int>(-1);
                yield return PickList(120, 40, UIKit.SW - 240, UIKit.SH - 80, "収録した回を選んでください(原文から20問)", items, s);
                if (s.v < 0) continue;
                var pool = all.Where(q => QuizBank.IsKako(q) && (s.v == 0 || KaiOf(q) == ks[s.v - 1])).ToList();
                list = Shuffle(pool).Take(20).ToList(); title = s.v == 0 ? "国試過去問(全回)" : "第" + ks[s.v - 1] + "回 国試過去問";
            }
            else if (c.v == 1)
            {
                var subs = Subjects();
                var s = new Box<int>(-1);
                yield return PickList(60, 20, UIKit.SW - 120, UIKit.SH - 40, "科目を選んでください", subs.Select(x => new MenuEntry(UIKit.Esc(x.Key), true, x.Value + "問")).ToList(), s);
                if (s.v < 0) continue;
                var src = new Box<int>(-1);
                yield return ChoiceService.AskRoutine("出題する問題は?", new[] { "過去問+オリジナル", "国試過去問のみ", "オリジナルのみ" }, -1, true, null, src);
                if (src.v < 0) continue;
                var sub = subs[s.v].Key;
                var pool = all.Where(q => q.s == sub && (src.v == 0 || (src.v == 1) == QuizBank.IsKako(q))).ToList();
                if (pool.Count == 0) { yield return InnService.Say("その条件の問題は ありません。"); continue; }
                list = Shuffle(pool).Take(10).ToList(); title = sub + " 演習";
            }
            else if (c.v == 2)
            {
                var w = QuizBank.WrongIds();
                if (w.Count == 0) { yield return InnService.Say("復習が 必要な問題は ありません。\nすばらしい!"); continue; }
                var idx = Index();
                list = Shuffle(w.Where(idx.ContainsKey).Select(id => idx[id]).ToList()).Take(10).ToList(); title = "苦手の復習";
            }
            else if (c.v == 3) { list = Shuffle(all.ToList()).Take(10).ToList(); title = "ランダム演習"; }
            else if (c.v == 4) { yield return StudyRecord(); continue; }

            if (kept) { DialogueService.Hide(); kept = false; }
            var res = new SessionResult();
            yield return QuizSession(list, title, res);
            int g = res.correct * (4 + r * 3); int ex = res.correct;
            string rew = "";
            if (res.correct > 0 && r >= 0)
            {
                var p = PartyStore.Current;
                p.Gold = Math.Min(BattleData.MAXP, p.Gold + g);
                var lines = new List<string>();
                foreach (var m in p.Members)
                {
                    long need = BattleData.ExpTotal(m.Lv + 1) - BattleData.ExpTotal(m.Lv);
                    long e = Math.Max(2L, (long)Math.Floor(need * 0.03 + 0.5)) * ex;
                    var rr = p.GainExp(m, e);
                    lines.Add(UIKit.Esc(p.Name(m)) + " 経験値+" + e + (rr.Up ? " " + UIKit.Up("<b>Lv" + rr.Lv + "!</b>") : "") +
                              (rr.Learned != null && rr.Learned.Count > 0 ? "(" + string.Join("・", rr.Learned.Select(UIKit.Esc)) + "を習得)" : ""));
                }
                PartyStore.Commit();
                rew = "学びの褒賞 <b>" + g + "G</b>\n" + string.Join("\n", lines.Select(l => "<size=18>" + l + "</size>"));
                UIKit.Se("lvl");
            }
            yield return ShowResult(title, res, rew);
        }
        if (kept) DialogueService.Hide();
        yield return InnService.Say("また いつでも 学びに いらっしゃい。");
    }

    static Dictionary<string, QuizQuestion> s_index;
    static Dictionary<string, QuizQuestion> Index()
    {
        if (s_index == null || s_index.Count != QuizBank.All.Count)
        {
            s_index = new Dictionary<string, QuizQuestion>();
            foreach (var q in QuizBank.All) if (q.id != null) s_index[q.id] = q;
        }
        return s_index;
    }

    /// <summary>TK selectList(cols:2, head)。見出しつきの 2列の一覧。</summary>
    static IEnumerator PickList(float x, float y, float w, float h, string head, List<MenuEntry> items, Box<int> r)
    {
        var st = UIKit.MenuStage("AcademyList");
        var win = UIKit.Win(st, x, y, w, h, "List");
        var body = UIKit.Body(win, 16, 12, 16, 12);
        UIKit.Text(body, UIKit.Sys(head), 22, 0, 0, w - 32, 36, TextAlignmentOptions.MidlineLeft);
        var area = new GameObject("Area", typeof(RectTransform)).GetComponent<RectTransform>();
        area.SetParent(body, false); area.anchorMin = Vector2.zero; area.anchorMax = Vector2.one; area.offsetMin = Vector2.zero; area.offsetMax = new Vector2(0, -42);
        var menu = MenuList.Create(area, 2, 40f, 22f);
        yield return UIKit.Select(menu, items, r, new UIKit.SelectOpts { tapOnce = false });
        UIKit.Destroy(st);
    }

    sealed class SessionResult { public int correct, total; public List<QuizQuestion> wrongs = new List<QuizQuestion>(); }

    /// <summary>quiz.js quizSession(連続出題)。</summary>
    static IEnumerator QuizSession(List<QuizQuestion> list, string title, SessionResult res)
    {
        res.total = list.Count;
        var view = BattleQuizView.Create(UIRoot.Instance.OverlayLayer);
        UIModal.Track(view);
        try
        {
            for (int i = 0; i < list.Count; i++)
            {
                bool done = false, ok = false;
                view.Show(list[i], title, (i + 1) + " / " + list.Count + "　正解 " + res.correct, null, 0, null, b => { ok = b; done = true; });
                while (!done) yield return null;
                if (ok) res.correct++; else res.wrongs.Add(list[i]);
            }
        }
        finally { UIKit.Destroy(view.gameObject); }
    }

    /// <summary>quiz.js showResult(結果)。まちがえた問題は 解説まで 並べる(TK は 押して開く)。</summary>
    static IEnumerator ShowResult(string title, SessionResult res, string reward)
    {
        int pct = Mathf.RoundToInt(res.correct * 100f / Mathf.Max(1, res.total));
        var sb = new StringBuilder();
        sb.Append("<align=center><size=48><b>").Append(res.correct).Append(" / ").Append(res.total).Append("</b></size>\n<size=18>正答率 ").Append(pct).Append("%</size></align>\n");
        if (!string.IsNullOrEmpty(reward)) sb.Append("\n").Append(reward).Append("\n");
        if (res.wrongs.Count > 0)
        {
            sb.Append("\n").Append(UIKit.Sys("まちがえた問題")).Append("\n");
            foreach (var q in res.wrongs)
            {
                var qq = q.q ?? "";
                sb.Append("\n<b>").Append(UIKit.Esc(QuizBank.Tag(q))).Append("｜").Append(UIKit.Esc(qq.Length > 40 ? qq.Substring(0, 40) + "…" : qq)).Append("</b>\n");
                sb.Append("<size=18>正答: ").Append(UIKit.Esc(string.Join(" / ", q.a.Select(a => a >= 0 && a < q.c.Length ? q.c[a] : "")))).Append("\n\n")
                  .Append(UIKit.Esc(q.e ?? "")).Append("</size>\n");
                if (!string.IsNullOrEmpty(q.r)) sb.Append("<size=16>").Append(UIKit.Dim(UIKit.Esc(q.r))).Append("</size>\n");
            }
        }
        else sb.Append("\n").Append(UIKit.Sys("全問正解! おみごと!")).Append("\n");
        yield return Sheet(title, "結果", sb.ToString(), "とじる");
    }

    /// <summary>TK studyRecord(学習記録)。記録は QuizBank の PlayerPrefs "DR_QREC"(rec/n/c/days)を読む。</summary>
    static IEnumerator StudyRecord()
    {
        var all = QuizBank.All; var idx = Index();
        var rec = new Dictionary<string, int[]>(); int tot = QuizBank.Answered, cor = QuizBank.Correct, days = 0;
        try
        {
            var o = JObject.Parse(SaveStore.GetString("DR_QREC", "{}"));
            if (o["rec"] is JObject ro) foreach (var kv in ro) { var a = kv.Value?.ToObject<int[]>(); if (a != null && a.Length >= 3) rec[kv.Key] = a; }
            if (o["days"] is JObject dd) days = dd.Count;
        }
        catch { }
        int rate = tot > 0 ? Mathf.RoundToInt(cor * 100f / tot) : 0;
        var per = new Dictionary<string, int[]>(); // seen, c, w, wrongNow
        var kai = new Dictionary<int, int[]>();    // seen, ok
        foreach (var kv in rec)
        {
            if (!idx.TryGetValue(kv.Key, out var q)) continue;
            var s = q.s ?? ""; if (!per.TryGetValue(s, out var p)) per[s] = p = new int[4];
            p[0]++; p[1] += kv.Value[0]; p[2] += kv.Value[1]; if (kv.Value[2] == 0) p[3]++;
            if (QuizBank.IsKako(q)) { int k = KaiOf(q); if (!kai.TryGetValue(k, out var kk)) kai[k] = kk = new int[2]; kk[0]++; if (kv.Value[2] == 1) kk[1]++; }
        }
        var kaiN = new Dictionary<int, int>();
        foreach (var q in all) if (QuizBank.IsKako(q)) { int k = KaiOf(q); kaiN.TryGetValue(k, out var n); kaiN[k] = n + 1; }
        int wrongNow = QuizBank.WrongIds().Count;

        var sb = new StringBuilder();
        sb.Append("<align=center><b><size=34>").Append(rec.Count).Append("</size></b> <size=16>解いた問題(全").Append(all.Count).Append("問)</size>　　")
          .Append("<b><size=34>").Append(wrongNow).Append("</size></b> <size=16>復習待ち(最後に誤答)</size>　　")
          .Append("<b><size=34>").Append(days).Append("</size></b> <size=16>学習した日数</size></align>\n\n");
        sb.Append(UIKit.Sys("科目別")).Append("\n<size=18>").Append(UIKit.Dim("科目<pos=55%>解いた<pos=72%>正答率<pos=88%>復習待ち")).Append("\n");
        foreach (var x in Subjects())
        {
            per.TryGetValue(x.Key, out var p);
            string r = p != null && p[1] + p[2] > 0 ? Mathf.RoundToInt(p[1] * 100f / (p[1] + p[2])) + "%" : "-";
            sb.Append(UIKit.Esc(x.Key)).Append("<pos=55%>").Append(p != null ? p[0] : 0).Append("/").Append(x.Value)
              .Append("<pos=72%>").Append(r).Append("<pos=88%>").Append(p != null ? p[3] : 0).Append("\n");
        }
        sb.Append("</size>\n").Append(UIKit.Sys("国試過去問(回別:最後の解答が正解の問題数)")).Append("\n<size=18>").Append(UIKit.Dim("回<pos=40%>解いた<pos=70%>正解")).Append("\n");
        foreach (var k in kaiN.Keys.OrderByDescending(k => k))
        {
            kai.TryGetValue(k, out var kk);
            sb.Append("第").Append(k).Append("回<pos=40%>").Append(kk != null ? kk[0] : 0).Append("/").Append(kaiN[k]).Append("<pos=70%>").Append(kk != null ? kk[1] : 0).Append("\n");
        }
        sb.Append("</size>");
        yield return Sheet("学習記録", "解答 " + tot + "回・正答率 " + rate + "%", sb.ToString(), "とじる");
    }

    /// <summary>TK .qz の 全画面の窓(見出し・本文・下のボタン)。上下で 本文を 送り、決定/取消/ボタンで 閉じる。</summary>
    internal static IEnumerator Sheet(string title, string prog, string body, string button)
    {
        var st = UIKit.Stage(UIRoot.Instance.OverlayLayer, "AcademySheet");
        UIModal.Track(st);
        var dim = UIStyle.MakeImage("Dim", st, UIStyle.WhiteSprite, new Color(0, 0, 0, 0.55f)); UIStyle.Stretch(dim.rectTransform); dim.raycastTarget = true;
        var win = UIKit.Win(st, 22, 14, UIKit.SW - 44, UIKit.SH - 28, "Sheet", true);
        var b = UIKit.Body(win, 20, 10, 20, 10);
        float bw = UIKit.SW - 44 - 40, bh = UIKit.SH - 28 - 20;
        var tt = UIKit.Text(b, "<b>" + UIKit.Esc(title) + "</b>", 22, 0, 0, bw * 0.6f, 32, TextAlignmentOptions.MidlineLeft); tt.color = UIStyle.TitleColor;
        UIKit.Text(b, UIKit.Dim(UIKit.Esc(prog)), 18, bw * 0.4f, 0, bw * 0.6f, 32, TextAlignmentOptions.MidlineRight);
        // 本文(はみ出す分は 上下で 送る)
        var vp = new GameObject("Viewport", typeof(RectTransform), typeof(UnityEngine.UI.RectMask2D)).GetComponent<RectTransform>();
        vp.SetParent(b, false); UIKit.PlaceTL(vp, 0, 40, bw, bh - 40 - 56);
        var txt = UIKit.Text(vp, body, 20, 0, 0, bw, 10, TextAlignmentOptions.TopLeft);
        txt.textWrappingMode = TextWrappingModes.Normal; txt.overflowMode = TextOverflowModes.Overflow;
        txt.ForceMeshUpdate();
        float contentH = Mathf.Max(vp.rect.height, txt.preferredHeight + 8);
        txt.rectTransform.sizeDelta = new Vector2(bw, contentH);
        float maxScroll = Mathf.Max(0, contentH - vp.rect.height), scroll = 0;
        bool closed = false;
        UIKit.Button(b, button, bw / 2 - 90, bh - 48, 180, 44, () => closed = true);
        int open = Time.frameCount;
        while (!closed)
        {
            yield return null;
            if (Time.frameCount == open) continue;
            if (WorldInput.ConfirmDown || WorldInput.CancelDown) break;
            var mv = WorldInput.MoveRepeat;
            float wheel = UnityEngine.InputSystem.Mouse.current != null ? UnityEngine.InputSystem.Mouse.current.scroll.ReadValue().y : 0;
            float d = (mv.y < 0 ? 80 : mv.y > 0 ? -80 : 0) - wheel * 0.5f;
            if (d != 0) { scroll = Mathf.Clamp(scroll + d, 0, maxScroll); var pos = txt.rectTransform.anchoredPosition; pos.y = scroll; txt.rectTransform.anchoredPosition = pos; }
        }
        UIKit.Se("cancel");
        WorldInput.Consume();
        UIKit.Destroy(st);
    }

    internal static void ResetState() { IsOpen = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { IsOpen = false; s_index = null; }
}
