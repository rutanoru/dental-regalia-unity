using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>戦闘コマンド(BattleHud.ChooseCommand の結果。DentalRegalia.Battle.BattleCommand と別物)。並びは窓の表示順。</summary>
public enum HudCommand { Attack = 0, Spell = 1, Skill = 2, Item = 3, Defend = 4, Escape = 5 }

/// <summary>パーティ1人分の表示内容。</summary>
public struct HudMember
{
    public string name;
    public int hp, maxHp, mp, maxMp;
    public string status;    // 状態異常などの短い文字(例: "毒" "眠")。null 可
    public HudMember(string name, int hp, int maxHp, int mp, int maxMp, string status = null)
    { this.name = name; this.hp = hp; this.maxHp = maxHp; this.mp = mp; this.maxMp = maxMp; this.status = status; }
}

/// <summary>
/// 戦闘UI。TK の battle.js の配置に合わせる:
///   上: ログ窓(最大3行) / 左下: コマンド窓 / 右下: パーティの HP・MP 窓 /
///   敵選択はコマンド窓の位置、じゅもん・とくぎ・どうぐの一覧は中段(上に説明窓)。
/// バトル担当は BattleHud.Create() で作り、メソッドを直接呼ぶか、BattleView のイベントを BattleHudBinder で結ぶ。
/// 選択系はすべてコールバックで結果を返す(-1 = 取消)。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public class BattleHud : MonoBehaviour
{
    public static readonly string[] CommandLabels = { "たたかう", "じゅもん", "とくぎ", "どうぐ", "ぼうぎょ", "にげる" };
    public const int MaxLogLines = 3;

    public static BattleHud Current { get; private set; }

    /// <summary>メニュー(コマンド・敵・一覧・味方)のどれかが入力待ちか。</summary>
    public bool IsChoosing => m_cmdList.IsOpen || m_enemyList.IsOpen || m_skillList.IsOpen || m_allyCallback != null || TacticOpen;

    Canvas m_canvas;
    RectTransform m_log, m_cmd, m_status, m_enemy, m_skill, m_help;
    TextMeshProUGUI m_logText, m_cmdTitle, m_helpText;
    MenuList m_cmdList, m_enemyList, m_skillList;
    readonly List<string> m_logLines = new List<string>();
    readonly List<MemberView> m_members = new List<MemberView>();
    int m_active = -1;

    // 味方選択
    Action<int> m_allyCallback;
    Func<int, bool> m_allyFilter;
    int m_allyCursor, m_allyOpenFrame;

    class MemberView
    {
        public RectTransform rt;
        public Image highlight;
        public TextMeshProUGUI name, status, hpVal, mpVal;
        public Image hpFill, mpFill;
        public HudMember data;
        public Image tacBg; public TextMeshProUGUI tacText;
    }

    // ================= 作成 =================
    /// <summary>今のシーンに戦闘UIを作る(シーンと一緒に消える)。</summary>
    public static BattleHud Create()
    {
        if (Current != null) return Current;
        var canvas = UIStyle.CreateCanvas("BattleHud", 50);
        var hud = canvas.gameObject.AddComponent<BattleHud>();
        hud.m_canvas = canvas;
        hud.Build();
        Current = hud;
        return hud;
    }

    void OnDestroy() { if (Current == this) Current = null; }

    const float BottomH = 180f, CmdW = 290f, HelpH = 72f, LogH = 136f;

    void Build()
    {
        var root = (RectTransform)m_canvas.transform;

        // ログ窓(上)
        var log = UIStyle.MakeWindow("Log", root); m_log = log.rectTransform;
        m_log.anchorMin = new Vector2(0, 1); m_log.anchorMax = new Vector2(1, 1); m_log.pivot = new Vector2(0.5f, 1);
        m_log.offsetMin = new Vector2(6, -6 - LogH); m_log.offsetMax = new Vector2(-6, -6);
        m_logText = UIStyle.MakeText("Text", log.transform, "", 24);
        m_logText.lineSpacing = 6;
        UIStyle.Stretch(m_logText.rectTransform, 22, 12, 22, 12);
        log.gameObject.SetActive(false);

        // パーティ窓(右下)
        var st = UIStyle.MakeWindow("Status", root); m_status = st.rectTransform;
        m_status.anchorMin = new Vector2(0, 0); m_status.anchorMax = new Vector2(1, 0); m_status.pivot = new Vector2(0.5f, 0);
        m_status.offsetMin = new Vector2(CmdW, 6); m_status.offsetMax = new Vector2(-6, 6 + BottomH);

        // コマンド窓(左下)
        var cmd = UIStyle.MakeWindow("Command", root); m_cmd = cmd.rectTransform;
        UIStyle.Place(m_cmd, new Vector2(0, 0), new Vector2(6, 6), new Vector2(CmdW - 10, BottomH));
        m_cmdTitle = UIStyle.MakeText("Actor", cmd.transform, "", 22, TextAlignmentOptions.TopLeft, UIStyle.TitleColor);
        m_cmdTitle.textWrappingMode = TextWrappingModes.NoWrap;
        var ctr = m_cmdTitle.rectTransform; ctr.anchorMin = new Vector2(0, 1); ctr.anchorMax = new Vector2(1, 1); ctr.pivot = new Vector2(0.5f, 1);
        ctr.offsetMin = new Vector2(18, -40); ctr.offsetMax = new Vector2(-14, -10);
        var cmdArea = UIStyle.NewRect("Area", cmd.transform); UIStyle.Stretch(cmdArea, 12, 12, 12, 42);
        m_cmdList = MenuList.Create(cmdArea, 2, 42f, 23f);
        cmd.gameObject.SetActive(false);

        // 敵選択(コマンド窓と同じ場所)
        var en = UIStyle.MakeWindow("EnemySelect", root); m_enemy = en.rectTransform;
        UIStyle.Place(m_enemy, new Vector2(0, 0), new Vector2(6, 6), new Vector2(CmdW - 10, BottomH));
        var enArea = UIStyle.NewRect("Area", en.transform); UIStyle.Stretch(enArea, 12, 12, 12, 12);
        m_enemyList = MenuList.Create(enArea, 1, 39f, 23f);
        en.gameObject.SetActive(false);

        // 説明窓(上)と一覧窓(中段)
        var help = UIStyle.MakeWindow("Help", root); m_help = help.rectTransform;
        m_help.anchorMin = new Vector2(0, 1); m_help.anchorMax = new Vector2(1, 1); m_help.pivot = new Vector2(0.5f, 1);
        m_help.offsetMin = new Vector2(6, -6 - HelpH); m_help.offsetMax = new Vector2(-6, -6);
        m_helpText = UIStyle.MakeText("Text", help.transform, "", 21);
        UIStyle.Stretch(m_helpText.rectTransform, 20, 8, 20, 10);
        help.gameObject.SetActive(false);

        var sk = UIStyle.MakeWindow("List", root); m_skill = sk.rectTransform;
        UIStyle.Stretch(m_skill, 6, 6 + BottomH + 4, 6, 6 + HelpH + 4);
        var skArea = UIStyle.NewRect("Area", sk.transform); UIStyle.Stretch(skArea, 14, 12, 14, 12);
        m_skillList = MenuList.Create(skArea, 2, 40f, 23f);
        sk.gameObject.SetActive(false);
    }

    // ================= パーティ表示 =================
    public void SetParty(IList<HudMember> party)
    {
        foreach (var m in m_members) Destroy(m.rt.gameObject);
        m_members.Clear();
        int n = party == null ? 0 : party.Count;
        for (int i = 0; i < n; i++) m_members.Add(MakeMember(i, n));
        for (int i = 0; i < n; i++) SetMember(i, party[i]);
        SetActiveMember(m_active);
    }

    public void SetMember(int index, HudMember m)
    {
        if (index < 0 || index >= m_members.Count) return;
        var v = m_members[index];
        v.data = m;
        bool dead = m.hp <= 0;
        bool crisis = !dead && m.maxHp > 0 && m.hp * 4 <= m.maxHp;
        v.name.text = m.name ?? "";
        v.name.color = dead ? UIStyle.DeadColor : UIStyle.TextColor;
        v.status.text = m.status ?? "";
        v.hpVal.text = m.hp.ToString();
        v.hpVal.color = dead ? UIStyle.DeadColor : crisis ? UIStyle.CrisisColor : UIStyle.TextColor;
        v.mpVal.text = m.mp.ToString();
        v.hpFill.fillAmount = m.maxHp > 0 ? Mathf.Clamp01(m.hp / (float)m.maxHp) : 0;
        v.mpFill.fillAmount = m.maxMp > 0 ? Mathf.Clamp01(m.mp / (float)m.maxMp) : 0;
    }

    public void SetMemberHpMp(int index, int hp, int mp)
    {
        if (index < 0 || index >= m_members.Count) return;
        var d = m_members[index].data; d.hp = hp; d.mp = mp; SetMember(index, d);
    }

    /// <summary>コマンドを選んでいる人の列を明るくする(-1 で消す)。</summary>
    public void SetActiveMember(int index)
    {
        m_active = index;
        PaintMembers();
    }

    MemberView MakeMember(int i, int n)
    {
        var rt = UIStyle.NewRect("Member" + i, m_status);
        float w = 1f / Mathf.Max(1, n);
        rt.anchorMin = new Vector2(i * w, 0); rt.anchorMax = new Vector2((i + 1) * w, 1);
        rt.offsetMin = new Vector2(i == 0 ? 10 : 4, 10); rt.offsetMax = new Vector2(i == n - 1 ? -10 : -4, -10);
        var v = new MemberView { rt = rt };
        v.highlight = rt.gameObject.AddComponent<Image>();
        v.highlight.sprite = UIStyle.SelectSprite; v.highlight.type = Image.Type.Sliced; v.highlight.raycastTarget = true;
        var click = rt.gameObject.AddComponent<MemberClick>(); click.hud = this; click.index = i;

        v.name = UIStyle.MakeText("Name", rt, "", 22);
        v.name.textWrappingMode = TextWrappingModes.NoWrap; v.name.overflowMode = TextOverflowModes.Ellipsis;
        TopBand(v.name.rectTransform, 5, 35, 8, 8);   // 22pt の行の高さ 32.7 より 高く(低いと Ellipsis で 名前が 消える)
        v.status = UIStyle.MakeText("Status", rt, "", 16, TextAlignmentOptions.TopRight, UIStyle.CrisisColor);
        TopBand(v.status.rectTransform, 40, 20, 8, 8);
        MakeGauge(rt, "HP", 66, UIStyle.HpColor, out v.hpVal, out v.hpFill);
        MakeGauge(rt, "MP", 112, UIStyle.MpColor, out v.mpVal, out v.mpFill);
        return v;
    }

    static void TopBand(RectTransform rt, float top, float h, float left, float right)
    {
        rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1);
        rt.offsetMin = new Vector2(left, -top - h); rt.offsetMax = new Vector2(-right, -top);
    }

    static void MakeGauge(RectTransform parent, string label, float top, Color col, out TextMeshProUGUI val, out Image fill)
    {
        var g = UIStyle.NewRect(label, parent); TopBand(g, top, 40, 8, 8);
        var l = UIStyle.MakeText("Label", g, label, 16, TextAlignmentOptions.TopLeft, UIStyle.GaugeLabel);
        l.fontStyle = FontStyles.Bold; TopBand(l.rectTransform, 2, 20, 0, 0);
        val = UIStyle.MakeText("Value", g, "", 22, TextAlignmentOptions.TopRight);
        val.textWrappingMode = TextWrappingModes.NoWrap; TopBand(val.rectTransform, -4, 28, 0, 2);
        var back = UIStyle.MakeImage("Back", g, UIStyle.WhiteSprite, UIStyle.GaugeBack);
        TopBand(back.rectTransform, 27, 8, 0, 0);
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
            if (m_allyCallback != null && i == m_allyCursor) h.color = new Color(1f, 0.9f, 0.55f, pulse);
            else if (i == m_active) h.color = new Color(1f, 1f, 1f, 0.85f);
            else h.color = new Color(1, 1, 1, 0);
        }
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

    /// <summary>1行分の 高さ(枠の上下 12+12 と 1行)。Battle の BattleStage.Fit が 使う。</summary>
    public const float LogMinH = 60f;
    public float LogHeight => m_log != null ? m_log.rect.height : LogH;

    // 文の行数に 合わせて Log の高さを 変える(1行なら 1行分、最大 LogH)
    void FitLog()
    {
        if (m_log == null) return;
        float h = Mathf.Clamp(Mathf.Ceil(m_logText.GetPreferredValues(m_logText.text, m_log.rect.width - 44, 0).y) + 24, LogMinH, LogH);
        m_log.offsetMin = new Vector2(6, -6 - h);
    }

    // 入力待ち(コマンド・敵・味方を選ぶ間)は Log を 隠す
    void HideLogForInput() { if (m_log != null) m_log.gameObject.SetActive(false); }

    public void ClearLog()
    {
        m_logLines.Clear(); m_logText.text = ""; m_log.gameObject.SetActive(false);
    }

    // ================= コマンド =================
    /// <summary>
    /// コマンド窓を出す。enabled は CommandLabels と同じ並びで6個(null なら全部使える)。
    /// 結果は (int)HudCommand、取消は -1。
    /// </summary>
    public void ChooseCommand(string actorName, bool[] enabled, Action<int> onChosen, bool allowCancel = true, int startIndex = 0)
    {
        var items = new MenuEntry[CommandLabels.Length];
        for (int i = 0; i < items.Length; i++)
            items[i] = new MenuEntry(CommandLabels[i], enabled == null || i >= enabled.Length || enabled[i]);
        m_cmdTitle.text = actorName ?? "";
        HideLogForInput();
        m_cmd.gameObject.SetActive(true);
        m_cmdList.SetItems(items);
        m_cmdList.Open(r => { onChosen?.Invoke(r); }, allowCancel, startIndex);
    }

    /// <summary>TK battle.js inputPhase の パーティ全体の 3択(戦う/作戦/逃げる)。取消は できない。0=戦う 1=作戦 2=逃げる。</summary>
    public void ChoosePartyCommand(Action<int> onChosen)
    {
        m_cmdTitle.text = "";
        HideLogForInput();
        m_cmd.gameObject.SetActive(true);
        m_cmdList.SetItems(new[] { new MenuEntry("戦う"), new MenuEntry("作戦"), new MenuEntry("逃げる") });
        m_cmdList.Open(r => { onChosen?.Invoke(r); }, false, 0);
    }

    public void HideCommand() { m_cmdList.Close(); m_cmd.gameObject.SetActive(false); }

    // ================= 作戦(TK tacticScene(true)) =================
    public bool TacticOpen { get; private set; }

    /// <summary>戦闘中の 作戦画面: 上に 説明窓(高さ 72)、中段に 一覧(高さ SH-180-72。ステータス窓は 隠さない)。閉じたら done。</summary>
    public void OpenTactics(DentalRegalia.Battle.BattleParty party, IList<DentalRegalia.Battle.PartyMember> ms, Action changed, Action done)
    {
        HideCommand(); HideLogForInput();
        var help = UIStyle.MakeWindow("TacHelp", (RectTransform)m_canvas.transform).rectTransform;
        help.anchorMin = new Vector2(0, 1); help.anchorMax = new Vector2(1, 1); help.pivot = new Vector2(0.5f, 1);
        help.offsetMin = new Vector2(6, -6 - HelpH); help.offsetMax = new Vector2(-6, -6);
        var list = UIStyle.MakeWindow("TacList", (RectTransform)m_canvas.transform).rectTransform;
        UIStyle.Stretch(list, 6, 6 + BottomH + 4, 6, 6 + HelpH + 4);
        TacticOpen = true;
        StartCoroutine(TacticRun(party, ms, help, list, changed, done));
    }

    System.Collections.IEnumerator TacticRun(DentalRegalia.Battle.BattleParty party, IList<DentalRegalia.Battle.PartyMember> ms, RectTransform help, RectTransform list, Action changed, Action done)
    {
        try { yield return TacticScene.Run(party, ms, help, list, changed); }
        finally { if (help) Destroy(help.gameObject); if (list) Destroy(list.gameObject); TacticOpen = false; }
        done?.Invoke();
    }

    /// <summary>ステータス窓の 各人の 右下の 作戦バッジ(TK .btac)。空なら 消す。</summary>
    public void SetTacBadge(int index, string text)
    {
        if (index < 0 || index >= m_members.Count) return;
        var v = m_members[index];
        bool on = !string.IsNullOrEmpty(text);
        if (v.tacBg == null)
        {
            if (!on) return;
            v.tacBg = new GameObject("Tac", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            v.tacBg.transform.SetParent(v.rt, false);
            v.tacBg.color = new Color32(20, 34, 90, 217);   // rgba(20,34,90,.85)
            v.tacBg.raycastTarget = false;
            var ol = v.tacBg.gameObject.AddComponent<Outline>(); ol.effectColor = new Color(1, 1, 1, 0.35f); ol.effectDistance = new Vector2(1, -1);
            var rt = v.tacBg.rectTransform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 0);
            rt.anchoredPosition = new Vector2(-4, 3);   // TK right:4px bottom:3px
            v.tacText = UIStyle.MakeText("Text", rt, "", 13, TextAlignmentOptions.Center, new Color32(0xff, 0xe9, 0xa8, 0xff));
            v.tacText.textWrappingMode = TextWrappingModes.NoWrap;
            UIStyle.Stretch(v.tacText.rectTransform, 0, 0, 0, 0);
        }
        v.tacBg.gameObject.SetActive(on);
        if (!on) return;
        v.tacText.text = text;
        v.tacText.ForceMeshUpdate();
        v.tacBg.rectTransform.sizeDelta = new Vector2(v.tacText.preferredWidth + 10, 18);   // padding 0 5px、13px×1.3
    }

    // ================= 敵選択 =================
    /// <summary>敵の名前の一覧から1体選ぶ。onHighlight はカーソルが乗った敵(絵を点滅させる等)、-1 で解除。</summary>
    public void ChooseEnemy(IList<string> names, Action<int> onChosen, Action<int> onHighlight = null)
    {
        var items = new List<MenuEntry>();
        if (names != null) foreach (var n in names) items.Add(new MenuEntry(n));
        HideLogForInput();
        m_cmd.gameObject.SetActive(false);   // 同じ 場所に 重なる 窓なので、命令の 字を 透けさせない(戻ると ChooseCommand が また 出す)
        m_enemy.gameObject.SetActive(true);
        m_enemyList.SetItems(items);
        m_enemyList.Open(r =>
        {
            m_enemy.gameObject.SetActive(false);
            onHighlight?.Invoke(-1);
            onChosen?.Invoke(r);
        }, true, 0, onHighlight, true);
    }

    /// <summary>敵の絵がタップされたとき(バトル担当が呼ぶ)。1回目はカーソル、同じ敵をもう一度で決定。</summary>
    public void PointEnemy(int index) => m_enemyList.Point(index);

    // ================= じゅもん・とくぎ・どうぐ =================
    public void ChooseFromList(IList<MenuEntry> items, Action<int> onChosen, string emptyText = "つかえるものが ない")
    {
        m_log.gameObject.SetActive(false);
        m_skill.gameObject.SetActive(true);
        m_help.gameObject.SetActive(true);
        m_skillList.EmptyText = emptyText;
        m_skillList.SetItems(items);
        m_helpText.text = "";
        m_skillList.Open(r =>
        {
            m_skill.gameObject.SetActive(false);
            m_help.gameObject.SetActive(false);
            // 入力の 途中なので Log は 出さない(次の Log() で 出る)
            onChosen?.Invoke(r);
        }, true, 0, j => { m_helpText.text = (items != null && j >= 0 && j < items.Count ? items[j].help : null) ?? ""; }, false);
    }

    // ================= 味方選択 =================
    /// <summary>味方を1人選ぶ(回復・蘇生の対象)。canPick で選べる人を絞る(null なら全員)。取消は -1。</summary>
    public void ChooseAlly(Action<int> onChosen, Func<int, bool> canPick = null)
    {
        if (m_members.Count == 0) { onChosen?.Invoke(-1); return; }
        m_allyFilter = canPick;
        m_allyCursor = 0;
        for (int i = 0; i < m_members.Count; i++) if (canPick == null || canPick(i)) { m_allyCursor = i; break; }
        m_allyCallback = onChosen;
        HideLogForInput();
        m_allyOpenFrame = Time.frameCount;
        PaintMembers();
    }

    void FinishAlly(int r)
    {
        var cb = m_allyCallback; m_allyCallback = null; m_allyFilter = null;
        WorldInput.Consume();
        PaintMembers();
        cb?.Invoke(r);
    }

    void OnMemberClicked(int i)
    {
        if (m_allyCallback == null || Time.frameCount == m_allyOpenFrame) return;
        if (m_allyFilter != null && !m_allyFilter(i)) return;
        if (i == m_allyCursor) FinishAlly(i); else { m_allyCursor = i; PaintMembers(); }
    }

    /// <summary>入力待ちを全部やめ、選択窓を閉じる(コールバックは呼ばない)。</summary>
    public void CancelAllChoices()
    {
        m_cmdList.Close(); m_enemyList.Close(); m_skillList.Close();
        m_cmd.gameObject.SetActive(false); m_enemy.gameObject.SetActive(false);
        m_skill.gameObject.SetActive(false); m_help.gameObject.SetActive(false);
        m_allyCallback = null; m_allyFilter = null;
        PaintMembers();
    }

    public void SetVisible(bool on) => m_canvas.enabled = on;

    void Update()
    {
        if (m_allyCallback != null && Time.frameCount != m_allyOpenFrame)
        {
            var mv = WorldInput.MoveRepeat;
            int step = mv.x != 0 ? mv.x : -mv.y;
            if (step != 0)
            {
                int n = m_members.Count, c = m_allyCursor;
                for (int k = 0; k < n; k++)
                {
                    c = (c + step + n) % n;
                    if (m_allyFilter == null || m_allyFilter(c)) break;
                }
                m_allyCursor = c;
            }
            if (WorldInput.ConfirmDown && (m_allyFilter == null || m_allyFilter(m_allyCursor))) FinishAlly(m_allyCursor);
            else if (WorldInput.CancelDown) FinishAlly(-1);
        }
        PaintMembers();
    }

    class MemberClick : MonoBehaviour, IPointerClickHandler
    {
        public BattleHud hud; public int index;
        public void OnPointerClick(PointerEventData e) { if (hud != null) hud.OnMemberClicked(index); }
    }
}
