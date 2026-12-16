using System.IO;
using UnityEditor;
using UnityEngine;

namespace OpenVCO.Editor
{
    /// <summary>
    /// QA automation for the Editor: a test driver drops one word into Temp/openvco-agent/play.txt ("play" or "stop") and the
    /// Editor enters or leaves play mode, without keyboard focus. The file Temp/openvco-agent/bridge.on switches the in-game
    /// AgentBridge on for play mode (as "-agentbridge" does for the player). Temp is wiped when the Editor closes.
    /// </summary>
    [InitializeOnLoad]
    static class AgentPlayMode
    {
        static double _next;

        static AgentPlayMode() => EditorApplication.update += Poll;

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _next) return;
            _next = EditorApplication.timeSinceStartup + 0.5;
            string path = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Temp", "openvco-agent", "play.txt");
            if (!File.Exists(path)) return;
            string word;
            try { word = File.ReadAllText(path).Trim(); File.Delete(path); }
            catch (IOException) { return; }
            Debug.Log("[OpenVCO] agent play mode: " + word);
            if (word.StartsWith("size "))
            {
                // "size <w> <h>": the Game view's rendering resolution (resolution checks without a player build)
                var p = word.Split(' ');
                var m = typeof(EditorWindow).Assembly.GetType("UnityEditor.PlayModeWindow")?.GetMethod("SetCustomRenderingResolution",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (m != null && p.Length >= 3 && uint.TryParse(p[1], out uint w) && uint.TryParse(p[2], out uint h))
                    m.Invoke(null, new object[] { w, h, "agent " + w + "x" + h });
                else Debug.LogWarning("[OpenVCO] agent play mode: cannot set size " + word);
            }
            // "refresh": import and compile changed scripts without entering play mode
            else if (word == "refresh") AssetDatabase.Refresh();
            // "build <exe path>": a test player in a folder of the agent's own (OpenVCOBuild.BuildWindowsTo), not Builds/Win64
            else if (word.StartsWith("build ") && !EditorApplication.isPlaying) OpenVCO.EditorTools.OpenVCOBuild.BuildWindowsTo(word.Substring(6).Trim());
            else if (word == "play" && !EditorApplication.isPlaying) EditorApplication.EnterPlaymode();
            else if (word == "stop" && EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
        }
    }
}
