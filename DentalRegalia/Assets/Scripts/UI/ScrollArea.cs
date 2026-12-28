using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>窓からはみ出す長い中身を、指で引く・車輪・上下キーで送る枠。</summary>
public class ScrollArea : MonoBehaviour, IBeginDragHandler, IDragHandler, IScrollHandler
{
    RectTransform m_vp, m_content; Image m_bar; float m_y;
    readonly Vector3[] m_c = new Vector3[4];
    public RectTransform Content => m_content;

    /// <summary>親の左上から (x,y) に w×h の枠。中身の高さは SetHeight で決める。</summary>
    public static ScrollArea Create(Transform parent, float x, float y, float w, float h)
    {
        var vp = UIStyle.NewRect("Scroll", parent); UIKit.PlaceTL(vp, x, y, w, h);
        var hit = vp.gameObject.AddComponent<Image>(); hit.color = new Color(0, 0, 0, 0); hit.raycastTarget = true;
        vp.gameObject.AddComponent<RectMask2D>();
        var s = vp.gameObject.AddComponent<ScrollArea>(); s.m_vp = vp;
        s.m_content = UIStyle.NewRect("Content", vp); UIKit.PlaceTL(s.m_content, 0, 0, w, h);
        s.m_bar = UIStyle.MakeImage("Bar", vp, UIStyle.WhiteSprite, new Color(0.78f, 0.84f, 1f, 0.55f)); s.m_bar.enabled = false;
        return s;
    }

    /// <summary>文だけの中身。</summary>
    public static ScrollArea Text(Transform parent, string text, float size, float x, float y, float w, float h, float lineSpacing = 0)
    {
        var s = Create(parent, x, y, w, h);
        var t = UIKit.Text(s.m_content, text, size, 0, 0, w - 10, 10); t.lineSpacing = lineSpacing;
        t.ForceMeshUpdate(); float ph = t.preferredHeight + 8;
        t.rectTransform.sizeDelta = new Vector2(w - 10, ph); s.SetHeight(ph);
        return s;
    }

    public void SetHeight(float h) { m_content.sizeDelta = new Vector2(m_content.sizeDelta.x, h); To(m_y); }
    public void ToEnd() => To(1e6f);
    public void By(float d) => To(m_y + d);
    void To(float y)
    {
        float vh = m_vp.sizeDelta.y, ch = m_content.sizeDelta.y;
        m_y = Mathf.Clamp(y, 0, Mathf.Max(0, ch - vh)); m_content.anchoredPosition = new Vector2(0, m_y);
        m_bar.enabled = ch > vh + 1; if (!m_bar.enabled) return;
        float bh = Mathf.Max(24, vh * vh / ch); var rt = m_bar.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 1); rt.sizeDelta = new Vector2(4, bh); rt.anchoredPosition = new Vector2(0, -(vh - bh) * m_y / (ch - vh));
    }
    /// <summary>上下キーで少し、左右キーで一画面ぶん送る。</summary>
    public void Keys()
    {
        var mv = WorldInput.MoveRepeat; if (mv == Vector2Int.zero) return;
        By(mv.y != 0 ? -mv.y * 90f : mv.x * m_vp.sizeDelta.y * 0.9f);
    }
    public void OnBeginDrag(PointerEventData e) { }
    public void OnDrag(PointerEventData e) { m_vp.GetWorldCorners(m_c); By(e.delta.y * m_vp.rect.height / Mathf.Max(1f, m_c[1].y - m_c[0].y)); }
    public void OnScroll(PointerEventData e) => By(-Mathf.Clamp(e.scrollDelta.y, -3f, 3f) * 40f);
}
