using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

namespace DentalRegalia.Data
{
    /// <summary>1マップ分(StreamingAssets/tk/maps/&lt;id&gt;.drmp を解いたもの)。</summary>
    public sealed class MapPack
    {
        public string Id;
        /// <summary>マップの JSON(UTF-8 の文字列。形は docs/PHASE2.md)。</summary>
        public string Json;
        /// <summary>地面(1px = 1/48 マス)。Point・Clamp・mipmap なし。</summary>
        public Texture2D Ground;
        /// <summary>立てる物・平物を詰めた絵。各 object の rect(左上原点の px)がこの中の位置。</summary>
        public Texture2D Atlas;
        /// <summary>.drmp の version。</summary>
        public int Version;
        /// <summary>ground / atlas 以外の画像(ダンジョンの仕掛けの絵 "mech"、水が引いた後の地面 "flood_&lt;id&gt;")。Destroy しない。</summary>
        public readonly System.Collections.Generic.Dictionary<string, Texture2D> Extra = new System.Collections.Generic.Dictionary<string, Texture2D>();
    }

    /// <summary>
    /// .drmp の読み込み(UnityWebRequest。Editor でも WebGL でも同じ経路)。
    /// 形式: "DRMP" | uint32 version=1 | uint32 jsonLen | json | uint32 imageCount | (uint32 len | bytes) × imageCount(リトルエンディアン)。
    /// 画像の並びは json の "images"(ground=jpg, atlas=png)。
    /// 直近 <see cref="CacheSize"/> 枚はキャッシュする。キャッシュから外れた MapPack のテクスチャはここで破棄するので、
    /// 使う側はテクスチャを Destroy しないこと(Destroy された場合は次の Load で読み直す)。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class MapPackLoader
    {
        public const int CacheSize = 4;
        static readonly LinkedList<MapPack> s_cache = new LinkedList<MapPack>();
        static readonly Dictionary<string, List<Action<MapPack>>> s_pending = new Dictionary<string, List<Action<MapPack>>>();
        static HashSet<string> s_ids;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { ClearCache(); s_pending.Clear(); s_ids = null; }

        /// <summary>Resources/TK/maps/index.json に載っているか。</summary>
        public static bool Exists(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            if (s_ids == null)
            {
                s_ids = new HashSet<string>();
                var ta = Resources.Load<TextAsset>("TK/maps/index");
                if (ta != null)
                    foreach (Match m in Regex.Matches(ta.text, "\"id\"\\s*:\\s*\"([^\"]+)\"")) s_ids.Add(m.Groups[1].Value);
            }
            return s_ids.Contains(id);
        }

        // 公開先は独自の形式(.drmp)を配らないので、WebGL では Tools/web/pack_web.py が作る .json(中身は同じ)を読む
#if UNITY_WEBGL && !UNITY_EDITOR
        const string Ext = ".json";
#else
        const string Ext = ".drmp";
#endif

        /// <summary>.drmp の URL(Editor/スタンドアロンは file://、WebGL は http(s))。</summary>
        public static string UrlFor(string id)
        {
            string root = Application.streamingAssetsPath;
            string url = root.TrimEnd('/') + "/tk/maps/" + Uri.EscapeDataString(id) + Ext;
            if (!url.Contains("://")) url = "file://" + (url.StartsWith("/") ? "" : "/") + url.Replace('\\', '/');
            return url;
        }

        /// <summary>id のマップを読む。失敗したら done(null)。</summary>
        public static IEnumerator Load(string id, Action<MapPack> done)
        {
            if (string.IsNullOrEmpty(id)) { done?.Invoke(null); yield break; }
            var hit = FromCache(id);
            if (hit != null) { done?.Invoke(hit); yield break; }
            // 同じ id を読んでいる途中なら、その結果を待つ
            if (s_pending.TryGetValue(id, out var waiters)) { bool fin = false; MapPack got = null; waiters.Add(p => { got = p; fin = true; }); while (!fin) yield return null; done?.Invoke(got); yield break; }
            s_pending[id] = new List<Action<MapPack>>();
            MapPack pack = null;
            using (var req = UnityWebRequest.Get(UrlFor(id)))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                    Debug.LogWarning("[MapPack] " + id + " を読めない: " + req.error + " (" + req.url + ")");
                else
                {
                    try { pack = Ext == ".json" ? ParseWeb(id, req.downloadHandler.text) : Parse(id, req.downloadHandler.data); }
                    catch (Exception ex) { Debug.LogError("[MapPack] " + id + " を解けない: " + ex.Message); pack = null; }
                }
            }
            if (pack != null) AddCache(pack);
            var ws = s_pending[id]; s_pending.Remove(id);
            done?.Invoke(pack);
            foreach (var w in ws) w(pack);
        }

        /// <summary>.drmp のバイト列を解く(テスト・ツール用にも公開)。</summary>
        public static MapPack Parse(string id, byte[] data)
        {
            if (data == null || data.Length < 16) throw new Exception("短すぎる");
            if (data[0] != 'D' || data[1] != 'R' || data[2] != 'M' || data[3] != 'P') throw new Exception("DRMP の印がない");
            int p = 4;
            int version = (int)U32(data, ref p);
            if (version != 1) throw new Exception("未対応の version " + version);
            int jsonLen = (int)U32(data, ref p);
            if (jsonLen < 0 || p + jsonLen > data.Length) throw new Exception("json の長さが不正");
            string json = Encoding.UTF8.GetString(data, p, jsonLen); p += jsonLen;
            int n = (int)U32(data, ref p);
            var images = new List<byte[]>(n);
            for (int i = 0; i < n; i++)
            {
                int len = (int)U32(data, ref p);
                if (len < 0 || p + len > data.Length) throw new Exception("画像 " + i + " の長さが不正");
                var b = new byte[len]; Buffer.BlockCopy(data, p, b, 0, len); p += len; images.Add(b);
            }
            return Build(id, version, json, images);
        }

        /// <summary>WebGL 用の .json を解く。形は固定: {"images":["data:image/jpeg;base64,…","data:image/png;base64,…"],"map":{…}}</summary>
        public static MapPack ParseWeb(string id, string text)
        {
            const string head = "{\"images\":[", mid = "],\"map\":";
            int m = text.IndexOf(mid, StringComparison.Ordinal);
            if (!text.StartsWith(head, StringComparison.Ordinal) || m < 0) throw new Exception("形が違う");
            var images = new List<byte[]>();
            int p = head.Length;
            while (p < m)
            {
                int q = text.IndexOf('"', p); if (q < 0 || q >= m) break;
                int e = text.IndexOf('"', q + 1), c = text.IndexOf(',', q + 1);
                images.Add(Convert.FromBase64String(text.Substring(c + 1, e - c - 1)));
                p = e + 1;
            }
            int j = m + mid.Length, end = text.LastIndexOf('}');
            return Build(id, 1, text.Substring(j, end - j), images);
        }

        static MapPack Build(string id, int version, string json, List<byte[]> images)
        {
            // json の images の並び(name)に合わせる。無ければ 0=ground, 1=atlas
            var names = new List<string>();
            var im = Regex.Match(json, "\"images\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Singleline);
            if (im.Success) foreach (Match m in Regex.Matches(im.Groups[1].Value, "\"name\"\\s*:\\s*\"([^\"]+)\"")) names.Add(m.Groups[1].Value);
            var pack = new MapPack { Id = id, Json = json, Version = version };
            for (int i = 0; i < images.Count; i++)
            {
                string nm = i < names.Count ? names[i] : (i == 0 ? "ground" : i == 1 ? "atlas" : "image" + i);
                var tex = MakeTexture(images[i], id + "_" + nm);
                if (nm == "ground") pack.Ground = tex; else if (nm == "atlas") pack.Atlas = tex; else pack.Extra[nm] = tex;
            }
            return pack;
        }

        static Texture2D MakeTexture(byte[] bytes, string name)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = name };
            if (!t.LoadImage(bytes, false)) { Kill(t); throw new Exception(name + " の画像を読めない"); }
            t.filterMode = FilterMode.Point;
            t.wrapMode = TextureWrapMode.Clamp;
            t.anisoLevel = 0;
            t.Apply(false, true); // GPU に上げて CPU 側の画素は捨てる(mipmap なし)
            return t;
        }

        static void Kill(UnityEngine.Object o) { if (o == null) return; if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o); }

        static uint U32(byte[] d, ref int p)
        {
            if (p + 4 > d.Length) throw new Exception("途中で切れている");
            uint v = (uint)(d[p] | (d[p + 1] << 8) | (d[p + 2] << 16) | (d[p + 3] << 24)); p += 4; return v;
        }

        static MapPack FromCache(string id)
        {
            for (var n = s_cache.First; n != null; n = n.Next)
            {
                if (n.Value.Id != id) continue;
                var v = n.Value;
                if (v.Ground == null && v.Atlas == null) { s_cache.Remove(n); return null; } // 使う側で破棄された
                s_cache.Remove(n); s_cache.AddFirst(v); return v;
            }
            return null;
        }

        static void AddCache(MapPack p)
        {
            s_cache.AddFirst(p);
            while (s_cache.Count > CacheSize) { var last = s_cache.Last.Value; s_cache.RemoveLast(); Release(last); }
        }

        static void Release(MapPack p)
        {
            if (p.Ground != null) Kill(p.Ground);
            if (p.Atlas != null) Kill(p.Atlas);
            foreach (var t in p.Extra.Values) if (t != null) Kill(t);
            p.Extra.Clear();
        }

        /// <summary>キャッシュに今ある MapPack(読み込みはしない。無ければ null)。</summary>
        public static MapPack Peek(string id)
        {
            for (var n = s_cache.First; n != null; n = n.Next) if (n.Value.Id == id) return n.Value;
            return null;
        }

        /// <summary>キャッシュを空にしてテクスチャを破棄する。</summary>
        public static void ClearCache() { foreach (var p in s_cache) Release(p); s_cache.Clear(); }
    }
}
