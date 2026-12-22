using System;
using System.Globalization;
using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// 保存の口。使い方は PlayerPrefs と同じ。
/// WebGL では localStorage に決まった名前で保存する(PlayerPrefs の保存先はページの URL で変わり、公開版の更新で消えて見えるため)。
/// それ以外は PlayerPrefs のまま。
/// </summary>
public static class SaveStore
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern IntPtr DRSave_Get(string k);
    [DllImport("__Internal")] static extern void DRSave_Free(IntPtr p);
    [DllImport("__Internal")] static extern int DRSave_Set(string k, string v);
    [DllImport("__Internal")] static extern void DRSave_Del(string k);

    static string Read(string k)
    {
        IntPtr p = DRSave_Get(k);
        if (p == IntPtr.Zero) return null;
        string s = Marshal.PtrToStringUTF8(p);
        DRSave_Free(p);
        return s;
    }
    static bool Write(string k, string v) => DRSave_Set(k, v ?? "") == 1;

    public static bool HasKey(string k) => Read(k) != null;
    public static string GetString(string k, string def = "") => Read(k) ?? def;
    public static void SetString(string k, string v) { if (!Write(k, v)) LastWriteFailed = true; }
    public static void DeleteKey(string k) => DRSave_Del(k);
    public static void Save() { }
#else
    public static bool HasKey(string k) => PlayerPrefs.HasKey(k);
    public static string GetString(string k, string def = "") => PlayerPrefs.GetString(k, def);
    public static void SetString(string k, string v) => PlayerPrefs.SetString(k, v);
    public static void DeleteKey(string k) => PlayerPrefs.DeleteKey(k);
    public static void Save() => PlayerPrefs.Save();
#endif
    /// <summary>容量不足などで書けなかった事があれば true(セーブ画面で知らせるため)。</summary>
    public static bool LastWriteFailed { get; set; }

    // 数は文字列で持つ(以前の PlayerPrefs の整数は読めないが、消えるのは設定だけ)
    public static int GetInt(string k, int def = 0) => int.TryParse(GetString(k, ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : def;
    public static void SetInt(string k, int v) => SetString(k, v.ToString(CultureInfo.InvariantCulture));
}
