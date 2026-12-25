using Reborn.Launcher.Core;
using Xunit;

public class VersionAndChannelTests
{
    [Theory]
    [InlineData("0.1.0-rc9", "0.1.0-rc10")]
    [InlineData("0.1.0-rc10", "0.1.0")]
    [InlineData("0.1.0", "0.1.1-rc1")]
    [InlineData("0.1.0-rc12", "0.2.0")]
    [InlineData("0.2.0", "0.2.1")]
    [InlineData("0.1.9", "0.1.10")]
    [InlineData("0.9.0", "1.0.0-alpha")]
    [InlineData("1.0.0-alpha", "1.0.0-alpha.1")]
    [InlineData("1.0.0-alpha.1", "1.0.0-alpha.beta")]
    [InlineData("1.0.0-beta.2", "1.0.0-beta.11")]
    [InlineData("1.0.0-beta.11", "1.0.0-rc.1")]
    public void OlderIsLess(string older, string newer)
    {
        var a = ReleaseVersion.Parse(older)!;
        var b = ReleaseVersion.Parse(newer)!;
        Assert.True(a < b);
        Assert.True(b > a);
        Assert.Equal(-1, a.CompareTo(b));
    }

    [Theory]
    [InlineData("v0.1.0-rc10", "0.1.0-rc10")]
    [InlineData("0.1.0+build.5", "0.1.0")]
    [InlineData(" 0.1.0-RC10 ", "0.1.0-RC10")]
    public void ParsesTags(string tag, string text) => Assert.Equal(text, ReleaseVersion.Parse(tag)!.Text);

    [Theory]
    [InlineData("dev")] [InlineData("")] [InlineData(null)] [InlineData("0.1")] [InlineData("0.1.0-")] [InlineData("0.1.0-rc 1")] [InlineData("1.x.0")]
    public void RejectsNonVersions(string? text) => Assert.Null(ReleaseVersion.Parse(text));

    [Fact]
    public void EqualVersions() => Assert.True(ReleaseVersion.Parse("v1.2.3-rc1")!.Equals(ReleaseVersion.Parse("1.2.3-rc1")));

    static string Release(string tag, bool pre, bool draft = false, bool installer = true, bool signed = true) => $$"""
        { "tag_name": "{{tag}}", "name": "Reborn {{tag}}", "body": "## Notes\n- one", "draft": {{(draft ? "true" : "false")}},
          "prerelease": {{(pre ? "true" : "false")}}, "html_url": "https://example.invalid/{{tag}}", "published_at": "2026-12-22T03:32:40Z",
          "assets": [ {{(installer ? $"{{\"name\":\"Voyage-Century-Reborn-{tag.TrimStart('v')}-win-x64.exe\",\"browser_download_url\":\"https://x/{tag}.exe\",\"size\":10}}," : "")}}
                      {"name":"SHA256SUMS","browser_download_url":"https://x/s","size":1}{{(signed ? ",{\"name\":\"SHA256SUMS.minisig\",\"browser_download_url\":\"https://x/m\",\"size\":1}" : "")}} ] }
        """;

    static IReadOnlyList<ReleaseInfo> Sample() => Releases.Parse("[" + string.Join(",",
        Release("0.1.0-rc9", false), Release("0.1.0-rc10", false), Release("0.1.0-rc11", true),
        Release("0.2.0-rc1", true, draft: true), Release("0.1.0-rc12", true, installer: false), Release("not-a-version", false)) + "]");

    [Fact]
    public void ParseSkipsDraftsAndNonVersionTags()
    {
        var all = Sample();
        Assert.Equal(["0.1.0-rc9", "0.1.0-rc10", "0.1.0-rc11", "0.1.0-rc12"], all.Select(r => r.Version.Text));
        Assert.Equal("Voyage-Century-Reborn-0.1.0-rc10-win-x64.exe", all[1].WindowsInstaller!.Name);
        Assert.Equal("## Notes\n- one", all[1].Body);
    }

    [Fact]
    public void StableChannelTakesNewestNonPreRelease() =>
        Assert.Equal("0.1.0-rc10", Releases.Newest(Sample(), UpdateChannel.Stable)!.Version.Text);

    [Fact]
    public void PreReleaseChannelTakesNewestWithAnInstaller() =>
        Assert.Equal("0.1.0-rc11", Releases.Newest(Sample(), UpdateChannel.PreRelease)!.Version.Text);

    [Fact]
    public void OfferOnlyNewerThanInstalled()
    {
        Assert.Null(Releases.Offer(Sample(), UpdateChannel.Stable, ReleaseVersion.Parse("0.1.0-rc10")));
        Assert.Null(Releases.Offer(Sample(), UpdateChannel.Stable, ReleaseVersion.Parse("0.1.0")));
        Assert.Equal("0.1.0-rc10", Releases.Offer(Sample(), UpdateChannel.Stable, ReleaseVersion.Parse("0.1.0-rc9"))!.Version.Text);
        Assert.Equal("0.1.0-rc11", Releases.Offer(Sample(), UpdateChannel.PreRelease, ReleaseVersion.Parse("0.1.0-rc10"))!.Version.Text);
        Assert.Equal("0.1.0-rc10", Releases.Offer(Sample(), UpdateChannel.Stable, null)!.Version.Text);
    }

    [Fact]
    public void ReleaseNotesBecomePlainLines()
    {
        var lines = ReleaseNotes.Render("# Title\r\n\nSome **bold** and [a link](https://x) and `code`.\n\n- one\n  - nested *it*\n1. first\n---\n<b>html</b> &amp; ![pic](p.png)\n```\nraw **kept**\n```");
        Assert.Equal((NoteStyle.Heading, "Title"), lines[0]);
        Assert.Equal((NoteStyle.Text, "Some bold and a link and code."), lines[2]);
        Assert.Equal((NoteStyle.Bullet, "\u2022 one"), lines[4]);
        Assert.Equal((NoteStyle.Bullet, "   \u2022 nested it"), lines[5]);
        Assert.Equal((NoteStyle.Bullet, "\u2022 first"), lines[6]);
        Assert.Equal((NoteStyle.Text, "html & pic"), lines[7]);
        Assert.Equal((NoteStyle.Text, "    raw **kept**"), lines[8]);
    }
}
