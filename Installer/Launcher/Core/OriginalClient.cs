using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Reborn.Launcher.Core;

/// <summary>The player's own English Voyage Century Online 0.70 installation: validation (as setup does it, links resolved)
/// and the folder of its launcher voyagecentury.exe, whose pictures the launcher shows.</summary>
public static class OriginalClient
{
    static readonly string[] Required = ["ini", "UI", "MODELS", "TEXTURES", "animation_new", "sound"];

    /// <summary>The voyage folder for a voyage folder or its parent, with junctions, symbolic links and subst drives
    /// resolved; null with a reason when it is no complete 0.70 installation.</summary>
    public static string? Validate(string? path, out string error)
    {
        error = "";
        if (string.IsNullOrWhiteSpace(path)) { error = "Select the 0.70 voyage folder or its parent."; return null; }
        string? dir = FinalDirectory(path.Trim().Trim('"'));
        if (dir == null) { error = "The folder does not exist."; return null; }
        if (!Directory.Exists(Path.Combine(dir, "resource")) && FinalDirectory(Path.Combine(dir, "voyage")) is { } voyage) dir = voyage;
        foreach (string sub in Required)
            if (!Directory.Exists(Path.Combine(dir, "resource", sub)))
            {
                error = "Not a complete 0.70 installation: resource\\" + sub + " is missing in " + dir + ".";
                return null;
            }
        return dir;
    }

    /// <summary>The 0.70 launcher (voyagecentury.exe) beside or above the voyage folder.</summary>
    public static string? LauncherExe(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return null;
        foreach (string dir in new[] { folder, Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folder)) ?? "" })
        {
            string exe = Path.Combine(dir, "voyagecentury.exe");
            if (dir.Length > 0 && File.Exists(exe)) return exe;
        }
        return null;
    }

    /// <summary>The 0.70 installation whose pictures this Reborn installation can show, without asking (an update from before the
    /// launcher has no launcher.json): what its settings know (ClientPath in openvco.json and the server's emulator.json; the
    /// installer points both at its copy in GameData, which has no voyagecentury.exe and is skipped), then a 0.70 folder
    /// beside the installation, then <see cref="Find"/> and the usual folders of every fixed drive.</summary>
    public static string? FindFor(Installation install, bool searchComputer = true)
    {
        static string? WithPictures(string? dir) => dir != null && Validate(dir, out _) is { } ok && LauncherExe(ok) != null ? ok : null;
        foreach (string file in new[] { install.Profile, Path.Combine(install.Root, "Server", "config", "emulator.json") })
            if (WithPictures(ClientPath(file)) is { } known) return known;
        string? parent = install.Root;
        for (int i = 0; i < 2 && (parent = Path.GetDirectoryName(parent)) != null; i++)
            foreach (string name in FolderNames)
                if (WithPictures(Path.Combine(parent, name)) is { } beside) return beside;
        if (!searchComputer) return null;
        if (WithPictures(Find()) is { } found) return found;
        foreach (var drive in DriveInfo.GetDrives())
        {
            try { if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue; } catch (IOException) { continue; }
            foreach (string folder in new[] { "", "Games", "Program Files (x86)", @"Program Files (x86)\IGG", "Program Files" })
                foreach (string name in FolderNames)
                    if (WithPictures(Path.Combine(drive.Name, folder, name)) is { } usual) return usual;
        }
        return null;
    }

    static readonly string[] FolderNames = ["Voyage Century Online 0.70", "Voyage Century Online", "VCO 0.70", "Voyage Century 0.70"];

    static string? ClientPath(string json)
    {
        try
        {
            return File.Exists(json) && System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(json)) is System.Text.Json.Nodes.JsonObject o
                && o["ClientPath"] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue(out string? path) && path.Length > 0 ? path : null;
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>A 0.70 installation the launcher can find without asking: a "Voyage Century" uninstall entry, then the usual folder.</summary>
    public static string? Find()
    {
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    using var key = baseKey.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
                    if (key == null) continue;
                    foreach (string name in key.GetSubKeyNames())
                    {
                        if (name.StartsWith(Installation.AppBaseId, StringComparison.OrdinalIgnoreCase)) continue;
                        using var entry = key.OpenSubKey(name);
                        if (entry?.GetValue("DisplayName") is not string display || !display.Contains("Voyage Century", StringComparison.OrdinalIgnoreCase)
                            || display.Contains("Reborn", StringComparison.OrdinalIgnoreCase)) continue;
                        foreach (string value in new[] { "InstallLocation", "Inno Setup: App Path" })
                            if (entry.GetValue(value) is string dir && Validate(dir, out _) is { } ok && LauncherExe(ok) != null) return ok;
                    }
                }
                catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { }
            }
        foreach (string guess in new[] { @"C:\Games\Voyage Century Online 0.70", @"C:\Program Files (x86)\Voyage Century Online 0.70", @"C:\Program Files (x86)\IGG\Voyage Century Online" })
            if (Validate(guess, out _) is { } ok) return ok;
        return null;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, char[] path, uint size, uint flags);

    /// <summary>The real folder behind a path (junctions, symbolic links, subst and mapped drives resolved), null when it is no folder.</summary>
    public static string? FinalDirectory(string path)
    {
        if (!Directory.Exists(path)) return null;
        // OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS opens a folder; share read/write/delete
        using var h = CreateFileW(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)), 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
        if (h.IsInvalid) return Path.GetFullPath(path);
        var buffer = new char[32768];
        uint n = GetFinalPathNameByHandleW(h, buffer, (uint)buffer.Length, 0);
        if (n == 0 || n >= buffer.Length) return Path.GetFullPath(path);
        string s = new(buffer, 0, (int)n);
        if (s.StartsWith(@"\\?\UNC\")) s = @"\\" + s[8..];
        else if (s.StartsWith(@"\\?\")) s = s[4..];
        return Directory.Exists(s) ? s : null;
    }
}
