using System.Collections.Generic;
using DentalRegalia.Battle;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// BattleView(バトル担当)のイベントを BattleHud につなぐ。シーンに BattleView があれば自動で付く
/// (sceneLoaded は BattleView.Start より前に来るので、最初の OnBattleStart から受け取れる)。
/// コマンド入力は TK battle.js の actorCommands に合わせ、1人ずつ選ばせて全員分を Submit する。
/// </summary>
public class BattleHudBinder : MonoBehaviour
{
    BattleView m_view;
    BattleHud m_hud;
    readonly Dictionary<string, int> m_lastCmd = new Dictionary<string, int>();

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
        var v = BattleView.Current != null ? BattleView.Current : Object.FindAnyObjectByType<BattleView>();
        if (v == null || v.GetComponent<BattleHudBinder>() != null) return;
        v.gameObject.AddComponent<BattleHudBinder>().Bind(v);
    }

    void Bind(BattleView v)
    {
        m_view = v;
        v.OnBattleStart += HandleStart;
        v.OnLog += HandleLog;
        v.OnLogClear += HandleLogClear;
        v.OnCommandRequest += HandleCommandRequest;
        v.OnHpChanged += HandleHp;
        v.OnStatusChanged += HandleStatus;
        v.OnActiveMember += HandleActive;
        v.OnBattleEnd += HandleEnd;
    }

    void OnDestroy()
    {
        if (m_view == null) return;
        m_view.OnBattleStart -= HandleStart;
        m_view.OnLog -= HandleLog;
        m_view.OnLogClear -= HandleLogClear;
        m_view.OnCommandRequest -= HandleCommandRequest;
        m_view.OnHpChanged -= HandleHp;
        m_view.OnStatusChanged -= HandleStatus;
        m_view.OnActiveMember -= HandleActive;
        m_view.OnBattleEnd -= HandleEnd;
    }

    BattleHud Hud { get { if (m_hud == null) m_hud = BattleHud.Create(); return m_hud; } }
    BattleParty Party => m_view.Party;

    HudMember MemberData(PartyMember m, string status = null)
        => new HudMember(Party.Name(m), m.Hp, Party.Mhp(m), m.Mp, Party.Mmp(m), status ?? BattleSystem.StatusText(m));

    // ---------------- 表示 ----------------
    void HandleStart(BattleView v)
    {
        var list = new List<HudMember>();
        foreach (var m in v.Party.BattleM()) list.Add(MemberData(m));
        Hud.SetParty(list);
        RefreshTacBadges();
        Hud.ClearLog();
    }

    void HandleLog(string t) => Hud.Log(t);
    void HandleLogClear() => Hud.ClearLog();
    void HandleActive(int i) => Hud.SetActiveMember(i);
    void HandleEnd(BattleResult r) { Hud.CancelAllChoices(); Hud.SetActiveMember(-1); }

    void HandleHp(int i, int hp, int mp)
    {
        var b = Party.BattleM();
        if (i < 0 || i >= b.Count) return;
        var d = MemberData(b[i]); d.hp = hp; d.mp = mp;
        Hud.SetMember(i, d);
    }

    void HandleStatus(int i, string text)
    {
        var b = Party.BattleM();
        if (i < 0 || i >= b.Count) return;
        Hud.SetMember(i, MemberData(b[i], text ?? ""));
    }

    // ---------------- コマンド入力 ----------------
    CommandRequest m_req;
    List<BattleCommand> m_cmds;
    int m_actor;

    void HandleCommandRequest(CommandRequest req)
    {
        m_req = req; m_cmds = new List<BattleCommand>(); m_actor = 0;
        PartyPhase();
    }

    // TK battle.js 209-216 inputPhase: まず パーティ全体で 戦う/逃げる(キャンセル不可。ボス戦でも出す)
    void PartyPhase()
    {
        if (m_req == null || m_req.Done) return;
        m_cmds.Clear(); m_actor = 0;
        Hud.SetActiveMember(-1);
        Hud.ChoosePartyCommand(c =>
        {
            if (m_req == null || m_req.Done) return;
            if (c == 2) { Hud.HideCommand(); var r = m_req; m_req = null; r.Escape(); }
            else if (c == 1) Hud.OpenTactics(Party, Party.BattleM(), RefreshTacBadges, PartyPhase);   // TK: 作戦 → 閉じたら 3択に 戻る
            else
            {
                // 作戦が めいれいさせろ の 人だけ 1人ずつ 選ぶ(作戦画面で 変わるので ここで 読みなおす)
                m_members = m_req.Members;
                if (m_members.Count == 0) { Hud.HideCommand(); var r = m_req; m_req = null; r.Submit(new List<BattleCommand>()); return; }
                NextActor();
            }
        });
    }

    List<PartyMember> m_members = new List<PartyMember>();

    /// <summary>ステータス窓の 作戦バッジ(TK refreshStatus の .btac)。</summary>
    void RefreshTacBadges()
    {
        var b = Party.BattleM();
        for (int i = 0; i < b.Count; i++)
        {
            var k = Party.TacOf(b[i]);
            Hud.SetTacBadge(i, k == BattleTactics.Man ? null : BattleTactics.Get(k)?.S);
        }
    }

    void NextActor()
    {
        if (m_req == null || m_req.Done) return;
        if (m_actor >= m_members.Count)
        {
            Hud.HideCommand(); Hud.SetActiveMember(-1);
            var r = m_req; m_req = null;
            r.Submit(m_cmds);
            return;
        }
        var m = m_members[m_actor];
        var sys = m_req.System;
        Hud.SetActiveMember(Party.BattleM().IndexOf(m));
        var en = new bool[6];
        en[(int)HudCommand.Attack] = true;
        en[(int)HudCommand.Spell] = sys.BattleSpells(m).Count > 0 && !m.St.Has("silence");
        en[(int)HudCommand.Skill] = sys.BattleSkills(m).Count > 0;
        en[(int)HudCommand.Item] = true;
        en[(int)HudCommand.Defend] = true;
        en[(int)HudCommand.Escape] = false;   // TK の1人ずつのコマンドは 攻撃/特技/魔法/防御/アイテム のみ
        m_lastCmd.TryGetValue(m.Id, out int last);
        Hud.ChooseCommand(Party.Name(m), en, c => OnCommand(m, c), true, last == (int)HudCommand.Escape ? 0 : last);
    }

    void Back()
    {
        // 前の人に戻る(TK: キャンセルで i--、cmds.pop)
        // 1人目で キャンセル → 戦う/逃げる に戻る(TK actorCommands: i===0 で null)
        if (m_actor == 0) { PartyPhase(); return; }
        m_actor--; if (m_cmds.Count > 0) m_cmds.RemoveAt(m_cmds.Count - 1);
        NextActor();
    }

    void Push(BattleCommand c) { m_cmds.Add(c); m_actor++; NextActor(); }
    void Retry() => NextActor();

    void OnCommand(PartyMember m, int c)
    {
        if (c < 0) { Back(); return; }
        m_lastCmd[m.Id] = c;
        var sys = m_req.System;
        switch ((HudCommand)c)
        {
            case HudCommand.Attack:
                PickEnemy(sys, e => { if (e == null) Retry(); else Push(BattleCommand.Attack(m, e)); });
                break;
            case HudCommand.Defend:
                Push(BattleCommand.Defend(m));
                break;
            case HudCommand.Escape:
                Hud.HideCommand(); Hud.SetActiveMember(-1);
                { var r = m_req; m_req = null; r.Escape(); }
                break;
            case HudCommand.Spell:
            case HudCommand.Skill:
            {
                bool spell = c == (int)HudCommand.Spell;
                var ids = spell ? sys.BattleSpells(m) : sys.BattleSkills(m);
                var defs = spell ? sys.D.Spells : sys.D.Skills;
                var items = new List<MenuEntry>();
                foreach (var id in ids)
                {
                    var d = defs[id];
                    items.Add(new MenuEntry(d.Name, m.Mp >= d.Mp, "MP " + d.Mp, d.Desc));
                }
                Hud.ChooseFromList(items, j =>
                {
                    if (j < 0) { Retry(); return; }
                    var d = defs[ids[j]];
                    var cmd = new BattleCommand { Type = spell ? BattleCommandType.Spell : BattleCommandType.Skill, Actor = m, Id = ids[j] };
                    PickTarget(sys, d.Tgt, cmd, d.Kind == "revive");
                });
                break;
            }
            case HudCommand.Item:
            {
                var ids = sys.BattleItems();
                var reserved = new Dictionary<string, int>();
                foreach (var x in m_cmds) if (x.Type == BattleCommandType.Item && x.Id != null) { reserved.TryGetValue(x.Id, out int n); reserved[x.Id] = n + 1; }
                var items = new List<MenuEntry>();
                foreach (var id in ids)
                {
                    var d = sys.D.Items[id];
                    reserved.TryGetValue(id, out int rsv);
                    int left = Party.Items.TryGetValue(id, out int have) ? have - rsv : 0;
                    items.Add(new MenuEntry(d.Name, left > 0, "×" + left, d.Desc));
                }
                Hud.ChooseFromList(items, j =>
                {
                    if (j < 0) { Retry(); return; }
                    var d = sys.D.Items[ids[j]];
                    var cmd = new BattleCommand { Type = BattleCommandType.Item, Actor = m, Id = ids[j] };
                    PickTarget(sys, "ally", cmd, d.Kind == "revive");
                }, "つかえる道具が ない");
                break;
            }
        }
    }

    // TK pickTarget: enemy / group / ally / それ以外(全体・ランダム・自分)は対象なし
    void PickTarget(BattleSystem sys, string tgt, BattleCommand cmd, bool revive)
    {
        if (tgt == "enemy")
            PickEnemy(sys, e => { if (e == null) Retry(); else { cmd.TargetEnemy = e; Push(cmd); } });
        else if (tgt == "group")
        {
            var groups = sys.EnemyGroups();
            if (groups.Count == 1) { cmd.TargetGroup = groups[0]; Push(cmd); return; }
            var names = new List<string>();
            foreach (var g in groups) names.Add(g[0].Def.Name + (g.Count > 1 ? " ×" + g.Count : ""));
            Hud.ChooseEnemy(names, j => { if (j < 0) Retry(); else { cmd.TargetGroup = groups[j]; Push(cmd); } },
                j => { if (j >= 0 && m_view.Stage != null) m_view.Stage.BlinkEnemy(groups[j][0]); });
        }
        else if (tgt == "ally")
        {
            var b = Party.BattleM();
            Hud.ChooseAlly(j => { if (j < 0) Retry(); else { cmd.TargetAlly = b[j]; Push(cmd); } },
                revive ? (System.Func<int, bool>)(j => b[j].Hp <= 0) : (j => b[j].Hp > 0));
        }
        else Push(cmd);
    }

    void PickEnemy(BattleSystem sys, System.Action<Enemy> done)
    {
        var al = sys.AliveE();
        var names = new List<string>();
        foreach (var e in al) names.Add(e.Name);
        Hud.ChooseEnemy(names, j => done(j < 0 ? null : al[j]),
            j => { if (j >= 0 && m_view.Stage != null) m_view.Stage.BlinkEnemy(al[j]); });
    }
}
