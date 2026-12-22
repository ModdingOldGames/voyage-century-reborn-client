using System.Text;
using Org.BouncyCastle.Crypto.Digests;
using Org.BouncyCastle.Math.EC.Rfc8032;

namespace Reborn.Launcher.Core;

public sealed class SignatureException(string message) : Exception(message);

/// <summary>A minisign Ed25519 public key ("untrusted comment: ..." line, then base64 of "Ed" + key id + key).</summary>
public sealed class MinisignPublicKey
{
    public byte[] KeyId { get; }
    public byte[] Key { get; }
    MinisignPublicKey(byte[] id, byte[] key) { KeyId = id; Key = key; }

    /// <summary>Key id as minisign prints it.</summary>
    public string Id => Convert.ToHexString(KeyId.Reverse().ToArray());

    public static MinisignPublicKey Parse(string text)
    {
        string line = text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0 && !l.StartsWith("untrusted comment:")) ?? "";
        byte[] raw;
        try { raw = Convert.FromBase64String(line); }
        catch (FormatException) { throw new SignatureException("The public key is not valid base64."); }
        if (raw.Length != 42 || raw[0] != (byte)'E' || raw[1] != (byte)'d') throw new SignatureException("Not a minisign Ed25519 public key.");
        return new MinisignPublicKey(raw[2..10], raw[10..42]);
    }

    /// <summary>The release key built into the launcher (Installer/reborn-release.pub).</summary>
    public static MinisignPublicKey Release()
    {
        using var s = typeof(MinisignPublicKey).Assembly.GetManifestResourceStream("reborn-release.pub")
            ?? throw new SignatureException("The launcher has no release key.");
        return Parse(new StreamReader(s).ReadToEnd());
    }
}

/// <summary>Verifies minisign signatures (https://jedisct1.github.io/minisign/): the signature over the BLAKE2b-512 hash
/// of the file ("ED") and the global signature over signature + trusted comment. The legacy unhashed "Ed" form is refused.</summary>
public static class Minisign
{
    /// <summary>Returns the trusted comment; throws <see cref="SignatureException"/> on any mismatch.</summary>
    public static string Verify(MinisignPublicKey key, byte[] data, string signatureFile)
    {
        var lines = signatureFile.Replace("\r\n", "\n").Split('\n');
        if (lines.Length < 4 || !lines[0].StartsWith("untrusted comment:") || !lines[2].StartsWith("trusted comment: "))
            throw new SignatureException("The signature file is incomplete.");
        byte[] sig, global;
        try { sig = Convert.FromBase64String(lines[1].Trim()); global = Convert.FromBase64String(lines[3].Trim()); }
        catch (FormatException) { throw new SignatureException("The signature file is not valid base64."); }
        if (sig.Length != 74 || global.Length != 64) throw new SignatureException("The signature has the wrong length.");
        if (sig[0] != (byte)'E' || sig[1] != (byte)'D') throw new SignatureException("Unsupported signature algorithm (expected prehashed Ed25519).");
        if (!sig.AsSpan(2, 8).SequenceEqual(key.KeyId)) throw new SignatureException("The file was signed with another key.");
        var hash = new Blake2bDigest(512);
        hash.BlockUpdate(data, 0, data.Length);
        var digest = new byte[64];
        hash.DoFinal(digest, 0);
        if (!Ed25519.Verify(sig, 10, key.Key, 0, digest, 0, digest.Length)) throw new SignatureException("The signature does not match the file.");
        string trusted = lines[2]["trusted comment: ".Length..].TrimEnd('\r');
        byte[] comment = Encoding.UTF8.GetBytes(trusted);
        var signed = new byte[64 + comment.Length];
        Array.Copy(sig, 10, signed, 0, 64);
        comment.CopyTo(signed, 64);
        if (!Ed25519.Verify(global, 0, key.Key, 0, signed, 0, signed.Length)) throw new SignatureException("The trusted comment signature does not match.");
        return trusted;
    }
}
