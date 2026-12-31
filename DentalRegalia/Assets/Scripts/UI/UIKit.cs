using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>コルーチンの戻り値の入れ物。</summary>
public sealed class Box<T> { public T v; public Box() { } public Box(T v) { this.v = v; } }

/// <summary>
/// TK の mkWin / selectList / numberInput / toast / gauge に当たる部品。
/// 窓は TK と同じ 816×624 の座標(左上原点)で置く。画面の中央に「ステージ」を置き、細い画面では縮める。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class UIKit
{
    /// <summary>窓を並べる範囲(TK の画面。横は 816×624、縦持ちは <see cref="UILayout"/> が決める)。</summary>
    public static float SW => UILayout.SW;
    public static float SH => UILayout.SH;

    // ---------------- 効果音の口(音は別担当。登録が無ければ鳴らさない) ----------------
    /// <summary>TK の se(name) 相当。cursor/ok/cancel/buzzer/equip/buy/heal/save/lvl など TK の名前で呼ぶ。</summary>
    public static Action<string> SoundHandler;
    public static void Se(string name) { try { if (SoundHandler != null) SoundHandler(name); else Sfx.Play(name); } catch (Exception e) { Debug.LogException(e); } }

    // ---------------- ステージと窓 ----------------
    /// <summary>layer に SW×SH の領域を作る(TK の #stage)。横は中央、縦持ちは上づめ。画面がそれより狭ければ縮める。</summary>
    public static RectTransform Stage(Transform layer, string name = "Stage")
    {
        var rt = UIStyle.NewRect(name, layer);
        FitStage(rt, SH);
        rt.gameObject.AddComponent<StageFit>();
        return rt;
    }

    /// <summary>絵を、形を保って親いっぱいに広げる(はみ出しは切れる)。</summary>
    public static void Cover(Image img)
    {
        if (img == null || img.sprite == null) return;
        var f = img.gameObject.AddComponent<AspectRatioFitter>(); f.aspectRatio = img.sprite.rect.width / img.sprite.rect.height; f.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
    }

    /// <summary>領域の大きさと置き方を、今の画面の形に合わせる。</summary>
    public static void FitStage(RectTransform rt, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, UILayout.Portrait ? 1f : 0.5f);
        rt.sizeDelta = new Vector2(SW, h); rt.anchoredPosition = Vector2.zero;
    }

    /// <summary>TK mkWin(x, y, w, h): ステージ左上からの位置と大きさで窓を置く。</summary>
    public static Image Win(RectTransform stage, float x, float y, float w, float h, string name = "Win", bool opaque = false)
    {
        var img = UIStyle.MakeWindow(name, stage);
        if (opaque) img.sprite = UIStyle.OpaqueWindowSprite;   // TK .mactor: 下の一覧が透けないよう不透明に
        PlaceTL(img.rectTransform, x, y, w, h);
        return img;
    }

    /// <summary>窓の中身の領域(TK .win の padding 12px 16px)。</summary>
    public static RectTransform Body(Component win, float l = 16, float t = 12, float r = 16, float b = 12)
    {
        var rt = UIStyle.NewRect("Body", win.transform); UIStyle.Stretch(rt, l, b, r, t); return rt;
    }

    /// <summary>親の左上から (x,y) に w×h で置く。</summary>
    public static void PlaceTL(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
        rt.anchoredPosition = new Vector2(x, -y); rt.sizeDelta = new Vector2(w, h);
    }

    /// <summary>親の上端から y、左右いっぱい、高さ h。</summary>
    public static void PlaceRow(RectTransform rt, float y, float h, float l = 0, float r = 0)
    {
        rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1);
        rt.offsetMin = new Vector2(l, -y - h); rt.offsetMax = new Vector2(-r, -y);
    }

    public static TextMeshProUGUI Text(Transform parent, string text, float size, float x, float y, float w, float h,
        TextAlignmentOptions align = TextAlignmentOptions.TopLeft, Color? color = null)
    {
        var t = UIStyle.MakeText("Text", parent, text, size, align, color);
        PlaceTL(t.rectTransform, x, y, w, h);
        return t;
    }

    /// <summary>TK GD.eqStar: ★の性格の印(武器だけ)。無ければ ""。</summary>
    public static string EqStar(string id)
    {
        if (string.IsNullOrEmpty(id)) return "";
        var e = UIData.Gd?["EQUIPS"]?[id]; if (e == null || (string)e["slot"] != "w") return "";
        string t = (string)e["tr"], el = (string)e["el"], s = "";
        if (t != null && StarTr.TryGetValue(t, out var a)) s += a;
        if (el != null && StarEl.TryGetValue(el, out var b)) s += b;
        return s.Length == 0 ? "" : "<size=72%><color=#ffd66e> ★" + s + "</color></size>";
    }
    static readonly Dictionary<string, string> StarTr = new Dictionary<string, string> { { "dbl", "2回" }, { "mercy", "癒" }, { "calm", "静" }, { "venom", "毒" }, { "bulwark", "盾" }, { "sip", "吸" }, { "keen", "会心" }, { "pierce", "貫" } };
    static readonly Dictionary<string, string> StarEl = new Dictionary<string, string> { { "fire", "炎" }, { "ice", "氷" }, { "thunder", "雷" }, { "light", "光" } };

    public static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);
    public static string Sys(string s) => "<color=#8eb4ff>" + s + "</color>";
    public static string Dim(string s) => "<color=#9aa0b8>" + s + "</color>";
    public static string Up(string s) => "<color=#80ff90>" + s + "</color>";
    public static string Down(string s) => "<color=#ff8a8a>" + s + "</color>";
    /// <summary>TMP のリッチテキストとして解釈されないように(名前などに &lt; が入っても崩れないよう)。</summary>
    public static string Esc(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("<", "<noparse><</noparse>");

    public static void Destroy(params Component[] cs) { foreach (var c in cs) if (c != null) { UIModal.Untrack(c.gameObject); UnityEngine.Object.Destroy(c.gameObject); } }
    public static void Destroy(GameObject go) { if (go != null) { UIModal.Untrack(go); UnityEngine.Object.Destroy(go); } }

    // ---------------- 選択リスト(TK selectList) ----------------
    public sealed class SelectOpts
    {
        public int index; public bool cancel = true; public bool tapOnce = true; public bool keep;
        public Action<int> onSel; public Action<int, int> lr;
    }

    /// <summary>menu に items を並べ、選ばれるまで待つ。r.v に番号(取消は -1)。</summary>
    public static IEnumerator Select(MenuList menu, IList<MenuEntry> items, Box<int> r, SelectOpts o = null)
    {
        o = o ?? new SelectOpts();
        bool done = false;
        menu.KeepSelection = o.keep;
        menu.OnLeftRight = o.lr;
        menu.SetItems(items);
        menu.Open(i => { r.v = i; done = true; }, o.cancel, o.index, o.onSel, o.tapOnce);
        while (!done) yield return null;
        menu.OnLeftRight = null;
    }

    public static MenuEntry Item(string label, bool enabled = true, string right = null) => new MenuEntry(label, enabled, right);

    // ---------------- 数の入力(TK numberInput) ----------------
    /// <summary>1..max の個数を選ぶ。r.v に個数(取消は 0)。左右で ±1、上下で ±10。</summary>
    public static IEnumerator NumberInput(long price, int max, Box<int> r, bool sell = false)
    {
        r.v = 0;
        if (max <= 0) yield break;
        var stage = Stage(UIRoot.Instance.OverlayLayer, "NumberStage");
        UIModal.Track(stage);
        float bh = Mathf.Max(44, UILayout.Hit), bw = Mathf.Max(56, UILayout.Hit), nw = Mathf.Min(SW - 16, 4 * bw + 190), nh = bh * 2 + 74;
        var w = Win(stage, (SW - nw) / 2, (SH - nh) / 2, nw, nh, "Number", true);
        long gold = DentalRegalia.Battle.PartyStore.Current.Gold;
        int n = 1; bool done = false, ok = false;
        var num = Text(w.transform, "", 30, bw * 2 + 14, 12, nw - bw * 4 - 28, bh, TextAlignmentOptions.Center);
        var total = Text(w.transform, "", 24, 0, bh + 18, nw, 36, TextAlignmentOptions.Center);
        Action draw = () => { num.text = "× " + n; total.text = Num(price * n) + " G　<size=19>" + Dim("残り " + Num(gold + (sell ? 1 : -1) * price * n) + " G") + "</size>"; };
        Action<int> ch = d => { int v = Mathf.Clamp(n + d, 1, max); if (v != n) { n = v; Se("cursor"); draw(); } };
        Button(w.transform, "«", 10, 12, bw, bh, () => ch(-10));
        Button(w.transform, "‹", 14 + bw, 12, bw, bh, () => ch(-1));
        Button(w.transform, "›", nw - 14 - bw * 2, 12, bw, bh, () => ch(1));
        Button(w.transform, "»", nw - 10 - bw, 12, bw, bh, () => ch(10));
        Button(w.transform, "決定", nw / 2 - 80, bh + 60, 160, bh, () => { ok = true; done = true; });
        draw();
        int open = Time.frameCount;
        while (!done)
        {
            yield return null;
            if (Time.frameCount == open) continue;
            var mv = WorldInput.MoveRepeat;
            if (mv.x != 0) ch(mv.x); else if (mv.y != 0) ch(mv.y * 10);
            if (WorldInput.ConfirmDown) { ok = true; done = true; }
            else if (WorldInput.CancelDown) { Se("cancel"); done = true; }
        }
        WorldInput.Consume();
        Destroy(stage);
        r.v = ok ? n : 0;
    }

    /// <summary>文字のボタン(TK の小さな button)。</summary>
    public static Button Button(Transform parent, string label, float x, float y, float w, float h, Action onClick, float size = 22)
    {
        var rt = UIStyle.NewRect("Btn_" + label, parent);
        PlaceTL(rt, x, y, w, h);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = UIStyle.PanelSprite; img.type = Image.Type.Sliced; img.color = new Color(0.36f, 0.46f, 0.9f, 0.95f);
        var b = rt.gameObject.AddComponent<Button>();
        b.transition = Selectable.Transition.ColorTint;
        var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;
        b.onClick.AddListener(() => { onClick?.Invoke(); });
        var t = UIStyle.MakeText("Label", rt, label, size, TextAlignmentOptions.Center);
        UIStyle.Stretch(t.rectTransform);
        return b;
    }

    // ---------------- ページ送りキー(TK の PageUp/PageDown・Q/E) ----------------
    /// <summary>このフレームで Q/PageUp(-1)・E/PageDown(+1)・パッドの LB/RB が押されたか。</summary>
    public static int PageDelta()
    {
        int d = 0;
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null)
        {
            if (kb.qKey.wasPressedThisFrame || kb.pageUpKey.wasPressedThisFrame) d -= 1;
            if (kb.eKey.wasPressedThisFrame || kb.pageDownKey.wasPressedThisFrame) d += 1;
        }
        var gp = UnityEngine.InputSystem.Gamepad.current;
        if (gp != null)
        {
            if (gp.leftShoulder.wasPressedThisFrame) d -= 1;
            if (gp.rightShoulder.wasPressedThisFrame) d += 1;
        }
        return d;
    }

    public static int Rint(int a, int b) => b <= a ? a : Mathf.Min(b, Mathf.FloorToInt(a + UnityEngine.Random.value * (b - a + 1)));
    public static string Num(long v) => v.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>新しいステージ(MenuLayer)。シーンが替わったら UIModal.CloseAll で消える。</summary>
    public static RectTransform MenuStage(string name) { var st = Stage(UIRoot.Instance.MenuLayer, name); UIModal.Track(st); return st; }

    /// <summary>TK .help の窓(21px、上下中央)。</summary>
    public static TextMeshProUGUI HelpWin(RectTransform stage, float x, float y, float w, float h, string text = "")
    {
        var win = Win(stage, x, y, w, h, "Help");
        var t = UIStyle.MakeText("Text", win.transform, text, 21, TextAlignmentOptions.Left);
        UIStyle.Stretch(t.rectTransform, 16, 8, 16, 8);
        return t;
    }

    /// <summary>TK goldHTML(右寄せの 所持金 G)。</summary>
    public static TextMeshProUGUI GoldWin(RectTransform stage, float x, float y, float w, float h)
    {
        var win = Win(stage, x, y, w, h, "Gold");
        var t = UIStyle.MakeText("Text", win.transform, "", 26, TextAlignmentOptions.Right);
        UIStyle.Stretch(t.rectTransform, 16, 6, 24, 6);
        SetGold(t);
        return t;
    }
    public static void SetGold(TextMeshProUGUI t) { t.text = Num(DentalRegalia.Battle.PartyStore.Current.Gold) + "  " + Sys("G"); }

    // ---------------- 通知(TK toast) ----------------
    public static void Toast(string text)
    {
        var layer = UIRoot.Instance.OverlayLayer;
        for (int i = layer.childCount - 1; i >= 0; i--) if (layer.GetChild(i).name == "Toast") UnityEngine.Object.Destroy(layer.GetChild(i).gameObject);
        var rt = UIStyle.NewRect("Toast", layer);
        // 地図の 上では 地名・目的・メニューの 下の まん中(TK .toast.tmap)。窓が 開いて いる 時・戦闘は 右上
        bool map = UIRoot.Instance.CurrentScene == GameFlow.WorldScene && !UIModal.AnyOpen, port = UILayout.Portrait;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(map ? 0.5f : 1, 1);
        rt.anchoredPosition = map ? new Vector2(0, -Mathf.Max(port ? UILayout.FullH * 0.16f : 118f, GoalHud.Bottom + 10f)) : new Vector2(-16, -16);
        var bg = rt.gameObject.AddComponent<Image>();
        bg.sprite = UIStyle.PanelSprite; bg.type = Image.Type.Sliced; bg.color = new Color(0.08f, 0.09f, 0.16f, 0.94f); bg.raycastTarget = false;
        var t = UIStyle.MakeText("Text", rt, text, 20, TextAlignmentOptions.Center);
        float maxW = UILayout.FullW * 0.9f - 36f; t.text = DialogueWindow.KeepAll(text);
        var sz = t.GetPreferredValues(t.text, maxW, 1000f); sz.x = Mathf.Min(sz.x + 1f, maxW);
        rt.sizeDelta = new Vector2(sz.x + 36, Mathf.Max(40, sz.y + 16));
        UIStyle.Stretch(t.rectTransform, 18, 6, 18, 6);
        var g = rt.gameObject.AddComponent<CanvasGroup>(); g.blocksRaycasts = false;
        CoreRunner.Run(ToastLife(rt.gameObject, g));
    }

    static IEnumerator ToastLife(GameObject go, CanvasGroup g)
    {
        float t = 0;
        while (t < 1.6f && go != null) { t += Time.unscaledDeltaTime; yield return null; }
        while (t < 2.1f && go != null) { t += Time.unscaledDeltaTime; g.alpha = 1f - (t - 1.6f) / 0.5f; yield return null; }
        if (go != null) UnityEngine.Object.Destroy(go);
    }

    // ---------------- ゲージ(TK gauge) ----------------
    public sealed class Gauge
    {
        public RectTransform rt; TextMeshProUGUI m_val; Image m_fill; bool m_hp;
        public static Gauge Make(Transform parent, string label, bool hp, float x, float y, float w)
        {
            var g = new Gauge { m_hp = hp };
            g.rt = UIStyle.NewRect("Gauge" + label, parent); PlaceTL(g.rt, x, y, w, 32);
            var l = UIStyle.MakeText("L", g.rt, label, 17, TextAlignmentOptions.TopLeft, UIStyle.GaugeLabel); l.fontStyle = FontStyles.Bold;
            PlaceTL(l.rectTransform, 0, 0, 60, 22);
            g.m_val = UIStyle.MakeText("V", g.rt, "", 22, TextAlignmentOptions.TopRight); g.m_val.textWrappingMode = TextWrappingModes.NoWrap;
            g.m_val.rectTransform.anchorMin = new Vector2(1, 1); g.m_val.rectTransform.anchorMax = new Vector2(1, 1); g.m_val.rectTransform.pivot = new Vector2(1, 1);
            g.m_val.rectTransform.anchoredPosition = new Vector2(-2, 3); g.m_val.rectTransform.sizeDelta = new Vector2(w, 28);
            var back = UIStyle.MakeImage("Back", g.rt, UIStyle.WhiteSprite, UIStyle.GaugeBack);
            back.rectTransform.anchorMin = new Vector2(0, 0); back.rectTransform.anchorMax = new Vector2(1, 0); back.rectTransform.pivot = new Vector2(0, 0);
            back.rectTransform.offsetMin = new Vector2(0, 2); back.rectTransform.offsetMax = new Vector2(0, 10);
            g.m_fill = UIStyle.MakeImage("Fill", back.transform, UIStyle.WhiteSprite, hp ? UIStyle.HpColor : UIStyle.MpColor);
            g.m_fill.rectTransform.anchorMin = Vector2.zero; g.m_fill.rectTransform.anchorMax = new Vector2(1, 1); g.m_fill.rectTransform.pivot = new Vector2(0, 0.5f);
            g.m_fill.rectTransform.offsetMin = g.m_fill.rectTransform.offsetMax = Vector2.zero;
            return g;
        }
        public void Set(int v, int max)
        {
            float p = max > 0 ? Mathf.Clamp01(v / (float)max) : 0f;
            m_val.text = v + "<size=68%><color=#c8d0e8>/" + max + "</color></size>";
            m_val.color = m_hp && v <= 0 ? UIStyle.DeadColor : (m_hp && p < 0.25f ? UIStyle.CrisisColor : UIStyle.TextColor);
            m_fill.rectTransform.anchorMax = new Vector2(p, 1);
        }
    }

    // ---------------- 顔 ----------------
    public static Image Face(Transform parent, string key, float x, float y, float size)
    {
        var img = UIStyle.MakeImage("Face", parent, null, Color.white);
        PlaceTL(img.rectTransform, x, y, size, size);
        SetFace(img, key);
        return img;
    }
    public static void SetFace(Image img, string key)
    {
        var sp = UIData.FaceSprite(key);
        img.sprite = sp; img.enabled = sp != null; img.preserveAspect = true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { SoundHandler = null; }
}

/// <summary>ステージを、親(キャンバス)が狭いときだけ縮める(窓を開いたまま画面を回した時など)。</summary>
public class StageFit : MonoBehaviour
{
    RectTransform m_rt, m_parent;
    void Awake() { m_rt = (RectTransform)transform; m_parent = transform.parent as RectTransform; }
    void LateUpdate()
    {
        if (m_parent == null) return;
        var r = m_parent.rect;
        var sz = m_rt.sizeDelta; if (sz.x <= 0 || sz.y <= 0) return;
        float s = Mathf.Min(1f, r.width / sz.x, r.height / sz.y);
        if (s <= 0) return;
        if (!Mathf.Approximately(m_rt.localScale.x, s)) m_rt.localScale = new Vector3(s, s, 1);
    }
}
