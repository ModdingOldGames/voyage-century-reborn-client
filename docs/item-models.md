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
| props (notice boards and the like) | 4990001-4994999 | `props/<id>_<slug>/` |
| carried by NPCs for looks (parasols) | 4995001-4995999, colours 1 and 2 at 4996001 and 4997001 | `<id>_<slug>/` |
| bodies | 3490001-3499999, odd = male, even = female | `<id>_<slug>/` |
| ships | 2019001-2019999 | `ships/<id>_<slug>/` |

No 0.70 or BBO file has a number in these ranges. The number alone decides where the client looks: an id of ours is never
looked up in the 0.70 install, and every other id never in our folders. The last hundred of thousands 4949, 4989, 4994, 4995,
3499 and 2019 (4949900-4949999 ...) belongs to the test models and can never be released.

## Folders

- **Released models: `Assets/StreamingAssets/ItemModels/`**, with `LICENSE.txt`, `CHANGELOG.md` and `fallbacks.json`. Only
  `.glb`, `.png` and `.json` belong in a model folder; the `.blend` and the previews stay in the delivery. Every player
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
  models, on the article as `WearModel` and `WearModelF`.
- **Body:** skinned to the 26 joints of the player rig. Joints are matched by name, in any order; the two strongest
  influences count. The hands' material needs `hand` or `skin` in its name, so that a dye leaves it alone.
  **Hands** (`"hands": {"kind": "bare" | "glove" | "armour", "material": "hand_skin", "graft_070": true, "glove_texture": null}`):
  with `graft_070` the game leaves out the objects of that material and draws the hands of the player's own 0.70 starter body
  (3401001, 3401002) instead, cut out while loading (`HandGraft`), so they match the face, the grip and every other outfit. The
  sleeve must reach past the wrist joint (102 % of the forearm; aim at 105 %) and be wider than the 0.70 wrist (4.8 cm from the
  forearm's axis on the man, 3.3 cm on the woman). `glove_texture` is our own 64 x 64 leather in textures/, `_c1` ... for the
  dyes; it gets the light and shade of the 0.70 hand in memory. Our own hands stay in the file: they are drawn when the install
  has no starter body, and always for armour gauntlets.
- **Ship:** hull, masts (`2211KNN`) and yards (`<mast>_reyNN_MM`) as nodes standing in place; `<id>f.glb` is the foam band,
  `<id>m.glb` the oar bank with its strokes as animations `walking0`, `turning0_r`, `turning0_l` and optionally
  `running0`. Sails come from the corner labels, or, for shapes those cannot describe, from meshes whose node name starts
  with `sail`, their UVs in the top left cell of the 3 x 2 damage sheet. `ShipSize` is read from the .json. The buff
  glows, the quest ring and the figurehead effects follow the fallback ship's ini. Bow spray, the marks of incoming shots
  and fires on deck follow the modelled hull itself, and a broadside of fewer shells than gun ports is spread along the
  whole side. On the world map the ship shows as the small ship of its fallback.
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
3401002, training post 4000254, starter ship 2011001.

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
5. Look at it in the game, then commit the folder, `fallbacks.json` and the `.meta` files.

**In the game now:** the 21 weapons, 20 hats and 25 outfits (a man's and a woman's model each), 13 ships, 12 notice boards
(6 free-standing, 6 for walls) and 6 parasols. Known small flaws of the outfits, for the next delivery: a dark spot at the back
centre of the skirt at one moment of the walk (3490001, 007, 011, 015, 017, 035, 037, 041), a slit at the collar when seated
(3490024, 026), a plain grey lining in the women's wide sleeves when seated.

**Icons.** `tools/item-icons/item_icons.py` renders a 32 x 32 bag picture of every packaged weapon, hat and outfit that an article of the
server's `data/game/item-looks.json` wears, one for each colour variant and one for each sex's cut, into `ItemModels/icons/`
(Blender on the processor, on a ground of our own; no 0.70 picture is read). `icons/icons.json` names them: article -> picture,
or [man's, woman's]. `OwnItemIcons` shows them in the bag, the shop, the tooltip and the Codex; an article without one keeps its
0.70 `Photo`, and so does the original client, which never sees ours. Run it again after packaging a model or changing the
looks. The package check accepts only pictures that `icons.json` names for a model in the folder.

## Test models

`ItemModelCheck testmodels <folder>` writes procedural models, one of each kind, and four damaged ones. They exist only
where that command puts them. Use a folder outside the project with `ItemModelsPath` or `-itemmodels`.
