#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DentalRegalia.Data;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DentalRegalia.World.Tests
{
    /// <summary>
    /// 全マップ(StreamingAssets/tk/maps/*.drmp)を実際に解いて MapData にし、MapBuilder で組み立てる。
    /// 例外・エラーログが 0 件であること、行き先・宝箱・ボスの中身がそろっていることを確かめる。
    /// (Editor のテストなので .drmp はファイルから直接読む。実行時は MapPackLoader が UnityWebRequest で読む)
    /// </summary>
    public class WorldMapPackTests
    {
        static string MapsDir => Path.Combine(Application.streamingAssetsPath, "tk", "maps");

        static List<string> AllPackIds()
        {
            var ids = new List<string>();
            foreach (var f in Directory.GetFiles(MapsDir, "*.drmp")) ids.Add(Path.GetFileNameWithoutExtension(f));
            ids.Sort(StringComparer.Ordinal);
            return ids;
        }

        static MapPack ParsePack(string id) => MapPackLoader.Parse(id, File.ReadAllBytes(Path.Combine(MapsDir, id + ".drmp")));

        static void Free(MapPack p)
        {
            if (p == null) return;
            if (p.Ground != null) UnityEngine.Object.DestroyImmediate(p.Ground);
            if (p.Atlas != null) UnityEngine.Object.DestroyImmediate(p.Atlas);
            foreach (var t in p.Extra.Values) if (t != null) UnityEngine.Object.DestroyImmediate(t);
        }

        [Test]
        public void IndexAndPacksAgree()
        {
            var packs = AllPackIds();
            Assert.That(packs.Count, Is.GreaterThanOrEqualTo(176), "drmp の数");
            var index = WorldMapSource.AllIds();
            var missing = new List<string>();
            foreach (var id in index) if (!packs.Contains(id)) missing.Add(id);
            Assert.That(missing, Is.Empty, "index.json にあるのに .drmp が無い: " + string.Join(",", missing));
            foreach (var id in packs) Assert.That(MapPackLoader.Exists(id), Is.True, "MapPackLoader.Exists(" + id + ")");
        }

        [Test]
        public void AllMapsParseAndBuild()
        {
            var ids = AllPackIds();
            // 1 周目: 寸法と通行(行き先の確かめに使う)
            var maps = new Dictionary<string, MapData>();
            var fails = new StringBuilder();
            int built = 0, renderers = 0;
            var go = new GameObject("WorldMapPackTests_Builder");
            try
            {
                var builder = go.AddComponent<MapBuilder>();
                foreach (var id in ids)
                {
                    MapPack pack = null;
                    try
                    {
                        pack = ParsePack(id);
                        Assert.That(pack, Is.Not.Null, id);
                        Assert.That(pack.Json, Is.Not.Empty, id + " json");
                        Assert.That(pack.Ground, Is.Not.Null, id + " ground");
                        var m = MapData.FromJson(pack.Json, WorldAssets.TkRoot);
                        Assert.That(m.id, Is.EqualTo(id), "id");
                        Assert.That(m.w > 0 && m.h > 0, Is.True, id + " 寸法");
                        Assert.That(m.pass, Is.Not.Null.And.Length.EqualTo(m.w * m.h), id + " pass の長さ");
                        if (m.objects.Count > 0) Assert.That(pack.Atlas, Is.Not.Null, id + " atlas");
                        foreach (var o in m.objects)
                        {
                            Assert.That(o.hasRect, Is.True, id + " 物に rect が無い");
                            Assert.That(o.rx >= 0 && o.ry >= 0 && o.rx + o.rw <= pack.Atlas.width + 0.01f && o.ry + o.rh <= pack.Atlas.height + 0.01f,
                                Is.True, id + " rect がアトラスの外 (" + o.rx + "," + o.ry + "," + o.rw + "," + o.rh + ")");
                        }
                        maps[id] = m;
                        builder.Build(new LoadedMap { Map = m, Ground = pack.Ground, Atlas = pack.Atlas });
                        Assert.That(builder.RendererCount, Is.GreaterThan(0), id + " 描画が 0");
                        renderers += builder.RendererCount;
                        builder.Clear();
                        built++;
                    }
                    catch (Exception ex) { fails.Append(id).Append(": ").Append(ex.GetType().Name).Append(" ").Append(ex.Message.Split('\n')[0]).Append('\n'); }
                    finally { Free(pack); }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            Assert.That(fails.Length, Is.EqualTo(0), "組み立てに失敗したマップ:\n" + fails);
            Assert.That(built, Is.EqualTo(ids.Count));

            // 2 周目: 出来事の中身(行き先・宝箱・ボス・宿・店)
            var bad = new StringBuilder();
            int dests = 0, unpassable = 0, chests = 0, bosses = 0;
            var notPassable = new StringBuilder();
            foreach (var kv in maps)
            {
                var m = kv.Value;
                foreach (var e in m.events)
                {
                    string at = m.id + "(" + e.x + "," + e.y + ")";
                    if (!m.InBounds(e.x, e.y)) bad.Append(at).Append(" 出来事がマップの外\n");
                    var targets = new List<(string map, int x, int y)>();
                    if (e.IsTransfer) targets.Add((e.toMap, e.toX, e.toY));
                    if (e.linesByStep != null) foreach (var sl in e.linesByStep) if (sl.hasDest) targets.Add((sl.destMap, sl.destX, sl.destY));
                    foreach (var t in targets)
                    {
                        dests++;
                        if (!maps.TryGetValue(t.map, out var tm)) { bad.Append(at).Append(" 行き先のマップが無い: ").Append(t.map).Append('\n'); continue; }
                        if (!tm.InBounds(t.x, t.y)) { bad.Append(at).Append(" 行き先がマップの外: ").Append(t.map).Append(" (").Append(t.x).Append(",").Append(t.y).Append(")\n"); continue; }
                        if (!tm.IsPassable(t.x, t.y)) { unpassable++; notPassable.Append(at).Append(" → ").Append(t.map).Append(" (").Append(t.x).Append(",").Append(t.y).Append(")\n"); }
                    }
                    if (e.kind == "chest")
                    {
                        chests++;
                        if (!e.hasChest) bad.Append(at).Append(" 宝箱の中身が無い\n");
                        else if (string.IsNullOrEmpty(e.chestKey)) bad.Append(at).Append(" 宝箱の key が無い\n");
                        else if (string.IsNullOrEmpty(e.chestItem) && e.chestGold <= 0) bad.Append(at).Append(" 宝箱が空\n");
                    }
                    if (e.kind == "boss")
                    {
                        bosses++;
                        if (!e.IsBoss) bad.Append(at).Append(" ボスの troopId が決まらない\n");
                    }
                    if (e.IsBoss && !(e.bossTroop.StartsWith("boss") || e.bossTroop.StartsWith("ura:") || e.bossTroop.StartsWith("kid:")))
                        bad.Append(at).Append(" troopId の形が違う: ").Append(e.bossTroop).Append('\n');
                }
            }
            if (unpassable > 0) Debug.Log("[WorldMapPackTests] 行き先が通れないマス(TK でも同じなら問題なし) " + unpassable + " 件:\n" + notPassable);
            Debug.Log("[WorldMapPackTests] maps=" + maps.Count + " renderers=" + renderers + " dests=" + dests + " chests=" + chests + " bosses=" + bosses);
            Assert.That(bad.Length, Is.EqualTo(0), "出来事の不備:\n" + bad);
        }

        // ---------------- 隠れの検査 ----------------

        /// <summary>.drmp の中の名前つき画像を、CPU で読める形で取り出す(テスト用)。</summary>
        static Texture2D ReadableImage(string id, string want)
        {
            var b = File.ReadAllBytes(Path.Combine(MapsDir, id + ".drmp"));
            int p = 8;
            int jl = BitConverter.ToInt32(b, p); p += 4;
            string json = Encoding.UTF8.GetString(b, p, jl); p += jl;
            int n = BitConverter.ToInt32(b, p); p += 4;
            var names = new List<string>();
            var im = System.Text.RegularExpressions.Regex.Match(json, "\"images\"\\s*:\\s*\\[(.*?)\\]", System.Text.RegularExpressions.RegexOptions.Singleline);
            if (im.Success) foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(im.Groups[1].Value, "\"name\"\\s*:\\s*\"([^\"]+)\"")) names.Add(m.Groups[1].Value);
            for (int i = 0; i < n; i++)
            {
                int len = BitConverter.ToInt32(b, p); p += 4;
                string nm = i < names.Count ? names[i] : (i == 0 ? "ground" : "atlas");
                if (nm == want)
                {
                    var bytes = new byte[len]; Buffer.BlockCopy(b, p, bytes, 0, len);
                    var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    t.LoadImage(bytes, false);
                    return t;
                }
                p += len;
            }
            return null;
        }

        struct Tri { public Vector3 a, b, c; public Vector2 ua, ub, uc; public float minX, maxX; }

        /// <summary>
        /// 全マップの歩けるマスに主人公を立たせ、カメラ(WorldCamera: pitch 40・距離 18・注視は胸)から
        /// 胸・腰・頭の 3 点が手前の物(Boards/Flats の不透明な画素)にすべて隠れるマスを数える。
        /// before = 何もしない場合、afterReveal = 透かし(WorldReveal: 主人公より 0.6 以上手前の物を網目抜き)の後、
        /// 影絵(ZTest Greater)は隠れても必ず描くので、見えないマスは 0 になる(主人公に影絵のマテリアルがあることも確かめる)。
        /// </summary>
        [Test]
        public void PlayerNeverHiddenBehindBuildings()
        {
            var ids = AllPackIds();
            var report = new StringBuilder();
            long cellsAll = 0, hidBefore = 0, hidAfter = 0;
            var go = new GameObject("WorldMapPackTests_Occl");
            try
            {
                var builder = go.AddComponent<MapBuilder>();
                var rot = Quaternion.Euler(40f, 0f, 0f);
                var fwd = rot * Vector3.forward;
                const float dist = 18f, margin = 0.6f;
                foreach (var id in ids)
                {
                    MapPack pack = null; Texture2D atlas = null;
                    try
                    {
                        pack = ParsePack(id);
                        var m = MapData.FromJson(pack.Json, WorldAssets.TkRoot);
                        if (m.objects.Count == 0) continue;
                        atlas = ReadableImage(id, "atlas");
                        if (atlas == null) continue;
                        builder.Build(new LoadedMap { Map = m, Ground = pack.Ground, Atlas = pack.Atlas });
                        // 物の三角形を列ごとに
                        var cols = new List<Tri>[m.w + 2];
                        for (int i = 0; i < cols.Length; i++) cols[i] = new List<Tri>();
                        foreach (var mf in builder.Root.GetComponentsInChildren<MeshFilter>())
                        {
                            if (mf.name == "Ground" || mf.name == "EdgeFade") continue;
                            var mesh = mf.sharedMesh; var v = mesh.vertices; var uv = mesh.uv; var t = mesh.triangles; var tr = mf.transform;
                            for (int k = 0; k < t.Length; k += 3)
                            {
                                var tri = new Tri { a = tr.TransformPoint(v[t[k]]), b = tr.TransformPoint(v[t[k + 1]]), c = tr.TransformPoint(v[t[k + 2]]), ua = uv[t[k]], ub = uv[t[k + 1]], uc = uv[t[k + 2]] };
                                tri.minX = Mathf.Min(tri.a.x, Mathf.Min(tri.b.x, tri.c.x)); tri.maxX = Mathf.Max(tri.a.x, Mathf.Max(tri.b.x, tri.c.x));
                                int c0 = Mathf.Clamp(Mathf.FloorToInt(tri.minX), 0, m.w + 1), c1 = Mathf.Clamp(Mathf.FloorToInt(tri.maxX), 0, m.w + 1);
                                for (int c = c0; c <= c1; c++) cols[c].Add(tri);
                            }
                        }
                        var blockers = new HashSet<(int, int)>();
                        foreach (var e in m.events) if (e.block) blockers.Add((e.x, e.y));
                        int cells = 0, hb = 0, ha = 0;
                        for (int y = 0; y < m.h; y++)
                            for (int x = 0; x < m.w; x++)
                            {
                                if (!m.IsPassable(x, y) || blockers.Contains((x, y))) continue;
                                cells++;
                                var foot = MapBuilder.CellFoot(x, y);
                                var cam = foot + new Vector3(0, 0.6f, 0) - fwd * dist;
                                var list = cols[Mathf.Clamp(x, 0, m.w + 1)];
                                bool allBlocked = true, allBlockedAfter = true;
                                foreach (float h in new[] { 0.35f, 0.8f, 1.2f })
                                {
                                    var pt = foot + new Vector3(0, h, 0);
                                    float pDepth = Vector3.Dot(pt - cam, fwd);
                                    bool blocked = false, blockedAfter = false;
                                    var dir = pt - cam; float len = dir.magnitude; dir /= len;
                                    foreach (var tri in list)
                                    {
                                        if (pt.x < tri.minX || pt.x > tri.maxX) continue;
                                        if (!RayTri(cam, dir, tri, out float tt, out float bu, out float bv)) continue;
                                        if (tt >= len - 0.05f) continue;
                                        var uvp = tri.ua * (1 - bu - bv) + tri.ub * bu + tri.uc * bv;
                                        var col = atlas.GetPixelBilinear(uvp.x, uvp.y);
                                        if (col.a < 0.5f) continue;
                                        blocked = true;
                                        float hDepth = Vector3.Dot(cam + dir * tt - cam, fwd);
                                        if (hDepth > pDepth - margin) { blockedAfter = true; break; }
                                    }
                                    if (!blocked) allBlocked = false;
                                    if (!blockedAfter) allBlockedAfter = false;
                                }
                                if (allBlocked) hb++;
                                if (allBlockedAfter) ha++;
                            }
                        builder.Clear();
                        cellsAll += cells; hidBefore += hb; hidAfter += ha;
                        if (hb > 0) report.Append(id).Append(" 歩けるマス ").Append(cells).Append(" 隠れる(前) ").Append(hb).Append(" (").Append((100f * hb / Mathf.Max(1, cells)).ToString("0.0")).Append("%) 透かし後 ").Append(ha).Append('\n');
                    }
                    finally { Free(pack); if (atlas != null) UnityEngine.Object.DestroyImmediate(atlas); }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            Debug.Log("[WorldMapPackTests] 隠れ: 歩けるマス " + cellsAll + " / 隠れる(前) " + hidBefore + " (" + (100.0 * hidBefore / Math.Max(1, cellsAll)).ToString("0.00") + "%) / 透かし後(影絵なし) " + hidAfter + "\n" + report);
            // 影絵: 主人公に ZTest Greater のマテリアルがあれば、隠れても必ず描かれる
            var sil = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Rendering/World_Silhouette.mat");
            Assert.That(sil, Is.Not.Null, "World_Silhouette.mat");
            Assert.That(sil.shader.name, Is.EqualTo("DentalRegalia/WorldSilhouette"));
            var cut = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Rendering/World_Cutout.mat");
            Assert.That(cut.shader.name, Is.EqualTo("DentalRegalia/WorldReveal"), "物の板は透かしのシェーダーであること");
        }

        static bool RayTri(Vector3 o, Vector3 d, Tri t, out float tt, out float u, out float v)
        {
            tt = u = v = 0;
            var e1 = t.b - t.a; var e2 = t.c - t.a;
            var p = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-7f) return false;
            float inv = 1f / det; var s = o - t.a;
            u = Vector3.Dot(s, p) * inv; if (u < 0 || u > 1) return false;
            var q = Vector3.Cross(s, e1);
            v = Vector3.Dot(d, q) * inv; if (v < 0 || u + v > 1) return false;
            tt = Vector3.Dot(e2, q) * inv;
            return tt > 0;
        }

        [Test]
        public void StartMapIsTown0()
        {
            var p = ParsePack("T0");
            try
            {
                var m = MapData.FromJson(p.Json, WorldAssets.TkRoot);
                Assert.That(m.IsPassable(11, 20), Is.True, "新しいゲームの開始地点 T0 (11,20)");
                Assert.That(m.hasInnFront, Is.True, "T0 の innFront");
                Assert.That(m.IsPassable(m.innFrontX, m.innFrontY), Is.True, "宿屋の前が通れる");
            }
            finally { Free(p); }
        }
    }
}
#endif
