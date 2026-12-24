using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.EngineDiagnostics;
using UnityEngine;

namespace OpenVCO.EditorTools
{
    /// <summary>
    /// No player is built while Unity's technical reporting is on (ReportingSwitches). The files are checked, and the values the
    /// Editor holds in memory, which are the ones that go into the player: they can differ from the files until the project is
    /// saved, and EngineDiagnosticsSettings.enabled includes the build profile's own choice.
    /// </summary>
    sealed class ReportingBuildGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            var bad = ReportingSwitches.Problems(Path.GetDirectoryName(Application.dataPath));
            if (EngineDiagnosticsSettings.enabled) bad.Add("the Editor has Diagnostic Data on for this build (Project Settings > Services > Diagnostics, or the build profile)");
            if (IsOn("ProjectSettings/ProjectSettings.asset", "submitAnalytics")) bad.Add("the Editor has PlayerSettings.submitAnalytics on");
            if (IsOn("ProjectSettings/UnityConnectSettings.asset", "m_Enabled")) bad.Add("the Editor has UnityConnectSettings.m_Enabled on");
            if (bad.Count > 0) throw new BuildFailedException("Unity's technical reporting must be off in every player:\n" + string.Join("\n", bad));
        }

        static bool IsOn(string asset, string property)
        {
            var settings = AssetDatabase.LoadMainAssetAtPath(asset);
            var p = settings ? new SerializedObject(settings).FindProperty(property) : null;
            if (p == null) throw new BuildFailedException(asset + ": " + property + " not found, so it cannot be checked");
            return p.boolValue;
        }
    }
}
