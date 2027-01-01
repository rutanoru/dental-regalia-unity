using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// タッチ用の仮想パッド。TK の #pad と同じ、左下に円形パッド(設定で四角い十字)、右下に A(決定)・B(戻る)。押した結果は WorldInput に合成される。
/// Mode=Auto のときは、モバイル端末か、一度でも画面に触れたら表示する。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public class VirtualPad : MonoBehaviour
{
    public enum PadMode { Auto, On, Off }
    /// <summary>TK OPT.padMode(設定の「画面パッドの設定」)。</summary>
    public static PadMode Mode => GameOptions.Data.padMode == "always" ? PadMode.On : GameOptions.Data.padMode == "off" ? PadMode.Off : PadMode.Auto;
    /// <summary>設定の間の見本。窓が出ていても、表示しない設定でも見せる。</summary>
    public static bool Preview;
    /// <summary>パッドのいちばん上の高さ(座標)。</summary>
    public static float TopEdge => s_inst != null ? s_inst.m_top : 0f;
    /// <summary>今のシーンで出してよいか(UIRoot がシーンごとに決める)。</summary>
    public static bool SceneAllowsPad = true;
    public static bool IsVisible => s_inst != null && s_inst.m_group.alpha > 0.01f;

    static VirtualPad s_inst;

    CanvasGroup m_group;
    DPad m_dpad;

    public static void Build(RectTransform layer)
    {
        if (s_inst != null) return;
        var root = UIStyle.NewRect("VirtualPad", layer);
        UIStyle.Stretch(root);
        s_inst = root.gameObject.AddComponent<VirtualPad>();
        s_inst.m_group = root.gameObject.AddComponent<CanvasGroup>();
        s_inst.m_group.alpha = 0f; s_inst.m_group.blocksRaycasts = false;

        // 方向キー。円形パッド(指に つまみが ついてくる)か、十字(四角いボタン4つ。間をすべらせても効く)
        var dp = UIStyle.MakeImage("DPad", root, UIStyle.WhiteSprite, new Color(0, 0, 0, 0));
        dp.raycastTarget = true; s_inst.m_dp = dp.rectTransform;
        string[] arrows = { "▲", "▼", "◀", "▶" };
        var keys = new Image[4];
        for (int i = 0; i < 4; i++)
        {
            keys[i] = UIStyle.MakeImage("Key" + i, dp.transform, UIStyle.PanelSprite, KeyColor); keys[i].type = Image.Type.Sliced;
            var t = UIStyle.MakeText("Arrow", keys[i].transform, arrows[i], 26, TextAlignmentOptions.Center, new Color(1, 1, 1, 0.95f)); UIStyle.Stretch(t.rectTransform);
        }
        var cb = UIStyle.MakeImage("Stick", dp.transform, UIStyle.CircleSprite, new Color(0.11f, 0.16f, 0.4f, 0.58f)); UIStyle.Stretch(cb.rectTransform);
        UIStyle.Stretch(UIStyle.MakeImage("Ring", cb.transform, UIStyle.RingSprite, new Color(0.9f, 0.92f, 1f, 0.7f)).rectTransform);
        for (int i = 0; i < 4; i++)
        {
            var t = UIStyle.MakeText("Arrow" + i, cb.transform, arrows[i], 22, TextAlignmentOptions.Center, new Color(1, 1, 1, 0.9f)); var at = ArrowAt[i];
            t.rectTransform.anchorMin = t.rectTransform.anchorMax = at; t.rectTransform.pivot = new Vector2(0.5f, 0.5f); t.rectTransform.anchoredPosition = Vector2.zero; t.rectTransform.sizeDelta = new Vector2(40, 40);
        }
        var knob = UIStyle.MakeImage("Knob", cb.transform, UIStyle.CircleSprite, KnobColor);
        UIStyle.Stretch(UIStyle.MakeImage("Ring", knob.transform, UIStyle.RingSprite, new Color(1, 1, 1, 0.9f)).rectTransform);
        s_inst.m_stick = cb.gameObject; s_inst.m_knob = knob.rectTransform;
        s_inst.m_dpad = dp.gameObject.AddComponent<DPad>(); s_inst.m_dpad.keys = keys; s_inst.m_dpad.knob = knob; s_inst.m_keys = keys;

        // A(決定)・B(戻る)
        s_inst.m_a = MakeButton(root, "A", "決定", true);
        s_inst.m_b = MakeButton(root, "B", "戻る", false);
    }

    internal static readonly Color KeyColor = new Color(0.24f, 0.32f, 0.72f, 0.72f), KeyHi = new Color(0.55f, 0.68f, 1f, 0.95f);
    internal static readonly Color KnobColor = new Color(0.72f, 0.8f, 1f, 0.9f), KnobHi = new Color(1f, 1f, 1f, 0.98f);
    static readonly Vector2[] ArrowAt = { new Vector2(0.5f, 0.9f), new Vector2(0.5f, 0.1f), new Vector2(0.1f, 0.5f), new Vector2(0.9f, 0.5f) };
    GameObject m_stick; RectTransform m_knob;
    /// <summary>円形パッドか(設定の「方向キーの形」)。</summary>
    public static bool IsStick => O.padType != "cross";
    RectTransform m_dp, m_a, m_b; Image[] m_keys; int m_ver = -1;

    float m_top, m_fit = -1f;
    static GameOptionsData O => GameOptions.Data;
    const float LandU = 1.6f, PortU = 1.23f;   // 実寸 1px に 当たる 座標(実機の 大きさの 目安)

    // 十字と A・B の かたまりの 大きさ。もとの 大きさ(100%)は 実寸 44px 以上
    static void Dims(float fit, out float key, out float off, out float r, out float gap, out float aw, out float ah, out float dg)
    {
        bool port = UILayout.Portrait;
        key = Mathf.Max(port ? 66f : 70f, UILayout.Hit) * O.padScale * O.padD * fit;
        off = key * (1f + 0.36f * (O.padGap - 1f));   // TK: (168 + 40*(間隔-1)) の 中に 58 の 釦
        float kab = O.padScale * O.padAB * fit; r = (port ? 92f : 98f) * kab;
        gap = r * 0.21f * O.padGap; dg = r * 0.52f;
        aw = O.padABLay == "col" ? r : r * 2 + gap; ah = O.padABLay == "diag" ? r + dg : O.padABLay == "col" ? r * 2 + gap : r;
    }
    static float MarginX => O.padX * (UILayout.Portrait ? PortU : LandU);
    static float SideNeed(float fit) { Dims(fit, out var k, out var o, out _, out _, out var aw, out _, out _); return Mathf.Max(o * 2 + k, aw) + MarginX; }

    // 窓が出ている間、816 の窓の脇に入る縮め方(0 なら入らない)
    static float SideFit()
    {
        if (!UILayout.SideRoom) return 0f;
        float room = (UILayout.FullW - UILayout.LW) * 0.5f + 24f, w = SideNeed(1f) - MarginX, f = Mathf.Min(1f, (room - MarginX) / w);
        return f >= 0.55f ? f : 0f;
    }

    // 大きさと置き場所(TK の #pad と kinri.js padDims)
    void Arrange(float fit)
    {
        m_ver = UILayout.Version; m_fit = fit; bool port = UILayout.Portrait; float W = UILayout.FullW, H = UILayout.FullH, mx = MarginX;
        Dims(fit, out var key, out var off, out var r, out var gap, out var aw, out var ah, out var dg);
        // 画面に 入りきらない 分は 縮める
        float dw = off * 2 + key, f2 = Mathf.Min((W - 2 * mx - 16f) / (dw + aw), (H - 90f) / Mathf.Max(dw, ah));
        if (f2 < 1f) { f2 = Mathf.Max(0.4f, f2); Dims(fit * f2, out key, out off, out r, out gap, out aw, out ah, out dg); dw = off * 2 + key; }
        float tall = Mathf.Max(dw, ah), by = port ? 29f : 18f, y = Mathf.Min(by + O.padY * (port ? PortU : LandU), Mathf.Max(by, H - tall - 70f));
        float dy = port ? y + (tall - dw) * 0.5f : y, ay = port ? y + (tall - ah) * 0.5f : y;
        float dx = O.padSwap ? W - mx - dw : mx, ax = O.padSwap ? mx : W - mx - aw;
        m_top = y + tall;
        UIStyle.Place(m_dp, new Vector2(0, 0), new Vector2(dx, dy), new Vector2(dw, dw));
        Vector2[] p = { new Vector2(0, off), new Vector2(0, -off), new Vector2(-off, 0), new Vector2(off, 0) };
        for (int i = 0; i < 4; i++) UIStyle.Place(m_keys[i].rectTransform, new Vector2(0.5f, 0.5f), p[i], new Vector2(key, key));
        bool st = IsStick; m_stick.SetActive(st); foreach (var k in m_keys) k.gameObject.SetActive(!st);
        UIStyle.Place(m_knob, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * (dw * 0.42f)); m_dpad.Release();
        bool col = O.padABLay == "col";
        UIStyle.Place(m_b, new Vector2(0, 0), new Vector2(ax, ay), new Vector2(r, r));
        UIStyle.Place(m_a, new Vector2(0, 0), new Vector2(col ? ax : ax + r + gap, ay + (col ? r + gap : O.padABLay == "diag" ? dg : 0f)), new Vector2(r, r));
        float fs = r / (port ? 92f : 98f);
        foreach (var b in new[] { m_a, m_b }) { var t = (RectTransform)b.Find("Label"); t.localScale = new Vector3(fs, fs, 1); }
        foreach (var k in m_keys) k.transform.Find("Arrow").localScale = Vector3.one * (key / (port ? 66f : 70f));
    }

    /// <summary>検分用: 上下左右と A・B の 中心(画面の 割合、左上が 0)と 大きさ(座標)。</summary>
    public static string ProbeRects()
    {
        if (s_inst == null) return "-"; var sb = new System.Text.StringBuilder(); string[] n = { "U", "D", "L", "R", "A", "B" }; var c = new Vector3[4];
        for (int i = 0; i < 6; i++)
        {
            var t = i < 4 ? s_inst.m_keys[i].rectTransform : i == 4 ? s_inst.m_a : s_inst.m_b; t.GetWorldCorners(c);
            var m = (c[0] + c[2]) * 0.5f; var ci = System.Globalization.CultureInfo.InvariantCulture;
            sb.Append(n[i]).Append('=').Append((m.x / Screen.width).ToString("0.000", ci)).Append(',').Append((1f - m.y / Screen.height).ToString("0.000", ci)).Append(',').Append(((c[2].x - c[0].x) / Screen.width).ToString("0.000", ci)).Append(' ');
        }
        return sb.Append("alpha=").Append(s_inst.m_group.alpha).Append(" fit=").Append(s_inst.m_fit).ToString();
    }

    static RectTransform MakeButton(RectTransform root, string key, string label, bool confirm)
    {
        var img = UIStyle.MakeImage(confirm ? "Confirm" : "Cancel", root, UIStyle.CircleSprite,
            confirm ? new Color(0.72f, 0.26f, 0.26f, 0.72f) : new Color(0.2f, 0.28f, 0.62f, 0.62f));
        img.raycastTarget = true;
        var ring = UIStyle.MakeImage("Ring", img.transform, UIStyle.RingSprite, new Color(0.9f, 0.92f, 1f, 0.6f));
        UIStyle.Stretch(ring.rectTransform);
        var t = UIStyle.MakeText("Label", img.transform, "<b><size=30>" + key + "</size></b>\n<size=17>" + label + "</size>", 26, TextAlignmentOptions.Center);
        t.lineSpacing = -18; UIStyle.Stretch(t.rectTransform);
        var b = img.gameObject.AddComponent<PadButton>();
        b.confirm = confirm; b.image = img;
        return img.rectTransform;
    }

    void Update()
    {
        bool modal = UIModal.AnyOpen && !Preview; float side = modal && !UILayout.Portrait ? SideFit() : 0f, fit = modal && side > 0f ? side : 1f;
        if (m_ver != UILayout.Version || !Mathf.Approximately(m_fit, fit)) Arrange(fit);
        // 横長で左右に余りがあれば、会話や窓の間も脇に出したまま(TK の重ね表示)。無ければ、窓が出ている間は隠す
        var mode = Mode; bool want = Preview || (SceneAllowsPad && !UIModal.QuizOpen && (side > 0f || !modal) && (mode == PadMode.On || (mode == PadMode.Auto && UILayout.Touch)));
        // 見本が 窓に 重なる 画面では、押した 指を 下の 一覧へ 通す
        bool hit = want && !(Preview && !UILayout.Portrait && SideFit() < 1f);
        float a = want ? Mathf.Clamp(O.padOp, 0.3f, 1f) : 0f;
        if (m_group.alpha != a || m_group.blocksRaycasts != hit)
        {
            m_group.alpha = a; m_group.blocksRaycasts = hit;
            if (!hit) { m_dpad.Release(); WorldInput.SetPadConfirmHeld(false); }
        }
    }

    void OnEnable() { GameOptions.Changed += Dirty; }
    void OnDisable() { GameOptions.Changed -= Dirty; }
    void Dirty() { m_ver = -1; }
    void OnDestroy() { if (s_inst == this) s_inst = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { s_inst = null; SceneAllowsPad = true; Preview = false; }

    // ------------------------------------------------------------
    class DPad : MonoBehaviour, IInitializePotentialDragHandler, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public Image[] keys; public Image knob;
        int m_pointer = int.MinValue;
        Vector2Int m_dir;

        public void OnInitializePotentialDrag(PointerEventData e) => e.useDragThreshold = false;   // 少しの 動きから ついて行く
        public void OnPointerDown(PointerEventData e) { if (m_pointer != int.MinValue) return; m_pointer = e.pointerId; UpdateDir(e); }
        public void OnDrag(PointerEventData e) { if (e.pointerId == m_pointer) UpdateDir(e); }
        public void OnPointerUp(PointerEventData e) { if (e.pointerId == m_pointer) Release(); }

        public void Release() { m_pointer = int.MinValue; if (knob != null) { knob.rectTransform.anchoredPosition = Vector2.zero; knob.color = KnobColor; } SetDir(Vector2Int.zero); }

        void UpdateDir(PointerEventData e)
        {
            var rt = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, e.position, e.pressEventCamera, out var p)) return;
            p -= rt.rect.center;   // 基準点は 左下。十字の 真ん中から 測る
            float r = rt.rect.width * 0.5f;
            Vector2Int d = Vector2Int.zero;
            bool st = IsStick; float ax = Mathf.Abs(p.x), ay = Mathf.Abs(p.y);
            if (st) { if (m_dir.x != 0) ax *= 1.25f; else if (m_dir.y != 0) ay *= 1.25f; }   // ななめの あたりで 向きが ちらつかない
            if (knob != null) { knob.rectTransform.anchoredPosition = Vector2.ClampMagnitude(p, r * 0.58f); knob.color = KnobHi; }
            if (p.magnitude > r * (st ? 0.22f : 0.16f))
                d = ax > ay ? new Vector2Int(p.x > 0 ? 1 : -1, 0) : new Vector2Int(0, p.y > 0 ? 1 : -1);
            SetDir(d);
        }

        void SetDir(Vector2Int d)
        {
            m_dir = d;
            WorldInput.SetPadDirection(d);
            if (keys == null) return;
            keys[0].color = Hi(d.y > 0); keys[1].color = Hi(d.y < 0); keys[2].color = Hi(d.x < 0); keys[3].color = Hi(d.x > 0);
        }

        static Color Hi(bool on) => on ? KeyHi : KeyColor;
        void OnDisable() { Release(); }
    }

    class PadButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public bool confirm;
        public Image image;
        Color m_base;
        void Awake() { m_base = image != null ? image.color : Color.white; }
        public void OnPointerDown(PointerEventData e)
        {
            if (image != null) { m_base = image.color; image.color = new Color(0.45f, 0.55f, 0.95f, 0.8f); }
            if (confirm) { WorldInput.PressPadConfirm(); WorldInput.SetPadConfirmHeld(true); }
            else WorldInput.PressPadCancel();
        }
        public void OnPointerUp(PointerEventData e)
        {
            if (image != null) image.color = m_base;
            if (confirm) WorldInput.SetPadConfirmHeld(false);
        }
    }
}
