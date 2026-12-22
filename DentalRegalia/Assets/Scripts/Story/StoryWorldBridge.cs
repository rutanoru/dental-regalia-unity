// World への 窓口(World の 型を 名前で 探して 呼ぶ。World が 無い/まだ 読み込み中でも 落ちない)。
using System;
using System.Reflection;
using UnityEngine;

namespace DentalRegalia.Story
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class StoryWorldBridge
    {
        const string WM = "DentalRegalia.World.WorldManager", DIR = "DentalRegalia.World.Dir";
        static Type s_wm, s_dir;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_wm = null; s_dir = null; }

        static Type Find(string n)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = null; try { t = a.GetType(n, false); } catch (Exception) { }
                if (t != null) return t;
            }
            return null;
        }
        static Type WMType => s_wm ?? (s_wm = Find(WM));
        static Type DirType => s_dir ?? (s_dir = Find(DIR));

        /// <summary>WorldManager.Instance(無ければ null)。</summary>
        public static object Instance
        {
            get
            {
                var t = WMType; if (t == null) return null;
                try { var o = t.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null); return o is UnityEngine.Object uo && uo == null ? null : o; }
                catch (Exception) { return null; }
            }
        }

        /// <summary>今の マップの id(World が 無ければ GameFlow.State.mapId)。</summary>
        public static string CurrentMapId
        {
            get
            {
                var w = Instance;
                if (w != null)
                {
                    try
                    {
                        var cur = WMType.GetProperty("Current")?.GetValue(w);
                        if (cur != null)
                        {
                            var f = cur.GetType().GetField("id"); if (f != null) return f.GetValue(cur) as string;
                            var p = cur.GetType().GetProperty("id"); if (p != null) return p.GetValue(cur) as string;
                        }
                    }
                    catch (Exception) { }
                }
                return GameFlow.State.mapId;
            }
        }

        public static bool WorldReady => Instance != null;

        /// <summary>World の 位置を GameFlow.State へ 書かせる(セーブ・戦闘の 前)。</summary>
        public static void RecordPosition()
        {
            var w = Instance; if (w == null) return;
            try { WMType.GetMethod("RecordPosition", Type.EmptyTypes)?.Invoke(w, null); } catch (Exception e) { Debug.LogWarning("[Story] RecordPosition: " + e.Message); }
        }

        /// <summary>TK の 向きの 名前(down/left/right/up)→ GameFlow の 番号。</summary>
        public static int DirIndex(string d) => d == "left" ? 1 : d == "right" ? 2 : d == "up" ? 3 : 0;

        /// <summary>場所移動(TK setMap / transfer)。World が 無い・移れない ときは GameFlow.State の 位置だけ 書く。</summary>
        public static bool Transfer(string mapId, int x, int y, string dir)
        {
            var st = GameFlow.State;
            st.mapId = mapId; st.x = x; st.y = y; if (!string.IsNullOrEmpty(dir)) st.dir = DirIndex(dir);
            var w = Instance; if (w == null) return false;
            try
            {
                var dt = DirType;
                var nt = dt != null ? typeof(Nullable<>).MakeGenericType(dt) : null;
                MethodInfo m = nt != null ? WMType.GetMethod("Transfer", new[] { typeof(string), typeof(int), typeof(int), nt }) : null;
                if (m == null) { Debug.LogWarning("[Story] WorldManager.Transfer が 無い"); return false; }
                object dv = null;
                if (!string.IsNullOrEmpty(dir) && dt != null) dv = Enum.ToObject(dt, DirIndex(dir));
                var r = m.Invoke(w, new object[] { mapId, x, y, dv });
                return r is bool b ? b : true;
            }
            catch (Exception e) { Debug.LogWarning("[Story] Transfer " + mapId + ": " + (e.InnerException ?? e).Message); return false; }
        }
    }
}
