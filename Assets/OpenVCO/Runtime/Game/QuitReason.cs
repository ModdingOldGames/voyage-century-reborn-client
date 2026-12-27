using UnityEngine;

namespace OpenVCO.Game
{
    /// <summary>
    /// Writes why the game is closing into Player.log (client check 2026-12-26: a test client closed cleanly twice with no
    /// trace of the cause; player reports need the same). Our own quit paths call <see cref="Mark"/> with their reason; a quit
    /// nobody marked came from outside the game: the window's X, Alt+F4, Windows shutting down, or another program closing
    /// the window (taskkill without /F, CloseMainWindow). A hard kill (taskkill /F, Stop-Process) leaves no line at all.
    /// </summary>
    public static class QuitReason
    {
        static string _reason;
        static bool _logged;

        /// <summary>Our own code is about to quit: the reason and the caller go into the log.</summary>
        public static void Mark(string reason)
        {
            _reason = reason + " | caller: " + CallerLine(System.Environment.StackTrace);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            Application.wantsToQuit += Wanted;
            Application.quitting += () => Debug.Log("[OpenVCO] quitting (" + (_reason ?? "not marked: from outside the game") + ")");
        }

        static bool Wanted()
        {
            if (!_logged)
            {
                _logged = true;
                var net = OpenVCO.Net.NetSession.Instance;
                Debug.Log("[OpenVCO] quit wanted: " + (_reason ?? "not marked by the game: window closed from outside (X, Alt+F4, Windows, another program)")
                    + " | focused " + Application.isFocused + " | connection " + (net != null ? net.Status : "none")
                    + " | frame " + Time.frameCount + " | up " + Time.realtimeSinceStartup.ToString("F0") + " s");
            }
            return true;
        }

        static string CallerLine(string stack)
        {
            foreach (string line in stack.Split('\n'))
            {
                string t = line.Trim();
                if (t.Length == 0 || t.Contains("QuitReason") || t.Contains("Environment") || t.Contains("StackTrace")) continue;
                return t;
            }
            return "?";
        }
    }
}
