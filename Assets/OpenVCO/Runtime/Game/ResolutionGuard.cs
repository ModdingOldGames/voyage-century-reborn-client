using System;
using UnityEngine;

namespace OpenVCO.Game
{
    /// <summary>
    /// Unity keeps the last window size in the registry under the product name, shared by every build of this project. The
    /// character-audit runs start with "-screen-width 640 -screen-height 480", so a normal start afterwards came up at
    /// 640 x 480. A normal (not batch-mode) start without its own -screen-width that opens below 1024 x 768 switches to
    /// the display's native size in a full-screen window.
    /// </summary>
    static class ResolutionGuard
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Apply()
        {
            if (Application.isBatchMode || Application.isEditor) return;
            foreach (var a in Environment.GetCommandLineArgs())
                if (a.Equals("-screen-width", StringComparison.OrdinalIgnoreCase) || a.Equals("-screen-height", StringComparison.OrdinalIgnoreCase)) return;
            if (Screen.width >= 1024 && Screen.height >= 768) return;
            int w = Display.main.systemWidth, h = Display.main.systemHeight;
            if (w <= 0 || h <= 0) { w = Screen.currentResolution.width; h = Screen.currentResolution.height; }
            if (w < 1024 || h < 768) return;
            Debug.Log("[OpenVCO] window was " + Screen.width + "x" + Screen.height + " (left by another run); switching to " + w + "x" + h);
            Screen.SetResolution(w, h, FullScreenMode.FullScreenWindow);
        }
    }
}
