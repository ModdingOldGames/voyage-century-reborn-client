using System;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace OpenVCO.Core
{
    /// <summary>
    /// The project's public name. Internally (repos, namespaces, the executable, openvco.json, PlayerSettings
    /// productName) it stays "OpenVCO": Unity keys persistentDataPath (where openvco.json lives) and the PlayerPrefs
    /// registry key on companyName/productName, so renaming the product would strand every player's settings. The Windows
    /// player's title bar shows the public name instead (set here at start-up; Unity titles the window with productName).
    /// </summary>
    public static class Branding
    {
        public const string ProductTitle = "Voyage Century Online: Reborn";

        /// <summary>The logo texture (Assets/OpenVCO/Branding/Resources/reborn-logo.png, the user's own art).</summary>
        public const string LogoResource = "reborn-logo";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void SetWindowTitle()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            try
            {
                _pid = GetCurrentProcessId();
                EnumWindows(RetitleWindow, IntPtr.Zero);
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] window title: " + e.Message); }
#endif
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        static uint _pid;

        delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [AOT.MonoPInvokeCallback(typeof(EnumWindowsProc))]
        static bool RetitleWindow(IntPtr hWnd, IntPtr lParam)
        {
            GetWindowThreadProcessId(hWnd, out uint pid);
            if (pid != _pid) return true;
            var cls = new StringBuilder(64);
            GetClassName(hWnd, cls, cls.Capacity);
            if (cls.ToString() != "UnityWndClass") return true;
            SetWindowText(hWnd, ProductTitle);
            return false;
        }

        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hWnd, StringBuilder name, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetWindowText(IntPtr hWnd, string text);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
#endif
    }
}
