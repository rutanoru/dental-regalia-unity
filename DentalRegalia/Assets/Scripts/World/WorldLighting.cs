using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DentalRegalia.World
{
    /// <summary>
    /// マップごとの光と空気(HD-2D の雰囲気)。
    /// kind ごとの基本(町=暖かい日中、ダンジョン=暗め+点光源…)に、TK の地方ごとの空気
    /// (world.js TOWN_AMBIENT / fieldmark.js FM_AMB / dungeon2.js DGT の dark・dc・pr)を重ねる:
    ///   0 王都・平原=晴れ / 1 森=緑の木漏れ日・舞う葉 / 2 砂漠=強い日差し・砂粒 / 3 火山=赤い光・火の粉 /
    ///   4 沼=霧 / 5 雪原=青白い光・雪 / 6 峡谷=夕方の乾いた光・風 / 7 魔境=宵闇・鬼火 / 8 魔城 / 9 叡智の塔。
    /// 物語の段階(flags.fall かつ未 clear)では屋外を紫に沈める(scene_map.js renderMap の末尾)。
    /// マップの lights(TK の光の点)は点光源にし、プレイヤーに近い数個だけを点ける(WebGL の光源数を抑える)。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class WorldLighting : MonoBehaviour
    {
        [Serializable]
        public class Preset
        {
            public string kind;
            public Color sunColor = Color.white;
            public float sunIntensity = 1.2f;
            public Vector2 sunEuler = new Vector2(60f, 145f);
            [Range(0f, 1f)] public float shadowStrength = 0.7f;
            public Color ambientSky = new Color(0.6f, 0.62f, 0.7f);
            public Color ambientEquator = new Color(0.55f, 0.52f, 0.5f);
            public Color ambientGround = new Color(0.35f, 0.3f, 0.25f);
            public Color background = Color.black;
            [Tooltip("プレイヤーに付ける点光源(0 で無し)")]
            public float playerLightIntensity;
            public float playerLightRange = 6f;
            public Color playerLightColor = new Color(1f, 0.75f, 0.45f);
            [Tooltip("移動イベント(階段など)に置く点光源(0 で無し)")]
            public float eventLightIntensity;
            public Color eventLightColor = new Color(0.55f, 0.7f, 1f);
            [Tooltip("マップの lights(TK の光の点)の強さ")]
            public float mapLightIntensity = 2.5f;
            public bool fog;
            public Color fogColor = Color.black;
            public float fogStart = 22f, fogEnd = 40f;
        }

        public Light sun;
        public List<Preset> presets = new List<Preset>();
        [Tooltip("同時に点ける点光源(マップの光+イベントの光)の上限。プレイヤーに近い順")]
        public int maxActiveLights = 6;
        [Tooltip("マップの lights から作る点光源の上限")]
        public int maxMapLights = 48;
        [Tooltip("空気の粒(葉・雪・火の粉…)に使う URP Particles/Unlit のマテリアル(シーンで参照してビルドに残す)")]
        public Material particleMaterial;

        Light m_playerLight;
        Transform m_player;
        readonly List<Light> m_points = new List<Light>();
        readonly List<float> m_baseIntensity = new List<float>();
        readonly List<float> m_seed = new List<float>();
        float m_nextCull;
        ParticleSystem m_particles;
        Material m_particleMat;
        Volume m_volume;
        VolumeProfile m_profile;
        int m_defTonemap = -1; float m_defVignette = -1f; Color m_defVignetteColor = Color.black;

        public Preset Current { get; private set; }
        /// <summary>直前に当てた空気の名前(確認用)。</summary>
        public string MoodName { get; private set; } = "";
        public int ActiveLightCount { get; private set; }

        void Reset() { presets = DefaultPresets(); }

        public static List<Preset> DefaultPresets()
        {
            return new List<Preset>
            {
                new Preset { kind = "town", sunColor = new Color(1f, 0.9f, 0.74f), sunIntensity = 1.35f, shadowStrength = 0.72f,
                    ambientSky = new Color(0.62f, 0.66f, 0.78f), ambientEquator = new Color(0.62f, 0.56f, 0.48f), ambientGround = new Color(0.4f, 0.33f, 0.24f),
                    background = new Color(0.08f, 0.07f, 0.06f), mapLightIntensity = 1.2f },
                new Preset { kind = "field", sunColor = new Color(1f, 0.95f, 0.85f), sunIntensity = 1.3f, shadowStrength = 0.65f,
                    ambientSky = new Color(0.6f, 0.68f, 0.82f), ambientEquator = new Color(0.58f, 0.6f, 0.55f), ambientGround = new Color(0.35f, 0.36f, 0.28f),
                    background = new Color(0.05f, 0.07f, 0.08f), mapLightIntensity = 1.2f },
                new Preset { kind = "castle", sunColor = new Color(1f, 0.93f, 0.8f), sunIntensity = 1.15f, shadowStrength = 0.7f,
                    ambientSky = new Color(0.55f, 0.56f, 0.66f), ambientEquator = new Color(0.5f, 0.47f, 0.44f), ambientGround = new Color(0.3f, 0.26f, 0.22f) },
                new Preset { kind = "room", sunColor = new Color(1f, 0.82f, 0.6f), sunIntensity = 0.75f, shadowStrength = 0.55f,
                    ambientSky = new Color(0.5f, 0.42f, 0.34f), ambientEquator = new Color(0.45f, 0.37f, 0.3f), ambientGround = new Color(0.25f, 0.2f, 0.16f),
                    playerLightIntensity = 1.2f, playerLightRange = 5f, mapLightIntensity = 2.2f },
                new Preset { kind = "dungeon", sunColor = new Color(0.55f, 0.62f, 0.85f), sunIntensity = 0.22f, shadowStrength = 0.8f,
                    ambientSky = new Color(0.2f, 0.22f, 0.32f), ambientEquator = new Color(0.17f, 0.17f, 0.22f), ambientGround = new Color(0.09f, 0.09f, 0.11f),
                    playerLightIntensity = 3.2f, playerLightRange = 7f, eventLightIntensity = 2.5f, mapLightIntensity = 3f,
                    fog = true, fogColor = new Color(0.02f, 0.02f, 0.04f), fogStart = 18f, fogEnd = 34f },
            };
        }

        public Preset Find(string kind)
        {
            if (presets == null || presets.Count == 0) presets = DefaultPresets();
            foreach (var p in presets) if (p.kind == kind) return p;
            string k = (kind ?? "").ToLowerInvariant();
            string alias = k.Contains("dun") || k.Contains("cave") || k.Contains("tower") || k.Contains("abyss") ? "dungeon"
                : k.Contains("room") || k.Contains("house") || k.Contains("inn") || k.Contains("shop") ? "room"
                : k.Contains("castle") ? "castle" : k.Contains("field") ? "field" : "town";
            foreach (var p in presets) if (p.kind == alias) return p;
            return presets[0];
        }

        // ---------------- 地方の空気 ----------------
        enum Part { None, Leaves, Sand, Embers, Fog, Snow, Wind, Wisps, Fireflies, Dust, Motes }

        struct Mood
        {
            public string name;
            public Color sunTint; public float sunMul; public Vector2 sunEuler;
            public Color ambTint; public float ambMul;
            public Color filter;          // ColorAdjustments.colorFilter
            public float saturation, postExposure, contrast;
            public bool fog; public Color fogColor; public float fogStart, fogEnd;
            public Part part;
            public float playerLightRange;   // 0 = preset のまま
            public Color playerLightColor;
            // TK と同じ暗さの計算(迷宮・禁裏・地下): 画面 = 元の絵 ×(1 - dark)、主人公の灯りの中心で 元の絵 ×(1 - 0.05 dark)
            public bool flat; public float dark, pr; public Color dc;
            public bool tonemapNone;
            public float vignette; public Color vignetteColor;   // vignette < 0 = プロファイルのまま
        }

        /// <summary>主人公の灯りの高さと前(カメラ側)へのずらし。高さ 4・半径 1.1 倍が TK の穴(r*0.18 から r へ線形)に近い(誤差 0.03 以内)。</summary>
        static readonly int MaxLitId = Shader.PropertyToID("_DRMaxLit");
        public const float FlatLightHeight = 4f, FlatLightForward = 1.0f, FlatRangeK = 1.1f;

        /// <summary>灯りの中心(主人公の真下の床)で 線形の明るさ need を足すのに要る強さ。URP の点光源: 1/d² × (1-(d²/range²)²)² × N·L。</summary>
        public static float FlatLightIntensity(float need, float range, Color color)
        {
            float d2 = FlatLightHeight * FlatLightHeight + FlatLightForward * FlatLightForward;
            float ndl = FlatLightHeight / Mathf.Sqrt(d2);
            float f = d2 / (range * range); float sm = Mathf.Clamp01(1f - f * f); sm *= sm;
            var lc = color.linear; float lum = 0.2126f * lc.r + 0.7152f * lc.g + 0.0722f * lc.b;
            return Mathf.Max(0f, need) * d2 / Mathf.Max(1e-3f, ndl * sm * lum);
        }

        /// <summary>迷宮の暗さ。書き出しの dg が無い時の代わり(TK: kinri_story.js 329、nakama.js 2564〜、DGT のテーマ)。</summary>
        static void DarkFallback(MapData m, int r, out float dark, out Color dc, out float pr)
        {
            dark = DunDark[r]; dc = DunDc[r]; pr = DunPr[r];
            string id = m.id ?? "";
            if (id.Length == 2 && id[0] == 'K')
            {
                dc = DunDc[1]; pr = 210f;
                dark = id == "K1" ? 0.3f : id == "K2" ? 0.34f : id == "K3" ? 0.4f : DunDark[1];
                if (id == "K0") pr = DunPr[1];
            }
            else if (id.Length == 2 && id[0] == 'U')
            {
                int th = id == "U3" || id == "U5" ? 9 : id == "U4" ? 1 : 8;   // tower / wood / castle
                dc = DunDc[th]; pr = DunPr[th];
                switch (id) { case "U0": dark = 0.46f; break; case "U1": dark = 0.5f; break; case "U2": dark = 0.4f; break; case "U3": dark = 0.1f; break; case "U4": dark = 0.66f; break; case "U5": dark = 0.12f; break; }
            }
        }

        /// <summary>確認用: 迷宮の灯りの外と中心の明るさ(元の絵に対する割合、sRGB)。</summary>
        public static Vector2 PredictFlat(float dark) => new Vector2(1f - dark, 1f - 0.05f * dark);

        static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);

        /// <summary>TK dungeon2.js DGT の dark(画面の暗さ)/ dc(暗がりの色)/ pr(灯りの半径 px)。r=0..9 の順。</summary>
        static readonly float[] DunDark = { 0.5f, 0.3f, 0.42f, 0.46f, 0.3f, 0.15f, 0.16f, 0.5f, 0.42f, 0.06f };
        static readonly Color[] DunDc = { C(6, 4, 2), C(0, 10, 4), C(12, 7, 0), C(10, 3, 0), C(2, 12, 6), C(8, 16, 36), C(20, 10, 0), C(6, 0, 14), C(4, 2, 8), C(10, 10, 30) };
        static readonly float[] DunPr = { 230, 250, 225, 225, 240, 260, 250, 235, 230, 280 };

        static Mood MoodFor(MapData m, SaveData st)
        {
            int r = Mathf.Clamp(m.region, 0, 9);
            string kind = m.kind ?? "town";
            bool outdoor = kind == "field" || kind == "town";
            var md = new Mood
            {
                name = kind + r, sunTint = Color.white, sunMul = 1f, sunEuler = new Vector2(55f, 145f), ambTint = Color.white, ambMul = 1f,
                filter = Color.white, saturation = 8f, postExposure = 0.1f, contrast = 10f, part = Part.None, playerLightColor = new Color(1f, 0.75f, 0.45f),
                vignette = -1f,
            };
            if (kind == "dungeon")
            {
                DarkFallback(m, r, out float dark, out Color dc, out float pr);
                if (m.dgDark >= 0f) dark = m.dgDark;
                if (m.hasDgDc) dc = m.dgDc;
                if (m.dgPr > 0f) pr = m.dgPr;
                md.name = "dungeon" + r + " dark=" + dark.ToString("0.00");
                md.flat = true; md.dark = Mathf.Clamp01(dark); md.pr = pr; md.dc = dc;
                md.fog = false; md.sunMul = 0f;
                md.postExposure = 0f; md.contrast = 0f; md.tonemapNone = true; md.vignette = 0f;
                md.playerLightColor = new Color(1f, 0.94f, 0.84f);
                switch (r)
                {
                    case 0: md.part = Part.Dust; break;
                    case 1: md.part = Part.Fireflies; md.filter = new Color(0.92f, 1f, 0.9f); break;
                    case 2: md.part = Part.Dust; md.filter = new Color(1f, 0.95f, 0.85f); break;
                    case 3: md.part = Part.Embers; md.filter = new Color(1f, 0.88f, 0.8f); md.playerLightColor = new Color(1f, 0.8f, 0.6f); break;
                    case 4: md.part = Part.Fog; md.filter = new Color(0.9f, 1f, 0.92f); break;
                    case 5: md.part = Part.Snow; md.filter = new Color(0.9f, 0.96f, 1.05f); md.playerLightColor = new Color(0.8f, 0.9f, 1f); break;
                    case 6: md.part = Part.Motes; md.filter = new Color(1f, 0.97f, 0.9f); break;
                    case 7: md.part = Part.Wisps; md.filter = new Color(0.88f, 0.82f, 1f); md.saturation = 0f; break;   // TK: r>=7 は紫を重ねる
                    case 8: md.part = Part.Wisps; md.filter = new Color(0.86f, 0.8f, 0.98f); md.saturation = -5f; break;
                    case 9: md.part = Part.Motes; md.filter = new Color(0.98f, 0.98f, 1.04f); break;
                }
            }
            else if (outdoor || kind == "castle")
            {
                switch (r)
                {
                    case 0: md.name = "sunny"; md.part = kind == "field" ? Part.Motes : Part.None; break;
                    case 1: md.name = "forest"; md.sunTint = new Color(0.9f, 1f, 0.82f); md.ambTint = new Color(0.86f, 1f, 0.86f); md.filter = new Color(0.94f, 1f, 0.92f); md.part = Part.Leaves; md.sunMul = 0.95f; break;
                    case 2: md.name = "desert"; md.sunTint = new Color(1f, 0.92f, 0.75f); md.sunMul = 1.18f; md.ambTint = new Color(1.05f, 0.98f, 0.86f); md.filter = new Color(1f, 0.96f, 0.86f); md.part = Part.Sand; md.sunEuler = new Vector2(68f, 150f); md.ambMul = 1.15f; md.postExposure += 0.1f; break;
                    case 3: md.name = "volcano"; md.sunTint = new Color(1f, 0.76f, 0.6f); md.sunMul = 0.95f; md.ambTint = new Color(1f, 0.82f, 0.74f); md.filter = new Color(1f, 0.9f, 0.84f); md.part = Part.Embers; break;
                    case 4: md.name = "swamp"; md.sunTint = new Color(0.88f, 0.95f, 0.9f); md.sunMul = 0.8f; md.ambTint = new Color(0.9f, 1f, 0.95f); md.filter = new Color(0.92f, 0.98f, 0.95f); md.part = Part.Fog; md.saturation = -6f;
                        md.fog = true; md.fogColor = new Color(0.72f, 0.78f, 0.74f); md.fogStart = 16f; md.fogEnd = 46f; break;
                    case 5: md.name = "snow"; md.sunTint = new Color(0.9f, 0.95f, 1.05f); md.sunMul = 1.05f; md.ambTint = new Color(0.95f, 1f, 1.12f); md.filter = new Color(0.94f, 0.98f, 1.05f); md.part = Part.Snow; md.postExposure = 0.2f;
                        md.fog = true; md.fogColor = new Color(0.82f, 0.88f, 0.96f); md.fogStart = 24f; md.fogEnd = 60f; break;
                    case 6: md.name = "canyon"; md.sunTint = new Color(1f, 0.82f, 0.62f); md.sunMul = 1.05f; md.ambTint = new Color(1f, 0.9f, 0.8f); md.filter = new Color(1f, 0.93f, 0.84f); md.part = Part.Wind; md.sunEuler = new Vector2(38f, 120f); break;
                    case 7: md.name = "dusk"; md.sunTint = new Color(0.9f, 0.8f, 1f); md.sunMul = 1f; md.ambTint = new Color(0.94f, 0.88f, 1.04f); md.ambMul = 1.15f; md.filter = new Color(0.96f, 0.93f, 1f);
                        md.vignette = 0.4f; md.vignetteColor = C(10, 0, 20); md.part = Part.Wisps; md.saturation = -4f; md.sunEuler = new Vector2(34f, 110f);
                        md.fog = true; md.fogColor = new Color(0.24f, 0.15f, 0.34f); md.fogStart = 26f; md.fogEnd = 64f; break;
                    default: md.name = "region" + r; break;
                }
            }
            else
            {
                // 屋内: 地方の色を少しだけ(雪国の部屋は青み、砂の町は黄み)
                md.name = "room" + r;
                if (r == 5) md.filter = new Color(0.97f, 0.99f, 1.03f);
                else if (r == 2 || r == 6) md.filter = new Color(1f, 0.97f, 0.92f);
                else if (r == 7) md.filter = new Color(0.94f, 0.9f, 1f);
            }
            // 物語: 蝕の落日(flags.fall かつ未 clear)は屋外を紫に沈める(TK: rgba(30,10,60,0.32))
            if (st != null && st.HasFlag("fall") && !st.HasFlag("clear") && kind != "room" && kind != "dungeon")
            {
                md.name += "+fall";
                md.filter *= new Color(0.78f, 0.7f, 0.92f);
                md.sunMul *= 0.75f; md.ambMul *= 0.8f;
                md.saturation -= 10f;
            }
            return md;
        }

        // ---------------- 当てる ----------------
        public void Apply(MapData map, Transform player, Transform mapRoot)
        {
            var p = Find(map.kind);
            Current = p;
            m_player = player;
            var md = MoodFor(map, GameFlow.State);
            MoodName = md.name;
            if (sun != null)
            {
                sun.type = LightType.Directional;
                sun.color = p.sunColor * md.sunTint;
                sun.intensity = p.sunIntensity * md.sunMul;
                sun.enabled = sun.intensity > 0f;
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = p.shadowStrength;
                sun.transform.rotation = Quaternion.Euler(md.sunEuler.x, md.sunEuler.y, 0f);
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            Shader.SetGlobalFloat(MaxLitId, md.flat ? 1f : 0f);
            if (md.flat)
            {
                // 空・横・地面を同じ色に(TK は向きに関係なく一様に暗くする)。色は sRGB で 1 - dark、暗がりの色 dc を少し混ぜる
                float b = 1f - md.dark;
                var amb = new Color(b, b, b) + md.dc * md.dark * 2f;
                amb.a = 1f;
                RenderSettings.ambientSkyColor = RenderSettings.ambientEquatorColor = RenderSettings.ambientGroundColor = amb;
            }
            else
            {
                RenderSettings.ambientSkyColor = p.ambientSky * md.ambTint * md.ambMul;
                RenderSettings.ambientEquatorColor = p.ambientEquator * md.ambTint * md.ambMul;
                RenderSettings.ambientGroundColor = p.ambientGround * md.ambTint * md.ambMul;
            }
            bool fog = !md.flat && (md.fog || p.fog);   // TK の迷宮に 距離の暗さは無い
            RenderSettings.fog = fog;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = md.fog ? md.fogColor : p.fogColor;
            RenderSettings.fogStartDistance = md.fog ? md.fogStart : p.fogStart;
            RenderSettings.fogEndDistance = md.fog ? md.fogEnd : p.fogEnd;
            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = md.flat ? md.dc : fog ? RenderSettings.fogColor : p.background;
            }
            ApplyVolume(md);

            // プレイヤーの灯り
            if ((p.playerLightIntensity > 0f || md.flat) && player != null)
            {
                if (m_playerLight == null)
                {
                    var go = new GameObject("PlayerLight");
                    m_playerLight = go.AddComponent<Light>();
                    m_playerLight.type = LightType.Point;
                    m_playerLight.shadows = LightShadows.None;
                }
                m_playerLight.transform.SetParent(player, false);
                if (md.flat)
                {
                    // TK の穴: 中心(r*0.18 まで)は暗さの 95% を抜き、r で 0。高さ 4・前へ 1 で その形に合わせる
                    float rr = md.pr / Mathf.Max(1f, map.ts);
                    float range = FlatRangeK * Mathf.Sqrt(FlatLightHeight * FlatLightHeight + rr * rr);
                    float need = Mathf.Pow(1f - 0.05f * md.dark, 2.2f) - Mathf.Pow(1f - md.dark, 2.2f);
                    m_playerLight.transform.localPosition = new Vector3(0f, FlatLightHeight, -FlatLightForward);
                    m_playerLight.color = md.playerLightColor;
                    m_playerLight.range = range;
                    m_playerLight.intensity = FlatLightIntensity(need, range, md.playerLightColor);
                }
                else
                {
                    m_playerLight.transform.localPosition = new Vector3(0f, 2.0f, -0.4f);   // 高めに置いて人物の白とびを抑える
                    m_playerLight.color = md.playerLightRange > 0f ? md.playerLightColor : p.playerLightColor;
                    m_playerLight.intensity = p.playerLightIntensity;
                    m_playerLight.range = md.playerLightRange > 0f ? md.playerLightRange : p.playerLightRange;
                }
                m_playerLight.enabled = true;
            }
            else if (m_playerLight != null) m_playerLight.enabled = false;

            // 点光源(マップの lights と、ダンジョンの階段・魔法陣)
            m_points.Clear(); m_baseIntensity.Clear(); m_seed.Clear();
            if (mapRoot != null)
            {
                var parent = new GameObject("Lights").transform;
                parent.SetParent(mapRoot, false);
                if (p.mapLightIntensity > 0f)
                {
                    int n = 0;
                    foreach (var ml in map.lights)
                    {
                        if (n++ >= maxMapLights) break;
                        AddPoint(parent, "MapLight_" + n, new Vector3(ml.x / map.ts, 1.0f, -ml.y / map.ts), ml.color, p.mapLightIntensity, Mathf.Max(2.5f, ml.r / map.ts * 2.5f));
                    }
                }
                if (p.eventLightIntensity > 0f)
                {
                    foreach (var e in map.events)
                    {
                        bool lit = e.IsTransfer || e.kind == "circle" || e.kind == "light" || e.kind == "torch" || e.kind == "glow";
                        if (!lit) continue;
                        AddPoint(parent, "EventLight_" + e.index, MapBuilder.CellCenter(e.x, e.y) + new Vector3(0f, 1.2f, 0f),
                            e.kind == "circle" ? new Color(1f, 0.94f, 0.63f) : p.eventLightColor, p.eventLightIntensity, 5f);
                    }
                }
            }
            m_nextCull = 0f;
            CullLights();
            SetupParticles(md.part, map);
        }

        void AddPoint(Transform parent, string name, Vector3 pos, Color col, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.ForcePixel;
            m_points.Add(l);
            m_baseIntensity.Add(intensity);
            m_seed.Add(UnityEngine.Random.value * 10f);
        }

        void Update()
        {
            if (m_points.Count == 0) return;
            if (Time.time >= m_nextCull) CullLights();
            // TK の火のゆらぎ(interior.js: 0.13 + 0.05 sin(now/130) + 0.03 sin(now/47))
            float t = Time.time * 1000f;
            for (int i = 0; i < m_points.Count; i++)
            {
                var l = m_points[i];
                if (l == null || !l.enabled) continue;
                float s = m_seed[i];
                l.intensity = m_baseIntensity[i] * (1f + 0.35f * Mathf.Sin(t / 130f + s) + 0.2f * Mathf.Sin(t / 47f + s * 3f)) ;
            }
        }

        /// <summary>プレイヤーに近い maxActiveLights 個だけ点ける。</summary>
        void CullLights()
        {
            m_nextCull = Time.time + 0.25f;
            if (m_points.Count == 0) { ActiveLightCount = 0; return; }
            Vector3 c = m_player != null ? m_player.position : Vector3.zero;
            var order = new List<int>(m_points.Count);
            for (int i = 0; i < m_points.Count; i++) if (m_points[i] != null) order.Add(i);
            order.Sort((a, b) => (m_points[a].transform.position - c).sqrMagnitude.CompareTo((m_points[b].transform.position - c).sqrMagnitude));
            int on = 0;
            for (int k = 0; k < order.Count; k++)
            {
                var l = m_points[order[k]];
                bool en = k < maxActiveLights && (l.transform.position - c).magnitude < 16f + l.range;
                l.enabled = en;
                if (en) on++;
            }
            ActiveLightCount = on;
        }

        // ---------------- ボリューム(色) ----------------
        void ApplyVolume(Mood md)
        {
            if (m_volume == null)
            {
                foreach (var v in FindObjectsByType<Volume>()) if (v.isGlobal) { m_volume = v; break; }
                if (m_volume == null) return;
            }
            if (m_profile == null) m_profile = m_volume.profile;   // 実行時の複製(アセットは書き換えない)
            if (m_profile.TryGet(out ColorAdjustments ca))
            {
                ca.colorFilter.Override(md.filter);
                ca.saturation.Override(md.saturation);
                ca.postExposure.Override(md.postExposure);
                ca.contrast.Override(md.contrast);
            }
            // 暗い所は 元の絵 ×(1 - dark) を そのまま出すため、トーンマップ(ACES は暗部をさらに沈める)と周辺減光を外す
            if (m_profile.TryGet(out Tonemapping tm))
            {
                if (m_defTonemap < 0) m_defTonemap = (int)tm.mode.value;
                tm.mode.Override(md.tonemapNone ? TonemappingMode.None : (TonemappingMode)m_defTonemap);
            }
            if (m_profile.TryGet(out Vignette vg))
            {
                if (m_defVignette < 0f) { m_defVignette = vg.intensity.value; m_defVignetteColor = vg.color.value; }
                vg.intensity.Override(md.vignette >= 0f ? md.vignette : m_defVignette);
                vg.color.Override(md.vignette >= 0f && md.vignette > 0f && md.vignetteColor.a > 0f ? md.vignetteColor : m_defVignetteColor);
            }
        }

        // ---------------- 空気の粒 ----------------
        void SetupParticles(Part part, MapData map)
        {
            if (part == Part.None || particleMaterial == null)
            {
                if (m_particles != null) m_particles.gameObject.SetActive(false);
                return;
            }
            if (m_particles == null)
            {
                var go = new GameObject("Atmosphere");
                go.transform.SetParent(transform, false);
                m_particles = go.AddComponent<ParticleSystem>();
                m_particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                m_particleMat = new Material(particleMaterial);
                m_particleMat.mainTexture = SoftDot();
                var pr = go.GetComponent<ParticleSystemRenderer>();
                pr.sharedMaterial = m_particleMat;
                pr.renderMode = ParticleSystemRenderMode.Billboard;
                pr.shadowCastingMode = ShadowCastingMode.Off;
                pr.receiveShadows = false;
                pr.maxParticleSize = 0.5f;
            }
            var ps = m_particles;
            ps.gameObject.SetActive(true);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.loop = true;
            main.playOnAwake = false;
            main.maxParticles = 400;
            var em = ps.emission;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(26f, 6f, 20f);
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            var col = ps.colorOverLifetime; col.enabled = true;
            var noise = ps.noise; noise.enabled = false;
            var rot = ps.rotationOverLifetime; rot.enabled = false;
            Gradient FadeInOut(Color c, float a)
            {
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(c, 0f), new GradientColorKey(c, 1f) },
                          new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(a, 0.2f), new GradientAlphaKey(a, 0.8f), new GradientAlphaKey(0f, 1f) });
                return g;
            }
            ParticleSystem.MinMaxCurve V(float a, float b) => new ParticleSystem.MinMaxCurve(a, b);
            main.startRotation = 0f;
            switch (part)
            {
                case Part.Leaves:
                    main.startLifetime = V(5f, 8f); main.startSize = V(0.12f, 0.2f); main.startColor = new ParticleSystem.MinMaxGradient(C(120, 170, 70), C(200, 170, 60));
                    em.rateOverTime = 14; vel.x = V(0.2f, 0.6f); vel.y = V(-0.5f, -0.3f); vel.z = V(-0.2f, 0.2f);
                    noise.enabled = true; noise.strength = 0.4f; noise.frequency = 0.4f;
                    col.color = FadeInOut(Color.white, 0.85f); break;
                case Part.Sand:
                    main.startLifetime = V(2f, 3.5f); main.startSize = V(0.04f, 0.07f); main.startColor = C(240, 210, 150);
                    em.rateOverTime = 70; vel.x = V(2.5f, 4f); vel.y = V(-0.1f, 0.1f); vel.z = V(-0.2f, 0.2f);
                    col.color = FadeInOut(Color.white, 0.6f); break;
                case Part.Embers:
                    main.startLifetime = V(3f, 5f); main.startSize = V(0.05f, 0.09f); main.startColor = new ParticleSystem.MinMaxGradient(C(255, 140, 60), C(255, 220, 90));
                    em.rateOverTime = 40; vel.x = V(-0.1f, 0.2f); vel.y = V(0.5f, 1.1f); vel.z = V(-0.1f, 0.1f);
                    noise.enabled = true; noise.strength = 0.3f; noise.frequency = 0.8f;
                    col.color = FadeInOut(Color.white, 1f); break;
                case Part.Fog:
                    main.startLifetime = V(10f, 14f); main.startSize = V(5f, 8f); main.startColor = C(235, 240, 235);
                    em.rateOverTime = 2.2f; vel.x = V(0.2f, 0.45f); vel.y = V(0f, 0f); vel.z = V(-0.05f, 0.05f);
                    col.color = FadeInOut(Color.white, 0.16f); break;
                case Part.Snow:
                    main.startLifetime = V(5f, 7f); main.startSize = V(0.05f, 0.11f); main.startColor = Color.white;
                    em.rateOverTime = 90; vel.x = V(-0.15f, 0.25f); vel.y = V(-1.1f, -0.6f); vel.z = V(-0.1f, 0.1f);
                    noise.enabled = true; noise.strength = 0.25f; noise.frequency = 0.5f;
                    col.color = FadeInOut(Color.white, 0.9f); break;
                case Part.Wind:
                    main.startLifetime = V(1.2f, 2f); main.startSize = V(0.04f, 0.06f); main.startColor = C(230, 190, 150);
                    em.rateOverTime = 40; vel.x = V(5f, 7f); vel.y = V(-0.05f, 0.05f); vel.z = V(-0.1f, 0.1f);
                    col.color = FadeInOut(Color.white, 0.45f); break;
                case Part.Wisps:
                    main.startLifetime = V(4f, 7f); main.startSize = V(0.08f, 0.16f); main.startColor = C(170, 110, 230);
                    em.rateOverTime = 16; vel.x = V(-0.1f, 0.1f); vel.y = V(0.15f, 0.4f); vel.z = V(-0.1f, 0.1f);
                    noise.enabled = true; noise.strength = 0.5f; noise.frequency = 0.3f;
                    col.color = FadeInOut(Color.white, 0.8f); break;
                case Part.Fireflies:
                    main.startLifetime = V(4f, 7f); main.startSize = V(0.06f, 0.1f); main.startColor = C(200, 255, 170);
                    em.rateOverTime = 12; vel.x = V(-0.1f, 0.1f); vel.y = V(-0.05f, 0.1f); vel.z = V(-0.1f, 0.1f);
                    noise.enabled = true; noise.strength = 0.6f; noise.frequency = 0.35f;
                    col.color = FadeInOut(Color.white, 0.9f); break;
                case Part.Dust:
                    main.startLifetime = V(5f, 8f); main.startSize = V(0.03f, 0.05f); main.startColor = C(190, 225, 235);
                    em.rateOverTime = 14; vel.x = V(-0.05f, 0.05f); vel.y = V(-0.15f, -0.05f); vel.z = V(-0.05f, 0.05f);
                    col.color = FadeInOut(Color.white, 0.5f); break;
                case Part.Motes:
                    main.startLifetime = V(5f, 8f); main.startSize = V(0.03f, 0.06f); main.startColor = C(255, 248, 220);
                    em.rateOverTime = 10; vel.x = V(0.05f, 0.15f); vel.y = V(0.02f, 0.1f); vel.z = V(-0.05f, 0.05f);
                    noise.enabled = true; noise.strength = 0.2f; noise.frequency = 0.3f;
                    col.color = FadeInOut(Color.white, 0.55f); break;
            }
            m_particles.transform.position = m_player != null ? m_player.position + new Vector3(0f, 2.5f, 0f) : Vector3.zero;
            ps.Simulate(4f, true, true);
            ps.Play(true);
        }

        void LateUpdate()
        {
            if (m_particles != null && m_particles.gameObject.activeSelf && m_player != null)
                m_particles.transform.position = m_player.position + new Vector3(0f, 2.5f, 1.5f);
        }

        static Texture2D s_dot;
        public static Texture2D SoftDot()
        {
            if (s_dot != null) return s_dot;
            const int N = 32;
            s_dot = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "WorldSoftDot" };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    a = a * a * (3f - 2f * a);
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            s_dot.SetPixels32(px);
            s_dot.Apply(false, true);
            return s_dot;
        }
    }
}
