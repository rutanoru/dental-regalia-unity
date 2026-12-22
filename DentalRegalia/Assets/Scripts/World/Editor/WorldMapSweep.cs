using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace DentalRegalia.World.EditorTools
{
    /// <summary>
    /// 全マップを順に読み込んで、エラー・警告・描画数・読み込み時間を集める確認用の道具(Play モード中に script eval で呼ぶ)。
    ///   DentalRegalia.World.EditorTools.WorldMapSweep.Start();        // 全 id(maps/index.json)
    ///   DentalRegalia.World.EditorTools.WorldMapSweep.Start("T0,F0");  // 指定
    ///   return DentalRegalia.World.EditorTools.WorldMapSweep.Status;    // 進み具合・結果
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class WorldMapSweep
    {
        public static bool Running { get; private set; }
        public static int Done { get; private set; }
        public static int Total { get; private set; }
        static readonly StringBuilder s_report = new StringBuilder();
        static readonly List<string> s_cur = new List<string>();
        public static int ErrorMaps { get; private set; }
        public static int WarnMaps { get; private set; }

        public static string Status => (Running ? "RUNNING " : "DONE ") + Done + "/" + Total + " errorMaps=" + ErrorMaps + " warnMaps=" + WarnMaps + "\n" + s_report;

        public static string Start(string ids = null)
        {
            var wm = WorldManager.Instance;
            if (!Application.isPlaying || wm == null) return "Play モードで World シーンを開いてから呼ぶこと";
            if (Running) return "already running";
            var list = string.IsNullOrEmpty(ids) ? WorldMapSource.AllIds() : new List<string>(ids.Split(','));
            Total = list.Count; Done = 0; ErrorMaps = WarnMaps = 0; s_report.Length = 0;
            Running = true;
            wm.StartCoroutine(Run(wm, list));
            return "started " + Total;
        }

        static void OnLog(string msg, string st, LogType type)
        {
            if (type == LogType.Log) return;
            s_cur.Add((type == LogType.Warning ? "W: " : "E: ") + msg.Split('\n')[0]);
        }

        static IEnumerator Run(WorldManager wm, List<string> ids)
        {
            bool enc = wm.encountersEnabled;
            wm.encountersEnabled = false;
            Application.logMessageReceived += OnLog;
            try
            {
                foreach (var id0 in ids)
                {
                    string id = id0.Trim();
                    s_cur.Clear();
                    yield return wm.LoadRoutine(id, -1, -1, Dir.Down, false);
                    yield return null;
                    var m = wm.Current;
                    bool ok = m != null && m.id == id;
                    var p = wm.player.Cell;
                    bool errs = !ok || s_cur.Exists(s => s.StartsWith("E:"));
                    bool warns = s_cur.Exists(s => s.StartsWith("W:"));
                    if (ok && !m.IsPassable(p.x, p.y)) { s_cur.Add("W: 開始位置が通れない (" + p.x + "," + p.y + ")"); warns = true; }
                    if (errs) ErrorMaps++; else if (warns) WarnMaps++;
                    s_report.Append(errs ? "NG " : warns ? "W  " : "OK ").Append(id);
                    if (ok)
                        s_report.Append(" ").Append(m.kind).Append(" r").Append(m.region).Append(" ").Append(m.w).Append("x").Append(m.h)
                            .Append(" obj=").Append(m.objects.Count).Append(" ev=").Append(m.events.Count)
                            .Append(" draws=").Append(wm.builder.RendererCount).Append(" lights=").Append(wm.lighting.ActiveLightCount)
                            .Append(" mood=").Append(wm.lighting.MoodName)
                            .Append(" t=").Append((wm.LastLoadSeconds * 1000f).ToString("0")).Append("ms");
                    s_report.Append('\n');
                    foreach (var s in s_cur) s_report.Append("    ").Append(s).Append('\n');
                    Done++;
                }
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
                wm.encountersEnabled = enc;
                Running = false;
            }
        }
    }
}
