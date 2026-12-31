using System;
using System.Collections;
using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// ふっかつのじゅもんの画面(TK kinri.js JUMON.show / input)。セーブ画面で控え、題の画面で入力する。
/// ブラウザでは入力欄・コピー・ファイル・共有を DrJumon.jslib が出す。Editor では写し置き(クリップボード)でやり取りする。
/// </summary>
public static class JumonScreen
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void DrJumon_Open(int input, string code, string head, string name);
    [DllImport("__Internal")] static extern string DrJumon_Event();
    [DllImport("__Internal")] static extern void DrJumon_Msg(string t);
    [DllImport("__Internal")] static extern void DrJumon_Close(int keep);
    [DllImport("__Internal")] static extern void DrJumon_Nav(int d);
    // ゲームパッドで 釦を 選ぶ(キーボードと 指は ブラウザが 受ける)
    static void Nav() { var m = WorldInput.MoveRepeat; if (m != Vector2Int.zero) DrJumon_Nav((m.y != 0 ? -m.y : m.x) < 0 ? -1 : 1); else if (WorldInput.ConfirmDown) { WorldInput.Consume(); DrJumon_Nav(0); } }
    static void Open(bool input, string code, string head, string name) { WebGLInput.captureAllKeyboardInput = false; DrJumon_Open(input ? 1 : 0, code, head, name); }
    static string Event() => DrJumon_Event();
    static void Msg(string t) => DrJumon_Msg(t);
    static void Close(bool keep) { DrJumon_Close(keep ? 1 : 0); WebGLInput.captureAllKeyboardInput = true; }
#else
    static bool s_read;
    static void Nav() { }
    static void Open(bool input, string code, string head, string name) { s_read = input; if (!input) { GUIUtility.systemCopyBuffer = code; UIKit.Toast("じゅもんを コピーしました"); } }
    static string Event() { if (!s_read) return "close"; s_read = false; return "ok" + GUIUtility.systemCopyBuffer; }
    static void Msg(string t) { UIKit.Toast(t); s_read = false; Debug.Log("[Jumon] " + t); s_close = true; }
    static void Close(bool keep) { s_close = false; }
    static bool s_close;
#endif

    static string Summary(SaveData d)
    {
        int lv = 1; try { foreach (var m in Newtonsoft.Json.Linq.JObject.Parse(d.partyJson)["members"]) if ((string)m["id"] == "hero") lv = (int)m["lv"]; } catch (Exception) { }
        return d.heroName + " Lv" + lv + " ・ " + UIData.StepChapter(d.step) + " ・ プレイ時間 " + GameFlow.FormatTime(d.playSeconds);
    }

    /// <summary>今の冒険の控えを出す。</summary>
    public static IEnumerator Show()
    {
        if (DentalRegalia.Story.StoryRecall.On) { UIKit.Se("buzzer"); yield break; }   // 回想の 間は 仲間が 入れかわって いる
        GameFlow.Snapshot(); var d = GameFlow.State; string code;
        try { code = Jumon.Pretty(Jumon.Make(d)); } catch (Exception e) { Debug.LogException(e); UIKit.Toast("じゅもんを 作れませんでした"); yield break; }
        Open(false, code, "デンタルレガリア ふっかつのじゅもん\n" + Summary(d) + "\n(この ファイルを そのまま「ファイルから」で 読み込めます)", "dental-regalia-jumon-" + DateTime.Now.ToString("yyyyMMdd") + ".txt");
        yield return null;
        while (!WorldInput.CancelDown && Event() != "close") { Nav(); yield return null; }
        WorldInput.Consume(); UIKit.Se("cancel"); Close(false);
    }

    /// <summary>入力して確かめ、よければ r.v に記録を入れる(やめたら null)。</summary>
    public static IEnumerator Input(Box<SaveData> r)
    {
        r.v = null; Open(true, "", "", ""); yield return null;
        while (true)
        {
            var ev = Event();
            if (ev == "close" || WorldInput.CancelDown) { WorldInput.Consume(); UIKit.Se("cancel"); break; }
#if UNITY_EDITOR || !UNITY_WEBGL
            if (s_close) break;
#endif
            if (ev.StartsWith("ok"))
            {
                var d = Jumon.Read(ev.Substring(2), out var err);
                if (d != null && string.IsNullOrEmpty(UIData.MapName(d.mapId))) { d.mapId = "T0"; d.x = d.y = -1; }   // 無い 地図なら 王都から(TK fixLoaded)
                if (d == null) { UIKit.Se("buzzer"); Msg(err); }
                else
                {
                    UIKit.Se("ok"); Close(true); var yes = new Box<int>(1);
                    yield return ChoiceService.AskRoutine("この 冒険を ふっかつさせますか?\n" + Summary(d), new[] { "はい", "いいえ" }, 1, true, null, yes);
                    if (yes.v == 0) { UIKit.Se("save"); r.v = d; break; }
                    Open(true, "", "", "");
                }
            }
            Nav(); yield return null;
        }
        Close(false);
    }
}
