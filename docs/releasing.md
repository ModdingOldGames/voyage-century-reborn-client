# Release checklist

The client checkout owns [the installer](../Installer) and [the handbook](../Wiki). The file [server-revision.txt](../Installer/server-revision.txt) pins the matching server commit. The build always regenerates world data, then loads the server's merged rules and quest book. Only a public table projection and in-game screenshots go to Pages (see [Handbook pictures](#handbook-pictures)). Original files, dialogue text, credentials, raw generated tables and saves stay on the build machine.

## Bring the working repositories into this checkout

The work happens in two local repositories (server branch `openvco`, client `master`) whose history holds sentences of the original game. Their commits are **never pushed or merged here**. Each release adds one squashed commit per repository on top of what is public.

1. Clone both publication checkouts side by side into a folder outside the user profile, on NTFS (exFAT has no executable bits or links). Leave at least 40 GB free. Fetch the working heads into `refs/work/*`.
2. Make the merged tree: `git merge-tree --write-tree --merge-base=<last working commit brought over> main refs/work/<branch>`, then `git read-tree -u --reset <tree>`. Note the working commits in the release notes of the next maintainer: they are the next merge base.
3. Take out: `data/game/generated*`, the `Original` texts in `quest-rewrites-reborn.json`, `Assets/StreamingAssets/OpenVCO/i18n/zh/official-*.json`, the character audit scripts, and private names and paths.
4. Replace `data/i18n` by the output of `OpenVCO.ContentGen publish-i18n` (server docs/i18n.md, "Published tables"), and the client's tables by the same without the hashed entries.
   The research tables come from `OpenVCO.ContentGen publish-research` (server docs/releasing-data.md): it replaces original names by hashes, leaves out what may not be published and writes `inputs.json` and `expected.json`. The packager generates the game from the packaged tables and stops when it differs from the working repository's.
5. [build.ps1](../Installer/build.ps1) makes the texture packs of the item models and rooms before the players (`ItemModelCheck textures`, about 10 minutes the first time; they are not in git). When our item models changed, run `python Installer/item_models.py --write` and review the difference. The packager accepts a .glb only when [item-models.sha256](../Installer/item-models.sha256) lists it, so a character pack still stops the release. The list also covers our own houses in `Assets/StreamingAssets/Rooms`; each needs a `LICENSE.txt`.
6. Commit the server, write its full commit into `Installer/server-revision.txt`. Build the four shared libraries as `build.ps1` does (no debug records: those of the working repository hold local paths) into `Assets/Plugins/OpenVCO`, then commit the client.
7. Check every object the push would send, not only the last state: write the blobs of `git rev-list --objects origin/main..HEAD` to a folder and run `OpenVCO.ContentGen audit-text --client <voyage> --baseline <public sources> <folder>`. It must name nothing but what was reviewed.

## Repeat a build locally

Use a separate, clean client checkout outside any user profile (for example `C:\Builds\Client`). Unity Burst can embed the macOS plug-in build directory. The packager rejects home paths including escaped Windows paths. Unity projects that are already open in another editor session are locked. Clone the [server](https://github.com/ModdingOldGames/vco-server-emulator) beside the client under the folder name vco-server-emulator. Check out the exact pinned revision. For new releases, review the server changes first and update the pin to the full 40-character commit. The server commit must be available to Actions before the client tag is built.

Install Unity 6000.4.3f1 with Windows, Linux and Mac standalone Mono build support and activate it for the build account. Use Windows x64, PowerShell 7.4+ (Windows PowerShell 5.1 works too), .NET 9 SDK/runtime, Inno Setup 6, Git and Python 3.10+ with Pillow (`pip install pillow`, for the handbook's item pictures). Use a private, licensed English 0.70 installation with the same casing as the original. It is read locally to generate the wiki. Do not copy it into either checkout. No HD pack is needed to build. The first build fetches [Real-ESRGAN v0.2.5.0](https://github.com/xinntao/Real-ESRGAN/releases/tag/v0.2.5.0) into the output vendor cache. [upscaler.py](../Installer/upscaler.py) checks the SHA-256 for each platform and includes the x4plus model and, on Linux and macOS, the program. The Windows program is built from source with a newer ncnn, because the archive's fails on newer cards: [Upscaler/build.py](../Installer/Upscaler/build.py) fetches the pinned sources (25 MB) and needs Visual Studio Build Tools 2019 or newer with C++, a Windows SDK and CMake. That takes about 5 minutes once, then it is cached. Linux and macOS still use the program of 2022. The release includes [third-party notices](../Installer/HD-NOTICES.txt). Use a fast NTFS volume with at least 40 GB of working space for temporary data, Unity caches and build output. Leave additional system drive space for the page file, especially when building the universal macOS player.

Run in PowerShell from the client root, using an output path that does not exist yet

```powershell
$env:VCO_CLIENT_PATH = 'C:\Games\Voyage Century Online 0.70\voyage'
$env:UNITY_EDITOR = 'C:\Program Files\Unity\Hub\Editor\6000.4.3f1\Editor\Unity.exe'
$env:ISCC = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
./Installer/build.ps1 -Version 0.1.0-rc1 -Output C:\Builds\Reborn-rc1
```

For just the handbook, use the same command with `-WikiOnly` and a fresh output folder; add `-CapturePlayer <a release OpenVCO2007.exe>` for its item pictures. Open site/index.html locally. The tables work without a web server. Compare several quest rewards, monster HP and ship ticks to the server. Export calls GameData.Load, QuestBook.For, ShipCatalog.Load, SkillRules.SailingTick and the level curves. If a new source field is added, expose it explicitly in [Export/Program.cs](../Wiki/Export/Program.cs). Do not hand-edit data.js.

## Handbook check

The export checks the handbook before it writes the last file ([Export/Check.cs](../Wiki/Export/Check.cs)) and stops the build when one of these fails. Its counts are in `<output>/handbook-check.txt` (section, entries now, entries online, entries on the server).

- **Nothing of the server missing:** a table with fewer entries than the server's own data fails: Sea enemies against the server's ship roster (SeaWorld.Roster), Characters against the NPCs the Codex shows, Items and Discoveries against the catalogue, Ships, Bounty Boards, the quest book, the Codex item pages.
- **The release's revision:** the version must be a release version (`0.1.0`, `0.1.0-rc12`) and the server commit the full 40-character one in [server-revision.txt](../Installer/server-revision.txt).
- **No section shrinks unnoticed:** pass the handbook now online, `-- ... --online <data.js>` (for example `git show origin/gh-pages:data.js > online-data.js`). A section with more than 3 % fewer entries than online fails. When the loss is right (a section split, entries the server now hides), add a line to [Wiki/release-check.tsv](../Wiki/release-check.tsv) with the release, the section, both counts and the reason. The line covers only those counts, so a later loss needs its own line. There is no switch that turns the check off.
- **No insults:** before the push, run `python publish-checks/check_insults.py <site>` (the word lists are kept outside the repository). It must end with 0 insults. Read the doubtful words that are new against the site online. The export writes the neutral wordings for peoples of the server's TextFixes ([Export/Neutral.cs](../Wiki/Export/Neutral.cs)) into data.js and codex-data.js, including the search text, titles and links.

## Verify the outputs

- **dist** must hold one Windows setup EXE, the standalone Windows launcher `Voyage-Century-Reborn-Launcher.exe` ([docs/launcher.md](launcher.md)), Linux x64 and macOS Intel and Apple silicon tar archives, plus SHA256SUMS and its signature SHA256SUMS.minisig (see [Release signing](#release-signing)). The Mac app is universal with separate native setup and server binaries in the respective archives. The Unix setup scripts and binaries must retain executable bits.
- **site** must hold the static HTML, CSS, JS, logo, generated data.js and images.js, and the item pictures in `items/`, with the correct release version and server SHA. The site has no dependency on a running emulator. Check mobile layout, search and pagination, and open a few item pages (a weapon, a hat, clothes for each sex, a material).
- Publish only dist and site. The intermediate publish folders can contain generated data. The packager takes explicit binaries, tracked config and data inputs. Never upload the working tree, setup test installation, build logs, character packs or private paths.
- Verify that a clean install in a path containing spaces can reach Athens. Test both a populated HD field and original textures. Check missing or invalid sources, a second installation over a previous save, a return login and shutdown. For an unattended local Windows test, use `/VERYSILENT /NORESTART /DIR="fresh destination" /VOYAGE="voyage folder" /HD="HD folder"`. Use `/GENERATEHD=1` instead of `/HD` to start local generation. Omit both flags to use original textures. For a limited test, choose originals and run `Tools\GenerateHD.exe --preview` and `Tools\GenerateHD.exe --limit 4`. Check the status, DDS mipmaps and masks, then confirm a second run with the same group skips the existing files. Inspect the installer exit code, installed.local and import.log. A preview package should be tested on its target platform.
- Confirm rights for the upstream server and its bundled libraries before distributing binaries. Review the licenses of data inputs and dependencies. Current automation produces unsigned installers. Sign and notarize for public Mac distribution, then regenerate checksums if any package changes.

For an unattended Windows upgrade test use `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOICONS /UPDATE=1 /DIR="existing Reborn folder"` on an isolated copy. Compare SHA-256 of every save file and openvco.json before and after the update, check that the server's emulator.json keeps every existing value and gains only the new default settings (update.log lists them), check the dated backup, and verify that the player and server match the new package. Test rejection of a fresh install over the copy and of an update to an unrelated folder.

## Release signing

The [launcher](launcher.md) installs an update only when `SHA256SUMS.minisig` is a valid signature of `SHA256SUMS`
by the release key and the setup's SHA-256 matches. [build.ps1](../Installer/build.ps1) signs at the end of a full build
with [Installer/sign.py](../Installer/sign.py) (the minisign format, Ed25519, prehashed; `pip install cryptography`)
and verifies the signature with the public key [Installer/reborn-release.pub](../Installer/reborn-release.pub), which
the launcher embeds. The `minisign` tool reads and writes the same files (`minisign -Vm SHA256SUMS -p
Installer/reborn-release.pub` checks a release by hand; `minisign -Sm SHA256SUMS -s <key>` signs too).

- **Secret key:** `%USERPROFILE%\.reborn-signing\reborn-release.key` (key id `EBCE1145E352B8EC`), outside every
  repository and readable only by the owner's account. It is encrypted with a password (scrypt, as minisign does).
  `build.ps1 -SigningKey <file>` or `REBORN_SIGNING_KEY` points elsewhere.
- **Password:** `REBORN_SIGNING_PASSWORD`, else the file `<key>.password` beside the key
  (`reborn-release.key.password`, a random 43-character password, also readable only by the owner's account), else
  sign.py asks for it. If you would rather type it, store it in a password manager, delete the `.password` file, and
  build in a console.
- **Back it up now:** copy `reborn-release.key` and its password (preferably separately: the key file to an offline USB
  stick or encrypted backup, the password into a password manager). Both are needed to sign. Never commit them or put them
  in a release, CI secret or shared folder.
- **If the key is lost or leaks:** installed launchers can no longer receive automatic updates signed with a new key.
  Generate a new pair (`python Installer/sign.py keygen --key <new key> --pub Installer/reborn-release.pub`), and publish
  one release whose setup players download and run **by hand** from the release page. Its launcher embeds the new public
  key; from then on updates work again. After a leak, say so in the release notes.

Check a finished build before publishing:

```powershell
python Installer/sign.py verify --pub Installer/reborn-release.pub C:\Builds\Reborn-rc11\dist\SHA256SUMS
```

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
2. Create a draft GitHub release targeting that exact client commit. Use a new version tag and attach only the four packages, `Voyage-Century-Reborn-Launcher.exe`, SHA256SUMS and SHA256SUMS.minisig from dist. The launcher installs an update only when SHA256SUMS.minisig verifies, so a release without it is never offered as an automatic update. Publish it as the **latest release**, not as a pre-release, release candidates included (`gh release create TAG --draft --latest`, or untick *Set as a pre-release* and tick *Set as the latest release*). GitHub's `/releases/latest` skips pre-releases, and the README and the setup guide link there, so a build marked pre-release would not be offered to new players. The title and notes still say it is a release candidate.
3. Include the setup guide, server revision, original client requirement, signing status and scope of testing. Compare every uploaded digest with the local files, then publish. Deploy the contents of site, including `items/` and images.js, to the gh-pages branch.
4. Open https://github.com/ModdingOldGames/voyage-century-reborn-client/releases/latest and check that it shows the new tag. The landing page (README.md) and docs/setup.md name no version and need no edit per release; keep it that way (link `/releases/latest`, write `Voyage-Century-Reborn-*-win-x64.exe` or "the file ending in `win-x64.exe`" rather than a versioned file name). Verify all four downloads and [the live handbook](https://moddingoldgames.github.io/voyage-century-reborn-client/). Check its version label and link to the server commit. Announce the release only after those checks.

The original installer does not grant rights to the game data. For HD distribution, the preferred publication is a tool or recipe that builds overrides locally from the player’s own textures. A ready-made pack of upscaled commercial textures needs permission. See the [Nexus Mods submission rules](https://help.nexusmods.com/article/28-file-submission-guidelines) and [mod.io terms](https://mod.io/legal/terms). Neither the wiki nor the release bundle includes this pack.
