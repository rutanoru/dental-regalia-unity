using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DentalRegalia.World
{
    /// <summary>
    /// マップから HD-2D の見た目を組み立てる。
    /// 座標: TK のマス (x,y) の中心 = ワールド (x+0.5, 0, -(y+0.5))。1マス = 1ユニット。北(TK の上)が +Z。
    /// 地面 = 水平の板、stand = 足元の行で立つ板(後ろへ standTilt 度だけ倒してカメラに向ける)、
    /// flat = 地面に貼る、upper = 下にある stand と同じ面に載せて一体にする(無ければ自分の下端で立てる)。
    /// MapPack(物の絵が1枚のアトラス)なら、全部の物を「影を落とす板」「落とさない板」の2つのメッシュに結合して
    /// 描画の呼び出しを数回に抑える(WebGL で大きなマップでも滑らかに)。旧形式は物ごとに1つずつ。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class MapBuilder : MonoBehaviour
    {
        [Tooltip("地面用(URP Simple Lit 不透明)。空なら実行時に作る")]
        public Material groundTemplate;
        [Tooltip("立てる板・人物用(URP Simple Lit + Alpha Clip、両面)。空なら実行時に作る")]
        public Material cutoutTemplate;
        [Tooltip("立てる板をカメラへ向けて後ろへ倒す角度")]
        [Range(0f, 30f)] public float standTilt = 8f;
        [Tooltip("立つ板の法線を真上にして地面と同じ明るさにする(HD-2D 風)。false なら板の向きどおり")]
        public bool flatShadeBoards = true;
        [Tooltip("この高さ(マス)より低い立つ板は影を落とさない(草・小石などで影の数を絞る)")]
        public float minShadowHeight = 0.6f;

        public Transform Root { get; private set; }
        /// <summary>立っている 物 1 つずつの 囲み(Root の 中の 座標)。</summary>
        public readonly List<Bounds> ObjectBounds = new List<Bounds>();
        public MapData Map { get; private set; }
        /// <summary>直前に組んだマップの描画数(確認用)。</summary>
        public int RendererCount { get; private set; }

        readonly List<Object> m_owned = new List<Object>();
        readonly List<Object> m_persistent = new List<Object>();
        readonly Dictionary<Texture, Material> m_sharedCutout = new Dictionary<Texture, Material>();

        /// <summary>ワールド座標: TK マップ画素 → (x, 0, z)。</summary>
        public static Vector3 PixelToWorld(MapData m, float px, float py) => new Vector3(px / m.ts, 0f, -py / m.ts);

        /// <summary>マスの中心のワールド座標。</summary>
        public static Vector3 CellCenter(int x, int y) => new Vector3(x + 0.5f, 0f, -(y + 0.5f));

        /// <summary>人物の足元: TK と同じく「コマの下端中央 = マスの下端中央」。同じ行の立つ板より少しだけ手前に出す。</summary>
        public const float CharFootForward = 0.04f;
        public static Vector3 CellFoot(int x, int y) => new Vector3(x + 0.5f, 0f, -(y + 1f) - CharFootForward);

        public Transform Build(LoadedMap lm)
        {
            Clear();
            var map = lm.Map;
            Map = map;
            RendererCount = 0;
            Root = new GameObject("Map_" + map.id).transform;
            Root.SetParent(transform, false);
            BuildGround(map, lm.Ground);
            ObjectBounds.Clear();
            if (lm.Atlas != null) BuildObjectsAtlas(map, lm.Atlas, false);
            else if (map.objects.Count > 0) Debug.LogWarning("[World] " + map.id + ": アトラスが無いので物を置かない");
            if (map.objects.Exists(o => o.alt))   // 進み具合で変わる家具・病人(WorldRoomVariants)
            {
                var alt = TkTexture.Load(WorldRoomVariants.AtlasPath);
                if (alt != null) BuildObjectsAtlas(map, alt, true); else Debug.LogWarning("[World] room_variants_atlas が無い");
            }
            return Root;
        }

        public void Clear()
        {
            if (Root != null) Kill(Root.gameObject);
            foreach (var o in m_owned) if (o != null) Kill(o);
            m_owned.Clear();
            Root = null;
            Map = null;
        }

        void OnDestroy()
        {
            Clear();
            foreach (var o in m_persistent) if (o != null) Kill(o);
            m_persistent.Clear();
            m_sharedCutout.Clear();
        }

        /// <summary>Play 中は Destroy、Edit モード(テスト)では DestroyImmediate。</summary>
        static void Kill(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        /// <summary>この MapBuilder が後始末する(マップ切り替え時に破棄)。</summary>
        public T Own<T>(T o) where T : Object { m_owned.Add(o); return o; }

        /// <summary>マップを替えても残す物(プレイヤーの絵など)。MapBuilder の破棄時に後始末。</summary>
        public T OwnPersistent<T>(T o) where T : Object { m_persistent.Add(o); return o; }

        public Material CutoutMaterial(Texture tex, bool persistent = false)
        {
            var m = WorldAssets.MakeCutout(cutoutTemplate, tex);
            return persistent ? OwnPersistent(m) : Own(m);
        }

        /// <summary>同じ絵(Resources の歩行シートなど、マップを替えても残る絵)には同じマテリアルを使い回す。</summary>
        public Material SharedCutout(Texture tex)
        {
            if (tex == null) tex = Texture2D.whiteTexture;
            if (m_sharedCutout.TryGetValue(tex, out var m) && m != null) return m;
            m = OwnPersistent(WorldAssets.MakeCutout(cutoutTemplate, tex));
            m_sharedCutout[tex] = m;
            return m;
        }

        // ---------------- 地面 ----------------
        /// <summary>屋外(町・フィールド)で、マップの外を地面の鏡写しで何マス続けるか。</summary>
        public float outdoorSkirt = 16f;
        /// <summary>鏡写しの地面を環境色へ溶かす帯(Particles/Unlit 系の半透明マテリアル。WorldManager が入れる)。</summary>
        public Material edgeFadeTemplate;
        Material m_edgeFade;

        static bool Outdoor(MapData m) => m.kind == "town" || m.kind == "field";

        void BuildGround(MapData m, Texture2D tex)
        {
            float W = m.w, H = m.h;
            // 屋外は外側へ鏡写しで続ける(マップの端の外が黒く見えないように)。ダンジョン・室内は外が闇なのでそのまま
            float M = Outdoor(m) && tex != null ? outdoorSkirt : 0f;
            var mesh = Own(new Mesh { name = "Ground_" + m.id });
            mesh.vertices = new[] { new Vector3(-M, 0, M), new Vector3(W + M, 0, M), new Vector3(W + M, 0, -H - M), new Vector3(-M, 0, -H - M) };
            float u0 = -M / W, u1 = 1 + M / W, v0 = -M / H, v1 = 1 + M / H;
            mesh.uv = new[] { new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0), new Vector2(u0, v0) };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            if (tex == null) Debug.LogWarning("[World] ground texture not found: " + m.id);
            else { tex.filterMode = FilterMode.Point; tex.wrapMode = M > 0 ? TextureWrapMode.Mirror : TextureWrapMode.Clamp; }
            Texture face = tex != null ? tex : (Texture)Texture2D.grayTexture;
            var dark = WorldRoomDark.Make(m, tex, GameFlow.State);   // 黒い月の間の部屋は 窓が夜
            if (dark != null) face = Own(dark);
            var mat = Own(WorldAssets.MakeGround(groundTemplate, face));
            var go = MakeRenderer("Ground", mesh, mat, ShadowCastingMode.Off);
            NoReveal(go);
            go.transform.SetParent(Root, false);
            RendererCount++;
            if (M > 0) BuildEdgeFade(W, H, M);
        }

        /// <summary>マップの縁から外へ、透明 → 環境色(霧の色)へ溶かす帯。</summary>
        void BuildEdgeFade(float W, float H, float M)
        {
            if (edgeFadeTemplate == null) return;
            if (m_edgeFade == null)
            {
                m_edgeFade = OwnPersistent(new Material(edgeFadeTemplate) { name = "WorldEdgeFade" });
                var white = Texture2D.whiteTexture;
                m_edgeFade.mainTexture = white;
                if (m_edgeFade.HasProperty("_BaseMap")) m_edgeFade.SetTexture("_BaseMap", white);
                m_edgeFade.renderQueue = 2990;   // 透明物の中で最初(人・粒より先)
            }
            // 3 本の輪: 縁(α0) → 0.5 マス外(α0.15) → 6 マス外(α0.85) → M マス外(α1)
            float[] off = { 0f, 0.5f, 6f, M };
            float[] al = { 0f, 0.15f, 0.85f, 1f };
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            for (int r = 0; r < off.Length; r++)
            {
                float o = off[r];
                // 北西 → 北東 → 南東 → 南西
                v.Add(new Vector3(-o, 0.004f, o)); v.Add(new Vector3(W + o, 0.004f, o)); v.Add(new Vector3(W + o, 0.004f, -H - o)); v.Add(new Vector3(-o, 0.004f, -H - o));
                for (int k = 0; k < 4; k++) c.Add(new Color(1, 1, 1, al[r]));
            }
            for (int r = 0; r < off.Length - 1; r++)
                for (int k = 0; k < 4; k++)
                {
                    int a0 = r * 4 + k, a1 = r * 4 + (k + 1) % 4, b0 = a0 + 4, b1 = a1 + 4;
                    t.Add(a0); t.Add(b0); t.Add(b1); t.Add(a0); t.Add(b1); t.Add(a1);
                }
            var mesh = Own(new Mesh { name = "EdgeFade" });
            mesh.SetVertices(v); mesh.SetColors(c); mesh.SetTriangles(t, 0);
            var n = new Vector3[v.Count]; for (int i = 0; i < n.Length; i++) n[i] = Vector3.up; mesh.normals = n;
            mesh.RecalculateBounds();
            var go = MakeRenderer("EdgeFade", mesh, m_edgeFade, ShadowCastingMode.Off);
            go.GetComponent<Renderer>().receiveShadows = false;
            go.transform.SetParent(Root, false);
            RendererCount++;
            UpdateEdgeColor();
        }

        /// <summary>帯の色 = 今の霧の色(無ければ環境光の色)。WorldLighting が光を替えた後にも呼ぶ。</summary>
        public void UpdateEdgeColor()
        {
            if (m_edgeFade == null) return;
            var col = RenderSettings.fog ? RenderSettings.fogColor : RenderSettings.ambientLight;
            col.a = 1f;
            if (m_edgeFade.HasProperty("_BaseColor")) m_edgeFade.SetColor("_BaseColor", col);
            if (m_edgeFade.HasProperty("_Color")) m_edgeFade.SetColor("_Color", col);
        }

        void LateUpdate() { if (m_edgeFade != null && Root != null) UpdateEdgeColor(); }

        // ---------------- 物(四角を積んでメッシュにする) ----------------
        sealed class Quads
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<int> tri = new List<int>();
            public int Count => v.Count / 4;

            public void Add(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector3 normal)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                uv.Add(ua); uv.Add(ub); uv.Add(uc); uv.Add(ud);
                n.Add(normal); n.Add(normal); n.Add(normal); n.Add(normal);
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                if (v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetNormals(n); mesh.SetTriangles(tri, 0);
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
                return mesh;
            }
        }

        /// <summary>物の絵の中の位置(fx: 左0→右1、fy: 上0→下1)を UV へ。</summary>
        delegate Vector2 UvFn(float fx, float fy);

        static UvFn AtlasUv(MapObjectData o, Texture2D atlas)
        {
            float aw = atlas.width, ah = atlas.height;
            const float inset = 0.02f; // 隣の絵が混じらないよう、ごくわずかに内側
            float x0 = (o.rx + inset) / aw, x1 = (o.rx + o.rw - inset) / aw;
            float y0 = (o.ry + inset) / ah, y1 = (o.ry + o.rh - inset) / ah;
            return (fx, fy) => new Vector2(Mathf.Lerp(x0, x1, fx), 1f - Mathf.Lerp(y0, y1, fy));
        }


        void BuildObjectsAtlas(MapData m, Texture2D atlas, bool alt)
        {
            atlas.filterMode = FilterMode.Point; atlas.wrapMode = TextureWrapMode.Clamp;
            var stands = new List<MapObjectData>();
            foreach (var o in m.objects) if (o.layer == "stand") stands.Add(o);
            var cast = new Quads();
            var flat = new Quads();
            int flatOrder = 0, skipped = 0;
            foreach (var o in m.objects)
            {
                if (o.alt != alt) continue;
                if (!o.hasRect || o.w <= 0 || o.h <= 0) { skipped++; continue; }
                int v0 = cast.v.Count;
                AddObject(m, o, stands, AtlasUv(o, atlas), cast, flat, ref flatOrder);
                // 立っている 物(家・木・屋根)の 囲み(台本の 間、話し手・主人公を 隠す 物を まるごと 薄くする。WorldReveal)
                if (cast.v.Count > v0)
                {
                    var b = new Bounds(cast.v[v0], Vector3.zero);
                    for (int i = v0 + 1; i < cast.v.Count; i++) b.Encapsulate(cast.v[i]);
                    ObjectBounds.Add(b);
                }
            }
            if (skipped > 0) Debug.LogWarning("[World] " + m.id + ": rect の無い物 " + skipped + " 個を飛ばした");
            var mat = Own(WorldAssets.MakeCutout(cutoutTemplate, atlas));
            var parent = new GameObject(alt ? "ObjectsAlt" : "Objects").transform;
            parent.SetParent(Root, false);
            if (cast.Count > 0) { MakeRenderer("Boards", Own(cast.ToMesh("Boards_" + m.id)), mat, ShadowCastingMode.On).transform.SetParent(parent, false); RendererCount++; }
            if (flat.Count > 0) { MakeRenderer("Flats", Own(flat.ToMesh("Flats_" + m.id)), mat, ShadowCastingMode.Off).transform.SetParent(parent, false); RendererCount++; }
        }

        void AddObject(MapData m, MapObjectData o, List<MapObjectData> stands, UvFn uvf, Quads cast, Quads flat, ref int flatOrder)
        {
            switch (o.layer)
            {
                case "flat":
                    AddFlat(m, o, 0.002f + 0.0004f * (flatOrder++ % 20), uvf, flat);
                    break;
                case "upper":
                    {
                        var host = FindHost(o, stands);
                        float plane = host != null ? host.footY : o.y + o.h;
                        // 同じ面で重なると Z ファイトするので、ほんの少し手前に出す
                        AddBoard(m, o, plane, host != null ? 0.004f : 0f, uvf, cast, flat, true);
                        break;
                    }
                default:
                    if (o.key == "bunk" && o.h > 130f) { AddBunk(m, o, uvf, cast); break; }
                    if (o.key == "bedScreen") { AddScreen(m, o, uvf, cast); break; }
                    if (Lie(o.key, out var lie)) { AddLying(m, o, lie, uvf, cast, flat); break; }
                    AddBoard(m, o, Mathf.Clamp(o.footY, o.y, o.y + o.h), 0f, uvf, cast, flat, false);
                    break;
            }
        }

        /// <summary>
        /// 上から見下ろした絵の物(寝台など)の置き方。head: 奥に立つ枕元の板の行数、front: 手前の側面の行数、rise: 物の高さ(書かなければ front と同じ)。px。
        /// 板のように立てず、rise の高さの所に絵の上の面を寝かせ、手前の側面だけを立てる。TK の絵(真下から 45 度の見下ろし)と同じ形になる。
        /// </summary>
        public readonly struct Lying { public readonly float head, front, rise; public readonly bool sides; public Lying(float head, float front, bool sides = true, float rise = -1f) { this.head = head; this.front = front; this.sides = sides; this.rise = rise < 0f ? front : rise; } }
        static readonly Dictionary<string, Lying> s_lie = new Dictionary<string, Lying>
        {
            { "bed", new Lying(14, 15) }, { "bedC", new Lying(14, 15) }, { "pallet", new Lying(0, 14, true, 7) }, { "cot", new Lying(9, 8) },
            { "bunk", new Lying(0, 40, false) },
            { "canopy", new Lying(0, 74) }, { "wartable", new Lying(0, 22, false) }, { "deskM", new Lying(0, 28) }, { "sarco", new Lying(0, 60, false) },
            { "stairsDown", new Lying(0, 0) }, { "rim", new Lying(0, 0) }, { "plug", new Lying(0, 0) },
        };
        public static bool Lie(string key, out Lying l) { l = default; return key != null && s_lie.TryGetValue(key, out l); }

        /// <summary>
        /// 二段の寝台(TK の絵 48×134。原点は置いた升の上から 44px 上): 上下の寝床を高さを変えて寝かせ、四隅の柱を立てる。
        /// 絵は 45 度の見下ろしなので、高さ h の面の行 r は 床の r + h の所にある。上下の寝床が同じ床の上に重なる高さにしてある。
        /// </summary>
        static void AddBunk(MapData m, MapObjectData o, UvFn uvf, Quads q)
        {
            const float Org = 44f, Low = 11f, High = 75f, Edge = 7f, Post = 86f;
            float ts = m.ts, yb = o.y + Org, kx = o.w / 48f;
            float X(float c) => (o.x + c * kx) / ts; Vector2 U(float c, float r) => uvf(c / 48f, Mathf.Clamp01((r + Org) / o.h));
            void Wall(float c0, float c1, float z, float h0, float h1, float r0, float r1) => q.Add(new Vector3(X(c0), h0 / ts, z), new Vector3(X(c0), h1 / ts, z), new Vector3(X(c1), h1 / ts, z), new Vector3(X(c1), h0 / ts, z), U(c0, r1), U(c0, r0), U(c1, r0), U(c1, r1), Vector3.up);
            void Shelf(float r0, float r1, float h)
            {
                float zb = -(yb + r0 + h) / ts, zf = -(yb + r1 + h) / ts;
                q.Add(new Vector3(X(3), h / ts, zb), new Vector3(X(45), h / ts, zb), new Vector3(X(45), h / ts, zf), new Vector3(X(3), h / ts, zf), U(3, r0), U(45, r0), U(45, r1), U(3, r1), Vector3.up);
                Wall(3, 45, zf, h - Edge, h, r1, r1 + Edge);
            }
            Shelf(32, 79, Low); Shelf(-32, 15, High);
            for (int i = 0; i < 2; i++)
            {
                float c = i * 41f;
                Wall(c, c + 7, -(yb + 43) / ts, 0, Post, 43 - Post, 43); Wall(c, c + 7, -(yb + 90) / ts, 0, Post, 90 - Post, 90);
            }
        }

        /// <summary>
        /// 療養の寝台のついたて(TK の絵は横から見た 10×126。上から見下ろした奥行きと高さが 1 つの帯に入っている): 寝台の横に沿って奥へのびる、高さ 1 升あまりの布の板。
        /// 左右の面は、帯の行を奥行きに当てる(布の継ぎ目の横木が、折れ目の柱に見える)。
        /// </summary>
        static void AddScreen(MapData m, MapObjectData o, UvFn uvf, Quads q)
        {
            const float High = 54f; float ts = m.ts, h = High / ts, x0 = o.x / ts, x1 = (o.x + o.w) / ts, zf = -(o.y + o.h) / ts, zb = -(o.y + High) / ts, fTop = 1f - High / o.h;
            q.Add(new Vector3(x0, h, zb), new Vector3(x1, h, zb), new Vector3(x1, h, zf), new Vector3(x0, h, zf), uvf(0, 0), uvf(1, 0), uvf(1, fTop), uvf(0, fTop), Vector3.up);
            q.Add(new Vector3(x0, 0, zf), new Vector3(x0, h, zf), new Vector3(x1, h, zf), new Vector3(x1, 0, zf), uvf(0, 1), uvf(0, fTop), uvf(1, fTop), uvf(1, 1), Vector3.up);
            for (int s = 0; s < 2; s++)
            {
                float x = s == 0 ? x0 + 2f / ts : x1 - 2f / ts;   // 布は 横木より 少し 内側
                q.Add(new Vector3(x, 0, zb), new Vector3(x, h, zb), new Vector3(x, h, zf), new Vector3(x, 0, zf), uvf(0.25f, 0), uvf(0.65f, 0), uvf(0.65f, 1), uvf(0.25f, 1), Vector3.up);
            }
        }

        static void AddLying(MapData m, MapObjectData o, Lying l, UvFn uvf, Quads cast, Quads flat)
        {
            float ts = m.ts, x0 = o.x / ts, x1 = (o.x + o.w) / ts, bottom = o.y + o.h, h = Mathf.Max(0.004f, l.rise / ts);
            float zf = -bottom / ts, zb = -(o.y + l.head + l.rise) / ts, fHead = l.head / o.h, fTop = (o.h - l.front) / o.h;
            var q = l.front > 0f ? cast : flat;
            // 上の面
            q.Add(new Vector3(x0, h, zb), new Vector3(x1, h, zb), new Vector3(x1, h, zf), new Vector3(x0, h, zf), uvf(0, fHead), uvf(1, fHead), uvf(1, fTop), uvf(0, fTop), Vector3.up);
            if (l.front <= 0f) return;
            // 手前の側面
            q.Add(new Vector3(x0, 0, zf), new Vector3(x0, h, zf), new Vector3(x1, h, zf), new Vector3(x1, 0, zf), uvf(0, 1), uvf(0, fTop), uvf(1, fTop), uvf(1, 1), Vector3.up);
            // 枕元の板
            if (l.head > 0f)
                q.Add(new Vector3(x0, h, zb), new Vector3(x0, h + l.head / ts, zb), new Vector3(x1, h + l.head / ts, zb), new Vector3(x1, h, zb), uvf(0, fHead), uvf(0, 0), uvf(1, 0), uvf(1, fHead), Vector3.up);
            if (!l.sides) return;
            // 左右の側面(絵の端の列を下へのばす)
            float e = 2.5f / o.w;
            for (int s = 0; s < 2; s++)
            {
                float x = s == 0 ? x0 + e * o.w / ts * 0.6f : x1 - e * o.w / ts * 0.6f, u = s == 0 ? e : 1f - e;
                q.Add(new Vector3(x, 0, zb), new Vector3(x, h, zb), new Vector3(x, h, zf), new Vector3(x, 0, zf), uvf(u, fHead), uvf(u, fHead), uvf(u, fTop), uvf(u, fTop), Vector3.up);
            }
        }

        /// <summary>upper の下にあって横に重なる stand(同じ物体の下部)を探す。</summary>
        static MapObjectData FindHost(MapObjectData u, List<MapObjectData> stands)
        {
            MapObjectData best = null;
            float bestScore = float.MaxValue;
            float uBottom = u.y + u.h;
            foreach (var s in stands)
            {
                float ov = Mathf.Min(u.x + u.w, s.x + s.w) - Mathf.Max(u.x, s.x);
                if (ov < 0.3f * Mathf.Min(u.w, s.w)) continue;
                if (u.y >= s.footY) continue;
                float gap = s.y - uBottom;
                if (gap > 6f) continue;
                if (uBottom > s.footY + 2f) continue;
                float score = Mathf.Abs(gap) - ov * 0.01f;
                if (score < bestScore) { bestScore = score; best = s; }
            }
            return best;
        }

        static void AddFlat(MapData m, MapObjectData o, float lift, UvFn uvf, Quads q)
        {
            float x0 = o.x / m.ts, x1 = (o.x + o.w) / m.ts, z0 = -o.y / m.ts, z1 = -(o.y + o.h) / m.ts;
            q.Add(new Vector3(x0, lift, z0), new Vector3(x1, lift, z0), new Vector3(x1, lift, z1), new Vector3(x0, lift, z1),
                uvf(0, 0), uvf(1, 0), uvf(1, 1), uvf(0, 1), Vector3.up);
        }

        /// <summary>
        /// 絵の行 py を、足元の行 planeY の線上に高さ (planeY-py)/ts で立てる。planeY より下の行は地面に寝かせる。
        /// 立つ部分は影を落とし(低すぎる物は落とさない)、寝る部分は落とさない。
        /// </summary>
        void AddBoard(MapData m, MapObjectData o, float planeY, float toward, UvFn uvf, Quads cast, Quads flat, bool upper)
        {
            float ts = m.ts;
            float x0 = o.x / ts, x1 = (o.x + o.w) / ts;
            float zf = -planeY / ts - toward;
            float top = o.y, bottom = o.y + o.h;
            float standBottom = Mathf.Min(bottom, planeY);
            float tilt = standTilt * Mathf.Deg2Rad;
            float ct = Mathf.Cos(tilt), st = Mathf.Sin(tilt);
            Vector3 n = flatShadeBoards ? Vector3.up : new Vector3(0, st, -ct);

            if (standBottom > top)
            {
                float hTop = (planeY - top) / ts, hBot = (planeY - standBottom) / ts;
                float fyBot = (standBottom - top) / o.h;
                var q = (upper || hTop >= minShadowHeight) ? cast : flat;
                q.Add(new Vector3(x0, hBot * ct, zf + hBot * st), new Vector3(x0, hTop * ct, zf + hTop * st),
                      new Vector3(x1, hTop * ct, zf + hTop * st), new Vector3(x1, hBot * ct, zf + hBot * st),
                      uvf(0, fyBot), uvf(0, 0), uvf(1, 0), uvf(1, fyBot), n);
            }
            if (bottom > planeY)
            {
                float zA = -planeY / ts - toward, zB = -bottom / ts;
                float fyA = (planeY - top) / o.h;
                const float lift = 0.003f;
                flat.Add(new Vector3(x0, lift, zA), new Vector3(x1, lift, zA), new Vector3(x1, lift, zB), new Vector3(x0, lift, zB),
                    uvf(0, fyA), uvf(1, fyA), uvf(1, 1), uvf(0, 1), Vector3.up);
            }
        }

        /// <summary>地面は 主人公より手前でも 網目に抜かない(WorldReveal.shader)。</summary>
        public static void NoReveal(GameObject go)
        {
            var b = new MaterialPropertyBlock();
            b.SetFloat("_DRNoReveal", 1f);
            go.GetComponent<Renderer>().SetPropertyBlock(b);
        }

        public static GameObject MakeRenderer(string name, Mesh mesh, Material mat, ShadowCastingMode shadows)
        {
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows;
            mr.receiveShadows = true;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go;
        }
    }
}
