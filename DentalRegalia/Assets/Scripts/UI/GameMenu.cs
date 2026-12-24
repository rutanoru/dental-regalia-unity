using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DentalRegalia.Battle;
using TMPro;
using UnityEngine;

/// <summary>
/// TK menu.js の openMenu / menuLoop(メニュー画面)。
/// 項目: アイテム・スキル・装備・ステータス・並び替え・仲間と話す・ものがたり・オプション・セーブ・ゲーム終了
/// (TK の「学習記録」(国試の問題)は Unity 版に問題が無いので出さない。他担当が足す項目は ExtraCommands)。
/// World は取消キーで GameMenu.Open() を呼ぶ。開いている間 UIModal.AnyOpen が true。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static partial class GameMenu
{
    public static bool IsOpen { get; private set; }

    // ---------------- 他担当がつなぐ口 ----------------
    /// <summary>テレポ(キメラの翼・ルーラ相当)の行き先(表示名, 値)。null を返す/未登録なら「ここでは 使えない」(TK warpMenu)。World が登録。</summary>
    public static Func<IList<KeyValuePair<string, string>>> WarpTargets;
    /// <summary>テレポの実行(メニューを閉じた後に呼ぶ。TK warpTo)。World が登録。</summary>
    public static Action<string> WarpTo;
    /// <summary>今ダンジョンの中か(TK CUR.kind === 'dungeon')。World が登録。</summary>
    public static Func<bool> InDungeon;
    /// <summary>ダンジョン脱出(メニューを閉じた後に呼ぶ。TK escapeDungeon)。World が登録。</summary>
    public static Action EscapeDungeon;
    /// <summary>並び替えの後(TK gatherFollowers)。World が登録。</summary>
    public static Action PartyOrderChanged;

    /// <summary>他担当が足すメニュー項目(TK の nakama/quest 等の差しこみに当たる)。after の項目の後に入る(null なら「ものがたり」の前)。</summary>
    public sealed class ExtraCommand
    {
        public string label, after;
        public Func<bool> visible;
        /// <summary>メニューを閉じずに走らせる画面(終わったらメニューに戻る)。</summary>
        public Func<IEnumerator> run;
        /// <summary>true ならメニューを閉じてから run を走らせる(TK partyTalk のように)。</summary>
        public bool closeMenu;
    }
    public static readonly List<ExtraCommand> ExtraCommands = new List<ExtraCommand>();

    /// <summary>「ものがたり」に足す頁(TK sidestory の 旅の記録・手記)。あれば「本編の あらすじ」と並べて選ばせる。</summary>
    public sealed class StoryPage { public string label; public Func<bool> visible; public Func<IEnumerator> run; }
    public static readonly List<StoryPage> StoryPages = new List<StoryPage>();

    static Action s_onClose;
    static Func<IEnumerator> s_after;    // TK MENU_ACTION(メニューを閉じた後に走らせる)
    static bool s_close;                  // TK MENU_CLOSE

    /// <summary>メニューを開く。閉じたら onClose。</summary>
    public static void Open(Action onClose = null)
    {
        if (IsOpen) return;
        IsOpen = true;
        s_onClose = onClose;
        UIModal.Begin(typeof(GameMenu));
        UIModal.Run(OpenRoutine());
    }

    static IEnumerator OpenRoutine()
    {
        s_close = false; s_after = null;
        yield return MenuLoop();
        s_close = false;
        var after = s_after; s_after = null;
        if (after != null) yield return after();
        PartyStore.Commit();
        IsOpen = false;
        UIModal.End(typeof(GameMenu));
        var cb = s_onClose; s_onClose = null;
        cb?.Invoke();
    }

    struct Cmd { public string label, key; public ExtraCommand extra; }

    static List<Cmd> Commands()
    {
        var baseCmds = new[] {
            ("アイテム", "item"), ("スキル", "skill"), ("装備", "equip"), ("ステータス", "status"), ("作戦", "tactic"), ("並び替え", "form"),
            ("仲間と話す", "talk"), ("ものがたり", "story"), ("オプション", "opt"), ("セーブ", "save"), ("ゲーム終了", "end") };
        var list = baseCmds.Select(c => new Cmd { label = c.Item1, key = c.Item2 }).ToList();
        // TK nakama.js: 並び替えの後に なまえ・きずな(仲間に 魔物が いるとき)、仲間と話すの後に 交流、ものがたりの前に クエスト
        int fi = list.FindIndex(c => c.key == "form") + 1;
        bool hasMon = MenuBridge.IsMon != null && MenuBridge.GetMonName != null && MenuBridge.SetMonName != null && PartyStore.Current.Members.Any(m => SafeIsMon(m.Id));
        if (hasMon) list.Insert(fi++, new Cmd { label = "なまえ", key = "nkname" });
        if (MenuBridge.On(MenuBridge.BondMenuOn, MenuBridge.BondRows)) list.Insert(fi++, new Cmd { label = "きずな", key = "nkbond" });
        if (MenuBridge.On(MenuBridge.KzMenuOn, MenuBridge.KzRows)) list.Insert(list.FindIndex(c => c.key == "talk") + 1, new Cmd { label = "交流", key = "kzrel" });
        if (MenuBridge.On(MenuBridge.QuestMenuOn, MenuBridge.QuestRows)) list.Insert(list.FindIndex(c => c.key == "story"), new Cmd { label = "クエスト", key = "quest" });
        foreach (var x in ExtraCommands)
        {
            bool vis; try { vis = x.visible == null || x.visible(); } catch (Exception e) { Debug.LogException(e); vis = false; }
            if (!vis) continue;
            int at = list.FindIndex(c => c.label == (x.after ?? "")) + 1;
            if (at <= 0) at = list.FindIndex(c => c.key == "story");
            list.Insert(at, new Cmd { label = x.label, key = "extra", extra = x });
        }
        return list;
    }

    // ---------------- メニュー画面 ----------------
    static IEnumerator MenuLoop()
    {
        UIKit.Se("ok");
        int ci = 0;
        while (true)
        {
            var st = UIKit.MenuStage("Menu");
            float cmdH = UIKit.SH - 70 - 96;
            var cw = UIKit.Win(st, 0, 0, 240, cmdH, "Commands");
            var sw = UIKit.Win(st, 240, 0, UIKit.SW - 240, UIKit.SH, "Status");
            var gw = UIKit.GoldWin(st, 0, UIKit.SH - 70, 240, 70);
            var pw = UIKit.Win(st, 0, UIKit.SH - 70 - 96, 240, 96, "Place");
            var place = UIKit.Text(pw.transform, UIKit.Sys("<size=18>" + UIKit.Esc(UIData.CurrentPlace()) + "</size>") + "\n<size=18>プレイ時間 " + GameFlow.FormatTime(GameFlow.State.playSeconds) + "</size>",
                20, 16, 12, 208, 72);
            place.lineSpacing = 10;
            var members = MemberMenu(sw, false, false, 20);
            var cmds = Commands();
            float rowH = Mathf.Min(37f, (cmdH - 24) / cmds.Count);
            var cmenu = MenuList.Create(UIKit.Body(cw, 12, 10, 12, 10), 1, rowH, rowH < 34 ? 22f : 24f);
            var r = new Box<int>(-1);
            yield return UIKit.Select(cmenu, cmds.Select(c => new MenuEntry(c.label)).ToList(), r, new UIKit.SelectOpts { index = ci });
            if (r.v < 0) { UIKit.Destroy(st); yield break; }
            ci = r.v; var cmd = cmds[r.v];
            switch (cmd.key)
            {
                case "item": UIKit.Destroy(st); yield return ItemScene(); break;
                case "skill":
                case "equip":
                case "status":
                    {
                        var mi = new Box<int>(-1);
                        yield return PickMember(members, mi);
                        UIKit.Destroy(st);
                        if (mi.v < 0) continue;
                        if (cmd.key == "skill") yield return SkillScene(mi.v);
                        else if (cmd.key == "equip") yield return EquipScene(mi.v);
                        else yield return StatusScene(mi.v);
                        break;
                    }
                case "tactic":
                    {
                        // TK menu.js: tacticScene(false)。上に 説明窓 72、下に 一覧(partyM 全員)
                        UIKit.Destroy(st);
                        var ts = UIKit.MenuStage("Tactic");
                        var hw = UIKit.Win(ts, 0, 0, UIKit.SW, 72, "TacHelp");
                        var lw = UIKit.Win(ts, 0, 72, UIKit.SW, UIKit.SH - 72, "TacList");
                        yield return TacticScene.Run(PartyStore.Current, PartyStore.Current.Members, hw.rectTransform, lw.rectTransform, PartyStore.Commit);
                        UIKit.Destroy(ts);
                        break;
                    }
                case "form": yield return Formation(members); UIKit.Destroy(st); PartyStore.Commit(); try { PartyOrderChanged?.Invoke(); } catch (Exception e) { Debug.LogException(e); } break;
                case "talk": UIKit.Destroy(st); s_after = PartyTalk; s_close = true; break;
                case "nkname": yield return RenameScene(members); UIKit.Destroy(st); break;
                case "nkbond": UIKit.Destroy(st); yield return BondScene(MenuBridge.BondRows, MenuBridge.BondTalk, 300, "きずな", "絆を 深められる 仲間が いない。"); break;
                case "kzrel": UIKit.Destroy(st); yield return BondScene(MenuBridge.KzRows, MenuBridge.KzTalk, 330, null, "まだ 交流できる 人が いない。"); break;
                case "quest": UIKit.Destroy(st); yield return QuestScene(); break;
                case "story": UIKit.Destroy(st); yield return StoryScene(); break;
                case "opt": UIKit.Destroy(st); yield return OptionScreen.Run(true); break;
                case "save": UIKit.Destroy(st); yield return SaveScreen.Run(false, null); break;
                case "end":
                    {
                        UIKit.Destroy(st);
                        var yes = new Box<int>(1);
                        yield return ChoiceService.AskRoutine("タイトルに戻りますか?\n(セーブしていない進行は失われます)", new[] { "はい", "いいえ" }, 1, true, null, yes);
                        if (yes.v == 0) { s_close = true; s_after = () => ToTitle(); }
                        break;
                    }
                case "extra":
                    UIKit.Destroy(st);
                    if (cmd.extra.closeMenu) { s_after = cmd.extra.run; s_close = true; }
                    else if (cmd.extra.run != null) yield return cmd.extra.run();
                    break;
            }
            if (s_close) yield break;
        }
    }

    /// <summary>UIModal.CloseAll(シーン切り替え)から: 走っていたメニューを無かったことにする。</summary>
    internal static void ResetState() { IsOpen = false; s_onClose = null; s_after = null; s_close = false; }

    static IEnumerator ToTitle() { GameFlow.GoToTitle(); yield break; }

    /// <summary>メンバー一覧の窓(TK の mstat / mactor)。開かずに並べるだけ。選ぶときは PickMember。</summary>
    internal static MenuList MemberMenu(UnityEngine.UI.Image win, bool noExp, bool compact, float padTop = 12)
    {
        var body = UIKit.Body(win, 12, padTop, 12, 12);
        float width = win.rectTransform.sizeDelta.x - 24;
        var ml = MenuList.Create(body, 1, MemberRow.Height, 24f);
        ml.RowDecorator = (i, area) => { var ms = PartyStore.Current.Members; if (i < ms.Count) MemberRow.Build(area, ms[i], width, noExp, compact); };
        RefreshMembers(ml);
        return ml;
    }

    internal static void RefreshMembers(MenuList ml)
    {
        int keep = ml.Cursor;
        ml.SetItems(PartyStore.Current.Members.Select(m => new MenuEntry("")).ToList());
        ml.SetCursor(keep);
    }

    /// <summary>TK pickMember。r.v にメンバーの番号(取消は -1)。</summary>
    internal static IEnumerator PickMember(MenuList ml, Box<int> r, int index = 0, bool keep = false)
    {
        yield return UIKit.Select(ml, PartyStore.Current.Members.Select(m => new MenuEntry("")).ToList(), r,
            new UIKit.SelectOpts { index = index, keep = keep, tapOnce = false });
    }

    // ---------------- 並び替え(TK formation) ----------------
    static IEnumerator Formation(MenuList ml)
    {
        var p = PartyStore.Current;
        if (p.Members.Count < 2) { UIKit.Se("buzzer"); yield break; }
        while (true)
        {
            var a = new Box<int>(-1);
            yield return PickMember(ml, a, 0, true);
            if (a.v < 0) yield break;
            ml.PendingIndex = a.v;
            var b = new Box<int>(-1);
            yield return PickMember(ml, b, a.v);
            ml.PendingIndex = -1;
            if (b.v < 0) continue;
            if (a.v != b.v)
            {
                var ms = p.Members; var t = ms[a.v]; ms[a.v] = ms[b.v]; ms[b.v] = t;
                UIKit.Se("equip");
                RefreshMembers(ml);
            }
        }
    }

    // ---------------- 仲間と話す(TK main.js partyTalk) ----------------
    static IEnumerator PartyTalk()
    {
        int q = GameFlow.State.step;
        var p = PartyStore.Current;
        var mem = p.Members.Skip(1).Where(m => m.Hp > 0).ToList();
        string text;
        if (mem.Count == 0) text = "{H}は ひとりで 考えた……。\f「" + UIData.StepGoal(q) + "」";
        else
        {
            var txt = new List<string>();
            foreach (var m in mem)
            {
                var T2 = UIData.PartyTalk(m.Id);
                if (T2 == null) continue;
                string l = (string)T2[q.ToString()];
                if (string.IsNullOrEmpty(l)) for (int k = q; k >= q - 1 && k >= 0; k--) { var x = (string)T2[k.ToString()]; if (!string.IsNullOrEmpty(x)) { l = x; break; } }
                txt.Add(!string.IsNullOrEmpty(l) ? l : ((string)T2["def"] ?? (p.Name(m) + "「……。」")));
            }
            text = string.Join("\f", txt);
        }
        if (string.IsNullOrEmpty(text)) yield break;
        bool done = false;
        DialogueService.Show(new[] { text }, () => done = true);
        while (!done) yield return null;
    }

    // ---------------- ものがたり(TK storyScene。sidestory の頁があれば選ばせる) ----------------
    static IEnumerator StoryScene()
    {
        while (true)
        {
            // TK sidestory storyMenu: 本編の あらすじ / 旅の記録 / 手記を読む(頁が あるとき)/ とじる。StoryPages は その後に 足す
            var acts = new List<KeyValuePair<string, Func<IEnumerator>>> { new KeyValuePair<string, Func<IEnumerator>>("本編の あらすじ", Synopsis) };
            if (MenuBridge.JournalRows != null) acts.Add(new KeyValuePair<string, Func<IEnumerator>>("旅の記録", JournalScene));
            if (JournalPages() > 0) acts.Add(new KeyValuePair<string, Func<IEnumerator>>("手記を読む", ReadJournalMenu));
            foreach (var x in StoryPages.Where(x => { try { return x.visible == null || x.visible(); } catch { return false; } }))
                acts.Add(new KeyValuePair<string, Func<IEnumerator>>(x.label, x.run));
            if (acts.Count == 1) { yield return Synopsis(); yield break; }
            var opts = acts.Select(a => a.Key).ToList(); opts.Add("とじる");
            var c = new Box<int>(-1);
            yield return ChoiceService.AskRoutine("どれを 見ますか?", opts.ToArray(), opts.Count - 1, true, null, c);
            if (c.v >= 0 && c.v < acts.Count) { IEnumerator e = null; try { e = acts[c.v].Value(); } catch (Exception ex) { Debug.LogException(ex); } if (e != null) yield return e; }
            else yield break;
        }
    }

    static IEnumerator Synopsis()
    {
        var st = UIKit.MenuStage("Story");
        var w = UIKit.Win(st, 0, 0, UIKit.SW, UIKit.SH, "Story");
        int step = GameFlow.State.step;
        var body = UIKit.Body(w);
        float y = 0;
        var ttl = UIKit.Text(body, UIKit.Esc(UIData.StepChapter(step)), 22, 0, y, 784, 32, TextAlignmentOptions.TopLeft, UIStyle.TitleColor); y += 38;
        var goal = UIKit.Text(body, UIKit.Sys("目的") + " " + UIKit.Esc(UIData.StepGoal(step)), 22, 0, y, 784, 64);
        goal.ForceMeshUpdate(); y += Mathf.Max(34, goal.preferredHeight) + 12;
        var syn = UIKit.Text(body, UIKit.Esc(UIData.Synopsis(step)), 20, 0, y, 784, 330);
        syn.lineSpacing = 14;
        if (UIData.Story == null) syn.text = UIKit.Dim("(物語のデータ story.json が まだ ありません)");

        // 聖冠と戦闘の数(TK: 聖冠の名前を並べ、手に入れた物を明るく)
        float by = 600 - 24 - 30 - 64;
        UIKit.Text(body, UIKit.Sys("聖冠"), 20, 0, by, 200, 28);
        var crowns = UIData.CrownNames;
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < crowns.Length; i++)
        {
            bool on = GameFlow.State.HasFlag("crown" + i);
            sb.Append(on ? "<mark=#f0c85059><color=#ffffff>" : "<mark=#ffffff14><color=#888899>").Append(" ").Append(UIKit.Esc(crowns[i])).Append(" </color></mark>  ");
        }
        UIKit.Text(body, sb.ToString(), 16, 0, by + 30, 784, 50);
        var p = PartyStore.Current;
        UIKit.Text(body, UIKit.Sys("戦闘 " + p.Battles + "回　倒した魔物 " + p.Kills + "体"), 20, 0, 600 - 24 - 30, 784, 28);
        yield return WaitKey(w.gameObject);
        UIKit.Destroy(st);
    }

    /// <summary>TK waitKey: 決定・取消・タップで閉じる。</summary>
    internal static IEnumerator WaitKey(GameObject tapTarget)
    {
        bool tapped = false;
        var tap = tapTarget.AddComponent<TapCatcher>(); tap.onTap = () => tapped = true;
        int open = Time.frameCount;
        while (true)
        {
            yield return null;
            if (Time.frameCount == open) continue;
            if (WorldInput.ConfirmDown || WorldInput.CancelDown || tapped) break;
        }
        UIKit.Se("cancel");
        WorldInput.Consume();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        IsOpen = false; s_onClose = null; s_after = null; s_close = false;
        WarpTargets = null; WarpTo = null; InDungeon = null; EscapeDungeon = null; PartyOrderChanged = null;
        ExtraCommands.Clear(); StoryPages.Clear();
    }
}

/// <summary>タップを受ける(窓のどこを押しても閉じる用)。</summary>
public class TapCatcher : MonoBehaviour, UnityEngine.EventSystems.IPointerClickHandler
{
    public Action onTap;
    public void OnPointerClick(UnityEngine.EventSystems.PointerEventData e) { onTap?.Invoke(); }
}
