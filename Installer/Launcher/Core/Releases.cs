using System.Net.Http.Headers;
using System.Text.Json;

namespace Reborn.Launcher.Core;

public sealed record ReleaseAsset(string Name, string Url, long Size);

public sealed record ReleaseInfo(string Tag, ReleaseVersion Version, string Title, string Body, bool PreRelease, string PageUrl,
    DateTimeOffset? Published, IReadOnlyList<ReleaseAsset> Assets)
{
    public ReleaseAsset? Asset(string name) => Assets.FirstOrDefault(a => a.Name == name);
    /// <summary>The Windows setup: Voyage-Century-Reborn-&lt;version&gt;-win-x64.exe.</summary>
    public ReleaseAsset? WindowsInstaller =>
        Asset("Voyage-Century-Reborn-" + Version + "-win-x64.exe")
        ?? Assets.FirstOrDefault(a => a.Name.StartsWith("Voyage-Century-Reborn-") && a.Name.EndsWith("-win-x64.exe"));
}

public enum UpdateChannel { Stable, PreRelease }

/// <summary>The public GitHub Releases list of the client repository. The only network call besides downloading an update:
/// unauthenticated, no cookies, User-Agent "VoyageCenturyRebornLauncher/&lt;version&gt;" and nothing about the player.</summary>
public static class Releases
{
    public const string Repository = "ModdingOldGames/voyage-century-reborn-client";
    public const string DefaultUrl = "https://api.github.com/repos/" + Repository + "/releases?per_page=30";
    public const string PageUrl = "https://github.com/" + Repository + "/releases";
    /// <summary>Tests only: a local fake release list (the files are still verified against the built-in key).</summary>
    public const string UrlOverride = "REBORN_LAUNCHER_RELEASES_URL";

    public static string Url => Environment.GetEnvironmentVariable(UrlOverride) is { Length: > 0 } u ? u : DefaultUrl;

    public static HttpClient CreateClient(string launcherVersion, TimeSpan timeout)
    {
        var http = new HttpClient(new SocketsHttpHandler { UseCookies = false, AutomaticDecompression = System.Net.DecompressionMethods.All,
            AllowAutoRedirect = true, MaxAutomaticRedirections = 5 }) { Timeout = timeout };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("VoyageCenturyRebornLauncher", Sanitize(launcherVersion)));
        return http;
    }

    static string Sanitize(string v) => new string(v.Where(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-').ToArray()) is { Length: > 0 } s ? s : "0";

    public static async Task<IReadOnlyList<ReleaseInfo>> FetchAsync(HttpClient http, CancellationToken ct, string? url = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url ?? Url);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadAsStringAsync(ct));
    }

    /// <summary>Releases with a version tag; drafts and tags that are no version are left out.</summary>
    public static IReadOnlyList<ReleaseInfo> Parse(string json)
    {
        var list = new List<ReleaseInfo>();
        using var doc = JsonDocument.Parse(json);
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            if (r.TryGetProperty("draft", out var d) && d.ValueKind == JsonValueKind.True) continue;
            string tag = Str(r, "tag_name");
            if (!ReleaseVersion.TryParse(tag, out var version)) continue;
            var assets = new List<ReleaseAsset>();
            if (r.TryGetProperty("assets", out var a) && a.ValueKind == JsonValueKind.Array)
                foreach (var x in a.EnumerateArray())
                    assets.Add(new ReleaseAsset(Str(x, "name"), Str(x, "browser_download_url"),
                        x.TryGetProperty("size", out var s) && s.TryGetInt64(out long n) ? n : -1));
            DateTimeOffset? published = DateTimeOffset.TryParse(Str(r, "published_at"), out var p) ? p : null;
            list.Add(new ReleaseInfo(tag, version, Str(r, "name") is { Length: > 0 } t ? t : tag, Str(r, "body"),
                r.TryGetProperty("prerelease", out var pr) && pr.ValueKind == JsonValueKind.True, Str(r, "html_url"), published, assets));
        }
        return list;
    }

    static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    /// <summary>The newest release of the channel that has a Windows setup. Stable takes only releases GitHub does not
    /// mark as pre-release (every release candidate published as Latest counts); pre-release takes all.</summary>
    public static ReleaseInfo? Newest(IEnumerable<ReleaseInfo> releases, UpdateChannel channel) =>
        releases.Where(r => (channel == UpdateChannel.PreRelease || !r.PreRelease) && r.WindowsInstaller != null)
                .OrderByDescending(r => r.Version).FirstOrDefault();

    /// <summary>The release to offer: newer than the installed version (an unknown installed version is offered the newest).</summary>
    public static ReleaseInfo? Offer(IEnumerable<ReleaseInfo> releases, UpdateChannel channel, ReleaseVersion? installed) =>
        Newest(releases, channel) is { } newest && (installed is null || newest.Version > installed) ? newest : null;

    public static ReleaseInfo? Find(IEnumerable<ReleaseInfo> releases, ReleaseVersion? version) =>
        version is null ? null : releases.FirstOrDefault(r => r.Version.Equals(version));
}
