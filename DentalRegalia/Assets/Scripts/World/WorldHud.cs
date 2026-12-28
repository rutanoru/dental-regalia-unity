using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DentalRegalia.World
{
    /// <summary>
    /// 探索画面の表示物(uGUI)。今は地名表示だけ(TK scene_map.js showMapName と index.html #mapname:
    /// 左上 top:24px、左から黒の帯がにじんで消える背景、26px の白文字に影、0.4 秒で出て 2.2 秒後に消える)。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class WorldHud : MonoBehaviour
    {
        [Tooltip("日本語フォント(Assets/Fonts/MPLUS1p-Regular SDF)。空なら TMP の既定")]
        public TMP_FontAsset font;
        [Tooltip("UI の基準解像度(TK の画面 816x624)")]
        public Vector2 referenceResolution = new Vector2(816, 624);

        Canvas m_canvas;
        CanvasGroup m_nameGroup;
        TextMeshProUGUI m_nameText;
        Coroutine m_nameCo;

        public string ShownName { get; private set; } = "";

        void Awake() { Build(); }

        void Build()
        {
            if (m_canvas != null) return;
            var go = new GameObject("WorldHud", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            m_canvas = go.AddComponent<Canvas>();
            m_canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            m_canvas.sortingOrder = 50;   // UI(100)と暗転(30000)より下
            var cs = go.AddComponent<CanvasScaler>();
            cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            cs.referenceResolution = referenceResolution;
            cs.matchWidthOrHeight = 1f;
            UILayout.Attach(m_canvas);   // 縦持ちは横幅 480〜816、横は高さ 624 の座標

            var band = new GameObject("MapName", typeof(RectTransform));
            band.transform.SetParent(go.transform, false);
            var rt = (RectTransform)band.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(0f, -24f);
            m_nameGroup = band.AddComponent<CanvasGroup>();
            m_nameGroup.alpha = 0f; m_nameGroup.blocksRaycasts = false; m_nameGroup.interactable = false;
            var bg = band.AddComponent<RawImage>();
            bg.texture = BandTexture();
            bg.raycastTarget = false;
            var fit = band.AddComponent<HorizontalLayoutGroup>();
            fit.padding = new RectOffset(30, 120, 6, 6);
            fit.childControlWidth = fit.childControlHeight = true;
            fit.childForceExpandWidth = fit.childForceExpandHeight = false;
            var csf = band.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var tgo = new GameObject("Text", typeof(RectTransform));
            tgo.transform.SetParent(band.transform, false);
            m_nameText = tgo.AddComponent<TextMeshProUGUI>();
            var f = font != null ? font : TMP_Settings.defaultFontAsset;
            if (f != null) m_nameText.font = f;
            m_nameText.fontSize = 26;
            m_nameText.color = Color.white;
            m_nameText.textWrappingMode = TextWrappingModes.NoWrap;
            m_nameText.raycastTarget = false;
            // text-shadow: 1px 1px 2px #000
            var sh = tgo.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.9f);
            sh.effectDistance = new Vector2(1.5f, -1.5f);
        }

        /// <summary>地名を出す(TK showMapName)。</summary>
        public void ShowMapName(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            Build();
            ShownName = name;
            m_nameText.text = name;
            // 縦持ち: メニューのボタン(右 150)に重ならない幅に。長い名前は字を縮める(TK の帯の余白 30 + 120 → 24 + 40)
            var pad = m_nameGroup.GetComponent<HorizontalLayoutGroup>().padding;
            bool port = UILayout.Portrait;
            pad.left = port ? 24 : 30; pad.right = port ? 40 : 120;
            m_nameText.fontSize = 26;
            if (port)
            {
                float room = UILayout.FullW - 150f - pad.left - pad.right, w = m_nameText.GetPreferredValues(name).x;
                if (w > room) m_nameText.fontSize = Mathf.Max(14f, Mathf.Floor(26f * room / w));
            }
            if (m_nameCo != null) StopCoroutine(m_nameCo);
            m_nameCo = StartCoroutine(NameRoutine());
        }

        IEnumerator NameRoutine()
        {
            yield return Fade(m_nameGroup.alpha, 1f, 0.4f);
            yield return new WaitForSecondsRealtime(2.2f);
            yield return Fade(1f, 0f, 0.4f);
            m_nameCo = null;
        }

        IEnumerator Fade(float a, float b, float dur)
        {
            for (float t = 0; t < dur; t += Time.unscaledDeltaTime)
            {
                m_nameGroup.alpha = Mathf.Lerp(a, b, t / dur);
                yield return null;
            }
            m_nameGroup.alpha = b;
        }

        public float NameAlpha => m_nameGroup != null ? m_nameGroup.alpha : 0f;

        static Texture2D s_band;
        /// <summary>linear-gradient(90deg, rgba(0,0,0,.65), rgba(0,0,0,.5) 60%, transparent)</summary>
        static Texture2D BandTexture()
        {
            if (s_band != null) return s_band;
            const int W = 128;
            s_band = new Texture2D(W, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "MapNameBand" };
            var px = new Color32[W];
            for (int i = 0; i < W; i++)
            {
                float t = (i + 0.5f) / W;
                float a = t < 0.6f ? Mathf.Lerp(0.65f, 0.5f, t / 0.6f) : Mathf.Lerp(0.5f, 0f, (t - 0.6f) / 0.4f);
                px[i] = new Color32(0, 0, 0, (byte)(a * 255));
            }
            s_band.SetPixels32(px);
            s_band.Apply(false, true);
            return s_band;
        }
    }
}
