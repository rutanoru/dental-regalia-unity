using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>画面全体の暗転。一番手前のキャンバスに黒い板を置く。</summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class ScreenFader
{
    static CanvasGroup s_group;

    public static float Alpha => s_group == null ? 0f : s_group.alpha;

    static CanvasGroup Group
    {
        get
        {
            if (s_group == null)
            {
                var go = new GameObject("ScreenFader", typeof(RectTransform));
                go.transform.SetParent(CoreRunner.Instance.transform, false);
                var c = go.AddComponent<Canvas>();
                c.renderMode = RenderMode.ScreenSpaceOverlay;
                c.sortingOrder = 30000;
                var img = new GameObject("Black", typeof(RectTransform)).AddComponent<Image>();
                img.transform.SetParent(go.transform, false);
                img.color = Color.black;
                var rt = img.rectTransform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
                s_group = go.AddComponent<CanvasGroup>();
                s_group.alpha = 0f; s_group.blocksRaycasts = false; s_group.interactable = false;
                go.AddComponent<GraphicRaycaster>();
            }
            return s_group;
        }
    }

    public static void SetAlpha(float a) { var g = Group; g.alpha = a; g.blocksRaycasts = a > 0.01f; }

    public static IEnumerator FadeTo(float target, float duration)
    {
        var g = Group;
        float from = g.alpha;
        g.blocksRaycasts = true;
        if (duration <= 0f) g.alpha = target;
        else
        {
            for (float t = 0; t < duration; t += Time.unscaledDeltaTime)
            {
                g.alpha = Mathf.Lerp(from, target, t / duration);
                yield return null;
            }
            g.alpha = target;
        }
        g.blocksRaycasts = target > 0.01f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { s_group = null; }
}
