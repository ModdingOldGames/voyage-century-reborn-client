using System.Diagnostics;

// Runs from the NEW package, never from the files it is replacing.
internal static class InstallUpdate
{
    static void Require(bool ok, string error)
    {
        if (!ok) throw new InvalidDataException(error);
    }

    static void CheckStopped(string root)
    {
        var prefix = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                string? exe;
                try { exe = process.MainModule?.FileName; }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
                { continue; }
                Require(exe?.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) != true,
                    "Close the game, local server and HD generator before updating.");
            }
        }
    }

    /// <summary>The folders of game definitions a package may bring. The updater moves files in them that the new version no longer
    /// has to the backup; saves lie beside them in Server/data and are never touched.</summary>
    static readonly string[] Definitions = [Path.Combine("Server","data","game"), Path.Combine("Server","data","i18n"), Path.Combine("Server","data","guides")];

    static string Player(string platform) => platform switch { "win" => "Reborn Game.exe", "osx" => "OpenVCO2007.app", _ => "OpenVCO2007.x86_64" };
    static string ServerExe(string platform) => platform == "win" ? "VoyageCentury.Server.exe" : "VoyageCentury.Server";

    /// <summary>The one rule for what a package may contain (a path inside it). An update stops at anything else before it changes
    /// a file. Installer/release.py holds every finished package against it: ImportAssets --check-package.</summary>
    static bool Allowed(string name, string platform)
    {
        string[] parts = name.Split(Path.DirectorySeparatorChar);
        if (parts[0] == "Server")
            return name == Path.Combine("Server",ServerExe(platform)) || name == Path.Combine("Server","config","emulator.json") ||
                   Definitions.Any(folder => name.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal));
        return parts[0] is "Tools" or "D3D12" or "MonoBleedingEdge" or "OpenVCO2007_Data" or "OpenVCO2007.app" or "Reborn Game_Data"
            || (parts.Length == 1 && (name == Player(platform) || (platform == "win" && name == "OpenVCO2007.exe")
                || name is "UnityCrashHandler64.exe" or "UnityCrashHandler64" or "LAUNCHER-NOTICES.txt"
                or "UnityPlayer.dll" or "UnityPlayer.so" or "dstorage.dll" or "dstoragecore.dll" or "libdecor-0.so.0"
                or "libdecor-cairo.so" or "HD-NOTICES.txt" or "LICENSE-client.txt"));
    }

    /// <summary>What the updater would refuse in this package, for "win", "linux" or "osx".</summary>
    public static List<string> Problems(string payload, string platform)
    {
        var bad = Directory.EnumerateFiles(payload,"*",SearchOption.AllDirectories).Select(f => Path.GetRelativePath(payload,f))
            .Where(name => !Allowed(name,platform)).Select(name => "Unexpected file in package: " + name).ToList();
        foreach (string needed in new[] { Player(platform), Path.Combine("Server",ServerExe(platform)), Path.Combine("Server","config","emulator.json") })
            if (!Path.Exists(Path.Combine(payload,needed))) bad.Add("Missing in package: " + needed);
        return bad;
    }

    public static async Task Run(string root, string payload, Func<string,string,Task> generate, Action<string> log)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        string server = Path.Combine(root, "Server");
        string voyage = Path.Combine(root, "GameData", "voyage");
        string platform = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
        string exe = ServerExe(platform);
        // Windows: the player is "Reborn Game.exe" + "Reborn Game_Data"; OpenVCO2007.exe, the file every shortcut starts, is the
        // launcher. An installation from before the launcher still has the player as OpenVCO2007.exe + OpenVCO2007_Data.
        string player = Player(platform);
        string entry = OperatingSystem.IsWindows() ? "OpenVCO2007.exe" : player;
        Require(File.Exists(Path.Combine(root,"installed.local")) && File.ReadAllText(Path.Combine(root,"installed.local")).Trim() == "0.70"
            && Path.Exists(Path.Combine(root,entry)) && File.Exists(Path.Combine(server,exe))
            && File.Exists(Path.Combine(root,"openvco.json")) && File.Exists(Path.Combine(server,"config","emulator.json"))
            && Directory.Exists(Path.Combine(voyage,"resource","animation_new"))
            && File.Exists(Path.Combine(server,"data","game","generated","summary.json")),
            "Select a complete Reborn installation for this platform.");
        Require(!Path.GetFullPath(root).Equals(payload, StringComparison.OrdinalIgnoreCase)
            && Path.Exists(Path.Combine(payload,player)) && File.Exists(Path.Combine(payload,"Server",exe)),
            "Run the updater from a separate setup package.");
        CheckStopped(root);

        // Only packaged program files, game definitions and generated tables can change.
        // Never install a default config over the player's settings or write to the save tree.
        string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8];
        string backup = Path.Combine(root,"Backups",stamp);
        string stage = Path.Combine(root,".update-" + stamp);
        string game = Path.Combine("Server","data","game");
        string tables = Path.Combine(stage,game,"generated");
        string config = Path.Combine("Server","config","emulator.json");
        var files = new List<string>();
        var replaced = new Stack<string>();
        bool rollbackFailed = false;
        Require(!new DirectoryInfo(Path.Combine(root,"Backups")).Exists ||
                !File.GetAttributes(Path.Combine(root,"Backups")).HasFlag(FileAttributes.ReparsePoint),
            "Use a local Backups folder.");
        try
        {
            log("Preparing the update and rebuilding world data...");
            foreach (var file in Directory.EnumerateFiles(payload,"*",SearchOption.AllDirectories))
            {
                string name = Path.GetRelativePath(payload,file);
                if (name == config) continue;
                Require(Allowed(name,platform), "Unexpected file in package: " + name);
                Copy(file,Path.Combine(stage,name));
            }
            await generate(voyage,tables);
            foreach (string source in Directory.EnumerateFiles(stage,"*",SearchOption.AllDirectories))
            {
                string name = Path.GetRelativePath(stage,source);
                string target = root;
                foreach (string part in name.Split(Path.DirectorySeparatorChar))
                {
                    target = Path.Combine(target,part);
                    if (Path.Exists(target))
                        Require(!File.GetAttributes(target).HasFlag(FileAttributes.ReparsePoint),
                            "Linked program file or folder in destination: " + name);
                }
                files.Add(name);
            }

            CheckStopped(root);
            using var guard = new FileStream(Path.Combine(root,".update.lock"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            log("Backing up saves and settings in Backups/" + stamp);
            foreach (var name in new[] { "openvco.json", "installed.local", config })
                Copy(Path.Combine(root,name),Path.Combine(backup,name));
            if (File.Exists(Path.Combine(root,"launcher.json"))) Copy(Path.Combine(root,"launcher.json"),Path.Combine(backup,"launcher.json"));
            foreach (var file in Directory.EnumerateFiles(Path.Combine(server,"data")))
                Copy(file,Path.Combine(backup,"Server","data",Path.GetFileName(file)));

            CheckStopped(root);
            log("Installing the new player and server...");
            try
            {
                foreach (string name in files)
                {
                    string target = Path.Combine(root,name);
                    string old = Path.Combine(backup,name);
                    string next = Path.Combine(stage,name);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    if (File.Exists(target))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(old)!);
                        File.Replace(next,target,old);
                    }
                    else File.Move(next,target);
                    replaced.Push(name);
                }
                // Game definitions and generated tables of the old version that the new one no longer has: the server would
                // still read them, so they go to the backup.
                var current = new HashSet<string>(files, OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
                foreach (string folder in Definitions.Where(f => Directory.Exists(Path.Combine(root,f))))
                    foreach (string target in Directory.GetFiles(Path.Combine(root,folder),"*",
                                 new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
                    {
                        string name = Path.GetRelativePath(root,target);
                        if (current.Contains(name)) continue;
                        string old = Path.Combine(backup,name);
                        Directory.CreateDirectory(Path.GetDirectoryName(old)!);
                        File.Move(target,old);
                        replaced.Push(name);
                    }
            }
            catch
            {
                foreach (string name in replaced)
                {
                    string target = Path.Combine(root,name);
                    string old = Path.Combine(backup,name);
                    try
                    {
                        if (File.Exists(old)) File.Move(old,target,true);
                        else File.Delete(target);
                    }
                    catch (Exception e)
                    {
                        rollbackFailed = true;
                        log("Unable to restore " + name + " " + e.Message);
                    }
                }
                if (rollbackFailed) log("Keep the backup in Backups/" + stamp + " for manual recovery.");
                throw;
            }
            MergeSettings(Path.Combine(server,exe), Path.Combine(payload,config), Path.Combine(root,config), log);
            RemoveOldPlayerData(root, log);
            log("Updated. Your saves, settings, models and imported textures are unchanged.");
        }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage,true);
        }
    }

    // The player's emulator.json is never replaced. The new server adds the settings it lacks from the packaged
    // default and keeps every existing value (VoyageCentury.Server --merge-config). A failure leaves the file as it was:
    // the server then uses built-in defaults for the missing settings.
    static void MergeSettings(string serverExe, string defaults, string target, Action<string> log)
    {
        try
        {
            var info = new ProcessStartInfo(serverExe)
            {
                WorkingDirectory = Path.GetDirectoryName(serverExe)!,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (string arg in new[] { "--merge-config", defaults, target }) info.ArgumentList.Add(arg);
            using var process = Process.Start(info) ?? throw new InvalidOperationException("The server did not start.");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(60_000))
            {
                process.Kill(true);
                throw new TimeoutException("The settings merge did not finish in time.");
            }
            log(process.ExitCode == 0 ? "Server settings: " + output.Result.Trim()
                : "Server settings kept unchanged; new settings use their defaults. " + error.Result.Trim());
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or TimeoutException)
        {
            log("Server settings kept unchanged; new settings use their defaults. " + e.Message);
        }
    }

    // The player's data folder from before the launcher (rc10 and earlier) once "Reborn Game_Data" is installed: its exe,
    // OpenVCO2007.exe, is the launcher now. Removed only after every new file is in place, so a failed update can roll back.
    static void RemoveOldPlayerData(string root, Action<string> log)
    {
        string old = Path.Combine(root,"OpenVCO2007_Data");
        if (!OperatingSystem.IsWindows() || !Directory.Exists(old) || !Directory.Exists(Path.Combine(root,"Reborn Game_Data"))) return;
        if (File.GetAttributes(old).HasFlag(FileAttributes.ReparsePoint)) return;
        try
        {
            Directory.Delete(old,true);
            log("Removed the old player folder OpenVCO2007_Data (the player is Reborn Game.exe; OpenVCO2007.exe opens the launcher).");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log("Could not remove the old player folder OpenVCO2007_Data; delete it by hand. " + e.Message);
        }
    }

    static void Copy(string from,string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Copy(from,to);
    }
}
