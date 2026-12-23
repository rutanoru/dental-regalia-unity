// 戦闘の見た目(HD-2D 風)。奥に立てた戦闘背景・床・左に敵の戦闘絵・右に味方の歩行キャラ・床の影。
// 攻撃の演出(揺れ・点滅・ダメージ数字)。BattleView が作って使う。OnGUI は使わない。
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DentalRegalia.Battle
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]   // 読み込み済みの データの キャッシュ等。再生を またいで 残ってよい
    public partial class BattleStage : MonoBehaviour
    {
        // 画面の TK 座標(816×624)→ 世界座標
        const float PxX = 0.011f;      // 横 1px
        const float PxZ = 0.014f;      // 奥行き(画面の縦 1px)
        const float EnemyPx = 0.012f;  // 敵の絵の 1px の大きさ
        // 歩行キャラの 1px。TK の サイドビュー(mvassets.js 225 drawSV)は 味方の 64px コマを 2倍、敵の 絵は 等倍で 描く → 味方の 1画素 = 敵の 2画素
        const float CharPx = EnemyPx * 2f;

        public Camera Cam { get; private set; }
        Material spriteMat, shadowMat, overlayMat, backdropMat;
        Transform root;
        Vector3 camBase;
        Renderer flashQuad;
        Font font;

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
        }
        int fitW, fitH;
        readonly Dictionary<Enemy, Actor> enemies = new Dictionary<Enemy, Actor>();
        readonly List<Actor> party = new List<Actor>();

        public void Init(Material sprite, Material shadow, Material overlay, Material backdrop, VolumeProfile profile)
        {
            spriteMat = sprite ? sprite : MakeLit();
            shadowMat = shadow ? shadow : MakeUnlit(true);
            overlayMat = overlay ? overlay : MakeUnlit(true);
            backdropMat = backdrop ? backdrop : MakeUnlit(false);
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            root = new GameObject("Stage").transform; root.SetParent(transform, false);

            // カメラ:少し上から 斜めに 見下ろす
            Cam = Camera.main;
            if (Cam == null) { var cg = new GameObject("Main Camera"); cg.tag = "MainCamera"; Cam = cg.AddComponent<Camera>(); }
            // TK の 戦闘画面(背景の 1枚絵を ほぼ 全部 見せる)に 近い 構図:目の 高さを 下げ、ほぼ 水平に 見る
            Cam.transform.position = camBase = new Vector3(0.2f, 1.75f, -7.6f);
            Cam.transform.LookAt(new Vector3(0.2f, 1.35f, 0.6f));
            Cam.fieldOfView = 34; Cam.nearClipPlane = 0.1f; Cam.farClipPlane = 60;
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
            RenderSettings.ambientLight = new Color(0.55f, 0.56f, 0.62f);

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
            if (dark) SetColor(r.material, new Color(0.63f, 0.42f, 0.62f));
            else if (pale) SetColor(r.material, new Color(0.93f, 0.94f, 0.98f));
            // 床:背景の下のほうの色
            Color fc = AvgColor(bb, 0.0f, 0.22f);
            var f = GameObject.CreatePrimitive(PrimitiveType.Plane); Destroy(f.GetComponent<Collider>());
            f.name = "Floor"; f.transform.SetParent(root, false); f.transform.position = new Vector3(0, 0, 2); f.transform.localScale = new Vector3(3.2f, 1, 1.6f);
            var fr = f.GetComponent<Renderer>(); fr.material = new Material(spriteMat); var ft = FloorTex(bb);
            if (ft != null) SetTex(fr.material, ft);
            else { SetTex(fr.material, bb); fr.material.SetTextureScale("_BaseMap", new Vector2(-1, -0.22f)); fr.material.SetTextureOffset("_BaseMap", new Vector2(1, 0.22f)); }   // 読めない絵は 下 22% を UV で 使う(Plane の UV は 向きが 逆)
            SetColor(fr.material, bb.isReadable ? Color.Lerp(fc, Color.white, 0.25f) : new Color(0.92f, 0.92f, 0.92f)); fr.shadowCastingMode = ShadowCastingMode.Off; fr.receiveShadows = true;
            fr.material.SetColor("_EmissionColor", Color.black);
        }

        // ------------------------------------------------------------------
        //  敵・味方
        // ------------------------------------------------------------------
        /// <summary>battle.js 77-80(サイドビュー):敵は左半分に 1〜2列</summary>
        public void BuildEnemies(IList<Enemy> list, System.Func<Enemy, Texture2D> img)
        {
            int n = list.Count; int cols = n > 2 ? 2 : 1; int per = Mathf.CeilToInt(n / (float)cols);
            for (int i = 0; i < n; i++)
            {
                var e = list[i]; int c = i / per, rr = i % per;
                float x = (cols == 1 ? 250 : 150 + c * 210) + (rr % 2) * 30;
                float y = per == 1 ? 400 : 300 + rr * (120f / Mathf.Max(1, per - 1));
                var tex = img(e) ?? PlaceholderTex(e);
                float sc = EnemyPx * (e.Boss ? 1.1f : 1f);
                var a = MakeSprite("Enemy_" + e.Name, tex, new Rect(0, 0, 1, 1), tex.width * sc, tex.height * sc, Lift(ScreenToWorld(x, y)), false);
                a.mat.SetColor("_EmissionColor", Color.black);
                enemies[e] = a;
                Fit(a);
            }
        }

        /// <summary>battle.js 80: 味方は 右に 斜めの列(歩行キャラの 左向き)</summary>
        public void BuildParty(IList<PartyMember> list, System.Func<PartyMember, Texture2D> sheet)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var tex = sheet(list[i]);
                float fw, fh; Rect uv;
                if (tex != null) { fw = tex.width / 3f; fh = tex.height / 4f; uv = FrameUV(tex, 1, 1); }
                else { tex = PlaceholderTex(null); fw = 48; fh = 48; uv = new Rect(0, 0, 1, 1); }
                footOff = FeetPx(tex) * CharPx;
                var a = MakeSprite("Actor_" + list[i].Id, tex, uv, fw * CharPx, fh * CharPx, Lift(ScreenToWorld(610 + i * 34, 200 + i * 58 + 64)), true);
                a.sheet = tex; a.frame = 1;
                party.Add(a);
            }
        }

        static Rect FrameUV(Texture2D t, int col, int row)
        {
            // 3列×4行(下・左・右・上)。Unity の UV は下が 0
            return new Rect(col / 3f, 1f - (row + 1) / 4f, 1 / 3f, 1 / 4f);
        }

        /// <summary>下の コマンド窓・ステータス窓(画面の 下 約3割)に 足もとが 隠れないよう、足が 画面の 下から FeetMinFrac より 上に 来るまで 奥へ 下げる</summary>
        public const float FeetMinFrac = 0.34f;
        Vector3 Lift(Vector3 foot)
        {
            if (Cam == null || Screen.height <= 0) return foot;
            for (int k = 0; k < 80 && Cam.WorldToScreenPoint(foot).y < Screen.height * FeetMinFrac; k++) foot.z += 0.05f;
            return foot;
        }

        /// <summary>上の 文章窓と 下の 窓(BottomH 180+6)の 間(基準高 640)。文章窓は 行数で 高さが 変わる(1行 6+60、上限 6+136)。
        /// 戦闘の 文は ほとんど 2行まで なので、2行(6+24+2×36=102)の 下に 収める</summary>
        public const float TopFrac = 1f - 102f / 640f, BottomFrac = 186f / 640f, SideFrac = 0.015f;

        /// <summary>大きな 敵が 上の 文章窓・下の 窓・画面の 左右に かからない よう 縮めて 寄せる(小さい 敵は そのまま)</summary>
        void Fit(Actor a)
        {
            if (Cam == null || Screen.height <= 0) return;
            fitW = Screen.width; fitH = Screen.height;
            float H = Screen.height, W = Screen.width;
            a.h = a.h0; a.tr.position = a.foot0;
            float w = a.w0, s = 1;
            var right = Cam.transform.right; right.y = 0; right.Normalize();
            for (int k = 0; k < 120; k++)
            {
                var f = a.tr.position; float ww = w * s, hh = a.h0 * s;
                var top = Cam.WorldToScreenPoint(f + Vector3.up * hh);
                var lo = Cam.WorldToScreenPoint(f);
                var l = Cam.WorldToScreenPoint(f - right * ww * 0.5f + Vector3.up * hh * 0.5f);
                var r = Cam.WorldToScreenPoint(f + right * ww * 0.5f + Vector3.up * hh * 0.5f);
                bool tooTall = top.y > H * TopFrac, low = lo.y < H * BottomFrac;
                bool offL = l.x < W * SideFrac, offR = r.x > W * (1 - SideFrac);
                if (!tooTall && !low && !offL && !offR) break;
                if (low) { a.tr.position = f + new Vector3(0, 0, 0.05f); continue; }
                if (offL && !offR) { a.tr.position = f + right * 0.05f; if ((r.x - l.x) < W * (1 - 2 * SideFrac)) continue; }
                else if (offR && !offL) { a.tr.position = f - right * 0.05f; if ((r.x - l.x) < W * (1 - 2 * SideFrac)) continue; }
                s *= 0.97f;
            }
            a.h = a.h0 * s; a.basePos = a.tr.position;
            a.quad.localScale = new Vector3(w * s, a.h, 1);
            a.quad.localPosition = new Vector3(0, a.h * 0.5f, 0);
            var sh = a.tr.Find("Shadow"); if (sh != null) sh.localScale = new Vector3(w * s * 0.75f, Mathf.Min(0.5f, w * s * 0.28f), 1);
        }
        Transform back; float backAspect = 1.3f;
        /// <summary>背景の 下から BackFloorFrac(床に 使う 部分)が 地平線(床の 奥の 端)より 下、上端が 画面の 上端に 来る 大きさに する。
        /// 横が 足りない 横長の 画面では 横に 合わせて 大きくする(上が 切れる)</summary>
        public const float BackFloorFrac = 0.22f;
        void FitBack()
        {
            if (back == null || Cam == null || Screen.height <= 0) return;
            float z = back.position.z, d = z - Cam.transform.position.z;
            // z の 面で 画面の 上端・左右端の 世界座標
            var topW = Cam.ScreenToWorldPoint(new Vector3(Screen.width * 0.5f, Screen.height, d));
            var lW = Cam.ScreenToWorldPoint(new Vector3(0, Screen.height * 0.5f, d)); var rW = Cam.ScreenToWorldPoint(new Vector3(Screen.width, Screen.height * 0.5f, d));
            // ScreenToWorldPoint の z は カメラからの 距離なので、傾きの 分 ずれる。z の 面に 直す
            var ray = Cam.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height, 0)); float t = (z - ray.origin.z) / ray.direction.z; topW = ray.origin + ray.direction * t;
            float visW = Mathf.Abs(rW.x - lW.x) * 1.04f;
            float top = topW.y + 0.1f;            // 地平線 y=0 から 上端まで
            float h = top / (1f - BackFloorFrac), w = h * backAspect;
            if (w < visW) { w = visW; h = w / backAspect; }
            back.localScale = new Vector3(w, h, 1);
            back.position = new Vector3(Cam.transform.position.x, -h * BackFloorFrac + h * 0.5f, z);
        }
        void FitAll() { FitBack(); foreach (var kv in enemies) if (kv.Key.Alive && kv.Value.co == null) Fit(kv.Value); fitW = Screen.width; fitH = Screen.height; }

        Vector3 ScreenToWorld(float x, float y) => new Vector3((x - 408) * PxX, 0, (430 - y) * PxZ);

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

        Actor MakeSprite(string name, Texture2D tex, Rect uv, float w, float h, Vector3 foot, bool isParty)
        {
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
            s.name = "Shadow"; s.transform.SetParent(go.transform, false); s.transform.localPosition = new Vector3(0, 0.01f, 0);
            s.transform.localRotation = Quaternion.Euler(90, 0, 0); s.transform.localScale = new Vector3(w * 0.75f, Mathf.Min(0.5f, w * 0.28f), 1);
            var sr = s.GetComponent<Renderer>(); sr.material = new Material(shadowMat); SetTex(sr.material, BlobTex()); SetColor(sr.material, new Color(0, 0, 0, 0.55f));
            sr.shadowCastingMode = ShadowCastingMode.Off; sr.receiveShadows = false;
            var act = new Actor { tr = go.transform, quad = q.transform, rend = r, mat = m, h = h, basePos = foot, foot = footOff, w0 = w, h0 = h, foot0 = foot };
            footOff = 0; return act;
        }

        void LateUpdate()
        {
            // 板は いつも カメラの方を向く(縦軸だけ回す)
            if (Cam == null) return;
            var fwd = Cam.transform.forward; fwd.y = 0;
            if (fwd.sqrMagnitude < 1e-4f) return;
            var rot = Quaternion.LookRotation(fwd);
            foreach (var a in enemies.Values) a.tr.rotation = rot;
            foreach (var a in party) a.tr.rotation = rot;
            foreach (var b in billboards) if (b != null) b.rotation = rot;
            float t = Time.time;
            if (Screen.width != fitW || Screen.height != fitH) FitAll();
            foreach (var kv in enemies) if (kv.Key.Alive && kv.Value.co == null) kv.Value.quad.localPosition = new Vector3(0, kv.Value.h * 0.5f + Mathf.Sin(t * 2.6f + kv.Value.basePos.x) * 0.02f, 0);
        }

        // ------------------------------------------------------------------
        //  演出
        // ------------------------------------------------------------------
        public Vector3 EnemyHead(Enemy e) => enemies.TryGetValue(e, out var a) ? a.tr.position + Vector3.up * a.h * 0.6f : Vector3.zero;
        public Vector3 ActorHead(int i) => i >= 0 && i < party.Count ? party[i].tr.position + Vector3.up * party[i].h * 0.8f : Vector3.zero;

        /// <summary>battle.js 133・138: 揺れ+点滅</summary>
        public void HitEnemy(Enemy e, int dmg, bool crit)
        {
            if (!enemies.TryGetValue(e, out var a)) return;
            if (a.co != null) StopCoroutine(a.co);
            a.co = StartCoroutine(HitCo(a, dmg > 0));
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
            if (a.co != null) StopCoroutine(a.co);
            a.co = StartCoroutine(DieCo(a, boss ? 1.4f : 0.5f));
        }
        public void RemoveEnemy(Enemy e) { if (enemies.TryGetValue(e, out var a)) a.tr.gameObject.SetActive(false); }
        public void HealEnemy(Enemy e, int amount) { if (amount > 0) Popup(EnemyHead(e) + new Vector3(0, 0, -0.4f), amount.ToString(), new Color(0.5f, 1f, 0.56f)); }

        public void ActorAct(int i, bool forward)
        {
            if (i < 0 || i >= party.Count) return;
            var a = party[i]; if (a.co != null) StopCoroutine(a.co);
            a.co = StartCoroutine(StepCo(a, forward));
        }
        public void HitActor(int i, int dmg) => HitActor(i, dmg, null);
        public void HitActor(int i, int dmg, string elem)
        {
            if (i < 0 || i >= party.Count) return;
            var a = party[i];
            if (a.co != null) StopCoroutine(a.co);
            a.co = StartCoroutine(HitCo(a, dmg > 0));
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
            var a = party[i];
            a.quad.localRotation = down ? Quaternion.Euler(0, 0, 90) : Quaternion.identity;
            a.quad.localPosition = new Vector3(0, down ? a.h * 0.25f : a.h * 0.5f - a.foot, 0);
            a.mat.SetColor("_BaseColor", down ? new Color(0.6f, 0.55f, 0.6f) : Color.white);
        }

        /// <summary>状態異常・強化が 変わった(眠りの Z を 出す/消す。battle.js 129)</summary>
        public void SetEnemyStatus(Enemy e)
        {
            if (e == null || !enemies.TryGetValue(e, out var a)) return;
            var z = a.tr.Find("Zz");
            bool sleep = e.Alive && e.St.Has("sleep");
            if (sleep && z == null)
            {
                var g = new GameObject("Zz"); g.transform.SetParent(a.tr, false); g.transform.localPosition = new Vector3(a.quad.localScale.x * 0.33f, a.h * 0.95f, -0.05f);
                MakeText(g.transform, "Z", Color.white, Vector3.zero);
            }
            else if (!sleep && z != null) Destroy(z.gameObject);
        }

        /// <summary>battle.js 145-153 fxAt:slash / burst / bolt / sparkle</summary>
        public void Effect(string type, Enemy e, string elem)
        {
            if (e == null || !enemies.TryGetValue(e, out var a)) return;
            Vector3 at = EnemyHead(e) + new Vector3(0, -a.h * 0.1f, -0.3f);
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

        public void Shake(float sec) => StartCoroutine(ShakeCo(sec));
        public void Flash(Color c, float sec) => StartCoroutine(FlashCo(c, sec));

        IEnumerator HitCo(Actor a, bool hit)
        {
            float t0 = Time.time; var p0 = a.basePos;
            while (Time.time - t0 < 0.3f)
            {
                float k = (Time.time - t0) * 1000f;
                a.tr.position = p0 + a.tr.right * (hit ? Mathf.Sin(k / 20f) * 0.07f : 0);
                bool on = hit && Mathf.FloorToInt(k / 60f) % 2 == 0;
                a.mat.SetColor("_EmissionColor", on ? new Color(0.8f, 0.8f, 0.8f) : Color.black);
                yield return null;
            }
            a.tr.position = p0; a.mat.SetColor("_EmissionColor", Color.black); a.co = null;
        }
        IEnumerator BlinkCo(Actor a, float sec, Color c)
        {
            float t0 = Time.time;
            while (Time.time - t0 < sec) { a.mat.SetColor("_EmissionColor", Mathf.FloorToInt((Time.time - t0) * 1000 / 60) % 2 == 0 ? c : Color.black); yield return null; }
            a.mat.SetColor("_EmissionColor", Color.black);
        }
        IEnumerator DieCo(Actor a, float sec)
        {
            float t0 = Time.time;
            while (Time.time - t0 < sec)
            {
                float k = (Time.time - t0) / sec;
                a.mat.SetColor("_EmissionColor", new Color(0.9f, 0.35f, 0.5f) * (1 - k * 0.5f));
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
            flashQuad.enabled = false;
        }

        /// <summary>battle.js 156-158: はねる数字</summary>
        public void Popup(Vector3 pos, string txt, Color col) => StartCoroutine(PopupCo(pos, txt, col));
        IEnumerator PopupCo(Vector3 pos, string txt, Color col)
        {
            var go = new GameObject("Pop"); go.transform.SetParent(root, false);
            // 縁取りの 代わりに 黒い影を 1枚うしろに
            var sh = MakeText(go.transform, txt, Color.black, new Vector3(0.025f, -0.025f, 0.01f));
            var tm = MakeText(go.transform, txt, col, Vector3.zero);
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
        TextMesh MakeText(Transform p, string txt, Color c, Vector3 off)
        {
            var g = new GameObject("t"); g.transform.SetParent(p, false); g.transform.localPosition = off;
            var tm = g.AddComponent<TextMesh>(); tm.text = txt; tm.font = font; tm.fontSize = 64; tm.characterSize = 0.035f; tm.anchor = TextAnchor.LowerCenter; tm.fontStyle = FontStyle.Bold; tm.color = c;
            var mr = g.GetComponent<MeshRenderer>(); mr.sharedMaterial = font.material; mr.shadowCastingMode = ShadowCastingMode.Off;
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
        static Texture2D GradientTex()
        {
            var t = new Texture2D(4, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++) { var c = y > 30 ? Color.Lerp(new Color(0.8f, 0.9f, 1f), new Color(0.49f, 0.75f, 0.94f), (y - 30) / 33f) : Color.Lerp(new Color(0.35f, 0.55f, 0.3f), new Color(0.5f, 0.7f, 0.4f), y / 30f); for (int x = 0; x < 4; x++) t.SetPixel(x, y, c); }
            t.Apply(); return t;
        }
        /// <summary>背景の 下 22% を 床の 模様に</summary>
        static Texture2D FloorTex(Texture2D bb)
        {
            if (!bb.isReadable) return null;
            int h = Mathf.Max(1, (int)(bb.height * 0.22f));
            var t = new Texture2D(bb.width, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            t.SetPixels(bb.GetPixels(0, 0, bb.width, h)); t.Apply(); return t;
        }
        static Color AvgColor(Texture2D t, float y0, float y1)
        {
            if (!t.isReadable) return new Color(0.5f, 0.55f, 0.45f);
            Color s = Color.black; int n = 0;
            for (int y = (int)(t.height * y0); y < (int)(t.height * y1); y += 4) for (int x = 0; x < t.width; x += 8) { s += t.GetPixel(x, y); n++; }
            return n > 0 ? s / n : Color.gray;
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
