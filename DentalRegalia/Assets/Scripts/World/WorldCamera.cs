using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DentalRegalia.World
{
    /// <summary>
    /// HD-2D 風の見下ろし斜めカメラ(ピッチ 40°・FOV 24° のやや望遠)。対象を滑らかに追い、マップの外を見せすぎないよう寄せる。
    /// 被写界深度(Gaussian)の開始/終了をカメラ距離から決めて、シーンの Volume に反映する。
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class WorldCamera : MonoBehaviour
    {
        public Transform target;
        [Range(20f, 70f)] public float pitch = 40f;
        public float yaw = 0f;
        [Range(10f, 60f)] public float fieldOfView = 24f;
        public float distance = 18f;
        [Tooltip("注視点を足元より少し上へ(人物の胸あたり)")]
        public Vector3 lookOffset = new Vector3(0f, 0.6f, 0f);
        public float smoothTime = 0.12f;
        [Tooltip("会話中、主人公を画面の上から何割の位置に置くか(0.5 = 真ん中)。会話窓と手前の屋根に挟まれないように")]
        [Range(0.25f, 0.5f)] public float talkScreenY = 0.4f;
        [Tooltip("マップの外が画面に入りすぎないよう注視点を寄せる")]
        public bool clampToMap = true;
        [Tooltip("寄せる時にマップの外を何マスまで見せるか")]
        public float edgeMargin = 1.0f;

        [Header("Depth of Field (Gaussian)")]
        public bool driveDepthOfField = true;
        [Tooltip("ピント位置(=distance)からぼかし開始までの距離")]
        public float dofStartOffset = 1.5f;
        [Tooltip("ピント位置からぼかし最大までの距離")]
        public float dofEndOffset = 12f;

        Camera m_cam;
        Vector3 m_focus, m_vel;
        float m_mapW, m_mapH;
        bool m_hasBounds;
        float m_appliedDist = -1f;

        public float DofStart => distance + dofStartOffset;
        public float DofEnd => distance + dofEndOffset;

        void Awake()
        {
            m_cam = GetComponent<Camera>();
            m_cam.orthographic = false;
            m_cam.fieldOfView = fieldOfView;
            m_cam.nearClipPlane = 0.3f;
            m_cam.farClipPlane = 200f;
            var data = m_cam.GetUniversalAdditionalCameraData();
            if (data != null) data.renderPostProcessing = true;
        }

        public void SetBounds(int w, int h) { m_mapW = w; m_mapH = h; m_hasBounds = true; }

        /// <summary>補間せずに今の位置へ合わせる(マップ切り替え時)。</summary>
        public void Snap()
        {
            if (target == null) return;
            m_focus = Desired();
            m_vel = Vector3.zero;
            Apply();
        }

        void LateUpdate()
        {
            if (target == null) return;
            if (m_cam.fieldOfView != fieldOfView) m_cam.fieldOfView = fieldOfView;
            m_focus = Vector3.SmoothDamp(m_focus, Desired(), ref m_vel, smoothTime);
            Apply();
            if (driveDepthOfField && !Mathf.Approximately(m_appliedDist, distance)) ApplyDof();
        }

        Vector3 Desired()
        {
            var f = target.position + lookOffset;
            if (DialogueService.IsOpen && talkScreenY < 0.5f)
            {
                // 注視点を手前(南)へずらし、主人公を画面の上側へ: 地面で s 北の点が 画面中心から k(NDC の半分の割合)上に来る
                float pp = pitch * Mathf.Deg2Rad, hh = fieldOfView * 0.5f * Mathf.Deg2Rad;
                float k = (0.5f - talkScreenY) * 2f * Mathf.Tan(hh);
                f.z -= k * distance / Mathf.Max(0.1f, Mathf.Sin(pp) - k * Mathf.Cos(pp));
            }
            if (!clampToMap || !m_hasBounds) return f;
            float p = pitch * Mathf.Deg2Rad, half = fieldOfView * 0.5f * Mathf.Deg2Rad;
            float aspect = m_cam != null ? m_cam.aspect : 16f / 9f;
            float camH = distance * Mathf.Sin(p), back = distance * Mathf.Cos(p);
            float below = back - camH / Mathf.Tan(p + half);   // 注視点から画面下端までの奥行き
            float above = camH / Mathf.Tan(Mathf.Max(0.05f, p - half)) - back; // 画面上端まで
            // 画面の上端(奥)ほど横に広く写るので、上端の地面の位置での半幅で寄せる(端の外が見えにくいように)
            float topDepth = camH / Mathf.Sin(Mathf.Max(0.05f, p - half)) * Mathf.Cos(half);
            float halfW = Mathf.Max(distance, topDepth) * Mathf.Tan(half) * aspect;
            f.x = ClampAxis(f.x, halfW - edgeMargin, m_mapW - halfW + edgeMargin, m_mapW * 0.5f);
            // z は北が +。マップは z ∈ [-H, 0]
            float zMin = -m_mapH + below - edgeMargin, zMax = -above + edgeMargin;
            f.z = ClampAxis(f.z, zMin, zMax, -m_mapH * 0.5f);
            return f;
        }

        static float ClampAxis(float v, float lo, float hi, float center) => lo > hi ? center : Mathf.Clamp(v, lo, hi);

        void Apply()
        {
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            transform.SetPositionAndRotation(m_focus - rot * Vector3.forward * distance, rot);
        }

        /// <summary>シーン中の Volume の DepthOfField(Gaussian)へ、カメラ距離に合わせた開始/終了を入れる(実行時の複製に対して)。</summary>
        public void ApplyDof()
        {
            m_appliedDist = distance;
            foreach (var v in FindObjectsByType<Volume>())
            {
                if (v.sharedProfile == null) continue;
                if (v.profile.TryGet(out DepthOfField dof))
                {
                    dof.mode.Override(DepthOfFieldMode.Gaussian);
                    dof.gaussianStart.Override(DofStart);
                    dof.gaussianEnd.Override(DofEnd);
                }
            }
        }
    }
}
