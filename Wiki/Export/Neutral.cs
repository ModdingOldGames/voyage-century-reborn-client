using System.Text.RegularExpressions;

/// <summary>
/// The neutral wordings for peoples that the server's TextFixes (OpenVCO.Formats, from server e38f5f73) applies to the 0.70 texts,
/// applied here to the handbook's published data for a release whose server predates them (rc12), so that the published
/// handbook repeats no insult (publish-checks/check_insults.py). The same table as the server's; nothing else changes.
/// </summary>
public static class HandbookNeutral
{
    static readonly (string Old, string New)[] Phrases =
    [
        ("Aboriginal's Secret Recipe", "The Secret Recipe"),
        ("Aboriginals' Handicraft", "Local Handicraft"),
        ("Aboriginal Handicrafts are", "Local handicrafts are"),
        ("Aboriginal Woodcarving", "Local Woodcarving"),
        ("The Aboriginal recipe", "The secret recipe"),
        ("Aboriginal Recipe", "The Secret Recipe"),
        ("The aborigines of Mallorca", "The islanders of Mallorca"),
        ("aborigines on Mallorca Island", "islanders on Mallorca Island"),
        ("luxuries for aboriginals", "luxuries for the local people"),
        ("surrounded by aboriginals", "surrounded by local people"),
        ("told aboriginals", "told the local people"),
        ("local aboriginals", "the local people"),
        ("the aboriginals", "the local people"),
        ("Australian Aborigines are witness", "Aboriginal Australians are witness"),
        ("$Aboriginals$", "$Local people$"),
        ("$Aboriginal$", "$Local man$"),
        ("the Orientals write", "the Chinese write"),
    ];

    /// <summary>Our title of quest 73903 (server TextFixes.Title), and the title it replaces as the quest book reads it.</summary>
    public const string WrestlingTitle = "The Wrestling Match";

    /// <summary>JSON text (as System.Text.Json writes it: an apostrophe is \u0027) with the wordings replaced.</summary>
    public static string Apply(string json, string? wrestlingTitle)
    {
        static string J(string s) => s.Replace("'", "\\u0027");
        foreach ((string old, string ours) in Phrases) json = json.Replace(J(old), J(ours), StringComparison.Ordinal);
        // the quest book's own title of quest 73903, as the export wrote it
        wrestlingTitle ??= Regex.Match(json, @"""id"":73903,""name"":""([^""]+)""") is { Success: true } m ? m.Groups[1].Value : null;
        if (!string.IsNullOrEmpty(wrestlingTitle) && wrestlingTitle != WrestlingTitle)
            json = json.Replace("\"" + wrestlingTitle + "\"", "\"" + WrestlingTitle + "\"", StringComparison.Ordinal)
                .Replace("|" + wrestlingTitle + "\"", "|" + WrestlingTitle + "\"", StringComparison.Ordinal);
        // the fan list's own title of that quest, quoted in its source note
        json = Regex.Replace(json, @"Accra #3 \\u0027[^\\""]*?Wrestling\\u0027", "Accra #3 \\u0027" + WrestlingTitle + "\\u0027 (title reworded by OpenVCO: the source had an insulting one)");
        return json;
    }
}
