using DentalRegalia.Story;
using DentalRegalia.World;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 歩いている間の「▶ 目的」の札と、フィールドの方角の三角(TK ui2 の 5)。
/// 目的が変わった時・別の地方や町へ入った時に4秒だけ文を開き、そのあと畳む。押すと開く/畳む。
/// 物語が操作を返している間(<see cref="StoryDirector.RoamGoal"/>)は、その文を出したままにする。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public class GoalHud : MonoBehaviour, IPointerClickHandler
{
    static GoalHud s_inst;
    RectTransform m_pill; Image m_bg; TextMeshProUGUI m_text;
    ArrowMark m_arrow; RectTransform m_layer;
    string m_key = "", m_mapKey = ""; float m_until; int m_ver = -1; string m_shown;

    /// <summary>確かめ用: 札に今出ている文(出ていなければ null)。</summary>
    public static string ShownText => s_inst != null && s_inst.m_pill.gameObject.activeInHierarchy ? s_inst.m_shown : null;
    public static bool ArrowShown => s_inst != null && s_inst.m_arrow.gameObject.activeInHierarchy;

    /// <summary>札の 下の 端(画面の 上から)。出ていなければ 0。</summary>
    internal static float Bottom => s_inst != null && s_inst.m_pill.gameObject.activeInHierarchy ? s_inst.m_pill.sizeDelta.y - s_inst.m_pill.anchoredPosition.y : 0f;

    public static void Build(RectTransform layer)
    {
        if (s_inst != null) return;
        var root = UIStyle.NewRect("GoalHud", layer); UIStyle.Stretch(root);
        var h = s_inst = root.gameObject.AddComponent<GoalHud>(); h.m_layer = root;
        var ar = UIStyle.NewRect("Arrow", root); h.m_arrow = ar.gameObject.AddComponent<ArrowMark>(); h.m_arrow.raycastTarget = false;
        ar.anchorMin = ar.anchorMax = Vector2.zero; ar.pivot = new Vector2(0.5f, 0.5f); ar.sizeDelta = new Vector2(10, 10);
        h.m_bg = UIStyle.MakeImage("Pill", root, UIStyle.PanelSprite, new Color(0.16f, 0.22f, 0.5f, 0.9f));
        h.m_bg.type = Image.Type.Sliced; h.m_bg.raycastTarget = true; h.m_pill = h.m_bg.rectTransform;
        h.m_text = UIStyle.MakeText("Text", h.m_pill, "", 18, TextAlignmentOptions.Left); h.m_text.raycastTarget = false;
        h.m_pill.gameObject.SetActive(false); ar.gameObject.SetActive(false);
    }

    public void OnPointerClick(PointerEventData e)
    {
        if (StoryDirector.RoamGoal != null) return;
        m_until = m_until > Time.unscaledTime ? 0 : Time.unscaledTime + 5f;
    }

    void LateUpdate()
    {
        var wm = WorldManager.Instance; string roam = StoryDirector.RoamGoal;
        bool free = UIRoot.Instance.CurrentScene == GameFlow.WorldScene && wm != null && wm.Current != null && !UIModal.AnyOpen && !GameFlow.IsTransitioning && ScreenFader.Alpha < 0.3f && !StoryDirector.IsBusy;
        bool on = free && (roam != null || (GoalInfo.Ready && GameOptions.Data.guide));
        if (free && roam == null && GoalInfo.Ready && MapScreen.KeyDown) { MapScreen.Open(); return; }
        string txt = !on ? "" : roam != null ? UIData.Fmt(roam).Replace("\n", " ") : GoalInfo.Text();
        if (string.IsNullOrEmpty(txt)) on = false;
        if (m_pill.gameObject.activeSelf != on) { m_pill.gameObject.SetActive(on); m_shown = null; }
        if (!on) { if (m_arrow.gameObject.activeSelf) m_arrow.gameObject.SetActive(false); return; }

        string id = wm.Current.id;
        if (id.Length == 2 && (id[0] == 'T' || id[0] == 'F') && char.IsDigit(id[1])) m_mapKey = id;
        string key = GameFlow.State.step + "|" + m_mapKey + "|" + roam;
        if (key != m_key) { m_key = key; m_until = Time.unscaledTime + 4f; }
        bool open = roam != null || m_until > Time.unscaledTime;
        string t = open ? "▶ " + txt : "▶ 目的";
        if (t != m_shown || m_ver != UILayout.Version) Place(t);
        Arrow(wm, roam);
    }

    void Place(string t)
    {
        m_shown = t; m_ver = UILayout.Version; PlacePill(m_pill, m_text, t);
    }

    internal static RectTransform PillRt => s_inst != null && s_inst.m_pill.gameObject.activeInHierarchy ? s_inst.m_pill : null;
    internal static void PlacePill(RectTransform m_pill, TextMeshProUGUI m_text, string t)
    {
        bool port = UILayout.Portrait;
        // 折り返しは 語の 切れ目で。右の メニューの ボタンより 下に 置くので、横いっぱいまで 使える
        float size = port ? 20f : UILayout.Touch ? 24f : 18f, maxW = Mathf.Min(port ? UIKit.SW - 20 : 760f, UILayout.FullW - 20);
        m_text.fontSize = size; m_text.text = DialogueWindow.KeepAll(t);
        m_text.textWrappingMode = TextWrappingModes.Normal;
        var p = m_text.GetPreferredValues(m_text.text, maxW - 24, 1000);
        float w = Mathf.Min(maxW, p.x + 26), h = Mathf.Max(p.y + 12, Mathf.Max(34f, UILayout.Hit));
        UIStyle.Place(m_pill, new Vector2(0, 1), new Vector2(10, -70 - (port ? Mathf.Max(0, UILayout.Hit - 46) : 0)), new Vector2(w, h));
        UIStyle.Stretch(m_text.rectTransform, 12, 4, 10, 4);
    }

    // ---- 方角 ----
    void Arrow(WorldManager wm, string roam)
    {
        bool show = false; var c = wm.Current;
        if (roam == null && c.kind == "field" && c.id == "F" + c.region && wm.worldCamera != null)
        {
            var g = GoalInfo.Target();
            if (g != null)
            {
                bool here = g.Value.r == c.region;
                var cell = here ? GoalInfo.At(c.region, g.Value.key) : GoalInfo.At(c.region, g.Value.r > c.region ? "exit" : "entry");
                var cam = wm.worldCamera.GetComponent<Camera>(); if (cam == null) cam = Camera.main;
                if (cell != null && cam != null) { Point(cam, cell.Value, here, c.w); show = true; }
            }
        }
        if (m_arrow.gameObject.activeSelf != show) m_arrow.gameObject.SetActive(show);
    }

    void Point(Camera cam, Vector2 cell, bool here, int mapW)
    {
        // 座標はマスの左上が (x, y)。世界では マスの中心が (x, 0, -y)
        var world = new Vector3(cell.x - 0.5f, 0, -(cell.y - 0.5f));
        var sp = cam.WorldToScreenPoint(world); if (sp.z < 0) { sp.x = Screen.width - sp.x; sp.y = Screen.height - sp.y; sp.y = -Screen.height; }
        float k = UILayout.Scale, W = UILayout.FullW, H = UILayout.FullH, x = sp.x / k, y = sp.y / k, b = Mathf.Sin(Time.unscaledTime * 1000f / 260f) * 4f;
        bool port = UILayout.Portrait, pad = VirtualPad.Mode == VirtualPad.PadMode.On || (UILayout.Touch && VirtualPad.Mode == VirtualPad.PadMode.Auto);
        float ks = port ? 1.3f : 1f, bottom = port && pad ? Mathf.Clamp(VirtualPad.TopEdge + 20f, 100f, H * 0.6f) : 10f, top = H - 60f;
        if (sp.z > 0 && x > 24 && x < W - 24 && y > bottom && y < top)
        {
            if (here) m_arrow.Set(x, y + 66f + b, -90f, 15f * ks);
            else { bool right = cell.x > mapW / 2f; m_arrow.Set(x + (right ? -46f : 46f) + b, y, right ? 0f : 180f, 15f * ks); }
            return;
        }
        float cy = (bottom + H) * 0.5f, a = Mathf.Atan2(y - cy, x - W / 2), m = 40f * ks;
        float ex = Mathf.Clamp(x, m, W - m), topM = ex < 480f || ex > W - 230f ? 176f : 90f;   // 左上の札・右上のボタンに 隠れない 高さ
        float ey = Mathf.Clamp(y, bottom + m, H - topM);
        m_arrow.Set(ex + Mathf.Cos(a) * b, ey + Mathf.Sin(a) * b, a * Mathf.Rad2Deg, 20f * ks);
    }

    void OnDestroy() { if (s_inst == this) s_inst = null; }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { s_inst = null; }
}

/// <summary>方角の三角(黄に濃い縁)。右向きが 0 度。</summary>
[RequireComponent(typeof(CanvasRenderer))]
public class ArrowMark : MaskableGraphic
{
    float m_s = 15f;
    public Color32 Fill = new Color32(0xff, 0xd2, 0x4a, 0xff), Edge = new Color32(0x14, 0x0e, 0x2a, 0xff);
    public void Set(float x, float y, float deg, float s)
    {
        rectTransform.anchoredPosition = new Vector2(x, y); rectTransform.localRotation = Quaternion.Euler(0, 0, deg);
        if (!Mathf.Approximately(s, m_s)) { m_s = s; SetVerticesDirty(); }
    }
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear(); float s = m_s;
        Vector2[] q = { new Vector2(s, 0), new Vector2(-s * 0.7f, s * 0.8f), new Vector2(-s * 0.35f, 0), new Vector2(-s * 0.7f, -s * 0.8f) };
        Vector2[] o = { new Vector2(s + 7f, 0), new Vector2(-s * 0.7f - 6f, s * 0.8f + 7f), new Vector2(-s * 0.35f - 5f, 0), new Vector2(-s * 0.7f - 6f, -s * 0.8f - 7f) };
        Quad(vh, o, Edge); Quad(vh, q, Fill);
    }
    static void Quad(VertexHelper vh, Vector2[] p, Color32 c)
    {
        int n = vh.currentVertCount; foreach (var v in p) vh.AddVert(v, c, Vector2.zero);
        vh.AddTriangle(n, n + 1, n + 2); vh.AddTriangle(n, n + 2, n + 3);
    }
}
