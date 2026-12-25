using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;

/// <summary>
/// The "Sea enemies" table: the server's roster of NPC ships (SeaWorld.Roster: encounters, navy, world-map captains and
/// bosses, battlefields, sea instances, traffic, bounty captains, sieges), built by the same code that puts them to sea. A ship
/// sized to the captain is one row with its weakest and strongest form. Loot from SeaWorld.SpoilsOf.
/// </summary>
public static class HandbookSea
{
    public static readonly string[] Fields =
        ["Picture", "Ship", "Met", "Where", "Level", "Hull", "Sail", "Crew", "Cannons a side", "Gun", "Silver", "Sink XP", "Loot", "Loot in full", "How it is sized", "Model", "ID"];

    /// <summary>Columns shown on a ship's page only (wiki.js "hidden").</summary>
    public static readonly string[] PageOnly = ["Loot in full", "How it is sized", "Model", "ID"];

    public sealed record Row(string Key, SeaRosterEntry Entry, object[] Cells);

    // the ladder's numbers (seacombat.json Ranks; server docs/sea-combat.md section 3)
    static readonly Origin LadderStats = new(Provenance.Estimate, "pirate ladder numbers chosen for the server: hull/sail 60 % and crew 80 % of the warship class of tier rank-1, guns 60 % of its half battery, silver 150 x rank^1.6, kind and elite/boss factors (seacombat.json Ranks/Kinds, docs/sea-combat.md section 3) [server]", null);
    static readonly Origin LadderLevel = new(Provenance.Guide, "sea battle level of each rank from the fan bands (vc.woniu.com rwxj/zmrw, hhsj.17173.com zhanmeng), interpolated between anchors (docs/sea-combat.md section 3) [high]", null);
    static readonly Origin LadderNames = new(Provenance.Game, "0.70 namelist.idres pirate captains IDName00005019-5031 and task.ini ship names region + rank + type [high]", null);

    sealed class NoAccounts : IAccountBackend
    {
        public Dictionary<string, AccountRecord> Load() => new(StringComparer.OrdinalIgnoreCase);
        public void Save(Dictionary<string, AccountRecord> accounts) { }
    }

    /// <summary>A server context that reads the data and opens nothing (no port, no account file written).</summary>
    public static ServerContext Context(VoyageCentury.Core.Configuration.EmulatorSettings settings, GameData data)
        => new(settings, data, new AccountRepository(new NoAccounts()));

    public static List<Row> Build(SeaWorld world, GameData data, Func<string, string> name, Func<int, string> scene, Func<string, bool> itemPage)
    {
        var rows = new List<Row>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var rankNames = world.Combat.Ranks.ToDictionary(r => r.Rank, r => r.Name);
        foreach (SeaRosterEntry e in world.Roster())
        {
            SeaNpcDefinition low = e.Ship, high = e.Strongest;
            if (!seen.Add($"{low.Name}|{e.Where}|{low.Level}|{low.Hull}|{high.Hull}|{low.Cannons}|{low.Loot}")) continue;
            string title = Title(e, rankNames);
            string key = Slug(e.Group + "-" + title);
            for (int n = 2; !keys.Add(key); n++) key = Slug(e.Group + "-" + title) + "-" + n;
            Origin? source = Provenance.Primary(e.Source, new Origin(Provenance.Estimate, string.IsNullOrEmpty(e.Source) ? "no source recorded" : e.Source, null));
            // a documented boss hull (world-map spawns with their own Hull) speaks for itself; the ladder's numbers otherwise
            Origin stats = e.OwnStats ? Provenance.Of(e.Source, new Regex(@"hull|stats|\bHP\b", RegexOptions.IgnoreCase), source)! : LadderStats;
            Origin level = e.Group is "Harbour" or "Siege" ? stats : LadderLevel;
            bool ladderName = e.Group is "Encounter" or "Battlefield" or "Traffic" && low.Name.EndsWith(" Ship", StringComparison.Ordinal);
            var cells = new object[]
            {
                "",
                (ladderName ? LadderNames : source!).On(title, "#sea/" + Uri.EscapeDataString(key)),
                e.Group,
                source!.On(e.Where.Length > 0 ? e.Where : scene(low.Scene)),
                level.On(Range(low.Level, high.Level)),
                stats.On(Range(low.Hull, high.Hull)),
                stats.On(Range(low.Sail, high.Sail)),
                stats.On(Range(low.Sailors, high.Sailors)),
                stats.On(Range(low.Cannons, high.Cannons)),
                Gun(name, itemPage, low, high),
                Range(low.Gold, high.Gold),
                Range(SinkXp(world, low), SinkXp(world, high)),
                Loot(world, name, low, e.Ranged, brief: true),
                Loot(world, name, low, e.Ranged, brief: false),
                e.Rule.Length > 0 ? e.Rule : "Fixed: the same ship every time.",
                low.Model,
                key,
            };
            rows.Add(new Row(key, e, cells));
        }
        return rows.OrderBy(r => r.Entry.Ship.Level).ThenBy(r => Group(r.Entry.Group)).ThenBy(r => (string)((Cell)r.Cells[1]).T, StringComparer.Ordinal).ToList();
    }

    static int Group(string g) => Array.IndexOf(new[] { "Harbour", "Encounter", "Navy", "Traffic", "Battlefield", "World map", "Sea instance", "Bounty", "Siege" }, g);

    static string Title(SeaRosterEntry e, Dictionary<int, string> ranks)
    {
        SeaNpcDefinition low = e.Ship, high = e.Strongest;
        if (!e.Ranged || low.Name == high.Name && low.Rank == high.Rank) return low.Name;
        if (ranks.TryGetValue(low.Rank, out string? a) && ranks.TryGetValue(high.Rank, out string? b) && low.Name.Contains(a + " ", StringComparison.Ordinal))
            return low.Name.Replace(a + " ", "", StringComparison.Ordinal) + $" ({a} to {b})";
        return low.Name + $" (rank {low.Rank} to {high.Rank})";
    }

    static string Range(long a, long b)
    {
        string f(long v) => v.ToString("#,0", CultureInfo.InvariantCulture);
        return a == b ? f(a) : f(Math.Min(a, b)) + " - " + f(Math.Max(a, b));
    }

    static long SinkXp(SeaWorld world, SeaNpcDefinition d) => d.Rank <= 0 ? 0
        : (long)d.Hull * Math.Max(0, world.Combat.SinkExperiencePercentOfHull) / 100 * Math.Max(0, d.ExperiencePercent) / 100 * Math.Max(0, d.HitExperiencePercent) / 100;

    static object Gun(Func<string, string> name, Func<string, bool> itemPage, SeaNpcDefinition low, SeaNpcDefinition high)
    {
        string a = name(low.Cannon), b = name(high.Cannon);
        if (a.Length == 0) a = low.Cannon;
        if (b.Length == 0) b = high.Cannon;
        return a != b ? a + " to " + b : itemPage(low.Cannon) ? new Cell(a, "#item/" + Uri.EscapeDataString(low.Cannon)) : a;
    }

    static string Loot(SeaWorld world, Func<string, string> name, SeaNpcDefinition ship, bool ranged, bool brief)
    {
        string Pct(double p) => p.ToString(p < 1 ? "0.##" : p < 10 ? "0.#" : "0", CultureInfo.InvariantCulture) + "%";
        string N(string item) => name(item) is { Length: > 0 } t ? t : item;
        var parts = new List<string>();
        foreach (SeaSpoil s in world.SpoilsOf(ship))
        {
            string amount = s.Max > s.Min ? $" x{s.Min}-{s.Max}" : s.Min > 1 ? $" x{s.Min}" : "";
            if (brief)
            {
                parts.Add(s.Kind switch
                {
                    "loot" => $"{N(s.Items[0])}{amount} {Pct(s.ChancePercent)}",
                    "drawing" or "rank drawing" => s.Items.Count == 1 && !ranged ? $"{N(s.Items[0])} {Pct(s.ChancePercent)}" : $"{Family(s.Items.Select(N))} {Pct(s.ChancePercent)}",
                    "goods" => $"trade goods {Pct(s.ChancePercent)}",
                    "cloth" => $"cloth {Pct(s.ChancePercent)}",
                    "map piece" => $"map piece {Pct(s.ChancePercent)}",
                    _ => $"{s.Kind} {Pct(s.ChancePercent)}",
                });
                continue;
            }
            parts.Add(s.Kind switch
            {
                "loot" => $"{N(s.Items[0])}{amount} ({Pct(s.ChancePercent)})",
                "rank drawing" when ranged => $"one of the drawings of its rank ({Pct(s.ChancePercent)}; at its weakest: {string.Join(", ", s.Items.Select(N))})",
                "drawing" or "rank drawing" => s.Items.Count == 1 ? $"{N(s.Items[0])} ({Pct(s.ChancePercent)})"
                    : $"one of {s.Items.Count} drawings: {string.Join(", ", s.Items.Select(N))} ({Pct(s.ChancePercent)})",
                "goods" => s.Items.Count == 0 ? $"{s.Note}{amount} (100%)" : ranged ? $"trade goods of its rank{amount} (100%)" : $"{s.Note}{amount} (100%)",
                "cloth" => ranged ? $"cloth of its rank{amount} ({Pct(s.ChancePercent)})" : $"{N(s.Items[0])}{amount} ({Pct(s.ChancePercent)})",
                "map piece" => $"a treasure map piece ({Pct(s.ChancePercent)})",
                _ => $"{string.Join(", ", s.Items.Select(N))} ({Pct(s.ChancePercent)})",
            });
        }
        return parts.Count == 0 ? "-" : string.Join(brief ? ", " : "; ", parts);
    }

    /// <summary>A list of drawings by what most of them have in common ("dragon drawing", "officer drawing", "admiral
    /// drawing"); "drawing" when nothing is shared by most.</summary>
    static string Family(IEnumerable<string> names)
    {
        var list = names.ToList();
        string[] skip = ["Drawing", "of", "the", "Class", "Level"];
        var word = list.SelectMany(n => n.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct()).Where(w => !skip.Contains(w) && w.Length > 2)
            .GroupBy(w => w).Select(g => (g.Key, Count: g.Count())).OrderByDescending(g => g.Count).FirstOrDefault();
        return word.Key != null && word.Count * 10 >= list.Count * 6 ? word.Key.ToLowerInvariant() + " drawing" : "drawing";
    }

    static string Slug(string s)
    {
        var b = new StringBuilder();
        foreach (char c in s.ToLowerInvariant()) b.Append(char.IsLetterOrDigit(c) && c < 128 ? c : '-');
        return Regex.Replace(b.ToString(), "-+", "-").Trim('-');
    }
}
