using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace DentalRegalia.World.EditorTools
{
    /// <summary>
    /// Play モード中に World を台本どおりに動かして確かめる道具(script eval から呼ぶ)。
    ///   WorldPlayProbe.Run("go:U3;adv;shot:/path/a.png;tp:F0,8,13,down;wait:1");
    ///   return WorldPlayProbe.Status;
    /// 命令(; 区切り):
    ///   go:&lt;U|D|L|R&gt;&lt;n&gt;   n マス歩く(仮想パッドで押す。途中で会話・移動が起きたらそこで止まる)
    ///   face:&lt;U|D|L|R&gt;    向きだけ変える
    ///   ok / cancel         決定 / 取消を 1 回押す
    ///   adv                 会話・物語が閉じるまで決定を押し続ける(選択肢が出たら止まる。最大 30 秒)
    ///   pick:&lt;n&gt;           選択肢の n 番(下へ n 回 → 決定)
    ///   idle                World が暇になるまで待つ(最大 30 秒)
    ///   tp:map,x,y[,dir]    暗転して移る(WorldManager.Transfer)
    ///   wait:&lt;秒&gt;          待つ
    ///   shot:&lt;path&gt;        スクリーンショット(画面全体)
    ///   log                 今の状態を記録に足す
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class WorldPlayProbe
    {
        public static bool Running { get; private set; }
        static WorldManager s_owner;
        static readonly StringBuilder s_log = new StringBuilder();
        static readonly List<string> s_errors = new List<string>();

        public static string Status => (Running ? "RUNNING\n" : "DONE\n") + s_log + (s_errors.Count > 0 ? "ERRORS:\n  " + string.Join("\n  ", s_errors) : "errors=0");

        public static string State()
        {
            var w = WorldManager.Instance;
            if (w == null) return "no WorldManager (scene=" + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + ")";
            var m = w.Current;
            var st = GameFlow.State;
            return (m == null ? "map=null" : "map=" + m.id + "(" + m.name + "," + m.kind + ",r" + m.region + ")")
                + " cell=" + w.player.Cell + " face=" + w.player.Facing + " busy=" + w.Busy
                + " dlg=" + DialogueService.IsOpen + " choice=" + ChoiceService.IsOpen + " ui=" + UIModal.AnyOpen
                + " step=" + st.step + " enc=" + w.EncounterStepsLeft + " gold=" + SafeGold()
                + " followers=" + (w.followers != null ? w.followers.transform.childCount : -1)
                + " lastDlg=" + (w.LastDialogueFirstLine ?? "").Split('\n')[0];
        }

        static string SafeGold() { try { return DentalRegalia.Battle.PartyStore.Current.Gold.ToString(); } catch (Exception) { return "?"; } }

        public static string Run(string script)
        {
            var w = WorldManager.Instance;
            if (!Application.isPlaying || w == null) return "Play モードで World を開いてから";
            if (Running && s_owner != null) return "already running";   // 持ち主(WorldManager)が場面切り替えで消えたら やり直せる
            s_log.Length = 0; s_errors.Clear();
            Running = true;
            Application.logMessageReceived -= OnLog;
            Application.logMessageReceived += OnLog;
            s_owner = w;
            w.StartCoroutine(Exec(script));
            return "started";
        }

        static void OnLog(string msg, string st, LogType t)
        {
            if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) s_errors.Add(t + ": " + msg.Split('\n')[0]);
        }

        static Vector2Int Vec(char c) => c == 'U' ? Vector2Int.up : c == 'D' ? Vector2Int.down : c == 'L' ? Vector2Int.left : Vector2Int.right;

        static IEnumerator Exec(string script)
        {
            foreach (var raw in script.Split(';'))
            {
                string cmd = raw.Trim();
                if (cmd.Length == 0) continue;
                string op = cmd, arg = "";
                int k = cmd.IndexOf(':');
                if (k >= 0) { op = cmd.Substring(0, k); arg = cmd.Substring(k + 1); }
                var w = WorldManager.Instance;
                if (w == null && op != "wait" && op != "adv" && op != "ok" && op != "shot")
                {
                    s_log.Append("! WorldManager が無い: ").Append(cmd).Append(" (scene=").Append(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name).Append(")\n");
                    continue;
                }
                IEnumerator body = null;
                switch (op)
                {
                    case "go": body = Go(arg); break;
                    case "face":
                        WorldInput.SetPadDirection(Vec(arg[0])); yield return null; yield return null; WorldInput.SetPadDirection(Vector2Int.zero);
                        for (int i = 0; i < 10; i++) yield return null;
                        break;
                    case "ok": WorldInput.PressPadConfirm(); for (int i = 0; i < 10; i++) yield return null; break;
                    case "cancel": WorldInput.PressPadCancel(); for (int i = 0; i < 10; i++) yield return null; break;
                    case "adv": body = Adv(); break;
                    case "pick": body = Pick(int.Parse(arg)); break;
                    case "idle": body = Idle(); break;
                    case "tp":
                    {
                        var a = arg.Split(',');
                        Dir? d = a.Length > 3 ? DirUtil.Parse(a[3]) : (Dir?)null;
                        w.Transfer(a[0], int.Parse(a[1]), int.Parse(a[2]), d);
                        yield return null;
                        body = Idle();
                        break;
                    }
                    case "wait": body = Wait(float.Parse(arg)); break;
                    case "shot":
                        Directory.CreateDirectory(Path.GetDirectoryName(arg));
                        yield return null;
                        Shot(arg);
                        break;
                    case "log": break;
                    default: s_log.Append("? ").Append(cmd).Append('\n'); break;
                }
                if (body != null) yield return body;
                s_log.Append(cmd).Append(" → ").Append(State()).Append('\n');
            }
            Running = false;
            Application.logMessageReceived -= OnLog;
        }

        /// <summary>主カメラを 960x540 の RenderTexture に描いて PNG にする(画面の UI は写らない)。</summary>
        public static string Shot(string path)
        {
            var cam = Camera.main;
            if (cam == null) return "no camera";
            var rt = RenderTexture.GetTemporary(960, 540, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture; var prevActive = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
            tex.Apply();
            cam.targetTexture = prev; RenderTexture.active = prevActive;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.Destroy(tex);
            return path;
        }

        static IEnumerator Go(string arg)
        {
            var w = WorldManager.Instance;
            var d = Vec(arg[0]);
            int n = arg.Length > 1 ? int.Parse(arg.Substring(1)) : 1;
            int ver = w.MapVersion;
            var target = w.player.Cell + new Vector2Int(d.x, -d.y) * n;
            float limit = Time.realtimeSinceStartup + 1.0f + n * 0.6f;
            WorldInput.SetPadDirection(d);
            while (Time.realtimeSinceStartup < limit)
            {
                yield return null;
                if (w != WorldManager.Instance || w.MapVersion != ver) break;   // 場所が変わった
                if (w.player.Cell == target) break;
                if (w.Busy) break;                                              // 会話・戦闘など
            }
            WorldInput.SetPadDirection(Vector2Int.zero);
            for (int i = 0; i < 20; i++) yield return null;   // 歩き終わりを待つ
        }

        static IEnumerator Adv()
        {
            float limit = Time.realtimeSinceStartup + 30f;
            int idleFrames = 0;
            while (Time.realtimeSinceStartup < limit)
            {
                var w = WorldManager.Instance;
                if (ChoiceService.IsOpen) { s_log.Append("  (選択肢が出た: adv を止める)\n"); yield break; }
                bool open = DialogueService.IsOpen || StoryScreen.IsOpen || (w != null && w.Busy) || GameFlow.IsTransitioning;
                if (!open) { if (++idleFrames > 5) yield break; }
                else idleFrames = 0;
                if (DialogueService.IsOpen || StoryScreen.IsOpen) WorldInput.PressPadConfirm();
                for (int i = 0; i < 6; i++) yield return null;
            }
            s_log.Append("  (adv: 30 秒で打ち切り)\n");
        }

        static IEnumerator Pick(int n)
        {
            float limit = Time.realtimeSinceStartup + 10f;
            while (!ChoiceService.IsOpen && Time.realtimeSinceStartup < limit)
            {
                if (DialogueService.IsOpen) WorldInput.PressPadConfirm();
                for (int i = 0; i < 6; i++) yield return null;
            }
            for (int i = 0; i < 20; i++) yield return null;
            for (int i = 0; i < n; i++)
            {
                WorldInput.SetPadDirection(Vector2Int.down); yield return null; yield return null;
                WorldInput.SetPadDirection(Vector2Int.zero); for (int j = 0; j < 6; j++) yield return null;
            }
            WorldInput.PressPadConfirm();
            for (int i = 0; i < 10; i++) yield return null;
        }

        static IEnumerator Idle()
        {
            float limit = Time.realtimeSinceStartup + 30f;
            int ok = 0;
            while (Time.realtimeSinceStartup < limit)
            {
                var w = WorldManager.Instance;
                if (w != null && !w.Busy) { if (++ok > 10) yield break; } else ok = 0;
                yield return null;
            }
            s_log.Append("  (idle: 30 秒で打ち切り)\n");
        }

        static IEnumerator Wait(float sec)
        {
            float end = Time.realtimeSinceStartup + sec;
            while (Time.realtimeSinceStartup < end) yield return null;
        }
    }
}
