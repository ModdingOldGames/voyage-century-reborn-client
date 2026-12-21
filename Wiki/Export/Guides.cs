using System.Text.RegularExpressions;
using VoyageCentury.Core.Data;

/// <summary>
/// Guides (#Guides, #guide/&lt;id&gt;, site/guides.js): the player guides of the release server (docs/guides/*.md, format in that
/// folder's README.md; their tables are already filled from the server data by GuideTables). Each guide goes to data.js
/// with its front matter and markdown body; its cross links [[kind:id|label]] are resolved here into the handbook's own
/// pages (items, NPCs, quests, ships, creatures, skills, other guides). Screenshots (![caption](shot:name.png)) are
/// in-game pictures kept outside git: Wiki/capture/guide-shots.py copies them into site/guides/ and writes guide-shots.js.
/// </summary>
public static class HandbookGuides
{
    static readonly Regex LinkPattern = new(@"\[\[(?<kind>[a-z]+):(?<id>[^\]|\\]+)(\\?\|(?<label>[^\]]*))?\]\]");
    static readonly Regex ShotPattern = new(@"!\[[^\]]*\]\(shot:(?<file>[^)]+)\)");
    static readonly Regex GenMarker = new(@"^<!-- /?gen(:[^>]*)? -->\r?\n?", RegexOptions.Multiline);
    static readonly string[] CategoryOrder = ["Basics", "Character", "Combat", "Sea", "Economy", "World", "Society", "Extras"];

    public sealed record Guide(
        [property: System.Text.Json.Serialization.JsonPropertyName("id")] string Id,
        [property: System.Text.Json.Serialization.JsonPropertyName("title")] string Title,
        [property: System.Text.Json.Serialization.JsonPropertyName("category")] string Category,
        [property: System.Text.Json.Serialization.JsonPropertyName("order")] int Order,
        [property: System.Text.Json.Serialization.JsonPropertyName("summary")] string Summary,
        [property: System.Text.Json.Serialization.JsonPropertyName("related")] List<Cell> Related,
        [property: System.Text.Json.Serialization.JsonPropertyName("body")] string Body);

    public sealed record Result(IReadOnlyList<Guide> Guides, Dictionary<string, Cell> Links, IReadOnlyList<string> Shots);

    public static string Folder(string serverRoot) => Path.Combine(serverRoot, "docs", "guides");

    public static Result Build(string serverRoot, GameData data, IReadOnlyList<QuestDefinition> quests, IEnumerable<ShipDefinition> ships,
        Func<string, string> name, Func<int, string> scene)
    {
        string folder = Folder(serverRoot);
        var files = Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.md").Where(f => !Path.GetFileName(f).Equals("README.md", StringComparison.OrdinalIgnoreCase)).Order().ToList()
            : [];
        var parsed = new List<(Dictionary<string, string> Front, string Body)>();
        foreach (string file in files)
        {
            string text = File.ReadAllText(file).Replace("\r\n", "\n");
            if (!text.StartsWith("---\n", StringComparison.Ordinal)) continue;
            int end = text.IndexOf("\n---\n", 3, StringComparison.Ordinal);
            if (end < 0) throw new InvalidDataException(file + ": front matter not closed");
            var front = text[4..end].Split('\n').Where(l => l.Contains(':'))
                .ToDictionary(l => l[..l.IndexOf(':')].Trim(), l => l[(l.IndexOf(':') + 1)..].Trim());
            string body = GenMarker.Replace(text[(end + 5)..], "").Trim() + "\n";
            parsed.Add((front, body));
        }
        var titles = parsed.ToDictionary(p => p.Front["id"], p => p.Front.GetValueOrDefault("title", p.Front["id"]));
        var questNames = quests.ToDictionary(q => q.Id, q => q.Name);
        var shipNames = ships.Select(s => s.Name).ToHashSet();

        var links = new Dictionary<string, Cell>(StringComparer.Ordinal);
        Cell Resolve(string kind, string id, string? label)
        {
            string Shown(string fallback) => label is { Length: > 0 } ? label : fallback;
            switch (kind)
            {
                case "guide" when titles.TryGetValue(id, out string? title): return new Cell(Shown(title), "#guide/" + id);
                case "item": return new Cell(Shown(name(id)), "#item/" + Uri.EscapeDataString(id));
                case "npc" when int.TryParse(id, out int npc) && data.Npcs.TryGetValue(npc, out var n): return new Cell(Shown(OpenVCO.Formats.Misc.NpcNameTable.Label(n.PersonalName, n.Title, name(n.Name))), "#npc/" + npc);
                case "quest" when int.TryParse(id, out int quest) && questNames.TryGetValue(quest, out string? q): return new Cell(Shown(name(q)), "#quest/" + quest);
                case "monster" when int.TryParse(id, out int monster) && data.Monsters.TryGetValue(monster, out var m):
                    return new Cell(Shown(name(m.Name)), "#creature/" + HandbookModels.MonsterKey(m.Model));
                case "ship" when shipNames.Contains(id): return new Cell(Shown(name(id)), "#ship/" + Uri.EscapeDataString(id));
                case "skill": return new Cell(Shown(name(id)), "#skill/" + Uri.EscapeDataString(id));
                case "scene" when int.TryParse(id, out int s): return new Cell(Shown(scene(s)), null);
                default: return new Cell(Shown(id), null);
            }
        }
        var shots = new SortedSet<string>(StringComparer.Ordinal);
        var guides = new List<Guide>();
        foreach (var (front, body) in parsed)
        {
            foreach (Match link in LinkPattern.Matches(body))
            {
                string kind = link.Groups["kind"].Value, id = link.Groups["id"].Value.Trim(), label = link.Groups["label"].Value;
                links.TryAdd(kind + ":" + id + (label.Length > 0 ? "|" + label : ""), Resolve(kind, id, label));
            }
            foreach (Match shot in ShotPattern.Matches(body)) shots.Add(shot.Groups["file"].Value);
            var related = front.GetValueOrDefault("related", "").Trim('[', ']').Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(t => t.Contains(':')).Select(t => Resolve(t[..t.IndexOf(':')], t[(t.IndexOf(':') + 1)..], null)).ToList();
            string gid = front["id"];
            guides.Add(new Guide(gid, titles[gid], front.GetValueOrDefault("category", "Extras"),
                int.TryParse(front.GetValueOrDefault("order"), out int o) ? o : 999, front.GetValueOrDefault("summary", ""), related, body));
        }
        var ordered = guides.OrderBy(g => Array.IndexOf(CategoryOrder, g.Category) is int i && i >= 0 ? i : CategoryOrder.Length)
            .ThenBy(g => g.Order).ToList();
        return new Result(ordered, links, shots.ToList());
    }
}
