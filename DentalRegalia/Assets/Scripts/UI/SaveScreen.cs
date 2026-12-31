using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;

/// <summary>
/// TK menu.js saveScene(セーブ / ロード)。ファイル1〜3(ロードの時はオートも)。
/// 行: 「ファイルN」・仲間の顔・主人公名 Lv・章・場所 プレイ時間。上書きは確認する。
/// セーブの時は最後に「ふっかつのじゅもん」(ブラウザの記録が消えても再開できる控え)。
/// </summary>
public static class SaveScreen
{
    /// <summary>loadMode=false: セーブ(r.v = セーブしたら 1、やめたら 0)。true: ロードする枠を選ぶ(r.v = 枠、やめたら -1)。</summary>
    public static IEnumerator Run(bool loadMode, Box<int> r)
    {
        var st = UIKit.MenuStage(loadMode ? "Load" : "Save");
        var help = UIKit.HelpWin(st, 0, 0, UIKit.SW, 72, loadMode ? "どのファイルをロードしますか?" : "どのファイルにセーブしますか?");
        var lw = UIKit.Win(st, 0, 72, UIKit.SW, UIKit.SH - 72, "Slots");
        var menu = MenuList.Create(UIKit.Body(lw, 12, 10, 12, 10), 1, RowH, 24f);
        int n = loadMode ? GameFlow.SlotCount : GameFlow.FileSlots;
        var infos = new SaveData[n];
        menu.RowDecorator = (i, area) => { if (i < n) BuildRow(area, i, infos[i]); else JumonRow(area); };
        int result = loadMode ? -1 : 0;
        while (true)
        {
            for (int i = 0; i < n; i++) infos[i] = GameFlow.PeekSlot(i);
            var items = Enumerable.Range(0, n).Select(i => new MenuEntry("", !loadMode || infos[i] != null)).ToList(); if (!loadMode) items.Add(new MenuEntry(""));
            var c = new Box<int>(-1);
            int start = Mathf.Min(n - 1, GameFlow.LastFileSlot);
            if (loadMode) { int latest = GameFlow.LatestSlot(); if (latest >= 0) start = latest; }
            yield return UIKit.Select(menu, items, c, new UIKit.SelectOpts { index = start, tapOnce = false });
            if (c.v < 0) break;
            if (c.v == n) { yield return JumonScreen.Show(); continue; }
            if (loadMode) { UIKit.Se("save"); result = c.v; break; }
            if (infos[c.v] != null)
            {
                var yes = new Box<int>(1);
                yield return ChoiceService.AskRoutine("ファイル" + (c.v + 1) + "に 上書きしますか?", new[] { "はい", "いいえ" }, 1, true, null, yes);
                if (yes.v != 0) continue;
            }
            if (GameFlow.SaveSlot(c.v)) { UIKit.Se("save"); UIKit.Toast("セーブしました"); result = 1; }
            else { UIKit.Se("buzzer"); UIKit.Toast("セーブできませんでした(ブラウザの保存領域)"); }
            break;
        }
        UIKit.Destroy(st);
        if (r != null) r.v = result;
    }

    static float RowH => UILayout.Portrait ? 132f : 124f;

    static void JumonRow(RectTransform area)
    {
        bool port = UILayout.Portrait; float x = port ? 110 : 140, W = UIKit.SW - 32 - x;
        var a = UIKit.Text(area, "じゅもん", port ? 21 : 24, port ? 8 : 12, 0, 120, RowH, TextAlignmentOptions.MidlineLeft); a.color = UIStyle.TitleColor;
        UIKit.Text(area, "<b>ふっかつのじゅもん</b>\n<size=18>記録が 消えても タイトルで" + (port ? "\n" : " ") + "入力して 再開できる 控え</size>", 22, x, 0, W, RowH, TextAlignmentOptions.MidlineLeft);
    }

    static void BuildRow(RectTransform area, int i, SaveData d)
    {
        string lb = i == GameFlow.AutoSlot ? "オート" : "ファイル" + (i + 1);
        bool port = UILayout.Portrait; float W = UIKit.SW - 24, H = RowH;
        UIKit.Text(area, UIKit.Sys(lb), port ? 21 : 24, port ? 8 : 12, port ? 6 : 0, 120, port ? 30 : H, TextAlignmentOptions.MidlineLeft);
        // 区切り線(TK .msave .row の border-bottom)
        var line = UIStyle.MakeImage("Line", area, UIStyle.WhiteSprite, new Color(1, 1, 1, 0.04f));
        line.rectTransform.anchorMin = new Vector2(0, 0); line.rectTransform.anchorMax = new Vector2(1, 0); line.rectTransform.pivot = new Vector2(0.5f, 0);
        line.rectTransform.sizeDelta = new Vector2(0, 1); line.rectTransform.anchoredPosition = Vector2.zero;
        if (d == null) { UIKit.Text(area, UIKit.Dim("ー 空き ー"), 24, 140, 0, W - 150, H, TextAlignmentOptions.MidlineLeft); return; }
        // 仲間の顔(TK svp: 72px)と 主人公の Lv
        var ids = new List<string>(); int lv = 1;
        try
        {
            var o = JObject.Parse(string.IsNullOrEmpty(d.partyJson) ? "{}" : d.partyJson);
            if (o["members"] is JArray ms)
                foreach (var m in ms) { var id = (string)m["id"]; ids.Add(id); if (id == "hero" && m["lv"] != null) lv = (int)m["lv"]; }
        }
        catch { }
        if (ids.Count == 0) ids.Add("hero");
        float fx = port ? 8 : 140, fs = port ? 56 : 72;
        foreach (var id in ids.Take(4)) { UIKit.Face(area, id, fx, port ? 48 : 26, fs); fx += fs + (port ? 2 : 4); }
        float tx = port ? 252 : Mathf.Max(fx + 14, 140 + 250 + 18);
        string place = !string.IsNullOrEmpty(d.placeName) ? d.placeName : UIData.MapName(d.mapId);
        var t = UIKit.Text(area, "<b>" + UIKit.Esc(d.heroName) + "</b> Lv" + lv + "\n<size=18>" + UIKit.Esc(UIData.StepChapter(d.step)) + "</size>\n<size=18>" +
            UIKit.Esc(place) + "　" + GameFlow.FormatTime(d.playSeconds) + "</size>", 20, tx, port ? 8 : 14, W - 8 - tx, port ? 116 : 100, TextAlignmentOptions.MidlineLeft);
        t.lineSpacing = 4;
    }
}
