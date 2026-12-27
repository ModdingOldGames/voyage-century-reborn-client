# Our own item, ship and prop models

Weapons, hats, clothes, ships and scenery props that 0.70 does not have, made for this project and delivered as glTF
(`.glb`). The client reads them into the same in-memory model (`GmModel`) as a 0.70 file, so everything it does with 0.70
parts applies: hand and head mounts, grips, blade edges, dyes, stances, sails, rigging, flags, oars, foam, sinking,
picking. The modelling contract (sizes, labels, budgets) is in the two prompts for the 3D agent, NEW-ITEM-MODELS-PROMPT.md
and NEW-SHIP-MODELS-PROMPT.md; this page is what the client does with a delivery.

Code: `Assets/OpenVCO/Runtime/ItemModels/` (reading, checking, cache), `ActorFactory` (weapons, hats, bodies, props),
`ShipFactory` and `ShipOars` (ships), `tools/ItemModelCheck` (the check tool, built from the same reading code).

## Ids

| Kind | Ids | Folder |
|---|---|---|
| weapons and tools | 4900001-4949999 | `<id>_<slug>/` |
| hats | 4950001-4989999 | `<id>_<slug>/` |
| props (notice boards, doors) | 4990001-4994999 | `props/<id>_<slug>/` |
| carried by NPCs for looks (parasols) | 4995001-4995999, colours 1 and 2 at 4996001 and 4997001 | `<id>_<slug>/` |
| bodies | 3490001-3499999, odd = male, even = female | `<id>_<slug>/` |
| ships | 2019001-2019999 | `ships/<id>_<slug>/` |
| sail cloths (`S/SailTex`) | 2990001-2990899 | `sails/<id>_<slug>/` |
| figureheads of company ships | 2980001-2980899 | `figureheads/<id>_<slug>/` |

No 0.70 or BBO file has a number in these ranges. The number alone decides where the client looks: an id of ours is never
looked up in the 0.70 install, and every other id never in our folders. The last hundred of thousands 4949, 4989, 4994, 4995,
3499, 2019, 2980 and 2990 (4949900-4949999 ...) belongs to the test models and can never be released.

## Folders

- **Released models: `Assets/StreamingAssets/ItemModels/`**, with `LICENSE.txt`, `CHANGELOG.md` and `fallbacks.json`. Only
  `.glb`, `.png`, `.json` and the made `.textures` belong in a model folder; the `.blend` and the previews stay in the delivery. Every player
  build contains this folder as it is, and stops with a list of reasons when it holds anything else: another file type, a
  test model, an `OpenVCO.Dump` export of a 0.70 model, a model without a usable licence, provenance or fallback
  (`Editor/ItemModelsBuildGuard.cs`, `ItemModelPackage.Problems`).
- **While a model is being made:** `ItemModelsPath` in openvco.json, one or more folders separated by `;`, searched before
  the released ones. `-itemmodels <folder>` on the command line does the same for one run.
- Not `<game>/Models/`: that is for character packs.

## Format

The `.glb` is in the frame of an `OpenVCO.Dump gm2gltf` export: metres, Y up, and Z mirrored against the game. The loader
turns it back (z = -z, triangle order swapped, UVs as they are). A round trip of 0.70 weapons, hats, bodies and ships
through that export gives the original vertices, normals, UVs, joints and weights (`ItemModelCheck compare`).

- **Meshes:** one GM object per material. A trailing Blender `.001` in a node name is ignored.
- **Labels:** empties, by the names in the prompts. In a GM a label also has a group; the loader takes it from the parent
  empty (`paticles_equip`, `sail`, `flag`, `vant`, `geometry`, `cannonl` ...) or, when there is none, from the name.
- **Weapon:** origin at the grip. The optional glow is a mesh node named `effect`. On a gun `blade1_e` must sit at the muzzle:
  the flash and smoke of a shot start there (0.70's guns have a label `gun1` for it). Guns draw no swing trail.
- **Carried** (`"kind": "carried"`): held in the right hand like a one-hand blade, origin at the grip, shaft along -Z, but no
  weapon: no stance, edge, trail or attack labels and no 0.70 stand-in (`"fallback_070_model": null`). Without a usable file the
  hand stays empty. The server puts it on an NPC with the `RightHand` property and `ActionSet` 0; the colour is part of the id:
  4995003, 4996003 and 4997003 are colours 0, 1 and 2 of model 4995003. No player can wear one: no article has such an id.
- **Hat:** origin at `s_cap`. How far it reaches down decides which head goes under it, as for 0.70 hats. The hair that would
  still stick out is tucked in, see "Hair under hats". `sex` and `pair` tell a man's and a woman's version of one hat apart: two
  models, on the article as `WearModel` and `WearModelF`. At most 600 triangles (aim for 80-350) and a 256 x 256 texture; the
  companies' hats for the higher ranks (4950024-029, women's cuts 4950524-529) at most 1,500 (aim for 600-1,200) and up to 512 x 512.
- **Body:** skinned to the 26 joints of the player rig. Joints are matched by name, in any order; up to four
  influences a vertex count (0.70 files have two; two or fewer are fine). The renderer of a body that uses more than two asks for
  four; the player build always runs the quality level "PC", which allows four. The hands' material needs `hand` or `skin` in its name, so that a dye leaves it alone.
  Other bare skin (the chest in an open shirt) may be a third material: `skin` in its name, a texture of its own of at most
  512 px, and `hands.material` then has to name the hands, because an empty one takes every skin away with them. No dye colours it.
  At most 2,000 triangles (aim for 800-1,500) and a 512 x 512 texture; the companies' outfits (3490051-3490104, sets 1 to 9) at most
  14,000 (aim for 3,000-12,000) and 2048 x 2048.
  **Hands** (`"hands": {"kind": "bare" | "glove" | "armour", "material": "hand_skin", "graft_070": true, "glove_texture": null}`):
  with `graft_070` the game leaves out the objects of that material and draws the hands of the player's own 0.70 starter body
  (3401001, 3401002) instead, cut out while loading (`HandGraft`), so they match the face, the grip and every other outfit. The
  sleeve must reach past the wrist joint (102 % of the forearm; aim at 105 %) and be wider than the 0.70 wrist (4.8 cm from the
  forearm's axis on the man, 3.3 cm on the woman). `glove_texture` is our own 64 x 64 leather in textures/, `_c1` ... for the
  dyes; it gets the light and shade of the 0.70 hand in memory. Our own hands stay in the file: they are drawn when the install
  has no starter body, and always for armour gauntlets.
  **Bare forearms** (`"forearm_070": true` beside `graft_070`, bare hands only): the game draws the whole arm of a 0.70 body with
  bare arms (3401003, 3402066), from the finger tips up to the top of our hands' material, so skin and hand have one colour and
  one surface (`HandGraft.Arms`). Its last 4 cm inside the sleeve get up to 30 % narrower. If somebody has changed the picture of the
  man's 0.70 hand, his forearm takes that colour (`HandGraft.Tint`; the woman's arm is one picture). Our own forearm therefore belongs to the hands' material, up to at least 2 cm above the lowest
  point of the sleeve and no higher than 1.42 m (man) or 1.36 m (woman), and the sleeve must go round the 0.70 arm; the check
  measures it. **The neck** comes with the 0.70 head, in the colour of the face: clothes have none of their own. The collar has to
  cover the neck's lower edge: man 1.616 m in front, 1.678 m behind; woman 1.541 m in front, 1.572 m at the sides and behind.
  `ItemModelCheck worn <folder> <out.glb> [--face <id>]` puts head, arms and clothes together for looking at the joins (never
  deliver that file: it holds 0.70 meshes).
- **Ship:** hull, masts (`2211KNN`) and yards (`<mast>_reyNN_MM`) as nodes standing in place; `<id>f.glb` is the foam band,
  `<id>m.glb` the oar bank with its strokes as animations `walking0`, `turning0_r`, `turning0_l` and optionally
  `running0`. Sails come from the corner labels, or, for shapes those cannot describe, from meshes whose node name starts
  with `sail`, their UVs in the top left cell of the 3 x 2 damage sheet. `ShipSize` is read from the .json. The buff
  glows, the quest ring and the figurehead effects follow the fallback ship's ini. Bow spray, the marks of incoming shots
  and fires on deck follow the modelled hull itself, and a broadside of fewer shells than gun ports is spread along the
  whole side. On the world map the ship shows as the small ship of its fallback
  (2019045 as that of 2011010); a company's ship there wears its company's cloth (`map_<company>.png`, made by `age_sails.py`).
- **Prop:** origin on the ground, in the middle; its front looks the way the entity faces. With `"mount": "wall"` the origin is
  the middle of the back at the lower edge, and the prop stays at the height the server gives instead of being set on the
  ground; its 0.70 stand-in is set on the ground. `"partner"` names the free-standing or wall version (information only).
- **Hair under hats** (`ItemModels/HairTuck.cs`): the 0.70 heads are one mesh of face, hair and beard, so hair is known by
  its place only. The client looks for the hat's **band**, the lowest height where the crown's wall is closed on 90 % of the
  way round within 17 cm of its middle, and draws every point of the head that lies outside the wall, seen from the middle,
  in to 4 mm inside it. Triangles across the wall are divided first. What the wall does not cover stays: the hair below the
  band, ears, beard, tails, and the face below the brows (4.5 cm above the tip of the nose), however low the hat is worn. The
  tucked points follow the head bone alone, like the hat, so it holds in every pose. Made once for each head and hat on the
  loading thread (3-17 ms) and dropped with the hat. On a character pack its hair meshes are treated the same way
  (`PackAvatar.TuckHair`, kept with the pack), and the hat sits on the pack's bare head: the part of the pack's `hatOffset`
  that only made room for hair is left out. The 0.70 hats and the heads under them are unchanged.
  In the .json, both optional: `"band"` (metres above `s_cap`, when the found one is wrong), `"tuck_hair": false`.
  `ItemModelCheck hats <folder>` lists every hat on every head it can meet with the hair that still comes through.
- **Light of a prop:** objects are drawn with one brightness for the whole scene, houses with the light baked into them
  (.COL). `World/BakedPropLight` gives our props the baked light of the surfaces around them, by direction, and follows the
  hour. So paint a prop like a wall or a plank in full daylight, without the shade of a street.
  `BakedPropLight.Apply(gameObject)` does the same for any other thing that stands still.
- **Sides:** as glTF says. A material shows its faces from the front only unless it is `doubleSided`. Put a lining on the
  same spot as reversed faces with `doubleSided` off; a thin sheet without a lining (a sail, a flag) needs it on. 0.70
  parts always show both sides.
- **Textures:** `textures/<id>.png` and one per colour, `<id>_c1.png` ... The colour number is `TexColor` for bodies,
  `CapColor` for hats and `S/Color` for ships (our hulls have 0-4; 0.70's have 0 plain, 1 black, 2 red, 3 yellow, and ours
  do not follow that: only NPC ships use them). A weapon has no such property: its colour is part of the id, 4900009 for
  colour 0, 4910009 for colour 1, up to 4940009 (`ItemModelIds.Model`); a weapon model itself takes 4900001-4909999. A colour
  without a picture is drawn undyed, with a log line.

## Fallback: missing or damaged models

Every model names the 0.70 model it stands in for: `fallback_070_model` in its .json. That is the one source. `ItemModelCheck
package` collects them in `fallbacks.json`, which lies beside the models, so the fallback is known even when a model's own
folder is gone. An id in neither place gets a plain model of its kind: sword 4000039, hat 4000192, starter clothes 3401001 /
3401002, training post 4000254, starter ship 2011001, plain cloth 2900000.

The fallback is drawn (hats and clothes undyed) when the folder, the .glb or a texture is missing, or when a file cannot be read or makes no
sense (a sabre 99 m long). The log then has one line per model:

```
[OpenVCO] item model 4989902 (4989902_test-broken-file): the file is cut off (6940 of 13880 bytes); drawn as the 0.70 model 4000192
```

A prop's fallback must be an actor object: `MODELTYPE 9` inis (4002032, 4002033) draw nothing on their own. The check
tool tests for it.

**Original clients.** The server keeps the real ids and sends the fallback to every client that does not say at login that
it draws our models (server repo, docs/models.md section 10). Its table, `data/game/item-models.json`, is a copy of
`fallbacks.json`. This client says so with the `OpenVCO.Client` and `OpenVCO.Protocol` libraries of that change, so after
merging it run the server repo's `tools/sync-unity.sh`; until then a server with the change sends this client fallbacks too.

## Loading and memory

Files are read and decoded on a worker thread. An actor or ship shows up only when all its parts are ready; a changed look
keeps the old one until then. Models, textures and materials are shared by all wearers. At a scene change, models that
nobody used in the new scene are released.

Measured in the editor at 1280 x 720 with 100 animated figures in view (`ItemCapture`, `crowd=100`, procedural test
models): 3.75 ms a frame with our coats, hats and sabres against 3.42 ms in their 0.70 fallbacks. Loading them cold and
building all 100 took 0.06 s, the longest frame 21 ms (0.70 fallbacks: 0.07 s and 37 ms). Test models are light: measure
again with finished ones.

Four bones and finer bodies, measured in a player on a busy machine (December 2026, `ItemCapture`, one plain camera, no scene):
- the 50 outfits with two and with four bones a vertex, 300 figures, 6 runs each in turn: 3.7 and 3.4 ms a frame, which is
  within the noise.
- 60 figures, 30 of them in 18 test bodies of 4,400 triangles with a 1024 x 1024 texture, 5 runs each: 2.1 ms, and 2.2 ms
  with all in the usual bodies. Loading cold took 0.39 s instead of 0.22 s, the longest frame 64 ms instead of 36 ms.
These two were measured before the textures were compressed.

14,000 triangles and 2048 x 2048, 60 figures in 12 such test bodies in Athens City, December 2026 (player, 960 x 540, RTX 5090, 600
frames): 2.2 ms a frame, the usual bodies 2.0 to 2.3 ms, no crowd 1.7 ms. The 12 pictures take 67 MB on the graphics card,
17 MB with "HD textures: No". Loading all 12 at once for the first time took 1.2 s with one frame of 670 ms; in later runs with one to
five new bodies at a time the longest frame was 32 ms. Not measured on a weak graphics card.

**Textures** are read as BC7 from `<id>.textures`, one file per model beside its .glb, with every colour and mip level
(`TexturePack`). `ItemModelCheck textures` makes them from the PNGs; they are not in git, and **a build stops while one is
missing or older than its PNG**. **A finished build has no PNGs:** after the build, `ItemModelsBuildGuard` takes them out of its
copy of the models, also those inside the .glb files (`TexturePack.Slim`; by hand `ItemModelCheck slim <folder>`, which refuses
the project). Bag pictures and the leather of gloves stay PNG. `package` puts each picture into the project once: a .glb whose picture
also lies in `textures/` names it there, and the hands and bare skin of a body go to `pictures/<key>.png` beside the models, which all
bodies share (`SharedPictures`). Bodies packaged before December 26, 2026 still hold their own copies. That makes the models 144 instead of 323 MB, 108 MB zipped.
A graphics card without BC7 gets the same files, decoded by the processor (`Bc7Decoder`, about 15 ms a model with all its
colours, off the main thread; `-nobc7` tries it). Every level has a checksum. A damaged or missing pack is logged with the
file's name and the 0.70 stand-in is drawn; if only a dye's picture is damaged, the model is drawn undyed. A folder under
development without a pack is read from its PNGs, uncompressed. BC7 takes a quarter of the memory: 1.4 instead of 5.6 MB for 1024 x 1024.
The pictures lose nothing one can see: the worst is at 39 dB, most outfits above 42 dB, and no texel changes between drawn and cut
out. All 142 packs are 135 MB, about 105 MB zipped.

**"HD textures: No"** leaves out the largest level of pictures over 512, so 2048 x 2048 is drawn at 1024 x 1024 and 1024 x 1024 at
512 x 512; smaller ones stay (`PngImage.Most`).
The switch works at once (`VcoAssets.ReloadTextures`). ItemCapture always takes full size, unless `-itemCaptureLow` is given.

60 figures, "finer" = 30 of them in the test bodies above, December 2026, 1280 x 720, a busy machine:

| ItemCapture, 5 runs | cold load, PNG | BC7 | longest frame, PNG | BC7 |
|---|---|---|---|---|
| usual bodies | 0.18 s | 0.12 s | 30 ms | 18 ms |
| finer | 0.30 s | 0.17 s | 43 ms | 21 ms |

| Athens Port, median of the runs' average frame | no crowd | usual | finer |
|---|---|---|---|
| RTX 5090, all options on, sun shadows | 3.0 ms | 3.8 ms | 3.8 ms |
| RTX 5090, lowest options, HD textures off | 2.1 ms | 3.1 ms | 3.1 ms |
| Intel integrated graphics, all options on | 6.3 ms | 8.4 ms | 8.8 ms |
| Intel integrated graphics, lowest options | 4.6 ms | 5.3 ms | 5.7 ms |

The pictures of the 56 models loaded then took 44 MB, and 25 MB with HD textures off. A simpler far version is not worth it at
these numbers. In the game, the bridge command `crowd 60 <body,body...>` puts such a crowd before the player, `fps` measures.

## Check a delivery

No Unity needed, only the .NET 9 SDK:

```
cd tools/ItemModelCheck && dotnet build -c Release
bin/Release/net9.0/ItemModelCheck.exe check <folder>
```

`<folder>` is one model or a whole delivery. Every rule prints pass, WARN, FAIL or skip; the exit code is 0 without a FAIL.
It finds the 0.70 install by itself (`--client <voyage>` otherwise) and compares the rig, the fists and the vertices of the
fallback with it; without an install those rules are skipped.

Pictures: ItemCapture takes our ids in its worn looks and in `ship:`, `seaship:` and `prop:` rows.

```
OpenVCO2007.exe -itemCapture <manifest.tsv> <out> -itemCaptureModels <delivery folder>
```

A worn look can be shown in any pose:

| Command line | itemcapture.txt | In a look | |
|---|---|---|---|
| `-itemCaptureClip walking0` | `clip=` | `Clip=` | the clip of the figure's .ani |
| `-itemCaptureTime 0.4` | `time=` | `Time=` | seconds after the clip's start, default 0; past its end it goes round |
| `-itemCaptureYaw 180` | `yaw=` | `Yaw=` | turn in degrees: 0 faces the camera, 180 is the back, default -28 |

```
coat<TAB>Name=coat;Photo=210001<TAB>m:3001001:BodyType:Face=3101001,Hair=0,BodyType=3490017,TexColor=0,Clip=walking0,Time=0.4,Yaw=180
```

A look's own value wins over the command line. The clip plays as in the game, stopped at exactly that time, without the
cross-fade from standing. The game picks clips by weapon: with `ActionSet=2` a player walks in `walking2`, so name that one.
An unknown clip fails: capture.tsv and the log list the clips there are, done.txt starts with `error` and the exit code
is 1. Every pose is a picture of its own; without a pose the pictures and their names are as before.

In capture.tsv, `ok-item-mesh-not-found` for a worn look means that the fallback was drawn. For ships and props look at the
log. `-itemCaptureCrowd N` adds the frame time measurement. In the editor, the same options are lines in
Temp/openvco-agent/itemcapture.txt (`manifest=`, `out=`, `models=`, `crowd=`).

## Sail cloths

A cloth is one picture, `textures/<id>.png`, and a .json; no .glb. Its layout is that of 0.70's European cloths: in the upper two
thirds 3 x 2 square cells, damage 0 to 5, in the lower third the same for triangular sails, whose upper left half stays empty.
Alpha is cut out. With `"variants": 3` there are two more pictures of the same cloth with the same holes: `_c1.png` with a badge, for
one sail of the ship, and `_c2.png` for the back of a triangular sail, the badge turned round. `ShipFactory` draws the plain cloth on every square and triangular sail of a ship, ours or 0.70's, junk hulls too. The
small ship of the world map, whose cloth is part of its hull picture, takes the 0.70 stand-in, and so does an original client.

```
ItemModelCheck sail <sail_x.png> <id> <0.70 cloth> <out>
```

makes the folder from a delivered picture and its .json, and checks it: whole at damage 0, less cloth in every state after it,
nothing in the empty halves. `package` takes it from there. Numbers given out: 2990001 East India Company (stand-in 2900000),
2990002 Astrolabe Society (2910006), 2990003 Black Pennant (2910004).

## Company ships

The ships of the three companies. Nothing of this is 0.70's; hulls 2011xxx and the parts not named here are. The server marks
such a ship with `S/Company` = company x 10 + grade (1 East India, 2 Astrolabe, 3 Black Pennant; grades 1 to 5);
`ItemModels/CompanyShips.cs` holds the rest.

- **Hulls:** 2019021-2019025 East India, 2019031-2019035 Astrolabe, 2019041-2019045 Black Pennant, last digit = grade. All 15
  are ours and in the client. When one cannot be read, the 0.70 hull that `fallbacks.json` names is drawn.
- **Cloth:** the painted sheets are weathered by `tools/company-art/age_sails.py`: duller colours, folds, creases and bleaching. Its
  colours are ours, set against the approved pictures and the companies' coats.
- **Badge:** on one sail of a ship only: the largest square sail of the main mast, else the largest square one, else the largest
  triangular one. A hull of ours may name another in its .json: `"emblem_sail": "sf401"` (its corner labels, without `_1`). It is a
  sail with corner labels, never a modelled one. A modelled (gaff) sail wears the same cloth, on the East India ships its field
  without the side stripes, and the same six states of damage; it does not billow. The sail with the badge has a face for each side, so the badge reads right from both.
- **Figurehead:** 2980001 sea lion, 2980002 lady with the astrolabe, 2980003 hound. The origin is on the stem, the figure looks to -Z of the
  .glb. On a 0.70 hull the table in `CompanyShips.cs` gives height, offset from the hull's label `statuary` and tilt; a hull without a
  row shows the fitted 0.70 figurehead. A hull of ours places it with an empty `statuary` (place, turn, size: the only empty whose scale counts); without that empty
  the figurehead is part of the hull's own mesh. The fitted 0.70 one is never drawn on it.
- **Flags:** `ShipFactory.CompanyFlag`: at a squat label group (a stern) the flag with the company's emblem, at a long one a pennant
  with a swallow tail; pictures from `tools/company-art/make_flags.py` (ours). A hull of ours sets their size by its flag labels.
- **Camera:** 0.70's vidicon.ini knows no hull of ours. Such a ship is seen as the 0.70 hull she stands in for, but never nearer than 1.1
  and by default 1.7 times her own length (`WorldController.ConfigureCamera`, ours). The ports have places up to 100 m and one above.
- **Window:** `UI/Panels/CompanyShipPanel.cs`, opened by the shipwright of a head hall; its pictures come from
  `tools/company-art/make_art.py` (ours; the badges are the companies' emblems, CC-BY-SA-4.0).

## Outside doors

The door of a hall or place in its town is a wall prop, 4990021 to 4990031 so far; on the server rooms.json names it as the `Door`'s
`Model`. The 3D side delivers it as `<room>/door/door-<name>.glb` with its front to +Z and blocking boxes as nodes.
`ItemModelCheck doors <delivery> <out>` turns it round, takes the boxes out (they are noted in the .json as `door.solid`) and gives it its
number from the list in `Doors.cs`; `package <out> <ItemModels> --only <ids>` takes it from there. A door may have a texture of 1024
and reach 0.35 m into the ground, other wall props may not. A door in a rock face (the Pay House's) brings its rock along: `door.set_into` (from the
delivery's `size_m.behind_wall`, at most 1.2 m) says how far that runs into the slope behind z = 0, and its texture may be 2048 x 1024. The client turns a door by the placement message alone, so the server sends rooms.json's `Orient` there.

## Rooms

Halls and dungeons of our own, ids 1990001 to 1998999 (1998900 and above are tests and never ship). A room is a folder with
`places.json`, the shell and its new pieces as .glb, `<name>.json` (licence, provenance) and `LICENSE.txt`. The fields are
described in the 3D side's PLACES-FORMAT.md; what the server does with a room is in its docs/models.md, section 11.

- **Folders:** `Assets/StreamingAssets/Rooms/<name>/` for a release. For a room being made: `RoomsPath` in openvco.json (one or
  more folders separated by `;`, searched first) or `-rooms <folder>` for one run; the folder holds one folder a room.
- **Loading** (`Runtime/Rooms/`): `SceneBuilder` hands these scene numbers to `RoomView`. `RoomModel` reads the files and cuts the
  0.70 pieces a room names out of the player's own install, `RoomLighting` works out the light per corner, both beside the
  game; the loading picture stays until everything stands. A piece that cannot be read is left out with a log line.
- **Light:** everything is in the vertex colours: `ambient`, the lamps whose state says they burn (stopped by walls), and
  windows by the hour. When a lamp's state or the daylight changes, new colours fade in. Characters take the room's mean
  light. There is no sky, sun shadow or weather in a room.
- **Open sky and hour:** `look` / `sky` shows the sky and lights what `camera` leaves open above; `look` / `hour` fixes the hour, and
  `look` / `states` changes hour and `ambient` with a state.
- **Panes:** `glow` under `materials` makes a material bright by itself, with or without a 0.70 `texture`; `daylight` lets it fade
  to 15 % at night. The emission inside a .glb is not read.
- **Stains:** a material with glTF `alphaMode` BLEND is laid softly over the wall behind it (rooms and camps only).
- **Withdrawn 0.70 piece:** `map-board`; its papers are letters of the 1930s-40s with party letterhead and eagle stamps.
- **Ways out** are a low glow on the door sill (`RoomSill`), not the 0.70 gate with its anchor.
- **States:** the server's table `Room_States` says which pieces, lamps and sounds are there. A click on a piece (or on the ring
  on the ground, when a trigger has no piece) sends `/room use <trigger>`; the server walks there and decides.
- **Map:** drawn from the room's ground when it loads; its name is `title`.
- **Room missing or damaged on this client:** a message names the launcher's repair, and `/room out` asks the server to put the
  player outside the door. Rooms stay shut to him until his next login.

```
ItemModelCheck room <folder> [--view <dir>] [--out <file.room>]   check, draw it without the game, write the server's file
ItemModelCheck roompictures <list.csv> <folder of rooms>...       measure how finely the pictures are laid out, and which are halved
ItemModelCheck roompackage <folder> <Rooms>                       check and copy what the game needs, nothing else
ItemModelCheck roomcompare <Rooms> <folder of rooms>...           packaged rooms against the delivery: the same but for the halved pictures
ItemModelCheck testroom <dir>                                     a plain grey hall, dungeon and open court for tests
```

**Camps** are groups of our own things on a 0.70 map (tents, fire, banner, chest): the same folder with `camp.json` instead of
`places.json`, `kind` "camp", numbers 1997001-1997999 (tests from 1997900), under the same `Rooms` folders. `RoomModel` puts them on
the map, every height counted from the walk patch; `CampView` builds them with the scene, before the loading picture goes, and
shows a camp only when the server names it in `Room_States` (rows `<camp>` and `<camp>/<state>`). The pieces take the baked light of
their place (`BakedPropLight`), `CampFire` draws flames and smoke at `fire` lights (less smoke with fewer weather effects), and
clicks send `/room use <camp>/<trigger>`. A camp that cannot be read is left out with a log line, and `/room nocamps` asks the server
not to let the unseen tents stand in the way. The camera does not stop at them. `ItemModelCheck testcamps <dir>` writes three grey
ones; `room` and `roompackage` take camps too and need the 0.70 install for them (`--client`). Server: its docs/models.md section 12.
Small low bushes and grass are cleared within 4 m of a camp's things.

**Pictures** lie once for all rooms and camps in `Rooms/pictures/<key>.png`, named by what the artist's picture holds
(`SharedPictures`); a .glb names them `pictures/<key>.png`. As with the models, each needs its BC7 pack beside it
(`<key>.textures`, not in git; `ItemModelCheck textures <Rooms>` makes it), a build stops without it, and a finished build has the
packs only. A picture leaves the graphics card when no room or camp on the screen uses it any more. To release some at half size,
`tools/ItemModelCheck/room-pictures.csv` lists all: 256 pixels a metre or more on a side over 512 is halved, unless one walks on
it (1 m² of ground or more) or `reason` starts with "by hand", which a new measuring keeps. Writing, badges and
what is looked at closely stay at full size. After new rooms: `roompictures`, look at the halved ones, build the tool, `roompackage`,
`roomcompare`.

**In the game now:** `eic-london` (1990001, the East India House), `astrolabe-lisbon` (1990002, the Astrolabe Society's house) and
`blackpennant-genoa` (1990003, the House of the Black Pennant). The server's `data/game/rooms` has no door to any of them yet.

The pictures of `--view` may show 0.70 furniture: never deliver or commit them. The Unity build stops when
`StreamingAssets/Rooms` holds a test room, a file the game does not read, or a room without licence and provenance.

## Pictures we cover

Some 0.70 pictures show papers or signs we don't want in the game. The client replaces them in memory
(`Rendering/BoardPapers.cs`), always and without a setting, with the original and with the HD textures. The player's
files are not changed.

| 0.70 picture (`TEXTURES/`) | Where | Why | Ours (`StreamingAssets/OpenVCO/`) |
|---|---|---|---|
| `scene/603/001/qingbfao8.bmp` | notice boards of the Seward map (1603001) | letters of the National Socialist party, eagle stamps | `board-papers.png` |
| `scene/701`, `702`, `703/000045.bmp` | plank walls of the guild colonies (1702003, 1703003) | a form with an eagle stamp and two sheets like it | `wall-papers.png` |
| `object/ztgao.tga` | the notice board models 4002546 and 4002547; the client shows them nowhere yet | the same three sheets, and a modern English verse on the planks | `notice-papers.png` |
| `prop/200213.tga` | flag icon in the series 200201 to 200214; no article uses it | the rising-sun war flag | `icon-200213.png` |

- **Original:** the boards, planks, carving, snow and the old maps on them, from the player's own install.
- **Ours:** the sea chart, handwriting, harbour sketch, building plan, town map, lists and nails.
  `tools/BoardPapers/make_papers.py` draws them and stops if any part of the old papers would stay visible. The writing
  says nothing: no letterhead, no stamp, no readable word. `make_flag.py` draws the icon, a plain flag with an anchor
  that belongs to no country.

If our picture is missing, a board is plain brown wood and the icon plain cloth, never the original. The board
(`map-board`) and other 0.70 pieces with modern writing or signs are not in the list of furniture for our rooms
(`Rooms/GamePieces.cs`).

## Add a model

1. `ItemModelCheck check <delivery folder>` shows no FAIL. Look at its pictures, both sexes and every colour.
2. `ItemModelCheck package <delivery folder> Assets/StreamingAssets/ItemModels` copies the models that pass and updates
   `fallbacks.json`. `--only weapon,ship,prop,carried` takes these kinds and leaves the rest of the delivery out. Only
   the files the game reads are copied. Never copy a model folder by hand: its `preview/` pictures show the 0.70 reference
   figure and must not go into git or a release. `ItemModelCheck packaged <ItemModels>` and the player build fail when
   anything else lies in the folder: a preview, a `.blend`, a log, a test model.
3. Copy `fallbacks.json` to the server's `data/game/item-models.json`.
4. Give the id to the item, ship or NPC in the server data: articles in `item-looks.json`, NPC ships in `ship-looks.json`,
   notice boards in `BountyBoards.ModelOf` (server docs/models.md section 10).
5. Look at it in the game, then commit the folder, `fallbacks.json` and the `.meta` files (git ignores the `.textures`).

**Before every build**, on the machine that builds: `ItemModelCheck textures Assets/StreamingAssets/ItemModels`. It writes only what
is new or changed; all 142 models take about 8 minutes, an unchanged folder a second.

**In the game now:** the 21 weapons, 20 hats and 25 outfits (a man's and a woman's model each), 28 ships (15 of them the companies'), 12 notice boards
(6 free-standing, 6 for walls) and 6 parasols. Packaged as well, but worn by no article yet: the companies' outfits for ranks
1 to 6, 3490051-3490086 (East India 051-056 and 069-074, Astrolabe 057-062 and 075-080, Black Pennant 063-068 and 081-086).
The Clerk's and the Writer's Coat have three dyes, the others one colour. With them the Factor's Hat 4950024 / 4950524 for the
East India ranks 4 to 6. Their small known flaws are in the changelog of the delivery. Known small flaws of the outfits, for the next delivery: a dark spot at the back
centre of the skirt at one moment of the walk (3490001, 007, 011, 015, 017, 035, 037, 041), a slit at the collar when seated
(3490024, 026), a plain grey lining in the women's wide sleeves when seated.

**Icons.** `tools/item-icons/item_icons.py` renders a 32 x 32 bag picture of every packaged weapon, hat and outfit that an article of the
server's `data/game/item-looks.json` wears, one for each colour variant and one for each sex's cut, into `ItemModels/icons/`
(Blender on the processor, on a ground of our own; no 0.70 picture is read). `icons/icons.json` names them: article -> picture,
or [man's, woman's]. `OwnItemIcons` shows them in the bag, the shop, the tooltip and the Codex; an article without one keeps its
0.70 `Photo`, and so does the original client, which never sees ours. Run it again after packaging a model or changing the
looks. The package check accepts only pictures that `icons.json` names for a model in the folder.
Two articles without a model show a drawing of ours as well, because 0.70 has no fitting picture: the squid and the yellow
stone golem's fragments. `tools/item-icons/draw_icons.py` builds them from numbers; their files begin with `drawn_`.

## Test models

`ItemModelCheck testmodels <folder>` writes procedural models, one of each kind, and five damaged ones, among them a coat with five bones a vertex, which `check` must refuse. They exist only
where that command puts them. Use a folder outside the project with `ItemModelsPath` or `-itemmodels`.
