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
            if (placeholder)
            {
                var ph = WorldAssets.PlaceholderSheet(placeholderColor);
                sheet = persistent ? builder.OwnPersistent(ph) : builder.Own(ph);
            }
            m_sheet = sheet;
            // 3x4 で割り切れない絵は 1 枚絵として扱う
            if (sheet.width % 3 == 0 && sheet.height % 4 == 0) { m_cols = 3; m_rows = 4; }
            else { m_cols = 1; m_rows = 1; }
            float fw = (float)sheet.width / m_cols / tileSize;
            float fh = (float)sheet.height / m_rows / tileSize;

            if (m_board != null) Destroy(m_board.gameObject);
            var mesh = new Mesh { name = "CharBoard" };
            if (persistent) builder.OwnPersistent(mesh); else builder.Own(mesh);
            // 足元中央を原点にした板
            mesh.vertices = new[] { new Vector3(-0.5f, 0, 0), new Vector3(-0.5f, 1, 0), new Vector3(0.5f, 1, 0), new Vector3(0.5f, 0, 0) };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            var n = builder.flatShadeBoards ? Vector3.up : Vector3.back;
            mesh.normals = new[] { n, n, n, n };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            var go = MapBuilder.MakeRenderer("Board", mesh, placeholder ? builder.CutoutMaterial(sheet, persistent) : builder.SharedCutout(sheet), ShadowCastingMode.On);
            m_board = go.transform;
            m_board.SetParent(transform, false);
            m_board.localRotation = Quaternion.Euler(-tilt, 0, 0); // 上端を奥(+Z)へ倒す
            m_board.localScale = new Vector3(fw, fh, 1);
            // 歩行シートの下の余白(feet.json、px)の分だけ板を下げ、足を地面につける
            m_footDrop = placeholder ? 0f : WorldAssets.FeetPad(sheet.name) / (float)tileSize;
            m_lift = 0f;
            ApplyBoardY();
            m_renderer = go.GetComponent<Renderer>();
            m_mpb = new MaterialPropertyBlock();
            m_lastFrame = -1;
            ApplyFrame(1);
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

        public void SetLift(float lift) { m_lift = lift; ApplyBoardY(); }

        float m_footDrop, m_lift;
        void ApplyBoardY() { if (m_board != null) { var p = m_board.localPosition; p.y = m_lift - m_footDrop; m_board.localPosition = p; } }

        /// <summary>同じマスに重なる仲間をわずかに奥へずらす(TK の隊列の描画順)。</summary>
        public void SetDepthOffset(float dz) { if (m_board != null) { var p = m_board.localPosition; p.z = dz; m_board.localPosition = p; } }

        public void SetVisible(bool on) { if (m_renderer != null) m_renderer.enabled = on; }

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
            if (m_renderer == null) return;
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
            m_renderer.SetPropertyBlock(m_mpb);
        }
    }
}
