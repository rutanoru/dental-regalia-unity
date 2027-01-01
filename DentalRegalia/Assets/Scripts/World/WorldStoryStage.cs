using System.Collections;
using System.Collections.Generic;
using DentalRegalia.Story;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DentalRegalia.World
{
    /// <summary>
    /// 物語の場面で人物を舞台に立たせる(TK main.js:12-23 の actor / walk / exitActor / emote / faceTo / nearFree)。
    /// StoryRunner.Stage を包み、台本の操作 actor / move / face / exit / emote / heroAt / heroHide を実行する
    /// (story_events.json の人物の命令は、TK を Playwright で動かして記録したもの。Story/Tools~/rec_lib.js)。
    /// 置き方(how):
    ///   near   … TK nearFree(minD, maxD, avoid)。主人公から歩数 minD..maxD の通れる空きマス(仲間の居るマスと avoid を除く)。近い順、同じなら上から
    ///   script … TK runScript の freeNear(nakama.js:4786)。記録した位置(主人公からのずれ)から、扉・出口・主人公・人の居ないマスを近い順に
    ///   rel    … 先に立った人物からのずれ(npc2.js:144 マーシャを囲む魔物)
    ///   fixed / pass … TK の決まった位置(towndef の anchors・町の着く所・ボスの位置)。そこが塞がっていれば freeNear で近くへ
    /// 置いた人物は exit・台本の終わり・場所移り・戦闘で消える。
    /// </summary>
    public sealed partial class WorldStoryStage : IStoryStage, IStoryActorStage
    {
        /// <summary>包んでいる舞台(試験では差しかえる)。</summary>
        public IStoryStage Inner { get; set; }
        readonly WorldManager m_world;
        readonly Dictionary<string, WorldCharacter> m_actors = new Dictionary<string, WorldCharacter>();
        readonly Dictionary<string, string> m_sheets = new Dictionary<string, string>();
        bool m_folHidden, m_heroHidden;
        WorldMark m_heroMark;

        /// <summary>試験用: 人物を置いた記録(台本 id, key, シート, x, y, 主人公の x, y, 置き方)。</summary>
        public static readonly List<string> PlaceLog = new List<string>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { PlaceLog.Clear(); ForceInstant = false; s_back = null; s_backFrom = null; }

        public WorldStoryStage(IStoryStage inner, WorldManager world) { Inner = inner; m_world = world; }

        /// <summary>今 StoryRunner.Stage に入っている World の舞台(World シーンの外では null)。</summary>
        public static WorldStoryStage Active => StoryRunner.Stage as WorldStoryStage;

        /// <summary>待たずに進める(試験の同期実行・エディタの非再生)。</summary>
        static bool Instant => ForceInstant || StoryRunner.RunSync || !Application.isPlaying;
        /// <summary>試験用: 歩く・しるしの 待ちを 飛ばす(早送り)。</summary>
        public static bool ForceInstant;

        // ---------------- 外から人物を置く口 ----------------

        /// <summary>人物を置く(同じ key があれば置き直す)。sheet は "chars/king" のような TK のシート名。</summary>
        public bool PlaceActor(string key, string sheet, int x, int y, string dir = "down")
            => Spawn(key, sheet, x, y, DirUtil.Parse(dir)) != null;

        /// <summary>人物を順に歩かせる(通行判定はしない。TK の walk と同じ)。stepSec は 1 歩の秒。</summary>
        public IEnumerator WalkActor(string key, string[] dirs, float stepSec = 0.26f)
        {
            if (dirs == null || !m_actors.TryGetValue(key, out var c) || c == null) yield break;
            foreach (var d in dirs) { if (c == null) yield break; yield return Step(c, DirUtil.Parse(d), stepSec); }
        }

        /// <summary>人物の向き。dir に "player" を渡すと主人公の方を向く。</summary>
        public void FaceActor(string key, string dir)
        {
            if (!m_actors.TryGetValue(key, out var c) || c == null) return;
            if (dir == "player" && Player != null) c.Face(FaceTo(c.Cell, Player.Cell));
            else c.Face(DirUtil.Parse(dir));
        }

        public void FacePlayer(string dir) { if (Player != null) Player.Face(DirUtil.Parse(dir)); }
        public void RemoveActor(string key) => Remove(key);
        /// <summary>舞台の 人・物が その升に 立って いるか(見えて いる 物だけ)。</summary>
        public bool ActorBlocks(int x, int y)
        {
            foreach (var c in m_actors.Values) if (c != null && c.Visible && c.Alpha > 0.01f && c.Cell.x == x && c.Cell.y == y) return true;
            return false;
        }
        public bool HasActor(string key) => m_actors.TryGetValue(key, out var c) && c != null;
        /// <summary>今立っている人物(key → マス)。</summary>
        public Dictionary<string, Vector2Int> ActorCells()
        {
            var d = new Dictionary<string, Vector2Int>();
            foreach (var kv in m_actors) if (kv.Value != null) d[kv.Key] = kv.Value.Cell;
            return d;
        }
        public string SheetOf(string key) => m_sheets.TryGetValue(key, out var s) ? s : null;
        /// <summary>試験用: 今 見えている 舞台の 人物(台本の id → シート)。</summary>
        public List<KeyValuePair<string, string>> VisibleActors()
        {
            var l = new List<KeyValuePair<string, string>>();
            foreach (var kv in m_actors) if (kv.Value != null && kv.Value.gameObject.activeInHierarchy && kv.Value.Visible && kv.Value.Alpha > 0.01f) l.Add(new KeyValuePair<string, string>(kv.Key, SheetOf(kv.Key)));
            return l;
        }
        /// <summary>試験用: 人物の 様子(居ない / 消えている / 透けている)。</summary>
        public string ActorState(string key)
        {
            if (!m_actors.TryGetValue(key, out var c)) return "立っていない";
            if (c == null) return "消された";
            return $"active {c.gameObject.activeInHierarchy} visible {c.Visible} alpha {c.Alpha:0.00} cell {c.Cell}";
        }
        public int ActorCount { get { int n = 0; foreach (var a in m_actors.Values) if (a != null) n++; return n; } }

        // ---------------- IStoryStage ----------------
        static int s_talk;
        /// <summary>舞台が 文か 選択を 出して いる 間(宿の 主人など 舞台の 外の 会話と 見分ける。WorldLighting の 夜)。</summary>
        public static bool Talking { get => s_talk > 0; internal set { if (!value) s_talk = 0; } }
        static IEnumerator Talk(IEnumerator e) { s_talk++; while (e.MoveNext()) yield return e.Current; if (s_talk > 0) s_talk--; }
        public IEnumerator Say(string[] pages) => Talk(SayPages(pages));
        public IEnumerator Narrate(string text) { WorldLighting.NightCue(text); return Talk(Inner.Narrate(text)); }
        public IEnumerator Ask(string question, string[] options, int cancelIndex, int[] r) => Talk(Inner.Ask(question, options, cancelIndex, r));
        public IEnumerator Curtain(bool on) => Inner.Curtain(on);
        public IEnumerator Transfer(string map, int x, int y, string dir)
        {
            ClearActors(true);
            var w = m_world; bool live = Inner is LiveStage && w != null && WorldMapSource.Exists(map);
            if (live) { var r = WaitWorld(w); while (r.MoveNext()) yield return r.Current; }
            int n = w != null ? w.TransferCount : 0;
            yield return Inner.Transfer(map, x, y, dir);
            // LiveStage は 地図の id で 着いたと 見るので、同じ 地図へ 移る とき(回想の 回廊 → 回廊)は 組み直す 前に 戻って くる。
            // そこで 並べた 人物は 組み直しで 消えるので、本当に 組み終えるまで 待つ
            if (live) { float t = 0f; while (w != null && w.TransferCount == n && t < WaitMax) { t += Time.unscaledDeltaTime; yield return null; } }
        }
        const float WaitMax = 8f;
        /// <summary>World が 地図を 組み終えるまで 待つ(戦闘から 戻った 直後は 舞台だけ 先に できて いる)。</summary>
        static IEnumerator WaitWorld(WorldManager w)
        {
            float t = 0f;
            while (w != null && (w.Current == null || w.Loading) && t < WaitMax) { t += Time.unscaledDeltaTime; yield return null; }
        }
        public IEnumerator Battle(EncounterRequest req, bool[] r)
        {
            // TK の 戦闘は 地図の 上に 重なるだけで、台本の 人物・消した 出来事は そのまま 残る(戦闘の 後も 話し続ける)。
            // Unity は World を 読み直すので、控えて おいて 戻った 舞台に 立て直す
            var snap = Snapshot();
            // 人物は 戦闘の 画面に 替わるまで 残す(先に 消すと、溶暗の 間に 扉や 相手が 消えて 見える)
            if (Inner is LiveStage) { s_back = snap; s_backFrom = this; }
            yield return Inner.Battle(req, r);
            if (s_back != null || !(Inner is LiveStage)) ClearActors(true);   // まだ なら ここで(ふだんは RestoreAfterBattle が 済ませて いる)
            s_back = null; s_backFrom = null;
            var st = Active ?? this;
            // 地図が まだ 組まれて いないと 立て直せず、後から 組まれた 地図に 台本の 人物が 居ない
            if (Inner is LiveStage) { var w = WaitWorld(st.m_world); while (w.MoveNext()) yield return w.Current; }
            st.Restore(snap);
        }

        static Snap s_back; static WorldStoryStage s_backFrom;
        /// <summary>戦闘から 戻った 地図を 組み終えた 所(まだ 溶暗の 下)で 台本の 人物を 立て直す。明けてから 扉や 相手が 現れるのを 防ぐ。</summary>
        internal void RestoreAfterBattle()
        {
            var sn = s_back; if (sn == null) return;
            if (!StoryRunner.IsRunning) { s_back = null; s_backFrom = null; return; }   // 台本が 途中で 打ち切られた 時の 残り
            if (s_backFrom != null && s_backFrom != this) s_backFrom.ClearActors(true);
            s_back = null; s_backFrom = null;
            Restore(sn);
        }

        sealed class Snap
        {
            public string map;
            public readonly List<(string key, string sheet, Vector2Int cell, Dir dir, float alpha, JObject spr)> actors = new List<(string, string, Vector2Int, Dir, float, JObject)>();
            public readonly List<(Vector2Int home, bool hidden, Vector2Int cell, Dir dir, bool active)> npcs = new List<(Vector2Int, bool, Vector2Int, Dir, bool)>();
            public JObject see, evs;
            public bool folHidden, heroHidden;
            /// <summary>台本が 並べた 仲間(戦闘の 後も TK では その場に 立って いる)。台本が 並べて いなければ null。</summary>
            public List<(string id, Vector2Int cell, Dir dir, bool visible)> fol;
        }

        Snap Snapshot()
        {
            var sn = new Snap { map = m_world != null && m_world.Current != null ? m_world.Current.id : null, see = TkSee, evs = TkEvs, folHidden = m_folHidden, heroHidden = m_heroHidden };
            foreach (var kv in m_actors)
                if (kv.Value != null) sn.actors.Add((kv.Key, SheetOf(kv.Key), kv.Value.Cell, kv.Value.Facing, kv.Value.Alpha, m_spr.TryGetValue(kv.Key, out var sp) ? sp : null));
            if (m_folTouched && !m_folHidden && Followers != null)
            {
                sn.fol = new List<(string, Vector2Int, Dir, bool)>();
                for (int i = 0; i < Followers.Members.Count && i < Followers.Ids.Count; i++)
                { var m = Followers.Members[i]; if (m != null) sn.fol.Add((Followers.Ids[i], m.Cell, m.Facing, m.Visible)); }
                foreach (var kv in Followers.Extras) if (kv.Value != null) sn.fol.Add((kv.Key, kv.Value.Cell, kv.Value.Facing, true));
            }
            if (m_world != null)
                foreach (var n in m_world.Npcs)
                    if (n != null && n.Character != null) sn.npcs.Add((n.Home, m_world.StoryHidden.Contains(n), n.Character.Cell, n.Character.Facing, n.Active));
            return sn;
        }

        void Restore(Snap sn)
        {
            var w = m_world;
            if (sn == null || w == null || w.Current == null || w.Current.id != sn.map) return;
            foreach (var a in sn.actors)
            {
                var ch = Spawn(a.key, a.sheet, a.cell.x, a.cell.y, a.dir);
                if (ch == null) continue;
                if (a.spr != null) m_spr[a.key] = a.spr;
                if (a.alpha < 1f) ch.SetAlpha(a.alpha);
            }
            foreach (var n in w.Npcs)
            {
                if (n == null) continue;
                foreach (var q in sn.npcs)
                {
                    if (q.home != n.Home) continue;
                    if (q.hidden) w.StoryHidden.Add(n);
                    if (n.Character != null && n.Character.Cell != q.cell && !n.Data.wander) n.Character.Place(q.cell.x, q.cell.y, q.dir);
                    break;
                }
            }
            if (sn.folHidden && Followers != null) { Followers.SetVisible(false); m_folHidden = true; }
            if (sn.fol != null && Followers != null)
            {
                m_folTouched = true;
                foreach (var f in sn.fol) if (!Has(Followers.Ids, f.id) && PartyHas(f.id)) Followers.Extra(f.id, w.builder, Player).Place(f.cell.x, f.cell.y, f.dir);
                for (int i = 0; i < Followers.Members.Count && i < Followers.Ids.Count; i++)
                    foreach (var f in sn.fol)
                        if (f.id == Followers.Ids[i] && Followers.Members[i] != null) { Followers.Members[i].Place(f.cell.x, f.cell.y, f.dir); Followers.Members[i].SetVisible(f.visible); break; }
            }
            if (sn.heroHidden && Player != null) { Player.SetVisible(false); m_heroHidden = true; }
            if (sn.see != null) TkSee = sn.see;
            if (sn.evs != null) TkEvs = sn.evs;
            w.RefreshEvents();
            ApplySee(TkSee);   // 戦闘の 前に TK で 見えて いた 物(倒した ボスも TK では 台本の 間 残る)
        }
        public void Save() => Inner.Save();

        /// <summary>台本が終わった/中断した/場所が移ったときに残った人物を消し、主人公と仲間を元に戻す。</summary>
        public void ClearActors() => ClearActors(false);
        /// <summary>hard: 場所移り・戦闘(TK setMap の CAMX.hard: カメラも 瞬時に 戻す)。そうで なければ TK autoTick の ように なめらかに 戻す。</summary>
        public void ClearActors(bool hard)
        {
            LeaveVoid();
            ResetFx(hard || Instant);
            foreach (var a in m_actors.Values) if (a != null) Kill(a.gameObject);
            if (m_world != null && m_world.worldCamera != null) m_world.worldCamera.storyKeep.Clear();
            if (m_world != null && m_world.StoryShown.Count > 0) { m_world.StoryShown.Clear(); m_world.RefreshEvents(); }
            m_actors.Clear(); m_sheets.Clear(); m_spr.Clear(); m_walking.Clear(); m_off = Vector2Int.zero;
            if (m_heroMark != null) m_heroMark.Set(null, m_world != null ? m_world.builder : null);
            if (m_heroHidden && Player != null) Player.SetVisible(true);
            m_heroHidden = false;
            if ((m_folHidden || m_folTouched) && Followers != null) Followers.ShowHidden(Player);
            m_folHidden = false; m_folTouched = false;
        }

        // ---------------- 台本の人物の命令 ----------------

        WorldCharacter Player => m_world != null && m_world.player != null ? m_world.player.Character : null;
        WorldFollowers Followers => m_world != null ? m_world.followers : null;

        public IEnumerator Act(JToken o)
        {
            var w = m_world;
            if (w == null || w.Current == null || Player == null) yield break;
            string op = (string)o["op"], a = o["a"] is JValue av0 ? (string)av0 : null;
            w.NoteStoryOp(op);
            switch (op)
            {
                case "actor":
                    {
                        string how = (string)o["how"] ?? "fixed";
                        // runScript(nakama.js:4795)は 始めに FOL = [](仲間は 消え、台本の 人物として 立つ)
                        if (how == "script" && !m_folHidden && Followers != null) { Followers.SetVisible(false); m_folHidden = true; }
                        var p = Position(o, how);
                        m_spr[a] = o["spr"] as JObject;
                        string sheet = TkMob.Sheet((string)o["sheet"], m_void != null ? null : w.Current, (int)o["x"], (int)o["y"]);
                        var ch = Spawn(a, sheet, p.x, p.y, DirUtil.Parse((string)o["dir"] ?? "down"));
                        var h = Player.Cell;
                        // TK の 主人公の 位置との ずれ(場所の 入り方が 違う とき。fol / place は これで 寄せる)
                        m_off = h - new Vector2Int((int)o["x"] - (int)o["rx"], (int)o["y"] - (int)o["ry"]);
                        if (ch != null && o["alpha"] != null && o["alpha"].Type != JTokenType.Null) ch.SetAlpha((float)o["alpha"]);
                        bool tileOk = TileOk(p.x, p.y), onHero = p == h && !((string)o["how"] == "put" && (int)o["rx"] == 0 && (int)o["ry"] == 0), tex = ch != null && ch.HasSheet;
                        int overlap = 0; foreach (var kv in m_actors) if (kv.Key != a && kv.Value != null && kv.Value.Cell == p) overlap++;
                        PlaceLog.Add($"{StoryRunner.CurrentScript}\t{a}\t{sheet}\t{p.x}\t{p.y}\t{h.x}\t{h.y}\t{how}\t{(int)o["x"]}\t{(int)o["y"]}\t{(int)o["x"] - (int)o["rx"]}\t{(int)o["y"] - (int)o["ry"]}\t{StageId}\t{(string)o["m"]}\t{(tileOk ? 1 : 0)}{(onHero ? 1 : 0)}{overlap}{(tex ? 1 : 0)}");
                        break;
                    }
                case "move":
                    {
                        var d = DirUtil.Parse((string)o["d"]);
                        float sec = (o["ms"] != null ? (float)o["ms"] : 260f) / 1000f;
                        // TK startMove は 待たない(walk の wait(ms + 10) は 台本の 時計 at で 表れる)。同じ 人の 次の 歩きは 前の 歩きの 後
                        { var mv = MoveOp(a, d, sec); while (mv.MoveNext()) yield return mv.Current; }
                        break;
                    }
                case "face":
                    {
                        var d = DirUtil.Parse((string)o["dir"]);
                        if (a == "hero") Player.Face(d);
                        else if (m_actors.TryGetValue(a, out var c) && c != null) c.Face(d);
                        break;
                    }
                case "exit": Remove(a); break;
                case "emote":
                    {
                        // TK emote: e.mark = mark; se('cursor'); wait(650); e.mark = null
                        WorldMark mk = null;
                        if (a == "hero") { if (m_heroMark == null) m_heroMark = Player.gameObject.AddComponent<WorldMark>(); mk = m_heroMark; }
                        else if (m_actors.TryGetValue(a, out var c) && c != null) mk = c.GetComponent<WorldMark>() ?? c.gameObject.AddComponent<WorldMark>();
                        if (mk == null) break;
                        string m = (string)o["m"];
                        mk.Set(m, w.builder);
                        StoryAudio.Se("cursor");
                        if (!Instant) { float t = 0; while (t < 0.65f) { t += Time.deltaTime; yield return null; } }
                        if (mk != null) mk.Set(null, w.builder);
                        break;
                    }
                case "heroAt":
                    {
                        // TK が PL.x / PL.y を直に書きかえる場面(kinri_story.js sceneStone など)
                        int x = (int)o["x"], y = (int)o["y"];
                        if (!InStage(x, y)) break;
                        var was = Player.Cell; Player.Place(x, y, Player.Facing); GatherFollowers(); m_off = Vector2Int.zero;
                        // 遠くへ 移ったら カメラも すぐ 主人公へ(TK の カメラは いつも 主人公が 中心)
                        if (Cam != null && Mathf.Abs(x - was.x) + Mathf.Abs(y - was.y) > 1)
                        {
                            // 前の 話し手の 所へ 寄ったままだと、移った 先が 映らない(TK は 後ろの 仲間には 寄らないので 起きない)
                            if (m_auto && !m_camScript) { Cam.storyW.Set(0f); Cam.storyZoom.Set(1f); Cam.storyFocusTarget = null; }
                            Cam.Snap();
                        }
                        break;
                    }
                case "heroSpr":
                    {
                        // 主人公の 見た目の 差しかえ(TK RC.spr)。null で 元へ、"" は 姿なし。台本の 後も 残る(操作を 返す 間)
                        w.SetHeroLook(o["sheet"] == null || o["sheet"].Type == JTokenType.Null ? null : (string)o["sheet"]);
                        break;
                    }
                case "prop":
                    {
                        // 白い 扉の 開き具合(TK s.open): {"op":"prop","a":"a3","open":0.5}
                        if (a != null && m_actors.TryGetValue(a, out var pc) && pc != null && o["open"] != null) pc.PropOpen = (float)o["open"];
                        break;
                    }
                case "view":
                    {
                        // 町を 見わたす(TK nakama.js:8723 k === 'view')。pan は 升 [x0, y0, x1, y1]
                        if (o["pan"] is JArray pn && pn.Count >= 4) SceneArt.Pan((float)pn[0], (float)pn[1], (float)pn[2], (float)pn[3]);
                        else SceneArt.EndPan();
                        break;
                    }
                case "heroHide":
                    {
                        bool v = (bool)o["v"];
                        Player.SetVisible(!v); m_heroHidden = v;
                        break;
                    }
                default:
                    { var fx = ActFx(o); while (fx != null && fx.MoveNext()) yield return fx.Current; }   // すぐ 終わる 命令は 1コマも 待たない(入れ子の yield return は 終わって いても 1コマ かかる)
                    break;
            }
        }

        static bool Has(IReadOnlyList<string> ids, string id) { for (int i = 0; i < ids.Count; i++) if (ids[i] == id) return true; return false; }
        static bool PartyHas(string id) => WorldBridge.PartyIds().Contains(id);

        void GatherFollowers()
        {
            // TK gatherFollowers(scene_map.js:44): 仲間は 全員 主人公の マスへ
            var f = Followers; if (f == null) return;
            foreach (var m in f.Members) if (m != null) m.Place(Player.Cell.x, Player.Cell.y, Player.Facing);
        }

        // ---------------- 位置の決め方(TK と同じ) ----------------

        Vector2Int Position(JToken o, string how)
        {
            var w = m_world; var h = Player.Cell;
            int x = (int)o["x"], y = (int)o["y"], rx = (int)o["rx"], ry = (int)o["ry"];
            if (how == "near" && o["near"] is JObject nr)
            {
                var avoid = new List<Vector2Int>();
                if (nr["avoid"] is JArray av) foreach (var k in av) if (m_actors.TryGetValue((string)k, out var c) && c != null) avoid.Add(c.Cell);
                return NearFree((int)nr["min"], (int)nr["max"], avoid);
            }
            if (how == "script") return FreeNear(h.x + rx, h.y + ry);
            // 主人公の マスに じかに 置く 物(kinri_story.js: 主人公の 足もとの 影・倒れた 主人公の 絵)は 主人公の マスへ
            if (how == "put" && rx == 0 && ry == 0) return h;
            if (o["rel"] is JObject rel && m_actors.TryGetValue((string)rel["a"], out var b) && b != null)
            {
                var t = new Vector2Int(b.Cell.x + (int)rel["dx"], b.Cell.y + (int)rel["dy"]);
                return Free(t.x, t.y) ? t : FreeNear(t.x, t.y);
            }
            // 決まった位置: TK の座標。主人公が TK と違う所に居て そこが塞がっていれば、主人公からの ずれ → 近くの空き
            if (Free(x, y)) return new Vector2Int(x, y);
            if (Free(h.x + rx, h.y + ry)) return new Vector2Int(h.x + rx, h.y + ry);
            return FreeNear(x, y);
        }

        /// <summary>TK passable(scene_map.js:23): 通れるタイルで、塞ぐ人(出来事・舞台の人物)が居ない。</summary>
        bool Passable(int x, int y)
        {
            var w = m_world;
            if (!TileOk(x, y)) return false;
            if (m_void == null) foreach (var n in w.Npcs) if (n != null && n.Active && n.Blocks && n.Cell.x == x && n.Cell.y == y) return false;
            foreach (var c in m_actors.Values) if (c != null && c.Cell.x == x && c.Cell.y == y) return false;
            return true;
        }

        bool Free(int x, int y) => Passable(x, y) && Player.Cell != new Vector2Int(x, y);

        /// <summary>TK nearFree(main.js:22)。</summary>
        public Vector2Int NearFree(int minD, int maxD, List<Vector2Int> avoid)
        {
            var h = Player.Cell; var fol = new List<Vector2Int>();
            if (Followers != null && !m_folHidden) { foreach (var m in Followers.Members) if (m != null) fol.Add(m.Cell); foreach (var m in Followers.Extras.Values) if (m != null) fol.Add(m.Cell); }
            Vector2Int best = default; int bd = int.MaxValue, by = int.MaxValue; bool found = false;
            for (int y = h.y - maxD; y <= h.y + maxD; y++)
                for (int x = h.x - maxD; x <= h.x + maxD; x++)
                {
                    int d = Mathf.Abs(x - h.x) + Mathf.Abs(y - h.y);
                    if (d < minD || d > maxD) continue;
                    if (!Passable(x, y)) continue;
                    var c = new Vector2Int(x, y);
                    if (fol.Contains(c)) continue;
                    if (avoid != null && avoid.Contains(c)) continue;
                    // c.sort((a, b) => a.d - b.d || a.y - b.y)(安定な並べ替え: 同じ d・y なら 先に 見つけた 左の方)
                    if (d < bd || (d == bd && y < by)) { best = c; bd = d; by = y; found = true; }
                }
            return found ? best : new Vector2Int(h.x, h.y - 1);
        }

        /// <summary>TK runScript の freeNear(nakama.js:4786): 扉・出口・主人公・人の居ないマス。近い順(マンハッタン距離 6 まで)。</summary>
        public Vector2Int FreeNear(int x, int y)
        {
            bool Ok(int a, int b)
            {
                if (!Passable(a, b)) return false;
                var tn = m_void != null ? "FLOOR" : m_world.Current.TileName(a, b);
                if (tn == "DOOR" || tn == "TEXIT") return false;
                if (Player.Cell.x == a && Player.Cell.y == b) return false;
                // TK の EVS に 居る 物だけ(Unity の 移り口の 出来事は TK では タイル・町の 枠なので 数えない)
                if (m_void == null) foreach (var n in m_world.Npcs) if (n != null && n.Active && !(n.Data != null && n.Data.IsTransfer && !n.Blocks) && n.Cell.x == a && n.Cell.y == b) return false;
                return true;
            }
            if (Ok(x, y)) return new Vector2Int(x, y);
            for (int d = 1; d <= 6; d++)
                for (int dy = -d; dy <= d; dy++)
                    for (int dx = -d; dx <= d; dx++)
                    {
                        if (Mathf.Abs(dx) + Mathf.Abs(dy) != d) continue;
                        if (Ok(x + dx, y + dy)) return new Vector2Int(x + dx, y + dy);
                    }
            return new Vector2Int(x, y);
        }

        static Dir FaceTo(Vector2Int from, Vector2Int to)
        {
            int dx = to.x - from.x, dy = to.y - from.y;
            if (Mathf.Abs(dx) > Mathf.Abs(dy)) return dx < 0 ? Dir.Left : Dir.Right;
            return dy < 0 ? Dir.Up : Dir.Down;
        }

        IEnumerator Step(WorldCharacter c, Dir d, float sec)
        {
            var dv = DirUtil.Delta(d);
            if (Instant) { c.Place(c.Cell.x + dv.x, c.Cell.y + dv.y, d); yield break; }
            c.StepTo(d, sec);
            float t = 0f;
            while (c != null && c.IsMoving && t < 2f) { c.Tick(Time.deltaTime, out _); t += Time.deltaTime; yield return null; }
            // TK walk: wait(ms + 10)
            float rest = 0.01f; while (rest > 0) { rest -= Time.deltaTime; yield return null; }
        }

        IEnumerator StepHero(Dir d, float sec)
        {
            var p = Player; var from = p.Cell; var dv = DirUtil.Delta(d);
            if (Instant) { p.Place(from.x + dv.x, from.y + dv.y, d); GatherFollowers(); yield break; }
            p.StepTo(d, sec);
            if (Followers != null && !m_folHidden) Followers.Follow(from, sec);
            float t = 0f;
            while (p != null && p.IsMoving && t < 2f) { p.Tick(Time.deltaTime, out _); t += Time.deltaTime; yield return null; }
        }

        WorldCharacter Spawn(string key, string sheet, int x, int y, Dir dir)
        {
            Remove(key);
            var w = m_world;
            if (w == null || w.builder == null || w.builder.Root == null) return null;
            // 幼いころは 主人公と ガンツを 子どもの 絵に(TK drawPartyChar の 差しかえ)
            if (sheet == "chars/party_hero" || sheet == "chars/party_ganz") sheet = WorldAssets.PartySheet(sheet.Substring("chars/party_".Length));
            var tex = string.IsNullOrEmpty(sheet) ? null : WorldAssets.LoadTexture(WorldAssets.TkRoot, sheet);
            if (tex == null) Debug.LogWarning("[World] 舞台の人物の歩行シートが無い: " + sheet);
            var go = new GameObject("Actor_" + key);
            go.transform.SetParent(w.builder.Root, false);
            var ch = go.AddComponent<WorldCharacter>();
            ch.Setup(w.builder, tex, w.Current.ts, w.builder.standTilt, new Color(0.7f, 0.6f, 0.4f));
            if (!ch.IsProp) ch.SetFootShadow(sheet != null && sheet.StartsWith("chars/kid_") ? 11f : sheet != null && sheet.StartsWith("chars/party_") ? 15f : 14f, w.builder, w.Current.ts);
            ch.Place(x, y, dir);
            m_actors[key] = ch; m_sheets[key] = sheet;
            var cam = w.worldCamera;
            if (cam != null) { if (!cam.storyKeep.Contains(ch.transform)) cam.storyKeep.Add(ch.transform); if (Player != null && !cam.storyKeep.Contains(Player.transform)) cam.storyKeep.Add(Player.transform); }
            return ch;
        }

        void Remove(string key)
        {
            if (key == null) return;
            if (m_actors.TryGetValue(key, out var a) && a != null) { if (m_world != null && m_world.worldCamera != null) m_world.worldCamera.storyKeep.Remove(a.transform); Kill(a.gameObject); }
            m_actors.Remove(key); m_sheets.Remove(key);
        }

        static void Kill(GameObject go)
        {
            // 消した ものが その場で 数えられないよう 名前と 表示を 先に 外す(Destroy は フレームの 終わり)
            go.SetActive(false);
            if (Application.isPlaying) Object.Destroy(go); else Object.DestroyImmediate(go);
        }
    }
}
