using System.Text.Json;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Sessions;

// --online <data.js>: the handbook now online, for the release check's loss test (Check.cs)
string? onlineData = null;
if (Array.IndexOf(args, "--online") is int oi and >= 0) { onlineData = args[oi + 1]; args = args.Where((_, i) => i != oi && i != oi + 1).ToArray(); }
if (args.Length is not (4 or 5)) throw new ArgumentException("Expected server root, output directory, version, server commit[, item capture manifest] [--online <data.js now online>]");
var settings = EmulatorSettings.Load(Path.GetFullPath(args[0]), null);
var data = GameData.Load(settings);
// A wrong client path (VCO_CLIENT_PATH / ClientPath not at the 0.70 "voyage" folder) loads no scene: the server would then
// hide every quest as uncompletable and the handbook would ship without a quest book. Stop the build instead.
string sceneFolder = Path.Combine(settings.ResourcePath, "ini", "scenes");
if (!Directory.Exists(sceneFolder) || !Directory.EnumerateFiles(sceneFolder, "*.ini").Any())
    throw new InvalidOperationException($"No scene files under {settings.ResourcePath}: the client path is wrong (set VCO_CLIENT_PATH to the 0.70 \"voyage\" folder). The handbook is not exported.");
// quests the server cannot let anyone finish are hidden (QuestCompletability, data/game/quest-hidden.csv): not in the book either
var quests = QuestBook.For(settings).Quests.Where(q => !QuestBook.For(settings).IsHidden(q.Id)).ToList();
if (quests.Count < QuestBook.For(settings).Quests.Count / 2)
    throw new InvalidOperationException($"Only {quests.Count} of {QuestBook.For(settings).Quests.Count} quests are completable: check the client path and the generated data before exporting the handbook.");
var ships = ShipCatalog.Load(settings).Ships;
// the in-game Codex over the same data: what it shows and hides (NPCs kept out of the world, cash-shop articles) is what the
// handbook shows and hides (server docs/codex.md)
ItemCatalog.Load(settings);
var codex = new VoyageCentury.Core.Data.Codex.CodexBook(settings, data, SeaContent.Load(settings).Battlefields);
var skills = data.Rules.Skills;
var output = Path.GetFullPath(args[1]);
Directory.CreateDirectory(output);
string Name(string id) => data.NameOf(id).Replace('\u0003',' ').Trim();
string Scene(int id) => Name(data.SceneNameKeyOf(id)) is { Length: >0 } s ? $"{s} · {id}" : id.ToString();

// Quest book, NPC pages and the quest side of item pages, with provenance markers (Quests.cs, Provenance.cs, ../README.md).
var book = HandbookQuests.Build(data, quests, GeneratedContent.Folder(settings), CompanyBook.For(settings), Name);
foreach (var hidden in data.Npcs.Values.Where(n => !codex.NpcShown(n)).Select(n => n.Id.ToString()).ToList())
    if (book.Npcs.TryGetValue(hidden, out var page) && page.GetType().GetProperty("quests")?.GetValue(page) is Array { Length: 0 }) book.Npcs.Remove(hidden);
var tables = new List<object>();
void Table(string title,string caption,string[] fields,IEnumerable<object[]> source)
{
    var rows = source.ToArray();
    if(rows.Length==0 || rows.Any(r=>r.Length!=fields.Length)) throw new InvalidDataException(title);
    tables.Add(new {title,caption,fields,rows});
}
// Tables with in-game pictures (Models.cs): images.js[pic + the row's key column] is the picture, "#route/key" its page.
void Pictured(string title,string caption,string[] fields,IEnumerable<object[]> source,string key,string pic,string route,Dictionary<string,string>? media=null,string[]? hidden=null,bool compact=false)
{
    Table(title,caption,fields,source);
    var t = tables[^1];
    // hidden: columns shown on the entry's page only (wiki.js)
    tables[^1] = new { title, caption, fields, rows=t.GetType().GetProperty("rows")!.GetValue(t), key, pic, route, media=media??new Dictionary<string,string>{["Picture"]="model"}, hidden=hidden??[], compact };
}
Pictured("Bestiary","One entry per distinct encounter. Kill XP is the base value. Damage-based awards also depend on damage dealt and the player's bonuses. Pictures are in-game captures; select a creature for its page.",
    ["Picture","Creature","Area","Level","HP","Kill XP","Loot table","Model"],
    data.Monsters.Values.GroupBy(m=>new {m.Name,m.Scene,m.Level,m.Hp,m.KillExp,m.Loot,m.Model})
        .Select(g=>g.Key).OrderBy(m=>m.Name).ThenBy(m=>m.Level)
        .Select(m=>new object[]{"",new Cell(Name(m.Name),"#creature/"+HandbookModels.MonsterKey(m.Model)),m.Scene==VoyageCentury.Core.Sessions.InstanceDirectory.Vault?"Pirate Lair":Scene(m.Scene),m.Level,m.Hp,
            m.KillExp>0?(object)m.KillExp:"Damage-based",m.Loot,m.Model}),"Model","monster/","creature");
Pictured("Ships",$"Sailing awards for an eligible {skills.VoyageExperienceSeconds}-second tick. Base hull and crew exclude upgrades. Pictures are in-game captures (plain sails, no dye); select a ship for its page.",
    ["Picture","Ship","Class","Tier","Hull","Sail","Crew","Load","Cannons","Voyage XP","Maneuver XP","Model","ID"],
    ships.OrderBy(s=>s.Kind).ThenBy(s=>s.Tier).Select(s=>{
        var xp=skills.SailingTick(s);
        return new object[]{"",new Cell(Name(s.Name),"#ship/"+Uri.EscapeDataString(HandbookModels.ShipKey(s))),s.Kind switch { ShipRebuildRules.Adventure=>"Adventure", ShipRebuildRules.Merchant=>"Merchant", _=>"Battle" },
            s.Tier,s.Hull,s.Sail,s.Sailors,s.Load,s.Cannons,xp.Voyage,xp.Maneuver,s.Model,HandbookModels.ShipKey(s)};}),"ID","ship/","ship");
// Sea enemies (Sea.cs): the server's roster of NPC ships, built by the code that puts them to sea (SeaWorld.Roster).
var seaWorld = SeaWorld.Of(HandbookSea.Context(settings, data));
var seaRows = HandbookSea.Build(seaWorld, data, Name, Scene, k => codex.Has("item", k));
Pictured("Sea enemies","Every NPC ship a captain can meet, one entry per distinct ship: random encounters with pirates of the waters, the navy (for wanted captains), merchant and navy traffic, smugglers, the sea battlefields, the world-map captains and bosses, the sea instances, bounty-board captains and port sieges. A ship sized to the captain shows its weakest and strongest form (see \"How it is sized\"). Cannons are per side. Loot lists each drop with its chance; silver is paid on sinking. Pictures are in-game captures; select a ship for its page.",
    HandbookSea.Fields, seaRows.Select(r=>r.Cells), "ID","sea/","sea", hidden: HandbookSea.PageOnly, compact: true);
Table("Skill XP","XP to advance from the indicated skill level. Promotion requirements and level caps still apply.",
    ["Level","Next level","XP needed"],Enumerable.Range(1,skills.PhaseTwoCap-1).Select(i=>new object[]{i,i+1,skills.ExperienceToNext(i)}));
Table("Professions","Profession XP is tracked separately from skill XP. These are server rules for this release.",
    ["Level","Next level","XP needed"],Enumerable.Range(1,data.Rules.Vocation.MaxLevel-1).Select(i=>new object[]{i,i+1,data.Rules.Vocation.ToNext(i)}));
Table("Characters","NPCs and where they stand (map X, Z), with how sure that position is. Open an NPC for the quests it gives. NPCs the server keeps out of the world are not listed.",
    // the personal name and title players see ("Nico, Skill Tutor", data/game/npc-names.csv), then the 0.70 name
    ["NPC","0.70 name","Area","Where","ID"],data.Npcs.Values.Where(codex.NpcShown).OrderBy(n=>OpenVCO.Formats.Misc.NpcNameTable.Label(n.PersonalName, n.Title, Name(n.Name))).Select(n=>new object[]{new Cell(OpenVCO.Formats.Misc.NpcNameTable.Label(n.PersonalName, n.Title, Name(n.Name)),$"#npc/{n.Id}"),Name(n.Name),Scene(n.Scene),
        book.NpcPlace(n.Id).On($"{n.X:0.#}, {n.Z:0.#}", $"#npc/{n.Id}"),n.Id}));
// Skills & Stunts and the Skill Tutors (Skills.cs): the table (an in-game icon per row), the trees (data.js "skills") and
// the icons' capture lines; the section's landing page, family trees and "#skill/<KEY>" pages are site/skills.js.
var skillBook = HandbookSkills.Build(settings,data,Name);
Pictured("Skills & Stunts","Every skill, special skill (stunt) and development-route stunt by family: what each level does, the skill level it needs, SP, cooldown and price. Lessons are taught by the Skill Tutors (next section); special-skill levels are bought there with stunt points, up to the tutor's limit. Icons are in-game captures; select a name for its page.",
    HandbookSkills.Fields,skillBook.Rows,"ID",HandbookSkills.Pic,"skill",new Dictionary<string,string>{["Icon"]="icon"});
Table("Skill Tutors","NPCs who teach skills and special skills, and the highest special-skill level each one teaches.",
    HandbookSkills.TutorFields,HandbookSkills.Tutors(data,Name,Scene));
// Titles & Reputation (server docs/titles-reputation.md): the twelve noble ranks of each ladder with what they ask, and the
// rulers who grant them. Titles are checked against the amity with the ruler's nation.
var noble = data.Rules.Nobility;
var nobleRule = new Origin(Provenance.Guide, "Reputation 50 x R^4, amity 4 + 8 x R, fee 200 x R^4: research sec3_nobility_ranks (Sina + Tristan) and VCO Almanac 1.09 titles.csv [high]", null);
var ladderNames = new Origin(Provenance.Game, "0.70 client ebooktask.ini EB030501 rank table and namelist.idres [high]", null);
Table("Titles & Reputation","Noble ranks 1-12 (rank 0 is Commoner; Wanderers for pirates). Apply at a ruler (next section): you need the reputation, the amity with that ruler's nation and the fee. Each nation's ruler grants the titles of its ladder: Japan the Japanese, Korea the Korean, the Ming Empire the Chinese, the Crete pirates the pirate titles, every other nation the European ones.",
    ["Rank","Reputation","Amity with the nation","Fee (silver)","European","Japanese","Chinese","Korean","Pirate"],
    Enumerable.Range(1,noble.MaxRank).Select(r=>new object[]{r,nobleRule.On(noble.Reputation(r)),nobleRule.On(noble.Amity(r)),nobleRule.On(noble.Fee(r)),
        ladderNames.On(noble.Title(r)),ladderNames.On(noble.Title(r,"Japanese")),ladderNames.On(noble.Title(r,"Chinese")),ladderNames.On(noble.Title(r,"Korean")),ladderNames.On(noble.Title(r,"Pirate"))}));
Table("Title Courts","The rulers who grant titles, where they stand (map X, Z) and which ladder they grant. City Officials do not grant titles; they tell you where the court is. A new captain starts with amity 30 with the Ottoman Empire, 20 with Greece, Spain, Tunisia and the Merchant Alliance, and -100 with the Crete pirates. Amity rises with quests that name a nation, and falls when you attack a nation's ships or kill its people.",
    ["Ruler","Nation","Titles","Area","Where","Source"],
    noble.Courts.OrderBy(c=>c.Nation).ThenBy(c=>c.City).Select(c=>{
        // 0.70 menus with the title option [client, high]; the other rulers from the Almanac at their 0.70 map pin [medium]
        bool menu = c.Source.Contains("npc_menu") || c.Source.Contains("NPC50503");
        var origin = new Origin(menu ? Provenance.Game : Provenance.Guide, c.Source, null);
        return new object[]{new Cell(c.Name,$"#npc/{c.NpcId}"),c.Nation,noble.Ladder(c.Nation),Scene(c.Scene),$"{c.X:0.#}, {c.Z:0.#}",
            origin.On(menu?"0.70 menu":"Almanac + 0.70 pin")};}));
// Wild plants of the suburbs' farmland (rc8 tester "the handbook lists them"; OpenVCO.Bots Crops070, 0.70 seeds and crops)
Table("Wild Plants","Wild plants grow in the farmland of the city suburbs: hover over one, or hold Alt, for its name. With a hoe in hand and Planting learned, a click picks its seed and sometimes the crop; a picked plant is gone and grows again somewhere else in the fields a few minutes later. Sowing the seed needs Botany Study at the seed's level.",
    ["Plant","Seed","Seed level","Suburb","Botany Study"],
    OpenVCO.Bots.Knowledge.Crops070.All.SelectMany(k=>OpenVCO.Bots.Knowledge.Crops070.WildScenesOf(k.Seed).Select(s=>(Kind:k,Scene:s)))
        .OrderBy(p=>p.Scene).ThenBy(p=>p.Kind.Level).ThenBy(p=>Name(p.Kind.Crop))
        .Select(p=>new object[]{new Cell(Name(p.Kind.Crop),"#item/"+Uri.EscapeDataString(p.Kind.Crop)),new Cell(Name(p.Kind.Seed),"#item/"+Uri.EscapeDataString(p.Kind.Seed)),
            p.Kind.Level,Scene(p.Scene),OpenVCO.Bots.Knowledge.Crops070.StuntFor(p.Kind.Level)}));
var gathered = HandbookItems.Gathered(settings);
var kinds = new Dictionary<string, HandbookItems.Kind>(StringComparer.Ordinal);
HandbookItems.Kind KindOf(string k) => kinds.TryGetValue(k, out var v) ? v : kinds[k] = HandbookItems.Classify(k, gathered, Name);
var itemSources = HandbookItems.Sources(settings);
var itemKeys = HandbookItems.Keys(settings, Name, KindOf).ToList();
// discovery records (logbook articles) are a section of their own; their #item/ pages stay
bool Discovery(string k) => KindOf(k).Category == "Discoveries";
tables.Add(new { title="Items", caption="Every article of the release server's item catalogue by category and group, lowest level first: its icon in the bag and, for clothes, hats, weapons and tools, how it looks worn. Discovery records are under Discoveries. Pictures are in-game captures; select an item for its page.",
    fields=HandbookItems.Fields, rows=itemKeys.Where(k=>!Discovery(k)).Select(k=>HandbookItems.Row(k,Name,KindOf(k),itemSources)).ToArray(), media=HandbookItems.Media, key="ID",
    categories=HandbookItems.Categories.Where(c=>c!="Discoveries" && itemKeys.Any(k=>KindOf(k).Category==c)).ToArray() });
tables.Add(new { title="Discoveries", caption="The discovery records of the Logbook: the cities, sights, animals, plants and treasures a captain can find and have appraised, with their icon. Where each one lies is left out on purpose, so that finding it stays a search. Select a record for its page.",
    fields=HandbookItems.Fields, rows=itemKeys.Where(Discovery).Select(k=>HandbookItems.Row(k,Name,KindOf(k),itemSources)).ToArray(), media=HandbookItems.Media, key="ID" });
if (args.Length == 5)
{
    HandbookItems.WriteManifest(args[4], data, itemKeys);
    HandbookModels.Append(args[4], HandbookModels.Lines(ships, ShipCatalog.Load(settings).Rules, seaRows.Select(r=>(r.Key, r.Entry.Ship)), data.Monsters.Values.Select(m=>m.Model)));
    HandbookModels.Append(args[4], skillBook.Manifest);
}
// the item pictures' index (Wiki/capture/package.py replaces it after a capture)
File.WriteAllText(Path.Combine(output,"images.js"),"window.VOYAGE_IMAGES={};\n");
// Crafting (Crafting.cs, site/crafting.js): recipes by craft and level, and the crafting side of item pages.
var crafting = HandbookCrafting.Build(settings, data, quests, Name, Scene);
// Guides (Guides.cs, site/guides.js): the server's player guides (docs/guides) with their links resolved; the screenshots'
// index guide-shots.js is filled by Wiki/capture/guide-shots.py.
var guides = HandbookGuides.Build(Path.GetFullPath(args[0]), data, quests, ships, Name, Scene);
var itemPages = new HashSet<string>(itemKeys, StringComparer.Ordinal);
itemPages.UnionWith(book.Items.Keys); itemPages.UnionWith(crafting.Pages.Keys);
foreach (var (k, cell) in guides.Links.ToList())
    if (cell.H is { } h && h.StartsWith("#item/", StringComparison.Ordinal) && !itemPages.Contains(Uri.UnescapeDataString(h[6..]))) guides.Links[k] = cell with { H = null };
File.WriteAllText(Path.Combine(output,"guide-shots.js"),"window.VOYAGE_GUIDE_SHOTS={};\n");
File.WriteAllLines(Path.Combine(output,"guide-shots.txt"),guides.Shots);
// the Codex's own pages: item sources, places, pets (Codex.cs, site/codex.js)
var discoveryKeys = itemKeys.Where(Discovery).ToHashSet(StringComparer.Ordinal);
string? CodexRoute(string link)
{
    int slash = link.IndexOf('/');
    string kind = link[..slash], id = link[(slash + 1)..];
    switch (kind)
    {
        case "item" when itemPages.Contains(id) || discoveryKeys.Contains(id): return "#item/" + Uri.EscapeDataString(id);
        case "npc" when book.Npcs.ContainsKey(id): return "#npc/" + id;
        case "quest" when int.TryParse(id, out int q) && quests.Any(x => x.Id == q): return "#quest/" + id;
        case "scene" when codex.Has("scene", id): return "#place/" + Uri.EscapeDataString(id);
        case "pet" when codex.Has("pet", id): return "#pet/" + Uri.EscapeDataString(id);
        case "monster" when int.TryParse(id, out int m) && data.Monsters.TryGetValue(m, out var mon): return "#creature/" + HandbookModels.MonsterKey(mon.Model);
        case "ship" when int.TryParse(id, out int model) && ships.FirstOrDefault(s => s.Model == model) is { } sh: return "#ship/" + Uri.EscapeDataString(HandbookModels.ShipKey(sh));
        case "skill": return "#skill/" + Uri.EscapeDataString(id);
        case "guide": return "#guide/" + Uri.EscapeDataString(id);
        default: return null;
    }
}
var codexPages = HandbookCodex.Build(codex, data, ships, CodexRoute);
tables.Add(new { title="Places", caption="Every place of the world as the in-game Codex lists it: cities, ports, suburbs, islands, dungeons and instances, sea battlefields, interiors, coastal waters and the open sea. A place's page names its characters, creatures and what can be gathered there.", fields=new[]{"Place","Group","Kind","ID"}, rows=codexPages.Places });
tables.Add(new { title="Pets", caption="The pets a captain can tame, as the in-game Codex lists them: where to tame each one, the capture food and whistle, its stats in the wild and as a pet, and its items.", fields=new[]{"Pet","Group","Kind","ID"}, rows=codexPages.Pets });
// the bounty boards of the cities (server Data/BountyBoards.cs, docs/design/bounty-boards.md): an OpenVCO feature, not 0.70
var boardOrigin = new Origin(Provenance.Estimate, "OpenVCO feature, not in 0.70: the boards and where they stand are chosen for the server (data/game/bounty-boards.json, docs/design/bounty-boards.md) [server]", null);
Table("Bounty Boards","Every city has a Bounty Board (wanted pirates at sea and outlaws on land, sized to the captain who reads the poster) and a Craft Order Board (crafting orders). An OpenVCO feature, not in 0.70. Select a board for its page.",
    ["City","Bounty Board","Bounty Board at","Craft Order Board","Craft Order Board at","Area"],
    BountyBoards.Load(settings).OrderBy(c=>c.City).Select(c=>new object[]{c.City,
        new Cell(BountyBoards.CombatName,$"#npc/{BountyBoards.IdOf(c.Scene,BountyBoards.Combat)}"), boardOrigin.On($"{c.Combat.X:0.#}, {c.Combat.Z:0.#}"+(c.Combat.Near.Length>0?" ("+c.Combat.Near+")":"")),
        new Cell(BountyBoards.CraftingName,$"#npc/{BountyBoards.IdOf(c.Scene,BountyBoards.Crafting)}"), boardOrigin.On($"{c.Crafting.X:0.#}, {c.Crafting.Z:0.#}"+(c.Crafting.Near.Length>0?" ("+c.Crafting.Near+")":"")),
        Scene(c.Scene)}));
// trade goods and gathering places from the market and gathering data the Codex reads (Trade.cs)
string? PlacePage(int scene) => codex.Has("scene", scene.ToString()) ? "#place/" + scene : null;
string? PortPage(string place) => GameplayData.For(settings).Ports.FirstOrDefault(p=>p.Place==place) is { Groups.Count: >0 } mp ? PlacePage(mp.Groups[0]*1000+2) : null;
Table("Trade Goods","Every trade good with the ports whose Trader sells it and what they ask, what it fetches sold where it is produced, and what other ports pay: a good earns more the farther the port is from the nearest producer, up to a cap most ports reach, so the ports close to a producer are named (the server's market rule). Prices are before market saturation, fashion, amity, eloquence and tax. Select a good for its page.",
    HandbookTrade.GoodsFields, HandbookTrade.Goods(settings, data, Name, k=>itemPages.Contains(k), PortPage));
Table("Gathering","Where to mine, fell timber and fish: each place with its number of spots, what it yields at which material level (and the skill level that needs) and the tool to hold. The farmland's wild plants are under Wild Plants. Select a place for its page.",
    HandbookTrade.GatheringFields, HandbookTrade.Gathering(settings, Name, k=>itemPages.Contains(k), Scene, PlacePage));
var site = new { version=args[2],revision=args[3],tables,quests=book.Quests,npcs=book.Npcs,questItems=book.Items,crafting=crafting.Index,craftPages=crafting.Pages,skills=skillBook.Tree,guides=guides.Guides,guideLinks=guides.Links };
// neutral wordings for peoples (Neutral.cs), also in the search text, page titles and links
string siteJson = JsonSerializer.Serialize(site);
string? wrestling = System.Text.RegularExpressions.Regex.Match(siteJson, "\"id\":73903,\"name\":\"([^\"]+)\"") is { Success: true } wm ? wm.Groups[1].Value : null;
File.WriteAllText(Path.Combine(output,"data.js"),"window.VOYAGE="+HandbookNeutral.Apply(siteJson, wrestling)+";\n");
// the Codex pages load when a page first needs them (site/codex.js), so that the first view stays light
File.WriteAllText(Path.Combine(output,"codex-data.js"),"window.VOYAGE_CODEX="+HandbookNeutral.Apply(JsonSerializer.Serialize(codexPages.Pages), wrestling)+";\n");

// the release check (Check.cs, docs/releasing.md "Handbook check"): what the server has must all be in the handbook
var serverCounts = new Dictionary<string,int>
{
    ["table Sea enemies"] = seaWorld.Roster().Select(e=>$"{e.Ship.Name}|{e.Where}|{e.Ship.Level}|{e.Ship.Hull}|{e.Strongest.Hull}|{e.Ship.Cannons}|{e.Ship.Loot}").Distinct().Count(),
    ["table Ships"] = ships.Count,
    ["table Characters"] = data.Npcs.Values.Count(codex.NpcShown),
    ["table Items"] = itemKeys.Count(k=>!Discovery(k)),
    ["table Discoveries"] = discoveryKeys.Count,
    ["table Bounty Boards"] = BountyBoards.Load(settings).Count,
    ["table Trade Goods"] = data.Items.Goods.Keys.Count(k=>ItemCatalog.Number(k,"ItemType")==VoyageCentury.Core.Protocol.Packets.SeaPackets.ItemTypeGoods && GameplayData.For(settings).ProducersOf(k).Count>0),
    ["table Gathering"] = GameplayData.For(settings).GatherPlaces().Where(n=>n.Skill is "SKILL_MINING" or "SKILL_LUMBER" or "SKILL_HALIEUTICS").Select(n=>(n.Skill,n.Scene)).Distinct().Count(),
    ["pages quests"] = quests.Count,
    ["pages codex"] = ItemCatalog.Names.Count(k=>codex.Has("item",k)),
};
string? root = null;
for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null && root == null; dir = dir.Parent)
    if (File.Exists(Path.Combine(dir.FullName, "Installer", "server-revision.txt"))) root = dir.FullName;
string? pinned = root != null ? File.ReadAllText(Path.Combine(root, "Installer", "server-revision.txt")).Trim() : null;
var nowCounts = HandbookCheck.Counts(HandbookCheck.Read(Path.Combine(output,"data.js")));
nowCounts["pages codex"] = codexPages.Pages.Count(p=>p.Key.StartsWith("item/",StringComparison.Ordinal));
var onlineCounts = onlineData != null ? HandbookCheck.Counts(HandbookCheck.Read(onlineData)) : null;
var failures = HandbookCheck.Run(args[2], args[3], pinned, nowCounts, serverCounts, onlineCounts, Path.Combine(root ?? ".", "Wiki", "release-check.tsv"));
File.WriteAllLines(Path.Combine(output,"handbook-check.txt"), nowCounts.OrderBy(c=>c.Key).Select(c=>$"{c.Key}\t{c.Value}\t{(onlineCounts?.GetValueOrDefault(c.Key) is int o ? o.ToString() : "-")}\t{(serverCounts.TryGetValue(c.Key, out int s) ? s.ToString() : "-")}"));
if (failures.Count > 0) throw new InvalidOperationException("The handbook check failed:\n  " + string.Join("\n  ", failures));
Console.WriteLine($"Handbook check passed ({nowCounts.Count} sections{(onlineCounts == null ? ", no online handbook given: loss test not run" : "")}).");
