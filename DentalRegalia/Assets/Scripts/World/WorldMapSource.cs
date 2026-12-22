using System;
using System.Collections;
using System.Collections.Generic;
using DentalRegalia.Data;
using UnityEngine;

namespace DentalRegalia.World
{
    /// <summary>読み込み済みのマップ(JSON を解いたもの + 地面 + 物のアトラス)。</summary>
    public sealed class LoadedMap
    {
        public MapData Map;
        /// <summary>地面。MapPackLoader のキャッシュが持ち主なので Destroy しない。</summary>
        public Texture2D Ground;
        /// <summary>物の絵を1枚にまとめたもの(各 object の rect がこの中の位置)。Destroy しない。</summary>
        public Texture2D Atlas;
    }

    /// <summary>
    /// マップの読み込み口(非同期)。StreamingAssets/tk/maps/&lt;id&gt;.drmp を Export の MapPackLoader で読む。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class WorldMapSource
    {
        static List<string> s_all;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_all = null; }

        /// <summary>全マップの id(Resources/TK/maps/index.json の並び)。</summary>
        public static List<string> AllIds()
        {
            if (s_all != null) return new List<string>(s_all);
            var list = new List<string>();
            var ta = Resources.Load<TextAsset>("TK/maps/index");
            if (ta != null)
            {
                try
                {
                    var v = MiniJson.Parse(ta.text);
                    object maps = v is Dictionary<string, object> d ? d.Get("maps") : v;
                    if (maps is List<object> l)
                        foreach (var o in l)
                        {
                            if (o is string s) list.Add(s);
                            else if (o is Dictionary<string, object> md && md.Str("id") is string id) list.Add(id);
                        }
                }
                catch (Exception ex) { Debug.LogWarning("[World] maps/index.json: " + ex.Message); }
            }
            s_all = list;
            return new List<string>(list);
        }

        public static bool Exists(string id) => MapPackLoader.Exists(id);

        /// <summary>id のマップを読む。失敗なら done(null)。</summary>
        public static IEnumerator Load(string id, Action<LoadedMap> done)
        {
            MapPack pack = null;
            yield return MapPackLoader.Load(id, p => pack = p);
            LoadedMap result = null;
            if (pack != null && !string.IsNullOrEmpty(pack.Json))
            {
                try
                {
                    var map = MapData.FromJson(pack.Json, WorldAssets.TkRoot);
                    if (string.IsNullOrEmpty(map.id)) map.id = id;
                    result = new LoadedMap { Map = map, Ground = pack.Ground, Atlas = pack.Atlas };
                }
                catch (Exception ex) { Debug.LogError("[World] map json " + id + ": " + ex.Message); }
            }
            done?.Invoke(result);
        }
    }
}
