// 台本(操作の 列)を 順に 実行する。TK の say/narrate/ask/setStep/joinParty… を Unity の UI・PartyStore・World へ つなぐ。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DentalRegalia.Battle;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DentalRegalia.Story
{
    /// <summary>画面・戦闘・移動の 受け持ち(本番は UI/World/Battle、試験では すぐ終わる 代わり)。</summary>
    public interface IStoryStage
    {
        IEnumerator Say(string[] pages);
        IEnumerator Narrate(string text);
        /// <summary>選んだ 番号を r[0] に。cancelIndex&lt;0 なら 取消 不可。</summary>
        IEnumerator Ask(string question, string[] options, int cancelIndex, int[] r);
        IEnumerator Curtain(bool on);
        IEnumerator Transfer(string map, int x, int y, string dir);
        /// <summary>戦闘。勝てば r[0]=true。負けた ときは GameFlow が 立て直す(台本は そこで 打ち切り)。</summary>
        IEnumerator Battle(EncounterRequest req, bool[] r);
        void Save();
    }

    /// <summary>
    /// 舞台に 人物を 立たせる 口(TK の actor/walk/faceTo/exitActor/emote。World が 実装する)。
    /// 台本の 操作 actor / move / face / exit / emote / heroAt / heroHide を そのまま 渡す。実装の 無い 舞台では 読み飛ばす。
    /// </summary>
    public interface IStoryActorStage
    {
        IEnumerator Act(JToken op);
        /// <summary>台本の 仮の 時計(TK の 経過 ms、op の at)に 合わせて 待つ(早送り・同期実行では 待たない)。</summary>
        IEnumerator Wait(float sec);
    }

    /// <summary>本番の 舞台(DialogueService / ChoiceService / StoryScreen / World / GameFlow.StartBattle)。</summary>
    public sealed class LiveStage : IStoryStage
    {
        public IEnumerator Say(string[] pages)
        {
            bool done = false; DialogueService.Show(pages, () => done = true);
            while (!done) yield return null;
        }
        public IEnumerator Narrate(string text)
        {
            bool done = false; DialogueService.Narrate(text, () => done = true);
            while (!done) yield return null;
        }
        public IEnumerator Ask(string q, string[] opts, int cancelIndex, int[] r)
        {
            bool done = false; int pick = 0;
            ChoiceService.Ask(UIData.Fmt(q), opts.Select(UIData.Fmt).ToArray(), i => { pick = i; done = true; }, cancelIndex, cancelIndex >= 0);
            while (!done) yield return null;
            r[0] = pick;
        }
        bool m_curtain;
        public IEnumerator Curtain(bool on)
        {
            if (on == m_curtain) yield break;
            m_curtain = on; bool done = false;
            if (on) StoryScreen.Show("", () => done = true, null, true);
            else StoryScreen.Hide(() => done = true);
            float t = 0; while (!done && t < 3f) { t += Time.unscaledDeltaTime; yield return null; }
        }
        public IEnumerator Transfer(string map, int x, int y, string dir)
        {
            bool ok = StoryWorldBridge.Transfer(map, x, y, dir);
            if (!ok) yield break;
            // World が 新しい マップを 読み終えるまで 待つ(最大 6 秒)
            float t = 0;
            while (t < 6f && (StoryWorldBridge.CurrentMapId != map || GameFlow.IsTransitioning)) { t += Time.unscaledDeltaTime; yield return null; }
            yield return null; yield return null;
        }
        public IEnumerator Battle(EncounterRequest req, bool[] r)
        {
            yield return Curtain(false);
            StoryWorldBridge.RecordPosition();
            PartyStore.Commit();
            GameFlow.StartBattle(req);
            // Battle シーンへ 行って、World へ 戻るまで(CoreRunner の 上で 動いているので シーンを またげる)
            float t = 0;
            while (t < 2f && SceneManager.GetActiveScene().name != GameFlow.BattleScene) { t += Time.unscaledDeltaTime; yield return null; }
            // 勝敗は EndBattle で 入り、World の AfterBattle が 読んだあと 消すので、見えた ときに 控える
            var outcome = BattleOutcome.None;
            while (GameFlow.PendingEncounter != null || GameFlow.IsTransitioning || SceneManager.GetActiveScene().name != GameFlow.WorldScene)
            { if (GameFlow.LastBattleOutcome != BattleOutcome.None) outcome = GameFlow.LastBattleOutcome; yield return null; }
            if (GameFlow.LastBattleOutcome != BattleOutcome.None) outcome = GameFlow.LastBattleOutcome;
            t = 0; while (t < 5f && !StoryWorldBridge.WorldReady) { if (GameFlow.LastBattleOutcome != BattleOutcome.None) outcome = GameFlow.LastBattleOutcome; t += Time.unscaledDeltaTime; yield return null; }
            if (GameFlow.LastBattleOutcome != BattleOutcome.None) outcome = GameFlow.LastBattleOutcome;
            yield return null; yield return null;
            r[0] = outcome == BattleOutcome.Win; if (r.Length > 1) r[1] = outcome == BattleOutcome.Escape;
        }
        public void Save()
        {
            if (StoryRecall.On) return;   // 回想の あいだは 箱に 残さない(TK S.flags._rec)
            StoryWorldBridge.RecordPosition();
            PartyStore.Commit();
            GameFlow.Save();
        }
    }

    /// <summary>試験用:文は 記録だけ、選択は 決めた 順(無ければ 0)、戦闘は 勝ち、移動は 位置だけ。</summary>
    public sealed class HeadlessStage : IStoryStage
    {
        public readonly List<string> Log = new List<string>();
        public Queue<int> Answers = new Queue<int>();
        /// <summary>つぎの 逃げられる 戦いで 逃げる 回数。</summary>
        public int Flee;
        public int Saves;
        public readonly List<EncounterRequest> Battles = new List<EncounterRequest>();
        public IEnumerator Say(string[] pages) { foreach (var p in pages) Log.Add("say: " + p); yield break; }
        public IEnumerator Narrate(string text) { Log.Add("narr: " + text); yield break; }
        public IEnumerator Ask(string q, string[] opts, int cancelIndex, int[] r) { r[0] = Answers.Count > 0 ? Answers.Dequeue() : 0; Log.Add("ask: " + q + " → " + opts[Mathf.Clamp(r[0], 0, opts.Length - 1)]); yield break; }
        public IEnumerator Curtain(bool on) { yield break; }
        public IEnumerator Transfer(string map, int x, int y, string dir) { StoryWorldBridge.Transfer(map, x, y, dir); Log.Add($"map: {map} {x},{y}"); yield break; }
        public IEnumerator Battle(EncounterRequest req, bool[] r) { Battles.Add(req); Log.Add("battle: " + req.troopId + " " + string.Join(",", req.enemies)); r[0] = true; if (Flee > 0 && req.canEscape && r.Length > 1) { Flee--; r[0] = false; r[1] = true; } yield break; }
        public void Save() { PartyStore.Commit(); Saves++; }
    }

    /// <summary>台本の 実行。1度に 1本(IsRunning の 間は 次を 始めない)。</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class StoryRunner
    {
        public static IStoryStage Stage = new LiveStage();
        /// <summary>試験用:Start/StartOps を その場で 最後まで 回す(CoreRunner を 使わない。HeadlessStage と 組で)。</summary>
        public static bool RunSync;
        public static bool IsRunning { get; private set; }
        public static string CurrentScript { get; private set; }
        /// <summary>直前に 実行した 台本(試験・確認用)。</summary>
        public static string LastScript { get; private set; }
        public static event Action<string> ScriptFinished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_at0.Clear(); SkipPre = false; CurBoss = -1; Stage = new LiveStage(); RunSync = false; IsRunning = false; CurrentScript = null; LastScript = null; ScriptFinished = null; s_aborted = false; s_curtain = false; s_fade = false; s_pic = false; LastArt = null; }

        static bool s_heroSpr, s_aborted, s_curtain, s_fade, s_pic;

        /// <summary>台本 id を 実行(CoreRunner の 上で)。onDone は 終わった とき(負けて 打ち切りでも)。</summary>
        public static bool Start(string scriptId, Action onDone = null, int skipUntilBattle = 0)
        {
            var ops = StoryData.Script(scriptId);
            if (ops == null || IsRunning) return false;
            Go(RunRoutine(scriptId, ops, onDone, skipUntilBattle));
            return true;
        }

        /// <summary>問いを 出して から 台本を 始める(next が null なら 何も せずに 終わる)。ボスへ 挑む 前の 問い。</summary>
        public static bool StartAsk(IEnumerator ask, Func<string> next)
        {
            if (ask == null || IsRunning) return false;
            Go(AskRoutine(ask, next)); return true;
        }
        static IEnumerator AskRoutine(IEnumerator ask, Func<string> next)
        {
            IsRunning = true; CurrentScript = "ask"; s_aborted = false;
            yield return ask;
            IsRunning = false; CurrentScript = null;
            var id = next();
            if (id != null) { if (!Start(id)) SkipPre = false; yield break; }
            StoryAudio.End(); LastScript = "ask";
            try { ScriptFinished?.Invoke("ask"); } catch (Exception e) { Debug.LogException(e); }
        }
        /// <summary>前口上を 飛ばす(最初の 戦いまで 文を 出さない。人の 動きは そのまま。TK nakama.js:10296 skipPre)。</summary>
        internal static bool SkipPre;
        /// <summary>いま 挑んで いる 本編の ボス(0〜9。TK curBoss)。戦いが 始まると「一度 挑んだ」と 覚える。</summary>
        internal static int CurBoss = -1;

        /// <summary>その場で 組んだ 操作列を 実行(通行止めの 文・出口の 問いなど)。</summary>
        public static bool StartOps(string id, JArray ops, Action onDone = null)
        {
            if (ops == null || IsRunning) return false;
            Go(RunRoutine(id, ops, onDone, 0));
            return true;
        }

        /// <summary>台本 以外の 流れ(交流の 会話など)を 台本と 同じ 扱いで 動かす(その間 World は 待つ)。</summary>
        public static bool StartRoutine(string id, IEnumerator body, Action onDone = null)
        {
            if (body == null || IsRunning) return false;
            Go(RoutineWrap(id, body, onDone));
            return true;
        }
        static IEnumerator RoutineWrap(string id, IEnumerator body, Action onDone)
        {
            IsRunning = true; CurrentScript = id; s_aborted = false;
            yield return body;
            StoryAudio.End();
            IsRunning = false; LastScript = id; CurrentScript = null;
            try { onDone?.Invoke(); } catch (Exception e) { Debug.LogException(e); }
            try { ScriptFinished?.Invoke(id); } catch (Exception e) { Debug.LogException(e); }
        }

        static void Go(IEnumerator r) { if (RunSync) Drive(r); else CoreRunner.Run(r); }

        /// <summary>試験用:その場で 最後まで 回す(HeadlessStage 向け。待ちが あると 打ち切る)。</summary>
        public static bool RunNow(string scriptId)
        {
            var ops = StoryData.Script(scriptId);
            if (ops == null || IsRunning) return false;
            Drive(RunRoutine(scriptId, ops, null, 0));
            return true;
        }

        /// <summary>入れ子の IEnumerator を 同期で 回す(null の 待ちは そのまま 次へ。上限つき)。</summary>
        public static void Drive(IEnumerator root)
        {
            var st = new Stack<IEnumerator>(); st.Push(root); int guard = 0;
            while (st.Count > 0 && guard++ < 2000000)
            {
                var top = st.Peek();
                if (!top.MoveNext()) { st.Pop(); continue; }
                if (top.Current is IEnumerator inner) st.Push(inner);
            }
        }

        // ---- 台本の 時計(TK を 記録した ときの 仮の 時刻 at。ms)----
        // 各 op の at まで 待つ(人物の 歩き・カメラ・効果が TK と 同じ 間合いで 重なる)。台詞は 読む 間を 3000ms と して 記録したので、
        // 台詞の あとは at + 3000 から 数える(読む 時間は プレイヤーの もの)。選択・戦闘・場所移り・差しこみの 後は 次の at に 合わせ直す
        public const float ReadMs = 3000f, MaxGapMs = 3000f;
        static float s_vt = float.NaN, s_rt;   // s_rt: 時計が s_vt に なった 実際の 時刻(吹き出し など、命令 そのものに かかった 分は 間から 引く)
        static IEnumerator Pace(JToken o)
        {
            var at = o["at"];
            if (at == null || at.Type == JTokenType.Null) yield break;
            float t = (float)at;
            if (float.IsNaN(s_vt)) { s_vt = t; s_rt = Time.time; yield break; }
            float gap = t - s_vt;
            // 記録の 外で 進んだ 時計(はじめの 前置き・別の 台本・長い 遊びの 間)は 待たない
            if (gap > 0f && gap <= MaxGapMs && Stage is IStoryActorStage act) { float rest = gap / 1000f - (Time.time - s_rt); if (rest > 0f) yield return act.Wait(rest); }
            if (t > s_vt) { s_vt = t; s_rt = Time.time; }
        }
        static void Read(JToken o) { var at = o["at"]; if (at != null && at.Type != JTokenType.Null) s_vt = (float)at + ReadMs; else s_vt = float.NaN; s_rt = Time.time; }
        static void Resync() { s_vt = float.NaN; }

        /// <summary>この 台本の 中で 変えた 旗の、台本が 始まった 時の 値。at0 の 付いた case は これで 枝を 選ぶ(記録の 枝は「始まりの 旗」の 違いで 取った もの)。</summary>
        static readonly Dictionary<string, string> s_at0 = new Dictionary<string, string>();
        static IEnumerator RunRoutine(string id, JArray ops, Action onDone, int skipUntilBattle)
        {
            s_at0.Clear();
            IsRunning = true; CurrentScript = id; s_aborted = false; s_fade = false; s_pic = false; s_vt = 0f; s_rt = Time.time;
            if (skipUntilBattle > 0) s_vt = float.NaN;
            IEnumerable<JToken> list = ops;
            if (skipUntilBattle > 0)
            {
                // ボスを 倒した 後から(World が 自分で 戦闘を 起こした とき): n 個目の battle の 次から
                int n = 0, i = 0; for (; i < ops.Count; i++) if ((string)ops[i]["op"] == "battle" && ++n == skipUntilBattle) break;
                list = ops.Skip(i + 1);
            }
            yield return RunOps(list.ToList());
            HideArt(); StoryRecall.End(); StoryState.SoloEnd();
            if (s_heroSpr) { s_heroSpr = false; if (Stage is IStoryActorStage hs) yield return hs.Act(new JObject { ["op"] = "heroSpr", ["sheet"] = null }); }
            if (s_curtain) { s_curtain = false; yield return Stage.Curtain(false); }
            StoryAudio.End(); SkipPre = false; CurBoss = -1;
            IsRunning = false; LastScript = id; CurrentScript = null;
            try { onDone?.Invoke(); } catch (Exception e) { Debug.LogException(e); }
            try { ScriptFinished?.Invoke(id); } catch (Exception e) { Debug.LogException(e); }
        }

        /// <summary>いま 出て いる 挿絵の 鍵(試験・確認用。無ければ null)。</summary>
        public static string LastArt { get; private set; }
        /// <summary>挿絵を 片づける(操作を 返す ときにも。TK nakama.js:10763)。</summary>
        internal static void HideArt() { if (LastArt == null) return; LastArt = null; if (!RunSync && Application.isPlaying) World.SceneArt.Hide(); }

        static string[] Strs(JToken t) => t is JArray a ? a.Select(x => (string)x).ToArray() : new string[0];

        /// <summary>流れて いる 台本の 中で、別の 操作列を 続けて 流す(結末の 景色など)。</summary>
        public static IEnumerator Play(JArray ops) { Resync(); yield return RunOps(ops.ToList()); Resync(); }
        /// <summary>台詞。王妃の 肖像画を 見て いる 間は、絵を 大きく 出す(nakama.js:3584。舞台は 頁ごとに 会話窓を 直に 呼ぶ ので、舞台の 外で 包む)。</summary>
        public static IEnumerator SayPic(string[] pages)
        {
            bool pic = pages != null && pages.Length > 0 && StoryText.IsPortrait(pages[0]) && Application.isPlaying;
            try { if (pic) World.SceneArt.Portrait(true); yield return Stage.Say(pages); }
            finally { if (pic) World.SceneArt.Portrait(false); }
        }
        static IEnumerator RunOps(List<JToken> ops)
        {
            for (int i = 0; i < ops.Count && !s_aborted; i++)
            {
                var o = ops[i]; string op = (string)o["op"];
                { var pe = Pace(o); while (pe.MoveNext()) yield return pe.Current; }   // 待たない ときに 1コマ 使わない
                switch (op)
                {
                    case "say":
                        {
                            var pages = new List<string>();
                            while (i < ops.Count && (string)ops[i]["op"] == "say") { pages.Add(StoryState.NkRename((string)ops[i]["t"])); i++; }
                            i--;
                            var lastSay = ops[i];
                            // kinri_story.js:658 PAYOFF:森の 経験を 足した ガンツの 加入の 頁に 一言
                            if (StoryState.GanzCarryText != null)
                                for (int k = 0; k < pages.Count; k++)
                                    if (pages[k] != null && pages[k].StartsWith("ガンツが 仲間に くわわった!")) { pages[k] += StoryState.GanzCarryText; StoryState.GanzCarryText = null; break; }
                            if (!SkipPre) yield return SayPic(pages.ToArray());
                            Read(lastSay);
                            break;
                        }
                    case "narr":
                        {
                            var pages = new List<string>();
                            while (i < ops.Count && (string)ops[i]["op"] == "narr") { pages.Add(StoryState.NkRename((string)ops[i]["t"])); i++; }
                            i--;
                            var lastNarr = ops[i];
                            if (!SkipPre) yield return Stage.Narrate(string.Join("\f", pages));
                            Read(lastNarr);
                            break;
                        }
                    case "choice":
                        {
                            var opts = Strs(o["opts"]);
                            int ci = o["cancelIdx"] != null ? (int)o["cancelIdx"] : -1;
                            var r = new int[1];
                            yield return Stage.Ask((string)o["q"], opts, ci, r);
                            Read(o);
                            int pick = r[0] < 0 || r[0] >= opts.Length ? 0 : r[0];
                            var br = o["branches"] as JArray;
                            if (br != null && pick < br.Count) yield return RunOps(((JArray)br[pick]).ToList());
                            break;
                        }
                    case "menu":
                        {
                            // TK の while ループ(shinen.js endingNew): 一度目の 文 / 二度目の 文 / exit で 抜ける
                            var opts = Strs(o["opts"]); int exit = (int)o["exit"];
                            var first = (JArray)o["first"]; var rep = (JArray)o["repeat"];
                            var seen = new bool[opts.Length];
                            for (int guard = 0; guard < 64 && !s_aborted; guard++)
                            {
                                var r = new int[1];
                                yield return Stage.Ask((string)o["q"], opts, -1, r);
                                Resync();
                                int c = Mathf.Clamp(r[0], 0, opts.Length - 1);
                                if (c == exit) break;
                                if (seen[c]) yield return RunOps(((JArray)rep[c]).ToList());
                                else { seen[c] = true; yield return RunOps(((JArray)first[c]).ToList()); }
                            }
                            break;
                        }
                    case "fade":
                        {
                            // 黒の 溶暗(a=1)は 幕(StoryScreen)。色つき・薄暗がり(0.7)・時間(ms)は 舞台(World の 画面効果)へも 渡す
                            float a = (float)o["a"];
                            string col = (string)o["col"];
                            bool black = string.IsNullOrEmpty(col) || col == "#000" || col == "#000000";
                            // 舞台が あれば 溶暗は 舞台だけ(TK の fadeTo と 同じ 長さ)。幕も 重ねると 1回ごとに 0.5秒 長く なり、明ける 所も 見えない
                            if (Stage is IStoryActorStage fx) { var fe = fx.Act(o); while (fe != null && fe.MoveNext()) yield return fe.Current; s_rt = Time.time; break; }   // 夜明けの 絵(約 10秒)の 後の 間は 引かない
                            bool on;
                            if (a <= 0.01f) on = false;
                            else if (a >= 0.99f && black) on = true;
                            else break;
                            s_fade = on;
                            bool want = s_fade || s_pic;
                            if (want != s_curtain) { s_curtain = want; yield return Stage.Curtain(want); }
                            break;
                        }
                    case "pic":
                        {
                            s_pic = o["n"] != null && o["n"].Type != JTokenType.Null;
                            bool want = s_fade || s_pic;
                            if (want != s_curtain) { s_curtain = want; yield return Stage.Curtain(want); }
                            break;
                        }
                    case "art":   // 場面の 挿絵(World.SceneArt)。会話窓の 下・地図と 幕の 上
                        LastArt = (string)o["key"];
                        if (!RunSync && Application.isPlaying) World.SceneArt.Show(LastArt);
                        break;
                    case "unart": HideArt(); break;
                    case "roam":   // 途中で 操作を 返す(歩く・調べる)
                        yield return StoryRoam.Run(o, RunOps);
                        Resync();
                        break;
                    case "case":
                        {
                            // 前に どう 答えたか(旗の 値)で 変わる 所。当てはまる 値が 無ければ ops
                            var of = o["of"] as JObject; var cf = (string)o["flag"]; string v = o["at0"] != null && s_at0.TryGetValue(cf, out var v0) ? v0 : StoryState.FlagValue(cf);
                            var sub = of?[v] as JArray ?? (v == "true" ? of?["1"] as JArray : v != "false" ? of?["true"] as JArray : null) ?? o["ops"] as JArray;
                            if (sub != null) yield return RunOps(sub.ToList());
                            break;
                        }
                    case "if":   // いまの 状態で(交流の 段など)
                        {
                            var sub = (StoryText.Cond(o["c"]) ? o["ops"] : o["els"]) as JArray;
                            if (sub != null) yield return RunOps(sub.ToList());
                            break;
                        }
                    case "recall":   // 遊べる 回想「あの夜」:顔ぶれ・持ち物を 控えて 騎士 1人に。終わったら 元に 戻す
                        if ((bool?)o["on"] == true) StoryRecall.Begin(o); else StoryRecall.End();
                        break;
                    case "bgs": StoryAudio.Bgs((string)o["n"]); break;
                    case "lullaby": StoryAudio.Lullaby(o); break;
                    case "run":
                        {
                            // 別の 台本を その場に 差しこむ(はじめからの 選択など)
                            var sub = StoryData.Script((string)o["id"]);
                            Resync();
                            if (sub != null) yield return RunOps(sub.ToList());
                            Resync();
                            break;
                        }
                    case "once":
                        {
                            // 旗が まだなら 立てて 中身を 流す(NKD.reunion の 絆の 手引き)
                            var f = (string)o["flag"];
                            if (!StoryState.Flag(f)) { StoryState.SetFlag(f, true); yield return RunOps(((JArray)o["ops"]).ToList()); }
                            break;
                        }
                    case "kidCarry":
                        {
                            var t = StoryState.TakeKidCarryText();
                            if (t != null) yield return Stage.Say(new[] { t });
                            break;
                        }
                    case "bgm": StoryAudio.Bgm((string)o["n"]); break;
                    case "me": StoryAudio.Me((string)o["n"]); break;
                    case "se": StoryAudio.Se((string)o["n"]); break;
                    case "sideEpilogue":   // sidestory.js:830「それぞれの その後」(サイドストーリーの 結末で 変わる)
                        yield return StorySide.Epilogue();
                        break;
                    case "actor": case "move": case "face": case "exit": case "emote": case "heroAt": case "heroHide":
                    case "place": case "alpha": case "spr": case "fol": case "evSpr": case "stage":
                    case "cam": case "camTint": case "camScript": case "flash": case "shake": case "evs": case "see": case "heroSpr": case "view": case "prop":
                        if (op == "heroSpr") s_heroSpr = o["sheet"] != null && o["sheet"].Type != JTokenType.Null;
                        if (Stage is IStoryActorStage act) { var ae = act.Act(o); while (ae != null && ae.MoveNext()) yield return ae.Current; }   // すぐ 終わる 命令は 1コマも 待たない(人を 大勢 並べる 所)
                        break;
                    case "map":
                        yield return Stage.Transfer((string)o["id"], (int)o["x"], (int)o["y"], (string)o["dir"]);
                        Resync();
                        break;
                    case "battle":
                        {
                            var req = new EncounterRequest
                            {
                                troopId = (string)o["troopId"] ?? "",
                                isBoss = (bool?)o["boss"] ?? false,
                                canEscape = o["esc"] != null,
                                enemies = Strs(o["enemies"]),
                                bgm = (string)o["bgm"] ?? "",
                            };
                            if (s_curtain) { s_curtain = false; s_fade = false; s_pic = false; }
                            HideArt();
                            SkipPre = false; if (req.isBoss && CurBoss >= 0) StoryState.MarkBossSeen(CurBoss);
                            // soft: 負けても 物語が 続く 戦い(回想)。soft 回まで やり直し、それでも だめなら そのまま 先へ
                            int soft = (int?)o["soft"] ?? 0;
                            for (int k = 0; ; k++)
                            {
                                var r = new bool[2];   // [勝った, 逃げた]
                                StoryAudio.BeforeBattle();
                                yield return Stage.Battle(req, r);
                                Resync();
                                StoryAudio.AfterBattle();
                                if (r[0]) break;
                                if (r[1])
                                {
                                    // 逃げた とき(TK battle の 'escape'):"win" は 勝ったのと 同じ、操作の 列は それを 流して 終わる
                                    if (o["esc"] is JArray ea) { yield return RunOps(ea.ToList()); s_aborted = true; yield break; }
                                    break;
                                }
                                if (soft == 0) { s_aborted = true; yield break; }
                                PartyStore.HealAll();
                                if (k + 1 >= soft) break;
                                if (o["softSay"] is JArray ss) yield return Stage.Say(Strs(ss));
                            }
                            break;
                        }
                    default:
                        if (op == "flag" && (string)o["k"] is string fk && !s_at0.ContainsKey(fk)) s_at0[fk] = StoryState.FlagValue(fk);
                        StoryState.Apply(o);
                        if (op == "save") Stage.Save();
                        break;
                }
            }
        }
    }
}
