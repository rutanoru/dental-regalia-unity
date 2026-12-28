using UnityEngine;
using UnityEngine.Rendering;

namespace DentalRegalia.World
{
    /// <summary>
    /// 花の泉(裏 U4。TK nakama.js「花の泉」)。石の縁・水・睡蓮は書き出した 1 枚(TK/deco/u4_spring、104×64)、
    /// 広がる波紋 3 つ(2.6 秒)・のぼる光 6 つ(3.2 秒)・まわりの光を動かす。TK の絵は地面へ寝かせると縦が縮むので、その分だけ奥行きを伸ばす。
    /// </summary>
    public sealed class WorldSpring : MonoBehaviour
    {
        const float TS = 48f, Deep = 1f / 0.6428f;   // 見下ろし 40 度: 地面の縦は sin40 に縮んで写る
        Material m_base, m_glow, m_ringMat; Texture2D m_ringTex;
        readonly Renderer[] m_rings = new Renderer[3], m_lights = new Renderer[6];
        Renderer m_pond, m_halo; Mesh m_mesh; MaterialPropertyBlock m_mpb;

        public static bool Is(MapEventData e, string map) => map == "U4" && e != null && e.sprType == "glow" && e.raw?.Obj("spr")?.Str("col") == "150,215,255";

        public static WorldSpring Attach(Transform parent)
        {
            var tex = TkTexture.Load("TK/deco/u4_spring");
            if (tex == null || WorldAssets.EffectMaterial == null) return null;
            var go = new GameObject("Spring"); go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0f, 1f - 26f / TS);   // TK: (px + 24, py + 26)
            var s = go.AddComponent<WorldSpring>(); s.Build(tex); return s;
        }

        void Build(Texture2D tex)
        {
            m_mpb = new MaterialPropertyBlock();
            m_mesh = new Mesh { name = "Spring" };
            m_mesh.vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(-0.5f, 0, 0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(0.5f, 0, -0.5f) };
            m_mesh.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            m_mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            m_mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m_mesh.RecalculateBounds();
            m_glow = new Material(WorldAssets.EffectMaterial) { name = "SpringGlow", renderQueue = 3002 };
            m_base = With("SpringPond", tex, 2992);
            m_ringTex = Ring(); m_ringMat = With("SpringRing", m_ringTex, 2996);
            m_pond = Quad("Pond", m_base, new Vector3(0, 0.024f, 0), 104f / TS, 64f / TS * Deep);
            m_halo = Quad("Halo", m_glow, new Vector3(0, 0.02f, 0), 172f / TS, 172f / TS); m_halo.sharedMaterial.renderQueue = 3002;
            for (int i = 0; i < 3; i++) m_rings[i] = Quad("Ring" + i, m_ringMat, new Vector3(0, 0.03f + i * 0.001f, Deep / TS), 1, 1);
            for (int i = 0; i < 6; i++) { m_lights[i] = Quad("Light" + i, m_glow, Vector3.zero, 7f / TS, 7f / TS); m_lights[i].transform.localRotation = Quaternion.Euler(-50f, 0, 0); }
            Tint(m_pond, Color.white); Tint(m_halo, new Color(170 / 255f, 225 / 255f, 1f, 0.42f));
        }

        static Material With(string name, Texture2D t, int queue)
        {
            var m = new Material(WorldAssets.EffectMaterial) { name = name, renderQueue = queue, mainTexture = t };
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", t);
            return m;
        }

        static Texture2D Ring()
        {
            const int N = 64; var px = new Color32[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f, d = Mathf.Sqrt(dx * dx + dy * dy);
                px[y * N + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(1f - Mathf.Abs(d - 0.93f) / 0.06f)));
            }
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "SpringRing", wrapMode = TextureWrapMode.Clamp };
            t.SetPixels32(px); t.Apply(false, true); return t;
        }

        Renderer Quad(string name, Material m, Vector3 at, float w, float d)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            go.transform.localPosition = at; go.transform.localScale = new Vector3(w, 1f, d);
            go.AddComponent<MeshFilter>().sharedMesh = m_mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return r;
        }

        void Tint(Renderer r, Color c) { m_mpb.SetColor("_BaseColor", c); m_mpb.SetColor("_Color", c); r.SetPropertyBlock(m_mpb); }

        void Update()
        {
            if (m_mpb == null) return;
            float now = Time.time;
            for (int i = 0; i < 3; i++)
            {
                float t = Mathf.Repeat(now / 2.6f + i / 3f, 1f);
                m_rings[i].transform.localScale = new Vector3((4f + 28f * t) * 2f / TS, 1f, (2f + 13f * t) * 2f / TS * Deep);
                Tint(m_rings[i], new Color(235 / 255f, 250 / 255f, 1f, 0.6f * (1f - t)));
            }
            for (int i = 0; i < 6; i++)
            {
                float t = Mathf.Repeat(now / 3.2f + i * 0.167f, 1f);
                m_lights[i].transform.localPosition = new Vector3(Mathf.Sin(i * 2.4f + t * 3f) * 24f / TS, 0.06f + 46f * t / TS / 0.766f, 0.02f);
                Tint(m_lights[i], new Color(200 / 255f, 240 / 255f, 1f, 0.85f * Mathf.Sin(t * Mathf.PI)));
            }
        }

        void OnDestroy()
        {
            foreach (Object o in new Object[] { m_mesh, m_base, m_glow, m_ringMat, m_ringTex })
                if (o != null) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
        }
    }
}
