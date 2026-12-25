using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using Reborn.Launcher.Core;

namespace Reborn.Launcher.UI;

/// <summary>Installs a verified update. The launcher lives in the folder being updated, so it copies itself to a temporary
/// folder and runs from there ("--apply"): waits for the launcher to close, runs the setup silently in update mode on the
/// installation folder (saves, openvco.json and emulator.json kept, a dated backup in Backups), then starts the new launcher.</summary>
public static class UpdateApplier
{
    public const string TempPrefix = "VoyageCenturyRebornUpdate-";

    public static void Launch(string installer, string sha256, string root, string version)
    {
        string dir = Path.Combine(Path.GetTempPath(), TempPrefix + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(dir);
        string copy = Path.Combine(dir, "Voyage Century Reborn Update.exe");
        File.Copy(Environment.ProcessPath!, copy);
        var info = new ProcessStartInfo(copy) { UseShellExecute = false, WorkingDirectory = dir };
        foreach (string a in new[] { "--apply", installer, "--sha256", sha256, "--dir", root, "--version", version, "--wait", Environment.ProcessId.ToString() })
            info.ArgumentList.Add(a);
        Process.Start(info);
    }

    /// <summary>Removes the temporary copies of earlier updates.</summary>
    public static void CleanTemp()
    {
        try
        {
            foreach (string dir in Directory.EnumerateDirectories(Path.GetTempPath(), TempPrefix + "*"))
                if (!Environment.ProcessPath!.StartsWith(dir, StringComparison.OrdinalIgnoreCase))
                    try { Directory.Delete(dir, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static int Run(Dictionary<string, string> a)
    {
        string installer = a["--apply"], root = a["--dir"], version = a["--version"], sha = a.GetValueOrDefault("--sha256", "");
        var form = Window(version);
        int result = 1;
        form.Shown += async (_, _) =>
        {
            string? failure = await Task.Run(() => Apply(installer, sha, root, version, a.GetValueOrDefault("--wait")));
            result = failure == null ? 0 : 1;
            if (failure != null) Ask.Message(form, form.Text, failure);
            // after a failed update from before the launcher OpenVCO2007.exe is still the old game: do not start it
            if (OpensLauncher(root)) try
            {
                var info = new ProcessStartInfo(Path.Combine(root, Installation.LauncherExe)) { WorkingDirectory = root, UseShellExecute = false };
                if (failure == null) { info.ArgumentList.Add("--updated"); info.ArgumentList.Add(version); }
                Process.Start(info);
            }
            catch (System.ComponentModel.Win32Exception e) { Ask.Message(form, form.Text, "Start the game from the Start menu. " + e.Message); }
            form.Close();
        };
        Application.Run(form);
        return result;
    }

    /// <summary>The window shown while the update installs.</summary>
    internal static Form Window(string version)
    {
        var form = new Form
        {
            Text = "Updating Voyage Century Reborn", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = true,
            StartPosition = FormStartPosition.CenterScreen, ClientSize = new Size(480, 120), ControlBox = false,
        };
        var scaling = new Scaling(form);
        form.Font = scaling.Font("Segoe UI", 9.5f);
        var label = new Label { Bounds = new Rectangle(16, 14, 448, 54), Text = "Installing version " + version + ".\nYour characters, bots and settings are kept; a backup goes to the Backups folder." };
        var bar = new ProgressBar { Bounds = new Rectangle(16, 76, 448, 22), Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 30 };
        form.Controls.AddRange([label, bar]);
        scaling.Apply(form);
        return form;
    }

    internal static bool OpensLauncher(string root) => new Installation(root).HasLauncher;

    /// <summary>Null when the update installed, else the message for the player.</summary>
    static string? Apply(string installer, string sha, string root, string version, string? waitPid)
    {
        try
        {
            if (int.TryParse(waitPid, out int pid))
                try { using var p = Process.GetProcessById(pid); p.WaitForExit(60_000); } catch (ArgumentException) { }
            if (sha.Length > 0 && Checksums.HashFileAsync(installer).GetAwaiter().GetResult() != sha)
                return "The downloaded setup changed after it was checked. Nothing was installed.";
            string log = Path.Combine(Path.GetDirectoryName(installer)!, "setup-" + version + ".log");
            var info = new ProcessStartInfo(installer) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(installer)! };
            foreach (string arg in new[] { "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/UPDATE=1", "/DIR=" + root, "/LOG=" + log })
                info.ArgumentList.Add(arg);
            using var setup = Process.Start(info) ?? throw new InvalidOperationException("The setup did not start.");
            setup.WaitForExit();
            if (setup.ExitCode != 0)
                return "The update did not install (setup exit code " + setup.ExitCode + "). Your game is unchanged or restored from the backup. "
                    + "See update.log in " + root + " and " + log + ".";
            try { Directory.Delete(Path.GetDirectoryName(installer)!, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return "The update did not install: " + e.Message;
        }
    }
}
