namespace Reborn.Launcher.Core;

/// <summary>An update refused for safety (missing or bad signature, checksum mismatch): never install it.</summary>
public sealed class UpdateRefusedException(string message) : Exception(message);

public readonly record struct DownloadProgress(string Step, long Done, long Total);

/// <summary>Downloads a release's Windows setup into a per-version cache folder and verifies it: SHA256SUMS.minisig must be
/// a valid signature of SHA256SUMS by the launcher's built-in release key, and the setup's SHA-256 must be the one SHA256SUMS
/// lists. A stopped download resumes (HTTP Range) from its .part file; a verified setup already in the cache is reused.</summary>
public sealed class UpdateDownloader(HttpClient http, MinisignPublicKey key, string cacheRoot)
{
    public const string SumsName = "SHA256SUMS", SignatureName = "SHA256SUMS.minisig";

    public string FolderFor(ReleaseInfo r) => Path.Combine(cacheRoot, string.Concat(r.Version.Text.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' ? c : '_')));

    public async Task<string> DownloadAsync(ReleaseInfo release, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        var installer = release.WindowsInstaller ?? throw new UpdateRefusedException("Release " + release.Tag + " has no Windows setup.");
        var sumsAsset = release.Asset(SumsName) ?? throw new UpdateRefusedException("Release " + release.Tag + " has no SHA256SUMS. Update it manually.");
        var sigAsset = release.Asset(SignatureName) ?? throw new UpdateRefusedException("Release " + release.Tag + " is not signed (no SHA256SUMS.minisig). Update it manually after checking it.");
        if (installer.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || installer.Name.Contains(".."))
            throw new UpdateRefusedException("Unexpected setup file name " + installer.Name + ".");
        string dir = FolderFor(release);
        Directory.CreateDirectory(dir);

        progress?.Report(new("Checking the release signature", 0, 0));
        byte[] sums = await GetSmallAsync(sumsAsset.Url, 1 << 16, ct);
        byte[] sig = await GetSmallAsync(sigAsset.Url, 1 << 12, ct);
        try { Minisign.Verify(key, sums, System.Text.Encoding.UTF8.GetString(sig)); }
        catch (SignatureException e) { throw new UpdateRefusedException("The release signature is not valid: " + e.Message + " The update was not installed."); }
        string expected = Checksums.Parse(System.Text.Encoding.UTF8.GetString(sums)).GetValueOrDefault(installer.Name)
            ?? throw new UpdateRefusedException("SHA256SUMS does not list " + installer.Name + ".");

        string final = Path.Combine(dir, installer.Name), part = final + ".part";
        if (File.Exists(final))
        {
            progress?.Report(new("Checking the downloaded setup", 0, 0));
            if (await Checksums.HashFileAsync(final, ct) == expected) return final;
            File.Delete(final);
        }
        await DownloadResumableAsync(installer.Url, part, installer.Size, progress, ct);
        progress?.Report(new("Checking the downloaded setup", 0, 0));
        string actual = await Checksums.HashFileAsync(part, ct);
        if (actual != expected)
        {
            File.Delete(part);
            throw new UpdateRefusedException("The downloaded setup does not match its signed SHA-256 checksum (expected " + expected[..16]
                + "..., got " + actual[..16] + "...). It was deleted and not installed.");
        }
        File.Move(part, final, true);
        return final;
    }

    async Task<byte[]> GetSmallAsync(string url, int limit, CancellationToken ct)
    {
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        await using var s = await response.Content.ReadAsStreamAsync(ct);
        var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int n;
        while ((n = await s.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, n);
            if (buffer.Length > limit) throw new UpdateRefusedException("Unexpectedly large file at " + url + ".");
        }
        return buffer.ToArray();
    }

    async Task DownloadResumableAsync(string url, string part, long size, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        long have = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (size > 0 && have > size) { File.Delete(part); have = 0; }
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (have > 0) request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(have, null);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (have > 0 && response.StatusCode == System.Net.HttpStatusCode.RequestedRangeNotSatisfiable) return; // complete already
        response.EnsureSuccessStatusCode();
        bool resumed = have > 0 && response.StatusCode == System.Net.HttpStatusCode.PartialContent
            && response.Content.Headers.ContentRange?.From == have;
        if (!resumed) have = 0;
        long total = size > 0 ? size : (response.Content.Headers.ContentLength is long len ? len + have : -1);
        await using var input = await response.Content.ReadAsStreamAsync(ct);
        await using var output = new FileStream(part, resumed ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
        var buffer = new byte[1 << 16];
        long done = have;
        var last = DateTime.MinValue;
        int n;
        while ((n = await input.ReadAsync(buffer, ct)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, n), ct);
            done += n;
            if (DateTime.UtcNow - last > TimeSpan.FromMilliseconds(150)) { last = DateTime.UtcNow; progress?.Report(new("Downloading", done, total)); }
        }
        progress?.Report(new("Downloading", done, total));
    }
}
