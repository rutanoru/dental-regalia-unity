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
