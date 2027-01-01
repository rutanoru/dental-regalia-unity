// 戦闘の見た目(HD-2D 風)。奥に立てた戦闘背景・床・左に敵の戦闘絵・右に味方の歩行キャラ・床の影。
// 攻撃の演出(揺れ・点滅・ダメージ数字)。BattleView が作って使う。OnGUI は使わない。
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace DentalRegalia.Battle
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]   // 読み込み済みの データの キャッシュ等。再生を またいで 残ってよい
    public partial class BattleStage : MonoBehaviour
    {
        // 画面の TK 座標(816×624)→ 世界座標
        const float EnemyPx = 0.012f;  // 敵の絵の 1px の大きさ
        // 歩行キャラの 1px。TK の サイドビュー(mvassets.js 225 drawSV)は 味方の 64px コマを 2倍、敵の 絵は 等倍で 描く → 味方の 1画素 = 敵の 2画素
        const float CharPx = EnemyPx * 2.4f;

        public Camera Cam { get; private set; }
        Material spriteMat, shadowMat, overlayMat, backdropMat;
        Transform root;
        Vector3 camBase;
        Renderer flashQuad;

        class Actor
        {
            public Transform tr;          // 足元
            public Transform quad;
            public Renderer rend;
            public Material mat;
            public float h;               // 高さ(世界)
            public Vector3 basePos;
            public Coroutine co;
            public Texture2D sheet;       // 歩行シート(味方)
            public int frame;
            public float foot;            // 歩行シートの 下の 余白(世界)。feet.json。この分 板を 下げる
            public float w0, h0;          // 作った ときの 大きさ(画面に 合わせて 縮める 前)
            public Vector3 foot0;
            public float px, py;          // 足もとの 位置(TK の 816×624 の 画面の px)
            public Color baseCol = Color.white, flash = Color.black;   // 地の 色・いま 光っている 色
            public EnemyMark mark; public bool gone, part; public int actorMark;
            public Sv sv;                 // 戦闘用の 横向きの 絵(無ければ 歩行シート)
            public Transform bang, eye; public TextMeshPro arrow;
        }
        int fitW, fitH, fitV;
        readonly Dictionary<Enemy, Actor> enemies = new Dictionary<Enemy, Actor>();
        readonly List<Actor> party = new List<Actor>();

        public void Init(Material sprite, Material shadow, Material overlay, Material backdrop, VolumeProfile profile)
        {
            spriteMat = sprite ? sprite : MakeLit();
            shadowMat = shadow ? shadow : MakeUnlit(true);
            overlayMat = overlay ? overlay : MakeUnlit(true);
            backdropMat = backdrop ? backdrop : MakeUnlit(false);
            root = new GameObject("Stage").transform; root.SetParent(transform, false);

            // カメラ:少し上から 斜めに 見下ろす
            Cam = Camera.main;
            if (Cam == null) { var cg = new GameObject("Main Camera"); cg.tag = "MainCamera"; Cam = cg.AddComponent<Camera>(); }
            // TK の 戦闘画面(背景の 1枚絵を ほぼ 全部 見せる)に 近い 構図:目の 高さを 下げ、ほぼ 水平に 見る
            Cam.transform.position = camBase = new Vector3(0.2f, 1.75f, -7.6f);
            Cam.transform.LookAt(new Vector3(0.2f, 1.35f, 0.6f));
            Cam.fieldOfView = 34; Cam.nearClipPlane = 0.1f; Cam.farClipPlane = 60;
            SetViewport();
            Cam.clearFlags = CameraClearFlags.SolidColor; Cam.backgroundColor = Color.black;
            var cd = Cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            if (cd == null) cd = Cam.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            cd.renderPostProcessing = true;

            if (profile != null && FindAnyObjectByType<Volume>() == null)
            {
                var vg = new GameObject("BattleVolume"); vg.transform.SetParent(root, false);
                var v = vg.AddComponent<Volume>(); v.isGlobal = true; v.sharedProfile = profile;
            }
            // 光
            if (FindAnyObjectByType<Light>() == null)
            {
                var lg = new GameObject("Sun"); lg.transform.SetParent(root, false);
                var l = lg.AddComponent<Light>(); l.type = LightType.Directional; l.color = new Color(1f, 0.95f, 0.86f); l.intensity = 1.25f;
                l.shadows = LightShadows.Soft; l.shadowStrength = 0.6f;
                lg.transform.rotation = Quaternion.Euler(52, -35, 0);
            }
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.7f, 0.71f, 0.76f);

            // 画面の 点滅用(カメラの前の板)
            var fq = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(fq.GetComponent<Collider>());
            fq.name = "Flash"; fq.transform.SetParent(Cam.transform, false); fq.transform.localPosition = new Vector3(0, 0, 0.3f); fq.transform.localScale = new Vector3(2, 2, 1);
            flashQuad = fq.GetComponent<Renderer>(); flashQuad.material = new Material(overlayMat); SetColor(flashQuad.material, new Color(1, 1, 1, 0)); flashQuad.shadowCastingMode = ShadowCastingMode.Off;
            flashQuad.enabled = false;
        }

        // ------------------------------------------------------------------
        //  背景・床
        // ------------------------------------------------------------------
        public void BuildBackground(Texture2D bb) => BuildBackground(bb, false, false);

        /// <summary>pale:白亜(mvassets.js 170 hallP/forestP/throneP)、dark:変身後の 玉座の間(mvassets.js 165 throneF)</summary>
        public void BuildBackground(Texture2D bb, bool pale, bool dark)
        {
            if (bb == null) bb = GradientTex();
            bb.wrapMode = TextureWrapMode.Clamp;
            // 奥に立てた 戦闘背景(TK 816×624 の 1枚絵)
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(q.GetComponent<Collider>());
            q.name = "Battleback"; q.transform.SetParent(root, false);
            float w = 26f, h = w * bb.height / bb.width;
            q.transform.position = new Vector3(0.2f, h * 0.5f - 4.6f, 9f); q.transform.localScale = new Vector3(w, h, 1);
            back = q.transform; backAspect = bb.width / (float)bb.height; FitBack();
            var r = q.GetComponent<Renderer>(); r.material = new Material(backdropMat); SetTex(r.material, bb); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            SetColor(r.material, new Color(1.22f, 1.22f, 1.22f));   // 画面全体の 色調補正・周辺減光で 沈む分を 戻す
            if (dark) SetColor(r.material, new Color(0.63f, 0.42f, 0.62f));
            else if (pale) SetColor(r.material, new Color(0.93f, 0.94f, 0.98f));
        }

        // ------------------------------------------------------------------
        //  敵・味方
        // ------------------------------------------------------------------
        /// <summary>battle.js 77-80(サイドビュー):敵は左半分に 1〜2列</summary>
        public void BuildEnemies(IList<Enemy> list, System.Func<Enemy, Texture2D> img)
        {
            enemyArt = img;
            int n = list.Count; int cols = n > 2 ? 2 : 1; int per = Mathf.CeilToInt(n / (float)cols);
            for (int i = 0; i < n; i++)
            {
                var e = list[i]; int c = i / per, rr = i % per;
                float x = (cols == 1 ? 250 : 150 + c * 210) + (rr % 2) * 30;
                float y = per == 1 ? 400 : 300 + rr * (120f / Mathf.Max(1, per - 1));
                PutEnemy(e, x, y);
            }
        }
        System.Func<Enemy, Texture2D> enemyArt;
        Actor PutEnemy(Enemy e, float x, float y)
        {
            var tex = enemyArt(e) ?? PlaceholderTex(e);
            float sc = EnemyPx * (e.Boss ? 1.1f : 1f);
            var a = MakeSprite("Enemy_" + e.Name, tex, new Rect(0, 0, 1, 1), tex.width * sc, tex.height * sc, x, y, false);
            enemies[e] = a; Fit(a); return a;
        }

        /// <summary>途中で 増えた 敵(分裂・指笛)と ヒュドラの 首。TK joinFoe / calls の 位置</summary>
        public void AddEnemy(Enemy e)
        {
            if (e == null || enemies.ContainsKey(e)) return;
            if (e.Part != null) { AddHead(e); return; }
            // すいている ところ(TK:体の 左右。重ならない ように 近い 段へ)
            var slots = new[] { new Vector2(120, 330), new Vector2(390, 330), new Vector2(120, 420), new Vector2(390, 420), new Vector2(250, 290), new Vector2(250, 425) };
            Vector2 best = slots[0]; float bd = -1;
            foreach (var p in slots)
            {
                float d = 9999; foreach (var kv in enemies) if (kv.Value.tr.gameObject.activeSelf && !kv.Value.part) d = Mathf.Min(d, Vector2.Distance(p, new Vector2(kv.Value.px, kv.Value.py)));
                if (d > bd + 1) { bd = d; best = p; }
            }
            var a = PutEnemy(e, best.x, best.y);
            StartCoroutine(BlinkCo(a, 0.3f, new Color(0.7f, 0.7f, 0.7f)));
        }

        /// <summary>ヒュドラの 首:体の 絵の その部分だけを 前に 重ねる(battle.js drawPart。色が 変わる ときだけ 目立つ)</summary>
        void AddHead(Enemy e)
        {
            if (!enemies.TryGetValue(e.Part, out var body)) return;
            int k = 0; foreach (var kv in enemies) if (kv.Key.Part == e.Part) k++;
            if (k >= BattleSystem.HeadRects.Length) return;
            var R = BattleSystem.HeadRects[k]; float x = R[0], y = R[1], w = R[2], h = R[3];
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(q.GetComponent<Collider>());
            q.name = "Head_" + e.Name; q.transform.SetParent(body.quad, false);
            q.transform.localPosition = new Vector3(x + w * 0.5f - 0.5f, 0.5f - (y + h * 0.5f), -0.01f); q.transform.localScale = new Vector3(w, h, 1);
            var r = q.GetComponent<Renderer>(); var m = new Material(spriteMat); var tex = body.mat.GetTexture("_BaseMap"); SetTex(m, tex);
            var off = new Vector2(x, 1 - y - h); var sc = new Vector2(w, h);
            m.SetTextureScale("_BaseMap", sc); m.SetTextureOffset("_BaseMap", off); m.SetTexture("_EmissionMap", tex); m.SetTextureScale("_EmissionMap", sc); m.SetTextureOffset("_EmissionMap", off);
            r.material = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            enemies[e] = new Actor { tr = q.transform, quad = q.transform, rend = r, mat = m, part = true, h = 1, w0 = 1, h0 = 1, px = body.px + (x + w / 2 - 0.5f) * 200, py = body.py };
        }

        /// <summary>いまの 印(drawMarks / drawBones / drawPart)。Refresh の ときに 写しを もらう</summary>
        public void ApplyMarks(IEnumerable<EnemyMark> marks)
        {
            if (marks == null) return;
            foreach (var m in marks)
            {
                if (!enemies.TryGetValue(m.Enemy, out var a)) continue;
                bool was = a.mark.Bones; a.mark = m;
                if (was != m.Bones && !a.part && a.co == null && m.Alive) SetHeight(a, 1);
            }
        }
        /// <summary>骨の 間は ぺしゃんこ(高さ 3割)</summary>
        float HNow(Actor a) => a.h * (a.mark.Bones && a.mark.Alive ? 0.3f : 1f);
        void SetHeight(Actor a, float k) { var s = a.quad.localScale; a.quad.localScale = new Vector3(s.x, HNow(a) * k, 1); a.quad.localPosition = new Vector3(0, HNow(a) * k * 0.5f, 0); }

        /// <summary>選んでいる 敵の 上の ▼(null で 消す)</summary>
        public void Select(params Enemy[] es) { selected.Clear(); if (es != null) foreach (var e in es) if (e != null) selected.Add(e); }
        readonly HashSet<Enemy> selected = new HashSet<Enemy>();

        /// <summary>画面の 点に いる 敵(battle.js pickEnemy の tap)。いなければ null</summary>
        public Enemy EnemyAt(Vector2 screen)
        {
            Enemy hit = null; float area = float.MaxValue;
            foreach (var kv in enemies)
            {
                var a = kv.Value; if (!kv.Key.Alive || !a.rend.gameObject.activeInHierarchy) continue;
                var c = a.quad.position; var ex = a.quad.right * a.quad.lossyScale.x * 0.5f; var ey = a.quad.up * a.quad.lossyScale.y * 0.5f;
                Vector2 p0 = Cam.WorldToScreenPoint(c - ex - ey), p1 = Cam.WorldToScreenPoint(c + ex + ey);
                float x0 = Mathf.Min(p0.x, p1.x), x1 = Mathf.Max(p0.x, p1.x);
                if (screen.x < x0 || screen.x > x1 || screen.y < p0.y || screen.y > p1.y) continue;
                float ar = (x1 - x0) * (p1.y - p0.y); if (ar < area) { area = ar; hit = kv.Key; }
            }
            return hit;
        }

        /// <summary>味方は 右に 互い違いの 列。戦闘用の 絵(TK/sv/<svKey>)が 無ければ 歩行シートの 左向き</summary>
        public void BuildParty(IList<PartyMember> list, System.Func<PartyMember, Texture2D> sheet, System.Func<PartyMember, string> svKey = null)
        {
            partyArt = sheet; partySv = svKey ?? (m => m.Id); partyIds = new List<string>(); foreach (var m in list) partyIds.Add(m.Id); LayoutParty();
            for (int i = 0; i < list.Count; i++) party.Add(PutActor(i, list[i]));
        }
        System.Func<PartyMember, Texture2D> partyArt; System.Func<PartyMember, string> partySv;
        /// <summary>入れ替え:i 番目の 人を かえる(立つ 場所は そのまま。TK BT.ap)</summary>
        public void ReplaceActor(int i, PartyMember m)
        {
            if (i < 0 || i >= party.Count) return;
            if (party[i].co != null) StopCoroutine(party[i].co);
            party[i].tr.gameObject.SetActive(false); Destroy(party[i].tr.gameObject); partyIds[i] = m.Id; party[i] = PutActor(i, m); SetActorDown(i, m.Hp <= 0); if (party[i].sv == null) ActorAct(i, null);
        }
        Actor PutActor(int i, PartyMember who)
        {
                var sv = LoadSv(partySv(who)); if (sv != null) { sv.hp = Mathf.Max(0, who.Hp); sv.mhp = Mathf.Max(1, who.Hp); return PutSv(i, who.Id, sv); }
                var tex = partyArt(who);
                float fw, fh; Rect uv;
                if (tex != null) { fw = tex.width / 3f; fh = tex.height / 4f; uv = FrameUV(tex, 1, 1); }
                else { tex = PlaceholderTex(null); fw = 48; fh = 48; uv = new Rect(0, 0, 1, 1); }
                footOff = FeetPx(tex) * CharPx;
                var a = MakeSprite("Actor_" + who.Id, tex, uv, fw * CharPx, fh * CharPx, 596 + i * 44, 262 + i * 58, true);
                a.sheet = tex; a.frame = 1;
                return a;
        }

        static Rect FrameUV(Texture2D t, int col, int row)
        {
            // 3列×4行(下・左・右・上)。Unity の UV は下が 0
            return new Rect(col / 3f, 1f - (row + 1) / 4f, 1 / 3f, 1 / 4f);
        }

        /// <summary>TK の 戦闘画面(816×624)の 足もとの 位置 → カメラの 前の 世界座標。背景の 1枚絵に 描かれた 床の 上に 立たせる ので、
        /// 立体の 床は 使わず 画面の 高さで 決める(下の 人ほど わずかに 手前)。横長の 画面では 左右へ 少し 広げる</summary>
        const float StageDist = 11f;
        Vector3 Place(float x, float y)
        {
            float asp = Cam.pixelHeight > 0 ? Cam.pixelWidth / (float)Cam.pixelHeight : 816f / 624f, sw = 624f * asp;
            float k = Mathf.Clamp(sw / 816f, 0.6f, 1.25f);
            float d = StageDist - (y - 350f) * 0.004f;
            return Cam.ViewportToWorldPoint(new Vector3(0.5f + (x - 408f) * k / sw, 1f - y / 624f, d));
        }

        /// <summary>上の 文章窓と 下の 窓(BottomH 180+6)の 間(基準高 640)。文章窓は 行数で 高さが 変わる(1行 6+60、上限 6+136)。
        /// 戦闘の 文は ほとんど 2行まで なので、2行(6+24+2×36=102)の 下に 収める</summary>
        static float TopFrac => UILayout.Portrait ? 0.97f : 1f - 102f / 624f;
        static float BottomFrac => UILayout.Portrait ? 0.03f : (BattleHud.BottomH + 6f) / 624f;
        const float SideFrac = 0.015f;

        /// <summary>縦持ち:画面の 上の ぶんだけに 舞台を 出す(下は 窓。TK の #sheet)</summary>
        void SetViewport()
        {
            float k = UILayout.Portrait ? Mathf.Clamp(BattleHud.StageH / Mathf.Max(1f, UILayout.FullH), 0.2f, 1f) : 1f;
            Cam.rect = new Rect(0, 1 - k, 1, k);
        }
        /// <summary>味方の 足もと:下の 窓が 高い ときは 列を 詰める</summary>
        Vector3 PlaceActor(float x, float y)
        {
            float limit = 624f * (1 - BottomFrac) - 2f; if (limit < 436f) y = 262f + (y - 262f) * Mathf.Max(0.3f, (limit - 262f) / 174f);
            return Place(x, y);
        }

        /// <summary>大きな 敵が 上の 文章窓・下の 窓・画面の 左右に かからない よう 縮めて 寄せる(小さい 敵は そのまま)</summary>
        void Fit(Actor a)
        {
            if (Cam == null || Screen.height <= 0) return;
            fitW = Screen.width; fitH = Screen.height; fitV = UILayout.Version;
            const float H = 1, W = 1;
            a.h = a.h0; a.foot0 = Place(a.px, a.py); a.tr.position = a.foot0;
            float w = a.w0, s = 1;
            var right = Cam.transform.right; right.y = 0; right.Normalize();
            for (int k = 0; k < 120; k++)
            {
                var f = a.tr.position; float ww = w * s, hh = a.h0 * s;
                var top = Cam.WorldToViewportPoint(f + Vector3.up * hh);
                var lo = Cam.WorldToViewportPoint(f);
                var l = Cam.WorldToViewportPoint(f - right * ww * 0.5f + Vector3.up * hh * 0.5f);
                var r = Cam.WorldToViewportPoint(f + right * ww * 0.5f + Vector3.up * hh * 0.5f);
                bool tooTall = top.y > H * TopFrac, low = lo.y < H * BottomFrac;
                bool offL = l.x < W * SideFrac, offR = r.x > W * (1 - SideFrac);
                if (!tooTall && !low && !offL && !offR) break;
                if (low) { a.tr.position = f + Cam.transform.up * 0.05f; continue; }
                if (offL && !offR) { a.tr.position = f + right * 0.05f; if ((r.x - l.x) < W * (1 - 2 * SideFrac)) continue; }
                else if (offR && !offL) { a.tr.position = f - right * 0.05f; if ((r.x - l.x) < W * (1 - 2 * SideFrac)) continue; }
                s *= 0.97f;
            }
            a.h = a.h0 * s; a.basePos = a.tr.position;
            a.quad.localScale = new Vector3(w * s, HNow(a), 1);
            a.quad.localPosition = new Vector3(0, HNow(a) * 0.5f, 0);
            var sh = a.tr.Find("Shadow"); if (sh != null) sh.localScale = ShadowSize(w * s);
        }
        Transform back; float backAspect = 1.3f;
        /// <summary>1枚絵で 画面 全部を 覆う(TK と 同じく 窓の 下まで 絵が 続く)。横長の 画面で 上下が 余る 分は、窓に 隠れる 下を 多めに 切る</summary>
        const float CropTop = 0.42f;
        void FitBack()
        {
            if (back == null || Cam == null || Screen.height <= 0) return;
            const float d = 17f; const float margin = 1.04f;   // 揺れでも 端が 見えない よう 少し 大きく
            float visH = 2f * d * Mathf.Tan(Cam.fieldOfView * 0.5f * Mathf.Deg2Rad), visW = visH * Cam.pixelWidth / Mathf.Max(1, Cam.pixelHeight);
            float h = visH * margin, w = h * backAspect;
            if (w < visW * margin) { w = visW * margin; h = w / backAspect; }
            float over = h - visH;                             // 上下に 余る 高さ
            back.rotation = Cam.transform.rotation; back.localScale = new Vector3(w, h, 1);
            back.position = Cam.transform.position + Cam.transform.forward * d + Cam.transform.up * (over * (CropTop - 0.5f));
        }
        void FitAll()
        {
            SetViewport(); FitBack();
            foreach (var kv in enemies) if (kv.Key.Alive && kv.Value.co == null && !kv.Value.part) Fit(kv.Value);
            LayoutParty();
            for (int i = 0; i < party.Count; i++) { var a = party[i]; if (a.sv != null) a.foot0 = PlaceParty(i); else if (a.co == null) { a.foot0 = PlaceActor(a.px, a.py); a.tr.position = a.basePos = a.foot0; } }
            fitW = Screen.width; fitH = Screen.height; fitV = UILayout.Version;
        }

        static Vector3 ShadowSize(float w) => new Vector3(w * 0.8f, Mathf.Min(0.55f, w * 0.2f), 1);

        float footOff;
        static Dictionary<string, int> s_feet;
        /// <summary>Resources/TK/data/feet.json(シート名 → 下の 余白 px)</summary>
        static int FeetPx(Texture2D sheet)
        {
            if (sheet == null) return 0;
            if (s_feet == null)
            {
                s_feet = new Dictionary<string, int>();
                var ta = Resources.Load<TextAsset>("TK/data/feet");
                if (ta != null) try { foreach (var p in Newtonsoft.Json.Linq.JObject.Parse(ta.text).Properties()) s_feet[p.Name] = (int)p.Value; } catch (System.Exception) { }
            }
            string n = sheet.name ?? ""; int k = n.LastIndexOf('/'); if (k >= 0) n = n.Substring(k + 1);
            return s_feet.TryGetValue(n, out var v) ? v : 0;
        }

        Actor MakeSprite(string name, Texture2D tex, Rect uv, float w, float h, float px, float py, bool isParty)
        {
            Vector3 foot = isParty ? PlaceActor(px, py) : Place(px, py);
            tex.filterMode = FilterMode.Point; tex.wrapMode = TextureWrapMode.Clamp;
            var go = new GameObject(name); go.transform.SetParent(root, false); go.transform.position = foot;
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(go.transform, false); q.transform.localPosition = new Vector3(0, h * 0.5f - footOff, 0); q.transform.localScale = new Vector3(w, h, 1);
            var r = q.GetComponent<Renderer>(); var m = new Material(spriteMat); SetTex(m, tex);
            m.SetTextureScale("_BaseMap", uv.size); m.SetTextureOffset("_BaseMap", uv.position);
            m.SetTexture("_EmissionMap", tex); m.SetTextureScale("_EmissionMap", uv.size); m.SetTextureOffset("_EmissionMap", uv.position);
            m.SetColor("_EmissionColor", Color.black);
            r.material = m; r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = false;
            // 床の 丸い影
            var s = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(s.GetComponent<Collider>());
            s.name = "Shadow"; s.transform.SetParent(go.transform, false); s.transform.localPosition = new Vector3(0, 0.02f, 0.04f);   // 絵の 床に 合わせ、カメラへ 向けた 平たい 丸
            s.transform.localRotation = Quaternion.identity; s.transform.localScale = ShadowSize(isParty ? w * 0.6f : w);
            var sr = s.GetComponent<Renderer>(); sr.material = new Material(shadowMat); SetTex(sr.material, BlobTex()); SetColor(sr.material, new Color(0, 0, 0, 0.55f));
            sr.shadowCastingMode = ShadowCastingMode.Off; sr.receiveShadows = false;
            var act = new Actor { tr = go.transform, quad = q.transform, rend = r, mat = m, h = h, basePos = foot, foot = footOff, w0 = w, h0 = h, foot0 = foot, px = px, py = py };
            footOff = 0; return act;
        }

        void LateUpdate()
        {
            // 板は いつも カメラの方を向く(縦軸だけ回す)
            if (Cam == null) return;
            var fwd = Cam.transform.forward; fwd.y = 0;
            if (fwd.sqrMagnitude < 1e-4f) return;
            var rot = Quaternion.LookRotation(fwd);
            foreach (var a in enemies.Values) if (!a.part) a.tr.rotation = rot;
            foreach (var a in party) a.tr.rotation = rot;
            float t = Time.time;
            if (Screen.width != fitW || Screen.height != fitH || UILayout.Version != fitV) FitAll();
            foreach (var kv in enemies) if (!kv.Value.gone && kv.Value.co == null && !kv.Value.part) kv.Value.quad.localPosition = new Vector3(0, HNow(kv.Value) * 0.5f + Mathf.Sin(t * 2.6f + kv.Value.basePos.x) * 0.02f, 0);
            float pulse = 0.5f + 0.5f * Mathf.Sin(t / 0.16f);
            foreach (var kv in enemies) Paint(kv.Key, kv.Value, pulse, t);
            for (int i = 0; i < party.Count; i++) if (party[i].sv != null) UpdateSv(party[i], i, t);
            foreach (var a in party)
            {
                if (a.sv != null) continue;
                var c = a.baseCol; if (a.actorMark == 1) c *= new Color(0.78f, 0.8f, 0.86f); else if (a.actorMark == 2) c *= new Color(0.62f, 0.45f, 0.82f);
                a.mat.SetColor("_BaseColor", c); a.mat.SetColor("_EmissionColor", a.flash + (a.actorMark == 3 ? new Color(1f, 0.86f, 0.47f) * (0.18f + 0.12f * pulse) : Color.black));
            }
        }

        static readonly Color ArmorCol = Rgb(0xd8b060), ShellCol = Rgb(0xc8f0ff), GuardCol = Rgb(0xa8b8e0);
        static Color Rgb(int v) => new Color((v >> 16 & 255) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f);
        static Color ChargeCol(string el) => el == "fire" ? Rgb(0xff5a20) : el == "ice" ? Rgb(0x70d0ff) : el == "thunder" ? Rgb(0xffe860) : el == "light" ? Rgb(0xfffbe0) : Rgb(0xff3040);

        /// <summary>印の 色・目の 光・頭上の「!」と ▼(battle.js drawMarks / drawBang)</summary>
        void Paint(Enemy e, Actor a, float pulse, float t)
        {
            var m = a.mark; Color c = Color.white, em = Color.black;
            void Tint(Color x, float k) { c = Color.Lerp(c, x, k); em += x * k * 0.35f; }
            bool on = m.Alive && !a.gone;
            if (on)
            {
                if (m.Armor) Tint(ArmorCol, 0.42f + 0.1f * pulse);
                if (m.Shell) Tint(ShellCol, 0.5f + 0.12f * pulse);
                if (m.Guard) Tint(GuardCol, 0.25f + 0.12f * pulse);
                if (m.Bones) c = new Color(0.58f, 0.54f, 0.5f);
                if (m.Charge) em += ChargeCol(m.ChargeElem) * (0.16f + 0.24f * pulse);
            }
            else if (a.part && a.gone) { c = new Color(0.2f, 0.16f, 0.19f); if (m.Burnt) em += Rgb(0xa03010) * 0.25f; }
            bool sel = selected.Contains(e) && on;
            if (sel && a.part) em += Color.white * (0.18f + 0.12f * Mathf.Sin(t / 0.15f));
            em += a.flash; em.a = 1; a.mat.SetColor("_BaseColor", c); a.mat.SetColor("_EmissionColor", em);

            float topY = a.quad.position.y + a.quad.lossyScale.y * 0.5f;
            Vector3 above = new Vector3(a.quad.position.x, topY, a.quad.position.z) + Cam.transform.forward * -0.35f;
            // 目の 光(暴れ馬・闇の 目の 色)
            string eye = on ? m.Eye : null;
            if (eye != null && a.eye == null) a.eye = Billboard("Eye", Color.white, 0.5f).transform;
            if (a.eye != null)
            {
                a.eye.gameObject.SetActive(eye != null);
                if (eye != null)
                {
                    a.eye.position = a.quad.position + Vector3.up * a.quad.lossyScale.y * 0.3f + Cam.transform.forward * -0.2f; a.eye.rotation = Cam.transform.rotation;
                    a.eye.localScale = Vector3.one * (52f + 12f * pulse) * EnemyPx * 1.5f; SetColor(a.eye.GetComponent<Renderer>().material, eye == "fire" ? new Color(1, 0.27f, 0.12f, 0.95f) : eye == "ice" ? new Color(0.31f, 0.67f, 1, 0.95f) : new Color(1, 0.86f, 0.24f, 0.95f));
                }
            }
            bool bang = on && (m.Charge || m.Bones);
            if (bang && a.bang == null)
            {
                a.bang = new GameObject("Bang").transform; a.bang.SetParent(root, false);
                void Disc(Color col, float size, float z) { var d = Billboard("Disc", col, size); SetTex(d.GetComponent<Renderer>().material, DiscTex()); d.transform.SetParent(a.bang, false); d.transform.localPosition = new Vector3(0, 0, z); }
                Disc(Color.white, 0.56f, 0.01f); Disc(new Color(0.85f, 0.16f, 0.11f), 0.49f, 0f);
                MakeText(a.bang, "<b>!</b>", Color.white, new Vector3(0, -0.2f, -0.01f), 4f);
            }
            if (a.bang != null)
            {
                a.bang.gameObject.SetActive(bang);
                if (bang) { a.bang.position = ClampTop(above + Vector3.up * 0.3f, 0.32f); a.bang.rotation = Cam.transform.rotation; a.bang.localScale = Vector3.one * (1 + 0.12f * Mathf.Sin(t / 0.11f)); }
            }
            if (sel && a.arrow == null) a.arrow = MakeText(root, "▼", Color.white, Vector3.zero, 3.2f);
            if (a.arrow != null)
            {
                a.arrow.gameObject.SetActive(sel);
                if (sel) { a.arrow.transform.position = ClampTop(above + Vector3.up * ((bang ? 0.62f : 0.06f) + Mathf.Sin(t / 0.15f) * 0.05f), 0.4f); a.arrow.transform.rotation = Cam.transform.rotation; }
            }
        }
        /// <summary>画面の 上に はみ出す 印は 下げる</summary>
        Vector3 ClampTop(Vector3 p, float h)
        {
            var v = Cam.WorldToViewportPoint(p + Vector3.up * h); if (v.y <= 0.985f) return p;
            v.y = 0.985f; return Cam.ViewportToWorldPoint(v) - Vector3.up * h;
        }

        /// <summary>味方の 印:0 なし・1 巣で しばられた・2 のみこまれた・3 仁王立ち(drawAllyMarks)</summary>
        public void SetActorMark(int i, int k) { if (i >= 0 && i < party.Count) party[i].actorMark = k; }

        // ------------------------------------------------------------------
        //  演出
        // ------------------------------------------------------------------
        public Vector3 EnemyHead(Enemy e) => !enemies.TryGetValue(e, out var a) ? Vector3.zero : a.part ? a.quad.position : a.tr.position + Vector3.up * a.h * 0.6f;
        public Vector3 ActorHead(int i) => i >= 0 && i < party.Count ? (party[i].sv != null ? party[i].tr.position + Vector3.up * 72 * PxOf(party[i]) : party[i].tr.position + Vector3.up * party[i].h * 0.8f) : Vector3.zero;   // 数字は TK の p.y-10(足もとの 74px 上)

        /// <summary>battle.js 133・138: 揺れ+点滅</summary>
        public void HitEnemy(Enemy e, int dmg, bool crit)
        {
            if (!enemies.TryGetValue(e, out var a)) return;
            if (a.part) { if (dmg > 0) StartCoroutine(BlinkCo(a, 0.28f, new Color(0.8f, 0.8f, 0.8f))); }
            else { if (a.co != null) StopCoroutine(a.co); a.co = StartCoroutine(HitCo(a, dmg > 0)); }
            Popup(EnemyHead(e) + new Vector3(0, 0, -0.4f), dmg > 0 ? dmg.ToString() : "Miss", crit ? new Color(1f, 0.88f, 0.25f) : Color.white);
        }
        public void BlinkEnemy(Enemy e)
        {
            if (!enemies.TryGetValue(e, out var a)) return;
            StartCoroutine(BlinkCo(a, 0.26f, new Color(0.7f, 0.7f, 0.7f)));
        }
        public void KillEnemy(Enemy e, bool boss)
        {
            if (!enemies.TryGetValue(e, out var a)) return;
            a.gone = true;
            if (a.part) return;                       // 首は 黒く なって 残る
            foreach (var kv in enemies) if (kv.Key.Part == e) kv.Value.tr.gameObject.SetActive(false);
            if (a.co != null) StopCoroutine(a.co);
            a.co = StartCoroutine(DieCo(a, boss ? 1.4f : 0.5f));
        }
        public void RemoveEnemy(Enemy e) { if (enemies.TryGetValue(e, out var a)) { a.gone = true; a.tr.gameObject.SetActive(false); } }
        /// <summary>首が 生えなおした・骨から 起きた</summary>
        public void ReviveEnemy(Enemy e)
        {
            if (!enemies.TryGetValue(e, out var a) || !a.gone) return;
            a.gone = false; if (a.co != null) { StopCoroutine(a.co); a.co = null; }
            a.flash = Color.black; a.tr.gameObject.SetActive(true); if (!a.part) SetHeight(a, 1);
        }
        public void PopText(Enemy e, string t, Color c) { if (e != null && enemies.ContainsKey(e)) Popup(EnemyHead(e) + new Vector3(0, 0, -0.4f), t, c); }
        public void HealEnemy(Enemy e, int amount) { if (amount > 0) Popup(EnemyHead(e) + new Vector3(0, 0, -0.4f), amount.ToString(), new Color(0.5f, 1f, 0.56f)); }

        /// <summary>動き出す(構え)。act = attack/skill/spell/item/defend</summary>
        public void ActorAct(int i, string act)
        {
            if (i < 0 || i >= party.Count) return;
            var a = party[i]; if (a.sv != null) { Motion(a.sv, act == "spell" ? SvMotion.Chant : MotionOf(act), 0.26f); return; }
            bool forward = act == "attack"; if (a.co != null) StopCoroutine(a.co);
            a.co = StartCoroutine(StepCo(a, forward));
        }
        public void HitActor(int i, int dmg) => HitActor(i, dmg, null);
        public void HitActor(int i, int dmg, string elem)
        {
            if (i < 0 || i >= party.Count) return;
            var a = party[i];
            if (a.sv != null) Motion(a.sv, dmg > 0 ? SvMotion.Damage : SvMotion.Evade, 0.45f);
            else { if (a.co != null) StopCoroutine(a.co); a.co = StartCoroutine(HitCo(a, dmg > 0)); }
            Popup(ActorHead(i) + new Vector3(0, 0, -0.3f), dmg > 0 ? dmg.ToString() : "Miss", Color.white);
        }
        public void HealActor(int i, int amount, bool mp, string text = null)
        {
            if (i < 0 || i >= party.Count) return;
            Popup(ActorHead(i) + new Vector3(0, 0, -0.3f), text ?? amount.ToString(), mp ? new Color(0.49f, 0.85f, 1f) : new Color(0.49f, 1f, 0.58f));
        }
        public void SetActorDown(int i, bool down)
        {
            if (i < 0 || i >= party.Count) return;
            var a = party[i]; if (a.sv != null) { a.sv.hp = down ? 0 : Mathf.Max(1, a.sv.hp); return; }
            a.quad.localRotation = down ? Quaternion.Euler(0, 0, 90) : Quaternion.identity;
            a.quad.localPosition = new Vector3(0, down ? a.h * 0.25f : a.h * 0.5f - a.foot, 0);
            a.baseCol = down ? new Color(0.6f, 0.55f, 0.6f) : Color.white;
        }

        /// <summary>状態異常・強化が 変わった(眠りの Z を 出す/消す。battle.js 129)</summary>
        public void SetEnemyStatus(Enemy e, bool? asleep = null)
        {
            if (e == null || !enemies.TryGetValue(e, out var a) || a.part) return;
            var z = a.tr.Find("Zz");
            bool sleep = asleep ?? (e.Alive && e.St.Has("sleep"));
            if (sleep && z == null)
            {
                var g = new GameObject("Zz"); g.transform.SetParent(a.tr, false); g.transform.localPosition = new Vector3(a.quad.localScale.x * 0.33f, a.h * 0.95f, -0.05f);
                MakeText(g.transform, "Z", Color.white, Vector3.zero, 2.2f);
            }
            else if (!sleep && z != null) Destroy(z.gameObject);
        }

        /// <summary>battle.js 145-153 fxAt:slash / burst / bolt / sparkle</summary>
        public void Effect(string type, Enemy e, string elem)
        {
            if (e == null || !enemies.TryGetValue(e, out var a)) return;
            Vector3 at = EnemyHead(e) + new Vector3(0, a.part ? 0 : -a.h * 0.1f, -0.3f);
            Color col = elem == "fire" ? new Color(1f, 0.48f, 0.19f) : elem == "ice" ? new Color(0.66f, 0.88f, 1f) : elem == "thunder" ? new Color(1f, 1f, 0.5f)
                      : elem == "pore" ? new Color(0.85f, 0.96f, 1f) : elem == "holy" ? new Color(1f, 0.97f, 0.82f) : new Color(1f, 0.97f, 0.75f);
            switch (type)
            {
                case "slash": StartCoroutine(SlashCo(at)); break;
                case "bolt": Flash(new Color(1f, 1f, 0.86f, 0.5f), 0.3f); StartCoroutine(BurstCo(at, col, 0.3f)); break;
                case "sparkle": StartCoroutine(BurstCo(at, col, 0.45f, true)); break;
                default: StartCoroutine(BurstCo(at, col, elem == "holy" ? 0.7f : 0.45f)); BlinkEnemy(e); break;
            }
        }

        GameObject Billboard(string name, Color c, float size)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(q.GetComponent<Collider>());
            q.name = name; q.transform.SetParent(root, false); q.transform.localScale = new Vector3(size, size, 1);
            var r = q.GetComponent<Renderer>(); r.material = new Material(overlayMat); SetTex(r.material, BlobTex()); SetColor(r.material, c); r.shadowCastingMode = ShadowCastingMode.Off;
            return q;
        }
        IEnumerator SlashCo(Vector3 at)
        {
            var parts = new List<Transform>();
            for (int i = 0; i < 3; i++)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(q.GetComponent<Collider>());
                q.transform.SetParent(root, false);
                var r = q.GetComponent<Renderer>(); r.material = new Material(overlayMat); SetColor(r.material, Color.white); r.shadowCastingMode = ShadowCastingMode.Off;
                parts.Add(q.transform);
            }
            float t0 = Time.time, dur = 0.38f;
            while (Time.time - t0 < dur)
            {
                float k = (Time.time - t0) / dur, grow = Mathf.Min(1, k * 2.5f);
                for (int i = 0; i < 3; i++)
                {
                    var p = parts[i]; p.rotation = Cam.transform.rotation * Quaternion.Euler(0, 0, -45);
                    p.position = at + Cam.transform.right * (-0.25f + i * 0.18f) + Cam.transform.up * (0.2f - k * 0.1f);
                    p.localScale = new Vector3(1.2f * grow, 0.06f * (1 - k * 0.6f), 1);
                    SetColor(p.GetComponent<Renderer>().material, new Color(1, 1, 1, 1 - k));
                }
                yield return null;
            }
            foreach (var p in parts) Destroy(p.gameObject);
        }
        IEnumerator BurstCo(Vector3 at, Color col, float dur, bool rise = false)
        {
            const int N = 12; var ps = new List<GameObject>();
            var core = Billboard("Burst", new Color(col.r, col.g, col.b, 0.4f), 0.4f);
            for (int i = 0; i < N; i++) ps.Add(Billboard("P", col, 0.12f));
            float t0 = Time.time;
            while (Time.time - t0 < dur)
            {
                float k = (Time.time - t0) / dur;
                core.transform.position = at; core.transform.rotation = Cam.transform.rotation; core.transform.localScale = Vector3.one * (0.3f + k * 1.2f);
                SetColor(core.GetComponent<Renderer>().material, new Color(col.r, col.g, col.b, (1 - k) * 0.4f));
                for (int i = 0; i < N; i++)
                {
                    float an = i / (float)N * Mathf.PI * 2; float rr = 0.1f + k * 0.8f;
                    var off = Cam.transform.right * Mathf.Cos(an) * rr + Cam.transform.up * (Mathf.Sin(an) * rr * 0.7f + (rise ? k * 0.6f : 0));
                    ps[i].transform.position = at + off; ps[i].transform.rotation = Cam.transform.rotation;
                    ps[i].transform.localScale = Vector3.one * (0.14f * (1 - k) + 0.03f);
                    SetColor(ps[i].GetComponent<Renderer>().material, new Color(col.r, col.g, col.b, 1 - k));
                }
                yield return null;
            }
            Destroy(core); foreach (var p in ps) Destroy(p);
        }

        void OnDestroy() { FreeAnims(); FreeSv(); if (flashQuad != null) Destroy(flashQuad.gameObject); if (Cam != null) Cam.rect = new Rect(0, 0, 1, 1); }

        /// <summary>設定「ひかえめ」では 揺らさない</summary>
        public void Shake(float sec) { if (!GameOptions.Calm) StartCoroutine(ShakeCo(sec)); }
        /// <summary>「ひかえめ」では、つづけざまの 光を 捨て(334ms)、長く 薄く する(TK OPT.fx = calm)</summary>
        public void Flash(Color c, float sec)
        {
            if (GameOptions.Calm) { if (Time.unscaledTime - flashAt < 0.334f) return; flashAt = Time.unscaledTime; sec *= 1.6f; c.a = Mathf.Min(c.a, 0.22f); }
            if (flashCo != null) StopCoroutine(flashCo); flashCo = StartCoroutine(FlashCo(c, sec));
        }
        float flashAt = -9; Coroutine flashCo;

        IEnumerator HitCo(Actor a, bool hit)
        {
            float t0 = Time.time; var p0 = a.basePos;
            while (Time.time - t0 < 0.3f)
            {
                float k = (Time.time - t0) * 1000f;
                a.tr.position = p0 + a.tr.right * (hit ? Mathf.Sin(k / 20f) * 0.07f : 0);
                bool on = hit && Mathf.FloorToInt(k / 60f) % 2 == 0;
                a.flash = on ? new Color(0.8f, 0.8f, 0.8f) : Color.black;
                yield return null;
            }
            a.tr.position = p0; a.flash = Color.black; a.co = null;
        }
        IEnumerator BlinkCo(Actor a, float sec, Color c)
        {
            float t0 = Time.time;
            while (Time.time - t0 < sec) { a.flash = Mathf.FloorToInt((Time.time - t0) * 1000 / 60) % 2 == 0 ? c : Color.black; yield return null; }
            if (!a.gone) a.flash = Color.black;
        }
        IEnumerator DieCo(Actor a, float sec)
        {
            float t0 = Time.time;
            while (Time.time - t0 < sec)
            {
                float k = (Time.time - t0) / sec;
                a.flash = new Color(0.9f, 0.35f, 0.5f) * (1 - k * 0.5f);
                a.quad.localScale = new Vector3(a.quad.localScale.x, a.h * (1 - k), 1);
                a.quad.localPosition = new Vector3(0, a.h * (1 - k) * 0.5f, 0);
                yield return null;
            }
            a.tr.gameObject.SetActive(false); a.co = null;
        }
        IEnumerator StepCo(Actor a, bool fwd)
        {
            float t0 = Time.time; var p0 = a.basePos;
            // 歩く コマ(左向き 0,1,2,1)
            while (Time.time - t0 < 0.7f)
            {
                float k = (Time.time - t0) / 0.7f;
                float dx = fwd ? -Mathf.Sin(k * Mathf.PI) * 0.45f : 0;
                a.tr.position = p0 + new Vector3(dx, 0, 0);
                if (a.sheet != null) SetFrame(a, new[] { 0, 1, 2, 1 }[Mathf.FloorToInt((Time.time - t0) / 0.15f) % 4]);
                yield return null;
            }
            a.tr.position = p0; if (a.sheet != null) SetFrame(a, 1); a.co = null;
        }
        void SetFrame(Actor a, int col)
        {
            var uv = FrameUV(a.sheet, col, 1);
            a.mat.SetTextureOffset("_BaseMap", uv.position); a.mat.SetTextureOffset("_EmissionMap", uv.position);
        }
        IEnumerator ShakeCo(float sec)
        {
            float t0 = Time.time;
            while (Time.time - t0 < sec) { Cam.transform.position = camBase + (Vector3)(Random.insideUnitCircle * 0.06f); yield return null; }
            Cam.transform.position = camBase;
        }
        IEnumerator FlashCo(Color c, float sec)
        {
            float t0 = Time.time; flashQuad.enabled = true;
            while (Time.time - t0 < sec) { SetColor(flashQuad.material, new Color(c.r, c.g, c.b, c.a * (1 - (Time.time - t0) / sec))); yield return null; }
            flashQuad.enabled = false; flashCo = null;
        }

        /// <summary>battle.js 156-158: はねる数字</summary>
        public void Popup(Vector3 pos, string txt, Color col) => StartCoroutine(PopupCo(pos, txt, col));
        IEnumerator PopupCo(Vector3 pos, string txt, Color col)
        {
            var go = new GameObject("Pop"); go.transform.SetParent(root, false);
            // 縁取りの 代わりに 黒い影を 1枚うしろに。字は 日本語も 出る 画面と 同じ 書体(TextMeshPro)
            float size = System.Text.RegularExpressions.Regex.IsMatch(txt ?? "", "[^0-9A-Za-z +-]") ? 2.5f : 3.6f;
            var sh = MakeText(go.transform, txt, Color.black, new Vector3(0.025f, -0.025f, 0.01f), size);
            var tm = MakeText(go.transform, txt, col, Vector3.zero, size);
            float t0 = Time.time;
            while (Time.time - t0 < 1f)
            {
                float k = Time.time - t0;
                float yy = (k < 0.25f ? Mathf.Sin(k / 0.25f * Mathf.PI) * 0.3f : 0) + k * 0.1f;
                go.transform.position = pos + Vector3.up * yy;
                go.transform.rotation = Cam.transform.rotation;
                float al = k > 0.75f ? (1 - k) * 4 : 1;
                tm.color = new Color(col.r, col.g, col.b, al); sh.color = new Color(0, 0, 0, al);
                yield return null;
            }
            Destroy(go);
        }
        TextMeshPro MakeText(Transform p, string txt, Color c, Vector3 off, float size)
        {
            var g = new GameObject("t"); g.transform.SetParent(p, false); g.transform.localPosition = off;
            var tm = g.AddComponent<TextMeshPro>(); tm.font = UIStyle.Font; tm.fontSize = size; tm.fontStyle = FontStyles.Bold; tm.alignment = TextAlignmentOptions.Bottom; tm.textWrappingMode = TextWrappingModes.NoWrap;
            tm.rectTransform.pivot = new Vector2(0.5f, 0); tm.rectTransform.sizeDelta = new Vector2(4, 0.5f); tm.color = c; tm.text = txt; tm.sortingOrder = 10;
            return tm;
        }

        // ------------------------------------------------------------------
        //  材質・絵の 小道具
        // ------------------------------------------------------------------
        static void SetTex(Material m, Texture t) { if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", t); if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", t); }
        static void SetColor(Material m, Color c) { if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c); if (m.HasProperty("_Color")) m.SetColor("_Color", c); }

        /// <summary>材質の アセットが 無いときの 予備(エディタで動かす用。WebGL では アセットを 割り当てること)</summary>
        public static Material MakeLit()
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", 0.5f); m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", 0); m.SetFloat("_Smoothness", 0.1f); m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            m.renderQueue = (int)RenderQueue.AlphaTest;
            return m;
        }
        public static Material MakeUnlit(bool transparent)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            if (transparent)
            {
                m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = (int)RenderQueue.Transparent;
            }
            return m;
        }

        static Texture2D blob;
        static Texture2D BlobTex()
        {
            if (blob != null) return blob;
            const int N = 64; blob = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2 - 1, dy = (y + 0.5f) / N * 2 - 1; float d = Mathf.Sqrt(dx * dx + dy * dy);
                    blob.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(1 - d) * Mathf.Clamp01(1 - d) * 1.6f));
                }
            blob.Apply(); return blob;
        }
        static Texture2D disc;
        static Texture2D DiscTex()
        {
            if (disc != null) return disc;
            const int N = 64; disc = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { float dx = x + 0.5f - N / 2f, dy = y + 0.5f - N / 2f; disc.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(N / 2f - 1 - Mathf.Sqrt(dx * dx + dy * dy)))); }
            disc.Apply(); return disc;
        }
        static Texture2D GradientTex()
        {
            var t = new Texture2D(4, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++) { var c = y > 30 ? Color.Lerp(new Color(0.8f, 0.9f, 1f), new Color(0.49f, 0.75f, 0.94f), (y - 30) / 33f) : Color.Lerp(new Color(0.35f, 0.55f, 0.3f), new Color(0.5f, 0.7f, 0.4f), y / 30f); for (int x = 0; x < 4; x++) t.SetPixel(x, y, c); }
            t.Apply(); return t;
        }
        static Texture2D PlaceholderTex(Enemy e)
        {
            const int W = 48, H = 48; var t = new Texture2D(W, H, TextureFormat.RGBA32, false);
            var c = e == null ? new Color(0.3f, 0.5f, 0.9f) : Color.HSVToRGB(((e.Def?.Pal ?? 0) * 47 % 360) / 360f, 0.6f, 0.85f);
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                {
                    float dx = (x - W / 2f) / (W / 2f), dy = (y - H / 2.5f) / (H / 2f);
                    t.SetPixel(x, y, dx * dx + dy * dy < 0.8f ? c : new Color(0, 0, 0, 0));
                }
            t.Apply(); return t;
        }
    }
}
