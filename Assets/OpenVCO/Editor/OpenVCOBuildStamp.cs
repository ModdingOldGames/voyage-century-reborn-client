using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace OpenVCO.EditorTools
{
    /// <summary>
    /// Writes StreamingAssets/version.txt into every player after it is built (read by Core/BuildInfo.cs): the release
    /// version from OPENVCO_RELEASE_VERSION (Installer/release.py sets it, with OPENVCO_CLIENT_COMMIT and
    /// OPENVCO_SERVER_COMMIT), else "dev"; the commits fall back to git in this checkout and in the server repo beside it.
    /// Written into the built player only: nothing in Assets or ProjectSettings changes.
    /// </summary>
    public sealed class OpenVCOBuildStamp : IPostprocessBuildWithReport
    {
        public int callbackOrder => 50;

        public void OnPostprocessBuild(BuildReport report)
        {
            string streaming = StreamingAssetsOf(report.summary.platform, report.summary.outputPath);
            if (streaming == null) return;
            string text = Text();
            Directory.CreateDirectory(streaming);
            File.WriteAllText(Path.Combine(streaming, "version.txt"), text);
            Debug.Log("[OpenVCO] version stamp: " + text.Replace("\n", " ").Trim());
        }

        public static string ReleaseVersion
        {
            get
            {
                string v = Environment.GetEnvironmentVariable("OPENVCO_RELEASE_VERSION");
                return string.IsNullOrWhiteSpace(v) ? null : v.Trim();
            }
        }

        public static string Text()
        {
            string project = Path.GetDirectoryName(Application.dataPath);
            string client = Env("OPENVCO_CLIENT_COMMIT") ?? Git(project);
            string server = Env("OPENVCO_SERVER_COMMIT")
                ?? Git(Path.GetFullPath(Path.Combine(OpenVCOServerBundle.PublishFolder, "..", "..")));
            return "version=" + (ReleaseVersion ?? "dev") + "\nclient=" + client + "\nserver=" + server + "\n";
        }

        static string StreamingAssetsOf(BuildTarget target, string output)
        {
            switch (target)
            {
                case BuildTarget.StandaloneWindows64:
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneLinux64:
                    return Path.Combine(Path.GetDirectoryName(output), Path.GetFileNameWithoutExtension(output) + "_Data", "StreamingAssets");
                case BuildTarget.StandaloneOSX:
                    return Path.Combine(output, "Contents", "Resources", "Data", "StreamingAssets");
                default: return null;
            }
        }

        static string Env(string name)
        {
            string v = Environment.GetEnvironmentVariable(name);
            return string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        }

        /// <summary>HEAD of the git checkout at dir ("" when it is none or git is missing).</summary>
        static string Git(string dir)
        {
            if (!Directory.Exists(dir)) return "";
            try
            {
                var start = new ProcessStartInfo("git", "rev-parse HEAD")
                {
                    WorkingDirectory = dir, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
                };
                using (var git = Process.Start(start))
                {
                    string sha = git.StandardOutput.ReadToEnd().Trim();
                    git.WaitForExit(5000);
                    return git.ExitCode == 0 ? sha : "";
                }
            }
            catch (Exception) { return ""; }
        }
    }
}
