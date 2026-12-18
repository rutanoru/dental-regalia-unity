using System;
using System.Collections.Generic;
using UnityEngine;

namespace DentalRegalia.World
{
    /// <summary>歩行シートの行順(TK/MV: 下・左・右・上)と同じ並び。</summary>
    public enum Dir { Down = 0, Left = 1, Right = 2, Up = 3 }

    public static class DirUtil
    {
        /// <summary>マス座標(TK の x,y。y は下向きに増える)での差分。</summary>
        public static Vector2Int Delta(Dir d)
        {
            switch (d)
            {
                case Dir.Down: return new Vector2Int(0, 1);
                case Dir.Left: return new Vector2Int(-1, 0);
                case Dir.Right: return new Vector2Int(1, 0);
                default: return new Vector2Int(0, -1);
            }
        }

        public static Dir Opposite(Dir d)
        {
            switch (d)
            {
                case Dir.Down: return Dir.Up;
                case Dir.Up: return Dir.Down;
                case Dir.Left: return Dir.Right;
                default: return Dir.Left;
            }
        }

        public static Dir FromDelta(int dx, int dy)
        {
            if (Math.Abs(dx) > Math.Abs(dy)) return dx > 0 ? Dir.Right : Dir.Left;
            return dy > 0 ? Dir.Down : Dir.Up;
        }

        /// <summary>"down"/"left"/"right"/"up"、MV 方式の 2/4/6/8、0..3 のどれでも受ける。</summary>
        public static Dir Parse(object v, Dir def = Dir.Down)
        {
            if (v == null) return def;
            if (v is string s)
            {
                switch (s.Trim().ToLowerInvariant())
                {
                    case "down": case "d": case "s": case "south": case "2": return Dir.Down;
                    case "left": case "l": case "w": case "west": case "4": return Dir.Left;
                    case "right": case "r": case "e": case "east": case "6": return Dir.Right;
                    case "up": case "u": case "n": case "north": case "8": return Dir.Up;
                }
                return def;
            }
            if (v is double n)
            {
                int i = (int)n;
                switch (i)
                {
                    case 2: return Dir.Down;
                    case 4: return Dir.Left;
                    case 6: return Dir.Right;
                    case 8: return Dir.Up;
                    case 0: return Dir.Down;
                    case 1: return Dir.Left;
                    case 3: return Dir.Up;
                }
            }
            return def;
        }

        public static string Name(Dir d)
        {
            switch (d)
            {
                case Dir.Down: return "down";
                case Dir.Left: return "left";
                case Dir.Right: return "right";
                default: return "up";
            }
        }
    }

    [Serializable]
    public class MapObjectData
    {
        public string sprite;
        public float x, y, w, h, footY;
        public string layer; // stand / flat / upper
    }

    [Serializable]
    public class MapEventData
    {
        public int index;
        public int x, y;
        public Dir dir;
        public string sprite;
        public bool npc;
        public string[] lines;
        public string kind;
        public bool hasTo;
        public string toMap;
        public int toX, toY;
        public bool toHasDir;
        public Dir toDir;
        public bool block;
        /// <summary>wander / stroll の人は家から range マスの範囲を歩く。</summary>
        public bool wander;
        public int wanderRange = 2;
        /// <summary>話しかけても向きを変えない(門番など)。</summary>
        public bool fixDir;
        /// <summary>踏んだ時に起動(扉・場所移動・床の仕掛け)。</summary>
        public bool onTouch;
        /// <summary>書き出し側が足した未知の項目もここで読める。</summary>
        [NonSerialized] public Dictionary<string, object> raw;

        public bool HasLines => lines != null && lines.Length > 0;
        public bool IsTransfer => hasTo && !string.IsNullOrEmpty(toMap);
    }

    /// <summary>マップに置く光(TK の lights: 画素座標・半径・色)。</summary>
    [Serializable]
    public class MapLightData
    {
        public float x, y, r;
        public Color color = Color.white;
    }

    [Serializable]
    public class MapData
    {
        public string id;
        public string name;
        public string kind;
        public int w, h;
        public int ts = 48;
        public string pass;
        public string ground;
        public List<MapObjectData> objects = new List<MapObjectData>();
        public List<MapEventData> events = new List<MapEventData>();
        public string bgm;
        public int encounterRegion;
        public float encounterRate;
        public int encounterStepsBase;
        public List<MapLightData> lights = new List<MapLightData>();
        /// <summary>TK のタイル番号(w*h)。無ければ null。</summary>
        public int[] tiles;
        /// <summary>タイル番号 → 名前(COUNTER など)。</summary>
        [NonSerialized] public Dictionary<int, string> tileNames = new Dictionary<int, string>();
        /// <summary>この JSON を読んだ Resources 内のルート("TK" や "WorldTest")。sprite パスはここからの相対。</summary>
        public string resourceRoot;
        [NonSerialized] public Dictionary<string, object> raw;

        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < w && y < h;

        /// <summary>TK のタイル名(tiles と tileNames があれば)。範囲外や不明は null。</summary>
        public string TileName(int x, int y)
        {
            if (tiles == null || !InBounds(x, y)) return null;
            int i = y * w + x;
            if (i >= tiles.Length) return null;
            return tileNames.TryGetValue(tiles[i], out var n) ? n : null;
        }

        /// <summary>pass 文字列での判定('1'=歩ける)。範囲外は通れない。</summary>
        public bool IsPassable(int x, int y)
        {
            if (!InBounds(x, y)) return false;
            if (string.IsNullOrEmpty(pass)) return true;
            int i = y * w + x;
            if (i >= pass.Length) return false;
            return pass[i] == '1';
        }

        public static MapData FromJson(string json, string root)
        {
            var d = MiniJson.Parse(json) as Dictionary<string, object>;
            if (d == null) throw new FormatException("map json is not an object");
            var m = new MapData
            {
                raw = d,
                resourceRoot = root,
                id = d.Str("id", ""),
                name = d.Str("name", ""),
                kind = d.Str("kind", "town"),
                w = d.Int("w"),
                h = d.Int("h"),
                ts = d.Int("ts", 48),
                ground = d.Str("ground"),
                bgm = d.Str("bgm"),
            };
            if (m.ts <= 0) m.ts = 48;
            // pass は 文字列 か 配列(数値/文字列) のどちらでも受ける
            var pv = d.Get("pass");
            if (pv is string ps) m.pass = ps;
            else if (pv is List<object> pl)
            {
                var sb = new System.Text.StringBuilder(pl.Count);
                foreach (var o in pl)
                {
                    bool ok = o is double n ? n != 0 : o is bool b ? b : (o as string) == "1";
                    sb.Append(ok ? '1' : '0');
                }
                m.pass = sb.ToString();
            }

            var enc = d.Obj("encounter");
            if (enc != null)
            {
                m.encounterRegion = enc.Int("region");
                m.encounterRate = (float)enc.Num("rate");
                m.encounterStepsBase = enc.Int("stepsBase");
            }

            var lts = d.Arr("lights");
            if (lts != null)
            {
                foreach (var o in lts)
                {
                    if (!(o is Dictionary<string, object> ld)) continue;
                    var ml = new MapLightData { x = (float)ld.Num("x"), y = (float)ld.Num("y"), r = (float)ld.Num("r", 64) };
                    var cs = ld.Str("color");
                    if (!string.IsNullOrEmpty(cs))
                    {
                        var parts = cs.Split(',');
                        if (parts.Length >= 3 && float.TryParse(parts[0], out var cr) && float.TryParse(parts[1], out var cg) && float.TryParse(parts[2], out var cb))
                            ml.color = new Color(cr / 255f, cg / 255f, cb / 255f);
                        else if (ColorUtility.TryParseHtmlString(cs, out var hc)) ml.color = hc;
                    }
                    m.lights.Add(ml);
                }
            }

            var tl = d.Arr("tiles");
            if (tl != null)
            {
                m.tiles = new int[tl.Count];
                for (int k = 0; k < tl.Count; k++) m.tiles[k] = tl[k] is double tn ? (int)tn : -1;
            }
            var tn2 = d.Obj("tileNames");
            if (tn2 != null)
                foreach (var kv in tn2)
                    if (int.TryParse(kv.Key, out var tid) && kv.Value is string tname) m.tileNames[tid] = tname;

            var objs = d.Arr("objects");
            if (objs != null)
            {
                foreach (var o in objs)
                {
                    if (!(o is Dictionary<string, object> od)) continue;
                    var mo = new MapObjectData
                    {
                        sprite = od.Str("sprite"),
                        x = (float)od.Num("x"),
                        y = (float)od.Num("y"),
                        w = (float)od.Num("w"),
                        h = (float)od.Num("h"),
                        layer = od.Str("layer", "stand"),
                    };
                    mo.footY = od.Has("footY") ? (float)od.Num("footY") : mo.y + mo.h;
                    m.objects.Add(mo);
                }
            }

            var evs = d.Arr("events");
            if (evs != null)
            {
                int idx = 0;
                foreach (var o in evs)
                {
                    if (!(o is Dictionary<string, object> ed)) continue;
                    var e = new MapEventData
                    {
                        raw = ed,
                        index = idx++,
                        x = ed.Int("x"),
                        y = ed.Int("y"),
                        dir = DirUtil.Parse(ed.Get("dir")),
                        sprite = ed.Str("sprite"),
                        npc = ed.Bool("npc"),
                        kind = ed.Str("kind", ""),
                        wander = ed.Bool("wander") || ed.Bool("stroll"),
                        fixDir = ed.Bool("fixDir"),
                        onTouch = ed.Bool("onTouch"),
                    };
                    e.wanderRange = ed.Has("range") ? Mathf.Max(1, ed.Int("range")) : 2;
                    var lines = ed.Arr("lines");
                    if (lines != null)
                    {
                        var ls = new List<string>();
                        foreach (var l in lines) if (l != null) ls.Add(l.ToString());
                        e.lines = ls.ToArray();
                    }
                    else if (ed.Get("lines") is string one) e.lines = new[] { one };

                    var to = ed.Obj("to");
                    if (to != null)
                    {
                        e.hasTo = true;
                        e.toMap = to.Str("map");
                        e.toX = to.Int("x");
                        e.toY = to.Int("y");
                        e.toHasDir = to.Has("dir");
                        e.toDir = DirUtil.Parse(to.Get("dir"));
                    }
                    if (string.IsNullOrEmpty(e.kind)) e.kind = e.IsTransfer ? "transfer" : (e.npc ? "npc" : "");
                    // 通せんぼ: 明示があればそれ、無ければ 人/宝箱/絵のある物は塞ぐ、移動系は塞がない
                    if (ed.Has("block")) e.block = ed.Bool("block");
                    else
                    {
                        bool moveKind = e.onTouch || e.kind == "transfer" || e.kind == "door" || e.kind == "touch" || e.kind == "stair" || e.kind == "stairs";
                        e.block = !moveKind && (e.npc || !string.IsNullOrEmpty(e.sprite));
                    }
                    m.events.Add(e);
                }
            }
            return m;
        }
    }
}
