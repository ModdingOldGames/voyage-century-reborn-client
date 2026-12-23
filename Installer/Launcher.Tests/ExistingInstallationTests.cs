using Reborn.Launcher.Core;
using Reborn.Launcher.UI;
using Xunit;

/// <summary>Installations from before the launcher (rc10 and earlier): updated, never opened as if they had a launcher; and the
/// 0.70 folder found for them.</summary>
public class ExistingInstallationTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "reborn-existing-test-" + Guid.NewGuid().ToString("N"));
    public ExistingInstallationTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);

    string Reborn(string name, bool launcher, string? version = null)
    {
        string dir = Path.Combine(_root, name), data = launcher ? Installation.GameData : Installation.OldGameData;
        Directory.CreateDirectory(Path.Combine(dir, data, "StreamingAssets"));
        File.WriteAllText(Path.Combine(dir, "installed.local"), "0.70\n");
        File.WriteAllText(Path.Combine(dir, Installation.LauncherExe), "");
        if (launcher) File.WriteAllText(Path.Combine(dir, Installation.GameExe), "");
        if (version != null) File.WriteAllText(Path.Combine(dir, data, "StreamingAssets", "version.txt"), "version=" + version + "\n");
        return dir;
    }

    string Original(string name, bool exe = true)
    {
        string voyage = Path.Combine(_root, name, "voyage");
        foreach (string d in new[] { "ini", "UI", "MODELS", "TEXTURES", "animation_new", "sound" }) Directory.CreateDirectory(Path.Combine(voyage, "resource", d));
        if (exe) File.WriteAllText(Path.Combine(_root, name, "voyagecentury.exe"), "");
        return voyage;
    }

    static string Json(string path) => System.Text.Json.JsonSerializer.Serialize(new { ClientPath = path, ListPort = 3000 });

    [Fact]
    public void Rc10HasNoLauncherAndItsPlayerIsTheOldExe()
    {
        var old = new Installation(Reborn("old", false));
        Assert.False(old.HasLauncher);
        Assert.Equal(Path.Combine(old.Root, "OpenVCO2007.exe"), old.PlayerPath);
        var now = new Installation(Reborn("new", true));
        Assert.True(now.HasLauncher);
        Assert.Equal(Path.Combine(now.Root, "Reborn Game.exe"), now.PlayerPath);
    }

    [Theory]
    [InlineData("0.1.0-rc4")]
    [InlineData("0.1.0-rc10")]
    [InlineData(null)]
    public void AnyVersionBeforeTheLauncherIsOfferedAnUpdateNotItsOldGame(string? version)
    {
        var found = Assert.Single(Bootstrap.Installed([(Reborn("old", false), version)]));
        Assert.False(found.HasLauncher);
        Assert.Equal(version ?? "", found.Version);
        string question = SetupForm.ExistingQuestion(found);
        Assert.Contains("Update it to the newest version", question);
        Assert.Contains("characters, bots and settings are kept", question);
        Assert.DoesNotContain("Open its launcher", question);
        var release = Releases.Parse("""[{"tag_name":"0.1.0-rc11","assets":[{"name":"Voyage-Century-Reborn-0.1.0-rc11-win-x64.exe","browser_download_url":"https://fake/s.exe","size":1}]}]""");
        Assert.Equal("0.1.0-rc11", Releases.Offer(release, UpdateChannel.Stable, ReleaseVersion.Parse(found.Version))!.Version.Text);
    }

    [Fact]
    public void AnInstallationWithALauncherIsOpenedAndPreferred()
    {
        string old9 = Reborn("rc9", false), old10 = Reborn("rc10", false), now = Reborn("rc11", true, "0.1.0-rc11");
        var list = Bootstrap.Installed([(old9, "0.1.0-rc9"), (old10, "0.1.0-rc10"), (now, null), (now + "\\", null), (Path.Combine(_root, "gone"), "0.1.0-rc8")]);
        Assert.Equal([now, old10, old9], list.Select(e => e.Folder));
        Assert.Equal("0.1.0-rc11", list[0].Version);
        Assert.Contains("Open its launcher", SetupForm.ExistingQuestion(list[0]));
        Assert.Null(Bootstrap.Describe(_root));
    }

    [Fact]
    public void QuestionsHaveTheirOwnEnglishButtons()
    {
        var page = Ask.Page("Title", "Text", System.Windows.Forms.TaskDialogIcon.Information, "Update now", "Not now");
        Assert.Equal(["Update now", "Not now"], page.Buttons.Select(b => b.Text));
        Assert.Same(page.Buttons[0], page.DefaultButton);
        Assert.True(page.AllowCancel);      // Esc and the close button count as Not now
    }

    [Fact]
    public void AfterAFailedUpdateTheOldGameIsNotStarted()
    {
        Assert.False(UpdateApplier.OpensLauncher(Reborn("old", false)));
        Assert.True(UpdateApplier.OpensLauncher(Reborn("new", true)));
    }

    [Theory]
    [InlineData("openvco.json")]
    [InlineData(@"Server\config\emulator.json")]
    public void The070FolderComesFromTheOldInstallationsSettings(string file)
    {
        var install = new Installation(Reborn("old", false));
        string voyage = Original("my old game");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(install.Root, file))!);
        File.WriteAllText(Path.Combine(install.Root, file), Json(voyage));
        Assert.Equal(voyage, OriginalClient.FindFor(install, searchComputer: false));
    }

    [Fact]
    public void TheCopyInGameDataHasNoPicturesSoTheFolderBesideTheInstallationIsFound()
    {
        var install = new Installation(Reborn("old", false));
        string copy = Original(@"old\GameData", exe: false);
        File.WriteAllText(install.Profile, Json(copy));
        Assert.Null(OriginalClient.FindFor(install, searchComputer: false));
        string voyage = Original("Voyage Century Online 0.70");
        Assert.Equal(voyage, OriginalClient.FindFor(install, searchComputer: false));
        File.WriteAllText(install.Profile, "{ damaged");
        Assert.Equal(voyage, OriginalClient.FindFor(install, searchComputer: false));
    }

    [Fact]
    public void TheOptionsButtonIsRelabelledFromTheExitButton()
    {
        using var exit = new System.Drawing.Bitmap(89, 28);
        using var options = LauncherArt.Relabel(exit, "Options", disabled: false);
        Assert.Equal(exit.Size, options.Size);
        bool Drawn(int x0, int x1) => Enumerable.Range(x0, x1 - x0).Any(x => Enumerable.Range(0, 28).Any(y => options.GetPixel(x, y).A > 0));
        Assert.True(Drawn(30, 60));
        Assert.False(Drawn(0, 6));      // the frame stays as it is
        Assert.False(Drawn(83, 89));
    }
}
