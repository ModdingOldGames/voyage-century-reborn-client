using System.Text.Json;
using System.Text.RegularExpressions;
using VoyageCentury.Core.Data;

/// <summary>
/// The handbook's quest book (wiki quests.js renders it): quests grouped by section (getting started, storylines, alliances,
/// professions, daily and instance quests, patch sets, festivals) and by chain (steps linked by Prerequisites / Next, in
/// order), one page per quest (giver and start location with map coordinates, level and other requirements, ordered steps
/// with targets and places, rewards with item links, previous / next steps, repeat rule) and, behind every value, a
/// provenance marker (<see cref="Provenance"/>). Also the NPC pages (where an NPC stands and how sure that position is, its
/// quests) and the quest side of the item pages (price, quests that reward or need the item).
/// </summary>
public static class HandbookQuests
{
    public sealed record Book(object Quests, Dictionary<string, object> Npcs, Dictionary<string, object> Items, Func<int, Origin> NpcPlace);

    public static Book Build(GameData data, IReadOnlyList<QuestDefinition> quests, string generated, CompanyBook companies, Func<string, string> Name)
    {
        // The handbook prints numbers the same way on every build machine ("26.5", "50,000").
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        string SceneName(int id) => Name(data.SceneNameKeyOf(id)) is { Length: >0 } s ? s : id.ToString();
        // a skill's entry in Skills & Stunts (Skills.cs, site/skills.js)
        static string? SkillHref(string skill) => skill.StartsWith("SKILL_", StringComparison.Ordinal) ? "#skill/" + skill : null;
        string SkillName(string skill) => skill is "" or "PROFESSION" ? "Profession" : skill == "TOTAL" ? "Total skill levels" : Name(skill);
        // Sources the runtime model drops: the generated files keep a Source per NPC, monster spawn and item.
        Dictionary<int,string> npcSources = [], spawnSources = [];
        Dictionary<string,string> itemSources = [];
        JsonElement? ReadGenerated(string file)
        {
            string path = Path.Combine(generated, file);
            if (!File.Exists(path)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            return doc.RootElement.Clone();
        }
        if (ReadGenerated("npcs.json") is { } npcFile && npcFile.TryGetProperty("Npcs", out var npcList))
            foreach (var n in npcList.EnumerateArray())
                if (n.TryGetProperty("Source", out var s)) npcSources[n.GetProperty("Id").GetInt32()] = s.GetString() ?? "";
        if (ReadGenerated("monsters.json") is { } monFile && monFile.TryGetProperty("Spawns", out var spawnList))
            foreach (var m in spawnList.EnumerateArray())
                if (m.TryGetProperty("Source", out var s)) spawnSources[m.GetProperty("Id").GetInt32()] = s.GetString() ?? "";
        if (ReadGenerated("items.json") is { } itemFile && itemFile.TryGetProperty("Sources", out var itemList))
            foreach (var p in itemList.EnumerateObject()) itemSources[p.Name] = p.Value.GetString() ?? "";
        
        var handMade = new Origin(Provenance.Estimate, "hand-made server content (data/game/*.json): written for the server, no original record", null);
        var noRecord = new Origin(Provenance.Estimate, "no source recorded for this value: treat it as the server's choice", null);
        Regex T(string pattern) => new(pattern, RegexOptions.IgnoreCase);
        var topicTitle = T(@"Tasks\.ini|task\.ini|npc_menu|newplayertask|title|caption");
        // "turn-in NPC" (NewTask lines), not a level gate's "one turn-in of its sourced pay" (rc10 trade gates)
        var topicGiver = T(@"giver|turn-in NPC|starts at|quest NPC|quest-givers|\bNPC\b");
        var topicGoal = T(@"objective|parsed|requirement|counts|\bdrops\b|\btarget|curated|\bkill\b|\bbring\b|\barticle");
        var topicReward = T(@"reward|silver|\bEXP\b|experience|payment|prize");
        // A segment that estimates the EXP alone ("EXP estimate: ..."): it speaks for the EXP lines, not for silver or items.
        var topicExpEstimate = T(@"EXP estimate:");
        var topicGate = T(@"level gate|level window|gate|Purchasing|minimum|level \d+");
        var topicChain = T(@"chain|next step|step \d|prerequisite|after any");
        var topicRepeat = T(@"repeatable|daily|every \d+ ?h|event window|festival|offered \d");
        var topicPosition = T(@"position|map mark|map2|world pin|spawn|placed|beside|near the");
        var topicPrice = T(@"price");
        var topicHp = T(@"\bHP\b|land fit|hp fit|documented");
        
        Origin QuestOrigin(QuestDefinition q, Regex topic) => q.Source.Length == 0 ? handMade
            : Provenance.Of(q.Source, topic, Provenance.Primary(q.Source, noRecord), topic == topicReward ? null : Provenance.IsBbo)!;
        // Gates and repeat rules: a segment about them, else the NewTask requirement line, else no record.
        var topicNewTask = T(@"NewTask\.idres \[[^\]]*\] requirement");
        Origin QuestRule(QuestDefinition q, Regex topic, string none) => q.Source.Length == 0 ? handMade
            : Provenance.Of(q.Source, topic, Provenance.Of(q.Source, topicNewTask, new Origin(Provenance.Estimate, none, null), Provenance.IsBbo), Provenance.IsBbo)!;
        Origin NpcPlace(int id) => npcSources.TryGetValue(id, out string? s)
            ? Provenance.Of(s, topicPosition, Provenance.Primary(s, noRecord), Provenance.Nudge)!
            : new Origin(Provenance.Estimate, "hand-made NPC (data/game/npcs.json): position chosen for the server", null);
        
        // ------------------------------------------------------------------ quest sections, chains, pages
        static string Section(QuestDefinition q)
        {
            string c = q.Category;
            if (q.Company.Length > 0) return "Companies";
            if (c is "Novice" or "Prologue" or "Novice Task" or "Newbie Guide Quest" or "Athens") return "Getting started";
            if (q.Event.Length > 0 || Regex.IsMatch(c, @"Christmas|Valentine|May 1st|Mooncake|Mid-Autumn|Fishing Day|April Fool|Event|Elk|Halloween|Easter", RegexOptions.IgnoreCase)) return "Festivals and events";
            if (c is "Ares") return "Ares Warrior Alliance";
            if (c is "Merchant" or "Merchant Alliance Quest") return "Merchant Guild";
            if (c is "Adventurer") return "Adventurer Alliance";
            if (c is "Labour") return "Labour and professions";
            if (c is "Guild Quest" or "Fleet Quest" or "Colony") return "Guilds, fleets and colonies";
            if (c is "Story" or "Main Quests" or "Round-the-island Quests" || c.StartsWith("Task of Tortue", StringComparison.Ordinal)) return "Storylines";
            if (c.Contains("Daily", StringComparison.OrdinalIgnoreCase) && q.CooldownHours > 0) return "Daily and instance quests";
            if (c.Contains("Daily", StringComparison.OrdinalIgnoreCase)) return "Profession and guide lines";
            return "Patch quest sets (1.9-1.15)";
        }
        string[] sectionOrder = ["Getting started","Profession and guide lines","Storylines","Ares Warrior Alliance","Merchant Guild","Adventurer Alliance",
            "Labour and professions","Companies","Guilds, fleets and colonies","Daily and instance quests","Patch quest sets (1.9-1.15)","Festivals and events"];
        var byId = quests.ToDictionary(q => q.Id);
        var parent = quests.ToDictionary(q => q.Id, q => q.Id);
        int Root(int id) { while (parent[id] != id) id = parent[id] = parent[parent[id]]; return id; }
        void Join(int a, int b) { if (parent.ContainsKey(a) && parent.ContainsKey(b)) parent[Root(a)] = Root(b); }
        foreach (var q in quests)
        {
            foreach (int p in q.Prerequisites) Join(q.Id, p);
            if (q.Next > 0) Join(q.Id, q.Next);
        }
        var previous = quests.SelectMany(q => q.Prerequisites.Select(p => (p, q.Id)).Concat(q.Next > 0 ? [(q.Id, q.Next)] : []))
            .Where(e => byId.ContainsKey(e.Item1) && byId.ContainsKey(e.Item2)).Distinct().ToList();
        // Chain order: steps with no earlier step first, then breadth-first along Next / Prerequisites.
        var chains = quests.GroupBy(q => Root(q.Id)).ToDictionary(g => g.Key, g =>
        {
            var members = g.Select(q => q.Id).ToHashSet();
            var after = previous.Where(e => members.Contains(e.Item1)).ToLookup(e => e.Item1, e => e.Item2);
            var hasBefore = previous.Where(e => members.Contains(e.Item2)).Select(e => e.Item2).ToHashSet();
            var order = new List<int>();
            var queue = new Queue<int>(members.Where(id => !hasBefore.Contains(id)).Order());
            var seen = new HashSet<int>();
            while (queue.Count > 0)
            {
                int id = queue.Dequeue();
                if (!seen.Add(id)) continue;
                order.Add(id);
                foreach (int next in after[id].Order()) queue.Enqueue(next);
            }
            order.AddRange(members.Except(seen).Order());
            return order;
        });
        string ChainTitle(List<int> ids)
        {
            string first = Name(byId[ids[0]].Name);
            return Regex.Replace(first, @"\s*\(\d+/\d+\)\s*$", "").Trim();
        }
        string Place(int npcId) => data.Npcs.TryGetValue(npcId, out var n) ? Regex.Replace(SceneName(n.Scene), @"\s+(City|Port|Dock|Suburbs?|Tavern|Church|Beach|Inland|Offshore)$", "") : "";
        
        object NpcRef(int id, string role)
        {
            if (!data.Npcs.TryGetValue(id, out var n)) return new { role, name = id > 0 ? $"NPC {id}" : "—" };
            var at = NpcPlace(id);
            return new { role, id, name = OpenVCO.Formats.Misc.NpcNameTable.Label(n.PersonalName, n.Title, Name(n.Name)), area = SceneName(n.Scene), scene = n.Scene, x = Math.Round(n.X, 1), z = Math.Round(n.Z, 1), where = at.On($"{SceneName(n.Scene)} ({n.X:0.#}, {n.Z:0.#})", $"#npc/{id}") };
        }
        string ItemHref(string key) => "#item/" + Uri.EscapeDataString(key);
        var monsterScenes = data.Monsters.Values.GroupBy(m => Name(m.Name)).ToDictionary(g => g.Key, g => g.Select(m => m.Scene).Distinct().ToList());
        string Where(string target)
        {
            string name = Name(target);
            var scenes = monsterScenes.Where(kv => QuestNames.Matches(name, kv.Key)).SelectMany(kv => kv.Value).Distinct().Take(4).ToList();
            return scenes.Count == 0 ? "" : " in " + string.Join(", ", scenes.Select(SceneName).Distinct());
        }
        var questRefs = new Dictionary<string, List<(int Id, string Role)>>();
        void UseItem(string key, int quest, string role)
        {
            if (key.Length == 0) return;
            if (!questRefs.TryGetValue(key, out var list)) questRefs[key] = list = [];
            if (!list.Contains((quest, role))) list.Add((quest, role));
        }
        var npcQuests = new Dictionary<int, List<(int Id, string Role)>>();
        void UseNpc(int npc, int quest, string role)
        {
            if (npc <= 0) return;
            if (!npcQuests.TryGetValue(npc, out var list)) npcQuests[npc] = list = [];
            if (!list.Contains((quest, role))) list.Add((quest, role));
        }
        
        object QuestPage(QuestDefinition q)
        {
            var goal = QuestOrigin(q, topicGoal);
            var reward = q.Source.Length == 0 ? QuestOrigin(q, topicReward)
                : Provenance.Of(q.Source, topicReward, Provenance.Primary(q.Source, noRecord), topicExpEstimate.IsMatch)!;
            var expReward = q.Source.Length == 0 ? reward : Provenance.Of(q.Source, topicExpEstimate, reward)!;
            var steps = new List<object>();
            steps.Add(QuestOrigin(q, topicGiver).On("Accept the task from " + (data.Npcs.TryGetValue(q.Giver, out var g) ? $"{OpenVCO.Formats.Misc.NpcNameTable.Called(g.PersonalName, g.Title, Name(g.Name))} in {SceneName(g.Scene)}" : "the quest board"), q.Giver > 0 ? $"#npc/{q.Giver}" : null));
            // a company's task names its rank, place and reward only: what happens in it is for the player to find out
            bool company = q.Company.Length > 0;
            void Step(string text, string? href = null) { if (!company) steps.Add(goal.On(text, href)); }
            if (!company) switch (q.Kind)
            {
                case QuestKind.Talk: Step("Talk to " + (data.Npcs.TryGetValue(q.Target, out var t) ? $"{OpenVCO.Formats.Misc.NpcNameTable.Called(t.PersonalName, t.Title, Name(t.Name))} in {SceneName(t.Scene)}" : "the giver"), q.Target > 0 ? $"#npc/{q.Target}" : null); break;
                case QuestKind.Kill:
                    if (q.Targets.Count > 0) foreach (var k in q.Targets) Step($"Defeat {Math.Max(1, k.Amount)} × {Name(k.Name)}{Where(k.Name)}");
                    else Step($"Defeat {q.Count} × {Name(q.TargetName)}{Where(q.TargetName)}");
                    break;
                case QuestKind.Bring:
                    if (q.Requires.Count > 0) foreach (var i in q.Requires) { Step($"Bring {Math.Max(1, i.Amount)} × {Name(i.Name)}", ItemHref(i.Name)); UseItem(i.Name, q.Id, "needed"); }
                    else { Step($"Bring {q.Count} × {Name(q.Item)}", ItemHref(q.Item)); UseItem(q.Item, q.Id, "needed"); }
                    foreach (var d in q.Drops) Step($"{Name(d.Item)} drops ({d.ChancePercent}%) while this step is open" + (d.Scenes.Count > 0 ? " from monsters in " + string.Join(", ", d.Scenes.Select(SceneName).Distinct()) : " from any land monster"), ItemHref(d.Item));
                    break;
                case QuestKind.Visit: Step("Reach " + SceneName(q.Scene)); break;
                case QuestKind.Deliver:
                    foreach (var i in q.GiveItems) { Step($"Carry {Name(i.Name)} × {Math.Max(1, i.Amount)} to " + (data.Npcs.TryGetValue(q.Target, out var d) ? $"{OpenVCO.Formats.Misc.NpcNameTable.Called(d.PersonalName, d.Title, Name(d.Name))} in {SceneName(d.Scene)}" : "the target"), ItemHref(i.Name)); UseItem(i.Name, q.Id, "carried"); }
                    break;
                case QuestKind.Earn: Step($"Carry at least {q.Count:N0} silver coins"); break;
                case QuestKind.Skill: Step($"Raise {SkillName(q.Skill)} to level {q.Count}"); break;
                case QuestKind.Rank: Step($"Hold noble rank {q.Count}"); break;
                case QuestKind.Level: Step($"Reach {SkillName(q.Skill)} level {q.Count}"); break;
                case QuestKind.Discovery: Step($"Find and authenticate discovery #{q.DiscoveryId}"); break;
                case QuestKind.Learn: Step(q.TargetName.Length > 0 ? $"Learn {SkillName(q.TargetName)} from a Skill Tutor" : "Take a lesson from a Skill Tutor (any skill or stunt)"); break;
                case QuestKind.Deposit: Step($"Keep at least {q.Count:N0} silver coins in the bank (a Bank Clerk takes the deposit)"); break;
            }
            if (q.Sailors > 0) Step($"Have {q.Sailors:N0} sailors aboard (at most what your ship holds)");
            if (q.Kind != QuestKind.Bring && !company) foreach (var i in q.Requires) { Step($"Bring {Math.Max(1, i.Amount)} × {Name(i.Name)}", ItemHref(i.Name)); UseItem(i.Name, q.Id, "needed"); }
            if (q.Fee > 0) steps.Add(reward.On($"Pay {q.Fee:N0} silver coins"));
            if (!company && (q.Kind is not (QuestKind.Talk or QuestKind.Deliver) || q.ReturnTo != q.Target))
                if (data.Npcs.TryGetValue(q.ReturnTo, out var back)) steps.Add(QuestOrigin(q, topicGiver).On($"Report to {OpenVCO.Formats.Misc.NpcNameTable.Called(back.PersonalName, back.Title, Name(back.Name))} in {SceneName(back.Scene)}", $"#npc/{q.ReturnTo}"));
            var rewards = new List<object>();
            if (q.Experience > 0) rewards.Add(expReward.On($"{q.Experience:N0} {SkillName(q.Skill)} EXP", SkillHref(q.Skill)));
            foreach (var (skill, xp) in q.SkillRewards.Where(p => p.Value > 0)) rewards.Add(expReward.On($"{xp:N0} {SkillName(skill)} EXP", SkillHref(skill)));
            if (q.Gold > 0) rewards.Add(reward.On($"{q.Gold:N0} silver coins"));
            if (q.Reputation > 0) rewards.Add(reward.On($"{q.Reputation:N0} reputation"));
            if (q.Standing > 0) rewards.Add(reward.On($"{q.Standing:N0} standing"));
            if (q.Amity > 0) rewards.Add(reward.On($"{q.Amity:N0} amity"));
            bool marked = q.RewardItems.Any(i => i.Choice);
            foreach (var i in q.RewardItems)
            {
                bool option = q.RewardChoice && (!marked || i.Choice);
                rewards.Add(reward.On($"{(option ? "One of: " : "")}{Name(i.Name)} × {Math.Max(1, i.Amount)}", ItemHref(i.Name)));
                UseItem(i.Name, q.Id, "reward");
            }
            if (q.RewardTitle.Length > 0) rewards.Add(reward.On("Title: " + Name(q.RewardTitle)));
            var needs = new List<object>();
            if (company)
                needs.Add(QuestOrigin(q, topicGate).On(q.MinCompanyRank > 0 ? $"{companies.Find(q.Company)?.Name ?? q.Category}: rank {q.MinCompanyRank}, {companies.Find(q.Company)?.Ranks.ElementAtOrDefault(q.MinCompanyRank - 1)?.Title}" : $"{companies.Find(q.Company)?.Name ?? q.Category}: open to all"));
            if (q.MinLevel > 0 || q.MaxLevel > 0)
                needs.Add(QuestRule(q, topicGate, "no source names this gate: the server's reading").On(q.MaxLevel > 0 ? $"Profession level {q.MinLevel}-{q.MaxLevel}" : $"Profession level {q.MinLevel}+"));
            foreach (var (skill, level) in q.MinSkills) needs.Add(QuestRule(q, topicGate, "no source names this gate: the server's reading").On($"{SkillName(skill)} {level}+"));
            if (q.PrerequisiteAny.Count > 0) needs.Add(QuestOrigin(q, topicChain).On("Any of: " + string.Join(", ", q.PrerequisiteAny.Where(byId.ContainsKey).Select(p => Name(byId[p].Name)))));
            string repeat = q.CooldownHours > 0 ? $"Again {q.CooldownHours} h after completion" : q.Repeatable ? "Repeatable" : "Once";
            UseNpc(q.Giver, q.Id, "gives");
            if (!company && q.ReturnTo != q.Giver) UseNpc(q.ReturnTo, q.Id, "turn-in");
            return new
            {
                id = q.Id, name = Name(q.Name), category = q.Category, kind = q.Kind.ToString(),
                title = QuestOrigin(q, topicTitle).On(Name(q.Name)),
                giver = NpcRef(q.Giver, "Giver"), turnIn = !company && q.ReturnTo != q.Giver ? NpcRef(q.ReturnTo, "Turn in") : null,
                needs, steps, rewards,
                prev = previous.Where(e => e.Item2 == q.Id).Select(e => e.Item1).Distinct().ToArray(),
                next = previous.Where(e => e.Item1 == q.Id).Select(e => e.Item2).Distinct().ToArray(),
                repeat = (q.CooldownHours > 0 || q.Repeatable ? QuestOrigin(q, topicRepeat) : QuestRule(q, topicRepeat, "no repeat rule in the sources: offered once [server]")).On(repeat),
                season = q.Event.Length > 0 ? q.Event : null,
                place = Place(q.Giver),
                // a 0.70 story step: its quest-log line and, on the last step, the story's ending (task.ini, word for word)
                journal = !company && q.Journal.Length > 0 ? new Origin(Provenance.Game, $"0.70 quest journal, resource/ini/window/task.ini {q.JournalKey}", null).On(q.Journal) : null,
                ending = !company && q.Ending.Length > 0 ? new Origin(Provenance.Game, $"0.70 quest journal, story ending {q.EndingKey}", null).On(q.Ending) : null,
            };
        }
        var pages = quests.OrderBy(q => q.Id).Select(QuestPage).ToList();
        var sections = sectionOrder.Select(title => new
        {
            title,
            chains = chains.Values.Where(ids => Section(byId[ids[0]]) == title)
                .OrderBy(ids => ids.Count == 1 ? 1 : 0).ThenBy(ids => Place(byId[ids[0]].Giver)).ThenBy(ids => ids[0])
                .Select(ids => new { title = ids.Count > 1 ? ChainTitle(ids) : "", place = Place(byId[ids[0]].Giver), quests = ids }).ToList(),
        }).Where(s => s.chains.Count > 0).ToList();
        
        // ------------------------------------------------------------------ items and NPCs referenced by the pages
        object ItemPrice(string key)
        {
            string? source = itemSources.GetValueOrDefault(key);
            var origin = source == null ? noRecord : Provenance.Of(source, topicPrice, Provenance.Primary(source, noRecord))!;
            return origin.On(data.PriceOf(key));
        }
        var itemKeys = questRefs.Keys.OrderBy(k => Name(k), StringComparer.OrdinalIgnoreCase).ToList();
        var items = itemKeys.ToDictionary(k => k, k =>
        {
            string? source = itemSources.GetValueOrDefault(k);
            return (object)new
            {
                name = (source == null ? noRecord : Provenance.Primary(source, noRecord)!).On(Name(k)),
                price = ItemPrice(k),
                quests = (questRefs.GetValueOrDefault(k) ?? []).Select(r => new { id = r.Id, role = r.Role }).ToArray(),
            };
        });
        var npcs = data.Npcs.Values.ToDictionary(n => n.Id.ToString(), n => (object)new
        {
            // as players see him ("Nico, Skill Tutor"; data/game/npc-names.csv), his title and the 0.70 name
            name = OpenVCO.Formats.Misc.NpcNameTable.Label(n.PersonalName, n.Title, Name(n.Name)), title = n.Title, original = Name(n.Name), area = SceneName(n.Scene), scene = n.Scene,
            where = NpcPlace(n.Id).On($"{SceneName(n.Scene)} ({n.X:0.#}, {n.Z:0.#})"),
            quests = (npcQuests.GetValueOrDefault(n.Id) ?? []).Select(r => new { id = r.Id, role = r.Role }).ToArray(),
        });
        
        
        return new Book(new { sections, pages }, npcs, items, NpcPlace);
    }
}
