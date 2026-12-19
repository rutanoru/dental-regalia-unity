using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>セーブ内容(PlayerPrefs に JSON で1つだけ保存)。各担当が必要な物を足してよいが、名前は変えないこと。</summary>
[Serializable]
public class SaveData
{
    public int version = 1;
    public string heroName = "アリア";        // TK の初期名
    public string mapId = "";                 // 空なら World 側が開始地点を決める
    public int x = -1, y = -1, dir = 0;        // マス座標と向き(0=下 1=左 2=右 3=上: TK の歩行シートの行順)
    public int gold = 0;
    public List<string> flags = new List<string>();
    public string partyJson = "";             // パーティの状態(バトル担当が中身を決める)
    public string extraJson = "";             // その他(World 担当などが自由に使う)
    public int step = 0;                      // 物語の段階(TK の S.step。STORY.STEPS の番号 0..18)。Story 担当が進める
    public List<string> openedChests = new List<string>();  // 開けた宝箱のキー(TK の S.chests: "c<r>_<f>_<i>" など)
    public List<string> beatenBosses = new List<string>();  // 倒したボス(GD.BOSSES の番号を文字列で。裏ボスは名前)
    public int playSeconds = 0;               // 遊んだ秒数
    public string difficulty = "normal";      // easy / normal / ronin(TK OPT.diff)
    public long savedAtUnix = 0;

    public bool HasFlag(string f) => flags != null && flags.Contains(f);
    public void SetFlag(string f, bool on = true)
    {
        if (flags == null) flags = new List<string>();
        if (on) { if (!flags.Contains(f)) flags.Add(f); } else flags.Remove(f);
    }
}

/// <summary>World から Battle へ渡す戦闘の依頼。</summary>
[Serializable]
public class EncounterRequest
{
    public string[] enemies = new string[0];  // 敵の名前(data/monsters.json のキー等。バトル担当の解釈に従う)
    public string troopId = "";
    public string battleback = "";            // battlebacks/<n> の n
    public bool isBoss = false;
    public bool canEscape = true;
    public string bgm = "";
    // 戻り先(World 担当が入れる。空なら GameFlow.State の位置のまま)
    public string returnMap = "";
    public int returnX = -1, returnY = -1, returnDir = 0;
}

public enum BattleOutcome { None, Win, Escape, Lose }

/// <summary>
/// シーン遷移・World⇔Battle の往復・最小限のセーブ。
/// シーン名: Title / World / Battle (Assets/Scenes/*.unity)。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class GameFlow
{
    public const string TitleScene = "Title", WorldScene = "World", BattleScene = "Battle";
    const string SaveKey = "DR_SAVE_0";

    /// <summary>今のゲーム状態。タイトルから始めるまでは null の場合がある(その場合は New で作る)。</summary>
    public static SaveData State { get { if (s_state == null) s_state = new SaveData(); return s_state; } }
    public static string HeroName => State.heroName;

    public static bool IsTransitioning { get; private set; }

    /// <summary>戦闘中の依頼(Battle シーンが読む)。戦闘外では null。</summary>
    public static EncounterRequest PendingEncounter { get; private set; }
    /// <summary>直前の戦闘の結果(World に戻った後に World が読む)。読んだら None に戻してよい。</summary>
    public static BattleOutcome LastBattleOutcome { get; set; }
    /// <summary>World シーンが戦闘から戻ってきて読み込まれた時に true(World の Start で見て、State の位置に置く)。</summary>
    public static bool ReturningFromBattle { get; private set; }

    public static event Action<string> SceneLoaded;   // 遷移が終わったシーン名
    public static event Action<EncounterRequest> BattleStarting;
    public static event Action<BattleOutcome> BattleEnded;

    static SaveData s_state;

    // ---------------- タイトル → World ----------------
    public static void NewGame(string heroName = null)
    {
        s_state = new SaveData();
        if (!string.IsNullOrEmpty(heroName)) s_state.heroName = heroName;
        PendingEncounter = null; LastBattleOutcome = BattleOutcome.None; ReturningFromBattle = false;
        LoadScene(WorldScene);
    }

    public static bool ContinueGame()
    {
        if (!Load()) return false;
        PendingEncounter = null; LastBattleOutcome = BattleOutcome.None; ReturningFromBattle = false;
        LoadScene(WorldScene);
        return true;
    }

    public static void GoToTitle()
    {
        PendingEncounter = null; ReturningFromBattle = false;
        LoadScene(TitleScene);
    }

    // ---------------- World ⇔ Battle ----------------
    /// <summary>エンカウント時に World が呼ぶ。戻り先を State に記録して Battle シーンへ。</summary>
    public static void StartBattle(EncounterRequest req)
    {
        if (IsTransitioning || req == null) return;
        if (!string.IsNullOrEmpty(req.returnMap))
        {
            State.mapId = req.returnMap; State.x = req.returnX; State.y = req.returnY; State.dir = req.returnDir;
        }
        PendingEncounter = req;
        LastBattleOutcome = BattleOutcome.None;
        BattleStarting?.Invoke(req);
        LoadScene(BattleScene, 0.25f);
    }

    /// <summary>
    /// 戦闘終了時に Battle が呼ぶ。勝ち/逃げは World の元の位置へ戻る。
    /// 全滅はセーブがあればそこから、無ければタイトルへ(TK の全滅処理は後で合わせる)。
    /// </summary>
    public static void EndBattle(BattleOutcome outcome)
    {
        if (IsTransitioning) return;
        LastBattleOutcome = outcome;
        PendingEncounter = null;
        BattleEnded?.Invoke(outcome);
        if (outcome == BattleOutcome.Lose)
        {
            if (HasSave && Load()) { ReturningFromBattle = false; LoadScene(WorldScene, 0.6f); }
            else GoToTitle();
            return;
        }
        ReturningFromBattle = true;
        if (AutoSaveAfterBattle) Save();   // 戻り位置(StartBattle で記録)とパーティ(Battle が書き戻し済み)を保存
        LoadScene(WorldScene, 0.25f);
    }

    // ---------------- セーブ ----------------
    public static bool HasSave => PlayerPrefs.HasKey(SaveKey);
    /// <summary>勝ち/逃げで World に戻るとき自動でセーブする(TK の autoSave 相当)。</summary>
    public static bool AutoSaveAfterBattle = true;

    public static void Save()
    {
        State.savedAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(State));
        PlayerPrefs.Save();   // WebGL では IndexedDB へ書き出される
    }

    public static bool Load()
    {
        if (!HasSave) return false;
        try
        {
            var d = JsonUtility.FromJson<SaveData>(PlayerPrefs.GetString(SaveKey));
            if (d == null) return false;
            if (d.flags == null) d.flags = new List<string>();
            if (d.openedChests == null) d.openedChests = new List<string>();
            if (d.beatenBosses == null) d.beatenBosses = new List<string>();
            s_state = d;
            return true;
        }
        catch (Exception e) { Debug.LogWarning("[GameFlow] セーブの読み込みに失敗: " + e.Message); return false; }
    }

    public static void DeleteSave() { PlayerPrefs.DeleteKey(SaveKey); PlayerPrefs.Save(); }

    // ---------------- シーン遷移 ----------------
    public static void LoadScene(string sceneName, float fade = 0.35f, Action onLoaded = null)
    {
        if (IsTransitioning) { Debug.LogWarning("[GameFlow] 遷移中に LoadScene(" + sceneName + ") が呼ばれた"); return; }
        CoreRunner.Run(LoadRoutine(sceneName, fade, onLoaded));
    }

    static IEnumerator LoadRoutine(string sceneName, float fade, Action onLoaded)
    {
        IsTransitioning = true;
        yield return ScreenFader.FadeTo(1f, fade);
        AsyncOperation op = null;
        string path = "Assets/Scenes/" + sceneName + ".unity";
        if (SceneUtility.GetBuildIndexByScenePath(path) >= 0 || Application.CanStreamedLevelBeLoaded(sceneName))
            op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
#if UNITY_EDITOR
        else if (System.IO.File.Exists(path))   // ビルド一覧に無くてもエディタでは試せるように
            op = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
#endif
        if (op == null)
        {
            Debug.LogError("[GameFlow] シーンが見つからない: " + sceneName);
            yield return ScreenFader.FadeTo(0f, fade);
            IsTransitioning = false;
            yield break;
        }
        while (!op.isDone) yield return null;
        yield return null;   // 新シーンの Start を1回通す
        IsTransitioning = false;
        SceneLoaded?.Invoke(sceneName);
        onLoaded?.Invoke();
        yield return ScreenFader.FadeTo(0f, fade);
        if (sceneName != WorldScene) ReturningFromBattle = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        s_state = null; PendingEncounter = null; LastBattleOutcome = BattleOutcome.None;
        ReturningFromBattle = false; IsTransitioning = false; AutoSaveAfterBattle = true;
        SceneLoaded = null; BattleStarting = null; BattleEnded = null;
    }
}
