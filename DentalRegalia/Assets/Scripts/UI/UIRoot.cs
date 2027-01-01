using UnityEngine;

/// <summary>
/// シーンをまたいで残る UI の土台。奥から順に
///   StoryLayer(章の幕・語り)→ MenuLayer(メニュー・店・宿)→ DialogueLayer(会話窓)→ OverlayLayer(選択肢・数入力・通知)→ PadLayer(仮想パッド・×ボタン)。
/// 戦闘UI・タイトルはそれぞれのシーンに自分のキャンバスを作る(このキャンバスより奥: sortingOrder &lt; 100)。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public class UIRoot : MonoBehaviour
{
    public const int SortingOrder = 100;

    static UIRoot s_inst;

    public static UIRoot Instance { get { Ensure(); return s_inst; } }
    public Canvas Canvas { get; private set; }
    /// <summary>歩いている間の表示(目的の札・方角)。ほかの窓の奥。</summary>
    public RectTransform HudLayer { get; private set; }
    public RectTransform StoryLayer { get; private set; }
    public RectTransform MenuLayer { get; private set; }
    public RectTransform DialogueLayer { get; private set; }
    public RectTransform OverlayLayer { get; private set; }
    public RectTransform PadLayer { get; private set; }
    public string CurrentScene { get; private set; } = "";

    public static void Ensure()
    {
        if (s_inst != null) return;
        var canvas = UIStyle.CreateCanvas("[DR UIRoot]", SortingOrder, CoreRunner.Instance.transform);
        s_inst = canvas.gameObject.AddComponent<UIRoot>();
        s_inst.Canvas = canvas;
        UILayout.Attach(canvas);
        s_inst.HudLayer = Layer("HudLayer", canvas.transform);
        s_inst.StoryLayer = Layer("StoryLayer", canvas.transform);
        s_inst.MenuLayer = Layer("MenuLayer", canvas.transform);
        s_inst.DialogueLayer = Layer("DialogueLayer", canvas.transform);
        s_inst.OverlayLayer = Layer("OverlayLayer", canvas.transform);
        s_inst.PadLayer = Layer("PadLayer", canvas.transform);
        VirtualPad.Build(s_inst.PadLayer);
        StageButtons.Build(s_inst.PadLayer);
        GoalHud.Build(s_inst.HudLayer);
    }

    static RectTransform Layer(string name, Transform parent)
    {
        var rt = UIStyle.NewRect(name, parent); UIStyle.Stretch(rt); return rt;
    }

    /// <summary>CoreBootstrap がシーン読み込みのたびに呼ぶ。</summary>
    public static void OnSceneChanged(string sceneName)
    {
        Ensure();
        s_inst.CurrentScene = sceneName;
        // タイトルと戦闘は画面を直接タップして選ぶので、十字キーは World(と未知のシーン)だけで出す
        VirtualPad.SceneAllowsPad = sceneName != GameFlow.TitleScene && sceneName != GameFlow.BattleScene;
        if (sceneName == GameFlow.WorldScene && DentalRegalia.Battle.QuizBank.Mode != "off" && DentalRegalia.Battle.PartyStore.Difficulty != "patient") CoreRunner.Run(DentalRegalia.Battle.QuizBank.Warm());
        DialogueService.CloseImmediate();
        ChoiceService.CloseImmediate();
        StoryScreen.CloseImmediate();
        UIModal.CloseAll();
    }

    void OnDestroy() { if (s_inst == this) s_inst = null; }
}
