using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 入力の共通口。キーボード(新 Input System)・ゲームパッド・タッチ用仮想パッドを合成する。
/// 値はフレームごとに1回だけ計算され、同じフレームの中ではどこから読んでも同じ値になる。
///
/// Move        : 今押されている方向(上=+y, 右=+x)。斜めは出さず、後から押した軸を優先する。
/// MoveRepeat  : メニュー用。押した瞬間に1回、押し続けると一定間隔で繰り返し出る方向。
/// ConfirmDown : 決定(Enter / Space / Z / パッドA / 仮想パッドの決定)がこのフレームで押された。
/// CancelDown  : 取消(Esc / X / Backspace / パッドB / 仮想パッドの取消)がこのフレームで押された。
/// Consume()   : このフレームの決定・取消・MoveRepeat を使い切る(会話窓が閉じた決定でまた話しかけない等)。
/// </summary>
[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
public static class WorldInput
{
    public static Vector2Int Move { get { Tick(); return s_move; } }
    public static Vector2Int MoveRepeat { get { Tick(); return s_consumed ? Vector2Int.zero : s_moveRepeat; } }
    public static bool ConfirmDown { get { Tick(); return !s_consumed && s_confirm; } }
    public static bool CancelDown { get { Tick(); return !s_consumed && s_cancel; } }
    public static bool ConfirmHeld { get { Tick(); return s_confirmHeld; } }

    /// <summary>このフレームの決定・取消・MoveRepeat を無効にする。Move(押しっぱなし)はそのまま。</summary>
    public static void Consume() { Tick(); s_consumed = true; }

    /// <summary>何かのキー/ボタン/タッチがこのフレームで押されたか(「キーを押してスタート」用)。</summary>
    public static bool AnyDown { get { Tick(); return !s_consumed && s_any; } }

    // ---- 仮想パッド(UI/VirtualPad)から書き込む ----
    public static void SetPadDirection(Vector2Int dir) { s_padDir = dir; }
    public static void PressPadConfirm() { s_padConfirmPending = true; }
    public static void PressPadCancel() { s_padCancelPending = true; }
    public static void SetPadConfirmHeld(bool held) { s_padConfirmHeld = held; }

    static int s_frame = -1;
    static Vector2Int s_move, s_prevMove, s_moveRepeat, s_padDir;
    static bool s_confirm, s_cancel, s_confirmHeld, s_any, s_consumed;
    static bool s_padConfirmPending, s_padCancelPending, s_padConfirmHeld;
    static bool s_lastAxisVertical;
    static bool s_prevH, s_prevV;
    static float s_repeatTimer;

    const float RepeatDelay = 0.32f, RepeatInterval = 0.085f;

    static void Tick()
    {
        int f = Time.frameCount;
        if (f == s_frame) return;
        s_frame = f;
        s_consumed = false;

        int h = 0, v = 0;
        bool confirm = false, cancel = false, confirmHeld = false, any = false;

        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.upArrowKey.isPressed || kb.wKey.isPressed) v += 1;
            if (kb.downArrowKey.isPressed || kb.sKey.isPressed) v -= 1;
            if (kb.rightArrowKey.isPressed || kb.dKey.isPressed) h += 1;
            if (kb.leftArrowKey.isPressed || kb.aKey.isPressed) h -= 1;
            confirm |= kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame
                    || kb.spaceKey.wasPressedThisFrame || kb.zKey.wasPressedThisFrame;
            confirmHeld |= kb.enterKey.isPressed || kb.spaceKey.isPressed || kb.zKey.isPressed;
            cancel |= kb.escapeKey.wasPressedThisFrame || kb.xKey.wasPressedThisFrame
                   || kb.backspaceKey.wasPressedThisFrame;
            any |= kb.anyKey.wasPressedThisFrame;
        }

        var gp = Gamepad.current;
        if (gp != null)
        {
            Vector2 st = gp.leftStick.ReadValue();
            if (gp.dpad.up.isPressed || st.y > 0.5f) v += 1;
            if (gp.dpad.down.isPressed || st.y < -0.5f) v -= 1;
            if (gp.dpad.right.isPressed || st.x > 0.5f) h += 1;
            if (gp.dpad.left.isPressed || st.x < -0.5f) h -= 1;
            confirm |= gp.buttonSouth.wasPressedThisFrame || gp.startButton.wasPressedThisFrame;
            confirmHeld |= gp.buttonSouth.isPressed;
            cancel |= gp.buttonEast.wasPressedThisFrame;
            any |= gp.buttonSouth.wasPressedThisFrame || gp.buttonEast.wasPressedThisFrame || gp.startButton.wasPressedThisFrame;
        }

        var mouse = Mouse.current;
        if (mouse != null) any |= mouse.leftButton.wasPressedThisFrame;
        var ts = Touchscreen.current;
        if (ts != null) any |= ts.primaryTouch.press.wasPressedThisFrame;

        h += s_padDir.x; v += s_padDir.y;
        if (s_padConfirmPending) { confirm = true; any = true; s_padConfirmPending = false; }
        if (s_padCancelPending) { cancel = true; any = true; s_padCancelPending = false; }
        confirmHeld |= s_padConfirmHeld;

        h = Mathf.Clamp(h, -1, 1); v = Mathf.Clamp(v, -1, 1);
        bool hNow = h != 0, vNow = v != 0;
        if (hNow && !s_prevH) s_lastAxisVertical = false;
        if (vNow && !s_prevV) s_lastAxisVertical = true;
        if (hNow && vNow) { if (s_lastAxisVertical) h = 0; else v = 0; }
        else if (hNow) s_lastAxisVertical = false;
        else if (vNow) s_lastAxisVertical = true;
        s_prevH = hNow; s_prevV = vNow;

        s_move = new Vector2Int(h, v);

        s_moveRepeat = Vector2Int.zero;
        if (s_move != Vector2Int.zero)
        {
            if (s_move != s_prevMove) { s_moveRepeat = s_move; s_repeatTimer = RepeatDelay; }
            else
            {
                s_repeatTimer -= Time.unscaledDeltaTime;
                if (s_repeatTimer <= 0f) { s_moveRepeat = s_move; s_repeatTimer = RepeatInterval; }
            }
        }
        s_prevMove = s_move;

        s_confirm = confirm; s_cancel = cancel; s_confirmHeld = confirmHeld; s_any = any || confirm || cancel;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        s_frame = -1; s_move = s_prevMove = s_moveRepeat = s_padDir = Vector2Int.zero;
        s_confirm = s_cancel = s_confirmHeld = s_any = s_consumed = false;
        s_padConfirmPending = s_padCancelPending = s_padConfirmHeld = false;
        s_prevH = s_prevV = false; s_repeatTimer = 0f;
    }
}
