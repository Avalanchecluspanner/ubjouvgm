using UnityEngine;
#if GAME_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Game.Characters
{
    /// <summary>
    /// The player's raw input in one place. Uses the Input System package (the Unity 6 default) and falls back
    /// to the legacy Input Manager when a project has only that enabled.
    /// </summary>
    public static class GameInput
    {
#if GAME_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
        /// <summary>x = strafe, y = forward. Not normalised.</summary>
        public static Vector2 Move
        {
            get
            {
                var k = Keyboard.current;
                if (k == null) return Vector2.zero;
                return new Vector2(
                    (k.dKey.isPressed ? 1f : 0f) - (k.aKey.isPressed ? 1f : 0f),
                    (k.wKey.isPressed ? 1f : 0f) - (k.sKey.isPressed ? 1f : 0f));
            }
        }

        // Pixels scaled to match the legacy "Mouse X/Y" axes, so one sensitivity value suits both backends.
        public static Vector2 Look => Mouse.current != null ? Mouse.current.delta.ReadValue() * 0.1f : Vector2.zero;
        public static bool Sprint => Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed;
        public static bool AimHeld => Mouse.current != null && Mouse.current.rightButton.isPressed;
        public static bool FireHeld => Mouse.current != null && Mouse.current.leftButton.isPressed;
        public static bool FirePressed => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        public static bool CrouchPressed => Keyboard.current != null &&
                                            (Keyboard.current.cKey.wasPressedThisFrame || Keyboard.current.leftCtrlKey.wasPressedThisFrame);
        public static bool ReloadPressed => Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
        public static bool ViewTogglePressed => Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame;
        public static bool CursorTogglePressed => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        public static bool RestartPressed => Keyboard.current != null &&
                                             (Keyboard.current.rKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame);
        /// <summary>+1 wheel up, -1 wheel down, 0 none.</summary>
        public static int Scroll
        {
            get
            {
                if (Mouse.current == null) return 0;
                float y = Mouse.current.scroll.ReadValue().y;
                return y > 0.01f ? 1 : y < -0.01f ? -1 : 0;
            }
        }

        /// <summary>0-8 for keys 1-9 pressed this frame, otherwise -1.</summary>
        public static int WeaponSlotPressed()
        {
            var k = Keyboard.current;
            if (k == null) return -1;
            for (int i = 0; i < 9; i++)
                if (k[Key.Digit1 + i].wasPressedThisFrame) return i;
            return -1;
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        public static Vector2 Move => new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
        public static Vector2 Look => new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
        public static bool Sprint => Input.GetKey(KeyCode.LeftShift);
        public static bool AimHeld => Input.GetMouseButton(1);
        public static bool FireHeld => Input.GetMouseButton(0);
        public static bool FirePressed => Input.GetMouseButtonDown(0);
        public static bool CrouchPressed => Input.GetKeyDown(KeyCode.C) || Input.GetKeyDown(KeyCode.LeftControl);
        public static bool ReloadPressed => Input.GetKeyDown(KeyCode.R);
        public static bool ViewTogglePressed => Input.GetKeyDown(KeyCode.V);
        public static bool CursorTogglePressed => Input.GetKeyDown(KeyCode.Escape);
        public static bool RestartPressed => Input.GetKeyDown(KeyCode.R) || Input.GetKeyDown(KeyCode.Return);
        public static int Scroll
        {
            get
            {
                float y = Input.mouseScrollDelta.y;
                return y > 0.01f ? 1 : y < -0.01f ? -1 : 0;
            }
        }

        public static int WeaponSlotPressed()
        {
            for (int i = 0; i < 9; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i)) return i;
            return -1;
        }
#else
        public static Vector2 Move => Vector2.zero;
        public static Vector2 Look => Vector2.zero;
        public static bool Sprint => false;
        public static bool AimHeld => false;
        public static bool FireHeld => false;
        public static bool FirePressed => false;
        public static bool CrouchPressed => false;
        public static bool ReloadPressed => false;
        public static bool ViewTogglePressed => false;
        public static bool CursorTogglePressed => false;
        public static bool RestartPressed => false;
        public static int Scroll => 0;
        public static int WeaponSlotPressed() => -1;
#endif
    }
}
