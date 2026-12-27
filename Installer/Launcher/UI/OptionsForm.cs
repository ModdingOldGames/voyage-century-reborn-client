using System.Drawing;
using System.Text.Json.Nodes;
using System.Windows.Forms;
using Reborn.Launcher.Core;

namespace Reborn.Launcher.UI;

/// <summary>Options: update check and channel, game language, textures and the HD generator, optional rules, the 0.70 folder.</summary>
public sealed class OptionsForm : Form
{
    /// <summary>openvco.json "Language" codes (the game's Options switch; OpenVCO.Formats.I18n.Languages).</summary>
    public static readonly (string Code, string Name)[] Languages =
        [("en", "English"), ("de", "Deutsch"), ("fr", "Fran\u00e7ais"), ("es", "Espa\u00f1ol"), ("tr", "T\u00fcrk\u00e7e"), ("zh", "\u7b80\u4f53\u4e2d\u6587")];

    readonly Installation _install;
    readonly LauncherSettings _settings;
    readonly CheckBox _check = new() { Text = "Check for updates when the launcher starts (asks GitHub; nothing about you is sent)", AutoSize = true };
    readonly ComboBox _channel = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    readonly ComboBox _language = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    readonly RadioButton _original = new() { Text = "Original 0.70 textures", AutoSize = true };
    readonly RadioButton _hd = new() { Text = "HD textures (GameData\\HD)", AutoSize = true };
    readonly CheckBox _outfits = new() { Text = "Profession outfits in shops", AutoSize = true };
    readonly TextBox _folder = new() { Width = 400 };
    readonly Label _folderState = new() { AutoSize = false, Width = 520, Height = 34 };
    readonly bool _gameRunning;

    public OptionsForm(Installation install, LauncherSettings settings)
    {
        _install = install; _settings = settings;
        Text = "Options - Voyage Century Reborn";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(560, 548);
        var scaling = new Scaling(this);
        Font = scaling.Font("Segoe UI", 9f);
        var running = install.RunningPrograms();
        _gameRunning = running.Any(p => p.Name.Equals(Installation.GameExe, StringComparison.OrdinalIgnoreCase));
        bool serverRunning = running.Any(p => p.Name.Equals(Path.GetFileName(install.ServerExe), StringComparison.OrdinalIgnoreCase));

        int y = 12;
        Label Head(string text) { var l = new Label { Text = text, Font = new Font(Font, FontStyle.Bold), AutoSize = true, Location = new Point(12, y) }; y += 24; return l; }
        T At<T>(T c, int x = 24, int dy = 28) where T : Control { c.Location = new Point(x, y); y += dy; return c; }

        Controls.Add(Head("Updates"));
        Controls.Add(At(_check));
        _channel.Items.AddRange(["Released versions (recommended)", "Early test builds too"]);
        Controls.Add(new Label { Text = "Which updates", AutoSize = true, Location = new Point(24, y + 3) });
        Controls.Add(At(_channel, 120, 36));

        Controls.Add(Head("Game"));
        foreach (var (_, name) in Languages) _language.Items.Add(name);
        Controls.Add(new Label { Text = "Language", AutoSize = true, Location = new Point(24, y + 3) });
        Controls.Add(At(_language, 120, 30));
        Controls.Add(At(_original, 24, 24));
        Controls.Add(At(_hd, 24, 28));
        var generator = new Button { Text = "HD texture generator...", AutoSize = true };
        generator.Click += (_, _) => { try { _install.StartHdGenerator(); } catch (System.ComponentModel.Win32Exception e) { Ask.Message(this, Text, e.Message); } };
        generator.Enabled = File.Exists(install.HdGenerator);
        Controls.Add(At(generator, 24, 34));
        Controls.Add(At(_outfits, 24, 22));
        Controls.Add(At(new Label { Text = "Off: as in 2007, you earn or find them. On: tailors and armourers sell them for silver.", AutoSize = true, ForeColor = SystemColors.GrayText }, 42, 20));
        Controls.Add(At(new Label { Text = OutfitsWhen(serverRunning), AutoSize = true, ForeColor = serverRunning ? Color.DarkRed : SystemColors.GrayText }, 42, 28));
        if (_gameRunning)
            Controls.Add(At(new Label { Text = "Close the game to change these here (language and textures are in the game's Settings too).", AutoSize = true, ForeColor = Color.DarkRed }, 24, 24));

        Controls.Add(Head("Voyage Century Online 0.70 folder"));
        Controls.Add(At(new Label { Text = "Your own 0.70 installation (its launcher pictures are shown here; the game uses its copy in GameData).", AutoSize = true }, 24, 22));
        var browse = new Button { Text = "Browse...", AutoSize = true };
        browse.Click += (_, _) => Browse();
        browse.Location = new Point(430, y - 1);
        Controls.Add(browse);
        Controls.Add(At(_folder, 24, 28));
        Controls.Add(At(_folderState, 24, 40));
        _folder.TextChanged += (_, _) => CheckFolder();

        var ok = new Button { Text = "OK", DialogResult = DialogResult.None, Size = new Size(90, 28), Location = new Point(ClientSize.Width - 200, ClientSize.Height - 40) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Size = new Size(90, 28), Location = new Point(ClientSize.Width - 102, ClientSize.Height - 40) };
        ok.Click += (_, _) => Save();
        Controls.AddRange([ok, cancel]);
        AcceptButton = ok; CancelButton = cancel;

        _check.Checked = settings.CheckForUpdates;
        _channel.SelectedIndex = settings.Channel == UpdateChannel.PreRelease ? 1 : 0;
        var profile = install.ReadProfile();
        string lang = profile?["Language"]?.GetValue<string>() ?? "en";
        _language.SelectedIndex = Math.Max(0, Array.FindIndex(Languages, l => l.Code == lang));
        bool hdAvailable = Directory.Exists(install.HdFolder) && Directory.EnumerateFileSystemEntries(install.HdFolder).Any();
        bool hdOn = profile?["HdTextures"]?.GetValue<bool>() == true && hdAvailable;
        if (!hdAvailable) _hd.Text += " - none yet: generate or import them first";
        (hdOn ? _hd : _original).Checked = true;
        _original.Enabled = _language.Enabled = profile != null && !_gameRunning;
        _hd.Enabled = hdAvailable && _original.Enabled;
        _outfits.Checked = profile?[OutfitsKey] is JsonValue on && on.TryGetValue(out bool sold) && sold;
        _outfits.Enabled = _original.Enabled;
        _folder.Text = settings.OriginalClientPath;
        CheckFolder();
        scaling.Apply(this);
        int wide = Controls.OfType<Label>().Max(l => l.Right) + 12;
        if (scaling.Factor != 1f && wide > ClientSize.Width)     // larger text is not exactly as much wider as the window
        {
            ok.Left += wide - ClientSize.Width; cancel.Left += wide - ClientSize.Width;
            ClientSize = new Size(wide, ClientSize.Height);
        }
    }

    /// <summary>The openvco.json key the local server reads when it starts.</summary>
    public const string OutfitsKey = "OutfitVendors";

    public static string OutfitsWhen(bool serverRunning) => serverRunning
        ? "The game server is running now: a change holds from its next start."
        : "Holds from the next start of the game. Outfits you own always stay yours.";

    void Browse()
    {
        using var dialog = new FolderBrowserDialog { Description = "Select your Voyage Century Online 0.70 folder (or its voyage folder)", UseDescriptionForTitle = true };
        if (Directory.Exists(_folder.Text)) dialog.InitialDirectory = _folder.Text;
        if (dialog.ShowDialog(this) == DialogResult.OK) _folder.Text = dialog.SelectedPath;
    }

    string? CheckFolder()
    {
        if (_folder.Text.Trim().Length == 0) { _folderState.Text = "Not set: the launcher uses its plain look."; _folderState.ForeColor = SystemColors.GrayText; return ""; }
        string? dir = OriginalClient.Validate(_folder.Text, out string error);
        if (dir == null) { _folderState.Text = error; _folderState.ForeColor = Color.DarkRed; return null; }
        bool art = OriginalClient.LauncherExe(dir) != null;
        _folderState.Text = "OK: " + dir + (art ? "" : " (no voyagecentury.exe beside it: plain look)");
        _folderState.ForeColor = Color.DarkGreen;
        return dir;
    }

    internal void Save()
    {
        string? dir = CheckFolder();
        if (dir == null) { Ask.Message(this, Text, _folderState.Text); return; }
        _settings.CheckForUpdates = _check.Checked;
        _settings.Channel = _channel.SelectedIndex == 1 ? UpdateChannel.PreRelease : UpdateChannel.Stable;
        _settings.OriginalClientPath = dir;
        try
        {
            _settings.Save(_install.Root);
            if (!_gameRunning && _install.ReadProfile() != null)
                _install.UpdateProfile(p =>
                {
                    string code = Languages[Math.Max(0, _language.SelectedIndex)].Code;
                    if ((p["Language"]?.GetValue<string>() ?? "en") != code) p["Language"] = code;
                    bool hd = _hd.Checked;
                    if ((p["HdTextures"]?.GetValue<bool>() ?? false) != hd) p["HdTextures"] = hd;
                    if (hd && p["HdTexturePath"]?.GetValue<string>() != _install.HdFolder) p["HdTexturePath"] = _install.HdFolder;
                    if ((p[OutfitsKey] is JsonValue v && v.TryGetValue(out bool sold) && sold) != _outfits.Checked) p[OutfitsKey] = _outfits.Checked;
                });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Ask.Message(this, Text, "Could not save: " + e.Message);
            return;
        }
        DialogResult = DialogResult.OK;
    }
}
