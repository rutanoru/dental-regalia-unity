using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// タッチ用の仮想パッド。画面左下に十字、右下に「決定」「取消」。押した結果は WorldInput に合成される。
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
    static bool s_touchSeen;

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

        // 十字(左下)
        var dp = UIStyle.MakeImage("DPad", root, UIStyle.CircleSprite, new Color(0.08f, 0.1f, 0.3f, 0.38f));
        dp.raycastTarget = true;
        UIStyle.Place(dp.rectTransform, new Vector2(0, 0), new Vector2(22, 22), new Vector2(210, 210));
        var ring = UIStyle.MakeImage("Ring", dp.transform, UIStyle.RingSprite, new Color(0.9f, 0.92f, 1f, 0.55f));
        UIStyle.Stretch(ring.rectTransform);
        string[] arrows = { "▲", "▼", "◀", "▶" };
        Vector2[] apos = { new Vector2(0, 68), new Vector2(0, -68), new Vector2(-68, 0), new Vector2(68, 0) };
        var arrowTexts = new TextMeshProUGUI[4];
        for (int i = 0; i < 4; i++)
        {
            var t = UIStyle.MakeText("Arrow" + i, dp.transform, arrows[i], 34, TextAlignmentOptions.Center, new Color(1, 1, 1, 0.8f));
            UIStyle.Place(t.rectTransform, new Vector2(0.5f, 0.5f), apos[i], new Vector2(60, 60));
            arrowTexts[i] = t;
        }
        s_inst.m_dpad = dp.gameObject.AddComponent<DPad>();
        s_inst.m_dpad.arrows = arrowTexts;

        // 決定・取消(右下)
        MakeButton(root, "決定", new Vector2(-28, 40), 104, true);
        MakeButton(root, "取消", new Vector2(-150, 22), 84, false);
    }

    static void MakeButton(RectTransform root, string label, Vector2 pos, float size, bool confirm)
    {
        var img = UIStyle.MakeImage(confirm ? "Confirm" : "Cancel", root, UIStyle.CircleSprite,
            confirm ? new Color(0.12f, 0.2f, 0.5f, 0.55f) : new Color(0.08f, 0.1f, 0.3f, 0.45f));
        img.raycastTarget = true;
        UIStyle.Place(img.rectTransform, new Vector2(1, 0), pos, new Vector2(size, size));
        var ring = UIStyle.MakeImage("Ring", img.transform, UIStyle.RingSprite, new Color(0.9f, 0.92f, 1f, 0.6f));
        UIStyle.Stretch(ring.rectTransform);
        var t = UIStyle.MakeText("Label", img.transform, label, confirm ? 26 : 22, TextAlignmentOptions.Center);
        UIStyle.Stretch(t.rectTransform);
        var b = img.gameObject.AddComponent<PadButton>();
        b.confirm = confirm; b.image = img;
    }

    void Update()
    {
        if (!s_touchSeen)
        {
            var ts = Touchscreen.current;
            if (Application.isMobilePlatform || (ts != null && ts.primaryTouch.press.isPressed)) s_touchSeen = true;
        }
        bool want = SceneAllowsPad && !DialogueService.IsOpen &&
                    (Mode == PadMode.On || (Mode == PadMode.Auto && s_touchSeen));
        float a = want ? 1f : 0f;
        if (m_group.alpha != a)
        {
            m_group.alpha = a; m_group.blocksRaycasts = want;
            if (!want) { m_dpad.Release(); WorldInput.SetPadConfirmHeld(false); }
        }
    }

    void OnDestroy() { if (s_inst == this) s_inst = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { s_inst = null; s_touchSeen = false; SceneAllowsPad = true; Mode = PadMode.Auto; }

    // ------------------------------------------------------------
    class DPad : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public TextMeshProUGUI[] arrows;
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
            if (arrows == null) return;
            arrows[0].color = Hi(d.y > 0); arrows[1].color = Hi(d.y < 0); arrows[2].color = Hi(d.x < 0); arrows[3].color = Hi(d.x > 0);
        }

        static Color Hi(bool on) => on ? new Color(1f, 0.92f, 0.55f, 1f) : new Color(1, 1, 1, 0.8f);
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
