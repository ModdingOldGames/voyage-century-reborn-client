using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

/// <summary>
/// Provenance markers for handbook values (see ../README.md "Provenance markers"). A value cell is either a plain string or
/// number, or a <see cref="Cell"/>: text plus an optional link and an optional marker kind with the source note behind it.
/// The server's content keeps a free-text Source per record whose "; "-separated segments end in a confidence mark
/// ([high], [medium], [low], [server], [estimate], [deviation], [gap], [bbo-1.9 client, low]); <see cref="Provenance.Of"/>
/// picks the segment about one field and turns its mark into a kind:
/// game = read from the 0.70 client (or parsed from its text), bbo = Bounty Bay Online client data, guide = a period guide,
/// fan site or research table (with its link when the segment has one), est = an estimate or a rule chosen for the server.
/// </summary>
public sealed record Cell(
    [property: JsonPropertyName("t")] object T,
    [property: JsonPropertyName("h"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? H = null,
    [property: JsonPropertyName("p"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? P = null,
    [property: JsonPropertyName("n"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? N = null,
    [property: JsonPropertyName("u"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? U = null);

/// <summary>Where one value came from: <see cref="Kind"/> (game, bbo, guide, est), the source note and a link.</summary>
public sealed record Origin(string Kind, string Note, string? Url)
{
    public Cell On(object value, string? href = null) => new(value, href, Kind, Note, Url);
}

public static class Provenance
{
    public const string Game = "game", Bbo = "bbo", Guide = "guide", Estimate = "est";

    private static readonly Regex Mark = new(@"\[(high|medium-high|medium|low|server|estimate|estimated[^\]]*|deviation|gap|research|bbo[^\]]*)\b[^\]]*\]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Url = new(@"https?://[^\s)\],;]+", RegexOptions.Compiled);
    private static readonly Regex GuideWords = new(@"research|fandom|wiki|https?://|\bIGG\b|guide|17173|forum|gamefaqs|vken85|youtube|video|tristan|strategywiki|sina|woniu|sfvc|quest-givers|fan |almanac", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex BboWords = new(@"\bbbo\b|bbo-1\.9|bounty bay", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>The "; "-separated segments of a Source string (separators inside brackets or parentheses are kept).</summary>
    public static List<string> Segments(string? source)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(source)) return result;
        int depth = 0, start = 0;
        for (int i = 0; i < source.Length; i++)
        {
            char c = source[i];
            if (c is '(' or '[') depth++;
            else if (c is ')' or ']') depth = Math.Max(0, depth - 1);
            else if ((c == ';' || c == '|') && depth == 0)
            {
                Add(source[start..i]);
                start = i + 1;
            }
        }
        Add(source[start..]);
        return result;
        void Add(string s) { if (s.Trim().Length > 0) result.Add(s.Trim()); }
    }

    /// <summary>The kind of one segment, or null when it carries no confidence mark.</summary>
    public static Origin? Classify(string segment)
    {
        MatchCollection marks = Mark.Matches(segment);
        if (marks.Count == 0) return null;
        string mark = marks[^1].Groups[1].Value.ToLowerInvariant();
        string? url = Url.Match(segment) is { Success: true } u ? u.Value : null;
        string note = segment.Length > 420 ? segment[..417] + "..." : segment;
        if (BboWords.IsMatch(segment)) return new(Bbo, note, url);
        if (mark.StartsWith("high") || mark.StartsWith("medium") || mark == "research")
            return new(GuideWords.IsMatch(segment) ? Guide : Game, note, url);
        return new(Estimate, note, url);
    }

    /// <summary>
    /// The origin of one field: the last marked segment of <paramref name="source"/> that matches <paramref name="topic"/>
    /// (later passes append their corrections), else <paramref name="fallback"/>.
    /// </summary>
    public static Origin? Of(string? source, Regex topic, Origin? fallback = null, Func<string, bool>? skip = null)
    {
        Origin? found = null;
        foreach (string segment in Segments(source))
            if (topic.IsMatch(segment) && (skip == null || !skip(segment)) && Classify(segment) is { } origin) found = origin;
        return found ?? fallback;
    }

    /// <summary>A segment that only says the server nudged a position by up to 3 m onto open ground: it keeps the origin of the
    /// position it moved (a 0.70 map mark stays game data).</summary>
    public static bool Nudge(string segment)
        => Regex.Match(segment, @"moved (\d+(?:\.\d+)?) m to the nearest open ground") is { Success: true } m
           && double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) <= 3.0;

    /// <summary>A Bounty Bay Online segment: it speaks for the values it names (rewards), not for the rest of the record.</summary>
    public static bool IsBbo(string segment) => BboWords.IsMatch(segment);

    /// <summary>The first marked segment (the record's main source), else <paramref name="fallback"/>.</summary>
    public static Origin? Primary(string? source, Origin? fallback = null)
        => Segments(source).Select(Classify).FirstOrDefault(o => o != null) ?? fallback;
}
