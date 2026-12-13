using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace OpenVCO.Core
{
    /// <summary>
    /// Input gate and the OPERATION page's mouse mapping. The original polled GetAsyncKeyState/GetCursorPos even while
    /// unfocused (the camera turned from input meant for other programs); this client only reacts while the window has
    /// focus. Mouse roles: select (pick / talk / attack), camera (drag: orbit) and move (walk / sail) from system_set.ini
    /// [con] of the install: beta 1.21 select=0 camera=0 move=2, 0.70 select=0 camera=2 move=0 (ClientConfig.ApplyInstallControls).
    /// </summary>
    public static class VcoInput
    {
        /// <summary>The game window has keyboard/mouse focus (always true in the Editor's game view while playing).</summary>
        public static bool Focused => Application.isFocused;

        public static Keyboard Keys => Focused ? Keyboard.current : null;
        public static Mouse MouseDevice => Focused ? Mouse.current : null;

        public static ButtonControl Button(Mouse m, int index)
        {
            if (m == null) return null;
            switch (index)
            {
                case 1: return m.middleButton;
                case 2: return m.rightButton;
                default: return m.leftButton;
            }
        }

        public static int SelectButton => Mathf.Clamp(ClientConfig.Current.ControlSelect, 0, 2);
        public static int CameraButton => Mathf.Clamp(ClientConfig.Current.ControlCamera, 0, 2);
        public static int MoveButton => Mathf.Clamp(ClientConfig.Current.ControlMove, 0, 2);

        public static bool Ctrl(Keyboard k) => k != null && (k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed);
        public static bool Alt(Keyboard k) => k != null && (k.leftAltKey.isPressed || k.rightAltKey.isPressed);
        public static bool Shift(Keyboard k) => k != null && (k.leftShiftKey.isPressed || k.rightShiftKey.isPressed);
    }
}
