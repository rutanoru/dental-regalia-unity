using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DentalRegalia.World
{
    /// <summary>
    /// 白い 闇(TK nakama.js 10396〜10416): U5 で 画面が 白く 染まる 間、主人公は 薄れず、足もとに 青い 影、
    /// 道の 5 升ほど 先に 金色の 光が 息づく。4 秒 立ち止まると「歌は、まえの ほうから 聞こえる。」。
    /// あわせて、夜明けの あと 王都へ 戻った 最初の 30 秒の 朝の 金色(TK GOLD)。
    /// </summary>
    public sealed class WorldWhiteDark : MonoBehaviour
    {
        const string HintText = "歌は、まえの ほうから 聞こえる。";
        Camera m_cam; WorldScreenFx m_fx;
        Renderer m_glow, m_foot, m_gold; Material m_glowM, m_footM, m_goldM;
        Texture2D m_glowT, m_footT, m_goldT;
        WorldCharacter m_hero; Vector2Int m_at; float m_still = -1f;
        TextMeshProUGUI m_hint; float m_hintA; GameObject m_hintGo;
        float m_goldT0 = -1f;

        /// <summary>白い 闇の 中か(検分・試験用)。</summary>
        public bool On { get; private set; }

        /// <summary>白い 場面か(TK white(): 白い 溶暗 0.5 超・白い 色味 0.4 超・白の門の 底)。語りの 箱を なくし 紺の 字に する 合図。</summary>
        public static bool WhiteScene
        {
            get
            {
                var w = WorldManager.Instance; if (w == null || w.worldCamera == null) return false;
                var fx = w.worldCamera.GetComponent<WorldScreenFx>(); float now = Time.unscaledTime;
                if (fx != null)
                {
                    if (fx.fade.Get(now) > 0.5f) return IsLight(fx.fadeColor);
                    if (fx.tint.Get(now) > 0.4f && IsLight(fx.tintColor)) return true;
                }
                return WorldStoryStage.Active != null && WorldStoryStage.Active.InVoid;
            }
        }

        void Awake() { m_cam = GetComponent<Camera>(); m_fx = GetComponent<WorldScreenFx>(); }

        public static bool IsLight(Color c) => 0.3f * c.r + 0.59f * c.g + 0.11f * c.b > 0.7f;

        /// <summary>歩ける 道を 上へ たどった 5 升ほど 先(TK ahead)。</summary>
        public static bool Ahead(System.Func<int, int, bool> pass, int x0, int y0, out int x, out int y)
        {
            x = x0; y = y0; int n = 0;
            while (n < 6 && y > 0)
            {
                bool hit = false;
                foreach (int d in new[] { 0, 1, -1, 2, -2, 3, -3 }) if (pass(x + d, y - 1)) { x += d; hit = true; break; }
                if (!hit) break;
                y--; n++;
            }
            return n > 0;
        }

        /// <summary>朝の 金色の 強さ(TK: 9 秒まで 1、21 秒 かけて 0)。</summary>
        public static float GoldAt(float t) { if (t < 0f || t > 30f) return 0f; float k = Mathf.Clamp01((t - 9f) / 21f); return 1f - k * k * (3f - 2f * k); }

        void LateUpdate()
        {
            var w = WorldManager.Instance;
            var pl = w != null && w.player != null ? w.player.Character : null;
            On = m_fx != null && w != null && w.Current != null && w.Current.id == "U5" && pl != null && pl.Visible
                 && IsLight(m_fx.tintColor) && m_fx.tint.Get(Time.unscaledTime) > 0.3f && w.worldCamera != null && w.worldCamera.storyZoom.Get(Time.unscaledTime) < 1.01f;
            if (m_hero != null && (m_hero != pl || !On)) { m_hero.SetOverTint(0); m_hero = null; }
            if (On) { m_hero = pl; pl.SetOverTint(3991); }
            Glow(w, pl); Hint(pl); Gold(w);
        }

        void Glow(WorldManager w, WorldCharacter pl)
        {
            int ax = 0, ay = 0;
            bool ahead = On && Ahead((x, y) => w.Current.IsPassable(x, y), pl.Cell.x, pl.Cell.y, out ax, out ay);
            if (On && m_glow == null)
            {
                m_glowT = Radial(64, r => r < 0.3f ? Color.Lerp(new Color(1f, 184 / 255f, 60 / 255f, 1f), new Color(1f, 206 / 255f, 110 / 255f, 0.57f), r / 0.3f) : Color.Lerp(new Color(1f, 206 / 255f, 110 / 255f, 0.57f), new Color(1f, 236 / 255f, 190 / 255f, 0f), (r - 0.3f) / 0.7f));
                m_footT = Radial(32, r => new Color(70 / 255f, 84 / 255f, 130 / 255f, 1f - r));
                m_glow = Quad("Ahead", m_glowT, 3989, out m_glowM); m_foot = Quad("Foot", m_footT, 3990, out m_footM);
            }
            if (m_glow != null) m_glow.enabled = ahead;
            if (m_foot != null) m_foot.enabled = On;
            if (!On) return;
            float p = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime / 0.76f);
            if (ahead)
            {
                var vp = m_cam.WorldToViewportPoint(new Vector3(ax + 0.5f, 0f, -(ay + 0.5f)));
                vp.y = Mathf.Min(vp.y, 1f - 70f / 624f);
                Board(m_glow, m_glowM, vp, (84f + p * 26f) / 48f, 1f, 0.34f + 0.5f * p);
            }
            Board(m_foot, m_footM, m_cam.WorldToViewportPoint(pl.transform.position + Vector3.up * 0.05f), 34f / 48f, 0.38f, 0.34f);
        }

        // 画面に まっすぐな 板。地面に 隠れないよう カメラへ 近づけて 置く(見える 大きさは 同じ)
        void Board(Renderer r, Material m, Vector3 vp, float radius, float flat, float alpha)
        {
            const float K = 0.6f;
            var t = r.transform;
            t.position = m_cam.ViewportToWorldPoint(new Vector3(vp.x, vp.y, vp.z * K));
            t.rotation = m_cam.transform.rotation;
            t.localScale = new Vector3(radius * 2f * K, radius * 2f * K * flat, 1f);
            SetCol(m, new Color(1f, 1f, 1f, alpha));
        }

        void Hint(WorldCharacter pl)
        {
            bool busy = DialogueService.IsOpen || (m_fx != null && m_fx.fade.Get(Time.unscaledTime) > 0.01f);
            if (!On || busy || pl.Cell != m_at || pl.IsMoving) { m_still = Time.unscaledTime; if (pl != null) m_at = pl.Cell; }
            bool want = On && Time.unscaledTime - m_still > 4f;
            m_hintA = On ? Mathf.MoveTowards(m_hintA, want ? 1f : 0f, Time.unscaledDeltaTime) : 0f;
            if (m_hintA <= 0f) { if (m_hintGo != null) m_hintGo.SetActive(false); return; }
            if (m_hintGo == null)
            {
                var c = UIStyle.CreateCanvas("WhiteHint", 52); m_hintGo = c.gameObject;
                var ray = c.GetComponent<GraphicRaycaster>(); if (ray != null) Destroy(ray);
                var go = new GameObject("Text", typeof(RectTransform)); go.transform.SetParent(c.transform, false);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = new Vector2(0f, 0.27f); rt.anchorMax = new Vector2(1f, 0.27f); rt.sizeDelta = new Vector2(0f, 44f); rt.pivot = new Vector2(0.5f, 1f);   // TK は top:64%。こちらの カメラでは 主人公と 重なるので 少し 下
                m_hint = go.AddComponent<TextMeshProUGUI>();
                var hud = WorldManager.Instance != null ? WorldManager.Instance.hud : null; if (hud != null && hud.font != null) m_hint.font = hud.font;
                m_hint.text = HintText; m_hint.fontSize = 25; m_hint.alignment = TextAlignmentOptions.Center; m_hint.raycastTarget = false;
            }
            m_hintGo.SetActive(true);
            m_hint.color = new Color(0x2a / 255f, 0x3a / 255f, 0x70 / 255f, m_hintA);
        }

        void Gold(WorldManager w)
        {
            string id = w != null && w.Current != null ? w.Current.id : null;
            if (SceneArt.GoldArmed && id == "T0" && m_fx != null && m_fx.fade.Get(Time.unscaledTime) < 0.9f) { SceneArt.GoldArmed = false; m_goldT0 = Time.unscaledTime; }
            float k = m_goldT0 >= 0f && id == "T0" ? GoldAt(Time.unscaledTime - m_goldT0) : 0f;
            if (m_goldT0 >= 0f && Time.unscaledTime - m_goldT0 > 30f) m_goldT0 = -1f;
            if (k > 0.004f && m_gold == null)
            {
                const int N = 32; m_goldT = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "DawnGold", wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                    {
                        // 左上 → (0.7W, H) の 向きの 帯(TK createLinearGradient)+ 全面の やわらかい 光
                        float u = (x + 0.5f) / N * 816f, v = (1f - (y + 0.5f) / N) * 624f, gx = 816f * 0.7f, gy = 624f;
                        float t = Mathf.Clamp01((u * gx + v * gy) / (gx * gx + gy * gy));
                        float a = t < 0.6f ? Mathf.Lerp(0.34f, 0.06f, t / 0.6f) : Mathf.Lerp(0.06f, 0f, (t - 0.6f) / 0.4f);
                        m_goldT.SetPixel(x, y, new Color(1f, 200 / 255f, 110 / 255f, a + 0.1f));
                    }
                m_goldT.Apply();
                m_gold = Quad("DawnGold", m_goldT, 3980, out m_goldM);
            }
            if (m_gold == null) return;
            m_gold.enabled = k > 0.004f;
            if (!m_gold.enabled) return;
            float d = m_cam.nearClipPlane + 0.03f, hh = Mathf.Tan(m_cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * d;
            m_gold.transform.localPosition = new Vector3(0f, 0f, d); m_gold.transform.localRotation = Quaternion.identity;
            m_gold.transform.localScale = new Vector3(hh * m_cam.aspect * 2.02f, hh * 2.02f, 1f);
            SetCol(m_goldM, new Color(1f, 1f, 1f, k));
        }

        static Texture2D Radial(int n, System.Func<float, Color> f)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "Radial", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f, r = Mathf.Sqrt(dx * dx + dy * dy);
                    var c = f(Mathf.Min(1f, r)); if (r >= 1f) c.a = 0f; t.SetPixel(x, y, c);
                }
            t.Apply(); return t;
        }

        Renderer Quad(string name, Texture2D tex, int queue, out Material mat)
        {
            var r = WorldScreenFx.MakeQuad(transform, name, out mat, queue);
            if (mat != null) { mat.mainTexture = tex; if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex); }
            return r;
        }

        static void SetCol(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        void OnDestroy()
        {
            foreach (var o in new Object[] { m_glowM, m_footM, m_goldM, m_glowT, m_footT, m_goldT, m_hintGo }) if (o != null) Destroy(o);
        }
    }
}
