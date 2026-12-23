// ダンジョンの 戦闘の 舞台(TK に 専用の 背景絵が 無い dungeon_0,2..7 用)。
// その 地域の 迷宮の マップ(StreamingAssets/tk/maps/D<r>_<n>.drmp)の 絵だけで 立体の 舞台を 組む:
//   床 = 地面の 絵の うち 床が 続く 所(8×5 マス 以上)を 切り出し、鏡写しで 敷く(継ぎ目が 出ない)
//   奥 = 同じ マップの 壁の 面(床の すぐ 上の 壁の 段)を 切り出して 立てる
//   左右と 奥 = 同じ マップの 立つ 飾り(objects の layer stand)を 板で 立て、点光源 2〜3 個
// 絵は World と 共有(MapPackLoader の キャッシュ)なので、書きかえも Destroy も しない。
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DentalRegalia.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace DentalRegalia.Battle
{
    public partial class BattleStage
    {
        /// <summary>舞台の 1マスの 大きさ(世界)。TK の 1マス 48px = 歩行キャラの 1コマ(48px)</summary>
        public float TileW => 48f * CharPx;
        /// <summary>組めた とき、使った マップ id と 床・壁の 窓(試験・報告 用)</summary>
        public string SetInfo { get; private set; }

        /// <summary>地方 r の 迷宮マップ(いまの 階 mapId が その 地方なら それ)で 舞台を 組む。読めなければ 何も しない(1枚絵の まま)</summary>
        public IEnumerator BuildDungeonSet(int r, string mapId)
        {
            // いまの 階を 先に、次に 同じ 地方の 階を 順に。「床の すぐ 上に 壁の 段が ある」階を 選ぶ。
            // どの 階にも 無ければ(D6 など)壁は 立てず、部屋の 外の 闇(地方の 色)に 沈める
            var ids = new List<string>();
            if (mapId != null && mapId.StartsWith("D" + r + "_")) ids.Add(mapId);
            for (int k = 0; k < 10; k++) { var c = "D" + r + "_" + k; if (!ids.Contains(c) && WorldMapSource.Exists(c)) ids.Add(c); }
            LoadedMap lm = null; MapData m = null; RectInt fl = default, wl = default; bool hasWall = false; string id = null;
            foreach (var cid in ids)
            {
                LoadedMap one = null;
                yield return WorldMapSource.Load(cid, x => one = x);
                if (one == null || one.Map == null || one.Ground == null || !FindFloor(one.Map, out var f1)) continue;
                bool w1 = FindWall(one.Map, out var r1, true);
                if (WallPick.TryGetValue(r, out var pick)) { w1 = cid == pick.map; r1 = pick.rect; if (!w1) { if (lm == null) { lm = one; m = one.Map; fl = f1; id = cid; } continue; } }
                if (lm == null || (w1 && !hasWall)) { lm = one; m = one.Map; fl = f1; wl = r1; hasWall = w1; id = cid; }
                if (hasWall) break;
            }
            if (lm == null) { SetInfo = "no map/floor for D" + r; Debug.LogWarning("[Battle] 舞台: " + SetInfo); yield break; }
            Color dc = m.hasDgDc ? m.dgDc : new Color(0.05f, 0.05f, 0.07f);

            // 1枚絵と 床の 板を 隠す(この 舞台で 置きかえる)
            if (back != null) back.gameObject.SetActive(false);
            var oldFloor = root.Find("Floor"); if (oldFloor != null) oldFloor.gameObject.SetActive(false);

            var set = new GameObject("DungeonSet").transform; set.SetParent(root, false);
            float T = TileW;
            Color dim = new Color(0.78f, 0.78f, 0.8f);   // 背景は キャラより 暗く
            // 床:x -13..13、z -5..FloorBackZ を 床の 窓で 鏡写しに 敷く
            float fw = fl.width * T, fd = fl.height * T;
            int nx = Mathf.CeilToInt(26f / fw), nz = Mathf.CeilToInt((FloorBackZ + 5f) / fd);
            for (int ix = 0; ix < nx; ix++)
                for (int iz = 0; iz < nz; iz++)
                {
                    var c = new Vector3(-13f + fw * (ix + 0.5f), 0, FloorBackZ - fd * (iz + 0.5f));
                    Board(set, "Floor_" + ix + "_" + iz, lm.Ground, TileUv(m, fl, ix % 2 == 1, iz % 2 == 1), c, new Vector2(fw, fd), true, dim);
                }
            // 奥の 壁:床の 奥の 端に 立てる。壁の 窓を 横にも 上にも 鏡写しで 並べ(切れ目を 作らない)、
            // 上へ 行くほど 地方の 色(dgDc)へ 滑らかに 沈める。壁の 上端は WallTop(どの 画面でも 画面の 外)
            Cam.backgroundColor = dc;
            bool darkRegion = r == 3 || r == 7 || (m.dgDark >= 0.55f);
            Color wallTint = darkRegion ? new Color(0.95f, 0.95f, 0.98f) : dim;   // 暗い 地方は 奥の 壁だけ 少し 明るく
            float ww = 0, wh = 0, fadeFrom = 0.2f;
            if (hasWall)
            {
                ww = wl.width * T; wh = wl.height * T;
                // 壁は 床の すぐ 上に 1段だけ(横にだけ 鏡写しで 並べる)。その 上は 闇(dc)
                int nw = Mathf.CeilToInt(34f / ww);
                for (int i = 0; i < nw; i++)
                    Board(set, "Wall_" + i, lm.Ground, TileUv(m, wl, i % 2 == 1, false), new Vector3(-17f + ww * (i + 0.5f), wh * 0.5f - 0.02f, FloorBackZ), new Vector2(ww, wh), false, wallTint);
                fadeFrom = wh * 0.45f;
            }
            // 沈める 幕:壁の 上の 方から 透明 → dc(FadeTex は 高さの 40/64 で 不透明)。その 上と うしろは dc の 幕(WallDark)
            float fadeLen = Mathf.Max(0.6f, (wh - fadeFrom) * 1.15f) * 64f / 40f;
            var fade = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(fade.GetComponent<Collider>());
            fade.name = "WallFade"; fade.transform.SetParent(set, false);
            fade.transform.position = new Vector3(0, fadeFrom + fadeLen * 0.5f, FloorBackZ - 0.04f); fade.transform.localScale = new Vector3(40f, fadeLen, 1);
            var fr2 = fade.GetComponent<Renderer>(); fr2.material = new Material(overlayMat); SetTex(fr2.material, FadeTex()); SetColor(fr2.material, new Color(dc.r, dc.g, dc.b, 1f)); fr2.shadowCastingMode = ShadowCastingMode.Off;
            // 壁の ない 舞台は、床の 奥を 同じ 色の 闇で 受ける(床の 端の 切れ目を 隠す)
            {
                var bk = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(bk.GetComponent<Collider>());
                bk.name = "WallDark"; bk.transform.SetParent(set, false); float b0 = hasWall ? wh - 0.05f : 0f;
                bk.transform.position = new Vector3(0, (b0 + WallTop) * 0.5f, FloorBackZ + 0.02f); bk.transform.localScale = new Vector3(40f, WallTop - b0, 1);
                var bkr = bk.GetComponent<Renderer>(); bkr.material = new Material(overlayMat); SetTex(bkr.material, Texture2D.whiteTexture); SetColor(bkr.material, new Color(dc.r, dc.g, dc.b, 1f)); bkr.shadowCastingMode = ShadowCastingMode.Off;
            }
            // 暗い 地方:敵の うしろに 淡い 光(輪郭を 背景から 浮かせる)
            if (darkRegion && enemies.Count > 0)
            {
                float ex = enemies.Values.Average(a => a.tr.position.x);
                var gl = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(gl.GetComponent<Collider>());
                gl.name = "EnemyBackGlow"; gl.transform.SetParent(set, false); gl.transform.position = new Vector3(ex, 1.9f, FloorBackZ - 0.08f); gl.transform.localScale = new Vector3(14f, 4.6f, 1);   // 横に 広い 楕円
                // 色は その 地方の 闇の 色(dgDc)の 色相を 明るくした もの(3=暗い橙、7=紫 …)
                float mx = Mathf.Max(dc.r, Mathf.Max(dc.g, dc.b), 1e-3f);
                var gc = Color.Lerp(new Color(dc.r / mx, dc.g / mx, dc.b / mx), Color.white, 0.2f);
                var glr = gl.GetComponent<Renderer>(); glr.material = new Material(overlayMat); SetTex(glr.material, GlowTex()); SetColor(glr.material, new Color(gc.r, gc.g, gc.b, GlowAlpha)); glr.shadowCastingMode = ShadowCastingMode.Off;
            }
            // 壁の 足もとの 影(壁と 床の 境を なじませる)
            var sh = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(sh.GetComponent<Collider>());
            sh.name = "WallFootShade"; sh.transform.SetParent(set, false); sh.transform.position = new Vector3(0, 0.015f, FloorBackZ - 0.55f);
            sh.transform.rotation = Quaternion.Euler(90, 0, 0); sh.transform.localScale = new Vector3(40f, 1.2f, 1);
            var shr = sh.GetComponent<Renderer>(); shr.material = new Material(shadowMat); SetTex(shr.material, ShadeTex()); SetColor(shr.material, new Color(0, 0, 0, 0.55f)); shr.shadowCastingMode = ShadowCastingMode.Off;

            // 飾り:立つ 物を 絵の 種類ごとに 1つずつ、大きい 順に 最大 4種
            var props = new List<MapObjectData>();
            if (lm.Atlas != null)
                props = m.objects.Where(o => o.hasRect && o.w > 0 && o.h > 0 && o.layer == "stand" && o.h <= 4.5f * m.ts)
                    .GroupBy(o => o.rx + "," + o.ry).Select(g => g.First()).OrderByDescending(o => o.w * o.h).Take(4).ToList();
            // 4:3 の 画面でも 見える 左右の 端と 奥の 壁ぎわ(さらに 横長の 画面で 見える 外側)。
            // 味方・敵の 横幅(画面の x)に かかる 所には 置かない
            var spots = new[] { new Vector3(-5.6f, 0, 6.4f), new Vector3(6.0f, 0, 6.6f), new Vector3(-2.4f, 0, FloorBackZ - 0.5f), new Vector3(2.9f, 0, FloorBackZ - 0.5f), new Vector3(-9f, 0, 5.4f), new Vector3(9.4f, 0, 5.6f),
                new Vector3(-7.2f, 0, 7.6f), new Vector3(7.6f, 0, 7.8f), new Vector3(0.4f, 0, FloorBackZ - 0.5f) };
            var busy = ActorScreenXs();
            int placed = 0, skipped = 0;
            for (int i = 0; i < spots.Length && props.Count > 0; i++)
            {
                var o = props[placed % props.Count];
                float pw = o.w / m.ts * T;
                float sx0 = Cam.WorldToScreenPoint(spots[i] - Vector3.right * pw * 0.5f).x, sx1 = Cam.WorldToScreenPoint(spots[i] + Vector3.right * pw * 0.5f).x;
                if (busy.Any(b => sx1 > b.x - 8 && sx0 < b.y + 8)) { skipped++; continue; }
                placed++;
                var uv = AtlasRect(o, lm.Atlas);
                var go = Board(set, "Prop_" + o.sprite, lm.Atlas, uv, spots[i] + new Vector3(0, o.h / m.ts * T * 0.5f, 0), new Vector2(o.w / m.ts * T, o.h / m.ts * T), false, dim);
                go.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.On;
                billboards.Add(go.transform);
            }
            // 点光源:マップの 光の 色(無ければ たいまつの 色)を 3つ
            var cols = m.lights.Select(l => l.color).Distinct().Take(3).ToList();
            if (cols.Count == 0) cols.Add(new Color(1f, 0.62f, 0.3f));
            var lp = new[] { new Vector3(-5f, 2.2f, 5.8f), new Vector3(5.4f, 2.2f, 6f), new Vector3(0.3f, 2.8f, FloorBackZ - 1.5f) };
            for (int i = 0; i < lp.Length; i++)
            {
                var lg = new GameObject("PointLight" + i); lg.transform.SetParent(set, false); lg.transform.position = lp[i];
                var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.color = cols[i % cols.Count]; l.range = 9f; l.intensity = 2.2f; l.shadows = LightShadows.None;
            }
            SetInfo = $"{id} floor({fl.x},{fl.y},{fl.width}x{fl.height}) wall({wl.x},{wl.y},{wl.width}x{wl.height}) wallL={(hasWall ? AvgLum(lm.Ground, m, wl) * wallTint.r : 0f):0.00} glowL={(darkRegion ? GlowAlpha : 0f):0.00} wall={hasWall}{(hasWall ? $"({wl.x},{wl.y},{wl.width}x{wl.height})" : "")} dc={ColorUtility.ToHtmlStringRGB(dc)} glow={darkRegion} props={props.Count} placed={placed} skipped={skipped} lights={lp.Length} atlas={(lm.Atlas != null)} objs={string.Join(",", m.objects.GroupBy(o => o.layer + (o.hasRect ? "" : "!")).Select(g => g.Key + ":" + g.Count()))}";
        }

        /// <summary>壁の 上端(世界 y)。カメラ y 1.75・縦の 視野 34° では 壁の 面(z 8.6)で 画面の 上端は y≈7.3 なので、十分 上</summary>
        public const float WallTop = 13f;
        public const float GlowAlpha = 0.18f;
        /// <summary>地方ごとに 壁の 窓を 決めて ある もの。D6(象牙の 迷宮):自動で 選ぶと 矢印の 入った 帯(D6_2)に なるので、
        /// 部屋の 北側の 壁(床の すぐ 上の DWALL の 段)の うち 矢印・文字の ない D6_3 (20,24) 4×1 を 使う(絵は 目で 確かめた)</summary>
        static readonly Dictionary<int, (string map, RectInt rect)> WallPick = new Dictionary<int, (string, RectInt)> { { 6, ("D6_3", new RectInt(20, 24, 4, 1)) } };
        /// <summary>地面の 絵の マス窓の 平均の 明るさ(0..1。読めない 絵は -1)</summary>
        static float AvgLum(Texture2D g, MapData m, RectInt t)
        {
            if (g == null || !g.isReadable) return -1f;
            int ts = m.ts, x0 = t.x * ts, y0 = g.height - (t.y + t.height) * ts;
            var px = g.GetPixels(x0, Mathf.Max(0, y0), t.width * ts, t.height * ts);
            double sum = 0; foreach (var c in px) sum += 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b; return (float)(sum / px.Length);
        }
        /// <summary>敵の 絵の 輪郭(不透明で 隣が 透明の 画素)の 平均の 明るさ(試験・報告 用)</summary>
        public List<float> EnemyEdgeLums()
        {
            var r = new List<float>();
            foreach (var a in enemies.Values)
            {
                var t = a.mat.GetTexture("_BaseMap") as Texture2D; if (t == null || !t.isReadable) { r.Add(-1); continue; }
                var px = t.GetPixels(); int W = t.width, H = t.height; double sum = 0; int n = 0;
                for (int y = 1; y < H - 1; y++) for (int x = 1; x < W - 1; x++)
                {
                    var c = px[y * W + x]; if (c.a < 0.5f) continue;
                    if (px[y * W + x - 1].a < 0.5f || px[y * W + x + 1].a < 0.5f || px[(y - 1) * W + x].a < 0.5f || px[(y + 1) * W + x].a < 0.5f) { sum += 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b; n++; }
                }
                r.Add(n > 0 ? (float)(sum / n) : -1);
            }
            return r;
        }
        static Texture2D s_glow;
        /// <summary>中心 1 → 端 0 の 丸い ぼかし(smoothstep。端で 完全に 消える)</summary>
        static Texture2D GlowTex()
        {
            if (s_glow != null) return s_glow;
            const int N = 64; s_glow = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { float d = new Vector2((x + 0.5f) / N - 0.5f, (y + 0.5f) / N - 0.5f).magnitude * 2f; s_glow.SetPixel(x, y, new Color(1, 1, 1, 1f - Mathf.SmoothStep(0, 1, Mathf.Clamp01(d)))); }
            s_glow.Apply(); return s_glow;
        }
        /// <summary>味方・敵の 板の 画面の x の 範囲(x=左、y=右)</summary>
        public List<Vector2> ActorScreenXs()
        {
            var r = new List<Vector2>();
            foreach (var a in enemies.Values.Concat(party))
            {
                var b = a.rend.bounds;
                float x0 = Cam.WorldToScreenPoint(new Vector3(b.min.x, b.center.y, b.center.z)).x, x1 = Cam.WorldToScreenPoint(new Vector3(b.max.x, b.center.y, b.center.z)).x;
                r.Add(new Vector2(Mathf.Min(x0, x1), Mathf.Max(x0, x1)));
            }
            return r;
        }
        static Texture2D s_fade;
        /// <summary>縦に 透明 → 不透明(下 → 上)。滑らかに(smoothstep)</summary>
        static Texture2D FadeTex()
        {
            if (s_fade != null) return s_fade;
            s_fade = new Texture2D(4, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++) for (int x = 0; x < 4; x++) s_fade.SetPixel(x, y, new Color(1, 1, 1, Mathf.SmoothStep(0, 1, Mathf.Clamp01(y / 40f))));
            s_fade.Apply(); return s_fade;
        }

        /// <summary>舞台の 床の 奥の 端(= 壁の 立つ z)</summary>
        public const float FloorBackZ = 8.6f;
        readonly List<Transform> billboards = new List<Transform>();

        GameObject Board(Transform parent, string name, Texture2D tex, Rect uv, Vector3 center, Vector2 size, bool flat, Color tint)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(q.GetComponent<Collider>());
            q.name = name; q.transform.SetParent(parent, false); q.transform.position = center;
            if (flat) q.transform.rotation = Quaternion.Euler(90, 0, 0);
            q.transform.localScale = new Vector3(size.x, size.y, 1);
            var r = q.GetComponent<Renderer>(); var mt = new Material(spriteMat); SetTex(mt, tex);
            mt.SetTextureScale("_BaseMap", uv.size); mt.SetTextureOffset("_BaseMap", uv.position);
            mt.SetColor("_EmissionColor", Color.black); SetColor(mt, tint);
            r.material = mt; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = flat;
            return q;
        }

        /// <summary>地面の 絵の マス窓 → UV(地面の 絵は 上が マップの 0 行)。flip で 鏡写し</summary>
        static Rect TileUv(MapData m, RectInt t, bool flipX, bool flipY)
        {
            float u0 = t.x / (float)m.w, u1 = (t.x + t.width) / (float)m.w;
            float v0 = 1f - (t.y + t.height) / (float)m.h, v1 = 1f - t.y / (float)m.h;
            if (flipX) { var a = u0; u0 = u1; u1 = a; }
            if (flipY) { var a = v0; v0 = v1; v1 = a; }
            return new Rect(u0, v0, u1 - u0, v1 - v0);
        }
        static Rect AtlasRect(MapObjectData o, Texture2D atlas)
        {
            float aw = atlas.width, ah = atlas.height, e = 0.02f;
            float x0 = (o.rx + e) / aw, x1 = (o.rx + o.rw - e) / aw, y0 = 1f - (o.ry + o.rh - e) / ah, y1 = 1f - (o.ry + e) / ah;
            return new Rect(x0, y0, x1 - x0, y1 - y0);
        }

        static bool IsFloor(MapData m, int x, int y)
        {
            if (!m.IsPassable(x, y)) return false;
            var n = m.TileName(x, y);
            return n == null || n == "DFLOOR" || n == "FLOOR" || n == "GROUND" || n == "PAVE" || n == "CARPET";
        }
        /// <summary>床が 続く 窓。大きい 順(14×9 → 6×4)に、床の 割合が いちばん 高い 所を 探し、FloorMinRatio 以上なら 使う。
        /// 同じ 割合なら 飾りの 少ない 所</summary>
        public const float FloorMinRatio = 0.9f;
        public static bool FindFloor(MapData m, out RectInt best)
        {
            best = default;
            var occupied = new HashSet<int>();
            foreach (var o in m.objects) for (int y = Mathf.FloorToInt(o.y / m.ts); y < Mathf.CeilToInt((o.y + o.h) / m.ts); y++) for (int x = Mathf.FloorToInt(o.x / m.ts); x < Mathf.CeilToInt((o.x + o.w) / m.ts); x++) occupied.Add(y * m.w + x);
            foreach (var sz in new[] { new Vector2Int(14, 9), new Vector2Int(12, 8), new Vector2Int(10, 6), new Vector2Int(8, 5), new Vector2Int(7, 5), new Vector2Int(6, 4) })
            {
                float bestScore = -1; RectInt cand = default;
                for (int y = 0; y + sz.y <= m.h; y++)
                    for (int x = 0; x + sz.x <= m.w; x++)
                    {
                        int fl = 0, oc = 0;
                        for (int yy = y; yy < y + sz.y; yy++) for (int xx = x; xx < x + sz.x; xx++) { if (IsFloor(m, xx, yy)) fl++; if (occupied.Contains(yy * m.w + xx)) oc++; }
                        float sc = fl / (float)(sz.x * sz.y) - oc * 0.001f;
                        if (sc > bestScore) { bestScore = sc; cand = new RectInt(x, y, sz.x, sz.y); }
                    }
                if (bestScore >= FloorMinRatio - 0.01f) { best = cand; return true; }
            }
            return false;
        }
        /// <summary>壁の 面:床の すぐ 上の 通れない 段が 横に 続く 所(幅 10→6、高さ 3→2 マス。窓の すぐ 下の 行は 床)</summary>
        public static bool FindWall(MapData m, out RectInt best, bool strict = false)
        {
            best = default;
            // 1回目:床の すぐ 上の 壁の 段。2回目:どこでも 通れない 段(VOID も 可)。strict は 1回目だけ
            for (int pass = 0; pass < (strict ? 1 : 2); pass++)
                foreach (int wd in new[] { 10, 8, 6, 4 })
                    foreach (int ht in new[] { 3, 2, 1 })
                        for (int y = ht - 1; y + 1 < m.h; y++)
                            for (int x = 0; x + wd <= m.w; x++)
                            {
                                bool ok = true;
                                for (int xx = x; xx < x + wd && ok; xx++)
                                {
                                    ok = pass == 1 || IsFloor(m, xx, y + 1);
                                    for (int yy = y - ht + 1; yy <= y && ok; yy++) ok = !m.IsPassable(xx, yy) && (pass == 1 || m.TileName(xx, yy) != "VOID");
                                }
                                if (ok) { best = new RectInt(x, y - ht + 1, wd, ht); return true; }
                            }
            return false;
        }

        static Texture2D s_shade;
        /// <summary>縦に 濃→薄 の 帯(壁の 足もとの 影)</summary>
        static Texture2D ShadeTex()
        {
            if (s_shade != null) return s_shade;
            s_shade = new Texture2D(4, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 32; y++) for (int x = 0; x < 4; x++) s_shade.SetPixel(x, y, new Color(1, 1, 1, Mathf.SmoothStep(0, 1, y / 31f)));
            s_shade.Apply(); return s_shade;
        }
    }
}
