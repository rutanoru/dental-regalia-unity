using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>メニューの1項目。</summary>
public struct MenuEntry
{
    public string label;
    public string right;     // 右寄せの補足(MP 3 / ×2 など)。null 可
    public bool enabled;
    public string help;      // 選んでいる間に出す説明。null 可
    public Sprite icon;      // 字の 前の 印(道具・装備)。null 可
    public float iconX;      // 印の 左端(0=字の 頭。字は その分 右へ)
    public float iconY, iconSize;   // 印の 上下の ずれ(上が +)と 大きさ(0=IconSize)。2行の 行などに
    public bool iconFree;    // 印を 置いても 字を 動かさない
    public MenuEntry(string label, bool enabled = true, string right = null, string help = null, Sprite icon = null, float iconX = 0)
    { this.label = label; this.enabled = enabled; this.right = right; this.help = help; this.icon = icon; this.iconX = iconX; iconY = iconSize = 0; iconFree = false; }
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
    /// <summary>選び終えても選択枠を残す(TK selectList の keep)。</summary>
    public bool KeepSelection;
    /// <summary>1列のとき左右キーで呼ぶ(TK selectList の lr: (向き, 番号))。</summary>
    public Action<int, int> OnLeftRight;
    /// <summary>行の中身を自分で作る(TK の memberRow など)。(番号, 行の中の領域)。設定すると Label/Right は空になる。</summary>
    public Action<int, RectTransform> RowDecorator;
    /// <summary>行の左の色の帯(TK .mg0〜.mg3)。null か clear で無し。SetItems の前に入れる。</summary>
    public Func<int, Color> Accent;
    /// <summary>行を箱で描く(縦持ちの大きいボタン)。</summary>
    public bool Boxed;
    /// <summary>印の 大きさと 間(TK .ico)。</summary>
    public static float IconSize => UILayout.Portrait ? 28f : 32f;
    public static float IconStep => IconSize + (UILayout.Portrait ? 6f : 8f);
    /// <summary>列の数と 行の高さを 替える(並べた 項目は そのまま)。</summary>
    public void SetGrid(int columns, float rowHeight, bool boxed = false)
    {
        rowHeight = Mathf.Max(rowHeight, UILayout.Hit); if (columns == Columns && Mathf.Approximately(rowHeight, RowHeight) && boxed == Boxed) return;
        Boxed = boxed;
        Columns = Mathf.Max(1, columns); RowHeight = rowHeight; int pend = m_pending; SetItems(m_items.ToArray()); m_pending = pend; Refresh(IsOpen || KeepSelection);
    }
    /// <summary>右の 字の ために 空ける 幅の 下限。</summary>
    public float RightMin = 60f;
    /// <summary>字を行の中央にそろえる。</summary>
    public bool Center;
    /// <summary>「保留」の色を付ける行(TK formation の .pend)。-1 で無し。</summary>
    public int PendingIndex { get => m_pending; set { m_pending = value; Refresh(IsOpen || KeepSelection); } }
    int m_pending = -1;

    readonly List<MenuEntry> m_items = new List<MenuEntry>();
    readonly List<Row> m_rows = new List<Row>();
    RectTransform m_viewport, m_content;
    TextMeshProUGUI m_empty;
    Action<int> m_onChoose, m_onCursor;
    bool m_allowCancel, m_tapOnce;
    int m_openFrame = -1;
    float m_scroll;
    Image m_bar;
    readonly Vector3[] m_vc = new Vector3[4];

    class Row
    {
        public RectTransform rt;
        public Image sel, pend;
        public TextMeshProUGUI label, right;
        public RectTransform deco;
        public Image box, bar, icon;
    }

    /// <summary>指で触れる端末では、行の高さを実寸 44px 以上にする(exact=true ならそのまま)。</summary>
    public static MenuList Create(RectTransform area, int columns = 1, float rowHeight = 40f, float fontSize = 24f, bool exact = false)
    {
        if (!exact) rowHeight = Mathf.Max(rowHeight, UILayout.Hit);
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
        // 続きがある時の目盛り(右端)
        m.m_bar = UIStyle.MakeImage("Bar", vp, UIStyle.WhiteSprite, new Color(0.78f, 0.84f, 1f, 0.55f)); m.m_bar.enabled = false;
        return m;
    }

    public void SetItems(IList<MenuEntry> items)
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
            r.label.text = RowDecorator != null ? "" : (it.label ?? "");
            r.right.text = RowDecorator != null ? "" : (it.right ?? "");
            for (int k = r.deco.childCount - 1; k >= 0; k--) Destroy(r.deco.GetChild(k).gameObject);
            if (RowDecorator != null) RowDecorator(i, r.deco);
            float gap = Boxed ? 3f : 0f;
            r.box.enabled = Boxed; UIStyle.Stretch(r.box.rectTransform, gap, gap, gap, gap); UIStyle.Stretch(r.sel.rectTransform, gap, gap, gap, gap);
            var ac = Accent != null ? Accent(i) : Color.clear;
            r.bar.enabled = ac.a > 0f;
            if (r.bar.enabled)
            {
                r.bar.color = ac; var br = r.bar.rectTransform;
                if (Boxed) { br.anchorMin = new Vector2(0, 1); br.anchorMax = Vector2.one; br.offsetMin = new Vector2(gap + 5, -gap - 3); br.offsetMax = new Vector2(-gap - 5, -gap); }
                else { br.anchorMin = Vector2.zero; br.anchorMax = new Vector2(0, 1); br.offsetMin = new Vector2(0, 1); br.offsetMax = new Vector2(4, -1); }
            }
            r.label.alignment = Center ? TextAlignmentOptions.Center : TextAlignmentOptions.Left;
            var c = it.enabled ? 1f : 0.45f;
            r.label.alpha = c; r.right.alpha = c;
            float lx = Center ? 6 : Accent != null ? 14 : 10; r.icon.enabled = it.icon != null && RowDecorator == null;
            if (r.icon.enabled)
            {
                r.icon.sprite = it.icon; r.icon.color = new Color(1, 1, 1, c); float sz = Mathf.Min(it.iconSize > 0 ? it.iconSize : IconSize, RowHeight);
                var ir = r.icon.rectTransform; ir.anchorMin = ir.anchorMax = ir.pivot = new Vector2(0, 0.5f); ir.sizeDelta = new Vector2(sz, sz); ir.anchoredPosition = new Vector2(lx + it.iconX, it.iconY);
                if (it.iconX <= 0 && !it.iconFree) lx += IconStep;
            }
            r.label.rectTransform.offsetMin = new Vector2(lx, -8);
            r.label.rectTransform.offsetMax = new Vector2(string.IsNullOrEmpty(it.right) ? -8 : -8 - Mathf.Max(RightMin, r.right.GetPreferredValues(it.right).x + 8), 8);   // 上下を 同じだけ 広げる(右の 数字・印と 高さを そろえる)
        }
        int rows = (m_items.Count + Columns - 1) / Columns;
        m_content.sizeDelta = new Vector2(0, rows * RowHeight);
        m_empty.text = m_items.Count == 0 ? EmptyText : "";
        Cursor = Mathf.Clamp(Cursor, 0, Mathf.Max(0, m_items.Count - 1));
        m_pending = -1;
        Refresh(IsOpen);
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

    /// <summary>外から結果を決めて閉じる(TK の win._finish。例: 装備画面で ◀▶ を押したら -2)。</summary>
    public void ForceFinish(int result) { if (IsOpen) Finish(result); }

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
            else if (OnLeftRight != null && mv.x != 0) { OnLeftRight(mv.x, Cursor); }
            c = Mathf.Clamp(c, 0, n - 1);
            if (c != Cursor) UIKit.Se("cursor");
            SetCursor(c);
            if (!IsOpen) return;
        }
        if (WorldInput.ConfirmDown && m_items.Count > 0) Choose(Cursor);
        else if (WorldInput.CancelDown && m_allowCancel) { UIKit.Se("cancel"); Finish(-1); }
        else if (WorldInput.ConfirmDown && m_items.Count == 0 && m_allowCancel) Finish(-1);
        AnimateSel();
    }

    void Choose(int i)
    {
        if (i < 0 || i >= m_items.Count) return;
        if (!m_items[i].enabled) { UIKit.Se("buzzer"); return; }
        UIKit.Se("ok");
        Finish(i);
    }

    void Finish(int result)
    {
        var cb = m_onChoose;
        IsOpen = false; m_onChoose = null; m_onCursor = null;
        WorldInput.Consume();
        Refresh(KeepSelection && result >= 0);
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
        for (int i = 0; i < m_rows.Count; i++)
        {
            m_rows[i].sel.enabled = showCursor && (IsOpen || KeepSelection) && i == Cursor && i < m_items.Count;
            m_rows[i].pend.enabled = i == m_pending && i < m_items.Count;
        }
        if (m_viewport == null) return;
        // カーソルの行が見えるようにスクロール
        int row = Cursor / Columns;
        float vh = m_viewport.rect.height;
        if (vh <= 0) return;
        float top = row * RowHeight, bottom = top + RowHeight;
        if (top < m_scroll) m_scroll = top;
        if (bottom > m_scroll + vh) m_scroll = bottom - vh;
        ScrollTo(m_scroll);
    }

    /// <summary>指で引く・車輪で送る。</summary>
    void ScrollTo(float v)
    {
        float vh = m_viewport.rect.height, ch = m_content.sizeDelta.y;
        m_scroll = Mathf.Clamp(v, 0, Mathf.Max(0, ch - vh));
        m_content.anchoredPosition = new Vector2(0, m_scroll);
        bool more = ch > vh + 1f && vh > 0;
        m_bar.enabled = more;
        if (!more) return;
        float bh = Mathf.Max(24f, vh * vh / ch), y = (vh - bh) * (m_scroll / (ch - vh));
        var rt = m_bar.rectTransform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 1); rt.sizeDelta = new Vector2(4, bh); rt.anchoredPosition = new Vector2(0, -y);
    }

    void AnimateSel()
    {
        if (Cursor >= m_rows.Count) return;
        float a = 0.9f + 0.1f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / 1.1f);
        m_rows[Cursor].sel.color = new Color(1, 1, 1, a);
    }

    Row MakeRow(int index)
    {
        var rt = UIStyle.NewRect("Row" + index, m_content);
        var box = UIStyle.MakeImage("Box", rt, UIStyle.SelectSprite, new Color(0.6f, 0.66f, 1f, 0.75f)); box.type = Image.Type.Sliced; box.enabled = false;
        var bar = UIStyle.MakeImage("Accent", rt, UIStyle.WhiteSprite, Color.white); bar.enabled = false;
        var sel = UIStyle.MakeImage("Sel", rt, UIStyle.CursorSprite, Color.white); UIStyle.Stretch(sel.rectTransform);
        sel.type = Image.Type.Sliced; sel.enabled = false; sel.raycastTarget = false;
        var pend = UIStyle.MakeImage("Pend", rt, UIStyle.SelectSprite, new Color(1f, 0.86f, 0.47f, 1f));
        pend.type = Image.Type.Sliced; UIStyle.Stretch(pend.rectTransform); pend.enabled = false;
        var deco = UIStyle.NewRect("Deco", rt); UIStyle.Stretch(deco);
        // タップ判定用の透明な板(選択枠が消えていても当たるように)
        var hit = UIStyle.NewRect("Hit", rt); UIStyle.Stretch(hit);
        var hitImg = hit.gameObject.AddComponent<Image>(); hitImg.color = new Color(0, 0, 0, 0); hitImg.raycastTarget = true;
        var click = hit.gameObject.AddComponent<RowClick>(); click.menu = this; click.index = index;
        var label = UIStyle.MakeText("Label", rt, "", FontSize, TextAlignmentOptions.Left);
        label.textWrappingMode = TextWrappingModes.NoWrap; label.overflowMode = TextOverflowModes.Ellipsis;
        label.enableAutoSizing = true; label.fontSizeMax = FontSize; label.fontSizeMin = Mathf.Min(FontSize, 15f);   // 長い名前は 切らずに 小さく
        UIStyle.Stretch(label.rectTransform, 10, -8, 8, -8);   // 上下に 余裕(行の高さより 低いと Ellipsis で 字が 消える)
        var icon = UIStyle.MakeImage("Icon", rt, null, Color.white); icon.enabled = false; icon.raycastTarget = false;
        var right = UIStyle.MakeText("Right", rt, "", FontSize, TextAlignmentOptions.Right);
        right.textWrappingMode = TextWrappingModes.NoWrap;
        UIStyle.Stretch(right.rectTransform, 10, 0, 10, 0);
        return new Row { rt = rt, sel = sel, pend = pend, label = label, right = right, deco = deco, box = box, bar = bar, icon = icon };
    }

    class RowClick : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IScrollHandler
    {
        public MenuList menu; public int index;
        public void OnPointerClick(PointerEventData e) { if (menu != null && !e.dragging) menu.OnRowClicked(index); }
        public void OnBeginDrag(PointerEventData e) { }
        public void OnDrag(PointerEventData e) { if (menu != null) menu.ScrollTo(menu.m_scroll + e.delta.y / menu.PixelsPerUnit()); }
        public void OnScroll(PointerEventData e) { if (menu != null) menu.ScrollTo(menu.m_scroll - Mathf.Clamp(e.scrollDelta.y, -3f, 3f) * menu.RowHeight * 0.5f); }
    }

    float PixelsPerUnit() { m_viewport.GetWorldCorners(m_vc); float h = m_viewport.rect.height; return h > 0 ? Mathf.Max(0.01f, (m_vc[1].y - m_vc[0].y) / h) : 1f; }
}
