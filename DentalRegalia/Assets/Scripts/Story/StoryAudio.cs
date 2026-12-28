// 台本の 音(TK の bgm / me / se)。曲は AudioDirector.Override、台本が 終われば 自動(null)に 戻す。
using UnityEngine;

namespace DentalRegalia.Story
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class StoryAudio
    {
        static string s_bgm;   // 台本が 決めた 曲(null=決めていない / ""=無音)
        /// <summary>直前に 決めた 曲・鳴らした 音(試験・確認用)。</summary>
        public static string LastBgm, LastMe, LastSe, LastBgs, LastLullaby;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_bgm = null; LastBgm = LastMe = LastSe = LastBgs = LastLullaby = null; }

        /// <summary>TK core.js:68 bgm(name):name が 無ければ 無音。</summary>
        public static void Bgm(string n)
        {
            s_bgm = n ?? ""; LastBgm = s_bgm;
            AudioDirector.Override(s_bgm);
        }

        /// <summary>TK core.js:135 me(name)。TK の 名前を この作品の 短い曲へ。</summary>
        public static void Me(string n)
        {
            if (string.IsNullOrEmpty(n)) return;
            string m = n == "Fanfare1" ? "fanfare" : n.ToLowerInvariant();
            LastMe = m;
            if (Application.isPlaying) AudioDirector.PlayMe(m);
        }

        /// <summary>TK core.js:124 se(name)。名前は 同じ。</summary>
        public static void Se(string n)
        {
            if (string.IsNullOrEmpty(n)) return;
            LastSe = n;
            if (Application.isPlaying) Sfx.Play(n);
        }

        /// <summary>場面の 環境音(TK bgs(name))。名前が 無ければ 無音。</summary>
        public static void Bgs(string n)
        {
            LastBgs = n ?? "";
            AudioDirector.OverrideBgs(LastBgs);
        }

        /// <summary>王家の 子守歌(TK nakama.js lullaby(mode, {reps, from, wait, back}))。</summary>
        public static void Lullaby(Newtonsoft.Json.Linq.JToken o)
        {
            LastLullaby = (string)o["mode"];
            if (Application.isPlaying) AudioDirector.Lullaby(LastLullaby, (int?)o["reps"] ?? 1, (float?)o["from"] ?? 0f, (float?)o["wait"] ?? -1f, (bool?)o["back"] ?? true);
        }

        /// <summary>戦闘中は 戦闘の 曲(自動)。戻ったら 台本の 曲に。</summary>
        public static void BeforeBattle() => AudioDirector.Override(null);
        public static void AfterBattle() { if (s_bgm != null) AudioDirector.Override(s_bgm); }

        /// <summary>台本の 終わり:自動に 戻す。</summary>
        public static void End() { s_bgm = null; AudioDirector.Override(null); }
    }
}
