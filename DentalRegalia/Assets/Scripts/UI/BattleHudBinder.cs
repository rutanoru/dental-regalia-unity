using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DentalRegalia.Battle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// BattleView のイベントを BattleHud につなぐ。シーンに BattleView があれば自動で付く
/// (sceneLoaded は BattleView.Start より前に来るので、最初の OnBattleStart から受け取れる)。
/// 命令の流れは TK battle.js の inputPhase / actorCommands / swapScene をそのまま写す。
/// </summary>
public class BattleHudBinder : MonoBehaviour
{
    BattleView m_view;
    BattleHud m_hud;
    Coroutine m_input;
    readonly Dictionary<string, int> m_lastCmd = new Dictionary<string, int>();   // m._lastCmd
    readonly Dictionary<string, int> m_ktCur = new Dictionary<string, int>();     // m._ktc
    readonly Dictionary<string, Enemy> m_lastTg = new Dictionary<string, Enemy>();   // m._tg
    List<Enemy> m_pickFoes;   // いま選んでいる敵(絵を押したとき用)

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        TryAttach();   // 最初のシーン(AfterSceneLoad は Start より前)
    }

    static void OnSceneLoaded(Scene s, LoadSceneMode m) => TryAttach();

    static void TryAttach()
    {
        var v = BattleView.Current != null ? BattleView.Current : UnityEngine.Object.FindAnyObjectByType<BattleView>();
        if (v == null || v.GetComponent<BattleHudBinder>() != null) return;
        v.gameObject.AddComponent<BattleHudBinder>().Bind(v);
    }

    void Bind(BattleView v)
    {
        m_view = v;
        v.OnBattleStart += HandleStart; v.OnLog += HandleLog; v.OnLogClear += HandleLogClear;
        v.OnCommandRequest += HandleRequest; v.OnRequestClosed += HandleClosed;
        v.OnHpChanged += HandleHp; v.OnMaxChanged += HandleMax; v.OnStatusChanged += HandleStatus; v.OnActiveMember += HandleActive;
        v.OnPartyChanged += HandleParty; v.OnHpHidden += HandleHidden; v.OnBattleEnd += HandleEnd;
        v.ShowTip = Tip; v.ShowLevelCard = Card;
    }

    void OnDestroy()
    {
        var v = m_view; if (v == null) return;
        v.OnBattleStart -= HandleStart; v.OnLog -= HandleLog; v.OnLogClear -= HandleLogClear;
        v.OnCommandRequest -= HandleRequest; v.OnRequestClosed -= HandleClosed;
        v.OnHpChanged -= HandleHp; v.OnMaxChanged -= HandleMax; v.OnStatusChanged -= HandleStatus; v.OnActiveMember -= HandleActive;
        v.OnPartyChanged -= HandleParty; v.OnHpHidden -= HandleHidden; v.OnBattleEnd -= HandleEnd;
        v.ShowTip = null; v.ShowLevelCard = null;
    }

    BattleHud Hud { get { if (m_hud == null) m_hud = BattleHud.Create(); return m_hud; } }
    BattleParty Party => m_view.Party;
    BattleSystem Sys => m_view.System;

    HudMember MemberData(PartyMember m)
        => new HudMember(Party.Name(m), m.Hp, Party.Mhp(m), m.Mp, Party.Mmp(m), BattleSystem.StatusText(m, Sys), m.Id);

    // ---------------- 表示 ----------------
    void HandleStart(BattleView v)
    {
        m_lastTg.Clear();
        HandleParty(v.Shown); HandleHidden(v.HpHidden);
        Hud.ClearLog(); Hud.SetFoes(null);
    }
    // 計算は ターンの 終わりまで 先に 進んで いる。演出の 間は PartyMember を 読まず、出来事が 運んだ 値だけを 写す
    readonly List<HudMember> m_disp = new List<HudMember>();
    void HandleParty(List<PartyMember> ms) { m_disp.Clear(); m_disp.AddRange(ms.Select(m => MemberData(m))); Hud.SetParty(m_disp.ToList()); RefreshTacBadges(); }
    void HandleHidden(bool on) => Hud.SetHpHidden(on);
    void HandleLog(string t) { Hud.SetFoes(null); Hud.Log(t); }
    void HandleLogClear() => Hud.ClearLog();
    void HandleActive(int i) => Hud.SetActiveMember(i);
    void HandleEnd(BattleResult r) { StopInput(); Hud.SetActiveMember(-1); Hud.SetFoes(null); }

    void HandleHp(int i, int hp, int mp)
    {
        if (i < 0 || i >= m_disp.Count) return;
        var d = m_disp[i]; d.hp = hp; d.mp = mp; Hud.SetMember(i, m_disp[i] = d);
    }
    void HandleMax(int i, int hp, int mp)
    {
        if (i < 0 || i >= m_disp.Count) return;
        var d = m_disp[i]; d.maxHp = hp; d.maxMp = mp; Hud.SetMember(i, m_disp[i] = d);
    }
    void HandleStatus(int i, string text)
    {
        if (i < 0 || i >= m_disp.Count) return;
        var d = m_disp[i]; d.status = text ?? ""; Hud.SetMember(i, m_disp[i] = d);
    }

    /// <summary>ステータス窓の 作戦バッジ(TK refreshStatus の .btac)。</summary>
    void RefreshTacBadges()
    {
        var b = m_view.Shown;
        for (int i = 0; i < b.Count; i++) { var k = Party.TacOf(b[i]); Hud.SetTacBadge(i, k == BattleTactics.Man ? null : BattleTactics.Get(k)?.S); }
    }

    // ---------------- 手引き・札 ----------------
    IEnumerator Tip(string key)
    {
        string body = Sys.TakeTip(key); if (body == null) yield break;
        Sfx.Play("up");
        yield return Hud.Tip(BattleTips.Title(key), body, key == "edge" ? BattleData.Rename(Sys.ChargeLine) : null);
    }
    IEnumerator Card(BattleEvent ev)
    {
        var m = ev.Card.Member; bool auto = m_view.Shown.All(x => Party.TacOf(x) != BattleTactics.Man);
        yield return Hud.LevelCard(ev.Card, Party.Name(m), m.Id, auto);
    }

    // ---------------- 敵の名札 ----------------
    bool Known(Enemy e) => Party.Wk.Contains(e.Def.Name) || Party.Wk.Contains(e.Name);
    static string ElemColor(string el)
    {
        switch ((el ?? "").Split(',')[0]) { case "fire": return "#ffb090"; case "ice": return "#a8e2ff"; case "thunder": return "#fff07a"; case "light": return "#fff6c0"; default: return "#ffe08a"; }
    }
    string WeakTag(Enemy e) => Known(e) && !string.IsNullOrEmpty(e.Weak) ? $"<color={ElemColor(e.Weak)}><size=82%>弱点 {BattleSystem.ElemName(e.Weak)}</size></color>" : "";
    /// <summary>TK foeMark:状態の字と、見やぶった弱点</summary>
    string FoeMark(Enemy e)
    {
        string st = Sys.MarkOf(e).Status, w = WeakTag(e);
        return (string.IsNullOrEmpty(st) ? "" : $"<color=#ffd27a><size=82%>{st}</size></color>" + (w == "" ? "" : " ")) + w;
    }
    void RefreshFoes()
    {
        string f = string.Join("　", Sys.AliveE().Select(e =>
        {
            string m = FoeMark(e); if (WeakTag(e) == "") m += (m == "" ? "" : " ") + UIKit.Dim("<size=82%>弱点 " + (Known(e) ? "なし" : "?") + "</size>");
            return "<nobr>" + UIKit.Esc(BattleData.Rename(e.Name)) + " " + m + "</nobr>";
        }));
        string r = string.Join("　", Party.Members.Skip(4).Select(m => { var s = $"<nobr>{UIKit.Esc(Party.Name(m))} {m.Hp}<size=80%>/{Party.Mhp(m)}</size></nobr>"; return m.Hp <= 0 ? UIKit.Dim(s) : s; }));
        Hud.SetFoes($"{UIKit.Sys("敵の 様子")}　<size=85%>{Math.Max(1, Sys.Turn)}ターン目　言霊 {BattleSystem.KtDots(Sys.Kt)}</size>\n{f}" + (r == "" ? "" : $"\n{UIKit.Dim("控え")}　{r}"));
    }

    // ---------------- コマンド入力(TK inputPhase) ----------------
    void HandleRequest(CommandRequest req) { StopInput(); m_input = StartCoroutine(Input(req)); }
    void HandleClosed() => StopInput();
    void StopInput()
    {
        if (m_input != null) { StopCoroutine(m_input); m_input = null; }
        m_pickFoes = null; if (m_view.Stage != null) m_view.Stage.Select();
        if (m_hud != null) { m_hud.CancelAllChoices(); m_hud.SetFoes(null); }
    }

    void Submit(CommandRequest req, List<BattleCommand> cmds) { Hud.SetActiveMember(-1); req.Submit(cmds); }

    IEnumerator Input(CommandRequest req)
    {
        while (!req.Done)
        {
            RefreshTacBadges(); Hud.SetActiveMember(-1); RefreshFoes();
            // だれも 動けない ときは 命令を 聞かない
            if (Sys.NobodyCanAct) { yield return m_view.AskTurn(); Sys.KtHold = true; Submit(req, new List<BattleCommand>()); yield break; }
            if (Sys.AnyCharge) yield return Tip("edge");
            if (Sys.AllAuto)
            {
                var stop = new Box<bool>(); yield return Hud.AutoHold(0.6f, stop);
                if (!stop.v)
                {
                    yield return m_view.AskTurn(); if (Sys.Kt > 0) yield return Tip("kt");
                    Sys.KtHold = Sys.KtAutoHold(); Submit(req, new List<BattleCommand>()); yield break;
                }
            }
            bool swap = Sys.SwapOk;
            var top = new List<string> { "戦う", "作戦" }; if (swap) { top.Add("入れ替え"); yield return Tip("swap"); } top.Add("逃げる");
            var c = new Box<int>(-1);
            yield return Hud.PickCommand("", top.Select(t => new MenuEntry(t)).ToList(), c, false, 0);
            if (c.v < 0) continue;
            switch (top[c.v])
            {
                case "逃げる":
                    if (m_view.NoEscapeText != null) { Sfx.Play("buzzer"); UIKit.Toast(m_view.NoEscapeText); yield return null; continue; }
                    req.Escape(); yield break;
                case "作戦": yield return Hud.Tactics(Party, m_view.Shown, RefreshTacBadges); continue;
                case "入れ替え":
                    yield return SwapScene();
                    if (Sys.AliveE().Count == 0) { Submit(req, new List<BattleCommand>()); yield break; }
                    continue;
            }
            yield return m_view.AskTurn(); RefreshFoes(); if (Sys.Kt > 0) yield return Tip("kt");
            var cmds = new Box<List<BattleCommand>>(); yield return ActorCommands(req, cmds);
            if (cmds.v != null) { Submit(req, cmds.v); yield break; }
        }
    }

    // ---------------- 入れ替え(TK swapScene) ----------------
    string SwapRow(PartyMember m) => m_view.HpHidden ? $"Lv{m.Lv}　HP ???" : $"Lv{m.Lv}　HP {m.Hp}/{Party.Mhp(m)}　MP {m.Mp}";
    IEnumerator SwapScene()
    {
        var ins = Sys.SwapIns(); var outs = Sys.SwapOuts(); int i = 0;
        while (true)
        {
            var a = new Box<int>(-1);
            yield return Hud.PickList(ins.Select(m => new MenuEntry(UIKit.Esc(Party.Name(m)), true, SwapRow(m), Sys.EntranceHelp(m))).ToList(), a, 1, "だれを よぶ?", i);
            if (a.v < 0) yield break; i = a.v;
            var b = new Box<int>(-1);
            yield return Hud.PickList(outs.Select(m => new MenuEntry(UIKit.Esc(Party.Name(m)), true, SwapRow(m), $"{Party.Name(m)}が 後ろへ 下がる。")).ToList(), b, 1, $"{UIKit.Esc(Party.Name(ins[i]))}と かわるのは?", Mathf.Max(0, outs.FindIndex(m => m.Hp <= 0)));
            if (b.v < 0) continue;
            Hud.SetFoes(null);
            yield return m_view.PlaySwap(outs[b.v], ins[i]); Hud.ClearLog(); yield break;
        }
    }

    // ---------------- 1人ずつ(TK actorCommands) ----------------
    IEnumerator ActorCommands(CommandRequest req, Box<List<BattleCommand>> result)
    {
        var ms = req.Members; var cmds = new List<BattleCommand>(); int i = 0;
        while (i < ms.Count)
        {
            var m = ms[i]; int at = m_view.Shown.IndexOf(m); Hud.SetActiveMember(at); m_view.Stage.SetTurn(at); RefreshFoes();
            var ops = Sys.CommandsFor(m); var list = ops.Select(o => new MenuEntry(o.Label, o.Enabled)).ToList();
            if (Sys.Kt > 0)
            {
                string O(string t, bool on) => on ? $"<b><color=#ffe9a0>{t}</color></b>" : UIKit.Dim(t);
                list.Add(new MenuEntry($"<size=84%>{UIKit.Sys(BattleSystem.KtDots(Sys.Kt))} {O("放つ", !Sys.KtHold)}{UIKit.Dim("|")}{O("ためる", Sys.KtHold)}</size>"));
            }
            int start = m_ktCur.TryGetValue(m.Id, out var kc) ? kc : m_lastCmd.TryGetValue(m.Id, out var lc) ? lc : 0;
            var c = new Box<int>(-1);
            yield return Hud.PickCommand(UIKit.Esc(Party.Name(m)), list, c, true, Mathf.Clamp(start, 0, list.Count - 1));
            if (c.v < 0)
            {
                if (i == 0) { Hud.SetActiveMember(-1); m_view.Stage.SetTurn(-1); yield break; }   // 3択へ もどる(result は null の まま)
                i--; cmds.RemoveAt(cmds.Count - 1); continue;
            }
            if (c.v >= ops.Count)
            {
                Sys.KtHold = !Sys.KtHold; m_ktCur[m.Id] = c.v;
                Hud.Log(Sys.KtHold ? (Sys.Kt >= BattleSystem.KT_MAX ? $"言霊を ためておく。三つの 光は 敵を 引きよせる(傷 {BattleSystem.LURE}倍)。" : "言霊を ためておく。") : $"言霊を 放つ! 味方の 力 {Sys.KtMul(Sys.Kt)}倍!");
                continue;
            }
            m_ktCur.Remove(m.Id); m_lastCmd[m.Id] = c.v;
            var cmd = new Box<BattleCommand>();
            switch (ops[c.v].Type)
            {
                case BattleCommandType.Attack: { var t = new Box<Enemy>(); yield return PickEnemy(m, t); if (t.v != null) cmd.v = BattleCommand.Attack(m, t.v); break; }
                case BattleCommandType.Defend: cmd.v = BattleCommand.Defend(m); break;
                case BattleCommandType.Skill: case BattleCommandType.Spell: yield return PickAct(m, ops[c.v].Type, cmd); break;
                case BattleCommandType.Item: yield return PickItem(m, cmds, cmd); break;
            }
            if (cmd.v != null) { cmds.Add(cmd.v); i++; }
        }
        Hud.SetActiveMember(-1); m_view.Stage.SetTurn(-1); result.v = cmds;
    }

    IEnumerator PickAct(PartyMember m, BattleCommandType type, Box<BattleCommand> cmd)
    {
        bool skill = type == BattleCommandType.Skill; var ids = skill ? Sys.BattleSkills(m) : Sys.BattleSpells(m);
        ActionDef Def(string id) => skill ? Sys.D.Skills[id] : Sys.D.Spells[id];
        var items = ids.Select(id =>
        {
            var s = Def(id); bool weak = s.Kind == "dmg" && !string.IsNullOrEmpty(s.Elem) && Sys.AliveE().Any(e => Known(e) && BattleSystem.ElemMul(e, s.Elem) > 1);
            return new MenuEntry(UIKit.Esc(Party.ActName(s)), m.Mp >= s.Mp, (weak ? $"<color={ElemColor(s.Elem)}><size=82%>弱点</size></color> " : "") + "MP " + s.Mp, s.Desc);
        }).ToList();
        var r = new Box<int>(-1); yield return Hud.PickList(items, r, 2); if (r.v < 0) yield break;
        var a = Def(ids[r.v]); var c = new BattleCommand { Type = type, Actor = m, Id = ids[r.v] }; var ok = new Box<bool>();
        yield return PickTarget(a.Tgt, m, a.Kind == "revive", c, ok); if (ok.v) cmd.v = c;
    }

    IEnumerator PickItem(PartyMember m, List<BattleCommand> cmds, Box<BattleCommand> cmd)
    {
        var ids = Sys.BattleItems(); int Left(string id) => Party.Items[id] - cmds.Count(c => c.Type == BattleCommandType.Item && c.Id == id);
        var r = new Box<int>(-1);
        yield return Hud.PickList(ids.Select(id => new MenuEntry(UIKit.Esc(Sys.D.Items[id].Name), Left(id) > 0, "×" + Left(id), Sys.D.Items[id].Desc, ItemIcon.Get(id))).ToList(), r, 2, null, 0, "つかえる道具が ない", 2);
        if (r.v < 0) yield break;
        var c2 = new BattleCommand { Type = BattleCommandType.Item, Actor = m, Id = ids[r.v] }; var ok = new Box<bool>();
        yield return PickTarget("ally", m, Sys.D.Items[ids[r.v]].Kind == "revive", c2, ok); if (ok.v) cmd.v = c2;
    }

    // ---------------- 相手 ----------------
    IEnumerator PickTarget(string tgt, PartyMember m, bool dead, BattleCommand c, Box<bool> ok)
    {
        switch (tgt)
        {
            case "enemy": { var t = new Box<Enemy>(); yield return PickEnemy(m, t); c.TargetEnemy = t.v; ok.v = t.v != null; yield break; }
            case "group": { var g = new Box<List<Enemy>>(); yield return PickGroup(m, g); c.TargetGroup = g.v; ok.v = g.v != null; yield break; }
            case "ally":
                {
                    var b = m_view.Shown; var r = new Box<int>(-1);
                    yield return Hud.PickAlly(r, i => i < b.Count && (dead ? b[i].Hp <= 0 : b[i].Hp > 0));
                    if (r.v >= 0) { c.TargetAlly = b[r.v]; ok.v = true; }
                    yield break;
                }
            default: ok.v = true; yield break;   // 全体・自分
        }
    }
    IEnumerator PickEnemy(PartyMember m, Box<Enemy> r)
    {
        var al = Sys.AliveE(); if (al.Count == 1) { r.v = al[0]; yield break; }
        var j = new Box<int>(-1); m_lastTg.TryGetValue(m.Id, out var last); m_pickFoes = al;
        yield return Hud.PickEnemy(al.Select(e => new MenuEntry(UIKit.Esc(BattleData.Rename(e.Name)), true, FoeMark(e))).ToList(), j, Mathf.Max(0, al.IndexOf(last)), k => { if (k >= 0 && k < al.Count) m_view.Stage.Select(al[k]); });
        m_pickFoes = null; m_view.Stage.Select(); if (j.v >= 0) m_lastTg[m.Id] = r.v = al[j.v];
    }
    IEnumerator PickGroup(PartyMember m, Box<List<Enemy>> r)
    {
        var gs = Sys.EnemyGroups(); if (gs.Count == 1) { r.v = gs[0]; yield break; }
        var j = new Box<int>(-1); m_lastTg.TryGetValue(m.Id, out var last);
        yield return Hud.PickEnemy(gs.Select(g => new MenuEntry(UIKit.Esc(BattleData.Rename(g[0].Def.Name)) + (g.Count > 1 ? " ×" + g.Count : ""), true, FoeMark(g[0]))).ToList(), j, Mathf.Max(0, gs.FindIndex(g => g.Contains(last))), k => { if (k >= 0 && k < gs.Count) m_view.Stage.Select(gs[k].ToArray()); });
        m_view.Stage.Select(); if (j.v >= 0) { r.v = gs[j.v]; m_lastTg[m.Id] = gs[j.v][0]; }
    }

    void Update()
    {
        // 敵の絵を 直に 押す
        if (m_pickFoes == null || !Hud.PickingEnemy) return;
        var p = Pointer.current; if (p == null || !p.press.wasPressedThisFrame) return;
        var e = m_view.Stage.EnemyAt(p.position.ReadValue()); int i = e == null ? -1 : m_pickFoes.IndexOf(e);
        if (i >= 0) Hud.PointEnemy(i);
    }
}
