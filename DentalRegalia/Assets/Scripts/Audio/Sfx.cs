using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>効果音。Resources/Audio/se.bytes(Tools/audio/make_se.py が作る)から読む。名前は TK の se() と同じ。</summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class Sfx
{
    const int Rate = 32000, Voices = 10;
    static Dictionary<string, AudioClip> s_clips;
    static AudioSource[] s_src;
    static int s_next;
    static readonly Dictionary<string, float> s_last = new Dictionary<string, float>();

    public static IEnumerable<string> Names { get { Load(); return s_clips.Keys; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { s_clips = null; s_src = null; s_next = 0; s_last.Clear(); }

    static void Load()
    {
        if (s_clips != null) return;
        s_clips = new Dictionary<string, AudioClip>();
        var ta = Resources.Load<TextAsset>("Audio/se");
        if (ta == null) { Debug.LogWarning("[Sfx] Audio/se がありません"); return; }
        using (var r = new BinaryReader(new MemoryStream(ta.bytes)))
        {
            r.ReadBytes(4);
            int n = r.ReadInt32();
            var names = new string[n]; var len = new int[n];
            for (int i = 0; i < n; i++) { names[i] = Encoding.ASCII.GetString(r.ReadBytes(r.ReadByte())); len[i] = r.ReadInt32(); }
            for (int i = 0; i < n; i++)
            {
                byte[] b = r.ReadBytes(len[i] * 2);
                var f = new float[len[i]];
                for (int k = 0; k < f.Length; k++) f[k] = (short)(b[k * 2] | (b[k * 2 + 1] << 8)) / 32768f;
                var c = AudioClip.Create("se_" + names[i], f.Length, 1, Rate, false);
                c.SetData(f, 0);
                s_clips[names[i]] = c;
            }
        }
        Resources.UnloadAsset(ta);
    }

    public static void Play(string name, float volume = 1f, float pitch = 1f)
    {
        if (string.IsNullOrEmpty(name) || GameOptions.Data.se <= 0) return;
        Load();
        if (!s_clips.TryGetValue(name, out var c)) return;
        // 同じ音が同時に重なって割れるのを防ぐ
        float now = Time.unscaledTime;
        if (s_last.TryGetValue(name, out float t) && now - t < 0.03f) return;
        s_last[name] = now;
        if (s_src == null || s_src[0] == null)
        {
            var go = new GameObject("Sfx");
            Object.DontDestroyOnLoad(go);
            s_src = new AudioSource[Voices];
            for (int i = 0; i < Voices; i++) { s_src[i] = go.AddComponent<AudioSource>(); s_src[i].playOnAwake = false; s_src[i].spatialBlend = 0; s_src[i].ignoreListenerPause = true; }
        }
        var s = s_src[s_next]; s_next = (s_next + 1) % Voices;
        s.Stop(); s.clip = c; s.pitch = pitch; s.volume = GameOptions.Data.se / 100f * volume; s.Play();
    }
}
