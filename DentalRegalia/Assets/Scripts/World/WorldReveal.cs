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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Shader.SetGlobalVector(PosId, Vector4.zero); }

        void OnDisable() { Shader.SetGlobalVector(PosId, Vector4.zero); }

        void LateUpdate()
        {
            if (world == null) world = WorldManager.Instance;
            bool on = world != null && world.player != null && world.Current != null && world.player.Character != null;
            m_amount = Mathf.MoveTowards(m_amount, on ? 1f : 0f, Time.deltaTime / Mathf.Max(0.01f, fadeTime));
            if (!on || m_amount <= 0f) { Shader.SetGlobalVector(PosId, Vector4.zero); return; }
            var p = world.player.Character.transform.position + Vector3.up * centerHeight;
            Shader.SetGlobalVector(PosId, new Vector4(p.x, p.y, p.z, 1f));
            // なめらかに: 残す割合を 1 → keep へ
            Shader.SetGlobalVector(ParamId, new Vector4(radius, Mathf.Lerp(1f, keep, m_amount), depthMargin, feather));
            Shader.SetGlobalVector(ShapeId, new Vector4(extendDown, 0f, 0f, 0f));
        }
    }
}
