# Release checklist

The client checkout owns [the installer](../Installer) and [the handbook](../Wiki). The file [server-revision.txt](../Installer/server-revision.txt) pins the matching server commit. The build always regenerates world data, then loads the server's merged rules and quest book. Only a public table projection and in-game screenshots go to Pages (see [Handbook pictures](#handbook-pictures)). Original files, dialogue text, credentials, raw generated tables and saves stay on the build machine.

## Repeat a build locally

Use a separate, clean client checkout outside any user profile (for example `C:\Builds\Client`). Unity Burst can embed the macOS plug-in build directory. The packager rejects home paths including escaped Windows paths. Unity projects that are already open in another editor session are locked. Clone the [server](https://github.com/ModdingOldGames/vco-server-emulator) beside the client under the folder name vco-server-emulator. Check out the exact pinned revision. For new releases, review the server changes first and update the pin to the full 40-character commit. The server commit must be available to Actions before the client tag is built.

Install Unity 6000.4.3f1 with Windows, Linux and Mac standalone Mono build support and activate it for the build account. Use Windows x64, PowerShell 7.4+, .NET 9 SDK/runtime, Inno Setup 6, Git and Python 3.10+ with Pillow (`pip install pillow`, for the handbook's item pictures). Use a private, licensed English 0.70 installation with the same casing as the original. It is read locally to generate the wiki. Do not copy it into either checkout. No HD pack is needed to build. The first build fetches [Real-ESRGAN v0.2.5.0](https://github.com/xinntao/Real-ESRGAN/releases/tag/v0.2.5.0) into the output vendor cache. [upscaler.py](../Installer/upscaler.py) checks the SHA-256 for each platform and includes the runtime and x4plus model. The release includes [third-party notices](../Installer/HD-NOTICES.txt). Use a fast NTFS volume with at least 40 GB of working space for temporary data, Unity caches and build output. Leave additional system drive space for the page file, especially when building the universal macOS player.

Run in PowerShell from the client root, using an output path that does not exist yet

```powershell
$env:VCO_CLIENT_PATH = 'C:\Games\Voyage Century Online 0.70\voyage'
$env:UNITY_EDITOR = 'C:\Program Files\Unity\Hub\Editor\6000.4.3f1\Editor\Unity.exe'
$env:ISCC = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
./Installer/build.ps1 -Version 0.1.0-rc1 -Output C:\Builds\Reborn-rc1
```

For just the handbook, use the same command with `-WikiOnly` and a fresh output folder; add `-CapturePlayer <a release OpenVCO2007.exe>` for its item pictures. Open site/index.html locally. The tables work without a web server. Compare several quest rewards, monster HP and ship ticks to the server. Export calls GameData.Load, QuestBook.For, ShipCatalog.Load, SkillRules.SailingTick and the level curves. If a new source field is added, expose it explicitly in [Export/Program.cs](../Wiki/Export/Program.cs). Do not hand-edit data.js.

## Verify the outputs

- **dist** must hold one Windows setup EXE, Linux x64 and macOS Intel and Apple silicon tar archives, plus SHA256SUMS. The Mac app is universal with separate native setup and server binaries in the respective archives. The Unix setup scripts and binaries must retain executable bits.
- **site** must hold the static HTML, CSS, JS, logo, generated data.js and images.js, and the item pictures in `items/`, with the correct release version and server SHA. The site has no dependency on a running emulator. Check mobile layout, search and pagination, and open a few item pages (a weapon, a hat, clothes for each sex, a material).
- Publish only dist and site. The intermediate publish folders can contain generated data. The packager takes explicit binaries, tracked config and data inputs. Never upload the working tree, setup test installation, build logs, character packs or private paths.
- Verify that a clean install in a path containing spaces can reach Athens. Test both a populated HD field and original textures. Check missing or invalid sources, a second installation over a previous save, a return login and shutdown. For an unattended local Windows test, use `/VERYSILENT /NORESTART /DIR="fresh destination" /VOYAGE="voyage folder" /HD="HD folder"`. Use `/GENERATEHD=1` instead of `/HD` to start local generation. Omit both flags to use original textures. For a limited test, choose originals and run `Tools\GenerateHD.exe --preview` and `Tools\GenerateHD.exe --limit 4`. Check the status, DDS mipmaps and masks, then confirm a second run with the same group skips the existing files. Inspect the installer exit code, installed.local and import.log. A preview package should be tested on its target platform.
- Confirm rights for the upstream server and its bundled libraries before distributing binaries. Review the licenses of data inputs and dependencies. Current automation produces unsigned installers. Sign and notarize for public Mac distribution, then regenerate checksums if any package changes.

For an unattended Windows upgrade test use `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOICONS /UPDATE=1 /DIR="existing Reborn folder"` on an isolated copy. Compare SHA-256 of every save file and openvco.json before and after the update, check that the server's emulator.json keeps every existing value and gains only the new default settings (update.log lists them), check the dated backup, and verify that the player and server match the new package. Test rejection of a fresh install over the copy and of an update to an unrelated folder.

## Handbook pictures

Policy (user decision, 2026-12-17): the handbook may show **in-game screenshots** of the release client, including original 0.70 art as the game draws it, because a screenshot distributes no asset file. Raw original files (icons, textures, models, sounds, interface sheets) and files derived from them, such as the HD upscales, are never published or committed. The pictures live only in the build output and on Pages, never in a source branch.

The full build makes them after packaging. `Wiki/Export` writes `<output>/capture/manifest.tsv`: every named article (cash-shop and timed articles excluded), the property bag the server sends for it in a bag cell, and its looks on the player model (WornLook properties, NeedSex, stance); then every ship type, NPC ship and creature model with the properties the server sends for it. `Wiki/capture/capture-items.ps1` then starts the Windows release player in a 1024 x 768 window with `-itemCapture`. For each item the player fills a cell of the real bag window and crops it from the screen, and renders the plain starting character of the matching sex wearing or holding the item. Clothes and held items get the full figure, hats head and shoulders, with a fixed angle, backdrop and idle pose. Ships (plain sails, no dye, the hull texture of their tier) and creatures (idle pose) get one three-quarter view each, shown in the Ships, Sea enemies and Bestiary tables and on their pages. Skills and stunts get their icon as the game's windows draw it: a skill's box on the Skill Tutor's Skill page, a special skill's box on its Stunt page, a route stunt's coloured button in its development-route window (manifest rows `icon:skill|stunt|route:KEY[:window]`, cropped to the box). The Skill Tutor's Stunt page with each skill picked and each route-window page are also captured whole (`window:` rows) and shown beside the skill trees, which follow those windows' layout. Ship equipment has bag pictures only, because the client does not draw cannons, armour or figureheads on the ship from the server's data. `Wiki/capture/package.py` writes WebP files to `site/items/` (bag cell and skill icons lossless; worn, ship and creature pictures full size and as thumbnails) and the index `site/images.js`. It prints the sizes and fails when the pictures exceed 150 MB (about 5.4 MB for 4,067 items, 41 ships, 1 NPC ship and 152 creature models in December 2026). Identical looks are made once. A stopped run continues where it ended in the same `capture/pictures` folder.

To redo only the pictures, for example after item model or icon fixes, regenerate the export (it rewrites the manifest), then run

```powershell
pwsh Wiki/capture/capture-items.ps1 -Player C:\Builds\Reborn-rc1\Win64\OpenVCO2007.exe -Manifest C:\Builds\Reborn-rc1\capture\manifest.tsv -Site C:\Builds\Reborn-rc1\site -Work C:\Builds\Reborn-rc1\capture\pictures-2
```

Check `capture/pictures/capture.tsv` for items whose status is not `ok` (`no-icon`, `no-model`, `blank`, `ok-item-mesh-not-found`), then compare a few pictures with the game.

## Publish on GitHub

1. Push the reviewed client commit and verify that the pinned server commit is publicly available.
2. Create a draft GitHub release targeting that exact client commit. For a release candidate, select pre-release. Use a new version tag and attach only the four packages and SHA256SUMS from dist.
3. Include the setup guide, server revision, original client requirement, signing status and scope of testing. Compare every uploaded digest with the local files, then publish. Deploy the contents of site, including `items/` and images.js, to the gh-pages branch.
4. Verify all four downloads and [the live handbook](https://moddingoldgames.github.io/voyage-century-reborn-client/). Check its version label and link to the server commit. Announce the release only after those checks.

The original installer does not grant rights to the game data. For HD distribution, the preferred publication is a tool or recipe that builds overrides locally from the player’s own textures. A ready-made pack of upscaled commercial textures needs permission. See the [Nexus Mods submission rules](https://help.nexusmods.com/article/28-file-submission-guidelines) and [mod.io terms](https://mod.io/legal/terms). Neither the wiki nor the release bundle includes this pack.
