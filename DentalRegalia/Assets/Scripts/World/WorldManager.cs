using System;
using System.Collections;
using System.Collections.Generic;
using DentalRegalia.Battle;
using DentalRegalia.Story;
using UnityEngine;

namespace DentalRegalia.World
{
    /// <summary>
    /// マップ探索のまとめ役(TK scene_map.js + main.js の探索部分)。
    /// マップの非同期読み込み・組み立て、NPC/イベント配置、通行判定、調べる/話す、場所移動(暗転+地名)、
    /// エンカウント、戦闘からの戻り、仲間の隊列、メニュー、物語(Story)への受け渡しを受け持つ。
    /// シーンに 1 つ置く(足りない部品 = MapBuilder / プレイヤー / カメラ / 光 / 表示 は自動で作る)。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    [DefaultExecutionOrder(-50)]
    public class WorldManager : MonoBehaviour
    {
        public static WorldManager Instance { get; private set; }

        [Header("Start")]
        public bool autoStart = true;
        [Tooltip("新しいゲームの開始地点(TK main.js prologue: setMap('T0', TA(0,'pro_pl') = (11,20), 'up'))")]
        public string startMap = "T0";
        public int startX = 11, startY = 20;
        public Dir startDir = Dir.Up;

        [Header("Encounter / Transfer")]
        public bool encountersEnabled = true;
        [Tooltip("場所移動の暗転(秒、片道。TK transfer: 180ms)")]
        public float transferFade = 0.18f;

        [Header("Parts (空なら自動生成)")]
        public MapBuilder builder;
        public PlayerController player;
        public WorldCamera worldCamera;
        public WorldLighting lighting;
        public WorldHud hud;
        public WorldFollowers followers;
        [Tooltip("建物の裏に隠れた主人公を重ねて見せる影絵(WorldSilhouette.shader)")]
        public Material silhouetteMaterial;
        public WorldReveal reveal;

        // ---- 公開イベント ----
        public static event Action<MapData> MapLoaded;
        public static event Action<MapData> MapUnloading;
        public static event Action<MapData, Vector2Int> Stepped;
        public static event Action<MapEventData> EventActivated;
        public static event Action<MapData, EncounterRequest> EncounterTriggered;

        // ---- 状態 ----
        public MapData Current { get; private set; }
        public int MapVersion { get; private set; }
        public readonly List<WorldNpc> Npcs = new List<WorldNpc>();
        /// <summary>true の間はプレイヤーが動けない(会話・場所移動・イベント・物語の演出・UI の窓)。</summary>
        /// <summary>台本が 消した 地図の 出来事(TK EVS から 外された 物)。地図を 読み直すと 空に。</summary>
        public readonly HashSet<WorldNpc> StoryHidden = new HashSet<WorldNpc>();
        /// <summary>台本の 間 出し続ける 地図の 出来事(TK では 戦闘の 後も 地図に 残る ボス など)。地図を 読み直すと 空に。</summary>
        public readonly HashSet<WorldNpc> StoryShown = new HashSet<WorldNpc>();
        public bool Busy => m_busy > 0 || m_loading || WorldDialogue.IsOpen || WorldBridge.UiOpen || WorldBridge.StoryBusy || GameFlow.IsTransitioning;
        public bool Loading => m_loading;
        public int BusyCount => m_busy;
        public string LastDialogueFirstLine { get; private set; }
        public int DialogueCount { get; private set; }
        public int TransferCount { get; private set; }
        public string LastError { get; private set; }
        /// <summary>最後に出した戦闘の依頼(確認用)。</summary>
        public EncounterRequest LastEncounter { get; private set; }
        /// <summary>直前のマップの読み込み〜組み立ての秒数(確認用)。</summary>
        public float LastLoadSeconds { get; private set; }

        int m_busy;
        bool m_loading;
        float m_bumpUntil;
        Transform m_eventRoot;

        void Awake()
        {
            if (Instance != null && Instance != this) Debug.LogWarning("[World] WorldManager が 2 つある");
            Instance = this;
            EnsureParts();
            InstallStoryStage();
        }

        WorldStoryStage m_stage;
        void InstallStoryStage()
        {
            if (StoryRunner.Stage is WorldStoryStage) return;
            m_stage = new WorldStoryStage(StoryRunner.Stage, this);
            StoryRunner.Stage = m_stage;
            StoryRunner.ScriptFinished += OnScriptFinished;
        }
        void OnScriptFinished(string id) { m_stage?.ClearActors(); }

        void OnDestroy()
        {
            if (m_stage != null)
            {
                StoryRunner.ScriptFinished -= OnScriptFinished;
                if (StoryRunner.Stage == m_stage) StoryRunner.Stage = m_stage.Inner;
                m_stage.ClearActors();
                m_stage = null;
            }
            if (Instance == this) Instance = null;
            GameMenu.WarpTargets = null; GameMenu.WarpTo = null; GameMenu.InDungeon = null; GameMenu.EscapeDungeon = null; GameMenu.PartyOrderChanged = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null; MapLoaded = null; MapUnloading = null; Stepped = null; EventActivated = null; EncounterTriggered = null; s_encMap = null; s_heroSheet = null; s_forced = null; s_forcedMap = null; MenuBlocked = null;
            s_bossBattle = null;
        }

        /// <summary>今 始めたボス戦の troopId(戦闘シーンをはさんでも残る)。</summary>
        static string s_bossBattle;

        void Start()
        {
            // メニュー(GameMenu)へ World の処理をつなぐ(テレポ・ダンジョン脱出・並び替え)
            GameMenu.WarpTargets = WarpTargets;
            GameMenu.WarpTo = v => StartCoroutine(WarpToRoutine(v, null));
            GameMenu.InDungeon = () => Current != null && Current.kind == "dungeon";
            GameMenu.EscapeDungeon = () => StartCoroutine(EscapeRoutine(null));
            GameMenu.PartyOrderChanged = GatherFollowers;
            if (autoStart) StartCoroutine(StartRoutine());
        }

        void EnsureParts()
        {
            if (builder == null) builder = GetComponentInChildren<MapBuilder>();
            if (builder == null) builder = new GameObject("MapBuilder").AddComponent<MapBuilder>();
            if (builder.transform.parent == null && builder.gameObject != gameObject) builder.transform.SetParent(transform, false);

            if (lighting == null) lighting = FindAnyObjectByType<WorldLighting>();
            if (lighting == null) lighting = gameObject.AddComponent<WorldLighting>();
            if (lighting.presets == null || lighting.presets.Count == 0) lighting.presets = WorldLighting.DefaultPresets();
            if (lighting.sun == null)
            {
                foreach (var l in FindObjectsByType<Light>())
                    if (l.type == LightType.Directional) { lighting.sun = l; break; }
                if (lighting.sun == null)
                {
                    lighting.sun = new GameObject("Sun").AddComponent<Light>();
                    lighting.sun.type = LightType.Directional;
                }
            }
            if (WorldAssets.EffectMaterial == null && lighting.particleMaterial != null)
            {
                var em = new Material(lighting.particleMaterial) { name = "WorldEffect" };
                var dot = WorldLighting.SoftDot();
                em.mainTexture = dot;
                if (em.HasProperty("_BaseMap")) em.SetTexture("_BaseMap", dot);
                WorldAssets.EffectMaterial = builder.OwnPersistent(em);
            }

            if (worldCamera == null)
            {
                var cam = Camera.main;
                if (cam == null)
                {
                    var go = new GameObject("Main Camera") { tag = "MainCamera" };
                    cam = go.AddComponent<Camera>();
                }
                worldCamera = cam.GetComponent<WorldCamera>();
                if (worldCamera == null) worldCamera = cam.gameObject.AddComponent<WorldCamera>();
            }

            if (player == null)
            {
                var go = new GameObject("Player");
                go.transform.SetParent(transform, false);
                go.AddComponent<WorldCharacter>();
                player = go.AddComponent<PlayerController>();
            }
            if (hud == null) hud = GetComponentInChildren<WorldHud>();
            if (hud == null) hud = gameObject.AddComponent<WorldHud>();
            if (followers == null) followers = GetComponentInChildren<WorldFollowers>();
            if (followers == null) followers = new GameObject("Followers").AddComponent<WorldFollowers>();
            followers.transform.SetParent(transform, false);
            if (builder.edgeFadeTemplate == null) builder.edgeFadeTemplate = lighting.particleMaterial;
            if (reveal == null) reveal = GetComponent<WorldReveal>();
            if (reveal == null) reveal = gameObject.AddComponent<WorldReveal>();
            reveal.world = this;
        }

        // ================= 開始 =================

        IEnumerator StartRoutine()
        {
            var st = GameFlow.State;
            bool fromBattle = GameFlow.ReturningFromBattle;
            bool newGame = string.IsNullOrEmpty(st.mapId);
            string id = newGame ? startMap : st.mapId;
            int x = newGame ? startX : st.x, y = newGame ? startY : st.y;
            Dir dir = newGame ? startDir : (Dir)Mathf.Clamp(st.dir, 0, 3);
            if (!WorldMapSource.Exists(id)) { Debug.LogWarning("[World] セーブのマップが無い: " + id + " → " + startMap); id = startMap; x = startX; y = startY; dir = startDir; newGame = true; }
            bool woke = !newGame && !fromBattle && x < 0;   // 全滅(Battle が T<lastTown> / x=-1 で送る)
            m_busy++;
            yield return LoadRoutine(id, x, y, dir, !fromBattle, woke);
            m_busy--;

            if (fromBattle) m_stage?.RestoreAfterBattle();
            if (fromBattle) yield return AfterBattle();
            // 全滅して宿で目を覚ました文(PartyStore.PendingWakeMessage)
            if (!string.IsNullOrEmpty(PartyStore.PendingWakeMessage))
            {
                string msg = PartyStore.PendingWakeMessage;
                PartyStore.PendingWakeMessage = "";
                m_busy++;
                yield return Say(new[] { msg });
                if (PartyStore.PendingWakeAt == "academy" && Current != null)
                {
                    bool closed = false;   // TK: 門をくぐった文のあと 学院を開く
                    if (WorldBridge.OpenAcademy(Current.region, false, () => closed = true)) { yield return null; while (!closed && WorldBridge.UiOpen) yield return null; }
                }
                m_busy--;
            }
            PartyStore.PendingWakeAt = "";
            if (!fromBattle) yield return EnterRoutine();
        }

        /// <summary>
        /// ボスに勝ったことを記録する。boss&lt;n&gt; の旗は地方の番号(ゼロ=boss10 は地方 9)。
        /// 魔王(boss8)と蝕神(boss9)は続けて戦う 1 つの戦い: TK finalBoss() と同じく、2 戦目に勝って初めて倒したことにする。
        /// 1 戦目だけで記録すると、2 戦目に負けて戻った時に魔王がいなくなり、物語が進まなくなる。
        /// </summary>
        public static void RecordBossWin(SaveData st, int n, string troop)
        {
            if (n == 8) return;
            void Add(string k) { if (!st.beatenBosses.Contains(k)) st.beatenBosses.Add(k); }
            if (n == 9) { Add("8"); Add("9"); st.SetFlag("boss8"); return; }
            Add(n >= 0 ? n.ToString() : troop);
            if (n >= 0) st.SetFlag("boss" + (n == 10 ? 9 : n));
        }

        /// <summary>戦闘から戻った: ボスに勝ったなら撃破を記録して Story へ。</summary>
        IEnumerator AfterBattle()
        {
            var outcome = GameFlow.LastBattleOutcome;
            GameFlow.LastBattleOutcome = BattleOutcome.None;
            string troop = PartyStore.LastTroopId ?? "";
            int n = PartyStore.LastBossIndex;
            bool boss = n >= 0 || (troop.StartsWith("ura:") && !troop.StartsWith("ura:f")) || (s_bossBattle != null && s_bossBattle == troop);
            s_bossBattle = null;
            if (outcome != BattleOutcome.Win || !boss) yield break;
            var st = GameFlow.State;
            RecordBossWin(st, n, troop);
            RefreshEvents();
            m_busy++;
            try { WorldBridge.OnBossBeaten(troop); } catch (Exception ex) { Debug.LogException(ex); }
            m_busy--;
            yield return WaitStory();
            RefreshEvents();
            SettleFollowers();
        }

        // ================= マップ読み込み =================

        /// <summary>マップを読み込んでプレイヤーを (x,y) に置く(コルーチン)。x&lt;0 なら決まった開始位置。</summary>
        public IEnumerator LoadRoutine(string mapId, int x, int y, Dir dir, bool showName = true, bool wakeUp = false)
        {
            m_loading = true;
            float t0 = Time.realtimeSinceStartup;
            LoadedMap lm = null;
            yield return WorldMapSource.Load(mapId, r => lm = r);
            if (lm == null || lm.Map == null)
            {
                LastError = "map not found: " + mapId;
                Debug.LogError("[World] " + LastError);
                m_loading = false;
                yield break;
            }
            try { Place(lm, x, y, dir, wakeUp); }
            catch (Exception ex) { LastError = mapId + ": " + ex.Message; Debug.LogException(ex); }
            LastLoadSeconds = Time.realtimeSinceStartup - t0;
            m_loading = false;
            if (showName && hud != null && Current != null) hud.ShowMapName(Current.name);
        }

        void Place(LoadedMap lm, int x, int y, Dir dir, bool wakeUp)
        {
            var map = lm.Map;
            if (Current != null) MapUnloading?.Invoke(Current);
            Npcs.Clear(); StoryHidden.Clear(); StoryShown.Clear();
            Current = map;
            MapVersion++;
            var mapRoot = builder.Build(lm);
            if (!m_playerReady || m_playerKid != WorldAssets.KidOn) SetupPlayerVisual(map);

            m_eventRoot = new GameObject("Events").transform;
            m_eventRoot.SetParent(mapRoot, false);
            foreach (var e in map.events) SpawnEvent(e);
            m_extraKey = null;
            RefreshEvents();

            if (x < 0 || y < 0 || !map.InBounds(x, y))
            {
                if (wakeUp && WakePoint(map, out x, out y, out var wd)) dir = wd;
                else FindStart(map, out x, out y, ref dir);
            }
            player.Character.Place(x, y, dir);
            player.transform.SetParent(transform, false);
            GatherFollowers();

            worldCamera.target = player.transform;
            worldCamera.SetBounds(map.w, map.h);
            worldCamera.Snap();
            lighting.Apply(map, player.transform, mapRoot);
            RecordPosition();
            VisitMap(map);
            MapLoaded?.Invoke(map);
        }

        bool m_playerReady, m_playerKid, m_heroGone;
        /// <summary>幼いころの 旗が 変わったら 主人公・仲間の 絵を 替える(台本の 後・場所移り)。</summary>
        public void RefreshPartyLook()
        {
            if (Current == null || player == null) return;
            if (m_playerReady && m_playerKid != WorldAssets.KidOn) { var c = player.Character.Cell; var f = player.Character.Facing; SetupPlayerVisual(Current); player.Character.Place(c.x, c.y, f); }
        }
        void SetupPlayerVisual(MapData map)
        {
            m_playerKid = WorldAssets.KidOn;
            var tex = (string.IsNullOrEmpty(s_heroSheet) ? null : WorldAssets.LoadTexture(WorldAssets.TkRoot, s_heroSheet)) ?? WorldAssets.LoadTexture(WorldAssets.TkRoot, WorldAssets.PartySheet("hero")) ?? WorldAssets.LoadTexture(WorldAssets.TkRoot, "chars/party_hero");
            player.Character.Setup(builder, tex, map.ts, builder.standTilt, new Color(0.25f, 0.4f, 0.85f), true);
            player.Character.SetFootShadow(m_playerKid ? 11f : 18f, builder, map.ts);   // TK: drawShadow(x+24, y+42, 18)・幼いころ 11
            if (silhouetteMaterial != null) player.Character.EnableSilhouette(builder, silhouetteMaterial);
            if (s_heroSheet == "") player.Character.SetVisible(false); else if (m_heroGone) player.Character.SetVisible(true);
            m_heroGone = s_heroSheet == "";
            m_playerReady = true;
        }

        static List<string> s_forced; static string s_forcedMap;
        /// <summary>この地図に居る間だけの隊列(主人公を除く。回想の s2vx など)。null で仲間の並び。</summary>
        public List<string> ForcedFollowers { get => s_forced; set { s_forced = value; s_forcedMap = value == null ? null : Current?.id; } }

        static string s_heroSheet;
        /// <summary>主人公の見た目の差しかえ(null 元どおり / "" 姿なし / 歩行シート)。地図を移っても残るので、使った側が null に戻す。</summary>
        public static string HeroSheet => s_heroSheet;
        public void SetHeroLook(string sheet)
        {
            if (sheet == s_heroSheet) return;
            s_heroSheet = sheet;
            if (Current == null || player == null || !m_playerReady) return;
            var c = player.Character.Cell; var f = player.Character.Facing; SetupPlayerVisual(Current); player.Character.Place(c.x, c.y, f);
        }
        /// <summary>true を返す間は、取消でメニューを開かず、ブザーだけ鳴らす(Story が入れる)。</summary>
        public static Func<bool> MenuBlocked;

        public void GatherFollowers()
        {
            if (followers != null && Current != null) followers.Gather(builder, player.Character, FollowerIds());
        }

        /// <summary>場面・話・メニューの後: 仲間を集めず、立っている所に残す(TK と同じ)。</summary>
        void SettleFollowers()
        {
            if (followers != null && Current != null) followers.Settle(builder, player.Character, FollowerIds());
        }

        List<string> FollowerIds()
        {
            if (ForcedFollowers == null || s_forcedMap != Current.id) return WorldBridge.PartyIds();
            var ids = new List<string>(ForcedFollowers); ids.Insert(0, "hero"); return ids;
        }

        /// <summary>
        /// 全滅して目を覚ます位置: 町なら宿屋の前(TK TA(r,'innFront') = 宿屋の扉の 1 つ下、下向き)、
        /// 序章の森(K)なら入ってきた階段の 1 つ上(上向き)。
        /// </summary>
        bool WakePoint(MapData m, out int x, out int y, out Dir dir)
        {
            x = y = -1; dir = Dir.Down;
            // Battle が書いた「目を覚ます所」(TK bossRetreat / uraBack)
            string at = PartyStore.PendingWakeAt;
            if (at == "academy")
                foreach (var e in m.events)
                    if (e.IsTransfer && e.toMap != null && e.toMap.EndsWith("_academy") && m.IsPassable(e.x, e.y + 1)) { x = e.x; y = e.y + 1; dir = Dir.Up; return true; }
            if (at == "spring")
                foreach (var e in m.events)
                    if (WorldSpring.Is(e, m.id)) { x = e.x; y = e.y + 1; dir = Dir.Up; return true; }
            var anchors = m.raw?.Obj("extra")?.Obj("anchors") ?? m.raw?.Obj("anchors");
            if (m.kind == "town")
            {
                if (m.hasInnFront && m.InBounds(m.innFrontX, m.innFrontY)) { x = m.innFrontX; y = m.innFrontY; dir = Dir.Down; return true; }
                if (anchors?.Get("innFront") is List<object> a && a.Count >= 2 && a[0] is double ax && a[1] is double ay && m.InBounds((int)ax, (int)ay))
                { x = (int)ax; y = (int)ay; dir = Dir.Down; return true; }
                foreach (var e in m.events)
                    if (e.IsTransfer && e.toMap != null && e.toMap.EndsWith("_inn") && m.IsPassable(e.x, e.y + 1))
                    { x = e.x; y = e.y + 1; dir = Dir.Down; return true; }
            }
            if (m.id.StartsWith("K"))
            {
                var up = m.raw?.Obj("extra")?.Obj("up");
                if (up != null)
                {
                    // TK kinri_story.js 532: 階段の 1 つ上(通れなければ 階段の上)
                    x = up.Int("x"); y = up.Int("y") - 1; dir = Dir.Up;
                    if (!m.IsPassable(x, y)) y = up.Int("y");
                    return true;
                }
            }
            return false;
        }

        void FindStart(MapData map, out int x, out int y, ref Dir dir)
        {
            var st = map.raw?.Obj("start") ?? map.raw?.Obj("extra")?.Obj("entry");
            if (st != null && map.InBounds(st.Int("x"), st.Int("y")) && map.IsPassable(st.Int("x"), st.Int("y"))) { x = st.Int("x"); y = st.Int("y"); return; }
            if (WakePoint(map, out x, out y, out var wd)) { dir = wd; return; }
            int cx = map.w / 2, cy = map.h / 2;
            for (int r = 0; r < Mathf.Max(map.w, map.h); r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue;
                        int px = cx + dx, py = cy + dy;
                        if (map.IsPassable(px, py) && EventAt(px, py) == null) { x = px; y = py; return; }
                    }
            x = cx; y = cy;
        }

        /// <summary>TK setMap: 町に入ったら S.towns / S.lastTown、ダンジョンなら S.duns(ワープ先の一覧)。</summary>
        void VisitMap(MapData m)
        {
            var st = GameFlow.State;
            if (m.kind == "town")
            {
                st.SetFlag("town:" + m.region);
                try { var p = PartyStore.Current; if (p.LastTown != m.region) { p.LastTown = m.region; PartyStore.Commit(); } }
                catch (Exception ex) { Debug.LogWarning("[World] LastTown: " + ex.Message); }
            }
            else if (m.kind == "dungeon") st.SetFlag("dun:" + m.region);
        }

        /// <summary>マップに入った後(TK transfer の後半: onMapEnter)。町ではオートセーブ(TK autoSave)。</summary>
        IEnumerator EnterRoutine()
        {
            if (Current == null) yield break;
            if (Current.kind == "town") { try { PartyStore.Commit(); GameFlow.Save(); } catch (Exception ex) { Debug.LogWarning("[World] autosave: " + ex.Message); } }
            m_busy++;
            try { WorldBridge.OnMapEnter(Current.id); }
            catch (Exception ex) { Debug.LogException(ex); }
            yield return null;
            yield return WaitStory();
            m_busy--;
            RefreshEvents();
            SettleFollowers();
        }

        IEnumerator WaitStory()
        {
            while (WorldBridge.StoryBusy) yield return null;
        }

        bool m_storyWasBusy, m_wasRoam;
        bool m_recallStory;   // 回想を 通った 場面の 間(戻る ときも TK は 地名を 出さない)

        /// <summary>
        /// 物語の途中で戦闘を挟むと、その場面を始めたコルーチンは前の World と一緒に消える。
        /// 物語が終わったら必ずここで人物の見え方と隊列を今の旗に合わせる(倒した相手が残って見えないように)。
        /// </summary>
        void LateUpdate()
        {
            bool b = WorldBridge.StoryBusy, roam = StoryRoam.Free;
            if (roam && !m_wasRoam && WorldStoryStage.Active != null) WorldStoryStage.Active.RoamStart();
            m_wasRoam = roam;
            if (StoryRecall.On) m_recallStory = true; else if (!b && !roam) m_recallStory = false;
            if (m_storyWasBusy && !b && !roam && Current != null && !m_loading) { RefreshEvents(); RefreshPartyLook(); SettleFollowers(); }
            m_storyWasBusy = b || roam;   // 途中で 歩ける 間は まだ 場面の 中(隠した 仲間を 戻さない)
        }

        // ================= イベントの見え方 =================

        static int BossIndexOfRegion(int r) => r == 9 ? 10 : r;

        public static bool BossBeaten(int r)
        {
            var st = GameFlow.State;
            int n = BossIndexOfRegion(r);
            return st.HasFlag("boss" + r) || (st.beatenBosses != null && (st.beatenBosses.Contains(n.ToString()) || st.beatenBosses.Contains("boss" + n)));
        }

        /// <summary>旗・段階・倒したボス・Story から見て、その出来事が 今 出ているか(舞台の 出し入れは 含まない)。</summary>
        public bool EventVisible(MapEventData e, MapData map)
        {
            var st = GameFlow.State;
            bool on = e.VisibleAt(st.step)
                && (string.IsNullOrEmpty(e.condFlag) || st.HasFlag(e.condFlag))
                && (string.IsNullOrEmpty(e.hideFlag) || !st.HasFlag(e.hideFlag));
            if (!on) { }
            else if (!string.IsNullOrEmpty(e.condFlag) || !string.IsNullOrEmpty(e.hideFlag)) { }   // 旗で決まる(書き出しの cond / hideWhen)
            else if (e.IsBoss || e.kind == "boss")
            {
                string troop = BossTroopId(e);
                on = troop.StartsWith("boss") ? !BossBeaten(map.region) : !(st.beatenBosses != null && st.beatenBosses.Contains(troop));
            }
            else if (e.kind == "barrier") on = !BossBeaten(map.region);           // TK: r<7 && !S.flags['boss'+r]
            else if (e.kind == "circle" && e.conditional) on = BossBeaten(map.region);  // TK: cond: S.flags['boss'+r]
            // 幼いころの序章(K*): kidOnly は旗 kid の間だけ。Story が消す出来事(仲間になった魔物・ヤミガラス等)は Story に従う
            if (on && e.raw != null && e.raw.Bool("kidOnly") && !st.HasFlag("kid")) on = false;
            if (map.id.StartsWith("K") || e.sprType == "nk" || e.sprType == "vx")   // 迷宮の 闇に堕ちた仲間・地下の 騎士も Story が 決める
            {
                bool? sv = WorldBridge.IsEventVisible(e.Json, map.id);
                if (sv.HasValue) on = on && sv.Value;
            }
            return on;
        }

        /// <summary>倒したボス・ボス後の魔法陣・聖冠で消える結界・宝箱の開閉を今の状態に合わせる。</summary>
        WorldNpc SpawnEvent(MapEventData e)
        {
            var go = new GameObject((e.isExtra ? "Extra" : "Ev") + e.index + "_" + e.kind);
            go.transform.SetParent(m_eventRoot, false);
            var npc = go.AddComponent<WorldNpc>();
            // 書き出しに 絵の 名が 無い 裏の 霊(spr {type:'ura', kind}: 白の 門の 奥の リリア など)は 台本の 人物と 同じ シートで
            if (string.IsNullOrEmpty(e.sprite) && e.sprType == "ura" && e.raw != null && e.raw.Get("spr") is Dictionary<string, object> us && us.Str("kind") is string uk && !string.IsNullOrEmpty(uk)
                && WorldAssets.LoadTexture(WorldAssets.TkRoot, "chars/ura_" + uk) != null) e.sprite = "chars/ura_" + uk;
            // 揺り籠の そばの 白い花(ura_clear の 後)など、書き出しに 絵の 名が 無い 小道具
            if (string.IsNullOrEmpty(e.sprite) && e.sprType != null && e.sprType.StartsWith("s2") && WorldAssets.LoadTexture(WorldAssets.TkRoot, "chars/" + e.sprType) != null) e.sprite = "chars/" + e.sprType;
            // U5 の 揺り籠の 王: 書き出しは 会話の 途中(騎士に 変わった 後)の 絵を 記録している。TK の 最初は 白い 王(ura:king)で、台本の evSpr が k1→k2→k3 と 変える
            if (e.sprite == "chars/uraW_k1" && e.kind == "boss") e.sprite = "chars/ura_king";
            Texture2D sheet = string.IsNullOrEmpty(e.sprite) ? null : WorldAssets.LoadTexture(WorldAssets.TkRoot, e.sprite);
            if (!string.IsNullOrEmpty(e.sprite) && sheet == null) Debug.LogWarning("[World] char sprite not found: " + e.sprite + " (" + Current?.id + ")");
            npc.Init(e, builder, sheet, builder.standTilt);
            Npcs.Add(npc);
            return npc;
        }

        string m_extraKey;
        /// <summary>
        /// Story の追加の人(StoryQuest.ExtraPeople: 依頼主・届け先・町を歩く人)を置く。中身が変わった時だけ置き直す
        /// (話して依頼の状態が変わった後の RefreshEvents から呼ばれる)。触れたら いつもの TryHandle → 断られたら lines。
        /// </summary>
        void SyncExtraPeople()
        {
            if (Current == null || m_eventRoot == null) return;
            var list = WorldBridge.ExtraPeople(Current.id);
            string key = list == null ? "" : string.Join("\n", list);
            if (key == m_extraKey) return;
            m_extraKey = key;
            for (int i = Npcs.Count - 1; i >= 0; i--)
            {
                var n = Npcs[i];
                if (n == null || !n.Data.isExtra) continue;
                Current.events.Remove(n.Data);
                Npcs.RemoveAt(i);
                Destroy(n.gameObject);
            }
            if (list == null) return;
            int k = 0;
            foreach (var js in list)
            {
                if (!(MiniJson.Parse(js) is Dictionary<string, object> d)) { Debug.LogWarning("[World] ExtraPeople の JSON を読めない: " + js); continue; }
                var e = MapData.ParseEvent(d, 10000 + k++, Current.id);
                e.isExtra = true;
                Current.events.Add(e);
                SpawnEvent(e);
            }
        }

        public void RefreshEvents()
        {
            if (Current == null) return;
            SyncExtraPeople();
            var st = GameFlow.State;
            foreach (var n in Npcs)
            {
                if (n == null) continue;
                var e = n.Data;
                bool on = EventVisible(e, Current);
                if (!on && StoryShown.Contains(n)) on = true;
                if (on && StoryHidden.Contains(n)) on = false;
                n.SetActive(on);
                if (n.IsChest) n.SetChestOpen(n.IsOpenedChest(), false);
                if (on && n.Character != null && (e.npc || e.kind == "npc" || e.sprType == "person")) n.SetMark(WorldBridge.EventMark(e.Json, Current.id), builder);
                else n.SetMark(null, builder);
            }
        }

        // ================= 判定 =================

        public bool CanEnter(int x, int y, WorldNpc self)
        {
            if (Current == null || !Current.IsPassable(x, y)) return false;
            foreach (var n in Npcs)
                if (n != self && n.Blocks && n.Cell.x == x && n.Cell.y == y) return false;
            if (self != null && player.Cell.x == x && player.Cell.y == y) return false;
            // 台本の 途中で 歩ける 間、舞台の 人・扉は 通れない(TK の actor は block)
            if (StoryRoam.Free && WorldStoryStage.Active != null && WorldStoryStage.Active.ActorBlocks(x, y)) return false;
            return true;
        }

        /// <summary>歩き回る人が 立たない マス:戸口・出口・階段と、その となり(ふさがれると 中へ 入れない。TK scene_map.js byDoor)</summary>
        public static bool ByDoor(MapData m, int x, int y)
        {
            bool D(int a, int b)
            {
                var t = m.TileName(a, b); if (t == "DOOR" || t == "TEXIT" || t == "MAT" || t == "STAIRU" || t == "STAIRD") return true;
                foreach (var e in m.events) if (e.x == a && e.y == b && !e.block && !e.npc && (e.onTouch || e.IsTransfer)) return true;
                return false;
            }
            return D(x, y) || D(x, y - 1) || D(x, y + 1) || D(x - 1, y) || D(x + 1, y);
        }

        /// <summary>(x,y) の居るイベント(消えているものは除く)。</summary>
        public WorldNpc EventAt(int x, int y)
        {
            foreach (var n in Npcs) if (n != null && n.Active && n.Cell.x == x && n.Cell.y == y) return n;
            return null;
        }

        // ================= プレイヤーから =================

        /// <summary>決定: 前のマスのイベントを調べる(カウンター越しも。TK actionCheck)。</summary>
        public void Interact()
        {
            if (Current == null) return;
            var c = player.Cell;
            var dv = DirUtil.Delta(player.Facing);
            var f = c + dv;
            var e = EventAt(f.x, f.y);
            if (e == null && !Current.IsPassable(f.x, f.y) && (Current.tiles == null || Current.TileName(f.x, f.y) == "COUNTER"))
                e = EventAt(f.x + dv.x, f.y + dv.y);
            if (e == null)
            {
                var here = EventAt(c.x, c.y);
                if (here != null && !here.Data.block) e = here;
            }
            // 踏んで移る階段・出口は、決定では動かない(TK: touch だけで act を持たない)。着いた場所が階段の上でも戻されない
            if (e != null && e.Data.onTouch && !e.Data.block && e.Data.IsTransfer) return;
            if (e == null) { DungeonMech.TryLook(this, f.x, f.y); return; }   // 仕掛けの後だけ出る 調べ物(Export)
            StartCoroutine(RunEvent(e, false));
        }

        /// <summary>1 マス歩き終えた(TK onArrive)。</summary>
        public void OnPlayerArrived(int x, int y)
        {
            RecordPosition();
            var e = EventAt(x, y);
            if (e != null && (e.Data.IsTransfer || e.Data.onTouch || e.Data.kind == "touch"))
            {
                StartCoroutine(RunEvent(e, true));
                return;
            }
            Stepped?.Invoke(Current, new Vector2Int(x, y));
            StepEncounter();
        }

        /// <summary>そのマスへ進めない: ボス・結界は TK の bump で起動、壁の中の扉はそこで移る。</summary>
        public void OnPlayerBump(int x, int y)
        {
            if (Time.time < m_bumpUntil || Busy) return;
            var e = EventAt(x, y);
            if (e == null) return;
            if (e.Data.IsTransfer && (!Current.IsPassable(x, y) || e.Blocks)) { m_bumpUntil = Time.time + 0.5f; StartCoroutine(RunEvent(e, true)); return; }
            if (e.Data.IsBoss || e.Data.kind == "boss" || e.Data.kind == "barrier") { m_bumpUntil = Time.time + 0.9f; StartCoroutine(RunEvent(e, false)); }
        }

        /// <summary>物語の通行止め(StoryDirector.IsBlocked)。止めたら true(文があれば出す)。</summary>
        public bool CheckStoryBlock(int x, int y)
        {
            if (Current == null || !WorldBridge.IsBlocked(Current.id, x, y)) return false;
            if (Time.time >= m_bumpUntil)
            {
                m_bumpUntil = Time.time + 0.9f;
                var msg = WorldBridge.BlockedMessage(Current.id, x, y);
                if (!string.IsNullOrEmpty(msg)) StartCoroutine(BusyWrap(Say(msg.Split('\f'))));
            }
            return true;
        }

        /// <summary>取消: メニュー(UI の GameMenu.Open(onClose))。</summary>
        public void RaiseCancel()
        {
            if (MenuBlocked != null && MenuBlocked()) { Story.StoryAudio.Se("buzzer"); return; }
            RecordPosition();
            try { PartyStore.Commit(); } catch (Exception) { }
            bool closed = false;
            if (!WorldBridge.OpenMenu(() => closed = true)) return;
            StartCoroutine(WaitMenu(() => closed));
        }

        IEnumerator WaitMenu(Func<bool> closed)
        {
            m_busy++;
            yield return null;
            while (!closed() && WorldBridge.UiOpen) yield return null;
            m_busy--;
            RefreshEvents();
            SettleFollowers();
        }

        /// <summary>先頭が歩き出した(隊列を動かす)。</summary>
        public void OnPlayerStepStart(Vector2Int from, float duration)
        {
            if (followers != null) { followers.ClearExtras(); followers.Follow(from, duration); }
        }

        // ================= イベントの実行 =================

        IEnumerator Say(string[] lines)
        {
            if (lines == null || lines.Length == 0) yield break;
            LastDialogueFirstLine = lines[0];
            DialogueCount++;
            bool done = false;
            WorldDialogue.Show(lines, () => done = true);
            while (!done) yield return null;
        }

        IEnumerator AskYN(string q, Action<bool> result)
        {
            int pick = -1;
            WorldBridge.Ask(q, new[] { "はい", "いいえ" }, i => pick = i < 0 ? 1 : i, 1);
            while (pick < 0) yield return null;
            result(pick == 0);
        }

        /// <summary>イベントを1つ実行する(TK runEvent: 実行中は BUSY)。Story に先に渡し、扱わなければ種類ごとに処理する。</summary>
        public IEnumerator RunEvent(WorldNpc npc, bool byTouch)
        {
            var e = npc.Data;
            m_busy++;
            try
            {
                if (!byTouch) npc.FaceToward(player.Facing);
                EventActivated?.Invoke(e);
            }
            catch (Exception ex) { Debug.LogException(ex); }
            bool handled = false;
            try { handled = WorldBridge.TryHandle(e.Json, Current.id); }
            catch (Exception ex) { Debug.LogException(ex); }
            if (handled)
            {
                yield return null;
                yield return WaitStory();
                m_busy--;
                RefreshEvents();
                SettleFollowers();
                yield break;
            }
            int ver = MapVersion;
            IEnumerator body = null;
            if (DungeonMech.Owns(e)) body = DungeonMech.Run(this, npc);   // ダンジョンの仕掛け(Export)
            else if (e.hasChest || npc.IsChest) body = ChestRoutine(npc);
            else if (!string.IsNullOrEmpty(e.shop)) body = ShopRoutine(e);
            else if (e.inn >= 0) body = InnRoutine(e);
            else if (e.church || e.kind == "church") body = ChurchRoutine(e);
            else if (e.academy) body = AcademyRoutine(e);
            else if (e.IsBoss || e.kind == "boss") body = BossRoutine(npc);
            else if (WorldSpring.Is(e, Current.id)) body = SpringRoutine();
            else if (e.kind == "circle") body = CircleRoutine(e);
            else if (e.IsTransfer || e.StepEntry(GameFlow.State.step)?.hasDest == true) body = MoveEventRoutine(e);
            else
            {
                var lines = WorldBridge.LinesFor(e);
                if (lines != null && lines.Length > 0) body = Say(lines);
            }
            if (body != null) yield return body;
            m_busy--;
            if (ver == MapVersion) RefreshEvents();
        }

        // ---- 扉・階段・出入口(段階ごとの dest。dest が無い段階は台詞だけ) ----
        IEnumerator MoveEventRoutine(MapEventData e)
        {
            int step = GameFlow.State.step;
            // 森の階段(gated)の台詞は「まだ 通れない」時のもの。通せんぼは Story が TryHandle で済ませているので、ここへ来たら通す
            bool gated = e.raw != null && e.raw.Bool("gated");
            var sl = gated ? null : e.StepEntry(step);
            string map; int tx, ty; Dir? td;
            if (sl != null)
            {
                if (!sl.hasDest)
                {
                    // この段階では まだ 通れない(例: 塔の扉「固く 閉ざされている」)
                    var l = WorldBridge.LinesFor(e);
                    if (l != null && l.Length > 0) yield return Say(l);
                    yield break;
                }
                map = sl.destMap; tx = sl.destX; ty = sl.destY; td = sl.destHasDir ? sl.destDir : (Dir?)null;
            }
            else { map = e.toMap; tx = e.toX; ty = e.toY; td = e.toHasDir ? e.toDir : (Dir?)null; }
            // 台詞(最後が問いなら その選択肢で決める)
            string[] lines = sl != null ? WorldBridge.LinesFor(e) : null;
            AskData ask = null;
            if (lines != null && lines.Length > 0 && e.asks != null)
                foreach (var a in e.asks) if (a != null && a.text == lines[lines.Length - 1]) { ask = a; break; }
            if (ask != null)
            {
                if (lines.Length > 1) { var pre = new string[lines.Length - 1]; Array.Copy(lines, pre, pre.Length); yield return Say(pre); }
            }
            else
            {
                if (lines != null && lines.Length > 0) yield return Say(lines);
                if (!e.npc && e.asks != null && e.asks.Count > 0 && (lines == null || lines.Length == 0)) ask = e.asks[0];
            }
            if (ask != null)
            {
                int pick = -1;
                var ch = ask.choices != null && ask.choices.Length > 0 ? ask.choices : new[] { "はい", "いいえ" };
                WorldBridge.Ask(ask.text, ch, i => pick = i < 0 ? ch.Length - 1 : i, ch.Length - 1);
                while (pick < 0) yield return null;
                if (pick != 0) yield break;
            }
            yield return TransferRoutine(map, tx, ty, td, true, TransferSe(e, map));
        }

        /// <summary>
        /// TK の transfer の音: 階段・ダンジョンの出入りは stairs、フィールドどうし・町からフィールドへは鳴らさない、
        /// ほか(町の建物・フィールドから町)は door。
        /// </summary>
        string TransferSe(MapEventData e, string target)
        {
            string from = Current != null ? Current.id : "";
            bool Under(string id) => id.Length > 0 && (id[0] == 'D' || id[0] == 'U' || id[0] == 'K');
            if (e.kind == "stairs" || Under(from) || Under(target)) return "stairs";
            if (target.StartsWith("F") && (from.StartsWith("F") || from.StartsWith("T"))) return "none";
            return "door";
        }

        static void PlaySe(string name)
        {
            try { Sfx.Play(name); } catch (Exception ex) { Debug.LogWarning("[World] Sfx " + name + ": " + ex.Message); }
        }

        // ---- 宝箱(TK main.js buildEvents: chest / openChest) ----
        IEnumerator ChestRoutine(WorldNpc npc)
        {
            var e = npc.Data;
            var st = GameFlow.State;
            if (npc.IsOpenedChest() || !e.hasChest)
            {
                if (!e.hasChest) Debug.LogWarning("[World] 宝箱の中身が書き出されていない: " + Current.id + " (" + e.x + "," + e.y + ")");
                yield return Say(new[] { "宝箱は からっぽだ。" });
                yield break;
            }
            if (!string.IsNullOrEmpty(e.chestKey) && !st.openedChests.Contains(e.chestKey)) st.openedChests.Add(e.chestKey);
            npc.SetChestOpen(true, true);
            yield return new WaitForSeconds(0.38f);
            string got;
            int count = Mathf.Max(1, e.chestN);
            if (!string.IsNullOrEmpty(e.chestItem))
            {
                bool equip = e.chestKind == "equip" || (e.chestKind == null && WorldBridge.IsEquip(e.chestItem));
                if (equip) WorldBridge.AddEquip(e.chestItem, count); else WorldBridge.AddItem(e.chestItem, count);
                string nm = !string.IsNullOrEmpty(e.chestName) ? e.chestName : PartyStore.Data.ItemName(e.chestItem);
                got = count > 1 ? nm + "を " + count + "個 手に入れた!" : nm + "を 手に入れた!";
            }
            else
            {
                WorldBridge.AddGold(e.chestGold);
                got = e.chestGold + "G を 手に入れた!";
            }
            // TK getInfo: se('chest')。装備(大事な物)は ファンファーレ
            if (e.chestKind == "equip") { try { AudioDirector.PlayMe("fanfare"); } catch (Exception ex) { Debug.LogWarning("[World] fanfare: " + ex.Message); } }
            else PlaySe("chest");
            yield return Say(new[] { "宝箱を あけた!\n" + got });
        }

        // ---- 店・宿・教会 ----
        IEnumerator ShopRoutine(MapEventData e)
        {
            bool closed = false;
            if (!WorldBridge.OpenShop(e.shop, () => closed = true)) { var l = WorldBridge.LinesFor(e); if (l != null) yield return Say(l); yield break; }
            yield return null;
            while (!closed && WorldBridge.UiOpen) yield return null;
        }

        IEnumerator InnRoutine(MapEventData e)
        {
            bool closed = false;
            if (!WorldBridge.OpenInn(e.inn, () => closed = true)) { var l = WorldBridge.LinesFor(e); if (l != null) yield return Say(l); yield break; }
            yield return null;
            while (!closed && WorldBridge.UiOpen) yield return null;
        }

        IEnumerator ChurchRoutine(MapEventData e)
        {
            bool closed = false;
            int cr = e.raw?.Get("church") is double cd ? (int)cd : Current.region;
            if (WorldBridge.OpenChurch(cr, () => closed = true))
            {
                yield return null;
                while (!closed && WorldBridge.UiOpen) yield return null;
                yield break;
            }
            // UI に教会が無い間: 冒険の記録だけ(TK churchService の「冒険の記録」)
            bool yes = false;
            yield return AskYN("冒険の記録を つけますか?", b => yes = b);
            if (yes) { RecordPosition(); PartyStore.Commit(); GameFlow.Save(); yield return Say(new[] { "冒険の記録を つけた。" }); }
        }

        /// <summary>花の泉(TK nakama.js battle2: 飲むと全快、ura_rest の旗、オートセーブ)。旗が立つと、裏の章で倒れた時に ここで目を覚ます。</summary>
        IEnumerator SpringRoutine()
        {
            yield return Say(new[] { "白百合の 根もとに、澄んだ 水が 湧いている。\nひと口 飲むと、痛みが すっと 引いていった。" });
            PartyStore.HealAll(); PlaySe("heal"); GameFlow.State.SetFlag("ura_rest");
            yield return Say(new[] { "みんなの HPと MPが すべて もどった!" });
            RecordPosition(); PartyStore.Commit(); GameFlow.Save();
            UIKit.Toast("オートセーブしました");
        }

        IEnumerator AcademyRoutine(MapEventData e)
        {
            bool closed = false;
            var ad = e.raw?.Obj("academy");
            int r = ad != null ? ad.Int("r", Current.region) : Current.region;
            bool circle = ad != null && ad.Bool("circle");
            if (WorldBridge.OpenAcademy(r, circle, () => closed = true))
            {
                yield return null;
                while (!closed && WorldBridge.UiOpen) yield return null;
                yield break;
            }
            // UI に学院が無い間: TK の あいさつだけ
            yield return Say(new[] { "叡智の学院へ ようこそ。\n学んだ言霊は、あなたの 力になります。" });
        }

        // ---- ボス(TK main.js bossEvent) ----
        public string BossTroopId(MapEventData e)
        {
            if (!string.IsNullOrEmpty(e.bossTroop)) return e.bossTroop;
            var raw = e.raw;
            foreach (var k in new[] { "troop", "troopId", "boss" })
                if (raw != null && raw.Get(k) is string s && s.Length > 0) return s;
            if (Current != null && Current.id.StartsWith("U"))
            {
                var spr = raw?.Obj("spr");
                string key = spr?.Str("k") ?? spr?.Str("id") ?? spr?.Str("kind") ?? "x";
                return "ura:" + key;
            }
            return "boss" + BossIndexOfRegion(Current != null ? Current.region : 0);
        }

        const string BossPre9 = "虚無の王ゼロ「……知を 求める者よ。\n聖王が遺した 最後の試練は、我。」\f虚無の王ゼロ「汝の 学びが 真のものならば……その光で、我を 照らしてみよ。」";

        IEnumerator BossRoutine(WorldNpc npc)
        {
            string troop = BossTroopId(npc.Data);
            int r = Current.region;
            if (troop.StartsWith("boss"))
            {
                string pre = r == 9 ? BossPre9 : StoryText.BossPre(r);
                if (!string.IsNullOrEmpty(pre)) yield return Say(pre.Split('\f'));
            }
            StartBattle(troop, true);
        }

        // ---- 光の魔法陣(ボス撃破後の脱出) ----
        IEnumerator CircleRoutine(MapEventData e)
        {
            if (Current.kind != "dungeon")
            {
                var l = WorldBridge.LinesFor(e);
                if (l != null && l.Length > 0) yield return Say(l);
                yield break;
            }
            bool yes = false;
            var own = WorldBridge.LinesFor(e);   // U5 は「白い 光の 魔法陣だ。王の間へ 戻りますか?」
            yield return AskYN(own != null && own.Length > 0 && own[0].Contains("魔法陣だ") ? own[0] : "光の魔法陣だ。\nダンジョンの外へ 出ますか?", b => yes = b);
            if (!yes) yield break;
            PlaySe("teleport");
            if (e.IsTransfer) yield return TransferRoutine(e.toMap, e.toX, e.toY, e.toHasDir ? e.toDir : (Dir?)null, true, "none");
            else yield return LeaveDungeon(Current.region);
        }

        /// <summary>TK leaveDungeon: D&lt;r&gt;_0 の上り階段の行き先(魔城は F7 の門前、塔は F0 の塔の前、他は F&lt;r&gt; の入口の下)。</summary>
        IEnumerator LeaveDungeon(int r)
        {
            string first = "D" + r + "_0";
            LoadedMap d0 = null;
            if (Current.id == first) d0 = new LoadedMap { Map = Current };
            else yield return WorldMapSource.Load(first, lm => d0 = lm);
            if (d0 != null)
                foreach (var e in d0.Map.events)
                    if (e.IsTransfer && e.toMap.StartsWith("F"))
                    {
                        yield return TransferRoutine(e.toMap, e.toX, e.toY, Dir.Down, true, "stairs");
                        yield break;
                    }
            Debug.LogWarning("[World] ダンジョンの出口が見つからない: " + first);
        }

        IEnumerator EscapeRoutine(Action done)
        {
            m_busy++;
            yield return null;
            while (WorldBridge.UiOpen) yield return null;   // メニューが閉じるのを待つ(TK MENU_ACTION)
            yield return LeaveDungeon(Current.region);
            m_busy--;
            done?.Invoke();
        }

        /// <summary>TK warpMenu: 一度訪れた町と、入口まで来たダンジョン・塔(表示名, 値)。</summary>
        public IList<KeyValuePair<string, string>> WarpTargets()
        {
            var st = GameFlow.State;
            var list = new List<KeyValuePair<string, string>>();
            var names = RegionNames();
            for (int r = 0; r <= 7; r++) if (st.HasFlag("town:" + r) || r == 0) list.Add(new KeyValuePair<string, string>(names.town(r), "T" + r));
            for (int r = 0; r <= 9; r++) if (st.HasFlag("dun:" + r)) list.Add(new KeyValuePair<string, string>(r == 9 ? "叡智の塔" : r == 8 ? "魔城の門前" : names.dungeon(r) + "の入口", "D" + r));
            return list;
        }

        /// <summary>TK warpTo: 町はフィールドから入った所、ダンジョンは入口の外。</summary>
        IEnumerator WarpToRoutine(string v, Action done)
        {
            m_busy++;
            yield return null;
            while (WorldBridge.UiOpen) yield return null;   // メニューが閉じるのを待つ(TK MENU_ACTION)
            if (!string.IsNullOrEmpty(v) && v.Length >= 2)
            {
                if (v[0] == 'T')
                {
                    int r = v[1] - '0';
                    LoadedMap f = null;
                    yield return WorldMapSource.Load("F" + r, lm => f = lm);
                    bool moved = false;
                    if (f != null)
                        foreach (var e in f.Map.events)
                            if (e.IsTransfer && e.toMap == "T" + r) { yield return TransferRoutine(e.toMap, e.toX, e.toY, Dir.Up, true, "none"); moved = true; break; }
                    if (!moved) yield return TransferRoutine("T" + r, -1, -1, Dir.Up, true, "none");
                }
                else if (v[0] == 'D' && int.TryParse(v.Substring(1), out var dr)) yield return LeaveDungeon(dr);
            }
            m_busy--;
            done?.Invoke();
        }

        struct RegionNameFns { public Func<int, string> town, dungeon; }
        static RegionNameFns RegionNames()
        {
            var towns = new Dictionary<int, string>(); var duns = new Dictionary<int, string>();
            try
            {
                var ta = Resources.Load<TextAsset>("TK/data/regions");
                object v = ta != null ? MiniJson.Parse(ta.text) : null;
                if (v is Dictionary<string, object> dv) v = dv.Get("REGIONS") ?? dv.Get("regions");
                if (v is List<object> l)
                    for (int i = 0; i < l.Count; i++)
                        if (l[i] is Dictionary<string, object> d) { towns[i] = d.Str("town", "T" + i); duns[i] = d.Str("dungeon", "D" + i); }
            }
            catch (Exception) { }
            return new RegionNameFns { town = r => towns.TryGetValue(r, out var s) ? s : "T" + r, dungeon = r => duns.TryGetValue(r, out var s) ? s : "D" + r };
        }

        // ================= 場所移動 =================

        public void Transfer(MapEventData e)
        {
            if (!e.IsTransfer) return;
            StartCoroutine(BusyWrap(MoveEventRoutine(e)));
        }

        /// <summary>外から(Story・確認用): mapId の (x,y) へ暗転して移る。</summary>
        public bool Transfer(string mapId, int x, int y, Dir? dir)
        {
            if (!WorldMapSource.Exists(mapId)) { Debug.LogWarning("[World] transfer target map not found: " + mapId); return false; }
            StartCoroutine(BusyWrap(WorldBridge.StoryBusy ? StoryTransfer(mapId, x, y, dir) : TransferRoutine(mapId, x, y, dir, true)));
            return true;
        }

        IEnumerator BusyWrap(IEnumerator r) { m_busy++; yield return r; m_busy--; }

        // ---- 台本の 途中の 場所移り ----
        // TK の setMap は その場で 地図を 差しかえるので、溶暗の 下で 人を 並べ終えてから 明ける。
        // 色つきの 溶暗(白など)が 掛かって いれば その まま、無ければ 黒で 覆い、並べる 命令が 続く 間は 明けない
        bool m_storyHold; int m_storyOpFrame; float m_storyOpTime;
        static readonly HashSet<string> s_setupOps = new HashSet<string> { "actor", "fol", "face", "exit", "see", "evs", "place", "alpha", "spr", "evSpr", "heroAt", "heroHide", "heroSpr", "camTint", "cam", "prop", "stage" };

        /// <summary>舞台が 命令を 受けた(覆いを 明ける 合図)。</summary>
        public void NoteStoryOp(string op)
        {
            if (!m_storyHold) return;
            m_storyOpTime = Time.unscaledTime;
            if (!s_setupOps.Contains(op)) m_storyHold = false;
        }

        IEnumerator StoryTransfer(string mapId, int x, int y, Dir? dir)
        {
            m_busy++;
            var fx = worldCamera != null ? WorldScreenFx.For(worldCamera.GetComponent<Camera>()) : null;
            bool covered = fx != null && fx.fade.b >= 0.99f;
            if (!covered) yield return ScreenFader.FadeTo(1f, transferFade);
            m_storyHold = !covered; m_storyOpTime = Time.unscaledTime;
            yield return LoadRoutine(mapId, x, y, dir ?? player.Facing, !StoryRecall.On && !m_recallStory, false);   // 回想の 中と 戻りでは 地名を 出さない(TK noName)
            TransferCount++; m_storyOpTime = Time.unscaledTime;
            if (!covered)
            {
                while (m_storyHold && WorldBridge.StoryBusy && !DialogueService.IsOpen && Time.unscaledTime - m_storyOpTime < 0.5f) yield return null;
                m_storyHold = false;
                yield return ScreenFader.FadeTo(0f, transferFade);
            }
            m_busy--;
            yield return EnterRoutine();
        }

        /// <summary>TK transfer: 暗転(180ms) → setMap(地名) → 明転 → onMapEnter。</summary>
        public IEnumerator TransferRoutine(string mapId, int x, int y, Dir? dir, bool enter, string se = "door")
        {
            if (!WorldMapSource.Exists(mapId)) { Debug.LogWarning("[World] transfer target map not found: " + mapId); yield break; }
            m_busy++;
            if (!string.IsNullOrEmpty(se) && se != "none") PlaySe(se);   // TK transfer: se(o.se || 'door')
            yield return ScreenFader.FadeTo(1f, transferFade);
            yield return LoadRoutine(mapId, x, y, dir ?? player.Facing, true, false);
            TransferCount++;
            yield return ScreenFader.FadeTo(0f, transferFade);
            m_busy--;
            if (enter) yield return EnterRoutine();
        }

        // ================= セーブ位置・エンカウント =================

        public void RecordPosition()
        {
            if (Current == null) return;
            var st = GameFlow.State;
            st.mapId = Current.id;
            st.x = player.Cell.x; st.y = player.Cell.y; st.dir = (int)player.Facing;
        }

        /// <summary>TK S.enc(次の戦闘までの歩数。マップをまたいで続く。新規は 20)。State.extraJson の "enc" に置く。</summary>
        public int EncounterStepsLeft
        {
            get { return ReadExtraInt("enc", 20); }
            set { WriteExtraInt("enc", value); }
        }

        static int ReadExtraInt(string key, int def)
        {
            var js = GameFlow.State.extraJson;
            if (string.IsNullOrEmpty(js)) return def;
            try { if (MiniJson.Parse(js) is Dictionary<string, object> d && d.Has(key)) return d.Int(key, def); } catch (Exception) { }
            return def;
        }

        static void WriteExtraInt(string key, int v)
        {
            Dictionary<string, object> d = null;
            var js = GameFlow.State.extraJson;
            if (!string.IsNullOrEmpty(js)) { try { d = MiniJson.Parse(js) as Dictionary<string, object>; } catch (Exception) { d = null; } }
            if (d == null) d = new Dictionary<string, object>();
            d[key] = (double)v;
            GameFlow.State.extraJson = MiniJson.Serialize(d);
        }

        /// <summary>TK main.js ENC_D: 迷宮ごとの歩数の元(広さに合わせる。どこも奥まで 14〜18 戦ほど)。</summary>
        static readonly int[] EncDungeon = { 34, 34, 34, 50, 34, 48, 36, 56, 46 };

        /// <summary>歩数の元。迷宮は地方ごと(塔・裏は 34)、野外は 44。地図の stepsBase は改修前の値が残ることがあるので使わない。</summary>
        public static int EncBase(string kind, int region) => kind != "dungeon" ? 44 : region >= 0 && region < EncDungeon.Length ? EncDungeon[region] : 34;

        /// <summary>TK newEnc: max(16, round(rint(b*0.6, b*1.4) / OPT.enc))。rint(a,b) = floor(a + rnd*(b-a+1))。</summary>
        public static int EncSteps(int b, double rnd, float optEnc)
        {
            double lo = b * 0.6, hi = b * 1.4;
            int r = (int)Math.Floor(lo + rnd * (hi - lo + 1));
            return Math.Max(16, (int)Math.Floor(r / (double)(optEnc > 0f ? optEnc : 1f) + 0.5));
        }

        public int NewEnc() => EncSteps(EncBase(Current.kind, Current.region), Math.Min(0.999999, UnityEngine.Random.value), GameOptions.Data != null ? GameOptions.Data.enc : 1f);

        /// <summary>TK encQuiet: 迷宮の階段・ボス・出口から 4 歩、調べられる物(宝箱・人は除く)から 2 歩の内では魔物を出さない。</summary>
        public bool EncQuiet()
        {
            if (Current == null || Current.kind != "dungeon") return false;
            var c = player.Cell;
            bool Near(int x, int y, int d) => Mathf.Abs(x - c.x) + Mathf.Abs(y - c.y) <= d;
            var ex = Current.raw?.Obj("extra");
            if (ex != null)
                foreach (var k in s_quietKeys) { var p = ex.Obj(k); if (p != null && Near(p.Int("x"), p.Int("y"), 4)) return true; }
            foreach (var n in Npcs)
            {
                if (n == null || !n.Active) continue;
                var e = n.Data;
                if (e.npc || e.hasChest || n.IsChest || (e.onTouch && !e.block)) continue;
                if (Near(n.Cell.x, n.Cell.y, 2)) return true;
            }
            return false;
        }
        static readonly string[] s_quietKeys = { "up", "down", "bossAt", "exitAt" };

        public bool HasEncounter => Current != null && Current.raw != null && Current.raw.Obj("encounter") != null;

        /// <summary>雑魚の群れの id(フィールド・ダンジョン region&lt;n&gt; / 序章の森 kid:&lt;id&gt; / 裏ダンジョン ura:f&lt;n&gt;)。</summary>
        public string EncounterTroopId()
        {
            if (Current.id.StartsWith("K")) return "kid:" + Current.id;
            if (Current.id.StartsWith("U")) return "ura:f" + Current.id.Substring(1);
            return "region" + Current.encounterRegion;
        }

        /// <summary>戦闘背景(field_&lt;r&gt; / dungeon_&lt;r&gt;。マップに battleback / extra.nbb があれば nbb_&lt;key&gt;)。</summary>
        public string Battleback()
        {
            var nbb = Current.raw?.Str("battleback") ?? Current.raw?.Obj("extra")?.Str("nbb");
            if (!string.IsNullOrEmpty(nbb)) return nbb.StartsWith("nbb_") || nbb.StartsWith("field_") || nbb.StartsWith("dungeon_") ? nbb : "nbb_" + nbb;
            return (Current.kind == "dungeon" ? "dungeon_" : "field_") + Mathf.Max(0, Current.region);
        }

        /// <summary>歩数を数えている地図(TK BT._em。保存しない)。</summary>
        static string s_encMap;
        /// <summary>TK encounterStep。</summary>
        void StepEncounter()
        {
            if (!encountersEnabled || !HasEncounter || Busy) return;
            BattleParty party = null;
            try { party = PartyStore.Current; } catch (Exception ex) { Debug.LogWarning("[World] PartyStore: " + ex.Message); }
            if (party != null && party.Repel > 0) party.Repel--;
            int left = EncounterStepsLeft;
            if (s_encMap != Current.id) { s_encMap = Current.id; if (left < 10) EncounterStepsLeft = left = 10; }   // 場所を移った直後は出さない
            if (party != null && party.Repel % 2 == 1) return;                                                       // せいすい: 遭遇を半分に
            left--;
            if (left > 0) { EncounterStepsLeft = left; return; }
            if (EncQuiet()) { EncounterStepsLeft = 1; return; }
            EncounterStepsLeft = NewEnc();
            string troop = EncounterTroopId();
            string[] names = null;
            if (troop.StartsWith("region") && party != null)
            {
                // TK: 群れを先に作り、聖水が効いていて全員が弱ければ戦わない
                try
                {
                    var t = BattleSystem.MakeTroop(PartyStore.Data, party, Current.encounterRegion, new SystemBattleRandom(), PartyStore.Difficulty);
                    double avg = party.AvgLv();
                    if (party.Repel > 0 && t.TrueForAll(en => en.Ml + 3 < avg)) { PartyStore.Commit(); return; }
                    names = t.ConvertAll(en => en.Def.Name).ToArray();
                }
                catch (Exception ex) { Debug.LogWarning("[World] MakeTroop: " + ex.Message); }
            }
            StartBattle(troop, false, names);
        }

        public void StartBattle(string troopId, bool isBoss, string[] enemies = null)
        {
            RecordPosition();
            var req = new EncounterRequest
            {
                troopId = troopId,
                isBoss = isBoss,
                canEscape = !isBoss,
                enemies = enemies ?? new string[0],
                battleback = Battleback(),
                bgm = "",
                returnMap = Current.id,
                returnX = player.Cell.x,
                returnY = player.Cell.y,
                returnDir = (int)player.Facing,
            };
            LastEncounter = req;
            s_bossBattle = isBoss ? troopId : null;
            try { PartyStore.Commit(); } catch (Exception ex) { Debug.LogWarning("[World] Commit: " + ex.Message); }
            EncounterTriggered?.Invoke(Current, req);
            GameFlow.StartBattle(req);
        }
    }

    /// <summary>TK の物語の文(Resources/TK/data/story.json。Export が作る)。</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class StoryText
    {
        static Dictionary<string, object> s_story;
        static bool s_loaded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { s_story = null; s_loaded = false; }

        static Dictionary<string, object> Story
        {
            get
            {
                if (!s_loaded)
                {
                    s_loaded = true;
                    var ta = Resources.Load<TextAsset>("TK/data/story");
                    if (ta != null) { try { s_story = MiniJson.Parse(ta.text) as Dictionary<string, object>; } catch (Exception ex) { Debug.LogWarning("[World] story.json: " + ex.Message); } }
                }
                return s_story;
            }
        }

        /// <summary>STORY.BOSS_PRE[r](ボス戦の前の口上)。</summary>
        public static string BossPre(int r)
        {
            var s = Story;
            if (s == null) return null;
            var v = s.Get("BOSS_PRE") ?? s.Obj("STORY")?.Get("BOSS_PRE");
            if (v is List<object> l && r >= 0 && r < l.Count) return l[r] as string;
            if (v is Dictionary<string, object> d) return d.Str(r.ToString());
            return null;
        }
    }
}
