using UnityEngine;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

namespace Lemurian
{
    /// One input facade for both Unity input backends, so the game runs whatever the project setting is.
    public static class Inp
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        public static bool Held(KeyCode k) { return Input.GetKey(k); }
        public static bool Down(KeyCode k) { return Input.GetKeyDown(k); }
        public static bool MouseHeld(int b) { return Input.GetMouseButton(b); }
        public static bool MouseDown(int b) { return Input.GetMouseButtonDown(b); }
        public static Vector2 MousePos() { return Input.mousePosition; }
        public static Vector2 MouseDelta() { return new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 6f; }
        public static float Scroll() { return Input.mouseScrollDelta.y; }
#elif ENABLE_INPUT_SYSTEM
        static Key Map(KeyCode k)
        {
            switch (k)
            {
                case KeyCode.W: return Key.W; case KeyCode.A: return Key.A; case KeyCode.S: return Key.S; case KeyCode.D: return Key.D;
                case KeyCode.E: return Key.E; case KeyCode.F: return Key.F; case KeyCode.Y: return Key.Y; case KeyCode.K: return Key.K; case KeyCode.I: return Key.I; case KeyCode.L: return Key.L; case KeyCode.H: return Key.H;
                case KeyCode.Q: return Key.Q; case KeyCode.M: return Key.M; case KeyCode.C: return Key.C; case KeyCode.Z: return Key.Z; case KeyCode.O: return Key.O; case KeyCode.B: return Key.B; case KeyCode.G: return Key.G;
                case KeyCode.Space: return Key.Space; case KeyCode.Tab: return Key.Tab; case KeyCode.Escape: return Key.Escape;
                case KeyCode.Return: return Key.Enter; case KeyCode.F1: return Key.F1;
                case KeyCode.Alpha1: return Key.Digit1; case KeyCode.Alpha2: return Key.Digit2;
                case KeyCode.Alpha3: return Key.Digit3; case KeyCode.Alpha4: return Key.Digit4;
                case KeyCode.Alpha5: return Key.Digit5; case KeyCode.Alpha6: return Key.Digit6; case KeyCode.Alpha7: return Key.Digit7;
                case KeyCode.LeftShift: return Key.LeftShift;
                case KeyCode.X: return Key.X; case KeyCode.LeftArrow: return Key.LeftArrow; case KeyCode.RightArrow: return Key.RightArrow;
                case KeyCode.UpArrow: return Key.UpArrow; case KeyCode.DownArrow: return Key.DownArrow;
                default: return Key.None;
            }
        }
        public static bool Held(KeyCode k) { var kb = Keyboard.current; var key = Map(k); return kb != null && key != Key.None && kb[key].isPressed; }
        public static bool Down(KeyCode k) { var kb = Keyboard.current; var key = Map(k); return kb != null && key != Key.None && kb[key].wasPressedThisFrame; }
        public static bool MouseHeld(int b) { var m = Mouse.current; if (m == null) return false; return b == 0 ? m.leftButton.isPressed : b == 1 ? m.rightButton.isPressed : m.middleButton.isPressed; }
        public static bool MouseDown(int b) { var m = Mouse.current; if (m == null) return false; return b == 0 ? m.leftButton.wasPressedThisFrame : b == 1 ? m.rightButton.wasPressedThisFrame : m.middleButton.wasPressedThisFrame; }
        public static Vector2 MousePos() { var m = Mouse.current; return m != null ? m.position.ReadValue() : Vector2.zero; }
        public static Vector2 MouseDelta() { var m = Mouse.current; return m != null ? m.delta.ReadValue() * 0.12f : Vector2.zero; }
        public static float Scroll() { var m = Mouse.current; return m != null ? Mathf.Clamp(m.scroll.ReadValue().y, -1f, 1f) : 0f; }
#else
        public static bool Held(KeyCode k) { return false; }
        public static bool Down(KeyCode k) { return false; }
        public static bool MouseHeld(int b) { return false; }
        public static bool MouseDown(int b) { return false; }
        public static Vector2 MousePos() { return Vector2.zero; }
        public static Vector2 MouseDelta() { return Vector2.zero; }
        public static float Scroll() { return 0f; }
#endif
    }
}
