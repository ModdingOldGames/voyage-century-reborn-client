using System.Text.RegularExpressions;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Data.Codex;

/// <summary>
/// Pages taken from the in-game Codex (server Data/Codex, docs/codex.md), so that the handbook and the Codex tell the same:
/// the item pages' Codex part (stats, sold by, dropped by, gathered, crafted, quest rewards, used to make), the places and
/// the pets. Blocks keep the Codex shape (T, Text, Value, Mark, Rows); its links [[kind:id|label]] become handbook routes
/// ([[#route|label]], or the bare label when the handbook has no page for it). site/codex.js draws them.
/// </summary>
public static class HandbookCodex
{
    static readonly Regex Link = new(@"\[\[([a-z]+):([^|\]]+)\|([^\]]*)\]\]", RegexOptions.Compiled);

    public sealed record Result(Dictionary<string, object[]> Pages, object[][] Places, object[][] Pets);

    public static Result Build(CodexBook codex, GameData data, IReadOnlyCollection<ShipDefinition> ships, Func<string, string?> route)
    {
        var pages = new Dictionary<string, object[]>(StringComparer.Ordinal);
        string Convert(string text) => Link.Replace(text, m => route(m.Groups[1].Value + "/" + m.Groups[2].Value) is { } href ? $"[[{href}|{m.Groups[3].Value}]]" : m.Groups[3].Value);
        // "no source" is the Codex's own note, which before the Codex's ship-loot index (codex-sources) also stands on articles
        // only sunk ships give: the handbook's item page has the sea drops, so the note is left out rather than contradict them
        object[] Blocks(string kind, string id) => codex.Page(kind, id).Blocks.Where(b => b.T != "go" && !(kind == "item" && b.Text.StartsWith("No shop, creature, recipe or quest", StringComparison.Ordinal)))
            .Select(b => (object)new { t = b.T, x = Convert(b.Text), v = b.Value.Length > 0 ? Convert(b.Value) : null, m = b.Mark.Length > 0 ? b.Mark : null,
                r = b.Rows.Length > 0 ? b.Rows.Select(r => r.Cells.Select(Convert).ToArray()).ToArray() : null }).ToArray();
        foreach (string key in ItemCatalog.Names.Where(k => codex.Has("item", k))) pages["item/" + key] = Blocks("item", key);
        var places = new List<object[]>();
        foreach (var (kind, label) in new[] { ("scene", "Places"), ("pet", "Pets") })
        {
            CodexList all = codex.List(kind, "");
            foreach (string group in all.Groups)
                foreach (CodexHit hit in codex.List(kind, group).Hits)
                {
                    string r = (kind == "scene" ? "place/" : "pet/") + hit.Id;
                    pages[r] = Blocks(kind, hit.Id);
                    places.Add([kind, new Cell(hit.Name, "#" + r), group, hit.Sub, hit.Id]);
                }
        }
        return new Result(pages, places.Where(p => (string)p[0] == "scene").Select(p => p[1..]).ToArray(), places.Where(p => (string)p[0] == "pet").Select(p => p[1..]).ToArray());
    }
}
