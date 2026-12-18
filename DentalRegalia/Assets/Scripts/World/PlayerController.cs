using UnityEngine;

namespace DentalRegalia.World
{
    /// <summary>
    /// プレイヤーのマス移動(TK の scene_map.js と同じ 4 方向・pass 判定・歩き 215ms / ダッシュ 125ms)。
    /// 入力は WorldGate(中身は Core の WorldInput)から読む。決定で前のマスを調べ、取消で WorldManager.CancelPressed を出す。
    /// </summary>
    [RequireComponent(typeof(WorldCharacter))]
    public class PlayerController : MonoBehaviour
    {
        public float walkDuration = 0.215f;
        public float dashDuration = 0.125f;

        public WorldCharacter Character { get; private set; }
        public Vector2Int Cell => Character.Cell;
        public Dir Facing => Character.Facing;
        /// <summary>false の間は入力を読まない(イベント演出などで止める)。</summary>
        public bool ControlEnabled = true;

        void Awake() { Character = GetComponent<WorldCharacter>(); }

        void Update()
        {
            var wm = WorldManager.Instance;
            if (wm == null || wm.Current == null) return;

            if (Character.IsMoving)
            {
                if (Character.Tick(Time.deltaTime, out float left))
                {
                    int ver = wm.MapVersion;
                    wm.OnPlayerArrived(Character.Cell.x, Character.Cell.y);
                    if (ver != wm.MapVersion) return; // 場所移動した
                    // 押しっぱなしなら止まらず次の一歩へ
                    if (CanControl(wm) && WorldGate.TryGetMove(out var d2) && TryStep(wm, d2))
                        Character.Tick(left, out _);
                }
                return;
            }

            Character.Tick(Time.deltaTime, out _);
            if (!CanControl(wm)) return;

            if (WorldGate.ConsumeConfirm()) { wm.Interact(); return; }
            if (WorldGate.ConsumeCancel()) { wm.RaiseCancel(); return; }
            if (WorldGate.TryGetMove(out var d) && !TryStep(wm, d)) Character.Face(d);
        }

        bool CanControl(WorldManager wm) => ControlEnabled && !WorldGate.Blocked && !wm.Busy;

        bool TryStep(WorldManager wm, Dir d)
        {
            Character.Face(d);
            var n = Character.Cell + DirUtil.Delta(d);
            if (wm.CanEnter(n.x, n.y, null))
            {
                Character.StepTo(d, WorldGate.Dash ? dashDuration : walkDuration);
                return true;
            }
            wm.OnPlayerBump(n.x, n.y);
            return false;
        }
    }
}
