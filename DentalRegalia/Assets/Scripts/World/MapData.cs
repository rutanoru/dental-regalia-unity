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
        /// <summary>TK の 物の 名前(props の k / furn の k)と 置いた 升。灯りの 位置に 使う。無ければ null / -1。</summary>
        public string key; public int tx = -1, ty = -1;
        /// <summary>MapPack 形式: atlas の中の位置(px、左上原点)。</summary>
        public bool hasRect;
        /// <summary>WorldRoomVariants が置いた物。別のアトラス(room_variants_atlas)の絵。</summary>
        public bool alt;
        public float rx, ry, rw, rh;
    }

    /// <summary>S.step ごとの台詞(linesByStep の 1 区間)。</summary>
    [Serializable]
    public class StepLines
    {
        public int from, to;
        public string[] lines;
        /// <summary>この段階での移動先(dest)。無ければ hasDest=false(台詞だけ)。</summary>
        public bool hasDest;
        public string destMap;
        public int destX, destY;
        public bool destHasDir;
        public Dir destDir;
        public bool Contains(int step) => step >= from && step <= to;
    }

    /// <summary>段階の範囲 [from, to]。</summary>
    [Serializable]
    public struct StepRange
    {
        public int from, to;
        public bool Contains(int step) => step >= from && step <= to;
    }

    /// <summary>はい/いいえ などの問い(asks の 1 つ)。</summary>
    [Serializable]
    public class AskData
    {
        public string text;
        public string[] choices;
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
        /// <summary>Story の ExtraPeople で 後から置いた人(drmp には無い)。</summary>
        public bool isExtra;
        /// <summary>wander / stroll の人は家から range マスの範囲を歩く。</summary>
        public bool wander;
        public int wanderRange = 2;
        /// <summary>話しかけても向きを変えない(門番など)。</summary>
        public bool fixDir;
        /// <summary>踏んだ時に起動(扉・場所移動・床の仕掛け)。</summary>
        public bool onTouch;
        /// <summary>宝箱(chest: key,item,gold,name)。</summary>
        public bool hasChest;
        public string chestKey, chestItem, chestName;
        /// <summary>chest.kind: "item" / "equip" / null(お金)。</summary>
        public string chestKind;
        /// <summary>chest.n(個数。0 以下は 1 個)。</summary>
        public int chestN;
        public int chestGold;
        /// <summary>この段階の間だけ出る(steps)。null なら いつも出る。</summary>
        public List<StepRange> steps;
        /// <summary>問い(asks)。</summary>
        public List<AskData> asks;
        /// <summary>ボスの troopId("boss&lt;n&gt;" / "ura:&lt;key&gt;")。ボスでなければ null。</summary>
        public string bossTroop;
        /// <summary>教会・学院。</summary>
        public bool church, academy;
        /// <summary>cond.flag: この旗が立っている時だけ出る。hideWhen.flag: この旗が立ったら出ない。</summary>
        public string condFlag, hideFlag;
        /// <summary>店(shopId)。空なら店ではない。</summary>
        public string shop;
        /// <summary>宿の値段(負なら宿ではない)。</summary>
        public int inn = -1;
        /// <summary>spr.type(person / char / chest / barrier / glow / mon / uraW ...)。</summary>
        public string sprType;
        /// <summary>条件つき(TK の cond。光の魔法陣はボス撃破後だけ)。</summary>
        public bool conditional;
        public List<StepLines> linesByStep;
        /// <summary>書き出し側が足した未知の項目もここで読める。</summary>
        [NonSerialized] public Dictionary<string, object> raw;
        string m_json;
        /// <summary>このイベントの JSON(Story の TryHandle などへ渡す)。</summary>
        public string Json { get { if (m_json == null) m_json = raw != null ? MiniJson.Serialize(raw) : "{}"; return m_json; } }

        /// <summary>段階 step に合う台詞(linesByStep → lines)。</summary>
        public string[] LinesForStep(int step)
        {
            if (linesByStep != null)
                foreach (var sl in linesByStep)
                    if (step >= sl.from && step <= sl.to && sl.lines != null) return sl.lines;
            return lines;
        }

        /// <summary>段階 step の linesByStep の区間(無ければ null)。</summary>
        public StepLines StepEntry(int step)
        {
            if (linesByStep != null)
                foreach (var sl in linesByStep)
                    if (sl.Contains(step)) return sl;
            return null;
        }

        /// <summary>段階 step で出ているか(steps が無ければ いつも)。</summary>
        public bool VisibleAt(int step)
        {
            if (steps == null || steps.Count == 0) return true;
            foreach (var r in steps) if (r.Contains(step)) return true;
            return false;
        }

        public bool IsBoss => !string.IsNullOrEmpty(bossTroop);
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
        /// <summary>読んだ 絵の 名(ふつうは id と 同じ。主を 鎮めた 後の 迷宮は id_after)。</summary>
        public string packId;
        public string name;
        public string kind;
        public string role;
        public int region;
        public int w, h;
        public int ts = 48;
        public string pass;
        public string ground;
        public List<MapObjectData> objects = new List<MapObjectData>();
        public List<MapEventData> events = new List<MapEventData>();
        public string bgm, bgs;
        public int encounterRegion;
        public float encounterRate;
        public int encounterStepsBase;
        public List<MapLightData> lights = new List<MapLightData>();
        /// <summary>町の宿屋の前(全滅して目を覚ます所)。</summary>
        public bool hasInnFront;
        public int innFrontX, innFrontY;
        /// <summary>TK dgAmbient の暗さ(書き出しの "dg")。dgDark &lt; 0 なら書き出しに無い(地方の表で代わり)。</summary>
        public float dgDark = -1f, dgPr;
        public Color dgDc = Color.black;
        public bool hasDgDc;
        public string dgTheme;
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

        /// <summary>TK tiles.js の T(タイル番号 → 名前)。</summary>
        static readonly Dictionary<int, string> TkTiles = new Dictionary<int, string>
        {
            {0,"GROUND"},{1,"GROUND2"},{2,"ROAD"},{3,"TREE"},{4,"WATER"},{5,"MOUNT"},{6,"BRIDGE"},{7,"ROCK"},{8,"FLOWER"},{9,"EDGE"},
            {10,"PAVE"},{11,"TGRASS"},{12,"TWALL"},{13,"BLD"},{14,"DOOR"},{15,"FOUNT"},{16,"TTREE"},{17,"TFLOWER"},{18,"TEXIT"},{19,"WELL"},
            {30,"FLOOR"},{31,"IWALL"},{32,"COUNTER"},{33,"CARPET"},{34,"OBJ"},{35,"MAT"},{36,"CIRCLE"},
            {50,"DFLOOR"},{51,"DWALL"},{52,"STAIRD"},{53,"STAIRU"},{54,"DHAZ"},{55,"DPILLAR"},{56,"DCIRCLE"},{57,"VOID"},
        };

        /// <summary>出来事 1 つ(drmp の events の要素、または Story の ExtraPeople の JSON)を解く。</summary>
        public static MapEventData ParseEvent(Dictionary<string, object> ed, int index, string mapId)
        {
            var e = new MapEventData
            {
                raw = ed,
                index = index,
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

            var lbs = ed.Arr("linesByStep");
            if (lbs != null)
            {
                e.linesByStep = new List<StepLines>();
                foreach (var o2 in lbs)
                {
                    if (!(o2 is Dictionary<string, object> sd)) continue;
                    var sl = new StepLines { from = sd.Int("from", 0), to = sd.Has("to") ? sd.Int("to") : 999 };
                    var la = sd.Arr("lines");
                    if (la != null) { var ls2 = new List<string>(); foreach (var l in la) if (l != null) ls2.Add(l.ToString()); sl.lines = ls2.ToArray(); }
                    var dd = sd.Obj("dest");
                    if (dd != null && !string.IsNullOrEmpty(dd.Str("map")))
                    {
                        sl.hasDest = true; sl.destMap = dd.Str("map"); sl.destX = dd.Int("x"); sl.destY = dd.Int("y");
                        sl.destHasDir = dd.Get("dir") != null; sl.destDir = DirUtil.Parse(dd.Get("dir"));
                    }
                    e.linesByStep.Add(sl);
                }
            }
            var spr = ed.Obj("spr");
            if (spr != null) e.sprType = spr.Str("type");
            e.conditional = ed.Bool("conditional");
            e.condFlag = ed.Obj("cond")?.Str("flag");
            e.hideFlag = ed.Obj("hideWhen")?.Str("flag");
            var ch = ed.Obj("chest");
            if (ch != null)
            {
                e.hasChest = true;
                e.chestKey = ch.Str("key"); e.chestItem = ch.Str("item"); e.chestName = ch.Str("name"); e.chestGold = ch.Int("gold");
                e.chestKind = ch.Str("kind"); e.chestN = ch.Int("n");
            }
            var sts = ed.Arr("steps");
            if (sts != null)
            {
                e.steps = new List<StepRange>();
                foreach (var o2 in sts)
                    if (o2 is Dictionary<string, object> rd) e.steps.Add(new StepRange { from = rd.Int("from", 0), to = rd.Has("to") ? rd.Int("to") : 999 });
            }
            var aks = ed.Arr("asks");
            if (aks != null)
            {
                e.asks = new List<AskData>();
                foreach (var o2 in aks)
                {
                    if (!(o2 is Dictionary<string, object> ad)) continue;
                    var a = new AskData { text = ad.Str("text", "") };
                    var cs = ad.Arr("choices"); var cl = new List<string>();
                    if (cs != null) foreach (var c in cs) if (c != null) cl.Add(c.ToString());
                    a.choices = cl.ToArray();
                    e.asks.Add(a);
                }
            }
            // ボス: boss(数値 n → "boss<n>"、文字列はそのまま)、uraBoss(→ "ura:<key>")
            var bv = ed.Get("boss");
            if (bv is double bn) e.bossTroop = "boss" + (int)bn;
            else if (bv is string bs && bs.Length > 0) e.bossTroop = bs.StartsWith("boss") || bs.Contains(":") ? bs : "boss" + bs;
            var uv = ed.Get("uraBoss");
            if (uv is string us && us.Length > 0) e.bossTroop = us.StartsWith("ura:") ? us : "ura:" + us;
            else if (uv is double un) e.bossTroop = "ura:c" + (int)un;
            if (ed.Get("kidBoss") is string kb && kb.Length > 0) e.bossTroop = "kid:" + mapId;
            e.church = ed.Get("church") != null && !(ed.Get("church") is bool cb0 && !cb0);
            e.academy = ed.Get("academy") != null && !(ed.Get("academy") is bool ab0 && !ab0);
            if (ed.Has("shop")) e.shop = ed.Str("shop");
            if (ed.Has("inn")) e.inn = ed.Int("inn");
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
            if (e.IsBoss && e.kind != "boss" && (e.kind == "other" || e.kind == "npc" || e.kind == "")) e.kind = "boss";
            // 通せんぼ: 明示があればそれ、無ければ 人/宝箱/絵のある物は塞ぐ、移動系は塞がない
            if (ed.Has("block")) e.block = ed.Bool("block");
            else
            {
                bool moveKind = e.onTouch || e.kind == "transfer" || e.kind == "door" || e.kind == "touch" || e.kind == "stair" || e.kind == "stairs";
                e.block = !moveKind && (e.npc || !string.IsNullOrEmpty(e.sprite));
            }
            return e;
        }

        /// <summary>objects の 1 件を読む。</summary>
        public static MapObjectData ObjectFrom(Dictionary<string, object> od)
        {
            var mo = new MapObjectData
            {
                sprite = od.Str("sprite"),
                x = (float)od.Num("x"),
                y = (float)od.Num("y"),
                w = (float)od.Num("w"),
                h = (float)od.Num("h"),
                layer = od.Str("layer", "stand"),
                key = od.Str("key"),
            };
            var cell = od.Obj("tile"); if (cell != null) { mo.tx = (int)cell.Num("x"); mo.ty = (int)cell.Num("y"); }
            mo.footY = od.Has("footY") ? (float)od.Num("footY") : mo.y + mo.h;
            var rc = od.Obj("rect");
            if (rc != null)
            {
                mo.hasRect = true;
                mo.rx = (float)rc.Num("x"); mo.ry = (float)rc.Num("y");
                mo.rw = (float)rc.Num("w", mo.w); mo.rh = (float)rc.Num("h", mo.h);
            }
            return mo;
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
                role = d.Str("role"),
                region = d.Has("region") ? d.Int("region") : d.Int("r"),
                w = d.Int("w"),
                h = d.Int("h"),
                ts = d.Int("ts", 48),
                ground = d.Str("ground"),
                bgm = d.Str("bgm"), bgs = d.Str("bgs"),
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

            var dg = d.Obj("dg");
            if (dg != null)
            {
                if (dg.Has("dark")) m.dgDark = (float)dg.Num("dark");
                if (dg.Has("pr")) m.dgPr = (float)dg.Num("pr");
                m.dgTheme = dg.Str("th");
                var dcs = dg.Str("dc");
                if (!string.IsNullOrEmpty(dcs))
                {
                    var pr = dcs.Split(',');
                    if (pr.Length >= 3 && float.TryParse(pr[0], out float cr) && float.TryParse(pr[1], out float cg) && float.TryParse(pr[2], out float cb))
                    { m.dgDc = new Color(cr / 255f, cg / 255f, cb / 255f); m.hasDgDc = true; }
                }
            }

            var inf = d.Obj("innFront");
            if (inf != null) { m.hasInnFront = true; m.innFrontX = inf.Int("x"); m.innFrontY = inf.Int("y"); }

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
            if (m.tileNames.Count == 0)   // 書き出しに無ければ TK tiles.js の T 表
                foreach (var kv in TkTiles) m.tileNames[kv.Key] = kv.Value;

            var objs = d.Arr("objects");
            if (objs != null)
            {
                foreach (var o in objs)
                {
                    if (!(o is Dictionary<string, object> od)) continue;
                    m.objects.Add(ObjectFrom(od));
                }
            }

            var evs = d.Arr("events");
            if (evs != null)
            {
                int idx = 0;
                foreach (var o in evs)
                {
                    if (!(o is Dictionary<string, object> ed)) continue;
                    var e = ParseEvent(ed, idx++, m.id);
                    m.events.Add(e);
                }
            }
            return m;
        }
    }
}
