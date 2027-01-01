using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DentalRegalia.World
{
    /// <summary>
    /// 場面の挿絵の表示係(TK の #pic。nakama.js showPic / hidePic / resolve / ART と index.html の .scart)。
    /// 会話窓の下・地図の上に出す。key は TK の <c>s:zero</c> の <c>zero</c>(「s:」つき、bg40 などの古い名前、町の眺め <c>view</c> も受ける)。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class SceneArt
    {
        /// <summary>WorldHud(50)より上、会話窓などの UIRoot(100)より下。</summary>
        public const int SortingOrder = 70;
        const float FadeSec = 0.8f;   // TK #pic{transition:opacity .8s}

        /// <summary>1 枚の見せ方。y: 上下の切り取り位置%、a→b: 縦長の画面で見せる横の位置%、up: 横長の画面で上へずらす量%、upTall: 縦長で上へずらす量%(画面の高さ)。</summary>
        public readonly struct Look
        {
            public readonly string file; public readonly float y, a, b, up, upTall;
            public Look(string file, float y, float a, float b, float up = 0f, float upTall = 0f) { this.file = file; this.y = y; this.a = a; this.b = b; this.up = up; this.upTall = upTall; }
        }

        // TK nakama.js ART と 11323-11326 行の --up
        static readonly Dictionary<string, Look> s_art = new Dictionary<string, Look>
        {
            { "ancient", new Look("ancient", 30, 18, 82) }, { "fire", new Look("fire", 42, 12, 92) }, { "letter", new Look("letter", 34, 46, 46, 6) },
            { "seal", new Look("seal", 36, 14, 88, 9) }, { "lid", new Look("lid", 22, 50, 50, 6) }, { "sand", new Look("sand", 36, 50, 50, 6) },
            { "gatein", new Look("gatein", 62, 50, 50, 9) }, { "mist", new Look("mist", 46, 50, 50) }, { "whitegate", new Look("whitegate", 52, 50, 50, 12, 3.4f) },
            { "starlight", new Look("starlight", 48, 16, 88, 6) }, { "blackday", new Look("blackday", 34, 50, 50, 6) }, { "keeper", new Look("keeper", 66, 50, 50, 9) },
            { "crystal", new Look("crystal", 38, 50, 50, 6) }, { "oath", new Look("oath", 52, 8, 78) }, { "forge", new Look("forge", 62, 38, 62, 9, 3.4f) },
            { "queen", new Look("queen", 58, 49, 60, 12) }, { "throne", new Look("throne", 44, 50, 50) }, { "ascend", new Look("ascend", 58, 50, 50, 6) },
            { "rain", new Look("rain", 30, 50, 50) }, { "dawn", new Look("dawn", 54, 22, 50) }, { "credits", new Look("dawn", 54, 50, 50) },
            { "embrace", new Look("embrace", 60, 50, 58, 9) }, { "zero", new Look("zero", 70, 48, 84) },
            // その場で描く場面(Tools/export/export_scene.js が書き出した 816×624)。y は TK VIS.POS
            { "n_verm", new Look("n_verm", 30, 50, 50) }, { "n_mira", new Look("n_mira", 28, 50, 50) }, { "n_king", new Look("n_king", 12, 50, 50) }, { "n_sewer", new Look("n_sewer", 40, 50, 50) },
        };
        /// <summary>町の眺めでカメラが見て行く 2 点(町の幅・高さに対する割合。TK LAND)。</summary>
        static readonly float[][] s_land =
        {
            new[] { .48f, .40f, .48f, .12f }, new[] { .40f, .30f, .40f, .13f }, new[] { .60f, .42f, .75f, .22f }, new[] { .36f, .32f, .50f, .17f },
            new[] { .48f, .72f, .48f, .42f }, new[] { .48f, .42f, .48f, .13f }, new[] { .48f, .44f, .48f, .17f }, new[] { .49f, .42f, .49f, .13f },
        };

        public static bool IsShowing { get; private set; }
        /// <summary>今 出ている絵(「s:」なし。町の眺めは "view"、無ければ null)。</summary>
        public static string Current { get; private set; }
        /// <summary>出た時 true、消えはじめた時 false。会話窓を薄くするために使う(町の眺めでは鳴らない)。</summary>
        public static event Action<bool> Changed;
        /// <summary>動きをおさえる(TK OPT.fx === 'calm')。絵を動かさず中ほどの位置で見せる。</summary>
        public static bool Calm;
        /// <summary>結末の題字の場面(後日談)では bg40 を夜明けにしない(TK VIS.epi)。</summary>
        public static bool Epilogue;

        /// <summary>夜明けの 絵を 見た 後、王都に 着いたら 朝の 金色を 出す(TK GOLD。WorldWhiteDark が 使う)。</summary>
        public static bool GoldArmed;
        /// <summary>黒い 月が 砕ける 前置きが、幕の 明くのを 待っている(TK DAWN 1)。</summary>
        public static bool DawnWaiting => s_moon != null;
        static SceneMoonIntro s_moon;

        /// <summary>幕が 明く 時に 呼ぶ: 1.25 秒 置いて 月が 砕け、夜明けの 絵に なるまで(8.6 秒)。</summary>
        public static System.Collections.IEnumerator PlayDawn()
        {
            var m = s_moon; s_moon = null; if (m == null) yield break;
            s_dawnHold = 0f; s_dawnTap = false;
            float t = 1.25f; while (t > 0f) { t -= Time.unscaledDeltaTime; DawnSkip(0f); yield return null; }
            if (m == null) yield break;
            m.Play(); GoldArmed = true;
            for (t = 0f; t < SceneMoonIntro.Length && m != null; t += Time.unscaledDeltaTime)
            {
                if (DawnSkip(t)) { WorldInput.Consume(); UnityEngine.Object.Destroy(m.gameObject); break; }   // 下の 夜明けの 絵に なる
                yield return null;
            }
        }

        static float s_dawnHold; static bool s_dawnTap;
        /// <summary>夜明けを 飛ばすか(TK play の guard 500): 0.5 秒 後から 決定・取消・画面を 押して 離す。0.38 秒より 長く 押し続けて いれば 0.4 秒 後から。</summary>
        static bool DawnSkip(float t)
        {
            var p = UnityEngine.InputSystem.Pointer.current; var kb = UnityEngine.InputSystem.Keyboard.current;
            bool down = p != null && p.press.isPressed, tap = false;
            if (p != null && p.press.wasPressedThisFrame) s_dawnTap = true;
            if (WorldInput.Move != Vector2Int.zero) s_dawnTap = false;   // 仮想パッドの 方向は 数えない
            else if (!down && s_dawnTap) { tap = true; s_dawnTap = false; }
            bool held = (down && s_dawnTap) || WorldInput.ConfirmHeld || (kb != null && (kb.shiftKey.isPressed || kb.xKey.isPressed || kb.escapeKey.isPressed));
            s_dawnHold = held ? s_dawnHold + Time.unscaledDeltaTime : 0f;
            return (t >= 0.5f && (tap || WorldInput.ConfirmDown || WorldInput.CancelDown)) || (t > 0.4f && s_dawnHold > 0.38f);
        }

        static SceneArtView s_view;
        static WorldCamera s_viewCam;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            IsShowing = false; Current = null; Changed = null; Calm = false; Epilogue = false; GoldArmed = false; s_moon = null; s_view = null; s_viewCam = null; s_portrait = null;
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
        }

        // 戦闘・タイトルへ移ったら、出しっぱなしの絵を残さない
        static void OnScene(Scene s, LoadSceneMode m) { if (m == LoadSceneMode.Single) { Hide(); Portrait(false); if (s_view != null) s_view.Clear(); } }

        public static bool Has(string key) { key = Strip(key); return key != null && (s_art.ContainsKey(key) || TkTexture.Exists("TK/scene/" + key)); }
        static string Strip(string key) => key != null && key.StartsWith("s:") ? key.Substring(2) : key;

        /// <summary>TK resolve: 古い絵の名前を、場所と段階から今の場面の名前にする。</summary>
        public static string Resolve(string n)
        {
            n = Strip(n);
            if (string.IsNullOrEmpty(n)) return null;
            var st = GameFlow.State; var w = WorldManager.Instance;
            bool town = w != null && w.Current != null && w.Current.kind == "town";
            int r = town ? w.Current.region : -1, step = st != null ? st.step : 0;
            bool prologue = st != null && st.HasFlag("prologue"), clear = st != null && st.HasFlag("clear");
            switch (n)
            {
                case "view": return town ? "view" : "dark";
                case "bg8": return r == 5 && step == 9 ? "view" : "snow";
                case "bg14": return r == 6 && step == 12 ? "view" : "cliff";
                case "bg13": return town ? "view" : "desert";
                case "bg40": return clear && step < 18 && !Epilogue ? "credits" : prologue ? "forest" : "ancient";
                case "bg37": return prologue ? "forge" : "fire";
                case "bg42": return "prison";
                case "bg24": return "letter";
                case "bg6": return "dark";
            }
            return n;
        }

        public static void Show(string key)
        {
            string k = Resolve(key);
            if (k == null) { Hide(); return; }
            if (k == Current) return;
            if (k == "view") { HideArt(); StartView(); Current = "view"; return; }
            EndView(0.7f);
            if (!s_art.TryGetValue(k, out var look)) look = new Look(k, 50, 50, 50);
            Texture2D tex = k == "dark" ? null : TkTexture.Load("TK/scene/" + look.file);
            if (tex == null && k != "dark") { Debug.LogWarning("[SceneArt] 絵が無い: " + key); HideArt(); Current = null; return; }
            if (s_view == null) s_view = SceneArtView.Create();
            s_view.Put(tex, look, Calm, FadeSec);
            var gs = GameFlow.State; var wm = WorldManager.Instance;
            if (k == "dawn" && gs != null && gs.HasFlag("clear") && gs.step < 18 && wm != null && wm.Current != null && wm.Current.kind != "town") s_moon = s_view.AddMoon();
            Current = k;
            if (!IsShowing) { IsShowing = true; Raise(true); }
        }

        static PortraitView s_portrait;
        /// <summary>王妃の肖像画を調べている間、絵を大きく出す(TK nakama.js showPortrait)。地図の上・会話窓の下。同じ値を何度呼んでもよい。</summary>
        public static void Portrait(bool on)
        {
            if (!on) { if (s_portrait != null) UnityEngine.Object.Destroy(s_portrait.gameObject); s_portrait = null; return; }
            if (s_portrait != null) return;
            var tex = TkTexture.Load("TK/pic/P_sel");
            if (tex == null) { Debug.LogWarning("[SceneArt] 肖像画の絵が無い"); return; }
            s_portrait = PortraitView.Create(tex);
        }
        public static bool PortraitShown => s_portrait != null;

        public static void Hide() { EndView(0.7f); HideArt(); Current = null; }

        static void HideArt()
        {
            if (s_view != null) s_view.Out(FadeSec);
            s_moon = null;
            if (!IsShowing) return;
            IsShowing = false; Raise(false);
        }

        static void Raise(bool on) { try { Changed?.Invoke(on); } catch (Exception e) { Debug.LogException(e); } }

        // ---- 町の眺め: カメラが名所へ 5.2 秒で動く。上下に帯 ----
        static void StartView()
        {
            var w = WorldManager.Instance;
            if (w == null || w.worldCamera == null || w.Current == null) return;
            int r = w.Current.region; var L = s_land[r >= 0 && r < s_land.Length ? r : 0];
            float mw = w.Current.w, mh = w.Current.h;
            Pan(L[0] * mw, L[1] * mh, L[2] * mw, L[3] * mh);
        }

        /// <summary>町を見わたす: 升 (x0,y0) から (x1,y1) へ 5.2 秒、上下に帯。<see cref="EndPan"/> まで続く。</summary>
        public static void Pan(float x0, float y0, float x1, float y1)
        {
            var w = WorldManager.Instance;
            if (w == null || w.worldCamera == null || w.Current == null) return;
            s_viewCam = w.worldCamera;
            s_viewCam.BeginView(new Vector3(x0, 0, -y0), new Vector3(x1, 0, -y1), 5.2f, 0.9f);
            var fx = WorldScreenFx.For(s_viewCam.GetComponent<Camera>());
            if (fx != null) fx.lb.To(1f, 0.5f, Time.unscaledTime);
        }

        public static void EndPan() { EndView(0.7f); if (Current == "view") Current = null; }

        static void EndView(float sec)
        {
            if (s_viewCam == null) { s_viewCam = null; return; }
            s_viewCam.EndView(sec);
            var fx = WorldScreenFx.For(s_viewCam.GetComponent<Camera>());
            if (fx != null) fx.lb.To(0f, 0.6f, Time.unscaledTime);
            s_viewCam = null;
        }
    }

    /// <summary>挿絵の画面(独自のキャンバス)。前の絵の上に次の絵を溶け込ませる。</summary>
    public sealed class SceneArtView : MonoBehaviour
    {
        CanvasGroup m_group;
        RectTransform m_root;
        SceneArtImage m_cur, m_old;
        float m_alphaTo, m_fade = 0.8f, m_crossT0;

        public static SceneArtView Create()
        {
            var c = UIStyle.CreateCanvas("SceneArt", SceneArt.SortingOrder);
            DontDestroyOnLoad(c.gameObject);
            var ray = c.GetComponent<GraphicRaycaster>(); if (ray != null) Destroy(ray);
            var v = c.gameObject.AddComponent<SceneArtView>();
            v.m_group = c.gameObject.AddComponent<CanvasGroup>();
            v.m_group.alpha = 0f; v.m_group.interactable = false; v.m_group.blocksRaycasts = false;
            v.m_root = (RectTransform)c.transform;
            var bg = NewChild<Image>("Black", v.m_root); bg.color = Color.black; bg.raycastTarget = false;
            return v;
        }

        static T NewChild<T>(string name, Transform parent) where T : Graphic
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
            var rt = (RectTransform)go.transform; rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            return go.AddComponent<T>();
        }

        public void Put(Texture2D tex, SceneArt.Look look, bool calm, float fade)
        {
            gameObject.SetActive(true);
            Drop(ref m_old, null);
            bool cross = m_cur != null && m_group.alpha > 0.02f;
            if (cross) m_old = m_cur; else Drop(ref m_cur, null);
            m_cur = NewChild<SceneArtImage>("Art", m_root);
            m_cur.raycastTarget = false;
            m_cur.Set(tex, look, calm);
            m_crossT0 = Time.unscaledTime; m_fade = fade; m_alphaTo = 1f;
            m_cur.canvasRenderer.SetAlpha(cross ? 0f : 1f);
        }

        public SceneMoonIntro AddMoon()
        {
            var m = NewChild<SceneMoonIntro>("Moon", m_root); m.raycastTarget = false; return m;
        }

        public void Out(float fade) { m_alphaTo = 0f; m_fade = fade; }

        /// <summary>すぐに消して絵の記憶を返す。</summary>
        public void Clear()
        {
            m_alphaTo = 0f; m_group.alpha = 0f; foreach (var mi in GetComponentsInChildren<SceneMoonIntro>(true)) Destroy(mi.gameObject); Drop(ref m_old, null); Drop(ref m_cur, null); gameObject.SetActive(false);
        }

        static void Drop(ref SceneArtImage im, Texture keep)
        {
            if (im == null) { im = null; return; }
            var t = im.Tex; Destroy(im.gameObject); im = null;
            if (t != null && t != keep) Destroy(t);   // 1920×1080 は 1 枚 8MB。使い終わったらすぐ返す(次は TkTexture が読み直す)
        }

        void LateUpdate()
        {
            m_group.alpha = Mathf.MoveTowards(m_group.alpha, m_alphaTo, Time.unscaledDeltaTime / m_fade);
            if (m_old != null)
            {
                float k = Mathf.Clamp01((Time.unscaledTime - m_crossT0) / m_fade);
                if (m_cur != null) m_cur.canvasRenderer.SetAlpha(k);
                if (k >= 1f) Drop(ref m_old, m_cur != null ? m_cur.Tex : null);
            }
            if (m_alphaTo <= 0f && m_group.alpha <= 0f) Clear();
        }
    }

    /// <summary>大きく出した肖像画と落ち影(TK: 上から 12px、縦横比 582:780、drop-shadow(0 6px 10px rgba(0,0,0,.55)))。</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class PortraitView : MaskableGraphic
    {
        const float Aspect = 582f / 780f, Top = 12f, Drop = 6f, Blur = 10f;
        RawImage m_im; Vector2 m_was;

        public static PortraitView Create(Texture2D tex)
        {
            var c = UIStyle.CreateCanvas("Portrait", SceneArt.SortingOrder + 1);
            var ray = c.GetComponent<GraphicRaycaster>(); if (ray != null) Destroy(ray);
            var v = c.gameObject.AddComponent<PortraitView>(); v.raycastTarget = false; v.color = new Color(0f, 0f, 0f, 0.55f);
            var go = new GameObject("Picture", typeof(RectTransform)) { layer = 5 }; go.transform.SetParent(c.transform, false);
            v.m_im = go.AddComponent<RawImage>(); v.m_im.texture = tex; v.m_im.raycastTarget = false;
            var rt = v.m_im.rectTransform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
            v.Place(); return v;
        }

        /// <summary>TK の高さ(px)。画面の高さから窓と操作の場所を引いた残り。412 から 620 の間。</summary>
        public static float HeightFor(float screenH) => Mathf.Clamp(screenH - 420f, 412f, 620f);
        // この画面(高さに合わせる)での、TK の 1px の大きさ
        float Unit => rectTransform.rect.height / Mathf.Max(1f, UILayout.FullH);

        void Place()
        {
            float h = HeightFor(UILayout.SH) * Unit; var rt = m_im.rectTransform;
            rt.sizeDelta = new Vector2(h * Aspect, h); rt.anchoredPosition = new Vector2(0f, -Top * Unit);
            m_was = rectTransform.rect.size; SetVerticesDirty();
        }
        void LateUpdate() { if (m_im != null && m_was != rectTransform.rect.size) Place(); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); if (m_im == null) return;
            var sz = m_im.rectTransform.sizeDelta; var r = rectTransform.rect; float u = Unit, b = Blur * u;
            float cx = r.center.x, cy = r.yMax - (Top + Drop) * u - sz.y * 0.5f;
            // ぼけた縁: 内側 b から外側 b まで、濃さを 1→0 に(4×4 の点)
            float[] xs = { -sz.x / 2 - b, -sz.x / 2 + b, sz.x / 2 - b, sz.x / 2 + b }, ys = { -sz.y / 2 - b, -sz.y / 2 + b, sz.y / 2 - b, sz.y / 2 + b };
            for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++)
            {
                var c = color; if (x == 0 || x == 3 || y == 0 || y == 3) c.a = 0f;
                vh.AddVert(new Vector3(cx + xs[x], cy + ys[y]), c, Vector2.zero);
            }
            for (int y = 0; y < 3; y++) for (int x = 0; x < 3; x++) { int i = y * 4 + x; vh.AddTriangle(i, i + 4, i + 5); vh.AddTriangle(i, i + 5, i + 1); }
        }
    }

    /// <summary>
    /// 1 枚の挿絵。CSS の object-fit:cover / object-position と、下端のぼかし(mask)、ゆっくり寄る動き(kenburns 24s 往復)、
    /// 横に見て行く動き(scpan: 1.2 秒待って 11 秒)を板の形と UV で出す。
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SceneArtImage : MaskableGraphic
    {
        Texture2D m_tex; SceneArt.Look m_look; bool m_calm; float m_t0;
        public Texture2D Tex => m_tex;
        public override Texture mainTexture => m_tex != null ? m_tex : Texture2D.whiteTexture;

        public void Set(Texture2D t, SceneArt.Look look, bool calm)
        {
            m_tex = t; m_look = look; m_calm = calm; m_t0 = Time.unscaledTime;
            color = t != null ? Color.white : new Color32(4, 4, 12, 255);   // 絵の無い「dark」は TK の #04040c
            SetAllDirty();
        }

        void Update() { if (!m_calm && m_tex != null) SetVerticesDirty(); }

        // CSS の ease-in-out = cubic-bezier(.42,0,.58,1)
        public static float EaseInOut(float x)
        {
            x = Mathf.Clamp01(x); float t = x;
            for (int i = 0; i < 6; i++)
            {
                float u = 1 - t, fx = 3 * u * u * t * .42f + 3 * u * t * t * .58f + t * t * t - x;
                float d = 3 * u * u * .42f + 6 * u * t * .16f + 3 * t * t * .42f;
                if (d < 1e-4f) break; t = Mathf.Clamp01(t - fx / d);
            }
            return 3 * (1 - t) * t * t + t * t * t;
        }

        /// <summary>切り取る範囲(UV)。cover: 枠を埋める倍率、pos: 余りのうち 左・上から何割を捨てるか。</summary>
        public static Rect Crop(float texW, float texH, float boxW, float boxH, float posX, float posY)
        {
            float s = Mathf.Max(boxW / texW, boxH / texH), uw = boxW / s / texW, uh = boxH / s / texH;
            return new Rect((1 - uw) * posX, (1 - uh) * (1 - posY), uw, uh);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var full = rectTransform.rect; float W = full.width, H = full.height;
            if (W <= 1 || H <= 1) return;
            bool tall = H > W;
            float t = m_calm ? 0f : Time.unscaledTime - m_t0;
            // 縦長: 上 64% に出し、下 18% をぼかす。横長: 全面で、下 12% をぼかす
            float h = tall ? H * 0.64f : H, solid = tall ? 0.82f : 0.88f, up = tall ? H * m_look.upTall * 0.01f : H * m_look.up * 0.01f;
            float px = m_calm ? (m_look.a + m_look.b) * 0.5f : Mathf.Lerp(m_look.a, m_look.b, EaseInOut((t - 1.2f) / 11f));
            var uv = m_tex != null ? Crop(m_tex.width, m_tex.height, W, h, px * 0.01f, m_look.y * 0.01f) : new Rect(0, 0, 1, 1);
            float tri = Mathf.PingPong(t / 24f, 1f), k = m_calm ? 0f : EaseInOut(tri), sc = 1f + 0.06f * k;
            // transform: scale(sc) translate(-1%, 1%)(中心は絵の中央)
            float cx = full.center.x - W * 0.01f * k * sc, cy = full.yMax + up - h * 0.5f - h * 0.01f * k * sc;
            float hw = W * 0.5f * sc, hh = h * 0.5f * sc;
            float[] v = { 0f, solid, 1f };
            var c = (Color)color;
            for (int i = 0; i < 3; i++)
            {
                var col = new Color(c.r, c.g, c.b, i == 2 && m_tex != null ? 0f : c.a);
                float y = cy + hh - 2 * hh * v[i], uvy = uv.yMax - uv.height * v[i];
                vh.AddVert(new Vector3(cx - hw, y), col, new Vector2(uv.xMin, uvy));
                vh.AddVert(new Vector3(cx + hw, y), col, new Vector2(uv.xMax, uvy));
            }
            for (int i = 0; i < 2; i++) { int b = i * 2; vh.AddTriangle(b, b + 1, b + 3); vh.AddTriangle(b, b + 3, b + 2); }
        }
    }
}
