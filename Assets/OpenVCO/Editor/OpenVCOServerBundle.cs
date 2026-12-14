using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace OpenVCO.EditorTools
{
    /// <summary>
    /// Makes a Windows player ready for offline play: after every StandaloneWindows64 build (the unity CLI's
    /// "unity build", the OpenVCO menu or BuildPipeline) the published server (vco-server-emulator/publish/win-x64: exe,
    /// config/, data/) is copied into Server/ next to the player exe, where ClientConfig.ResolveServerExecutable looks
    /// first. Runtime state (data/accounts.json, data/guilds.json, logs/) and debug files are left out. Start-Server.cmd /
    /// Stop-Server.cmd (+ .ps1) from the publish folder go next to the player exe (offline play: start the server, then the
    /// player). The original client's assets are not bundled: the player still reads them from the user's install (ClientPath).
    /// Source folder: OPENVCO_SERVER_PUBLISH, else ../VCO/vco-server-emulator/publish/win-x64 beside this project.
    /// </summary>
    public sealed class OpenVCOServerBundle : IPostprocessBuildWithReport
    {
        public int callbackOrder => 100;

        static readonly string[] SkipFiles = { "accounts.json", "guilds.json", "population.json" };
        static readonly string[] SkipExtensions = { ".pdb", ".xml", ".old", ".log" };

        public static string PublishFolder
        {
            get
            {
                string env = Environment.GetEnvironmentVariable("OPENVCO_SERVER_PUBLISH");
                if (!string.IsNullOrEmpty(env)) return env;
                string project = Path.GetDirectoryName(Application.dataPath);
                return Path.GetFullPath(Path.Combine(project, "..", "VCO", "vco-server-emulator", "publish", "win-x64"));
            }
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            // The release packager explicitly collects a clean server and the generator.
            if (Environment.GetEnvironmentVariable("OPENVCO_RELEASE_PLAYER") != null) return;
            if (report.summary.platform != BuildTarget.StandaloneWindows64) return;
            string target = Path.Combine(Path.GetDirectoryName(report.summary.outputPath), "Server");
            Debug.Log("[OpenVCO] " + Bundle(PublishFolder, target));
        }

        /// <summary>Copies the server publish output into target (replacing the previous bundle, keeping runtime state).</summary>
        public static string Bundle(string source, string target)
        {
            string exe = Path.Combine(source, "VoyageCentury.Server.exe");
            if (!File.Exists(exe))
            {
                Debug.LogWarning("[OpenVCO] server not bundled: " + exe + " missing (dotnet publish src/VoyageCentury.Server -p:PublishProfile=win-x64)");
                return "server not bundled";
            }
            Directory.CreateDirectory(target);
            int files = 0;
            long bytes = 0;
            void CopyFile(string from, string to)
            {
                string name = Path.GetFileName(from);
                if (Array.IndexOf(SkipFiles, name.ToLowerInvariant()) >= 0) return;
                if (Array.IndexOf(SkipExtensions, Path.GetExtension(name).ToLowerInvariant()) >= 0) return;
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(from, to, true);
                files++;
                bytes += new FileInfo(from).Length;
            }
            CopyFile(exe, Path.Combine(target, "VoyageCentury.Server.exe"));
            foreach (string dir in new[] { "config", "data" })
            {
                string from = Path.Combine(source, dir);
                if (!Directory.Exists(from)) continue;
                // game data is replaced wholesale (removed generated files must not linger); runtime state files stay
                string to = Path.Combine(target, dir);
                if (dir == "data" && Directory.Exists(Path.Combine(to, "game"))) Directory.Delete(Path.Combine(to, "game"), true);
                foreach (string f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
                    CopyFile(f, Path.Combine(to, f.Substring(from.Length + 1)));
            }
            // Start-Server.cmd / Stop-Server.cmd (+ .ps1) next to the player exe: offline play = start the server, then the player
            string player = Path.GetDirectoryName(Path.GetFullPath(target));
            int scripts = 0;
            foreach (string f in Directory.GetFiles(source, "*-Server.*"))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext != ".cmd" && ext != ".ps1") continue;
                File.Copy(f, Path.Combine(player, Path.GetFileName(f)), true);
                scripts++;
            }
            if (scripts == 0) Debug.LogWarning("[OpenVCO] no Start-Server/Stop-Server scripts in " + source + " (republish the server)");
            return "server bundled: " + files + " files, " + (bytes / (1024 * 1024)) + " MB -> " + target + "; " + scripts + " server scripts -> " + player;
        }

        [MenuItem("OpenVCO/Bundle Server Into Last Build")]
        static void BundleMenu() => Debug.Log("[OpenVCO] " + Bundle(PublishFolder, Path.Combine(Path.GetDirectoryName(OpenVCOBuild.Output), "Server")));
    }
}
