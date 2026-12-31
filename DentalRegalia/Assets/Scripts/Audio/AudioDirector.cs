using System.Linq;
using DentalRegalia.Battle;
using DentalRegalia.World;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// いま鳴らすべき曲・環境音を決める係。土地の曲(<see cref="MusicMap"/>)、物語の場面の曲(Override / CueBgm)、戦闘の曲の順を束ね、
/// <see cref="MusicOut"/> に頼む。名前はすべて TK の名前。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public class AudioDirector : MonoBehaviour
{
    public static AudioDirector Instance { get; private set; }

    static string s_override;                 // null=自動 / ""=無音 / TK の曲名
    static string s_bgsOver;                  // null=自動
    static float s_in = -1f, s_out = -1f;     // 次に替える時の入り・抜け
    static bool s_head;
    /// <summary>言葉に合わせて置いた最後の曲。台本が曲を決め直すと null。</summary>
    public static string LastCue { get; private set; }

    /// <summary>物語の場面の曲。null で自動に戻す。"" で無音。</summary>
    public static void Override(string track)
    {
        if (track == null && s_override != null) { s_in = 1.8f; s_out = 1.6f; s_head = false; }   // 土地の曲へゆっくり戻す(TK 曲の見張り)
        else { s_in = s_out = -1f; s_head = false; }
        s_override = track == null ? null : MusicMap.Key(track); LastCue = null;
        if (track == null) s_bgsOver = null;
    }

    /// <summary>言葉に合わせて置く曲(<see cref="MusicCue"/>)。場面が終わって歩けるようになれば土地の曲に戻る。</summary>
    public static void CueBgm(string track, float fin, float fout, bool head)
    { s_override = MusicMap.Key(track); LastCue = s_override; s_in = fin; s_out = fout; s_head = head; }
    public static void CueBgs(string name) { s_bgsOver = name ?? ""; }
    /// <summary>物語の場面の環境音(TK の名前。Darkness・Night・Fire など)。null で土地の環境音に戻す。"" で無音。Override(null) でも戻る。</summary>
    public static void OverrideBgs(string name) { s_bgsOver = name == null ? null : MusicMap.Key(name); }
    /// <summary>王家の子守唄(TK LULLABY.play)。mode=box/far/hum/voice/humlow/full。from=途中から(長さに対する割合 0〜1)、wait=始まるまでの秒(負なら決まりの 0.7)、back=終わったら元の曲へ戻す。</summary>
    public static void Lullaby(string mode, int reps = 1, float from = 0f, float wait = -1f, bool back = true) => MusicOut.Lullaby(mode, Mathf.Max(1, reps), back, wait, from);
    /// <summary>子守唄を sec 秒で消す(元の曲へは戻さない。戻すのは Override)。</summary>
    public static void StopLullaby(float sec) => MusicOut.LullabyStop(sec);

    static readonly string[,] s_meAlias = { { "victory", "Victory1" }, { "victory1", "Victory1" }, { "fanfare", "Fanfare1" }, { "fanfare1", "Fanfare1" }, { "inn", "Inn" }, { "gameover", "Gameover1" }, { "gameover1", "Gameover1" }, { "mystery", "Mystery" } };
    /// <summary>短い曲(victory / fanfare / inn / gameover、または TK の名前)。鳴り終わると曲は続きから戻る。</summary>
    public static void PlayMe(string name)
    {
        if (string.IsNullOrEmpty(name) || GameOptions.Data.bgm <= 0) return;
        name = MusicMap.Key(name);
        for (int i = 0; i < s_meAlias.GetLength(0); i++) if (string.Equals(s_meAlias[i, 0], name, System.StringComparison.OrdinalIgnoreCase)) { name = s_meAlias[i, 1]; break; }
        if (name == "Fanfare1" && Instance != null && Time.unscaledTime - Instance.m_joinAt < 1.5f) name = "or_fanfare";   // 仲間が加わった時
        MusicOut.Me(MusicMap.File(name));
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; s_override = s_bgsOver = LastCue = null; s_in = s_out = -1f; s_head = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (Instance != null) return;
        var go = new GameObject("AudioDirector");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<AudioDirector>();
    }

    BattleView m_view;
    string m_bgm = "", m_bgs = "";            // 頼んだ物(ファイルの名前)
    float m_rate = 1f, m_cut = 20000f, m_duck = 1f, m_quizAt, m_free, m_poll, m_joinAt = -99f;
    int m_members = -1;
    // 土地の曲の覚え
    string m_mapId, m_raw; bool m_fall, m_clear; MusicTrack m_track;

    /// <summary>いま頼んでいる曲・環境音(ファイルの名前)。</summary>
    public string CurrentBgm => m_bgm;
    public string CurrentBgs => m_bgs;

    void Awake()
    {
        MusicOut.Init(gameObject);
        SceneManager.sceneLoaded += OnScene;
        OnScene(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }
    void OnDestroy() { SceneManager.sceneLoaded -= OnScene; }

    static bool Flag(string k) => GameFlow.State != null && GameFlow.State.HasFlag(k);

    MusicTrack MapTrack(MapData m)
    {
        bool fall = Flag("fall"), clear = Flag("clear"); string raw = m.bgm + "|" + m.bgs;
        if (m_mapId != m.id || m_raw != raw || m_fall != fall || m_clear != clear)
        {
            if (m_mapId != m.id) MusicOut.Warm(MusicCue.WarmList(m.id));
            m_mapId = m.id; m_raw = raw; m_fall = fall; m_clear = clear;
            m_track = MusicMap.ForMap(m.id, m.region, m.bgm, m.bgs, fall, clear);
        }
        return m_track;
    }

    // 問いの画面(戦闘・学院・迷宮のしかけ)が出ているか。毎フレームは探さない
    BattleQuizView m_quiz;
    bool QuizOpen()
    {
        if (m_quiz == null && Time.unscaledTime >= m_quizAt) { m_quizAt = Time.unscaledTime + 0.3f; m_quiz = FindAnyObjectByType<BattleQuizView>(); }
        return m_quiz != null && m_quiz.IsOpen;
    }

    /// <summary>いま鳴らすべき曲。決められない間(読みこみ中)は false。</summary>
    bool Decide(out MusicTrack t, out bool land)
    {
        t = new MusicTrack { bgm = "", bgs = "", rate = 1f, cut = 20000f }; land = false;
        string scene = SceneManager.GetActiveScene().name;
        if (scene == GameFlow.BattleScene)
        {
            if (m_view == null || m_view.Troop == null) return false;
            if (!m_view.IsRunning && m_view.System != null && m_view.System.Result != BattleResult.None) return true;   // 決着:短い曲だけ
            var w0 = WorldManager.Instance; var c = w0 != null ? w0.Current : null;
            string map = c != null ? c.id : GameFlow.State.mapId;
            int region = map != null && map.Length > 1 && char.IsDigit(map[1]) ? map[1] - '0' : m_view.Troop.Region;
            t.bgm = MusicMap.Battle(m_view.Bgm, m_view.Troop.Boss, string.Join("・", m_view.Troop.Troop.Select(e => e.Def.Name)), map, region);
            // ボスが みな 残り3割を 切ったら 少し 速く(TK battle.js)
            if (m_view.Troop.Boss && m_view.System != null)
            {
                int n = 0; bool low = true;
                foreach (var e in m_view.System.En) if (e.Boss && e.Part == null && e.Alive) { n++; if (e.Hp >= e.MHp * 0.3f) low = false; }
                if (n > 0 && low) t.rate = 1.045f;
            }
            return true;
        }
        if (scene != GameFlow.WorldScene) { t.bgm = "Theme1"; return true; }
        var w = WorldManager.Instance; var m = w != null ? w.Current : null;
        if (m == null) return false;
        t = MapTrack(m);
        if (s_override != null)
        {
            string over = MusicMap.Scene(s_override, m.id, GameFlow.HeroName == "セレネ");
            // 場面の曲が土地の曲と同じなら、土地の音色のまま
            if (over != t.bgm) { t.bgm = over; t.rate = 1f; t.cut = 20000f; } else land = true;
        }
        else if (MusicCue.Hush) { t.bgm = ""; t.rate = 1f; t.cut = 20000f; }
        else land = true;
        if (s_bgsOver != null) t.bgs = s_bgsOver;
        return true;
    }

    void Update()
    {
        var o = GameOptions.Data;
        MusicOut.Tick(o.bgm, o.bgs);
        int n = PartyStore.Current != null ? PartyStore.Current.Members.Count : 0;
        if (m_members >= 0 && n > m_members) m_joinAt = Time.unscaledTime;
        m_members = n;
        Watch();
        if (!Decide(out var t, out bool land)) return;
        string bgm = MusicMap.File(t.bgm), bgs = MusicMap.File(t.bgs);
        if (bgm != m_bgm)
        {
            m_bgm = bgm; m_rate = 1f; m_cut = 20000f; m_duck = 1f;
            MusicOut.Bgm(bgm, s_in, s_out, s_head);
            s_in = s_out = -1f; s_head = false;
        }
        float duck = 1f;
        if (QuizOpen()) { t.cut = Mathf.Min(t.cut, 2400f); duck = 0.6f; }   // 考える間は曲を遠くに(TK quiz.js)
        if (bgm != "" && (t.rate != m_rate || t.cut != m_cut || duck != m_duck)) { m_rate = t.rate; m_cut = t.cut; m_duck = duck; MusicOut.Tone(t.rate, t.cut, 0.6f, duck); }
        if (bgs != m_bgs) { m_bgs = bgs; MusicOut.Bgs(bgs); }
    }

    /// <summary>曲の見張り(TK):自由に歩けるようになって 1.6 秒たっても土地の曲でなければ戻す。子守唄・短い曲の間は触らない。</summary>
    void Watch()
    {
        var w = WorldManager.Instance;
        if (w == null || w.Current == null || w.Busy || SceneManager.GetActiveScene().name != GameFlow.WorldScene) { m_free = 0; return; }
        if (DentalRegalia.Story.StoryDirector.MenuBlocked) { m_free = 0; return; }   // 回想などで 操作を 返している 間は、場面の 曲を 保つ
        m_free += Time.unscaledDeltaTime;
        if (m_free < 1.6f || Time.unscaledTime < m_poll) return;
        m_poll = Time.unscaledTime + 0.4f;
        if (s_override == null && s_bgsOver == null && !MusicCue.Hush && m_bgm == MusicOut.LastBgm)
        {
            var st = MusicOut.State().Split('|');
            if (st.Length < 5 || st[4] != "1" || st[2] != "" || st[3] != "" || st[0] == m_bgm) return;
            m_bgm = "\0"; s_in = 1.8f; s_out = 1.6f; s_head = false;   // 子守唄のあと無音のまま、など
            return;
        }
        var s = MusicOut.State().Split('|');
        if (s.Length > 3 && s[3] != "") return;
        if (s.Length > 2 && s[2] != "" && m_free < 5.2f) return;
        MusicCue.Hush = false; Override(null); s_in = 1.8f; s_out = 1.6f;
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
    void OnBattleEnd(BattleResult r)
    {
        if (r == BattleResult.Win || r == BattleResult.Lose)
        {
            // 曲を先に止める(TK victory():bgm(null) の あと me)
            m_bgm = ""; MusicOut.Bgm("");
            bool boss = m_view != null && m_view.Troop != null && m_view.Troop.Boss;
            PlayMe(r == BattleResult.Lose ? "Gameover1" : boss ? "or_victory" : "Victory1");
        }
        else Sfx.Play("escape");
    }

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
