using System;
using System.IO;
using System.Linq;
using OpenVCO.EditorTools;

namespace OpenVCO.ClientChecks
{
    /// <summary>Unity's technical reporting is off in this project, and the check notices each switch that is turned on again.</summary>
    static class ReportingChecks
    {
        public static void Run(Action<bool, string> check, string project, string temp)
        {
            var bad = ReportingSwitches.Problems(project);
            check(bad.Count == 0, "Unity's technical reporting is off" + (bad.Count > 0 ? ": " + string.Join("; ", bad) : ""));

            const string connect = "ProjectSettings/UnityConnectSettings.asset", player = "ProjectSettings/ProjectSettings.asset", profile = "Assets/Profile.asset";
            string copy = Path.Combine(temp, "reporting");
            Directory.CreateDirectory(Path.Combine(copy, "ProjectSettings"));
            Directory.CreateDirectory(Path.Combine(copy, "Assets"));
            string good = "UnityConnectSettings:\n  m_Enabled: 0\n  InsightsSettings:\n    m_EngineDiagnosticsEnabled: 0\n    m_Enabled: 0\n"
                + "  CrashReportingSettings:\n    m_EnableCloudDiagnosticsReporting: 0\n  UnityAnalyticsSettings:\n    m_Enabled: 0\n  PerformanceReportingSettings:\n    m_Enabled: 0\n";
            void Write(string file, string text) => File.WriteAllText(Path.Combine(copy, file), text);
            void Reset() { Write(connect, good); Write(player, "PlayerSettings:\n  submitAnalytics: 0\n"); Write(profile, "  m_BuildProfileEngineDiagnosticsState: 2\n"); }

            Reset();
            check(ReportingSwitches.Problems(copy).Count == 0, "reporting check: everything off passes");
            for (int at = good.IndexOf(": 0", StringComparison.Ordinal); at >= 0; at = good.IndexOf(": 0", at + 1, StringComparison.Ordinal))
            {
                Write(connect, good.Substring(0, at) + ": 1" + good.Substring(at + 3));
                check(ReportingSwitches.Problems(copy).Count == 1, "reporting check: notices" + good.Substring(0, at).Split('\n').Last().TrimEnd() + " switched on");
            }
            Reset(); Write(player, "PlayerSettings:\n  submitAnalytics: 1\n");
            check(ReportingSwitches.Problems(copy).Count == 1, "reporting check: notices submitAnalytics switched on");
            Reset(); Write(profile, "  m_BuildProfileEngineDiagnosticsState: 1\n");
            check(ReportingSwitches.Problems(copy).Count == 1, "reporting check: notices a build profile that switches the diagnostics on");
            Reset(); Write(connect, "UnityConnectSettings:\n  m_Enabled: 0\n");
            check(ReportingSwitches.Problems(copy).Count == 5, "reporting check: a missing switch fails too");
        }
    }
}
