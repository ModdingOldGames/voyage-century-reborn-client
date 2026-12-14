using System;
using System.Collections.Generic;
using OpenVCO.Core;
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
        static Vector2Int Desktop()
        {
            int w = Display.main.systemWidth, h = Display.main.systemHeight;
            if (w <= 0 || h <= 0) { w = Screen.currentResolution.width; h = Screen.currentResolution.height; }
            return new Vector2Int(w, h);
        }

        public static List<Vector2Int> Sizes()
        {
            var desktop = Desktop();
            var sizes = new List<Vector2Int>();
            void Add(int w, int h)
            {
                var size = new Vector2Int(w, h);
                if (w >= 1024 && h >= 720 && w <= desktop.x && h <= desktop.y && !sizes.Contains(size))
                    sizes.Add(size);
            }
            foreach (var r in Screen.resolutions) Add(r.width, r.height);
            // Common window sizes are useful even on displays reporting only the native mode.
            Add(1024, 768);
            Add(1280, 720);
            Add(1280, 800);
            Add(1600, 900);
            Add(1920, 1080);
            Add(desktop.x, desktop.y);
            Add(Screen.width, Screen.height);
            sizes.Sort((a, b) => a.x == b.x ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
            return sizes;
        }

        public static void SetSize(Vector2Int size, bool windowed)
        {
            Screen.SetResolution(size.x, size.y, windowed ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow);
        }

        public static readonly int[] FpsLimits = { 0, 30, 45, 50, 60, 75, 90, 120, 144, 165, 180, 240 };

        public static void ApplyFpsLimit(int fps)
        {
            // On desktop VSync takes precedence over targetFrameRate. Both quality
            // levels ship with VSync off, including when the limit is disabled.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = fps > 0 && Array.IndexOf(FpsLimits, fps) >= 0 ? fps : -1;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static async void Apply()
        {
            if (Application.isBatchMode || Application.isEditor) return;
            ApplyFpsLimit(ClientConfig.Current.FpsLimit);
            foreach (var a in Environment.GetCommandLineArgs())
                if (a.Equals("-screen-width", StringComparison.OrdinalIgnoreCase) || a.Equals("-screen-height", StringComparison.OrdinalIgnoreCase)
                    || a.Equals("-screen-fullscreen", StringComparison.OrdinalIgnoreCase)) return;
            // The Windows player can still replace the initial window with the desktop
            // size during startup. Apply the saved mode after that first frame.
            await Awaitable.NextFrameAsync();
            await Awaitable.NextFrameAsync();
            var config = ClientConfig.Current;
            var desktop = Desktop();
            var saved = new Vector2Int(config.ScreenWidth, config.ScreenHeight);
            if (saved.x >= 1024 && saved.y >= 720 && saved.x <= desktop.x && saved.y <= desktop.y)
            {
                if (Screen.width != saved.x || Screen.height != saved.y || Screen.fullScreen == config.Windowed)
                    SetSize(saved, config.Windowed);
            }
            else if ((Screen.width < 1024 || Screen.height < 768 || Screen.width > desktop.x || Screen.height > desktop.y)
                     && desktop.x >= 1024 && desktop.y >= 720)
                SetSize(desktop, false);
        }
    }
}
