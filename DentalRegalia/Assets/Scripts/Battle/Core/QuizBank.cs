// 叡智の問い(戦闘中の クイズ)の 問題と 成績。
//  問題: TK data/qb.js の QB(Resources/BattleQuiz/qb.json)と、序章の「こどもの問い」(kinri_story.js 564 KQ → kid.json)
//  出し方: state.js 118-136 battlePool / pickQuestion(まちがえた問題を 3割で 優先、直近40問は 避ける)
//  成績: state.js 102-113 REC / RLOG(セーブとは 別。PlayerPrefs の DR_QREC)
//  ※ TK の kako/*.js(国試過去問 第110〜119回)は 配信フォルダに 無く TK でも 読まれていないので、ここにも 無い。
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.Battle
{
    public sealed class QuizQuestion
    {
        public string id, s, t, q, e, r;
        public string[] c;
        public int[] a;
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class QuizBank
    {
        /// <summary>OPT.quiz(turn / half / boss / off)。TK の 初期値は turn</summary>
        public static string Mode
        {
            get => PlayerPrefs.GetString("DR_OPT_QUIZ", "turn");
            set { PlayerPrefs.SetString("DR_OPT_QUIZ", value); PlayerPrefs.Save(); }
        }
        /// <summary>OPT.pool(all / kako / orig)</summary>
        public static string Pool
        {
            get => PlayerPrefs.GetString("DR_OPT_QPOOL", "all");
            set { PlayerPrefs.SetString("DR_OPT_QPOOL", value); PlayerPrefs.Save(); }
        }
        /// <summary>OPT.timer(秒。0 で なし)</summary>
        public static int Timer
        {
            get => PlayerPrefs.GetInt("DR_OPT_QTIMER", 0);
            set { PlayerPrefs.SetInt("DR_OPT_QTIMER", value); PlayerPrefs.Save(); }
        }
        /// <summary>OPT.subj(出題する科目。空なら 全部)</summary>
        public static List<string> Subjects = new List<string>();

        static List<QuizQuestion> all, kid;
        static Dictionary<string, QuizQuestion> index;
        public static IReadOnlyList<QuizQuestion> All { get { Ensure(); return all; } }
        public static IReadOnlyList<QuizQuestion> Kid { get { Ensure(); return kid; } }

        static List<QuizQuestion> LoadList(string path)
        {
            var ta = Resources.Load<TextAsset>(path);
            if (ta == null) { Debug.LogWarning("[Battle] 問題が ない: Resources/" + path); return new List<QuizQuestion>(); }
            var o = JObject.Parse(ta.text);
            return ((JArray)o["QB"]).ToObject<List<QuizQuestion>>();
        }
        static void Ensure()
        {
            if (all != null) return;
            all = LoadList("BattleQuiz/qb");
            kid = LoadList("BattleQuiz/kid");
            index = new Dictionary<string, QuizQuestion>();
            foreach (var q in all) index[q.id] = q;
            LoadRec();
        }

        public static bool IsKako(QuizQuestion q) => System.Text.RegularExpressions.Regex.IsMatch(q.id ?? "", @"^K\d+-");

        /// <summary>state.js 118 battlePool</summary>
        public static List<QuizQuestion> BattlePool()
        {
            Ensure();
            IEnumerable<QuizQuestion> pool = all;
            if (Pool == "kako") pool = pool.Where(IsKako);
            else if (Pool == "orig") pool = pool.Where(q => !IsKako(q));
            var l = pool.ToList();
            if (Subjects != null && Subjects.Count > 0) { var p2 = l.Where(q => Subjects.Contains(q.s)).ToList(); if (p2.Count > 0) l = p2; }
            if (l.Count == 0) l = all.ToList();
            return l;
        }

        static readonly List<string> RECENT = new List<string>();
        static readonly List<string> KID_LAST = new List<string>();
        static readonly System.Random rng = new System.Random();
        static T Pick<T>(IList<T> a) => a[rng.Next(a.Count)];

        /// <summary>state.js 126 pickQuestion(序章は kinri_story.js 580 の こどもの問い)</summary>
        public static QuizQuestion PickQuestion(bool kidMode)
        {
            Ensure();
            if (kidMode && kid.Count > 0)
            {
                QuizQuestion k = null;
                for (int t = 0; t < 10; t++) { k = Pick(kid); if (!KID_LAST.Contains(k.id)) break; }
                KID_LAST.Add(k.id); if (KID_LAST.Count > 6) KID_LAST.RemoveAt(0);
                return k;
            }
            var pool = BattlePool();
            if (pool.Count == 0) return null;
            var set = new HashSet<QuizQuestion>(pool);
            var wr = WrongIds().Select(id => index[id]).Where(set.Contains).ToList();
            QuizQuestion q = null;
            for (int tries = 0; tries < 12; tries++)
            {
                q = (wr.Count > 0 && rng.NextDouble() < 0.3) ? Pick(wr) : Pick(pool);
                if (!RECENT.Contains(q.id)) break;
            }
            RECENT.Add(q.id); if (RECENT.Count > 40) RECENT.RemoveAt(0);
            return q;
        }

        /// <summary>quiz.js 13-18:選択肢を 毎回 並べかえる(総括肢は 末尾に 固定)。戻り値は 元の 番号の 並び</summary>
        public static List<int> ShuffledOrder(QuizQuestion q)
        {
            var pin = new System.Text.RegularExpressions.Regex("^(いずれも|上記|以上の|すべて正しい|該当なし)");
            var order = Enumerable.Range(0, q.c.Length).Where(i => !pin.IsMatch(q.c[i])).ToList();
            for (int i = order.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
            for (int i = 0; i < q.c.Length; i++) if (pin.IsMatch(q.c[i])) order.Add(i);
            return order;
        }

        /// <summary>quiz.js 5-10 qTag</summary>
        public static string Tag(QuizQuestion q)
        {
            if (q.id != null && q.id.StartsWith("KID-")) return "序章";
            var m = System.Text.RegularExpressions.Regex.Match(q.id ?? "", @"^K(\d+)-([A-D])(\d+)");
            if (m.Success) return $"第{m.Groups[1].Value}回 {m.Groups[2].Value}問題 {int.Parse(m.Groups[3].Value)}";
            return "オリジナル問題";
        }

        public static bool Judge(QuizQuestion q, ICollection<int> picked) => picked != null && picked.Count == q.a.Length && q.a.All(picked.Contains);

        // ---------------- 成績(REC / RLOG) ----------------
        sealed class RecFile { public Dictionary<string, int[]> rec = new Dictionary<string, int[]>(); public int n, c; public Dictionary<string, int> days = new Dictionary<string, int>(); }
        static RecFile recFile;
        const string RecKey = "DR_QREC";
        static void LoadRec()
        {
            try { recFile = JsonConvert.DeserializeObject<RecFile>(PlayerPrefs.GetString(RecKey, "")); } catch { recFile = null; }
            if (recFile == null) recFile = new RecFile();
            if (recFile.rec == null) recFile.rec = new Dictionary<string, int[]>();
            if (recFile.days == null) recFile.days = new Dictionary<string, int>();
        }
        /// <summary>state.js 104 recAnswer(こどもの問いは 記録しない)</summary>
        public static void RecAnswer(QuizQuestion q, bool ok)
        {
            Ensure();
            if (q == null || (q.id != null && q.id.StartsWith("KID-"))) return;
            if (!recFile.rec.TryGetValue(q.id, out var r) || r == null || r.Length < 3) r = new int[3];
            if (ok) r[0]++; else r[1]++; r[2] = ok ? 1 : 0; recFile.rec[q.id] = r;
            recFile.n++; if (ok) recFile.c++;
            var d = DateTime.Now; var key = $"{d.Year}-{d.Month}-{d.Day}"; recFile.days.TryGetValue(key, out var x); recFile.days[key] = x + 1;
            PlayerPrefs.SetString(RecKey, JsonConvert.SerializeObject(recFile)); PlayerPrefs.Save();
        }
        /// <summary>state.js 113 wrongIds</summary>
        public static List<string> WrongIds() { Ensure(); return recFile.rec.Where(kv => kv.Value != null && kv.Value.Length >= 3 && kv.Value[2] == 0 && index.ContainsKey(kv.Key)).Select(kv => kv.Key).ToList(); }
        public static int Answered { get { Ensure(); return recFile.n; } }
        public static int Correct { get { Ensure(); return recFile.c; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { RECENT.Clear(); KID_LAST.Clear(); recFile = null; all = null; kid = null; index = null; }
    }
}
