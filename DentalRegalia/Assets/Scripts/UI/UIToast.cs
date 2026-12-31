using TMPro;
using UnityEngine;
using UnityEngine.UI;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Assembly-CSharp-Editor")]   // 試験から 置き方を 測る

/// <summary>
/// 通知(TK toast)。地図の 上では まん中、窓が 開いて いる 時と 戦闘は 右寄せ。
/// 高さは いつも 右上の 釦(メニュー・×)と 目的の 札の 下。出ている 間に 窓が 閉じて 釦や 札が 出ても、その 下へ ずれる。
/// </summary>
[DefaultExecutionOrder(200)]   // 札(GoalHud)が 置かれた 後に 測る
public class UIToast : MonoBehaviour
{
    const float Gap = 10f, Hold = 1.6f, Fade = 0.5f;
    RectTransform m_rt; CanvasGroup m_g; float m_t; bool m_mid;

    public static void Show(string text)
    {
        var root = UIRoot.Instance;
        Make(root.OverlayLayer, text, root.CurrentScene == GameFlow.WorldScene && !UIModal.AnyOpen).Place(GoalHud.Bottom);
    }

    /// <summary>layer に 1つだけ 作る(前の 知らせは すぐ 消す)。</summary>
    internal static UIToast Make(RectTransform layer, string text, bool middle)
    {
        for (int i = layer.childCount - 1; i >= 0; i--)
        {
            var old = layer.GetChild(i).GetComponent<UIToast>(); if (old == null) continue;
            old.gameObject.SetActive(false); if (Application.isPlaying) Destroy(old.gameObject); else DestroyImmediate(old.gameObject);
        }
        var rt = UIStyle.NewRect("Toast", layer); var me = rt.gameObject.AddComponent<UIToast>(); me.m_rt = rt; me.m_mid = middle;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(middle ? 0.5f : 1, 1);
        var bg = rt.gameObject.AddComponent<Image>();
        bg.sprite = UIStyle.PanelSprite; bg.type = Image.Type.Sliced; bg.color = new Color(0.08f, 0.09f, 0.16f, 0.94f); bg.raycastTarget = false;
        var t = UIStyle.MakeText("Text", rt, text, 20, TextAlignmentOptions.Center);
        float maxW = UILayout.FullW * 0.9f - 36f; t.text = DialogueWindow.KeepAll(text);
        var sz = t.GetPreferredValues(t.text, maxW, 1000f); sz.x = Mathf.Min(sz.x + 1f, maxW);
        rt.sizeDelta = new Vector2(sz.x + 36, Mathf.Max(40, sz.y + 16));
        UIStyle.Stretch(t.rectTransform, 18, 6, 18, 6);
        me.m_g = rt.gameObject.AddComponent<CanvasGroup>(); me.m_g.blocksRaycasts = false;
        return me;
    }

    /// <summary>pill=目的の 札の 下の 端(無ければ 0)。一度 下げたら 上へは 戻さない(跳ねない ように)。</summary>
    internal void Place(float pill)
    {
        float y = StageButtons.Bottom; if (pill > 0f) y = Mathf.Max(y, pill);
        y += Gap; if (m_mid) y = Mathf.Max(y, UILayout.Portrait ? UILayout.FullH * 0.16f : 118f);   // TK .toast.tmap
        y = Mathf.Max(y, -m_rt.anchoredPosition.y);
        m_rt.anchoredPosition = new Vector2(m_mid ? 0 : -16, -y);
    }

    void LateUpdate()
    {
        Place(GoalHud.Bottom);
        m_t += Mathf.Min(Time.unscaledDeltaTime, 0.1f); if (m_t > Hold) m_g.alpha = 1f - (m_t - Hold) / Fade;
        if (m_t >= Hold + Fade) Destroy(gameObject);
    }

    // ---- 確かめ用 ----
    /// <summary>画面の 左上から 測った 矩形(座標)。端に 留めた 物だけ。</summary>
    internal static Rect Box(RectTransform r)
    {
        var s = r.sizeDelta; var p = r.anchoredPosition;
        return new Rect(r.anchorMin.x * UILayout.FullW + p.x - r.pivot.x * s.x, (1 - r.anchorMin.y) * UILayout.FullH - p.y - (1 - r.pivot.y) * s.y, s.x, s.y);
    }
    internal static float Overlap(Rect a, Rect b) => Mathf.Max(0, Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin)) * Mathf.Max(0, Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin));
    public static string Report()
    {
        string o = "full=" + UILayout.FullW + "x" + UILayout.FullH; Rect? t = null; int n = 0;
        foreach (var x in UIRoot.Instance.OverlayLayer.GetComponentsInChildren<UIToast>()) { t = Box(x.m_rt); n++; }
        o += " n=" + n + " toast=" + t; float sum = 0;
        foreach (var (k, r) in new[] { ("menu", StageButtons.MenuRt), ("back", StageButtons.BackRt), ("goal", GoalHud.PillRt) })
            if (r != null) { var q = Box(r); float v = t != null ? Overlap(t.Value, q) : 0; sum += v; o += " " + k + "=" + q + ":" + v; }
        return o + " overlap=" + sum;
    }
}
