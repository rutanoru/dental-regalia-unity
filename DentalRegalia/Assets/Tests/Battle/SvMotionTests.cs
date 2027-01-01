// 戦闘の 味方の 絵:コマ・ずれ・姿の 選び方・立ち位置が TK と 同じか(tk_sv.json = Tools/export/export_sv.js が TK に 描かせた 結果)。絵が 欠けて いないか
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.Battle.Tests
{
    public class SvMotionTests
    {
        static JObject fx; static JObject Fx => fx ??= JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "Tests/Battle/tk_sv.json")));
        [OneTimeTearDown] public void Free() => fx = null;
        static readonly string[] Keys = SvMotion.Humans.Concat(SvMotion.Monsters).Concat(new[] { "vice", "kid_hero", "kid_ganz" }).ToArray();

        [Test]
        public void FaceTable_MatchesTk()
        {
            var f = (JObject)Fx["face"]; CollectionAssert.AreEquivalent(f.Properties().Select(p => p.Name), SvMotion.Faces.Keys);
            foreach (var who in f.Properties())
            {
                var mine = SvMotion.Faces[who.Name]; var tk = (JObject)who.Value; Assert.AreEqual(tk.Count, mine.Count, who.Name);
                foreach (var p in tk.Properties())
                {
                    string n = who.Name + " " + p.Name; Assert.IsTrue(mine.TryGetValue(System.Array.IndexOf(SvMotion.Names, p.Name), out var o), n);
                    Assert.AreEqual((int)p.Value["m"], o.M, n); Assert.AreEqual((int?)p.Value["f"] ?? -1, o.F, n);
                    Assert.AreEqual(string.Join(",", p.Value["fr"]?.Select(x => (int)x) ?? new int[0]), string.Join(",", o.Fr ?? new int[0]), n);
                    foreach (var (k, v) in new[] { ("br", o.Br), ("hop", o.Hop), ("jolt", o.Jolt), ("flip", o.Flip) }) Assert.AreEqual(((int?)p.Value[k] ?? 0) != 0, v, n + " " + k);
                }
            }
        }

        static readonly Dictionary<string, Vector2> lays = new Dictionary<string, Vector2>();
        static Vector2 LayOf(string key)
        {
            if (lays.TryGetValue(key, out var v)) return v;
            var b = Resources.Load<TextAsset>("TK/sv/" + key).bytes; var body = new byte[System.BitConverter.ToInt32(b, 8)]; System.Buffer.BlockCopy(b, 12, body, 0, body.Length);
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false); t.LoadImage(body); v = SvMotion.LayAt(key, SvMotion.LayBox(t.GetPixels32(), t.width, t.height)); Object.DestroyImmediate(t); return lays[key] = v;
        }

        [Test]
        public void Frames_MatchTk()
        {
            var bad = new List<string>(); int n = 0; var seen = new HashSet<string>();
            foreach (var c in (JArray)Fx["cases"])
            {
                string key = (string)c[0]; int mo = System.Array.IndexOf(SvMotion.Names, (string)c[1]); float t = (float)c[2], now = (float)c[3]; var ops = (JArray)c[4]; seen.Add(key);
                int order = key == "rin" ? 1 : key == "ganz" || key == "kid_ganz" ? 2 : key == "salt" ? 3 : 0;   // 書き出した ときの 隊列
                var g = SvMotion.Frame(key, mo, t, now, order, true, false); n++;
                var img = ops.First(o => (string)o[0] == "img"); var el = ops.First(o => (string)o[0] == "ellipse"); bool flip = ops.Any(o => (string)o[0] == "scale"), lay = ops.Any(o => (string)o[0] == "rotate"); var z = ops.FirstOrDefault(o => (string)o[0] == "fillText");
                float V(JToken o, int i) => (float)o[i];
                int off = key != "vice" && SvMotion.IsRow(key) ? System.Array.IndexOf(new[] { "puru", "yata", "grin", "pokkle", "iwao", "kohaku", "ciel", "lux" }, key) * 384 : 0, oy = SvMotion.IsRow(key) ? g.Size : 0;   // 1行だけ 切り出した ぶん
                string A = $"{V(img, 1) - off},{V(img, 2) - oy},{V(img, 3)} f{flip} l{lay} sh{V(el, 1) - 500},{V(el, 2) - 300}", B = $"{(float)g.Sx},{(float)g.Sy},{(float)g.Size} f{g.Flip} l{g.Lay} sh{g.Dx},{g.ShY}";
                if (lay) { var mid = ops.First(o => (string)o[0] == "translate"); var at = LayOf(key); A += $" lay{V(mid, 1) - 500 + V(img, 6) + 64},{300 - V(mid, 2) + V(img, 5) + 64}"; B += $" lay{at.x},{at.y}"; }   // -90度:絵の 右が 上、絵の 下が 右
                else
                {
                    float dx = flip ? V(ops.First(o => (string)o[0] == "translate"), 1) - 500 : V(img, 5) + 64 - 500; A += $" at{dx},{V(img, 6) - 300}"; B += $" at{g.Dx},{g.Top}"; Assert.AreEqual(128, V(img, 7));
                }
                A += z == null ? "" : $" z{V(z, 3) - 300:0.00}"; B += float.IsNaN(g.Z) ? "" : $" z{g.Z:0.00}";
                if (A != B) bad.Add($"{key} {c[1]} t{t} now{now}: TK {A} / C# {B}");
            }
            CollectionAssert.AreEquivalent(Keys, seen);
            Assert.IsEmpty(bad, $"{bad.Count}/{n} 件\n" + string.Join("\n", bad.Take(12)));
        }

        [Test]
        public void States_MatchTk()
        {
            foreach (var c in (JArray)Fx["states"])
            {
                string st = (string)c[2]; bool acting = (string)c[5] == "swing";
                int mo = SvMotion.Current((int)c[0], (int)c[1], st == "sleep", st != "" && st != "sleep", (bool)c[3], (bool)c[4], acting ? SvMotion.Swing : -1);
                Assert.AreEqual((string)c[6], SvMotion.Names[mo], c.ToString(Newtonsoft.Json.Formatting.None));
            }
        }

        [Test]
        public void Layout_MatchesTk()
        {
            foreach (var c in (JArray)Fx["lay"])
            {
                string nm = (string)c[0]; var ids = c[2].Select(x => (string)x).ToList(); var p = SvMotion.Layout(ids, nm.StartsWith("touch"), nm == "port");
                for (int i = 0; i < ids.Count; i++) { string m = c.ToString(Newtonsoft.Json.Formatting.None) + " " + i; Assert.AreEqual((float)c[3][i][0], SvMotion.WideX(p[i].x, (float)c[1]), 0.6f, m); Assert.AreEqual((float)c[3][i][1], p[i].y, 0.02f, m); }
            }
        }

        [Test]
        public void Air_MatchesTk()
        {
            var air = (JObject)Fx["air"];
            foreach (var kv in SvMotion.Air) { var a = air[kv.Key]; Assert.AreEqual((string)a[0], "#" + kv.Value.glow.ToString("x6"), kv.Key); Assert.AreEqual((float)a[1], kv.Value.ga, 1e-4f, kv.Key); Assert.AreEqual((string)a[2], "#" + kv.Value.shade.ToString("x6"), kv.Key); }
            for (int r = 0; r <= 9; r++) foreach (var (d, f) in new[] { (true, false), (false, true), (false, false) }) Assert.IsTrue(SvMotion.Air.ContainsKey(SvMotion.AirKey(false, false, false, d, f, r)));
        }

        /// <summary>場の 光を 塗った 色(canvas の 丸めの ぶん 3 まで)</summary>
        [Test]
        public void Light_MatchesTk()
        {
            int n = 0;
            foreach (var c in (JArray)Fx["tint"])
            {
                var v = c.Skip(2).Select(x => (int)x).ToArray(); var px = new Color32[64]; int row = 63 - v[1] % 64;   // 縦 1列 64画素(Unity は 下から)
                px[row] = new Color32((byte)v[2], (byte)v[3], (byte)v[4], 255); SvMotion.Light(px, 1, 64, (string)c[0]); var g = px[row]; n++;
                string m = c.ToString(Newtonsoft.Json.Formatting.None) + " → " + g; Assert.AreEqual(v[5], g.r, 3, m); Assert.AreEqual(v[6], g.g, 3, m); Assert.AreEqual(v[7], g.b, 3, m);
            }
            Assert.Greater(n, 100);
        }

        /// <summary>仲間 全員 × 18の 姿 × 使う コマ 全部:絵の 中に あり、からだが 描かれて いる。仲間に なれる 人の 抜けも 見る</summary>
        [Test]
        public void EveryMotion_HasArt()
        {
            var bad = new List<string>();
            foreach (var id in BattleData.LoadDefault().MemberNames.Keys) if (!Keys.Contains(id)) bad.Add("絵の 無い 仲間 " + id);
            foreach (var key in Keys)
            {
                var ta = Resources.Load<TextAsset>("TK/sv/" + key); Assert.IsNotNull(ta, key); var b = ta.bytes; var body = new byte[System.BitConverter.ToInt32(b, 8)]; System.Buffer.BlockCopy(b, 12, body, 0, body.Length);
                var t = new Texture2D(2, 2, TextureFormat.RGBA32, false); Assert.IsTrue(t.LoadImage(body), key); var px = t.GetPixels32();
                Assert.AreEqual(key == "vice" ? (192, 64) : SvMotion.IsRow(key) ? (384, 128) : (576, 384), (t.width, t.height), key);
                for (int mo = 0; mo < 18; mo++)
                {
                    var cells = new HashSet<(int, int, int)>(); for (int ms = 0; ms < 1400; ms += 50) { var c = SvMotion.Frame(key, mo, ms, 5000 + ms, 0, true, false); cells.Add((c.Sx, c.Sy, c.Size)); }
                    foreach (var (sx, sy, sz) in cells)
                    {
                        if (sx < 0 || sy < 0 || sx + sz > t.width || sy + sz > t.height) { bad.Add($"{key} {SvMotion.Names[mo]} 絵の 外 {sx},{sy}"); continue; }
                        int n = 0, low = 0; for (int y = 0; y < sz; y++) for (int x = 0; x < sz; x++) if (px[(t.height - 1 - sy - y) * t.width + sx + x].a > 127) { n++; low = y; }
                        if (n < sz * sz / 12) bad.Add($"{key} {SvMotion.Names[mo]} {sx},{sy} 描かれた 点が {n} だけ"); else if (low < sz * 0.75f) bad.Add($"{key} {SvMotion.Names[mo]} {sx},{sy} 足もとが 高い {low}");
                    }
                }
                Object.DestroyImmediate(t);
            }
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }
    }
}
