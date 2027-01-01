// 戦闘アニメ(TK playAnim / drawAnims)。192px の コマを 1コマ 50ms で 出し、色を 足す(canvas の lighter)。
// 絵は 出番の 前に 1枚ずつ 読み(1ターンの 出来事は 先に わかる)、Keep 枚を こえたら 古い 物から 放す。舞台が 消える ときに 全部 放す。
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DentalRegalia.Battle
{
    public partial class BattleStage
    {
        const int Keep = 10;
        sealed class AnimTex { public Texture2D tex; public int seq, use; }
        readonly Dictionary<string, AnimTex> animTex = new Dictionary<string, AnimTex>();
        int animSeq; Coroutine animLoad;
        /// <summary>いま 持っている 枚数(試験・計測 用)</summary>
        public int AnimsHeld => animTex.Count;

        /// <summary>これから 出る 絵を 1コマに 1枚ずつ 読んで おく</summary>
        public void PrepareAnims(List<BattleEvent> evs)
        {
            List<string> L = null;
            foreach (var e in evs) if (e.Kind == BattleEventKind.Anim && e.Text != null && !animTex.ContainsKey(e.Text)) { L ??= new List<string>(); if (!L.Contains(e.Text) && L.Count < Keep - 2) L.Add(e.Text); }
            if (L == null) return;
            if (animLoad != null) StopCoroutine(animLoad); animLoad = StartCoroutine(LoadCo(L));
        }
        IEnumerator LoadCo(List<string> L) { foreach (var n in L) { GetAnim(n); yield return null; } animLoad = null; }

        Texture2D GetAnim(string n)
        {
            if (animTex.TryGetValue(n, out var a)) { a.seq = ++animSeq; return a.tex; }
            if (!BattleAnims.N.ContainsKey(n)) return null;
            var ta = Resources.Load<TextAsset>("TK/rtp/anim/" + n); Texture2D t = null;
            if (ta != null)
            {
                // 絵は 足す 量に 直して ある(Tools/export/pack_anims.py)ので、色空間の 変換を しない
                t = new Texture2D(2, 2, TextureFormat.RGB24, false, true) { name = "anim_" + n }; if (!ImageConversion.LoadImage(t, ta.bytes, true)) { Destroy(t); t = null; }
                Resources.UnloadAsset(ta);
                if (t != null) { t.wrapMode = TextureWrapMode.Clamp; t.filterMode = FilterMode.Bilinear; }
            }
            while (animTex.Count >= Keep)
            {
                string old = null; foreach (var kv in animTex) if (kv.Value.use == 0 && (old == null || kv.Value.seq < animTex[old].seq)) old = kv.Key;
                if (old == null) break; if (animTex[old].tex != null) Destroy(animTex[old].tex); animTex.Remove(old);
            }
            animTex[n] = new AnimTex { tex = t, seq = ++animSeq }; return t;   // 無い 絵も 覚えて 探しなおさない
        }
        void FreeAnims() { foreach (var a in animTex.Values) if (a.tex != null) Destroy(a.tex); animTex.Clear(); }

        /// <summary>敵の まん中に 出す。絵が 無ければ false</summary>
        public bool PlayAnim(string n, Enemy e, float scale)
        {
            if (n == null || e == null || !enemies.TryGetValue(e, out var a)) return false;
            // 敵の 絵の 1px と 同じ 縮み(h0 は 絵の px × EnemyPx)
            var b = a.part && enemies.TryGetValue(e.Part, out var body) ? body : a;   // 首は 体と 同じ 縮み
            float px = EnemyPx * ((a.part ? e.Part.Boss : e.Boss) ? 1.1f : 1) * (b.part || b.h0 <= 0 ? 1 : b.h / b.h0);
            return Show(n, a.part ? a.quad.position : a.tr.position + Vector3.up * a.h * 0.5f, px * scale, 0.7f);
        }
        /// <summary>味方に 出す(TK の 足もとは p.y+64、絵の 中心は p.y+20 = 足もとの 44px 上。味方の 絵の 後ろに 描く)</summary>
        public bool PlayAnim(string n, int i, float scale)
        {
            if (n == null || i < 0 || i >= party.Count) return false;
            float px = PxOf(party[i]); return Show(n, party[i].tr.position + Cam.transform.up * 44 * px, px * scale, -0.15f);
        }
        /// <param name="near">カメラへ 寄せる 長さ。見かけの 位置と 大きさは 変えない</param>
        bool Show(string n, Vector3 at, float px, float near)
        {
            var t = GetAnim(n); if (t == null) return false;
            var c = Cam.transform.position; float d = Vector3.Distance(at, c), k = 1 - near / Mathf.Max(0.5f, d);
            StartCoroutine(AnimCo(n, t, c + (at - c) * k, BattleAnims.Cell * px * k)); return true;
        }
        IEnumerator AnimCo(string n, Texture2D tex, Vector3 at, float size)
        {
            var hold = animTex[n]; hold.use++;
            var q = Billboard("Anim_" + n, Color.white, size); var m = q.GetComponent<Renderer>().material; SetTex(m, tex);
            m.SetFloat("_SrcBlend", (float)BlendMode.One); m.SetFloat("_DstBlend", (float)BlendMode.One); m.SetFloat("_SrcBlendAlpha", (float)BlendMode.Zero); m.SetFloat("_DstBlendAlpha", (float)BlendMode.One); m.renderQueue = (int)RenderQueue.Transparent + 20;
            q.transform.position = at; q.transform.rotation = Cam.transform.rotation;
            int cnt = BattleAnims.N[n], C = BattleAnims.Cols, rows = Mathf.Max(1, tex.height / BattleAnims.Cell); float cw = (float)BattleAnims.Cell / tex.width, ix = 0.5f / tex.width, iy = 0.5f / tex.height;
            m.SetTextureScale("_BaseMap", new Vector2(cw - ix * 2, 1f / rows - iy * 2));
            float t0 = Time.time;
            for (int f; (f = (int)((Time.time - t0) * 1000 / BattleAnims.FrameMs)) < cnt;) { m.SetTextureOffset("_BaseMap", new Vector2(f % C * cw + ix, 1f - (f / C + 1f) / rows + iy)); yield return null; }
            Destroy(m); Destroy(q); hold.use--;
        }
    }
}
