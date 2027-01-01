using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

/// <summary>
/// 効果音。名前・音ごとの大きさ・重なりの止め方は TK の se()(js/core.js)と同じ。
/// 素材 Resources/TK/rtp/se.bytes(TK の se/*.mp3 そのもの。Tools/audio/pack_se.js が作る)があればそれを鳴らす。
/// 無ければ合成音 Resources/Audio/se.bytes(Tools/audio/make_se.py)で鳴らす。
/// WebGL の mp3 は DrAudio.jslib で曲と同じ卓(頭打ちの抑えつき)に通す。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class Sfx
{
    public sealed class Item { public string file; public float gain = 1f; public int at, len; public AudioClip clip; public bool asked; public float last = -9f; }
    static Dictionary<string, Item> s_items;
    static byte[] s_bank;
    static bool s_real;

    /// <summary>使える名前。</summary>
    public static IReadOnlyDictionary<string, Item> Items { get { Load(); return s_items; } }
    /// <summary>TK の音そのものを使っているか(false なら合成音)。</summary>
    public static bool Real { get { Load(); return s_real; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { s_items = null; s_bank = null; s_real = false; }

    static void Load()
    {
        if (s_items != null) return;
        s_items = new Dictionary<string, Item>();
        var ta = Resources.Load<TextAsset>("TK/rtp/se"); s_real = ta != null;
        if (ta == null) ta = Resources.Load<TextAsset>("Audio/se");
        if (ta == null) { Debug.LogWarning("[Sfx] Audio/se がありません"); return; }
        s_bank = ta.bytes; Resources.UnloadAsset(ta);
        if (s_real) LoadReal(); else LoadSynth();
    }

    static void LoadReal()
    {
        using (var r = new BinaryReader(new MemoryStream(s_bank)))
        {
            string Str() => Encoding.ASCII.GetString(r.ReadBytes(r.ReadByte()));
            r.ReadBytes(4);
            int n = r.ReadInt32(); var names = new string[n]; var idx = new int[n];
            for (int i = 0; i < n; i++) { names[i] = Str(); idx[i] = r.ReadByte(); }
            var fs = new Item[r.ReadInt32()];
            for (int i = 0; i < fs.Length; i++) fs[i] = new Item { file = Str(), gain = r.ReadSingle(), len = r.ReadInt32() };
            int at = (int)r.BaseStream.Position; foreach (var f in fs) { f.at = at; at += f.len; }
            for (int i = 0; i < n; i++) s_items[names[i]] = fs[idx[i]];
        }
#if UNITY_WEBGL && !UNITY_EDITOR
        foreach (var f in new HashSet<Item>(s_items.Values)) { var b = new byte[f.len]; Array.Copy(s_bank, f.at, b, 0, f.len); DrAudio_SeAdd(f.file, b, f.len); }
        s_bank = null;
#endif
    }

    const int Rate = 32000;
    static void LoadSynth()
    {
        using (var r = new BinaryReader(new MemoryStream(s_bank)))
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
                s_items[names[i]] = new Item { file = names[i], len = len[i], clip = c };
            }
        }
        s_bank = null;
        // 合成音に 無い 名前は 近い 音で
        foreach (var p in "damage:hurt damage1:hurt fire3:fire ice4:ice thunder9:thunder heal3:heal flash:magic star:holy book:page".Split(' ')) { var k = p.Split(':'); if (!s_items.ContainsKey(k[0]) && s_items.TryGetValue(k[1], out var it)) s_items[k[0]] = it; }
    }

    /// <summary>始めに読んでおく(AudioDirector が呼ぶ。TK の sePreload)。</summary>
    public static void Warm() => Load();

    public static void Play(string name, float volume = 1f, float pitch = 1f)
    {
        if (string.IsNullOrEmpty(name) || GameOptions.Data.se <= 0) return;
        Load();
        if (!s_items.TryGetValue(name, out var it)) return;
        // 同じ音の重なりすぎを防ぐ(TK se())
        float now = Time.realtimeSinceStartup;
        if (now - it.last < 0.045f) return;
        it.last = now;
        float gain = it.gain * GameOptions.Data.se / 100f * (s_real ? 0.9f : 1f) * volume;
#if UNITY_WEBGL && !UNITY_EDITOR
        if (s_real) { DrAudio_SePlay(it.file, gain, pitch); return; }
#endif
        if (it.clip != null) { Voice(it, gain, pitch); return; }
#if UNITY_EDITOR
        EditorLoad(it, gain, pitch);
#endif
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void DrAudio_SeAdd(string file, byte[] data, int len);
    [DllImport("__Internal")] static extern void DrAudio_SePlay(string file, float gain, float rate);
#endif

#if UNITY_EDITOR
    // Editor では mp3 をいったん書き出して読む
    static void EditorLoad(Item it, float gain, float pitch)
    {
        if (!Application.isPlaying || it.asked) return; it.asked = true;
        string p = Path.Combine(Application.temporaryCachePath, "se_" + it.file + ".mp3"); var b = new byte[it.len]; Array.Copy(s_bank, it.at, b, 0, it.len); File.WriteAllBytes(p, b);
        var q = UnityEngine.Networking.UnityWebRequestMultimedia.GetAudioClip("file://" + p, AudioType.MPEG);
        q.SendWebRequest().completed += _ =>
        {
            if (q.result == UnityEngine.Networking.UnityWebRequest.Result.Success) { it.clip = UnityEngine.Networking.DownloadHandlerAudioClip.GetContent(q); if (Application.isPlaying) Voice(it, gain, pitch); }
            else { Debug.LogWarning("[Sfx] " + it.file + ": " + q.error); it.asked = false; }
            q.Dispose();
        };
    }
#endif

    const int Voices = 10;
    static AudioSource[] s_src;
    static int s_next;
    static void Voice(Item it, float gain, float pitch)
    {
        if (s_src == null || s_src[0] == null)
        {
            var go = new GameObject("Sfx"); UnityEngine.Object.DontDestroyOnLoad(go); s_src = new AudioSource[Voices];
            for (int i = 0; i < Voices; i++) { s_src[i] = go.AddComponent<AudioSource>(); s_src[i].playOnAwake = false; s_src[i].spatialBlend = 0; s_src[i].ignoreListenerPause = true; }
        }
        var s = s_src[s_next]; s_next = (s_next + 1) % Voices;
        s.Stop(); s.clip = it.clip; s.pitch = pitch; s.volume = gain; s.Play();
    }
}
