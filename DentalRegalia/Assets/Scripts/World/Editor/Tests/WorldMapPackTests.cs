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
            foreach (var f in Directory.GetFiles(MapsDir, "*.drmp")) if (!f.EndsWith(WorldMapSource.AfterSuffix + ".drmp")) ids.Add(Path.GetFileNameWithoutExtension(f));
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

        /// <summary>歩き回る人は 戸口と その となりに 入らない(カストの 道具屋の 戸口に 人が 立つと 店に 入れなかった)</summary>
        [Test]
        public void WanderersKeepDoorwaysClear()
        {
            var t3 = ParsePack("T3"); var m3 = MapData.FromJson(t3.Json, WorldAssets.TkRoot); Free(t3);
            Assert.That(WorldManager.ByDoor(m3, 12, 17) && WorldManager.ByDoor(m3, 12, 18), Is.True, "T3 の 道具屋の 戸口");
            for (int r = 0; r < 8; r++)
            {
                var p = ParsePack("T" + r); var m = MapData.FromJson(p.Json, WorldAssets.TkRoot); Free(p);
                int doors = 0, free = 0;
                for (int y = 0; y < m.h; y++) for (int x = 0; x < m.w; x++)
                {
                    if (!m.IsPassable(x, y)) continue;
                    if (m.TileName(x, y) == "DOOR") doors++;
                    if (!WorldManager.ByDoor(m, x, y)) free++;
                }
                foreach (var e in m.events) if (e.IsTransfer && !e.block) Assert.That(WorldManager.ByDoor(m, e.x, e.y), Is.True, m.id + " " + e.x + "," + e.y);
                Assert.That(doors + m.events.FindAll(e => e.IsTransfer && !e.block).Count, Is.GreaterThan(3), m.id + " の 戸口"); Assert.That(free, Is.GreaterThan(200), m.id + " の 歩ける 所");
            }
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

        // ---------------- 暗さの検査 ----------------

        static float TkHole(float x, float r, float dark)
        {
            float g = x < 0.18f * r ? 1f : Mathf.Max(0f, 1f - (x - 0.18f * r) / (0.82f * r));
            return 1f - dark + 0.95f * dark * g;
        }

        /// <summary>
        /// 迷宮(kind=dungeon。D・K・U)すべてで WorldLighting.Apply を実際に呼び、床の明るさ(元の絵に対する割合、sRGB)を
        /// シェーダへ渡した暗さと穴の値から計算して、TK(dc を dark の濃さで重ね、主人公の所を穴で抜く)と比べる。
        /// 灯りから 0〜4 マス(横と手前の平均)で差が 0.005 以内であること。霧なし・空と横の環境光が同じことも確かめる。
        /// </summary>
        [Test]
        public void DungeonBrightnessMatchesTk()
        {
            var go = new GameObject("WorldMapPackTests_Light");
            var pl = new GameObject("P").transform;
            var report = new StringBuilder("[WorldMapPackTests] 暗さ: id dark pr | 灯りの外 / 中心 / 2マス / 4マス(Unity 予想←TK)\n");
            float worst = 0f; string worstId = ""; int n = 0, withDg = 0;
            var prevSky = RenderSettings.ambientSkyColor; var prevEq = RenderSettings.ambientEquatorColor; var prevGr = RenderSettings.ambientGroundColor; var prevFog = RenderSettings.fog;
            try
            {
                var lit = go.AddComponent<WorldLighting>();
                foreach (var id in AllPackIds())
                {
                    MapPack pack = null;
                    try
                    {
                        pack = ParsePack(id);
                        var m = MapData.FromJson(pack.Json, WorldAssets.TkRoot);
                        bool dun = m.kind == "dungeon";
                        if (!dun && id != "T7") continue;
                        pl.position = MapBuilder.CellFoot(m.w / 2, m.h / 2);
                        lit.Apply(m, pl, null);
                        var amb = RenderSettings.ambientSkyColor.linear;
                        float ambY = 0.2126f * amb.r + 0.7152f * amb.g + 0.0722f * amb.b;
                        if (!dun)
                        {
                            report.Append(id).Append(" (町) 環境光(線形) ").Append(ambY.ToString("0.000")).Append(" 空気=").Append(lit.MoodName).Append('\n');
                            continue;
                        }
                        n++; if (m.dgDark >= 0f) withDg++;
                        Assert.That(RenderSettings.ambientSkyColor, Is.EqualTo(RenderSettings.ambientEquatorColor), id + " 空と横の環境光は同じ");
                        Assert.That(RenderSettings.fog, Is.False, id + " 霧なし");
                        // 主人公の穴(シェーダへ渡した値)を TK の式と比べる
                        var dk = Shader.GetGlobalVector("_DRDark"); var hs = Shader.GetGlobalVectorArray("_DRHoles");
                        Assert.That(dk.y, Is.EqualTo(1f), id + " 迷宮の暗さが有効"); Assert.That(lit.HoleCount, Is.GreaterThanOrEqualTo(1), id);
                        float dark = m.dgDark >= 0f ? m.dgDark : dk.x, prT = m.dgPr > 0f ? m.dgPr / m.ts : hs[0].z;
                        report.Append(id).Append(' ').Append(dark.ToString("0.00")).Append(' ').Append((prT * 48f).ToString("0")).Append(" 灯り ").Append(lit.HoleCount).Append(" |");
                        foreach (float x in new[] { 30f, 0f, 2f, 4f })
                        {
                            float u = 1f - dk.x * (1f - hs[0].w * WorldLighting.HoleShape(x, hs[0].z)), t = TkHole(x, prT, dark);
                            float diff = Mathf.Abs(u - t);
                            if (diff > worst) { worst = diff; worstId = id + " x=" + x; }
                            report.Append(' ').Append(u.ToString("0.00")).Append('←').Append(t.ToString("0.00"));
                        }
                        report.Append('\n');
                    }
                    finally { Free(pack); }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go); UnityEngine.Object.DestroyImmediate(pl.gameObject);
                RenderSettings.ambientSkyColor = prevSky; RenderSettings.ambientEquatorColor = prevEq; RenderSettings.ambientGroundColor = prevGr; RenderSettings.fog = prevFog;
            }
            report.Append("迷宮 ").Append(n).Append(" (dg あり ").Append(withDg).Append(") 最大の差 ").Append(worst.ToString("0.000")).Append(" (").Append(worstId).Append(')');
            Debug.Log(report.ToString());
            Assert.That(worst, Is.LessThan(0.005f), worstId);
        }

        /// <summary>
        /// 町 T0〜T7・フィールド F0〜F9 で Apply を呼び、日なたの床(太陽 + 環境光)と日かげ(環境光のみ)の明るさ(元の絵に対する sRGB の倍率)を出す。
        /// 日なたが 1.1 倍を超えないこと(シェーダの頭打ちとは別に、光の合計でも収まっていること)。
        /// </summary>
        [Test]
        public void OutdoorSunlitWithinCap()
        {
            var go = new GameObject("WorldMapPackTests_Sun");
            var sunGo = new GameObject("Sun"); var sun = sunGo.AddComponent<Light>(); sun.type = LightType.Directional;
            var pl = new GameObject("P").transform;
            var report = new StringBuilder("[WorldMapPackTests] 日なた: id 空気 | 日なた / 日かげ(元の絵の倍率) 太陽 環境光の倍率(調整)\n");
            float worst = 0f; string worstId = "";
            var prevSky = RenderSettings.ambientSkyColor; var prevEq = RenderSettings.ambientEquatorColor; var prevGr = RenderSettings.ambientGroundColor; var prevFog = RenderSettings.fog;
            try
            {
                var lit = go.AddComponent<WorldLighting>(); lit.sun = sun;
                foreach (var id in AllPackIds())
                {
                    if (!(id.Length == 2 && (id[0] == 'T' || id[0] == 'F'))) continue;
                    MapPack pack = null;
                    try
                    {
                        pack = ParsePack(id);
                        var m = MapData.FromJson(pack.Json, WorldAssets.TkRoot);
                        lit.Apply(m, pl, null);
                        var a = RenderSettings.ambientSkyColor.linear; float amb = 0.2126f * a.r + 0.7152f * a.g + 0.0722f * a.b;
                        var sc = sun.color.linear; float sl = (0.2126f * sc.r + 0.7152f * sc.g + 0.0722f * sc.b) * sun.intensity * Mathf.Max(0f, Vector3.Dot(-sun.transform.forward, Vector3.up));
                        float lit1 = Mathf.Pow(amb + sl, 1f / 2.2f), shade = Mathf.Pow(amb, 1f / 2.2f);
                        if (lit1 > worst) { worst = lit1; worstId = id; }
                        report.Append(id).Append(' ').Append(lit.MoodName).Append(" | ").Append(lit1.ToString("0.00")).Append(" / ").Append(shade.ToString("0.00"))
                            .Append(" 太陽 ").Append(sun.intensity.ToString("0.00")).Append(" 調整 ").Append(lit.SunlitFit.x.ToString("0.00")).Append(',').Append(lit.SunlitFit.y.ToString("0.00")).Append('\n');
                    }
                    finally { Free(pack); }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go); UnityEngine.Object.DestroyImmediate(sunGo); UnityEngine.Object.DestroyImmediate(pl.gameObject);
                RenderSettings.ambientSkyColor = prevSky; RenderSettings.ambientEquatorColor = prevEq; RenderSettings.ambientGroundColor = prevGr; RenderSettings.fog = prevFog;
            }
            report.Append("最大 ").Append(worst.ToString("0.000")).Append(" (").Append(worstId).Append(')');
            Debug.Log(report.ToString());
            Assert.That(worst, Is.LessThanOrEqualTo(WorldLighting.OutdoorMaxLit + 0.005f), worstId);
        }

        /// <summary>
        /// 影が足元から始まること: T0 の太陽の向きで、足の下端(feet.json の余白を引いた板の点)の影の位置を計算し、
        /// URP の深さのずらし(PC_RPAsset: 影の距離・解像度・Depth/Normal Bias、ソフト影なら 2.5 倍)で足が地面へ押される分も足して、
        /// 足元からの距離が 0.05 マス以内であること。足元の丸い影(TK drawShadow)が足元の真下にあることも確かめる。
        /// </summary>
        [Test]
        public void ShadowStartsAtFeet()
        {
            var go = new GameObject("WorldMapPackTests_Feet");
            var sunGo = new GameObject("Sun"); var sun = sunGo.AddComponent<Light>(); sun.type = LightType.Directional;
            var report = new StringBuilder("[WorldMapPackTests] 足元の影: ");
            var prevEff = WorldAssets.EffectMaterial;
            var prevSky = RenderSettings.ambientSkyColor; var prevEq = RenderSettings.ambientEquatorColor; var prevGr = RenderSettings.ambientGroundColor; var prevFog = RenderSettings.fog;
            float worst = 0f; string worstId = "";
            try
            {
                var builder = go.AddComponent<MapBuilder>();
                var pack = ParsePack("T0");
                MapData m;
                try { m = MapData.FromJson(pack.Json, WorldAssets.TkRoot); builder.Build(new LoadedMap { Map = m, Ground = pack.Ground, Atlas = pack.Atlas }); }
                finally { Free(pack); }
                var lit = go.AddComponent<WorldLighting>(); lit.sun = sun;
                lit.Apply(m, null, null);
                if (WorldAssets.EffectMaterial == null)
                    WorldAssets.EffectMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/World_Particle.mat");
                var L = -sun.transform.forward;   // 光の来る向き
                float elev = Mathf.Asin(Mathf.Clamp01(L.y));
                var rp = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
                float texel = 2f * rp.shadowDistance / rp.mainLightShadowmapResolution;   // 大きめの見積もり
                float soft = rp.supportsSoftShadows ? 2.5f : 1f;
                float depthPush = rp.shadowDepthBias * texel * soft;                           // 光と逆向きへ
                float normalPush = rp.shadowNormalBias * texel * soft * 1.4142f * (1f - Mathf.Clamp01(L.y));   // 板の法線(上)の逆へ
                float sink = depthPush * Mathf.Sin(elev) + normalPush;                         // 足が地面へ沈む高さ → その分の脚は影を落とさない
                report.Append("太陽の高さ ").Append((elev * Mathf.Rad2Deg).ToString("0")).Append("° 影の 1 点 ").Append(texel.ToString("0.000")).Append(" 沈み ").Append(sink.ToString("0.0000")).Append(" | ");
                foreach (var sheetName in new[] { "chars/party_hero", "chars/npc1", "chars/guard", "chars/king", "chars/party_ganz" })
                {
                    var tex = WorldAssets.LoadTexture(WorldAssets.TkRoot, sheetName);
                    if (tex == null) { report.Append(sheetName).Append(" 無し; "); continue; }
                    var cgo = new GameObject("C_" + sheetName); cgo.transform.SetParent(go.transform, false);
                    var ch = cgo.AddComponent<WorldCharacter>();
                    ch.Setup(builder, tex, m.ts, builder.standTilt, Color.white);
                    ch.Place(10, 10, Dir.Down);
                    var board = cgo.transform.Find("Board");
                    Assert.That(board, Is.Not.Null);
                    float pad = WorldAssets.FeetPad(tex.name) / (float)m.ts;
                    float fh = board.localScale.y;
                    var feet = board.TransformPoint(new Vector3(0f, fh > 0f ? pad / fh : 0f, 0f));   // 足の下端(絵の不透明な一番下)
                    var foot = cgo.transform.position;                                               // 足元(地面)
                    // 足の下端の影: 光の向きの逆へたどって地面(y=0)に当たる所。沈んだ分(sink)より上の脚から影が始まる
                    float hStart = Mathf.Max(0f, sink - feet.y);
                    var p0 = new Vector3(feet.x, feet.y + hStart, feet.z);
                    var shadowStart = p0 - L * (p0.y / Mathf.Max(0.05f, L.y));
                    float dist = new Vector2(shadowStart.x - foot.x, shadowStart.z - foot.z).magnitude;
                    float blob = ch.FootShadow != null ? new Vector2(ch.FootShadow.transform.position.x - foot.x, ch.FootShadow.transform.position.z - foot.z).magnitude : -1f;
                    report.Append(sheetName.Substring(6)).Append(" 足の下端 y=").Append(feet.y.ToString("0.000")).Append(" 影の始まり ").Append(dist.ToString("0.000")).Append("マス 丸い影 ").Append(blob.ToString("0.000")).Append("; ");
                    Assert.That(ch.FootShadow, Is.Not.Null, sheetName + " 足元の丸い影");
                    Assert.That(blob, Is.LessThan(0.01f), sheetName + " 丸い影は足元に");
                    if (dist > worst) { worst = dist; worstId = sheetName; }
                }
            }
            finally
            {
                WorldAssets.EffectMaterial = prevEff;
                UnityEngine.Object.DestroyImmediate(go); UnityEngine.Object.DestroyImmediate(sunGo);
                RenderSettings.ambientSkyColor = prevSky; RenderSettings.ambientEquatorColor = prevEq; RenderSettings.ambientGroundColor = prevGr; RenderSettings.fog = prevFog;
            }
            report.Append("最大 ").Append(worst.ToString("0.000")).Append(" (").Append(worstId).Append(')');
            Debug.Log(report.ToString());
            Assert.That(worst, Is.LessThan(0.05f), worstId);
        }

        static float SceneFloat(string yaml, string key, float def)
        {
            var mm = System.Text.RegularExpressions.Regex.Match(yaml, "\\n  " + key + ": ([-0-9.eE]+)");
            return mm.Success && float.TryParse(mm.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : def;
        }

        /// <summary>
        /// 全マップで、歩ける端のマス(端から 2 マス以内)と、移動先(出来事の to と段階の dest)すべてに主人公を立たせ、
        /// WorldCamera.ComputeFocus(World.unity の値)で注視点を決めて、主人公のマスの中心が 画面の左右の端から 1.5 マス以上、
        /// 上下の端から 1.5 マス(画面では sin(pitch) 倍)以上 内側にあることを 960x540・844x390・640x480 で確かめる。会話中(talkScreenY)も確かめる。
        /// </summary>
        [Test]
        public void PlayerAlwaysOnScreen()
        {
            var yaml = File.ReadAllText("Assets/Scenes/World.unity");
            int at = yaml.IndexOf("  pitch: ", StringComparison.Ordinal);
            var cy = at >= 0 ? yaml.Substring(at - 1, Math.Min(2000, yaml.Length - at + 1)) : "";
            float pitch = SceneFloat(cy, "pitch", 40f), fov = SceneFloat(cy, "fieldOfView", 24f), dist = SceneFloat(cy, "distance", 18f), edge = SceneFloat(cy, "edgeMargin", 1f);
            float talkY = SceneFloat(cy, "talkScreenY", 0.4f), margin = SceneFloat(cy, "playerMargin", 1.5f);
            var look = new Vector3(0f, 0.6f, 0f);
            var lm = System.Text.RegularExpressions.Regex.Match(cy, "lookOffset: \\{x: ([-0-9.]+), y: ([-0-9.]+), z: ([-0-9.]+)\\}");
            if (lm.Success) look = new Vector3(float.Parse(lm.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), float.Parse(lm.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), float.Parse(lm.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture));
            var screens = new[] { new Vector2(960, 540), new Vector2(844, 390), new Vector2(640, 480) };
            var maps = new Dictionary<string, MapData>();
            foreach (var id in AllPackIds())
            {
                var pack = ParsePack(id);
                try { maps[id] = MapData.FromJson(pack.Json, WorldAssets.TkRoot); } finally { Free(pack); }
            }
            var points = new Dictionary<string, HashSet<(int, int)>>();
            foreach (var kv in maps)
            {
                var m = kv.Value; var set = new HashSet<(int, int)>(); points[kv.Key] = set;
                for (int y = 0; y < m.h; y++) for (int x = 0; x < m.w; x++)
                    if ((x <= 1 || y <= 1 || x >= m.w - 2 || y >= m.h - 2) && m.IsPassable(x, y)) set.Add((x, y));
            }
            int dests = 0;
            foreach (var m in maps.Values)
                foreach (var e in m.events)
                {
                    if (!string.IsNullOrEmpty(e.toMap) && points.TryGetValue(e.toMap, out var s1)) { s1.Add((e.toX, e.toY)); dests++; }
                    if (e.linesByStep != null) foreach (var st in e.linesByStep) if (st.hasDest && st.destMap != null && points.TryGetValue(st.destMap, out var s2)) { s2.Add((st.destX, st.destY)); dests++; }
                }
            float p = pitch * Mathf.Deg2Rad, half = fov * 0.5f * Mathf.Deg2Rad;
            var rot = Quaternion.Euler(pitch, 0f, 0f); Vector3 fwd = rot * Vector3.forward, up = rot * Vector3.up;
            long checks = 0; int bad = 0; float worst = 99f; string worstAt = ""; var badList = new StringBuilder();
            foreach (var kv in points)
            {
                var m = maps[kv.Key];
                foreach (var (x, y) in kv.Value)
                {
                    if (!m.InBounds(x, y)) continue;
                    var foot = MapBuilder.CellFoot(x, y);
                    var cc = WorldCamera.PlayerCellCenter(foot);
                    foreach (var scr in screens)
                        foreach (float talk in new[] { 0.5f, talkY })
                        {
                            float aspect = scr.x / scr.y;
                            var f = WorldCamera.ComputeFocus(foot, cc, true, m.w, m.h, aspect, pitch, fov, dist, look, edge, margin, talk);
                            var cam = f - fwd * dist; var d = cc - cam;
                            float D = Vector3.Dot(d, fwd), lx = d.x, ly = Vector3.Dot(d, up);
                            float pxPerUnit = scr.y / (2f * D * Mathf.Tan(half));
                            float sx = scr.x * 0.5f + lx * pxPerUnit, sy = scr.y * 0.5f - ly * pxPerUnit;
                            float mx = margin * pxPerUnit, my = margin * Mathf.Sin(p) * pxPerUnit;
                            float room = Mathf.Min(Mathf.Min(sx - mx, scr.x - mx - sx), Mathf.Min(sy - my, scr.y - my - sy)) / pxPerUnit;   // マス
                            checks++;
                            if (room < worst) { worst = room; worstAt = kv.Key + "(" + x + "," + y + ") " + scr.x + "x" + scr.y + (talk < 0.5f ? " 会話" : ""); }
                            if (room < -0.01f) { bad++; if (bad <= 10) badList.Append(kv.Key).Append('(').Append(x).Append(',').Append(y).Append(") ").Append(scr.x).Append('x').Append(scr.y).Append(talk < 0.5f ? " 会話" : "").Append(" 画面 ").Append(sx.ToString("0")).Append(',').Append(sy.ToString("0")).Append("; "); }
                        }
                }
            }
            Debug.Log("[WorldMapPackTests] 主人公は画面内: 確認 " + checks + " (移動先 " + dests + ") 外れ " + bad + " 余り最小 " + worst.ToString("0.00") + " マス @" + worstAt + "\n" + badList);
            Assert.That(bad, Is.EqualTo(0), badList.ToString());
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
