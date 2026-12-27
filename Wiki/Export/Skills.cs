using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;

/// <summary>
/// Skills &amp; Stunts (site/skills.js): the 17 skills with their lesson fee and title ladder, the 59 special skills (US_*)
/// with what every level does (StuntEffects, the server's mechanics), SP, cooldown, the skill level each level needs and its
/// price, and the development-route stunts and knowledge (WORK_USKILL_* / WORK_MAKE_*) with their 0.70 per-level text;
/// plus the Skill Tutors and the stunt levels each teaches. Descriptions are the 0.70 client's hover text (generated
/// catalog-tooltips.json). Research: vco-server-emulator docs/research/bbo-wiki-crossref-skills.md.
/// <para>
/// Besides the table rows, <see cref="Build"/> makes the tree model (data.js "skills"): families (one per skill, one per
/// development route, one for the production knowledge), the nodes with their requirements (the edges of the trees) and,
/// for the route trees, each stunt's place in the five 0.70 route windows (dlg*SkillRoute.xml, read from the user's 0.70
/// install at export time: only the positions, no art). Its manifest lines ask the release player for each icon, cropped
/// from the game's own Skill Tutor and route windows (ItemCapture "icon:" rows).
/// </para>
/// </summary>
public static class HandbookSkills
{
    public static readonly string[] Fields = ["Icon", "Name", "Family", "Kind", "Requires", "SP", "Cooldown", "Levels", "Price", "Description", "ID"];
    public static readonly string[] TutorFields = ["Skill Tutor", "Port", "Special-skill levels taught", "ID"];
    /// <summary>images.js prefix of the icon pictures ("skill:US_SWORD1").</summary>
    public const string Pic = "skill:";

    static readonly Origin Client = new(Provenance.Game, "0.70 client hover text (Suspend.ini)", null);
    static readonly Origin Mechanics = new(Provenance.Estimate, "server mechanics (StuntEffects): per-level numbers the 0.70 text does not give; which are 0.70 text, research or server values is listed in the server's docs/special-skills.md", null);
    static readonly Origin StuntFee = new(Provenance.Estimate, "server rule: 300 silver x level and 1 stunt point a level; neither the 0.70 nor the BBO client gives stunt prices", null);
    static readonly Origin ServerCooldown = new(Provenance.Estimate, "server value: the 0.70 text gives no cooldown", null);
    static readonly Origin SeaCooldown = new(Provenance.Guide, "English 2007 game research [high]: voyage stunts 100 SP, 120 s", null);
    static readonly Origin Gate = new(Provenance.Estimate, "server rule: stunt level n needs skill level 6n-5 (ultimates skill 40, late craft stunts skill 60)", null);
    static readonly Origin RouteTree = new(Provenance.Game, "0.70 route tree text (Suspend.ini WORK_USKILL_*1 \"Requirement\")", null);
    static readonly Origin RouteWindow = new(Provenance.Game, "0.70 route windows (UI/main/dlg/dlg*SkillRoute.xml): which stunts each development route offers, and where", null);
    static readonly Origin RoutePoints = new(Provenance.Game, "0.70 e-book (ebooktask.ini EB040901-905, research secB [high]): route points by profession level, here at the highest level", null);
    static readonly Origin Titles = new(Provenance.Guide, "titles: the 0.70 client's title strings (namelist.idres); milestones and fees: research sec3_skills_and_promotions and StrategyWiki \"Voyage Century/Skills\" (2009-11) [high]", null);
    static readonly Origin StuntPoints = new(Provenance.Estimate, "server rule: stunt points at learning a skill and every few skill levels", null);

    static Origin LessonFee(int price070) => new(Provenance.Bbo,
        $"BBO live Skill Tutor: \"Learnning [Fishing] costs [1000] silvers\" (2026-12-15), the fee of every lesson by the project's decision (2026-12-17); the 0.70 fee was {price070:N0}", null);

    /// <summary>The landing page's groups of skill families, in the Skill Tutor's order within each.</summary>
    static readonly (string Group, string[] Skills)[] Groups =
    [
        ("Land combat", ["SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT", "SKILL_HAND"]),
        ("At sea", ["SKILL_NAVIGATE", "SKILL_SEABATTLE"]),
        ("Trade and medicine", ["SKILL_SPEECHCRAFT", "SKILL_LEECHCRAFT"]),
        ("Gathering", ["SKILL_LUMBER", "SKILL_MINING", "SKILL_PLANTING", "SKILL_HALIEUTICS"]),
        ("Crafting", ["SKILL_FOUNDRY", "SKILL_ALCHEMY", "SKILL_SHIPBUILDING", "SKILL_SEWING"]),
    ];
    const string RouteGroup = "Development routes";

    /// <summary>The route dialog's names of the five routes (dlgSelectWork, WorkType 1-5; docs/systems-070.md).</summary>
    static readonly string[] RouteNames = ["Regius Army", "Cross Army", "Sea Rover", "Hunter", "Weapon Dealer"];

    static string FamilyId(string skill) => skill.Replace("SKILL_", "", StringComparison.Ordinal).ToLowerInvariant();
    static string Slug(string s) => Regex.Replace(s.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');

    sealed class TipFile { public List<Tip> Stunts { get; set; } = []; public List<Tip> Other { get; set; } = []; }
    sealed class Tip { public string Key { get; set; } = ""; public string Title { get; set; } = ""; public List<string> Lines { get; set; } = []; }

    static string Clean(IEnumerable<string> lines) =>
        string.Join(" ", lines.Where(l => !l.Contains("${")).Select(l => l.Replace('\u0003', ' ').Trim('\\', ' '))).Trim();

    /// <summary>A short line for a tree tooltip: the first sentence, at most about 150 characters.</summary>
    static string Short(string text)
    {
        text = Regex.Replace(text.Replace('\u0003', ' '), @"\s+", " ").Trim();
        int stop = text.IndexOf(". ", StringComparison.Ordinal);
        if (stop > 20) text = text[..(stop + 1)];
        return text.Length > 150 ? text[..147].TrimEnd() + "..." : text;
    }

    /// <summary>One node of the trees: a skill, special skill, route stunt, knowledge or title (data.js skills.nodes).</summary>
    sealed class Node
    {
        public string Key = "", Name = "", Kind = "";
        public List<string> Families = [];
        public object? Sp, Cooldown, Price, Description, Levels, Extra;
        public int Max;
        /// <summary>Skill level the first level needs (special skills, titles).</summary>
        public Cell? At;
        public string Skill = "", Pool = "", Effect = "";
        public List<object> Requires = [];
        public List<string> Routes = [];

        public Dictionary<string, object> Json() => new Dictionary<string, object?>
        {
            ["n"] = Name, ["k"] = Kind, ["f"] = Families, ["sp"] = Sp, ["cd"] = Cooldown, ["max"] = Max, ["at"] = At,
            ["skill"] = Skill.Length > 0 ? Skill : null, ["pool"] = Pool.Length > 0 ? Pool : null, ["e"] = Effect,
            ["req"] = Requires, ["voc"] = Routes.Count > 0 ? Routes : null, ["price"] = Price, ["d"] = Description, ["lv"] = Levels,
            ["x"] = Extra,
        }.Where(p => p.Value != null).ToDictionary(p => p.Key, p => p.Value!);
    }

    /// <summary>A requirement (an edge of a tree): what is needed (a node key, "*" any weapon skill), at which level, as shown.</summary>
    static object Req(string key, int level, Cell shown) => new { k = key, lv = level, c = shown };

    /// <summary>The table rows, the tree model for data.js and the capture-manifest lines of the icons.</summary>
    public sealed record Result(List<object[]> Rows, object Tree, List<string> Manifest);

    public static Result Build(EmulatorSettings settings, GameData data, Func<string, string> name)
    {
        string path = Path.Combine(GeneratedContent.Folder(settings), "catalog-tooltips.json");
        var file = File.Exists(path) ? JsonSerializer.Deserialize<TipFile>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new() : new();
        var tips = file.Stunts.Concat(file.Other).GroupBy(t => t.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var rules = data.Rules.Skills;
        string Skill(string key) => name(key) is { Length: > 0 } n ? n : key;
        var nodes = new Dictionary<string, Node>(StringComparer.Ordinal);
        var rows = new List<object[]>();
        var manifest = new List<string>();
        var families = new List<object>();
        Cell Link(string key, string text) => new(text, "#skill/" + key);

        // ---- skills: a lesson at any Skill Tutor, or every captain's from the start; their title ladders
        var lessons = ClientSession.LessonCatalog.ToDictionary(l => l.Key);
        foreach (string key in tips.Keys.Where(k => k.StartsWith("SKILL_", StringComparison.Ordinal)).Order())
        {
            lessons.TryGetValue(key, out SkillLesson? lesson);
            var node = new Node { Key = key, Name = Skill(key), Kind = "skill", Families = [FamilyId(key)], Max = rules.PhaseTwoCap };
            string requires = "";
            if (lesson != null && lesson.AnyBattleSkill)
            {
                requires = $"any weapon skill {lesson.RequiredLevel}";
                node.Requires.Add(Req("*", lesson.RequiredLevel, new Cell($"Any weapon skill Lv {lesson.RequiredLevel}")));
            }
            else if (lesson != null && lesson.Requires.Length > 0)
            {
                requires = $"{Skill(lesson.Requires)} {lesson.RequiredLevel}";
                node.Requires.Add(Req(lesson.Requires, lesson.RequiredLevel, Link(lesson.Requires, $"{Skill(lesson.Requires)} Lv {lesson.RequiredLevel}")));
            }
            object price = lesson == null ? "Every captain has it" : LessonFee(lesson.Price070).On($"{lesson.Price:N0} silver at a Skill Tutor");
            node.Price = price;
            node.Description = Client.On(tips[key].Title.Trim());
            node.Effect = Short(tips[key].Title);
            node.Extra = new
            {
                phase1 = rules.PhaseOneCap, phase2 = rules.PhaseTwoCap, promoted = rules.PromotedSkillLimit, free = rules.FreePromotions,
                points = StuntPoints.On($"{rules.StuntPointsAtLearning} stunt point when learned, then 1 every {rules.LevelsPerStuntPoint} skill levels"),
            };
            nodes[key] = node;
            rows.Add(["", Link(key, node.Name), node.Name, "Skill", requires, "", "", "Levels 1-" + rules.PhaseTwoCap + " by use (Skill XP table)", price, node.Description, key]);
            manifest.Add(IconLine(key, "skill", ""));
            // the five titles of its ladder, applied for in order at the Skill Tutor's Title tab
            IReadOnlyList<string> ladder = SkillTitles.Of(key);
            int tier = 0;
            foreach ((int level, int fee) in rules.TitleFees)
            {
                if (tier >= ladder.Count) break;
                string titleKey = $"TITLE:{key}:{tier + 1}";
                int reputation = rules.TitleReputation.GetValueOrDefault(level);
                nodes[titleKey] = new Node
                {
                    Key = titleKey, Name = ladder[tier], Kind = "title", Families = [FamilyId(key)], Skill = key, At = Titles.On(level),
                    Price = Titles.On($"{fee:N0} silver"), Max = 1,
                    Effect = $"Title for {node.Name} Lv {level}: {fee:N0} silver, +{reputation:N0} reputation. Apply at a Skill Tutor (Title tab), in order.",
                    Requires = [Req(tier == 0 ? key : $"TITLE:{key}:{tier}", level, Titles.On($"{node.Name} Lv {level}", "#skill/" + key))],
                    Extra = new { rep = reputation, tier = tier + 1 },
                };
                tier++;
            }
        }

        // ---- special skills: every level from the server's mechanics
        var inputs = new StuntEffects.Inputs(data.Rules, SeaNpcs.Load(settings).Rules, SeaContent.Load(settings).Encounters, RecipeBook.For(settings).Rules.SuccessStuntPercentPerLevel);
        foreach (StuntEffects.Info info in StuntEffects.All(inputs))
        {
            tips.TryGetValue(info.Key, out Tip? tip);
            string title = tip?.Title.Trim('\\', ' ') is { Length: > 0 } t ? t : info.Key;
            var levels = info.Levels.Select((effect, i) => new object[] { ClientSession.StuntSkillNeeded(rules, info.Key, i + 1), effect }).ToList();
            bool sea = info.Key is "US_ATTACK" or "US_CHASE" or "US_SPEEDUP";
            object sp = info.SpCost > 0 ? Client.On(info.SpCost) : "Passive";
            object cooldown = info.CooldownSeconds <= 0 ? "" : (sea ? SeaCooldown : ServerCooldown).On(Seconds(info.CooldownSeconds));
            int gate = ClientSession.StuntSkillNeeded(rules, info.Key, 1);
            object price = StuntFee.On(info.MaxLevel == 1 ? $"{rules.StuntPrice(1):N0} silver + 1 stunt point"
                : $"{string.Join(" / ", Enumerable.Range(1, info.MaxLevel).Select(l => rules.StuntPrice(l).ToString("N0")))} silver for levels 1-{info.MaxLevel} + 1 stunt point a level");
            object description = Client.On(tip == null ? "" : Clean(tip.Lines));
            nodes[info.Key] = new Node
            {
                Key = info.Key, Name = title, Kind = info.SpCost > 0 ? "active" : "passive", Families = [FamilyId(info.Skill)], Skill = info.Skill,
                Sp = sp, Cooldown = cooldown, Max = info.MaxLevel, At = Gate.On(gate), Price = price, Description = description,
                Levels = new { rows = levels, src = Mechanics.On(""), gate = Gate.On("") },
                Effect = info.Levels.Count == 0 ? "" : "Lv 1: " + info.Levels[0] + (info.Levels.Count > 1 ? $" ... Lv {info.Levels.Count}: {info.Levels[^1]}" : ""),
                Requires = [Req(info.Skill, gate, Gate.On($"{Skill(info.Skill)} Lv {gate}", "#skill/" + info.Skill))],
            };
            string lines = string.Join("\n", levels.Select((l, i) => $"Lv {i + 1} ({Skill(info.Skill)} {l[0]}): {l[1]}"));
            rows.Add(["", Link(info.Key, title), Skill(info.Skill), info.SpCost > 0 ? "Special skill (active)" : "Special skill (passive)",
                Gate.On($"{Skill(info.Skill)} {gate}"), sp, cooldown, Mechanics.On(lines), price, description, info.Key]);
            manifest.Add(IconLine(info.Key, "stunt", ""));
        }

        // ---- development routes: which stunts each route window offers, and where (the 0.70 tree layout)
        var professions = Research070Rules.Load(settings).Professions.OrderBy(p => p.Id).ToList();
        var windows = new List<(int Id, string Window, Dictionary<string, List<(string Key, int X, int Y)>> Pages)>();
        string dialogs = Path.Combine(settings.ResourcePath, "UI", "main", "dlg");
        for (int id = 1; id <= RouteNames.Length; id++)
        {
            string window = professions.FirstOrDefault(p => p.Id == id)?.Window is { Length: > 0 } w ? w : RouteNames[id - 1].Replace(" ", "");
            string? xml = Directory.Exists(dialogs) ? Directory.EnumerateFiles(dialogs, "*.xml").FirstOrDefault(f =>
                string.Equals(Path.GetFileName(f), $"dlg{window}SkillRoute.xml", StringComparison.OrdinalIgnoreCase)) : null;
            windows.Add((id, window, xml == null ? [] : RouteWindow070(xml)));
        }
        if (windows.All(w => w.Pages.Count == 0))
            throw new InvalidOperationException("No route windows (UI/main/dlg/dlg*SkillRoute.xml) in the 0.70 install: the client path is wrong. The handbook is not exported.");
        var inWindow = new Dictionary<string, (string Window, List<int> Routes)>(StringComparer.Ordinal);
        foreach (var w in windows)
            foreach (var page in w.Pages)
                foreach (var cell in page.Value)
                {
                    if (!inWindow.TryGetValue(cell.Key, out var at)) inWindow[cell.Key] = at = (w.Window, []);
                    if (!at.Routes.Contains(w.Id)) at.Routes.Add(w.Id);
                }

        // route stunts and knowledge: the 0.70 text itself lists every level
        foreach (WorkStunt stunt in WorkStuntCatalog.Stunts.Values.OrderBy(s => s.Pool).ThenBy(s => s.Title))
        {
            string Named(string key) => key.StartsWith("SKILL_", StringComparison.Ordinal) ? Skill(key) : (WorkStuntCatalog.Find(key)?.Title ?? key).Trim();
            // every profession's tree asks for something else (server WorkStuntTree): points spent on the page and other route stunts
            var trees = Enumerable.Range(1, RouteNames.Length).Select(id => WorkStuntCatalog.Nodes.GetValueOrDefault((id, stunt.Key.ToUpperInvariant()))).OfType<WorkStuntNode>().ToList();
            string PointsOf(WorkStuntNode n) => $"{n.Points} {(stunt.Sea ? "sea" : "land")} points spent";
            var needs = trees.GroupBy(n => string.Join(", ", n.Requires.Select(r => Named(r.Key) + " " + r.Level).Prepend(n.Points > 0 ? PointsOf(n) : "").Where(t => t.Length > 0))).ToList();
            string requires = needs.Count == 1 ? needs[0].Key
                : string.Join("; ", needs.Select(g => string.Join(", ", g.Select(n => RouteNames[n.Profession - 1])) + ": " + (g.Key.Length > 0 ? g.Key : "nothing")));
            inWindow.TryGetValue(stunt.Key, out var place);
            List<int> routes = place.Routes ?? [];
            string routeText = stunt.Make ? "" : routes.Count == 0 ? "in no route window" : string.Join(", ", routes.Select(r => RouteNames[r - 1]));
            object sp = stunt.SpCost > 0 ? Client.On(stunt.SpCost) : stunt.Active ? "" : "Passive";
            object cooldown = stunt.CooldownSeconds > 0 ? Client.On(Seconds(stunt.CooldownSeconds)) : "";
            string levelText = RouteLevels(stunt, tips);
            string text = stunt.Text.Replace('\u0003', ' ').Trim();
            object description = Client.On(text);
            var node = new Node
            {
                Key = stunt.Key, Name = stunt.Title.Trim(), Kind = stunt.Make ? "knowledge" : stunt.Active ? "route-active" : "route-passive",
                Families = stunt.Make ? ["knowledge"] : routes.Select(r => Slug(RouteNames[r - 1])).ToList(),
                Pool = stunt.Pool, Sp = sp, Cooldown = cooldown, Max = stunt.MaxLevel, Description = description,
                Levels = Client.On(levelText), Price = stunt.Make ? "1 production point a level" : $"1 {stunt.Pool.ToLowerInvariant()} route point a level",
                Routes = stunt.Make ? [] : routes.Select(r => Slug(RouteNames[r - 1])).ToList(),
                Effect = Short(text.Length > 0 ? text : levelText.Split('\n')[0]),
            };
            string Only(IEnumerable<WorkStuntNode> of) => of.Count() == trees.Count ? "" : " (" + string.Join(", ", of.Select(n => RouteNames[n.Profession - 1])) + ")";
            foreach (var g in trees.Where(n => n.Points > 0).GroupBy(PointsOf))
                node.Requires.Add(Req("*", g.First().Points, RouteTree.On(g.Key + Only(g))));
            foreach (var g in trees.SelectMany(n => n.Requires.Select(r => (Node: n, r.Key, r.Level))).GroupBy(r => (r.Key, r.Level)))
                node.Requires.Add(Req(g.Key.Key, g.Key.Level, RouteTree.On($"{Named(g.Key.Key)} Lv {g.Key.Level}" + Only(g.Select(r => r.Node)), "#skill/" + g.Key.Key)));
            nodes[stunt.Key] = node;
            rows.Add(["", Link(stunt.Key, node.Name), stunt.Make ? "Knowledge" : stunt.Sea ? "Sea route" : "Land route",
                stunt.Make ? "Knowledge" : stunt.Active ? "Route stunt (active)" : "Route stunt (passive)", requires, sp, cooldown, Client.On(levelText),
                stunt.Make ? "Production points (route window)" : (stunt.Sea ? "Sea" : "Land") + " route points (route window): " + routeText,
                description, stunt.Key]);
            manifest.Add(IconLine(stunt.Key, "route", place.Window ?? ""));
        }

        // ---- families: one per skill, one per development route, the production knowledge
        foreach ((string group, string[] keys) in Groups)
            foreach (string key in keys.Where(nodes.ContainsKey))
            {
                Node skill = nodes[key];
                var members = nodes.Values.Where(n => n.Families.Contains(FamilyId(key)) && n.Key != key).ToList();
                families.Add(new
                {
                    id = FamilyId(key), name = skill.Name, group, kind = "skill", skill = key, icon = key, blurb = skill.Effect,
                    // the Skill Tutor's Stunt page lists them in this order (imgUSkill1-4) and the in-game picture of it
                    stunts = TutorOrder(key, members.Where(n => n.Kind is "active" or "passive").Select(n => n.Key)),
                    win = WindowPic(manifest, "tutor:" + key + ":" + string.Join(",", TutorOrder(key, members.Where(n => n.Kind is "active" or "passive").Select(n => n.Key)))),
                    nodes = new[] { key }
                        .Concat(members.Where(n => n.Kind != "title").OrderBy(n => n.At == null ? 0 : Convert.ToInt32(n.At.T, CultureInfo.InvariantCulture)).ThenBy(n => n.Key, StringComparer.Ordinal).Select(n => n.Key))
                        .Concat(members.Where(n => n.Kind == "title").OrderBy(n => n.Key, StringComparer.Ordinal).Select(n => n.Key)).ToList(),
                });
            }
        foreach (var w in windows)
        {
            ProfessionRule? profession = professions.FirstOrDefault(p => p.Id == w.Id);
            object Points(string pool) => profession == null ? "" : RoutePoints.On(profession.Points(pool, data.Rules.Vocation.MaxLevel));
            var pages = new[] { ("LandWnd", "Land", "Land combat"), ("SeaWnd", "Sea", "Sea combat") }.Where(p => w.Pages.ContainsKey(p.Item1)).Select(p => new
            {
                pool = p.Item2, name = p.Item3, win = WindowPic(manifest, "route:" + w.Window + ":" + p.Item1),
                nodes = w.Pages[p.Item1].Where(c => nodes.ContainsKey(c.Key)).Select(c => new object[] { c.Key, c.X, c.Y }).ToList(),
                points = Points(p.Item2),
            }).ToList();
            var keys = pages.SelectMany(p => p.nodes).Select(n => (string)n[0]).ToList();
            families.Add(new
            {
                id = Slug(RouteNames[w.Id - 1]), name = RouteNames[w.Id - 1], group = RouteGroup, kind = "route", route = w.Id,
                // the card's icon: an active stunt few other routes offer
                icon = keys.OrderBy(k => nodes[k].Routes.Count).ThenBy(k => nodes[k].Kind == "route-active" ? 0 : 1).FirstOrDefault(),
                sub = profession?.Name ?? "",
                blurb = $"{string.Join(" and ", pages.Select(p => $"{p.nodes.Count} {p.name.ToLowerInvariant()}"))} stunts, learned with the route points a profession level brings.",
                pages, make = Points("Make"), src = RouteWindow.On(""),
            });
        }
        var produceAt = windows.FirstOrDefault(w => w.Pages.TryGetValue("ProduceWnd", out var cells) && cells.Count > 0);
        var produce = produceAt.Pages?.GetValueOrDefault("ProduceWnd") ?? [];
        string? produceWindow = produceAt.Pages == null ? null : produceAt.Window;
        families.Add(new
        {
            id = "knowledge", name = "Production knowledge", group = RouteGroup, kind = "route",
            icon = produce.Select(c => c.Key).FirstOrDefault(nodes.ContainsKey), sub = "All five routes",
            blurb = "Crafting and gathering knowledge: the third page of every route window, learned with production points.",
            pages = new[] { new { pool = "Make", name = "Knowledge", win = produceWindow == null ? null : WindowPic(manifest, "route:" + produceWindow + ":ProduceWnd"), nodes = produce.Where(c => nodes.ContainsKey(c.Key)).Select(c => new object[] { c.Key, c.X, c.Y }).ToList(), points = (object)"" } },
            src = RouteWindow.On(""),
        });

        var tree = new
        {
            groups = Groups.Select(g => g.Group).Append(RouteGroup).ToList(),
            routes = RouteNames.Select(n => new { id = Slug(n), name = n }).ToList(),
            tutor = Tutor070(settings.ResourcePath),
            families,
            nodes = nodes.ToDictionary(n => n.Key, n => n.Value.Json()),
        };
        return new Result(rows, tree, manifest);
    }

    /// <summary>A capture-manifest line for one icon: "icon:skill|stunt|route:KEY[:route window]" (ItemCapture).</summary>
    static string IconLine(string key, string kind, string window) => Pic + key + "\t\t\ticon:" + kind + ":" + key + (window.Length > 0 ? ":" + window : "");

    /// <summary>The stunt cells of one 0.70 route window by page (SeaWnd, LandWnd, ProduceWnd): key and the button's place.
    /// The file is GB2312; only its ASCII attributes are read.</summary>
    /// <summary>The 0.70 Skill Tutor boxes of the skills (type/userSkillTutor.xml: the four SkillGroup_* rows, as on the
    /// Skill and Stunt pages) and the special-skill boxes imgUSkill1-4 (dlg/DlgSkillTutor.xml), in window pixels.</summary>
    static readonly (string Image, string Key)[] TutorBoxes =
    [
        ("imgCannon", "SKILL_SEABATTLE"), ("imgHand", "SKILL_HAND"), ("imgSpeechcraft", "SKILL_SPEECHCRAFT"), ("imgNavigate", "SKILL_NAVIGATE"),
        ("imgFalchion", "SKILL_FALCHION"), ("imgSword", "SKILL_SWORD"), ("imgAxe", "SKILL_AXE"), ("imgShot", "SKILL_SHOT"), ("imgLeechcraft", "SKILL_LEECHCRAFT"),
        ("imgMining", "SKILL_MINING"), ("imgLumber", "SKILL_LUMBER"), ("imgHalieutics", "SKILL_HALIEUTICS"), ("imgPlanting", "SKILL_PLANTING"),
        ("imgFoundry", "SKILL_FOUNDRY"), ("imgAlchemy", "SKILL_ALCHEMY"), ("imgShipBuilding", "SKILL_SHIPBUILDING"), ("imgSewing", "SKILL_SEWING"),
    ];

    static object? Tutor070(string resource)
    {
        string type = Path.Combine(resource, "UI", "type", "userSkillTutor.xml"), dialog = Path.Combine(resource, "UI", "main", "dlg", "DlgSkillTutor.xml");
        if (!File.Exists(type) || !File.Exists(dialog)) return null;
        static IEnumerable<(string Tag, string Name, int X, int Y)> Tags(string file)
        {
            foreach (Match tag in Regex.Matches(File.ReadAllText(file, Encoding.Latin1), @"<(C3DWnd|C3DImageBox)\b([^>]*)>"))
            {
                string attrs = tag.Groups[2].Value;
                string Attr(string a) => Regex.Match(attrs, @"\b" + a + "=\"([^\"]*)\"") is { Success: true } m ? m.Groups[1].Value : "";
                int.TryParse(Attr("left"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int x);
                int.TryParse(Attr("top"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int y);
                yield return (tag.Groups[1].Value, Attr("name"), x, y);
            }
        }
        var skills = new List<object[]>();
        int gx = 0, gy = 0;
        foreach (var t in Tags(type))
        {
            if (t.Tag == "C3DWnd") { if (t.Name.StartsWith("user/dlgSkillTutor/SkillGroup_", StringComparison.Ordinal)) (gx, gy) = (t.X, t.Y); continue; }
            string? key = TutorBoxes.FirstOrDefault(b => b.Image == t.Name).Key;
            if (key != null) skills.Add([key, gx + t.X, gy + t.Y]);
        }
        var slots = new List<int[]>();
        int sx = 0, sy = 0;
        foreach (var t in Tags(dialog))
        {
            // imgUSkill1-4 sit in the unnamed C3DWnd before them (left 90, top 330), not in the imgUSkill box
            if (t.Tag == "C3DWnd") (sx, sy) = (t.X, t.Y);
            else if (Regex.IsMatch(t.Name, @"^imgUSkill\d$")) slots.Add([sx + t.X, sy + t.Y]);
        }
        // the window (UiKit fallback size of dlgSkillTutor), the skill boxes 44 px, the special-skill boxes 36 px; on the
        // Stunt page the skill rows scroll in a view from y 56 to the divider at 296, the special skills sit below it
        return skills.Count == 0 ? null : new { w = 346, h = 421, box = 44, slot = 36, view = new[] { 56, 296 }, skills, slots };
    }

    /// <summary>
    /// The order the Skill Tutor's Stunt page shows a skill's special skills in (ClientSession.SendTutorLists: the server's
    /// catalogue order, sorted by TutorOrder for a captain who has none of them yet: active ones, then the load / SP /
    /// working ones, then the rest). Read from the server's own tables; the export's order when they are not found.
    /// </summary>
    static List<string> TutorOrder(string skill, IEnumerable<string> keys)
    {
        var mine = keys.ToList();
        const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static;
        var type = typeof(ClientSession);
        if (type.GetField("UniqueSkillCatalog", Any)?.GetValue(null) is not System.Collections.IEnumerable catalog) return mine;
        string[] Set(string field) => type.GetField(field, Any)?.GetValue(null) as string[] ?? [];
        var working = Set("LoadStunts").Concat(Set("MaxSpStunts")).Concat(Set("OtherWorkingStunts")).ToHashSet(StringComparer.Ordinal);
        var ordered = new List<(string Key, int Rank)>();
        foreach (object d in catalog)
        {
            var t = d.GetType();
            string? key = t.GetProperty("Key")?.GetValue(d) as string ?? t.GetField("Key")?.GetValue(d) as string;
            string? of = t.GetProperty("Skill")?.GetValue(d) as string ?? t.GetField("Skill")?.GetValue(d) as string;
            bool active = (t.GetProperty("Active")?.GetValue(d) ?? t.GetField("Active")?.GetValue(d)) is true;
            if (key == null || of != skill || !mine.Contains(key)) continue;
            ordered.Add((key, active ? 1 : working.Contains(key) ? 2 : 3));
        }
        var result = ordered.OrderBy(o => o.Rank).Select(o => o.Key).ToList();   // OrderBy is stable, as on the server
        return result.Concat(mine.Where(k => !result.Contains(k))).ToList();
    }

    /// <summary>An in-game picture of a window for the capture ("window:" rows): the key images.js gives it.</summary>
    static string WindowPic(List<string> manifest, string spec)
    {
        string key = "win:" + string.Join(":", spec.Split(':').Take(spec.StartsWith("tutor:", StringComparison.Ordinal) ? 2 : 3));
        string line = key + "\t\t\twindow:" + spec;
        if (!manifest.Contains(line)) manifest.Add(line);
        return key;
    }

    static Dictionary<string, List<(string Key, int X, int Y)>> RouteWindow070(string xml)
    {
        string text = File.ReadAllText(xml, Encoding.Latin1);
        var pages = new Dictionary<string, List<(string Key, int X, int Y)>>(StringComparer.Ordinal);
        string? page = null;
        foreach (Match tag in Regex.Matches(text, @"<(C3DWnd|C3DButton)\b([^>]*)>"))
        {
            string attrs = tag.Groups[2].Value;
            string Attr(string a) => Regex.Match(attrs, @"\b" + a + "=\"([^\"]*)\"") is { Success: true } m ? m.Groups[1].Value : "";
            string name = Attr("name");
            if (tag.Groups[1].Value == "C3DWnd") { page = name; continue; }
            string suspend = Attr("suspend");
            // a grey twin (btnSkill_1_b_22) lies over each coloured button; the key has no tooltip-variant digit
            if (page == null || suspend.Length == 0 || !name.StartsWith("btnSkill_", StringComparison.Ordinal) || name.Contains("_b_")) continue;
            string key = suspend.StartsWith("WORK_USKILL_", StringComparison.Ordinal) ? suspend.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9') : suspend;
            int.TryParse(Attr("left"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int x);
            int.TryParse(Attr("top"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int y);
            if (!pages.TryGetValue(page, out var cells)) pages[page] = cells = [];
            if (!cells.Any(c => c.Key == key)) cells.Add((key, x, y));
        }
        return pages;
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

    static bool IsLevel(string line) => Regex.IsMatch(line, @"^\s*(?:Level\s*\d+\s*:|\d+\s*points?\s*:)", RegexOptions.IgnoreCase);

    /// <summary>Skill Tutors (an NPC with the Skill Tutor option) and the highest special-skill level each teaches.</summary>
    public static IEnumerable<object[]> Tutors(GameData data, Func<string, string> name, Func<int, string> scene) =>
        data.Npcs.Values.Where(n => n.Options.Any(o => o.Action == OpenVCO.Protocol.DialogueAction.SkillTutor)).OrderBy(n => scene(n.Scene))
            .Select(n => new object[] { new Cell(OpenVCO.Formats.Misc.NpcNameTable.Label(n.PersonalName, n.Title, name(n.Name)), $"#npc/{n.Id}"), scene(n.Scene), n.StuntCap, n.Id });

    static string Seconds(int s) => s % 60 == 0 && s >= 60 ? (s / 60).ToString(CultureInfo.InvariantCulture) + " min" : s.ToString(CultureInfo.InvariantCulture) + " s";
}
