using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// UI の見た目の共通部品。TK(index.html の .win)の窓: 青のグラデーション・白枠3px・内側に濃紺の線・角丸8px。
/// 絵は実行時に作るので、画像アセットを持たない。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class UIStyle
{
    public static readonly Vector2 ReferenceResolution = new Vector2(816, 624);   // TK の画面サイズ

    public static readonly Color TextColor = Color.white;
    public static readonly Color TitleColor = new Color32(0xff, 0xe9, 0xa0, 0xff);   // .ttl
    public static readonly Color DimColor = new Color32(0x9a, 0xa0, 0xb8, 0xff);     // .dim
    public static readonly Color SysColor = new Color32(0x8e, 0xb4, 0xff, 0xff);     // .sys
    public static readonly Color DeadColor = new Color32(0xff, 0x40, 0x40, 0xff);
    public static readonly Color CrisisColor = new Color32(0xff, 0xff, 0x50, 0xff);
    public static readonly Color GaugeBack = new Color32(0x20, 0x20, 0x3c, 0xff);
    public static readonly Color HpColor = new Color32(0xec, 0xa0, 0x40, 0xff);       // #e07838 → #f4c848 の中間
    public static readonly Color MpColor = new Color32(0x42, 0xa0, 0xde, 0xff);       // #3c78c8 → #48c8f4 の中間
    public static readonly Color GaugeLabel = new Color32(0xb4, 0xcc, 0xff, 0xff);

    public static TMP_FontAsset Font => TMP_Settings.defaultFontAsset;

    static Sprite s_cursor, s_panel, s_window, s_windowOpaque, s_select, s_white, s_circle, s_ring;

    public static Sprite WindowSprite => s_window != null ? s_window : (s_window = BuildWindowSprite());
    public static Sprite OpaqueWindowSprite => s_windowOpaque != null ? s_windowOpaque : (s_windowOpaque = BuildWindowSprite(1f));
    public static Sprite SelectSprite => s_select != null ? s_select : (s_select = BuildSelectSprite());
    /// <summary>選んでいる行(TK .row.sel: 左に金の帯、青から右へ薄く)。</summary>
    public static Sprite CursorSprite => s_cursor != null ? s_cursor : (s_cursor = BuildCursor());
    /// <summary>釦・札の地(角丸、明るいふち、塗りは詰まっている)。色は Image.color で。</summary>
    public static Sprite PanelSprite => s_panel != null ? s_panel : (s_panel = BuildPanel());
    /// <summary>暗い幕の濃さ。色の計算がリニアなので、TK(sRGB)の濃さ a と同じ見た目になる値へ直す。</summary>
    public static float Dk(float a) => 1f - Mathf.Pow(1f - a, 2.2f);

    // 縁取り(材質の _OutlineWidth)が字の内側も削って細く見えるので、その分だけ太らせる
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void FattenFont()
    {
        if (Application.isEditor || Font == null || Font.material == null) return;   // Editor では資産を汚さない
        Font.material.SetFloat("_FaceDilate", 0.2f);
    }

    public static Sprite WhiteSprite => s_white != null ? s_white : (s_white = BuildWhite());
    public static Sprite CircleSprite => s_circle != null ? s_circle : (s_circle = BuildCircle(false));
    public static Sprite RingSprite => s_ring != null ? s_ring : (s_ring = BuildCircle(true));

    // ---------------- 部品づくり ----------------
    public static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5; // UI
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    public static void Stretch(RectTransform rt, float left = 0, float bottom = 0, float right = 0, float top = 0)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom); rt.offsetMax = new Vector2(-right, -top);
    }

    /// <summary>アンカーと大きさを一度に決める。pivot もアンカーに合わせる。</summary>
    public static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
        rt.anchoredPosition = pos; rt.sizeDelta = size;
    }

    /// <summary>画面に1枚キャンバスを作る(現在のシーンに置く。シーンと一緒に消える)。</summary>
    public static Canvas CreateCanvas(string name, int sortingOrder, Transform parent = null)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        if (parent != null) go.transform.SetParent(parent, false);
        var c = go.AddComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = sortingOrder;
        var cs = go.AddComponent<CanvasScaler>();
        cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        cs.referenceResolution = ReferenceResolution;
        cs.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        cs.matchWidthOrHeight = 1f;   // 横長の画面では高さに合わせ、横に広がる
        go.AddComponent<GraphicRaycaster>();
        return c;
    }

    /// <summary>TK の会話窓/メニュー窓と同じ見た目の窓。</summary>
    public static Image MakeWindow(string name, Transform parent)
    {
        var rt = NewRect(name, parent);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = WindowSprite;
        img.type = Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = 1f;
        img.raycastTarget = true;
        // 影(box-shadow: 0 3px 10px rgba(0,0,0,.55) の代わり)
        var sh = rt.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0, 0, 0, 0.45f); sh.effectDistance = new Vector2(0, -3);
        return img;
    }

    public static TextMeshProUGUI MakeText(string name, Transform parent, string text, float size,
        TextAlignmentOptions align = TextAlignmentOptions.TopLeft, Color? color = null)
    {
        var rt = NewRect(name, parent);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.font = Font;
        t.fontSize = size;
        t.color = color ?? TextColor;
        t.alignment = align;
        t.textWrappingMode = TextWrappingModes.Normal;
        t.overflowMode = TextOverflowModes.Overflow;
        t.raycastTarget = false;
        t.richText = true;
        t.text = text;
        return t;
    }

    public static Image MakeImage(string name, Transform parent, Sprite sprite, Color color)
    {
        var rt = NewRect(name, parent);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite; img.color = color; img.raycastTarget = false;
        return img;
    }

    // ---------------- 実行時に作る絵 ----------------
    static Texture2D NewTex(int w, int h)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        t.hideFlags = HideFlags.DontSave;
        return t;
    }

    // 角丸四角の内側までの距離(正=内側)。px,py はピクセル中心。
    static float RoundRectDist(float px, float py, float w, float h, float r)
    {
        float qx = Mathf.Abs(px - w * 0.5f) - (w * 0.5f - r);
        float qy = Mathf.Abs(py - h * 0.5f) - (h * 0.5f - r);
        float ox = Mathf.Max(qx, 0), oy = Mathf.Max(qy, 0);
        float outside = Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0);
        return r - outside;
    }

    static Sprite BuildWindowSprite() => BuildWindowSprite(Dk(0.93f));

    static Sprite BuildWindowSprite(float alpha)
    {
        const int S = 64, B = 16;
        var tex = NewTex(S, S);
        var top = new Color(30 / 255f, 48 / 255f, 116 / 255f, alpha);
        var bot = new Color(12 / 255f, 20 / 255f, 64 / 255f, alpha);
        var frame = new Color32(0xe6, 0xea, 0xf6, 0xff);
        var inner = new Color(16 / 255f, 24 / 255f, 70 / 255f, 0.95f);
        var glow = new Color(120 / 255f, 150 / 255f, 1f, 1f);
        var px = new Color[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float d = RoundRectDist(x + 0.5f, y + 0.5f, S, S, 8f);
                Color c;
                if (d <= 0) c = new Color(1, 1, 1, 0);
                else if (d < 3f) c = frame;                     // 白枠 3px
                else if (d < 5f) c = inner;                     // 内側の濃紺 2px
                else
                {
                    c = Color.Lerp(bot, top, y / (float)(S - 1));
                    float g = Mathf.Clamp01(1f - (d - 5f) / 9f) * 0.22f;   // 内側の淡い光
                    c = Color.Lerp(c, new Color(glow.r, glow.g, glow.b, c.a), g);
                }
                if (d > 0 && d < 1f) c.a *= d;                  // 外周のアンチエイリアス
                px[y * S + x] = c;
            }
        tex.SetPixels(px); tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(B, B, B, B));
    }

    static Sprite BuildCursor()
    {
        const int W = 64, H = 16; var tex = NewTex(W, H); var px = new Color[W * H];
        Color blue = new Color32(0x2f, 0x6f, 0xd0, 0xff), gold = new Color32(0xff, 0xd6, 0x6e, 0xff);
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float d = RoundRectDist(x + 0.5f, y + 0.5f, W, H, 4f), u = x / (W - 1f);
                var c = x < 5 ? gold : blue; if (x >= 5) c.a = u < 0.7f ? Mathf.Lerp(1f, 0.35f, u / 0.7f) : Mathf.Lerp(0.35f, 0.12f, (u - 0.7f) / 0.3f);
                c.a *= Mathf.Clamp01(d); px[y * W + x] = c;
            }
        tex.SetPixels(px); tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(5, 5, 1, 5));
    }

    static Sprite BuildPanel()
    {
        const int S = 24, B = 8; var tex = NewTex(S, S); var px = new Color[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float d = RoundRectDist(x + 0.5f, y + 0.5f, S, S, 6f);
                var c = d < 1.6f ? Color.white : new Color(0.62f, 0.62f, 0.62f, 1f); c.a = Mathf.Clamp01(d); px[y * S + x] = c;
            }
        tex.SetPixels(px); tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(B, B, B, B));
    }

    static Sprite BuildSelectSprite()
    {
        const int S = 24, B = 8;
        var tex = NewTex(S, S);
        var px = new Color[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float d = RoundRectDist(x + 0.5f, y + 0.5f, S, S, 5f);
                Color c = d <= 0 ? new Color(1, 1, 1, 0) : (d < 1.2f ? new Color(1, 1, 1, 0.6f) : new Color(1, 1, 1, 0.06f));
                if (d > 0 && d < 1f) c.a *= d;
                px[y * S + x] = c;
            }
        tex.SetPixels(px); tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(B, B, B, B));
    }

    static Sprite BuildWhite()
    {
        var tex = NewTex(4, 4);
        var px = new Color[16]; for (int i = 0; i < 16; i++) px[i] = Color.white;
        tex.SetPixels(px); tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(1, 1, 1, 1));
    }

    static Sprite BuildCircle(bool ring)
    {
        const int S = 128;
        var tex = NewTex(S, S);
        var px = new Color[S * S];
        float r = S * 0.5f - 1f;
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = x + 0.5f - S * 0.5f, dy = y + 0.5f - S * 0.5f;
                float d = r - Mathf.Sqrt(dx * dx + dy * dy);   // 正=内側
                float a = Mathf.Clamp01(d);
                if (ring) a *= Mathf.Clamp01(5f - d);         // 幅 5px の輪
                px[y * S + x] = new Color(1, 1, 1, a);
            }
        tex.SetPixels(px); tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { s_cursor = s_panel = s_window = s_windowOpaque = s_select = s_white = s_circle = s_ring = null; }
}
