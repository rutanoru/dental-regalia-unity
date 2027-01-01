// 戦闘の 味方:横向きの 戦闘用の 絵(SvMotion)。位置・大きさは TK の 624 の 高さの 画面の px そのまま(味方の 1コマ = 128px)。
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace DentalRegalia.Battle
{
    public partial class BattleStage
    {
        sealed class Sv
        {
            public string key; public Texture2D tex, gray; public Material grayMat; public int layLeft;   // layLeft = 倒れた ときに 下に なる 側の 余白
            public int mo = -1; public float t0 = -99, until = -99, cx; public bool fwd;                  // いまの 動き(_mo)
            public int hp = 1, mhp = 1; public bool sleep, ill, defend;
            public Transform shadow; public TextMeshPro z, arrow; public Renderer ring, wall; public Renderer[] held;
        }
        bool won; int turnActor = -1; string air = "F0"; Vector2[] spots = new Vector2[0]; List<string> partyIds = new List<string>();
        readonly List<Object> svOwned = new List<Object>();
        /// <summary>場の 光(SvMotion.AirKey)。BuildParty の 前に</summary>
        public void SetAir(string key) => air = key;
        /// <summary>命令を 選んでいる 人(足もとの 輪と 頭の ▼)。-1 で なし</summary>
        public void SetTurn(int i) => turnActor = i;
        public void SetWon() => won = true;

        /// <summary>画面の 1px(624 の 高さ)の、その 場所での 大きさ</summary>
        float PxAt(Vector3 p) => 2 * Vector3.Dot(p - Cam.transform.position, Cam.transform.forward) * Mathf.Tan(Cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / 624f;
        float PxOf(Actor a) => a.sv != null ? PxAt(a.tr.position) : EnemyPx;

        void LayoutParty() => spots = SvMotion.Layout(partyIds, UILayout.Touch, UILayout.Portrait);
        /// <summary>i 番目の 足もと。下の 窓が 高い ときは 列を 詰める</summary>
        Vector3 PlaceParty(int i)
        {
            if (i >= spots.Length) return PlaceActor(596 + i * 44, 262 + i * 58);
            float x = spots[i].x, y = spots[i].y, sw = 624f * (Cam.pixelHeight > 0 ? Cam.pixelWidth / (float)Cam.pixelHeight : 816f / 624f);
            float lo = y, hi = y; foreach (var s in spots) { lo = Mathf.Min(lo, s.y); hi = Mathf.Max(hi, s.y); }
            float limit = 624f * (1 - BottomFrac) - 2f; if (!UILayout.Portrait && hi > limit && hi > lo) y = lo + (y - lo) * (limit - lo) / (hi - lo);
            return Cam.ViewportToWorldPoint(new Vector3(SvMotion.WideX(x, sw) / sw, 1f - y / 624f, StageDist - (y - 350f) * 0.004f));
        }

        static Color32[] ReadSheet(string key, out int w, out int h)
        {
            w = h = 0; var ta = Resources.Load<TextAsset>("TK/sv/" + key); if (ta == null) return null;
            var b = ta.bytes; Resources.UnloadAsset(ta); if (b.Length < 12 || b[0] != 'D' || b[4] != 1) return null;
            var body = new byte[System.BitConverter.ToInt32(b, 8)]; System.Buffer.BlockCopy(b, 12, body, 0, body.Length);
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false); Color32[] px = null;
            if (ImageConversion.LoadImage(t, body, false)) { w = t.width; h = t.height; px = t.GetPixels32(); }
            Destroy(t); return px;
        }
        Texture2D SvTex(Color32[] px, int w, int h, string n)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = n, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp }; t.SetPixels32(px); t.Apply(false, true); svOwned.Add(t); return t;
        }
        Sv LoadSv(string key)
        {
            var px = ReadSheet(key, out int w, out int h); if (px == null) return null;
            var s = new Sv { key = key };
            if (SvMotion.Lit(key)) SvMotion.Light(px, w, h, air);
            s.tex = SvTex(px, w, h, "sv_" + key);
            if (SvMotion.IsRow(key))
            {
                // 倒れた 姿:灰色・少し 暗く・7分5厘の 濃さ(canvas の grayscale(1) brightness(0.8)、globalAlpha 0.75)
                int fw = w / 3; s.layLeft = fw;
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                    {
                        int i = y * w + x; var c = px[i]; if (c.a > 120 && x >= fw && x < fw * 2) s.layLeft = Mathf.Min(s.layLeft, x - fw);
                        byte g = (byte)Mathf.RoundToInt((c.r * 0.2126f + c.g * 0.7152f + c.b * 0.0722f) * 0.8f); px[i] = new Color32(g, g, g, c.a);
                    }
                s.layLeft = s.layLeft * 128 / fw; s.gray = SvTex(px, w, h, "sv_" + key + "_gray");
                s.grayMat = new Material(overlayMat); SetTex(s.grayMat, s.gray); SetColor(s.grayMat, new Color(1, 1, 1, 0.75f)); svOwned.Add(s.grayMat);
            }
            return s;
        }
        Actor PutSv(int i, string id, Sv s)
        {
            var a = MakeSprite("Actor_" + id, s.tex, new Rect(0, 0, 1, 1), 1, 1, 0, 0, true);
            a.sv = s; a.tr.position = a.basePos = a.foot0 = PlaceParty(i); s.shadow = a.tr.Find("Shadow");
            var r = s.shadow.GetComponent<Renderer>(); SetTex(r.material, DiscTex()); SetColor(r.material, new Color(0, 0, 0, 0.54f));   // canvas の 0.3 は 色の 値の まま 混ぜる → リニアで 1-0.7^2.2
            return a;
        }
        void FreeSv() { foreach (var o in svOwned) if (o != null) Destroy(o); svOwned.Clear(); }

        /// <summary>計算の 結果を 姿に(HP・状態の 字)。defend は 命令を 待つ 時に 下ろす</summary>
        public void SetActorState(int i, int hp, int mhp, string status, bool clearDefend = false)
        {
            if (i < 0 || i >= party.Count || party[i].sv == null) return; var s = party[i].sv;
            s.hp = hp; s.mhp = mhp; if (clearDefend) s.defend = false;
            if (status == null) return; s.sleep = status.Contains("Zz"); s.ill = status.Contains("毒") || status.Contains("痺") || status.Contains("黙"); if (status.Contains("捕")) s.defend = false;   // 捕まると 構えが ほどける(battle.js 327)
        }
        static int MotionOf(string act) => act == "attack" ? SvMotion.Swing : act == "skill" ? SvMotion.Skill : act == "spell" ? SvMotion.Spell : act == "item" ? SvMotion.Item : act == "defend" ? SvMotion.Guard : SvMotion.Wait;
        void Motion(Sv s, int mo, float sec, bool fwd = false) { s.mo = mo; s.t0 = Time.time; s.until = Time.time + sec; s.fwd = fwd; }
        /// <summary>動きの 本番(battle.js 900:構え 0.22秒の あと 0.7秒)。攻撃は 前へ 出る</summary>
        public void ActorGo(int i, string act)
        {
            if (i < 0 || i >= party.Count || party[i].sv == null) return; var s = party[i].sv;
            Motion(s, MotionOf(act), 0.7f, act == "attack"); if (act == "defend") s.defend = true;
        }

        /// <summary>輪・弧の 線(LineRenderer は 描画なしの Editor を 落とすので、板の 帯で 作る)</summary>
        Renderer Line(Transform p, float rx, float ry, float a0, float a1, float tilt, float width, Color c)
        {
            const int N = 40; var vs = new Vector3[(N + 1) * 2]; var ts = new int[N * 6]; float ct = Mathf.Cos(tilt), st = Mathf.Sin(tilt), hw = width * 0.5f;
            for (int k = 0; k <= N; k++)
            {
                float an = Mathf.Lerp(a0, a1, k / (float)N), co = Mathf.Cos(an), si = Mathf.Sin(an); var at = new Vector2(co * rx, si * ry); var nm = new Vector2(co * ry, si * rx).normalized * hw;   // 線の 向きに 直角
                for (int e = 0; e < 2; e++) { var q = e == 0 ? at + nm : at - nm; vs[k * 2 + e] = new Vector3(q.x * ct - q.y * st, -(q.x * st + q.y * ct), 0); }
                if (k < N) { int v = k * 2, t = k * 6; ts[t] = v; ts[t + 1] = v + 1; ts[t + 2] = v + 2; ts[t + 3] = v + 2; ts[t + 4] = v + 1; ts[t + 5] = v + 3; }
            }
            var g = new GameObject("Line", typeof(MeshFilter), typeof(MeshRenderer)); g.transform.SetParent(p, false);
            var mesh = new Mesh { vertices = vs, uv = new Vector2[vs.Length], triangles = ts }; mesh.RecalculateBounds(); g.GetComponent<MeshFilter>().sharedMesh = mesh; svOwned.Add(mesh);
            var r = g.GetComponent<MeshRenderer>(); var m = new Material(overlayMat); svOwned.Add(m); SetTex(m, Texture2D.whiteTexture); if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0); SetColor(m, c);
            r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; return r;
        }
        static void Show(Renderer l, bool on, float alpha) { if (l == null) return; l.gameObject.SetActive(on); if (on) { var c = l.sharedMaterial.GetColor("_BaseColor"); c.a = alpha; SetColor(l.sharedMaterial, c); } }

        /// <summary>1コマぶん。TK の 座標(足もとが 0、下が +)を そのまま 板の 位置に</summary>
        void UpdateSv(Actor a, int i, float now)
        {
            var s = a.sv; float ms = now * 1000f, px = PxAt(a.foot0); bool act = now < s.until;
            int mo = SvMotion.Current(s.hp, s.mhp, s.sleep, s.ill, s.defend, won, act ? s.mo : -1);
            var c = SvMotion.Frame(s.key, mo, s.mo < 0 ? 999 : (now - s.t0) * 1000f, ms, i, act, s.fwd);
            s.cx = Mathf.Lerp(s.cx, act && s.fwd ? -12 : 0, 1 - Mathf.Pow(0.7f, Time.deltaTime * 60f));
            a.h = 128 * px; a.tr.position = a.basePos = a.foot0 + a.tr.right * s.cx * px;
            // 絵
            var w = s.tex.width; var h = s.tex.height; var uv = new Rect(c.Sx / (float)w, 1 - (c.Sy + c.Size) / (float)h, c.Size / (float)w, c.Size / (float)h);
            if (c.Flip) { uv.x += uv.width; uv.width = -uv.width; }
            var mat = c.Lay ? s.grayMat : a.mat; if (a.rend.sharedMaterial != mat) a.rend.sharedMaterial = mat;
            mat.SetTextureScale("_BaseMap", uv.size); mat.SetTextureOffset("_BaseMap", uv.position); if (!c.Lay) { mat.SetTextureScale("_EmissionMap", uv.size); mat.SetTextureOffset("_EmissionMap", uv.position); }
            a.quad.localScale = new Vector3(128 * px, 128 * px, 1);
            // 横だおしは 足もとの 線の 上に 置く(TK は 支点の 取りちがえで 54px 下へ 落ち、下の 人や 窓に 隠れる)
            a.quad.localRotation = Quaternion.Euler(0, 0, c.Lay ? 90 : 0); a.quad.localPosition = c.Lay ? new Vector3(0, (64 - s.layLeft) * px, 0) : new Vector3(c.Dx * px, -(c.Top + 64) * px, 0);
            s.shadow.localPosition = new Vector3(c.Dx * px, -c.ShY * px, 0.04f); s.shadow.localScale = new Vector3(52 * px, 16 * px, 1);
            // 眠りの Z(仲間モンスターと ヴァイス だけ。人は 寝た 絵が ある)
            bool z = !float.IsNaN(c.Z); if (z && s.z == null) s.z = MakeText(a.tr, "Z", Color.white, Vector3.zero, 2f);
            if (s.z != null) { s.z.gameObject.SetActive(z); if (z) s.z.transform.localPosition = new Vector3(28 * px, -c.Z * px, -0.1f); }
            // 命令を 選んでいる 人
            bool on = i == turnActor; if (on && s.ring == null) { s.ring = Line(a.tr, 32 * px, 10 * px, 0, Mathf.PI * 2, 0, 3 * px, new Color(1, 0.84f, 0.43f)); s.arrow = MakeText(a.tr, "▼", new Color(1, 0.84f, 0.43f), Vector3.zero, 2.4f); }
            if (s.ring != null)
            {
                Show(s.ring, on, 0.6f + 0.3f * Mathf.Sin(ms / 150f)); s.ring.transform.localPosition = new Vector3(-s.cx * px, 2 * px, 0.03f);
                s.arrow.gameObject.SetActive(on); if (on) s.arrow.transform.localPosition = new Vector3(-s.cx * px, (122 - Mathf.Sin(ms / 150f) * 3) * px, -0.1f);
            }
            // 捕まった 輪・仁王立ちの 弧(battle.js 415 drawAllyMarks)
            float al = 0.55f + 0.25f * Mathf.Sin(ms / 140f); int k0 = a.actorMark; bool held = k0 == 1 || k0 == 2;
            if (held && (s.held == null || s.held[0].name != "held" + k0))
            {
                if (s.held != null) foreach (var l in s.held) Destroy(l.gameObject);
                s.held = new Renderer[5]; for (int k = 0; k < 5; k++) { var l = s.held[k] = Line(a.tr, 30 * px, 8 * px, 0, Mathf.PI * 2, (k - 2) * 0.12f, (k0 == 1 ? 2 : 7) * px, k0 == 1 ? new Color(0.925f, 0.925f, 0.94f) : new Color(0.275f, 0.08f, 0.43f)); l.name = "held" + k0; l.transform.localPosition = new Vector3(0, (30 - (k - 2) * 14) * px, -0.06f); }
            }
            if (s.held != null) foreach (var l in s.held) Show(l, held, al);
            if (k0 == 3 && s.wall == null) { s.wall = Line(a.tr, 40 * px, 40 * px, Mathf.PI * 0.6f, Mathf.PI * 1.4f, 0, 4 * px, new Color(1, 0.86f, 0.47f)); s.wall.transform.localPosition = new Vector3(-6 * px, 30 * px, -0.06f); }
            Show(s.wall, k0 == 3, al);
            a.mat.SetColor("_BaseColor", a.baseCol); a.mat.SetColor("_EmissionColor", a.flash);
        }
    }
}
