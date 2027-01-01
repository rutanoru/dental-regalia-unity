// 叡智の問い の 出題窓(TK js/quiz.js showQuiz の 移植。画面全体に 重ねる)。
//  はじめは どれも 選んでいない(連打で 勝手に 答えない)。上下で 選択肢、決定で 答える
//  (複数選ぶ 問題は 決定で 印を つけ、→ か「決定」ボタンで 判定)。「賭ける」は ← か ボタン。
//  答えたあと 決定/取消 か「次へ」で 閉じる。形は TK の 出題窓(index.html .qz)と 同じ 寸法:
//  字は 15〜21px、横の 電話は 画面いっぱいで 左に 問い・右に 選択肢、縦と パソコンは 中身の 高さの 窓。
//  余れば 字を 12px まで 縮め、それでも 余れば 指・上下で 送る。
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
        static readonly Color TopCol = new Color32(30, 48, 116, 255), BotCol = new Color32(12, 20, 64, 255), BtnCol = new Color32(0x2c, 0x4c, 0xb0, 255), BtnEdge = new Color32(0xe6, 0xea, 0xf6, 255);
        static readonly Color LeadCol = new Color32(0xff, 0xe0, 0x70, 255), BetCol = new Color32(0xb8, 0x32, 0x2a, 255), BetEdge = new Color32(0xff, 0xd2, 0x7a, 255), TimerCol = new Color32(0x48, 0xc8, 0xf4, 255), TimerLow = new Color32(0xf0, 0x50, 0x50, 255);
        static readonly Color[] TagCol = { new Color32(0x3c, 0x5a, 0xb0, 255), new Color32(0x6a, 0x4a, 0xa0, 255), new Color32(0x2c, 0x7a, 0x6a, 255) };

        public bool IsOpen { get; private set; }
        public QuizQuestion Question => q;
        /// <summary>答え終えて 解説を 見せているか</summary>
        public bool Answered => answered;
        /// <summary>元の 選択肢 c が、画面の 上から 何番目に 出ているか(検査が 読む)</summary>
        public int IndexOf(int c) => order == null ? -1 : order.IndexOf(c);

        Canvas canvas;
        RectTransform win, view, content, resultBox, timerBack, headLine, footLine, leadBg, expBox, moreBg;
        TextMeshProUGUI title, progress, lead, qtext, verdict, eff, exph, expl, refs, hint, more;
        Image timerFill;
        Btn goBtn, nextBtn, betBtn, expBtn;
        readonly List<Row> rows = new List<Row>();
        readonly Image[] tagBg = new Image[3]; readonly TextMeshProUGUI[] tagText = new TextMeshProUGUI[3];

        sealed class Row { public Image edge, fill, cursor, dot; public TextMeshProUGUI letter, text; public RectTransform rt => edge.rectTransform; public float y, h; }
        sealed class Btn { public Image edge, img; public TextMeshProUGUI text; public CanvasGroup cg; public bool on = true; public RectTransform rt => edge.rectTransform; public bool Active { get => edge.gameObject.activeSelf; set => edge.gameObject.SetActive(value); } }

        QuizQuestion q; QuizBet bet;
        List<int> order;
        readonly HashSet<int> picked = new HashSet<int>();
        int cur = -1, openFrame, ver = -1;
        bool answered, ok, betOn;
        bool showExp;
        float t0, tAns, timerSec, scroll, contentH, viewH, tail, U = 1, fs = 15, fsQ = 15, viewTop, winH;
        string leadText;
        Action<bool, bool> done;
        Func<bool, bool, string> effect, after;

        public static BattleQuizView Create(Transform parent)
        {
            var go = new GameObject("BattleQuiz");
            // 別の Canvas(UIRoot の層)の中に入れると、入れ子の Canvas は画面の大きさを受け取れず 100×100 に潰れる。
            // その時は独立した最上位の Canvas として作る(学院の問題演習・叡智の塔の書見台)。
            var over = parent != null ? parent.GetComponentInParent<Canvas>(true) : null;
            if (parent != null && over == null) go.transform.SetParent(parent, false);
            var v = go.AddComponent<BattleQuizView>();
            v.Build();
            if (over != null) v.canvas.sortingOrder = over.rootCanvas.sortingOrder + 10;   // 頼んだ 画面(学院の 背景など)より 手前。TK の #ov
            return v;
        }

        void Build()
        {
            canvas = UIStyle.CreateCanvas("QuizCanvas", 80, transform); UILayout.Attach(canvas);
            var root = (RectTransform)canvas.transform;
            var dim = UIStyle.MakeImage("Dim", root, UIStyle.WhiteSprite, new Color(0, 0, 0, 0.55f)); UIStyle.Stretch(dim.rectTransform); dim.raycastTarget = true;
            win = UIStyle.MakeWindow("Window", root).rectTransform;
            title = Txt("Title", win, 22, TextAlignmentOptions.Left, UIStyle.TitleColor); title.fontStyle = FontStyles.Bold; title.textWrappingMode = TextWrappingModes.NoWrap;
            progress = Txt("Prog", win, 18, TextAlignmentOptions.Right, new Color32(0xc8, 0xd0, 0xe8, 255)); progress.textWrappingMode = TextWrappingModes.NoWrap;
            headLine = UIStyle.MakeImage("HeadLine", win, UIStyle.WhiteSprite, Color.white).rectTransform; footLine = UIStyle.MakeImage("FootLine", win, UIStyle.WhiteSprite, Color.white).rectTransform;
            leadBg = UIStyle.MakeImage("LeadBg", win, UIStyle.WhiteSprite, Color.white).rectTransform;
            lead = Txt("Lead", win, 18, TextAlignmentOptions.TopLeft, UIStyle.TextColor);

            view = UIStyle.NewRect("View", win); view.gameObject.AddComponent<RectMask2D>();
            var vi = view.gameObject.AddComponent<Image>(); vi.color = new Color(0, 0, 0, 0); vi.raycastTarget = true; Tap.Add(view.gameObject, this, -1);
            content = UIStyle.NewRect("Content", view);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = Vector2.one; content.pivot = new Vector2(0.5f, 1);
            for (int i = 0; i < 3; i++) { tagBg[i] = Round("Tag" + i, content, TagCol[i]); tagText[i] = Txt("T", tagBg[i].transform, 16, TextAlignmentOptions.Center, Color.white); tagText[i].textWrappingMode = TextWrappingModes.NoWrap; UIStyle.Stretch(tagText[i].rectTransform); }
            qtext = Txt("Q", content, 22, TextAlignmentOptions.TopLeft, Color.white);
            for (int i = 0; i < LBL.Length; i++)
            {
                var r = new Row { edge = Round("C" + i, content, Color.white) }; r.edge.raycastTarget = true; Tap.Add(r.edge.gameObject, this, i);
                r.fill = Round("Fill", r.edge.transform, Color.white);
                r.cursor = UIStyle.MakeImage("Cursor", r.edge.transform, UIStyle.CursorSprite, Color.white); r.cursor.type = Image.Type.Sliced; UIStyle.Stretch(r.cursor.rectTransform);
                r.dot = Round("Dot", r.edge.transform, Color.white); r.letter = Txt("L", r.dot.transform, 20, TextAlignmentOptions.Center, Color.white); r.letter.fontStyle = FontStyles.Bold; r.letter.text = LBL[i]; r.letter.textWrappingMode = TextWrappingModes.NoWrap; UIStyle.Stretch(r.letter.rectTransform);
                r.text = Txt("T", r.edge.transform, 20, TextAlignmentOptions.TopLeft, Color.white); rows.Add(r);
            }
            timerBack = Round("TimerBack", content, UIStyle.GaugeBack).rectTransform;
            timerFill = UIStyle.MakeImage("Fill", timerBack, UIStyle.WhiteSprite, TimerCol); UIStyle.Stretch(timerFill.rectTransform);
            timerFill.type = Image.Type.Filled; timerFill.fillMethod = Image.FillMethod.Horizontal;
            resultBox = UIStyle.NewRect("Result", content);
            verdict = Txt("Verdict", resultBox, 21, TextAlignmentOptions.TopLeft, Color.white);
            eff = Txt("Effect", resultBox, 18, TextAlignmentOptions.TopLeft, UIStyle.TitleColor); eff.fontStyle = FontStyles.Bold;
            expBox = Round("ExpBox", resultBox, new Color(0, 0, 0, UIStyle.Dk(0.25f))).rectTransform;
            exph = Txt("ExpHead", expBox, 18, TextAlignmentOptions.TopLeft, UIStyle.SysColor); exph.fontStyle = FontStyles.Bold; exph.text = "解説";
            expl = Txt("Exp", expBox, 18, TextAlignmentOptions.TopLeft, Color.white); refs = Txt("Ref", expBox, 16, TextAlignmentOptions.TopLeft, new Color32(0xb8, 0xc0, 0xd8, 255));

            moreBg = UIStyle.MakeImage("MoreBg", win, UIStyle.WhiteSprite, new Color(0, 0, 20 / 255f, UIStyle.Dk(0.55f))).rectTransform;
            more = Txt("More", moreBg, 16, TextAlignmentOptions.Center, LeadCol); more.text = "▼ つづきが あります"; UIStyle.Stretch(more.rectTransform);
            hint = Txt("Hint", win, 16, TextAlignmentOptions.MidlineLeft, LeadCol);
            betBtn = MakeButton("Bet", win, ToggleBet); goBtn = MakeButton("Go", win, () => { if (!answered && picked.Count == q.a.Length) Judge(false); }); nextBtn = MakeButton("Next", win, () => { if (answered) Finish(); });
            expBtn = MakeButton("ShowExp", resultBox, ShowExplanation);
            goBtn.text.text = "決定"; nextBtn.text.text = "次へ ▶";
            canvas.gameObject.SetActive(false);
        }

        static TextMeshProUGUI Txt(string n, Transform p, float size, TextAlignmentOptions al, Color c) => UIStyle.MakeText(n, p, "", size, al, c);
        static void Put(RectTransform rt, float x, float y, float w, float h) => UIKit.PlaceTL(rt, x, y, w, h);

        // ---- 角丸 ----
        static Sprite s_round;
        /// <summary>角丸の 地。丸みは Radius で 決める(半分以上なら 丸)。</summary>
        static Sprite RoundSprite()
        {
            if (s_round != null) return s_round;
            const int S = 64; var tex = new Texture2D(S, S, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave }; var px = new Color[S * S];
            for (int y = 0; y < S; y++) for (int x = 0; x < S; x++) { float dx = x + 0.5f - S / 2f, dy = y + 0.5f - S / 2f; px[y * S + x] = new Color(1, 1, 1, Mathf.Clamp01(S / 2f - Mathf.Sqrt(dx * dx + dy * dy))); }
            tex.SetPixels(px); tex.Apply(true, true);
            s_round = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(31, 31, 31, 31)); s_round.hideFlags = HideFlags.DontSave; return s_round;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetStatics() => s_round = null;
        static Image Round(string n, Transform p, Color c) { var i = UIStyle.MakeImage(n, p, RoundSprite(), c); i.type = Image.Type.Sliced; return i; }
        static void Radius(Image i, float r) => i.pixelsPerUnitMultiplier = 32f / Mathf.Max(1f, r);

        Btn MakeButton(string name, Transform parent, Action onClick)
        {
            var edge = Round("Btn_" + name, parent, BtnEdge); edge.raycastTarget = true; var img = Round("Fill", edge.transform, BtnCol);
            var t = Txt("T", edge.transform, 20, TextAlignmentOptions.Center, Color.white); t.fontStyle = FontStyles.Bold; t.textWrappingMode = TextWrappingModes.NoWrap; UIStyle.Stretch(t.rectTransform);
            var b = new Btn { edge = edge, img = img, text = t, cg = edge.gameObject.AddComponent<CanvasGroup>() };
            var u = edge.gameObject.AddComponent<Button>(); u.transition = Selectable.Transition.None; var nav = u.navigation; nav.mode = Navigation.Mode.None; u.navigation = nav;
            u.onClick.AddListener(() => { if (b.on && IsOpen && Time.frameCount != openFrame) onClick(); });
            edge.gameObject.SetActive(false); return b;
        }

        /// <summary>出題する(賭けない)。done(正解か)。</summary>
        public void Show(QuizQuestion question, string titleText, string progressText, string lead, int timer, Func<bool, string> effectText, Action<bool> onDone)
            => Show(question, titleText, progressText, lead, timer, effectText == null ? (Func<bool, bool, string>)null : (o, b) => effectText(o), (o, b) => onDone?.Invoke(o));

        /// <summary>出題する。betOpt が あれば「賭ける」を 出す。afterText は 答えた 後の 右上の 字。done(正解か, 賭けたか)。</summary>
        public void Show(QuizQuestion question, string titleText, string progressText, string leadLine, int timer, Func<bool, bool, string> effectText, Action<bool, bool> onDone, QuizBet betOpt = null, Func<bool, bool, string> afterText = null)
        {
            q = question; done = onDone; effect = effectText; after = afterText; bet = betOpt; timerSec = timer; leadText = leadLine ?? "";
            order = QuizBank.ShuffledOrder(q); picked.Clear(); cur = -1; answered = ok = betOn = showExp = false; scroll = 0;
            title.text = titleText; progress.text = progressText ?? ""; lead.text = leadText;
            tagText[0].text = UIKit.Esc(q.s); tagText[1].text = UIKit.Esc(q.t); tagText[2].text = UIKit.Esc(QuizBank.Tag(q));
            qtext.text = UIKit.Esc(q.q) + (q.a.Length > 1 ? $"\n<b><color=#ffd060>{q.a.Length}つ選んで「決定」{(UILayout.Touch ? "" : "(キーボードは → で決定)")}</color></b>" : "");
            for (int i = 0; i < rows.Count; i++)
            {
                bool on = i < order.Count; rows[i].edge.gameObject.SetActive(on);
                if (on) rows[i].text.text = UIKit.Esc(q.c[order[i]]);
            }
            resultBox.gameObject.SetActive(false);
            timerFill.fillAmount = 1;
            nextBtn.Active = false; goBtn.Active = q.a.Length > 1; betBtn.Active = bet != null; PaintBet();
            canvas.gameObject.SetActive(true);
            UIModal.BeginQuiz(this); IsOpen = true; openFrame = Time.frameCount; t0 = Time.unscaledTime;
            ver = UILayout.Version; Layout();
        }

        void PaintBet()
        {
            hint.text = bet != null && !answered ? bet.Desc : "";
            if (bet == null) return;
            betBtn.text.text = betOn ? bet.On : (UILayout.Touch ? "" : "◀ ") + bet.Label; betBtn.img.color = betOn ? BetCol : BtnCol; betBtn.edge.color = betOn ? BetEdge : BtnEdge;
            lead.text = betOn && !string.IsNullOrEmpty(bet.Lead) ? bet.Lead : leadText;
        }
        void ToggleBet() { if (bet == null || answered) return; betOn = !betOn; Sfx.Play("cursor"); PaintBet(); Layout(); }

        // ---------------- 置き方(TK の 寸法。px に U を 掛けると この 画面の 座標) ----------------
        /// <summary>字を 決め、行の 送り(字の 何倍か)に 合わせた 高さを 返す。</summary>
        static float Height(TextMeshProUGUI t, float w, float size, float line)
        {
            t.fontSize = size; var fi = t.font.faceInfo; float b = fi.lineHeight / fi.pointSize * fi.scale; t.lineSpacing = (line - b) * 100;
            return string.IsNullOrEmpty(t.text) ? 0 : Mathf.Ceil(t.GetPreferredValues(t.text, w, 0).y + (line - b) * size);
        }
        /// <summary>Height の 高さの 箱に、行の 余りを 上下 半分ずつにして 置く。</summary>
        static void PutText(TextMeshProUGUI t, float x, float y, float w, float h, float line) { var fi = t.font.faceInfo; float d = (line - fi.lineHeight / fi.pointSize * fi.scale) * t.fontSize / 2; Put(t.rectTransform, x, y + d, w, h - d); }

        /// <summary>窓の 地(上から 下へ 濃く なる)に fg を a の 濃さで 重ねた 色。色の 計算が リニアなので、重ねた 後の 色を 塗る。</summary>
        Color Over(float y, Color fg, float a) { var c = Color.Lerp(Color.Lerp(TopCol, BotCol, Mathf.Clamp01(y / Mathf.Max(1, winH))), fg, a); c.a = 1; return c; }

        void Layout()
        {
            bool port = UILayout.Portrait, touch = UILayout.Touch; float FW = UILayout.FullW, FH = UILayout.FullH; U = UILayout.Px;
            bool phone = !port && FH / U <= 480;
            if (!port && !phone) U = Mathf.Max(U, 0.8125f);   // 大きな 画面では ほかの 窓と いっしょに 大きく
            float cssW = FW / U; bool small = cssW <= 480; float b0 = phone ? 15 : Mathf.Clamp(0.009f * cssW + 10, 15, 21);
            float W = phone ? FW : Mathf.Min(0.96f * FW, 920 * U), maxH = phone ? FH : 0.96f * FH;
            if (!answered) for (fs = b0; ; fs = Mathf.Max(12, fs - 0.5f)) { if (Build(W, maxH, phone, small, touch) || fs <= 12) { fsQ = fs; break; } }
            else { fs = Mathf.Min(fsQ, b0); Build(W, maxH, phone, small, touch); }   // 答えた 後は 縮めず 送る(TK)
            win.anchorMin = win.anchorMax = win.pivot = new Vector2(0.5f, 0.5f); win.sizeDelta = new Vector2(W, winH); win.anchoredPosition = Vector2.zero;
            Paint(); Scroll(scroll);
        }

        /// <summary>いまの fs で 全部 置く。中身が 送らずに 収まれば true。</summary>
        bool Build(float W, float maxH, bool phone, bool small, bool touch)
        {
            const float B = 5; float P(float px) => px * U; float F = fs * U, hx = B + P(phone ? 12 : 16), hy = P(phone ? 3 : 10), iw = W - hx * 2, top = B, lh = 1.4f * F;
            // 見出し
            title.fontSize = F; progress.fontSize = F * 0.9f;
            float tw = title.GetPreferredValues(title.text).x, pw = progress.text.Length == 0 ? 0 : progress.GetPreferredValues(progress.text).x; bool two = tw + pw + P(12) > iw;
            Put(title.rectTransform, hx, top + hy, iw, lh); Put(progress.rectTransform, hx, top + hy + (two ? lh : 0), iw, lh); top += hy * 2 + lh * (two ? 2 : 1);
            Put(headLine, B, top, W - B * 2, P(1)); top += P(1);
            // 前置き(横の 電話では 出さない)
            bool ld = !phone && !string.IsNullOrEmpty(lead.text); lead.gameObject.SetActive(ld); leadBg.gameObject.SetActive(ld);
            if (ld)
            {
                float h = Height(lead, iw, F * 0.9f, 1.5f); if (bet != null && !string.IsNullOrEmpty(bet.Lead)) { var keep = lead.text; lead.text = betOn ? leadText : bet.Lead; h = Mathf.Max(h, Height(lead, iw, F * 0.9f, 1.5f)); lead.text = keep; }
                Put(leadBg, B, top, W - B * 2, h + P(12)); PutText(lead, hx, top + P(6), iw, h, 1.5f); top += h + P(12);
            }
            // 足もと
            float fy = P(phone ? 4 : small ? 8 : 10), bh = Mathf.Max(P(20) + lh, touch || small ? P(small ? 46 : 44) : 0), right = hx, foot = 0;
            foreach (var b in new[] { nextBtn, goBtn, betBtn }) if (b.Active) { float bw = Size(b, F, 26, bh); b.rt.anchorMin = b.rt.anchorMax = b.rt.pivot = new Vector2(1, 0); b.rt.sizeDelta = new Vector2(bw, bh); b.rt.anchoredPosition = new Vector2(-right, B + fy); right += bw + P(10); foot = bh; }
            float hw = W - hx - right, hh = Height(hint, hw, F * 0.9f, 1.35f); foot = Mathf.Max(foot, hh); bool ft = foot > 0;
            hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = hint.rectTransform.pivot = Vector2.zero; hint.rectTransform.anchoredPosition = new Vector2(hx, B + fy); hint.rectTransform.sizeDelta = new Vector2(hw, foot);
            footLine.gameObject.SetActive(ft); foot = ft ? foot + fy * 2 + P(1) : 0;
            // 本文
            float bx = B + P(phone || small ? 12 : 16), room = maxH - top - foot - B; bool cols = phone && !answered;
            contentH = Flow(W - bx * 2, room, cols, phone, small, touch); bool fit = contentH <= room + 1; viewH = Mathf.Min(contentH, room);
            float mh = F * 0.8f * 1.5f; if (!fit) viewH -= mh;
            winH = phone ? maxH : top + viewH + (fit ? 0 : mh) + foot + B; viewTop = top;
            Put(view, bx, top, W - bx * 2, viewH); content.sizeDelta = new Vector2(0, contentH);
            more.fontSize = F * 0.8f; Put(moreBg, B, top + viewH, W - B * 2, mh);
            if (ft) Put(footLine, B, winH - B - foot, W - B * 2, P(1));
            headLine.GetComponent<Image>().color = Over(top, Color.white, 0.2f); footLine.GetComponent<Image>().color = Over(winH - foot, Color.white, 0.2f); leadBg.GetComponent<Image>().color = Over(top, new Color32(255, 230, 140, 255), 0.1f);
            return fit;
        }

        /// <summary>釦の 字・ふち・丸みを 決め、幅を 返す。</summary>
        float Size(Btn b, float size, float padPx, float h) { b.text.fontSize = size; Radius(b.edge, Mathf.Min(22 * U, h / 2)); Radius(b.img, Mathf.Min(20 * U, h / 2 - 2 * U)); float e = 2 * U; UIStyle.Stretch(b.img.rectTransform, e, e, e, e); return b.text.GetPreferredValues(b.text.text).x + padPx * 2 * U; }

        float Flow(float w, float room, bool cols, bool phone, bool small, bool touch)
        {
            float P(float px) => px * U; float F = fs * U, vp = P(phone ? 6 : small ? 10 : 12), y = vp;
            float tm = !answered && timerSec > 0 ? P(phone ? 16 : 24) : 0, g = cols ? P(12) : 0, qw = cols ? (w - g) * 0.45f : w, cx = cols ? qw + g : 0, cw = w - cx;
            // 札
            float tx = 0, th = 1.4f * 0.78f * F + P(4);
            for (int i = 0; i < 3; i++)
            {
                bool on = !phone && tagText[i].text.Length > 0; tagBg[i].gameObject.SetActive(on); if (!on) continue;
                tagText[i].fontSize = 0.78f * F; float t = tagText[i].GetPreferredValues(tagText[i].text).x + P(16); if (tx > 0 && tx + t > w) { tx = 0; y += th + P(6); }
                Radius(tagBg[i], Mathf.Min(P(10), th / 2)); Put(tagBg[i].rectTransform, tx, y, t, th); tx += t + P(6);
            }
            if (!phone) y += th + P(8);
            // 問い
            float ql = cols ? 1.55f : 1.7f, h = Height(qtext, qw, 1.05f * F, ql); PutText(qtext, 0, y, qw, h, ql); float qb = y + h; if (!cols) y = qb + P(8);
            // 選択肢
            float pv = P(phone ? 6 : 10), ph = P(phone ? 10 : 12), dot = 1.6f * F, gap = P(cols ? 5 : phone ? 3 : 6), cl = phone ? 1.35f : 1.5f, x = ph + P(1), tw = cw - x * 2 - dot - P(10);
            float min = small ? P(46) : cols || touch && !answered ? P(44) : 0, sum = 0; int n = Mathf.Min(order.Count, rows.Count);
            for (int i = 0; i < n; i++) { rows[i].h = Mathf.Max(min, Mathf.Max(dot, Height(rows[i].text, tw, F, cl)) + pv * 2 + P(2)); sum += rows[i].h; }
            float add = cols ? Mathf.Max(0, (room - vp * 2 - tm - sum - gap * (n - 1)) / n) : 0;
            for (int i = 0; i < n; i++)
            {
                var r = rows[i]; r.h += add; r.y = y; Put(r.rt, cx, y, cw, r.h); float e = Mathf.Max(P(1), 1f / UILayout.Scale), hh = Height(r.text, tw, F, cl);
                bool mid = phone || small; float dy = mid ? (r.h - dot) / 2 : pv + P(1), ty = mid ? (r.h - hh) / 2 : pv + P(1) + Mathf.Max(0, (dot - cl * F) / 2);
                UIStyle.Stretch(r.fill.rectTransform, e, e, e, e); Radius(r.edge, P(8)); Radius(r.fill, P(8) - e); Put(r.dot.rectTransform, x, dy, dot, dot); Radius(r.dot, dot / 2); r.letter.fontSize = F; PutText(r.text, x + dot + P(10), ty, tw, hh, cl);
                y += r.h + (i < n - 1 ? gap : 0);
            }
            tail = 0; y = Mathf.Max(y, cols ? qb : 0);
            timerBack.gameObject.SetActive(tm > 0); if (tm > 0) { if (cols) y = Mathf.Max(y, room - vp - tm); Put(timerBack, 0, y + (tm - P(8)) / 2, w, P(8)); y += tm; }
            if (answered)
            {
                float r = P(10), a = Height(verdict, w, 1.4f * F, 1.4f); PutText(verdict, 0, r, w, a, 1.4f); r += a;
                a = Height(eff, w, 1.4f * 0.62f * F, 1.5f); PutText(eff, 0, r + P(2), w, a, 1.5f); if (a > 0) r += a + P(2); r += P(6);
                expBox.gameObject.SetActive(showExp); expBtn.Active = !showExp;
                if (showExp)
                {
                    float ix = P(12), ew = w - ix * 2, u = P(14); a = Height(exph, ew, F, 1.5f); PutText(exph, ix, u, ew, a, 1.5f); u += a + P(4);
                    a = Height(expl, ew, F, 1.75f); PutText(expl, ix, u, ew, a, 1.75f); u += a; a = Height(refs, ew, 0.82f * F, 1.5f); if (a > 0) { u += P(8); PutText(refs, ix, u, ew, a, 1.5f); u += a; }
                    u += P(10); Put(expBox, 0, r, w, u); Radius(expBox.GetComponent<Image>(), P(8)); r += u;
                }
                else { float bh = Mathf.Max(P(12) + 1.4f * 0.85f * F, touch ? P(44) : 0), bw = Size(expBtn, 0.85f * F, 14, bh); Put(expBtn.rt, 0, r, bw, bh); r += bh; }
                Put(resultBox, 0, y, w, r); y += r;
            }
            return y + vp;
        }

        void Scroll(float v)
        {
            scroll = Mathf.Clamp(v, 0, Mathf.Max(0, contentH - viewH)); content.anchoredPosition = new Vector2(0, scroll);
            // 最後の 選択肢の 下の 余白だけが 隠れて いる ときは「つづき」と 言わない
            moreBg.gameObject.SetActive(contentH - viewH - scroll > 6 * U + tail);
        }
        void Reveal(int i) { if (i < 0) return; float a = rows[i].y - 4 * U, b = rows[i].y + rows[i].h + 4 * U; if (a < scroll) Scroll(a); else if (b > scroll + viewH) Scroll(b - viewH); }

        void Paint()
        {
            for (int i = 0; i < order.Count && i < rows.Count; i++)
            {
                int c = order[i]; var r = rows[i]; float y = viewTop + r.y + r.h / 2, fa = 0.07f, ea = 0.28f; Color fc = Color.white, ec = Color.white; bool here = i == cur && !answered, on = !answered && picked.Contains(c);
                if (answered && q.a.Contains(c)) { fc = new Color32(40, 170, 90, 255); fa = 0.55f; ec = new Color32(0x90, 0xff, 0xa8, 255); ea = 1; }
                else if (answered && picked.Contains(c)) { fc = new Color32(200, 50, 60, 255); fa = 0.55f; ec = new Color32(0xff, 0x9a, 0xa0, 255); ea = 1; }
                else if (on) { fc = new Color32(110, 150, 255, 255); fa = 0.38f; ec = here ? Color.white : new Color32(0xbc, 0xd0, 0xff, 255); ea = 1; }
                bool cursorOnly = here && !on; r.cursor.enabled = cursorOnly;   // 選んでいる 行は 一覧と 同じ 帯(TK .qc.cur)
                r.fill.color = Over(y, fc, fa); r.edge.color = cursorOnly ? new Color(0, 0, 0, 0) : Over(y, ec, ea); r.fill.enabled = !cursorOnly;
                r.dot.color = Color.Lerp(cursorOnly ? new Color32(0x2f, 0x6f, 0xd0, 255) : (Color32)r.fill.color, Color.white, 0.16f);
            }
            goBtn.on = !answered && picked.Count == q.a.Length; goBtn.cg.alpha = goBtn.on ? 1 : 0.4f;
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
            Reveal2(timeout);
        }
        void Reveal2(bool timeout)
        {
            if (after != null) progress.text = after(ok, betOn);
            string ans = string.Join("・", q.a.Select(a => LBL[order.IndexOf(a)]));
            verdict.text = $"<b><color=#{(ok ? "8fffa0" : "ff9aa0")}>{(ok ? "正解!" : timeout ? "時間切れ…" : "不正解…")}</color></b><space=0.6em><size=60%>正答 {ans}</size>";
            eff.text = effect != null ? effect(ok, betOn) ?? "" : "";
            expl.text = string.IsNullOrEmpty(q.e) ? "(解説なし)" : UIKit.Esc(q.e); refs.text = UIKit.Esc(q.r);
            showExp = !ok; expBtn.text.text = UILayout.Touch ? "解説を表示" : "解説を表示 →";   // 正解の 時は 押すと 出る(TK)
            resultBox.gameObject.SetActive(true); timerSec = 0;
            goBtn.Active = false; betBtn.Active = false; nextBtn.Active = true; hint.text = "";
            Layout(); ToResult();
        }
        /// <summary>正誤と 解説が 見える ところまで 送る(長ければ 正誤を 上端に)。</summary>
        void ToResult() { float t = -resultBox.anchoredPosition.y; Scroll(Mathf.Min(t, contentH - viewH)); }
        void ShowExplanation() { if (!answered || showExp) return; showExp = true; Sfx.Play("cursor"); Layout(); ToResult(); }
        internal bool Fits => contentH <= viewH + 1;
        internal float FontPx => fs;
        internal void TestAnswer(bool right, bool exp) { cur = right ? order.IndexOf(q.a[0]) : 0; picked.Clear(); if (right) foreach (var a in q.a) picked.Add(a); else foreach (var a in Enumerable.Range(0, q.c.Length).Where(i => !q.a.Contains(i)).Take(q.a.Length)) picked.Add(a); answered = true; ok = right; Reveal2(false); if (exp && !showExp) { showExp = true; Layout(); ToResult(); } }
        internal void TestCursor(int i, params int[] on) { cur = i; foreach (var k in on) picked.Add(order[k]); Paint(); }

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
            IsOpen = false; UIModal.EndQuiz(this); canvas.gameObject.SetActive(false);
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
                if (mv.y != 0) Scroll(scroll - mv.y * 80 * U);
                if (mv.x > 0) { ShowExplanation(); return; }
                if ((WorldInput.ConfirmDown || WorldInput.CancelDown) && Time.unscaledTime - tAns > 0.3f) Finish();
                return;
            }
            if (timerSec > 0)
            {
                float r = 1 - (Time.unscaledTime - t0) / timerSec;
                timerFill.fillAmount = Mathf.Max(0, r); timerFill.color = r < 0.3f ? TimerLow : TimerCol;
                if (r <= 0) { Judge(true); return; }
            }
            if (mv.y != 0) { cur = cur < 0 ? (mv.y < 0 ? 0 : order.Count - 1) : (cur + (mv.y < 0 ? 1 : -1) + order.Count) % order.Count; Sfx.Play("cursor"); Paint(); Reveal(cur); }
            else if (mv.x < 0 && bet != null) ToggleBet();
            else if (mv.x > 0 && q.a.Length > 1 && picked.Count == q.a.Length) { Judge(false); return; }
            bool ready = Time.unscaledTime - t0 > 0.35f;
            if (WorldInput.ConfirmDown && ready)
            {
                if (cur < 0) { hint.text = "▲▼で 答えを えらんでください"; Layout(); return; }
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
