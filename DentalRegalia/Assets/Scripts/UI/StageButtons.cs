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
    GameObject m_back, m_menu;

    public static void Build(RectTransform layer)
    {
        if (s_inst != null) return;
        var root = UIStyle.NewRect("StageButtons", layer); UIStyle.Stretch(root);
        s_inst = root.gameObject.AddComponent<StageButtons>();

        // ×(TK #btnBack: 右上 4px、46px の丸)
        var back = UIStyle.MakeImage("Back", root, UIStyle.CircleSprite, new Color(10 / 255f, 20 / 255f, 60 / 255f, 0.78f));
        back.raycastTarget = true;
        UIStyle.Place(back.rectTransform, new Vector2(1, 1), new Vector2(-12, -10), new Vector2(50, 50));
        var ring = UIStyle.MakeImage("Ring", back.transform, UIStyle.RingSprite, new Color32(0xe6, 0xea, 0xf6, 0xff)); UIStyle.Stretch(ring.rectTransform);
        var x = UIStyle.MakeText("X", back.transform, "×", 30, TextAlignmentOptions.Center); UIStyle.Stretch(x.rectTransform, 0, 2, 0, 0);
        back.gameObject.AddComponent<Press>();
        s_inst.m_back = back.gameObject;

        // メニュー(TK #btnMenu .sbtn: 右上 10px の角丸ボタン)
        var menu = UIStyle.MakeImage("Menu", root, UIStyle.SelectSprite, new Color(10 / 255f, 20 / 255f, 60 / 255f, 0.78f));
        menu.type = Image.Type.Sliced; menu.raycastTarget = true;
        UIStyle.Place(menu.rectTransform, new Vector2(1, 1), new Vector2(-20, -14), new Vector2(124, 46));
        var mt = UIStyle.MakeText("Label", menu.transform, "メニュー", 22, TextAlignmentOptions.Center); mt.fontStyle = FontStyles.Bold;
        UIStyle.Stretch(mt.rectTransform);
        menu.gameObject.AddComponent<Press>();
        s_inst.m_menu = menu.gameObject;
        s_inst.m_back.SetActive(false); s_inst.m_menu.SetActive(false);
    }

    void Update()
    {
        string sc = UIRoot.Instance.CurrentScene;
        bool inGame = sc == GameFlow.WorldScene;
        bool back = UIModal.MenuOpen && !ChoiceService.IsOpen && !DialogueService.IsOpen;
        bool menu = inGame && !StoryDirector.IsBusy && !UIModal.AnyOpen && !GameFlow.IsTransitioning && ScreenFader.Alpha < 0.05f;
        if (m_back.activeSelf != back) m_back.SetActive(back);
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
