using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Reborn.Launcher.Core;

namespace Reborn.Launcher.UI;

/// <summary>The launcher window: news (release notes of the installed and the newest version), Start Game, Update, Options,
/// Exit. Looks like the 0.70 launcher when the player's own voyagecentury.exe provides the pictures, plain otherwise.</summary>
public sealed class MainForm : Form
{
    static readonly Color Parchment = Color.FromArgb(238, 226, 200), Ink = Color.FromArgb(52, 36, 20), Gold = Color.FromArgb(231, 206, 168);
    readonly Installation _install;
    readonly LauncherSettings _settings;
    readonly LauncherArt? _art;
    readonly Scaling _scaling;
    readonly string? _updatedTo;
    bool _updateNow;    // update as soon as the release list has arrived (the player agreed to it already)
    readonly RichTextBox _news;
    readonly Label _status;
    readonly Control _start, _update, _options, _exit, _cancel, _website;
    readonly ArtProgress? _artProgress;
    readonly ProgressBar? _plainProgress;
    readonly ReleaseVersion? _installed;
    IReadOnlyList<ReleaseInfo> _releases = [];
    ReleaseInfo? _offer;
    CancellationTokenSource? _busy;

    public MainForm(Installation install, LauncherSettings settings, LauncherArt? art, string? updatedTo, bool updateNow = false)
    {
        _install = install; _settings = settings; _art = art; _updatedTo = updatedTo; _updateNow = updateNow;
        _installed = install.InstalledVersion(out _);
        Text = "Voyage Century Reborn";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = art != null ? FormBorderStyle.None : FormBorderStyle.FixedSingle;
        ClientSize = art?.Background.Size ?? new Size(720, 470);
        _scaling = new Scaling(this);
        Font = _scaling.Font("Segoe UI", 9f);
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch (Exception e) when (e is ArgumentException or IOException) { }
        _news = new RichTextBox { ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Parchment, ForeColor = Ink,
            ScrollBars = RichTextBoxScrollBars.Vertical, DetectUrls = false, TabStop = false, Font = _scaling.Font("Segoe UI", 9.5f) };
        _status = new Label { AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, Font = _scaling.Font("Segoe UI", 9.5f, FontStyle.Bold) };

        if (art != null)
        {
            BackgroundImage = art.Background;
            BackgroundImageLayout = ImageLayout.None;
            BackColor = Color.Magenta;
            TransparencyKey = Color.Magenta;
            DoubleBuffered = true;
            var column = new Panel { Bounds = new Rectangle(533, 396, 184, 175), BackColor = Parchment };
            _news.Bounds = new Rectangle(121, 400, 408, 167);
            var newsBack = new Panel { Bounds = new Rectangle(115, 396, 418, 175), BackColor = Parchment };
            _update = new ArtButton(art.Update, "Update") { Location = new Point(540, 402) };
            _start = new ArtButton(art.StartGame, "Start Game") { Location = new Point(540, 463) };
            _options = new ArtButton(art.OptionsLabelled, "Options") { Location = new Point(538, 535) };
            _exit = new ArtButton(art.Exit, "Exit") { Location = new Point(627, 535) };
            _website = new ArtButton(art.Website, "Releases on GitHub") { Location = new Point(627, 362) };
            _cancel = new ArtButton(art.Cancel, "Cancel") { Location = new Point(610, 589) };
            _status.Bounds = new Rectangle(128, 587, 466, 32);
            _status.BackColor = Color.FromArgb(10, 7, 6);
            _status.ForeColor = Gold;
            _artProgress = new ArtProgress(art.ProgressEmpty, art.ProgressFull) { Location = new Point(118, 641), Width = 598 };
            Controls.AddRange([_news, _update, _start, _options, _exit, _website, _cancel, _status, _artProgress, column, newsBack]);
            MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) Drag(); };
        }
        else
        {
            MaximizeBox = false;
            BackColor = Color.FromArgb(24, 30, 44);
            var title = new Label { Text = "Voyage Century Reborn", ForeColor = Gold, Font = _scaling.Font("Georgia", 20f, FontStyle.Bold),
                Bounds = new Rectangle(16, 10, 520, 42), BackColor = Color.Transparent };
            _news.Bounds = new Rectangle(16, 60, 520, 320);
            Button Plain(string text, int y, int h = 34) => new() { Text = text, Bounds = new Rectangle(552, y, 152, h), FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(52, 44, 30), ForeColor = Gold, Font = _scaling.Font("Segoe UI", h > 40 ? 13f : 10f, FontStyle.Bold) };
            _update = Plain("Update", 60, 48);
            _start = Plain("Start Game", 116, 48);
            _options = Plain("Options", 250);
            _website = Plain("Releases on GitHub", 292);
            _exit = Plain("Exit", 334);
            _cancel = Plain("Cancel", 414, 30);
            _status.Bounds = new Rectangle(16, 388, 520, 24);
            _status.ForeColor = Gold;
            _plainProgress = new ProgressBar { Bounds = new Rectangle(16, 418, 520, 22), Maximum = 1000 };
            Controls.AddRange([title, _news, _update, _start, _options, _website, _exit, _cancel, _status, _plainProgress]);
        }
        _cancel.Visible = false;
        _update.Enabled = false;
        _start.Enabled = !_updateNow;       // the old game is not started while its update is on the way
        _start.Click += (_, _) => StartGame();
        _update.Click += async (_, _) => { if (_offer == null) await CheckAsync(); else await UpdateAsync(); };
        _options.Click += (_, _) => ShowOptions();
        _exit.Click += (_, _) => Close();
        _cancel.Click += (_, _) => _busy?.Cancel();
        _website.Click += (_, _) => OpenUrl(_offer?.PageUrl is { Length: > 0 } u ? u : Releases.PageUrl);
        AcceptButton = null;
        Shown += async (_, _) => await CheckAsync();
        FormClosing += (_, e) => { if (_busy != null && !Ask.Question(this, Title, "Stop the download? It continues next time.", "Stop", "Keep downloading")) e.Cancel = true; else _busy?.Cancel(); };
        SetProgress(null);
        _scaling.Apply(this);
        if (art != null && ClientSize != art.Background.Size)
        {
            BackgroundImage = Scaling.Resize(art.Background, ClientSize);
            foreach (var p in Controls.OfType<Panel>()) p.Bounds = Rectangle.Inflate(p.Bounds, 1, 1);   // no seams from rounding
        }
    }

    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
    void Drag() { ReleaseCapture(); SendMessageW(Handle, 0xA1 /* WM_NCLBUTTONDOWN */, 2 /* HTCAPTION */, IntPtr.Zero); }

    string InstalledText => _installed?.Text ?? "unknown";

    void SetStatus(string text) => _status.Text = text;

    void SetProgress(double? value)
    {
        if (_artProgress != null) _artProgress.Value = value ?? 0;
        if (_plainProgress != null) _plainProgress.Value = (int)Math.Round((value ?? 0) * 1000);
    }

    async Task CheckAsync()
    {
        if (_updatedTo != null) SetStatus("Updated to " + _updatedTo + ". Your characters and settings were kept.");
        ShowNews();
        if (!_settings.CheckForUpdates && !_updateNow)
        {
            if (_updatedTo == null) SetStatus("Version " + InstalledText + ". Checking for updates is off (Options).");
            return;
        }
        if (_updatedTo == null) SetStatus("Version " + InstalledText + ". Checking for updates...");
        try
        {
            using var http = Releases.CreateClient(Program.Version, TimeSpan.FromSeconds(20));
            _releases = await Releases.FetchAsync(http, CancellationToken.None);
            _offer = Releases.Offer(_releases, _settings.Channel, _installed);
            ShowNews();
            if (_offer != null)
            {
                _update.Enabled = true;
                SetStatus("Version " + _offer.Version + " is available (you have " + InstalledText + "). Press Update.");
                if (_updateNow) { _updateNow = false; await UpdateAsync(); }
            }
            else
            {
                if (_updatedTo == null) SetStatus("Version " + InstalledText + ". You have the newest " + (_settings.Channel == UpdateChannel.Stable ? "release." : "version."));
                _updateNow = false; _start.Enabled = true;
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or IOException)
        {
            SetStatus(_updateNow ? "Could not reach GitHub (" + Short(e) + "). Press Update to try again."
                : "Version " + InstalledText + ". Could not check for updates (" + Short(e) + ").");
            if (_updateNow) _update.Enabled = _start.Enabled = true;
        }
    }

    static string Short(Exception e) => e is TaskCanceledException ? "no answer" : e is HttpRequestException h && h.StatusCode is { } code ? "HTTP " + (int)code : "offline?";

    void ShowNews()
    {
        _news.Clear();
        void Add(string text, Font font, Color color)
        {
            _news.SelectionStart = _news.TextLength;
            _news.SelectionFont = font;
            _news.SelectionColor = color;
            _news.AppendText(text + "\n");
        }
        var title = _scaling.Font("Georgia", 12f, FontStyle.Bold);
        var heading = _scaling.Font("Segoe UI", 10f, FontStyle.Bold);
        var body = _scaling.Font("Segoe UI", 9.5f);
        var accent = Color.FromArgb(128, 40, 20);
        void Release(ReleaseInfo r, string label)
        {
            Add(label + ": " + r.Title + (r.Published is { } p ? "  (" + p.ToLocalTime().ToString("d MMM yyyy") + ")" : ""), title, accent);
            foreach (var (style, text) in ReleaseNotes.Render(r.Body))
                Add(text, style == NoteStyle.Heading ? heading : body, Ink);
            Add("", body, Ink);
        }
        if (_offer != null) Release(_offer, "New");
        if (Releases.Find(_releases, _installed) is { } mine) Release(mine, "Installed");
        else
        {
            Add("Voyage Century Reborn " + InstalledText, title, accent);
            Add(_settings.CheckForUpdates ? (_releases.Count == 0 ? "Release notes appear here once the launcher has reached GitHub." : "This version has no release notes on GitHub.")
                : "The release notes come from GitHub. Checking for updates is off; turn it on in Options to see them.", body, Ink);
        }
        if (_art == null && _settings.OriginalClientPath.Length == 0)
        {
            Add("", body, Ink);
            Add("The original launcher look", heading, Ink);
            Add("Open Options and choose your Voyage Century Online 0.70 folder: the launcher then shows its pictures. The game works without it.", body, Ink);
        }
        _news.SelectionStart = 0;
        _news.ScrollToCaret();
    }

    void StartGame()
    {
        if (!File.Exists(_install.PlayerPath) || _install.PlayerPath.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
        {
            Error("The game (" + Installation.GameExe + ") is missing in " + _install.Root + ". Run the setup again with Update an older version.");
            return;
        }
        if (_install.RunningPrograms().Any(p => p.Path.Equals(_install.PlayerPath, StringComparison.OrdinalIgnoreCase)))
        {
            Error("The game is already running.");
            return;
        }
        try { _install.StartGame(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { Error("The game did not start: " + e.Message); return; }
        if (_busy == null) Close();
    }

    async Task UpdateAsync()
    {
        if (_offer is not { } release || _busy != null) return;
        var running = _install.RunningPrograms();
        if (running.Any(p => p.Name.Equals(Installation.GameExe, StringComparison.OrdinalIgnoreCase) || p.Name.Equals(Installation.LauncherExe, StringComparison.OrdinalIgnoreCase)))
        {
            Error("Close the game (and any other launcher window) before updating.");
            return;
        }
        if (running.Any(p => p.Name.StartsWith("GenerateHD", StringComparison.OrdinalIgnoreCase)))
        {
            Error("The HD texture generator is running. Pause or stop it (Settings > Generate HD in the game, or close its window), then update. It continues where it stopped.");
            return;
        }
        _busy = new CancellationTokenSource();
        _update.Enabled = false; _options.Enabled = false;
        if (!_install.HasLauncher) _start.Enabled = false;
        _cancel.Visible = true;
        string? installer = null;
        try
        {
            using var http = Releases.CreateClient(Program.Version, Timeout.InfiniteTimeSpan);
            var downloader = new UpdateDownloader(http, MinisignPublicKey.Release(), Program.UpdateCache);
            var progress = new Progress<DownloadProgress>(p =>
            {
                SetProgress(p.Total > 0 ? (double)p.Done / p.Total : null);
                SetStatus(p.Total > 0 ? p.Step + " " + release.Version + ": " + p.Done / 1048576 + " of " + p.Total / 1048576 + " MB" : p.Step + "...");
            });
            installer = await downloader.DownloadAsync(release, progress, _busy.Token);
            SetProgress(1);
            SetStatus("Stopping the local server...");
            if (!await Task.Run(() => _install.StopServer(TimeSpan.FromSeconds(45))))
                throw new IOException("The local server did not stop. Close the game and try again.");
            SetStatus("Installing " + release.Version + "...");
            string sha = await Checksums.HashFileAsync(installer);
            UpdateApplier.Launch(installer, sha, _install.Root, release.Version.Text);
            _busy = null;
            Close();
            return;
        }
        catch (OperationCanceledException) { SetStatus("Download stopped. Press Update to continue it."); }
        catch (UpdateRefusedException e) { SetStatus("Update refused."); Error(e.Message); }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            SetStatus("Update failed: " + e.Message);
        }
        _busy?.Dispose();
        _busy = null;
        _cancel.Visible = false;
        _update.Enabled = true; _options.Enabled = true; _start.Enabled = true;
        SetProgress(null);
    }

    void ShowOptions()
    {
        using var options = new OptionsForm(_install, _settings);
        if (options.ShowDialog(this) != DialogResult.OK) return;
        _offer = null;
        _update.Enabled = false;
        _ = CheckAsync();
    }

    static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { }
    }

    const string Title = "Voyage Century Reborn";
    void Error(string text) => Ask.Message(this, Title, text);
}
