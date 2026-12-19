using UnityEngine;

/// <summary>
/// シーンをまたいで残る UI の土台。会話窓(DialogueLayer)と仮想パッド(PadLayer)を持つ。
/// 戦闘UI・タイトルはそれぞれのシーンに自分のキャンバスを作る(このキャンバスより奥: sortingOrder &lt; 100)。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public class UIRoot : MonoBehaviour
{
    public const int SortingOrder = 100;

    static UIRoot s_inst;

    public static UIRoot Instance { get { Ensure(); return s_inst; } }
    public Canvas Canvas { get; private set; }
    public RectTransform DialogueLayer { get; private set; }
    public RectTransform PadLayer { get; private set; }
    public string CurrentScene { get; private set; } = "";

    public static void Ensure()
    {
        if (s_inst != null) return;
        var canvas = UIStyle.CreateCanvas("[DR UIRoot]", SortingOrder, CoreRunner.Instance.transform);
        s_inst = canvas.gameObject.AddComponent<UIRoot>();
        s_inst.Canvas = canvas;
        s_inst.DialogueLayer = UIStyle.NewRect("DialogueLayer", canvas.transform); UIStyle.Stretch(s_inst.DialogueLayer);
        s_inst.PadLayer = UIStyle.NewRect("PadLayer", canvas.transform); UIStyle.Stretch(s_inst.PadLayer);
        VirtualPad.Build(s_inst.PadLayer);
    }

    /// <summary>CoreBootstrap がシーン読み込みのたびに呼ぶ。</summary>
    public static void OnSceneChanged(string sceneName)
    {
        Ensure();
        s_inst.CurrentScene = sceneName;
        // タイトルと戦闘は画面を直接タップして選ぶので、十字キーは World(と未知のシーン)だけで出す
        VirtualPad.SceneAllowsPad = sceneName != GameFlow.TitleScene && sceneName != GameFlow.BattleScene;
        DialogueService.CloseImmediate();
    }

    void OnDestroy() { if (s_inst == this) s_inst = null; }
}
