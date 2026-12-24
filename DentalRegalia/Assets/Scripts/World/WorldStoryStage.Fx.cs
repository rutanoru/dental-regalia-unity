using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using DentalRegalia.Story;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.World
{
    /// <summary>
    /// 物語の 舞台の 演出(TK を 記録した 台本の 操作。値と 時間は TK の まま):
    ///   place / spr / alpha / fol / evSpr … 人物を 置き直す・絵を 替える・透かす(TK e.alpha)・仲間の 並び・マップの 人の 絵
    ///   stage            … 白の 門の 底(WGATE)へ 入る / 戻る(WorldVoidStage)
    ///   cam              … TK CAMX(nakama.js:4693): w 注目点へ 寄る・z 寄り・lb シネマ帯・tint 色味(camTint で 色)。ease は smoothstep
    ///   camScript        … 台本が カメラを 持つ 間は 話し手への 自動カメラを 止める
    ///   fade / flash / shake … 色つきの 溶暗・薄暗がり・閃光・揺れ(ms は TK の まま)
    ///   話し手の 自動カメラ … TK msgPage(nakama.js:4757): 話し手が 14 マス 以内なら 帯を 出して 寄る(3 マス 以内 1.22、6 マス 以内 1.12)
    /// 台本の 終わり・中断では すべて 元へ 戻す(場所移り・戦闘は 瞬時、ほかは TK autoTick と 同じく 600ms / 帯 500ms)。
    /// </summary>
    public sealed partial class WorldStoryStage
    {
        readonly Dictionary<string, JObject> m_spr = new Dictionary<string, JObject>();
        readonly HashSet<string> m_walking = new HashSet<string>();
        Vector2Int m_off;
        WorldVoidStage m_void;
        bool m_camScript, m_auto, m_folTouched;

        /// <summary>今の 舞台の id(白の 門の 底なら WGATE)。</summary>
        public string StageId => m_void != null ? WorldVoidStage.Id : m_world != null && m_world.Current != null ? m_world.Current.id : null;
        /// <summary>試験用: 白の 門の 底に 居るか。</summary>
        public bool InVoid => m_void != null;
        /// <summary>試験用: 話し手の 自動カメラが 効いているか。</summary>
        public bool AutoCam => m_auto;
        public bool CamScript => m_camScript;

        bool InStage(int x, int y) => m_void != null ? x >= 0 && y >= 0 && x < WorldVoidStage.W && y < WorldVoidStage.H : m_world.Current.InBounds(x, y);
        bool TileOk(int x, int y) => m_void != null ? InStage(x, y) : m_world.Current.IsPassable(x, y);

        WorldCamera Cam => m_world != null ? m_world.worldCamera : null;
        WorldScreenFx Fx => Cam != null ? WorldScreenFx.For(Cam.GetComponent<Camera>()) : null;
        Vector3 World(float x, float y)
        {
            var p = MapBuilder.CellFoot(Mathf.FloorToInt(x), Mathf.FloorToInt(y)) + new Vector3(x - Mathf.Floor(x), 0f, -(y - Mathf.Floor(y)));
            var root = m_world != null && m_world.builder != null ? m_world.builder.Root : null;
            return root != null ? root.TransformPoint(p) : p;
        }

        public IEnumerator Wait(float sec)
        {
            if (Instant || sec <= 0f) yield break;
            float t = 0f; while (t < sec) { t += Time.deltaTime; yield return null; }
        }

        // ---------------- 台詞(1 頁ずつ 出して、頁ごとに 話し手へ カメラを 向ける)----------------

        static readonly Regex SpeakerRe = new Regex("^([^「\\n]{1,14})「");
        static readonly Regex NotName = new Regex("[、。!?…]");

        public IEnumerator Say(string[] pages)
        {
            if (pages == null || pages.Length == 0) yield break;
            bool live = Inner is LiveStage;
            for (int k = 0; k < pages.Length; k++)
            {
                SpeakerCam(pages[k]);
                if (live)
                {
                    // 頁の 間も 窓を 閉じない(keep)。最後の 頁で 閉じる
                    bool done = false;
                    DialogueService.Show(new[] { pages[k] }, () => done = true, k < pages.Length - 1);
                    while (!done) yield return null;
                }
                else yield return Inner.Say(new[] { pages[k] });
            }
        }

        static readonly Dictionary<string, string> NameChar = new Dictionary<string, string> { { "リン", "rin" }, { "ガンツ", "ganz" }, { "ソルト", "salt" }, { "ノクス", "nox" }, { "マーシャ", "masha" }, { "ヴァイス", "vice" } };
        static readonly (Regex re, string kind)[] NameKind = { (new Regex("国王|王さま"), "king"), (new Regex("ミラ"), "mira"), (new Regex("ヴェルム"), "verum"), (new Regex("カリオストロ"), "karios"), (new Regex("巫女"), "miko"), (new Regex("女王"), "queen"), (new Regex("ルナ"), "luna"), (new Regex("隊長|ベルント"), "captain") };
        static readonly (Regex re, Regex k)[] UraName = { (new Regex("セレネ|王妃"), new Regex("^sel")), (new Regex("ドリュアス"), new Regex("^dr")), (new Regex("カリオストロ"), new Regex("^kr")) };

        /// <summary>TK speakerEnt(nakama.js:4745): 名前から 舞台の 人物を 探す。</summary>
        public string SpeakerOf(string page)
        {
            if (string.IsNullOrEmpty(page)) return null;
            var m = SpeakerRe.Match(page);
            if (!m.Success) return null;
            string nm = m.Groups[1].Value.Trim();
            if (NotName.IsMatch(nm)) return null;
            string Find(System.Func<JObject, bool> f) { foreach (var kv in m_spr) if (kv.Value != null && m_actors.TryGetValue(kv.Key, out var c) && c != null && f(kv.Value)) return kv.Key; return null; }
            string tail = Regex.Replace(nm, "^.*の", "");
            if (NameChar.TryGetValue(tail, out var ch) || NameChar.TryGetValue(nm, out ch))
            { var e = Find(s => (string)s["type"] == "char" && (string)s["id"] == ch); if (e != null) return e; }
            foreach (var (re, kind) in NameKind) if (re.IsMatch(nm)) { var e = Find(s => (string)s["type"] == "person" && (string)s["kind"] == kind); if (e != null) return e; }
            foreach (var (re, kre) in UraName) if (re.IsMatch(nm)) { var e = Find(s => (string)s["type"] == "uraW" && kre.IsMatch((string)s["k"] ?? "")); if (e != null) return e; }
            return null;
        }

        void SpeakerCam(string page)
        {
            if (m_camScript || Player == null || Cam == null) return;
            var key = SpeakerOf(page);
            if (key == null || !m_actors.TryGetValue(key, out var c) || c == null) return;
            var e = c.Cell; var h = Player.Cell;
            int d = Mathf.Abs(e.x - h.x) + Mathf.Abs(e.y - h.y);
            if (d > 14) return;
            float now = Time.unscaledTime;
            if (!m_auto) { m_auto = true; var fx = Fx; if (fx != null) fx.lb.To(1f, Sec(420f), now); }
            // 話し手を 会話窓を 除いた 範囲の 中央へ(TK は 話し手 0.62 : 主人公 0.38 の 点。窓に 隠れないよう 話し手を 中心に)
            Cam.storyFocusTarget = null; Cam.storyFocus = c.transform.position;   // TK: 話した ときの 位置(人を 追わない)
            if (Cam.storyW.b < 1f) Cam.storyW.To(1f, Sec(650f), now);
            Cam.storyZoom.To(d <= 3 ? 1.22f : d <= 6 ? 1.12f : 1f, Sec(700f), now);
        }

        float Sec(float ms) => Instant ? 0f : ms / 1000f;

        /// <summary>カメラ・画面の 効果・自動カメラを 元へ。</summary>
        void ResetFx(bool hard)
        {
            var cam = Cam; var fx = Fx; float now = Time.unscaledTime;
            if (cam != null)
            {
                if (hard) cam.StoryReset();
                else { cam.storyW.To(0f, 0.6f, now); cam.storyZoom.To(1f, 0.6f, now); }
            }
            if (fx != null)
            {
                if (hard) fx.ResetAll();
                else { fx.lb.To(0f, 0.5f, now); fx.tint.To(0f, 0.6f, now); fx.fade.Set(0f); }
            }
            m_auto = false; m_camScript = false;
            if (m_world != null && m_world.player != null && Player != null) Player.SetAlpha(1f);
        }

        void LeaveVoid()
        {
            if (m_void == null) return;
            m_void.Leave(); m_void = null;
        }

        // ---------------- 歩き(待たない。同じ 人の 次の 歩きは 前が 終わってから)----------------

        IEnumerator MoveOp(string a, Dir d, float sec)
        {
            bool hero = a == "hero";
            WorldCharacter c = hero ? Player : m_actors.TryGetValue(a, out var x) ? x : null;
            if (c == null) yield break;
            if (Instant) { if (hero) yield return StepHero(d, sec); else yield return Step(c, d, sec); yield break; }
            float guard = 0f;
            while (m_walking.Contains(a) && guard < 3f) { guard += Time.deltaTime; yield return null; }
            m_walking.Add(a);
            m_world.StartCoroutine(WalkCo(a, c, d, sec, hero));
        }

        IEnumerator WalkCo(string a, WorldCharacter c, Dir d, float sec, bool hero)
        {
            if (hero) yield return StepHero(d, sec); else yield return Step(c, d, sec);
            m_walking.Remove(a);
        }

        IEnumerator AlphaCo(WorldCharacter c, float to, float sec)
        {
            float from = c.Alpha, t = 0f;
            while (t < sec && c != null) { t += Time.deltaTime; c.SetAlpha(Mathf.Lerp(from, to, t / sec)); yield return null; }
            if (c != null) c.SetAlpha(to);
        }

        static Color Col(string s, Color def) => !string.IsNullOrEmpty(s) && ColorUtility.TryParseHtmlString(s, out var c) ? c : def;

        // ---------------- 操作 ----------------

        IEnumerator ActFx(JToken o)
        {
            var w = m_world;
            string op = (string)o["op"], a = (string)o["a"];
            float now = Time.unscaledTime;
            switch (op)
            {
                case "place":
                    {
                        // TK e.x / e.y を 直に 書きかえる(主人公の 位置の ずれを 足す)
                        if (!m_actors.TryGetValue(a, out var c) || c == null) break;
                        int x = (int)o["x"] + m_off.x, y = (int)o["y"] + m_off.y;
                        if (!InStage(x, y)) { x = (int)o["x"]; y = (int)o["y"]; }
                        c.Place(x, y, c.Facing);
                        break;
                    }
                case "alpha":
                    {
                        var c = a == "hero" ? Player : m_actors.TryGetValue(a, out var x) ? x : null;
                        if (c == null) break;
                        float v = (float)o["v"], ms = o["ms"] != null ? (float)o["ms"] : 0f;
                        if (Instant || ms <= 0f) c.SetAlpha(v);
                        else w.StartCoroutine(AlphaCo(c, v, ms / 1000f));
                        break;
                    }
                case "spr":
                    {
                        // TK e.spr = …(絵だけ 替える。位置・向き・透けは そのまま)
                        if (!m_actors.TryGetValue(a, out var c) || c == null) break;
                        string sheet = (string)o["sheet"];
                        var tex = string.IsNullOrEmpty(sheet) ? null : WorldAssets.LoadTexture(WorldAssets.TkRoot, sheet);
                        if (tex == null) { Debug.LogWarning("[World] 舞台の人物の歩行シートが無い: " + sheet); break; }
                        var cell = c.Cell; var f = c.Facing;
                        c.Setup(w.builder, tex, w.Current.ts, w.builder.standTilt, new Color(0.7f, 0.6f, 0.4f));
                        c.Place(cell.x, cell.y, f);
                        m_sheets[a] = sheet; m_spr[a] = o["spr"] as JObject;
                        if (m_void != null && sheet == "chars/uraW_sel") m_void.Bloom();
                        break;
                    }
                case "evSpr":
                    {
                        // マップの 出来事の 絵を 替える(TK ev.spr = …。マップを 読み直すまで そのまま)
                        int x = (int)o["x"], y = (int)o["y"];
                        string sheet = (string)o["sheet"];
                        var tex = string.IsNullOrEmpty(sheet) ? null : WorldAssets.LoadTexture(WorldAssets.TkRoot, sheet);
                        if (tex == null) { Debug.LogWarning("[World] 出来事の歩行シートが無い: " + sheet); break; }
                        foreach (var n in w.Npcs)
                        {
                            if (n == null || n.Character == null) continue;
                            if (n.Home != new Vector2Int(x, y) && n.Cell != new Vector2Int(x, y)) continue;
                            var cell = n.Character.Cell; var f = n.Character.Facing;
                            n.Character.Setup(w.builder, tex, w.Current.ts, w.builder.standTilt, Color.gray);
                            n.Character.Place(cell.x, cell.y, f);
                            break;
                        }
                        break;
                    }
                case "fol":
                    {
                        var fo = Followers; if (fo == null) break;
                        m_folTouched = true;
                        var list = o["list"] as JArray;
                        if (list == null || list.Count == 0) { fo.SetVisible(false); m_folHidden = true; break; }
                        // 加わった ばかりの 仲間が まだ 居なければ 並びを 作り直す
                        bool missing = false;
                        foreach (var it in list) { bool has = false; foreach (var id in fo.Ids) if (id == (string)it["id"]) has = true; if (!has) missing = true; }
                        if (missing) w.GatherFollowers();
                        for (int i = 0; i < fo.Members.Count; i++)
                        {
                            var m = fo.Members[i]; if (m == null) continue;
                            string id = i < fo.Ids.Count ? fo.Ids[i] : null;
                            JToken hit = null; foreach (var it in list) if ((string)it["id"] == id) { hit = it; break; }
                            if (hit == null) { m.SetVisible(false); continue; }
                            int x = (int)hit["x"] + m_off.x, y = (int)hit["y"] + m_off.y;
                            if (!InStage(x, y)) { x = Player.Cell.x; y = Player.Cell.y; }
                            m.Place(x, y, DirUtil.Parse((string)hit["dir"] ?? "down"));
                            m.SetVisible(true);
                        }
                        m_folHidden = false;
                        break;
                    }
                case "stage":
                    {
                        string id = (string)o["id"];
                        int x = (int)o["x"], y = (int)o["y"]; var d = DirUtil.Parse((string)o["dir"] ?? "up");
                        if (id == WorldVoidStage.Id)
                        {
                            if (m_void == null)
                            {
                                // TK enterVoid: CUR = 白い 闇、FOL = []、EVS = [セレネ]、主人公は (8,5)
                                var keep = new List<WorldCharacter>();
                                foreach (var c in m_actors.Values) keep.Add(c);
                                m_void = WorldVoidStage.Enter(w, keep);
                                if (Followers != null) { Followers.SetVisible(false); m_folHidden = true; }
                            }
                            Player.Place(x, y, d);
                        }
                        else
                        {
                            // TK leaveVoid: 元の マップ・主人公の 位置へ、仲間を 集める
                            LeaveVoid();
                            if (w.Current.InBounds(x, y)) Player.Place(x, y, d);
                            GatherFollowers();
                            if (Followers != null) { Followers.SetVisible(true); m_folHidden = false; }
                        }
                        m_off = Vector2Int.zero;
                        if (Cam != null) Cam.Snap();
                        break;
                    }
                case "cam":
                    {
                        var cam = Cam; var fx = Fx;
                        string k = (string)o["k"]; float v = (float)o["v"], sec = Sec(o["ms"] != null ? (float)o["ms"] : 0f);
                        switch (k)
                        {
                            case "w":
                                if (cam == null) break;
                                if (o["focus"] is JObject f)
                                {
                                    if (f["a"] != null)
                                    {
                                        string fa = (string)f["a"];
                                        var c = fa == "hero" ? Player : m_actors.TryGetValue(fa, out var x) ? x : null;
                                        cam.storyFocusTarget = c != null ? c.transform : null;
                                        cam.storyFocus = c != null ? c.transform.position : Player.transform.position;
                                    }
                                    else { cam.storyFocusTarget = null; cam.storyFocus = World((float)f["x"] + 0.5f, (float)f["y"] + 0.5f); }
                                }
                                cam.storyW.To(v, sec, now);
                                break;
                            case "z": if (cam != null) cam.storyZoom.To(v, sec, now); break;
                            case "lb": if (fx != null) fx.lb.To(v, sec, now); break;
                            case "tint": if (fx != null) fx.tint.To(v, sec, now); break;
                        }
                        break;
                    }
                case "camTint": { var fx = Fx; if (fx != null) fx.tintColor = Col((string)o["c"], Color.black); break; }
                case "camScript":
                    {
                        m_camScript = (bool)o["v"];
                        if (m_camScript) m_auto = false;
                        break;
                    }
                case "fade":
                    {
                        // TK fadeTo(a, ms, col)。黒の 溶暗は 幕(StoryScreen)も 重なる。色が 無ければ 前の 色の まま
                        var fx = Fx; if (fx == null) break;
                        string col = (string)o["col"];
                        if (!string.IsNullOrEmpty(col)) fx.fadeColor = Col(col, Color.black);
                        float sec = Sec(o["ms"] != null ? (float)o["ms"] : 0f);
                        fx.fade.To((float)o["a"], sec, now);
                        break;
                    }
                case "flash": { var fx = Fx; if (fx != null && !Instant) fx.Flash(Col((string)o["col"], Color.white), (o["ms"] != null ? (float)o["ms"] : 300f) / 1000f); break; }
                case "shake": { var cam = Cam; if (cam != null && !Instant) cam.Shake((o["ms"] != null ? (float)o["ms"] : 300f) / 1000f); break; }
            }
            yield break;
        }
    }
}
