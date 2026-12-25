# Captain's Handbook generator

`Export` loads the release server's data (GameData, QuestBook, ShipCatalog, the generated content files) and writes
`data.js`; `site/` is the static page that reads it. `Installer/build.ps1 -WikiOnly` runs both (see docs/releasing.md).
Run it by hand against any server checkout or data copy:

```powershell
dotnet run --project Wiki/Export -c Release "-p:ServerRoot=<server checkout>" -- <server root with data/game> <out folder> <version> <server sha>
Copy-Item Wiki/site/* <out folder>
```

## Sections and routes

| Route | Built by | Shows |
|---|---|---|
| `#Quests` | Export/Quests.cs -> `quests.sections`, site/quests.js | every quest grouped by section (getting started, profession and guide lines, storylines, the three alliances, labour, guilds/fleets/colonies, daily and instance quests, patch sets 1.9-1.15, festivals) and by chain (steps linked by Prerequisites / Next, in order); single tasks grouped by the giver's port |
| `#quest/<id>` | `quests.pages` | giver and start location (scene and map X, Z), turn-in NPC, requirements, ordered steps with targets and where they live, rewards with item links, previous / next steps and the whole chain, repeat rule, season |
| `#npc/<id>` | `npcs` | where the NPC stands and how sure that is, quests it gives or takes back |
| `#item/<key>` | `questItems` | the quest side of an item: base price, quests that reward, need or carry it (the Items table is Export/Items.cs) |
| `#Skills%20%26%20Stunts`, `#Skills/<family>[/<page>]`, `#Skills/all`, `#skill/<KEY>` | Export/Skills.cs -> table "Skills & Stunts" and `skills` (groups, families, nodes); tables "Skill Tutors"; site/skills.js, site/skills.css | a landing page of family cards (each skill with its special skills and titles, each development route, production knowledge); per family a requirement tree laid out as the game window it belongs to (a skill: the 0.70 Skill Tutor Stunt page from type/userSkillTutor.xml and dlg/DlgSkillTutor.xml, its special skills in the four boxes in the tutor's order, titles in a row of their own; a route: the route window's button positions from dlg*SkillRoute.xml), edges carrying the level needed, hover showing SP, cooldown and effect, beside an in-game picture of that window and a compact table; `#Skills/all` is the full sortable table; `#skill/<KEY>` is one skill, special skill, route stunt or title (what each level does, requirements, what it opens). Icons are in-game captures (ItemCapture `icon:` rows) |
| `#Crafting`, `#Crafting/<craft>` | Export/Crafting.cs -> `crafting`, site/crafting.js | every recipe by craft and skill level (1-10, 11-20, ...): product, materials, drawing, success, time, each linked to its item page |
| `#item/<key>` (crafting side) | `craftPages`, site/crafting.js | a drawing: the recipes it teaches and where it comes from (shops with their port, quest rewards, monster loot, pirate and boss drops with their rate, marked); a product: the recipe that makes it; a material: the recipes that use it |
| `#Sea%20enemies`, `#sea/<key>` | Export/Sea.cs -> table "Sea enemies" (server SeaWorld.Roster / SpoilsOf) | every NPC ship of the release, one entry per distinct ship (a ship sized to the captain with its weakest and strongest form), loot with chances; columns in the table's `hidden` list (loot in full, how it is sized, model, ID) show on the ship's page only |
| `#item/<key>` (Codex side), `#place/<scene>`, `#pet/<key>` | Export/Codex.cs -> `codex-data.js` (loaded when a page needs it), tables "Places", "Pets"; site/codex.js | the in-game Codex page of an item (stats, sold by, dropped by, gathered, crafted, quest rewards, used to make), a place (characters, creatures, gathering) or a pet |
| `#Trade%20Goods`, `#Gathering` | Export/Trade.cs (server GameplayData: ports' trader stock and prices, MarketRules, GatherPlaces) | each trade good with its producing ports and buy price, what it fetches where produced, the sell price elsewhere by the server's distance premium; each mining, lumbering and fishing place with its spots, yields by material level and tool |
| `#Discoveries` | Export/Program.cs | the discovery records of the Logbook, without where they lie; their pages stay `#item/<key>` |
| `#Sources` | site/quests.js | the legend of the provenance markers |
| `#<table title>` | `tables`, site/wiki.js | the sortable, searchable tables (Bestiary, Ships, Sea enemies, Skill XP, Professions, Characters, Titles & Reputation, Title Courts, Items, Discoveries, Places, Pets, Bounty Boards, Trade Goods, Gathering); the release check (Export/Check.cs, docs/releasing.md "Handbook check") writes `handbook-check.txt` |

## Provenance markers

Every value can say where it comes from. Four kinds, shown as a small badge after the value (hover or focus it for the
exact source; a guide badge with a link opens the guide):

| Kind | Badge | Meaning |
|---|---|---|
| `game` | 0.70 | read from the original 0.70 client files, or parsed from their text |
| `bbo` | BBO | from the Bounty Bay Online client (the later continuation): only where 0.70 has no value or BBO kept it unchanged |
| `guide` | Guide | a period (2007-2009) guide, fan site or research table, with its link when the source has one |
| `est` | Est. | an estimate or a rule chosen for the server; the value is also set in italics with a dotted underline |

### In data.js

A table cell, list entry or fact is either a plain string / number (no marker) or a **cell object**:

```json
{"t": "2,000 silver coins", "h": "#item/EspRes001079", "p": "game", "n": "NewTask.idres [1-750] ... [high]", "u": "https://..."}
```

`t` text or number (required), `h` link, `p` kind, `n` source note (tooltip), `u` source link. `site/provenance.js` renders
it: `VOYAGE_FILL(element, value)` writes the text (as a link when `h` is set) and the badge, `VOYAGE_TEXT(value)` gives the
plain text for searching and sorting, `VOYAGE_MARK(element, value)` writes a badge alone. `wiki.js` tables already use
them, so any table column can hold cell objects.

### In Export

`Export/Provenance.cs`: `Cell` is the record above. The server keeps a free-text `Source` on every generated quest, NPC,
monster spawn and item (`items.json` `Sources[key]`); its `; `- or ` | `-separated segments end in a confidence mark
(`[high]`, `[medium]`, `[low]`, `[server]`, `[estimate]`, `[deviation]`, `[gap]`, `[bbo-1.9 client, low]`; see the server's
docs/content-sources.md).

* `Provenance.Classify(segment)` turns one segment into an `Origin(Kind, Note, Url)`: a BBO segment is `bbo`; `[high]` /
  `[medium]` is `guide` when the segment cites research, a wiki, a forum, a video or a URL, else `game`; every other mark
  is `est`.
* `Provenance.Of(source, topicRegex, fallback, skip)` picks the **last** segment about one field (later generator passes
  append their corrections), e.g. the rewards: `Provenance.Of(q.Source, new Regex("reward|silver|EXP"), ...)`.
* `Provenance.Primary(source, fallback)` is the record's first marked segment.
* `origin.On(value, href)` makes the cell.

To mark another section, read its records' Source (the runtime model drops it for NPCs, monsters and items: read the
generated JSON as Quests.cs does with `npcs.json`), pick a topic per column and emit `origin.On(value)` instead of the bare
value. Example, the Bestiary HP column:

```csharp
var hp = Provenance.Of(spawnSource, new Regex(@"\bHP\b|land fit|documented"), Provenance.Primary(spawnSource, fallback));
row[3] = hp!.On(m.Hp);
```

Hand-made records (data/game/*.json without a Source) are `est` with the note "hand-made server content". A value without
any marked segment falls back to the record's main source, or to `est` "no source recorded".
