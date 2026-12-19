using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 会話窓。画面下の窓に1行(1ページ)ずつ文字送りで出し、決定キー/タップで次へ。全部終わったら onDone。
/// 「名前「…」」の形の行は、TK と同じく名前を窓の左上の札に出す。{H} は主人公の名前に置き換える。
/// 開いている間 IsOpen が true(マップ側はこの間プレイヤーを動かさないこと)。
/// 窓を閉じた決定入力は WorldInput.Consume() で使い切るので、同じフレームでまた話しかけることはない。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class DialogueService
{
    public static bool IsOpen => s_window != null && s_window.IsBusy;
    /// <summary>1秒あたりの文字数。</summary>
    public static float CharsPerSecond = 45f;

    static DialogueWindow s_window;

    public static void Show(string[] lines, Action onDone)
    {
        if (lines == null || lines.Length == 0) { onDone?.Invoke(); return; }
        Window.Enqueue(lines, onDone);
    }

    public static void Show(string line, Action onDone = null) => Show(new[] { line }, onDone);

    /// <summary>待っている会話も含めてすぐ閉じる(シーン切り替え時など)。各 onDone は呼ばれる。</summary>
    public static void CloseImmediate() { if (s_window != null) s_window.Abort(); }

    static DialogueWindow Window
    {
        get
        {
            if (s_window == null) s_window = DialogueWindow.Build(UIRoot.Instance.DialogueLayer);
            return s_window;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { s_window = null; CharsPerSecond = 45f; }
}

[DefaultExecutionOrder(-500)]   // マップ(既定 0)より先に入力を見て、使った決定は Consume する
public class DialogueWindow : MonoBehaviour, IPointerClickHandler
{
    class Job { public string[] lines; public Action onDone; }

    readonly Queue<Job> m_queue = new Queue<Job>();
    Job m_job;
    int m_line;
    float m_shown;
    int m_total;
    bool m_typing, m_tapped;
    int m_openFrame = -1;

    CanvasGroup m_group;
    RectTransform m_box;
    TextMeshProUGUI m_text, m_name, m_pause;
    GameObject m_namePlate;

    public bool IsBusy => m_job != null;

    static readonly Regex SpeakerRe = new Regex("^([^「\\n]{1,14})「([\\s\\S]*)$");
    static readonly Regex NotNameRe = new Regex("[、。!?！？…]");

    public static DialogueWindow Build(RectTransform layer)
    {
        // 全面の透明な板: どこをタップしても次へ進む(下のワールドへのタップも止める)
        var root = UIStyle.NewRect("Dialogue", layer);
        UIStyle.Stretch(root);
        var blocker = root.gameObject.AddComponent<Image>();
        blocker.color = new Color(0, 0, 0, 0); blocker.raycastTarget = true;
        var w = root.gameObject.AddComponent<DialogueWindow>();
        w.m_group = root.gameObject.AddComponent<CanvasGroup>();

        // 窓: TK は (0, SH-186, SW, 186)
        var box = UIStyle.MakeWindow("Window", root);
        w.m_box = box.rectTransform;
        w.m_box.anchorMin = new Vector2(0, 0); w.m_box.anchorMax = new Vector2(1, 0); w.m_box.pivot = new Vector2(0.5f, 0);
        w.m_box.offsetMin = new Vector2(6, 6); w.m_box.offsetMax = new Vector2(-6, 6 + 180);

        w.m_text = UIStyle.MakeText("Text", box.transform, "", 26);
        w.m_text.lineSpacing = 8;
        UIStyle.Stretch(w.m_text.rectTransform, 26, 18, 26, 16);

        w.m_pause = UIStyle.MakeText("Pause", box.transform, "▼", 18, TextAlignmentOptions.Center);
        UIStyle.Place(w.m_pause.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 2), new Vector2(40, 24));

        // 名前の札(TK .msg .nm: 窓の左上、上に54px はみ出す)
        var plate = UIStyle.MakeWindow("NamePlate", box.transform);
        UIStyle.Place(plate.rectTransform, new Vector2(0, 1), new Vector2(0, 50), new Vector2(160, 48));
        w.m_namePlate = plate.gameObject;
        w.m_name = UIStyle.MakeText("Name", plate.transform, "", 24, TextAlignmentOptions.Center);
        w.m_name.textWrappingMode = TextWrappingModes.NoWrap;
        UIStyle.Stretch(w.m_name.rectTransform, 14, 2, 14, 2);

        w.SetVisible(false);
        return w;
    }

    public void Enqueue(string[] lines, Action onDone)
    {
        m_queue.Enqueue(new Job { lines = lines, onDone = onDone });
        if (m_job == null) NextJob();
    }

    // 開いている会話も待っている会話も閉じ、それぞれの onDone は呼ぶ(呼び出し側の入力ブロック等が残らないように)
    public void Abort()
    {
        var pending = new List<Action>();
        if (m_job != null) pending.Add(m_job.onDone);
        while (m_queue.Count > 0) pending.Add(m_queue.Dequeue().onDone);
        m_job = null; SetVisible(false);
        foreach (var cb in pending)
        {
            try { cb?.Invoke(); } catch (Exception e) { Debug.LogException(e); }
        }
        if (m_job != null) Abort();   // onDone の中で また Show された場合も閉じる
    }

    void NextJob()
    {
        m_job = m_queue.Count > 0 ? m_queue.Dequeue() : null;
        if (m_job == null) { SetVisible(false); return; }
        m_openFrame = Time.frameCount;
        m_line = 0;
        SetVisible(true);
        ShowLine();
    }

    void ShowLine()
    {
        string raw = m_job.lines[m_line] ?? "";
        raw = raw.Replace("{H}", GameFlow.HeroName).Replace("\\n", "\n");
        string speaker = null, body = raw;
        var m = SpeakerRe.Match(raw);
        if (m.Success && !NotNameRe.IsMatch(m.Groups[1].Value))
        {
            speaker = m.Groups[1].Value.Trim();
            body = "「" + m.Groups[2].Value;
        }
        m_namePlate.SetActive(!string.IsNullOrEmpty(speaker));
        if (speaker != null)
        {
            m_name.text = speaker;
            var size = m_name.GetPreferredValues(speaker);
            ((RectTransform)m_namePlate.transform).sizeDelta = new Vector2(Mathf.Max(120, size.x + 44), 48);
        }
        m_text.text = body;
        m_text.maxVisibleCharacters = 0;
        m_text.ForceMeshUpdate();
        m_total = m_text.textInfo.characterCount;
        m_shown = 0; m_typing = true; m_tapped = false;
        m_pause.enabled = false;
    }

    public void OnPointerClick(PointerEventData e) { if (m_job != null) m_tapped = true; }

    void Update()
    {
        if (m_job == null) return;
        bool input = false;
        if (Time.frameCount != m_openFrame)
        {
            input = WorldInput.ConfirmDown || WorldInput.CancelDown || m_tapped;
        }
        m_tapped = false;

        if (m_typing)
        {
            m_shown += DialogueService.CharsPerSecond * Time.unscaledDeltaTime;
            if (input) { m_shown = m_total; WorldInput.Consume(); input = false; }
            int n = Mathf.Min(m_total, Mathf.FloorToInt(m_shown));
            m_text.maxVisibleCharacters = n;
            if (n >= m_total) { m_typing = false; m_pause.enabled = true; }
        }
        else if (input)
        {
            WorldInput.Consume();
            m_line++;
            if (m_line < m_job.lines.Length) ShowLine();
            else
            {
                var done = m_job.onDone;
                m_job = null;
                if (m_queue.Count == 0) SetVisible(false);
                done?.Invoke();                      // ここで次の Show が呼ばれてもよい
                if (m_job == null && m_queue.Count > 0) NextJob();
            }
        }

        if (m_pause.enabled)
        {
            var rt = m_pause.rectTransform;
            rt.anchoredPosition = new Vector2(0, 2 + Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4f)) * 4f);
        }
    }

    void SetVisible(bool on)
    {
        m_group.alpha = on ? 1 : 0;
        m_group.blocksRaycasts = on;
        m_group.interactable = on;
    }
}
