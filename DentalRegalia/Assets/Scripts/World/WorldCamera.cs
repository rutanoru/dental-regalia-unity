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
            float aspect = m_cam != null ? m_cam.aspect : 16f / 9f;
            float talk = DialogueService.IsOpen ? talkScreenY : 0.5f;
            var p = target.position;
            return ComputeFocus(p, PlayerCellCenter(p), clampToMap && m_hasBounds, m_mapW, m_mapH, aspect, pitch, fieldOfView, distance, lookOffset, edgeMargin, playerMargin, talk);
        }

        [Tooltip("主人公のマスの中心を、画面の左右・上下の端から これだけ(マス)内側に保つ")]
        public float playerMargin = 1.5f;

        /// <summary>主人公の足元(板の原点)から、そのマスの中心(地面)を出す。足元はマスの下端より CharFootForward 手前。</summary>
        public static Vector3 PlayerCellCenter(Vector3 foot) => new Vector3(foot.x, 0f, foot.z + 0.5f + MapBuilder.CharFootForward);

        /// <summary>
        /// 注視点を決める(試験からも呼ぶ)。①主人公 + lookOffset、②会話中は手前へ、③マップの外が見えにくいよう端で止める、
        /// ④それでも主人公のマスの中心が 画面の端から margin マス以内に寄るなら、主人公が入る所まで注視点を戻す(主人公が見えることを優先)。
        /// </summary>
        public static Vector3 ComputeFocus(Vector3 targetPos, Vector3 cellCenter, bool clamp, float mapW, float mapH, float aspect,
            float pitchDeg, float fovDeg, float distance, Vector3 lookOffset, float edgeMargin, float margin, float talkScreenY = 0.5f)
        {
            var f = targetPos + lookOffset;
            float p = pitchDeg * Mathf.Deg2Rad, half = fovDeg * 0.5f * Mathf.Deg2Rad;
            if (talkScreenY < 0.5f)
            {
                // 注視点を手前(南)へずらし、主人公を画面の上側へ: 地面で s 北の点が 画面中心から k(NDC の半分の割合)上に来る
                float k = (0.5f - talkScreenY) * 2f * Mathf.Tan(half);
                f.z -= k * distance / Mathf.Max(0.1f, Mathf.Sin(p) - k * Mathf.Cos(p));
            }
            if (!clamp) return f;
            float camH = distance * Mathf.Sin(p), back = distance * Mathf.Cos(p);
            float below = back - camH / Mathf.Tan(p + half);   // 注視点から画面下端までの奥行き
            float above = camH / Mathf.Tan(Mathf.Max(0.05f, p - half)) - back; // 画面上端まで
            // 画面の上端(奥)ほど横に広く写るので、上端の地面の位置での半幅で寄せる(端の外が見えにくいように)
            float topDepth = camH / Mathf.Sin(Mathf.Max(0.05f, p - half)) * Mathf.Cos(half);
            float halfW = Mathf.Max(distance, topDepth) * Mathf.Tan(half) * aspect;
            f.x = ClampAxis(f.x, halfW - edgeMargin, mapW - halfW + edgeMargin, mapW * 0.5f);
            // z は北が +。マップは z ∈ [-H, 0]
            float zMin = -mapH + below - edgeMargin, zMax = -above + edgeMargin;
            f.z = ClampAxis(f.z, zMin, zMax, -mapH * 0.5f);

            // ④ 主人公を画面に入れる(カメラ空間で 主人公のマスの中心が 端から margin 以上内側)
            var rot = Quaternion.Euler(pitchDeg, 0f, 0f);
            Vector3 fwd = rot * Vector3.forward, up = rot * Vector3.up;
            float tanH = Mathf.Tan(half), tanW = tanH * aspect;
            float marginV = margin * Mathf.Sin(p);   // 地面の 1.5 マスは 画面の縦では sin(pitch) 倍に縮む
            for (int it = 0; it < 4; it++)
            {
                var cam = f - fwd * distance;
                var d = cellCenter - cam;
                float D = Vector3.Dot(d, fwd);
                if (D <= 0.1f) break;
                // 横: 注視点を x へ動かすと 主人公の x はそのまま逆に動く(D は変わらない)
                float lim = Mathf.Max(0f, D * tanW - margin);
                float lx = d.x;
                if (lx > lim) f.x += lx - lim; else if (lx < -lim) f.x += lx + lim;
                // 縦: 注視点を z へ δ 動かすと ローカル y は -δ sin p、D は -δ cos p 変わる → ly(δ) = ly0 - δ sinp、limY(δ) = (D0 - δ cosp) tanH - mV
                float ly = Vector3.Dot(d, up);
                float limY = D * tanH - marginV;
                if (ly > limY) f.z += (ly - limY) / (Mathf.Sin(p) - Mathf.Cos(p) * tanH);
                else if (ly < -limY) f.z += (ly + limY) / (Mathf.Sin(p) + Mathf.Cos(p) * tanH);
            }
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
