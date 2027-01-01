using UnityEngine;
using UnityEngine.Rendering;

namespace DentalRegalia.World
{
    /// <summary>
    /// マップ上のイベント(人・扉・宝箱・ボス・結界・魔法陣・場所移動)。絵があれば WorldCharacter で表示する。
    /// 結界(barrier)と光の魔法陣(circle)は TK と同じく絵の無い光の板で描く。
    /// </summary>
    public class WorldNpc : MonoBehaviour
    {
        public MapEventData Data { get; private set; }
        public WorldCharacter Character { get; private set; }
        public Vector2Int Cell => Character != null ? Character.Cell : new Vector2Int(Data.x, Data.y);
        public Vector2Int Home { get; private set; }
        public bool Blocks => Data.block && Active;
        /// <summary>false の間は居ないものとして扱う(倒したボス・ボス前の魔法陣・消えた結界・物語で消えた人)。</summary>
        public bool Active { get; private set; } = true;
        public bool IsChest => Data.kind == "chest" || Data.sprType == "chest" || Data.hasChest;

        float m_nextWander;
        Renderer m_fx;
        MaterialPropertyBlock m_mpb;
        Color m_fxColor;
        bool m_fxGlow;
        WorldSpring m_spring;

        public void Init(MapEventData e, MapBuilder builder, Texture2D sheet, float tilt)
        {
            Data = e;
            Home = new Vector2Int(e.x, e.y);
            transform.localPosition = MapBuilder.CellFoot(e.x, e.y);
            if (!string.IsNullOrEmpty(e.sprite))
            {
                Character = gameObject.AddComponent<WorldCharacter>();
                var col = Color.HSVToRGB((e.index * 0.137f) % 1f, 0.55f, 0.85f);
                Character.Setup(builder, sheet, builder.Map != null ? builder.Map.ts : 48, tilt, col);
                Character.Place(e.x, e.y, e.dir);
                // 足元の丸い影は 人と魔物だけ(TK drawEv: person 13〜14px、mon は絵の幅 × 0.35)
                bool person = !Character.IsProp && (e.npc || e.kind == "npc" || e.sprType == "person");
                bool mon = e.sprType == "mon" || e.IsBoss;
                Character.SetFootShadow(person && !IsChest ? 13f : mon && sheet != null ? sheet.width / 3f * 0.35f : 0f, builder, builder.Map != null ? builder.Map.ts : 48);
                if (IsChest)
                {
                    Character.SetLift(6f / 48f);   // TK drawMVChest: py - 6
                    SetChestOpen(IsOpenedChest(), false);
                }
            }
            if (e.kind == "barrier" || e.sprType == "barrier") MakeFx(builder, true, new Color(150 / 255f, 60 / 255f, 220 / 255f));
            else if (WorldSpring.Is(e, builder.Map != null ? builder.Map.id : null) && (m_spring = WorldSpring.Attach(transform)) != null) { }
            else if (e.kind == "circle" || e.sprType == "glow") MakeFx(builder, false, ParseCol(e, new Color(160 / 255f, 220 / 255f, 1f)));
            m_nextWander = Time.time + Random.Range(1.4f, 3.6f);
        }

        static Color ParseCol(MapEventData e, Color def)
        {
            var spr = e.raw?.Obj("spr");
            var cs = spr?.Str("col");
            if (string.IsNullOrEmpty(cs)) return def;
            var p = cs.Split(',');
            if (p.Length >= 3 && float.TryParse(p[0], out var r) && float.TryParse(p[1], out var g) && float.TryParse(p[2], out var b)) return new Color(r / 255f, g / 255f, b / 255f);
            return def;
        }

        /// <summary>宝箱を開けた絵にする(TK: 4コマ×90ms)。</summary>
        public void SetChestOpen(bool open, bool animate)
        {
            if (Character == null) return;
            if (!open) { Character.Face(Dir.Down); return; }
            if (!animate || !isActiveAndEnabled) { Character.Face(Dir.Up); return; }
            StartCoroutine(OpenAnim());
        }

        System.Collections.IEnumerator OpenAnim()
        {
            // 宝箱のシートは 行 = 開くコマ(0 閉 → 3 開)。WorldCharacter の行 = 向き(下・左・右・上)と同じ並び
            for (int f = 0; f < 4; f++) { Character.Face((Dir)f); yield return new WaitForSeconds(0.09f); }
        }

        public bool IsOpenedChest()
        {
            var st = GameFlow.State;
            return Data.hasChest && !string.IsNullOrEmpty(Data.chestKey) && st.openedChests != null && st.openedChests.Contains(Data.chestKey);
        }

        WorldMark m_mark;
        /// <summary>頭の上のしるし(StoryDirector.EventMark)。null で消す。</summary>
        public void SetMark(string mark, MapBuilder builder)
        {
            if (m_mark == null) { if (!WorldMark.Supported(mark)) return; m_mark = gameObject.AddComponent<WorldMark>(); }
            m_mark.Set(mark, builder);
            m_mark.SetVisible(Active);
        }

        public void SetActive(bool on)
        {
            Active = on;
            if (m_mark != null) m_mark.SetVisible(on);
            if (Character != null) Character.SetVisible(on);
            if (m_fx != null) m_fx.enabled = on;
            if (m_spring != null) m_spring.gameObject.SetActive(on);
        }

        public void FaceToward(Dir playerFacing)
        {
            if (Character != null && !Data.fixDir && (Data.npc || Data.kind == "npc")) Character.Face(DirUtil.Opposite(playerFacing));
        }

        // ---------------- 光の板(結界・魔法陣) ----------------
        void MakeFx(MapBuilder builder, bool barrier, Color col)
        {
            var mat = WorldAssets.EffectMaterial;
            if (mat == null) return;
            m_fxGlow = !barrier;
            m_fxColor = col;
            var mesh = builder.Own(new Mesh { name = barrier ? "Barrier" : "Glow" });
            if (barrier)
            {
                // TK: マスの幅で、足元から 1.4 マスほどの高さの紫の帳
                mesh.vertices = new[] { new Vector3(-0.46f, 0, 0), new Vector3(-0.46f, 1.4f, 0), new Vector3(0.46f, 1.4f, 0), new Vector3(0.46f, 0, 0) };
                mesh.uv = new[] { new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f) };
            }
            else
            {
                const float r = 0.55f;
                mesh.vertices = new[] { new Vector3(-r, 0.02f, 0.5f + r), new Vector3(r, 0.02f, 0.5f + r), new Vector3(r, 0.02f, 0.5f - r), new Vector3(-r, 0.02f, 0.5f - r) };
                mesh.uv = new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0) };
            }
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            var go = MapBuilder.MakeRenderer(barrier ? "BarrierFx" : "GlowFx", mesh, mat, ShadowCastingMode.Off);
            go.transform.SetParent(transform, false);
            m_fx = go.GetComponent<Renderer>();
            m_fx.receiveShadows = false;
            m_mpb = new MaterialPropertyBlock();
            UpdateFx();
        }

        void UpdateFx()
        {
            if (m_fx == null || !m_fx.enabled) return;
            float now = Time.time * 1000f;
            float a = m_fxGlow ? 0.55f + Mathf.Sin(now / 250f) * 0.3f : 0.45f + Mathf.Sin(now / 300f) * 0.15f;
            var c = m_fxColor; c.a = Mathf.Clamp01(a);
            m_mpb.SetColor("_BaseColor", c);
            m_mpb.SetColor("_Color", c);
            m_fx.SetPropertyBlock(m_mpb);
            if (m_fxGlow) { float s = 1f + Mathf.Sin(now / 300f) * 0.08f; m_fx.transform.localScale = new Vector3(s, 1f, s); }
        }

        void Update()
        {
            UpdateFx();
            if (Character == null) return;
            Character.Tick(Time.deltaTime, out _);
            // TK と同じ: wander の人は 1.4〜3.6 秒ごとに家から ±range(既定 2)マスの範囲を歩く
            if (!Data.wander || !Active || Character.IsMoving || WorldGate.Blocked) return;
            if (Time.time < m_nextWander) return;
            m_nextWander = Time.time + Random.Range(1.4f, 3.6f);
            var wm = WorldManager.Instance;
            if (wm == null || wm.Busy) return;
            var d = (Dir)Random.Range(0, 4);
            var n = Character.Cell + DirUtil.Delta(d);
            int r = Data.wanderRange;
            if (Mathf.Abs(n.x - Home.x) <= r && Mathf.Abs(n.y - Home.y) <= r && wm.CanEnter(n.x, n.y, this) && !WorldManager.ByDoor(wm.Current, n.x, n.y))
                Character.StepTo(d, 0.32f);
            else Character.Face(d);
        }
    }
}
