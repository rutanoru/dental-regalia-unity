using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DentalRegalia.Battle;
using UnityEngine;

/// <summary>
/// TK menu.js innService(宿屋)。泊まる → お金を払い、暗転して全回復 →「おはようございます」→ 冒険の記録(セーブ)を勧める。
/// price=0 は TK の「王女さまから お代は いただけません!」(S.flags.fall の王都)。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class InnService
{
    public static bool IsOpen { get; private set; }
    /// <summary>朝の前に差しこむ夜の会話(TK sidestory の nightTalk)。Story が登録。無ければ何もしない。</summary>
    public static Func<IEnumerator> NightTalk;
    /// <summary>TK innPrice(r)(地方ごとの宿代)。World が地方番号から値段を出すのに使える。</summary>
    public static int PriceForRegion(int r) { int[] t = { 6, 12, 20, 32, 45, 60, 80, 100 }; return r >= 0 && r < t.Length ? t[r] : 50; }

    public static void Open(int price, Action onClose)
    {
        if (IsOpen) return;
        IsOpen = true;
        UIModal.Begin(typeof(InnService));
        UIModal.Run(Routine(price, onClose));
    }

    internal static IEnumerator Say(string text)
    {
        bool done = false;
        DialogueService.Show(new[] { text }, () => done = true);
        while (!done) yield return null;
    }

    static IEnumerator Routine(int p, Action onClose)
    {
        var c = new Box<int>(1);
        yield return ChoiceService.AskRoutine(p > 0 ? "旅の宿へ ようこそ。\n一晩 " + p + "G ですが、お泊まりに なりますか?" : "王女さまから お代は いただけません!\nどうぞ ゆっくり お休みください。",
            new[] { "泊まる", "やめる" }, 1, true, null, c);
        var party = PartyStore.Current;
        if (c.v != 0) yield return Say("またの お越しを お待ちしております。");
        else if (party.Gold < p) { UIKit.Se("buzzer"); yield return Say("おや、お金が 足りないようですね……。"); }
        else
        {
            party.Gold -= p; PartyStore.Commit();
            // TK: showPic('bg6'); me('Inn'); wait(900); fadeOut(500); healAll(); se('heal'); wait(2600); hidePic(); fadeIn(500)
            GameObject pic = null;
            var bg6 = UIData.TkSprite("TK/pic/bg6");
            if (bg6 != null)
            {
                var st = UIStyle.NewRect("InnPic", UIRoot.Instance.StoryLayer); UIStyle.Stretch(st); UIModal.Track(st);
                var img = UIStyle.MakeImage("Pic", st, bg6, Color.white); UIStyle.Stretch(img.rectTransform); img.raycastTarget = true; UIKit.Cover(img);
                pic = st.gameObject;
            }
            AudioDirector.PlayMe("inn");
            yield return Wait(0.9f);
            yield return ScreenFader.FadeTo(1f, 0.5f);
            PartyStore.HealAll(); UIKit.Se("heal");
            yield return Wait(2.6f);
            if (pic != null) UIKit.Destroy(pic);
            yield return ScreenFader.FadeTo(0f, 0.5f);
            if (NightTalk != null) { IEnumerator n = null; try { n = NightTalk(); } catch (Exception e) { Debug.LogException(e); } if (n != null) yield return n; }
            yield return Say("おはようございます。\nよく お休みに なれましたか?");
            var y = new Box<int>(1);
            yield return ChoiceService.AskRoutine("冒険の記録を つけますか?", new[] { "はい", "いいえ" }, 1, true, null, y);
            if (y.v == 0) yield return SaveScreen.Run(false, null);
        }
        IsOpen = false;
        UIModal.End(typeof(InnService));
        onClose?.Invoke();
    }

    internal static IEnumerator Wait(float s) { for (float t = 0; t < s; t += Time.unscaledDeltaTime) yield return null; }
    internal static void ResetState() { IsOpen = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { IsOpen = false; NightTalk = null; }
}

