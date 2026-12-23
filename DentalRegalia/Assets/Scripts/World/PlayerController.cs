using UnityEngine;

namespace DentalRegalia.World
{
    /// <summary>
    /// プレイヤーのマス移動(TK の scene_map.js と同じ 4 方向・pass 判定・歩き 215ms / ダッシュ 125ms)。
    /// ダッシュは TK と同じく OPT.dash(常時ダッシュ、既定 ON)なら Shift/パッド X で歩きに、OFF なら押す間だけダッシュ。
    /// 入力は WorldGate(中身は Core の WorldInput)から読む。決定で前のマスを調べ、取消でメニュー。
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
        /// <summary>確認用: スクリプトから1歩ずつ歩かせる(押しっぱなしの代わり)。</summary>
        public Dir? ScriptedMove { get; set; }
        /// <summary>確認用: ScriptedMove を 1 歩ぶんだけ使う(1コマが長くても 曲がり角を 通りすぎない)。</summary>
        public bool ScriptedOnce { get; set; }

        void Awake() { Character = GetComponent<WorldCharacter>(); }

        float StepDuration
        {
            get
            {
                bool always = GameOptions.Data == null || GameOptions.Data.dash;
                bool dash = always ? !WorldGate.Dash : WorldGate.Dash;
                return dash ? dashDuration : walkDuration;
            }
        }

        void Update()
        {
            var wm = WorldManager.Instance;
            if (wm == null || wm.Current == null) return;

            if (Character.IsMoving)
            {
                // 1コマが長いと、続けて踏んだ次の一歩まで同じコマで終わる。着いた処理(階段・仕掛け・遭遇)は1歩ごとに必ず行う
                float dt = Time.deltaTime;
                for (int guard = 0; guard < 16 && Character.Tick(dt, out float left); guard++)
                {
                    int ver = wm.MapVersion;
                    wm.OnPlayerArrived(Character.Cell.x, Character.Cell.y);
                    if (ver != wm.MapVersion) return; // 場所移動した
                    // 押しっぱなしなら止まらず次の一歩へ
                    if (!CanControl(wm) || !TryGetMove(out var d2) || !TryStep(wm, d2)) break;
                    dt = left;
                }
                return;
            }

            Character.Tick(Time.deltaTime, out _);
            if (!CanControl(wm)) return;

            if (WorldGate.ConsumeConfirm()) { wm.Interact(); return; }
            if (WorldGate.ConsumeCancel()) { wm.RaiseCancel(); return; }
            if (TryGetMove(out var d) && !TryStep(wm, d)) Character.Face(d);
        }

        bool TryGetMove(out Dir d)
        {
            if (ScriptedMove.HasValue) { d = ScriptedMove.Value; if (ScriptedOnce) ScriptedMove = null; return true; }
            if (ScriptedOnce) { d = Dir.Down; return false; }
            return WorldGate.TryGetMove(out d);
        }

        bool CanControl(WorldManager wm) => ControlEnabled && !WorldGate.Blocked && !wm.Busy;

        bool TryStep(WorldManager wm, Dir d)
        {
            Character.Face(d);
            var n = Character.Cell + DirUtil.Delta(d);
            if (wm.CheckStoryBlock(n.x, n.y)) return false;
            if (wm.CanEnter(n.x, n.y, null))
            {
                var from = Character.Cell;
                float dur = StepDuration;
                Character.StepTo(d, dur);
                wm.OnPlayerStepStart(from, dur);
                return true;
            }
            wm.OnPlayerBump(n.x, n.y);
            return false;
        }
    }
}
