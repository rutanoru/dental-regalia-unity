using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DentalRegalia.World
{
    /// <summary>
    /// 白の 門の 底(TK nakama.js:3594 voidMap 'WGATE' 17×13)。今の マップを 隠して その場に 白い 闇を 出す
    /// (TK も マップを 読み直さず CUR を 差しかえ、leaveVoid で 元の マップ・人・主人公の 位置へ 戻す)。
    ///   床 … 放射の 明暗(#fff → #f6f6fa → #e4e6ee → #d2d5e0、半径 560px)・霞の 層 26 本・足もとの 輪 2 つ
    ///   糸 … 四方から セレネへ 流れこむ 黒い 糸 16 本と 流れる 粒(thr)。セレネが 戻ると 光の 粒(glow)
    /// </summary>
    public sealed class WorldVoidStage : MonoBehaviour
    {
        public const string Id = "WGATE";
        public const int W = 17, H = 13, SX = 8, SY = 2, TS = 48;
        static float Cx => SX * TS + 24f;
        static float Cy => SY * TS + 30f;

        readonly List<Renderer> m_hidden = new List<Renderer>();
        readonly List<Light> m_lights = new List<Light>();
        readonly List<Material> m_mats = new List<Material>();
        readonly List<Object> m_own = new List<Object>();
        WorldManager m_world;
        // 元の 明かり
        AmbientMode m_ambMode; Color m_ambSky, m_ambEq, m_ambGr, m_bg; bool m_fog, m_sun;

        struct Thread { public float a, r, w, ph, bend; }
        readonly Thread[] m_th = new Thread[16];
        LineRenderer[] m_lines;
        Renderer[] m_dots, m_sparks; MaterialPropertyBlock m_mpb;
        Renderer m_glow;
        float m_thr = 1f, m_glowV;
        float m_thrFrom, m_thrTo, m_glowFrom, m_glowTo, m_t0 = -1f, m_dur;

        public static WorldVoidStage Enter(WorldManager w, IEnumerable<WorldCharacter> keep)
        {
            var go = new GameObject("Void_" + Id);
            go.transform.SetParent(w.builder.Root, false);
            var v = go.AddComponent<WorldVoidStage>();
            v.m_world = w;
            v.Hide(keep);
            v.Build();
            return v;
        }

        void Hide(IEnumerable<WorldCharacter> keep)
        {
            var keepSet = new HashSet<Transform>();
            foreach (var c in keep) if (c != null) keepSet.Add(c.transform);
            foreach (var r in m_world.builder.Root.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled) continue;
                bool kept = false;
                for (var t = r.transform; t != null; t = t.parent) if (keepSet.Contains(t)) { kept = true; break; }
                if (kept) continue;
                r.enabled = false; m_hidden.Add(r);
            }
            foreach (var l in m_world.builder.Root.GetComponentsInChildren<Light>()) if (l.enabled) { l.enabled = false; m_lights.Add(l); }
            if (m_world.player != null)
                foreach (var l in m_world.player.GetComponentsInChildren<Light>()) if (l.enabled) { l.enabled = false; m_lights.Add(l); }
            // 明かり: TK の 白い 闇は 暗さの 無い 絵(人の 絵も そのままの 色)
            m_ambMode = RenderSettings.ambientMode; m_ambSky = RenderSettings.ambientSkyColor; m_ambEq = RenderSettings.ambientEquatorColor; m_ambGr = RenderSettings.ambientGroundColor;
            m_fog = RenderSettings.fog;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = RenderSettings.ambientEquatorColor = RenderSettings.ambientGroundColor = Color.white;
            RenderSettings.fog = false;
            var sun = m_world.lighting != null ? m_world.lighting.sun : null;
            m_sun = sun != null && sun.enabled; if (sun != null) sun.enabled = false;
            var cam = m_world.worldCamera != null ? m_world.worldCamera.GetComponent<Camera>() : Camera.main;
            if (cam != null) { m_bg = cam.backgroundColor; cam.backgroundColor = new Color32(0xd2, 0xd5, 0xe0, 255); }
            if (m_world.worldCamera != null) { m_world.worldCamera.SetBounds(W, H); }
        }

        /// <summary>元の マップへ 戻す(隠した 物・明かり・カメラの 範囲)。</summary>
        public void Leave()
        {
            foreach (var r in m_hidden) if (r != null) r.enabled = true;
            foreach (var l in m_lights) if (l != null) l.enabled = true;
            m_hidden.Clear(); m_lights.Clear();
            RenderSettings.ambientMode = m_ambMode; RenderSettings.ambientSkyColor = m_ambSky; RenderSettings.ambientEquatorColor = m_ambEq; RenderSettings.ambientGroundColor = m_ambGr;
            RenderSettings.fog = m_fog;
            var sun = m_world != null && m_world.lighting != null ? m_world.lighting.sun : null;
            if (sun != null) sun.enabled = m_sun;
            var cam = m_world != null && m_world.worldCamera != null ? m_world.worldCamera.GetComponent<Camera>() : Camera.main;
            if (cam != null) cam.backgroundColor = m_bg;
            if (m_world != null && m_world.worldCamera != null && m_world.Current != null) m_world.worldCamera.SetBounds(m_world.Current.w, m_world.Current.h);
            if (Application.isPlaying) Destroy(gameObject); else DestroyImmediate(gameObject);
        }

        void OnDestroy()
        {
            foreach (var m in m_mats) if (m != null) { if (Application.isPlaying) Destroy(m); else DestroyImmediate(m); }
            foreach (var o in m_own) if (o != null) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
        }

        /// <summary>セレネが 戻る(TK: thr 0.6 → 0、glow 0.2 → 1 を 2600ms)。</summary>
        public void Bloom()
        {
            m_thrFrom = 0.6f; m_thrTo = 0f; m_glowFrom = 0.2f; m_glowTo = 1f; m_t0 = Time.time; m_dur = 2.6f;
            m_thr = 0.6f; m_glowV = 0.2f;
        }

        // TK の 画素(左上 0,0)→ 地面の 位置
        static Vector3 P(float px, float py, float y = 0.02f) => new Vector3(px / TS, y, -py / TS);

        Material Mat(string name, Texture tex, int queue)
        {
            var m = new Material(WorldAssets.EffectMaterial) { name = name, renderQueue = queue };
            m.mainTexture = tex; if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            m_mats.Add(m); return m;
        }

        Renderer Quad(string name, Material m, Vector3 center, Vector2 size)
        {
            var mesh = new Mesh { name = name };
            mesh.vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(-0.5f, 0, 0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(0.5f, 0, -0.5f) };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds(); m_own.Add(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = center; go.transform.localScale = new Vector3(size.x, 1f, size.y);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return r;
        }

        void Build()
        {
            if (WorldAssets.EffectMaterial == null) return;
            // 床(1/4 の 大きさで 描いて 引きのばす)
            const int D = 4; int tw = W * TS / D, th = H * TS / D;
            var px = new Color[tw * th];
            Color c0 = new Color32(0xff, 0xff, 0xff, 255), c1 = new Color32(0xf6, 0xf6, 0xfa, 255), c2 = new Color32(0xe4, 0xe6, 0xee, 255), c3 = new Color32(0xd2, 0xd5, 0xe0, 255);
            for (int y = 0; y < th; y++)
                for (int x = 0; x < tw; x++)
                {
                    float X = (x + 0.5f) * D, Y = (th - 1 - y + 0.5f) * D;
                    float k = Mathf.Clamp01((Mathf.Sqrt((X - Cx) * (X - Cx) + (Y - Cy) * (Y - Cy)) - 10f) / 550f);
                    Color c = k < 0.35f ? Color.Lerp(c0, c1, k / 0.35f) : k < 0.75f ? Color.Lerp(c1, c2, (k - 0.35f) / 0.4f) : Color.Lerp(c2, c3, (k - 0.75f) / 0.25f);
                    // 霞の 層
                    for (int i = 0; i < 26; i++)
                    {
                        float ey = 40 + i * 23 + Mathf.Sin(i * 1.7f) * 6, ex = W * TS / 2f + Mathf.Sin(i * 2.3f) * 120, rx = 300 + (i % 5) * 40;
                        float dx = (X - ex) / rx, dy = (Y - ey) / 5f;
                        if (dx * dx + dy * dy <= 1f) { float a = 0.05f + 0.04f * Mathf.Pow(Mathf.Sin(i * 0.9f), 2); c = Color.Lerp(c, new Color32(200, 204, 220, 255), a); }
                    }
                    // 足もとの 輪
                    float rdx = (X - Cx) / 120f, rdy = (Y - (SY * TS + 44)) / 26f;
                    if (rdx * rdx + rdy * rdy <= 1f) c = Color.Lerp(c, new Color32(150, 154, 176, 255), 0.16f);
                    rdx = (X - Cx) / 64f; rdy = (Y - (SY * TS + 44)) / 14f;
                    if (rdx * rdx + rdy * rdy <= 1f) c = Color.Lerp(c, new Color32(150, 154, 176, 255), 0.12f);
                    c.a = 1f; px[y * tw + x] = c;
                }
            var tex = new Texture2D(tw, th, TextureFormat.RGBA32, false) { name = "VoidFloor", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels(px); tex.Apply(false, true); m_own.Add(tex);
            Quad("VoidFloor", Mat("VoidFloor", tex, 2990), new Vector3(W * 0.5f, 0.002f, -H * 0.5f), new Vector2(W, H));

            // 黒い 糸
            for (int i = 0; i < 16; i++)
                m_th[i] = new Thread { a = i / 16f * Mathf.PI * 2 + 0.17f * Mathf.Sin(i * 3.1f), r = 470 + (i % 3) * 70, w = 0.6f + (i % 4) * 0.35f, ph = i * 0.73f, bend = (i % 2 == 1 ? 1 : -1) * (0.35f + (i % 5) * 0.08f) };
            var white = Texture2D.whiteTexture;
            var lineMat = Mat("VoidThread", white, 2992);
            m_lines = new LineRenderer[16];
            for (int i = 0; i < 16; i++)
            {
                var go = new GameObject("Thread" + i); go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.sharedMaterial = lineMat; lr.useWorldSpace = false; lr.positionCount = 17; lr.alignment = LineAlignment.TransformZ;
                go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // 地面に 寝かせる
                lr.widthMultiplier = (m_th[i].w + 0.6f) / TS; lr.shadowCastingMode = ShadowCastingMode.Off; lr.receiveShadows = false;
                lr.numCapVertices = 2;
                m_lines[i] = lr;
            }
            var dotMat = Mat("VoidDot", WorldLighting.SoftDot(), 2993);
            m_mpb = new MaterialPropertyBlock();
            m_dots = new Renderer[48];
            for (int i = 0; i < 48; i++) m_dots[i] = Quad("Dot" + i, dotMat, Vector3.zero, Vector2.one * 0.1f);
            m_sparks = new Renderer[40];
            for (int i = 0; i < 40; i++) m_sparks[i] = Quad("Spark" + i, dotMat, Vector3.zero, Vector2.one * 0.1f);
            m_glow = Quad("Glow", dotMat, P(Cx, Cy - 10, 0.03f), new Vector2(300f / TS, 300f / TS));
            Update();
        }

        void Update()
        {
            if (m_lines == null) return;
            float now = Time.time * 1000f;
            if (m_t0 >= 0f)
            {
                float k = Mathf.Clamp01((Time.time - m_t0) / m_dur);
                m_thr = Mathf.Lerp(m_thrFrom, m_thrTo, k); m_glowV = Mathf.Lerp(m_glowFrom, m_glowTo, k);
                if (k >= 1f) m_t0 = -1f;
            }
            float cx = Cx, cy = Cy;
            int di = 0;
            for (int i = 0; i < 16; i++)
            {
                var t = m_th[i]; var lr = m_lines[i];
                bool on = m_thr > 0.01f; lr.enabled = on;
                float sx = cx + Mathf.Cos(t.a) * t.r, sy = cy + Mathf.Sin(t.a) * t.r * 0.62f, mx = cx + Mathf.Cos(t.a + t.bend) * t.r * 0.45f, my = cy + Mathf.Sin(t.a + t.bend) * t.r * 0.3f;
                if (on)
                {
                    var col = new Color(16 / 255f, 10 / 255f, 26 / 255f, 0.55f * m_thr);
                    lr.startColor = lr.endColor = col;
                    for (int s = 0; s <= 16; s++)
                    {
                        float u = s / 16f, q = 1 - u;
                        float x = q * q * sx + 2 * q * u * mx + u * u * cx, y = q * q * sy + 2 * q * u * my + u * u * (cy - 8);
                        lr.SetPosition(s, new Vector3(x / TS, -y / TS, -0.025f));   // 寝かせた 板の 中の 位置(TK の y は 南 = 地面の -z)
                    }
                }
                for (int k = 0; k < 3; k++, di++)
                {
                    var r = m_dots[di];
                    float u = ((now / 2600f + t.ph + k / 3f) % 1f), q = 1 - u;
                    float x = q * q * sx + 2 * q * u * mx + u * u * cx, y = q * q * sy + 2 * q * u * my + u * u * (cy - 8);
                    float a = 0.7f * m_thr * Mathf.Sin(u * Mathf.PI);
                    r.enabled = on && a > 0.004f;
                    if (!r.enabled) continue;
                    float rad = (2.2f + t.w) * 2f / TS * 1.6f;
                    r.transform.localPosition = P(x, y, 0.03f); r.transform.localScale = new Vector3(rad, 1f, rad);
                    m_mpb.SetColor("_BaseColor", new Color(20 / 255f, 6 / 255f, 34 / 255f, a)); r.SetPropertyBlock(m_mpb);
                }
            }
            bool g = m_glowV > 0.01f;
            for (int i = 0; i < 40; i++)
            {
                var r = m_sparks[i];
                float u = ((now / 5200f + i * 0.137f) % 1f);
                float x = cx + Mathf.Sin(i * 12.9f) * (60 + (i % 7) * 46) + Mathf.Sin(now / 900f + i) * 6, y = cy + 120 - u * 420;
                float a = m_glowV * 0.75f * Mathf.Sin(u * Mathf.PI);
                r.enabled = g && a > 0.004f;
                if (!r.enabled) continue;
                float rad = (1.6f + (i % 3)) * 2f / TS * 1.6f;
                r.transform.localPosition = P(x, y, 0.035f); r.transform.localScale = new Vector3(rad, 1f, rad);
                m_mpb.SetColor("_BaseColor", new Color(1f, 236 / 255f, 170 / 255f, a)); r.SetPropertyBlock(m_mpb);
            }
            m_glow.enabled = g;
            if (g) { m_mpb.SetColor("_BaseColor", new Color(1f, 244 / 255f, 200 / 255f, 0.45f * m_glowV)); m_glow.SetPropertyBlock(m_mpb); }
        }
    }
}
