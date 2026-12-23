using System.Reflection;
using System.Windows.Forms;
using Reborn.Launcher.Core;
using Reborn.Launcher.UI;

namespace Reborn.Launcher;

public static class Program
{
    public static string Version =>
        typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0";

    /// <summary>Downloaded updates (deleted after a successful update).</summary>
    public static string UpdateCache => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Voyage Century Reborn", "Updates");

    [STAThread]
    static int Main(string[] args)
    {
        var a = new Dictionary<string, string>();
        for (int i = 0; i < args.Length; i++)
            if (args[i].StartsWith("--")) a[args[i]] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "";
        ApplicationConfiguration.Initialize();
        if (a.ContainsKey("--apply")) return UpdateApplier.Run(a);
        UpdateApplier.CleanTemp();
        var install = new Installation(a.GetValueOrDefault("--dir") ?? AppContext.BaseDirectory);
        // the standalone launcher (Voyage-Century-Reborn-Launcher.exe) outside an installation: install 0.70 + Reborn first
        if (a.ContainsKey("--setup") || (!install.IsInstalled && !Directory.Exists(Path.Combine(install.Root, "Server"))))
        {
            var setup = new SetupForm(a.GetValueOrDefault("--location"));
            Application.Run(setup);
            if (setup.UpdateFolder == null) return 0;
            // an installation from before the launcher: this launcher updates it (and opens the new one afterwards)
            install = new Installation(setup.UpdateFolder);
            a["--update"] = "";
        }
        var settings = LauncherSettings.Load(install.Root);
        if (OriginalClient.LauncherExe(settings.OriginalClientPath) == null && OriginalClient.FindFor(install) is { } found)
        {
            settings.OriginalClientPath = found;
            try { settings.Save(install.Root); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        using var art = a.ContainsKey("--plain") ? null : LauncherArt.Load(OriginalClient.LauncherExe(settings.OriginalClientPath));
        Application.Run(new MainForm(install, settings, art, a.GetValueOrDefault("--updated"), a.ContainsKey("--update")));
        return 0;
    }
}
