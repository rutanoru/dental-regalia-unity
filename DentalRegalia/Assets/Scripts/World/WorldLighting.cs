using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DentalRegalia.World
{
    /// <summary>マップの kind ごとの光(町=暖かい日中、ダンジョン=暗め+点光源 など)。</summary>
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
        [Tooltip("一度に置くイベント点光源の上限")]
        public int maxEventLights = 6;
        [Tooltip("マップの lights から置く点光源の上限")]
        public int maxMapLights = 16;

        Light m_playerLight;
        readonly List<GameObject> m_eventLights = new List<GameObject>();

        public Preset Current { get; private set; }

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
                    playerLightIntensity = 1.2f, playerLightRange = 5f },
                new Preset { kind = "dungeon", sunColor = new Color(0.55f, 0.62f, 0.85f), sunIntensity = 0.22f, shadowStrength = 0.8f,
                    ambientSky = new Color(0.1f, 0.11f, 0.16f), ambientEquator = new Color(0.08f, 0.08f, 0.11f), ambientGround = new Color(0.04f, 0.04f, 0.05f),
                    playerLightIntensity = 3.2f, playerLightRange = 7f, eventLightIntensity = 2.5f,
                    fog = true, fogColor = new Color(0.02f, 0.02f, 0.04f), fogStart = 18f, fogEnd = 34f },
            };
        }

        public Preset Find(string kind)
        {
            if (presets == null || presets.Count == 0) presets = DefaultPresets();
            foreach (var p in presets) if (p.kind == kind) return p;
            // 未知の kind: 名前から推測(tower/cave → dungeon、inn/house → room)
            string k = (kind ?? "").ToLowerInvariant();
            string alias = k.Contains("dun") || k.Contains("cave") || k.Contains("tower") || k.Contains("abyss") ? "dungeon"
                : k.Contains("room") || k.Contains("house") || k.Contains("inn") || k.Contains("shop") ? "room"
                : k.Contains("castle") ? "castle" : k.Contains("field") ? "field" : "town";
            foreach (var p in presets) if (p.kind == alias) return p;
            return presets[0];
        }

        public void Apply(MapData map, Transform player, Transform mapRoot)
        {
            var p = Find(map.kind);
            Current = p;
            if (sun != null)
            {
                sun.type = LightType.Directional;
                sun.color = p.sunColor;
                sun.intensity = p.sunIntensity;
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = p.shadowStrength;
                sun.transform.rotation = Quaternion.Euler(p.sunEuler.x, p.sunEuler.y, 0f);
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = p.ambientSky;
            RenderSettings.ambientEquatorColor = p.ambientEquator;
            RenderSettings.ambientGroundColor = p.ambientGround;
            RenderSettings.fog = p.fog;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = p.fogColor;
            RenderSettings.fogStartDistance = p.fogStart;
            RenderSettings.fogEndDistance = p.fogEnd;
            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = p.background;
            }

            // プレイヤーの灯り
            if (p.playerLightIntensity > 0f && player != null)
            {
                if (m_playerLight == null)
                {
                    var go = new GameObject("PlayerLight");
                    m_playerLight = go.AddComponent<Light>();
                    m_playerLight.type = LightType.Point;
                    m_playerLight.shadows = LightShadows.None;
                }
                m_playerLight.transform.SetParent(player, false);
                m_playerLight.transform.localPosition = new Vector3(0f, 1.6f, -0.4f);
                m_playerLight.color = p.playerLightColor;
                m_playerLight.intensity = p.playerLightIntensity;
                m_playerLight.range = p.playerLightRange;
                m_playerLight.enabled = true;
            }
            else if (m_playerLight != null) m_playerLight.enabled = false;

            // 階段・出口などの点光源
            foreach (var g in m_eventLights) if (g != null) Destroy(g);
            m_eventLights.Clear();
            // マップに書かれた光(TK の lights)
            if (mapRoot != null && p.mapLightIntensity > 0f)
            {
                int n = 0;
                foreach (var ml in map.lights)
                {
                    if (n++ >= maxMapLights) break;
                    var go = new GameObject("MapLight_" + n);
                    go.transform.SetParent(mapRoot, false);
                    go.transform.localPosition = new Vector3(ml.x / map.ts, 1.0f, -ml.y / map.ts);
                    var l = go.AddComponent<Light>();
                    l.type = LightType.Point;
                    l.color = ml.color;
                    l.intensity = p.mapLightIntensity;
                    l.range = Mathf.Max(2.5f, ml.r / map.ts * 2.5f);
                    l.shadows = LightShadows.None;
                    m_eventLights.Add(go);
                }
            }
            if (p.eventLightIntensity > 0f && mapRoot != null)
            {
                foreach (var e in map.events)
                {
                    if (m_eventLights.Count >= maxEventLights) break;
                    bool lit = e.IsTransfer || e.kind == "light" || e.kind == "torch" || e.kind == "glow";
                    if (!lit) continue;
                    var go = new GameObject("EventLight_" + e.index);
                    go.transform.SetParent(mapRoot, false);
                    go.transform.localPosition = MapBuilder.CellCenter(e.x, e.y) + new Vector3(0f, 1.2f, 0f);
                    var l = go.AddComponent<Light>();
                    l.type = LightType.Point;
                    l.color = e.IsTransfer ? p.eventLightColor : p.playerLightColor;
                    l.intensity = p.eventLightIntensity;
                    l.range = 5f;
                    l.shadows = LightShadows.None;
                    m_eventLights.Add(go);
                }
            }
        }
    }
}
