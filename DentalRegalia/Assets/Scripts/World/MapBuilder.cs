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
            if (lm.Atlas != null) BuildObjectsAtlas(map, lm.Atlas);
            else if (map.objects.Count > 0) Debug.LogWarning("[World] " + map.id + ": アトラスが無いので物を置かない");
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
        void BuildGround(MapData m, Texture2D tex)
        {
            float W = m.w, H = m.h;
            var mesh = Own(new Mesh { name = "Ground_" + m.id });
            mesh.vertices = new[] { new Vector3(0, 0, 0), new Vector3(W, 0, 0), new Vector3(W, 0, -H), new Vector3(0, 0, -H) };
            mesh.uv = new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0) };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            if (tex == null) Debug.LogWarning("[World] ground texture not found: " + m.id);
            else { tex.filterMode = FilterMode.Point; tex.wrapMode = TextureWrapMode.Clamp; }
            var mat = Own(WorldAssets.MakeGround(groundTemplate, tex != null ? tex : Texture2D.grayTexture));
            var go = MakeRenderer("Ground", mesh, mat, ShadowCastingMode.Off);
            go.transform.SetParent(Root, false);
            RendererCount++;
        }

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


        void BuildObjectsAtlas(MapData m, Texture2D atlas)
        {
            atlas.filterMode = FilterMode.Point; atlas.wrapMode = TextureWrapMode.Clamp;
            var stands = new List<MapObjectData>();
            foreach (var o in m.objects) if (o.layer == "stand") stands.Add(o);
            var cast = new Quads();
            var flat = new Quads();
            int flatOrder = 0, skipped = 0;
            foreach (var o in m.objects)
            {
                if (!o.hasRect || o.w <= 0 || o.h <= 0) { skipped++; continue; }
                AddObject(m, o, stands, AtlasUv(o, atlas), cast, flat, ref flatOrder);
            }
            if (skipped > 0) Debug.LogWarning("[World] " + m.id + ": rect の無い物 " + skipped + " 個を飛ばした");
            var mat = Own(WorldAssets.MakeCutout(cutoutTemplate, atlas));
            var parent = new GameObject("Objects").transform;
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
                    AddBoard(m, o, Mathf.Clamp(o.footY, o.y, o.y + o.h), 0f, uvf, cast, flat, false);
                    break;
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
