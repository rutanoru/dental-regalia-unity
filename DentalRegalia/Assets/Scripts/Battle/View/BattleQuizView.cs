// 叡智の問い の 出題窓(TK js/quiz.js showQuiz の 移植。画面全体に 重ねる)。
//  上下で 選択肢、決定で 答える(複数選ぶ 問題は 決定で 印を つけ、→ か「決定」ボタンで 判定)。
//  答えたあと 決定/取消 か「次へ」で 閉じる。タップでも 操作できる。OnGUI は 使わない(uGUI + TextMeshPro)。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DentalRegalia.Battle
{
    public class BattleQuizView : MonoBehaviour
    {
        static readonly string[] LBL = { "a", "b", "c", "d", "e", "f", "g" };
        static readonly Color RightCol = new Color(0.30f, 0.75f, 0.42f, 0.95f), WrongCol = new Color(0.85f, 0.28f, 0.28f, 0.95f);
        static readonly Color RowCol = new Color(0.10f, 0.12f, 0.24f, 0.92f), CurCol = new Color(0.32f, 0.38f, 0.70f, 0.95f), OnCol = new Color(0.55f, 0.48f, 0.16f, 0.95f);

        public bool IsOpen { get; private set; }

        Canvas canvas;
        TextMeshProUGUI title, progress, lead, meta, qtext, need, verdict, expl;
        RectTransform choiceArea, resultBox, timerBack;
        Image timerFill;
        Button goBtn, nextBtn;
        readonly List<Image> rowBg = new List<Image>();
        readonly List<TextMeshProUGUI> rowText = new List<TextMeshProUGUI>();

        QuizQuestion q;
        List<int> order;
        readonly HashSet<int> picked = new HashSet<int>();
        int cur, openFrame;
        bool answered, ok;
        float t0, timerSec;
        Action<bool> done;
        Func<bool, string> effect;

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
            canvas = UIStyle.CreateCanvas("QuizCanvas", 80, transform);
            var root = (RectTransform)canvas.transform;
            var dim = UIStyle.MakeImage("Dim", root, UIStyle.WhiteSprite, new Color(0, 0, 0, 0.55f)); UIStyle.Stretch(dim.rectTransform); dim.raycastTarget = true;
            var win = UIStyle.MakeWindow("Window", root); UIStyle.Stretch(win.rectTransform, 22, 14, 22, 14);
            var w = win.rectTransform;

            title = UIStyle.MakeText("Title", w, "", 22, TextAlignmentOptions.Left, UIStyle.TitleColor); Band(title.rectTransform, 10, 30, 20, 160);
            title.fontStyle = FontStyles.Bold;
            progress = UIStyle.MakeText("Prog", w, "", 18, TextAlignmentOptions.Right, UIStyle.DimColor); Band(progress.rectTransform, 12, 28, 160, 20);
            lead = UIStyle.MakeText("Lead", w, "", 17, TextAlignmentOptions.Left, UIStyle.CrisisColor); Band(lead.rectTransform, 42, 24, 20, 20);
            meta = UIStyle.MakeText("Meta", w, "", 15, TextAlignmentOptions.Left, UIStyle.SysColor); Band(meta.rectTransform, 68, 22, 20, 20);
            qtext = UIStyle.MakeText("Q", w, "", 20); Band(qtext.rectTransform, 92, 132, 20, 20);
            qtext.enableAutoSizing = true; qtext.fontSizeMin = 12; qtext.fontSizeMax = 21; qtext.overflowMode = TextOverflowModes.Truncate;
            need = UIStyle.MakeText("Need", w, "", 15, TextAlignmentOptions.Left, UIStyle.CrisisColor); Band(need.rectTransform, 224, 20, 20, 20);

            choiceArea = UIStyle.NewRect("Choices", w); Band(choiceArea, 246, 5 * 40, 20, 20);
            for (int i = 0; i < 5; i++)
            {
                var row = UIStyle.MakeImage("C" + i, choiceArea, UIStyle.SelectSprite, RowCol); row.type = Image.Type.Sliced; row.raycastTarget = true;
                Band(row.rectTransform, i * 40, 36, 0, 0);
                int k = i; var b = row.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.onClick.AddListener(() => OnTap(k));
                var t = UIStyle.MakeText("T", row.transform, "", 18); UIStyle.Stretch(t.rectTransform, 12, 2, 10, 2);
                t.alignment = TextAlignmentOptions.MidlineLeft; t.enableAutoSizing = true; t.fontSizeMin = 11; t.fontSizeMax = 18; t.overflowMode = TextOverflowModes.Truncate;
                rowBg.Add(row); rowText.Add(t);
            }

            timerBack = UIStyle.MakeImage("TimerBack", w, UIStyle.WhiteSprite, UIStyle.GaugeBack).rectTransform; Band(timerBack, 450, 6, 20, 20);
            timerFill = UIStyle.MakeImage("Fill", timerBack, UIStyle.WhiteSprite, UIStyle.HpColor); UIStyle.Stretch(timerFill.rectTransform);
            timerFill.type = Image.Type.Filled; timerFill.fillMethod = Image.FillMethod.Horizontal;

            resultBox = UIStyle.NewRect("Result", w); Band(resultBox, 446, 104, 20, 20);
            var rb = UIStyle.MakeImage("Bg", resultBox, UIStyle.WhiteSprite, new Color(0, 0, 0, 0.35f)); UIStyle.Stretch(rb.rectTransform);
            verdict = UIStyle.MakeText("Verdict", resultBox, "", 20, TextAlignmentOptions.Left); Band(verdict.rectTransform, 4, 28, 10, 10); verdict.fontStyle = FontStyles.Bold;
            expl = UIStyle.MakeText("Exp", resultBox, "", 15); Band(expl.rectTransform, 34, 68, 10, 10);
            expl.enableAutoSizing = true; expl.fontSizeMin = 10; expl.fontSizeMax = 16; expl.overflowMode = TextOverflowModes.Truncate;

            goBtn = MakeButton(w, "決定", () => { if (!answered && picked.Count == q.a.Length) Judge(false); });
            nextBtn = MakeButton(w, "次へ ▶", () => { if (answered) Finish(); });
            canvas.gameObject.SetActive(false);
        }

        static void Band(RectTransform rt, float top, float h, float left, float right)
        {
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1);
            rt.offsetMin = new Vector2(left, -top - h); rt.offsetMax = new Vector2(-right, -top);
        }

        Button MakeButton(RectTransform parent, string label, Action onClick)
        {
            var img = UIStyle.MakeImage("Btn_" + label, parent, UIStyle.SelectSprite, CurCol); img.type = Image.Type.Sliced; img.raycastTarget = true;
            var rt = img.rectTransform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 0); rt.anchoredPosition = new Vector2(-20, 12); rt.sizeDelta = new Vector2(150, 40);
            var t = UIStyle.MakeText("T", rt, label, 20, TextAlignmentOptions.Center); UIStyle.Stretch(t.rectTransform);
            var b = img.gameObject.AddComponent<Button>(); b.onClick.AddListener(() => onClick());
            img.gameObject.SetActive(false);
            return b;
        }

        /// <summary>出題する。done(正解か)。</summary>
        public void Show(QuizQuestion question, string titleText, string progressText, string leadText, int timer, Func<bool, string> effectText, Action<bool> onDone)
        {
            q = question; done = onDone; effect = effectText; timerSec = timer;
            order = QuizBank.ShuffledOrder(q); picked.Clear(); cur = 0; answered = false; ok = false;
            title.text = titleText; progress.text = progressText ?? ""; lead.text = leadText ?? "";
            meta.text = $"【{q.s}】 {q.t}  ／ {QuizBank.Tag(q)}";
            qtext.text = q.q;
            need.text = q.a.Length > 1 ? $"{q.a.Length}つ選んで「決定」(キーボードは → で決定)" : "";
            for (int i = 0; i < rowBg.Count; i++)
            {
                bool on = i < order.Count;
                rowBg[i].gameObject.SetActive(on);
                if (on) rowText[i].text = $"<b>{LBL[i]}</b>  {q.c[order[i]]}";
            }
            resultBox.gameObject.SetActive(false);
            timerBack.gameObject.SetActive(timer > 0); timerFill.fillAmount = 1;
            nextBtn.gameObject.SetActive(false);
            goBtn.gameObject.SetActive(q.a.Length > 1);
            canvas.gameObject.SetActive(true);
            IsOpen = true; openFrame = Time.frameCount; t0 = Time.unscaledTime;
            Paint();
        }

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
            if (goBtn.gameObject.activeSelf) goBtn.interactable = !answered && picked.Count == q.a.Length;
        }

        void OnTap(int i)
        {
            if (!IsOpen || answered || Time.frameCount == openFrame || i >= order.Count) return;
            cur = i; Choose(i);
        }

        void Choose(int i)
        {
            if (answered) return;
            int c = order[i];
            if (q.a.Length == 1) { picked.Clear(); picked.Add(c); Paint(); Judge(false); return; }
            if (picked.Contains(c)) picked.Remove(c); else if (picked.Count < q.a.Length) picked.Add(c);
            Paint();
        }

        void Judge(bool timeout)
        {
            if (answered) return; answered = true;
            ok = !timeout && QuizBank.Judge(q, picked);
            Sfx.Play(ok ? "correct" : "wrong");   // TK quiz.js: se(ok ? 'correct' : 'wrong')
            QuizBank.RecAnswer(q, ok);
            string ans = string.Join("・", q.a.Select(a => LBL[order.IndexOf(a)]));
            string eff = effect != null ? effect(ok) : "";
            verdict.text = $"<color=#{(ok ? "7dff95" : "ff7070")}>{(ok ? "正解!" : timeout ? "時間切れ…" : "不正解…")}</color>  <size=16>正答 {ans}</size>  <size=16><color=#ffe9a0>{eff}</color></size>";
            expl.text = "<color=#b4ccff>解説</color>  " + (string.IsNullOrEmpty(q.e) ? "(解説なし)" : q.e) + (string.IsNullOrEmpty(q.r) ? "" : $"\n<size=12><color=#9aa0b8>{q.r}</color></size>");
            resultBox.gameObject.SetActive(true); timerBack.gameObject.SetActive(false);
            goBtn.gameObject.SetActive(false); nextBtn.gameObject.SetActive(true);
            openFrame = Time.frameCount;
            Paint();
        }

        void Finish()
        {
            if (!IsOpen) return;
            IsOpen = false; canvas.gameObject.SetActive(false);
            WorldInput.Consume();
            var cb = done; done = null; cb?.Invoke(ok);
        }

        void Update()
        {
            if (!IsOpen || Time.frameCount == openFrame) return;
            if (answered)
            {
                if (WorldInput.ConfirmDown || WorldInput.CancelDown) Finish();
                return;
            }
            if (timerSec > 0)
            {
                float r = 1 - (Time.unscaledTime - t0) / timerSec;
                timerFill.fillAmount = Mathf.Max(0, r); timerFill.color = r < 0.3f ? UIStyle.DeadColor : UIStyle.HpColor;
                if (r <= 0) { Judge(true); return; }
            }
            var mv = WorldInput.MoveRepeat;
            if (mv.y != 0) { cur = (cur + (mv.y < 0 ? 1 : -1) + order.Count) % order.Count; Paint(); }
            else if (mv.x > 0 && q.a.Length > 1 && picked.Count == q.a.Length) { Judge(false); return; }
            if (WorldInput.ConfirmDown) { Choose(cur); return; }
            // 数字で 直接(quiz.js 101)
            var kb = Keyboard.current;
            if (kb != null)
            {
                Key[] keys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Numpad1, Key.Numpad2, Key.Numpad3, Key.Numpad4, Key.Numpad5 };   // a〜e は WASD と ぶつかるので 数字だけ
                for (int k = 0; k < keys.Length; k++)
                    if (kb[keys[k]].wasPressedThisFrame && (k % 5) < order.Count) { cur = k % 5; Choose(cur); return; }
            }
        }
    }
}
