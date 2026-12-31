using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DentalRegalia.World
{
    /// <summary>迷宮の 灯りの まわりの 色の 光(TK dungeon2.js 737〜743)。暗がりの 穴(ApplyHoles)とは 別に、灯りの 色を 地面へ 足す。</summary>
    public partial class WorldLighting
    {
        static Material s_glowMat;
        /// <summary>今の 地図の 色の 光の 数(試験用)。</summary>
        public int GlowCount { get; private set; }

        /// <summary>TK の 灯りの 5 番目(1 = ゆっくり 息づく 光)。書き出しに 無いので 色で 見分ける: 火の 色と 溶岩・燭台は 0。</summary>
        public static bool GlowSlow(Color32 c)
        {
            if (c.r == 255 && c.g == 196 && c.b == 90) return true;                 // 金の柱
            if (c.r == 255 && c.b <= 120) return false;                              // 松明・ランプ・火鉢・机・溶岩(赤)
            if (c.r == 150 && c.g == 70 && c.b == 230) return false;                 // 溶岩(紫)
            if (c.r == 170 && (c.g == 80 || c.g == 200) && c.b == 255) return false; // 炉(紫)・燭台
            return true;
        }

        void ApplyGlow(Mood md, MapData map, Transform mapRoot)
        {
            GlowCount = 0;
            if (!md.flat || mapRoot == null || map.lights == null || map.lights.Count == 0) return;
            if (s_glowMat == null)
            {
                var sh = Resources.Load<Shader>("TK/scene/WorldGlow");
                if (sh == null) return;
                s_glowMat = new Material(sh) { name = "WorldGlow", hideFlags = HideFlags.DontSave };
            }
            int n = map.lights.Count;
            var v = new List<Vector3>(n * 4); var uv = new List<Vector2>(n * 4); var sd = new List<Vector2>(n * 4); var col = new List<Color32>(n * 4); var tri = new List<int>(n * 6);
            for (int i = 0; i < n; i++)
            {
                var l = map.lights[i];
                float x = l.x / map.ts, z = -l.y / map.ts, r = l.r / map.ts;
                Color32 c = l.color; var s = new Vector2(i * 1.7f % 6.283f, GlowSlow(c) ? 1f : 0f);
                int b = v.Count;
                for (int k = 0; k < 4; k++)
                {
                    float u = k == 0 || k == 3 ? -1f : 1f, w = k < 2 ? -1f : 1f;
                    v.Add(new Vector3(x + u * r, 0.02f, z + w * r)); uv.Add(new Vector2(u, w)); sd.Add(s); col.Add(c);
                }
                tri.Add(b); tri.Add(b + 2); tri.Add(b + 1); tri.Add(b); tri.Add(b + 3); tri.Add(b + 2);
            }
            var mesh = new Mesh { name = "MapGlow" };
            if (v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetUVs(1, sd); mesh.SetColors(col); mesh.SetTriangles(tri, 0);
            mesh.UploadMeshData(true);
            var go = new GameObject("MapGlow"); go.transform.SetParent(mapRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = s_glowMat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            m_glowMesh = mesh; GlowCount = n;
        }
        Mesh m_glowMesh;
        void OnDestroy() => FreeGlow();   // 戦闘の たびに World は 作り直される
        void FreeGlow() { if (m_glowMesh == null) return; if (Application.isPlaying) Destroy(m_glowMesh); else DestroyImmediate(m_glowMesh); m_glowMesh = null; }
    }
}
