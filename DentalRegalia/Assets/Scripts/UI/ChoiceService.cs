using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// TK core.js の ask / confirmYN。問い(会話窓。\f でページ、「名前「…」」で名前札と顔)を出し、
/// 会話窓の右上に選択肢の窓を出す。onPick(番号)。取消は cancelIndex(既定 -1)。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class ChoiceService
{
    public static bool IsOpen { get; private set; }
    static RectTransform s_stage;

    /// <summary>
    /// 問いと選択肢。question が空なら会話窓は出さずに選択肢だけ。
    /// cancelIndex: 取消キーで返す番号(TK ask の cancelIdx。-1 なら -1 を返す)。allowCancel=false なら取消できない。
    /// </summary>
    public static void Ask(string question, string[] options, Action<int> onPick, int cancelIndex = -1, bool allowCancel = true)
    {
        UIModal.Run(AskRoutine(question, options, cancelIndex, allowCancel, onPick));
    }

    /// <summary>はい/いいえ(TK confirmYN)。</summary>
    public static void Confirm(string question, Action<bool> onAnswer)
    {
        Ask(question, new[] { "はい", "いいえ" }, i => onAnswer?.Invoke(i == 0), 1);
    }

    /// <summary>コルーチンの中から使う形。r.v に番号。</summary>
    public static IEnumerator AskRoutine(string question, string[] options, int cancelIndex, bool allowCancel, Action<int> onPick, Box<int> r = null)
    {
        IsOpen = true;
        if (!string.IsNullOrEmpty(question))
        {
            bool typed = false;
            DialogueService.ShowQuestion(question, () => typed = true);
            while (!typed) yield return null;
        }
        options = options ?? new string[0];
        int n = options.Length;
        int maxLen = 0; foreach (var o in options) maxLen = Mathf.Max(maxLen, (o ?? "").Length);
        float ww = Mathf.Max(180, maxLen * 28 + 60), wh = n * 44 + 30;
        s_stage = UIKit.Stage(UIRoot.Instance.OverlayLayer, "ChoiceStage");
        UIModal.Track(s_stage);
        // TK: mkWin(SW - ww - 8, SH - 186 - (n * 44 + 30) - 6, ww, null, 'choice')
        float y = string.IsNullOrEmpty(question) ? (UIKit.SH - wh) / 2 : UIKit.SH - 186 - wh - 6;
        var win = UIKit.Win(s_stage, UIKit.SW - ww - 8, y, ww, wh, "Choice");
        var body = UIKit.Body(win, 12, 13, 12, 13);
        var menu = MenuList.Create(body, 1, 44f, 24f);
        var items = new MenuEntry[n];
        for (int i = 0; i < n; i++) items[i] = new MenuEntry(UIKit.Esc(options[i]));
        var box = new Box<int>(-1);
        yield return UIKit.Select(menu, items, box, new UIKit.SelectOpts { cancel = allowCancel });
        UIKit.Destroy(s_stage); s_stage = null;
        DialogueService.Hide();
        IsOpen = false;
        int res = box.v < 0 ? cancelIndex : box.v;
        if (r != null) r.v = res;
        onPick?.Invoke(res);
    }

    public static void CloseImmediate()
    {
        if (s_stage != null) UIKit.Destroy(s_stage);
        s_stage = null; IsOpen = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { IsOpen = false; s_stage = null; }
}
