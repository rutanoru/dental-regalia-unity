using UnityEngine;
using UnityEngine.Rendering;

namespace DentalRegalia.World
{
    /// <summary>
    /// 歩行シート(3列×4行: 下・左・右・上)を立て板で表示し、マス単位で動く人物。プレイヤーと NPC の共通部品。
    /// </summary>
    public class WorldCharacter : MonoBehaviour
    {
        public Vector2Int Cell { get; private set; }
        public Dir Facing { get; private set; } = Dir.Down;
        public bool IsMoving => m_moving;
        /// <summary>移動先も含めて塞いでいるマス(移動中は行き先)。</summary>
        public Vector2Int OccupiedCell => Cell;

        Texture2D m_sheet;
        /// <summary>歩行シートが 読めたか(無ければ 代用の 人形)。</summary>
        public bool HasSheet => m_sheet != null;
        int m_cols = 3, m_rows = 4;
        Transform m_board;
        Renderer m_renderer;
        MaterialPropertyBlock m_mpb;
        bool m_moving;
        Vector3 m_from, m_to;
        float m_t, m_dur;
        float m_animClock;
        int m_lastFrame = -1;
        static readonly int[] Pattern = { 0, 1, 2, 1 };
        static readonly int BaseMapST = Shader.PropertyToID("_BaseMap_ST");

        /// <summary>見た目を作る。sheet が null なら代用の人形。</summary>
        public void Setup(MapBuilder builder, Texture2D sheet, int tileSize, float tilt, Color placeholderColor, bool persistent = false)
        {
            bool placeholder = sheet == null;
            m_persistentOwn = persistent;
            if (placeholder)
            {
                var ph = WorldAssets.PlaceholderSheet(placeholderColor);
                sheet = persistent ? builder.OwnPersistent(ph) : builder.Own(ph);
            }
            m_sheet = sheet;
            // 小道具(扉・炎・灯 など)は 自分の コマ割り。ほかは 3x4、割り切れない絵は 1 枚絵として扱う
            m_prop = placeholder ? null : WorldAssets.PropOf(sheet.name); m_propT0 = Time.time; m_propFrame = -1;
            if (m_prop != null) { m_cols = m_prop.cols; m_rows = m_prop.rows; }
            else if (sheet.width % 3 == 0 && sheet.height % 4 == 0) { m_cols = 3; m_rows = 4; }
            else { m_cols = 1; m_rows = 1; }
            float fw = (float)sheet.width / m_cols / tileSize;
            float fh = (float)sheet.height / m_rows / tileSize;

            if (m_board != null) { m_board.gameObject.SetActive(false); if (Application.isPlaying) Destroy(m_board.gameObject); else DestroyImmediate(m_board.gameObject); }
            var mesh = new Mesh { name = "CharBoard" };
            if (persistent) builder.OwnPersistent(mesh); else builder.Own(mesh);
            // 足元中央を原点にした板
            mesh.vertices = new[] { new Vector3(-0.5f, 0, 0), new Vector3(-0.5f, 1, 0), new Vector3(0.5f, 1, 0), new Vector3(0.5f, 0, 0) };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            var n = builder.flatShadeBoards ? Vector3.up : Vector3.back;
            mesh.normals = new[] { n, n, n, n };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            var go = MapBuilder.MakeRenderer("Board", mesh, placeholder ? builder.CutoutMaterial(sheet, persistent) : m_prop != null && m_prop.fx ? PropFxMaterial(builder, sheet) : builder.SharedCutout(sheet),
                m_prop != null && m_prop.fx ? ShadowCastingMode.Off : ShadowCastingMode.On);
            m_board = go.transform;
            m_board.SetParent(transform, false);
            m_board.localRotation = Quaternion.Euler(tilt, 0, 0); // 上端を奥(+Z)へ倒す(家や木の板と同じ向き。Unity は x の正の回転で 上が +Z へ)
            m_board.localScale = new Vector3(fw, fh, 1);
            // 歩行シートの下の余白(feet.json、px)の分だけ板を下げ、足を地面につける
            m_footDrop = m_prop != null ? m_prop.dy / tileSize : placeholder ? 0f : WorldAssets.FeetPad(sheet.name) / (float)tileSize;
            m_lift = 0f;
            ApplyBoardY();
            if (m_prop != null) { var bp = m_board.localPosition; bp.x = m_prop.dx / tileSize; bp.z = m_prop.fx ? -0.02f : 0f; m_board.localPosition = bp; }
            m_renderer = go.GetComponent<Renderer>();
            if (m_renderer.sharedMaterial != null && m_renderer.sharedMaterial.HasProperty("_DRStencil")) m_renderer.sharedMaterial.SetFloat("_DRStencil", 4f);
            m_mpb = new MaterialPropertyBlock();
            m_lastFrame = -1;
            ApplyFrame(1);
            SetFootShadow(m_prop != null ? 0f : m_footPx > 0f ? m_footPx : 14f, builder, tileSize);
            if (!m_visible) SetVisible(false);   // 絵の 差しかえ(TK の e.spr = …)でも 隠れたまま
        }
        public Texture2D Sheet => m_sheet;

        // ---------------- 小道具(TK の spr.type 's2…')----------------
        WorldAssets.Prop m_prop; float m_propT0; int m_propFrame = -1; float m_propOpen = -1f;
        public bool IsProp => m_prop != null;
        /// <summary>開き具合 0〜1(白い扉。TK s.open)。</summary>
        public float PropOpen { get => Mathf.Max(0f, m_propOpen); set => m_propOpen = Mathf.Clamp01(value); }

        static Material PropFxMaterial(MapBuilder builder, Texture2D sheet)
        {
            if (WorldAssets.EffectMaterial == null) return builder.SharedCutout(sheet);
            var m = builder.Own(new Material(WorldAssets.EffectMaterial) { name = "Prop_" + sheet.name, renderQueue = 3005, mainTexture = sheet });
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", sheet);
            return m;
        }

        /// <summary>コマ番号: 始めの loop 枚は 1 度だけ、その後はくり返す(ms = 0 なら動かない。扉は開き具合)。</summary>
        public static int PropFrameAt(WorldAssets.Prop p, float sec, float open)
        {
            if (p.n <= 1) return 0;
            if (p.ms <= 0) return Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(0f, open) * (p.n - 1)), 0, p.n - 1);
            int i = Mathf.Max(0, (int)(sec * 1000f / p.ms));
            return i < p.n ? i : p.loop + (i - p.loop) % (p.n - p.loop);
        }

        void LateUpdate() { if (m_prop != null) ApplyPropFrame(); }

        void ApplyPropFrame()
        {
            if (m_renderer == null || m_mpb == null) return;
            // 同じ炎が並んでも そろって ゆれないように、升で ずらす(TK は e.x)
            // 湧きあがる 物は 出始めを そろえ、その後の ゆれの 速さを 升ごとに 変えて 少しずつ ばらす
            float t = Time.time - m_propT0;
            if (m_prop.loop == 0) t += (Cell.x * 3 % 7) * 0.11f;
            else { float t1 = m_prop.loop * m_prop.ms / 1000f; if (t > t1) t = t1 + (t - t1) * (0.8f + 0.06f * (((Cell.x * 3 + Cell.y * 5) % 7 + 7) % 7)); }
            int f = PropFrameAt(m_prop, t, m_propOpen);
            if (f == m_propFrame) return;
            m_propFrame = f;
            float sx = 1f / m_cols, sy = 1f / m_rows;
            var st = new Vector4(sx, sy, f % m_cols * sx, (m_rows - 1 - f / m_cols) * sy);
            if (m_prop.fx)
            {
                // 光の材質(URP の Particles/Unlit)は _BaseMap_ST を見ないので、板の UV を直に変える
                var mf = m_board != null ? m_board.GetComponent<MeshFilter>() : null;
                if (mf != null && mf.sharedMesh != null) mf.sharedMesh.uv = new[] { new Vector2(st.z, st.w), new Vector2(st.z, st.w + sy), new Vector2(st.z + sx, st.w + sy), new Vector2(st.z + sx, st.w) };
                st = new Vector4(1f, 1f, 0f, 0f);
            }
            m_renderer.GetPropertyBlock(m_mpb);
            m_mpb.SetVector(BaseMapST, st); m_mpb.SetVector("_MainTex_ST", st);
            WriteFx();
            m_renderer.SetPropertyBlock(m_mpb);
        }

        /// <summary>板の高さのずらし(マス単位。宝箱の絵を TK と同じく 6px 上げる等)。</summary>
        /// <summary>手前の物に隠れた部分を薄い影絵で重ねる(主人公用。同じ板に 2 つ目のマテリアルとして足す)。</summary>
        public void EnableSilhouette(MapBuilder builder, Material template)
        {
            if (m_renderer == null || template == null || m_sheet == null) return;
            var m = builder.OwnPersistent(new Material(template) { name = "Silhouette_" + m_sheet.name });
            m.mainTexture = m_sheet;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", m_sheet);
            var mats = m_renderer.sharedMaterials;
            m_renderer.sharedMaterials = new[] { mats[0], m };
        }

        Material m_overMat, m_overBase;
        /// <summary>画面の 色味(WorldScreenFx の 板)より 後に 描く(白い 闇の 中でも 薄れない)。0 で 元へ。</summary>
        public void SetOverTint(int queue)
        {
            if (m_renderer == null) return;
            var mats = m_renderer.sharedMaterials; if (mats.Length == 0) return;
            if (queue <= 0)
            {
                if (m_overMat != null && mats[0] == m_overMat) { mats[0] = m_overBase; m_renderer.sharedMaterials = mats; }
                if (m_overMat != null) { Destroy(m_overMat); m_overMat = null; m_overBase = null; }
                return;
            }
            if (m_overMat != null && mats[0] == m_overMat) return;
            if (m_overMat != null) Destroy(m_overMat);
            m_overBase = mats[0]; m_overMat = new Material(m_overBase) { name = "OverTint", renderQueue = queue };
            mats[0] = m_overMat; m_renderer.sharedMaterials = mats;
        }
        public bool Visible => m_visible;

        public void SetLift(float lift) { m_lift = lift; ApplyBoardY(); }

        float m_footDrop, m_lift;
        void ApplyBoardY() { if (m_board != null) { var p = m_board.localPosition; p.y = m_lift - m_footDrop; m_board.localPosition = p; } }

        /// <summary>同じマスに重なる仲間をわずかに奥へずらす(TK の隊列の描画順)。</summary>
        public void SetDepthOffset(float dz) { if (m_board != null) { var p = m_board.localPosition; p.z = dz; m_board.localPosition = p; } }

        public void SetVisible(bool on) { if (m_renderer != null) m_renderer.enabled = on; m_visible = on; if (m_footShadow != null) m_footShadow.enabled = on && m_footPx > 0f && m_alpha > 0.5f; }
        bool m_visible = true, m_persistentOwn;

        /// <summary>頭の上(絵の枠の上端の中央。板の傾きと足元の余白を入れた、この物の原点からの位置)。</summary>
        public Vector3 HeadTopLocal => m_board == null ? new Vector3(0f, 1f, 0f) : m_board.localPosition + m_board.localRotation * new Vector3(0f, m_board.localScale.y, 0f);
        /// <summary>見えている人物の高さ(マス。枠の高さ − 足元の余白)。</summary>
        public float FigureHeight => m_board == null ? 1f : Mathf.Max(0.3f, m_board.localScale.y - m_footDrop);

        // ---------------- 足元の丸い影(TK scene_map.js drawShadow: 黒 0.28、横の半径 w px、縦 w*0.32) ----------------
        /// <summary>足元の影の濃さ(TK と同じ)。</summary>
        public const float FootShadowAlpha = 0.28f;
        /// <summary>TK の画面は真上から(地面の縦横が同じ)。こちらはカメラが 40° なので、地面の奥行きを 1/sin(40°) 倍して 画面での形を合わせる。</summary>
        public const float FootShadowDepthScale = 0.32f / 0.6428f;
        static Material s_footMat;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetFootStatics() { s_footMat = null; }
        Renderer m_footShadow;
        float m_footPx;
        /// <summary>足元の影の横の半径(TK の px。主人公 18、町の人 13、仲間 15)。0 で消す。</summary>
        public float FootShadowPx => m_footPx;
        public Renderer FootShadow => m_footShadow;

        public void SetFootShadow(float radiusPx, MapBuilder builder, int tileSize = 48)
        {
            m_footPx = radiusPx;
            if (radiusPx <= 0f) { if (m_footShadow != null) m_footShadow.enabled = false; return; }
            var mat = FootMaterial();
            if (mat == null) return;
            if (m_footShadow == null)
            {
                var mesh = new Mesh { name = "FootShadow" };
                if (builder != null) { if (m_persistentOwn) builder.OwnPersistent(mesh); else builder.Own(mesh); }
                mesh.vertices = new[] { new Vector3(-1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 0, -1) };
                mesh.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
                mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                mesh.RecalculateBounds();
                var go = MapBuilder.MakeRenderer("FootShadow", mesh, mat, ShadowCastingMode.Off);
                go.transform.SetParent(transform, false);
                m_footShadow = go.GetComponent<Renderer>();
                m_footShadow.receiveShadows = false;
            }
            float rx = radiusPx / Mathf.Max(1, tileSize);
            // 中心は足元(この物の原点 = 足の下端)。地面のすぐ上(y 0.012)に置き、地面と重ならないように
            m_footShadow.transform.localPosition = new Vector3(0f, 0.012f, 0f);
            m_footShadow.transform.localScale = new Vector3(rx, 1f, rx * FootShadowDepthScale);
            m_footShadow.enabled = m_visible;
        }

        static Material FootMaterial()
        {
            if (s_footMat != null) return s_footMat;
            if (WorldAssets.EffectMaterial == null) return null;
            const int N = 32;
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01((1f - d) * N * 0.5f);   // 縁だけ 1 点ぶん なめらかに
                    px[y * N + x] = new Color32(0, 0, 0, (byte)(a * 255));
                }
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "FootShadow", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px); tex.Apply(false, true);
            s_footMat = new Material(WorldAssets.EffectMaterial) { name = "FootShadow", renderQueue = 2995 };
            s_footMat.mainTexture = tex;
            if (s_footMat.HasProperty("_BaseMap")) s_footMat.SetTexture("_BaseMap", tex);
            var c = new Color(0f, 0f, 0f, FootShadowAlpha);
            if (s_footMat.HasProperty("_BaseColor")) s_footMat.SetColor("_BaseColor", c);
            if (s_footMat.HasProperty("_Color")) s_footMat.SetColor("_Color", c);
            return s_footMat;
        }

        public void Place(int x, int y, Dir dir)
        {
            m_moving = false;
            Cell = new Vector2Int(x, y);
            Facing = dir;
            transform.localPosition = MapBuilder.CellFoot(x, y);
            m_lastFrame = -1;
            ApplyFrame(1);
        }

        public void Face(Dir d)
        {
            if (Facing == d) return;
            Facing = d;
            m_lastFrame = -1;
            ApplyFrame(m_moving ? Pattern[(int)(m_animClock / 0.15f) % 4] : 1);
        }

        /// <summary>1マス動き始める(通行判定は呼ぶ側)。Cell は即座に行き先になる。</summary>
        public void StepTo(Dir d, float duration)
        {
            Facing = d;
            var dv = DirUtil.Delta(d);
            m_from = transform.localPosition;
            Cell += dv;
            m_to = MapBuilder.CellFoot(Cell.x, Cell.y);
            m_t = 0f;
            m_dur = Mathf.Max(0.01f, duration);
            m_moving = true;
        }

        /// <summary>隣(または同じ)マスへ動く(隊列の仲間用。通行判定はしない)。</summary>
        public void MoveToCell(Vector2Int c, float duration)
        {
            if (c == Cell) return;
            var d = c - Cell;
            Facing = DirUtil.FromDelta(d.x, d.y);
            m_from = transform.localPosition;
            Cell = c;
            m_to = MapBuilder.CellFoot(c.x, c.y);
            m_t = 0f;
            m_dur = Mathf.Max(0.01f, duration);
            m_moving = true;
        }

        /// <summary>移動を進める。到着した瞬間に true。余った時間を leftover に返す(連続歩行用)。</summary>
        public bool Tick(float dt, out float leftover)
        {
            leftover = 0f;
            bool arrived = false;
            if (m_moving)
            {
                m_t += dt;
                m_animClock += dt;
                float k = Mathf.Clamp01(m_t / m_dur);
                transform.localPosition = Vector3.Lerp(m_from, m_to, k);
                if (m_t >= m_dur)
                {
                    leftover = m_t - m_dur;
                    m_moving = false;
                    arrived = true;
                }
            }
            ApplyFrame(m_moving || arrived ? Pattern[(int)(m_animClock / 0.15f) % 4] : 1);
            return arrived;
        }

        /// <summary>止まっている時の絵へ戻す(連続歩行で次の一歩が無かった時)。</summary>
        public void Idle()
        {
            if (!m_moving) { m_animClock = 0f; ApplyFrame(1); }
        }

        void ApplyFrame(int col)
        {
            if (m_renderer == null || m_mpb == null) return;   // Setup 前
            if (m_prop != null) { ApplyPropFrame(); return; }
            int row = m_rows == 4 ? (int)Facing : 0;
            if (m_cols == 1) col = 0;
            int key = row * 4 + col;
            if (key == m_lastFrame) return;
            m_lastFrame = key;
            float sx = 1f / m_cols, sy = 1f / m_rows;
            // 行 0(下向き)は絵の一番上 = UV の上
            var st = new Vector4(sx, sy, col * sx, (m_rows - 1 - row) * sy);
            m_renderer.GetPropertyBlock(m_mpb);
            m_mpb.SetVector(BaseMapST, st);
            m_mpb.SetVector("_MainTex_ST", st);
            WriteFx();
            m_renderer.SetPropertyBlock(m_mpb);
        }

        // ---------------- 透け(TK の globalAlpha)と 透かし窓の 除外 ----------------
        static readonly int NoRevealId = Shader.PropertyToID("_DRNoReveal"), FadeId = Shader.PropertyToID("_DRFade");
        float m_alpha = 1f;
        /// <summary>見えの 濃さ(TK の a。1 = そのまま、0 = 消える)。ディザで 抜く(WebGL でも 同じ シェーダの まま)。</summary>
        public float Alpha => m_alpha;
        public void SetAlpha(float a)
        {
            a = Mathf.Clamp01(a);
            if (Mathf.Approximately(a, m_alpha)) return;
            m_alpha = a;
            if (m_renderer == null || m_mpb == null) return;
            m_renderer.GetPropertyBlock(m_mpb); WriteFx(); m_renderer.SetPropertyBlock(m_mpb);
            if (m_footShadow != null) m_footShadow.enabled = m_visible && m_footPx > 0f && a > 0.5f;
        }
        void WriteFx()
        {
            // 人物は 透かし窓(主人公の 前の 壁を 抜く 網目)の 対象外: 主人公の 前に 立つ 人が 網目に ならないように
            m_mpb.SetFloat(NoRevealId, 1f);
            m_mpb.SetFloat(FadeId, 1f - m_alpha);
            if (m_prop != null && m_prop.fx) { var c = new Color(1f, 1f, 1f, m_alpha); m_mpb.SetColor("_BaseColor", c); m_mpb.SetColor("_Color", c); }
        }
    }
}
