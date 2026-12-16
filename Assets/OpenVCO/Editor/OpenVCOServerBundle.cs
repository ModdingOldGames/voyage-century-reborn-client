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
    /// first. Runtime state (data/accounts.json, data/guilds.json, logs/) and debug files are left out; an existing
    /// config/emulator.json is the player's own (Admin, ClientPath, ports ...) and is kept: only settings it lacks are added
    /// from the new default (<see cref="MergeConfig"/>). Start-Server.cmd /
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
                {
                    string dest = Path.Combine(to, f.Substring(from.Length + 1));
                    if (dir == "config" && File.Exists(dest) && Path.GetExtension(f).Equals(".json", StringComparison.OrdinalIgnoreCase))
                    {
                        MergeConfig(f, dest);
                        continue;
                    }
                    CopyFile(f, dest);
                }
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

        /// <summary>Keeps the player's config file and adds the settings it lacks from the new default (keys missing in the
        /// player's objects, recursively; values and arrays already there stay; the same rule as the server's --merge-config).
        /// The file is rewritten only when something was added. When the merge fails the player's file stays untouched and the
        /// default lands beside it as *.default.json.</summary>
        public static string MergeConfig(string defaults, string config)
        {
            try
            {
                var settings = new Newtonsoft.Json.Linq.JsonLoadSettings { CommentHandling = Newtonsoft.Json.Linq.CommentHandling.Ignore };
                var mine = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(config), settings);
                var fresh = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(defaults), settings);
                var added = new System.Collections.Generic.List<string>();
                AddMissing(mine, fresh, "", added);
                string result = added.Count == 0 ? "config kept as it is: " + config
                    : "config kept, " + added.Count + " new setting(s) added (" + string.Join(", ", added) + "): " + config;
                if (added.Count > 0)
                {
                    string temp = config + ".new";
                    File.WriteAllText(temp, mine.ToString(Newtonsoft.Json.Formatting.Indented) + Environment.NewLine);
                    File.Copy(temp, config, true);
                    File.Delete(temp);
                }
                Debug.Log("[OpenVCO] " + result);
                return result;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is Newtonsoft.Json.JsonException)
            {
                string aside = Path.Combine(Path.GetDirectoryName(config), Path.GetFileNameWithoutExtension(config) + ".default.json");
                File.Copy(defaults, aside, true);
                string result = config + " kept as it was (merge failed: " + e.Message + "); the new default is " + aside;
                Debug.LogWarning("[OpenVCO] " + result);
                return result;
            }
        }

        static void AddMissing(Newtonsoft.Json.Linq.JObject mine, Newtonsoft.Json.Linq.JObject fresh, string prefix, System.Collections.Generic.List<string> added)
        {
            foreach (var property in fresh.Properties())
            {
                var have = mine.Property(property.Name, StringComparison.Ordinal);
                if (have == null)
                {
                    mine.Add(property.Name, property.Value.DeepClone());
                    added.Add(prefix + property.Name);
                }
                else if (have.Value is Newtonsoft.Json.Linq.JObject haveObject && property.Value is Newtonsoft.Json.Linq.JObject freshObject)
                    AddMissing(haveObject, freshObject, prefix + property.Name + ".", added);
            }
        }

        [MenuItem("OpenVCO/Bundle Server Into Last Build")]
        static void BundleMenu() => Debug.Log("[OpenVCO] " + Bundle(PublishFolder, Path.Combine(Path.GetDirectoryName(OpenVCOBuild.Output), "Server")));
    }
}
