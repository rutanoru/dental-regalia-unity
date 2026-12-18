using UnityEngine;

namespace DentalRegalia.World
{
    /// <summary>マップ上のイベント(人・扉・宝箱・場所移動)。絵があれば WorldCharacter で表示する。</summary>
    public class WorldNpc : MonoBehaviour
    {
        public MapEventData Data { get; private set; }
        public WorldCharacter Character { get; private set; }
        public Vector2Int Cell => Character != null ? Character.Cell : new Vector2Int(Data.x, Data.y);
        public Vector2Int Home { get; private set; }
        public bool Blocks => Data.block;

        float m_nextWander;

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
            }
            m_nextWander = Time.time + Random.Range(1.4f, 3.6f);
        }

        public void FaceToward(Dir playerFacing)
        {
            if (Character != null && !Data.fixDir && (Data.npc || Data.kind == "npc")) Character.Face(DirUtil.Opposite(playerFacing));
        }

        void Update()
        {
            if (Character == null) return;
            Character.Tick(Time.deltaTime, out _);
            // TK と同じ: wander の人は 1.4〜3.6 秒ごとに家から ±range(既定 2)マスの範囲を歩く
            if (!Data.wander || Character.IsMoving || WorldGate.Blocked) return;
            if (Time.time < m_nextWander) return;
            m_nextWander = Time.time + Random.Range(1.4f, 3.6f);
            var wm = WorldManager.Instance;
            if (wm == null) return;
            var d = (Dir)Random.Range(0, 4);
            var n = Character.Cell + DirUtil.Delta(d);
            int r = Data.wanderRange;
            if (Mathf.Abs(n.x - Home.x) <= r && Mathf.Abs(n.y - Home.y) <= r && wm.CanEnter(n.x, n.y, this))
                Character.StepTo(d, 0.32f);
            else Character.Face(d);
        }
    }
}
