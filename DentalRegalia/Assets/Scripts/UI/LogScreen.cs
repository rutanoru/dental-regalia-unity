using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>会話の記録(TK ui2 logScene)。読んだ文を新しい方から60件まで覚え、全画面で見せる。保存はしない。</summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class LogScreen
{
    const int Max = 60;
    static readonly List<KeyValuePair<string, string>> s_log = new List<KeyValuePair<string, string>>();
    public static bool IsOpen { get; private set; }
    public static int Count => s_log.Count;

    public static void Add(string name, string body)
    {
        if (string.IsNullOrEmpty(body)) return;
        if (s_log.Count > 0 && s_log[s_log.Count - 1].Value == body && s_log[s_log.Count - 1].Key == name) return;
        s_log.Add(new KeyValuePair<string, string>(name, body));
        if (s_log.Count > Max) s_log.RemoveAt(0);
    }

    /// <summary>L キー・ゲームパッドの Y。</summary>
    public static bool KeyDown
    {
        get
        {
            var kb = Keyboard.current; var gp = Gamepad.current;
            return (kb != null && kb.lKey.wasPressedThisFrame) || (gp != null && gp.buttonNorth.wasPressedThisFrame);
        }
    }

    public static IEnumerator Run()
    {
        if (IsOpen) yield break;
        IsOpen = true; UIKit.Se("ok");
        var st = UIKit.Stage(UIRoot.Instance.OverlayLayer, "Log"); UIModal.Track(st);
        var w = UIKit.Win(st, 0, 0, UIKit.SW, UIKit.SH, "Log", true);
        UIKit.Text(w.transform, "会話の 記録", 24, 18, 12, UIKit.SW - 100, 36, TextAlignmentOptions.TopLeft, UIStyle.TitleColor);
        var sb = new StringBuilder();
        if (s_log.Count == 0) sb.Append(UIKit.Dim("まだ ありません"));
        foreach (var l in s_log)
        {
            if (!string.IsNullOrEmpty(l.Key)) sb.Append("<size=19><color=#ffe08a>").Append(UIKit.Esc(l.Key)).Append("</color></size>\n");
            sb.Append(DialogueWindow.KeepAll(l.Value)).Append("\n<size=10>\n</size>");
        }
        var sc = ScrollArea.Text(w.transform, sb.ToString(), 21, 18, 62, UIKit.SW - 36, UIKit.SH - 78, 8);
        sc.ToEnd();
        int open = Time.frameCount;
        while (true)
        {
            yield return null;
            if (Time.frameCount == open) continue;
            sc.Keys();
            if (WorldInput.ConfirmDown || WorldInput.CancelDown || KeyDown) break;
        }
        WorldInput.Consume(); UIKit.Se("cancel"); UIKit.Destroy(st);
        yield return null;   // 閉じた 決定で 会話が 進まないよう 1こま 待つ
        IsOpen = false;
    }

    internal static void Reset() { IsOpen = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { s_log.Clear(); IsOpen = false; }
}
