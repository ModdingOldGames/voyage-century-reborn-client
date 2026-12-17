using System.Globalization;
using System.Text.Json;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;

/// <summary>
/// Skills &amp; Stunts (#Skills%20%26%20Stunts, "#skill/&lt;KEY&gt;" opens it searched for one skill): the 17 skills with their
/// lesson fee, the 59 special skills (US_*) with what every level does (StuntEffects, the server's mechanics), SP,
/// cooldown, the skill level each level needs and its price, and the development-route stunts and knowledge
/// (WORK_USKILL_* / WORK_MAKE_*) with their 0.70 per-level text; plus the Skill Tutors and the stunt levels each teaches.
/// Descriptions are the 0.70 client's hover text (generated catalog-tooltips.json). Research:
/// vco-server-emulator docs/research/bbo-wiki-crossref-skills.md.
/// </summary>
public static class HandbookSkills
{
    public static readonly string[] Fields = ["Name", "Family", "Kind", "Requires", "SP", "Cooldown", "Levels", "Price", "Description", "ID"];
    public static readonly string[] TutorFields = ["Skill Tutor", "Port", "Special-skill levels taught", "ID"];

    static readonly Origin Client = new(Provenance.Game, "0.70 client hover text (Suspend.ini)", null);
    static readonly Origin Mechanics = new(Provenance.Estimate, "server mechanics (StuntEffects): per-level numbers the 0.70 text does not give; which are 0.70 text, research or server values is listed in the server's docs/special-skills.md", null);
    static readonly Origin StuntFee = new(Provenance.Estimate, "server rule: 300 silver x level and 1 stunt point a level; neither the 0.70 nor the BBO client gives stunt prices", null);
    static readonly Origin ServerCooldown = new(Provenance.Estimate, "server value: the 0.70 text gives no cooldown", null);
    static readonly Origin SeaCooldown = new(Provenance.Guide, "English 2007 game research [high]: voyage stunts 100 SP, 120 s", null);
    static readonly Origin Gate = new(Provenance.Estimate, "server rule: stunt level n needs skill level 6n-5 (ultimates skill 40, late craft stunts skill 60)", null);

    static Origin LessonFee(int price070) => new(Provenance.Bbo,
        $"BBO live Skill Tutor: \"Learnning [Fishing] costs [1000] silvers\" (2026-12-15), the fee of every lesson by the project's decision (2026-12-17); the 0.70 fee was {price070:N0}", null);

    static string Family(string skill) => skill switch
    {
        "SKILL_SWORD" or "SKILL_FALCHION" or "SKILL_AXE" or "SKILL_SHOT" => "Weapons",
        "SKILL_HAND" => "Bare hands",
        "SKILL_NAVIGATE" => "Sailing",
        "SKILL_SEABATTLE" => "Sea battle",
        "SKILL_SPEECHCRAFT" => "Trade",
        "SKILL_LEECHCRAFT" => "Medicine",
        "SKILL_LUMBER" or "SKILL_MINING" or "SKILL_PLANTING" or "SKILL_HALIEUTICS" => "Gathering",
        _ => "Crafting",
    };

    sealed class TipFile { public List<Tip> Stunts { get; set; } = []; public List<Tip> Other { get; set; } = []; }
    sealed class Tip { public string Key { get; set; } = ""; public string Title { get; set; } = ""; public List<string> Lines { get; set; } = []; }

    static string Clean(IEnumerable<string> lines) =>
        string.Join(" ", lines.Where(l => !l.Contains("${")).Select(l => l.Replace('\u0003', ' ').Trim('\\', ' '))).Trim();

    public static IEnumerable<object[]> Rows(EmulatorSettings settings, GameData data, Func<string, string> name)
    {
        string path = Path.Combine(GeneratedContent.Folder(settings), "catalog-tooltips.json");
        var file = File.Exists(path) ? JsonSerializer.Deserialize<TipFile>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new() : new();
        var tips = file.Stunts.Concat(file.Other).GroupBy(t => t.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var rules = data.Rules.Skills;
        string Skill(string key) => name(key) is { Length: > 0 } n ? n : key;
        object Link(string key) => new Cell(Skill(key), "#skill/" + key);

        // skills: a lesson at any Skill Tutor, or every captain's from the start
        var lessons = ClientSession.LessonCatalog.ToDictionary(l => l.Key);
        foreach (string key in tips.Keys.Where(k => k.StartsWith("SKILL_", StringComparison.Ordinal)).Order())
        {
            lessons.TryGetValue(key, out SkillLesson? lesson);
            string requires = lesson == null ? "" : lesson.AnyBattleSkill ? $"any weapon skill {lesson.RequiredLevel}"
                : lesson.Requires.Length > 0 ? $"{Skill(lesson.Requires)} {lesson.RequiredLevel}" : "";
            object price = lesson == null ? "Every captain has it" : LessonFee(lesson.Price070).On($"{lesson.Price:N0} silver at a Skill Tutor");
            yield return [Link(key), Family(key), "Skill", requires, "", "", "Levels 1-" + rules.PhaseTwoCap + " by use (Skill XP table)", price, Client.On(tips[key].Title.Trim()), key];
        }

        // special skills: every level from the server's mechanics
        var inputs = new StuntEffects.Inputs(data.Rules, SeaNpcs.Load(settings).Rules, SeaContent.Load(settings).Encounters, RecipeBook.For(settings).Rules.SuccessStuntPercentPerLevel);
        foreach (StuntEffects.Info info in StuntEffects.All(inputs))
        {
            tips.TryGetValue(info.Key, out Tip? tip);
            string title = tip?.Title.Trim('\\', ' ') is { Length: > 0 } t ? t : info.Key;
            var levels = info.Levels.Select((effect, i) => $"Lv {i + 1} ({Skill(info.Skill)} {ClientSession.StuntSkillNeeded(rules, info.Key, i + 1)}): {effect}");
            bool sea = info.Key is "US_ATTACK" or "US_CHASE" or "US_SPEEDUP";
            object sp = info.SpCost > 0 ? Client.On(info.SpCost) : "Passive";
            object cooldown = info.CooldownSeconds <= 0 ? "" : (sea ? SeaCooldown : ServerCooldown).On(Seconds(info.CooldownSeconds));
            yield return [new Cell(title, "#skill/" + info.Skill), Family(info.Skill), info.SpCost > 0 ? "Special skill (active)" : "Special skill (passive)",
                Gate.On($"{Skill(info.Skill)} {ClientSession.StuntSkillNeeded(rules, info.Key, 1)}"), sp, cooldown,
                Mechanics.On(string.Join("\n", levels)),
                StuntFee.On(info.MaxLevel == 1 ? $"{rules.StuntPrice:N0} silver + 1 stunt point" : $"{rules.StuntPrice:N0} x level silver + 1 stunt point a level (level {info.MaxLevel}: {rules.StuntPrice * info.MaxLevel:N0})"),
                Client.On(tip == null ? "" : Clean(tip.Lines)), info.Key];
        }

        // development routes and knowledge: the 0.70 text itself lists every level
        foreach (WorkStunt stunt in WorkStuntCatalog.Stunts.Values.OrderBy(s => s.Pool).ThenBy(s => s.Title))
        {
            string requires = string.Join(", ", stunt.Requires.Select(r => (WorkStuntCatalog.Find(r.Key)?.Title ?? r.Key) + " " + r.Level));
            yield return [stunt.Title, stunt.Make ? "Knowledge" : stunt.Sea ? "Sea route" : "Land route",
                stunt.Make ? "Knowledge" : stunt.Active ? "Route stunt (active)" : "Route stunt (passive)", requires,
                stunt.SpCost > 0 ? Client.On(stunt.SpCost) : stunt.Active ? "" : "Passive",
                stunt.CooldownSeconds > 0 ? Client.On(Seconds(stunt.CooldownSeconds)) : "",
                Client.On(RouteLevels(stunt, tips)), "Route points (profession window)",
                Client.On(stunt.Text.Replace('\u0003', ' ').Trim()), stunt.Key];
        }
    }

    /// <summary>The route tree's "Level n: ..." lines (WORK_USKILL_X1..5 / WORK_MAKE_*), or the highest level.</summary>
    static string RouteLevels(WorkStunt stunt, Dictionary<string, Tip> tips)
    {
        Tip? tree = tips.TryGetValue(stunt.Key, out Tip? own) && own.Lines.Any(IsLevel) ? own
            : tips.Values.FirstOrDefault(t => t.Key.Length > stunt.Key.Length && t.Key.StartsWith(stunt.Key, StringComparison.OrdinalIgnoreCase)
                && t.Key[stunt.Key.Length..].All(char.IsDigit) && t.Lines.Any(IsLevel));
        var lines = tree?.Lines.Where(IsLevel).Select(l => l.Trim()).Distinct().ToList() ?? [];
        return lines.Count > 0 ? string.Join("\n", lines) : $"Highest level {stunt.MaxLevel}";
    }

    static bool IsLevel(string line) => System.Text.RegularExpressions.Regex.IsMatch(line, @"^\s*(?:Level\s*\d+\s*:|\d+\s*points?\s*:)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>Skill Tutors (an NPC with the Skill Tutor option) and the highest special-skill level each teaches.</summary>
    public static IEnumerable<object[]> Tutors(GameData data, Func<string, string> name, Func<int, string> scene) =>
        data.Npcs.Values.Where(n => n.Options.Any(o => o.Action == DialogueAction.SkillTutor)).OrderBy(n => scene(n.Scene))
            .Select(n => new object[] { new Cell(name(n.Name), $"#npc/{n.Id}"), scene(n.Scene), n.StuntCap, n.Id });

    static string Seconds(int s) => s % 60 == 0 && s >= 60 ? (s / 60).ToString(CultureInfo.InvariantCulture) + " min" : s.ToString(CultureInfo.InvariantCulture) + " s";
}
