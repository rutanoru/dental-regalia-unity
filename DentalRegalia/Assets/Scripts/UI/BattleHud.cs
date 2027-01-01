using System;
using System.Collections;
using System.Collections.Generic;
using DentalRegalia.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>パーティ1人分の表示内容。</summary>
public struct HudMember
{
    public string name, face;
    public int hp, maxHp, mp, maxMp;
    public string status;    // 状態異常などの短い文字(例: "毒" "眠")。null 可
    public HudMember(string name, int hp, int maxHp, int mp, int maxMp, string status = null, string face = null)
    { this.name = name; this.hp = hp; this.maxHp = maxHp; this.mp = mp; this.maxMp = maxMp; this.status = status; this.face = face; }
}

/// <summary>
/// 戦闘UI。TK の battle.js(battleUI)の配置に合わせる:
///   横: 上に ログ窓(最大3行)、左下に コマンド窓、右下に パーティの窓。指で触れる端末では コマンド窓が 右下(大きい升)。
///   縦: 上に 舞台、その下に ログ → パーティ → コマンド →「敵の 様子」、いちばん下に「もどる」。
/// 選ぶ所は すべて コルーチン(yield return Hud.Pick…(…, r)。r.v = 番号、取消は -1)。BattleHudBinder が 使う。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public class BattleHud : MonoBehaviour
{
    public const int MaxLogLines = 3;
    public static BattleHud Current { get; private set; }

    /// <summary>横: 下の窓の高さ。指で触れる端末では 升 3 段が 入る高さ(TK body.tch .bcmd)。</summary>
    public static float BottomH => UILayout.Portrait ? 0 : Mathf.Clamp(UILayout.Hit * 3 + 24, 180, 262);
    /// <summary>縦: 舞台の高さ(816:624 のまま 横幅いっぱい。低い画面では 縮める)。</summary>
    public static float StageH => Mathf.Min(UILayout.FullW * 624f / 816f, UILayout.FullH * 0.42f);

    /// <summary>何かを選ぶのを待っているか。</summary>
    public bool IsChoosing => m_open > 0 || m_allyBox != null || TacticOpen;
    /// <summary>いま開いている一覧(テストの自動入力用)。</summary>
    public MenuList OpenList { get; private set; }

    Canvas m_canvas; CanvasGroup m_group, m_foeCg, m_statCg;
    RectTransform m_root, m_deck, m_log, m_cmd, m_cmdArea, m_status, m_enemy, m_enemyArea, m_skill, m_skillArea, m_help, m_foes, m_back, m_spd;
    TextMeshProUGUI m_logText, m_cmdTitle, m_cmdNote, m_helpText, m_skillHead, m_foeText, m_backText, m_spdText;
    readonly List<string> m_logLines = new List<string>();
    readonly List<MemberView> m_members = new List<MemberView>();
    readonly List<GameObject> m_extra = new List<GameObject>();   // 手引き・札
    int m_active = -1, m_ver = -1, m_open; bool m_cancel;

    Box<int> m_allyBox; Func<int, bool> m_allyFilter; int m_allyCursor, m_allyOpenFrame;

    class MemberView
    {
        public RectTransform rt; public Image highlight, face;
        public TextMeshProUGUI name, status, hpVal, mpVal; public Image hpFill, mpFill;
        public HudMember data; public bool hidden;
        public Image tacBg; public TextMeshProUGUI tacText; public string tac;
    }

    // ================= 作成 =================
    /// <summary>今のシーンに戦闘UIを作る(シーンと一緒に消える)。</summary>
    public static BattleHud Create()
    {
        if (Current != null) return Current;
        var canvas = UIStyle.CreateCanvas("BattleHud", 50); UILayout.Attach(canvas);
        var hud = canvas.gameObject.AddComponent<BattleHud>();
        hud.m_canvas = canvas; hud.Build();
        Current = hud; return hud;
    }
    void OnDestroy() { if (Current == this) Current = null; }

    RectTransform Win(string n) { var w = UIStyle.MakeWindow(n, m_root); w.gameObject.SetActive(false); return w.rectTransform; }

    void Build()
    {
        // 縦: 舞台の 下の 地(カメラが 描かない 所を 塞ぐ)。窓を 隠しても 残す
        var deck = UIStyle.MakeImage("Deck", m_canvas.transform, UIStyle.WhiteSprite, new Color32(8, 12, 32, 255)); m_deck = deck.rectTransform;
        m_root = UIStyle.NewRect("Windows", m_canvas.transform); UIStyle.Stretch(m_root); m_group = m_root.gameObject.AddComponent<CanvasGroup>();

        m_log = Win("Log"); m_logText = UIStyle.MakeText("Text", m_log, "", 24); m_logText.lineSpacing = 6; UIStyle.Stretch(m_logText.rectTransform, 20, 10, 20, 10);
        m_status = Win("Status"); m_statCg = m_status.gameObject.AddComponent<CanvasGroup>(); m_status.gameObject.SetActive(true);

        m_foes = Win("Foes"); m_foeCg = m_foes.gameObject.AddComponent<CanvasGroup>(); m_foeText = UIStyle.MakeText("Text", m_foes, "", 18); m_foeText.lineSpacing = 8; UIStyle.Stretch(m_foeText.rectTransform, 16, 10, 16, 10);

        m_cmd = Win("Command");
        m_cmdTitle = UIStyle.MakeText("Actor", m_cmd, "", 22, TextAlignmentOptions.TopLeft, UIStyle.TitleColor); m_cmdTitle.textWrappingMode = TextWrappingModes.NoWrap; Band(m_cmdTitle.rectTransform, 9, 30, 18, 14);
        m_cmdNote = UIStyle.MakeText("Note", m_cmd, "", 20, TextAlignmentOptions.TopLeft); m_cmdNote.lineSpacing = 12; UIStyle.Stretch(m_cmdNote.rectTransform, 20, 12, 14, 50);
        m_cmdArea = UIStyle.NewRect("Area", m_cmd);

        m_enemy = Win("EnemySelect"); m_enemyArea = UIStyle.NewRect("Area", m_enemy);
        m_skill = Win("List"); m_skillArea = UIStyle.NewRect("Area", m_skill);
        m_skillHead = UIStyle.MakeText("Head", m_skill, "", 22, TextAlignmentOptions.TopLeft, UIStyle.TitleColor); Band(m_skillHead.rectTransform, 9, 30, 18, 18);
        m_help = Win("Help"); m_helpText = UIStyle.MakeText("Text", m_help, "", 21, TextAlignmentOptions.Left); UIStyle.Stretch(m_helpText.rectTransform, 20, 6, 20, 8);

        // 速さ(TK #btnSpd)
        var sp = UIStyle.MakeImage("Speed", m_root, UIStyle.SelectSprite, new Color(10 / 255f, 20 / 255f, 60 / 255f, 0.78f)); sp.type = Image.Type.Sliced; sp.raycastTarget = true; m_spd = sp.rectTransform;
        m_spdText = UIStyle.MakeText("Label", m_spd, "", 17, TextAlignmentOptions.Center); m_spdText.fontStyle = FontStyles.Bold; UIStyle.Stretch(m_spdText.rectTransform);
        Press.Add(sp.gameObject, () => { BattleView.Speed = BattleView.Speed == 1 ? 2 : BattleView.Speed == 2 ? 4 : 1; Sfx.Play("cursor"); PaintSpeed(); }); PaintSpeed();

        // もどる(縦は いちばん下の 帯、横は 右上の ×。指で触れる端末と 縦だけ)
        var bk = UIStyle.MakeImage("Back", m_root, UIStyle.SelectSprite, new Color(36 / 255f, 48 / 255f, 110 / 255f, 0.95f)); bk.type = Image.Type.Sliced; bk.raycastTarget = true; m_back = bk.rectTransform;
        m_backText = UIStyle.MakeText("Label", m_back, "もどる", 24, TextAlignmentOptions.Center); m_backText.fontStyle = FontStyles.Bold; UIStyle.Stretch(m_backText.rectTransform);
        Press.Add(bk.gameObject, WorldInput.PressPadCancel); m_back.gameObject.SetActive(false);
        Arrange();
    }
    void PaintSpeed() { m_spdText.text = "速さ " + (BattleView.Speed == 4 ? "▶▶▶" : BattleView.Speed == 2 ? "▶▶" : "▶"); }

    // ---------------- 置き方 ----------------
    const float LogH = 128f, HelpH = 72f, PortLog = 104f, PortStat = 156f;
    /// <summary>顔の 濃さ。TK は .42 だが、線形の 色空間では 同じ 値だと 濃く 出て 数字に かぶる</summary>
    const float FaceA = 0.26f;
    static bool Port => UILayout.Portrait;
    static float CmdW => UILayout.Touch ? Mathf.Clamp(UILayout.FullW * 0.3f, 300, 380) : 300;
    static float CmdRow => Port ? Mathf.Max(54, UILayout.Hit) : UILayout.Touch ? Mathf.Max(40, UILayout.Hit) : 41;
    static float PortCmdTop => StageH + PortLog + PortStat + 12;
    static float PortCmdH => 40 + CmdRow * 3 + 14;

    /// <summary>上から y、高さ h の 横いっぱいの 帯</summary>
    static void Top(RectTransform rt, float y, float h, float l = 4, float r = 4) => Band(rt, y, h, l, r);
    static void Bottom(RectTransform rt, float y, float h, float l, float r)
    { rt.anchorMin = Vector2.zero; rt.anchorMax = new Vector2(1, 0); rt.pivot = new Vector2(0.5f, 0); rt.offsetMin = new Vector2(l, y); rt.offsetMax = new Vector2(-r, y + h); }
    static void Between(RectTransform rt, float top, float bottom, float l, float r) => UIStyle.Stretch(rt, l, bottom, r, top);

    void Arrange()
    {
        m_ver = UILayout.Version; float W = UILayout.FullW, bot = 4 + UILayout.BackBar;
        m_deck.gameObject.SetActive(Port);
        if (Port)
        {
            Between(m_deck, StageH, 0, 0, 0);
            Top(m_status, StageH + PortLog + 8, PortStat); Top(m_cmd, PortCmdTop, PortCmdH); Between(m_foes, PortCmdTop + PortCmdH + 4, bot, 4, 4);
            Between(m_enemy, PortCmdTop, bot, 4, 4); Top(m_help, StageH + 4, PortLog); Between(m_skill, PortCmdTop, bot, 4, 4);
            UIStyle.Place(m_spd, new Vector2(1, 1), new Vector2(-8, -(StageH - 8 - Mathf.Max(36, UILayout.Hit))), new Vector2(104, Mathf.Max(36, UILayout.Hit)));
            Bottom(m_back, 7, UILayout.BackBar - 14, 8, 8);
        }
        else
        {
            float H = BottomH, cw = CmdW; bool right = UILayout.Touch;
            Bottom(m_status, 6, H, right ? 6 : cw, right ? cw : 6);
            UIStyle.Place(m_cmd, new Vector2(right ? 1 : 0, 0), new Vector2(right ? -6 : 6, 6), new Vector2(cw - 10, H));
            Bottom(m_enemy, 6, H, 6, 6);   // TK bsub2:下いっぱい(ステータス窓を おおう)
            Top(m_help, 6, HelpH, 6, 6); Between(m_skill, 6 + HelpH + 4, right ? 6 : H + 10, 6, 6);
            float b = Mathf.Max(50, UILayout.Hit); UIStyle.Place(m_back, new Vector2(1, 1), new Vector2(-8, -8), new Vector2(b, b));
            UIStyle.Place(m_spd, new Vector2(1, 0), new Vector2(-8, H + 12), new Vector2(104, Mathf.Max(36, UILayout.Hit)));
        }
        m_backText.text = Port ? "もどる" : "×"; m_backText.fontSize = Port ? 24 : 30;
        m_logText.fontSize = Port ? 20 : 24; m_logText.lineSpacing = Port ? 0 : 6; m_helpText.fontSize = Port ? 19 : 21;
        if (!Port) m_foes.gameObject.SetActive(false);
        FitLog();
        var old = new List<HudMember>(); var tac = new List<string>(); foreach (var m in m_members) { old.Add(m.data); tac.Add(m.tac); }
        bool hid = m_members.Count > 0 && m_members[0].hidden;
        if (old.Count > 0) { SetParty(old); for (int i = 0; i < tac.Count; i++) SetTacBadge(i, tac[i]); SetHpHidden(hid); }
    }

    static void Band(RectTransform rt, float top, float h, float left, float right)
    {
        rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1);
        rt.offsetMin = new Vector2(left, -top - h); rt.offsetMax = new Vector2(-right, -top);
    }

    // ================= パーティ表示 =================
    public void SetParty(IList<HudMember> party)
    {
        foreach (var m in m_members) Destroy(m.rt.gameObject);
        m_members.Clear();
        int n = party == null ? 0 : party.Count;
        for (int i = 0; i < n; i++) m_members.Add(MakeMember(i, n));
        for (int i = 0; i < n; i++) SetMember(i, party[i]);
        PaintMembers();
    }

    public void SetMember(int index, HudMember m)
    {
        if (index < 0 || index >= m_members.Count) return;
        var v = m_members[index];
        if (v.data.face != m.face || v.face.sprite == null) { var sp = string.IsNullOrEmpty(m.face) ? null : UIData.FaceSprite(m.face); v.face.sprite = sp; v.face.enabled = sp != null; }
        v.data = m;
        bool dead = m.hp <= 0, crisis = !dead && m.maxHp > 0 && m.hp * 4 <= m.maxHp;
        v.name.text = m.name ?? ""; v.name.color = dead ? UIStyle.DeadColor : UIStyle.TextColor;
        v.status.text = m.status ?? "";
        v.hpVal.text = v.hidden ? "???" : m.hp.ToString();
        v.hpVal.color = v.hidden ? UIStyle.TextColor : dead ? UIStyle.DeadColor : crisis ? UIStyle.CrisisColor : UIStyle.TextColor;
        v.mpVal.text = m.mp.ToString();
        v.hpFill.fillAmount = v.hidden || m.maxHp <= 0 ? 0 : Mathf.Clamp01(m.hp / (float)m.maxHp);
        v.mpFill.fillAmount = m.maxMp > 0 ? Mathf.Clamp01(m.mp / (float)m.maxMp) : 0;
        v.face.color = dead ? new Color(0.5f, 0.4f, 0.45f, FaceA * 0.8f) : new Color(1, 1, 1, FaceA);
    }

    /// <summary>痺れて 傷が わからない 間(HP ???)。</summary>
    public void SetHpHidden(bool on) { for (int i = 0; i < m_members.Count; i++) if (m_members[i].hidden != on) { m_members[i].hidden = on; SetMember(i, m_members[i].data); } }

    /// <summary>コマンドを選んでいる人の列を明るくする(-1 で消す)。</summary>
    public void SetActiveMember(int index) { m_active = index; PaintMembers(); }

    MemberView MakeMember(int i, int n)
    {
        var rt = UIStyle.NewRect("Member" + i, m_status);
        float w = 1f / Mathf.Max(1, n), H = Port ? PortStat : BottomH;
        rt.anchorMin = new Vector2(i * w, 0); rt.anchorMax = new Vector2((i + 1) * w, 1);
        rt.offsetMin = new Vector2(i == 0 ? 8 : 3, 8); rt.offsetMax = new Vector2(i == n - 1 ? -8 : -3, -8);
        var v = new MemberView { rt = rt, data = default };
        v.face = UIStyle.MakeImage("Face", rt, null, new Color(1, 1, 1, FaceA)); v.face.preserveAspect = true; v.face.enabled = false;
        float fs = Mathf.Min(112, H - 24); UIStyle.Place(v.face.rectTransform, new Vector2(1, 1), new Vector2(0, -4), new Vector2(fs, fs));
        v.highlight = UIStyle.MakeImage("Hi", rt, UIStyle.SelectSprite, Color.white); v.highlight.type = Image.Type.Sliced; v.highlight.raycastTarget = true; UIStyle.Stretch(v.highlight.rectTransform);
        int k = i; Click.Add(v.highlight.gameObject, () => OnMemberClicked(k));

        v.name = UIStyle.MakeText("Name", rt, "", Port ? 20 : 22);
        v.name.textWrappingMode = TextWrappingModes.NoWrap; v.name.enableAutoSizing = true; v.name.fontSizeMin = 13; v.name.fontSizeMax = Port ? 20 : 22;
        Band(v.name.rectTransform, 4, 32, 8, 6);
        v.status = UIStyle.MakeText("Status", rt, "", 16, TextAlignmentOptions.TopRight, UIStyle.CrisisColor);
        v.status.textWrappingMode = TextWrappingModes.NoWrap; v.status.enableAutoSizing = true; v.status.fontSizeMin = 11; v.status.fontSizeMax = 16;
        float g0 = Port ? 56 : Mathf.Max(64, H - 116), step = Port ? 40 : 46;
        Band(v.status.rectTransform, g0 - 24, 22, 6, 6);
        MakeGauge(rt, "HP", g0, UIStyle.HpColor, out v.hpVal, out v.hpFill);
        MakeGauge(rt, "MP", g0 + step, UIStyle.MpColor, out v.mpVal, out v.mpFill);
        return v;
    }

    static void MakeGauge(RectTransform parent, string label, float top, Color col, out TextMeshProUGUI val, out Image fill)
    {
        var g = UIStyle.NewRect(label, parent); Band(g, top, 40, 8, 8);
        var l = UIStyle.MakeText("Label", g, label, 16, TextAlignmentOptions.TopLeft, UIStyle.GaugeLabel);
        l.fontStyle = FontStyles.Bold; Band(l.rectTransform, 2, 20, 0, 0);
        val = UIStyle.MakeText("Value", g, "", 22, TextAlignmentOptions.TopRight);
        val.textWrappingMode = TextWrappingModes.NoWrap; Band(val.rectTransform, -4, 28, 0, 2);
        var back = UIStyle.MakeImage("Back", g, UIStyle.WhiteSprite, UIStyle.GaugeBack);
        Band(back.rectTransform, 27, 8, 0, 0);
        fill = UIStyle.MakeImage("Fill", back.transform, UIStyle.WhiteSprite, col);
        fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal; fill.fillOrigin = 0;
        UIStyle.Stretch(fill.rectTransform, 1, 1, 1, 1);
    }

    void PaintMembers()
    {
        float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / 1.1f);
        for (int i = 0; i < m_members.Count; i++)
        {
            var h = m_members[i].highlight;
            if (m_allyBox != null && i == m_allyCursor) h.color = new Color(1f, 0.9f, 0.55f, pulse);
            else if (i == m_active) h.color = new Color(1f, 1f, 1f, 0.45f);
            else h.color = new Color(1, 1, 1, 0);
        }
    }

    /// <summary>ステータス窓の 各人の 右下の 作戦バッジ(TK .btac)。空なら 消す。</summary>
    public void SetTacBadge(int index, string text)
    {
        if (index < 0 || index >= m_members.Count) return;
        var v = m_members[index]; v.tac = text;
        bool on = !string.IsNullOrEmpty(text);
        if (v.tacBg == null)
        {
            if (!on) return;
            v.tacBg = UIStyle.MakeImage("Tac", v.rt, UIStyle.WhiteSprite, new Color32(20, 34, 90, 217));   // rgba(20,34,90,.85)
            var ol = v.tacBg.gameObject.AddComponent<Outline>(); ol.effectColor = new Color(1, 1, 1, 0.35f); ol.effectDistance = new Vector2(1, -1);
            UIStyle.Place(v.tacBg.rectTransform, new Vector2(1, 0), new Vector2(-4, 1), new Vector2(40, 18));
            v.tacText = UIStyle.MakeText("Text", v.tacBg.transform, "", 13, TextAlignmentOptions.Center, new Color32(0xff, 0xe9, 0xa8, 0xff));
            v.tacText.textWrappingMode = TextWrappingModes.NoWrap; UIStyle.Stretch(v.tacText.rectTransform);
        }
        v.tacBg.gameObject.SetActive(on);
        if (on) { v.tacText.text = text; v.tacBg.rectTransform.sizeDelta = new Vector2(v.tacText.GetPreferredValues(text).x + 10, 18); }   // padding 0 5px、13px×1.3
    }

    // ================= ログ =================
    public void Log(string line)
    {
        m_logLines.Add(line ?? "");
        while (m_logLines.Count > MaxLogLines) m_logLines.RemoveAt(0);
        m_logText.text = string.Join("\n", m_logLines);
        if (!m_skill.gameObject.activeSelf) m_log.gameObject.SetActive(true);
        FitLog();
    }
    // 文の行数に 合わせて 高さを 変える(縦は いつも 同じ 高さ。はみ出す ときは 字を 縮める)
    void FitLog()
    {
        // 横画面では 味方の 立つ 右側を 空ける(3行に なると 一番上の 味方の 頭が 隠れる)。入りきらない 長い 文の ときだけ 幅 いっぱい
        float max = Port ? PortLog : LogH, right = Port ? 4 : UILayout.FullW * 0.37f, size = Port ? 20 : 24, h = Fit(right);
        if (!Port && h > max) { right = 6; h = Fit(right); }
        for (int k = 0; k < 5 && h > max; k++) { size -= 1.5f; h = Fit(right); }
        if (Port) Top(m_log, StageH + 4, PortLog); else Top(m_log, 6, Mathf.Clamp(h, 56, max), 6, right);
        float Fit(float r) { m_logText.fontSize = size; return Mathf.Ceil(m_logText.GetPreferredValues(m_logText.text, UILayout.FullW - (Port ? 4 : 6) - r - 40, 0).y) + 20; }
    }
    public void ClearLog() { m_logLines.Clear(); m_logText.text = ""; if (!Port) m_log.gameObject.SetActive(false); }

    /// <summary>縦だけ:「敵の 様子」(弱点・状態・控え)。入りきらない ときは 出さない(TK nakama.js .bxi)。</summary>
    public void SetFoes(string rich)
    {
        if (rich != null && m_logText.text.Length == 0) m_log.gameObject.SetActive(false);   // 命令を 待つ 間、空の ログ窓は 出さない
        if (!Port || string.IsNullOrEmpty(rich)) { m_foes.gameObject.SetActive(false); return; }
        // 数が 多い ときは 字を 縮めて 入れ、それでも だめなら 出さない
        m_foes.gameObject.SetActive(true); m_foeText.text = rich; float room = UILayout.FullH - (PortCmdTop + PortCmdH + 4) - 4 - UILayout.BackBar - 18, h = 0;
        for (m_foeText.fontSize = 18; m_foeText.fontSize >= 13; m_foeText.fontSize -= 1) { m_foeText.ForceMeshUpdate(true); h = m_foeText.textBounds.size.y; if (h <= room) break; }
        if (h > room) m_foes.gameObject.SetActive(false);
    }

    // ================= 選ぶ =================
    IEnumerator Pick(RectTransform win, RectTransform area, Func<MenuList> make, IList<MenuEntry> items, Box<int> r, bool cancel, int start, Action<int> onSel, bool tapOnce)
    {
        win.gameObject.SetActive(true); m_open++; m_cancel = cancel; int at = start; MenuList list = null;
        try
        {
            while (true)
            {
                Clear(area); list = OpenList = make(); list.SetItems(items);
                int v = m_ver, res = -2; list.Open(x => res = x, cancel, at, onSel, tapOnce);
                while (res == -2 && v == m_ver) yield return null;
                if (res != -2) { r.v = res; break; }
                at = list.Cursor; list.Close();   // 画面を 回した:同じ 所から 並べなおす
            }
        }
        finally { m_open--; m_cancel = false; OpenList = null; if (list != null) list.Close(); win.gameObject.SetActive(false); }
    }
    static void Clear(RectTransform a) { for (int i = a.childCount - 1; i >= 0; i--) { a.GetChild(i).gameObject.SetActive(false); Destroy(a.GetChild(i).gameObject); } }

    /// <summary>命令の窓。title は 名前(パーティ全体の ときは 空)。</summary>
    public IEnumerator PickCommand(string title, IList<MenuEntry> items, Box<int> r, bool cancel, int start)
    {
        return Pick(m_cmd, m_cmdArea, () =>
        {
            bool big = UILayout.Touch && !Port, hasT = !string.IsNullOrEmpty(title) && !big;
            m_cmdTitle.text = hasT ? title : ""; m_cmdNote.text = "";
            UIStyle.Stretch(m_cmdArea, 10, 8, 10, hasT ? 42 : 10);
            var l = MenuList.Create(m_cmdArea, 2, CmdRow, Port ? 24 : 22, true); l.Boxed = l.Center = Port || UILayout.Touch; return l;
        }, items, r, cancel, start, null, true);
    }

    /// <summary>敵か 群れを 選ぶ。右に 弱点と 状態。絵を 直に 押しても よい(PointEnemy)。</summary>
    public IEnumerator PickEnemy(IList<MenuEntry> items, Box<int> r, int start, Action<int> onSel)
    {
        yield return Pick(m_enemy, m_enemyArea, () =>
        {
            UIStyle.Stretch(m_enemyArea, 12, 10, 12, 10);
            var l = MenuList.Create(m_enemyArea, items.Count < 2 || (Port && items.Count < 5) ? 1 : 2, Port ? Mathf.Max(52, UILayout.Hit) : 39, 21); l.Boxed = Port || UILayout.Touch; return l;
        }, items, r, true, start, onSel, true);
    }
    /// <summary>敵の絵がタップされたとき。1回目はカーソル、同じ敵をもう一度で決定。</summary>
    public void PointEnemy(int index) { if (m_enemy.gameObject.activeSelf && OpenList != null) OpenList.Point(index); }
    public bool PickingEnemy => m_enemy.gameObject.activeSelf && OpenList != null;

    /// <summary>魔法・特技・道具・入れ替えの 一覧(中段)と 説明窓(上)。</summary>
    public IEnumerator PickList(IList<MenuEntry> items, Box<int> r, int cols, string head = null, int start = 0, string empty = "つかえるものが ない", int portCols = 1)
    {
        m_log.gameObject.SetActive(false); m_help.gameObject.SetActive(true); m_helpText.text = "";
        try
        {
            yield return Pick(m_skill, m_skillArea, () =>
            {
                m_skillHead.text = head ?? ""; UIStyle.Stretch(m_skillArea, 14, 12, 14, string.IsNullOrEmpty(head) ? 12 : 44);
                var l = MenuList.Create(m_skillArea, Port ? portCols : cols, 40, Port && portCols > 1 ? 19 : 22); if (Port && portCols > 1) l.RightMin = 0; l.EmptyText = empty; return l;
            }, items, r, true, start, j => m_helpText.text = (j >= 0 && j < items.Count ? items[j].help : null) ?? "", false);
        }
        finally { m_help.gameObject.SetActive(false); }
    }

    /// <summary>味方を1人選ぶ。canPick で最初の位置を決め、選べない人は飛ばす。取消は -1。</summary>
    public IEnumerator PickAlly(Box<int> r, Func<int, bool> canPick)
    {
        if (m_members.Count == 0) { r.v = -1; yield break; }
        m_allyFilter = canPick; m_allyCursor = 0;
        for (int i = 0; i < m_members.Count; i++) if (canPick == null || canPick(i)) { m_allyCursor = i; break; }
        var box = m_allyBox = new Box<int>(-2); m_allyOpenFrame = Time.frameCount; m_cancel = true; PaintMembers();
        try { while (box.v == -2) yield return null; r.v = box.v; }
        finally { m_allyBox = null; m_allyFilter = null; m_cancel = false; PaintMembers(); }
    }
    void FinishAlly(int i) { if (m_allyBox == null) return; Sfx.Play(i < 0 ? "cancel" : "ok"); m_allyBox.v = i; WorldInput.Consume(); }
    void OnMemberClicked(int i)
    {
        if (m_allyBox == null || Time.frameCount == m_allyOpenFrame || (m_allyFilter != null && !m_allyFilter(i))) return;
        if (i == m_allyCursor) FinishAlly(i); else { m_allyCursor = i; Sfx.Play("cursor"); PaintMembers(); }
    }

    // ================= 作戦(TK tacticScene(true)) =================
    public bool TacticOpen { get; private set; }
    /// <summary>戦闘中の 作戦画面: 上に 説明窓、中段に 一覧(ステータス窓は 隠さない)。</summary>
    public IEnumerator Tactics(BattleParty party, IList<PartyMember> ms, Action changed)
    {
        m_log.gameObject.SetActive(false);
        var help = UIStyle.MakeWindow("TacHelp", m_root).rectTransform; var list = UIStyle.MakeWindow("TacList", m_root).rectTransform;
        if (Port) { Top(help, StageH + 4, PortLog); Between(list, PortCmdTop, 4 + UILayout.BackBar, 4, 4); }
        else { Top(help, 6, HelpH + 24, 6, 6); Between(list, 6 + HelpH + 28, UILayout.Touch ? 6 : BottomH + 10, 6, 6); }
        TacticOpen = true; m_cancel = true; m_back.SetAsLastSibling();
        try { yield return TacticScene.Run(party, ms, help, list, changed); }
        finally { if (help) Destroy(help.gameObject); if (list) Destroy(list.gameObject); TacticOpen = false; m_cancel = false; }
    }

    // ================= おまかせの 間(TK autoHold) =================
    /// <summary>「作戦に おまかせ / ボタンで 手を 止める」。sec の 間に 決定・取消・画面を 押したら r=true。</summary>
    public IEnumerator AutoHold(float sec, Box<bool> r)
    {
        r.v = false; Clear(m_cmdArea); m_cmdTitle.text = "作戦に おまかせ"; m_cmdNote.text = "ボタンで\n手を 止める"; m_cmd.gameObject.SetActive(true);
        int f = Time.frameCount; float t = 0;
        while (t < sec)
        {
            yield return null; t += Time.unscaledDeltaTime * BattleView.Rate;
            if (Time.frameCount <= f + 1) continue;
            if (WorldInput.ConfirmDown || WorldInput.CancelDown || PressedStage()) { Sfx.Play("ok"); WorldInput.Consume(); r.v = true; break; }
        }
        m_cmd.gameObject.SetActive(false); m_cmdNote.text = "";
    }
    /// <summary>「速さ」の ボタン以外を 押したか</summary>
    bool PressedStage()
    {
        var p = Pointer.current; if (p == null || !p.press.wasPressedThisFrame) return false;
        return !RectTransformUtility.RectangleContainsScreenPoint(m_spd, p.position.ReadValue(), null);
    }

    // ================= 手引き(TK tipShow) =================
    public IEnumerator Tip(string title, string body, string lead = null)
    {
        m_log.gameObject.SetActive(false);
        var w = UIStyle.MakeWindow("Tip", m_root).rectTransform; w.GetComponent<Image>().raycastTarget = true; m_extra.Add(w.gameObject);
        var hd = UIStyle.MakeText("Title", w, "戦いの 手引き:" + title, 22, TextAlignmentOptions.TopLeft, UIStyle.TitleColor);
        var tx = UIStyle.MakeText("Body", w, (string.IsNullOrEmpty(lead) ? "" : UIKit.Sys(lead) + "\n") + body, Port ? 19 : 21); tx.lineSpacing = 12;
        var area = UIStyle.NewRect("Area", w); m_open++; int v = -1; bool done = false; MenuList list = null;
        try
        {
            while (!done)
            {
                if (v != m_ver)
                {
                    v = m_ver; float W = Port ? UILayout.FullW - 8 : Mathf.Min(816, UILayout.FullW - 12), row = Mathf.Max(42, UILayout.Hit), h = Mathf.Ceil(tx.GetPreferredValues(tx.text, W - 48, 0).y);
                    UIStyle.Place(w, new Vector2(0.5f, 1), new Vector2(0, -6), new Vector2(W, h + row + 74));
                    Band(hd.rectTransform, 12, 30, 20, 20); Band(tx.rectTransform, 46, h, 24, 24); Band(area, 54 + h, row, 24, 24);
                    Clear(area); list = MenuList.Create(area, 1, row, 22, true); list.Boxed = Port || UILayout.Touch; list.Center = list.Boxed; list.SetItems(new[] { new MenuEntry("わかった") }); list.Open(_ => done = true, true);
                    OpenList = list;
                }
                yield return null;
            }
        }
        finally { m_open--; OpenList = null; m_extra.Remove(w.gameObject); if (w) Destroy(w.gameObject); }
    }

    // ================= レベルアップの 札(TK levelCard) =================
    static readonly string[] CardLabels = { "最大HP", "最大MP", "攻撃力", "防御力", "魔力", "魔法防御", "敏捷性" };
    public IEnumerator LevelCard(LevelCard c, string name, string face, bool auto)
    {
        m_log.gameObject.SetActive(false);
        var w = UIStyle.MakeWindow("LevelCard", m_root).rectTransform; m_extra.Add(w.gameObject); var img = w.GetComponent<Image>(); img.raycastTarget = true;
        bool tap = false; Click.Add(w.gameObject, () => tap = true);
        float W = Port ? UILayout.FullW - 8 : 540, y = 14;
        UIKit.Face(w, face, 16, y, 88);
        UIKit.Text(w, UIKit.Esc(name), 24, 118, y, W - 134, 32); UIKit.Text(w, $"レベル <b>{c.LvFrom}</b> {UIKit.Sys("→")} <b>{UIKit.Up(c.LvTo.ToString())}</b>", 22, 118, y + 32, W - 134, 30);
        UIKit.Text(w, UIKit.Dim("HPと MPが すこし もどった"), 17, 118, y + 62, W - 134, 26); y += 98;
        float cw = (W - 40) / 2;
        for (int i = 0; i < BattleSystem.CardStats.Length; i++)
        {
            string k = BattleSystem.CardStats[i]; int a = c.After[k], d = a - c.Before[k]; float x = 20 + (i % 2) * cw, yy = y + i / 2 * 30;
            UIKit.Text(w, UIKit.Sys(CardLabels[i]), 19, x, yy, cw * 0.5f, 28); UIKit.Text(w, $"<b>{a}</b>", 21, x + cw * 0.42f, yy, cw * 0.25f, 28, TextAlignmentOptions.TopRight);
            if (d > 0) UIKit.Text(w, UIKit.Up("+" + d), 18, x + cw * 0.70f, yy + 1, cw * 0.28f, 28);
        }
        y += 4 * 30 + 6;
        foreach (var s in c.Learned)
        {
            string t = $"<b><color=#ffe9a0>{UIKit.Esc(s.Name)}</color></b> を おぼえた!<size=80%>  {UIKit.Esc(s.Desc ?? "")}{(s.Mp != null ? $"(MP {s.Mp})" : "")}</size>";
            var tx = UIKit.Text(w, t, 20, 20, y, W - 40, 30); float h = Mathf.Ceil(tx.GetPreferredValues(t, W - 40, 0).y); tx.rectTransform.sizeDelta = new Vector2(W - 40, h); y += h + 6;
        }
        UIKit.Text(w, "▼", 18, 0, y - 2, W, 24, TextAlignmentOptions.Center); y += 28;
        if (Port) UIStyle.Place(w, new Vector2(0.5f, 1), new Vector2(0, -Mathf.Min(PortCmdTop, Mathf.Max(4, UILayout.FullH - y - 8))), new Vector2(W, y)); else UIStyle.Place(w, new Vector2(0, 1), new Vector2(14, -34), new Vector2(W, y));
        Sfx.Play("lvl"); m_open++; float t0 = 0; int f0 = Time.frameCount;
        try
        {
            while (true)
            {
                yield return null; t0 += Time.unscaledDeltaTime;
                if (Time.frameCount > f0 + 1 && t0 > 0.18f && (tap || WorldInput.ConfirmDown || WorldInput.CancelDown)) { Sfx.Play("cursor"); break; }
                tap = false;
                // 全員 オートの ときは 読める 時間だけ 出して 進む。早送り中は すぐ
                if ((BattleView.FastForward && t0 > 0.35f) || (auto && t0 > 3.2f + c.Learned.Count * 1.5f)) break;
            }
        }
        finally { m_open--; WorldInput.Consume(); m_extra.Remove(w.gameObject); if (w) Destroy(w.gameObject); }
    }

    /// <summary>入力待ちを全部やめ、選択窓を閉じる(待っていた コルーチンは 呼ぶ側が 止める)。</summary>
    public void CancelAllChoices()
    {
        foreach (var w in new[] { m_cmd, m_enemy, m_skill, m_help }) w.gameObject.SetActive(false);
        Clear(m_cmdArea); Clear(m_enemyArea); Clear(m_skillArea); m_cmdNote.text = "";
        foreach (var g in m_extra) if (g) Destroy(g); m_extra.Clear();
        foreach (var n in new[] { "TacHelp", "TacList" }) { var t = m_root.Find(n); if (t != null) Destroy(t.gameObject); }
        m_open = 0; m_cancel = false; OpenList = null; TacticOpen = false; m_allyBox = null; m_allyFilter = null;
        PaintMembers();
    }

    /// <summary>窓を 全部 隠す/出す(会話の 間)。縦の 地は 残す。</summary>
    bool m_visible = true;
    public void SetVisible(bool on) { m_visible = on; m_group.alpha = on ? 1 : 0; m_group.blocksRaycasts = on; }

    void Update()
    {
        if (m_ver != UILayout.Version) Arrange();
        bool back = m_cancel && (Port || UILayout.Touch); if (m_back.gameObject.activeSelf != back) { m_back.gameObject.SetActive(back); m_back.SetAsLastSibling(); }
        m_foeCg.alpha = m_skill.gameObject.activeSelf || m_enemy.gameObject.activeSelf || TacticOpen ? 0 : 1;   // 上に 窓が 重なる 間は 隠す
        m_statCg.alpha = !Port && (m_enemy.gameObject.activeSelf || UILayout.Touch && (m_skill.gameObject.activeSelf || TacticOpen)) ? 0 : 1;
        // 問いの 間は 窓を すべて 隠す(TK は 問いの 窓が 全面を おおう。横長では 端から はみ出して 見えるため)
        bool quiz = BattleView.Current != null && BattleView.Current.Quiz != null && BattleView.Current.Quiz.IsOpen; m_group.alpha = m_visible && !quiz ? 1 : 0;
        bool spd = !m_skill.gameObject.activeSelf && !TacticOpen; if (m_spd.gameObject.activeSelf != spd) m_spd.gameObject.SetActive(spd);
        if (m_allyBox != null && Time.frameCount != m_allyOpenFrame)
        {
            var mv = WorldInput.MoveRepeat;
            int step = mv.x != 0 ? mv.x : -mv.y;
            if (step != 0)
            {
                int n = m_members.Count, c = m_allyCursor;
                for (int k = 0; k < n; k++) { c = (c + step + n) % n; if (m_allyFilter == null || m_allyFilter(c)) break; }
                if (c != m_allyCursor) Sfx.Play("cursor"); m_allyCursor = c;
            }
            if (WorldInput.ConfirmDown) { if (m_allyFilter == null || m_allyFilter(m_allyCursor)) FinishAlly(m_allyCursor); else Sfx.Play("buzzer"); }
            else if (WorldInput.CancelDown) FinishAlly(-1);
        }
        PaintMembers();
    }

    class Click : MonoBehaviour, IPointerClickHandler
    {
        Action a; public static void Add(GameObject g, Action a) { g.AddComponent<Click>().a = a; }
        public void OnPointerClick(PointerEventData e) => a?.Invoke();
    }
    class Press : MonoBehaviour, IPointerDownHandler
    {
        Action a; public static void Add(GameObject g, Action a) { g.AddComponent<Press>().a = a; }
        public void OnPointerDown(PointerEventData e) => a?.Invoke();
    }
}
