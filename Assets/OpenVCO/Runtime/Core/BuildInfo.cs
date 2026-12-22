using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace OpenVCO.Core
{
    /// <summary>
    /// The player's version: the build writes StreamingAssets/version.txt (Editor/OpenVCOBuildStamp.cs: "version=0.1.0-rc10",
    /// "client=&lt;commit&gt;", "server=&lt;commit&gt;"); a release (Installer/release.py) stamps its release version, any other build
    /// "dev". In the editor it reads "dev" + the checkout's commit. Shown at the bottom-right of the login screen, on the
    /// Control Panel's VERSION INFO page and in the log at start.
    /// </summary>
    public static class BuildInfo
    {
        public const string FileName = "version.txt";

        static bool _read;
        static string _version = "dev", _client = "", _server = "";

        /// <summary>The release version (0.1.0-rc10) or "dev".</summary>
        public static string Version { get { Read(); return _version; } }

        /// <summary>Short client commit ("" when unknown).</summary>
        public static string ClientCommit { get { Read(); return _client; } }

        /// <summary>Short server commit the build was made with ("" when unknown).</summary>
        public static string ServerCommit { get { Read(); return _server; } }

        public static bool IsDev => Version == "dev";

        /// <summary>"Reborn 0.1.0-rc10", "Reborn dev 8e3ed38" (the login screen's corner).</summary>
        public static string Short => "Reborn " + Version + (IsDev && ClientCommit.Length > 0 ? " " + ClientCommit : "");

        /// <summary>"client 8e3ed38, server d8b2e9d" ("" when neither is known).</summary>
        public static string Commits
        {
            get
            {
                var parts = new List<string>();
                if (ClientCommit.Length > 0) parts.Add("client " + ClientCommit);
                if (ServerCommit.Length > 0) parts.Add("server " + ServerCommit);
                return string.Join(", ", parts);
            }
        }

        /// <summary>"Voyage Century Online: Reborn 0.1.0-rc10 (client 8e3ed38, server d8b2e9d)".</summary>
        public static string Long => Branding.ProductTitle + " " + Version + (Commits.Length > 0 ? " (" + Commits + ")" : "");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void LogAtStart() => Debug.Log("[OpenVCO] " + Long + ", Unity " + Application.unityVersion);

        static void Read()
        {
            if (_read) return;
            _read = true;
            try
            {
                string path = Path.Combine(Application.streamingAssetsPath, FileName);
                if (File.Exists(path)) Parse(File.ReadAllText(path));
#if UNITY_EDITOR
                if (_client.Length == 0) _client = Short7(EditorCommit());
#endif
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] version: " + e.Message); }
        }

        /// <summary>key=value lines; unknown keys are ignored.</summary>
        public static void Parse(string text)
        {
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim(), value = line.Substring(eq + 1).Trim();
                switch (key)
                {
                    case "version": if (value.Length > 0) _version = value; break;
                    case "client": _client = Short7(value); break;
                    case "server": _server = Short7(value); break;
                }
            }
        }

        static string Short7(string commit) => commit == null ? "" : commit.Length > 7 ? commit.Substring(0, 7) : commit;

#if UNITY_EDITOR
        /// <summary>The checkout's HEAD commit, read from .git without running git.</summary>
        static string EditorCommit()
        {
            string git = Path.Combine(Path.GetDirectoryName(Application.dataPath), ".git");
            if (File.Exists(git))   // a worktree: "gitdir: <path>"
            {
                string link = File.ReadAllText(git).Trim();
                if (!link.StartsWith("gitdir:")) return "";
                git = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Application.dataPath), link.Substring(7).Trim()));
            }
            string headFile = Path.Combine(git, "HEAD");
            if (!File.Exists(headFile)) return "";
            string head = File.ReadAllText(headFile).Trim();
            if (!head.StartsWith("ref:")) return head;
            string name = head.Substring(4).Trim();
            foreach (string dir in new[] { git, CommonDir(git) })
            {
                string loose = Path.Combine(dir, name.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(loose)) return File.ReadAllText(loose).Trim();
                string packed = Path.Combine(dir, "packed-refs");
                if (!File.Exists(packed)) continue;
                foreach (string line in File.ReadAllLines(packed))
                    if (line.EndsWith(" " + name)) return line.Substring(0, line.IndexOf(' '));
            }
            return "";
        }

        static string CommonDir(string git)
        {
            string file = Path.Combine(git, "commondir");
            return File.Exists(file) ? Path.GetFullPath(Path.Combine(git, File.ReadAllText(file).Trim())) : git;
        }
#endif
    }
}
