using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DentalRegalia.World
{
    /// <summary>Resources からの読み込みと、マップ用マテリアルの作成。</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class WorldAssets
    {
        public const string TkRoot = "TK";
        public const string TestRoot = "WorldTest";

        static readonly Dictionary<string, Texture2D> s_tex = new Dictionary<string, Texture2D>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_tex.Clear(); EffectMaterial = null; s_props = null; }

        /// <summary>光の板(結界・魔法陣)用の半透明マテリアル(WorldManager が WorldLighting.particleMaterial から作る)。</summary>
        public static Material EffectMaterial;

        /// <summary>幼いころ(旗 kid)か(TK kinri_story.js:13 kidOn)。</summary>
        public static bool KidOn { get { try { return GameFlow.State != null && GameFlow.State.HasFlag("kid"); } catch { return false; } } }
        /// <summary>仲間の 歩行シート。幼いころは 主人公と ガンツを 子どもの 絵に(kinri_story.js:44 drawPartyChar、40px の コマを px+4, py+4)。</summary>
        public static string PartySheet(string id) => KidOn && (id == "hero" || id == "ganz") ? "chars/kid_" + id : "chars/party_" + id;
        /// <summary>足元の 影の 半径(TK: 仲間 15、幼いころの 二人 11)。</summary>
        public static float PartyShadow(string id) => KidOn && (id == "hero" || id == "ganz") ? 11f : 15f;

        /// <summary>物語の小道具(Resources/TK/data/props.json。Tools/export/export_props.js)。</summary>
        public sealed class Prop { public int cols, rows, n, ms, loop; public float dx, dy; public bool fx; }
        static Dictionary<string, Prop> s_props;
        public static Prop PropOf(string sheetName)
        {
            if (string.IsNullOrEmpty(sheetName) || !sheetName.Contains("s2") && !sheetName.EndsWith("kin_shadow")) return null;
            if (s_props == null)
            {
                s_props = new Dictionary<string, Prop>();
                var ta = Resources.Load<TextAsset>("TK/data/props");
                if (ta != null && MiniJson.Parse(ta.text) is Dictionary<string, object> d)
                    foreach (var kv in d) if (kv.Value is Dictionary<string, object> o)
                    {
                        float F(string k) => o.TryGetValue(k, out var v) && v is double q ? (float)q : 0f;
                        s_props[kv.Key] = new Prop { cols = (int)F("cols"), rows = (int)F("rows"), n = (int)F("n"), ms = (int)F("ms"), loop = (int)F("loop"), dx = F("dx"), dy = F("dy"), fx = F("fx") > 0f };
                    }
            }
            int sl = sheetName.LastIndexOf('/'); if (sl >= 0) sheetName = sheetName.Substring(sl + 1);
            return s_props.TryGetValue(sheetName, out var p) ? p : null;
        }

        static Dictionary<string, int> s_feet;
        /// <summary>歩行シートの下の余白(px)。Resources/TK/data/feet.json(シート名 → px)。無ければ 0。</summary>
        public static int FeetPad(string sheetName)
        {
            if (s_feet == null)
            {
                s_feet = new Dictionary<string, int>();
                var ta = Resources.Load<TextAsset>("TK/data/feet");
                if (ta != null && MiniJson.Parse(ta.text) is Dictionary<string, object> d)
                    foreach (var kv in d) if (kv.Value is double v) s_feet[kv.Key] = (int)v;
            }
            if (string.IsNullOrEmpty(sheetName)) return 0;
            int sl = sheetName.LastIndexOf('/');
            if (sl >= 0) sheetName = sheetName.Substring(sl + 1);
            return s_feet.TryGetValue(sheetName, out var px) ? px : 0;
        }

        /// <summary>root/rel を読み、無ければ TK/rel → WorldTest/rel の順で探す。Point フィルタにする。</summary>
        public static Texture2D LoadTexture(string root, string rel)
        {
            if (string.IsNullOrEmpty(rel)) return null;
            rel = StripExt(rel);
            string[] tries = { Join(root, rel), Join(TkRoot, rel), Join(TestRoot, rel) };
            foreach (var p in tries)
            {
                if (s_tex.TryGetValue(p, out var c) && c != null) return c;
                var t = TkTexture.Load(p);
                if (t != null)
                {
                    t.filterMode = FilterMode.Point;
                    t.wrapMode = TextureWrapMode.Clamp;
                    s_tex[p] = t;
                    return t;
                }
            }
            return null;
        }

        static string Join(string root, string rel) => string.IsNullOrEmpty(root) ? rel : root + "/" + rel;

        static string StripExt(string p)
        {
            if (p.EndsWith(".png") || p.EndsWith(".PNG") || p.EndsWith(".json")) return p.Substring(0, p.LastIndexOf('.'));
            return p;
        }

        // ---- マテリアル ----

        /// <summary>地面用: 不透明・影を受ける。template が無ければ URP Simple Lit から作る。</summary>
        public static Material MakeGround(Material template, Texture tex)
        {
            Material m = template != null ? new Material(template) : NewUrp(false);
            SetTex(m, tex);
            return m;
        }

        /// <summary>立てる板・人物用: Alpha Clip・両面・影を落とす。</summary>
        public static Material MakeCutout(Material template, Texture tex)
        {
            Material m = template != null ? new Material(template) : NewUrp(true);
            SetTex(m, tex);
            return m;
        }

        static void SetTex(Material m, Texture tex)
        {
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
        }

        /// <summary>テンプレートが無い時の代用(エディタ上では動くが、ビルドではバリアントが削られる恐れがあるのでシーンでテンプレートを渡すこと)。</summary>
        public static Material NewUrp(bool cutout)
        {
            var sh = Shader.Find("Universal Render Pipeline/Simple Lit") ?? Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(sh);
            ConfigureSurface(m, cutout);
            return m;
        }

        /// <summary>URP Simple Lit / Lit のプロパティとキーワードを設定(エディタのマテリアル作成でも使う)。</summary>
        public static void ConfigureSurface(Material m, bool cutout)
        {
            m.SetFloat("_Surface", 0f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_SpecularHighlights")) m.SetFloat("_SpecularHighlights", 0f);
            if (m.HasProperty("_EnvironmentReflections")) m.SetFloat("_EnvironmentReflections", 0f);
            if (m.HasProperty("_SpecColor")) m.SetColor("_SpecColor", Color.black);
            m.SetFloat("_SpecularHighlights", 0f);
            m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            m.DisableKeyword("_SPECULAR_COLOR");
            if (m.HasProperty("_ReceiveShadows")) m.SetFloat("_ReceiveShadows", 1f);
            m.DisableKeyword("_RECEIVE_SHADOWS_OFF");
            if (cutout)
            {
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", 0.5f);
                m.EnableKeyword("_ALPHATEST_ON");
                m.SetFloat("_Cull", (float)CullMode.Off);
                m.renderQueue = (int)RenderQueue.AlphaTest;
                m.SetOverrideTag("RenderType", "TransparentCutout");
            }
            else
            {
                m.SetFloat("_AlphaClip", 0f);
                m.DisableKeyword("_ALPHATEST_ON");
                m.SetFloat("_Cull", (float)CullMode.Back);
                m.renderQueue = (int)RenderQueue.Geometry;
                m.SetOverrideTag("RenderType", "Opaque");
            }
            m.SetShaderPassEnabled("ShadowCaster", true);
        }

        /// <summary>代用の歩行シート(3x4、48px)。人物の絵が無い時に使う。</summary>
        public static Texture2D PlaceholderSheet(Color body)
        {
            const int F = 48;
            var t = new Texture2D(F * 3, F * 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "PlaceholderSheet" };
            var px = new Color32[t.width * t.height];
            for (int row = 0; row < 4; row++)
                for (int col = 0; col < 3; col++)
                {
                    int ox = col * F, oy = (3 - row) * F; // テクスチャは下から
                    int bob = col == 1 ? 0 : 1;
                    for (int y = 0; y < F; y++)
                        for (int x = 0; x < F; x++)
                        {
                            Color c = Color.clear;
                            int cx = x - F / 2;
                            if (y >= 4 + bob && y < 30 + bob && Mathf.Abs(cx) < 10) c = body;           // 体
                            if (y >= 30 + bob && y < 44 + bob && Mathf.Abs(cx) < 8) c = new Color(0.95f, 0.8f, 0.65f); // 頭
                            if (y >= 36 + bob && y < 39 + bob && row != 3)
                            {
                                if ((row == 0 && (cx == -3 || cx == 3)) || (row == 1 && cx == -5) || (row == 2 && cx == 5)) c = Color.black;
                            }
                            if (y < 4 + bob && Mathf.Abs(cx) < 8 && ((col == 0 && cx < 0) || (col == 2 && cx > 0) || col == 1)) c = new Color(0.2f, 0.15f, 0.1f);
                            px[(oy + y) * t.width + ox + x] = c;
                        }
                }
            t.SetPixels32(px);
            t.Apply(false, false);
            return t;
        }
    }
}
