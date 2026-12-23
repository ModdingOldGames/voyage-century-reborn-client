using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace Reborn.Launcher.Core;

/// <summary>A Windows Reborn installation: the launcher (OpenVCO2007.exe, the path every shortcut starts), the Unity player
/// ("Reborn Game.exe" + "Reborn Game_Data"), Server, Tools, GameData, openvco.json and installed.local.</summary>
public sealed class Installation(string root)
{
    public const string LauncherExe = "OpenVCO2007.exe";
    public const string GameExe = "Reborn Game.exe";
    public const string GameData = "Reborn Game_Data";
    /// <summary>The player's old name (rc10 and earlier); an update replaces the exe with the launcher and removes the data folder.</summary>
    public const string OldGameData = "OpenVCO2007_Data";
    public const string AppBaseId = "VoyageCenturyReborn";

    public string Root { get; } = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
    public string GamePath => Path.Combine(Root, GameExe);
    public string Profile => Path.Combine(Root, "openvco.json");
    public string ServerExe => Path.Combine(Root, "Server", "VoyageCentury.Server.exe");
    public string HdGenerator => Path.Combine(Root, "Tools", "GenerateHD.exe");
    public string HdFolder => Path.Combine(Root, "GameData", "HD");
    public bool IsInstalled => File.Exists(Path.Combine(Root, "installed.local"));
    /// <summary>False for an installation from before the launcher (rc10 and earlier): its OpenVCO2007.exe is the game itself.</summary>
    public bool HasLauncher => File.Exists(GamePath);
    /// <summary>The player: "Reborn Game.exe", or the old OpenVCO2007.exe of an installation from before the launcher.</summary>
    public string PlayerPath => HasLauncher || !Directory.Exists(Path.Combine(Root, OldGameData)) ? GamePath : Path.Combine(Root, LauncherExe);

    /// <summary>The version stamp of the installed player (StreamingAssets/version.txt "version=..."), else the version the
    /// setup recorded in this folder's uninstall entry, else null.</summary>
    public ReleaseVersion? InstalledVersion(out string source)
    {
        foreach (string data in new[] { GameData, OldGameData })
        {
            string stamp = Path.Combine(Root, data, "StreamingAssets", "version.txt");
            if (ReadStamp(stamp) is { } v) { source = "version stamp"; return v; }
        }
        if (RegistryVersion() is { } r) { source = "setup"; return r; }
        source = "unknown";
        return null;
    }

    public static ReleaseVersion? ReadStamp(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            foreach (string line in File.ReadAllLines(path))
                if (line.Trim().StartsWith("version=")) return ReleaseVersion.Parse(line.Trim()["version=".Length..]);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return null;
    }

    /// <summary>The installer's per-folder uninstall entry (HKCU, Inno Setup "&lt;AppBaseId&gt;[-hash]_is1") for this folder.</summary>
    public ReleaseVersion? RegistryVersion()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
            if (key == null) return null;
            foreach (string name in key.GetSubKeyNames())
            {
                if (!name.StartsWith(AppBaseId, StringComparison.OrdinalIgnoreCase) || !name.EndsWith("_is1")) continue;
                using var entry = key.OpenSubKey(name);
                if (entry?.GetValue("Inno Setup: App Path") is string path && SamePath(path, Root))
                    return ReleaseVersion.Parse(entry.GetValue("DisplayVersion") as string);
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { }
        return null;
    }

    static bool SamePath(string a, string b)
    {
        try { return string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
    }

    /// <summary>Start Game: the player, as the Start menu shortcut used to start it (working folder = installation). The player
    /// starts the local server itself (openvco.json AutoStartLocalServer).</summary>
    public Process StartGame() =>
        Process.Start(new ProcessStartInfo(PlayerPath) { WorkingDirectory = Root, UseShellExecute = false })
        ?? throw new InvalidOperationException("The game did not start.");

    public void StartHdGenerator() =>
        Process.Start(new ProcessStartInfo(HdGenerator) { WorkingDirectory = Root, UseShellExecute = true });

    /// <summary>Programs running from this installation (player, server, HD generator, a second launcher), except this process.</summary>
    public List<(int Id, string Name, string Path)> RunningPrograms()
    {
        var list = new List<(int, string, string)>();
        string prefix = Root + Path.DirectorySeparatorChar;
        int self = Environment.ProcessId;
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                if (p.Id == self) continue;
                string? exe;
                try { exe = p.MainModule?.FileName; }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { continue; }
                if (exe != null && exe.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) list.Add((p.Id, Path.GetFileName(exe), exe));
            }
        }
        return list;
    }

    /// <summary>Stops this installation's local server the way Stop-Server.cmd does: sets its named event
    /// OpenVCO.Server.Stop.&lt;list port&gt; (the server saves accounts and the population, then exits) and waits. Only signals
    /// when a server from this folder runs, so another installation's server on the same port is never stopped.</summary>
    public bool StopServer(TimeSpan timeout)
    {
        var servers = RunningPrograms().Where(p => SamePath(p.Path, ServerExe)).ToList();
        if (servers.Count == 0) return true;
        int port = ReadProfile()?["ListPort"]?.GetValue<int>() ?? 3000;
        if (EventWaitHandle.TryOpenExisting("OpenVCO.Server.Stop." + port, out var stop)) using (stop) stop.Set();
        var deadline = DateTime.UtcNow + timeout;
        foreach (var (id, _, _) in servers)
        {
            try
            {
                using var p = Process.GetProcessById(id);
                int left = (int)Math.Max(0, (deadline - DateTime.UtcNow).TotalMilliseconds);
                if (!p.WaitForExit(left)) return false;
            }
            catch (ArgumentException) { } // exited already
        }
        return true;
    }

    public JsonObject? ReadProfile()
    {
        try { return File.Exists(Profile) ? JsonNode.Parse(File.ReadAllText(Profile)) as JsonObject : null; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Changes keys of openvco.json and keeps every other key and value (the game writes the same file).</summary>
    public void UpdateProfile(Action<JsonObject> change)
    {
        var profile = ReadProfile() ?? throw new IOException("openvco.json is missing or damaged; start the game once to recreate it.");
        string before = profile.ToJsonString();
        change(profile);
        if (profile.ToJsonString() == before) return;
        string temp = Profile + ".launcher";
        File.WriteAllText(temp, profile.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, Profile, true);
    }
}
