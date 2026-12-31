// 叡智の問い の 出題窓(TK js/quiz.js showQuiz の 移植。画面全体に 重ねる)。
//  はじめは どれも 選んでいない(連打で 勝手に 答えない)。上下で 選択肢、決定で 答える
//  (複数選ぶ 問題は 決定で 印を つけ、→ か「決定」ボタンで 判定)。「賭ける」は ← か ボタン。
//  答えたあと 決定/取消 か「次へ」で 閉じる。長い 問いは 字を 少し 縮め、それでも 余れば 指・上下で 送る。
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DentalRegalia.Battle
{
    /// <summary>「賭ける」の 文(showQuiz の o.bet)</summary>
    public sealed class QuizBet { public string Label = "賭ける", On = "賭けた!", Lead, Desc; }

    public class BattleQuizView : MonoBehaviour
    {
        static readonly string[] LBL = { "a", "b", "c", "d", "e", "f", "g" };
        static readonly Color RightCol = new Color(0.20f, 0.56f, 0.32f, 0.95f), WrongCol = new Color(0.70f, 0.22f, 0.24f, 0.95f);
        static readonly Color RowCol = new Color(0.10f, 0.12f, 0.24f, 0.92f), CurCol = new Color(0.32f, 0.38f, 0.70f, 0.95f), OnCol = new Color(0.55f, 0.48f, 0.16f, 0.95f);
        static readonly Color BetCol = new Color(0.72f, 0.20f, 0.16f, 1f);

        public bool IsOpen { get; private set; }
        public QuizQuestion Question => q;
        /// <summary>答え終えて 解説を 見せているか</summary>
        public bool Answered => answered;
        /// <summary>元の 選択肢 c が、画面の 上から 何番目に 出ているか(検査が 読む)</summary>
        public int IndexOf(int c) => order == null ? -1 : order.IndexOf(c);

        Canvas canvas;
        RectTransform win, view, content, resultBox, timerBack;
        TextMeshProUGUI title, progress, lead, meta, qtext, need, verdict, expl, hint, more;
        Image timerFill;
        Btn goBtn, nextBtn, betBtn;
        readonly List<Image> rowBg = new List<Image>();
        readonly List<TextMeshProUGUI> rowText = new List<TextMeshProUGUI>();

        sealed class Btn { public Image img; public TextMeshProUGUI text; public bool on = true; public RectTransform rt => img.rectTransform; public bool Active { get => img.gameObject.activeSelf; set => img.gameObject.SetActive(value); } }

        QuizQuestion q; QuizBet bet;
        List<int> order;
        readonly HashSet<int> picked = new HashSet<int>();
        int cur = -1, openFrame, ver = -1;
        bool answered, ok, betOn;
        float t0, tAns, timerSec, scroll, contentH, viewH, tail;
        string leadText;
        Action<bool, bool> done;
        Func<bool, bool, string> effect, after;

        public static BattleQuizView Create(Transform parent)
        {
            var go = new GameObject("BattleQuiz");
            // 別の Canvas(UIRoot の層)の中に入れると、入れ子の Canvas は画面の大きさを受け取れず 100×100 に潰れる。
            // その時は独立した最上位の Canvas として作る(学院の問題演習・叡智の塔の書見台)。
            if (parent != null && parent.GetComponentInParent<Canvas>(true) == null) go.transform.SetParent(parent, false);
            var v = go.AddComponent<BattleQuizView>();
            v.Build();
            return v;
        }

        void Build()
        {
            canvas = UIStyle.CreateCanvas("QuizCanvas", 80, transform); UILayout.Attach(canvas);
            var root = (RectTransform)canvas.transform;
            var dim = UIStyle.MakeImage("Dim", root, UIStyle.WhiteSprite, new Color(0, 0, 0, 0.55f)); UIStyle.Stretch(dim.rectTransform); dim.raycastTarget = true;
            win = UIStyle.MakeWindow("Window", root).rectTransform;
            title = Txt("Title", win, 22, TextAlignmentOptions.Left, UIStyle.TitleColor); title.fontStyle = FontStyles.Bold; title.textWrappingMode = TextWrappingModes.NoWrap;
            progress = Txt("Prog", win, 18, TextAlignmentOptions.Right, UIStyle.DimColor); progress.textWrappingMode = TextWrappingModes.NoWrap;
            lead = Txt("Lead", win, 18, TextAlignmentOptions.TopLeft, UIStyle.CrisisColor);

            view = UIStyle.NewRect("View", win); view.gameObject.AddComponent<RectMask2D>();
            var vi = view.gameObject.AddComponent<Image>(); vi.color = new Color(0, 0, 0, 0); vi.raycastTarget = true; Tap.Add(view.gameObject, this, -1);
            content = UIStyle.NewRect("Content", view);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = Vector2.one; content.pivot = new Vector2(0.5f, 1);
            meta = Txt("Meta", content, 16, TextAlignmentOptions.TopLeft, UIStyle.SysColor);
            qtext = Txt("Q", content, 22, TextAlignmentOptions.TopLeft, UIStyle.TextColor);
            need = Txt("Need", content, 17, TextAlignmentOptions.TopLeft, UIStyle.CrisisColor);
            for (int i = 0; i < LBL.Length; i++)
            {
                var row = UIStyle.MakeImage("C" + i, content, UIStyle.SelectSprite, RowCol); row.type = Image.Type.Sliced; row.raycastTarget = true; Tap.Add(row.gameObject, this, i);
                rowText.Add(Txt("T", row.transform, 20, TextAlignmentOptions.MidlineLeft, UIStyle.TextColor)); rowBg.Add(row);
            }
            resultBox = UIStyle.NewRect("Result", content);
            var rb = UIStyle.MakeImage("Bg", resultBox, UIStyle.WhiteSprite, new Color(0, 0, 0, 0.35f)); UIStyle.Stretch(rb.rectTransform);
            verdict = Txt("Verdict", resultBox, 21, TextAlignmentOptions.TopLeft, UIStyle.TextColor); verdict.fontStyle = FontStyles.Bold;
            expl = Txt("Exp", resultBox, 18, TextAlignmentOptions.TopLeft, UIStyle.TextColor);

            timerBack = UIStyle.MakeImage("TimerBack", win, UIStyle.WhiteSprite, UIStyle.GaugeBack).rectTransform;
            timerFill = UIStyle.MakeImage("Fill", timerBack, UIStyle.WhiteSprite, UIStyle.HpColor); UIStyle.Stretch(timerFill.rectTransform);
            timerFill.type = Image.Type.Filled; timerFill.fillMethod = Image.FillMethod.Horizontal;
            more = Txt("More", win, 16, TextAlignmentOptions.Center, UIStyle.TitleColor); more.text = "▼ つづきが あります";
            hint = Txt("Hint", win, 16, TextAlignmentOptions.MidlineLeft, UIStyle.DimColor);
            betBtn = MakeButton("Bet", ToggleBet); goBtn = MakeButton("Go", () => { if (!answered && picked.Count == q.a.Length) Judge(false); }); nextBtn = MakeButton("Next", () => { if (answered) Finish(); });
            goBtn.text.text = "決定"; nextBtn.text.text = "次へ ▶";
            canvas.gameObject.SetActive(false);
        }

        static TextMeshProUGUI Txt(string n, Transform p, float size, TextAlignmentOptions al, Color c) => UIStyle.MakeText(n, p, "", size, al, c);
        static void Band(RectTransform rt, float top, float h, float left, float right)
        {
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1);
            rt.offsetMin = new Vector2(left, -top - h); rt.offsetMax = new Vector2(-right, -top);
        }
        Btn MakeButton(string name, Action onClick)
        {
            var img = UIStyle.MakeImage("Btn_" + name, win, UIStyle.SelectSprite, CurCol); img.type = Image.Type.Sliced; img.raycastTarget = true;
            var t = Txt("T", img.transform, 20, TextAlignmentOptions.Center, UIStyle.TextColor); UIStyle.Stretch(t.rectTransform);
            var b = new Btn { img = img, text = t };
            var u = img.gameObject.AddComponent<Button>(); u.transition = Selectable.Transition.None; var nav = u.navigation; nav.mode = Navigation.Mode.None; u.navigation = nav;
            u.onClick.AddListener(() => { if (b.on && IsOpen && Time.frameCount != openFrame) onClick(); });
            img.gameObject.SetActive(false); return b;
        }

        /// <summary>出題する(賭けない)。done(正解か)。</summary>
        public void Show(QuizQuestion question, string titleText, string progressText, string lead, int timer, Func<bool, string> effectText, Action<bool> onDone)
            => Show(question, titleText, progressText, lead, timer, effectText == null ? (Func<bool, bool, string>)null : (o, b) => effectText(o), (o, b) => onDone?.Invoke(o));

        /// <summary>出題する。betOpt が あれば「賭ける」を 出す。afterText は 答えた 後の 右上の 字。done(正解か, 賭けたか)。</summary>
        public void Show(QuizQuestion question, string titleText, string progressText, string leadLine, int timer, Func<bool, bool, string> effectText, Action<bool, bool> onDone, QuizBet betOpt = null, Func<bool, bool, string> afterText = null)
        {
            q = question; done = onDone; effect = effectText; after = afterText; bet = betOpt; timerSec = timer; leadText = leadLine ?? "";
            order = QuizBank.ShuffledOrder(q); picked.Clear(); cur = -1; answered = ok = betOn = false; scroll = 0;
            title.text = titleText; progress.text = progressText ?? ""; lead.text = leadText;
            meta.text = $"【{q.s}】 {q.t}  ／ {QuizBank.Tag(q)}"; qtext.text = q.q;
            need.text = q.a.Length > 1 ? $"{q.a.Length}つ選んで「決定」(キーボードは → で決定)" : "";
            for (int i = 0; i < rowBg.Count; i++)
            {
                bool on = i < order.Count; rowBg[i].gameObject.SetActive(on);
                if (on) rowText[i].text = $"<b><color=#ffd66e>{LBL[i]}</color></b>  {q.c[order[i]]}";
            }
            resultBox.gameObject.SetActive(false);
            timerBack.gameObject.SetActive(timer > 0); timerFill.fillAmount = 1;
            nextBtn.Active = false; goBtn.Active = q.a.Length > 1; betBtn.Active = bet != null; PaintBet();
            canvas.gameObject.SetActive(true);
            IsOpen = true; openFrame = Time.frameCount; t0 = Time.unscaledTime;
            Paint(); ver = UILayout.Version; Layout();
        }

        void PaintBet()
        {
            hint.color = UIStyle.DimColor; hint.text = bet != null && !answered ? bet.Desc : "";
            if (bet == null) return;
            betBtn.text.text = betOn ? bet.On : (UILayout.Touch ? "" : "◀ ") + bet.Label; betBtn.img.color = betOn ? BetCol : CurCol;
            lead.text = betOn && !string.IsNullOrEmpty(bet.Lead) ? bet.Lead : leadText;
        }
        void ToggleBet() { if (bet == null || answered) return; betOn = !betOn; Sfx.Play("cursor"); PaintBet(); }

        static float Height(TextMeshProUGUI t, float w, float size) { t.fontSize = size; return string.IsNullOrEmpty(t.text) ? 0 : Mathf.Ceil(t.GetPreferredValues(t.text, w, 0).y); }

        void Layout()
        {
            bool port = UILayout.Portrait; float FW = UILayout.FullW, FH = UILayout.FullH, W = port ? FW - 12 : Mathf.Min(FW - 24, 940), H = FH - (port ? 12 : 16);
            win.anchorMin = win.anchorMax = win.pivot = new Vector2(0.5f, 0.5f); win.sizeDelta = new Vector2(W, H); win.anchoredPosition = Vector2.zero;
            float pad = port ? 16 : 22, iw = W - pad * 2, top = 12;
            title.fontSize = port ? 20 : 22; progress.fontSize = port ? 16 : 18;
            float pw = progress.text.Length == 0 ? 0 : progress.GetPreferredValues(progress.text).x + 4, tw = title.GetPreferredValues(title.text).x;
            Band(title.rectTransform, top, 30, pad, pad);
            if (tw + pw + 12 > iw) { Band(progress.rectTransform, top + 28, 24, pad, pad); top += 24; } else Band(progress.rectTransform, top, 30, pad, pad);
            top += 34;
            float lh = Height(lead, iw, port ? 17 : 18); if (bet != null && !string.IsNullOrEmpty(bet.Lead)) lh = Mathf.Max(lh, lead.GetPreferredValues(bet.Lead, iw, 0).y);
            Band(lead.rectTransform, top, lh, pad, pad); if (lh > 0) top += lh + 6;
            // 足もと:ボタンの 列(縦では 手がかりの 字を 上に)
            float bh = Mathf.Max(46, UILayout.Hit), foot = bh + 20, bx = 0; bool two = port && bet != null;
            foreach (var b in new[] { nextBtn, goBtn, betBtn }) if (b.Active) { float bw = Mathf.Max(b == betBtn ? 150 : 132, bh * 1.6f); b.rt.anchorMin = b.rt.anchorMax = b.rt.pivot = new Vector2(1, 0); b.rt.anchoredPosition = new Vector2(-pad - bx, 11); b.rt.sizeDelta = new Vector2(bw, bh); bx += bw + 10; }
            float hh = two ? 44 : bh; hint.rectTransform.anchorMin = Vector2.zero; hint.rectTransform.anchorMax = new Vector2(1, 0); hint.rectTransform.pivot = new Vector2(0.5f, 0);
            hint.rectTransform.offsetMin = new Vector2(pad, two ? bh + 14 : 11); hint.rectTransform.offsetMax = new Vector2(two ? -pad : -pad - bx, (two ? bh + 14 : 11) + hh); if (two) foot += 46;
            if (timerSec > 0) { timerBack.anchorMin = Vector2.zero; timerBack.anchorMax = new Vector2(1, 0); timerBack.pivot = new Vector2(0.5f, 0); timerBack.offsetMin = new Vector2(pad, foot); timerBack.offsetMax = new Vector2(-pad, foot + 6); foot += 12; }
            view.anchorMin = Vector2.zero; view.anchorMax = Vector2.one; view.offsetMin = new Vector2(pad, foot); view.offsetMax = new Vector2(-pad, -top); viewH = H - top - foot;
            for (float k = 1f; ; k -= 0.05f)
            {
                contentH = Flow(iw, k, port); if (contentH <= viewH || k <= 0.81f) break;
            }
            content.sizeDelta = new Vector2(0, contentH);
            more.rectTransform.anchorMin = Vector2.zero; more.rectTransform.anchorMax = new Vector2(1, 0); more.rectTransform.pivot = new Vector2(0.5f, 0); more.rectTransform.offsetMin = new Vector2(0, foot - 2); more.rectTransform.offsetMax = new Vector2(0, foot + 20);
            Scroll(scroll);
        }

        float Flow(float w, float k, bool port)
        {
            float y = 0; float S(float v) => Mathf.Round(v * k);
            float h = Height(meta, w, S(16)); Band(meta.rectTransform, y, h, 0, 0); y += h + 6;
            h = Height(qtext, w, S(port ? 21 : 22)); Band(qtext.rectTransform, y, h, 0, 0); y += h + 8;
            h = Height(need, w, S(17)); Band(need.rectTransform, y, h, 0, 0); if (h > 0) y += h + 6;
            float min = Mathf.Max(40, UILayout.Touch ? UILayout.Hit : 0);
            for (int i = 0; i < order.Count && i < rowBg.Count; i++)
            {
                float th = Height(rowText[i], w - 28, S(20)); h = Mathf.Max(min, th + 12); tail = 6 + (h - th) / 2; Band(rowBg[i].rectTransform, y, h, 0, 0); UIStyle.Stretch(rowText[i].rectTransform, 14, 2, 14, 2); y += h + 6;
            }
            if (answered)
            {
                tail = 0; y += 4; float a = Height(verdict, w - 24, S(21)), b = Height(expl, w - 24, S(18));
                Band(resultBox, y, a + b + 26, 0, 0); Band(verdict.rectTransform, 8, a, 12, 12); Band(expl.rectTransform, 14 + a, b, 12, 12); y += a + b + 26;
            }
            return y;
        }

        void Scroll(float v)
        {
            scroll = Mathf.Clamp(v, 0, Mathf.Max(0, contentH - viewH)); content.anchoredPosition = new Vector2(0, scroll);
            // 最後の 選択肢の 下の 余白だけが 隠れて いる ときは「つづき」と 言わない
            more.gameObject.SetActive(contentH - viewH - scroll > 8 + tail);
        }
        void Reveal(int i) { if (i < 0) return; var r = rowBg[i].rectTransform; float a = -r.offsetMax.y, b = -r.offsetMin.y; if (a < scroll) Scroll(a); else if (b > scroll + viewH) Scroll(b - viewH); }

        void Paint()
        {
            for (int i = 0; i < order.Count && i < rowBg.Count; i++)
            {
                int c = order[i]; Color col = RowCol;
                if (answered) { if (q.a.Contains(c)) col = RightCol; else if (picked.Contains(c)) col = WrongCol; }
                else if (picked.Contains(c)) col = OnCol;
                else if (i == cur) col = CurCol;
                rowBg[i].color = col;
            }
            goBtn.on = !answered && picked.Count == q.a.Length; goBtn.text.alpha = goBtn.on ? 1 : 0.45f;
        }

        void OnTap(int i)
        {
            if (!IsOpen || answered || i < 0 || i >= order.Count || Time.unscaledTime - t0 < 0.2f) return;
            cur = i; Choose(i);
        }

        void Choose(int i)
        {
            if (answered) return;
            int c = order[i];
            if (q.a.Length == 1) { picked.Clear(); picked.Add(c); Paint(); Judge(false); return; }
            if (picked.Contains(c)) picked.Remove(c); else if (picked.Count < q.a.Length) picked.Add(c); else { Sfx.Play("buzzer"); return; }
            Sfx.Play("cursor"); Paint();
        }

        void Judge(bool timeout)
        {
            if (answered) return; answered = true; tAns = Time.unscaledTime;
            ok = !timeout && QuizBank.Judge(q, picked);
            Sfx.Play(ok ? "correct" : "wrong");   // TK quiz.js: se(ok ? 'correct' : 'wrong')
            QuizBank.RecAnswer(q, ok);
            if (after != null) progress.text = after(ok, betOn);
            string ans = string.Join("・", q.a.Select(a => LBL[order.IndexOf(a)]));
            string eff = effect != null ? effect(ok, betOn) : "";
            verdict.text = $"<color=#{(ok ? "7dff95" : "ff7070")}>{(ok ? "正解!" : timeout ? "時間切れ…" : "不正解…")}</color>  <size=80%>正答 {ans}</size>" + (string.IsNullOrEmpty(eff) ? "" : $"  <size=80%><color=#ffe9a0>{eff}</color></size>");
            expl.text = "<color=#b4ccff>解説</color>  " + (string.IsNullOrEmpty(q.e) ? "(解説なし)" : q.e) + (string.IsNullOrEmpty(q.r) ? "" : $"\n<size=80%><color=#9aa0b8>{q.r}</color></size>");
            resultBox.gameObject.SetActive(true); timerBack.gameObject.SetActive(false); timerSec = 0;
            goBtn.Active = false; betBtn.Active = false; nextBtn.Active = true; hint.text = "";
            Paint(); Layout();
            Scroll(Mathf.Min(-resultBox.offsetMax.y - 60, contentH));   // 正誤と 解説が 見える ところまで 送る
        }

        /// <summary>テスト用:今 出ている 問いに 答えて 閉じる</summary>
        public void AutoAnswer(bool right, bool withBet = false)
        {
            if (!IsOpen) return;
            if (!answered)
            {
                if (withBet && bet != null && !betOn) ToggleBet();
                picked.Clear(); if (right) foreach (var a in q.a) picked.Add(a); else picked.Add(Enumerable.Range(0, q.c.Length).First(i => !q.a.Contains(i)));
                Judge(false);
            }
            Finish();
        }

        void Finish()
        {
            if (!IsOpen) return;
            IsOpen = false; canvas.gameObject.SetActive(false);
            WorldInput.Consume();
            var cb = done; done = null; cb?.Invoke(ok, betOn);
        }

        void Update()
        {
            if (!IsOpen || Time.frameCount == openFrame) return;
            if (ver != UILayout.Version) { ver = UILayout.Version; Layout(); }
            var mv = WorldInput.MoveRepeat;
            if (answered)
            {
                if (mv.y != 0) Scroll(scroll - mv.y * 80);
                if ((WorldInput.ConfirmDown || WorldInput.CancelDown) && Time.unscaledTime - tAns > 0.3f) Finish();
                return;
            }
            if (timerSec > 0)
            {
                float r = 1 - (Time.unscaledTime - t0) / timerSec;
                timerFill.fillAmount = Mathf.Max(0, r); timerFill.color = r < 0.3f ? UIStyle.DeadColor : UIStyle.HpColor;
                if (r <= 0) { Judge(true); return; }
            }
            if (mv.y != 0) { cur = cur < 0 ? (mv.y < 0 ? 0 : order.Count - 1) : (cur + (mv.y < 0 ? 1 : -1) + order.Count) % order.Count; Sfx.Play("cursor"); Paint(); Reveal(cur); }
            else if (mv.x < 0 && bet != null) ToggleBet();
            else if (mv.x > 0 && q.a.Length > 1 && picked.Count == q.a.Length) { Judge(false); return; }
            bool ready = Time.unscaledTime - t0 > 0.35f;
            if (WorldInput.ConfirmDown && ready)
            {
                if (cur < 0) { hint.text = "▲▼で 答えを えらんでください"; hint.color = UIStyle.CrisisColor; return; }
                Choose(cur); return;
            }
            // 数字で 直接(quiz.js 95)
            var kb = Keyboard.current;
            if (kb != null && ready)
                for (int k = 0; k < Digits.Length; k++)
                    if (kb[Digits[k]].wasPressedThisFrame && (k % 5) < order.Count) { cur = k % 5; Choose(cur); return; }
        }
        static readonly Key[] Digits = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Numpad1, Key.Numpad2, Key.Numpad3, Key.Numpad4, Key.Numpad5 };   // a〜e は WASD と ぶつかるので 数字だけ

        /// <summary>選択肢の タップと、指・車輪の 送り</summary>
        class Tap : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IScrollHandler
        {
            BattleQuizView v; int i;
            public static void Add(GameObject g, BattleQuizView v, int i) { var t = g.AddComponent<Tap>(); t.v = v; t.i = i; }
            public void OnPointerClick(PointerEventData e) { if (!e.dragging) v.OnTap(i); }
            public void OnBeginDrag(PointerEventData e) { }
            public void OnDrag(PointerEventData e) => v.Scroll(v.scroll + e.delta.y / Mathf.Max(0.01f, UILayout.Scale));
            public void OnScroll(PointerEventData e) => v.Scroll(v.scroll - Mathf.Clamp(e.scrollDelta.y, -3f, 3f) * 40);
        }
    }
}
