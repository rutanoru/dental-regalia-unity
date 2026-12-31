using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DentalRegalia.World
{
    /// <summary>
    /// 夜明けの 絵の 前: 黒い 月に ひびが 走り、光に なって 砕ける(TK nakama.js 10354〜10383 dawnStart。8.6 秒)。
    /// 夜明けの 絵の 上に 重ね、最後は 白から 絵へ 溶けて 消える。色と 時刻は TK と 同じ。
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SceneMoonIntro : MaskableGraphic
    {
        public const float Length = 8.6f;
        float m_t0 = -1f;
        static List<Vector2>[] s_crack;

        public void Play() { m_t0 = Time.unscaledTime; }
        public bool Done => m_t0 >= 0f && Time.unscaledTime - m_t0 >= Length;

        void Update() { if (m_t0 >= 0f) { SetVerticesDirty(); if (Done) Destroy(gameObject); } }

        static float Hash(float a, float b) { double s = System.Math.Sin(a * 127.1 + b * 311.7) * 43758.5453; return (float)(s - System.Math.Floor(s)); }
        public static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        /// <summary>月の ひび: 中心から 縁(半径 1)への 折れ線 11 本。</summary>
        public static List<Vector2>[] Cracks()
        {
            if (s_crack != null) return s_crack;
            s_crack = new List<Vector2>[11];
            for (int i = 0; i < 11; i++)
            {
                var P = new List<Vector2> { Vector2.zero }; float r = 0f, a = i / 11f * 6.283f + (Hash(i, 9) - 0.5f) * 0.4f;
                while (r < 1f)
                {
                    r = Mathf.Min(1f, r + 0.13f + Hash(i, P.Count) * 0.14f); a += (Hash(i, P.Count + 20) - 0.5f) * 0.7f;
                    P.Add(new Vector2(Mathf.Cos(a) * r, -Mathf.Sin(a) * r));
                }
                s_crack[i] = P;
            }
            return s_crack;
        }

        static Color C(int r, int g, int b, float a) => new Color(r / 255f, g / 255f, b / 255f, a);

        static void Tri(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Color ca, Color cb, Color cc)
        {
            int n = vh.currentVertCount; vh.AddVert(a, ca, Vector2.zero); vh.AddVert(b, cb, Vector2.zero); vh.AddVert(c, cc, Vector2.zero); vh.AddTriangle(n, n + 1, n + 2);
        }
        static void Quad(VertexHelper vh, float x0, float y0, float x1, float y1, Color bot, Color top)
        {
            Tri(vh, new Vector2(x0, y0), new Vector2(x0, y1), new Vector2(x1, y1), bot, top, top); Tri(vh, new Vector2(x0, y0), new Vector2(x1, y1), new Vector2(x1, y0), bot, top, bot);
        }
        static void Disc(VertexHelper vh, Vector2 c, float r, Color inner, Color edge, int seg = 48)
        {
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg, b = (i + 1) * Mathf.PI * 2f / seg;
                Tri(vh, c, c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, c + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * r, inner, edge, edge);
            }
        }
        static void Line(VertexHelper vh, Vector2 a, Vector2 b, float w, Color c)
        {
            var d = b - a; if (d.sqrMagnitude < 1e-4f) return;
            var n = new Vector2(-d.y, d.x).normalized * w * 0.5f; var e = d.normalized * w * 0.2f; a -= e; b += e;
            Tri(vh, a - n, a + n, b + n, c, c, c); Tri(vh, a - n, b + n, b - n, c, c, c);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var R0 = rectTransform.rect; float W = R0.width, H = R0.height; if (W <= 1 || H <= 1) return;
            float h = H > W ? H * 0.64f : H, s = Mathf.Min(h / 624f, W / 560f), top = R0.yMax, bot = top - h;
            float t = m_t0 < 0f ? 0f : Time.unscaledTime - m_t0;
            float w1 = Smooth((t - 2.6f) / 1.5f), w2 = Smooth((t - 5.2f) / 3.2f), vis = 1f - w2;
            if (w1 < 1f)
            {
                var stops = new (float p, Color c)[] { (0f, C(5, 4, 15, 1)), (0.55f, C(27, 18, 54, 1)), (0.85f, C(58, 35, 80, 1)), (1f, C(80, 48, 76, 1)) };
                for (int i = 0; i < 3; i++) Quad(vh, R0.xMin, top - h * stops[i + 1].p, R0.xMax, top - h * stops[i].p, stops[i + 1].c, stops[i].c);
                if (H > W) Quad(vh, R0.xMin, R0.yMin, R0.xMax, bot, Color.black, stops[3].c);
                for (int i = 0; i < 260; i++)
                {
                    float q = (Hash(i, 3) < 0.12f ? 2f : 1f) * s, x = R0.xMin + Hash(i, 1) * W, y = top - Hash(i, 2) * h * 0.8f; var c = C(230, 226, 255, 0.2f + Hash(i, 4) * 0.6f);
                    Quad(vh, x, y - q, x + q, y, c, c);
                }
                var o = new Vector2(R0.center.x, top - 236f * (h / 624f)); float R = 92f * s, ck = Smooth((t - 0.7f) / 2.3f);
                Disc(vh, o, R * 3.6f, C(190, 160, 255, 0.34f + ck * 0.3f), C(190, 160, 255, 0f)); Disc(vh, o, R * 1.7f, C(255, 240, 220, 0.6f + ck * 0.3f), C(255, 240, 220, 0f));
                var blk = C(4, 2, 10, 1); Disc(vh, o, R, blk, blk, 72);
                if (ck > 0f)
                    foreach (var (lw, col) in new[] { (13f, C(255, 214, 140, 0.16f)), (6f, C(255, 232, 180, 0.35f)), (2.4f, C(255, 252, 240, 1f)) })
                        foreach (var P in Cracks())
                        {
                            float L = ck * (P.Count - 1);
                            for (int i = 1; i < P.Count && i - 1 < L; i++) Line(vh, o + P[i - 1] * R, o + Vector2.Lerp(P[i - 1], P[i], Mathf.Min(1f, L - i + 1)) * R, lw * s * (0.5f + ck * 0.7f), col);
                        }
                Disc(vh, o, R * (1f + ck * 4f), C(255, 244, 214, ck * ck * 0.9f), C(255, 244, 214, 0f));
            }
            if (w1 > 0f) { var c = C(255, 253, 246, w1 * vis); Quad(vh, R0.xMin, R0.yMin, R0.xMax, R0.yMax, c, c); }
        }
    }
}
