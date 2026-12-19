using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

/// <summary>
/// 起動時に一度だけ動く。どのシーンから再生しても、裏方(CoreRunner)・EventSystem・UI の土台(UIRoot)・仮想パッドが揃う。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class CoreBootstrap
{
    static EventSystem s_eventSystem;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot()
    {
        Application.targetFrameRate = 60;
        var runner = CoreRunner.Instance;

        var esGo = new GameObject("EventSystem (DR)");
        esGo.transform.SetParent(runner.transform, false);
        s_eventSystem = esGo.AddComponent<EventSystem>();
        esGo.AddComponent<InputSystemUIInputModule>();

        UIRoot.Ensure();

        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    // シーン側にも EventSystem があったら、二重にならないようこちらを止める
    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (s_eventSystem == null) return;
        bool other = false;
        foreach (var es in Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Exclude))
            if (es != s_eventSystem) { other = true; break; }
        s_eventSystem.gameObject.SetActive(!other);
        UIRoot.OnSceneChanged(scene.name);
    }
}
