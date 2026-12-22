using System.Text.Json.Nodes;
using Reborn.Launcher.Core;
using Xunit;

public class InstallationTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "reborn-install-test-" + Guid.NewGuid().ToString("N"));
    public InstallationTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void ReadsThePlayersVersionStamp()
    {
        var install = new Installation(_root);
        Assert.Null(install.InstalledVersion(out string source));
        Assert.Equal("unknown", source);
        string stamp = Path.Combine(_root, Installation.GameData, "StreamingAssets", "version.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(stamp)!);
        File.WriteAllText(stamp, "version=0.1.0-rc11\nclient=abc\nserver=def\n");
        Assert.Equal("0.1.0-rc11", install.InstalledVersion(out source)!.Text);
        Assert.Equal("version stamp", source);
        File.WriteAllText(stamp, "version=dev\n");
        Assert.Null(install.InstalledVersion(out _));
    }

    [Fact]
    public void ProfileChangesKeepOtherKeys()
    {
        var install = new Installation(_root);
        File.WriteAllText(install.Profile, """{"ClientPath":"C:\\x","ListPort":3410,"Language":"en","Nested":{"a":1}}""");
        install.UpdateProfile(p => p["Language"] = "de");
        var p = JsonNode.Parse(File.ReadAllText(install.Profile))!;
        Assert.Equal("de", p["Language"]!.GetValue<string>());
        Assert.Equal(3410, p["ListPort"]!.GetValue<int>());
        Assert.Equal(1, p["Nested"]!["a"]!.GetValue<int>());
        // no change: the file is not rewritten
        var before = File.GetLastWriteTimeUtc(install.Profile);
        Thread.Sleep(20);
        install.UpdateProfile(p => p["Language"] = "de");
        Assert.Equal(before, File.GetLastWriteTimeUtc(install.Profile));
    }

    [Fact]
    public void SettingsRoundTripWithDefaults()
    {
        var s = LauncherSettings.Load(_root);
        Assert.True(s.CheckForUpdates);
        Assert.Equal(UpdateChannel.Stable, s.Channel);
        s.CheckForUpdates = false; s.Channel = UpdateChannel.PreRelease; s.OriginalClientPath = @"D:\VCO";
        s.Save(_root);
        Assert.Contains("\"PreRelease\"", File.ReadAllText(Path.Combine(_root, LauncherSettings.FileName)));
        var t = LauncherSettings.Load(_root);
        Assert.False(t.CheckForUpdates);
        Assert.Equal(UpdateChannel.PreRelease, t.Channel);
        Assert.Equal(@"D:\VCO", t.OriginalClientPath);
        File.WriteAllText(Path.Combine(_root, LauncherSettings.FileName), "{ damaged");
        Assert.True(LauncherSettings.Load(_root).CheckForUpdates);
    }

    [Fact]
    public void OriginalClientValidationFollowsLinks()
    {
        string real = Path.Combine(_root, "0.70", "voyage");
        foreach (string d in new[] { "ini", "UI", "MODELS", "TEXTURES", "animation_new", "sound" }) Directory.CreateDirectory(Path.Combine(real, "resource", d));
        Assert.Equal(real, OriginalClient.Validate(Path.Combine(_root, "0.70"), out _));
        Assert.Equal(real, OriginalClient.Validate(real, out _));
        string link = Path.Combine(_root, "linked");
        Directory.CreateSymbolicLink(link, Path.Combine(_root, "0.70"));
        Assert.Equal(real, OriginalClient.Validate(link, out _));
        Directory.Delete(Path.Combine(real, "resource", "sound"));
        Assert.Null(OriginalClient.Validate(real, out string error));
        Assert.Contains("sound", error);
        Assert.Null(OriginalClient.Validate(Path.Combine(_root, "missing"), out _));
    }
}
