using UnityEngine;
#if GAME_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Game.Sandbox
{
    /// <summary>Works with Active Input Handling set to Input System, Input Manager (Old) or Both.</summary>
    static class SandboxInput
    {
#if GAME_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
        // Scaled to match the legacy "Mouse X/Y" axes (0.1 per pixel).
        public static Vector2 Look => Mouse.current != null ? Mouse.current.delta.ReadValue() * 0.1f : Vector2.zero;

        public static Vector3 Move
        {
            get
            {
                var k = Keyboard.current;
                if (k == null) return Vector3.zero;
                return new Vector3(
                    (k.dKey.isPressed ? 1f : 0f) - (k.aKey.isPressed ? 1f : 0f),
                    (k.eKey.isPressed ? 1f : 0f) - (k.qKey.isPressed ? 1f : 0f),
                    (k.wKey.isPressed ? 1f : 0f) - (k.sKey.isPressed ? 1f : 0f));
            }
        }

        public static bool Sprint => Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed;
        public static bool FireHeld => Mouse.current != null && Mouse.current.leftButton.isPressed;
        public static bool FirePressed => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        public static bool ResetPressed => Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
        public static bool SpawnPressed => Keyboard.current != null && Keyboard.current.nKey.wasPressedThisFrame;
        public static bool KillAllPressed => Keyboard.current != null && Keyboard.current.kKey.wasPressedThisFrame;
        public static bool UnlockPressed => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;

        public static int WeaponSlotPressed()
        {
            var k = Keyboard.current;
            if (k == null) return -1;
            for (int i = 0; i < 9; i++)
                if (k[Key.Digit1 + i].wasPressedThisFrame) return i;
            return -1;
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        public static Vector2 Look => new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));

        public static Vector3 Move => new Vector3(
            (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f),
            (Input.GetKey(KeyCode.E) ? 1f : 0f) - (Input.GetKey(KeyCode.Q) ? 1f : 0f),
            (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f));

        public static bool Sprint => Input.GetKey(KeyCode.LeftShift);
        public static bool FireHeld => Input.GetMouseButton(0);
        public static bool FirePressed => Input.GetMouseButtonDown(0);
        public static bool ResetPressed => Input.GetKeyDown(KeyCode.R);
        public static bool SpawnPressed => Input.GetKeyDown(KeyCode.N);
        public static bool KillAllPressed => Input.GetKeyDown(KeyCode.K);
        public static bool UnlockPressed => Input.GetKeyDown(KeyCode.Escape);

        public static int WeaponSlotPressed()
        {
            for (int i = 0; i < 9; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i)) return i;
            return -1;
        }
#else
        public static Vector2 Look => Vector2.zero;
        public static Vector3 Move => Vector3.zero;
        public static bool Sprint => false;
        public static bool FireHeld => false;
        public static bool FirePressed => false;
        public static bool ResetPressed => false;
        public static bool SpawnPressed => false;
        public static bool KillAllPressed => false;
        public static bool UnlockPressed => false;
        public static int WeaponSlotPressed() => -1;
#endif
    }
}
