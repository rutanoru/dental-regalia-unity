using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// タッチ用の仮想パッド。TK の #pad と同じ、左下に四角い十字、右下に A(決定)・B(戻る)。押した結果は WorldInput に合成される。
/// Mode=Auto のときは、モバイル端末か、一度でも画面に触れたら表示する。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public class VirtualPad : MonoBehaviour
{
    public enum PadMode { Auto, On, Off }
    public static PadMode Mode = PadMode.Auto;
    /// <summary>今のシーンで出してよいか(UIRoot がシーンごとに決める)。</summary>
    public static bool SceneAllowsPad = true;
    public static bool IsVisible => s_inst != null && s_inst.m_group.alpha > 0.5f;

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

        // 十字(四角いボタン4つ。間をすべらせても効く)
        var dp = UIStyle.MakeImage("DPad", root, UIStyle.WhiteSprite, new Color(0, 0, 0, 0));
        dp.raycastTarget = true; s_inst.m_dp = dp.rectTransform;
        string[] arrows = { "▲", "▼", "◀", "▶" };
        var keys = new Image[4];
        for (int i = 0; i < 4; i++)
        {
            keys[i] = UIStyle.MakeImage("Key" + i, dp.transform, UIStyle.PanelSprite, KeyColor); keys[i].type = Image.Type.Sliced;
            var t = UIStyle.MakeText("Arrow", keys[i].transform, arrows[i], 26, TextAlignmentOptions.Center, new Color(1, 1, 1, 0.95f)); UIStyle.Stretch(t.rectTransform);
        }
        s_inst.m_dpad = dp.gameObject.AddComponent<DPad>(); s_inst.m_dpad.keys = keys; s_inst.m_keys = keys;

        // A(決定)・B(戻る)
        s_inst.m_a = MakeButton(root, "A", "決定", true);
        s_inst.m_b = MakeButton(root, "B", "戻る", false);
    }

    internal static readonly Color KeyColor = new Color(0.24f, 0.32f, 0.72f, 0.72f), KeyHi = new Color(0.55f, 0.68f, 1f, 0.95f);
    RectTransform m_dp, m_a, m_b; Image[] m_keys; int m_ver = -1;

    // 大きさと置き場所(TK の #pad。縦・横とも実寸 44px 以上)
    void Arrange()
    {
        m_ver = UILayout.Version; bool port = UILayout.Portrait;
        float k = Mathf.Max(port ? 66f : 70f, UILayout.Hit), r = port ? 92f : 98f;
        float cx = Mathf.Max(port ? 129 : 145, k * 1.5f + 8), cy = Mathf.Max(port ? 128 : 124, k * 1.5f + 8);
        UIStyle.Place(m_dp, new Vector2(0, 0), new Vector2(cx - k * 1.5f, cy - k * 1.5f), new Vector2(k * 3, k * 3));
        Vector2[] p = { new Vector2(0, k), new Vector2(0, -k), new Vector2(-k, 0), new Vector2(k, 0) };
        for (int i = 0; i < 4; i++) UIStyle.Place(m_keys[i].rectTransform, new Vector2(0.5f, 0.5f), p[i], new Vector2(k, k));
        UIStyle.Place(m_a, new Vector2(1, 0), port ? new Vector2(-30, 107) : new Vector2(-39, 68), new Vector2(r, r));
        UIStyle.Place(m_b, new Vector2(1, 0), port ? new Vector2(-141, 59) : new Vector2(-159, 17), new Vector2(r, r));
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
        if (m_ver != UILayout.Version) Arrange();
        // 横長で左右に余りがあれば、会話や窓の間も脇に出したまま(TK の重ね表示)。無ければ、窓が出ている間は隠す
        bool want = SceneAllowsPad && (UILayout.SideRoom || !UIModal.AnyOpen) &&
                    (Mode == PadMode.On || (Mode == PadMode.Auto && UILayout.Touch));
        float a = want ? 1f : 0f;
        if (m_group.alpha != a)
        {
            m_group.alpha = a; m_group.blocksRaycasts = want;
            if (!want) { m_dpad.Release(); WorldInput.SetPadConfirmHeld(false); }
        }
    }

    void OnDestroy() { if (s_inst == this) s_inst = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { s_inst = null; SceneAllowsPad = true; Mode = PadMode.Auto; }

    // ------------------------------------------------------------
    class DPad : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public Image[] keys;
        int m_pointer = int.MinValue;
        Vector2Int m_dir;

        public void OnPointerDown(PointerEventData e) { if (m_pointer != int.MinValue) return; m_pointer = e.pointerId; UpdateDir(e); }
        public void OnDrag(PointerEventData e) { if (e.pointerId == m_pointer) UpdateDir(e); }
        public void OnPointerUp(PointerEventData e) { if (e.pointerId == m_pointer) Release(); }

        public void Release() { m_pointer = int.MinValue; SetDir(Vector2Int.zero); }

        void UpdateDir(PointerEventData e)
        {
            var rt = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, e.position, e.pressEventCamera, out var p)) return;
            p -= rt.rect.center;   // 基準点は 左下。十字の 真ん中から 測る
            float r = rt.rect.width * 0.5f;
            Vector2Int d = Vector2Int.zero;
            if (p.magnitude > r * 0.16f)
                d = Mathf.Abs(p.x) > Mathf.Abs(p.y) ? new Vector2Int(p.x > 0 ? 1 : -1, 0) : new Vector2Int(0, p.y > 0 ? 1 : -1);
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
