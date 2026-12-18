using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DentalRegalia.World
{
    /// <summary>
    /// マップ JSON から HD-2D の見た目を組み立てる。
    /// 座標: TK のマス (x,y) の中心 = ワールド (x+0.5, 0, -(y+0.5))。1マス = 1ユニット。北(TK の上)が +Z。
    /// 地面 = 水平の板、stand = 足元の行で立つ板(後ろへ standTilt 度だけ倒してカメラに向ける)、
    /// flat = 地面に貼る、upper = 下にある stand と同じ面に載せて一体にする(無ければ自分の下端で立てる)。
    /// </summary>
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

        public Transform Root { get; private set; }
        public MapData Map { get; private set; }

        readonly List<Object> m_owned = new List<Object>();
        readonly List<Object> m_persistent = new List<Object>();

        /// <summary>ワールド座標: TK マップ画素 → (x, 0, z)。</summary>
        public static Vector3 PixelToWorld(MapData m, float px, float py) => new Vector3(px / m.ts, 0f, -py / m.ts);

        /// <summary>マスの中心のワールド座標。</summary>
        public static Vector3 CellCenter(int x, int y) => new Vector3(x + 0.5f, 0f, -(y + 0.5f));

        /// <summary>人物の足元: TK と同じく「コマの下端中央 = マスの下端中央」。同じ行の立つ板より少しだけ手前に出す。</summary>
        public const float CharFootForward = 0.04f;
        public static Vector3 CellFoot(int x, int y) => new Vector3(x + 0.5f, 0f, -(y + 1f) - CharFootForward);

        public Transform Build(MapData map)
        {
            Clear();
            Map = map;
            Root = new GameObject("Map_" + map.id).transform;
            Root.SetParent(transform, false);
            BuildGround(map);
            BuildObjects(map);
            return Root;
        }

        public void Clear()
        {
            if (Root != null) Destroy(Root.gameObject);
            foreach (var o in m_owned) if (o != null) Destroy(o);
            m_owned.Clear();
            Root = null;
            Map = null;
        }

        void OnDestroy()
        {
            Clear();
            foreach (var o in m_persistent) if (o != null) Destroy(o);
            m_persistent.Clear();
        }

        /// <summary>この MapBuilder が後始末する(マップ切り替え時に破棄)。</summary>
        public T Own<T>(T o) where T : Object { m_owned.Add(o); return o; }

        /// <summary>マップを替えても残す物(プレイヤーの絵など)。MapBuilder の破棄時に後始末。</summary>
        public T OwnPersistent<T>(T o) where T : Object { m_persistent.Add(o); return o; }

        public Material CutoutMaterial(Texture tex, bool persistent = false)
        {
            var m = WorldAssets.MakeCutout(cutoutTemplate, tex);
            return persistent ? OwnPersistent(m) : Own(m);
        }

        // ---------------- 地面 ----------------
        void BuildGround(MapData m)
        {
            var tex = WorldAssets.LoadTexture(m.resourceRoot, m.ground);
            float W = m.w, H = m.h;
            var mesh = Own(new Mesh { name = "Ground_" + m.id });
            mesh.vertices = new[] { new Vector3(0, 0, 0), new Vector3(W, 0, 0), new Vector3(W, 0, -H), new Vector3(0, 0, -H) };
            mesh.uv = new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0) };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            Material mat;
            if (tex != null) mat = Own(WorldAssets.MakeGround(groundTemplate, tex));
            else
            {
                Debug.LogWarning("[World] ground texture not found: " + m.resourceRoot + "/" + m.ground);
                mat = Own(WorldAssets.MakeGround(groundTemplate, Texture2D.grayTexture));
            }
            var go = MakeRenderer("Ground", mesh, mat, ShadowCastingMode.Off);
            go.transform.SetParent(Root, false);
        }

        // ---------------- 物体 ----------------
        void BuildObjects(MapData m)
        {
            var stands = new List<MapObjectData>();
            foreach (var o in m.objects) if (o.layer == "stand") stands.Add(o);

            var parent = new GameObject("Objects").transform;
            parent.SetParent(Root, false);
            int flatOrder = 0, i = 0;
            foreach (var o in m.objects)
            {
                i++;
                var tex = WorldAssets.LoadTexture(m.resourceRoot, o.sprite);
                if (tex == null) { Debug.LogWarning("[World] object sprite not found: " + o.sprite); continue; }
                var mat = CutoutMaterial(tex);
                string nm = i.ToString("000") + "_" + o.layer + "_" + Short(o.sprite);
                GameObject go;
                switch (o.layer)
                {
                    case "flat":
                        go = MakeRenderer(nm, FlatMesh(m, o, 0.002f + 0.0004f * (flatOrder++ % 20)), mat, ShadowCastingMode.Off);
                        break;
                    case "upper":
                        {
                            var host = FindHost(o, stands);
                            float plane = host != null ? host.footY : o.y + o.h;
                            // 同じ面で重なると Z ファイトするので、ほんの少し手前に出す
                            go = MakeBoard(nm, m, o, plane, mat, host != null ? 0.004f : 0f);
                            break;
                        }
                    default:
                        go = MakeBoard(nm, m, o, Mathf.Clamp(o.footY, o.y, o.y + o.h), mat, 0f);
                        break;
                }
                go.transform.SetParent(parent, false);
            }
        }

        static string Short(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int k = s.LastIndexOf('/');
            return k >= 0 ? s.Substring(k + 1) : s;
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
                if (u.y >= s.footY) continue;               // stand の足元より下にある upper は別物
                float gap = s.y - uBottom;                  // 正 = upper の下端と stand の上端の隙間
                if (gap > 6f) continue;                     // 離れすぎ
                if (uBottom > s.footY + 2f) continue;
                float score = Mathf.Abs(gap) - ov * 0.01f;
                if (score < bestScore) { bestScore = score; best = s; }
            }
            return best;
        }

        Mesh FlatMesh(MapData m, MapObjectData o, float lift)
        {
            float x0 = o.x / m.ts, x1 = (o.x + o.w) / m.ts, z0 = -o.y / m.ts, z1 = -(o.y + o.h) / m.ts;
            var mesh = Own(new Mesh { name = "Flat" });
            mesh.vertices = new[] { new Vector3(x0, lift, z0), new Vector3(x1, lift, z0), new Vector3(x1, lift, z1), new Vector3(x0, lift, z1) };
            mesh.uv = new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0) };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// 絵の行 py を、足元の行 planeY の線上に高さ (planeY-py)/ts で立てる。planeY より下の行は地面に寝かせる。
        /// 立つ部分は影を落とし、寝る部分は落とさない(別の子)。
        /// </summary>
        GameObject MakeBoard(string name, MapData m, MapObjectData o, float planeY, Material mat, float toward)
        {
            float ts = m.ts;
            float x0 = o.x / ts, x1 = (o.x + o.w) / ts;
            float zf = -planeY / ts - toward;
            float top = o.y, bottom = o.y + o.h;
            float standBottom = Mathf.Min(bottom, planeY);
            var root = new GameObject(name);

            float tilt = standTilt * Mathf.Deg2Rad;
            float ct = Mathf.Cos(tilt), st = Mathf.Sin(tilt);
            Vector3 n = flatShadeBoards ? Vector3.up : new Vector3(0, st, -ct);

            if (standBottom > top)
            {
                float hTop = (planeY - top) / ts, hBot = (planeY - standBottom) / ts;
                float vTop = 1f, vBot = 1f - (standBottom - top) / o.h;
                var mesh = Own(new Mesh { name = "Stand" });
                mesh.vertices = new[]
                {
                    new Vector3(x0, hBot * ct, zf + hBot * st), new Vector3(x0, hTop * ct, zf + hTop * st),
                    new Vector3(x1, hTop * ct, zf + hTop * st), new Vector3(x1, hBot * ct, zf + hBot * st),
                };
                mesh.uv = new[] { new Vector2(0, vBot), new Vector2(0, vTop), new Vector2(1, vTop), new Vector2(1, vBot) };
                mesh.normals = new[] { n, n, n, n };
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                mesh.RecalculateBounds();
                MakeRenderer("stand", mesh, mat, ShadowCastingMode.On).transform.SetParent(root.transform, false);
            }
            if (bottom > planeY)
            {
                // 足元より下に描かれている部分(影・敷石など)は地面へ
                float zA = -planeY / ts - toward, zB = -bottom / ts;
                float vA = 1f - (planeY - top) / o.h;
                var mesh = Own(new Mesh { name = "Foot" });
                const float lift = 0.003f;
                mesh.vertices = new[] { new Vector3(x0, lift, zA), new Vector3(x1, lift, zA), new Vector3(x1, lift, zB), new Vector3(x0, lift, zB) };
                mesh.uv = new[] { new Vector2(0, vA), new Vector2(1, vA), new Vector2(1, 0), new Vector2(0, 0) };
                mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                mesh.RecalculateBounds();
                MakeRenderer("foot", mesh, mat, ShadowCastingMode.Off).transform.SetParent(root.transform, false);
            }
            return root;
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
