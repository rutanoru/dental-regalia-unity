using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DentalRegalia.Battle;
using TMPro;
using UnityEngine;

/// <summary>
/// TK menu.js の openMenu / menuLoop(メニュー画面)。
/// 項目は TK と同じく4つの群(自分たち/旅/学び/設定)に色で分ける。他担当が足す項目は ExtraCommands。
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

    /// <summary>TK GRP: 項目の群(知らない項目は 1)。</summary>
    static int Group(string key)
    {
        switch (key)
        {
            case "item": case "skill": case "equip": case "status": case "tactic": case "form": return 0;
            case "study": return 2;
            case "opt": case "save": case "end": return 3;
            default: return 1;
        }
    }
    static readonly Color[] GroupColor = { new Color32(0xe0, 0xa8, 0x48, 0xff), new Color32(0x5f, 0xb2, 0xff, 0xff), new Color32(0x7f, 0xd9, 0x8a, 0xff), new Color32(0xa9, 0x9b, 0xe0, 0xff) };
    static string s_at = "";                                    // TK MENU_AT(前に選んだ項目)
    static readonly int[] s_itemAt = new int[4];                // アイテムの 分類ごとの 位置
    static int s_catAt; static readonly Dictionary<string, int> s_skillAt = new Dictionary<string, int>();

    static List<Cmd> Commands()
    {
        var baseCmds = new[] {
            ("アイテム", "item"), ("スキル", "skill"), ("装備", "equip"), ("ステータス", "status"), ("作戦", "tactic"), ("並び替え", "form"),
            ("仲間と話す", "talk"), ("ものがたり", "story"), ("会話の記録", "log"), ("学習記録", "study"), ("オプション", "opt"), ("セーブ", "save"), ("ゲーム終了", "end") };
        var list = baseCmds.Select(c => new Cmd { label = c.Item1, key = c.Item2 }).ToList();
        if (PartyStore.Difficulty == "patient") list.RemoveAll(c => c.key == "study");
        if (GoalInfo.Ready) list.Insert(list.FindIndex(c => c.key == "story"), new Cmd { label = "ちず", key = "map" });
        // TK nakama.js: 並び替えの後に なまえ・きずな(仲間に 魔物が いるとき)、仲間と話すの後に 交流、ものがたりの前に クエスト
        int fi = list.FindIndex(c => c.key == "form") + 1;
        bool hasMon = MenuBridge.IsMon != null && MenuBridge.GetMonName != null && MenuBridge.SetMonName != null && PartyStore.Current.Members.Any(m => SafeIsMon(m.Id));
        if (hasMon) list.Insert(fi++, new Cmd { label = "なまえ", key = "nkname" });
        if (MenuBridge.On(MenuBridge.BondMenuOn, MenuBridge.BondRows)) list.Insert(fi++, new Cmd { label = "きずな", key = "nkbond" });
        if (MenuBridge.On(MenuBridge.KzMenuOn, MenuBridge.KzRows)) list.Insert(list.FindIndex(c => c.key == "talk") + 1, new Cmd { label = "交流", key = "kzrel" });
        if (MenuBridge.On(MenuBridge.QuestMenuOn, MenuBridge.QuestRows)) list.Insert(list.FindIndex(c => c.key == "map" || c.key == "story"), new Cmd { label = "クエスト", key = "quest" });
        foreach (var x in ExtraCommands)
        {
            bool vis; try { vis = x.visible == null || x.visible(); } catch (Exception e) { Debug.LogException(e); vis = false; }
            if (!vis) continue;
            int at = list.FindIndex(c => c.label == (x.after ?? "")) + 1;
            if (at <= 0) at = list.FindIndex(c => c.key == "story");
            list.Insert(at, new Cmd { label = x.label, key = "extra", extra = x });
        }
        return list.OrderBy(c => Group(c.key)).ToList();
    }

    // ---------------- メニュー画面 ----------------
    static IEnumerator MenuLoop()
    {
        UIKit.Se("ok");
        while (true)
        {
            var st = UIKit.MenuStage("Menu");
            var cmds = Commands();
            string info = UIKit.Sys("<size=18>" + UIKit.Esc(UIData.CurrentPlace()) + "</size>") + "\n<size=18>プレイ時間 " + GameFlow.FormatTime(GameFlow.State.playSeconds) + "</size>";
            MenuList cmenu, members; float W = UIKit.SW, H = UIKit.SH; int nm = PartyStore.Current.Members.Count;
            if (UILayout.Portrait)
            {
                // 縦持ち: 上に仲間、下に3列の大きいボタン、その下に地名と所持金
                int rows = (cmds.Count + 2) / 3; float rh = Mathf.Max(56f, UILayout.Hit), ch = rows * rh + 20, ph = 78;
                float mh = Mathf.Min(H - ch - ph, nm * MemberRow.RowHeight(nm, H - ch - ph - 24) + 24);
                var sw = UIKit.Win(st, 0, 0, W, mh, "Status");
                var cw = UIKit.Win(st, 0, mh, W, ch, "Commands");
                var pw = UIKit.Win(st, 0, mh + ch, W - 200, ph, "Place");
                UIKit.GoldWin(st, W - 200, mh + ch, 200, ph);
                Place(pw, W - 200, info);
                members = MemberMenu(sw, false, false);
                cmenu = MenuList.Create(UIKit.Body(cw, 10, 10, 10, 10), 3, rh, 22f); cmenu.Boxed = true; cmenu.Center = true;
            }
            else if (UILayout.Touch)
            {
                // 横持ちで指: 2列の大きいボタン。右に仲間、その下に地名と所持金
                int rows = (cmds.Count + 1) / 2; const float CW = 328;
                var cw = UIKit.Win(st, 0, 0, CW, H, "Commands");
                var sw = UIKit.Win(st, CW, 0, W - CW, H - 82, "Status");
                var pw = UIKit.Win(st, CW, H - 82, W - CW - 190, 82, "Place");
                UIKit.GoldWin(st, W - 190, H - 82, 190, 82);
                Place(pw, W - CW - 190, info);
                members = MemberMenu(sw, false, true);
                cmenu = MenuList.Create(UIKit.Body(cw, 10, 10, 10, 10), 2, Mathf.Max(UILayout.Hit, Mathf.Min(78f, Mathf.Floor((H - 20) / rows))), 22f); cmenu.Boxed = true; cmenu.Center = true;
            }
            else
            {
                float cmdH = H - 60 - 84;
                var cw = UIKit.Win(st, 0, 0, 240, cmdH, "Commands");
                var sw = UIKit.Win(st, 240, 0, W - 240, H, "Status");
                UIKit.GoldWin(st, 0, H - 60, 240, 60);
                var pw = UIKit.Win(st, 0, H - 60 - 84, 240, 84, "Place");
                Place(pw, 240, info);
                members = MemberMenu(sw, false, false, nm > 4 ? 12 : 20);
                float rowH = Mathf.Min(37f, (cmdH - 20) / cmds.Count);
                cmenu = MenuList.Create(UIKit.Body(cw, 12, 10, 12, 10), 1, rowH, rowH < 30 ? 20f : rowH < 34 ? 22f : 24f, true);
            }
            cmenu.Accent = i => i < cmds.Count ? GroupColor[Group(cmds[i].key)] : Color.clear;
            int ci = Mathf.Max(0, cmds.FindIndex(c => c.label == s_at));
            var r = new Box<int>(-1);
            yield return UIKit.Select(cmenu, cmds.Select(c => new MenuEntry(c.label)).ToList(), r, new UIKit.SelectOpts { index = ci, onSel = i => { if (i >= 0 && i < cmds.Count) s_at = cmds[i].label; } });
            if (r.v < 0) { UIKit.Destroy(st); yield break; }
            s_at = cmds[r.v].label; var cmd = cmds[r.v];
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
                case "map": UIKit.Destroy(st); yield return MapScreen.Run(); break;
                case "log": UIKit.Destroy(st); yield return LogScreen.Run(); break;
                case "study": UIKit.Destroy(st); yield return AcademyService.StudyRecord(); break;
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

    static void Place(UnityEngine.UI.Image pw, float w, string info)
    {
        var t = UIKit.Text(pw.transform, info, 20, 16, 8, w - 30, 68); t.lineSpacing = 4;
        t.enableAutoSizing = true; t.fontSizeMax = 20; t.fontSizeMin = 14;
    }

    /// <summary>UIModal.CloseAll(シーン切り替え)から: 走っていたメニューを無かったことにする。</summary>
    internal static void ResetState() { IsOpen = false; s_onClose = null; s_after = null; s_close = false; }

    static IEnumerator ToTitle() { GameFlow.GoToTitle(); yield break; }

    /// <summary>メンバー一覧の窓(TK の mstat / mactor)。開かずに並べるだけ。選ぶときは PickMember。head=窓の上の見出し、note=使うとどうなるか。</summary>
    internal static MenuList MemberMenu(UnityEngine.UI.Image win, bool noExp, bool compact, float padTop = 12, Func<string> head = null, Func<PartyMember, string> note = null)
    {
        var body = UIKit.Body(win, 12, padTop, 12, 12);
        float width = win.rectTransform.sizeDelta.x - 24, room = win.rectTransform.sizeDelta.y - padTop - 12;
        TextMeshProUGUI ht = null;
        if (head != null)
        {
            ht = UIKit.Text(body, "", 19, 8, 0, width - 60, 30, TextAlignmentOptions.TopLeft); ht.textWrappingMode = TextWrappingModes.NoWrap;
            var area = UIStyle.NewRect("Area", body); UIStyle.Stretch(area, 0, 0, 0, 32); body = area; room -= 32;
        }
        float rh = MemberRow.RowHeight(PartyStore.Current.Members.Count, room);
        var ml = MenuList.Create(body, 1, rh, 24f); rh = ml.RowHeight;
        ml.RowDecorator = (i, area) =>
        {
            var ms = PartyStore.Current.Members; if (i >= ms.Count) return;
            if (i == 0 && ht != null) ht.text = UIKit.Sys(head());
            MemberRow.Build(area, ms[i], width, noExp, compact, rh, note?.Invoke(ms[i]), i >= 4);
        };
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
        if (mem.Count == 0) text = "{H}は ひとりで 考えた……。\f「" + UIData.GoalNow(q) + "」";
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
        DialogueService.Show(new[] { UIData.Sword(text) }, () => done = true);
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
        int step = GameFlow.State.step; float bw = UIKit.SW - 32, bh = UIKit.SH - 24;
        var crowns = UIData.CrownNames; var p = PartyStore.Current;
        // 下: 聖冠と戦闘の数(TK: 聖冠の名前を並べ、手に入れた物を明るく)
        var sb = new System.Text.StringBuilder(UIKit.Sys("聖冠")).Append("\n<size=16>");
        for (int i = 0; i < crowns.Length; i++)
        {
            bool on = GameFlow.State.HasFlag("crown" + i);
            sb.Append(on ? "<nobr><mark=#f0c85059><color=#ffffff>" : "<nobr><mark=#ffffff14><color=#888899>").Append(" ").Append(UIKit.Esc(crowns[i])).Append(" </color></mark></nobr>  ");
        }
        sb.Append("</size>\n").Append(UIKit.Sys("戦闘 " + p.Battles + "回　倒した魔物 " + p.Kills + "体"));
        var foot = UIKit.Text(w.transform, sb.ToString(), 20, 16, 0, bw, 10); foot.lineSpacing = 8; foot.ForceMeshUpdate();
        float fh = foot.preferredHeight + 6; UIKit.PlaceTL(foot.rectTransform, 16, UIKit.SH - 14 - fh, bw, fh);
        // 上: 章・目的・あらすじ(長ければ送る)
        string body = "<size=22><color=" + UIKit.Hex(UIStyle.TitleColor) + ">" + UIKit.Esc(UIData.StepChapter(step)) + "</color></size>\n<size=22>" + UIKit.Sys("目的") + " " + UIKit.Esc(UIData.GoalNow(step)) + "</size>\n<size=10>\n</size>"
            + (UIData.Story == null ? UIKit.Dim("(物語のデータ story.json が まだ ありません)") : UIKit.Esc(UIData.Synopsis(step)));
        var sc = ScrollArea.Text(w.transform, body, 20, 16, 12, bw - (UILayout.Portrait ? 0 : 40), bh - fh - 14, 14);
        yield return WaitKey(w.gameObject, sc);
        UIKit.Destroy(st);
    }

    /// <summary>TK waitKey: 決定・取消・タップで閉じる。</summary>
    internal static IEnumerator WaitKey(GameObject tapTarget, ScrollArea scroll = null)
    {
        bool tapped = false;
        var tap = tapTarget.AddComponent<TapCatcher>(); tap.onTap = () => tapped = true;
        int open = Time.frameCount;
        while (true)
        {
            yield return null;
            if (Time.frameCount == open) continue;
            if (scroll != null) scroll.Keys();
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
        ExtraCommands.Clear(); StoryPages.Clear(); s_at = ""; s_catAt = 0; Array.Clear(s_itemAt, 0, 4); s_skillAt.Clear();
    }
}

/// <summary>タップを受ける(窓のどこを押しても閉じる用)。</summary>
public class TapCatcher : MonoBehaviour, UnityEngine.EventSystems.IPointerClickHandler
{
    public Action onTap;
    public void OnPointerClick(UnityEngine.EventSystems.PointerEventData e) { onTap?.Invoke(); }
}
