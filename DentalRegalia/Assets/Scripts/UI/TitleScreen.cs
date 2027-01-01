using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// タイトル画面(Assets/Scenes/Title.unity に置く)。TK の main.js の renderTitle / titleScreen に合わせる:
/// 絵(題字入り)をぼかした背景の上に置き、下の帯にひとこと。最初は「タップ/キーでスタート」、
/// 押したら左下にメニュー(はじめから / つづきから)。
/// </summary>
public class TitleScreen : MonoBehaviour
{
    [SerializeField] Sprite titleSprite;   // TK main.js の TITLE_PIC(Assets/UI/Title.jpg)

    const string Tagline = "歯科医師国家試験 学習RPG ― HD-2D版";
    const string PressStart = "画面をタップ / キーを押してスタート";

    TextMeshProUGUI m_press;
    RectTransform m_menuWin;
    MenuList m_menu;
    bool m_started;

    Sprite m_badge;
    /// <summary>学院の 徽章(TK .tbadge)。</summary>
    Sprite Badge()
    {
        if (m_badge != null) return m_badge;
        var t = TkTexture.Load("drmap/badge"); if (t == null) return null;
        return m_badge = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), t.width);
    }

    void Start()
    {
        var canvas = UIStyle.CreateCanvas("TitleCanvas", 10, transform);
        UILayout.Attach(canvas);
        var root = (RectTransform)canvas.transform;

        // 背景: 同じ絵を画面いっぱいに広げて暗く(TK は縮小→拡大でぼかし、rgba(6,8,28,.45) を重ねる)
        var bg = UIStyle.MakeImage("Back", root, titleSprite, new Color(0.42f, 0.42f, 0.5f, 1f));
        UIStyle.Stretch(bg.rectTransform);
        if (titleSprite != null)
        {
            var f = bg.gameObject.AddComponent<AspectRatioFitter>();
            f.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            f.aspectRatio = titleSprite.rect.width / titleSprite.rect.height;
        }
        m_bgImg = bg;
        m_sky = Strip("Sky", root); m_water = Strip("Water", root);
        var shade = UIStyle.MakeImage("Shade", root, UIStyle.WhiteSprite, new Color(6 / 255f, 8 / 255f, 28 / 255f, 0.73f));
        UIStyle.Stretch(shade.rectTransform);

        // 本体: 画面に収まる大きさで中央
        var frame = UIStyle.NewRect("Frame", root); UIStyle.Stretch(frame); m_mask = frame.gameObject.AddComponent<RectMask2D>(); m_frame = frame;
        var pic = UIStyle.MakeImage("Picture", frame, titleSprite, Color.white);
        pic.preserveAspect = true; m_pic = pic.rectTransform;
        if (titleSprite == null) pic.enabled = false;

        if (titleSprite == null)
        {
            // 絵が無いとき(TK の titleBack 版の文字だけのタイトル)
            var t = UIStyle.MakeText("Logo", root, "デンタルレガリア", 66, TextAlignmentOptions.Center, new Color32(0xff, 0xf0, 0xb0, 0xff));
            UIStyle.Place(t.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -100), new Vector2(800, 90));
            var s = UIStyle.MakeText("Sub", root, "〜 白き聖冠と蝕の魔王 〜", 26, TextAlignmentOptions.Center);
            UIStyle.Place(s.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -180), new Vector2(800, 40));
        }

        var tag = m_tag = UIStyle.MakeText("Tagline", root, Tagline, 15, TextAlignmentOptions.Center, new Color(1f, 0.97f, 0.88f, 0.82f));

        m_press = UIStyle.MakeText("PressStart", root, PressStart, 24, TextAlignmentOptions.Center);
        m_press.fontStyle = FontStyles.Bold;

        // メニュー窓: 絵(題字と城)を隠さないよう左下に(TK: mkWin(28, SH-284, 350, null, 'tcmd'))
        var win = UIStyle.MakeWindow("Menu", root);
        m_menuWin = win.rectTransform;
        var area = UIStyle.NewRect("Area", win.transform); UIStyle.Stretch(area, 12, 13, 12, 13);
        m_menu = MenuList.Create(area, 1, 44f, 25f);
        Place();
        win.gameObject.SetActive(false);
    }

    Image m_bgImg; RawImage m_sky, m_water; RectMask2D m_mask; RectTransform m_frame; RenderTexture m_skyT, m_waterT, m_fullT;

    RawImage Strip(string n, Transform p) { var rt = UIStyle.NewRect(n, p); var i = rt.gameObject.AddComponent<RawImage>(); i.raycastTarget = false; i.color = new Color(0.42f, 0.42f, 0.5f, 1f); return i; }
    // 絵の 一部(上から a〜b)を 小さく 写して ぼかす
    RenderTexture Small(float a, float b)
    {
        var src = titleSprite.texture; var r = titleSprite.textureRect;
        var t = new RenderTexture(48, 24, 0) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        // 半分ずつ 縮める(一度に 縮めると 星の 点だけが 拾われて 四角い むらに なる)
        var mid = RenderTexture.GetTemporary(768, 384, 0); mid.filterMode = FilterMode.Bilinear;
        Graphics.Blit(src, mid, new Vector2(r.width / src.width, r.height * (b - a) / src.height), new Vector2(r.x / src.width, (r.y + r.height * (1 - b)) / src.height));
        for (int w = 384; w >= 96; w /= 2) { var n = RenderTexture.GetTemporary(w, w / 2, 0); n.filterMode = FilterMode.Bilinear; Graphics.Blit(mid, n); RenderTexture.ReleaseTemporary(mid); mid = n; }
        Graphics.Blit(mid, t); RenderTexture.ReleaseTemporary(mid); return t;
    }
    void OnDestroy() { if (m_skyT != null) m_skyT.Release(); if (m_waterT != null) m_waterT.Release(); if (m_fullT != null) m_fullT.Release(); }

    RectTransform m_pic; TextMeshProUGUI m_tag; int m_ver = -1;

    // TK titleCmp:縦長では 題字の 幅まで 寄って 大きく、上寄りに
    void Place()
    {
        m_ver = UILayout.Version; bool port = UILayout.Portrait; float W = UILayout.FullW, H = UILayout.FullH, vb = port ? 260f : 0f;
        if (port && titleSprite != null)
        {
            float dw = W * 1.4f, dh = dw * titleSprite.rect.height / titleSprite.rect.width, oy = (H - dh) / 2;
            float py = Mathf.Clamp((H - vb - dh) * 0.36f, H * 0.04f, Mathf.Max(H * 0.04f, oy)), cut = py + dh * 0.3f;
            UIKit.PlaceTL(m_frame, 0, py, W, dh); UIKit.PlaceTL(m_pic, -dw * 0.152f, 0, dw, dh); m_mask.softness = new Vector2Int(0, Mathf.RoundToInt(dh * 0.1f));
            // 縦長:題字の 影が 出ないよう、空と 水だけを のばす
            if (m_skyT == null) { m_skyT = Small(0f, 0.05f); m_water.texture = m_waterT = Small(0.8f, 1f); }
            m_sky.texture = m_skyT;
            UIKit.PlaceTL(m_sky.rectTransform, 0, 0, W, cut); UIKit.PlaceTL(m_water.rectTransform, 0, cut, W, H - cut);
        }
        else if (titleSprite != null)
        {
            // 横長:絵の 左右(縦に 余る 時は 上下)の 端を ぼかして、うしろの ぼけた 絵へ つなぐ
            float asp = titleSprite.rect.width / titleSprite.rect.height, pw = Mathf.Min(W, H * asp), ph = pw / asp;
            UIKit.PlaceTL(m_frame, (W - pw) / 2, (H - ph) / 2, pw, ph); UIStyle.Stretch(m_pic);
            m_mask.softness = new Vector2Int(W - pw > 2f ? Mathf.RoundToInt(pw * 0.08f) : 0, H - ph > 2f ? Mathf.RoundToInt(ph * 0.08f) : 0);
            if (m_fullT == null) m_fullT = Small(0f, 1f);
            float bw = Mathf.Max(W, H * asp), bh = bw / asp; m_sky.texture = m_fullT; UIKit.PlaceTL(m_sky.rectTransform, (W - bw) / 2, (H - bh) / 2, bw, bh);
        }
        else { UIStyle.Stretch(m_frame); UIStyle.Stretch(m_pic); m_mask.softness = Vector2Int.zero; }
        m_bgImg.enabled = !port && titleSprite == null; m_sky.enabled = port || titleSprite != null; m_water.enabled = port; m_sky.color = port ? m_water.color : Color.white;
        UIStyle.Place(m_tag.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 6), new Vector2(Mathf.Min(800, W - 8), 26));
        m_press.fontSize = port ? 22 : 24;
        UIStyle.Place(m_press.rectTransform, new Vector2(0.5f, 0), new Vector2(0, port ? 70 : 40), new Vector2(Mathf.Min(800, W - 8), 34));
        // 横の 指の 画面で 1列だと 題字に 掛かる 時は、TK と 同じ 2列3行に
        bool two = !port && Mathf.Max(44f, UILayout.Hit) * 5 + 56 > H * 0.46f; m_menu.SetGrid(two ? 2 : 1, 44f, port);
        float mh = m_menu.RowHeight * (two ? 3 : 5) + 26;
        // 絵(題字と城)を隠さないよう、横は左下、縦は下の中央に
        if (port) UIStyle.Place(m_menuWin, new Vector2(0.5f, 0), new Vector2(0, 44), new Vector2(Mathf.Min(400, W - 24), mh));
        else if (two) UIStyle.Place(m_menuWin, Vector2.zero, new Vector2(Mathf.Max(16, W * 0.5f - 377f), 34), new Vector2(594, mh));
        else UIStyle.Place(m_menuWin, Vector2.zero, new Vector2(16, 30), new Vector2(298, mh));
    }

    void Update()
    {
        if (m_ver != UILayout.Version) Place();
        if (!m_started)
        {
            if (m_press != null) m_press.alpha = 0.35f + (0.5f + Mathf.Sin(Time.unscaledTime * 1000f / 300f) * 0.5f) * 0.65f;
            if (!GameFlow.IsTransitioning && WorldInput.AnyDown)
            {
                WorldInput.Consume();
                m_started = true;
                m_press.gameObject.SetActive(false);
                OpenMenu();
            }
        }
    }

    void OpenMenu()
    {
        m_menuWin.gameObject.SetActive(true);
        bool has = GameFlow.HasSave;
        // TK: ニューゲーム / コンティニュー / ふっかつのじゅもん / 学院で学ぶ / オプション
        m_menu.SetItems(new[] { new MenuEntry("ニューゲーム"), new MenuEntry("コンティニュー", has), new MenuEntry("ふっかつのじゅもん"), new MenuEntry("学院で学ぶ(学習のみ)", icon: Badge()), new MenuEntry("オプション") });
        m_menu.Open(OnChoose, false, has ? 1 : 0);
    }

    void OnChoose(int i)
    {
        m_menuWin.gameObject.SetActive(false);
        StartCoroutine(Run(i));
    }

    System.Collections.IEnumerator Run(int i)
    {
        if (i == 0)
        {
            // TK: nameInput → (kinri.js) 難易度 → newGame → prologue(Story)
            string name = GameFlow.State.heroName;
            if (string.IsNullOrEmpty(name)) name = "アリア";
            while (true)
            {
                var nm = new Box<string>(null);
                yield return NameEntry.Run(name, nm);
                if (nm.v == null) break;
                name = nm.v;
                var k = new Box<string>(null);
                yield return DifficultyPicker.Pick(true, k);
                if (k.v == null) continue;
                GameFlow.NewGame(nm.v, k.v);
                yield break;
            }
        }
        else if (i == 1)
        {
            var s = new Box<int>(-1);
            yield return SaveScreen.Run(true, s);
            if (s.v >= 0 && GameFlow.ContinueGame(s.v)) yield break;
        }
        else if (i == 2)
        {
            var d = new Box<SaveData>(null); yield return JumonScreen.Input(d);
            if (d.v != null) { GameFlow.ContinueFrom(d.v); yield break; }
        }
        else if (i == 3)
        {
            bool done = false; AcademyService.Open(-1, true, () => done = true);
            while (!done) yield return null;
        }
        else if (i == 4) yield return OptionScreen.Run(false);
        OpenMenu();
    }
}
