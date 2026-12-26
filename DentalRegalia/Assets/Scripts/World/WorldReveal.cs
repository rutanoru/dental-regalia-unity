using System.Collections.Generic;
using DentalRegalia.Story;
using UnityEngine;

namespace DentalRegalia.World
{
    /// <summary>
    /// 建物の裏に入った主人公を見えるようにする。
    /// ・主人公より手前にある物(屋根・壁・木)を、画面上の主人公のまわりだけ網目抜きで 3〜4 割に透かす(WorldReveal.shader、グローバル値)。
    /// ・それでも隠れる部分には、主人公の薄い影絵(WorldSilhouette.shader、ZTest Greater)を重ねる(WorldCharacter.EnableSilhouette)。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class WorldReveal : MonoBehaviour
    {
        public WorldManager world;
        [Tooltip("透かす円の半径(ワールド単位 = マス)")] public float radius = 1.7f;
        [Tooltip("透かした所に残す割合(0.35 = 35% 残る)")] [Range(0, 1)] public float keep = 0.35f;
        [Tooltip("主人公よりこれだけ手前の物だけ透かす(ワールド単位)")] public float depthMargin = 0.6f;
        [Tooltip("縁のぼかし(0..1)")] [Range(0, 1)] public float feather = 0.35f;
        [Tooltip("透かす中心の高さ(足もとから。マス)")] public float centerHeight = 0.75f;
        [Tooltip("現れ・消えの速さ(秒)")] public float fadeTime = 0.25f;
        [Tooltip("透かす形を画面の下(手前)へ伸ばす長さ(半径の倍数)。手前の家の屋根が足もとの道をふさがないように")] public float extendDown = 1.4f;

        static readonly int PosId = Shader.PropertyToID("_DRRevealPosWS");
        static readonly int ParamId = Shader.PropertyToID("_DRRevealParams");
        static readonly int ShapeId = Shader.PropertyToID("_DRRevealShape");
        float m_amount;
        [Tooltip("台本の 間、話し手・主人公を 隠す 物(家・木)に 残す 割合")] [Range(0, 1)] public float storyKeep = 0.4f;
        static readonly int BoxCountId = Shader.PropertyToID("_DRBoxCount");
        static readonly int BoxMinId = Shader.PropertyToID("_DRBoxMin");
        static readonly int BoxMaxId = Shader.PropertyToID("_DRBoxMax");
        const int MaxBoxes = 8;
        readonly Vector4[] m_min = new Vector4[MaxBoxes], m_max = new Vector4[MaxBoxes];
        // 囲みの 番号 → 薄さ(0..1)。現れ・消えを なめらかに
        readonly Dictionary<int, float> m_boxAmt = new Dictionary<int, float>();
        readonly HashSet<int> m_hit = new HashSet<int>();
        readonly List<int> m_tmp = new List<int>();
        MapBuilder m_boxMap;
        /// <summary>試験用: 今 薄くしている 物の 数。</summary>
        public int BoxCount { get; private set; }
        /// <summary>台本の 間か(丸い 透かしを やめて 物 まるごとを 薄くする)。</summary>
        public static bool StoryMode => StoryRunner.IsRunning && WorldStoryStage.Active != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Shader.SetGlobalVector(PosId, Vector4.zero); Shader.SetGlobalFloat(BoxCountId, 0f); }

        void OnDisable() { Shader.SetGlobalVector(PosId, Vector4.zero); Shader.SetGlobalFloat(BoxCountId, 0f); BoxCount = 0; }

        void LateUpdate()
        {
            if (world == null) world = WorldManager.Instance;
            bool on = world != null && world.player != null && world.Current != null && world.player.Character != null;
            m_amount = Mathf.MoveTowards(m_amount, on ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, fadeTime));
            UpdateBoxes(on);
            if (on && StoryMode) on = false;   // 台本の 間は 丸い 透かしを やめる(半円の 網目が 目立つ)
            if (!on || m_amount <= 0f) { Shader.SetGlobalVector(PosId, Vector4.zero); return; }
            var p = world.player.Character.transform.position + Vector3.up * centerHeight;
            Shader.SetGlobalVector(PosId, new Vector4(p.x, p.y, p.z, 1f));
            // なめらかに: 残す割合を 1 → keep へ
            Shader.SetGlobalVector(ParamId, new Vector4(radius, Mathf.Lerp(1f, keep, m_amount), depthMargin, feather));
            Shader.SetGlobalVector(ShapeId, new Vector4(extendDown, 0f, 0f, 0f));
        }

        // 台本の 間: カメラから 主人公・話し手・舞台の 人物へ の 線を さえぎる 物を まるごと 薄く(さえぎって いない 物は 抜かない)
        void UpdateBoxes(bool on)
        {
            var b = world != null ? world.builder : null;
            if (b != m_boxMap) { m_boxAmt.Clear(); m_boxMap = b; }
            m_hit.Clear();
            var cam = world != null && world.worldCamera != null ? world.worldCamera.GetComponent<Camera>() : null;
            if (on && StoryMode && b != null && b.Root != null && cam != null)
            {
                var eye = cam.transform.position;
                var mtx = b.Root.localToWorldMatrix;
                void Test(WorldCharacter c)
                {
                    if (c == null || !c.gameObject.activeInHierarchy || !c.Visible || c.Alpha <= 0.05f) return;
                    var foot = c.transform.position;
                    float hgt = Mathf.Max(0.6f, c.FigureHeight);
                    for (int s = 0; s < 3; s++)
                    {
                        var p = foot + Vector3.up * (hgt * (0.15f + 0.4f * s));
                        var d = p - eye; float len = d.magnitude; if (len < 0.01f) continue;
                        var ray = new Ray(eye, d / len);
                        for (int i = 0; i < b.ObjectBounds.Count; i++)
                        {
                            var bb = WorldBounds(b.ObjectBounds[i], mtx);
                            if (bb.Contains(foot + Vector3.up * 0.3f)) continue;   // 人が 中に いる 物(門・アーチ)は 抜かない
                            if (bb.IntersectRay(ray, out float t) && t < len - 0.3f) m_hit.Add(i);
                        }
                    }
                }
                Test(world.player != null ? world.player.Character : null);
                var st = WorldStoryStage.Active;
                if (st != null) Test(st.Speaker);
                foreach (var t in world.worldCamera.storyKeep) if (t != null) Test(t.GetComponent<WorldCharacter>());
            }
            float step = Time.deltaTime / Mathf.Max(0.01f, fadeTime);
            foreach (var i in m_hit) if (!m_boxAmt.ContainsKey(i)) m_boxAmt[i] = 0f;
            m_tmp.Clear(); m_tmp.AddRange(m_boxAmt.Keys);
            int n = 0;
            foreach (var i in m_tmp)
            {
                float a = Mathf.MoveTowards(m_boxAmt[i], m_hit.Contains(i) ? 1f : 0f, step);
                if (a <= 0f) { m_boxAmt.Remove(i); continue; }
                m_boxAmt[i] = a;
                if (n >= MaxBoxes || b == null || i >= b.ObjectBounds.Count) continue;
                var bb = WorldBounds(b.ObjectBounds[i], b.Root.localToWorldMatrix);
                var lo = bb.min; lo.y = Mathf.Max(lo.y, 0.05f);   // 地面に 敷いた 物は 薄くしない
                m_min[n] = new Vector4(lo.x, lo.y, lo.z, a);
                m_max[n] = new Vector4(bb.max.x, bb.max.y, bb.max.z, storyKeep);
                n++;
            }
            BoxCount = n;
            Shader.SetGlobalFloat(BoxCountId, n);
            if (n > 0) { Shader.SetGlobalVectorArray(BoxMinId, m_min); Shader.SetGlobalVectorArray(BoxMaxId, m_max); }
        }

        static Bounds WorldBounds(Bounds lb, Matrix4x4 m)
        {
            var r = new Bounds(m.MultiplyPoint3x4(lb.min), Vector3.zero);
            r.Encapsulate(m.MultiplyPoint3x4(lb.max));
            return r;
        }
    }
}
