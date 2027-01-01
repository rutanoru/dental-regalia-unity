// 叡智の問い(戦闘中の クイズ)の 問題と 成績。
//  問題: TK data/qb.js(オリジナル 5,013問)+ kako/k110〜k119.js(国試過去問 1,906問)= Resources/BattleQuiz/quiz.txt
//        (Tools/export/quiz_bank.js で 作る。並びも TK と 同じ)と、序章の「こどもの問い」(kinri_story.js 564 KQ → kid.json)
//  出し方: state.js 118-136 battlePool / pickQuestion(まちがえた問題を 3割で 優先、直近40問は 避ける)
//  成績: state.js 102-113 REC / RLOG(セーブとは 別。PlayerPrefs の DR_QREC)
//  大きいので、起動では 読まない。町などに 入ってから 少しずつ 読む(Warm)か、最初に 要る 時に 読む(成績だけ 見る 時は 読まない)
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
        /// <summary>OPT.quiz(std=雑魚は 最初だけ・ボスは 毎ターン / turn / half / boss / off)。TK の 初期値は std</summary>
        public static string Mode
        {
            get => SaveStore.GetString("DR_OPT_QUIZ", "std");
            set { SaveStore.SetString("DR_OPT_QUIZ", value); SaveStore.Save(); }
        }
        /// <summary>OPT.pool(all / kako / orig)</summary>
        public static string Pool
        {
            get => SaveStore.GetString("DR_OPT_QPOOL", "all");
            set { SaveStore.SetString("DR_OPT_QPOOL", value); SaveStore.Save(); }
        }
        /// <summary>OPT.timer(秒。0 で なし)</summary>
        public static int Timer
        {
            get => SaveStore.GetInt("DR_OPT_QTIMER", 0);
            set { SaveStore.SetInt("DR_OPT_QTIMER", value); SaveStore.Save(); }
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
        /// <summary>欄は \x1f、問題は \x1e で 区切った UTF-8(JSON より 速く、途中の ごみも 少ない)。</summary>
        static IEnumerator<bool> ParseBank(TextAsset ta, List<QuizQuestion> l)
        {
            var b = ta.GetData<byte>(); int n = b.Length, st = 0; var utf = System.Text.Encoding.UTF8; var f = new List<string>(16); var same = new Dictionary<string, string>();
            string Same(string x) { if (same.TryGetValue(x, out var y)) return y; same[x] = x; return x; }
            while (st <= n)
            {
                st = ReadRow(b.AsReadOnlySpan(), st, utf, f);
                var a = f[6].Split(','); var q = new QuizQuestion { id = f[0], s = Same(f[1]), t = Same(f[2]), q = f[3], e = f[4], r = Same(f[5]), a = new int[a.Length], c = new string[f.Count - 7] };
                for (int k = 0; k < a.Length; k++) q.a[k] = int.Parse(a[k], System.Globalization.CultureInfo.InvariantCulture);
                f.CopyTo(7, q.c, 0, q.c.Length); l.Add(q);
                yield return true;
            }
            Resources.UnloadAsset(ta);
        }
        /// <summary>1問 分の 欄を f へ。次の 問題の 始まりを 返す</summary>
        static int ReadRow(ReadOnlySpan<byte> b, int st, System.Text.Encoding utf, List<string> f)
        {
            f.Clear();
            for (int i = st; ; i++)
            {
                if (i < b.Length && b[i] != 0x1f && b[i] != 0x1e) continue;
                f.Add(utf.GetString(b.Slice(st, i - st))); st = i + 1;
                if (i >= b.Length || b[i] == 0x1e) return st;
            }
        }
        const string BankPath = "BattleQuiz/quiz";
        static IEnumerator<bool> parse; static List<QuizQuestion> part; static bool warming;
        static void BeginParse(TextAsset ta)
        {
            part = new List<QuizQuestion>(7000);
            if (ta == null) Debug.LogError("[Battle] 問題が ない: Resources/" + BankPath); else parse = ParseBank(ta, part);
        }
        /// <summary>問題を 少しずつ(1コマ 2ms)先に 読む。最初の 問いで 画面が 止まらない ように、町や 迷宮に 入って しばらく してから 始める。
        /// 途中で 問題が 要れば、Ensure が 残りを その場で 読み切る。</summary>
        public static System.Collections.IEnumerator Warm()
        {
            if (all != null || warming) yield break;
            warming = true;
            try
            {
                yield return new WaitForSecondsRealtime(3f);
                if (all != null) yield break;
                if (part == null) { var rq = Resources.LoadAsync<TextAsset>(BankPath); yield return rq; if (all != null) yield break; if (part == null) BeginParse(rq.asset as TextAsset); }
                var sw = new System.Diagnostics.Stopwatch();
                while (all == null)
                {
                    sw.Restart(); bool more = true;
                    while (all == null && (more = parse != null && parse.MoveNext()) && sw.Elapsed.TotalMilliseconds < 2) { }
                    if (!more) break;
                    yield return null;
                }
                if (all == null) Ensure();
            }
            finally { warming = false; }
        }
        static void Ensure()
        {
            if (all != null) return;
            if (part == null) BeginParse(Resources.Load<TextAsset>(BankPath));
            while (parse != null && parse.MoveNext()) { }
            all = part; part = null; parse = null;
            kid = LoadList("BattleQuiz/kid");
            index = new Dictionary<string, QuizQuestion>();
            foreach (var q in all) index[q.id] = q;
            EnsureRec();
        }
        static void EnsureRec() { if (recFile == null) LoadRec(); }

        /// <summary>state.js 98 isKako(^K\d+-)</summary>
        public static bool IsKako(QuizQuestion q)
        {
            var s = q.id; if (s == null || s.Length < 3 || s[0] != 'K') return false;
            int i = 1; while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
            return i > 1 && i < s.Length && s[i] == '-';
        }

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
            try { recFile = JsonConvert.DeserializeObject<RecFile>(SaveStore.GetString(RecKey, "")); } catch { recFile = null; }
            if (recFile == null) recFile = new RecFile();
            if (recFile.rec == null) recFile.rec = new Dictionary<string, int[]>();
            if (recFile.days == null) recFile.days = new Dictionary<string, int>();
        }
        /// <summary>state.js 104 recAnswer(こどもの問いは 記録しない)</summary>
        public static void RecAnswer(QuizQuestion q, bool ok)
        {
            EnsureRec();
            if (q == null || (q.id != null && q.id.StartsWith("KID-"))) return;
            if (!recFile.rec.TryGetValue(q.id, out var r) || r == null || r.Length < 3) r = new int[3];
            if (ok) r[0]++; else r[1]++; r[2] = ok ? 1 : 0; recFile.rec[q.id] = r;
            recFile.n++; if (ok) recFile.c++;
            var d = DateTime.Now; var key = $"{d.Year}-{d.Month}-{d.Day}"; recFile.days.TryGetValue(key, out var x); recFile.days[key] = x + 1;
            SaveStore.SetString(RecKey, JsonConvert.SerializeObject(recFile)); SaveStore.Save();
        }
        /// <summary>state.js 113 wrongIds</summary>
        public static List<string> WrongIds() { Ensure(); return recFile.rec.Where(kv => kv.Value != null && kv.Value.Length >= 3 && kv.Value[2] == 0 && index.ContainsKey(kv.Key)).Select(kv => kv.Key).ToList(); }
        public static int Answered { get { EnsureRec(); return recFile.n; } }
        public static int Correct { get { EnsureRec(); return recFile.c; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { RECENT.Clear(); KID_LAST.Clear(); recFile = null; all = null; kid = null; index = null; parse = null; part = null; warming = false; }
    }
}
