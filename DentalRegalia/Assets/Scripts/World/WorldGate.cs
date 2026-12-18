using UnityEngine;
using UnityEngine.InputSystem;

namespace DentalRegalia.World
{
    /// <summary>
    /// マップ側の入力の読み口。キーボード/パッド/仮想パッドの合成は Core の <c>WorldInput</c>(グローバル)が行い、
    /// ここではそれを 4 方向の Dir に直し、会話中などに止める仕組み(Push/PopBlock)を足す。
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class WorldGate
    {
        /// <summary>0 より大きい間はマップ側が入力を読まない。会話窓やメニューが Push/Pop する。</summary>
        public static int BlockCount { get; private set; }

        public static void PushBlock() { BlockCount++; }

        public static void PopBlock()
        {
            BlockCount = Mathf.Max(0, BlockCount - 1);
            // 閉じる時の決定キーで再び話しかけないよう、2 フレーム読まない
            s_resumeFrame = Time.frameCount + 2;
        }

        public static bool Blocked => BlockCount > 0 || Time.frameCount < s_resumeFrame;

        /// <summary>今押されている方向(Core の WorldInput.Move: 上=+y)。</summary>
        public static bool TryGetMove(out Dir dir)
        {
            var m = global::WorldInput.Move;
            dir = Dir.Down;
            if (m == Vector2Int.zero) return false;
            if (m.x != 0) dir = m.x > 0 ? Dir.Right : Dir.Left;
            else dir = m.y > 0 ? Dir.Up : Dir.Down;
            return true;
        }

        /// <summary>ダッシュ(Shift / パッド X)。仮想パッドからは VirtualDash を立てる。</summary>
        public static bool Dash
        {
            get
            {
                if (VirtualDash) return true;
                var kb = Keyboard.current;
                if (kb != null && kb.shiftKey.isPressed) return true;
                var gp = Gamepad.current;
                return gp != null && gp.buttonWest.isPressed;
            }
        }

        public static bool VirtualDash;

        /// <summary>決定がこのフレームで押されたら true(使い切る)。</summary>
        public static bool ConsumeConfirm()
        {
            if (!global::WorldInput.ConfirmDown) return false;
            global::WorldInput.Consume();
            return true;
        }

        /// <summary>取消がこのフレームで押されたら true(使い切る)。</summary>
        public static bool ConsumeCancel()
        {
            if (!global::WorldInput.CancelDown) return false;
            global::WorldInput.Consume();
            return true;
        }

        static int s_resumeFrame;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { BlockCount = 0; s_resumeFrame = 0; VirtualDash = false; }
    }
}
