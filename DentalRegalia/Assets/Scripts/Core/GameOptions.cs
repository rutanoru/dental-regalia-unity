using System;
using UnityEngine;

/// <summary>
/// TK の OPT(core.js 25 / menu.js OPT_DEF)のうち Unity 版で使う分。セーブとは別に PlayerPrefs に保存(TK も localStorage の opt)。
/// 難易度は TK と同じくセーブ側(GameFlow.State.difficulty)。
/// </summary>
[Serializable]
public class GameOptionsData
{
    public int bgm = 60, bgs = 50, se = 70;   // 音量 %
    public bool dash = true;                  // 常時ダッシュ
    public int msgSpd = 2;                    // 文章の速さ 0=おそい 1=ふつう 2=はやい 3=瞬間
    public float enc = 1f;                    // エンカウント 0.5/1/1.5
    public bool guide = true;                 // 目的の案内(札と方角)
    public int bspd = 1;                      // 戦闘の速さ 1/2/4
    public string fx = "full";                // 画面の光とゆれ full / calm(ひかえめ)
    // 画面パッド(TK kinri.js PAD_DEF。余白・高さは 実寸の px)
    public string padMode = "auto";           // auto / always / off
    public string padType = "stick";         // stick(円形)/ cross(十字)
    public float padScale = 1f, padD = 1f, padAB = 1f, padGap = 1f, padOp = 1f;
    public int padX = 24, padY = 0;
    public bool padSwap = false;
    public string padABLay = "diag";          // diag / row / col
    public string subj = "";                  // 出題科目(タブ区切り。空なら全部)
}

[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class GameOptions
{
    const string Key = "DR_OPT";
    static GameOptionsData s_data;
    public static event Action Changed;

    public static GameOptionsData Data
    {
        get
        {
            if (s_data == null)
            {
                try { s_data = SaveStore.HasKey(Key) ? JsonUtility.FromJson<GameOptionsData>(SaveStore.GetString(Key)) : null; } catch { s_data = null; }
                if (s_data == null) s_data = new GameOptionsData();
                Apply();
            }
            return s_data;
        }
    }

    /// <summary>画面をゆらさず、強い光を弱める(TK OPT.fx = 'calm')。</summary>
    public static bool Calm => Data.fx == "calm";

    // ほかの係が持つ値へ写す
    static void Apply()
    {
        DentalRegalia.World.SceneArt.Calm = s_data.fx == "calm";
        DentalRegalia.Battle.QuizBank.Subjects = string.IsNullOrEmpty(s_data.subj) ? new System.Collections.Generic.List<string>() : new System.Collections.Generic.List<string>(s_data.subj.Split('\t'));
    }

    public static void Save()
    {
        Apply();
        SaveStore.SetString(Key, JsonUtility.ToJson(Data));
        SaveStore.Save();
        Changed?.Invoke();
    }

    /// <summary>1秒あたりの文字数(TK msgPage: 1フレームに [1,2,3,99][msgSpd] 文字、60fps)。瞬間は float.MaxValue。</summary>
    public static float CharsPerSecond
    {
        get
        {
            switch (Data.msgSpd)
            {
                case 0: return 60f;
                case 1: return 120f;
                case 3: return float.MaxValue;
                default: return 180f;
            }
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { s_data = null; Changed = null; }
}
