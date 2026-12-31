using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// 曲・環境音・短い曲の出口。名前は TK の名前。
/// WebGL では DrAudio.jslib(TK の音の卓と同じ物)で鳴らす。Editor などでは AudioSource で代わりに鳴らす。
/// 代わりの鳴らし方に無い物:高い音を切る(cut)・子守唄・「~」で始まるその場で作る環境音・頭打ちの抑え。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class MusicOut
{
    /// <summary>最後に頼んだ物(試験・確認用)。</summary>
    public static string LastBgm = "", LastBgs = "", LastMe = "", LastLullaby = "";
    public static float LastRate = 1f, LastCut = 20000f, LastIn, LastOut;
    public static bool LastHead;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { LastBgm = LastBgs = LastMe = LastLullaby = ""; LastRate = 1f; LastCut = 20000f; }

    static string Base => Application.streamingAssetsPath + "/audio/";
    const string Preload = "me/Victory1,me/Inn,me/Fanfare1,me/Gameover1,bgm/battle";

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void DrAudio_Init(string url, string pre);
    [DllImport("__Internal")] static extern void DrAudio_Vol(float bgm, float bgs);
    [DllImport("__Internal")] static extern void DrAudio_Bgm(string n, float fin, float fout, int head);
    [DllImport("__Internal")] static extern void DrAudio_Tone(float rate, float cut, float duck, float sec);
    [DllImport("__Internal")] static extern void DrAudio_Bgs(string n);
    [DllImport("__Internal")] static extern void DrAudio_Me(string n);
    [DllImport("__Internal")] static extern void DrAudio_Ly(string mode, int reps, int back, float wait, float from);
    [DllImport("__Internal")] static extern void DrAudio_LyStop(float sec);
    [DllImport("__Internal")] static extern void DrAudio_LyVerse2();
    [DllImport("__Internal")] static extern void DrAudio_Warm(string list);
    [DllImport("__Internal")] static extern string DrAudio_State();

    public static void Init(GameObject host) => DrAudio_Init(Base, Preload);
    public static void Tick(float bgm, float bgs) => DrAudio_Vol(bgm, bgs);
    static void BgmImpl(string n, float fin, float fout, bool head) => DrAudio_Bgm(n, fin, fout, head ? 1 : 0);
    static void ToneImpl(float rate, float cut, float duck, float sec) => DrAudio_Tone(rate, cut, duck, sec);
    static void BgsImpl(string n) => DrAudio_Bgs(n);
    static void MeImpl(string n) => DrAudio_Me(n);
    static void LyImpl(string mode, int reps, bool back, float wait, float from) => DrAudio_Ly(mode, reps, back ? 1 : 0, wait, from);
    public static void LullabyStop(float sec) => DrAudio_LyStop(sec);
    public static void LullabyVerse2() => DrAudio_LyVerse2();
    public static void Warm(string list) { if (!string.IsNullOrEmpty(list)) DrAudio_Warm(list); }
    /// <summary>「曲|環境音|短い曲|子守唄|鳴らせるか|速さ|高音」</summary>
    public static string State() => DrAudio_State();
#else
    static EditorMusic s_ed;
    public static void Init(GameObject host) { s_ed = host.AddComponent<EditorMusic>(); }
    public static void Tick(float bgm, float bgs) { if (s_ed == null) s_ed = Object.FindAnyObjectByType<EditorMusic>(); if (s_ed != null) { s_ed.volBgm = bgm; s_ed.volBgs = bgs; } }
    static void BgmImpl(string n, float fin, float fout, bool head) { if (s_ed != null) s_ed.Bgm(n); }
    static void ToneImpl(float rate, float cut, float duck, float sec) { if (s_ed != null) { s_ed.rate = rate; s_ed.duck = duck; } }
    static void BgsImpl(string n) { if (s_ed != null) s_ed.Bgs(n); }
    static void MeImpl(string n) { if (s_ed != null) s_ed.Me(n); }
    static void LyImpl(string mode, int reps, bool back, float wait, float from) { }
    public static void LullabyStop(float sec) { }
    public static void LullabyVerse2() { }
    public static void Warm(string list) { }
    public static string State() => LastBgm + "|" + LastBgs + "|" + (s_ed != null && s_ed.MePlaying ? LastMe : "") + "||1|" + LastRate + "|" + LastCut;
#endif

    /// <summary>fin/fout=入り・抜けの秒数(負なら決まりの長さ)。head=続きからでなく頭から。</summary>
    public static void Bgm(string file, float fin = -1f, float fout = -1f, bool head = false)
    { LastBgm = file ?? ""; LastIn = fin; LastOut = fout; LastHead = head; LastRate = 1f; LastCut = 20000f; BgmImpl(LastBgm, fin, fout, head); }
    /// <summary>音色。rate=速さ、cut=高い音を切る高さ(Hz)、duck=小さくする割合。</summary>
    public static void Tone(float rate, float cut, float sec, float duck = 1f) { LastRate = rate; LastCut = cut; ToneImpl(rate, cut, duck, sec); }
    public static void Bgs(string file) { LastBgs = file ?? ""; BgsImpl(LastBgs); }
    public static void Me(string file) { LastMe = file ?? ""; if (LastMe != "") MeImpl(LastMe); }
    /// <summary>王家の子守唄。mode=box オルゴール/far 遠く/hum 鼻歌/humlow 低い鼻歌/voice 歌声/full ぜんぶと二番。</summary>
    public static void Lullaby(string mode, int reps, bool back, float wait, float from = 0f) { LastLullaby = mode; LyImpl(mode, reps, back, wait, from); }
}

#if !UNITY_WEBGL || UNITY_EDITOR
/// <summary>Editor 用の代わりの鳴らし方。くり返しの位置は TK の AU_LOOP・AU_LEN・AU_TAIL と同じ(戻り先から折り返しまでを重ねてつなぐ)。</summary>
public class EditorMusic : MonoBehaviour
{
    class Layer
    {
        public AudioSource[] src = new AudioSource[2];
        public string want = "", playing = ""; public float fade, gain = 1f; public double nextAt; public int idx; public float loop, back; public bool loading;
    }
    readonly Layer m_bgm = new Layer(), m_bgs = new Layer();
    AudioSource m_me;
    public float volBgm, volBgs, rate = 1f, duck = 1f;
    float m_duck = 1f;
    // くり返しの (戻り先, 折り返し)。無い物は頭から終わりまで(TK js/core.js)
    static readonly Dictionary<string, Vector2> s_loops = new Dictionary<string, Vector2>
    {
        { "battle", new Vector2(74.96f, 149.626f) }, { "boss", new Vector2(60.96f, 149.418f) }, { "dungeon", new Vector2(72.58f, 136.58f) },
        { "field", new Vector2(9.4f, 151.9f) }, { "town", new Vector2(63.86f, 125.862f) }, { "Theme1", new Vector2(67.52f, 127.79f) },
        { "Town2", new Vector2(2.1f, 67.554f) }, { "Town3", new Vector2(6.54f, 114.814f) }, { "Dungeon1", new Vector2(5.22f, 107.674f) },
        { "03_Battle_Against_the_Demon", new Vector2(0f, 48.66f) }, { "03_Fountain_of_Solace", new Vector2(0f, 86.4f) }, { "03_Otherworldly_Corridor", new Vector2(0f, 57.43f) },
        { "03_Party_at_the_Royal_Palace", new Vector2(0f, 64.58f) }, { "Castle1", new Vector2(0f, 64f) }, { "Dungeon2", new Vector2(0f, 68.45f) },
        { "Dungeon3", new Vector2(0f, 69.818f) }, { "Field1", new Vector2(0f, 69.818f) }, { "Field2", new Vector2(0f, 72f) },
        { "Theme2", new Vector2(0f, 123.23f) }, { "Town1", new Vector2(0f, 84.156f) }, { "or_town", new Vector2(0f, 51.428571f) },
        { "or_town2", new Vector2(0f, 37.647059f) }, { "or_town3", new Vector2(0f, 61.276596f) }, { "or_castle", new Vector2(0f, 43.636364f) },
        { "or_field", new Vector2(0f, 60.952381f) }, { "or_field2", new Vector2(0f, 39.183673f) }, { "or_dungeon", new Vector2(0f, 54.857143f) },
        { "or_dungeon2", new Vector2(0f, 45.714286f) }, { "or_dungeon3", new Vector2(0f, 49.230769f) }, { "or_memory", new Vector2(0f, 54.0f) },
        { "or_abyss", new Vector2(0f, 49.655172f) }, { "or_solace", new Vector2(0f, 58.181818f) }, { "or_battle", new Vector2(0f, 46.829268f) },
        { "or_boss", new Vector2(0f, 50.526316f) }, { "or_lastboss", new Vector2(0f, 40.56338f) }, { "or_ending", new Vector2(0f, 68.571429f) },
    };
    readonly Dictionary<string, AudioClip> m_clips = new Dictionary<string, AudioClip>();
    readonly List<string> m_order = new List<string>();
    public bool MePlaying => m_me != null && m_me.isPlaying;

    void Awake() => Setup();

    // Play 中にコードを読み直すと、部品は残って中の参照だけが消える。残った AudioSource を消して作り直す
    void Setup()
    {
        foreach (var s in GetComponents<AudioSource>()) Destroy(s);
        foreach (var l in new[] { m_bgm, m_bgs }) { for (int i = 0; i < 2; i++) l.src[i] = NewSource(); l.playing = ""; l.loading = false; l.fade = 0f; }
        m_me = NewSource();
    }
    AudioSource NewSource() { var s = gameObject.AddComponent<AudioSource>(); s.playOnAwake = false; s.spatialBlend = 0; s.priority = 0; return s; }
    public void Bgm(string n) { m_bgm.want = n; rate = duck = 1f; }
    public void Bgs(string n) { m_bgs.want = n.StartsWith("~") ? "" : n; }
    public void Me(string n) { if (m_me == null) Setup(); StartCoroutine(MeRoutine(n)); }

    static string Url(string f) { string p = Application.streamingAssetsPath + "/audio/" + f; return p.Contains("://") ? p : "file://" + p; }

    IEnumerator LoadClip(string name, System.Action<AudioClip> done)
    {
        if (m_clips.TryGetValue(name, out var c) && c != null) { m_order.Remove(name); m_order.Add(name); done(c); yield break; }
        using (var q = UnityWebRequestMultimedia.GetAudioClip(Url(name + ".mp3"), AudioType.MPEG))
        {
            yield return q.SendWebRequest();
            if (q.result != UnityWebRequest.Result.Success) { Debug.LogWarning("[Audio] " + name + ": " + q.error); done(null); yield break; }
            c = DownloadHandlerAudioClip.GetContent(q);
        }
        if (c == null) { done(null); yield break; }
        c.name = name; m_clips[name] = c; m_order.Add(name);
        for (int i = 0; i < m_order.Count && m_order.Count > 6;)
        {
            string n = m_order[i];
            if (n == name || n == m_bgm.playing || n == m_bgs.playing || n == m_bgm.want || n == m_bgs.want || (m_me.isPlaying && m_me.clip != null && m_me.clip.name == n)) { i++; continue; }
            m_order.RemoveAt(i);
            if (m_clips.TryGetValue(n, out var old)) { m_clips.Remove(n); if (old != null) Destroy(old); }
        }
        done(c);
    }

    void Update()
    {
        if (m_me == null || m_bgm.src[0] == null || m_bgs.src[0] == null) Setup();
        m_duck = Mathf.MoveTowards(m_duck, MePlaying ? 0f : 1f, Time.unscaledDeltaTime * (MePlaying ? 6f : 1.2f));
        Tick(m_bgm, volBgm / 100f * 0.7f * m_duck * duck, 1.6f, rate);
        Tick(m_bgs, volBgs / 100f * 0.35f, 1.4f, 1f);
        if (m_me.isPlaying) m_me.volume = volBgm / 100f * 0.8f;
    }

    void Tick(Layer l, float vol, float fadeOut, float pitch)
    {
        if (l.playing != l.want)
        {
            l.fade = Mathf.MoveTowards(l.fade, 0f, Time.unscaledDeltaTime * fadeOut);
            if ((l.fade <= 0f || l.playing == "") && !l.loading)
            {
                foreach (var s in l.src) s.Stop();
                l.playing = "";
                if (l.want != "") { l.loading = true; StartCoroutine(Begin(l, l.want)); }
            }
        }
        else l.fade = Mathf.MoveTowards(l.fade, 1f, Time.unscaledDeltaTime * 3f);
        foreach (var s in l.src) { s.volume = vol * l.fade; s.pitch = pitch; }
        if (l.playing != "" && l.loop > 0 && AudioSettings.dspTime > l.nextAt - 1.0)
        {
            l.idx ^= 1; var s = l.src[l.idx]; s.clip = l.src[l.idx ^ 1].clip;
            if (l.nextAt < AudioSettings.dspTime) l.nextAt = AudioSettings.dspTime + 0.05;
            s.time = l.back; s.PlayScheduled(l.nextAt); l.nextAt += (l.loop - l.back) / pitch;
        }
    }

    IEnumerator Begin(Layer l, string name)
    {
        AudioClip c = null;
        yield return LoadClip(name, x => c = x);
        l.loading = false;
        if (l.want != name || l.src[0] == null) yield break;
        l.playing = name; l.idx = 0; l.fade = 0f;
        if (c == null) { l.loop = l.back = 0; yield break; }
        bool has = s_loops.TryGetValue(name, out var f); l.back = has ? f.x : 0f; l.loop = has ? Mathf.Min(f.y, c.length) : c.length;
        double at = AudioSettings.dspTime + 0.06;
        l.src[0].clip = c; l.src[0].time = 0f; l.src[0].PlayScheduled(at); l.nextAt = at + l.loop / (l == m_bgm ? rate : 1f);
    }

    IEnumerator MeRoutine(string name)
    {
        AudioClip c = null;
        yield return LoadClip(name, x => c = x);
        if (c == null || m_me == null) yield break;
        m_me.Stop(); m_me.clip = c; m_me.volume = volBgm / 100f * 0.8f; m_me.Play();
    }
}
#endif
