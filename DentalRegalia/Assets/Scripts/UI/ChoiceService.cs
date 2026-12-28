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
    /// <summary>取消で抜けられる問いか(「もどる」「×」を出すか)。</summary>
    public static bool CanCancel { get; private set; }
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
        IsOpen = true; CanCancel = false;
        options = options ?? new string[0];
        int n = options.Length;
        bool port = UILayout.Portrait;
        float rowH = Mathf.Max(port ? 54f : 44f, UILayout.Hit), pad = port ? 20 : 26;
        float full = port ? UILayout.FullH : UIKit.SH, room = port ? full * 0.44f : full - 186 - 6 - 8;
        float wh = n * rowH + pad; if (wh > room) wh = Mathf.Max(2, Mathf.Floor((room - pad) / rowH)) * rowH + pad;   // 入りきらない 時は 送って 選ぶ
        DialogueService.ChoiceInset = port ? wh : 0;
        if (!string.IsNullOrEmpty(question))
        {
            bool typed = false;
            DialogueService.ShowQuestion(question, () => typed = true);
            while (!typed) yield return null;
        }
        int maxLen = 0; foreach (var o in options) maxLen = Mathf.Max(maxLen, (o ?? "").Length);
        float ww = port ? UIKit.SW - 8 : Mathf.Clamp(maxLen * 26 + 60, 180, UIKit.SW - 16);
        s_stage = UIKit.Stage(UIRoot.Instance.OverlayLayer, "ChoiceStage");
        UIModal.Track(s_stage); UIKit.FitStage(s_stage, full);
        bool ask = !string.IsNullOrEmpty(question);
        // TK: mkWin(SW - ww - 8, SH - 186 - (n * 44 + 30) - 6, ww, null, 'choice')
        // 横は 問いの 窓の すぐ上(名札と 重なる ほど 広い 時は その 上)、縦は 問いの 窓の 下に 別の 窓
        float y = port ? full - UILayout.BackBar - wh : ask ? DialogueService.WindowTop - wh - 6 : (full - wh) / 2;
        if (!port && ask && DialogueService.HasPlate && ww > UIKit.SW - 270) y = Mathf.Max(4, y - 54);
        var win = UIKit.Win(s_stage, port ? 4 : UIKit.SW - ww - 8, y, ww, wh, "Choice", true);
        var body = UIKit.Body(win, 12, pad / 2, 12, pad / 2);
        var menu = MenuList.Create(body, 1, rowH, 24f); menu.Boxed = port;
        CanCancel = allowCancel;
        var items = new MenuEntry[n];
        for (int i = 0; i < n; i++) items[i] = new MenuEntry(UIKit.Esc(options[i]));
        var box = new Box<int>(-1);
        yield return UIKit.Select(menu, items, box, new UIKit.SelectOpts { cancel = allowCancel });
        UIKit.Destroy(s_stage); s_stage = null;
        DialogueService.Hide(); DialogueService.ChoiceInset = 0;
        IsOpen = false; CanCancel = false;
        int res = box.v < 0 ? cancelIndex : box.v;
        if (r != null) r.v = res;
        onPick?.Invoke(res);
    }

    public static void CloseImmediate()
    {
        if (s_stage != null) UIKit.Destroy(s_stage);
        s_stage = null; IsOpen = false; CanCancel = false; DialogueService.ChoiceInset = 0;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { IsOpen = false; CanCancel = false; s_stage = null; }
}
