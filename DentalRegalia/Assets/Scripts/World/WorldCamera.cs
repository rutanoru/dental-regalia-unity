using System.Collections.Generic;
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

        [Tooltip("縦持ちでも 横に これだけの 升が 入るよう カメラを 下げる(横長の画面では 変わらない)")]
        public float minTilesWide = 8f;
        /// <summary>縦持ちで カメラを 下げる 倍率(1..2.2)。</summary>
        public static float PortraitK(float aspect, float fovDeg, float dist, float minTiles) =>
            Mathf.Clamp(minTiles / Mathf.Max(0.1f, 2f * Mathf.Tan(fovDeg * 0.5f * Mathf.Deg2Rad) * dist * aspect), 1f, 2.2f);
        /// <summary>画面の 縦横に 合わせた 基本の 距離。</summary>
        public float BaseDistance => distance * PortraitK(m_cam != null ? m_cam.aspect : 16f / 9f, fieldOfView, distance, minTilesWide);
        /// <summary>縦持ちで 下げた 分(霧の 距離を ずらす)。</summary>
        public float PortraitExtra => BaseDistance - distance;

        public float DofStart => BaseDistance + dofStartOffset;
        public float DofEnd => BaseDistance + dofEndOffset;

        void Awake()
        {
            storyW.Set(0f); storyZoom.Set(1f);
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

        // ---------------- 物語の カメラ(TK nakama.js CAMX: 注目点へ 寄る w・寄り z・揺れ)----------------
        /// <summary>TK の TW(ease = smoothstep で from→to を ms で)。</summary>
        public struct Tween
        {
            public float a, b, t0, dur;
            public float Get(float now) { float k = dur <= 0f ? 1f : Mathf.Clamp01((now - t0) / dur); k = k * k * (3f - 2f * k); return a + (b - a) * k; }
            public void To(float v, float sec, float now) { a = Get(now); b = v; t0 = now; dur = Mathf.Max(0f, sec); }
            public void Set(float v) { a = b = v; dur = 0f; }
        }
        public Tween storyW, storyZoom;
        /// <summary>台本の 会話で 上下に 隣り合う 人が いる 間、カメラを これだけ 起こす(度)。
        /// 斜めの カメラでは 手前の 人の 頭が 奥の 人に 大きく 重なる(40° では 0.45 マス、TK の 真上からの 絵は 0.29 マス)。48° で TK 並みに</summary>
        public float stackedPitchAdd = 8f;
        public Tween storyPitch;
        float m_pitchWant;
        /// <summary>今の 傾き(台本で 起こした 分を 足す)。</summary>
        public float EffPitch => pitch + storyPitch.Get(Time.unscaledTime);
        /// <summary>注目点(地面の 世界座標)。storyW が 0 より 大きい 間 そこへ 寄せる。</summary>
        public Vector3 storyFocus;
        /// <summary>注目する 人(TK CAMX.focus = {e}: 動けば ついて行く)。null なら storyFocus。</summary>
        public Transform storyFocusTarget;
        /// <summary>注目点の 高さ(人の 胴の 中ほど。マス)。画面の 中心に 来るのは この高さ。</summary>
        public float storyFocusLift = 0.5f;
        /// <summary>会話窓が 出ている 間、窓の うしろに 隠さない 人(台本の 舞台の 人物と 主人公)。隠れるなら カメラを 下げる。</summary>
        public readonly List<Transform> storyKeep = new List<Transform>();
        /// <summary>会話窓の 上端(画面の 上から の 割合。186/624 の 窓)。</summary>
        public float windowTop = 1f - 186f / 624f;
        /// <summary>注目点を 画面の 上から この割合の 所へ(会話窓を 除いた 範囲の 中央)。</summary>
        [Range(0.2f, 0.5f)] public float storyScreenY = (624f - 186f) * 0.5f / 624f;   // 会話窓(186/624)を 除いた 範囲の 中央
        float m_shakeUntil;
        public void Shake(float sec) { m_shakeUntil = Mathf.Max(m_shakeUntil, Time.unscaledTime + sec); }
        public bool StoryActive => storyW.b > 0f || storyW.Get(Time.unscaledTime) > 0.001f || Mathf.Abs(storyZoom.Get(Time.unscaledTime) - 1f) > 0.001f || storyZoom.b != 1f;
        /// <summary>物語の カメラを 元へ(瞬時)。</summary>
        // 舞台の 人(主人公・台本の 人物)で 同じ 列の 上下に 隣り合う 二人が いるか
        bool Stacked()
        {
            for (int i = 0; i < storyKeep.Count; i++)
            {
                var a = storyKeep[i] != null ? storyKeep[i].GetComponent<WorldCharacter>() : null;
                if (a == null || !a.gameObject.activeInHierarchy || !a.Visible || a.Alpha < 0.05f) continue;
                for (int j = i + 1; j < storyKeep.Count; j++)
                {
                    var b = storyKeep[j] != null ? storyKeep[j].GetComponent<WorldCharacter>() : null;
                    if (b == null || !b.gameObject.activeInHierarchy || !b.Visible || b.Alpha < 0.05f) continue;
                    var ca = a.Cell; var cb = b.Cell;
                    if (ca.x == cb.x && Mathf.Abs(ca.y - cb.y) == 1) return true;
                }
            }
            return false;
        }

        public void StoryReset() { storyPitch.Set(0f); m_pitchWant = 0f; storyW.Set(0f); storyZoom.Set(1f); m_shakeUntil = 0f; storyFocusTarget = null; }

        // ---------------- 町の眺め(TK showPic('view'))----------------
        Tween m_viewW; Vector3 m_viewA, m_viewB; float m_viewT0, m_viewSec = 1f;
        /// <summary>町の名所を a から b へ sec 秒で見て行く(着いたらそのまま)。EndView まで続く。</summary>
        public void BeginView(Vector3 a, Vector3 b, float sec, float inSec) { m_viewA = a; m_viewB = b; m_viewT0 = Time.unscaledTime; m_viewSec = Mathf.Max(0.01f, sec); m_viewW.To(1f, inSec, Time.unscaledTime); }
        public void EndView(float sec) => m_viewW.To(0f, sec, Time.unscaledTime);
        public bool Viewing => m_viewW.b > 0f;

        void LateUpdate()
        {
            if (target == null) return;
            if (m_cam.fieldOfView != fieldOfView) m_cam.fieldOfView = fieldOfView;
            float pw = DialogueService.IsOpen && Stacked() ? stackedPitchAdd : 0f;
            if (pw != m_pitchWant) { m_pitchWant = pw; storyPitch.To(pw, pw > 0f ? 0.6f : 0.7f, Time.unscaledTime); }
            m_focus = Vector3.SmoothDamp(m_focus, Desired(), ref m_vel, smoothTime);
            Apply();
            if (Time.unscaledTime < m_shakeUntil)
            {
                // TK main.js:596 G.translate(±6, ±4)(816×624 の 画面で)
                float hh = Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad) * EffectiveDistance, hw = hh * (m_cam != null ? m_cam.aspect : 1.78f);
                transform.position += transform.right * ((Random.value - 0.5f) * 12f / 816f * 2f * hw) + transform.up * ((Random.value - 0.5f) * 8f / 624f * 2f * hh);
            }
            if (driveDepthOfField && !Mathf.Approximately(m_appliedDist, BaseDistance)) ApplyDof();
        }

        float EffectiveDistance => BaseDistance / Mathf.Max(0.5f, storyZoom.dur == 0f && storyZoom.a == 0f && storyZoom.b == 0f ? 1f : storyZoom.Get(Time.unscaledTime));

        Vector3 Desired()
        {
            float aspect = m_cam != null ? m_cam.aspect : 16f / 9f;
            float talk = DialogueService.IsOpen ? talkScreenY : 0.5f;
            var p = target.position;
            float dist = EffectiveDistance;
            var f = ComputeFocus(p, PlayerCellCenter(p), clampToMap && m_hasBounds, m_mapW, m_mapH, aspect, EffPitch, fieldOfView, dist, lookOffset, edgeMargin, playerMargin, talk);
            float w = storyW.Get(Time.unscaledTime);
            if (w > 0.001f)
            {
                // 注目点(話し手 寄り)を 会話窓を 除いた 範囲の 中央へ。注目点の マスは 画面の 端から 1 マス 内側
                // 注目の 人が 居なく なったら(exit)最後に 居た 所の まま
                if (storyFocusTarget != null) storyFocus = storyFocusTarget.position;
                var sp = storyFocus;
                // 地面から lift の 高さの 点は、地面で lift / tan(pitch) 奥の 点と 画面で 同じ 所に 写る
                sp.z += storyFocusLift / Mathf.Max(0.2f, Mathf.Tan(EffPitch * Mathf.Deg2Rad));
                var g = ComputeFocus(sp, sp, clampToMap && m_hasBounds, m_mapW, m_mapH, aspect, EffPitch, fieldOfView, dist, lookOffset, edgeMargin, 1f, storyScreenY);   // TK adj: 注目点は いつも 話の 窓の ぶん 上(fy + 40)
                f = Vector3.Lerp(f, g, Mathf.Clamp01(w));
            }
            if (DialogueService.IsOpen && storyKeep.Count > 0) f = KeepAboveWindow(f, dist);
            float vw = m_viewW.Get(Time.unscaledTime);
            if (vw > 0.001f)
            {
                float k = Mathf.Clamp01((Time.unscaledTime - m_viewT0) / m_viewSec); k = k * k * (3f - 2f * k);
                var v = Vector3.Lerp(m_viewA, m_viewB, k);
                var g = ComputeFocus(v, v, clampToMap && m_hasBounds, m_mapW, m_mapH, aspect, EffPitch, fieldOfView, dist, lookOffset, edgeMargin, 1f, storyScreenY);
                f = Vector3.Lerp(f, g, vw);
            }
            return f;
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

        /// <summary>画面の 上から の 割合(0 = 上端、1 = 下端)。</summary>
        float ViewTop(Vector3 focus, float dist, Vector3 p)
        {
            var rot = Quaternion.Euler(EffPitch, yaw, 0f);
            var local = Quaternion.Inverse(rot) * (p - (focus - rot * Vector3.forward * dist));
            if (local.z <= 0.01f) return 0.5f;
            return 0.5f - local.y / (local.z * Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad)) * 0.5f;
        }

        // 舞台の 人の 足元が 会話窓に かかるなら 注目点を 手前(南)へ ずらして 人を 窓の 上へ(頭が 画面の 上に 出ない 範囲で)
        Vector3 KeepAboveWindow(Vector3 f, float dist)
        {
            float lim = windowTop - 0.03f;
            for (int it = 0; it < 4; it++)
            {
                float low = -1f, high = 2f;
                foreach (var t in storyKeep)
                {
                    if (t == null || !t.gameObject.activeInHierarchy) continue;
                    var ch = t.GetComponent<WorldCharacter>(); if (ch != null && (!ch.Visible || ch.Alpha <= 0.05f)) continue;
                    low = Mathf.Max(low, ViewTop(f, dist, t.position));
                    high = Mathf.Min(high, ViewTop(f, dist, t.position + (ch != null ? ch.HeadTopLocal : Vector3.up)));
                }
                if (low <= lim) break;
                // 注目点を 1 マス 手前へ ずらした ときの 動きから 要る 量を 出す
                var f2 = f; f2.z -= 1f;
                float k = 0f; foreach (var t in storyKeep) if (t != null) { k = ViewTop(f, dist, t.position) - ViewTop(f2, dist, t.position); break; }
                if (k <= 0.001f) break;
                float dz = (low - lim) / k;
                // 上の 人の 頭が 画面から 出ない 範囲で
                dz = Mathf.Min(dz, Mathf.Max(0f, (high - 0.03f) / k));
                if (dz <= 0.001f) break;
                f.z -= Mathf.Min(dz, 8f);
            }
            return f;
        }

        void Apply()
        {
            var rot = Quaternion.Euler(EffPitch, yaw, 0f);
            transform.SetPositionAndRotation(m_focus - rot * Vector3.forward * EffectiveDistance, rot);
        }

        /// <summary>シーン中の Volume の DepthOfField(Gaussian)へ、カメラ距離に合わせた開始/終了を入れる(実行時の複製に対して)。</summary>
        bool m_dofOff;
        /// <summary>背景の ぼかしを 切る(全面を 塗る 間)。</summary>
        public bool DofOff { get => m_dofOff; set { if (m_dofOff == value) return; m_dofOff = value; if (driveDepthOfField) ApplyDof(); NoVignette(value); } }

        Volume m_noVg; VolumeProfile m_noVgProfile;
        /// <summary>
        /// 真っ白の 四隅が 灰色に ならないように(TK は 四隅まで 白)。ほかの 設定を 無効に すると 描画設定(RPAsset)の 既定の 周辺減光が
        /// 代わりに 出るので、いちばん 上の Volume で 0 を 上書きする(地図の 入れ替わりで 光の 設定が 書き直されても 効く)。
        /// </summary>
        void NoVignette(bool on)
        {
            if (m_noVg == null)
            {
                if (!on) return;
                m_noVgProfile = ScriptableObject.CreateInstance<VolumeProfile>(); m_noVgProfile.hideFlags = HideFlags.DontSave;
                m_noVgProfile.Add<Vignette>(false).intensity.Override(0f);
                var go = new GameObject("NoVignette") { layer = gameObject.layer }; go.transform.SetParent(transform, false);
                m_noVg = go.AddComponent<Volume>(); m_noVg.isGlobal = true; m_noVg.priority = 1000f; m_noVg.sharedProfile = m_noVgProfile;
            }
            m_noVg.weight = on ? 1f : 0f;
        }

        void OnDestroy() { if (m_noVgProfile != null) { foreach (var c in m_noVgProfile.components) CoreUtils.Destroy(c); CoreUtils.Destroy(m_noVgProfile); } }

        public void ApplyDof()
        {
            m_appliedDist = BaseDistance;
            foreach (var v in FindObjectsByType<Volume>())
            {
                if (v.sharedProfile == null || v == m_noVg) continue;
                if (v.profile.TryGet(out DepthOfField dof))
                {
                    dof.mode.Override(DepthOfFieldMode.Gaussian);
                    dof.gaussianStart.Override(DofStart + (m_dofOff ? 1000f : 0f));
                    dof.gaussianEnd.Override(DofEnd + (m_dofOff ? 1000f : 0f));
                }
            }
        }
    }
}
