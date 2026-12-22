using System.Net;
using System.Net.Http.Headers;
using Reborn.Launcher.Core;
using Xunit;

public class DownloaderTests : IDisposable
{
    readonly string _cache = Path.Combine(Path.GetTempPath(), "reborn-launcher-test-" + Guid.NewGuid().ToString("N"));
    static readonly byte[] Setup = Enumerable.Range(0, 300000).Select(i => (byte)(i % 251)).ToArray();
    public void Dispose() { if (Directory.Exists(_cache)) Directory.Delete(_cache, true); }

    /// <summary>Serves files by URL path; honours Range; records requests.</summary>
    sealed class FakeServer(Dictionary<string, byte[]> files) : HttpMessageHandler
    {
        public readonly List<HttpRequestMessage> Requests = [];
        public int FailAfter = -1;   // cut the setup body after this many bytes (a dropped connection)
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            if (!files.TryGetValue(request.RequestUri!.AbsolutePath, out var body)) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            long from = request.Headers.Range?.Ranges.First().From ?? 0;
            var slice = body[(int)from..];
            if (FailAfter >= 0 && slice.Length > FailAfter) slice = slice[..FailAfter];
            var r = new HttpResponseMessage(from > 0 ? HttpStatusCode.PartialContent : HttpStatusCode.OK) { Content = new ByteArrayContent(slice) };
            if (from > 0) r.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, body.Length - 1, body.Length);
            return Task.FromResult(r);
        }
    }

    static ReleaseInfo Release(bool signed = true, bool sums = true) => new("v0.2.0", ReleaseVersion.Parse("0.2.0")!, "Reborn 0.2.0", "", false, "", null,
        new List<ReleaseAsset> { new("Voyage-Century-Reborn-0.2.0-win-x64.exe", "https://fake/setup.exe", Setup.Length) }
            .Concat(sums ? [new ReleaseAsset("SHA256SUMS", "https://fake/SHA256SUMS", 1)] : [])
            .Concat(signed ? [new ReleaseAsset("SHA256SUMS.minisig", "https://fake/SHA256SUMS.minisig", 1)] : []).ToList());

    Dictionary<string, byte[]> Files(byte[]? setup = null, byte[]? sig = null) => new()
    {
        ["/setup.exe"] = setup ?? Setup,
        ["/SHA256SUMS"] = SignatureTests.Sums,
        ["/SHA256SUMS.minisig"] = sig ?? File.ReadAllBytes(SignatureTests.Fixture("SHA256SUMS.minisig")),
    };

    UpdateDownloader Downloader(FakeServer server) => new(new HttpClient(server), SignatureTests.TestKey, _cache);

    [Fact]
    public async Task GoodReleaseDownloadsAndVerifies()
    {
        var server = new FakeServer(Files());
        string path = await Downloader(server).DownloadAsync(Release(), null, default);
        Assert.Equal(Setup, File.ReadAllBytes(path));
        Assert.False(File.Exists(path + ".part"));
        // a second run reuses the verified file without downloading it again
        server.Requests.Clear();
        Assert.Equal(path, await Downloader(server).DownloadAsync(Release(), null, default));
        Assert.DoesNotContain(server.Requests, r => r.RequestUri!.AbsolutePath == "/setup.exe");
    }

    [Fact]
    public async Task TamperedSetupIsRefusedAndDeleted()
    {
        var bad = (byte[])Setup.Clone();
        bad[1234] ^= 0xFF;
        var d = Downloader(new FakeServer(Files(setup: bad)));
        var e = await Assert.ThrowsAsync<UpdateRefusedException>(() => d.DownloadAsync(Release(), null, default));
        Assert.Contains("checksum", e.Message);
        Assert.Empty(Directory.EnumerateFiles(_cache, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task BadSignatureIsRefusedBeforeTheDownload()
    {
        var sig = File.ReadAllText(SignatureTests.Fixture("SHA256SUMS.minisig")).Replace("timestamp:1797900000", "timestamp:1");
        var server = new FakeServer(Files(sig: System.Text.Encoding.UTF8.GetBytes(sig)));
        await Assert.ThrowsAsync<UpdateRefusedException>(() => Downloader(server).DownloadAsync(Release(), null, default));
        Assert.DoesNotContain(server.Requests, r => r.RequestUri!.AbsolutePath == "/setup.exe");
    }

    [Fact]
    public async Task ReleaseKeyRejectsTestSignature()
    {
        var d = new UpdateDownloader(new HttpClient(new FakeServer(Files())), MinisignPublicKey.Release(), _cache);
        await Assert.ThrowsAsync<UpdateRefusedException>(() => d.DownloadAsync(Release(), null, default));
    }

    [Fact]
    public async Task MissingSignatureOrChecksumsIsRefused()
    {
        var e = await Assert.ThrowsAsync<UpdateRefusedException>(() => Downloader(new FakeServer(Files())).DownloadAsync(Release(signed: false), null, default));
        Assert.Contains("not signed", e.Message);
        await Assert.ThrowsAsync<UpdateRefusedException>(() => Downloader(new FakeServer(Files())).DownloadAsync(Release(sums: false), null, default));
    }

    [Fact]
    public async Task StoppedDownloadResumesWithRange()
    {
        var server = new FakeServer(Files()) { FailAfter = 100000 };
        var d = Downloader(server);
        // the first attempt ends early: checksum mismatch would delete it, so cut it with a cancellation instead
        var progress = new Progress<DownloadProgress>();
        string part = Path.Combine(d.FolderFor(Release()), "Voyage-Century-Reborn-0.2.0-win-x64.exe.part");
        Directory.CreateDirectory(Path.GetDirectoryName(part)!);
        File.WriteAllBytes(part, Setup[..100000]);
        server.FailAfter = -1;
        string path = await d.DownloadAsync(Release(), progress, default);
        Assert.Equal(Setup, File.ReadAllBytes(path));
        var get = server.Requests.Last(r => r.RequestUri!.AbsolutePath == "/setup.exe");
        Assert.Equal(100000, get.Headers.Range!.Ranges.First().From);
    }

    [Fact]
    public async Task CancelKeepsThePartialFile()
    {
        var server = new FakeServer(Files());
        var d = Downloader(server);
        using var cts = new CancellationTokenSource();
        var progress = new SyncProgress(p => { if (p.Step == "Downloading" && p.Done > 0) cts.Cancel(); });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => d.DownloadAsync(Release(), progress, cts.Token));
        Assert.True(File.Exists(Path.Combine(d.FolderFor(Release()), "Voyage-Century-Reborn-0.2.0-win-x64.exe.part")));
        Assert.Equal(Setup, File.ReadAllBytes(await d.DownloadAsync(Release(), null, default)));
    }

    sealed class SyncProgress(Action<DownloadProgress> report) : IProgress<DownloadProgress> { public void Report(DownloadProgress value) => report(value); }
}
