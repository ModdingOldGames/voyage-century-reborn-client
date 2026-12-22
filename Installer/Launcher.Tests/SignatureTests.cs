using System.Text;
using Reborn.Launcher.Core;
using Xunit;

public class SignatureTests
{
    internal static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
    internal static MinisignPublicKey TestKey => MinisignPublicKey.Parse(File.ReadAllText(Fixture("test.pub")));
    internal static byte[] Sums => File.ReadAllBytes(Fixture("SHA256SUMS"));
    internal static string Sig => File.ReadAllText(Fixture("SHA256SUMS.minisig"));

    [Fact]
    public void GoodSignatureVerifies() =>
        Assert.Equal("timestamp:1797900000\tfile:SHA256SUMS\thashed", Minisign.Verify(TestKey, Sums, Sig));

    [Fact]
    public void SignatureMadeByTheMinisignToolVerifies() =>
        Assert.Equal("real minisign", Minisign.Verify(TestKey, File.ReadAllBytes(Fixture("minisign-cli.txt")), File.ReadAllText(Fixture("minisign-cli.txt.minisig"))));

    [Fact]
    public void ChangedFileIsRejected()
    {
        var data = Sums;
        data[10] ^= 1;
        Assert.Throws<SignatureException>(() => Minisign.Verify(TestKey, data, Sig));
    }

    [Fact]
    public void ChangedTrustedCommentIsRejected() =>
        Assert.Throws<SignatureException>(() => Minisign.Verify(TestKey, Sums, Sig.Replace("timestamp:1797900000", "timestamp:1797900001")));

    [Fact]
    public void OtherKeyIsRejected()
    {
        var e = Assert.Throws<SignatureException>(() => Minisign.Verify(MinisignPublicKey.Release(), Sums, Sig));
        Assert.Contains("another key", e.Message);
    }

    [Fact]
    public void SameKeyIdWithOtherKeyBytesIsRejected()
    {
        var raw = Convert.FromBase64String(File.ReadAllLines(Fixture("test.pub"))[1]);
        raw[20] ^= 0x40;
        var forged = MinisignPublicKey.Parse("untrusted comment: x\n" + Convert.ToBase64String(raw));
        Assert.Throws<SignatureException>(() => Minisign.Verify(forged, Sums, Sig));
    }

    [Fact]
    public void LegacyUnhashedAndDamagedSignaturesAreRejected()
    {
        var lines = Sig.Split('\n');
        var raw = Convert.FromBase64String(lines[1]);
        raw[1] = (byte)'d'; // "Ed": signature of the raw file, refused
        lines[1] = Convert.ToBase64String(raw);
        Assert.Throws<SignatureException>(() => Minisign.Verify(TestKey, Sums, string.Join('\n', lines)));
        Assert.Throws<SignatureException>(() => Minisign.Verify(TestKey, Sums, ""));
        Assert.Throws<SignatureException>(() => Minisign.Verify(TestKey, Sums, "untrusted comment: x\nnot base64!\ntrusted comment: y\nzz"));
    }

    [Fact]
    public void ReleaseKeyIsEmbedded() => Assert.Equal(16, MinisignPublicKey.Release().Id.Length);

    [Fact]
    public void ChecksumsParse()
    {
        var sums = Checksums.Parse(Encoding.ASCII.GetString(Sums));
        Assert.Equal("3c65ea93424a9c362fec0e3a69ea36031e8a358441479dd665cc6110eabe7b08", sums["Voyage-Century-Reborn-0.2.0-win-x64.exe"]);
        Assert.Equal(2, sums.Count);
        Assert.Equal(new string('a', 64), Checksums.Parse(new string('A', 64) + " *ab\r\n")["ab"]);
        Assert.Throws<SignatureException>(() => Checksums.Parse(new string('a', 64) + "  x\n" + new string('b', 64) + "  x\n"));
    }
}
