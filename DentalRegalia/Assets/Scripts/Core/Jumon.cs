using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

/// <summary>
/// ふっかつのじゅもん(TK kinri.js JUMON)。TK と同じ文字・同じ形なので、ツクール版と Unity 版のどちらで出しても、もう片方で読める。
/// 中身: {"s": S}(TK の記録 S)→ JSON → deflate → 64 文字のひらがな。先頭 4 バイト(0x44, 版, 1, 圧縮の印)、末尾に CRC32。
/// 記録の形は TK と Unity で違うので <see cref="ToTk"/> / <see cref="FromTk"/> で写す。片方にしか無い物も捨てずに運ぶ:
///  - TK だけの物 → extraJson の "tk"(旗の元の値 flags、ほかの欄 top、空で在った欄 has)
///  - Unity だけの物 → S の "hd"(extraJson の知らない欄 extra、倒したボスの記録のうち旗から分からない物 beaten)
/// </summary>
public static class Jumon
{
    public const int Ed = 1;   // 1=ツクール版。同じ冒険を行き来できるように、Unity 版も同じ番号
    public const string Alphabet = "あいうえおかきくけこさしすせそたちつてとなにぬねのはひふへほまみむめもやゆよらりるれろわをんがぎぐげござじずぜぞだでどばびぶべぼ";
    const string Bad = "じゅもんが ちがいます。\n(1文字でも ちがうと 読めません。コピーした 文字列を そのまま 貼りつけてください)";

    // ================= 文字 =================
    static uint Crc32(byte[] b, int n)
    {
        uint c = 0xFFFFFFFF;
        for (int i = 0; i < n; i++) { c ^= b[i]; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; }
        return c ^ 0xFFFFFFFF;
    }

    static string ToKana(byte[] u8)
    {
        var s = new StringBuilder(u8.Length * 4 / 3 + 2); int acc = 0, bits = 0;
        foreach (var x in u8) { acc = (acc << 8) | x; bits += 8; while (bits >= 6) { bits -= 6; s.Append(Alphabet[(acc >> bits) & 63]); } acc &= (1 << bits) - 1; }
        if (bits > 0) s.Append(Alphabet[(acc << (6 - bits)) & 63]);
        return s.ToString();
    }

    static byte[] FromKana(string s)
    {
        var o = new byte[s.Length * 6 / 8]; int acc = 0, bits = 0, n = 0;
        for (int i = 0; i < s.Length && n < o.Length; i++) { acc = (acc << 6) | Alphabet.IndexOf(s[i]); bits += 6; if (bits >= 8) { bits -= 8; o[n++] = (byte)(acc >> bits); } acc &= (1 << bits) - 1; }
        return o;
    }

    /// <summary>入力のゆれをならす: カタカナ→ひらがな、空白・改行・記号は無視。ファイルを丸ごと貼った時は区切り線より下だけ。</summary>
    public static string Normalize(string t)
    {
        var lines = (t ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'); int from = 0;
        for (int i = 0; i < lines.Length; i++) { var l = lines[i].Trim(' ', '\t'); if (l.Length >= 5 && l.All(c => c == '-')) from = i + 1; }
        var sb = new StringBuilder();
        for (int i = from; i < lines.Length; i++)
            foreach (var c0 in lines[i]) { char c = c0 >= 'ァ' && c0 <= 'ヶ' ? (char)(c0 - 0x60) : c0; if (Alphabet.IndexOf(c) >= 0) sb.Append(c); }
        return sb.ToString();
    }

    /// <summary>5文字ずつ区切り、6組(30文字)ごとに改行。</summary>
    public static string Pretty(string k)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < k.Length; i += 5) { if (i > 0) sb.Append(i % 30 == 0 ? '\n' : ' '); sb.Append(k, i, Math.Min(5, k.Length - i)); }
        return sb.ToString();
    }

    public static string EncodeJson(string json, int ed = Ed)
    {
        var raw = new UTF8Encoding(false).GetBytes(json); byte flag = 0; var body = raw;
        try
        {
            using (var ms = new MemoryStream())
            {
                using (var z = new DeflateStream(ms, CompressionLevel.Optimal, true)) z.Write(raw, 0, raw.Length);
                var c = ms.ToArray();
                if (c.Length > 0 && c.Length < raw.Length && Same(Inflate(c, 0, c.Length), raw)) { body = c; flag = 1; }
            }
        }
        catch (Exception) { }   // 縮められない環境では そのまま(TK も 同じ)
        var all = new byte[body.Length + 8]; all[0] = 0x44; all[1] = (byte)ed; all[2] = 1; all[3] = flag; Array.Copy(body, 0, all, 4, body.Length);
        uint crc = Crc32(all, all.Length - 4); for (int i = 0; i < 4; i++) all[all.Length - 4 + i] = (byte)(crc >> (24 - i * 8));
        return ToKana(all);
    }
    static bool Same(byte[] a, byte[] b) { if (a == null || a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }

    /// <summary>読めなければ null を返し、err に理由(TK と同じ文)。</summary>
    public static JObject Decode(string text, out string err, int ed = Ed)
    {
        err = null; var k = Normalize(text);
        if (k.Length < 16) { err = "じゅもんが みじかすぎます。"; return null; }
        var all = FromKana(k); int n = all.Length - 4;
        if (all.Length < 9) { err = "じゅもんが みじかすぎます。"; return null; }
        uint c = ((uint)all[n] << 24) | ((uint)all[n + 1] << 16) | ((uint)all[n + 2] << 8) | all[n + 3];
        if (Crc32(all, n) != c || all[0] != 0x44 || ToKana(all) != k) { err = Bad; return null; }
        if (all[1] != ed) { err = all[1] == 1 ? "これは ツクール版の じゅもんです。" : all[1] == 2 ? "これは v3の じゅもんです。" : "この 版の じゅもんでは ありません。"; return null; }
        if (all[2] != 1) { err = "この じゅもんの 形式には まだ 対応していません。"; return null; }
        byte[] raw;
        if ((all[3] & 1) != 0) { try { raw = Inflate(all, 4, n - 4); } catch (Exception) { raw = null; } if (raw == null) { err = "じゅもんを 展開できませんでした。"; return null; } }
        else { raw = new byte[n - 4]; Array.Copy(all, 4, raw, 0, raw.Length); }
        try { return Parse(Encoding.UTF8.GetString(raw)); } catch (Exception) { err = "じゅもんの 中身を 読めませんでした。"; return null; }
    }
    // 日付らしい 文字列を 日付に 変えない
    static JObject Parse(string t) { using (var r = new JsonTextReader(new StringReader(t)) { DateParseHandling = DateParseHandling.None }) return JObject.Load(r); }

    // 展開(RFC 1951)。どの環境でも同じに動くように自前で持つ
    static readonly int[] LBase = { 3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258 }, LExt = { 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0 },
        DBase = { 1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577 }, DExt = { 0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13 },
        COrder = { 16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15 };
    sealed class Huff
    {
        readonly int[] count = new int[16], sym;
        public Huff(int[] len, int from, int n)
        {
            sym = new int[n]; for (int i = 0; i < n; i++) count[len[from + i]]++;
            count[0] = 0; var off = new int[16]; for (int i = 1; i < 15; i++) off[i + 1] = off[i] + count[i];
            for (int i = 0; i < n; i++) if (len[from + i] != 0) sym[off[len[from + i]]++] = i;
        }
        public int Read(Func<int, int> bits)
        {
            int code = 0, first = 0, index = 0;
            for (int l = 1; l <= 15; l++) { code |= bits(1); int c = count[l]; if (code - c < first) return sym[index + code - first]; index += c; first = (first + c) << 1; code <<= 1; }
            throw new InvalidDataException();
        }
    }
    public static byte[] Inflate(byte[] src, int at, int len)
    {
        var o = new List<byte>(len * 6); int pos = at, end = at + len, buf = 0, cnt = 0;
        int Bits(int n) { while (cnt < n) { if (pos >= end) throw new InvalidDataException(); buf |= src[pos++] << cnt; cnt += 8; } int v = buf & ((1 << n) - 1); buf >>= n; cnt -= n; return v; }
        bool last;
        do
        {
            last = Bits(1) == 1; int type = Bits(2);
            if (type == 0)
            {
                buf = cnt = 0; if (pos + 4 > end) throw new InvalidDataException(); int n = src[pos] | src[pos + 1] << 8; pos += 4;
                if (pos + n > end) throw new InvalidDataException(); for (int i = 0; i < n; i++) o.Add(src[pos++]); continue;
            }
            Huff lh, dh; var ln = new int[320];
            if (type == 1)
            {
                for (int i = 0; i < 288; i++) ln[i] = i < 144 ? 8 : i < 256 ? 9 : i < 280 ? 7 : 8; for (int i = 0; i < 30; i++) ln[288 + i] = 5;
                lh = new Huff(ln, 0, 288); dh = new Huff(ln, 288, 30);
            }
            else if (type == 2)
            {
                int nl = Bits(5) + 257, nd = Bits(5) + 1, nc = Bits(4) + 4; var cl = new int[19]; for (int i = 0; i < nc; i++) cl[COrder[i]] = Bits(3);
                var ch = new Huff(cl, 0, 19); int j = 0;
                while (j < nl + nd)
                {
                    int s = ch.Read(Bits); if (s < 16) { ln[j++] = s; continue; }
                    int v = 0, rep; if (s == 16) { if (j == 0) throw new InvalidDataException(); v = ln[j - 1]; rep = 3 + Bits(2); } else if (s == 17) rep = 3 + Bits(3); else rep = 11 + Bits(7);
                    if (j + rep > nl + nd) throw new InvalidDataException(); while (rep-- > 0) ln[j++] = v;
                }
                lh = new Huff(ln, 0, nl); dh = new Huff(ln, nl, nd);
            }
            else throw new InvalidDataException();
            while (true)
            {
                int s = lh.Read(Bits); if (s < 256) { o.Add((byte)s); continue; }
                if (s == 256) break; s -= 257; if (s >= 29) throw new InvalidDataException();
                int n = LBase[s] + Bits(LExt[s]), d = dh.Read(Bits); if (d >= 30) throw new InvalidDataException(); d = DBase[d] + Bits(DExt[d]);
                if (d > o.Count || o.Count > 8000000) throw new InvalidDataException(); for (int i = 0, b = o.Count - d; i < n; i++) o.Add(o[b + i]);
            }
        } while (!last);
        return o.ToArray();
    }

    // ================= 記録の形 =================
    static readonly string[] Dirs = { "down", "left", "right", "up" }, Slots = { "w", "s", "h", "a" };
    // partyJson と TK で 名前も 形も 同じ 欄 / 名前の 一覧(TK は {名前:1})/ extraJson と 同じ 欄
    static readonly string[] PartyInt = { "kills", "battles", "lastTown", "repel" }, PartyObj = { "kz", "tac", "ans" }, PartySet = { "wk", "tips", "nouse" },
        ExtraSame = { "bond", "seenBoss", "nkNames", "noEq", "kidGold0", "kidGanz", "kidCarry", "enc" };
    static readonly HashSet<string> Known = new HashSet<string>(new[] { "v", "mapVer", "name", "party", "mem", "gold", "items", "equips", "keys", "flags", "step", "map", "towns", "duns", "chests", "time", "diff", "saved", "hd" }
        .Concat(PartyInt).Concat(PartyObj).Concat(PartySet).Concat(ExtraSame));

    static JObject Obj(string json) { try { return string.IsNullOrEmpty(json) ? new JObject() : Parse(json); } catch (Exception) { return new JObject(); } }
    static bool Truthy(JToken v) => v != null && v.Type != JTokenType.Null && v.Type != JTokenType.Undefined && !(v.Type == JTokenType.Boolean && !(bool)v) && !((v.Type == JTokenType.Integer || v.Type == JTokenType.Float) && (double)v == 0) && !(v.Type == JTokenType.String && (string)v == "");
    static bool Empty(JToken t) => t == null || t.Type == JTokenType.Null || (t is JContainer c && c.Count == 0);
    static JObject SetOf(IEnumerable<string> k) { var o = new JObject(); foreach (var x in k) o[x] = 1; return o; }

    /// <summary>倒したボスの記録のうち、旗から分かる分(WorldManager.RecordBossWin と同じ決まり)。</summary>
    static List<string> BeatenFromFlags(Func<string, bool> on)
    {
        var l = new List<string>(); for (int r = 0; r < 8; r++) if (on("boss" + r)) l.Add(r.ToString());
        if (on("boss8")) { l.Add("8"); l.Add("9"); } if (on("boss9")) l.Add("10");
        if (on("ura_gaius")) l.Add("ura:gaius"); if (on("ura_clear")) { l.Add("ura:c1"); l.Add("ura:c2"); l.Add("ura:c3"); }
        return l;
    }
    static bool IsValueFlag(string f, out string key, out int v)
    {
        key = null; v = 0; int i = f.LastIndexOf('#'); if (i <= 0 || !int.TryParse(f.Substring(i + 1), out v)) return false; key = f.Substring(0, i); return true;
    }

    /// <summary>Unity の記録 → TK の S。</summary>
    public static JObject ToTk(SaveData d)
    {
        JObject p = Obj(d.partyJson), x = Obj(d.extraJson), tk = x["tk"] as JObject ?? new JObject(), top = tk["top"] as JObject, rawF = tk["flags"] as JObject ?? new JObject();
        var has = new HashSet<string>((tk["has"] as JArray ?? new JArray()).Select(t => (string)t));
        var s = new JObject { ["v"] = 1, ["mapVer"] = 3, ["name"] = d.heroName ?? "アリア" };
        void Opt(string k, JToken v) { if (v != null && v.Type != JTokenType.Null && (!Empty(v) || has.Contains(k))) s[k] = v.DeepClone(); }

        var party = new JArray(); var mem = new JObject();
        foreach (var list in new[] { "members", "benched" })
            foreach (var m in (p[list] as JArray ?? new JArray()).OfType<JObject>())
            {
                var eq = new JObject(); foreach (var k in Slots) eq[k] = (m["eq"] as JObject)?[k]?.DeepClone() ?? JValue.CreateNull();
                if (list == "members") party.Add((string)m["id"]);
                mem[(string)m["id"]] = new JObject { ["id"] = m["id"], ["lv"] = m["lv"], ["exp"] = m["exp"], ["hp"] = m["hp"], ["mp"] = m["mp"], ["eq"] = eq, ["seed"] = m["seed"]?.DeepClone() ?? new JObject(), ["st"] = new JObject() };
            }
        s["party"] = party; s["mem"] = mem; s["gold"] = d.gold;
        foreach (var k in new[] { "items", "equips" }) s[k] = p[k]?.DeepClone() ?? new JObject();
        s["keys"] = p["keys"]?.DeepClone() ?? new JArray();

        // 旗
        var f = new JObject(); var on = new HashSet<string>(d.flags ?? new List<string>()); var val = new Dictionary<string, int>(); JArray towns = new JArray(), duns = new JArray(); var dg = new JObject();
        foreach (var k in on) if (IsValueFlag(k, out var bk, out var bv)) val[bk] = bv;
        foreach (var q in rawF.Properties())   // もとの 値の まま 使える 物(1 と true、false など)
            if (Truthy(q.Value) == on.Contains(q.Name) && (!val.TryGetValue(q.Name, out var v) || (q.Value.Type == JTokenType.Integer && (int)q.Value == v))) f[q.Name] = q.Value.DeepClone();
        foreach (var k in d.flags ?? new List<string>())
        {
            if (k.StartsWith("town:") && int.TryParse(k.Substring(5), out var t)) towns.Add(t);
            else if (k.StartsWith("dun:") && int.TryParse(k.Substring(4), out var u)) duns.Add(u);
            else if (k.StartsWith("dg:")) dg[k.Substring(3)] = 1;
            else if (IsValueFlag(k, out _, out _)) { }
            else if (f[k] == null) f[k] = val.TryGetValue(k, out var v) ? new JValue(v) : new JValue(true);
        }
        foreach (var kv in val) if (f[kv.Key] == null) f[kv.Key] = kv.Value;   // 0番を 答えた 旗
        if (on.Contains("nk_rot")) f["nk_rot"] = Enumerable.Range(0, 3).Count(i => on.Contains("nk_rot_" + i));   // TK は 数えた 数
        if (dg.Count > 0 || has.Contains("flags.dg")) { var od = tk["dg"] as JObject; if (od != null) foreach (var q in dg.Properties().ToList()) if (od[q.Name] != null) dg[q.Name] = od[q.Name].DeepClone(); f["dg"] = dg; }
        foreach (var k in new[] { "ss", "qx" }) if (!Empty(x[k]) || has.Contains("flags." + k)) f[k] = x[k]?.DeepClone() ?? new JObject();
        s["flags"] = f; s["step"] = d.step;

        if (!towns.Any(t => (int)t == 0)) towns.AddFirst(0);
        s["map"] = new JObject { ["id"] = string.IsNullOrEmpty(d.mapId) ? "T0" : d.mapId, ["x"] = d.x, ["y"] = d.y, ["dir"] = Dirs[Math.Max(0, Math.Min(3, d.dir))] };
        s["towns"] = towns; Opt("duns", duns); s["chests"] = SetOf(d.openedChests ?? new List<string>());
        double ms = tk["time"] != null ? (double)tk["time"] : -1; s["time"] = ms >= 0 && (int)Math.Floor(ms / 1000) == d.playSeconds ? tk["time"].DeepClone() : new JValue((long)d.playSeconds * 1000);
        foreach (var k in PartyInt) s[k] = p[k]?.DeepClone() ?? 0;
        s["enc"] = 20; s["crowns"] = 0; s["diff"] = string.IsNullOrEmpty(d.difficulty) ? "normal" : d.difficulty;
        foreach (var k in PartyObj) Opt(k, p[k]);
        foreach (var k in PartySet) Opt(k, SetOf((p[k] as JArray ?? new JArray()).Select(t => (string)t)));
        foreach (var k in ExtraSame) Opt(k, x[k]);
        if (d.savedAtUnix > 0) { long sv = (long?)tk["saved"] ?? 0; s["saved"] = sv / 1000 == d.savedAtUnix ? sv : d.savedAtUnix * 1000; }
        if (top != null) foreach (var q in top.Properties()) s[q.Name] = q.Value.DeepClone();

        // TK に 置き場の 無い 物
        var hd = new JObject(); var ex = new JObject(); foreach (var q in x.Properties()) if (q.Name != "tk" && q.Name != "ss" && q.Name != "qx" && !ExtraSame.Contains(q.Name)) ex[q.Name] = q.Value.DeepClone();
        if (ex.Count > 0) hd["extra"] = ex;
        var known = BeatenFromFlags(on.Contains); var beaten = (d.beatenBosses ?? new List<string>()).Where(b => !known.Contains(b)).ToList(); if (beaten.Count > 0) hd["beaten"] = new JArray(beaten);
        if (hd.Count > 0) s["hd"] = hd;
        return s;
    }

    /// <summary>TK の S → Unity の記録。形がちがえば null。</summary>
    public static SaveData FromTk(JObject s)
    {
        if (s == null || !(s["mem"] is JObject mem) || !(s["party"] is JArray party) || party.Count == 0 || !(mem["hero"] is JObject) || party.Any(t => !(mem[(string)t] is JObject))) return null;
        var d = new SaveData { heroName = (string)s["name"] ?? "アリア", gold = (int)Math.Min(int.MaxValue, (double?)s["gold"] ?? 0), step = (int?)s["step"] ?? 0, difficulty = (string)s["diff"] ?? "normal" };
        JObject tk = new JObject(), x = new JObject(), top = new JObject(), rawF = new JObject(); var has = new JArray();
        if (s["map"] is JObject m && m["id"] != null) { d.mapId = (string)m["id"]; d.x = (int?)m["x"] ?? -1; d.y = (int?)m["y"] ?? -1; d.dir = Math.Max(0, Array.IndexOf(Dirs, (string)m["dir"])); }

        if (((int?)s["mapVer"] ?? 1) < 3 && d.mapId.Length > 1 && (d.mapId[0] == 'T' || d.mapId[0] == 'I')) { d.mapId = "T" + (int.TryParse(d.mapId.Substring(1).Split('_')[0], out var tr) ? tr : 0); d.x = d.y = -1; }   // 古い 地図の 記録(TK fixLoaded)
        void Flag(string k) { if (!d.flags.Contains(k)) d.flags.Add(k); }
        foreach (var q in (s["flags"] as JObject ?? new JObject()).Properties())
        {
            var v = q.Value;
            if (q.Name == "ss" || q.Name == "qx") { if (Empty(v)) has.Add("flags." + q.Name); else x[q.Name] = v.DeepClone(); continue; }
            if (q.Name == "dg" && v is JObject g) { if (g.Count == 0) has.Add("flags.dg"); else { tk["dg"] = g.DeepClone(); foreach (var e in g.Properties()) if (Truthy(e.Value)) Flag("dg:" + e.Name); } continue; }
            if (Truthy(v)) Flag(q.Name);
            if (q.Name.StartsWith("s2_") && v.Type == JTokenType.Integer) Flag(q.Name + "#" + (int)v);   // 答えた 番号(StoryState.SetValue)
            if (!(v.Type == JTokenType.Boolean && (bool)v)) rawF[q.Name] = v.DeepClone();
        }
        foreach (var t in s["towns"] as JArray ?? new JArray()) Flag("town:" + (int)t);
        if (s["duns"] is JArray ds) { if (ds.Count == 0) has.Add("duns"); foreach (var t in ds) Flag("dun:" + (int)t); }
        d.openedChests = (s["chests"] as JObject ?? new JObject()).Properties().Where(q => Truthy(q.Value)).Select(q => q.Name).ToList();
        // 裏の 盾・冠を 持っていれば、その 主は 倒している(TK nakama.js fixLoaded。古い 記録の 補い)
        bool Own(string id) => (double?)(s["equips"] as JObject)?[id] > 0 || mem.Properties().Any(q => ((q.Value as JObject)?["eq"] as JObject)?.Properties().Any(e => (string)e.Value == id) == true);
        if (Own("uraShield") || Own("uraCrown")) Flag("ura_gaius"); if (Own("uraCrown")) Flag("ura_clear");
        d.beatenBosses = BeatenFromFlags(d.flags.Contains);

        JArray members = new JArray(), benched = new JArray();
        JObject Mem(JObject o)
        {
            var eq = new JObject(); foreach (var k in Slots) eq[k] = (o["eq"] as JObject)?[k]?.DeepClone() ?? JValue.CreateNull();
            return new JObject { ["id"] = o["id"], ["lv"] = o["lv"], ["exp"] = o["exp"] ?? 0, ["hp"] = o["hp"], ["mp"] = o["mp"], ["eq"] = eq, ["seed"] = o["seed"]?.DeepClone() ?? new JObject() };
        }
        foreach (var t in party) members.Add(Mem((JObject)mem[(string)t]));
        foreach (var q in mem.Properties()) if (q.Value is JObject o && !party.Any(t => (string)t == q.Name)) benched.Add(Mem(o));
        var p = new JObject { ["v"] = 1, ["members"] = members, ["items"] = s["items"]?.DeepClone() ?? new JObject(), ["equips"] = s["equips"]?.DeepClone() ?? new JObject(), ["keys"] = s["keys"]?.DeepClone() ?? new JArray(), ["benched"] = benched };
        foreach (var k in PartyInt) p[k] = s[k] != null ? (int)(double)s[k] : 0;
        p["diff"] = d.difficulty;
        foreach (var k in PartyObj) { if (s[k] is JObject o) { p[k] = o.DeepClone(); if (o.Count == 0) has.Add(k); } }
        foreach (var k in PartySet) if (s[k] is JObject o) { p[k] = new JArray(o.Properties().Where(q => Truthy(q.Value)).Select(q => q.Name)); if (o.Count == 0) has.Add(k); }
        d.partyJson = p.ToString(Formatting.None);

        foreach (var k in ExtraSame) if (s[k] != null) { if (Empty(s[k])) has.Add(k); else x[k] = s[k].DeepClone(); }
        double ms = (double?)s["time"] ?? 0; d.playSeconds = (int)Math.Floor(ms / 1000); if (s["time"] != null) tk["time"] = s["time"].DeepClone();
        if (s["saved"] != null) { long sv = (long)(double)s["saved"]; d.savedAtUnix = sv / 1000; tk["saved"] = sv; }
        foreach (var q in s.Properties()) if (!Known.Contains(q.Name)) top[q.Name] = q.Value.DeepClone();
        if (s["hd"] is JObject hd)
        {
            if (hd["extra"] is JObject ex) foreach (var q in ex.Properties()) if (x[q.Name] == null) x[q.Name] = q.Value.DeepClone();
            if (hd["beaten"] is JArray be) foreach (var b in be) if (!d.beatenBosses.Contains((string)b)) d.beatenBosses.Add((string)b);
        }
        if (rawF.Count > 0) tk["flags"] = rawF; if (top.Count > 0) tk["top"] = top; if (has.Count > 0) tk["has"] = has;
        x["tk"] = tk; d.extraJson = x.ToString(Formatting.None);
        return d;
    }

    /// <summary>今の冒険のじゅもん。</summary>
    public static string Make(SaveData d) => EncodeJson(new JObject { ["s"] = ToTk(d) }.ToString(Formatting.None));
    /// <summary>じゅもん → 記録。読めなければ null と理由。</summary>
    public static SaveData Read(string text, out string err)
    {
        var o = Decode(text, out err); if (o == null) return null;
        SaveData d = null; try { d = FromTk(o["s"] as JObject); } catch (Exception) { }
        if (d == null || string.IsNullOrEmpty(d.mapId)) { err = "じゅもんの 中身が ちがいます。"; return null; }
        return d;
    }
}
