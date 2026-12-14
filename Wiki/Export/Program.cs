using System.Text.Json;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Configuration;

if (args.Length != 4) throw new ArgumentException("Expected server root, output directory, version, server commit");
var settings = EmulatorSettings.Load(Path.GetFullPath(args[0]), null);
var data = GameData.Load(settings);
var quests = QuestBook.For(settings).Quests;
var ships = ShipCatalog.Load(settings).Ships;
var skills = data.Rules.Skills;
var output = Path.GetFullPath(args[1]);
Directory.CreateDirectory(output);
string Name(string id) => data.NameOf(id).Replace('\u0003',' ').Trim();
string Scene(int id) => Name(data.SceneNameKeyOf(id)) is { Length: >0 } s ? $"{s} · {id}" : id.ToString();
string Npc(int id) => data.Npcs.TryGetValue(id,out var n) ? $"{Name(n.Name)} · {Scene(n.Scene)}" : id>0 ? id.ToString() : "—";
string Items(IEnumerable<QuestItem> list) => string.Join(", ",list.Select(i=>$"{Name(i.Name)} × {Math.Max(1,i.Amount)}"));
string Rewards(QuestDefinition q)
{
    bool marked = q.RewardItems.Any(i=>i.Choice);
    bool Pick(QuestItem i) => q.RewardChoice && (!marked || i.Choice);
    var choice = Items(q.RewardItems.Where(Pick));
    return string.Join(" · ",new[]{Items(q.RewardItems.Where(i=>!Pick(i))),choice.Length>0?"Choose one of "+choice:"",q.RewardTitle}.Where(x=>x.Length>0));
}
string Goal(QuestDefinition q)
{
    var targets = q.Targets.Count>0 ? Items(q.Targets) : q.TargetName.Length>0 ? Name(q.TargetName) + " × " + q.Count :
        q.Item.Length>0 ? Name(q.Item) + " × " + q.Count : q.Target>0 ? Npc(q.Target) : q.Scene>0 ? Scene(q.Scene) : "";
    return string.Join(" · ",new[]{q.Kind.ToString(),targets,Items(q.Requires),q.Fee>0?$"Fee {q.Fee}":""}.Where(x=>x.Length>0));
}
string Needs(QuestDefinition q) => string.Join(" · ",new[]{
    q.MinLevel>0?"Minimum level "+q.MinLevel:"",q.MaxLevel>0?"Maximum level "+q.MaxLevel:"",
    string.Join(", ",q.Prerequisites.Select(x=>"#"+x)),
    q.PrerequisiteAny.Count==0?"":"Any of "+string.Join(", ",q.PrerequisiteAny.Select(x=>"#"+x)),
    string.Join(", ",q.MinSkills.Select(p=>$"{Name(p.Key)} {p.Value}"))}.Where(x=>x.Length>0));

var tables = new List<object>();
void Table(string title,string caption,string[] fields,IEnumerable<object[]> source)
{
    var rows = source.ToArray();
    if(rows.Length==0 || rows.Any(r=>r.Length!=fields.Length)) throw new InvalidDataException(title);
    tables.Add(new {title,caption,fields,rows});
}
Table("Quests","Base rewards before conditional bonuses. Follow the IDs in Requirements and Next to trace a quest chain.",
    ["ID","Quest","Start","Objective","XP","Skill","Silver","Reputation","Amity","Additional XP","Rewards","Requirements","Next","Repeatable"],
    quests.OrderBy(q=>q.Id).Select(q=> new object[]{q.Id,Name(q.Name),Npc(q.Giver),Goal(q),q.Experience,
        q.Experience==0?"—":q.Skill is "" or "PROFESSION"?"Profession":Name(q.Skill),q.Gold,q.Reputation,q.Amity,
        string.Join(", ",q.SkillRewards.Where(p=>p.Value>0).Select(p=>$"{Name(p.Key)} +{p.Value}")),
        Rewards(q),Needs(q),q.Next>0?q.Next.ToString():"—",q.CooldownHours>0?$"{q.CooldownHours} h":q.Repeatable?"Yes":"No"}));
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
Table("Characters","NPCs and their scene IDs. Search by name to locate a quest giver.",
    ["NPC","Area","ID"],data.Npcs.Values.OrderBy(n=>n.Name).Select(n=>new object[]{Name(n.Name),Scene(n.Scene),n.Id}));
var site = new { version=args[2],revision=args[3],tables };
File.WriteAllText(Path.Combine(output,"data.js"),"window.VOYAGE="+JsonSerializer.Serialize(site)+";\n");
