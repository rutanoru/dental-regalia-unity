using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 全画面の語り(章の幕・オープニング・エンディング)。TK の showPic + narrate に当たる:
/// 画面を黒(または絵)で覆い、その上に TK の narrate と同じ帯(枠なしの暗い帯・中央寄せ・文字送り)で文を出す。
/// \f で改ページ、{H} は主人公名。読み終えたら onDone(幕は閉じる。keepBack=true なら黒い幕を残し、Hide で外す)。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class StoryScreen
{
    public static bool IsOpen { get; private set; }
    static RectTransform s_root;
    static Image s_back, s_pic;
    static CanvasGroup s_group;

    /// <summary>黒い幕の上で text を語る。picture を渡すとその絵を幕に広げる(TK showPic)。</summary>
    public static void Show(string text, Action onDone, Sprite picture = null, bool keepBack = false)
    {
        UIModal.Run(ShowRoutine(text, onDone, picture, keepBack));
    }

    public static IEnumerator ShowRoutine(string text, Action onDone, Sprite picture = null, bool keepBack = false)
    {
        IsOpen = true;
        Ensure();
        SetPicture(picture);
        yield return Fade(1f, 0.5f);
        bool done = false;
        DialogueService.Narrate(text, () => done = true);
        while (!done) yield return null;
        if (!keepBack) { yield return Fade(0f, 0.5f); SetPicture(null); IsOpen = false; }
        onDone?.Invoke();
    }

    /// <summary>幕の絵を替える(null で黒)。</summary>
    public static void SetPicture(Sprite picture)
    {
        Ensure();
        s_pic.sprite = picture; s_pic.enabled = picture != null;
        if (picture != null)
        {
            var f = s_pic.GetComponent<AspectRatioFitter>();
            f.aspectRatio = picture.rect.width / picture.rect.height;
        }
    }

    /// <summary>keepBack で残した幕を外す。</summary>
    public static void Hide(Action onDone = null)
    {
        if (s_root == null) { IsOpen = false; onDone?.Invoke(); return; }
        CoreRunner.Run(HideRoutine(onDone));
    }

    static IEnumerator HideRoutine(Action onDone)
    {
        yield return Fade(0f, 0.5f);
        SetPicture(null); IsOpen = false;
        onDone?.Invoke();
    }

    public static void CloseImmediate()
    {
        if (s_group != null) { s_group.alpha = 0f; s_group.blocksRaycasts = false; }
        IsOpen = false;
    }

    static IEnumerator Fade(float to, float dur)
    {
        float from = s_group.alpha;
        s_group.blocksRaycasts = true;
        for (float t = 0; t < dur; t += Time.unscaledDeltaTime) { s_group.alpha = Mathf.Lerp(from, to, t / dur); yield return null; }
        s_group.alpha = to;
        s_group.blocksRaycasts = to > 0.01f;
    }

    static void Ensure()
    {
        if (s_root != null) return;
        s_root = UIStyle.NewRect("StoryScreen", UIRoot.Instance.StoryLayer);
        UIStyle.Stretch(s_root);
        s_group = s_root.gameObject.AddComponent<CanvasGroup>();
        s_group.alpha = 0f; s_group.blocksRaycasts = false;
        s_back = UIStyle.MakeImage("Black", s_root, UIStyle.WhiteSprite, Color.black);
        s_back.raycastTarget = true;
        UIStyle.Stretch(s_back.rectTransform);
        s_pic = UIStyle.MakeImage("Picture", s_root, null, Color.white);
        UIStyle.Stretch(s_pic.rectTransform);
        var f = s_pic.gameObject.AddComponent<AspectRatioFitter>();
        f.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        s_pic.enabled = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { IsOpen = false; s_root = null; s_back = null; s_pic = null; s_group = null; }
}
