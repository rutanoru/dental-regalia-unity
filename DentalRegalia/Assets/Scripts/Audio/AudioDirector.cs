using System.Collections;
using System.Collections.Generic;
using DentalRegalia.Battle;
using DentalRegalia.World;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

/// <summary>
/// 曲・環境音・短い曲。StreamingAssets/audio/*.mp3 を必要な時に読む。
/// 曲のファイルは「ループ本体 + 余韻」になっていて、本体の長さ(loops.json)ごとに次の再生を重ねるので継ぎ目が出ない。
/// 曲は今のシーンとマップ(drmp の bgm / bgs)から自動で決まる。物語の場面だけ Override を使う。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public class AudioDirector : MonoBehaviour
{
    public static AudioDirector Instance { get; private set; }

    // TK の曲名 → この作品の曲
    static readonly Dictionary<string, string> Map = new Dictionary<string, string>
    {
        { "Theme1", "title" }, { "Town1", "town" }, { "Town2", "town2" }, { "Town3", "town3" }, { "Field1", "field" }, { "Field2", "field2" },
        { "Dungeon1", "dungeon" }, { "Dungeon2", "dungeon2" }, { "Dungeon3", "dungeon3" },
        { "03_Otherworldly_Corridor", "abyss" }, { "03_Party_at_the_Royal_Palace", "castle" }, { "03_Fountain_of_Solace", "solace" },
        { "03_Battle_Against_the_Demon", "lastboss" },
        { "Wind", "wind" }, { "River", "river" }, { "Darkness", "darkness" }, { "Drips", "drips" }, { "Night", "night" }, { "Quake", "quake" },
    };

    static string s_override;            // null=自動 / ""=無音 / 曲名
    static Dictionary<string, float> s_loops;
    static readonly Dictionary<string, AudioClip> s_clips = new Dictionary<string, AudioClip>();
    static readonly List<string> s_order = new List<string>();

    /// <summary>物語の場面の曲。null で自動に戻す。"" で無音。</summary>
    public static void Override(string track) => s_override = track == null ? null : Resolve(track);
    /// <summary>短い曲(victory / fanfare / inn / gameover)。鳴っている間は曲を下げる。</summary>
    public static void PlayMe(string name) { if (Instance != null) Instance.StartCoroutine(Instance.MeRoutine(name)); }

    public static string Resolve(string n)
    {
        if (string.IsNullOrEmpty(n)) return "";
        if (n.EndsWith(".mp3")) n = n.Substring(0, n.Length - 4);
        return Map.TryGetValue(n, out var v) ? v : n;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; s_override = null; s_loops = null; s_clips.Clear(); s_order.Clear(); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (Instance != null) return;
        var go = new GameObject("AudioDirector");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<AudioDirector>();
    }

    /// <summary>1つの鳴り続ける層(曲または環境音)。2つの音源を交互に使う。</summary>
    class Layer
    {
        public AudioSource[] src = new AudioSource[2];
        public string want = "", playing = "";
        public float fade = 1f; public double nextAt; public int idx; public float loop; public bool loading;
    }

    readonly Layer m_bgm = new Layer(), m_bgs = new Layer();
    AudioSource m_me;
    float m_duck = 1f, m_meUntil = -1f;
    BattleView m_view;

    public string CurrentBgm => m_bgm.playing;
    public string CurrentBgs => m_bgs.playing;

    void Awake()
    {
        foreach (var l in new[] { m_bgm, m_bgs })
            for (int i = 0; i < 2; i++) l.src[i] = NewSource();
        m_me = NewSource();
        StartCoroutine(LoadLoops());
        SceneManager.sceneLoaded += OnScene;
        OnScene(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }
    void OnDestroy() { SceneManager.sceneLoaded -= OnScene; }

    AudioSource NewSource() { var s = gameObject.AddComponent<AudioSource>(); s.playOnAwake = false; s.spatialBlend = 0; s.priority = 0; return s; }

    static string Url(string f)
    {
        string p = Application.streamingAssetsPath + "/audio/" + f;
        return p.Contains("://") ? p : "file://" + p;
    }

    IEnumerator LoadLoops()
    {
        using (var q = UnityWebRequest.Get(Url("loops.json")))
        {
            yield return q.SendWebRequest();
            s_loops = q.result == UnityWebRequest.Result.Success
                ? Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string, float>>(q.downloadHandler.text) : new Dictionary<string, float>();
            if (q.result != UnityWebRequest.Result.Success) Debug.LogWarning("[Audio] loops.json: " + q.error);
        }
    }

    static IEnumerator LoadClip(string name, System.Action<AudioClip> done)
    {
        if (s_clips.TryGetValue(name, out var c) && c != null) { s_order.Remove(name); s_order.Add(name); done(c); yield break; }
        using (var q = UnityWebRequestMultimedia.GetAudioClip(Url(name + ".mp3"), AudioType.MPEG))
        {
            yield return q.SendWebRequest();
            if (q.result != UnityWebRequest.Result.Success) { Debug.LogWarning("[Audio] " + name + ": " + q.error); done(null); yield break; }
            c = DownloadHandlerAudioClip.GetContent(q);
        }
        float t = 0;
        while (c != null && c.loadState == AudioDataLoadState.Loading && t < 15f) { t += Time.unscaledDeltaTime; yield return null; }
        if (c == null) { done(null); yield break; }
        c.name = name; s_clips[name] = c; s_order.Add(name);
        done(c);
    }

    /// <summary>使っていない曲は 4つまで残し、古い物から捨てる(展開した音は1曲で約20MBになるため)。</summary>
    void Trim()
    {
        for (int i = 0; i < s_order.Count && s_order.Count > 4;)
        {
            string n = s_order[i];
            if (n == m_bgm.playing || n == m_bgs.playing || n == m_bgm.want || n == m_bgs.want || (m_me.isPlaying && m_me.clip != null && m_me.clip.name == n)) { i++; continue; }
            s_order.RemoveAt(i);
            if (s_clips.TryGetValue(n, out var c)) { s_clips.Remove(n); if (c != null) Destroy(c); }
        }
    }

    // ---------- いま鳴らすべき曲 ----------
    void Decide(out string bgm, out string bgs)
    {
        bgs = "";
        string scene = SceneManager.GetActiveScene().name;
        if (scene == GameFlow.BattleScene)
        {
            var q = GameFlow.PendingEncounter; string t = q != null ? q.troopId ?? "" : "";
            if (m_view != null && !m_view.IsRunning && m_view.System != null && m_view.System.Result != BattleResult.None) bgm = "";
            else if (q != null && !string.IsNullOrEmpty(q.bgm)) bgm = Resolve(q.bgm);
            else if (t == "boss8" || t == "boss9" || t == "boss10" || (t.StartsWith("ura:") && !t.StartsWith("ura:f"))) bgm = "lastboss";
            else bgm = q != null && q.isBoss ? "boss" : "battle";
        }
        else if (scene == GameFlow.WorldScene)
        {
            var w = WorldManager.Instance; var m = w != null ? w.Current : null;
            if (m == null) { bgm = m_bgm.want; bgs = m_bgs.want; }
            else { bgm = Resolve(m.bgm); bgs = Resolve(m.bgs); if (m.id == "K0" || m.id == "K1") bgm = "memory"; }
        }
        else bgm = "title";
        if (s_override != null && scene != GameFlow.BattleScene) bgm = s_override;
    }

    void Update()
    {
        if (s_loops == null) return;
        Decide(out string b, out string s);
        m_bgm.want = b; m_bgs.want = s;
        bool me = Time.unscaledTime < m_meUntil;
        m_duck = Mathf.MoveTowards(m_duck, me ? 0f : 1f, Time.unscaledDeltaTime * (me ? 6f : 1.2f));
        var o = GameOptions.Data;
        Tick(m_bgm, o.bgm / 100f * 0.75f * m_duck, 1.6f);
        Tick(m_bgs, o.bgs / 100f * 0.55f, 1.2f);
        if (m_me.isPlaying) m_me.volume = o.bgm / 100f * 0.85f;
    }

    void Tick(Layer l, float vol, float fadeSpeed)
    {
        if (l.playing != l.want)
        {
            l.fade = Mathf.MoveTowards(l.fade, 0f, Time.unscaledDeltaTime * fadeSpeed);
            if ((l.fade <= 0f || l.playing == "") && !l.loading)
            {
                foreach (var s in l.src) s.Stop();
                l.playing = "";
                if (l.want != "") { l.loading = true; StartCoroutine(Begin(l, l.want)); }
            }
        }
        else l.fade = Mathf.MoveTowards(l.fade, 1f, Time.unscaledDeltaTime * 3f);
        foreach (var s in l.src) s.volume = vol * l.fade;
        if (l.playing != "" && AudioSettings.dspTime > l.nextAt - 1.0)
        {
            l.idx ^= 1;
            var s = l.src[l.idx];
            s.clip = l.src[l.idx ^ 1].clip;
            // タブが隠れて止まっていた時は、遅れを取り戻さず今から鳴らし直す
            if (l.nextAt < AudioSettings.dspTime) l.nextAt = AudioSettings.dspTime + 0.05;
            s.PlayScheduled(l.nextAt);
            l.nextAt += l.loop;
        }
    }

    IEnumerator Begin(Layer l, string name)
    {
        AudioClip c = null;
        yield return LoadClip(name, x => c = x);
        l.loading = false;
        if (c == null) { s_failed.Add(name); l.playing = name; l.nextAt = double.MaxValue; yield break; }
        if (l.want != name) yield break;
        l.loop = s_loops.TryGetValue(name, out float f) ? f : c.length;
        l.playing = name; l.fade = l == m_bgm ? 1f : 0f; l.idx = 0;
        double at = AudioSettings.dspTime + 0.06;
        l.src[0].clip = c; l.src[0].PlayScheduled(at); l.nextAt = at + l.loop;
        Trim();
    }
    readonly HashSet<string> s_failed = new HashSet<string>();

    IEnumerator MeRoutine(string name)
    {
        AudioClip c = null;
        yield return LoadClip(name, x => c = x);
        if (c == null) yield break;
        m_me.Stop(); m_me.clip = c; m_me.volume = GameOptions.Data.bgm / 100f * 0.85f; m_me.Play();
        m_meUntil = Time.unscaledTime + Mathf.Max(0.5f, c.length - 1.2f);
    }

    // ---------- 戦闘の音 ----------
    void OnScene(Scene s, LoadSceneMode _)
    {
        if (m_view != null) { m_view.OnEvent -= OnBattleEvent; m_view.OnBattleStart -= OnBattleStart; m_view.OnBattleEnd -= OnBattleEnd; m_view = null; }
        if (s.name != GameFlow.BattleScene) return;
        m_view = FindAnyObjectByType<BattleView>();
        if (m_view == null) return;
        m_view.OnEvent += OnBattleEvent; m_view.OnBattleStart += OnBattleStart; m_view.OnBattleEnd += OnBattleEnd;
    }
    void OnBattleStart(BattleView v) { var q = GameFlow.PendingEncounter; Sfx.Play(q != null && q.isBoss ? "boss" : "enc"); }
    void OnBattleEnd(BattleResult r) { if (r == BattleResult.Win) PlayMe("victory"); else if (r == BattleResult.Lose) PlayMe("gameover"); else Sfx.Play("escape"); }

    void OnBattleEvent(BattleEvent e)
    {
        switch (e.Kind)
        {
            case BattleEventKind.EnemyHit: Sfx.Play(e.Amount <= 0 ? "miss" : e.Crit ? "crit" : "hit"); break;
            case BattleEventKind.EnemyKilled: Sfx.Play(e.Enemy != null && e.Enemy.Boss ? "bossCollapse" : "collapse"); break;
            case BattleEventKind.EnemyHealed: Sfx.Play("heal"); break;
            case BattleEventKind.EnemyFled: Sfx.Play("escape"); break;
            case BattleEventKind.EnemyAct: Sfx.Play("attack", 0.5f); break;
            case BattleEventKind.ActorAct:
                Sfx.Play(e.Text == "attack" ? "sword" : e.Text == "spell" ? "chant" : e.Text == "skill" ? "skill" : e.Text == "item" ? "item" : null); break;
            case BattleEventKind.ActorHit: Sfx.Play(e.Amount <= 0 ? "evade" : "hurt"); break;
            case BattleEventKind.ActorHealed: Sfx.Play("heal"); break;
            case BattleEventKind.ActorRevived: Sfx.Play("revive"); break;
            case BattleEventKind.ActorDown: Sfx.Play("actorCollapse"); break;
            case BattleEventKind.LevelUp: Sfx.Play("lvl"); break;
            case BattleEventKind.Effect: Sfx.Play(ElemSe(e)); break;
        }
    }
    static string ElemSe(BattleEvent e)
    {
        if (e.Text == "slash") return "slash";
        if (e.Text == "sparkle") return "holy";
        switch (e.Elem)
        {
            case "fire": return "fire"; case "ice": return "ice"; case "thunder": return "thunder"; case "wind": return "wind";
            case "water": return "water"; case "holy": case "light": return "holy"; case "dark": return "dark"; case "pore": return "drain";
            default: return "magic";
        }
    }
}
