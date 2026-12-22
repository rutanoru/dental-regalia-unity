using System.Collections;
using UnityEngine;

/// <summary>シーンをまたいで残る裏方。コルーチンの実行場所として使う。</summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public class CoreRunner : MonoBehaviour
{
    static CoreRunner s_inst;

    public static CoreRunner Instance
    {
        get
        {
            if (s_inst == null)
            {
                var go = new GameObject("[DR Core]");
                DontDestroyOnLoad(go);
                s_inst = go.AddComponent<CoreRunner>();
            }
            return s_inst;
        }
    }

    public static Coroutine Run(IEnumerator routine) => Instance.StartCoroutine(routine);

    void Update() { GameFlow.TickPlayTime(Time.unscaledDeltaTime); }

    void OnDestroy() { if (s_inst == this) s_inst = null; }
}
