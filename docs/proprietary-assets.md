# Proprietary assets: what the client reads, and from where

This is the manifest for the installer, which extracts the game assets from the user's own installs. It lists
every non-free asset the client (OpenVCO2007Client) reads at runtime or in its editor and build tooling. It also lists
what is ours or licensed, and what must stay out of git and out of release builds.

Rule (AGENTS.md): no original VCO or BBO asset goes into git. The client reads the 0.70 install in place. It reads a
BBO 1.9 install only for something 0.70 lacks, and every such file is listed in section B.

Inventory taken 2026-12-11 by reading the code (`Assets/OpenVCO/Runtime`, `Assets/OpenVCO/Editor`, the
`OpenVCO.Formats` / `OpenVCO.Bots` sources in vco-server-emulator `src/`) and the working tree.

## A. Voyage Century Online 0.70 install (required)

The user points `ClientPath` in `openvco.json` (persistentDataPath) at the install's `voyage` folder, or at its
parent. The first-run setup (`Game/FirstRunSetup.cs`, `ClientConfig.FindInstalls`) searches the usual folders.
Nothing is copied: `OpenVCO.Formats.ResourceLocator` resolves paths under `voyage/resource/`, case-insensitively.
`ClientVersion.Detect` tells 0.70 (`resource/animation_new` or `DLL/VoyCli.dll` / `DLL/UIEdit.dll`) from beta 1.21.
Beta 1.21 still works but is not the target.

The bundled server (`Server/` next to the player, see D) reads the same install through its own `ClientPath`
(`config/emulator.json`, default `../voyage`). It uses scene inis, walk patches and the namelist. Without the install,
scene travel and emotes are limited.

Validity check (`ClientConfig.ClientLooksValid`): `resource/` exists, plus `resource/ini/window/control.ini` and
`resource/MODELS/`.

### voyage/ (top folder)

| Path | Used for | Req. |
| --- | --- | --- |
| `system_set.ini` | Default mouse roles `[con]`, `[game] OldAction` (choice of action set), Control Panel defaults. Read only, never written | optional (built-in defaults) |
| `Core.INI` | Colour map for weather (`World/Sky/WeatherProfile.cs`) | optional |
| `WebLink.ini` | Web-link command buttons (`UI/Panels/CommandFunctions.cs`) | optional |
| `DLL/Techniques/*.sha` | Shader technique library: blend and alpha states of materials (`Rendering/ShaMaterials.cs`) | optional (simpler materials) |
| `DLL/VoyCli.dll`, `DLL/UIEdit.dll` | Version detection only (existence check, never loaded) | optional |

Not read: `Core.exe`, `login.ini`, `Login_set.INI` (only the 0.70 behaviour is copied; the file is never read or
written), `BugReport.*`, `webapp.she`, `program/`, `ActEditor/`, logs and dumps. The installer can skip them.

### voyage/resource/ (about 4.5 GB in total)

| Path (pattern) | Used for | Req. |
| --- | --- | --- |
| `MODELS/**/*.GM`, `*.COL`, `walk_patch.GM` (1.9 GB) | Scenes, actors, ships, effects, seagulls, the login ship `object/ship/login/2011000.GM`, the move marker `goto.GM`; light/colour `.COL`; walk patches for ground height and for navigation (bots, Auto Navigate, Find NPC) | required |
| `MODELS/**/*.tx`, `TEXTURES/**/*.tx` (2.4 GB) | Every texture: scene, actor, ship (sails, flags, rigging `vant.tga`/`sail_rope.tga`), sea (`WEATHER/SEA/BUMP_G2MX`, `PENA`), sky (`WEATHER/SKIES`), weather, particles, grass, UI sheets (`TEXTURES/interface/**`: icons, skill items, map, cursors, buff icons `interface/state`) | required |
| `TEXTURES/scene/603/001/qingbfao8.bmp.tx` | The notice board of Seward. Its papers are covered in memory by our own `StreamingAssets/OpenVCO/board-papers.png` (docs/item-models.md, "Pictures we cover") | optional |
| `TEXTURES/scene/701`, `702`, `703/000045.bmp.tx`, `TEXTURES/object/ztgao.tga.tx` | Plank walls of the guild colonies and a notice board. Their papers are covered in memory by our own `StreamingAssets/OpenVCO/wall-papers.png` and `notice-papers.png` (same section) | optional |
| `TEXTURES/prop/200213.tga.tx` | A flag icon no article uses. Never shown: our own `StreamingAssets/OpenVCO/icon-200213.png` takes its place (same section) | optional |
| `animation/*.an`, `*.ani`, `*.BON` (56 MB) | Skeletons and actions of every actor | required |
| `animation_new/` (6 MB, 0.70 only) | Second action set for the main characters, when `OldAction = 0` | optional |
| `motive/*.tsx` (1.3 MB) | Animated texture/UV tracks (sea map, effects, the move marker) | required |
| `PATH/*.path`, `*.pathx` (1.6 MB) | Coarse walk grids, a navigation fallback (`OpenVCO.Formats.Navigation.NavGrid`) | optional |
| `sound/**` (95 MB, `.wav`, `.ogg`) | Sound effects, ambience, music (login `1025_1.ogg`, peace and battle music per scene) | optional (silent without) |
| `ini/**` (23 MB) | Data and layout: `ini/window/*.ini` (control.ini, interface_main.ini, draw.ini, Drug.ini, AutoRecover.ini, Action.ini, MOUSE.INI, MouseShape.ini, switchscene.ini, systeminfo.ini, viewsound.ini, suspend/data/*, map/<scene>.ini ...), `ini/scenes/*.ini`, `ini/objects/*.ini`, `ini/sound/soundconfig.ini` and `soundlist.ini`, weather.ini, fog.ini, SunFlares.ini, vidicon.ini, lights.ini, particles.ini, blade.ini, grass.ini, rigging.ini, animals.ini, ActGroup.ini, CannonEffect.ini, ShellEffect.ini, SpecialEffect.ini, specialeffectres.ini, fonts.ini, sound.ini | required |
| `UI/**` (2.7 MB) | Dialog layouts `UI/dlgload.xml`, `UI/main/**/*.xml`, `UI/type/*.xml`, `UI/draw/*.ini`; text tables `UI/lang/china/mapped/*.idres` (ui.idres, TextList.idres, namelist.idres, NewTask.idres), `Language.ini` | required |
| `ui_template/lang/china/mapped/` (184 KB) | Fallback for the text tables | optional |
| `folderinfo.dat` | Not read by the client (`OpenVCO.Formats.Misc.FolderInfo` can parse it, but no code uses it) | not needed |

### Pirate battlefield entrances

The high-seas marker reads the 0.70 resources for `ini/objects/6011999.ini`. The two ships in `MODELS/object/6011099.gm` use the separate roll tracks from `motive/6011099.tsx` and the hull, flag and sail textures in `TEXTURES/object`, `flags/2900001` and `sails/0`. The hidden `6011099_1.gm` provides the four smoke positions for the `gongfire` entries in `ini/particles.ini`. The alternating smoke timing is an estimate.

These meshes, textures and motion data match the BBO reference files byte for byte. No BBO installation is needed. The client recognizes the battlefield doors sent by the RC5 server and keeps the original door IDs for clicks. Port and offshore markers keep their original art. If the paired model or its motion data is unavailable, the entrance uses the blue anchor.

### Derived from the 0.70 install, kept outside git

| What | Where | Note |
| --- | --- | --- |
| HD texture overrides (`.dds`/`.png` upscales of the `.tx`, `hd-manifest.tsv`) | `HdTexturePath`, default `VCO/OpenVCO-HD`, made by the night job `VCO/hd-pipeline` | Derived from proprietary textures: never in git, never in a release. The installer can import a separately supplied unpacked pack locally. The client falls back to the original `.tx` when the folder is missing |
| Font bitmaps | Rasterised at run time from the Windows SimSun font (GDI, `UI/VcoFonts.cs`) into the `.fontsettings` templates | Nothing is stored. SimSun is the user's own system font |
| Handbook pictures (item bag-cell crops and worn renders, ship and creature renders, WebP, plus `images.js`) | Made at release time by the release player's item capture (`Game/ItemCapture.cs`, `-itemCapture`) and `Wiki/capture/package.py` in the release checkout, into the build output (`<output>/capture`, `<output>/site/items`) | **In-game screenshots** of the client drawing the user's own 0.70 install. Allowed on the handbook (GitHub Pages) by the user's decision of 2026-12-17: a screenshot distributes no asset file. Never committed to a source branch; the release deploys them with the rest of `site` to Pages. The icon, texture and model files themselves are never published |

## B. Bounty Bay Online 1.9 client (only where 0.70 lacks something)

BBO 1.9 is Snail's later commercial client on the same engine (vco-server-emulator `docs/bbo-1.9.md`). It is a
reference renderer for screenshots and a source only for files the 0.70 install does not have. Install used in
development: `<workspace>/BBO-client`.

Since 2026-12-13 the client reads BBO files only through `ClientConfig.BboPath` (`openvco.json`, default
`VCO/Bounty Bay Online(ENG)/voyage`, an install with loose `RESOURCE/` files, not the packed `BBO-client` copy) and
`VcoUiSprites.BboSub`, for the files in the table below. Without the install those extras are left out. Before that, no
client code read a BBO file. BBO is cited only in comments, as the behaviour reference (ActorFactory weapon placement,
LootPanel, Client070Panels, DestinationAnchor, the `ChatBackground` default). The server's `AcceptBbo19` switch is
protocol only. `tools/OpenVCO.ContentGen/Generator.Bbo070.cs` in the server repo reads BBO data at development time to
produce derived facts. Those are facts, not assets, and are not shipped as BBO files.

One line per BBO file the client reads: path in the BBO install, why 0.70 lacks it, what uses it.

| BBO file | Why 0.70 lacks it | Used for (code) |
| --- | --- | --- |
| `RESOURCE/TEXTURES/interface/dlgPet.tga.tx` | 0.70 has different pet pages and no combined roster art | Optional preview backdrop and attribute, condition and empty equipment icons in `UI/Panels/PetPanels070.cs`. All controls work with the 0.70 install alone. |
| `RESOURCE/TEXTURES/interface/part9.tga.tx` (only the rect 370,395-442,419: draws `bigmapmypos_normal/_into/_down`) | BBO added `btn_bigmapmypos` ("my position", a ship icon) to `DlgBigMap.xml` wndOperate at 48,107; the 0.70 part9 is empty there | The big maps' "my position" button (`UI/Panels/BigMapArt.cs` `AddMyPosition`, used by `SceneMapPanel` and `WorldMapPanel`) |

## C. Third-party and generated assets (ours or licensed)

| Asset | Where | Status |
| --- | --- | --- |
| Client code, shaders (`Assets/OpenVCO/Runtime/Shaders/*`), editor tools | git | Ours, GPL-3.0 |
| `Assets/Plugins/OpenVCO/OpenVCO.{Formats,Client,Protocol,Bots}.dll` | git | Ours, built from vco-server-emulator `src/`. They hold no game data |
| `VcoFonts/{Dialog,ST12,ST16}.fontsettings` | git | Empty Unity font templates (no glyph data), ours |
| `Assets/Settings/*` | git | Unity URP project template settings (the template's `TutorialInfo/` and `Readme.asset` were dropped) |
| `Assets/OpenVCO/Resources/OpenVCO/Weapons/cock-pistol.wav`, `cock-musket.wav` | git | Ours, GPL-3.0. Made in code by `tools/weapon-sounds/make_sounds.py` from noise and computed resonances: no recording, nothing of 0.70 in them |
| Unity packages (URP, Input System, glTFast, Newtonsoft JSON, ...) | `Packages/manifest.json`, fetched by Unity | Unity / package licences |
| Character packs (alternative player models) | Not in this repository. Loaded at run time from `<game>/Models/<pack>/` or `CharacterPacksPath` (`model.json`, `Base.glb`, `Outfits/`, `SkinMasks/`, `DressedSkin.*`; `Rendering/CharacterPacks.cs`) | **Not original VCO and not part of this project.** A pack's body comes from a third party (its author's terms apply). Its `Outfits/*.bytes` (FIT1/EXP1) are fits of the **stock 0.70 outfit meshes** and its `SkinMasks` are painted texels of **0.70 outfit textures**, so a pack also contains data derived from 0.70. Packs are separate downloads, outside git, never in the player. FIT1 headers carry the sha256 of the stock model each fit came from, and the loader skips fits that do not match the installed data |
| Audit models (`Assets/OpenVCO/Resources/AuditModels/`) | Not in this repository (git-ignored) | Local development copies of character packs for an audit tool that is not published. Must never be committed or shipped |
| Server game data (`data/game/*.json`, `research/`, `research-070/`, `fan/`; `generated/` is rebuilt locally) | vco-server-emulator git (`generated/` is not in git: `tools/build-content.ps1` / `.sh` rebuilds it from the user's own 0.70 install), copied into `Server/data` by the build | Hand-made **facts** (ids, positions, numbers, links) and fan/web research. The `generated/` set is extracted from the user's install at build time. No asset bytes (`docs/content-sources.md`) |

## D. What is committed, and what the build bundles

**Committed in git (client):** no original or BBO asset. The only binary images are `Assets/OpenVCO/Branding/Resources/reborn-logo.png` (the project logo) and `Assets/OpenVCO/Resources/MarketCoins.png` (an AI-generated coin icon made from a text prompt, not from game art). `.gitignore` ignores
`Assets/StreamingAssets/ClientData/`, `Assets/Resources/` and `Assets/OpenVCO/Resources/AuditModels/`.

**What the build steps put into `Builds/`:**

- `OpenVCOBuild.BuildWindows()` (menu "Build Windows Player") moves `Resources/AuditModels` (if a local copy exists) out
  of `Assets/` while it builds, so the player gets **no** audit models. Use this for releases.
- `BuildWindowsWithAuditModels()`, `BuildWindowsTo(path)` and the unity CLI's built-in build do **not** move them.
  Everything under `Resources/` then goes into `OpenVCO2007_Data/resources.assets(.resS)`. **No build that contains
  character packs or audit models may be distributed.** For a release, use `Installer/build.ps1` and check that
  `resources.assets` is only a few MB.
- `IncludeAuditLauncher` (PostProcessBuild) copies an audit launcher next to the player only when one exists in the
  checkout (none is published).
- `OpenVCOServerBundle` (PostProcessBuild) copies the server publish output (exe, `config/`, `data/`) into
  `Server/`. It skips `accounts.json`, `guilds.json` and `population.json`, and `.pdb`/`.xml`/`.old`/`.log`
  files. It bundles no original client asset. Runtime state already in the target (`data/backup-*`, accounts, logs)
  stays there. Release builds bypass this development postprocessor. The release script packages tracked inputs and the local generator.
- `TrailsBuildGuard` stops every build whose `StreamingAssets/Trails` does not hold exactly the map files of the rooms the
  server lists (`Assets/OpenVCO/Editor/trail-rooms.txt`, written by the server's `tools/sync-unity.sh`). The map files are
  our own data and may be in a release, but they are not in git: copy the finished folder, or make them with the
  server's `tools/OpenVCO.Trails`.
- Never bundled: the 0.70 install, OpenVCO-HD, the character packs, BBO files.

## Release installer

The [setup guide](setup.md) describes the two folder prompts. The importer copies data extensions under resource plus optional root INI files and DLL/Techniques/*.sha. It never needs a BBO installation, an original executable or a client DLL. If an unpacked HD folder is supplied it imports hd-manifest.tsv and PNG/DDS overrides under resource. The beta-only directory stays out. The shipped generator then provides server tables from the local 0.70 files. Custom packs are always separate. See [the release checklist](releasing.md).
