using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using Reborn.Launcher.Core;

namespace Reborn.Launcher.UI;

/// <summary>The standalone launcher on a computer without Reborn: choose a folder, give the 0.70 client (an existing
/// installation, or the setup file from ModDB, which is unpacked without running it), then the newest signed Reborn setup
/// is downloaded and installed silently. Ends by opening the installed launcher.</summary>
public sealed class SetupForm : Form
{
    static readonly Color Back = Color.FromArgb(24, 30, 44), Gold = Color.FromArgb(231, 206, 168), Panel = Color.FromArgb(238, 226, 200), Ink = Color.FromArgb(52, 36, 20);
    readonly TextBox _location = new() { Width = 470 };
    readonly RadioButton _have = new() { Text = "I have Voyage Century Online 0.70 (English) installed:", AutoSize = true, Checked = true };
    readonly TextBox _original = new() { Width = 452 };    // indented by 18: ends where the first field ends
    readonly Label _originalState = new() { AutoSize = false, Size = new Size(600, 20) };
    readonly RadioButton _download = new() { Text = "Get the original 0.70 client from ModDB (vc_setup_0.70.exe, 1.55 GB)", AutoSize = true };
    readonly Label _downloadState = new() { AutoSize = false, Size = new Size(600, 36) };
    readonly Button _moddb = new() { Text = "Open the ModDB download page", AutoSize = true };
    readonly Button _pickSetup = new() { Text = "I have the file...", AutoSize = true };
    readonly Label _space = new() { AutoSize = false, Size = new Size(600, 20) };
    readonly Label[] _steps;
    readonly Label _status = new() { AutoSize = false, Size = new Size(600, 40), ForeColor = Gold };
    readonly ProgressBar _progress = new() { Size = new Size(600, 20), Maximum = 1000 };
    readonly Button _install = new() { Text = "Install", Size = new Size(120, 32) };
    readonly Button _cancel = new() { Text = "Cancel", Size = new Size(120, 32) };
    readonly System.Windows.Forms.Timer _watch = new() { Interval = 2000 };
    readonly string? _innoextract;
    string? _setupFile;
    CancellationTokenSource? _busy;
    bool _installing;
    readonly List<Control> _inputs = [];

    public SetupForm(string? location = null)
    {
        Text = "Install Voyage Century Reborn";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Back; ForeColor = Gold;
        ClientSize = new Size(860, 560);
        var scaling = new Scaling(this);
        Font = scaling.Font("Segoe UI", 9.5f);
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch (Exception e) when (e is ArgumentException or IOException) { }
        _innoextract = Bootstrap.InnoExtract();

        Controls.Add(new Label { Text = "Voyage Century Reborn", Font = scaling.Font("Georgia", 20f, FontStyle.Bold), Bounds = new Rectangle(16, 10, 600, 40) });
        _steps = new[] { "1  Folder", "2  0.70 game files", "3  Download Reborn", "4  Install", "5  Play" }
            .Select((s, i) => new Label { Text = s, Bounds = new Rectangle(20, 70 + i * 30, 200, 26), ForeColor = Color.FromArgb(150, 140, 120) }).ToArray();
        Controls.AddRange(_steps);

        var page = new Panel { Bounds = new Rectangle(230, 60, 616, 400), BackColor = Panel, ForeColor = Ink };
        Controls.Add(page);
        int y = 10;
        T Add<T>(T c, int x = 12, int dy = 28) where T : Control
        {
            c.Location = new Point(x, y);
            if (c is Label { AutoSize: true }) c.MaximumSize = new Size(page.Width - x - 12, 0);
            page.Controls.Add(c); y += dy; return c;
        }
        Add(new Label { Text = "Install folder (Reborn goes into \"" + Bootstrap.RebornFolder + "\", downloaded 0.70 files into \"" + Bootstrap.OriginalFolder + "\")", AutoSize = true }, 12, 24);
        var browse = new Button { Text = "Browse...", AutoSize = true, Location = new Point(490, y - 1) };
        browse.Click += (_, _) => Pick(_location);
        page.Controls.Add(browse);
        Add(_location, 12, 26);
        Add(_space, 12, 34);
        Add(_have, 12, 26);
        var browse2 = new Button { Text = "Browse...", AutoSize = true, Location = new Point(490, y - 1) };
        browse2.Click += (_, _) => Pick(_original);
        page.Controls.Add(browse2);
        Add(_original, 30, 26);
        Add(_originalState, 30, 34);
        Add(_download, 12, 26);
        Add(new Label { Text = "ModDB shows the file after a short browser check. Download it with your browser; the launcher finds it in your Downloads folder, checks it (SHA-256) and unpacks the game files without running the old setup.", AutoSize = true }, 30, 56);
        _moddb.Location = new Point(30, y); page.Controls.Add(_moddb);
        _pickSetup.Location = new Point(250, y); page.Controls.Add(_pickSetup);
        y += 34;
        Add(_downloadState, 30, 40);
        _inputs.AddRange([_location, browse, _have, _original, browse2, _download]);
        var licences = new LinkLabel { Text = "Licences", AutoSize = true };
        licences.LinkClicked += (_, _) => ShowNotices();
        Add(licences, 12, 20);

        _status.Location = new Point(230, 470);
        _install.Location = new Point(596, 520); _cancel.Location = new Point(726, 520);
        _progress.Width = 350; _progress.Location = new Point(230, 526);
        Controls.AddRange([_status, _progress, _install, _cancel]);
        foreach (var b in new[] { _install, _cancel }) { b.FlatStyle = FlatStyle.Flat; b.BackColor = Color.FromArgb(52, 44, 30); }

        _location.Text = location is { Length: > 0 } ? location : Bootstrap.DefaultLocation;
        _original.Text = OriginalClient.Find() ?? "";
        if (_original.Text.Length == 0) _download.Checked = true;
        if (_innoextract == null) { _download.Enabled = false; _download.Text += " - not in this build"; _have.Checked = true; }
        _location.TextChanged += (_, _) => Refresh2();
        _original.TextChanged += (_, _) => Refresh2();
        _have.CheckedChanged += (_, _) => Refresh2();
        _moddb.Click += (_, _) => { Open(Bootstrap.ModDbPage); _watch.Start(); Refresh2(); };
        _pickSetup.Click += (_, _) => PickSetup();
        _watch.Tick += (_, _) => Watch();
        _install.Click += async (_, _) => await InstallAsync();
        _cancel.Click += (_, _) => { if (_busy != null) _busy.Cancel(); else Close(); };
        FormClosing += (_, e) =>
        {
            if (_installing) { e.Cancel = true; Ask.Message(this, Text, "The Reborn setup is running. Wait for it to finish."); }
            else _busy?.Cancel();
        };
        Shown += (_, _) => { ExistingInstallations(); Watch(); _watch.Start(); };
        Refresh2();
        scaling.Apply(this);
    }

    /// <summary>Set when the player chose to update an installation from before the launcher: Program opens the launcher window
    /// for that folder, which downloads, checks and installs the newest release.</summary>
    public string? UpdateFolder { get; private set; }

    void ExistingInstallations()
    {
        if (Bootstrap.Installed().FirstOrDefault() is { } found) OfferExisting(found, "\n\nNot now: you can install another copy in a different folder.");
    }

    /// <summary>Opens an installation's launcher; one from before the launcher (rc10 and earlier) is updated instead, because
    /// its OpenVCO2007.exe is the old game. False when the player says no.</summary>
    bool OfferExisting(Bootstrap.Existing found, string no)
    {
        if (!Ask.Question(this, Text, ExistingQuestion(found) + no, found.HasLauncher ? "Open the launcher" : "Update now", "Not now")) return false;
        if (found.HasLauncher)
            Process.Start(new ProcessStartInfo(Path.Combine(found.Folder, Installation.LauncherExe)) { WorkingDirectory = found.Folder, UseShellExecute = false });
        else UpdateFolder = found.Folder;
        Close();
        return true;
    }

    internal static string ExistingQuestion(Bootstrap.Existing found) =>
        ("Voyage Century Reborn " + found.Version).TrimEnd() + " is already installed in\n" + found.Folder + "\n\n" + (found.HasLauncher
            ? "Open its launcher instead?"
            : "Update it to the newest version now? Your characters, bots and settings are kept, and a backup is made first.");

    string Location2 => Path.GetFullPath(Environment.ExpandEnvironmentVariables(_location.Text.Trim().Trim('"')));
    string RebornDir => Path.Combine(Location2, Bootstrap.RebornFolder);
    string OriginalDir => Path.Combine(Location2, Bootstrap.OriginalFolder);

    /// <summary>The installation in the chosen folder, or in its Reborn subfolder.</summary>
    Bootstrap.Existing? Chosen() => Bootstrap.Describe(Location2) ?? Bootstrap.Describe(RebornDir);

    void Refresh2()
    {
        if (_installing) return;
        if (_busy == null) _original.Enabled = _have.Checked;
        _moddb.Enabled = _pickSetup.Enabled = _download.Checked;
        string? ok = null;
        if (_have.Checked)
        {
            ok = OriginalClient.Validate(_original.Text, out string error);
            _originalState.Text = ok != null ? "OK: " + ok : error;
            _originalState.ForeColor = ok != null ? Color.DarkGreen : Color.DarkRed;
        }
        else _originalState.Text = "";
        _downloadState.Text = !_download.Checked ? "" : _setupFile != null ? "Found " + _setupFile
            : "Waiting for vc_setup_0.70.exe in " + Bootstrap.DownloadsFolder() + " ...";
        try
        {
            var missing = Bootstrap.MissingSpace(Location2, _download.Checked && Bootstrap.Unpacked(OriginalDir) == null, 2_000_000_000, Program.UpdateCache);
            _space.Text = missing.Count == 0 ? "Enough free disk space (about " + Bootstrap.Gb(Bootstrap.RebornSize + (_download.Checked ? Bootstrap.UnpackedSize : 0)) + " needed)."
                : "Not enough disk space: " + string.Join("; ", missing);
            _space.ForeColor = missing.Count == 0 ? Color.DarkGreen : Color.DarkRed;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { _space.Text = "Choose a valid folder."; _space.ForeColor = Color.DarkRed; }
        bool here = false;
        try { here = Chosen() != null; } catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { }
        if (here) { _space.Text = "Reborn is already in this folder. Press Install to open or update it."; _space.ForeColor = Color.DarkGreen; }
        _install.Enabled = _busy == null && (here || (_have.Checked ? ok != null : _download.Enabled));
        if (_busy == null) Mark(0);
    }

    void Mark(int current)
    {
        for (int i = 0; i < _steps.Length; i++)
        {
            _steps[i].ForeColor = i < current ? Color.FromArgb(120, 200, 120) : i == current ? Gold : Color.FromArgb(150, 140, 120);
            _steps[i].Font = new Font(Font, i == current ? FontStyle.Bold : FontStyle.Regular);
        }
    }

    void Watch()
    {
        if (!_download.Checked || _setupFile != null) return;
        if (Bootstrap.FindSetup(Bootstrap.DownloadsFolder()) is { } f) { _setupFile = f; Refresh2(); }
    }

    void PickSetup()
    {
        using var d = new OpenFileDialog { Filter = "Voyage Century 0.70 setup|vc_setup_0.70*.exe|All files|*.*", Title = "Select vc_setup_0.70.exe" };
        if (d.ShowDialog(this) == DialogResult.OK) { _setupFile = d.FileName; Refresh2(); }
    }

    void Pick(TextBox box)
    {
        using var d = new FolderBrowserDialog { UseDescriptionForTitle = true, Description = "Select a folder" };
        if (Directory.Exists(box.Text)) d.InitialDirectory = box.Text;
        if (d.ShowDialog(this) == DialogResult.OK) box.Text = d.SelectedPath;
    }

    void Status(string text, double? value = null)
    {
        _status.Text = text;
        _progress.Style = value == null ? ProgressBarStyle.Marquee : ProgressBarStyle.Blocks;
        if (value is double v) _progress.Value = (int)Math.Round(Math.Clamp(v, 0, 1) * 1000);
    }

    async Task InstallAsync()
    {
        string location;
        try { location = Location2; } catch (Exception e) when (e is ArgumentException or NotSupportedException) { Ask.Message(this, Text, "Choose a valid folder."); return; }
        if (Chosen() is { } found) { OfferExisting(found, "\n\nNot now: choose another folder."); return; }
        if (File.Exists(Path.Combine(RebornDir, "installed.local")) || File.Exists(Path.Combine(RebornDir, Installation.LauncherExe)))
        { Ask.Message(this, Text, RebornDir + " already holds Reborn. Choose another folder or start its launcher."); return; }
        var missing = Bootstrap.MissingSpace(location, _download.Checked && Bootstrap.Unpacked(OriginalDir) == null, 2_000_000_000, Program.UpdateCache);
        if (missing.Count > 0) { Ask.Message(this, Text, "Not enough disk space: " + string.Join("; ", missing)); return; }
        _busy = new CancellationTokenSource();
        var ct = _busy.Token;
        // the source and folder are fixed now; "Open the ModDB download page" and "I have the file..." stay usable while waiting
        foreach (var c in _inputs) c.Enabled = false;
        _install.Enabled = false;
        try
        {
            Directory.CreateDirectory(location);
            Mark(1);
            string voyage;
            if (_have.Checked) voyage = OriginalClient.Validate(_original.Text, out string e1) ?? throw new IOException(e1);
            else if (Bootstrap.Unpacked(OriginalDir) is { } done) voyage = done;     // unpacked completely in an earlier run
            else
            {
                while (_setupFile == null)
                {
                    Status("Waiting for vc_setup_0.70.exe in " + Bootstrap.DownloadsFolder() + ". Use \"Open the ModDB download page\".");
                    await Task.Delay(2000, ct);
                    Watch();
                }
                Status("Checking " + Path.GetFileName(_setupFile) + " (SHA-256)...");
                if (!await Bootstrap.IsGenuineSetupAsync(_setupFile, ct))
                {
                    string bad = _setupFile;
                    _setupFile = null;
                    throw new IOException(bad + " is not the original 0.70 setup (size or SHA-256 differ; the download may be damaged). Delete it and download it again.");
                }
                Status("Unpacking the 0.70 game files (the old setup is not run)...", 0);
                await Bootstrap.UnpackAsync(_innoextract!, _setupFile, OriginalDir, new Progress<double>(v => Status("Unpacking the 0.70 game files... " + (int)(v * 100) + "%", v)), ct);
                voyage = OriginalClient.Validate(OriginalDir, out string e2) ?? throw new IOException(e2);
            }

            Mark(2);
            Status("Finding the newest Reborn release...");
            using var http = Releases.CreateClient(Program.Version, Timeout.InfiniteTimeSpan);
            var releases = await Releases.FetchAsync(http, ct);
            var release = Releases.Newest(releases, UpdateChannel.Stable) ?? throw new IOException("No Reborn release with a Windows setup was found.");
            var downloader = new UpdateDownloader(http, MinisignPublicKey.Release(), Program.UpdateCache);
            string setup = await downloader.DownloadAsync(release, new Progress<DownloadProgress>(p =>
                Status(p.Total > 0 ? p.Step + " Reborn " + release.Version + ": " + p.Done / 1048576 + " of " + p.Total / 1048576 + " MB" : p.Step + "...",
                    p.Total > 0 ? (double)p.Done / p.Total : null)), ct);

            Mark(3);
            _installing = true;
            _cancel.Enabled = false;
            Status("Installing Reborn " + release.Version + " and building your local world. This takes several minutes...");
            string log = Path.Combine(Path.GetDirectoryName(setup)!, "setup-" + release.Version + ".log");
            int code = await Bootstrap.RunSetupAsync(setup, RebornDir, voyage, log);
            _installing = false;
            if (code != 0 || !File.Exists(Path.Combine(RebornDir, "installed.local")))
                throw new IOException("The Reborn setup failed (exit code " + code + "). See import.log in " + RebornDir + " and " + log + ".");
            try { Directory.Delete(Path.GetDirectoryName(setup)!, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }

            Mark(4);
            Status("Ready. Opening the launcher...", 1);
            Process.Start(new ProcessStartInfo(Path.Combine(RebornDir, Installation.LauncherExe)) { WorkingDirectory = RebornDir, UseShellExecute = false });
            _busy = null;
            Close();
            return;
        }
        catch (OperationCanceledException) { Status("Stopped. Press Install to continue where it stopped.", 0); }
        catch (UpdateRefusedException e) { Status("Refused: " + e.Message, 0); }
        catch (Exception e) when (e is IOException or HttpRequestException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or System.Text.Json.JsonException)
        {
            Status(e.Message, 0);
        }
        _installing = false;
        _busy = null;
        _cancel.Enabled = true;
        foreach (var c in _inputs) c.Enabled = true;
        Refresh2();
    }

    static void Open(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (System.ComponentModel.Win32Exception) { }
    }

    void ShowNotices()
    {
        using var s = typeof(SetupForm).Assembly.GetManifestResourceStream("THIRD-PARTY-NOTICES.txt");
        string path = Path.Combine(Path.GetTempPath(), "Voyage-Century-Reborn-Launcher-NOTICES.txt");
        if (s != null) { using var f = File.Create(path); s.CopyTo(f); }
        Open(path);
    }
}
