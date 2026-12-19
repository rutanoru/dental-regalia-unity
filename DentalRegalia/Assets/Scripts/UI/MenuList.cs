using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>メニューの1項目。</summary>
public struct MenuItem
{
    public string label;
    public string right;     // 右寄せの補足(MP 3 / ×2 など)。null 可
    public bool enabled;
    public string help;      // 選んでいる間に出す説明。null 可
    public MenuItem(string label, bool enabled = true, string right = null, string help = null)
    { this.label = label; this.enabled = enabled; this.right = right; this.help = help; }
}

/// <summary>
/// TK の selectList に相当する選択リスト。WorldInput(上下左右・決定・取消)とタップで操作する。
/// 窓の中の領域(RectTransform)に作り、Open で入力を受け付け、選ばれたら onChoose(index)、取消なら onChoose(-1)。
/// </summary>
[DefaultExecutionOrder(-400)]
public class MenuList : MonoBehaviour
{
    public int Columns { get; private set; } = 1;
    public float RowHeight { get; private set; } = 40f;
    public float FontSize { get; private set; } = 24f;
    public int Cursor { get; private set; }
    public bool IsOpen { get; private set; }
    public int Count => m_items.Count;
    public string EmptyText = "";

    readonly List<MenuItem> m_items = new List<MenuItem>();
    readonly List<Row> m_rows = new List<Row>();
    RectTransform m_viewport, m_content;
    TextMeshProUGUI m_empty;
    Action<int> m_onChoose, m_onCursor;
    bool m_allowCancel, m_tapOnce;
    int m_openFrame = -1;
    float m_scroll;

    class Row
    {
        public RectTransform rt;
        public Image sel;
        public TextMeshProUGUI label, right;
    }

    public static MenuList Create(RectTransform area, int columns = 1, float rowHeight = 40f, float fontSize = 24f)
    {
        var vp = UIStyle.NewRect("MenuList", area);
        UIStyle.Stretch(vp);
        vp.gameObject.AddComponent<RectMask2D>();
        var m = vp.gameObject.AddComponent<MenuList>();
        m.m_viewport = vp;
        m.Columns = Mathf.Max(1, columns); m.RowHeight = rowHeight; m.FontSize = fontSize;
        m.m_content = UIStyle.NewRect("Content", vp);
        m.m_content.anchorMin = new Vector2(0, 1); m.m_content.anchorMax = new Vector2(1, 1); m.m_content.pivot = new Vector2(0.5f, 1);
        m.m_content.anchoredPosition = Vector2.zero; m.m_content.sizeDelta = new Vector2(0, 0);
        m.m_empty = UIStyle.MakeText("Empty", vp, "", fontSize, TextAlignmentOptions.TopLeft, UIStyle.DimColor);
        UIStyle.Stretch(m.m_empty.rectTransform, 10, 0, 10, 4);
        return m;
    }

    public void SetItems(IList<MenuItem> items)
    {
        m_items.Clear();
        if (items != null) m_items.AddRange(items);
        while (m_rows.Count < m_items.Count) m_rows.Add(MakeRow(m_rows.Count));
        float colGap = Columns > 1 ? 12f : 0f;
        for (int i = 0; i < m_rows.Count; i++)
        {
            var r = m_rows[i];
            bool on = i < m_items.Count;
            r.rt.gameObject.SetActive(on);
            if (!on) continue;
            var it = m_items[i];
            int col = i % Columns, row = i / Columns;
            float w = 1f / Columns;
            r.rt.anchorMin = new Vector2(col * w, 1); r.rt.anchorMax = new Vector2((col + 1) * w, 1);
            r.rt.pivot = new Vector2(0.5f, 1);
            r.rt.offsetMin = new Vector2(col > 0 ? colGap * 0.5f : 0, -(row + 1) * RowHeight);
            r.rt.offsetMax = new Vector2(col < Columns - 1 ? -colGap * 0.5f : 0, -row * RowHeight);
            r.label.text = it.label ?? "";
            r.right.text = it.right ?? "";
            var c = it.enabled ? 1f : 0.45f;
            r.label.alpha = c; r.right.alpha = c;
            r.label.rectTransform.offsetMax = new Vector2(string.IsNullOrEmpty(it.right) ? -8 : -8 - Mathf.Max(60, r.right.GetPreferredValues(it.right).x + 8), 0);
        }
        int rows = (m_items.Count + Columns - 1) / Columns;
        m_content.sizeDelta = new Vector2(0, rows * RowHeight);
        m_empty.text = m_items.Count == 0 ? EmptyText : "";
        Cursor = Mathf.Clamp(Cursor, 0, Mathf.Max(0, m_items.Count - 1));
        Refresh(true);
    }

    /// <summary>入力の受け付けを始める。tapOnce=true ならタップした項目をすぐ選ぶ(false なら1回目はカーソル移動)。</summary>
    public void Open(Action<int> onChoose, bool allowCancel = true, int startIndex = 0, Action<int> onCursor = null, bool tapOnce = true)
    {
        m_onChoose = onChoose; m_onCursor = onCursor; m_allowCancel = allowCancel; m_tapOnce = tapOnce;
        Cursor = Mathf.Clamp(startIndex, 0, Mathf.Max(0, m_items.Count - 1));
        IsOpen = true; m_openFrame = Time.frameCount;
        gameObject.SetActive(true);
        Refresh(true);
        m_onCursor?.Invoke(Cursor);
    }

    /// <summary>入力の受け付けをやめる(コールバックは呼ばない)。表示はそのまま。</summary>
    public void Close() { IsOpen = false; m_onChoose = null; m_onCursor = null; Refresh(false); }

    public void SetCursor(int i)
    {
        if (m_items.Count == 0) return;
        i = Mathf.Clamp(i, 0, m_items.Count - 1);
        if (i == Cursor) return;
        Cursor = i; Refresh(true); m_onCursor?.Invoke(Cursor);
    }

    /// <summary>外から「この項目を指した」ことにする(敵の絵をタップした等)。同じ項目をもう一度指すと決定。</summary>
    public void Point(int i)
    {
        if (!IsOpen || i < 0 || i >= m_items.Count) return;
        if (i == Cursor) Choose(i); else SetCursor(i);
    }

    void Update()
    {
        if (!IsOpen) return;
        // 窓が開いた瞬間の決定で、すぐに選ばれないように
        if (Time.frameCount == m_openFrame) { AnimateSel(); return; }
        var mv = WorldInput.MoveRepeat;
        if (mv != Vector2Int.zero && m_items.Count > 0)
        {
            int n = m_items.Count, c = Cursor;
            if (mv.y != 0)
            {
                int step = -mv.y * Columns;   // 上キー = 前の行
                c += step;
                if (c < 0) { int col = Cursor % Columns; int lastRow = (n - 1) / Columns; c = lastRow * Columns + col; if (c >= n) c -= Columns; }
                else if (c >= n) c = Cursor % Columns;
            }
            else if (Columns > 1) c = (c + mv.x + n) % n;
            SetCursor(Mathf.Clamp(c, 0, n - 1));
        }
        if (WorldInput.ConfirmDown && m_items.Count > 0) Choose(Cursor);
        else if (WorldInput.CancelDown && m_allowCancel) Finish(-1);
        else if (WorldInput.ConfirmDown && m_items.Count == 0 && m_allowCancel) Finish(-1);
        AnimateSel();
    }

    void Choose(int i)
    {
        if (i < 0 || i >= m_items.Count || !m_items[i].enabled) return;
        Finish(i);
    }

    void Finish(int result)
    {
        var cb = m_onChoose;
        IsOpen = false; m_onChoose = null; m_onCursor = null;
        WorldInput.Consume();
        Refresh(false);
        cb?.Invoke(result);
    }

    void OnRowClicked(int i)
    {
        if (!IsOpen || Time.frameCount == m_openFrame) return;
        if (m_tapOnce || i == Cursor) { SetCursor(i); Choose(i); }
        else SetCursor(i);
    }

    void Refresh(bool showCursor)
    {
        for (int i = 0; i < m_rows.Count; i++) m_rows[i].sel.enabled = showCursor && IsOpen && i == Cursor && i < m_items.Count;
        // カーソルの行が見えるようにスクロール
        int row = Cursor / Columns;
        float vh = m_viewport.rect.height;
        if (vh <= 0) return;
        float top = row * RowHeight, bottom = top + RowHeight;
        if (top < m_scroll) m_scroll = top;
        if (bottom > m_scroll + vh) m_scroll = bottom - vh;
        m_scroll = Mathf.Clamp(m_scroll, 0, Mathf.Max(0, m_content.sizeDelta.y - vh));
        m_content.anchoredPosition = new Vector2(0, m_scroll);
    }

    void AnimateSel()
    {
        if (Cursor >= m_rows.Count) return;
        float a = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / 1.1f);
        m_rows[Cursor].sel.color = new Color(1, 1, 1, a);
    }

    Row MakeRow(int index)
    {
        var rt = UIStyle.NewRect("Row" + index, m_content);
        var sel = rt.gameObject.AddComponent<Image>();
        sel.sprite = UIStyle.SelectSprite; sel.type = Image.Type.Sliced; sel.enabled = false; sel.raycastTarget = false;
        // タップ判定用の透明な板(選択枠が消えていても当たるように)
        var hit = UIStyle.NewRect("Hit", rt); UIStyle.Stretch(hit);
        var hitImg = hit.gameObject.AddComponent<Image>(); hitImg.color = new Color(0, 0, 0, 0); hitImg.raycastTarget = true;
        var click = hit.gameObject.AddComponent<RowClick>(); click.menu = this; click.index = index;
        var label = UIStyle.MakeText("Label", rt, "", FontSize, TextAlignmentOptions.Left);
        label.textWrappingMode = TextWrappingModes.NoWrap; label.overflowMode = TextOverflowModes.Ellipsis;
        UIStyle.Stretch(label.rectTransform, 10, 0, 8, 0);
        var right = UIStyle.MakeText("Right", rt, "", FontSize, TextAlignmentOptions.Right);
        right.textWrappingMode = TextWrappingModes.NoWrap;
        UIStyle.Stretch(right.rectTransform, 10, 0, 10, 0);
        return new Row { rt = rt, sel = sel, label = label, right = right };
    }

    class RowClick : MonoBehaviour, IPointerClickHandler
    {
        public MenuList menu; public int index;
        public void OnPointerClick(PointerEventData e) { if (menu != null) menu.OnRowClicked(index); }
    }
}
