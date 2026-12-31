using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using DentalRegalia.World;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 会話窓(TK core.js の say / msgPage / narrate)。
///  - 1行(lines の1要素)の中の <c>\f</c> は改ページ(TK の書式)。<c>{H}</c> は主人公名。
///  - 「名前「…」」の形のページは、名前を窓の左上の札に、顔(faces/index.json の名前→顔、仲間・主人公)を左に出す。
///  - 文字送りの速さは オプションの「文章の速さ」(GameOptions.msgSpd。TK と同じ 1/2/3 文字/フレーム・瞬間)。
///  - 決定/取消/タップ: 打ちこみ中なら全部出す、出し終えていれば次のページへ。
/// 開いている間 IsOpen が true(マップ側はこの間プレイヤーを動かさないこと)。
/// 窓を閉じた決定入力は WorldInput.Consume() で使い切るので、同じフレームでまた話しかけることはない。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class DialogueService
{
    public static bool IsOpen => s_window != null && s_window.IsBusy;
    /// <summary>縦持ちで、問いの下に選択肢の窓を置く高さ(ChoiceService が問いを出す前に入れる)。</summary>
    internal static float ChoiceInset;
    /// <summary>今の頁に名前の札が出ているか。</summary>
    internal static bool HasPlate => s_window != null && s_window.PlateOn;
    internal static float WindowTop => s_window != null ? s_window.Top : 0f;
    /// <summary>1秒あたりの文字数(オプションの「文章の速さ」)。</summary>
    public static float CharsPerSecond => GameOptions.CharsPerSecond;

    static DialogueWindow s_window;

    /// <summary>TK say。lines の各要素は \f で更にページに分かれる。全部読み終えたら onDone。</summary>
    public static void Show(string[] lines, Action onDone)
    {
        Show(lines, onDone, false);
    }

    /// <summary>keep=true なら読み終えても窓を残す(続けて選択肢を出す等。閉じるのは Hide)。</summary>
    public static void Show(string[] lines, Action onDone, bool keep)
    {
        var pages = Pages(lines);
        if (pages.Count == 0) { onDone?.Invoke(); return; }
        Window.Enqueue(new DialogueWindow.Job { pages = pages, onDone = onDone, keep = keep });
    }

    public static void Show(string text, Action onDone = null) => Show(new[] { text }, onDone);

    /// <summary>TK narrate: 枠のない暗い帯に、中央寄せで語る(章の幕の地の文など)。</summary>
    public static void Narrate(string text, Action onDone = null)
    {
        var pages = Pages(new[] { text });
        if (pages.Count == 0) { onDone?.Invoke(); return; }
        Window.Enqueue(new DialogueWindow.Job { pages = pages, onDone = onDone, narrate = true });
    }

    /// <summary>ChoiceService 用: 問いを出し、最後のページを出し終えたら onTyped(窓は残す)。</summary>
    internal static void ShowQuestion(string text, Action onTyped)
    {
        var pages = Pages(new[] { text });
        if (pages.Count == 0) { onTyped?.Invoke(); return; }
        Window.Enqueue(new DialogueWindow.Job { pages = pages, onDone = onTyped, keep = true, autoLast = true });
    }

    /// <summary>keep で残した窓を閉じる。</summary>
    public static void Hide() { if (s_window != null) s_window.Release(); }

    /// <summary>待っている会話も含めてすぐ閉じる(シーン切り替え時など)。各 onDone は呼ばれる。</summary>
    public static void CloseImmediate() { if (s_window != null) s_window.Abort(); }

    /// <summary>{H}・"\n"(文字の \ と n)を直し、\f でページに分ける。</summary>
    public static List<string> Pages(IEnumerable<string> lines)
    {
        var r = new List<string>();
        if (lines == null) return r;
        foreach (var l in lines)
        {
            if (l == null) continue;
            var t = UIData.Fmt(l).Replace("\\n", "\n").Replace("\\f", "\f").Replace("\r", "");
            foreach (var p in t.Split('\f')) if (p.Length > 0) r.Add(p);
        }
        return r;
    }

    static DialogueWindow Window
    {
        get
        {
            if (s_window == null) s_window = DialogueWindow.Build(UIRoot.Instance.DialogueLayer);
            return s_window;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { s_window = null; ChoiceInset = 0; }
}

[DefaultExecutionOrder(-500)]   // マップ(既定 0)より先に入力を見て、使った決定は Consume する
public class DialogueWindow : MonoBehaviour, IPointerClickHandler, IPointerDownHandler, IPointerUpHandler
{
    public class Job { public List<string> pages; public Action onDone; public bool keep, narrate, autoLast; }

    readonly Queue<Job> m_queue = new Queue<Job>();
    Job m_job;
    int m_page;
    float m_shown;
    int m_total;
    bool m_typing, m_tapped, m_held;
    int m_openFrame = -1;

    CanvasGroup m_group;
    RectTransform m_stage, m_box;
    Image m_boxImg, m_face, m_bust;
    string m_bustKey; float m_bustT = 1f, m_bustX;
    TextMeshProUGUI m_text, m_name, m_pause;
    GameObject m_namePlate, m_log;
    int m_ver = -1; bool m_art, m_narrate, m_faceOn;
    internal bool PlateOn => m_namePlate != null && m_namePlate.activeSelf;
    internal float Top => -m_box.anchoredPosition.y;

    public bool IsBusy => m_job != null || m_held;

    static readonly Regex SpeakerRe = new Regex("^([^「\\n]{1,14})「([\\s\\S]*)$");
    static readonly Regex NotNameRe = new Regex("[、。!?！？…]");
    static readonly Color DimBack = new Color(0, 0, 0, 0.88f);

    public static DialogueWindow Build(RectTransform layer)
    {
        // 全面の透明な板: どこをタップしても次へ進む(下のワールドへのタップも止める)
        var root = UIStyle.NewRect("Dialogue", layer);
        UIStyle.Stretch(root);
        var blocker = root.gameObject.AddComponent<Image>();
        blocker.color = new Color(0, 0, 0, 0); blocker.raycastTarget = true;
        var w = root.gameObject.AddComponent<DialogueWindow>();
        w.m_group = root.gameObject.AddComponent<CanvasGroup>();
        w.m_stage = UIKit.Stage(root, "DialogueStage");

        // 立ち絵(TK npc2.js #bust: 窓のうしろの右側)
        w.m_bust = UIStyle.MakeImage("Bust", w.m_stage, null, Color.white); w.m_bust.preserveAspect = true; w.m_bust.enabled = false;

        // 窓: TK msgWin は (0, SH-186, SW, 186)、padding 16px 24px
        var box = UIStyle.MakeWindow("Window", w.m_stage);
        w.m_boxImg = box;
        w.m_box = box.rectTransform;

        // 顔(TK .msg .face: left16 top22 128×128)
        w.m_face = UIStyle.MakeImage("Face", box.transform, null, Color.white);
        UIKit.PlaceTL(w.m_face.rectTransform, 16, 22, 128, 128);
        w.m_face.preserveAspect = true;

        w.m_text = UIStyle.MakeText("Text", box.transform, "", 26);
        w.m_text.lineSpacing = 12;   // TK line-height 1.55

        w.m_pause = UIStyle.MakeText("Pause", box.transform, "▼", 18, TextAlignmentOptions.Center);
        UIStyle.Place(w.m_pause.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 2), new Vector2(40, 24));

        // 名前の札(TK .msg .nm: 窓の左上、上に54px はみ出す。padding 6px 20px、24px)
        var plate = UIStyle.MakeWindow("NamePlate", box.transform);
        UIStyle.Place(plate.rectTransform, new Vector2(0, 1), new Vector2(0, 54), new Vector2(160, 50));
        w.m_namePlate = plate.gameObject;
        w.m_name = UIStyle.MakeText("Name", plate.transform, "", 24, TextAlignmentOptions.Center);
        w.m_name.textWrappingMode = TextWrappingModes.NoWrap;
        UIStyle.Stretch(w.m_name.rectTransform, 12, 2, 12, 2);

        // 「記録」(TK .mlog の釦: 窓の右上)
        var lg = UIStyle.MakeImage("Log", w.m_stage, UIStyle.PanelSprite, new Color(0.24f, 0.32f, 0.72f, 0.94f));
        lg.type = Image.Type.Sliced; lg.raycastTarget = true; w.m_log = lg.gameObject;
        var lt = UIStyle.MakeText("Label", lg.transform, "記録", 20, TextAlignmentOptions.Center); UIStyle.Stretch(lt.rectTransform);
        lg.gameObject.AddComponent<TapCatcher>().onTap = () => { if (!LogScreen.IsOpen) UIModal.Run(LogScreen.Run()); };

        w.Layout(false, false);
        w.SetVisible(false);
        return w;
    }

    void Layout(bool narrate, bool face)
    {
        m_ver = UILayout.Version; m_art = SceneArt.IsShowing; m_narrate = narrate; m_faceOn = face;
        bool port = UILayout.Portrait; float H = port ? UILayout.FullH : UIKit.SH, W = UIKit.SW;
        UIKit.FitStage(m_stage, H);
        m_log.SetActive(!narrate && !ChoiceService.IsOpen);
        if (port)
        {
            float inset = DialogueService.ChoiceInset, wh = Mathf.Clamp(H * 0.32f, 220f, 320f);
            float y = inset > 0 ? H - UILayout.BackBar - inset - 6 - wh : narrate ? H * 0.32f : H - wh - 8;
            UIKit.PlaceTL(m_box, narrate ? 0 : 4, y, narrate ? W : W - 8, wh);
            float fs = Mathf.Min(112f, W * 0.24f);
            UIKit.PlaceTL(m_face.rectTransform, 10, 12, fs, fs);
            UIStyle.Stretch(m_text.rectTransform, narrate ? 14 : face ? fs + 22 : 18, 12, narrate ? 14 : 12, 14);
            m_baseSize = 24f;
        }
        else
        {
            m_baseSize = BodySize;
            UIKit.PlaceTL(m_face.rectTransform, 16, 22, 128, 128);
            if (narrate) { UIKit.PlaceTL(m_box, 0, 170, W, 260); UIStyle.Stretch(m_text.rectTransform, 24, 16, 24, 16); }
            else { UIKit.PlaceTL(m_box, 0, H - 186, W, 186); UIStyle.Stretch(m_text.rectTransform, face ? 24 + 146 : 24, 12, 24, 16); }
        }
        LayoutLog(W); LayoutBust();
        PushCamera(narrate);
        if (narrate)
        {
            // TK .msg.dim.center: 枠なし・黒の半透明、上から170px、最低230px、文字は中央
            m_boxImg.sprite = UIStyle.WhiteSprite; m_boxImg.type = Image.Type.Simple; m_boxImg.color = DimBack;
            var sh = m_boxImg.GetComponent<Shadow>(); if (sh) sh.enabled = false;
            m_text.alignment = TextAlignmentOptions.Center;
        }
        else
        {
            m_boxImg.sprite = UIStyle.WindowSprite; m_boxImg.type = Image.Type.Sliced;
            m_boxImg.color = new Color(1, 1, 1, m_art ? 0.86f : 1f);   // 挿絵の 間は 薄く
            var sh = m_boxImg.GetComponent<Shadow>(); if (sh) sh.enabled = true;
            m_text.alignment = TextAlignmentOptions.TopLeft;
        }
    }

    float m_baseSize = BodySize;

    void LayoutLog(float W)
    {
        float h = Mathf.Max(44f, UILayout.Hit), w = Mathf.Max(92f, h);
        UIKit.PlaceTL((RectTransform)m_log.transform, W - w - 8, Mathf.Max(4, Top - h - 6), w, h);
    }

    // TK: 横は 右1%・下端・高さ90%・幅は 半分まで。縦は 会話窓の 上に 高さ46%・幅62%まで
    void LayoutBust()
    {
        var sp = m_bust.sprite; bool on = m_bustKey != null && sp != null && !m_art && !m_narrate;
        m_bust.enabled = on; if (!on) return;
        float W = UIKit.SW, H = UILayout.Portrait ? UILayout.FullH : UIKit.SH, a = sp.rect.width / sp.rect.height;
        float h = H * (UILayout.Portrait ? 0.46f : 0.9f), mw = W * (UILayout.Portrait ? 0.62f : 0.5f);
        if (h * a > mw) h = mw / a;
        m_bustX = W * 0.99f - h * a;
        UIKit.PlaceTL(m_bust.rectTransform, m_bustX, (UILayout.Portrait ? Top : H) - h, h * a, h);
        SlideBust();
    }
    void SlideBust()
    {
        float k = 1f - (1f - m_bustT) * (1f - m_bustT);
        m_bust.color = new Color(1, 1, 1, k); var p = m_bust.rectTransform.anchoredPosition; p.x = m_bustX + 40f * (1f - k); m_bust.rectTransform.anchoredPosition = p;
    }
    void SetBust(string key)
    {
        var sp = key != null ? UIData.StandSprite(key) : null; if (sp == null) key = null;
        if (key != null && key != m_bustKey) { m_bust.sprite = sp; m_bustT = 0f; }
        m_bustKey = key;
    }

    // 注目する 人が 窓の うしろに 隠れないよう、カメラへ 窓の 上端を 知らせる
    void PushCamera(bool narrate)
    {
        var wm = WorldManager.Instance; if (narrate || wm == null || wm.worldCamera == null) return;
        float top = Mathf.Clamp(Top / (UILayout.Portrait ? UILayout.FullH : UIKit.SH), 0.3f, 1f);
        wm.worldCamera.windowTop = top; wm.worldCamera.storyScreenY = Mathf.Clamp(top * 0.5f, 0.2f, 0.5f);
    }

    /// <summary>挿絵の 間は、文の 高さに 合わせて 窓を 低くし、絵を 広く 見せる。</summary>
    void Shrink()
    {
        if (!m_art || m_narrate) return;
        float th = m_text.textBounds.size.y + (UILayout.Portrait ? 40f : 34f), max = m_box.sizeDelta.y;
        float h = Mathf.Clamp(th, m_faceOn ? Mathf.Min(max, m_face.rectTransform.sizeDelta.y + 28f) : 92f, max), d = max - h;
        if (d < 4f) return;
        UIKit.PlaceTL(m_box, m_box.anchoredPosition.x, Top + d, m_box.sizeDelta.x, h);
        LayoutLog(UIKit.SW);
    }

    public void Enqueue(Job job)
    {
        m_queue.Enqueue(job);
        if (m_job == null) NextJob();
    }

    /// <summary>keep で残した窓を閉じる。</summary>
    public void Release()
    {
        m_held = false;
        if (m_job == null && m_queue.Count == 0) SetVisible(false);
    }

    // 開いている会話も待っている会話も閉じ、それぞれの onDone は呼ぶ(呼び出し側の入力ブロック等が残らないように)
    public void Abort()
    {
        var pending = new List<Action>();
        if (m_job != null) pending.Add(m_job.onDone);
        while (m_queue.Count > 0) pending.Add(m_queue.Dequeue().onDone);
        m_job = null; m_held = false; SetVisible(false);
        foreach (var cb in pending)
        {
            try { cb?.Invoke(); } catch (Exception e) { Debug.LogException(e); }
        }
        if (m_job != null || m_queue.Count > 0) Abort();   // onDone の中で また Show された場合も閉じる
    }

    void NextJob()
    {
        m_job = m_queue.Count > 0 ? m_queue.Dequeue() : null;
        if (m_job == null) { if (!m_held) SetVisible(false); return; }
        m_held = false;
        m_openFrame = Time.frameCount;
        m_page = 0;
        SetVisible(true);
        ShowPage();
    }

    const float BodySize = 26f, MinBodySize = 17f;

    void ShowPage()
    {
        string raw = m_job.pages[m_page] ?? "";
        string speaker = null, body = raw, face = null, bust = null;
        if (!m_job.narrate)
        {
            var m = SpeakerRe.Match(raw);
            if (m.Success && !NotNameRe.IsMatch(m.Groups[1].Value))
            {
                speaker = m.Groups[1].Value.Trim();
                body = "「" + m.Groups[2].Value;
                bust = UIData.BustKeyForName(speaker);
                face = UIData.FaceKeyForName(speaker);
            }
        }
        SetBust(bust);
        if (m_bustKey != null) face = null;   // 立ち絵を 出す 人は 顔を 出さない(TK)
        MusicCue.OnPage(body, speaker);
        LogScreen.Add(speaker, body);
        var faceSprite = face != null ? UIData.FaceSprite(face) : null;
        Layout(m_job.narrate, faceSprite != null);
        m_face.sprite = faceSprite; m_face.enabled = faceSprite != null;
        m_namePlate.SetActive(!string.IsNullOrEmpty(speaker));
        if (speaker != null)
        {
            m_name.text = UIKit.Esc(speaker);
            var size = m_name.GetPreferredValues(speaker);
            ((RectTransform)m_namePlate.transform).sizeDelta = new Vector2(Mathf.Max(100, size.x + 46), 50);
        }
        m_body = body; m_text.maxVisibleCharacters = 99999;
        // 窓に 収まる まで 字を 少しずつ 小さくする(4行の 台詞が 下に はみ出さない よう)
        float room = m_text.rectTransform.rect.height;
        for (float fs = m_baseSize; ; fs -= 1f)
        {
            m_text.fontSize = fs;
            m_text.text = KeepAll(body);
            FixWidows(m_text);   // 字が 見えている 状態で 測る
            m_text.ForceMeshUpdate();
            if (room <= 0 || fs <= MinBodySize || m_text.textBounds.size.y <= room) break;
        }
        Shrink();
        m_text.maxVisibleCharacters = 0;
        m_text.ForceMeshUpdate();
        m_total = m_text.textInfo.characterCount;
        m_shown = 0; m_typing = true; m_tapped = false; m_pageT = Time.unscaledTime;
        m_pause.enabled = false;
    }

    /// <summary>
    /// TK の word-break:keep-all(空白の所でだけ折り返す)に合わせ、空白で区切った語を &lt;nobr&gt; で包む。
    /// 1語が長すぎる時は TK の overflow-wrap:anywhere と同じくどこでも折り返す(包まない)。
    /// </summary>
    internal static string KeepAll(string s)
    {
        var esc = UIKit.Esc(s);
        if (esc.IndexOf(' ') < 0 && esc.IndexOf('　') < 0) return Ruby(esc);
        var sb = new StringBuilder(esc.Length + 64);
        var lines = esc.Split('\n');
        for (int li = 0; li < lines.Length; li++)
        {
            if (li > 0) sb.Append('\n');
            var words = lines[li].Split(' ');
            for (int wi = 0; wi < words.Length; wi++)
            {
                if (wi > 0) sb.Append(' ');
                var w = words[wi];
                if (w.Length > 1 && w.Length <= 16 && w.IndexOf('<') < 0) sb.Append("<nobr>").Append(w).Append("</nobr>");
                else sb.Append(Ruby(w));
            }
        }
        return sb.ToString();
    }

    // 「蝕(しょく)」「〈蝕(しょく)〉」のような 読みがなつきの語は 途中で折らない(漢字1〜4字+括弧の読み、外側の〈〉も含める)
    static readonly System.Text.RegularExpressions.Regex RubyRe = new System.Text.RegularExpressions.Regex(
        @"[〈《「『]?[\p{IsCJKUnifiedIdeographs}々〆ヶ]{1,4}[(（][ぁ-ゖァ-ヺー・]{1,12}[)）][〉》」』]?");
    static string Ruby(string w)
    {
        if (string.IsNullOrEmpty(w) || (w.IndexOf('(') < 0 && w.IndexOf('（') < 0) || w.IndexOf("<nobr>", StringComparison.Ordinal) >= 0) return w;
        return RubyRe.Replace(w, mm => "<nobr>" + mm.Value + "</nobr>");
    }

    const string NoLineStart = "、。，．,.」』）)〉》】!?！？…ーぁぃぅぇぉっゃゅょァィゥェォッャュョ・:;";
    const string NoLineEnd = "「『（(〈《【";

    /// <summary>
    /// 段落の最後の行に 1〜5 文字だけ残る折り方を 減らす: 前の行の終わりの数文字を 次の行へ 送る(その位置に 改行を入れる)。
    /// 禁則(行頭に句読点・閉じ括弧、行末に開き括弧)は 避ける。
    /// </summary>
    static bool IsAlnum(char c) => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.';

    internal static void FixWidows(TMP_Text t)
    {
        for (int pass = 0; pass < 4; pass++)
        {
            t.ForceMeshUpdate();
            var ti = t.textInfo; string src = t.text; int insertAt = -1;
            for (int li = 1; li < ti.lineCount && insertAt < 0; li++)
            {
                var ln = ti.lineInfo[li]; var prev = ti.lineInfo[li - 1];
                if (ln.characterCount <= 0 || prev.characterCount <= 0) continue;
                // この行が 段落の終わり(最後の行か、行末が 改行)
                int lastIdx = ln.lastCharacterIndex;
                bool paraEnd = li == ti.lineCount - 1 || ti.characterInfo[lastIdx].character == '\n';
                if (!paraEnd) continue;
                // 前の行が 改行で 終わっていれば 折り返しではない
                if (ti.characterInfo[prev.lastCharacterIndex].character == '\n') continue;
                int vis = 0;
                for (int i = ln.firstCharacterIndex; i <= lastIdx; i++) { var ch = ti.characterInfo[i].character; if (ch != '\n' && ch != ' ' && ti.characterInfo[i].isVisible) vis++; }
                if (vis == 0 || vis > 5) continue;
                int move = Mathf.Max(2, 7 - vis);   // 最後の行が 7字ほどに なるよう 前の行から 送る
                int prevVis = prev.lastCharacterIndex - prev.firstCharacterIndex + 1;
                if (prevVis <= move + 4) continue;   // 前の行が 短くなりすぎるなら しない
                int k = ln.firstCharacterIndex - move;
                // 禁則: k の文字が 行頭に 来てはいけない文字なら 前へ、k-1 が 行末に 来てはいけない文字でも 前へ
                while (k > prev.firstCharacterIndex + 4 && (NoLineStart.IndexOf(ti.characterInfo[k].character) >= 0 || NoLineEnd.IndexOf(ti.characterInfo[k - 1].character) >= 0
                       || (IsAlnum(ti.characterInfo[k].character) && (IsAlnum(ti.characterInfo[k - 1].character) || ti.characterInfo[k - 1].character == '・')))) k--;
                if (k <= prev.firstCharacterIndex + 4) continue;
                int si = ti.characterInfo[k].index;
                if (si <= 0 || si >= src.Length) continue;
                // タグ <nobr> の 中なら その 語ごと 送る(語の 先頭の前で 改行)
                int open = src.LastIndexOf("<nobr>", si, StringComparison.Ordinal), close = src.LastIndexOf("</nobr>", si, StringComparison.Ordinal);
                if (open >= 0 && open > close) si = open;
                if (si <= ti.characterInfo[prev.firstCharacterIndex].index + 1) continue;   // 行の頭まで 戻るなら しない
                if (si > 0 && src[si - 1] == ' ') { src = src.Remove(si - 1, 1); si--; }
                insertAt = si; t.text = src.Insert(si, "\n");
            }
            if (insertAt < 0) break;
        }
    }

    public void OnPointerClick(PointerEventData e) { if (m_job != null && !m_ffTap) m_tapped = true; m_ffTap = false; }
    public void OnPointerDown(PointerEventData e) { m_press = true; m_ffTap = false; }
    public void OnPointerUp(PointerEventData e) { m_press = false; }

    // 早送り(TK core.js ffOn):会話の間に 決定・取消・Shift・画面を 押しはじめ、0.38 秒より 長く 押している 間
    bool m_press, m_ffTap; float m_hold = -1f, m_pageT;
    bool FastForward()
    {
        var kb = UnityEngine.InputSystem.Keyboard.current;
        bool on = m_press || WorldInput.ConfirmHeld || (kb != null && (kb.shiftKey.isPressed || kb.xKey.isPressed || kb.escapeKey.isPressed));
        if (!on) m_hold = 0f;                                    // 離している
        else if (m_hold >= 0f && (m_hold > 0f || m_job != null)) m_hold += Time.unscaledDeltaTime;
        if (on && m_hold == 0f) m_hold = -1f;                    // 会話の 前から 押していた 分は 数えない
        bool ff = m_hold > 0.38f; if (ff && m_press) m_ffTap = true;
        return ff;
    }

    /// <summary>画面を 回した・挿絵が 出た/消えた 時に、今の 頁を 並べ直す。</summary>
    void Relayout()
    {
        int keep = m_text.maxVisibleCharacters;
        Layout(m_narrate, m_faceOn);
        m_text.maxVisibleCharacters = 99999;
        float room = m_text.rectTransform.rect.height;
        for (float fs = m_baseSize; ; fs -= 1f)
        {
            m_text.fontSize = fs; m_text.text = KeepAll(m_body); FixWidows(m_text); m_text.ForceMeshUpdate();
            if (room <= 0 || fs <= MinBodySize || m_text.textBounds.size.y <= room) break;
        }
        Shrink(); m_text.maxVisibleCharacters = keep;
    }
    string m_body = "";

    void Update()
    {
        if (m_bustT < 1f) { m_bustT = Mathf.Min(1f, m_bustT + Time.unscaledDeltaTime / 0.25f); if (m_bust.enabled) SlideBust(); }
        if (IsBusy && (m_ver != UILayout.Version || m_art != SceneArt.IsShowing)) Relayout();
        if (m_log.activeSelf == ChoiceService.IsOpen) m_log.SetActive(!m_narrate && !ChoiceService.IsOpen);
        bool ff = FastForward();
        if (LogScreen.IsOpen) { m_tapped = false; return; }
        if (m_job == null) return;
        if (LogScreen.KeyDown && !ChoiceService.IsOpen && Time.frameCount != m_openFrame) { UIModal.Run(LogScreen.Run()); return; }
        bool input = false;
        if (Time.frameCount != m_openFrame)
            input = WorldInput.ConfirmDown || WorldInput.CancelDown || m_tapped;
        m_tapped = false;
        if (ff && Time.unscaledTime - m_pageT > 0.06f && !ChoiceService.IsOpen) input = true;

        bool last = m_page >= m_job.pages.Count - 1;
        if (m_typing)
        {
            float cps = DialogueService.CharsPerSecond;
            m_shown = cps >= float.MaxValue ? m_total : m_shown + cps * Time.unscaledDeltaTime;
            if (input) { m_shown = m_total; WorldInput.Consume(); input = false; }
            int n = Mathf.Min(m_total, Mathf.FloorToInt(m_shown));
            m_text.maxVisibleCharacters = n;
            if (n >= m_total)
            {
                m_typing = false;
                if (last && m_job.autoLast) { FinishJob(); return; }
                m_pause.enabled = true;
            }
        }
        else if (input)
        {
            WorldInput.Consume();
            m_page++;
            if (m_page < m_job.pages.Count) ShowPage();
            else FinishJob();
        }

        if (m_pause.enabled)
        {
            var rt = m_pause.rectTransform;
            rt.anchoredPosition = new Vector2(0, 2 - Mathf.Abs(Mathf.Sin(Time.unscaledTime * Mathf.PI / 0.8f)) * 4f);
        }
    }

    void FinishJob()
    {
        var done = m_job.onDone;
        m_held = m_job.keep;
        if (m_held) m_pause.enabled = false;
        m_job = null;
        if (m_queue.Count == 0 && !m_held) SetVisible(false);
        try { done?.Invoke(); }                      // ここで次の Show が呼ばれてもよい
        catch (Exception e) { Debug.LogException(e); }
        if (m_job == null && m_queue.Count > 0) NextJob();
    }

    void SetVisible(bool on)
    {
        m_group.alpha = on ? 1 : 0;
        if (!on) { m_bustKey = null; m_bust.enabled = false; }
        m_group.blocksRaycasts = on;
        m_group.interactable = on;
    }
}
