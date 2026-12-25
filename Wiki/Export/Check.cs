using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// The handbook's release check (docs/releasing.md, "Handbook check"): the export stops when a table has fewer rows than the
/// server's own data, when the version or the server revision is not the release's, or when a section lost more than
/// <see cref="MostLoss"/> of its entries against the handbook now online. A loss is accepted only when Wiki/release-check.tsv
/// names it with its reason: the release, the section and both counts, so that one line cannot excuse a later loss.
/// </summary>
public static class HandbookCheck
{
    public const double MostLoss = 0.03;

    /// <summary>The counts of a data.js: every table's rows and the size of each page collection.</summary>
    public static Dictionary<string, int> Counts(JsonElement site)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (JsonElement t in site.GetProperty("tables").EnumerateArray())
            counts["table " + t.GetProperty("title").GetString()] = t.GetProperty("rows").GetArrayLength();
        foreach (string name in new[] { "npcs", "questItems", "craftPages", "guideLinks", "codex" })
            if (site.TryGetProperty(name, out JsonElement e) && e.ValueKind == JsonValueKind.Object) counts["pages " + name] = e.EnumerateObject().Count();
        if (site.TryGetProperty("quests", out JsonElement q) && q.TryGetProperty("pages", out JsonElement qp))
            counts["pages quests"] = qp.ValueKind == JsonValueKind.Array ? qp.GetArrayLength() : qp.EnumerateObject().Count();
        if (site.TryGetProperty("guides", out JsonElement g)) counts["pages guides"] = g.GetArrayLength();
        return counts;
    }

    public static JsonElement Read(string dataJs)
    {
        string s = File.ReadAllText(dataJs);
        int at = s.IndexOf('=');
        return JsonDocument.Parse(s[(at + 1)..].TrimEnd().TrimEnd(';')).RootElement.Clone();
    }

    /// <summary>The failures; empty when the handbook may go out.</summary>
    public static List<string> Run(string version, string revision, string? pinned, Dictionary<string, int> now, Dictionary<string, int> server,
        Dictionary<string, int>? online, string allowances)
    {
        var fail = new List<string>();
        if (!Regex.IsMatch(version, @"^\d+\.\d+\.\d+(-rc\d+)?$")) fail.Add($"version {version} is not a release version (0.1.0 or 0.1.0-rc12)");
        if (!Regex.IsMatch(revision, "^[0-9a-f]{40}$")) fail.Add($"server revision {revision} is not a full commit");
        else if (pinned != null && !string.Equals(pinned, revision, StringComparison.OrdinalIgnoreCase))
            fail.Add($"server revision {revision} is not the release's ({pinned} in Installer/server-revision.txt)");
        foreach ((string section, int expected) in server)
            if (now.GetValueOrDefault(section) < expected) fail.Add($"{section}: {now.GetValueOrDefault(section)} entries, the server has {expected}");
        if (online == null) return fail;
        var allowed = File.Exists(allowances)
            ? File.ReadAllLines(allowances).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')).Where(c => c.Length >= 5 && c[4].Trim().Length > 0)
                .Select(c => (Version: c[0].Trim(), Section: c[1].Trim(), From: c[2].Trim(), To: c[3].Trim())).ToHashSet()
            : [];
        foreach ((string section, int before) in online)
        {
            int after = now.GetValueOrDefault(section);
            if (after >= before * (1 - MostLoss)) continue;
            if (allowed.Contains((version, section, before.ToString(), after.ToString()))) continue;
            fail.Add($"{section}: {before} entries online, {after} now (-{100.0 * (before - after) / before:0.#} %). If that is right, name the reason in Wiki/release-check.tsv: "
                + $"{version}\t{section}\t{before}\t{after}\t<reason>");
        }
        return fail;
    }
}
