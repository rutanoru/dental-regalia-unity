// 戦闘画面を Play で 通して、窓ごとに 絵を 撮る 検査(試験では ない)。
//   Play 中に: DentalRegalia.Battle.EditorTools.BattlePlayProbe.Start("/tmp/出力", "pc", "mob")   大きさ pc / land / port、筋書き mob / boss / lose / duel
//   Status が "DONE" になるまで 待つ。Log に 見つけた ことが 残る。
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace DentalRegalia.Battle.EditorTools
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class BattlePlayProbe
    {
        public static string Status = "", Dir = "", Tag = "";
        public static readonly List<string> Log = new List<string>();
        sealed class Runner : MonoBehaviour { }
        static Runner s_run; static int s_n;

        public static string Start(string dir, string size, string scene)
        {
            Dir = dir; Tag = scene + "_" + size; Status = "RUN"; Log.Clear(); s_n = 0; Directory.CreateDirectory(dir);
            var (w, h, dpr, touch) = size == "port" ? (780, 1688, 2f, 1) : size == "land" ? (1688, 780, 2f, 1) : (1366, 768, 1f, -1);
            PlayModeWindow.SetCustomRenderingResolution((uint)w, (uint)h, "probe"); UILayout.TestDpr = dpr; UILayout.TestTouch = touch;
            if (s_run != null) UnityEngine.Object.Destroy(s_run.gameObject);
            s_run = new GameObject("BattlePlayProbe").AddComponent<Runner>(); UnityEngine.Object.DontDestroyOnLoad(s_run.gameObject);
            s_run.StartCoroutine(Guard(Main(scene)));
            return Tag;
        }
        static IEnumerator Guard(IEnumerator co)
        {
            var st = new Stack<IEnumerator>(); st.Push(co);
            while (st.Count > 0)
            {
                bool more; try { more = st.Peek().MoveNext(); } catch (Exception e) { Log.Add("例外 " + e); Status = "DONE"; yield break; }
                if (!more) { st.Pop(); if (st.Count == 0) Log.Add($"窓の 照合 {Checked} 回 / 違い {Wrong}"); continue; }
                if (st.Peek().Current is IEnumerator inner) { st.Push(inner); continue; }
                yield return st.Peek().Current;
            }
            Status = "DONE";
        }

        static BattleView V => BattleView.Current;
        static BattleHud H => BattleHud.Current;
        static IEnumerator Until(Func<bool> f, float sec, string what)
        {
            float t = 0; while (!f()) { t += Time.unscaledDeltaTime; if (t > sec) { Log.Add("時間切れ: " + what + " / 一覧 " + (H != null && H.OpenList != null) + " 問い " + (V != null && V.Quiz != null && V.Quiz.IsOpen)); yield break; } yield return null; }
        }
        static IEnumerator Shot(string name, float wait = 0.25f)
        {
            yield return new WaitForSecondsRealtime(wait); bool gfx = SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null; if (gfx) yield return new WaitForEndOfFrame(); s_n++; Log.Add("- " + name);
            if (gfx) { var t = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes($"{Dir}/{Tag}_{s_n:00}_{name}.png", t.EncodeToPNG()); UnityEngine.Object.Destroy(t); }
            Canvas.ForceUpdateCanvases();
            foreach (var x in UnityEngine.Object.FindObjectsByType<TextMeshProUGUI>()) if (x.isActiveAndEnabled && x.text.Length > 0)
            {
                var r = x.rectTransform.rect; var b = x.textBounds.size; bool cut = x.isTextTruncated || b.y > r.height + 7 || (b.x > r.width + 3 && x.textWrappingMode == TextWrappingModes.NoWrap);
                if (cut) Log.Add($"  {name}: はみ出し「{x.text.Substring(0, Mathf.Min(24, x.text.Length)).Replace("\n", "/")}」 {x.transform.parent.name}/{x.name} 字 {b.x:0}x{b.y:0} 枠 {r.width:0}x{r.height:0}");
            }
        }
        /// <summary>演出中の 味方の 窓が、出来事の 運んだ HP / MP と いつも 同じか(先の 値が 見えて いないか)</summary>
        public static int Checked, Wrong;
        static void Watch()
        {
            Checked = Wrong = 0; int[] hp = null, mp = null; var v = V;
            v.OnCommandRequest += _ => hp = null;
            v.OnEvent += ev =>
            {
                if (hp != null)
                {
                    var ms = (IList)typeof(BattleHud).GetField("m_members", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(H);
                    for (int i = 0; i < hp.Length && i < ms.Count; i++)
                    {
                        var d = (HudMember)ms[i].GetType().GetField("data").GetValue(ms[i]); Checked++;
                        if (d.hp != hp[i] || d.mp != mp[i]) { if (Wrong++ < 5) Log.Add($"  先の値: {d.name} 窓 {d.hp}/{d.mp} 正 {hp[i]}/{mp[i]} ({ev.Kind})"); }
                    }
                }
                if (ev.Kind == BattleEventKind.Swap) hp = null;
                else if (ev.Kind == BattleEventKind.Refresh) { hp = (int[])ev.PartyHp.Clone(); mp = (int[])ev.PartyMp.Clone(); }
                else if (hp != null && ev.Member != null && (ev.Kind == BattleEventKind.ActorHit || ev.Kind == BattleEventKind.ActorHealed || ev.Kind == BattleEventKind.ActorDown || ev.Kind == BattleEventKind.ActorRevived || ev.Kind == BattleEventKind.LevelUp))
                { int i = v.Shown.IndexOf(ev.Member); if (i >= 0 && i < hp.Length) { hp[i] = ev.HpAfter; mp[i] = ev.MpAfter; } }
            };
        }
        static bool ListOpen => H != null && H.OpenList != null && H.OpenList.IsOpen;
        static bool TipOpen => ListOpen && H.OpenList.Count == 1 && GameObject.Find("Tip") != null;
        /// <summary>一覧が 出るまで。途中の 手引き・問いは 撮って 通す</summary>
        static IEnumerator Menu(string what, bool shots = true)
        {
            float t = 0;
            while (true)
            {
                if (V != null && V.Quiz != null && V.Quiz.IsOpen)
                {
                    if (shots) yield return Shot("quiz", 0.5f);
                    V.Quiz.AutoAnswer(true, true); if (shots) yield return Shot("quiz_ans", 0.15f);
                    yield return Until(() => !V.Quiz.IsOpen, 8, "問いが 閉じる"); continue;
                }
                if (TipOpen) { if (shots) yield return Shot("tip"); H.OpenList.ForceFinish(0); yield return null; yield return null; continue; }
                if (ListOpen || GameFlow.LastBattleOutcome != BattleOutcome.None) yield break;
                t += Time.unscaledDeltaTime; if (t > 40) { Log.Add("時間切れ: " + what + " result " + V?.System?.Result); yield break; }
                yield return null;
            }
        }
        static IEnumerator Choose(int i) { if (ListOpen) H.OpenList.ForceFinish(i); yield return null; yield return null; }

        static void Party(int lv, bool manual, params string[] ids)
        {
            var p = PartyStore.Current; foreach (var id in ids) if (!p.Has(id)) p.AddMember(id, lv);
            foreach (var m in p.Members) { while (m.Lv < lv) p.GainExp(m, 5000); p.SetTac(m.Id, manual ? "man" : "bal"); }
            foreach (var x in new[] { "gum", "xylitol", "floss" }) if (p.D.Items.ContainsKey(x)) p.Items[x] = 5;
            foreach (var kv in p.D.Items.Where(k => k.Value.Kind == "revive" || k.Value.Kind == "mp" || k.Value.Kind == "cure").Take(4)) p.Items[kv.Key] = 3;
            p.HealAll(); PartyStore.Commit();
        }

        static IEnumerator Main(string scene)
        {
            GameFlow.NewGame("アリア", scene == "lose" ? "ronin" : "normal"); yield return new WaitForSecondsRealtime(4);
            var st = GameFlow.State; st.step = 8; st.SetFlag("town:0"); GameOptions.Data.bspd = 2; QuizBank.Mode = "std";
            switch (scene)
            {
                case "mob": Party(13, true, "ganz", "rin", "salt", "nox"); foreach (var m in PartyStore.Current.D.Monsters.Take(200)) PartyStore.Current.Wk.Add(m.Name); GameFlow.StartBattle(new EncounterRequest { troopId = "region4", battleback = "field_4" }); break;
                case "boss": Party(26, true, "ganz", "rin", "salt", "nox"); GameFlow.StartBattle(new EncounterRequest { troopId = "boss4", isBoss = true, canEscape = false }); break;
                case "lose": Party(1, false, "ganz"); GameFlow.StartBattle(new EncounterRequest { troopId = "boss4", isBoss = true, canEscape = false }); break;
                case "duel": Party(20, true); GameFlow.StartBattle(new EncounterRequest { troopId = "s2:duel", isBoss = true, canEscape = false }); break;
            }
            yield return Until(() => V != null && V.IsRunning, 20, "戦闘が 始まる"); Watch(); yield return Shot("start", 1.2f);
            if (scene == "lose")
            {
                V.autoQuizAnswer = 0; yield return Until(() => V.WaitingGameOver || V.System.Result != BattleResult.None && !V.IsRunning, 90, "負ける"); yield return Shot("retry", 1f);
                V.autoRetryAnswer = 0; Log.Add("負け " + V.System.Result); yield break;
            }
            yield return Menu("3択"); yield return Shot("top");
            if (scene == "duel") { for (int t = 0; t < 6 && V != null && V.System.Result == BattleResult.None; t++) { if (t == 0) { yield return Choose(H.OpenList.Count - 1); yield return Shot("noescape"); yield return Menu("3択"); } yield return Turn(t == 0); } yield return Until(() => GameFlow.LastBattleOutcome != BattleOutcome.None, 20, "World へ 返る"); Log.Add("結果 " + GameFlow.LastBattleOutcome + " ターン"); yield break; }
            bool swap = H.OpenList.Count == 4;
            yield return Choose(1); yield return Shot("tactics"); H.CancelAllChoices();   // 作戦は 絵だけ
            V.GetComponent<BattleHudBinder>().SendMessage("HandleRequest", V.PendingRequest); yield return Menu("3択");
            if (swap) { yield return Choose(2); yield return Shot("swap"); yield return Choose(0); yield return Shot("swap2"); yield return Choose(1); yield return new WaitForSecondsRealtime(0.4f); yield return Shot("entrance"); yield return Menu("3択"); yield return Shot("top2"); }
            yield return Turn(true); yield return Menu("2ターン目");
            var bs = V.System; if (scene == "mob") foreach (var e in bs.En) e.Hp = 1;
            for (int t = 0; t < (scene == "boss" ? 4 : 8) && V != null && V.System == bs && bs.Result == BattleResult.None; t++) { yield return Shot("turn" + bs.Turn); yield return Turn(false); if (bs.Result == BattleResult.None) yield return Menu("次の ターン"); }
            if (scene == "boss") yield break;
            float w = 0; while (w < 25 && GameFlow.LastBattleOutcome == BattleOutcome.None) { if (GameObject.Find("LevelCard") != null) { yield return Shot("level", 0.3f); GameObject.Find("LevelCard")?.GetComponent<UnityEngine.EventSystems.IPointerClickHandler>()?.OnPointerClick(null); } w += Time.unscaledDeltaTime; yield return null; }
            Log.Add("結果 " + bs.Result + " / " + GameFlow.LastBattleOutcome + " ターン " + bs.Turn);
        }

        /// <summary>戦う → 1人ずつ。first なら 各窓を 撮る。あとは 攻撃</summary>
        static IEnumerator Turn(bool first)
        {
            var req = V.PendingRequest; yield return Choose(0); yield return Menu("1人目"); int guard = 0; bool did = false;
            while (V != null && req != null && !req.Done && guard++ < 40)
            {
                if (!ListOpen) { yield return Until(() => ListOpen || req.Done || V.Quiz.IsOpen, 5, "命令"); if (req.Done) break; yield return Menu("命令"); }
                if (H.PickingEnemy) { if (first && !did) yield return Shot("enemy"); yield return Choose(0); continue; }
                if (first && !did)
                {
                    did = true; yield return Shot("cmd"); var ops = V.System.CommandsFor(req.Members[0]);
                    for (int k = 1; k < ops.Count; k++) if (ops[k].Type == BattleCommandType.Skill || ops[k].Type == BattleCommandType.Spell || ops[k].Type == BattleCommandType.Item) { yield return Choose(k); yield return Shot(ops[k].Type.ToString()); yield return Choose(-1); yield return Menu("命令"); }
                    if (V.System.Kt > 0) { yield return Choose(H.OpenList.Count - 1); yield return Shot("kt"); yield return Choose(H.OpenList.Count - 1); }
                    did = false; yield return Choose(0); if (H.PickingEnemy) { yield return Shot("enemy"); yield return Choose(0); } did = true; continue;
                }
                yield return Choose(0);
            }
            if (first) { yield return Shot("act", 0.5f); yield return Shot("act", 0.9f); yield return Shot("act", 1.2f); }
        }
    }
}
