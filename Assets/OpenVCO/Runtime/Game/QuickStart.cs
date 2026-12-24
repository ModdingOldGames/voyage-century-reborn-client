using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using OpenVCO.Net;
using UnityEngine;

namespace OpenVCO.Game
{
    /// <summary>One start state: who logs in and where the character is put (server "/devstate", offline server only).</summary>
    [Serializable]
    public sealed class QuickStartPreset
    {
        public string Name = "";
        /// <summary>Account to log in with (a missing character is created); empty = the saved account.</summary>
        public string Account = "";
        /// <summary>Scene id; 0 = stay where the character is.</summary>
        public int Scene;
        /// <summary>"x,z"; empty = the scene's arrival point.</summary>
        public string Pos = "";
        public bool Sea;
        /// <summary>-1 = the world clock / weather.</summary>
        public int Hour = -1, Weather = -1;
        /// <summary>Fighting skill level to reach; 0 = unchanged. Money -1 = unchanged.</summary>
        public int Level, Money = -1;
        /// <summary>Playerbots for this run; -1 = the saved setting.</summary>
        public int Bots = -1;
        /// <summary>Repair the ship to full hull.</summary>
        public bool Repair = true;
        /// <summary>A character created for an empty account is female (woman rig, female head; "-female" on the command line).</summary>
        public bool Female;

        public QuickStartPreset Copy() => (QuickStartPreset)MemberwiseClone();

        /// <summary>The server command that applies the state in one step.</summary>
        public string DevStateCommand()
        {
            var parts = new List<string> { "/devstate" };
            if (Scene > 0) parts.Add("scene=" + Scene.ToString(CultureInfo.InvariantCulture));
            if (!string.IsNullOrWhiteSpace(Pos)) parts.Add("pos=" + Pos.Replace(" ", ""));
            if (Sea) parts.Add("sea=1");
            if (Hour >= 0) parts.Add("hour=" + Hour.ToString(CultureInfo.InvariantCulture));
            if (Weather >= 0) parts.Add("weather=" + Weather.ToString(CultureInfo.InvariantCulture));
            if (Level > 0) parts.Add("level=" + Level.ToString(CultureInfo.InvariantCulture));
            if (Money >= 0) parts.Add("money=" + Money.ToString(CultureInfo.InvariantCulture));
            if (Repair) parts.Add("repair=1");
            return parts.Count > 1 ? string.Join(" ", parts) : null;
        }
    }

    [Serializable]
    public sealed class QuickStartFile
    {
        public string Active = "";
        public List<QuickStartPreset> Presets = new List<QuickStartPreset>();
    }

    /// <summary>
    /// Quick Start: boots straight into a test state instead of clicking through login, server, character select and GM
    /// commands. Sources, first match wins: player command line "-quickstart &lt;name&gt;" (built-in or from
    /// "-quickstart-file &lt;json&gt;"), the single options -scene / -pos x,z / -sea / -hour / -weather / -level / -money
    /// (with -account / -bots as before), or in the Editor the active preset of UserSettings/OpenVCOQuickStart.json (window
    /// OpenVCO &gt; Quick Start). With a preset the login is automatic and, once in the world, "/devstate ..." is sent to the
    /// offline server this client spawned (never to a remote server). "Continue" restarts where the last session was
    /// (persistentDataPath/quickstart-last.json, written on every scene entry).
    /// </summary>
    public static class QuickStart
    {
        public const string ContinueName = "Continue where I left off";

        public static IReadOnlyList<QuickStartPreset> BuiltIn => new List<QuickStartPreset>
        {
            new QuickStartPreset { Name = "Athens Port", Scene = 1024002, Pos = "45.4,-16.2", Hour = 12, Weather = 3 },
            new QuickStartPreset { Name = "Athens Suburb terrain", Scene = 1024999, Pos = "100,21.6", Hour = 12, Weather = 3 },
            new QuickStartPreset { Name = "Offshore sea fight", Scene = 1024003, Pos = "200,360", Sea = true, Hour = 12, Weather = 3, Level = 10 },
            new QuickStartPreset { Name = "World map sailing", Scene = 1000001, Pos = "320,-300", Sea = true, Hour = 12, Weather = 3 },
            new QuickStartPreset { Name = "Seward", Scene = 1603001, Hour = 12, Weather = 3 },
            new QuickStartPreset { Name = "Hurricane beach", Scene = 1601002, Hour = 12, Weather = 3, Level = 30 },
            new QuickStartPreset { Name = "Arena", Scene = 1602401, Hour = 12, Weather = 3, Level = 20 },
            new QuickStartPreset { Name = "Colony", Scene = 1701001, Hour = 12, Weather = 3 },
        };

        static bool _resolved, _testRun;
        static QuickStartPreset _active;

        /// <summary>The preset of this run, or null for the normal login flow.</summary>
        public static QuickStartPreset Active
        {
            get
            {
                if (!_resolved) { _resolved = true; _testRun = IsTestRun(OpenVCO.Core.ClientArgs.All); _active = Resolve(); if (_active != null) Debug.Log("[OpenVCO] quick start: " + _active.Name); }
                return _active;
            }
        }

        /// <summary>A run whose account, server or place comes from the command line: "Continue" keeps the player's own
        /// last session. "-quickstart continue" by itself is that session going on.</summary>
        static bool IsTestRun(string[] args)
        {
            foreach (string a in new[] { "-account", "-listport", "-scene", "-quickstart-file" }) if (Array.IndexOf(args, a) >= 0) return true;
            return Arg(args, "-quickstart") is string name && !IsContinue(name);
        }

        static bool IsContinue(string name) => name.Equals(ContinueName, StringComparison.OrdinalIgnoreCase) || name.Equals("continue", StringComparison.OrdinalIgnoreCase);

        static string Arg(string[] args, string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        public static string EditorFilePath => Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "UserSettings", "OpenVCOQuickStart.json");
        static string LastPath => Path.Combine(Application.persistentDataPath, "quickstart-last.json");

        public static QuickStartFile LoadFile(string path)
        {
            try { return File.Exists(path) ? JsonUtility.FromJson<QuickStartFile>(File.ReadAllText(path)) : null; }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] quick start file " + path + ": " + e.Message); return null; }
        }

        public static QuickStartPreset Find(string name, QuickStartFile file)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (IsContinue(name)) return Last();
            if (file != null) foreach (var p in file.Presets) if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return p.Copy();
            foreach (var p in BuiltIn) if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return p.Copy();
            return null;
        }

        static QuickStartPreset Resolve()
        {
            var args = OpenVCO.Core.ClientArgs.All;
            var file = Arg(args, "-quickstart-file") is string fp ? LoadFile(fp) : null;
            if (Arg(args, "-quickstart") is string name)
            {
                var p = Find(name, file);
                if (p == null) Debug.LogWarning("[OpenVCO] quick start preset not found: " + name);
                return p;
            }
            if (file != null && !string.IsNullOrEmpty(file.Active)) return Find(file.Active, file);
            if (Arg(args, "-scene") is string scene)
            {
                var p = new QuickStartPreset { Name = "command line" };
                int.TryParse(scene, NumberStyles.Integer, CultureInfo.InvariantCulture, out p.Scene);
                p.Pos = Arg(args, "-pos") ?? "";
                p.Sea = Array.IndexOf(args, "-sea") >= 0;
                if (int.TryParse(Arg(args, "-hour"), out int h)) p.Hour = h;
                if (int.TryParse(Arg(args, "-weather"), out int w)) p.Weather = w;
                if (int.TryParse(Arg(args, "-level"), out int l)) p.Level = l;
                if (int.TryParse(Arg(args, "-money"), out int m)) p.Money = m;
                return p;
            }
            if (Application.isEditor)
            {
                var ed = LoadFile(EditorFilePath);
                if (ed != null && !string.IsNullOrEmpty(ed.Active)) return Find(ed.Active, ed);
            }
            return null;
        }

        static QuickStartPreset Last()
        {
            try
            {
                if (File.Exists(LastPath))
                {
                    var p = JsonUtility.FromJson<QuickStartPreset>(File.ReadAllText(LastPath));
                    p.Name = ContinueName;
                    return p;
                }
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] quick start last state: " + e.Message); }
            return null;
        }

        /// <summary>Remembers where the character is (the "Continue" preset); not in a run started for a test.</summary>
        public static void RememberLast(int scene, float x, float z, bool sea)
        {
            _ = Active; // resolves the command line
            if (scene <= 0 || _testRun) return;
            try
            {
                var p = new QuickStartPreset
                {
                    Name = ContinueName, Scene = scene, Sea = sea, Repair = false,
                    Pos = x.ToString("0.#", CultureInfo.InvariantCulture) + "," + z.ToString("0.#", CultureInfo.InvariantCulture),
                    Account = Core.ClientConfig.Current.Account,
                };
                File.WriteAllText(LastPath, JsonUtility.ToJson(p, true));
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO] quick start last state: " + e.Message); }
        }
    }

    /// <summary>Sends the active preset's /devstate once the character is in the world (offline server only) and keeps the
    /// "Continue" state up to date.</summary>
    public sealed class QuickStartRunner : MonoBehaviour
    {
        bool _applied;
        int _lastScene;
        float _nextSave;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            var go = new GameObject("[OpenVCO QuickStart]");
            DontDestroyOnLoad(go);
            go.AddComponent<QuickStartRunner>();
        }

        void Update()
        {
            var session = NetSession.Instance;
            var c = session != null ? session.Client : null;
            if (c == null || c.State != OpenVCO.Client.ClientState.InWorld || c.World.SceneId == 0) return;
            var preset = QuickStart.Active;
            if (!_applied && preset != null)
            {
                _applied = true;
                string cmd = preset.DevStateCommand();
                if (cmd != null && Core.ClientConfig.Current.OfflineMode)
                {
                    c.Say(cmd);
                    Debug.Log("[OpenVCO] quick start: " + cmd);
                    // /devstate is a GM command: the local server takes it with Options "Enable cheats (local game only)" on
                    if (!Core.ClientConfig.Current.EnableCheats)
                        Debug.LogWarning("[OpenVCO] quick start: cheats are off (Control Panel > GAME FUNCTIONS > Enable cheats), the server may refuse /devstate");
                }
                else if (cmd != null) Debug.LogWarning("[OpenVCO] quick start: not offline, /devstate not sent");
            }
            var self = c.World.Self;
            if (self == null) return;
            if (c.World.SceneId != _lastScene || Time.unscaledTime >= _nextSave)
            {
                _lastScene = c.World.SceneId;
                _nextSave = Time.unscaledTime + 30f;
                QuickStart.RememberLast(c.World.SceneId, self.X, self.Z, UI.UiData.AtSea);
            }
        }
    }
}
