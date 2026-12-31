using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using DentalRegalia.Battle;
using DentalRegalia.Data;
using UnityEngine;
using UnityEngine.Rendering;

namespace DentalRegalia.World
{
    // =====================================================================
    // ダンジョンの仕掛け(TK js/dungeon2.js の dgGate / dgLever / dgCart / flood の移植)。
    // 中身は書き出しが drmp の JSON に足した "mech"(Tools/export/inject_maps.js mechExport)。
    //   gate  : 同じ id の lever で開く扉(石の扉・落とし格子・鉄格子・封印・光の橋)
    //   lever : 調べると作動(ask で確かめ、quiz なら 叡智の問いに正解で作動)
    //   cart  : a / b の どちらかを調べて乗ると、path を進んで 反対側の land に降りる
    //   flood : 同じ id の lever で 水が引き、tiles が 歩けるようになる(地面に 乾いた絵 flood_<id> を重ねる)
    //   looks : 仕掛けが動いた後(dgOff なら 動く前)だけ 調べられる物
    // 作動の記録は GameFlow.State.flags の "dg:<id>"(TK S.flags.dg[id] と 同じ意味。セーブに残る)。
    // WorldManager からの呼び出しは 2 か所だけ(RunEvent の振り分けの先頭 / Interact で前に何も無い時)。
    // マップ読込後は WorldManager.MapLoaded を購読する。通行は Current.pass と npc.Data.block を書き換えて表す。
    // =====================================================================

    public sealed class MechSprite
    {
        public float ox, oy, w, h, frameMs = 150;
        public List<Rect> rects = new List<Rect>();
    }

    public sealed class MechGate { public string id, k, dir, msg, sprClosed, sprOpen; public int x, y; }

    public sealed class MechLever
    {
        public string id, k, sprOff, sprOn, ask, msg, done, fail, qoff, qtitle, askPatient, qoffPatient, qlead, qok, qng;
        public int x, y;
        public bool quiz, quake = true;
    }

    public sealed class MechCartEnd { public int x, y, landX, landY; public Dir dir, landDir; }

    public sealed class MechCart
    {
        public MechCartEnd a, b;
        public List<Vector2Int> path = new List<Vector2Int>();
        public string ask;
        public int stepMs = 97;
    }

    public sealed class MechFlood
    {
        public string id, image;
        public List<Vector2Int> tiles = new List<Vector2Int>();
        public RectInt patch;
    }

    public sealed class MechLook
    {
        public int x, y;
        public bool block, dgOff;
        public string dg;
        public string[] lines;
    }

    /// <summary>1 マップ分の仕掛け(map.raw の "mech" を解いたもの)。</summary>
    public sealed class MechInfo
    {
        public readonly List<MechGate> gates = new List<MechGate>();
        public readonly List<MechLever> levers = new List<MechLever>();
        public readonly List<MechCart> carts = new List<MechCart>();
        public readonly List<MechFlood> floods = new List<MechFlood>();
        public readonly List<MechLook> looks = new List<MechLook>();
        public readonly Dictionary<string, MechSprite> sprites = new Dictionary<string, MechSprite>();
        public string image;
        /// <summary>書き出したままの pass(仕掛けで 書き換える前)。</summary>
        public string origPass;

        public IEnumerable<string> Ids()
        {
            var s = new HashSet<string>();
            foreach (var g in gates) s.Add(g.id);
            foreach (var l in levers) s.Add(l.id);
            foreach (var f in floods) s.Add(f.id);
            return s;
        }

        public static MechInfo Parse(MapData m)
        {
            var d = m?.raw?.Obj("mech");
            if (d == null) return null;
            var mi = new MechInfo { image = d.Str("image"), origPass = m.pass };
            foreach (var o in Dicts(d.Arr("gates")))
                mi.gates.Add(new MechGate { id = o.Str("id"), x = o.Int("x"), y = o.Int("y"), k = o.Str("k", "bars"), dir = o.Str("dir"), msg = o.Str("msg"), sprClosed = o.Str("sprClosed"), sprOpen = o.Str("sprOpen") });
            foreach (var o in Dicts(d.Arr("levers")))
                mi.levers.Add(new MechLever
                {
                    id = o.Str("id"), x = o.Int("x"), y = o.Int("y"), k = o.Str("k", "lever"), sprOff = o.Str("sprOff"), sprOn = o.Str("sprOn"),
                    ask = o.Str("ask"), msg = o.Str("msg"), done = o.Str("done", "レバーは もう 動かない。"), fail = o.Str("fail", "もう一度 挑めば、別の 問いが 出される。"),
                    qoff = o.Str("qoff"), qtitle = o.Str("qtitle", "試問の扉"), askPatient = o.Str("askPatient"), qoffPatient = o.Str("qoffPatient"),
                    qlead = o.Str("qlead", "正解すると、扉が 開く。"), qok = o.Str("qok", "扉の 紋が 白く 光った!"), qng = o.Str("qng", "紋は 沈黙している……"),
                    quiz = o.Bool("quiz"), quake = o.Bool("quake", true),
                });
            foreach (var o in Dicts(d.Arr("carts")))
            {
                var c = new MechCart { a = End(o.Obj("a")), b = End(o.Obj("b")), ask = o.Str("ask", "古い トロッコだ。レールは 奥へと 続いている。\n乗ってみますか?"), stepMs = o.Int("stepMs", 97) };
                foreach (var p in o.Arr("path") ?? new List<object>())
                    if (p is List<object> xy && xy.Count >= 2) c.path.Add(new Vector2Int(Convert.ToInt32(xy[0]), Convert.ToInt32(xy[1])));
                mi.carts.Add(c);
            }
            foreach (var o in Dicts(d.Arr("floods")))
            {
                var f = new MechFlood { id = o.Str("id") };
                foreach (var p in o.Arr("tiles") ?? new List<object>())
                    if (p is List<object> xy && xy.Count >= 2) f.tiles.Add(new Vector2Int(Convert.ToInt32(xy[0]), Convert.ToInt32(xy[1])));
                var pt = o.Obj("patch");
                if (pt != null) { f.image = pt.Str("image"); f.patch = new RectInt(pt.Int("x"), pt.Int("y"), pt.Int("w"), pt.Int("h")); }
                mi.floods.Add(f);
            }
            foreach (var o in Dicts(d.Arr("looks")))
            {
                var ls = new List<string>();
                foreach (var t in o.Arr("lines") ?? new List<object>()) if (t is string s) ls.Add(s);
                mi.looks.Add(new MechLook { x = o.Int("x"), y = o.Int("y"), block = o.Bool("block", true), dg = o.Str("dg"), dgOff = o.Bool("dgOff"), lines = ls.ToArray() });
            }
            var sp = d.Obj("sprites");
            if (sp != null)
                foreach (var kv in sp)
                {
                    if (!(kv.Value is Dictionary<string, object> o)) continue;
                    var s = new MechSprite { ox = (float)o.Num("ox"), oy = (float)o.Num("oy"), w = (float)o.Num("w"), h = (float)o.Num("h"), frameMs = (float)o.Num("frameMs", 150) };
                    foreach (var r in Dicts(o.Arr("rects"))) s.rects.Add(new Rect((float)r.Num("x"), (float)r.Num("y"), (float)r.Num("w"), (float)r.Num("h")));
                    mi.sprites[kv.Key] = s;
                }
            return mi;
        }

        static MechCartEnd End(Dictionary<string, object> o)
        {
            if (o == null) return new MechCartEnd();
            var land = o.Obj("land");
            return new MechCartEnd
            {
                x = o.Int("x"), y = o.Int("y"), dir = DirUtil.Parse(o.Get("dir")),
                landX = land != null ? land.Int("x") : o.Int("x"), landY = land != null ? land.Int("y") : o.Int("y"),
                landDir = land != null ? DirUtil.Parse(land.Get("dir")) : Dir.Down,
            };
        }

        static IEnumerable<Dictionary<string, object>> Dicts(List<object> l)
        {
            if (l == null) yield break;
            foreach (var o in l) if (o is Dictionary<string, object> d) yield return d;
        }

        /// <summary>仕掛けの状態 on に合わせた pass(水が引いた升は 歩ける・出ている調べ物は 塞ぐ)。</summary>
        public string PassFor(int w, Func<string, bool> on)
        {
            if (string.IsNullOrEmpty(origPass)) return origPass;
            var c = origPass.ToCharArray();
            foreach (var f in floods)
                if (on(f.id)) foreach (var t in f.tiles) { int i = t.y * w + t.x; if (i >= 0 && i < c.Length) c[i] = '1'; }
            foreach (var l in looks)
                if (l.block && LookActive(l, on)) { int i = l.y * w + l.x; if (i >= 0 && i < c.Length) c[i] = '0'; }
            return new string(c);
        }

        public static bool LookActive(MechLook l, Func<string, bool> on) => string.IsNullOrEmpty(l.dg) || (l.dgOff ? !on(l.dg) : on(l.dg));

        public MechGate GateAt(int x, int y) { foreach (var g in gates) if (g.x == x && g.y == y) return g; return null; }
        public MechLever LeverAt(int x, int y) { foreach (var l in levers) if (l.x == x && l.y == y) return l; return null; }
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class DungeonMech
    {
        public const string FlagPrefix = "dg:";
        static readonly ConditionalWeakTable<MapData, MechInfo> s_info = new ConditionalWeakTable<MapData, MechInfo>();
        static MechView s_view;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            s_view = null;
            WorldManager.MapLoaded -= OnMapLoaded;
            WorldManager.MapLoaded += OnMapLoaded;
        }

        // ---------------- 状態 ----------------
        public static bool IsOn(string id) => !string.IsNullOrEmpty(id) && GameFlow.State != null && GameFlow.State.HasFlag(FlagPrefix + id);
        public static void SetOn(string id, bool on = true) { if (!string.IsNullOrEmpty(id)) GameFlow.State.SetFlag(FlagPrefix + id, on); }

        /// <summary>map の仕掛け(無ければ null)。</summary>
        public static MechInfo Info(MapData m)
        {
            if (m == null || m.raw == null || m.raw.Obj("mech") == null) return null;
            return s_info.GetValue(m, MechInfo.Parse);
        }

        /// <summary>TK と同じく「患者様」か 叡智の問いが「なし」なら 問いを出さない。</summary>
        public static bool QuizSkipped => PartyStore.Difficulty == "patient" || QuizBank.Mode == "off";

        // ---------------- WorldManager から ----------------
        /// <summary>この出来事は 仕掛け(扉・レバー・トロッコ)か。</summary>
        public static bool Owns(MapEventData e) => e != null && e.raw != null && e.raw.Obj("mech") != null && Info(WorldManager.Instance != null ? WorldManager.Instance.Current : null) != null;

        /// <summary>仕掛けの出来事を動かす(WorldManager.RunEvent の中で yield される)。</summary>
        public static IEnumerator Run(WorldManager wm, WorldNpc npc)
        {
            var e = npc.Data;
            var mi = Info(wm.Current);
            var mk = e.raw.Obj("mech");
            switch (mk.Str("type"))
            {
                case "gate":
                    {
                        var g = mi.GateAt(e.x, e.y);
                        if (g != null && !IsOn(g.id)) yield return Say(g.msg);
                        break;
                    }
                case "lever":
                    {
                        var l = mi.LeverAt(e.x, e.y);
                        if (l != null) yield return LeverRoutine(wm, mi, l);
                        break;
                    }
                case "cart":
                    {
                        int ci = mk.Int("cart");
                        if (ci >= 0 && ci < mi.carts.Count) yield return RideRoutine(wm, mi, mi.carts[ci], mk.Str("end") == "b");
                        break;
                    }
            }
        }

        /// <summary>前の升に 出来事が無い時: 仕掛けの後だけ出る 調べ物。扱ったら true。</summary>
        public static bool TryLook(WorldManager wm, int x, int y)
        {
            var mi = Info(wm != null ? wm.Current : null);
            if (mi == null) return false;
            foreach (var l in mi.looks)
                if (l.x == x && l.y == y && MechInfo.LookActive(l, IsOn) && l.lines.Length > 0)
                {
                    wm.StartCoroutine(Blocking(Say(l.lines)));
                    return true;
                }
            return false;
        }

        static IEnumerator Blocking(IEnumerator body)
        {
            WorldGate.PushBlock();
            try { yield return body; }
            finally { WorldGate.PopBlock(); }
        }

        // ---------------- マップ読込後 ----------------
        static void OnMapLoaded(MapData m)
        {
            var wm = WorldManager.Instance;
            s_view = null;
            var mi = Info(m);
            if (wm == null || mi == null) return;
            try
            {
                Apply(wm, mi);
                var pack = MapPackLoader.Peek(string.IsNullOrEmpty(m.packId) ? m.id : m.packId);
                Texture2D tex = null;
                if (pack != null && !string.IsNullOrEmpty(mi.image)) pack.Extra.TryGetValue(mi.image, out tex);
                if (tex == null && mi.sprites.Count > 0) Debug.LogWarning("[DungeonMech] " + m.id + ": 仕掛けの絵 " + mi.image + " が無い");
                var go = new GameObject("DungeonMech");
                go.transform.SetParent(wm.builder.Root, false);
                s_view = go.AddComponent<MechView>();
                s_view.Init(wm, mi, tex, pack);
            }
            catch (Exception ex) { Debug.LogException(ex); }
        }

        /// <summary>今の旗に合わせて 通行と 扉の塞ぎを 直す。</summary>
        static void Apply(WorldManager wm, MechInfo mi)
        {
            var m = wm.Current;
            m.pass = mi.PassFor(m.w, IsOn);
            foreach (var n in wm.Npcs)
            {
                if (n == null || n.Data.raw == null) continue;
                var mk = n.Data.raw.Obj("mech");
                if (mk == null) continue;
                if (mk.Str("type") == "gate") n.Data.block = !IsOn(mk.Str("id"));
            }
        }

        // ---------------- レバー(TK dgLever) ----------------
        static IEnumerator LeverRoutine(WorldManager wm, MechInfo mi, MechLever l)
        {
            if (IsOn(l.id)) { yield return Say(l.done); yield break; }
            bool patient = PartyStore.Difficulty == "patient";
            string ask = l.quiz && patient && l.askPatient != null ? l.askPatient : l.ask;
            if (!string.IsNullOrEmpty(ask))
            {
                bool yes = false;
                yield return Confirm(ask, b => yes = b);
                if (!yes) yield break;
            }
            if (l.quiz)
            {
                if (QuizSkipped) yield return Say(patient && l.qoffPatient != null ? l.qoffPatient : (l.qoff ?? l.msg));
                else
                {
                    bool ok = false;
                    yield return Quiz(l, b => ok = b);
                    if (!ok) { yield return Say(l.fail); yield break; }
                }
            }
            SetOn(l.id);
            Sfx.Play("open");
            if (s_view != null) s_view.SetLever(l.id, true);
            yield return new WaitForSeconds(0.25f);
            if (l.quake) { Sfx.Play("quake"); Shake(wm, 0.6f); }
            yield return new WaitForSeconds(0.45f);
            // 作動の見た目(扉が開く・水が引く)。通行はここで切り替える
            if (s_view != null) yield return s_view.Activate(l.id);
            Apply(wm, mi);
            wm.RefreshEvents();
            if (!string.IsNullOrEmpty(l.msg)) yield return Say(l.msg);
        }

        static IEnumerator Quiz(MechLever l, Action<bool> result)
        {
            var q = QuizBank.PickQuestion(false);
            if (q == null) { result(true); yield break; }
            var root = UIRoot.Instance != null ? UIRoot.Instance.OverlayLayer : null;
            var view = BattleQuizView.Create(root);
            UIModal.Track(view);
            bool done = false, ok = false;
            try
            {
                view.Show(q, l.qtitle, "", l.qlead, QuizBank.Timer, b => b ? l.qok : l.qng, b => { ok = b; done = true; });
                while (!done && view != null) yield return null;
            }
            finally { if (view != null) UIKit.Destroy(view.gameObject); }
            result(ok);
        }

        // ---------------- トロッコ(TK dgRide) ----------------
        static IEnumerator RideRoutine(WorldManager wm, MechInfo mi, MechCart c, bool fromB)
        {
            bool yes = false;
            yield return Confirm(c.ask, b => yes = b);
            if (!yes) yield break;
            var from = fromB ? c.b : c.a;
            var to = fromB ? c.a : c.b;
            var path = new List<Vector2Int>(c.path);
            if (fromB) path.Reverse();
            var player = wm.player;
            yield return ScreenFader.FadeTo(1f, 0.16f);
            player.Character.SetVisible(false);
            if (wm.followers != null) wm.followers.SetVisible(false);
            Transform ride = s_view != null ? s_view.BeginRide(c, from) : null;
            var camTarget = wm.worldCamera.target;
            if (ride != null) { wm.worldCamera.target = ride.Find("Focus") ?? ride; wm.worldCamera.Snap(); }
            yield return ScreenFader.FadeTo(0f, 0.16f);
            Sfx.Play("quake");
            float step = Mathf.Max(0.03f, c.stepMs / 1000f);
            var cur = new Vector2Int(from.x, from.y);
            for (int i = 1; i < path.Count - 1; i++)
            {
                var nx = path[i];
                var d = DirUtil.FromDelta(nx.x - cur.x, nx.y - cur.y);
                if (s_view != null && ride != null) s_view.SetRideDir(ride, d);
                var a = new Vector3(cur.x, 0, -cur.y); var b = new Vector3(nx.x, 0, -nx.y);
                for (float t = 0; t < step; t += Time.deltaTime)
                {
                    if (ride != null) ride.localPosition = Vector3.Lerp(a, b, t / step);
                    yield return null;
                }
                if (ride != null) ride.localPosition = b;
                cur = nx;
                if (i % 6 == 0) Sfx.Play("cursor");
            }
            Sfx.Play("door"); Shake(wm, 0.25f);
            yield return new WaitForSeconds(0.2f);
            yield return ScreenFader.FadeTo(1f, 0.22f);
            if (s_view != null) s_view.EndRide(ride, c, from);
            player.Character.Place(to.landX, to.landY, to.landDir);
            player.Character.SetVisible(true);
            if (wm.followers != null) wm.followers.SetVisible(true);
            wm.GatherFollowers();
            wm.worldCamera.target = camTarget != null ? camTarget : player.transform;
            wm.worldCamera.Snap();
            wm.RecordPosition();
            yield return ScreenFader.FadeTo(0f, 0.26f);
        }

        // ---------------- 小物 ----------------
        static IEnumerator Say(string text) => Say(string.IsNullOrEmpty(text) ? null : new[] { text });

        static IEnumerator Say(string[] lines)
        {
            if (lines == null || lines.Length == 0) yield break;
            bool done = false;
            WorldDialogue.Show(lines, () => done = true);
            while (!done) yield return null;
        }

        /// <summary>TK confirmYN: \f の前は 台詞として読み、最後の頁で はい/いいえ。</summary>
        static IEnumerator Confirm(string q, Action<bool> result)
        {
            var pages = q.Split('\f');
            if (pages.Length > 1) yield return Say(string.Join("\f", pages, 0, pages.Length - 1));
            int pick = -1;
            ChoiceService.Ask(pages[pages.Length - 1], new[] { "はい", "いいえ" }, i => pick = i < 0 ? 1 : i, 1);
            while (pick < 0) yield return null;
            result(pick == 0);
        }

        static void Shake(WorldManager wm, float sec)
        {
            if (wm == null || wm.worldCamera == null) return;
            var s = wm.worldCamera.GetComponent<MechShake>() ?? wm.worldCamera.gameObject.AddComponent<MechShake>();
            s.Begin(sec);
        }
    }

    /// <summary>画面の揺れ(TK shake)。WorldCamera が位置を決めた後に ずらす。</summary>
    [DefaultExecutionOrder(10000)]
    public class MechShake : MonoBehaviour
    {
        float m_until, m_len;
        public void Begin(float sec) { m_len = sec; m_until = Time.time + sec; }
        void LateUpdate()
        {
            if (Time.time >= m_until) return;
            float k = (m_until - Time.time) / Mathf.Max(0.01f, m_len);
            transform.position += new Vector3(UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(-1f, 1f) * 0.5f, 0) * 0.09f * k;
        }
    }

    /// <summary>仕掛けの見た目(扉・レバー・トロッコの絵、水が引いた地面)。マップの Root の下に作り、マップと一緒に消える。</summary>
    public class MechView : MonoBehaviour
    {
        WorldManager m_wm;
        MechInfo m_mi;
        Texture2D m_tex;
        MapPack m_pack;
        Material m_mat;
        readonly List<Board> m_boards = new List<Board>();
        readonly Dictionary<MechGate, Board> m_gate = new Dictionary<MechGate, Board>();
        readonly Dictionary<MechLever, Board> m_lever = new Dictionary<MechLever, Board>();
        readonly Dictionary<MechCartEnd, Board> m_cart = new Dictionary<MechCartEnd, Board>();
        readonly Dictionary<MechFlood, Patch> m_flood = new Dictionary<MechFlood, Patch>();

        sealed class Board
        {
            public Transform tr;
            public Mesh mesh;
            public MeshRenderer mr;
            public MechSprite spr;
            public bool flat;
            public int frame = -1;
        }

        sealed class Patch
        {
            public Mesh mesh;
            public List<int> order = new List<int>();   // 升の並び(浅い所から)
            public List<float> depth = new List<float>();
            public Vector3[] v;
        }

        public void Init(WorldManager wm, MechInfo mi, Texture2D tex, MapPack pack)
        {
            m_wm = wm; m_mi = mi; m_tex = tex; m_pack = pack;
            if (tex != null) { tex.filterMode = FilterMode.Point; tex.wrapMode = TextureWrapMode.Clamp; m_mat = wm.builder.CutoutMaterial(tex); }
            // 元の出来事の絵(chars/dgGate_* など)は 使わず、こちらで 状態に合わせて描く
            foreach (var n in wm.Npcs)
            {
                if (n == null || n.Data.raw == null || n.Data.raw.Obj("mech") == null) continue;
                if (n.Character != null)
                {
                    for (int i = n.transform.childCount - 1; i >= 0; i--) Destroy(n.transform.GetChild(i).gameObject);
                    Destroy(n.Character);
                }
            }
            foreach (var g in mi.gates)
            {
                bool open = DungeonMech.IsOn(g.id);
                var b = MakeBoard("Gate_" + g.id, g.x, g.y, open ? g.sprOpen : g.sprClosed, open && g.k == "light");
                if (b != null) m_gate[g] = b;
            }
            foreach (var l in mi.levers)
            {
                var b = MakeBoard("Lever_" + l.id, l.x, l.y, DungeonMech.IsOn(l.id) ? l.sprOn : l.sprOff, false);
                if (b != null) m_lever[l] = b;
            }
            foreach (var c in mi.carts)
                foreach (var end in new[] { c.a, c.b })
                {
                    var b = MakeBoard("Cart", end.x, end.y, "cart_" + DirUtil.Name(end.dir), false);
                    if (b != null) m_cart[end] = b;
                }
            foreach (var f in mi.floods)
            {
                var p = MakePatch(f);
                if (p != null) { m_flood[f] = p; SetPatchProgress(p, DungeonMech.IsOn(f.id) ? 1f : 0f); }
            }
        }

        // ---------------- 立てる絵 ----------------
        Board MakeBoard(string name, int x, int y, string sprite, bool flat)
        {
            if (m_mat == null || string.IsNullOrEmpty(sprite) || !m_mi.sprites.TryGetValue(sprite, out var spr) || spr.rects.Count == 0) return null;
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(x, 0, -y);
            var mesh = m_wm.builder.Own(new Mesh { name = "Mech_" + name });
            var r = MapBuilder.MakeRenderer("Board", mesh, m_mat, flat ? ShadowCastingMode.Off : ShadowCastingMode.On);
            r.transform.SetParent(go.transform, false);
            var b = new Board { tr = go.transform, mesh = mesh, mr = r.GetComponent<MeshRenderer>(), spr = spr, flat = flat };
            BuildBoard(b);
            m_boards.Add(b);
            return b;
        }

        void SetSprite(Board b, string sprite, bool flat)
        {
            if (b == null || string.IsNullOrEmpty(sprite) || !m_mi.sprites.TryGetValue(sprite, out var spr)) return;
            b.spr = spr; b.flat = flat; b.frame = -1;
            BuildBoard(b);
        }

        /// <summary>絵の左上 = 升の左上 + (ox, oy) px。升の下端の線で立て、下端より下の部分は 地面に寝かせる(MapBuilder.AddBoard と同じ)。</summary>
        void BuildBoard(Board b)
        {
            const float ts = 48f;
            var s = b.spr;
            float x0 = s.ox / ts, x1 = (s.ox + s.w) / ts;
            float top = s.oy, bottom = s.oy + s.h, plane = ts;
            var v = new List<Vector3>(); var uvf = new List<Vector2>(); var tri = new List<int>(); var n = new List<Vector3>();
            float tilt = m_wm.builder.standTilt * Mathf.Deg2Rad, ct = Mathf.Cos(tilt), st = Mathf.Sin(tilt);
            var nrm = m_wm.builder.flatShadeBoards ? Vector3.up : new Vector3(0, st, -ct);
            void Quad(Vector3 a, Vector3 bb, Vector3 c, Vector3 d, float fyA, float fyB, Vector3 nn)
            {
                int i = v.Count;
                v.Add(a); v.Add(bb); v.Add(c); v.Add(d);
                // 0,1: 上(fyA)  2,3: 下(fyB)
                uvf.Add(new Vector2(0, fyA)); uvf.Add(new Vector2(1, fyA)); uvf.Add(new Vector2(1, fyB)); uvf.Add(new Vector2(0, fyB));
                for (int k = 0; k < 4; k++) n.Add(nn);
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
            }
            if (b.flat)
            {
                const float lift = 0.006f;
                Quad(new Vector3(x0, lift, -top / ts), new Vector3(x1, lift, -top / ts), new Vector3(x1, lift, -bottom / ts), new Vector3(x0, lift, -bottom / ts), 0, 1, Vector3.up);
            }
            else
            {
                float zf = -plane / ts - 0.01f;
                float standBottom = Mathf.Min(bottom, plane);
                if (standBottom > top)
                {
                    float hTop = (plane - top) / ts, hBot = (plane - standBottom) / ts, fyBot = (standBottom - top) / s.h;
                    Quad(new Vector3(x0, hTop * ct, zf + hTop * st), new Vector3(x1, hTop * ct, zf + hTop * st),
                         new Vector3(x1, hBot * ct, zf + hBot * st), new Vector3(x0, hBot * ct, zf + hBot * st), 0, fyBot, nrm);
                }
                if (bottom > plane)
                {
                    float fyA = Mathf.Max(0, (plane - top) / s.h), zA = -Mathf.Max(plane, top) / ts - 0.01f, zB = -bottom / ts;
                    const float lift = 0.004f;
                    Quad(new Vector3(x0, lift, zA), new Vector3(x1, lift, zA), new Vector3(x1, lift, zB), new Vector3(x0, lift, zB), fyA, 1, Vector3.up);
                }
            }
            b.mesh.Clear();
            b.mesh.SetVertices(v); b.mesh.SetNormals(n); b.mesh.SetTriangles(tri, 0);
            b.mesh.SetUVs(1, uvf);   // 絵の中の位置(0..1)。uv0 は コマに合わせて ApplyFrame で入れる
            b.mesh.RecalculateBounds();
            b.frame = -1;
            ApplyFrame(b, 0);
        }

        void ApplyFrame(Board b, int f)
        {
            if (b.frame == f || m_tex == null) return;
            b.frame = f;
            var r = b.spr.rects[f % b.spr.rects.Count];
            var local = new List<Vector2>();
            b.mesh.GetUVs(1, local);
            float aw = m_tex.width, ah = m_tex.height;
            const float inset = 0.02f;
            var uv = new Vector2[local.Count];
            for (int i = 0; i < uv.Length; i++)
            {
                float u = Mathf.Lerp(r.x + inset, r.x + r.width - inset, local[i].x) / aw;
                float vv = Mathf.Lerp(r.y + inset, r.y + r.height - inset, local[i].y) / ah;
                uv[i] = new Vector2(u, 1f - vv);
            }
            b.mesh.uv = uv;
        }

        void Update()
        {
            float ms = Time.time * 1000f;
            foreach (var b in m_boards)
                if (b != null && b.spr != null && b.spr.rects.Count > 1)
                    ApplyFrame(b, (int)(ms / Mathf.Max(30f, b.spr.frameMs)) % b.spr.rects.Count);
        }

        public void SetLever(string id, bool on)
        {
            foreach (var kv in m_lever) if (kv.Key.id == id) SetSprite(kv.Value, on ? kv.Key.sprOn : kv.Key.sprOff, false);
        }

        // ---------------- 作動の見た目 ----------------
        /// <summary>id の扉を開き、水を引かせる(動きが終わるまで待つ)。</summary>
        public IEnumerator Activate(string id)
        {
            var anims = new List<IEnumerator>();
            foreach (var kv in m_gate) if (kv.Key.id == id) anims.Add(OpenGate(kv.Key, kv.Value));
            foreach (var kv in m_flood) if (kv.Key.id == id) anims.Add(Drain(kv.Value));
            var running = new List<Coroutine>();
            foreach (var a in anims) running.Add(StartCoroutine(a));
            foreach (var c in running) yield return c;
        }

        IEnumerator OpenGate(MechGate g, Board b)
        {
            // 石の扉は 沈み、格子は 上がる。封印・光の橋は 開いた絵が 伸びて 現れる
            bool slide = g.k == "stone" || g.k == "portcullis" || g.k == "bars";
            if (slide)
            {
                float dir = g.k == "stone" ? -1f : 1f, dur = 0.55f;
                var basePos = b.tr.localPosition;
                for (float t = 0; t < dur; t += Time.deltaTime)
                {
                    float k = t / dur;
                    b.tr.localPosition = basePos + new Vector3(UnityEngine.Random.Range(-0.02f, 0.02f), dir * k * 0.9f, 0);
                    yield return null;
                }
                b.tr.localPosition = basePos;
                SetSprite(b, g.sprOpen, false);
            }
            else
            {
                bool flat = g.k == "light";
                SetSprite(b, g.sprOpen, flat);
                float dur = 0.45f;
                for (float t = 0; t < dur; t += Time.deltaTime)
                {
                    float k = Mathf.SmoothStep(0, 1, t / dur);
                    b.tr.localScale = flat ? new Vector3(1, 1, Mathf.Max(0.01f, k)) : new Vector3(1, Mathf.Max(0.01f, k), 1);
                    yield return null;
                }
                b.tr.localScale = Vector3.one;
            }
        }

        // ---------------- 水が引いた地面 ----------------
        Patch MakePatch(MechFlood f)
        {
            Texture2D tex = null;
            if (m_pack == null || string.IsNullOrEmpty(f.image) || !m_pack.Extra.TryGetValue(f.image, out tex) || tex == null || f.patch.width <= 0) return null;
            tex.filterMode = FilterMode.Point; tex.wrapMode = TextureWrapMode.Clamp;
            var R = f.patch;
            // 浅い所(水盤の縁)から 中へ: 水でない升からの 距離
            var wet = new HashSet<Vector2Int>(f.tiles);
            var dist = new Dictionary<Vector2Int, int>();
            var q = new Queue<Vector2Int>();
            for (int y = R.y; y < R.y + R.height; y++)
                for (int x = R.x; x < R.x + R.width; x++)
                {
                    var c = new Vector2Int(x, y);
                    if (!wet.Contains(c)) { dist[c] = 0; q.Enqueue(c); }
                }
            var dirs = new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
            if (q.Count == 0) foreach (var c in f.tiles) { dist[c] = 0; q.Enqueue(c); break; }
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                foreach (var d in dirs)
                {
                    var nb = c + d;
                    if (!R.Contains(nb) || dist.ContainsKey(nb)) continue;
                    dist[nb] = dist[c] + 1; q.Enqueue(nb);
                }
            }
            int maxD = 1; foreach (var v in dist.Values) maxD = Mathf.Max(maxD, v);
            var cells = new List<Vector2Int>(dist.Keys);
            cells.Sort((a, b) => dist[a] != dist[b] ? dist[a].CompareTo(dist[b]) : (a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x)));
            var p = new Patch();
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var nrm = new List<Vector3>();
            const float lift = 0.0012f;
            foreach (var c in cells)
            {
                float u0 = (c.x - R.x) / (float)R.width, u1 = (c.x - R.x + 1) / (float)R.width;
                float v0 = 1f - (c.y - R.y) / (float)R.height, v1 = 1f - (c.y - R.y + 1) / (float)R.height;
                verts.Add(new Vector3(c.x, lift, -c.y)); verts.Add(new Vector3(c.x + 1, lift, -c.y)); verts.Add(new Vector3(c.x + 1, lift, -c.y - 1)); verts.Add(new Vector3(c.x, lift, -c.y - 1));
                uvs.Add(new Vector2(u0, v0)); uvs.Add(new Vector2(u1, v0)); uvs.Add(new Vector2(u1, v1)); uvs.Add(new Vector2(u0, v1));
                for (int k = 0; k < 4; k++) nrm.Add(Vector3.up);
                p.depth.Add(dist[c] / (float)maxD);
            }
            var mesh = m_wm.builder.Own(new Mesh { name = "Flood_" + f.id });
            if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetNormals(nrm);
            mesh.SetTriangles(new List<int>(), 0);
            mesh.bounds = new Bounds(new Vector3(R.x + R.width * 0.5f, 0, -(R.y + R.height * 0.5f)), new Vector3(R.width, 0.1f, R.height));
            p.mesh = mesh;
            var mat = m_wm.builder.Own(WorldAssets.MakeGround(m_wm.builder.groundTemplate, tex));
            var go = MapBuilder.MakeRenderer("Flood_" + f.id, mesh, mat, ShadowCastingMode.Off);
            MapBuilder.NoReveal(go);
            go.transform.SetParent(transform, false);
            return p;
        }

        /// <summary>k (0..1) までの深さの升を 乾いた絵にする。</summary>
        void SetPatchProgress(Patch p, float k)
        {
            var tri = new List<int>();
            for (int i = 0; i < p.depth.Count; i++)
            {
                if (k <= 0f || p.depth[i] > k + 1e-4f) continue;   // 0 = まだ水の中(縁の升も 水の絵のまま)
                int b = i * 4;
                tri.Add(b); tri.Add(b + 1); tri.Add(b + 2); tri.Add(b); tri.Add(b + 2); tri.Add(b + 3);
            }
            p.mesh.SetTriangles(tri, 0, false);
        }

        IEnumerator Drain(Patch p)
        {
            // 水位が 下がって 縁から 底へと 乾いていく(TK は 暗転して 切り替え)
            const float dur = 1.8f;
            float last = -1f;
            for (float t = 0; t < dur; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / dur);
                if (k - last > 0.01f) { SetPatchProgress(p, k); last = k; }
                yield return null;
            }
            SetPatchProgress(p, 1f);
        }

        // ---------------- トロッコに乗る ----------------
        public Transform BeginRide(MechCart c, MechCartEnd from)
        {
            if (m_cart.TryGetValue(from, out var st) && st != null) st.tr.gameObject.SetActive(false);
            var b = MakeBoard("Ride", from.x, from.y, "cart_" + DirUtil.Name(from.dir) + "_ride", false);
            if (b == null) return null;
            var focus = new GameObject("Focus").transform;
            focus.SetParent(b.tr, false);
            focus.localPosition = new Vector3(0.5f, 0, -1f - MapBuilder.CharFootForward);
            return b.tr;
        }

        public void SetRideDir(Transform ride, Dir d)
        {
            foreach (var b in m_boards) if (b.tr == ride) { SetSprite(b, "cart_" + DirUtil.Name(d) + "_ride", false); return; }
        }

        public void EndRide(Transform ride, MechCart c, MechCartEnd from)
        {
            if (ride != null)
            {
                m_boards.RemoveAll(b => b.tr == ride);
                Destroy(ride.gameObject);
            }
            if (m_cart.TryGetValue(from, out var st) && st != null) st.tr.gameObject.SetActive(true);
        }
    }
}
