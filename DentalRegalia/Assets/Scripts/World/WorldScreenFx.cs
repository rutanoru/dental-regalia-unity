using UnityEngine;
using UnityEngine.Rendering;

namespace DentalRegalia.World
{
    /// <summary>
    /// 物語の 画面の 色味・明暗(TK の 地図の 上に 重ねて 描く 物)。カメラの すぐ前の 板で 出す(会話窓など UI の 下)。
    ///   tint   … CAMX.tint / tintC(nakama.js renderMap: 全面に globalAlpha = tint で 塗る)
    ///   fade   … fadeTo(a, ms, col) の 薄暗がり・色つきの 溶暗(黒い 全面の 溶暗は Story の 幕が 受けもつ)
    ///   flash  … flash(col, ms)(main.js:601: 1 → 0 を ms で)
    ///   lb     … CAMX.lb シネマ帯(上下 58px / 624px)
    /// </summary>
    public sealed class WorldScreenFx : MonoBehaviour
    {
        public WorldCamera.Tween tint, fade, lb;
        public Color tintColor = Color.black, fadeColor = Color.black;
        Color m_flashCol; float m_flashT0, m_flashDur;
        Renderer m_tintR, m_fadeR, m_flashR, m_topR, m_botR;
        Material m_tintM, m_fadeM, m_flashM, m_barM;
        Camera m_cam;

        public static WorldScreenFx For(Camera cam)
        {
            if (cam == null) return null;
            var fx = cam.GetComponent<WorldScreenFx>();
            if (fx == null) fx = cam.gameObject.AddComponent<WorldScreenFx>();
            if (cam.GetComponent<WorldWhiteDark>() == null) cam.gameObject.AddComponent<WorldWhiteDark>();
            return fx;
        }

        void Awake() { m_cam = GetComponent<Camera>(); tint.Set(0f); fade.Set(0f); lb.Set(0f); }

        Renderer Quad(string name, out Material mat, int queue) => MakeQuad(transform, name, out mat, queue);

        public static Renderer MakeQuad(Transform parent, string name, out Material mat, int queue)
        {
            mat = null;
            if (WorldAssets.EffectMaterial == null) return null;
            var mesh = new Mesh { name = "Fx_" + name };
            mesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(-0.5f, 0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(0.5f, -0.5f, 0) };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds(); mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f);
            var go = new GameObject("Fx_" + name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            mat = new Material(WorldAssets.EffectMaterial) { name = "Fx_" + name, renderQueue = queue };
            var white = Texture2D.whiteTexture;
            mat.mainTexture = white; if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", white);
            r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.enabled = false;
            return r;
        }

        static void SetCol(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        public void Flash(Color c, float sec) { m_flashCol = c; m_flashT0 = Time.unscaledTime; m_flashDur = Mathf.Max(0.01f, sec); }

        /// <summary>すべて 元へ(瞬時)。</summary>
        public void ResetAll() { tint.Set(0f); fade.Set(0f); lb.Set(0f); m_flashDur = 0f; LateUpdate(); }

        public bool AnyVisible => (m_tintR != null && m_tintR.enabled) || (m_fadeR != null && m_fadeR.enabled) || (m_flashR != null && m_flashR.enabled) || (m_topR != null && m_topR.enabled);

        void LateUpdate()
        {
            if (m_cam == null) return;
            float now = Time.unscaledTime;
            float d = m_cam.nearClipPlane + 0.02f;
            float hh = Mathf.Tan(m_cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * d, hw = hh * m_cam.aspect;
            float ta = tint.Get(now), fa = fade.Get(now), la = lb.Get(now);
            float ka = m_flashDur > 0f ? 1f - (now - m_flashT0) / m_flashDur : 0f;
            if (ta > 0.004f && m_tintR == null) m_tintR = Quad("tint", out m_tintM, 3988);
            if (fa > 0.004f && m_fadeR == null) m_fadeR = Quad("fade", out m_fadeM, 3992);
            if (ka > 0f && m_flashR == null) m_flashR = Quad("flash", out m_flashM, 3994);
            if (la > 0.004f && m_topR == null) { m_topR = Quad("lbTop", out m_barM, 3996); m_botR = Quad("lbBot", out _, 3996); if (m_botR != null) m_botR.sharedMaterial = m_barM; SetCol(m_barM, Color.black); }
            // 真っ白・真っ黒の 上に 被写界深度の 縁取りが 残らないように
            var wc = GetComponent<WorldCamera>(); if (wc != null) wc.DofOff = fa > 0.95f || (ta > 0.3f && WorldWhiteDark.IsLight(tintColor));
            Full(m_tintR, m_tintM, ta > 0.004f, new Color(tintColor.r, tintColor.g, tintColor.b, LinAlpha(ta, tintColor)), d, hw, hh);
            Full(m_fadeR, m_fadeM, fa > 0.004f, new Color(fadeColor.r, fadeColor.g, fadeColor.b, LinAlpha(fa, fadeColor)), d, hw, hh);
            Full(m_flashR, m_flashM, ka > 0f, new Color(m_flashCol.r, m_flashCol.g, m_flashCol.b, LinAlpha(Mathf.Clamp01(ka), m_flashCol)), d, hw, hh);
            if (ka <= 0f) m_flashDur = 0f;
            if (m_topR != null)
            {
                bool on = la > 0.004f; float bh = 58f / 624f * 2f * hh * la;
                m_topR.enabled = on; m_botR.enabled = on;
                if (on)
                {
                    m_topR.transform.localPosition = new Vector3(0, hh - bh * 0.5f, d); m_topR.transform.localScale = new Vector3(hw * 2.2f, bh, 1);
                    m_botR.transform.localPosition = new Vector3(0, -hh + bh * 0.5f, d); m_botR.transform.localScale = new Vector3(hw * 2.2f, bh, 1);
                    m_topR.transform.localRotation = m_botR.transform.localRotation = Quaternion.identity;
                }
            }
        }

        /// <summary>
        /// TK(2D canvas)は 画面の 値の まま 重ねるが、こちらは リニアで 重なる。同じ 濃さに 見える 透明度へ 直す
        /// (そのままだと、明るい 色は 濃すぎ、暗い 色は 薄すぎる)。下地は 中ほどの 明るさで 見積もる。
        /// </summary>
        public static float LinAlpha(float a, Color c)
        {
            if (a <= 0f || a >= 1f || QualitySettings.activeColorSpace != ColorSpace.Linear) return a;
            float to = Mathf.Max(c.r, c.g, c.b), from = to > 0.5f ? 0.18f : 0.5f;
            if (Mathf.Abs(to - from) < 0.08f) return a;
            float l0 = Mathf.GammaToLinearSpace(from);
            return Mathf.Clamp01((Mathf.GammaToLinearSpace(Mathf.Lerp(from, to, a)) - l0) / (Mathf.GammaToLinearSpace(to) - l0));
        }

        static void Full(Renderer r, Material m, bool on, Color c, float d, float hw, float hh)
        {
            if (r == null) return;
            r.enabled = on;
            if (!on) return;
            SetCol(m, c);
            r.transform.localPosition = new Vector3(0, 0, d); r.transform.localRotation = Quaternion.identity;
            r.transform.localScale = new Vector3(hw * 2.2f, hh * 2.2f, 1);
        }

        void OnDestroy()
        {
            foreach (var m in new[] { m_tintM, m_fadeM, m_flashM, m_barM }) if (m != null) Destroy(m);
        }
    }
}
