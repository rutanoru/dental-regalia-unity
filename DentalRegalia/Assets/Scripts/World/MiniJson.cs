using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DentalRegalia.World
{
    /// <summary>
    /// 型の揺れ(数値/文字列/省略)に強い小さな JSON 読み取り器。
    /// object = Dictionary&lt;string,object&gt; / List&lt;object&gt; / string / double / bool / null。
    /// </summary>
    public static class MiniJson
    {
        public static object Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            int i = 0;
            // BOM
            if (json[0] == '\uFEFF') i = 1;
            var v = ParseValue(json, ref i);
            return v;
        }

        static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        static object ParseValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) throw new FormatException("JSON: unexpected end");
            char c = s[i];
            switch (c)
            {
                case '{': return ParseObject(s, ref i);
                case '[': return ParseArray(s, ref i);
                case '"': return ParseString(s, ref i);
                case 't': i += 4; return true;
                case 'f': i += 5; return false;
                case 'n': i += 4; return null;
                default: return ParseNumber(s, ref i);
            }
        }

        static Dictionary<string, object> ParseObject(string s, ref int i)
        {
            var d = new Dictionary<string, object>();
            i++; // {
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) throw new FormatException("JSON: unterminated object");
                if (s[i] == '}') { i++; return d; }
                if (s[i] == ',') { i++; continue; }
                string key = ParseString(s, ref i);
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ':') i++;
                d[key] = ParseValue(s, ref i);
            }
        }

        static List<object> ParseArray(string s, ref int i)
        {
            var l = new List<object>();
            i++; // [
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) throw new FormatException("JSON: unterminated array");
                if (s[i] == ']') { i++; return l; }
                if (s[i] == ',') { i++; continue; }
                l.Add(ParseValue(s, ref i));
            }
        }

        static string ParseString(string s, ref int i)
        {
            if (s[i] != '"') throw new FormatException("JSON: expected string at " + i);
            i++;
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c == '\\' && i < s.Length)
                {
                    char e = s[i++];
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'u':
                            sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
                            i += 4; break;
                        default: sb.Append(e); break;
                    }
                }
                else sb.Append(c);
            }
            throw new FormatException("JSON: unterminated string");
        }

        static object ParseNumber(string s, ref int i)
        {
            int st = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            if (i == st) throw new FormatException("JSON: bad char '" + s[i] + "' at " + i);
            return double.Parse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        // ---- 取り出しの補助(型の揺れを吸収) ----
        public static object Get(this Dictionary<string, object> d, string key)
        {
            if (d == null) return null;
            return d.TryGetValue(key, out var v) ? v : null;
        }

        public static string Str(this Dictionary<string, object> d, string key, string def = null)
        {
            var v = d.Get(key);
            if (v == null) return def;
            if (v is string s) return s;
            if (v is double n) return n.ToString(CultureInfo.InvariantCulture);
            if (v is bool b) return b ? "true" : "false";
            return def;
        }

        public static double Num(this Dictionary<string, object> d, string key, double def = 0)
        {
            var v = d.Get(key);
            if (v is double n) return n;
            if (v is bool b) return b ? 1 : 0;
            if (v is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var r)) return r;
            return def;
        }

        public static int Int(this Dictionary<string, object> d, string key, int def = 0)
        {
            return (int)Math.Round(d.Num(key, def));
        }

        public static bool Bool(this Dictionary<string, object> d, string key, bool def = false)
        {
            var v = d.Get(key);
            if (v is bool b) return b;
            if (v is double n) return n != 0;
            if (v is string s) return s == "true" || s == "1";
            return def;
        }

        public static bool Has(this Dictionary<string, object> d, string key)
        {
            return d != null && d.TryGetValue(key, out var v) && v != null;
        }

        public static Dictionary<string, object> Obj(this Dictionary<string, object> d, string key)
        {
            return d.Get(key) as Dictionary<string, object>;
        }

        public static List<object> Arr(this Dictionary<string, object> d, string key)
        {
            return d.Get(key) as List<object>;
        }

        /// <summary>Parse の結果(辞書・配列・文字列・数・真偽・null)を JSON 文字列へ戻す。</summary>
        public static string Serialize(object v)
        {
            var sb = new StringBuilder();
            Write(sb, v);
            return sb.ToString();
        }

        static void Write(StringBuilder sb, object v)
        {
            switch (v)
            {
                case null: sb.Append("null"); return;
                case string s: WriteStr(sb, s); return;
                case bool b: sb.Append(b ? "true" : "false"); return;
                case double n: sb.Append(n.ToString("R", CultureInfo.InvariantCulture)); return;
                case float f: sb.Append(((double)f).ToString("R", CultureInfo.InvariantCulture)); return;
                case int i: sb.Append(i.ToString(CultureInfo.InvariantCulture)); return;
                case long l: sb.Append(l.ToString(CultureInfo.InvariantCulture)); return;
                case Dictionary<string, object> d:
                    {
                        sb.Append('{'); bool first = true;
                        foreach (var kv in d) { if (!first) sb.Append(','); first = false; WriteStr(sb, kv.Key); sb.Append(':'); Write(sb, kv.Value); }
                        sb.Append('}'); return;
                    }
                case System.Collections.IList l2:
                    {
                        sb.Append('['); for (int k = 0; k < l2.Count; k++) { if (k > 0) sb.Append(','); Write(sb, l2[k]); }
                        sb.Append(']'); return;
                    }
                default: WriteStr(sb, v.ToString()); return;
            }
        }

        static void WriteStr(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
