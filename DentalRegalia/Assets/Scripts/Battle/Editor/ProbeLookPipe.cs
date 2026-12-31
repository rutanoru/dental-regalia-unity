// 通しの 台本(ブラウザ用)を、ビルドの 前に Editor の Play で 試すための 中継。
//   Play 中に: DentalRegalia.Battle.EditorTools.ProbeLookPipe.Start("/tmp/pipe")
//   /tmp/pipe/in に「番号 look 引数」「番号 down Enter」「番号 up Enter」「番号 cmd …」(ProbeBridge の 検査用の 命令。speed など)を 書くと、/tmp/pipe/out に「番号 返事」を 書く。
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace DentalRegalia.Battle.EditorTools
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class ProbeLookPipe
    {
        static string m_dir, m_last = ""; static readonly HashSet<Key> m_keys = new HashSet<Key>();
        static readonly string[] Slots = { "DR_SAVE_F0", "DR_SAVE_0", "DR_SAVE_LAST" };
        public static string Start(string dir)
        {
            Directory.CreateDirectory(dir); foreach (var f in new[] { "/in", "/out" }) File.Delete(dir + f);
            var s = InputSystem.settings; s.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus; s.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            if (Keyboard.current == null) InputSystem.AddDevice<Keyboard>();
            var go = new GameObject("ProbeLookPipe"); UnityEngine.Object.DontDestroyOnLoad(go); go.AddComponent<Runner>(); m_dir = dir; m_last = ""; m_keys.Clear(); return "ok";
        }
        sealed class Runner : MonoBehaviour { void Update() => Tick(); }
        static void Tick()
        {
            string line; try { line = File.Exists(m_dir + "/in") ? File.ReadAllText(m_dir + "/in") : ""; } catch (IOException) { return; }
            if (line == m_last || line.Length == 0) return; m_last = line;
            var a = line.Split(new[] { ' ' }, 3); string r = "ok", arg = a.Length > 2 ? a[2] : "";
            try
            {
                switch (a[1])
                {
                    case "look": r = ProbeLook.Read(arg); break;
                    case "down": case "up":
                        if (!Enum.TryParse(arg.Replace("Arrow", "") is var k && arg.StartsWith("Arrow") ? k + "Arrow" : arg, out Key key)) { r = "?" + arg; break; }
                        if (a[1] == "down") m_keys.Add(key); else m_keys.Remove(key);
                        var ks = new KeyboardState(); foreach (var x in m_keys) ks.Press(x); InputSystem.QueueStateEvent(Keyboard.current, ks); break;
                    case "speed": Time.timeScale = float.Parse(arg, System.Globalization.CultureInfo.InvariantCulture); break;
                    case "dump": { var d = new Dictionary<string, string>(); foreach (var k2 in Slots) if (SaveStore.HasKey(k2)) d[k2] = SaveStore.GetString(k2); r = Newtonsoft.Json.JsonConvert.SerializeObject(d); break; }
                    case "restore": foreach (var kv in Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string, string>>(arg)) if (Array.IndexOf(Slots, kv.Key) >= 0) SaveStore.SetString(kv.Key, kv.Value); break;
                    default: r = "?"; break;
                }
            }
            catch (Exception e) { r = "例外 " + e; }
            File.WriteAllText(m_dir + "/out.tmp", a[0] + " " + r); File.Delete(m_dir + "/out"); File.Move(m_dir + "/out.tmp", m_dir + "/out");
        }
    }
}
