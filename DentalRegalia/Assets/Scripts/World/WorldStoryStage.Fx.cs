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
        /// <summary>試験用: TK で その時 見えていた 人の 一覧(記録の see)。</summary>
        public JObject TkSee { get; private set; }
        /// <summary>試験用: 最後の evs(消えた・動いた 地図の 出来事)。</summary>
        public JObject TkEvs { get; private set; }
        /// <summary>今 話している 舞台の 人物(屋根を 薄くする 対象。WorldReveal)。</summary>
        public WorldCharacter Speaker { get; private set; }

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

        IEnumerator SayPages(string[] pages)
        {
            if (pages == null || pages.Length == 0) yield break;
            bool live = Inner is LiveStage;
            for (int k = 0; k < pages.Length; k++)
            {
                WorldLighting.NightCue(pages[k]);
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
            // TK の 表に 無い 呼び名(全台本の say を 調べて 足した。名前 → 舞台の 人物の 歩行シート)
            foreach (var (re, sre) in Alias)
                if (re.IsMatch(nm)) foreach (var kv in m_sheets) if (kv.Value != null && m_actors.TryGetValue(kv.Key, out var c) && c != null && sre.IsMatch(kv.Value)) return kv.Key;
            return null;
        }

        // 呼び名 → 歩行シート(chars/…)。演出台本(nakama.js EDATA の spawn)と 本編の 台本の 人物から
        static readonly (Regex name, Regex sheet)[] Alias =
        {
            (new Regex("^(ヴァイス|黒槍のヴァイス|黒騎士|兜の騎士|ガイウス)$"), new Regex("^chars/vx_")),
            (new Regex("^聖王$"), new Regex("^chars/ura_king")),
            (new Regex("^リリア$"), new Regex("^chars/(ura_luna|kin_lily)")),
            (new Regex("^親方$"), new Regex("^chars/masterK$")),
            (new Regex("^(茶色い髪の少年|ガンツ)$"), new Regex("^chars/(party|kid)_ganz$|^chars/kin_ko_ganz")),
            (new Regex("^(魔女マーシャ|マーシャ)$"), new Regex("^chars/party_masha$")),
            (new Regex("^白い髪の少女$"), new Regex("^chars/party_rin$")),
            (new Regex("^銀髪の少女$"), new Regex("^chars/party_salt$")),
            (new Regex("^老婆$"), new Regex("^chars/oldwoman$")),
            (new Regex("^黒衣の男$"), new Regex("^chars/kin_shade$")),
            (new Regex("^(兵士|門番)$"), new Regex("^chars/guard")),
            (new Regex("^ガルド$"), new Regex("^chars/smith$")),
            (new Regex("^(パン屋のおかみ|親方の おかみさん)$"), new Regex("^chars/woman2$")),
            (new Regex("^おかみさん$"), new Regex("^chars/npc3$")),
            (new Regex("^男の子$"), new Regex("^chars/t2$")),
            (new Regex("^子ども$"), new Regex("^chars/t4$")),
            (new Regex("^町の娘$"), new Regex("^chars/npc5$")),
            (new Regex("^町の男$"), new Regex("^chars/npc2$")),
            (new Regex("^学院生$"), new Regex("^chars/student")),
            (new Regex("^ルクス$"), new Regex("^chars/nk_lux")), (new Regex("^グリン$"), new Regex("^chars/nk_grin")), (new Regex("^イワオ$"), new Regex("^chars/nk_iwao")),
            (new Regex("^プルル$"), new Regex("^chars/nk_puru")), (new Regex("^シエル$"), new Regex("^chars/nk_ciel")), (new Regex("^ヤタ$"), new Regex("^chars/nk_yata")),
            (new Regex("^コハク$"), new Regex("^chars/nk_kohaku")), (new Regex("^ポックル$"), new Regex("^chars/nk_pokkle")),
        };
        // 仲間(後ろを 歩く 人)の 呼び名
        static readonly Dictionary<string, string> FollowerAlias = new Dictionary<string, string> { { "白い髪の少女", "rin" }, { "銀髪の少女", "salt" }, { "茶色い髪の少年", "ganz" }, { "魔女マーシャ", "masha" }, { "黒槍のヴァイス", "vice" } };

        /// <summary>
        /// TK の see を 地図の 出来事に 当てる。載って いる 物は 出す(Unity の 決まりで 隠れて いても。戦闘の 後の ボス など)、
        /// 載って いない 人は 隠す。人で ない 物で 載って いない 物は Unity の 決まりの まま。
        /// </summary>
        void ApplySee(JObject o)
        {
            var w = m_world;
            if (o == null || w == null || w.Current == null || (string)o["m"] == null || (string)o["m"] != w.Current.id) return;
            var vis = new HashSet<Vector2Int>();
            if (o["ev"] is JArray ea) foreach (var e in ea) vis.Add(new Vector2Int((int)e[0], (int)e[1]));
            bool ch = false;
            foreach (var n in w.Npcs)
            {
                if (n == null || n.Data == null || n.IsChest || StoryManaged(n)) continue;
                bool person = IsPersonNpc(n), on = vis.Contains(n.Home);
                if (person) ch |= on ? w.StoryHidden.Remove(n) : w.StoryHidden.Add(n);
                if (!string.IsNullOrEmpty(n.Data.sprite) && !n.Data.sprite.StartsWith("chars/dg")) ch |= on ? w.StoryShown.Add(n) : w.StoryShown.Remove(n);
            }
            if (ch) w.RefreshEvents();
        }

        /// <summary>幼いころの 森(K*)の 腐った しずく。Story が 旗で 出し入れを 決め、記録の 枝は TK と 違う しずくを 消すので see / evs で 触らない。</summary>
        bool StoryManaged(WorldNpc n)
        {
            var w = m_world;
            // 腐った しずく(kin:rot)だけ: 記録は いつも 最初の しずくを 調べ、旗の 番号だけ 枝で 変えて いる(nk_data.js の rot の 枝)
            return w != null && w.Current != null && w.Current.id.StartsWith("K") && n.Data.sprite == "chars/kin_rot";
        }

        /// <summary>地図の 人(TK の see に 載る 物: 絵の ある 人。宝箱・結界・迷宮の 仕掛けは 除く)。</summary>
        static bool IsPersonNpc(WorldNpc n)
        {
            var e = n.Data; if (e == null || n.IsChest || string.IsNullOrEmpty(e.sprite)) return false;
            if (e.sprType == "barrier" || e.sprType == "glow" || e.sprType == "crown" || e.kind == "barrier" || e.kind == "circle" || e.kind == "boss") return false;
            if (e.sprite.StartsWith("chars/dg") || (e.sprType != null && e.sprType.StartsWith("dg"))) return false;
            return e.npc || e.isExtra || e.sprType == "person" || e.sprType == "char" || e.sprType == "ura" || e.kind == "npc";
        }

        /// <summary>
        /// 仲間を 台本の 升へ。keep:1 は 動かさず 見える ように だけ、lay:1 は その時の 空き 升へ(初めて 出る 時だけ)。
        /// 近くの 升へは 0.26 秒で 歩いて ほどける(TK lay)。遠い 時・集まる 時・目を 覚まして いない 時は その場に 置く。
        /// </summary>
        void Stand(WorldCharacter m, JToken it, bool fresh)
        {
            bool was = m.Visible, keep = it["keep"] != null && (int)it["keep"] != 0;
            m.SetVisible(true);
            if (keep && (!fresh || it["x"] == null)) return;
            if (it["lay"] != null && (int)it["lay"] != 0)
            {
                if (!fresh) return;   // もう 出ている 人は 動かさない
                if (LayCell(out var c, out var ld)) { if (Instant) m.Place(c.x, c.y, ld); else { m.MoveToCell(c, 0.26f); m.Face(ld); } }
                return;
            }
            var h = Player.Cell; var at = it["x"] != null && it["y"] != null ? new Vector2Int((int)it["x"], (int)it["y"]) + m_off : h;
            if (!InStage(at.x, at.y)) at = h;
            var d = DirUtil.Parse((string)it["dir"] ?? "down"); var from = m.Cell;
            bool slide = !Instant && was && at != h && at != from && Mathf.Abs(at.x - from.x) + Mathf.Abs(at.y - from.y) <= 4;
            if (slide) { m.MoveToCell(at, 0.26f); m.Face(d); }
            else if (at == from) m.Face(d);
            else m.Place(at.x, at.y, d);
        }

        /// <summary>TK lay(nakama.js:7241): 控えの 人が となりに 出る 空き 升と 向き。</summary>
        bool LayCell(out Vector2Int cell, out Dir dir)
        {
            var w = m_world; var h = Player.Cell; var hf = Player.Facing; cell = h; dir = hf;
            var used = new HashSet<Vector2Int> { h };
            if (m_void == null) foreach (var n in w.Npcs) if (n != null && n.Active && !(n.Data != null && n.Data.IsTransfer && !n.Blocks)) used.Add(n.Character != null ? n.Character.Cell : n.Cell);
            foreach (var c in m_actors.Values)
            {
                if (c == null) continue;
                var e = c.Cell; used.Add(e); used.Add(new Vector2Int(e.x, e.y + 1));   // 顔の すぐ 前
                if (e.x == h.x && Mathf.Abs(e.y - h.y) < 6) for (int y = Mathf.Min(e.y, h.y) + 1; y < Mathf.Max(e.y, h.y); y++) used.Add(new Vector2Int(e.x, y));
                if (e.y == h.y && Mathf.Abs(e.x - h.x) < 6) for (int x = Mathf.Min(e.x, h.x) + 1; x < Mathf.Max(e.x, h.x); x++) used.Add(new Vector2Int(x, e.y));
            }
            foreach (var m in Followers.Members) if (m != null && m.Visible) used.Add(m.Cell);
            foreach (var m in Followers.Extras.Values) if (m != null) used.Add(m.Cell);
            var dv = DirUtil.Delta(hf); float best = float.MaxValue;
            for (int a = -3; a <= 3; a++)
                for (int b = -3; b <= 3; b++)
                {
                    int d = Mathf.Abs(a) + Mathf.Abs(b); if (d == 0 || d > 4) continue;
                    var c = new Vector2Int(h.x + a, h.y + b); if (used.Contains(c) || !Passable(c.x, c.y)) continue;
                    var tn = m_void != null ? "FLOOR" : w.Current.TileName(c.x, c.y);
                    if (tn == "DOOR" || tn == "TEXIT" || tn == "MAT" || tn == "STAIRD" || tn == "STAIRU") continue;
                    int fr = a * dv.x + b * dv.y; bool line = a * dv.y == 0 && b * dv.x == 0;
                    if (fr > 0 && line) continue;   // 主人公の 目の前は あけて おく
                    float s = d + (fr > 0 ? 1.5f : fr < 0 && line ? 0.6f : 0f) + (Covered(c) > 0.3f ? 6f : 0f) + (b > 1 ? 1f : 0f);
                    if (s < best - 0.001f) { best = s; cell = c; }
                }
            if (best == float.MaxValue) return false;
            WorldCharacter near = null; int nd = int.MaxValue;
            foreach (var c in m_actors.Values) if (c != null) { int d = Mathf.Abs(c.Cell.x - cell.x) + Mathf.Abs(c.Cell.y - cell.y); if (d < nd) { nd = d; near = c; } }
            if (near != null) { var q = near.Cell - cell; dir = DirUtil.FromDelta(q.x, q.y); }
            return true;
        }

        /// <summary>升の 人が 手前の 物に 隠れる 割合(TK VIS.covered は 絵の 画素、ここは 物の 枠で 見る)。</summary>
        float Covered(Vector2Int c)
        {
            if (m_void != null) return 0f;
            int n = 0; float ts = m_world.Current.ts, foot = (c.y + 1) * ts;
            for (int j = 0; j < 6; j++)
                for (int i = 0; i < 4; i++)
                {
                    float x = c.x * ts + 12 + i * 8, y = c.y * ts - 4 + j * 8;
                    foreach (var o in m_world.Current.objects)
                        if (!o.alt && o.layer != "flat" && o.y + o.h > foot + 1 && x >= o.x && x < o.x + o.w && y >= o.y && y < o.y + o.h) { n++; break; }
                }
            return n / 24f;
        }

        /// <summary>話し手(舞台の 人物・後ろの 仲間)。見つからなければ null。</summary>
        public WorldCharacter SpeakerChar(string page)
        {
            var key = SpeakerOf(page);
            if (key != null && m_actors.TryGetValue(key, out var c) && c != null) return c;
            var m = page != null ? SpeakerRe.Match(page) : null;
            if (m == null || !m.Success || Followers == null || m_folHidden) return null;
            string nm = m.Groups[1].Value.Trim(), tail = Regex.Replace(nm, "^.*の", "");
            if (!(NameChar.TryGetValue(tail, out var id) || NameChar.TryGetValue(nm, out id) || FollowerAlias.TryGetValue(nm, out id))) return null;
            for (int i = 0; i < Followers.Members.Count && i < Followers.Ids.Count; i++)
                if (Followers.Ids[i] == id && Followers.Members[i] != null && Followers.Members[i].Visible) return Followers.Members[i];
            if (Followers.Extras.TryGetValue(id, out var ex) && ex != null) return ex;
            return null;
        }

        void SpeakerCam(string page)
        {
            if (m_camScript || Player == null || Cam == null) return;
            var c = SpeakerChar(page);
            Speaker = c;
            if (c == null) return;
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
                if (hard)
                {
                    // TK setMap は 溶暗(FADE)を 消さない。白く 覆った まま 地図を 替え、次の 明転で 見せる
                    float keep = !Instant && fx.fade.b >= 0.99f && WorldBridge.StoryBusy ? 1f : 0f;
                    fx.ResetAll();
                    if (keep > 0f) fx.fade.Set(1f);   // シネマ帯は TK の hard と 同じく すぐ 消す
                }
                else { fx.lb.To(0f, 0.5f, now); fx.tint.To(0f, 0.6f, now); fx.fade.Set(0f); }
            }
            m_auto = false; m_camScript = false; TkSee = null; TkEvs = null; Speaker = null;
            if (m_world != null && m_world.player != null && Player != null) Player.SetAlpha(1f);
        }

        /// <summary>台本の 途中で 歩ける ように なった(TK ROAM の 始め: CAMX.reset(400)、シネマ帯を 0.3 秒で 消す。色味は 残す)。</summary>
        public void RoamStart()
        {
            var cam = Cam; var fx = Fx; float now = Time.unscaledTime;
            if (cam != null) { cam.storyW.To(0f, 0.4f, now); cam.storyZoom.To(1f, 0.4f, now); }
            if (fx != null) fx.lb.To(0f, 0.3f, now);
            m_auto = false; Speaker = null;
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
            string op = (string)o["op"], a = o["a"] is JValue av0 ? (string)av0 : null;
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
                        if (sheet == "chars/party_hero" || sheet == "chars/party_ganz") sheet = WorldAssets.PartySheet(sheet.Substring("chars/party_".Length));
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
                        // 仲間の 並びに 居ない 人(回想の 兜の ヴァイス s2vx)を 含む 時だけ、並びを そのまま 使う
                        w.ForcedFollowers = null;
                        if (list != null) foreach (var it in list) if (WorldFollowers.Guest((string)it["id"]) != null)
                        {
                            w.ForcedFollowers = new List<string>(); foreach (var q in list) w.ForcedFollowers.Add((string)q["id"]);
                            w.GatherFollowers(); break;
                        }
                        if (list == null || list.Count == 0) { fo.SetVisible(false); m_folHidden = true; break; }
                        // 加わった ばかりの 仲間が まだ 居なければ 並びを 作り直す
                        bool missing = false; var line = WorldBridge.PartyIds();
                        for (int i = 1; i < line.Count && i < 4; i++) if (!Has(fo.Ids, line[i])) foreach (var it in list) if ((string)it["id"] == line[i]) missing = true;
                        if (missing) w.GatherFollowers();
                        for (int i = 0; i < fo.Members.Count; i++)
                        {
                            var m = fo.Members[i]; if (m == null) continue;
                            string id = i < fo.Ids.Count ? fo.Ids[i] : null;
                            JToken hit = null; foreach (var it in list) if ((string)it["id"] == id) { hit = it; break; }
                            if (hit == null) { m.SetVisible(false); continue; }
                            Stand(m, hit, false);
                        }
                        // 控えの 人(隊列の 3 人に 居ない 仲間): 主人公の 升から となりへ 出る
                        var gone = new List<string>(fo.Extras.Keys);
                        foreach (var it in list)
                        {
                            string id = (string)it["id"]; if (string.IsNullOrEmpty(id) || Has(fo.Ids, id)) continue;
                            bool fresh = !gone.Remove(id);
                            Stand(fo.Extra(id, w.builder, Player), it, fresh);
                        }
                        foreach (var id in gone) fo.RemoveExtra(id);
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
                case "evs":
                    {
                        // 地図の 出来事が 消えた・動いた(TK EVS = EVS.filter(e => !e.npc) など)。TK と 同じく 地図を 読み直すまで そのまま
                        var gone = new HashSet<Vector2Int>();
                        // 宝箱・帰りの 魔法陣・結界まで 消えた 記録は、台本が 消したのでは なく TK が 段階の 進みで 出来事を 組み直した もの
                        // (ボスを 倒した 後 など)。Unity は 旗・段階で 出し直すので 隠さない(隠すと 帰り道が 無くなる)
                        bool rebuilt = false;
                        if (o["gone"] is JArray ga) foreach (var g in ga)
                            {
                                gone.Add(new Vector2Int((int)g[0], (int)g[1]));
                                string gk = ((JArray)g).Count > 2 ? (string)g[2] ?? "" : "";
                                if (gk.StartsWith("chest:") || gk.StartsWith("glow:") || gk.StartsWith("barrier:")) rebuilt = true;
                            }
                        if (rebuilt) gone.Clear();
                        var moved = new Dictionary<Vector2Int, JToken>();
                        if (o["moved"] is JArray ma) foreach (var mv in ma) moved[new Vector2Int((int)mv[0], (int)mv[1])] = mv;
                        TkEvs = o as JObject;
                        foreach (var n in w.Npcs)
                        {
                            if (n == null) continue;
                            // 人は see が 決める(下)。人で ない 物(宝箱・結界 など)は ここで
                            if (StoryManaged(n)) { }
                            else if (!IsPersonNpc(n)) { if (gone.Contains(n.Home)) w.StoryHidden.Add(n); else w.StoryHidden.Remove(n); }
                            else if (gone.Contains(n.Home)) w.StoryHidden.Add(n);
                            if (moved.TryGetValue(n.Home, out var mv) && n.Character != null) n.Character.Place((int)mv[2], (int)mv[3], DirUtil.Parse((string)mv[4] ?? "down"));
                        }
                        w.RefreshEvents();
                        break;
                    }
                case "see":
                    {
                        // TK で その時 見えていた 地図の 人(元の マス)。TK の EVS に 無い 人(地図を 読んだ 時の 段階・旗で 立たなかった 人、
                        // 台本が 消した 人、台本の 人物に なった 人)は Unity でも 隠す。地図を 読み直すまで そのまま(TK の EVS と 同じ)
                        TkSee = o as JObject;
                        ApplySee(TkSee);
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
                        if ((float)o["a"] <= 0.01f && SceneArt.DawnWaiting && !Instant) yield return SceneArt.PlayDawn();
                        break;
                    }
                case "flash": { var fx = Fx; if (fx != null && !Instant) fx.Flash(Col((string)o["col"], Color.white), (o["ms"] != null ? (float)o["ms"] : 300f) / 1000f); break; }
                case "shake": { var cam = Cam; if (cam != null && !Instant) cam.Shake((o["ms"] != null ? (float)o["ms"] : 300f) / 1000f); break; }
            }
            yield break;
        }
    }
}
