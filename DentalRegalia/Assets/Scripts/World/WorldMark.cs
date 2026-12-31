using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DentalRegalia.World
{
    /// <summary>
    /// 人の頭の上の しるし("!" "?" "♥")。StoryDirector.EventMark が返す文字を、点で描いた小さな板で出す(文字のフォントは使わない)。
    /// 板は WorldAssets.EffectMaterial(シーンが参照する粒のマテリアル)の複製で、いつもカメラを向き、上下にゆれる。
    /// </summary>
    public sealed class WorldMark : MonoBehaviour
    {
        // 7x9 の点(上の行から)。'#' = 色、それ以外 = 空き
        static readonly Dictionary<string, string[]> Glyphs = new Dictionary<string, string[]>
        {
            ["!"] = new[] { "..###..", "..###..", "..###..", "..###..", "..###..", "...#...", ".......", "..###..", "..###.." },
            ["?"] = new[] { ".#####.", "##...##", ".....##", "....##.", "...##..", "...##..", ".......", "...##..", "...##.." },
            ["♥"] = new[] { ".......", ".##.##.", "#######", "#######", "#######", ".#####.", "..###..", "...#...", "......." },
            // 物語の 演技(TK emote: main.js:20。台本の emote 命令)で 出る しるし
            ["…"] = new[] { ".......", ".......", ".......", ".......", ".......", ".......", "#..#..#", "#..#..#", "......." },
            ["♪"] = new[] { "...###.", "...#.##", "...#..#", "...#...", "...#...", ".###...", "####...", "####...", ".##...." },
            ["💧"] = new[] { "...#...", "...#...", "..###..", "..###..", ".#####.", ".#####.", ".#####.", "..###..", "......." },
            ["💢"] = new[] { ".##.##.", "##...##", "#.....#", ".......", ".......", ".......", "#.....#", "##...##", ".##.##." },
        };
        static readonly Dictionary<string, Color> Colors = new Dictionary<string, Color>
        {
            ["!"] = new Color(1f, 0.86f, 0.2f), ["?"] = new Color(0.75f, 0.85f, 1f), ["♥"] = new Color(1f, 0.45f, 0.6f),
            ["…"] = new Color(0.95f, 0.95f, 0.95f), ["♪"] = new Color(0.95f, 0.95f, 0.95f), ["💧"] = new Color(0.45f, 0.75f, 1f), ["💢"] = new Color(1f, 0.32f, 0.25f),
        };
        static readonly Dictionary<string, Material> s_mats = new Dictionary<string, Material>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_mats.Clear(); }

        public string Mark { get; private set; }
        Renderer m_r;
        float m_phase;
        /// <summary>しるしの高さ = 人物の高さ × この割合(統括: 1/3 ほど)。</summary>
        public const float HeightRatio = 0.33f;
        const float Gap = 0.06f;
        WorldCharacter m_ch;

        public static bool Supported(string mark) => mark != null && Glyphs.ContainsKey(mark);

        static Material MaterialFor(string mark)
        {
            if (s_mats.TryGetValue(mark, out var m) && m != null) return m;
            if (WorldAssets.EffectMaterial == null || !Glyphs.TryGetValue(mark, out var rows)) return null;
            const int W = 9, H = 11;   // 1 点の縁どり
            var px = new Color32[W * H];
            var col = (Color32)Colors[mark];
            var edge = new Color32(20, 16, 28, 255);
            bool On(int gx, int gy) => gx >= 0 && gy >= 0 && gx < 7 && gy < 9 && rows[gy][gx] == '#';
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int gx = x - 1, gy = (H - 1 - y) - 1;   // テクスチャは下の行から
                    if (On(gx, gy)) { px[y * W + x] = col; continue; }
                    bool near = false;
                    for (int dy = -1; dy <= 1 && !near; dy++) for (int dx = -1; dx <= 1; dx++) if (On(gx + dx, gy + dy)) { near = true; break; }
                    px[y * W + x] = near ? edge : new Color32(0, 0, 0, 0);
                }
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Mark_" + mark };
            tex.SetPixels32(px); tex.Apply(false, true);
            m = new Material(WorldAssets.EffectMaterial) { name = "Mark_" + mark, renderQueue = 3100 };
            m.mainTexture = tex;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            s_mats[mark] = m;
            return m;
        }

        /// <summary>しるしを付け替える(null か 知らない文字なら消す)。</summary>
        public void Set(string mark, MapBuilder builder)
        {
            if (mark == Mark) return;
            Mark = mark;
            var mat = Supported(mark) ? MaterialFor(mark) : null;
            if (mat == null) { if (m_r != null) m_r.enabled = false; return; }
            if (m_r == null)
            {
                m_ch = GetComponent<WorldCharacter>();
                var mesh = builder.Own(new Mesh { name = "Mark" });
                float h = Mathf.Min(m_ch != null ? m_ch.FigureHeight : 1f, 1.5f) * HeightRatio, w = h * 9f / 11f;
                mesh.vertices = new[] { new Vector3(-w / 2, 0, 0), new Vector3(-w / 2, h, 0), new Vector3(w / 2, h, 0), new Vector3(w / 2, 0, 0) };
                mesh.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                mesh.RecalculateBounds();
                var go = MapBuilder.MakeRenderer("Mark", mesh, mat, ShadowCastingMode.Off);
                go.transform.SetParent(transform, false);
                m_r = go.GetComponent<Renderer>();
                m_r.receiveShadows = false;
                m_phase = Random.value * 6f;
            }
            m_r.sharedMaterial = mat;
            m_r.enabled = true;
        }

        public void SetVisible(bool on) { if (m_r != null) m_r.enabled = on && Supported(Mark); }

        void LateUpdate()
        {
            if (m_r == null || !m_r.enabled) return;
            var cam = Camera.main;
            float bob = Mathf.Abs(Mathf.Sin(Time.time * 3f + m_phase)) * 0.05f;
            var t = m_r.transform;
            // 頭の中央の真上(板の上端の中央)。左右にはずらさない
            var head = m_ch != null ? m_ch.HeadTopLocal : new Vector3(0f, 1.2f, 0f);
            t.localPosition = new Vector3(0f, head.y + Gap + bob, head.z);
            if (cam != null) t.rotation = cam.transform.rotation;
        }
    }
}
