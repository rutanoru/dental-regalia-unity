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
    public string difficulty = "normal";      // patient / easy / normal / ronin(TK S.diff。kinri.js DIFFS)
    public long savedAtUnix = 0;
    public string placeName = "";             // セーブした場所の名前(セーブ画面の表示用。TK saveSlot の info.place)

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
    public static void NewGame(string heroName = null) => NewGame(heroName, null);

    /// <summary>はじめから。difficulty は patient/easy/normal/ronin(null なら normal)。</summary>
    public static void NewGame(string heroName, string difficulty)
    {
        s_state = new SaveData();
        if (!string.IsNullOrEmpty(heroName)) s_state.heroName = heroName;
        if (!string.IsNullOrEmpty(difficulty)) s_state.difficulty = difficulty;
        s_playAcc = 0f;
        PendingEncounter = null; LastBattleOutcome = BattleOutcome.None; ReturningFromBattle = false;
        LoadScene(WorldScene);
    }

    /// <summary>いちばん新しいセーブから続ける。</summary>
    public static bool ContinueGame() => ContinueGame(LatestSlot());

    /// <summary>セーブ枠 slot(0..2=ファイル1..3、3=オート)から続ける。</summary>
    public static bool ContinueGame(int slot)
    {
        if (slot < 0 || !LoadSlot(slot)) return false;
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
            // TK の gameOver: セーブは読まない。Battle が State の位置(mapId/x=-1/y=-1/dir)・所持金・全快を先に書いておく。
            ReturningFromBattle = false;
            LoadScene(WorldScene, 0.6f);
            return;
        }
        ReturningFromBattle = true;
        if (AutoSaveAfterBattle) Save();   // 戻り位置(StartBattle で記録)とパーティ(Battle が書き戻し済み)を保存
        LoadScene(WorldScene, 0.25f);
    }

    // ---------------- セーブ ----------------
    // TK と同じく ファイル1〜3(手動)+ オート(戦闘後・宿など)の 4 枠。オートの枠は以前からの DR_SAVE_0。
    public const int FileSlots = 3, AutoSlot = 3, SlotCount = 4;
    static string SlotKey(int slot) => slot == AutoSlot ? SaveKey : "DR_SAVE_F" + slot;
    const string LastSlotKey = "DR_SAVE_LAST";

    /// <summary>どれかの枠にセーブがあるか。</summary>
    public static bool HasSave { get { for (int i = 0; i < SlotCount; i++) if (SaveStore.HasKey(SlotKey(i))) return true; return false; } }
    public static bool HasSlot(int slot) => slot >= 0 && slot < SlotCount && SaveStore.HasKey(SlotKey(slot));
    /// <summary>勝ち/逃げで World に戻るとき自動でセーブする(TK の autoSave 相当)。</summary>
    public static bool AutoSaveAfterBattle = true;
    /// <summary>セーブの直前に呼ばれる(World が位置を、Story が旗を State へ書く等)。</summary>
    public static event Action BeforeSave;
    /// <summary>今いる場所の名前(World がマップに入った時に入れる。セーブ画面・メニューの表示用)。</summary>
    public static string CurrentPlaceName { get => State.placeName; set => State.placeName = value ?? ""; }

    /// <summary>オートセーブ(TK autoSave)。</summary>
    public static void Save() => SaveSlot(AutoSlot);

    /// <summary>今の位置・旗・パーティを State へ書きそろえる(セーブとふっかつのじゅもんの直前)。</summary>
    public static void Snapshot()
    {
        try { BeforeSave?.Invoke(); } catch (Exception e) { Debug.LogException(e); }
        try { DentalRegalia.Battle.PartyStore.Commit(); } catch (Exception e) { Debug.LogException(e); }
        State.savedAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }

    /// <summary>渡された記録から続ける(ふっかつのじゅもん)。</summary>
    public static void ContinueFrom(SaveData d)
    {
        s_state = d; s_playAcc = 0f; PendingEncounter = null; LastBattleOutcome = BattleOutcome.None; ReturningFromBattle = false;
        LoadScene(WorldScene, 0.35f, () => { Save(); CoreRunner.Run(ToastWhenReady("ふっかつのじゅもんで 再開しました")); });   // その場から 再開し、オートにも 書いておく(TK と 同じ)
    }

    /// <summary>枠 slot へセーブ(0..2=ファイル、3=オート)。成功で true。</summary>
    public static bool SaveSlot(int slot)
    {
        if (slot < 0 || slot >= SlotCount) return false;
        Snapshot();
        try
        {
            SaveStore.LastWriteFailed = false;
            SaveStore.SetString(SlotKey(slot), JsonUtility.ToJson(State));
            if (slot < FileSlots) SaveStore.SetInt(LastSlotKey, slot);
            SaveStore.Save();
            return !SaveStore.LastWriteFailed;   // 書けなかった(WebGL の保存領域)ときは false
        }
        catch (Exception e) { Debug.LogWarning("[GameFlow] セーブに失敗: " + e.Message); return false; }
    }

    /// <summary>いちばん新しいセーブ(無ければ AutoSlot)を読む。</summary>
    public static bool Load() => LoadSlot(LatestSlot());

    public static bool LoadSlot(int slot)
    {
        var d = PeekSlot(slot);
        if (d == null) return false;
        s_state = d; s_playAcc = 0f;
        return true;
    }

    /// <summary>枠の中身を読むだけ(今の State は変えない)。無い・壊れていれば null。</summary>
    public static SaveData PeekSlot(int slot)
    {
        if (!HasSlot(slot)) return null;
        try
        {
            var d = JsonUtility.FromJson<SaveData>(SaveStore.GetString(SlotKey(slot)));
            if (d == null) return null;
            if (d.flags == null) d.flags = new List<string>();
            if (d.openedChests == null) d.openedChests = new List<string>();
            if (d.beatenBosses == null) d.beatenBosses = new List<string>();
            if (string.IsNullOrEmpty(d.difficulty)) d.difficulty = "normal";
            return d;
        }
        catch (Exception e) { Debug.LogWarning("[GameFlow] セーブの読み込みに失敗: " + e.Message); return null; }
    }

    /// <summary>保存日時が一番新しい枠。無ければ -1。</summary>
    public static int LatestSlot()
    {
        int best = -1; long bt = long.MinValue;
        for (int i = 0; i < SlotCount; i++)
        {
            var d = PeekSlot(i); if (d == null) continue;
            if (d.savedAtUnix > bt) { bt = d.savedAtUnix; best = i; }
        }
        return best;
    }

    /// <summary>TK の LS.get('last')(最後に手動セーブしたファイル)。</summary>
    public static int LastFileSlot => Mathf.Clamp(SaveStore.GetInt(LastSlotKey, 0), 0, FileSlots - 1);

    public static void DeleteSave() { for (int i = 0; i < SlotCount; i++) SaveStore.DeleteKey(SlotKey(i)); SaveStore.Save(); }
    public static void DeleteSlot(int slot) { SaveStore.DeleteKey(SlotKey(slot)); SaveStore.Save(); }

    // ---------------- プレイ時間(TK S.time: map と battle の間だけ数える) ----------------
    static float s_playAcc;
    /// <summary>CoreRunner が毎フレーム呼ぶ。</summary>
    public static void TickPlayTime(float dt)
    {
        if (s_state == null || IsTransitioning) return;
        var sc = SceneManager.GetActiveScene().name;
        if (sc != WorldScene && sc != BattleScene) return;
        s_playAcc += dt;
        if (s_playAcc >= 1f) { int n = (int)s_playAcc; s_state.playSeconds += n; s_playAcc -= n; }
    }

    /// <summary>TK fmtTime(h:mm:ss)。</summary>
    public static string FormatTime(int seconds)
    {
        seconds = Mathf.Max(0, seconds);
        return (seconds / 3600) + ":" + (seconds / 60 % 60).ToString("00") + ":" + (seconds % 60).ToString("00");
    }

    // ---------------- シーン遷移 ----------------
    public static void LoadScene(string sceneName, float fade = 0.35f, Action onLoaded = null)
    {
        if (IsTransitioning) { Debug.LogWarning("[GameFlow] 遷移中に LoadScene(" + sceneName + ") が呼ばれた"); return; }
        CoreRunner.Run(LoadRoutine(sceneName, fade, onLoaded));
    }

    // 地図が 開き、暗転が 明けてから 知らせる
    static IEnumerator ToastWhenReady(string text)
    {
        float end = Time.unscaledTime + 30f;
        while (Time.unscaledTime < end && (DentalRegalia.World.WorldManager.Instance == null || DentalRegalia.World.WorldManager.Instance.Current == null || DentalRegalia.World.WorldManager.Instance.Loading)) yield return null;
        for (float t = 0f; t < 0.6f; t += Mathf.Min(Time.unscaledDeltaTime, 0.1f)) yield return null;
        UIKit.Toast(text);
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
        ReturningFromBattle = false; IsTransitioning = false; AutoSaveAfterBattle = true; BeforeSave = null; s_playAcc = 0f;
        SceneLoaded = null; BattleStarting = null; BattleEnded = null;
    }
}
