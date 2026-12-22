namespace Reborn.Launcher.Core;

/// <summary>A release version such as 0.1.0, 0.1.0-rc10 or v0.2.0-beta.2. Ordered as SemVer 2, except that a
/// pre-release identifier mixing letters and digits compares its digits as a number (rc9 &lt; rc10), as release tags are written.</summary>
public sealed class ReleaseVersion : IComparable<ReleaseVersion>, IEquatable<ReleaseVersion>
{
    public int Major { get; }
    public int Minor { get; }
    public int Patch { get; }
    public string[] Pre { get; }
    public string Text { get; }

    ReleaseVersion(int major, int minor, int patch, string[] pre, string text)
    {
        Major = major; Minor = minor; Patch = patch; Pre = pre; Text = text;
    }

    public bool IsPreRelease => Pre.Length > 0;

    public static bool TryParse(string? text, out ReleaseVersion version)
    {
        version = null!;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string s = text.Trim();
        if (s.StartsWith('v') || s.StartsWith('V')) s = s[1..];
        int plus = s.IndexOf('+');
        if (plus >= 0) s = s[..plus];
        string[] pre = [];
        int dash = s.IndexOf('-');
        if (dash >= 0)
        {
            pre = s[(dash + 1)..].Split('.');
            if (pre.Any(p => p.Length == 0 || !p.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))) return false;
            s = s[..dash];
        }
        string[] core = s.Split('.');
        if (core.Length != 3) return false;
        var n = new int[3];
        for (int i = 0; i < 3; i++)
            if (core[i].Length == 0 || !core[i].All(char.IsAsciiDigit) || !int.TryParse(core[i], out n[i])) return false;
        version = new ReleaseVersion(n[0], n[1], n[2], pre, s + (pre.Length > 0 ? "-" + string.Join('.', pre) : ""));
        return true;
    }

    public static ReleaseVersion? Parse(string? text) => TryParse(text, out var v) ? v : null;

    public int CompareTo(ReleaseVersion? other)
    {
        if (other is null) return 1;
        int c = Major.CompareTo(other.Major);
        if (c == 0) c = Minor.CompareTo(other.Minor);
        if (c == 0) c = Patch.CompareTo(other.Patch);
        if (c != 0) return Math.Sign(c);
        // a release ranks above its pre-releases
        if (Pre.Length == 0 && other.Pre.Length == 0) return 0;
        if (Pre.Length == 0) return 1;
        if (other.Pre.Length == 0) return -1;
        for (int i = 0; i < Math.Min(Pre.Length, other.Pre.Length); i++)
        {
            c = CompareIdentifier(Pre[i], other.Pre[i]);
            if (c != 0) return Math.Sign(c);
        }
        return Math.Sign(Pre.Length.CompareTo(other.Pre.Length));
    }

    static int CompareIdentifier(string a, string b)
    {
        bool an = a.All(char.IsAsciiDigit), bn = b.All(char.IsAsciiDigit);
        if (an && bn) return CompareNumbers(a, b);
        if (an) return -1;
        if (bn) return 1;
        // natural order: runs of digits compare as numbers, letters ordinally
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsAsciiDigit(a[i]) && char.IsAsciiDigit(b[j]))
            {
                int si = i, sj = j;
                while (i < a.Length && char.IsAsciiDigit(a[i])) i++;
                while (j < b.Length && char.IsAsciiDigit(b[j])) j++;
                int c = CompareNumbers(a[si..i], b[sj..j]);
                if (c != 0) return c;
            }
            else
            {
                int c = a[i].CompareTo(b[j]);
                if (c != 0) return c;
                i++; j++;
            }
        }
        return (a.Length - i).CompareTo(b.Length - j);
    }

    static int CompareNumbers(string a, string b)
    {
        a = a.TrimStart('0'); b = b.TrimStart('0');
        return a.Length != b.Length ? a.Length.CompareTo(b.Length) : string.CompareOrdinal(a, b);
    }

    public bool Equals(ReleaseVersion? other) => other is not null && CompareTo(other) == 0;
    public override bool Equals(object? obj) => obj is ReleaseVersion v && Equals(v);
    public override int GetHashCode() => HashCode.Combine(Major, Minor, Patch, string.Join('.', Pre).ToLowerInvariant());
    public override string ToString() => Text;
    public static bool operator <(ReleaseVersion a, ReleaseVersion b) => a.CompareTo(b) < 0;
    public static bool operator >(ReleaseVersion a, ReleaseVersion b) => a.CompareTo(b) > 0;
}
