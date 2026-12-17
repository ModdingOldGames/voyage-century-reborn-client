using System.Text.Json;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Configuration;

if (args.Length is not (4 or 5)) throw new ArgumentException("Expected server root, output directory, version, server commit[, item capture manifest]");
var settings = EmulatorSettings.Load(Path.GetFullPath(args[0]), null);
var data = GameData.Load(settings);
var quests = QuestBook.For(settings).Quests;
var ships = ShipCatalog.Load(settings).Ships;
var skills = data.Rules.Skills;
var output = Path.GetFullPath(args[1]);
Directory.CreateDirectory(output);
string Name(string id) => data.NameOf(id).Replace('\u0003',' ').Trim();
string Scene(int id) => Name(data.SceneNameKeyOf(id)) is { Length: >0 } s ? $"{s} · {id}" : id.ToString();

// Quest book, NPC pages and the quest side of item pages, with provenance markers (Quests.cs, Provenance.cs, ../README.md).
var book = HandbookQuests.Build(data, quests, GeneratedContent.Folder(settings), Name);
var tables = new List<object>();
void Table(string title,string caption,string[] fields,IEnumerable<object[]> source)
{
    var rows = source.ToArray();
    if(rows.Length==0 || rows.Any(r=>r.Length!=fields.Length)) throw new InvalidDataException(title);
    tables.Add(new {title,caption,fields,rows});
}
Table("Bestiary","One entry per distinct encounter. Kill XP is the base value. Damage-based awards also depend on damage dealt and the player's bonuses.",
    ["Creature","Area","Level","HP","Kill XP","Loot table","Model"],
    data.Monsters.Values.GroupBy(m=>new {m.Name,m.Scene,m.Level,m.Hp,m.KillExp,m.Loot,m.Model})
        .Select(g=>g.Key).OrderBy(m=>m.Name).ThenBy(m=>m.Level)
        .Select(m=>new object[]{Name(m.Name),m.Scene==VoyageCentury.Core.Sessions.InstanceDirectory.Vault?"Pirate Lair":Scene(m.Scene),m.Level,m.Hp,
            m.KillExp>0?(object)m.KillExp:"Damage-based",m.Loot,m.Model}));
Table("Ships",$"Sailing awards for an eligible {skills.VoyageExperienceSeconds}-second tick. Base hull and crew exclude upgrades.",
    ["Ship","Class","Tier","Hull","Sail","Crew","Load","Cannons","Voyage XP","Maneuver XP","Model"],
    ships.OrderBy(s=>s.Kind).ThenBy(s=>s.Tier).Select(s=>{
        var xp=skills.SailingTick(s);
        return new object[]{Name(s.Name),s.Kind switch { ShipRebuildRules.Adventure=>"Adventure", ShipRebuildRules.Merchant=>"Merchant", _=>"Battle" },
            s.Tier,s.Hull,s.Sail,s.Sailors,s.Load,s.Cannons,xp.Voyage,xp.Maneuver,s.Model};}));
Table("Skill XP","XP to advance from the indicated skill level. Promotion requirements and level caps still apply.",
    ["Level","Next level","XP needed"],Enumerable.Range(1,skills.PhaseTwoCap-1).Select(i=>new object[]{i,i+1,skills.ExperienceToNext(i)}));
Table("Professions","Profession XP is tracked separately from skill XP. These are server rules for this release.",
    ["Level","Next level","XP needed"],Enumerable.Range(1,data.Rules.Vocation.MaxLevel-1).Select(i=>new object[]{i,i+1,data.Rules.Vocation.ToNext(i)}));
Table("Characters","NPCs and where they stand (map X, Z), with how sure that position is. Open an NPC for the quests it gives.",
    ["NPC","Area","Where","ID"],data.Npcs.Values.OrderBy(n=>n.Name).Select(n=>new object[]{new Cell(Name(n.Name),$"#npc/{n.Id}"),Scene(n.Scene),
        book.NpcPlace(n.Id).On($"{n.X:0.#}, {n.Z:0.#}", $"#npc/{n.Id}"),n.Id}));
ItemCatalog.Load(settings);
var itemKeys = HandbookItems.Keys(settings, Name).ToList();
tables.Add(new { title="Items", caption="Every article of the release server's item catalogue: its icon in the bag and, for clothes, hats, weapons and tools, how it looks worn. Pictures are in-game captures; select a row for the item page.",
    fields=HandbookItems.Fields, rows=itemKeys.Select(k=>HandbookItems.Row(k,Name)).ToArray(), media=HandbookItems.Media, key="ID" });
if (args.Length == 5) HandbookItems.WriteManifest(args[4], data, itemKeys);
// the item pictures' index (Wiki/capture/package.py replaces it after a capture)
File.WriteAllText(Path.Combine(output,"images.js"),"window.VOYAGE_IMAGES={};\n");
var site = new { version=args[2],revision=args[3],tables,quests=book.Quests,npcs=book.Npcs,questItems=book.Items };
File.WriteAllText(Path.Combine(output,"data.js"),"window.VOYAGE="+JsonSerializer.Serialize(site)+";\n");
