using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace OpenVCO.EditorTools
{
    /// <summary>
    /// Unity's own technical reporting (device profile, session and crash data sent to unity3d.com by every player) stays
    /// switched off: the owner's decision for every release. Reads the settings files as text, so tools/ClientChecks can run it
    /// without Unity; ReportingBuildGuard runs it before every player build.
    /// </summary>
    public static class ReportingSwitches
    {
        /// <summary>File, block ("" for any place), key: each has to be there and has to be 0.</summary>
        static readonly (string File, string Block, string Key, string Meaning)[] Off =
        {
            ("ProjectSettings/UnityConnectSettings.asset", "UnityConnectSettings", "m_Enabled", "Unity services"),
            ("ProjectSettings/UnityConnectSettings.asset", "InsightsSettings", "m_EngineDiagnosticsEnabled", "Diagnostic Data (Project Settings > Services > Diagnostics)"),
            ("ProjectSettings/UnityConnectSettings.asset", "InsightsSettings", "m_Enabled", "Unity Insights"),
            ("ProjectSettings/UnityConnectSettings.asset", "CrashReportingSettings", "m_EnableCloudDiagnosticsReporting", "crash reports to Unity"),
            ("ProjectSettings/UnityConnectSettings.asset", "UnityAnalyticsSettings", "m_Enabled", "Unity Analytics"),
            ("ProjectSettings/UnityConnectSettings.asset", "PerformanceReportingSettings", "m_Enabled", "performance reports to Unity"),
            ("ProjectSettings/ProjectSettings.asset", "PlayerSettings", "submitAnalytics", "hardware statistics"),
        };

        /// <summary>One line for every switch that is on or missing; empty when the project reports nothing.</summary>
        public static List<string> Problems(string project)
        {
            var bad = new List<string>();
            foreach (var s in Off)
            {
                string path = Path.Combine(project, s.File);
                string value = File.Exists(path) ? Value(File.ReadAllLines(path), s.Block, s.Key) : null;
                if (value != "0") bad.Add(s.File + ": " + s.Block + "." + s.Key + " is " + (value ?? "missing") + ", must be 0 (" + s.Meaning + ")");
            }
            // a build profile of its own can switch the diagnostics on again whatever the project says (0 off, 1 on, 2 as the project)
            string assets = Path.Combine(project, "Assets");
            if (Directory.Exists(assets))
                foreach (string f in Directory.GetFiles(assets, "*.asset", SearchOption.AllDirectories))
                    if (new FileInfo(f).Length < 1 << 20 && Regex.IsMatch(File.ReadAllText(f), @"m_BuildProfileEngineDiagnosticsState:\s*1\b"))
                        bad.Add(f.Substring(project.Length).TrimStart('/', '\\') + ": this build profile switches Diagnostic Data on");
            return bad;
        }

        /// <summary>The key directly inside the named block of a Unity settings file.</summary>
        static string Value(string[] lines, string block, string key)
        {
            int inside = -1, child = -1;
            foreach (string line in lines)
            {
                string text = line.Trim();
                if (text.Length == 0) continue;
                int indent = line.Length - line.TrimStart().Length;
                if (inside < 0) { if (text == block + ":") inside = indent; continue; }
                if (indent <= inside) return null;
                if (child < 0) child = indent;
                if (indent == child && text.StartsWith(key + ":")) return text.Substring(key.Length + 1).Trim();
            }
            return null;
        }
    }
}
