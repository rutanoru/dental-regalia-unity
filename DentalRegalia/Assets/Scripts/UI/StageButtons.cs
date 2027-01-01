using DentalRegalia.Story;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 画面右上のボタン(TK index.html の #btnBack ×・#btnMenu)。
///  - ×: メニュー・店などの窓が開いている間に出し、押すと「取消」。
///  - メニュー: World で窓が何も開いていない間に出し、押すと「取消」(World は取消でメニューを開く。TK の MAPH と同じ)。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public class StageButtons : MonoBehaviour
{
    static StageButtons s_inst;
    GameObject m_back, m_menu, m_bar; int m_ver = -1;

    public static void Build(RectTransform layer)
    {
        if (s_inst != null) return;
        var root = UIStyle.NewRect("StageButtons", layer); UIStyle.Stretch(root);
        s_inst = root.gameObject.AddComponent<StageButtons>();

        // ×(TK #btnBack: 右上 4px、46px の丸)
        var back = UIStyle.MakeImage("Back", root, UIStyle.CircleSprite, new Color(10 / 255f, 20 / 255f, 60 / 255f, 0.95f));
        back.raycastTarget = true;
        UIStyle.Place(back.rectTransform, new Vector2(1, 1), new Vector2(-12, -10), new Vector2(50, 50));
        var ring = UIStyle.MakeImage("Ring", back.transform, UIStyle.RingSprite, new Color32(0xe6, 0xea, 0xf6, 0xff)); UIStyle.Stretch(ring.rectTransform);
        var x = UIStyle.MakeText("X", back.transform, "×", 30, TextAlignmentOptions.Center); UIStyle.Stretch(x.rectTransform, 0, 2, 0, 0);
        back.gameObject.AddComponent<Press>();
        s_inst.m_back = back.gameObject;

        // メニュー(TK #btnMenu .sbtn: 右上 10px の角丸ボタン)
        var menu = UIStyle.MakeImage("Menu", root, UIStyle.PanelSprite, new Color(0.24f, 0.32f, 0.72f, 0.92f));
        menu.type = Image.Type.Sliced; menu.raycastTarget = true;
        UIStyle.Place(menu.rectTransform, new Vector2(1, 1), new Vector2(-20, -14), new Vector2(124, 46));
        var mt = UIStyle.MakeText("Label", menu.transform, "メニュー", 22, TextAlignmentOptions.Center); mt.fontStyle = FontStyles.Bold;
        UIStyle.Stretch(mt.rectTransform);
        menu.gameObject.AddComponent<Press>();
        s_inst.m_menu = menu.gameObject;
        // 縦持ち: いちばん下に幅いっぱいの「もどる」
        var bar = UIStyle.MakeImage("BackBar", root, UIStyle.PanelSprite, new Color(0.3f, 0.4f, 0.85f, 1f));
        bar.type = Image.Type.Sliced; bar.raycastTarget = true;
        var bt = UIStyle.MakeText("Label", bar.transform, "もどる", 24, TextAlignmentOptions.Center); bt.fontStyle = FontStyles.Bold; UIStyle.Stretch(bt.rectTransform);
        bar.gameObject.AddComponent<Press>(); s_inst.m_bar = bar.gameObject;
        s_inst.m_back.SetActive(false); s_inst.m_menu.SetActive(false); s_inst.m_bar.SetActive(false);
    }

    internal static void PlaceBack(RectTransform rt) { float b = Mathf.Max(50, UILayout.Hit); UIStyle.Place(rt, new Vector2(1, 1), new Vector2(-8, -8), new Vector2(b, b)); }
    internal static void PlaceMenu(RectTransform rt) => UIStyle.Place(rt, new Vector2(1, 1), UILayout.Portrait ? new Vector2(-8, -8) : new Vector2(-20, -14), new Vector2(124, Mathf.Max(46, UILayout.Hit)));
    /// <summary>右上の 釦(メニュー・×)の 下の 端。今は 隠れて いても、窓が 閉じれば 出るので いつも 数える。</summary>
    internal static float Bottom => Mathf.Max(8f + Mathf.Max(50, UILayout.Hit), (UILayout.Portrait ? 8f : 14f) + Mathf.Max(46, UILayout.Hit));
    internal static RectTransform MenuRt => s_inst != null && s_inst.m_menu.activeInHierarchy ? (RectTransform)s_inst.m_menu.transform : null;
    internal static RectTransform BackRt => s_inst != null && s_inst.m_back.activeInHierarchy ? (RectTransform)s_inst.m_back.transform : null;

    void Arrange()
    {
        m_ver = UILayout.Version; PlaceBack((RectTransform)m_back.transform); PlaceMenu((RectTransform)m_menu.transform);
        UIStyle.Place((RectTransform)m_bar.transform, new Vector2(0.5f, 0), new Vector2(0, 7), new Vector2(UIKit.SW - 16, Mathf.Max(54, UILayout.BackBar - 14)));
    }

    void Update()
    {
        string sc = UIRoot.Instance.CurrentScene;
        bool inGame = sc == GameFlow.WorldScene;
        if (m_ver != UILayout.Version) Arrange();
        // 窓の中か、取消で抜けられる問いの間
        bool any = !UIModal.QuizOpen && (LogScreen.IsOpen || ChoiceService.CanCancel || (UIModal.MenuOpen && !ChoiceService.IsOpen && !DialogueService.IsOpen)), port = UILayout.Portrait;
        bool back = any && !port;
        bool menu = inGame && !StoryDirector.MenuBlocked && !StoryDirector.IsBusy && !UIModal.AnyOpen && !GameFlow.IsTransitioning && ScreenFader.Alpha < 0.05f;
        if (m_back.activeSelf != back) m_back.SetActive(back);
        if (m_bar.activeSelf != (any && port && !VirtualPad.Preview)) m_bar.SetActive(any && port && !VirtualPad.Preview);
        if (m_menu.activeSelf != menu) m_menu.SetActive(menu);
    }

    void OnDestroy() { if (s_inst == this) s_inst = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { s_inst = null; }

    class Press : MonoBehaviour, IPointerDownHandler
    {
        public void OnPointerDown(PointerEventData e) { WorldInput.PressPadCancel(); }
    }
}
