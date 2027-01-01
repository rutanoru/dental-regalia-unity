using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// 画面の形(縦持ち・横持ち・タブレット・PC)と、UI の座標の大きさ。TK の body.port / body.tch と --hit に当たる。
///  - 横: 高さ 624 の座標。窓は中央の 816×624(TK と同じ)。
///  - 縦: 横幅 480(タブレットは広く、最大 816)の座標。窓は上から、いちばん下に「もどる」の帯。
/// Hit は、指で押す所の高さ(実寸 44px 以上になる座標の長さ。指で触れる端末だけ、ほかは 0)。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class UILayout
{
    public const float LW = 816, LH = 624;

    public static bool Portrait { get { Tick(); return s_port; } }
    /// <summary>指で触れる端末か(携帯の端末、または一度でも画面に触れた)。</summary>
    public static bool Touch { get { Tick(); return s_touch; } }
    /// <summary>画面全体の大きさ(座標)。</summary>
    public static float FullW { get { Tick(); return s_fw; } }
    public static float FullH { get { Tick(); return s_fh; } }
    /// <summary>窓を並べる範囲。縦では「もどる」の帯の分だけ低い。</summary>
    public static float SW { get { Tick(); return s_port ? s_fw : LW; } }
    public static float SH { get { Tick(); return s_port ? s_fh - BackBar : LH; } }
    public static float Hit { get { Tick(); return s_touch ? s_hit : 0f; } }
    /// <summary>実寸 1px(CSS)あたりの 座標。</summary>
    public static float Px { get { Tick(); return s_px; } }
    /// <summary>縦持ちの「もどる」の帯の高さ。</summary>
    public static float BackBar { get { Tick(); return s_port ? Mathf.Max(54f, s_hit) + 14f : 0f; } }
    /// <summary>画面の点 → 座標の倍率(CanvasScaler.scaleFactor)。</summary>
    public static float Scale { get { Tick(); return s_scale; } }
    /// <summary>形が変わるたびに増える。</summary>
    public static int Version { get { Tick(); return s_ver; } }
    /// <summary>横長の画面で、816 の窓の左右にパッドを置く余りがあるか。</summary>
    public static bool SideRoom { get { Tick(); return !s_port && (s_fw - LW) * 0.5f >= 236f; } }

    /// <summary>試験用: 実寸 1px あたりの画面の点(0 なら自動)。</summary>
    public static float TestDpr;
    /// <summary>試験用: 1=指あり、-1=指なし、0=自動。</summary>
    public static int TestTouch;

    static Vector2 s_testSize;
    /// <summary>試験用: 画面の大きさ(0 なら 本物)を 決めて、すぐ 測りなおす。</summary>
    internal static void SetTest(float w, float h, int touch, float dpr) { s_testSize = new Vector2(w, h); TestTouch = touch; TestDpr = dpr; s_frame = -1; Tick(); }

    static int s_frame = -1, s_ver;
    static bool s_port, s_touch, s_seen;
    static float s_fw = LW, s_fh = LH, s_hit = 44f, s_scale = 1f, s_px = 1f, s_css;

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern int DrUi_CssWidth();
    static float Dpr(float w) { int c = DrUi_CssWidth(); return c > 0 ? w / c : 1f; }
#else
    static float Dpr(float w) => Application.isMobilePlatform && Screen.dpi > 0 ? Screen.dpi / 160f : 1f;
#endif

    static void Tick()
    {
        if (Time.frameCount == s_frame) return;
        s_frame = Time.frameCount;
        if (!s_seen) { var ts = Touchscreen.current; if (Application.isMobilePlatform || (ts != null && ts.primaryTouch.press.isPressed)) s_seen = true; }
        bool touch = TestTouch != 0 ? TestTouch > 0 : s_seen;
        float w = Mathf.Max(1, Screen.width), h = Mathf.Max(1, Screen.height);
        if (s_testSize.x > 0) { w = s_testSize.x; h = s_testSize.y; }
        float dpr = TestDpr > 0 ? TestDpr : Dpr(w), css = w / dpr;
        bool port = h > w * 1.02f;
        float fw, fh;
        if (port) { fw = Mathf.Clamp(css / 0.95f, 480f, LW); fh = fw * h / w; }
        else if (w / h < LW / LH) { fw = LW; fh = LW * h / w; }
        else { fh = LH; fw = LH * w / h; }
        float hit = Mathf.Min(80f, Mathf.Ceil(44.4f / Mathf.Max(0.3f, css / fw)));
        if (port == s_port && touch == s_touch && Mathf.Approximately(fw, s_fw) && Mathf.Approximately(fh, s_fh) && Mathf.Approximately(hit, s_hit) && Mathf.Approximately(css, s_css) && Mathf.Approximately(w / fw, s_scale)) return;
        s_port = port; s_touch = touch; s_fw = fw; s_fh = fh; s_hit = hit; s_scale = w / fw; s_css = css; s_px = fw / css; s_ver++;
    }

    /// <summary>このキャンバスを、この座標の大きさに合わせ続ける。</summary>
    public static void Attach(Canvas c) { if (c != null && c.GetComponent<UILayoutCanvas>() == null) c.gameObject.AddComponent<UILayoutCanvas>(); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { s_frame = -1; s_ver = 0; s_port = s_touch = s_seen = false; s_fw = LW; s_fh = LH; s_scale = s_px = 1f; s_css = 0; TestDpr = 0; TestTouch = 0; s_testSize = Vector2.zero; }
}

/// <summary>CanvasScaler を <see cref="UILayout"/> に合わせる。</summary>
[DefaultExecutionOrder(-700)]
public class UILayoutCanvas : MonoBehaviour
{
    CanvasScaler m_cs; int m_ver = -1;
    void Awake() { m_cs = GetComponent<CanvasScaler>(); m_cs.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; Update(); }
    void Update() { if (m_ver != UILayout.Version) { m_ver = UILayout.Version; m_cs.scaleFactor = UILayout.Scale; } }
}
