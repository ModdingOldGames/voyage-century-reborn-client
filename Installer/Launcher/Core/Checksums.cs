using System.Security.Cryptography;

namespace Reborn.Launcher.Core;

/// <summary>SHA256SUMS as sha256sum writes it: "&lt;64 hex&gt;  &lt;name&gt;" (or " *&lt;name&gt;") per line.</summary>
public static class Checksums
{
    public static Dictionary<string, string> Parse(string text)
    {
        var sums = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length < 66) continue;
            string hash = line[..64];
            if (!hash.All(Uri.IsHexDigit) || line[64] != ' ') continue;
            string name = line[65..];
            if (name.StartsWith(' ') || name.StartsWith('*')) name = name[1..];
            if (name.Length == 0 || sums.ContainsKey(name)) throw new SignatureException("SHA256SUMS lists " + name + " twice or empty.");
            sums[name] = hash.ToLowerInvariant();
        }
        return sums;
    }

    public static async Task<string> HashFileAsync(string path, CancellationToken ct = default)
    {
        await using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(s, ct)).ToLowerInvariant();
    }
}
