using System.Globalization;
using System.Text.RegularExpressions;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;

/// <summary>
/// Crafting (#Crafting, site/crafting.js): every recipe of the release server grouped by craft and skill level, and the
/// crafting side of item pages: a drawing's page shows the recipes it teaches and where the drawing comes from (shops,
/// quests, monsters, pirates), a product's page the recipe that makes it, a material's page the recipes that use it.
/// Server data: RecipeBook (generated recipes.json from the 0.70 makingitem.ini, the second pass of
/// research-070/items/crafting_products_070.csv, DrawingDrops / DrawingSources from drawing_sources_070.csv) after
/// RecipeBook.PlaceDrawings. Research: vco-server-emulator docs/research/bbo-wiki-crossref-crafting.md.
/// </summary>
public static class HandbookCrafting
{
    static readonly Origin ShopRule = new(Provenance.Guide,
        "drawings are sold beside their family's articles (wikihouse: the Athens Blacksmith sells Cutlass / Infantry Falchion / Sax / Short Gun Drawing beside those weapons) [medium]", null);
    static readonly Origin TrafficRule = new(Provenance.Estimate,
        "armed merchant and trade ship captains drop their rank's command-weapon drawing (woniu captain pages (c)2008 name the drawings; seacombat.json Traffic.DrawingPercent 15 % is the server's rate) [estimate]", null);
    static readonly Origin LootRule = new(Provenance.Estimate, "server loot table (resources.json LootTables) [estimate]", null);
    static readonly Origin SuccessRule = new(Provenance.Guide, "success at the recipe level, +10 % a skill level above it, at most 95 %: Steam VCO crafting guide (post-2010) [medium]", null);
    static readonly Origin NoSource = new(Provenance.Estimate, "no source names a shop, quest or drop for this drawing: the server lets its recipes come with the skill [server]", null);
    static readonly Origin ClientRecipe = new(Provenance.Game, "0.70 client makingitem.ini (skill, level, materials, time) [high]", null);

    static readonly Regex SuccessTopic = new(@"success", RegexOptions.IgnoreCase);

    public static string Craft(string skill, Func<string, string> name)
    {
        string text = name(skill);
        if (text.Length > 0 && text != skill) return text;
        string bare = skill.StartsWith("SKILL_", StringComparison.Ordinal) ? skill[6..] : skill;
        return bare.Length == 0 ? skill : char.ToUpperInvariant(bare[0]) + bare[1..].ToLowerInvariant().Replace('_', ' ');
    }

    static string Href(string key) => "#item/" + Uri.EscapeDataString(key);

    /// <summary>One recipe as the site draws it (crafting.js): product, craft, level, materials, drawing, success, time.</summary>
    static object Recipe(RecipeDefinition r, RecipeRules rules, Func<string, string> name)
    {
        // the first segment says where skill, level, materials and time come from (makingitem.ini, or the second pass's
        // crafting_products_070.csv row); later research segments only confirm or note
        var origin = Provenance.Primary(r.Source, ClientRecipe) ?? ClientRecipe;
        var success = Provenance.Of(r.Source, SuccessTopic, SuccessRule) ?? SuccessRule;
        string chance = r.SuccessPercent <= 0 ? "always" : $"{r.SuccessPercent} % at level {r.SkillLevel}, +{rules.SuccessPerLevelPercent} % a level above, at most {rules.MaxSuccessPercent} %";
        return new
        {
            key = r.Name,
            product = origin.On(name(r.Name) + (r.Amount > 1 ? $" × {r.Amount}" : ""), Href(r.Name)),
            craft = new Cell(Craft(r.Category, name), "#skill/" + r.Category),
            skill = r.Category,
            level = origin.On(r.SkillLevel),
            materials = r.Ingredients.Select(i => new Cell($"{name(i.Name)} × {i.Amount}", Href(i.Name))).ToArray(),
            drawing = r.Drawing.Length > 0 ? new Cell(name(r.Drawing), Href(r.Drawing)) : null,
            success = success.On(chance),
            time = origin.On($"{r.Seconds} s"),
        };
    }

    public sealed record Result(object Index, Dictionary<string, object> Pages);

    public static Result Build(EmulatorSettings settings, GameData data, IReadOnlyList<QuestDefinition> quests, Func<string, string> name, Func<int, string> scene)
    {
        RecipeBook book = RecipeBook.For(settings);
        RecipeRules rules = book.Rules;
        var recipes = book.All.Where(r => name(r.Name).Length > 0).ToList();

        // where each drawing comes from
        var from = new Dictionary<string, List<Cell>>(StringComparer.Ordinal);
        void From(string drawing, Cell cell)
        {
            if (!from.TryGetValue(drawing, out var list)) from[drawing] = list = [];
            if (!list.Any(c => Equals(c.T, cell.T))) list.Add(cell);
        }
        var drawings = book.DrawingBases.Keys.ToHashSet(StringComparer.Ordinal);
        foreach (NpcDefinition npc in data.Npcs.Values.Where(n => n.Shop != null).OrderBy(n => name(n.Name), StringComparer.Ordinal))
            foreach (string item in npc.Shop!.Values.SelectMany(p => p).Distinct())
                if (drawings.Contains(item)) From(item, ShopRule.On($"Shop: {OpenVCO.Formats.Misc.NpcNameTable.Label(npc.PersonalName, npc.Title, name(npc.Name))}, {Regex.Replace(scene(npc.Scene), @" · \d+$", "")}", $"#npc/{npc.Id}"));
        foreach (QuestDefinition q in quests)
            foreach (QuestItem reward in q.RewardItems.Where(i => drawings.Contains(i.Name)))
            {
                var origin = Provenance.Of(q.Source, new Regex(Regex.Escape(reward.Name) + "|reward", RegexOptions.IgnoreCase), Provenance.Primary(q.Source)) ?? ClientRecipe;
                From(reward.Name, origin.On($"Quest reward: {(name(q.Name) is { Length: > 0 } t ? t : "Quest " + q.Id)}", $"#quest/{q.Id}"));
            }
        GameplayData gameplay = GameplayData.For(settings);
        foreach (MonsterDefinition m in data.Monsters.Values.GroupBy(m => m.Name).Select(g => g.First()).OrderBy(m => m.Level))
            foreach (LootDrop drop in gameplay.LootFor(m).Where(d => d.ChancePercent > 0 && drawings.Contains(d.Item)))
                From(drop.Item, LootRule.On($"Drop: {name(m.Name)} (level {m.Level}, {drop.ChancePercent} %)", "#creature/" + HandbookModels.MonsterKey(m.Model)));
        var seaShips = SeaNpcs.Load(settings).Ships;
        foreach (DrawingDrop drop in book.DrawingDrops)
        {
            var origin = new Origin(Provenance.Estimate, drop.Source, null);
            string target = drop.Target.StartsWith("rank:", StringComparison.Ordinal)
                ? $"Pirate captains of rank {drop.Target[5..]}" : drop.Target.StartsWith("ship:", StringComparison.Ordinal) ? drop.Target[5..] : drop.Target;
            var ship = drop.Target.StartsWith("ship:", StringComparison.Ordinal) ? seaShips.FirstOrDefault(s => name(s.Name) == target || s.Name == target) : null;
            foreach (string d in drop.Drawings)
                From(d, origin.On($"Sea drop: {target} (one of {drop.Drawings.Count} drawings, {drop.ChancePercent} % a sinking)", ship != null ? "#sea/" + HandbookModels.SeaKey(ship) : null));
        }
        for (int n = 1009; n <= 1048; n++)
            if (drawings.Contains($"IDName_XDJ00{n}")) From($"IDName_XDJ00{n}", TrafficRule.On("Sea drop: armed merchant and trade ship captains of its rank (15 %)"));

        // pages: drawings, products, materials
        var uses = new Dictionary<string, Uses>(StringComparer.Ordinal);
        var pages = new Dictionary<string, object>(StringComparer.Ordinal);
        var teaches = book.DrawingBases.Keys.ToDictionary(d => d, d => recipes.Where(r => r.Drawing == d).ToList(), StringComparer.Ordinal);
        // a drawing that gates nothing (sold nowhere, no other source) still names the recipes of its family
        var family = book.DrawingBases.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        foreach (string d in drawings)
        {
            var taught = teaches[d];
            var ungated = taught.Count == 0
                ? recipes.Where(r => r.Drawing.Length == 0 && (r.Name == family[d] || ItemCatalog.Text(r.Name, "GoodsType") == ItemCatalog.Text(family[d], "GoodsType") && name(r.Name).Contains(name(family[d]), StringComparison.Ordinal))).ToList()
                : [];
            pages[d] = new
            {
                teaches = taught.Concat(ungated).Select(r => Recipe(r, rules, name)).ToArray(),
                gated = taught.Count > 0,
                from = from.TryGetValue(d, out var cells) ? cells.ToArray() : [NoSource.On("No shop, quest or drop: its recipes come with the skill")],
            };
        }
        foreach (RecipeDefinition r in recipes)
        {
            Page(r.Name).made.Add(Recipe(r, rules, name));
            foreach (RecipeIngredient i in r.Ingredients) Page(i.Name).usedIn.Add(new Cell(name(r.Name), Href(r.Name)));
        }
        foreach ((string key, Uses use) in uses)
        {
            object made = use.made.ToArray(), usedIn = use.usedIn.DistinctBy(c => c.H).ToArray();
            pages[key] = pages.TryGetValue(key, out object? drawingPage) ? new { drawing = drawingPage, made, usedIn } : new { made, usedIn };
        }

        // the index: craft -> level band (1-10, 11-20, ...) -> recipes
        var index = recipes.GroupBy(r => r.Category).OrderBy(g => Craft(g.Key, name), StringComparer.Ordinal)
            .Select(g => new
            {
                craft = Craft(g.Key, name),
                skill = g.Key,
                bands = g.GroupBy(r => (Math.Max(1, r.SkillLevel) - 1) / 10).OrderBy(b => b.Key).Select(b => new
                {
                    title = $"Level {b.Key * 10 + 1}-{b.Key * 10 + 10}",
                    recipes = b.OrderBy(r => r.SkillLevel).ThenBy(r => name(r.Name), StringComparer.Ordinal).Select(r => Recipe(r, rules, name)).ToArray(),
                }).ToArray(),
            }).ToArray();
        return new Result(new { crafts = index, count = recipes.Count, drawings = drawings.Count }, pages);

        Uses Page(string key) => uses.TryGetValue(key, out Uses? u) ? u : uses[key] = new Uses();
    }

    sealed class Uses
    {
        public readonly List<object> made = [];
        public readonly List<Cell> usedIn = [];
    }
}
