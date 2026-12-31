using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

/// <summary>
/// 主人公の名前の入力(TK main.js nameInput: 「主人公の名前を 入力してください」、6文字まで、初期値 アリア)。
/// TK は HTML の入力欄だが、WebGL では日本語入力(IME)が使えないので、文字表から選ぶ形にした
/// (キーボード・パッド・タッチのどれでも入れられる)。取消は1文字消す/空なら戻る。
/// </summary>
public static class NameEntry
{
    public const int MaxLen = 6;

    // 文字表(空文字は空き)。かな・カナ・英数の3つ
    static readonly string[] Hira =
    {
        "あ","い","う","え","お","か","き","く","け","こ",
        "さ","し","す","せ","そ","た","ち","つ","て","と",
        "な","に","ぬ","ね","の","は","ひ","ふ","へ","ほ",
        "ま","み","む","め","も","や","ゆ","よ","わ","ん",
        "ら","り","る","れ","ろ","を","ゃ","ゅ","ょ","っ",
        "が","ぎ","ぐ","げ","ご","ざ","じ","ず","ぜ","ぞ",
        "だ","ぢ","づ","で","ど","ば","び","ぶ","べ","ぼ",
        "ぱ","ぴ","ぷ","ぺ","ぽ","ぁ","ぃ","ぅ","ぇ","ぉ",
    };
    static readonly string[] Alnum =
    {
        "A","B","C","D","E","F","G","H","I","J",
        "K","L","M","N","O","P","Q","R","S","T",
        "U","V","W","X","Y","Z","・","ー","!","?",
        "a","b","c","d","e","f","g","h","i","j",
        "k","l","m","n","o","p","q","r","s","t",
        "u","v","w","x","y","z","0","1","2","3",
        "4","5","6","7","8","9","&","~","☆","♪",
        "","","","","","","","","","",
    };
    static readonly string[] Controls = { "かな", "カナ", "英数", "次の字", "", "", "ー", "消す", "", "決定" };

    static string[] Kata => Hira.Select(h => h.Length == 1 && h[0] >= 'ぁ' && h[0] <= 'ゖ' ? ((char)(h[0] + 0x60)).ToString() : h).ToArray();

    /// <summary>r.v に名前(戻るなら null)。</summary>
    public static IEnumerator Run(string initial, Box<string> r) => Run(initial, r, "主人公の名前を 入力してください", null, MaxLen, false, null);

    /// <summary>
    /// 汎用: title(見出し)、note(見出しの下の小さい説明。null 可)、maxLen、allowEmpty(空で決定できる)、
    /// validate(エラー文を返す。null/"" なら OK)。取消で 空の欄なら r.v は そのまま(null)。
    /// </summary>
    public static IEnumerator Run(string initial, Box<string> r, string title, string note, int maxLen, bool allowEmpty, System.Func<string, string> validate)
    {
        int MaxLen = maxLen;
        r.v = null;
        string name = initial ?? "";
        int page = 1;   // 0=かな 1=カナ 2=英数(初期値 アリア に合わせてカナ)
        var st = UIKit.Stage(UIRoot.Instance.OverlayLayer, "NameEntry"); UIModal.Track(st);
        // 縦持ちは 5列。指の端末では 1マス 44px 以上に し、入りきらない 字は「次の字」で めくる
        bool port = UILayout.Portrait; int Cols = port ? 5 : 10; float WW = port ? UIKit.SW - 12 : 740, WH = port ? UIKit.SH - 12 : 576;
        float rh = Mathf.Max(47f, UILayout.Hit); int cRows = Controls.Length / Cols, per = Cols * Mathf.Max(1, Mathf.Min(80 / Cols, Mathf.FloorToInt((WH - 148f) / rh) - cRows)), sub = 0;
        var w = UIKit.Win(st, (UIKit.SW - WW) / 2, port ? 6 : 24, WW, WH, "Name");
        UIKit.Text(w.transform, UIKit.Esc(title), 22, 20, 14, WW - 40, 32, TextAlignmentOptions.TopLeft, UIStyle.TitleColor);
        var err = UIKit.Text(w.transform, note != null ? UIKit.Dim(UIKit.Esc(note)) : "", port ? 14 : 16, 20, 114, WW - 40, 26);
        err.enableAutoSizing = true; err.fontSizeMin = 11; err.fontSizeMax = 16;
        float sw = Mathf.Min(60f, (WW - 24) / MaxLen);
        // 名前の欄(6マス)
        var slots = new TextMeshProUGUI[MaxLen];
        for (int i = 0; i < MaxLen; i++)
        {
            var bg = UIStyle.MakeImage("Slot" + i, w.transform, UIStyle.PanelSprite, new Color(0.13f, 0.17f, 0.4f, 1f));
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            UIKit.PlaceTL(bg.rectTransform, WW / 2 - MaxLen * sw / 2 + i * sw, 56, sw - 6, 56);
            slots[i] = UIStyle.MakeText("Ch", bg.transform, "", 34, TextAlignmentOptions.Center);
            UIStyle.Stretch(slots[i].rectTransform);
        }
        var area = UIStyle.NewRect("Grid", w.transform); UIStyle.Stretch(area, port ? 8 : 20, 8, port ? 8 : 20, 140);
        var menu = MenuList.Create(area, Cols, rh, 28f);
        System.Action draw = () =>
        {
            for (int i = 0; i < MaxLen; i++)
            {
                slots[i].text = i < name.Length ? name[i].ToString() : "";
                slots[i].color = Color.white;
            }
        };
        System.Func<string[]> table = () => page == 0 ? Hira : page == 1 ? Kata : Alnum;
        int idx = 0;
        while (true)
        {
            draw();
            var full = table(); int subs = Mathf.CeilToInt(full.Count(x => x.Length > 0) / (float)per); if (sub >= subs) sub = 0;
            var chars = full.Skip(sub * per).Take(per).ToArray(); if (chars.Length < per) chars = chars.Concat(Enumerable.Repeat("", (Cols - chars.Length % Cols) % Cols)).ToArray();
            var items = new List<MenuEntry>();
            foreach (var c in chars) items.Add(new MenuEntry(c.Length > 0 ? "<align=center>" + c + "</align>" : "", c.Length > 0));
            for (int i = 0; i < Controls.Length; i++)
            {
                var c = Controls[i]; if (c == "次の字" && subs < 2) c = "";
                bool cur = (i == 0 && page == 0) || (i == 1 && page == 1) || (i == 2 && page == 2);
                items.Add(new MenuEntry(c.Length == 0 ? "" : "<align=center><size=19>" + (cur ? "<color=#ffe9a0>" + c + "</color>" : c) + "</size></align>", c.Length > 0));
            }
            if (idx == -1000) idx = chars.Length + 3;   // めくったら、また「次の字」の 上に
            idx = Mathf.Clamp(idx, 0, items.Count - 1);
            var pick = new Box<int>(-1);
            bool canceled = false;
            var sel = UIKit.Select(menu, items, pick, new UIKit.SelectOpts { index = idx, tapOnce = true });
            while (sel.MoveNext()) yield return sel.Current;
            if (pick.v < 0) canceled = true;
            if (canceled)
            {
                if (name.Length > 0) { name = name.Substring(0, name.Length - 1); continue; }
                break;
            }
            idx = pick.v;
            if (pick.v < chars.Length) { if (name.Length < MaxLen) name += chars[pick.v]; else UIKit.Se("buzzer"); if (name.Length >= MaxLen) idx = chars.Length + Controls.Length - 1; continue; }
            var ctl = Controls[pick.v - chars.Length];
            if (ctl == "かな") { page = 0; sub = 0; }
            else if (ctl == "カナ") { page = 1; sub = 0; }
            else if (ctl == "英数") { page = 2; sub = 0; }
            else if (ctl == "次の字") { sub = subs > 0 ? (sub + 1) % subs : 0; idx = -1000; }
            else if (ctl == "ー") { if (name.Length < MaxLen) name += "ー"; }
            else if (ctl == "消す") { if (name.Length > 0) name = name.Substring(0, name.Length - 1); }
            else if (ctl == "決定")
            {
                var v = name.Trim();
                if (v.Length == 0 && !allowEmpty) { UIKit.Se("buzzer"); continue; }
                string e = null; try { e = validate?.Invoke(v); } catch (System.Exception ex) { Debug.LogException(ex); }
                if (!string.IsNullOrEmpty(e)) { UIKit.Se("buzzer"); err.text = "<color=#ffb0a0>" + UIKit.Esc(e) + "</color>"; continue; }
                r.v = v; break;
            }
        }
        UIKit.Destroy(st);
    }
}
