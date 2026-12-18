using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DentalRegalia.World
{
    /// <summary>
    /// マップ探索のまとめ役。マップの読み込み・組み立て、NPC 配置、通行判定、話しかけ、場所移動を受け持つ。
    /// シーンに 1 つ置く(足りない部品 = MapBuilder / プレイヤー / カメラ / 光 は自動で作る)。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    [DefaultExecutionOrder(-50)]
    public class WorldManager : MonoBehaviour
    {
        public static WorldManager Instance { get; private set; }

        [Header("Start")]
        [Tooltip("Start で自動的に読むマップ(TK/maps/<id>)。無ければ fallbackMap")]
        public bool autoStart = true;
        public string startMap = "T0";
        [Tooltip("startMap が無い時に読むマップ(WorldTest/maps/<id> も探す)")]
        public string fallbackMap = "test_town";
        [Tooltip("負なら JSON の start、無ければ中央に近い歩けるマス")]
        public int startX = -1, startY = -1;
        public Dir startDir = Dir.Down;

        [Header("Encounter / Transfer")]
        [Tooltip("encounter のあるマップで歩数が尽きたら GameFlow.StartBattle を呼ぶ")]
        public bool encountersEnabled = true;
        [Tooltip("TK の OPT.enc(エンカウント率の倍率。大きいほど多い)")]
        public float encounterRateScale = 1f;
        [Tooltip("場所移動の暗転(秒、片道)。0 で即時")]
        public float transferFade = 0.18f;

        [Header("Player")]
        [Tooltip("プレイヤーの歩行シート(TK/chars/<key> などの相対パス)。無ければ chars/index.json の先頭、それも無ければ代用の人形")]
        public string playerSprite = "chars/party_hero";

        [Header("Parts (空なら自動生成)")]
        public MapBuilder builder;
        public PlayerController player;
        public WorldCamera worldCamera;
        public WorldLighting lighting;

        // ---- 公開イベント(他担当が購読する) ----
        /// <summary>マップを組み立てた直後(地名表示・BGM など)。</summary>
        public static event Action<MapData> MapLoaded;
        /// <summary>今のマップを捨てる直前(フェードなど)。</summary>
        public static event Action<MapData> MapUnloading;
        /// <summary>プレイヤーが 1 マス歩き終えた(エンカウント判定など)。場所移動した歩では出ない。</summary>
        public static event Action<MapData, Vector2Int> Stepped;
        /// <summary>取消キー(メニューを開くなど)。</summary>
        public static event Action CancelPressed;
        /// <summary>決定で調べたイベント(宝箱など、会話以外の処理をしたい時に)。</summary>
        public static event Action<MapEventData> EventActivated;
        /// <summary>エンカウントした(GameFlow.StartBattle を呼ぶ直前)。</summary>
        public static event Action<MapData, EncounterRequest> EncounterTriggered;

        // ---- 状態 ----
        public MapData Current { get; private set; }
        /// <summary>マップを替えるたびに増える。</summary>
        public int MapVersion { get; private set; }
        public readonly List<WorldNpc> Npcs = new List<WorldNpc>();
        /// <summary>true の間はプレイヤーが動けない(会話・場所移動中)。</summary>
        public bool Busy => m_busy > 0 || WorldDialogue.IsOpen;
        /// <summary>確認用: 最後に起動した会話の 1 行目。</summary>
        public string LastDialogueFirstLine { get; private set; }
        public int DialogueCount { get; private set; }

        int m_busy;
        float m_bumpUntil;
        Transform m_eventRoot;

        void Awake()
        {
            if (Instance != null && Instance != this) { Debug.LogWarning("[World] WorldManager が 2 つある"); }
            Instance = this;
            EnsureParts();
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        void Start()
        {
            if (!autoStart) return;
            // セーブ/戦闘からの戻り: GameFlow.State の位置へ
            var st = GameFlow.State;
            if (!string.IsNullOrEmpty(st.mapId) && WorldAssets.LoadMapJson(st.mapId, out _) != null)
            {
                LoadMap(st.mapId, st.x, st.y, (Dir)Mathf.Clamp(st.dir, 0, 3));
                if (GameFlow.ReturningFromBattle) GameFlow.LastBattleOutcome = BattleOutcome.None;
                return;
            }
            string id = startMap;
            if (WorldAssets.LoadMapJson(id, out _) == null) id = fallbackMap;
            LoadMap(id, startX, startY, startDir);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null; MapLoaded = null; MapUnloading = null; Stepped = null; CancelPressed = null; EventActivated = null; EncounterTriggered = null;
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
                    var go = new GameObject("Sun");
                    lighting.sun = go.AddComponent<Light>();
                    lighting.sun.type = LightType.Directional;
                }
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
        }

        // ================= マップ読み込み =================

        /// <summary>マップを読み込んでプレイヤーを (x,y) に置く。x&lt;0 なら JSON の start → 中央付近。</summary>
        public bool LoadMap(string mapId, int x = -1, int y = -1, Dir? dir = null)
        {
            var ta = WorldAssets.LoadMapJson(mapId, out var root);
            if (ta == null) { Debug.LogError("[World] map not found: " + mapId + " (Resources/TK/maps, Resources/WorldTest/maps)"); return false; }
            MapData map;
            try { map = MapData.FromJson(ta.text, root); }
            catch (Exception ex) { Debug.LogError("[World] map parse error " + mapId + ": " + ex.Message); return false; }
            if (string.IsNullOrEmpty(map.id)) map.id = mapId;
            LoadMap(map, x, y, dir);
            return true;
        }

        public void LoadMap(MapData map, int x = -1, int y = -1, Dir? dir = null)
        {
            if (Current != null) MapUnloading?.Invoke(Current);
            ClearEvents();
            Current = map;
            MapVersion++;
            var mapRoot = builder.Build(map);

            // プレイヤーの見た目(最初の 1 回だけ)
            if (!m_playerReady) SetupPlayerVisual(map);

            m_eventRoot = new GameObject("Events").transform;
            m_eventRoot.SetParent(mapRoot, false);
            foreach (var e in map.events)
            {
                var go = new GameObject("Ev" + e.index + "_" + e.kind);
                go.transform.SetParent(m_eventRoot, false);
                var npc = go.AddComponent<WorldNpc>();
                Texture2D sheet = string.IsNullOrEmpty(e.sprite) ? null : WorldAssets.LoadTexture(map.resourceRoot, e.sprite);
                if (!string.IsNullOrEmpty(e.sprite) && sheet == null) Debug.LogWarning("[World] char sprite not found: " + e.sprite);
                npc.Init(e, builder, sheet, builder.standTilt);
                Npcs.Add(npc);
            }

            if (x < 0 || y < 0 || !map.InBounds(x, y)) FindStart(map, out x, out y);
            player.Character.Place(x, y, dir ?? player.Character.Facing);
            player.transform.SetParent(transform, false);

            worldCamera.target = player.transform;
            worldCamera.SetBounds(map.w, map.h);
            worldCamera.Snap();
            lighting.Apply(map, player.transform, mapRoot);
            RollEncounter();
            RecordPosition();
            MapLoaded?.Invoke(map);
        }

        bool m_playerReady;
        void SetupPlayerVisual(MapData map)
        {
            var tex = WorldAssets.LoadTexture(map.resourceRoot, playerSprite);
            if (tex == null)
            {
                string key = FirstCharKey();
                if (key != null) tex = WorldAssets.LoadTexture(map.resourceRoot, "chars/" + key);
            }
            player.Character.Setup(builder, tex, map.ts, builder.standTilt, new Color(0.25f, 0.4f, 0.85f), true);
            m_playerReady = true;
        }

        /// <summary>chars/index.json の先頭のキー(形式の揺れに強く: 配列/keys 配列/オブジェクトのキー)。</summary>
        static string FirstCharKey()
        {
            var ta = Resources.Load<TextAsset>(WorldAssets.TkRoot + "/chars/index");
            if (ta == null) return null;
            try
            {
                var v = MiniJson.Parse(ta.text);
                if (v is List<object> l && l.Count > 0) return KeyOf(l[0]);
                if (v is Dictionary<string, object> d)
                {
                    if (d.Get("chars") is Dictionary<string, object> cd) foreach (var kv in cd) return kv.Key;
                    foreach (var name in new[] { "keys", "chars", "list" })
                        if (d.Get(name) is List<object> kl && kl.Count > 0) return KeyOf(kl[0]);
                    foreach (var kv in d) if (kv.Value is Dictionary<string, object>) return kv.Key;
                }
            }
            catch (Exception) { }
            return null;
        }

        static string KeyOf(object o)
        {
            if (o is string s) return s;
            if (o is Dictionary<string, object> d) return d.Str("key") ?? d.Str("name") ?? d.Str("id");
            return null;
        }

        void FindStart(MapData map, out int x, out int y)
        {
            var st = map.raw?.Obj("start");
            if (st != null && map.InBounds(st.Int("x"), st.Int("y"))) { x = st.Int("x"); y = st.Int("y"); return; }
            // 中央から広がって最初に見つかる歩けるマス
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

        void ClearEvents()
        {
            Npcs.Clear();
            m_eventRoot = null; // MapBuilder.Build が地図ごと消す
        }

        // ================= 判定 =================

        /// <summary>(x,y) に入れるか: pass が '1' で、塞ぐイベントもプレイヤーも居ない。</summary>
        public bool CanEnter(int x, int y, WorldNpc self)
        {
            if (Current == null || !Current.IsPassable(x, y)) return false;
            foreach (var n in Npcs)
                if (n != self && n.Blocks && n.Cell.x == x && n.Cell.y == y) return false;
            if (self != null && player.Cell.x == x && player.Cell.y == y) return false;
            return true;
        }

        public WorldNpc EventAt(int x, int y)
        {
            foreach (var n in Npcs) if (n.Cell.x == x && n.Cell.y == y) return n;
            return null;
        }

        // ================= プレイヤーから =================

        /// <summary>決定: 前のマスのイベントを調べる(カウンター越しも)。</summary>
        public void Interact()
        {
            var c = player.Cell;
            var dv = DirUtil.Delta(player.Facing);
            var f = c + dv;
            var e = EventAt(f.x, f.y);
            if (e == null && Current != null && !Current.IsPassable(f.x, f.y) && (Current.tiles == null || Current.TileName(f.x, f.y) == "COUNTER"))
            {
                // カウンター越し: 壁の向こうの人に話せる(tiles があれば TK と同じく COUNTER の時だけ)
                var e2 = EventAt(f.x + dv.x, f.y + dv.y);
                if (e2 != null && (e2.Data.npc || e2.Data.kind == "npc")) e = e2;
            }
            if (e == null)
            {
                var here = EventAt(c.x, c.y);
                if (here != null && !here.Blocks && here.Data.HasLines) e = here;
            }
            if (e == null) return;
            Activate(e);
        }

        void Activate(WorldNpc e)
        {
            e.FaceToward(player.Facing);
            EventActivated?.Invoke(e.Data);
            if (e.Data.HasLines)
            {
                LastDialogueFirstLine = e.Data.lines[0];
                DialogueCount++;
                WorldDialogue.Show(e.Data.lines, null);
            }
            else if (e.Data.IsTransfer) Transfer(e.Data);
        }

        /// <summary>1 マス歩き終えた。</summary>
        public void OnPlayerArrived(int x, int y)
        {
            var e = EventAt(x, y);
            if (e != null && e.Data.IsTransfer) { Transfer(e.Data); return; }
            if (e != null && !e.Blocks && (e.Data.kind == "touch" || e.Data.onTouch) && e.Data.HasLines)
            {
                LastDialogueFirstLine = e.Data.lines[0];
                DialogueCount++;
                WorldDialogue.Show(e.Data.lines, null);
            }
            RecordPosition();
            Stepped?.Invoke(Current, new Vector2Int(x, y));
            StepEncounter();
        }

        // ================= セーブ位置・エンカウント =================

        /// <summary>GameFlow.State に今の位置を書く(戦闘から戻る/セーブ用)。</summary>
        public void RecordPosition()
        {
            if (Current == null) return;
            var st = GameFlow.State;
            st.mapId = Current.id;
            st.x = player.Cell.x; st.y = player.Cell.y; st.dir = (int)player.Facing;
        }

        /// <summary>残り歩数(エンカウントの無いマップでは -1)。</summary>
        public int EncounterStepsLeft { get; private set; } = -1;

        void RollEncounter()
        {
            int b = Current != null ? Current.encounterStepsBase : 0;
            if (b <= 0 && Current != null && Current.encounterRate > 0) b = Mathf.RoundToInt(Current.encounterRate);
            if (b <= 0) { EncounterStepsLeft = -1; return; }
            // TK: max(6, round(randInt(base*0.6, base*1.4) / OPT.enc))
            int r = UnityEngine.Random.Range(Mathf.RoundToInt(b * 0.6f), Mathf.RoundToInt(b * 1.4f) + 1);
            EncounterStepsLeft = Mathf.Max(6, Mathf.RoundToInt(r / Mathf.Max(0.01f, encounterRateScale)));
        }

        void StepEncounter()
        {
            if (!encountersEnabled || EncounterStepsLeft < 0 || Busy || GameFlow.IsTransitioning) return;
            if (--EncounterStepsLeft > 0) return;
            RollEncounter();
            var req = new EncounterRequest
            {
                troopId = "region" + Current.encounterRegion,
                bgm = "",
                returnMap = Current.id,
                returnX = player.Cell.x,
                returnY = player.Cell.y,
                returnDir = (int)player.Facing,
            };
            EncounterTriggered?.Invoke(Current, req);
            GameFlow.StartBattle(req);
        }

        /// <summary>歩けない所へ進もうとした。扉など壁の中の移動イベントならそこで移る。</summary>
        public void OnPlayerBump(int x, int y)
        {
            if (Time.time < m_bumpUntil) return;
            var e = EventAt(x, y);
            if (e != null && e.Data.IsTransfer && (Current == null || !Current.IsPassable(x, y) || e.Blocks))
            {
                m_bumpUntil = Time.time + 0.5f;
                Transfer(e.Data);
            }
        }

        public void RaiseCancel()
        {
            if (CancelPressed != null) CancelPressed.Invoke();
            else Debug.Log("[World] cancel (menu not connected)");
        }

        public int TransferCount { get; private set; }

        public void Transfer(MapEventData e)
        {
            if (!e.IsTransfer) return;
            Transfer(e.toMap, e.toX, e.toY, e.toHasDir ? e.toDir : (Dir?)null);
        }

        public bool Transfer(string mapId, int x, int y, Dir? dir)
        {
            if (WorldAssets.LoadMapJson(mapId, out _) == null)
            {
                Debug.LogWarning("[World] transfer target map not exported yet: " + mapId);
                return false;
            }
            if (transferFade <= 0f || !isActiveAndEnabled) return DoTransfer(mapId, x, y, dir);
            StartCoroutine(TransferRoutine(mapId, x, y, dir));
            return true;
        }

        bool DoTransfer(string mapId, int x, int y, Dir? dir)
        {
            bool ok = LoadMap(mapId, x, y, dir);
            if (ok) TransferCount++;
            return ok;
        }

        IEnumerator TransferRoutine(string mapId, int x, int y, Dir? dir)
        {
            m_busy++;
            yield return ScreenFader.FadeTo(1f, transferFade);
            try { DoTransfer(mapId, x, y, dir); }
            catch (Exception ex) { Debug.LogException(ex); }
            yield return ScreenFader.FadeTo(0f, transferFade);
            m_busy--;
        }
    }
}
