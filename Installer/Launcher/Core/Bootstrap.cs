using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Reborn.Launcher.Core;

/// <summary>The standalone launcher's first-time install: the original English Voyage Century Online 0.70 client (from the
/// player's own installation, or the setup file from ModDB unpacked without running it), then the newest signed Reborn setup
/// run silently as a new installation.</summary>
public static class Bootstrap
{
    /// <summary>The 0.70 client on ModDB: vc_setup_0.70.exe, Inno Setup 5.1.7, 1,668,340,302 bytes, MD5
    /// ad982241b15f6019929b61946ee93a20 (as ModDB lists it). ModDB serves it only through a browser (Cloudflare check,
    /// mirror page), so the launcher opens the page and waits for the file in the Downloads folder.</summary>
    public const string ModDbPage = "https://www.moddb.com/games/voyage-century-online/downloads/game-client-0-70";
    public const string SetupName = "vc_setup_0.70.exe";
    public const long SetupSize = 1_668_340_302;
    public const string SetupSha256 = "2c8cf3ef9d5b245fe741033ce979fe282ef71b65c1766cbe4ca52b77ad1aee2e";
    /// <summary>Unpacked 0.70 client, about 4.6 GB.</summary>
    public const long UnpackedSize = 4_600_000_000;
    /// <summary>Reborn after setup (program, copied 0.70 resources, generated world) besides the setup file, about 6 GB.</summary>
    public const long RebornSize = 6_500_000_000;
    public const string RebornFolder = "Reborn", OriginalFolder = "Voyage Century Online 0.70";
    /// <summary>Written into the unpacked 0.70 folder once every file is in place; only such a folder is reused.</summary>
    public const string UnpackedMarker = "unpacked-by-reborn-launcher.txt";
    const long UnpackedMinimum = 4_500_000_000;

    /// <summary>The voyage folder of a complete earlier unpack in folder, else null.</summary>
    public static string? Unpacked(string folder) =>
        File.Exists(Path.Combine(folder, UnpackedMarker)) ? OriginalClient.Validate(folder, out _) : null;
    /// <summary>Tests only: the folder watched for the downloaded 0.70 setup instead of the user's Downloads folder.</summary>
    public const string DownloadsOverride = "REBORN_LAUNCHER_DOWNLOADS";

    public static string DefaultLocation => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Games", "Voyage Century Reborn");

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

    public static string DownloadsFolder()
    {
        if (Environment.GetEnvironmentVariable(DownloadsOverride) is { Length: > 0 } o) return o;
        if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out IntPtr p) == 0)
        {
            try { return Marshal.PtrToStringUni(p)!; } finally { Marshal.FreeCoTaskMem(p); }
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    /// <summary>A finished download of the 0.70 setup in the folder ("vc_setup_0.70.exe", "vc_setup_0.70 (1).exe", ...,
    /// exact size; browsers keep unfinished downloads under another name).</summary>
    public static string? FindSetup(string folder)
    {
        try
        {
            foreach (string f in Directory.EnumerateFiles(folder, "vc_setup_0.70*.exe"))
                if (new FileInfo(f).Length == SetupSize && !Locked(f)) return f;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }

    static bool Locked(string f)
    {
        try { using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read); return false; }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
    }

    public static async Task<bool> IsGenuineSetupAsync(string path, CancellationToken ct) =>
        new FileInfo(path).Length == SetupSize && await Checksums.HashFileAsync(path, ct) == SetupSha256;

    /// <summary>The innoextract.exe built into a release launcher, written to a temporary folder; null in a build without it.</summary>
    public static string? InnoExtract()
    {
        using var s = typeof(Bootstrap).Assembly.GetManifestResourceStream("innoextract.exe");
        if (s == null) return null;
        string dir = Path.Combine(Path.GetTempPath(), "VoyageCenturyRebornSetup");
        Directory.CreateDirectory(dir);
        string exe = Path.Combine(dir, "innoextract.exe");
        using (var f = new FileStream(exe, FileMode.Create, FileAccess.Write)) s.CopyTo(f);
        return exe;
    }

    /// <summary>Unpacks the 0.70 setup's program folder ("app") into target with innoextract: the setup is never run and
    /// nothing is written to the registry. Reports 0..1. A cancelled or failed run leaves no partial folder behind.</summary>
    public static async Task UnpackAsync(string innoextract, string setup, string target, IProgress<double> progress, CancellationToken ct)
    {
        string work = target + ".unpacking";
        if (Directory.Exists(work)) Directory.Delete(work, true);
        Directory.CreateDirectory(work);
        var info = new ProcessStartInfo(innoextract) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        // no "--timestamps none": innoextract 1.9 for Windows then writes every file empty
        foreach (string a in new[] { "--extract", "--silent", "--progress=0", "--include", "app", "--output-dir", work, setup })
            info.ArgumentList.Add(a);
        using var process = Process.Start(info) ?? throw new IOException("innoextract did not start.");
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            while (!process.HasExited)
            {
                await Task.Delay(1000, ct);
                progress.Report(Math.Min(0.99, FolderSize(work) / (double)UnpackedSize));
            }
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(true); process.WaitForExit(10_000); } catch (InvalidOperationException) { }
            TryDelete(work);
            throw;
        }
        if (process.ExitCode != 0)
        {
            TryDelete(work);
            throw new IOException("Unpacking the 0.70 setup failed (innoextract " + process.ExitCode + "): " + (await errors + await output).Trim());
        }
        string app = Path.Combine(work, "app");
        if (OriginalClient.Validate(app, out string error) == null) { TryDelete(work); throw new IOException("The unpacked 0.70 files are incomplete. " + error); }
        long size = FolderSize(app);
        if (size < UnpackedMinimum) { TryDelete(work); throw new IOException("The unpacked 0.70 files are incomplete (" + Gb(size) + " instead of about " + Gb(UnpackedSize) + ")."); }
        File.WriteAllText(Path.Combine(app, UnpackedMarker), SetupSha256 + "\n");
        if (Directory.Exists(target)) Directory.Delete(target, true);
        Directory.Move(app, target);
        TryDelete(work);
        progress.Report(1);
    }

    static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static long FolderSize(string dir)
    {
        long n = 0;
        try
        {
            foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                n += f.Length;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return n;
    }

    /// <summary>Free space missing per drive (empty when everything fits), for the 0.70 unpack and Reborn in location and the
    /// Reborn setup download in the update cache.</summary>
    public static List<string> MissingSpace(string location, bool unpack070, long setupBytes, string cache)
    {
        var need = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        void Add(string path, long bytes) { string root = Path.GetPathRoot(Path.GetFullPath(path))!; need[root] = need.GetValueOrDefault(root) + bytes; }
        Add(location, RebornSize + (unpack070 ? UnpackedSize : 0));
        Add(cache, setupBytes);
        var missing = new List<string>();
        foreach (var (root, bytes) in need)
        {
            try
            {
                long free = new DriveInfo(root).AvailableFreeSpace;
                if (free < bytes) missing.Add(root + " needs " + Gb(bytes) + " free, has " + Gb(free));
            }
            catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { missing.Add(root + " is not available"); }
        }
        return missing;
    }

    public static string Gb(long bytes) => (bytes / 1e9).ToString("0.0") + " GB";

    /// <summary>A Reborn installation found on this computer. HasLauncher is false for rc10 and earlier, whose OpenVCO2007.exe is
    /// the game itself: such an installation is updated, never opened as if it had a launcher.</summary>
    public sealed record Existing(string Folder, string Version, bool HasLauncher);

    /// <summary>Reborn installations of this user: the setup's uninstall entries and the folders setup and launcher suggest.</summary>
    public static List<Existing> Installed()
    {
        var entries = new List<(string, string?)>();
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
            foreach (string name in key?.GetSubKeyNames() ?? [])
            {
                if (!name.StartsWith(Installation.AppBaseId, StringComparison.OrdinalIgnoreCase) || !name.EndsWith("_is1")) continue;
                using var entry = key!.OpenSubKey(name);
                if (entry?.GetValue("Inno Setup: App Path") is string dir) entries.Add((dir, entry.GetValue("DisplayVersion") as string));
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { }
        entries.Add((Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Voyage Century Reborn"), null));
        entries.Add((Path.Combine(DefaultLocation, RebornFolder), null));
        return Installed(entries);
    }

    /// <summary>The entries that still are installations, one per folder: those with a launcher first, then the newest version.</summary>
    public static List<Existing> Installed(IEnumerable<(string Folder, string? Version)> entries)
    {
        var list = new List<Existing>();
        foreach (var (dir, version) in entries)
            if (Describe(dir, version) is { } e && !list.Any(x => x.Folder.Equals(e.Folder, StringComparison.OrdinalIgnoreCase))) list.Add(e);
        return [.. list.OrderByDescending(e => e.HasLauncher).ThenByDescending(e => ReleaseVersion.Parse(e.Version))];
    }

    /// <summary>The Reborn installation in a folder, null when there is none.</summary>
    public static Existing? Describe(string folder, string? version = null)
    {
        try
        {
            var install = new Installation(folder);
            return install.IsInstalled ? new(install.Root, install.InstalledVersion(out _)?.Text ?? version ?? "", install.HasLauncher) : null;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException) { return null; }
    }

    /// <summary>Runs the Reborn setup silently as a new installation; returns its exit code.</summary>
    public static async Task<int> RunSetupAsync(string setup, string rebornFolder, string voyage, string log)
    {
        var info = new ProcessStartInfo(setup) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(setup)! };
        foreach (string a in new[] { "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/DIR=" + rebornFolder, "/VOYAGE=" + voyage, "/LOG=" + log })
            info.ArgumentList.Add(a);
        using var process = Process.Start(info) ?? throw new IOException("The Reborn setup did not start.");
        await process.WaitForExitAsync();
        return process.ExitCode;
    }
}
