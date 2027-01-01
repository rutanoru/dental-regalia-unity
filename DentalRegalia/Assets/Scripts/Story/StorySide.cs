// サイドストーリー(10の 町の 話)・カリオスの手記・宿の夜話・旅の記録・エピローグ。TK sidestory.js。
// 中身は Assets/Resources/Story/side.json:TK の 会話関数を Tools~/ss_compile.js で 機械的に 文の木へ 直した もの。
// ここは その 木を 動かす 小さな 解釈器(TK の A.* と 同じ 意味の 呼び出しだけを 持つ)。
// 記録は GameFlow.State.extraJson の "ss"(TK S.flags.ss と 同じ 形:{st,end,keep,night,pg})。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DentalRegalia.Battle;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.Story
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class StorySide
    {
        static JObject s_root;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_root = null; ToastHook = null; PeopleChanged = null; }
        public static JObject Root
        {
            get
            {
                if (s_root == null) { var ta = Resources.Load<TextAsset>("Story/side"); s_root = ta != null ? JObject.Parse(ta.text) : new JObject(); }
                return s_root;
            }
        }
        static SaveData S => GameFlow.State;
        /// <summary>人の 顔ぶれが 変わった(TK の EVS = buildEvents(CUR))。World は ExtraPeople を 読み直す。</summary>
        public static Action PeopleChanged;
        /// <summary>顔ぶれ・物が 変わった(World が 置き直す)。</summary>
        public static void RaisePeopleChanged() { try { PeopleChanged?.Invoke(); } catch (Exception e) { Debug.LogException(e); } }
        public static Action<string> ToastHook;   // 試験用

        // ---------------- 記録(sidestory.js:72 D)----------------
        static JObject Extra() { try { return string.IsNullOrEmpty(S.extraJson) ? new JObject() : JObject.Parse(S.extraJson); } catch (Exception) { return new JObject(); } }
        static void SaveExtra(JObject j) => S.extraJson = j.ToString(Newtonsoft.Json.Formatting.None);
        static JObject Ss(JObject ex)
        {
            if (!(ex["ss"] is JObject d)) { d = new JObject(); ex["ss"] = d; }
            foreach (var k in new[] { "st", "end", "keep", "night" }) if (!(d[k] is JObject)) d[k] = new JObject();
            if (d["pg"] == null) d["pg"] = 0;
            return d;
        }
        static JObject D() => Ss(Extra());
        static void EditD(Action<JObject> f) { var ex = Extra(); f(Ss(ex)); SaveExtra(ex); }
        public static int St(string id) => D()["st"][id] is JToken t && t.Type == JTokenType.Integer ? (int)t : 0;
        public static string End(string id) => D()["end"][id] is JToken t && t.Type == JTokenType.String ? (string)t : null;
        public static bool Kept(string k) => D()["keep"][k] != null;
        public static int Pg() => (int)D()["pg"];

        // ---------------- 値 ----------------
        sealed class Fn { public JObject f; public Env env; public Func<List<object>, object> native; }
        sealed class Env
        {
            public readonly Dictionary<string, object> v = new Dictionary<string, object>(); public Env up;
            public bool TryGet(string k, out object o) { for (var e = this; e != null; e = e.up) if (e.v.TryGetValue(k, out o)) return true; o = null; return false; }
            public void Set(string k, object o) { for (var e = this; e != null; e = e.up) if (e.v.ContainsKey(k)) { e.v[k] = o; return; } v[k] = o; }
        }
        sealed class Frame { public bool ret, brk; public object val; }
        static object FromJ(JToken t)
        {
            switch (t?.Type)
            {
                case null: case JTokenType.Null: case JTokenType.Undefined: return null;
                case JTokenType.Integer: case JTokenType.Float: return (double)t;
                case JTokenType.Boolean: return (bool)t;
                case JTokenType.String: return (string)t;
                case JTokenType.Array: return ((JArray)t).Select(FromJ).ToList();
                case JTokenType.Object: return ((JObject)t).Properties().ToDictionary(p => p.Name, p => FromJ(p.Value));
            }
            return null;
        }
        static bool T(object o) => o switch { null => false, bool b => b, double d => d != 0 && !double.IsNaN(d), string s => s.Length > 0, _ => true };
        static double N(object o) => o switch { double d => d, bool b => b ? 1 : 0, null => 0, string s => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : double.NaN, _ => double.NaN };
        static string Str(object o) => o switch { null => "null", string s => s, double d => d.ToString(CultureInfo.InvariantCulture), bool b => b ? "true" : "false", _ => o.ToString() };
        static bool StrictEq(object a, object b)
        {
            if (a == null || b == null) return a == null && b == null;
            if (a is double x && b is double y) return x == y;
            if (a is string s && b is string t) return s == t;
            if (a is bool p && b is bool q) return p == q;
            return ReferenceEquals(a, b);
        }
        static int I(object o) => (int)N(o);

        // ---------------- 解釈器 ----------------
        static Env s_global;
        static Env Global()
        {
            if (s_global != null) return s_global;
            var g = new Env();
            var data = Root["data"] as JObject ?? new JObject();
            foreach (var p in data.Properties()) g.v[p.Name] = FromJ(p.Value);
            g.v["TK"] = true; g.v["Boolean"] = new Fn { native = a => T(a.Count > 0 ? a[0] : null) };
            var drs = new Dictionary<string, object>
            {
                ["SONG1"] = (string)data["SONG1"],
                ["verseRow"] = new Fn { native = a => VerseRow() }, ["songRow"] = new Fn { native = a => SongRow() },
            };
            g.v["window"] = new Dictionary<string, object> { ["DRS"] = drs };
            foreach (var p in (Root["fn"] as JObject ?? new JObject()).Properties()) g.v[p.Name] = new Fn { f = (JObject)p.Value, env = g };
            s_global = g; return g;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetGlobal() { s_global = null; }

        static object Eval(JToken e, Env env)
        {
            if (!(e is JObject o)) return null;
            if (o["s"] != null) return (string)o["s"];
            if (o["n"] != null) return (double)o["n"];
            if (o["b"] != null) return (bool)o["b"];
            if (o["nul"] != null) return null;
            if (o["v"] != null) { var k = (string)o["v"]; return env.TryGet(k, out var x) ? x : null; }
            if (o["tpl"] is JArray tp) return string.Concat(tp.Select(x => Str(Eval(x, env))));
            if (o["arr"] is JArray ar) return ar.Select(x => Eval(x, env)).ToList();
            if (o["obj"] is JObject ob) return ob.Properties().ToDictionary(p => p.Name, p => Eval(p.Value, env));
            if (o["not"] != null) return !T(Eval(o["not"], env));
            if (o["q"] != null && o["y"] != null) return T(Eval(o["q"], env)) ? Eval(o["y"], env) : Eval(o["no"], env);
            if (o["fn"] is JObject fo) return new Fn { f = fo, env = env };
            if (o["op"] != null)
            {
                var op = (string)o["op"];
                if (op == "&&") { var l = Eval(o["l"], env); return T(l) ? Eval(o["r"], env) : l; }
                if (op == "||") { var l = Eval(o["l"], env); return T(l) ? l : Eval(o["r"], env); }
                var a = Eval(o["l"], env); var b = Eval(o["r"], env);
                switch (op)
                {
                    case "===": case "==": return StrictEq(a, b);
                    case "!==": case "!=": return !StrictEq(a, b);
                    case "<": return N(a) < N(b);
                    case ">": return N(a) > N(b);
                    case "<=": return N(a) <= N(b);
                    case ">=": return N(a) >= N(b);
                    case "+": return a is string || b is string ? Str(a) + Str(b) : (object)(N(a) + N(b));
                    case "-": return N(a) - N(b);
                    case "*": return N(a) * N(b);
                    case "/": return N(a) / N(b);
                }
                throw new Exception("[side] 知らない 演算 " + op);
            }
            if (o["get"] != null)
            {
                var ob2 = Eval(o["get"], env);
                if (o["k"] != null) return Member(ob2, (string)o["k"]);
                var ix = Eval(o["i"], env);
                if (ob2 is List<object> l2) { int i = I(ix); return i >= 0 && i < l2.Count ? l2[i] : null; }
                if (ob2 is Dictionary<string, object> d2) return d2.TryGetValue(Str(ix), out var x) ? x : null;
                if (ob2 is string s2) { int i = I(ix); return i >= 0 && i < s2.Length ? s2[i].ToString() : null; }
                return null;
            }
            if (o["meth"] != null)
            {
                var ob3 = Eval(o["o"], env); var args = ((JArray)o["a"]).Select(x => Eval(x, env)).ToList(); var m = (string)o["meth"];
                return Method(ob3, m, args);
            }
            if (o["call"] != null)
            {
                var nm = (string)o["call"]; var args = ((JArray)o["a"]).Select(x => Eval(x, env)).ToList();
                if (env.TryGet(nm, out var fv) && fv is Fn f) return CallSync(f, args);
                return Native(nm, args);
            }
            throw new Exception("[side] 読めない 式 " + o.ToString(Newtonsoft.Json.Formatting.None));
        }
        static object Member(object ob, string k)
        {
            if (ob is Dictionary<string, object> d) return d.TryGetValue(k, out var x) ? x : null;
            if (ob is List<object> l && k == "length") return (double)l.Count;
            if (ob is string s && k == "length") return (double)s.Length;
            return null;
        }
        static object Method(object ob, string m, List<object> a)
        {
            if (ob is Dictionary<string, object> d && d.TryGetValue(m, out var fv) && fv is Fn f) return CallSync(f, a);
            if (ob is List<object> l)
            {
                switch (m)
                {
                    case "push": l.AddRange(a); return (double)l.Count;
                    case "unshift": l.InsertRange(0, a); return (double)l.Count;
                    case "includes": return l.Any(x => StrictEq(x, a[0]));
                    case "slice": { int s = a.Count > 0 ? I(a[0]) : 0, e = a.Count > 1 ? I(a[1]) : l.Count; s = Mathf.Clamp(s, 0, l.Count); e = Mathf.Clamp(e, s, l.Count); return l.GetRange(s, e - s); }
                    case "filter": { var fn = a[0] as Fn; return l.Where(x => T(CallSync(fn, new List<object> { x }))).ToList(); }
                    case "map": { var fn = a[0] as Fn; return l.Select(x => CallSync(fn, new List<object> { x })).ToList(); }
                    case "every": { var fn = a[0] as Fn; return l.All(x => T(CallSync(fn, new List<object> { x }))); }
                    case "some": { var fn = a[0] as Fn; return l.Any(x => T(CallSync(fn, new List<object> { x }))); }
                    case "join": return string.Join(a.Count > 0 ? Str(a[0]) : ",", l.Select(Str));
                }
            }
            if (ob is string str && m == "replace") return str;
            throw new Exception("[side] 知らない 呼び出し ." + m);
        }
        static object CallSync(Fn f, List<object> a)
        {
            if (f == null) return null;
            if (f.native != null) return f.native(a);
            var it = Call(f, a, out var fr);
            // 待つ ものが ない 関数(show・journal・R など)は ここで 回し切る
            Drain(it);
            return fr.val;
        }
        static void Drain(IEnumerator it)
        {
            var st = new Stack<IEnumerator>(); st.Push(it);
            while (st.Count > 0) { var top = st.Peek(); if (!top.MoveNext()) { st.Pop(); continue; } if (top.Current is IEnumerator sub) st.Push(sub); }
        }
        static IEnumerator Call(Fn f, List<object> a, out Frame fr)
        {
            fr = new Frame();
            var env = new Env { up = f.env };
            var ps = (JArray)f.f["p"];
            for (int i = 0; i < ps.Count; i++) env.v[(string)ps[i]] = i < a.Count ? a[i] : null;
            return Exec((JArray)f.f["body"], env, fr);
        }
        static IEnumerator Exec(JArray body, Env env, Frame fr)
        {
            foreach (var s0 in body)
            {
                if (fr.ret || fr.brk) yield break;
                var s = (JObject)s0; var t = (string)s["t"];
                switch (t)
                {
                    case "let":
                    case "do":
                        {
                            object val = null;
                            if ((int?)s["wait"] == 1) { var box = new object[1]; yield return Wait((JObject)s["e"], env, box); val = box[0]; }
                            else val = Eval(s["e"], env);
                            if (t == "let") env.v[(string)s["v"]] = val;
                            break;
                        }
                    case "set": Assign((JObject)s["to"], Eval(s["e"], env), env); break;
                    case "if":
                        yield return Exec(T(Eval(s["c"], env)) ? (JArray)s["y"] : (JArray)s["no"], env, fr);
                        break;
                    case "ret": fr.val = s["e"] != null && s["e"].Type != JTokenType.Null ? Eval(s["e"], env) : null; fr.ret = true; yield break;
                    case "break": fr.brk = true; yield break;
                    case "forof":
                        {
                            var list = Eval(s["o"], env) as List<object> ?? new List<object>();
                            foreach (var x in list.ToList())
                            {
                                var e2 = new Env { up = env }; e2.v[(string)s["v"]] = x;
                                yield return Exec((JArray)s["body"], e2, fr);
                                if (fr.brk) { fr.brk = false; break; }
                                if (fr.ret) yield break;
                            }
                            break;
                        }
                    case "while":
                        {
                            int guard = 0;
                            while (T(Eval(s["c"], env)))
                            {
                                if (++guard > 10000) throw new Exception("[side] 終わらない くり返し");
                                var e2 = new Env { up = env };
                                yield return Exec((JArray)s["body"], e2, fr);
                                if (fr.brk) { fr.brk = false; break; }
                                if (fr.ret) yield break;
                            }
                            break;
                        }
                    default: throw new Exception("[side] 知らない 文 " + t);
                }
            }
        }
        static void Assign(JObject to, object val, Env env)
        {
            if (to["v"] != null) { env.Set((string)to["v"], val); return; }
            // D().pg = …(手記の 頁)
            if (to["get"] is JObject g && g["call"] != null && (string)g["call"] == "D" && to["k"] != null)
            {
                var k = (string)to["k"]; EditD(d => d[k] = val is double x ? (JToken)(int)x : JToken.FromObject(val ?? 0)); return;
            }
            var ob = Eval(to["get"], env);
            if (ob is Dictionary<string, object> dd && to["k"] != null) { dd[(string)to["k"]] = val; return; }
            if (ob is List<object> l && to["i"] != null) { int i = I(Eval(to["i"], env)); if (i >= 0 && i < l.Count) l[i] = val; return; }
            throw new Exception("[side] 入れられない " + to.ToString(Newtonsoft.Json.Formatting.None));
        }

        // 待つ 呼び出し(A.say / A.narr / A.ask / reward / readPage / pageReact / travelerTalk)
        static IEnumerator Wait(JObject e, Env env, object[] box)
        {
            if (e["call"] == null && e["meth"] == null) { box[0] = Eval(e, env); yield break; }
            if (e["meth"] != null) { box[0] = Eval(e, env); yield break; }
            var nm = (string)e["call"]; var a = ((JArray)e["a"]).Select(x => Eval(x, env)).ToList();
            if (env.TryGet(nm, out var fv) && fv is Fn f && f.native == null)
            {
                var it = Call(f, a, out var fr); yield return it; box[0] = fr.val; yield break;
            }
            switch (nm)
            {
                case "A.say": yield return SayPages(Str(a[0])); yield break;
                case "A.narr": yield return NarrPages(Str(a[0])); yield break;
                case "A.ask":
                    {
                        // sidestory.js:27 TK:ask(text ? text+'\f'+title : title, choices, cancel=最後)
                        var text = a[0] as string; var title = Str(a[1]); var ch = ((List<object>)a[2]).Select(Str).ToArray();
                        var all = (string.IsNullOrEmpty(text) ? title : text + "\f" + title).Split('\f');
                        if (all.Length > 1) yield return SayPages(string.Join("\f", all.Take(all.Length - 1)));
                        var r = new int[1];
                        yield return StoryRunner.Stage.Ask(StoryText.Final(all[all.Length - 1]), ch.Select(StoryText.Final).ToArray(), ch.Length - 1, r);
                        box[0] = (double)(r[0] < 0 ? ch.Length - 1 : r[0]);
                        yield break;
                    }
            }
            box[0] = Native(nm, a);
        }
        static IEnumerator SayPages(string t) { var p = StoryText.Pages(t); if (p.Length > 0) yield return StoryRunner.Stage.Say(p); }
        static IEnumerator NarrPages(string t) { foreach (var p in StoryText.Pages(t)) { if (StoryText.InEpilogue) yield return StoryEpilogue.Before(p); yield return StoryRunner.Stage.Narrate(p); } }

        static bool Has(string id) => PartyStore.Current.Members.Any(m => m.Id == id);
        static object Native(string nm, List<object> a)
        {
            object A0 = a.Count > 0 ? a[0] : null, A1 = a.Count > 1 ? a[1] : null;
            switch (nm)
            {
                case "A.q": return (double)S.step;
                case "A.H": return S.heroName;
                case "A.f": return Str(A0);
                case "A.has": return Has(Str(A0));
                case "A.clear": return S.HasFlag("clear");
                case "A.fallen": return S.HasFlag("fall") && !S.HasFlag("clear");
                case "A.boss": return S.HasFlag("boss" + I(A0));
                case "A.gold": return (double)PartyStore.Current.Gold;
                case "A.pay": { int n = I(A0); var p = PartyStore.Current; if (p.Gold < n) return false; p.Gold -= n; PartyStore.Commit(); Sfx("coin"); return true; }
                case "A.earn": PartyStore.AddGold(I(A0)); Sfx("coin"); return null;
                case "A.itemName": { var D = PartyStore.Data; var id = Str(A0); return D.Items.ContainsKey(id) || D.Equips.ContainsKey(id) ? D.ItemName(id) : null; }
                case "A.give":
                    {
                        var D = PartyStore.Data; var id = Str(A0); int n = A1 == null ? 1 : Math.Max(1, I(A1));
                        if (D.Items.ContainsKey(id)) { PartyStore.AddItem(id, n); return D.ItemName(id); }
                        if (D.Equips.ContainsKey(id)) { PartyStore.AddEquip(id, 1); return D.ItemName(id); }
                        if (a.Count > 2 && T(a[2])) { PartyStore.AddGold(I(a[2])); Sfx("coin"); return Str(a[2]) + "G"; }
                        return null;
                    }
                case "A.sfx": Sfx(Str(A0)); return null;
                case "A.pic": case "A.unpic": case "A.flash": return null;   // 一枚絵・閃光は 演出のみ(台本の pic と 同じく 出さない)
                case "A.save": StoryRunner.Stage.Save(); return null;
                case "A.toast": Toast(Str(A0)); return null;
                case "st": return (double)St(Str(A0));
                case "setSt": { var k = Str(A0); var v = I(A1); EditD(d => d["st"][k] = v); return null; }
                case "end": return End(Str(A0));
                case "setEnd": { var k = Str(A0); var v = Str(A1); EditD(d => d["end"][k] = v); return null; }
                case "keep": { var k = Str(A0); var v = T(A1) ? JToken.FromObject(A1 is double x ? (object)(int)x : A1) : true; EditD(d => d["keep"][k] = v); return null; }
                case "kept": return Kept(Str(A0));
                case "pg": return (double)Pg();
                case "D": return new Dictionary<string, object> { ["pg"] = (double)Pg() };
                case "shuffle":
                    {
                        var l = ((List<object>)A0).ToList();
                        for (int i = l.Count - 1; i > 0; i--) { int j = UnityEngine.Random.Range(0, i + 1); var x = l[i]; l[i] = l[j]; l[j] = x; }
                        return l;
                    }
                case "buildEvents": case "refreshV3": try { PeopleChanged?.Invoke(); } catch (Exception e) { Debug.LogException(e); } return null;
            }
            throw new Exception("[side] 知らない 呼び出し " + nm);
        }
        static void Sfx(string k)
        {
            if (k == "key") StoryAudio.Me("Fanfare1");
            else if (k == "heal") StoryAudio.Se("heal");
            else if (k == "coin") StoryAudio.Se("buy");
            else StoryAudio.Se("ok");
        }
        static void Toast(string t)
        {
            ToastHook?.Invoke(t);
            if (!Application.isPlaying) return;
            try { UIKit.Toast(UIData.Fmt(t)); } catch (Exception) { }
        }
        static Fn G(string name) => Global().TryGet(name, out var x) ? x as Fn : null;
        static IEnumerator Run(Fn f, params object[] a) { var it = Call(f, a.ToList(), out _); yield return it; }

        // ---------------- 人を 置く(sidestory.js:496 extraEvents)----------------
        static IEnumerable<JObject> Npcs => (Root["npc"] as JArray ?? new JArray()).OfType<JObject>();
        static bool Shows(JObject d, int r)
        {
            try { var f = new Fn { f = (JObject)d["show"], env = Global() }; return T(CallSync(f, new List<object> { (double)r })); }
            catch (Exception e) { Debug.LogWarning("[side] show " + (string)d["key"] + ": " + e.Message); return false; }
        }
        public static List<string> ExtraPeople(string mapId)
        {
            var o = new List<string>();
            if (S == null || S.HasFlag("kid") || mapId == null) return o;
            var m = System.Text.RegularExpressions.Regex.Match(mapId, "^T(\\d+)$"); if (!m.Success) return o;
            int r = int.Parse(m.Groups[1].Value);
            foreach (var d in Npcs)
            {
                int dr = (int)d["r"]; if (dr != r && dr != -1) continue;
                if (!Shows(d, r)) continue;
                var key = (string)d["key"]; var p = Root["place"]?[dr == -1 ? key + "@" + r : key] as JObject; if (p == null) continue;
                var e = new JObject { ["x"] = p["x"], ["y"] = p["y"], ["dir"] = (string)p["dir"] ?? "down", ["kind"] = "npc", ["npc"] = true, ["block"] = true, ["onTouch"] = false,
                    ["spr"] = new JObject { ["type"] = "person", ["kind"] = p["kind"] }, ["sprite"] = p["sprite"], ["ss"] = key, ["story"] = "side" };
                o.Add(e.ToString(Newtonsoft.Json.Formatting.None));
            }
            return o;
        }
        public static IEnumerator Talk(string key)
        {
            var d = Npcs.FirstOrDefault(x => (string)x["key"] == key); if (d == null) return null;
            var tk = (JObject)d["talk"];
            var f = tk["ref"] != null ? G((string)tk["ref"]) : new Fn { f = tk, env = Global() };
            return f == null ? null : Run(f);
        }

        // ---------------- 宿の 夜話(sidestory.js:643 nightTalk)----------------
        public static IEnumerator NightTalk()
        {
            if (S == null || S.HasFlag("kid")) return null;
            var night = Root["night"] as JArray ?? new JArray(); var d = D();
            for (int i = 0; i < night.Count; i++)
            {
                var n = night[i];
                if (!((JArray)n["q"]).Any(x => (int)x == S.step) || d["night"][i.ToString()] != null) continue;
                if (!((JArray)n["need"]).All(x => Has((string)x))) continue;
                int ii = i; EditD(z => z["night"][ii.ToString()] = 1);
                return Run(new Fn { f = (JObject)n["run"], env = Global() });
            }
            return null;
        }

        // ---------------- 旅の記録(sidestory.js:681 journal / 767 keepsakes / shinen.js:651)----------------
        static bool F(string k) => S.HasFlag(k);
        static object VerseRow()
        {
            var ins = Global().v["INS"] as List<object>;
            bool Known(int i) => F("boss" + i);
            if (!Enumerable.Range(0, 8).Any(Known)) return null;
            bool all = Enumerable.Range(0, 8).All(Known);
            var L = ins.Select((l, i) => (object)(Known(i) ? $"『{l}』" : "『…………』(まだ 読んでいない)")).ToList();
            if (F("broken")) L.Add("八つの 言葉は つながり、冠は 砕かれた。痛みは、皆のもとへ 還った。");
            else if (all) L.Add("→ 八つの 言葉が そろった。聖王が 待っていたのは……。");
            else L.Add("→ 冠を 取り戻すたびに、紋章の 光で 一行ずつ 読める。");
            return new Dictionary<string, object> { ["title"] = "聖冠の内銘", ["tag"] = "聖王デンタル", ["lines"] = L, ["done"] = all };
        }
        static object SongRow()
        {
            if (!F("lullaby") && !F("selene")) return null;
            string Fl(string s) => System.Text.RegularExpressions.Regex.Replace(s, "\\n\\s*", " / ");
            var L = new List<object> { Fl((string)Root["data"]["SONG1"]) };
            if (F("broken")) { L.Add(Fl((string)Root["data"]["SONG2"])); L.Add("王妃セレネが 最後に 思い出した、千年前の 二番。"); }
            else L.Add("門の 中の 女性が 歌っていた。続きが あるはずだが、思い出せないという。");
            return new Dictionary<string, object> { ["title"] = "王家の子守唄", ["tag"] = "聖王デンタル ・ 王妃セレネ", ["lines"] = L, ["done"] = F("broken") };
        }
        public static List<JournalRow> Journal()
        {
            var o = new List<JournalRow>();
            if (S == null) return o;
            var rows = CallSync(G("journal"), new List<object>()) as List<object> ?? new List<object>();
            foreach (var r in rows.OfType<Dictionary<string, object>>())
                o.Add(new JournalRow { title = StoryText.Rn(Str(r["title"])), tag = StoryText.Rn(r.TryGetValue("tag", out var tg) ? Str(tg) : ""), done = T(r.TryGetValue("done", out var dn) ? dn : null),
                    lines = (r.TryGetValue("lines", out var ls) ? ls as List<object> : null)?.Where(T).Select(x => StoryText.Rn(Str(x))).ToList() ?? new List<string>() });
            return o;
        }
        public static List<KeyValuePair<string, string>> Keepsakes()
        {
            var k = new List<KeyValuePair<string, string>>();
            if (S == null) return k;
            void Add(string a, string b) => k.Add(new KeyValuePair<string, string>(a, b));
            if (F("oath")) Add("門守の誓書", F("clear") ? "千年ぶんの 王の 署名。今は 学院に、罪の 記録として 残されている。" : "千年ぶんの 王の 署名。最後の 頁の 隅に、聖王の 一行「いつか 冠を砕く者あらば」。");
            if (F("broken")) Add("聖冠のかけら", "砕けた 白い 冠の、小さな かけら。指で 触れると、少しだけ 痛い。");
            if (Kept("hairpin")) Add("白百合の髪飾り", "カリオストロが 姉ミラに 贈るはずだった 銀の髪飾り。ガンツの父の 最後の 仕事。");
            if (Kept("scarf")) Add("リーゼのマフラー", "五十年 編み続けた 人が、最後に 編んだ もう一本。");
            if (Kept("amulet") && End("peri") == "lie") Add("青い石のお守り", "ペリの父ラシードの形見。いつか、少年が 待つのを やめる日まで。");
            if (Kept("cert")) Add("署名のない卒業証書", "「泣かないように、練習しておくこと」");
            return k;
        }
        public static int PageCount() => S == null ? 0 : Pg();
        public static string PageTitle(int i) { var p = Root["data"]?["PAGES"]?[i]; return StoryText.Rn((string)p?["title"]); }
        public static IEnumerator ReadPage(int i) => Run(G("readPage"), (double)i);
        /// <summary>エンディングの「それぞれの その後」(sidestory.js:830)。台本 op "sideEpilogue" から。</summary>
        public static IEnumerator Epilogue()
        {
            StoryText.InEpilogue = true; StoryEpilogue.Begin();
            yield return Run(G("epilogue"), new Dictionary<string, object> { ["noSave"] = true });
            yield return StoryEpilogue.End(); StoryText.InEpilogue = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void Install()
        {
            InnService.NightTalk = NightTalk;
            MenuBridge.JournalRows = Journal;
            MenuBridge.Keepsakes = Keepsakes;
            MenuBridge.JournalPageCount = PageCount;
            MenuBridge.JournalPageTitle = PageTitle;
            MenuBridge.ReadJournalPage = ReadPage;
            StoryQuest.SideRowsSource = Journal;
        }
    }
}
