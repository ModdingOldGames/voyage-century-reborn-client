# Voyage Century Online: Reborn — client

A Unity 6 (6000.4.3f1, URP) remake of the **Voyage Century Online** client, aiming at the English 0.70 client
(IGG, September 2009) and the slow 2007–2009 game it served. It talks to the companion server emulator
([vco-server-emulator](https://github.com/ModdingOldGames/vco-server-emulator), a fork of
[Mikael/vco-server-emulator](https://github.com/Mikael/vco-server-emulator)). Project direction (a slow journey, no
shortcuts, era rules for data): see `AGENTS.md`.

## Download and play

**[Download the latest release](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases/latest)** for Windows, Linux or macOS · [all releases](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases) · [Captain's Handbook](https://moddingoldgames.github.io/voyage-century-reborn-client/)

The newest build is always at the top of the release page. Each package includes the local server, so you can play
offline on one PC, and an offline HD texture generator. These are test builds (release candidates); the programs are not
code-signed, but each release's checksum list is signed (see [Launcher, updates and signing](#launcher-updates-and-signing)).

**New here, on Windows? [Download the launcher](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases/latest/download/Voyage-Century-Reborn-Launcher.exe)** and follow the steps below. This link always gives the newest version.

### What you need

- **Windows 10 or 11, 64-bit.** (Linux and macOS: [see below](#linux-and-macos).)
- **About 15 GB of free disk space** while installing, or about 9 GB if the original game is already on your PC.
  HD textures, if you want them later, need about 7 GB more.
- **The original game, Voyage Century Online 0.70 in English.** Reborn uses its pictures, sounds and maps, and contains
  none of them itself. You don't have it? Step 3 shows where to get it for free. Later versions, called Bounty Bay
  Online, do not work.
- No payment, no registration and no old IGG account. The game runs offline on your own PC.

### Install on Windows with the launcher

[![Watch: How to install and update Voyage Century Online: Reborn on Windows with the launcher](https://img.youtube.com/vi/5_66MqyydO0/maxresdefault.jpg)](https://www.youtube.com/watch?v=5_66MqyydO0)

*Video guide: [How to install and update Voyage Century Online: Reborn on Windows](https://www.youtube.com/watch?v=5_66MqyydO0)
(click the picture to watch it on YouTube).*

1. **Download** [Voyage-Century-Reborn-Launcher.exe](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases/latest/download/Voyage-Century-Reborn-Launcher.exe) and start it. If Windows says *Windows protected your PC*,
   read [this note](#troubleshooting) first.
2. **Choose a folder** or keep the suggested one (`Games\Voyage Century Reborn` in your user folder). The green line
   under it says whether there is enough space. Don't use Program Files.
3. **Give it the original game:**
   - **You don't have it:** choose *Get the original 0.70 client from ModDB* and click **Open the ModDB download page**.
     Your browser opens [Game Client 0.70](https://www.moddb.com/games/voyage-century-online/downloads/game-client-0-70). Download `vc_setup_0.70.exe` (1.55 GB) there. Don't start that
     file; just leave it in your Downloads folder. The launcher finds it by itself. If you saved it somewhere else, click
     **I have the file...**
   - **You have it already:** choose *I have Voyage Century Online 0.70 (English) installed* and select its folder. A green
     **OK** means that the folder is right.
4. **Click Install** and wait. The launcher unpacks the original game, downloads the newest Reborn, checks its signature,
   installs it and builds your game world. This takes several minutes. If a download stops, click **Install** again; it
   continues.
5. **Play.** The launcher opens. Click **Start Game**. Next time, start **Voyage Century Reborn** from the Windows Start
   menu.
6. **First login.** Select the local server and click **Enter**. Type any new account name and password; the account is
   created at the first login. Never use your old IGG password. Create your captain and enter the world. The first load
   can take a while, and the town fills with people during the first minutes. Leave the game normally, so that it saves.

You start with the original textures. For HD textures and the game language, click **Options** in the launcher
([HD textures](docs/setup.md#generate-hd-textures)). [How the launcher works](docs/launcher.md)

### Install on Windows with the setup file

The other way, without the launcher's help. You get the same game and the same launcher.

1. **Install the original game.** Download the
   [English Voyage Century Online 0.70 client from ModDB](https://www.moddb.com/games/voyage-century-online/downloads/game-client-0-70)
   and install it. Remember its folder, for example `C:\Games\Voyage Century Online 0.70`. It holds a `voyage` folder.
2. **Download Reborn.** Open the [latest release](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases/latest) and, under *Assets*,
   download the file ending in **`win-x64.exe`**.
3. **Start it** and go through the pages:
   1. **Installation type:** choose **New installation**.
   2. **Folder:** the suggested one, `%LOCALAPPDATA%\Programs\Voyage Century Reborn`, is fine. (The launcher suggests
      another folder; both work.) Don't use Program Files or the folder of the original game.
   3. **Import game files:** select the `voyage` folder from step 1, or the folder above it.
   4. **Texture quality:** keep **Original textures**. **Generate HD** makes HD textures on your PC after setup and can
      take hours; **Import** uses an HD pack that you already have. You can also do this later.
   5. **Additional tasks:** keep *Create a Start menu entry*. *Play without launcher* adds a second shortcut that starts
      the game directly.
   6. Click **Install** and wait a few minutes. On the last page, leave *Open the Voyage Century Reborn launcher* ticked
      and click **Finish**.
4. Continue with [steps 5 and 6 above](#install-on-windows-with-the-launcher).

### Update from 0.1.0-rc10 or older

These versions have no launcher yet. Do this once; your characters, bots, settings and HD textures are kept, and a backup
goes to the `Backups` folder.

1. Close the game (and the HD generator, if it runs).
2. [Download the launcher](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases/latest/download/Voyage-Century-Reborn-Launcher.exe) and start it. It finds your old version and asks *Update it to the newest version
   now?* Click **Update now** and wait until the launcher opens again.

By hand: start the new `win-x64.exe` from the [latest release](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases/latest), choose **Update an older version** and select
your Reborn folder (the one with `OpenVCO2007.exe`). You don't need to select the original game again.
[Update details](docs/setup.md#update-an-older-version)

After that, your old shortcuts open the launcher (`OpenVCO2007.exe`). The game itself is now `Reborn Game.exe`.

### Later updates

When there is a new version, the launcher says so. Close the game and click **Update**. It downloads the new version,
checks its signature, installs it and opens again. Your characters and settings are kept
([details](docs/launcher.md#update)).

**Linux and macOS** have no launcher: install and update with the `tar.gz` package as described in the
[setup guide](docs/setup.md).

### Launcher, updates and signing

- **The only network access** of the launcher is one request to GitHub's public release list when it starts
  (`api.github.com/repos/ModdingOldGames/voyage-century-reborn-client/releases`, User-Agent
  `VoyageCenturyRebornLauncher/<version>`, no account, cookies or personal data), plus the download when you click
  **Update**. **Turn it off:** launcher **Options** → untick **Check for updates when the launcher starts**
  (`"CheckForUpdates": false` in `launcher.json`). The game and its local server never contact the internet.
- **Signed updates:** every release has `SHA256SUMS` and `SHA256SUMS.minisig`, a [minisign](https://jedisct1.github.io/minisign/)
  signature by the project's release key ([public key](Installer/reborn-release.pub)). The launcher installs an update
  only when the signature and the SHA-256 of the setup match, and refuses it otherwise. Check a download by hand with
  `minisign -Vm SHA256SUMS -P RWTsuFLjRRHO6wxz36EIWgcDanetQp3rULy2NZneyFxEkAisGKIcU8kU`, then compare
  `Get-FileHash <file>` with its line in `SHA256SUMS`.
- **Which updates:** *Released versions* by default; **Options** → *Early test builds too* also offers test builds
  marked as pre-release on GitHub.

### Troubleshooting

- **"Windows protected your PC" (SmartScreen).** The test builds are not code-signed, so Windows warns about them.
  It means that Windows does not know the publisher (we have no paid certificate); it is not a virus report. Check that
  the file came from this repository's release page, then click **More info** → **Run anyway**. Do not turn SmartScreen
  or your antivirus off.
- **Check a download yourself (optional).** Download `SHA256SUMS` from the [latest release](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases/latest) too. Open
  PowerShell in your Downloads folder and run `Get-FileHash .\Voyage-Century-Reborn-Launcher.exe` for the launcher, or
  `Get-FileHash .\Voyage-Century-Reborn-*-win-x64.exe` for the setup file. The long number must be the same as in that
  file's line in `SHA256SUMS` (big or small letters don't matter).
- **The launcher says "Not a complete 0.70 installation" or "The folder does not exist."** Select the folder of the English
  0.70 game: the `voyage` folder that holds the `resource` folder, or the folder above it. A shortcut, the Reborn folder or
  Bounty Bay Online does not work. If you are not sure, choose *Get the original 0.70 client from ModDB* instead.
- **The launcher says "... is not the original 0.70 setup".** The download is damaged or another file. Delete it and
  download it again from ModDB.
- **"Not enough disk space".** Free some space, or choose a folder on another drive. The launcher also needs 2 GB on
  drive C: for its own download.
- **The antivirus stops or deletes the file.** Check where the file came from and its checksum (above), and report it to
  us. Don't turn your protection off.
- **The launcher looks plain, without the old pictures.** Click **Options** and select the folder of the original game. The
  game works without this.
- **Setup says "Select the original 0.70 voyage folder."** The folder is not an English 0.70 install. Select the
  `voyage` folder that contains the `resource` folder (or its parent), not the Reborn folder, a shortcut or a
  Bounty Bay Online install. If you are not sure, reinstall 0.70 from ModDB and pick its `voyage` folder.
- **Where are my saves?** In the Reborn install folder: `Server\data` holds accounts, characters and the world,
  `openvco.json` the game settings. Back up `Server\data` while the game is closed. The uninstaller can leave these
  behind; check them before deleting the folder.
- **Which version do I have?** The launcher shows it at the bottom, and the game shows it at the bottom right of the login
  screen and under **Ctrl+Q → Version Info**. For older versions look in Windows **Settings → Apps → Installed apps**. Compare it with the [latest release](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases/latest).
- **"Local server not running".** Wait a moment and click **Retry**; the first start of the server can take a
  while. If it keeps failing, see [running the server yourself](docs/setup.md#if-you-want-to-run-the-server-yourself).
- **Something else?** [Report a bug](https://github.com/ModdingOldGames/voyage-century-reborn-client/issues) with a
  short excerpt of `import.log`, `update.log` or `Server\logs` (remove personal paths and names).

### Linux and macOS

Download the archive for your system from the [latest release](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases/latest): `linux-x64.tar.gz`, `osx-arm64.tar.gz`
(Apple silicon) or `osx-x64.tar.gz` (Intel Mac). Install the English 0.70 client first ([from ModDB](https://www.moddb.com/games/voyage-century-online/downloads/game-client-0-70); copy its
`voyage` folder over from a Windows PC if needed), then extract the archive, outside the game folder, and run the
installer in a terminal:

```sh
tar -xzf Voyage-Century-Reborn-*-linux-x64.tar.gz   # or the osx archive
cd "Voyage Century Reborn Setup"
./Install.sh          # macOS: ./Install.command
```

Choose **1** for a new installation (**2** to update an older one), the destination, and the full path of the 0.70
`voyage` folder, then the texture option. Start `./OpenVCO2007.x86_64` (Linux) or `OpenVCO2007.app` (macOS) in the
installed folder. Details, checksums and prerequisites: [setup guide](docs/setup.md#linux-and-macos).

### More guides

- [Install and play on Windows, Linux or macOS](docs/setup.md): full setup guide, HD textures, running the server
  yourself, folders and recovery.
- [Captain's Handbook](https://moddingoldgames.github.io/voyage-century-reborn-client/): gameplay data and player
  guides from the matching server revision.
- [Make your own player model](docs/custom-player-models.md) describes the GLB and outfit formats. No custom model
  ships with the client.
- [Build installers and the live data handbook](docs/releasing.md) explains the pinned server revision, local build
  and release checks.

## What is (and is not) in this repository

- **No proprietary game assets.** No models, textures, sounds, maps, fonts, UI art or text from Voyage Century Online or
  Bounty Bay Online are included. The client reads them **at run time from your own Voyage Century Online 0.70 install**
  (setting `ClientPath`). A Bounty Bay Online 1.9 install is optional and only a reference; see
  `docs/proprietary-assets.md` for exactly what is read from where.
- **Custom character packs are supported but not shipped.** The pack loader (`Rendering/CharacterPacks.cs`,
  `World/PackAvatar.cs`) is included; packs themselves are separate, third-party content (see "Character packs" below).
- `Assets/Plugins/OpenVCO/*.dll` are built from the server repository's own libraries (OpenVCO.Formats, Protocol,
  Client, Bots) with `tools/sync-unity.sh` there. They hold no game data.
- The only images are the project logo (`Assets/OpenVCO/Branding/Resources/reborn-logo.png`) and a generated coin icon
  (`Assets/OpenVCO/Resources/MarketCoins.png`).

## Developer requirements and build

1. Unity **6000.4.3f1** with the Windows build support module.
2. Your own **Voyage Century Online 0.70** client install (the `voyage` folder). If needed, [download the original 0.70 client from ModDB](https://www.moddb.com/games/voyage-century-online/downloads/game-client-0-70). On first start the client looks for
   installs (next to the exe, Program Files, drive roots, Games) and asks for the path if none is found; it is saved as
   `ClientPath` in `openvco.json` under `%USERPROFILE%/AppData/LocalLow/<company>/<product>/`.
3. The server: clone vco-server-emulator next to this folder, build its content from the same 0.70 install
   (`tools/build-content.ps1` / `.sh`, see its README) and run it locally (`tools/server-scripts/Start-Server.cmd`, or
   `dotnet run --project src/VoyageCentury.Server`). Default ports: list 3000, game 3001.
4. Open this folder in the Unity Hub. Unity fetches the packages from `Packages/manifest.json` (URP, Input System,
   glTFast, ...). Play the `Assets/Scenes/SampleScene.unity` scene, or use the menu
   **OpenVCO/Build Windows Player** to build a player (it never includes character packs or audit models).

## Licence

GPL-3.0 (see `LICENSE` and the "License" and "Storm Engine ports" sections at the end of this file): parts of the
runtime are ported from the GPL-3.0 Storm Engine and each ported file names its Storm source in its header.
"Voyage Century Online" and "Bounty Bay Online" are trademarks of their owners; this is an unofficial fan project and
is not affiliated with or endorsed by them.

## Developer notes

- Original game assets are **read at runtime** from your own client install (`ClientPath`,
  saved in `%USERPROFILE%/AppData/LocalLow/<company>/<product>/openvco.json`). Nothing from the
  original client is committed here.
- Shared engine-agnostic libraries live in the server repo (`vco-server-emulator`, branch `main`):
  OpenVCO.Formats, OpenVCO.Protocol, OpenVCO.Client, OpenVCO.Bots. Rebuild + copy them into
  `Assets/Plugins/OpenVCO` with `bash tools/sync-unity.sh` in that repo.
- **How to play offline (2026-12-05): run `Start-Server.cmd` (next to OpenVCO2007.exe), wait for "Ready", then start
  `OpenVCO2007.exe` and log in.** The server runs on its own in that console window (127.0.0.1, list port 3000 / game
  port 3001, `--population 200 --full-bots 20`, playerbots from its config; client install from openvco.json's
  ClientPath or `Start-Server.ps1 -ClientPath ...`). It reports Ready within a few seconds and builds / loads the living
  bot population in the background ("Population warming up n/200" ... "Population ready"), so bots keep appearing for
  a while after you log in. Stop it with Ctrl+C, `quit`, closing the window or `Stop-Server.cmd` (it saves first).
  The client in offline mode connects to 127.0.0.1:`ListPort`; the login box shows "local server ...: running" or
  "NOT running (start Start-Server.cmd)", and Log in without a server opens "Local server not running - start
  Start-Server.cmd ..." with **Retry** / Cancel (Retry re-runs the login once the server is up). The scripts' source is
  vco-server-emulator `tools/server-scripts`; publishing puts them next to the server exe and every Windows build next to
  the player.
- Option "Start local server automatically if not running" (openvco.json `AutoStartLocalServer`, default false;
  `-startserver` on the command line turns it on for one run): the old path, the client spawns the published server exe
  (`dotnet publish src/VoyageCentury.Server -p:PublishProfile=win-x64`) on ephemeral ports, with bots, tied to the client
  by a job object (never outlives it; start timeout 3 min). The server is
  found automatically: `ServerExecutable` in openvco.json if set, else `Server/` next to the player exe, else the dev
  publish output. Every Windows build copies `vco-server-emulator/publish/win-x64` (exe, config, data; no accounts,
  guilds, logs or pdbs) into `Builds/Win64/Server/` (Editor/OpenVCOServerBundle, override the source with
  `OPENVCO_SERVER_PUBLISH`), so the build is self-contained apart from the user's own client install. A failed start shows
  the reason and the server's last lines; the full output goes to persistentDataPath/server-start.log.
  The build keeps an existing `Builds/Win64/Server/config/emulator.json` (the player's settings: Admin, ClientPath,
  ports) and only adds settings it lacks from the new default (OpenVCOServerBundle.MergeConfig; if that fails the
  file stays as it was and the new default is written beside it as `emulator.default.json`).
- Unity's own technical reporting (hardware statistics, Diagnostic Data, Unity services) is off in ProjectSettings and stays
  off: Editor/ReportingBuildGuard stops every player build that has a switch on, and tools/ClientChecks reports it too.
- **Cheats (GM commands such as `/money`, `/go`, `/devstate`)**: Control Panel (Ctrl+Q) > GAME FUNCTIONS > "Enable
  cheats (local game only)", default No (openvco.json `EnableCheats`). The client never sends it to a server: the local
  server it auto-starts, and the one `Start-Server.cmd` starts, get `--local-cheats-file <openvco.json>` on their command
  line and read the switch live, for players connected from this computer only (not bots). Remote and public servers
  decide for themselves (their `Admin` block). A local server from an older build ignores the switch until restarted
  with the current scripts. Details: the server's docs/gm-commands.md.
- First run: when ClientPath holds no usable install a setup screen lists the installs found, 0.70 first, each tagged
  with its version (next to the exe, Program Files, drive roots, Games) and takes a typed path (the `voyage` folder or
  its parent). Default ClientPath: ...\Voyage Century Online 0.70\voyage; an openvco.json without ConfigVersion that
  still points at the old 1.21 default is moved to the 0.70 install once.
- 0.70 UI (UI/Panels/Client070Panels.cs): e-book (Ctrl+E, wheel Option7: dlgEbookStruct tree + ebooktask.ini pages,
  search, back), quest guide (Ctrl+T, HUD button: Tasks.ini journal by main / side / daily / special), system message
  history (HUD button), sailor bar (HUD button: online time; games not served), wheel Option8 item mall (not served),
  Option9 / Ctrl+S skills. The other 0.70 dialogs (colony, arena, work stunts, auto-play, skill routes ...) open as the
  original window via AgentBridge `xml <name>` (`xmllist` lists them) until the server implements them. Hover texts of
  the status block come from suspend/data/Suspend.ini. The English 0.70 data lost its spaces; UiText.Readable restores them
  (case/digit boundaries, 0x03 separators, then TextSegmenter word segmentation over the install's own spaced texts).
- 0.70 server systems (2026-12-05): **buffs** - the server's wn_3dwnd text table 10 lines (`ut 10\bkey\bstacks\bseconds` /
  `dt` / `ct` on the buffed object's id) are kept per owner by OpenVCO.Client (`World.TextTables`); UI/BuffBar.cs draws them
  per ini/window/objstate/{RoleState,SelectObjState,TeamObjState}.ini (own row 300 px left of the status block, the target
  frame's row, team frames' rows right to left; buffs first, debuffs on the next row), with the Buffs.ini picture (163 of
  the 313 pictures it names exist in the English install; the others get a green/red tile with the title's initials), the
  Buffs_suspend.ini hover text, a countdown under the icon (s / m / h, blinking under `flash` seconds) and a stack count;
  selecting an object sends `csBuffTable`. On-entity effects by meaning (Buffs.ini names none): poison loops the
  SpecialEffect [toxic] zhongdu particles + SE139, recovery/attack buffs flash buxue3 + SE132. **0.70 windows bound to the
  server feeds** (UI/Panels/Feeds070Panels.cs; formats in the server repo docs/systems-070.md "Window feeds"):
  PopSelectWorkWnd -> dlgSelectWork / the five route windows (keys from each button's XML suspend name, levels from the
  UniqueSkill table, points SeaPoints/LandPoints/MakePoints, `WorkUSKill KEY n ...`), ShowCSCBox / InputCityName (colony
  style and name), ShowDLMap (four colony development routes, `SetDLMap i`), scPetShow/scSkillUpdate (pet bar),
  ShowFleetList + table 16, FleetInfo / Bulletin / tables 11-12 (fleet pages, a remake window), dlgLeaveExchange (auction:
  tables 40/41, views 39-41, POSTSELL_PAYTYPE), dlgBattleQuery / dlgHeroQuery / dlgConfrontQuery / dlgMatchActorQuery /
  dlgAppointCaptian (arena), the sailor bar quiz and boat race, dlgCelebrityList / dlgCelebrities (Top10List), dlgChangeArm
  (OneKeySuit). The 0.70 map frame's btnCelebrities / btnFindBooth / btnAutoPlay / btnAutoPath work; a row of small caption
  buttons above the HUD buttons opens Routes / Fleet / Outfits / Auction (the original reached them through its menus).
  **Other 0.70 items**: Character Property in the 0.70 [Role] layout (16 RoleAttrib rows in two columns, 11 RoleEquip cells
  incl. ChangeSuite / belief / instrument); Control Panel game options "OldAction" (openvco.json OldAction, the install's
  system_set.ini is never written); camera collision against IsCamPatch scene models in caves, interiors and the wild
  (a separate physics scene, so no other raycast sees them; since 2026-12-06 towns get it too, see "Camera" below); the 0.70
  front end is harbour scene 1001000 (Login.dll FUN_10063960) with the main ship moored, the hour drawn from 4/9/16/21, the
  [NPC0..20] dock workers of 1001000.ini standing or walking their WALKPATH, character select on the quay (rolepos0, camera
  path 2), creation on the stern deck (rolepos1, path 3), an empty account on the stern deck. SE5359-5406 (new creatures) play
  through the generic .ani "t, n" events and colony music 1046 through SOUNDPEACE (no special code needed).
  AgentBridge: `click <control>`, `type <input> <text>`; status adds music, actor sounds, camera patches / distance, buffs.
- 0.70 final round (2026-12-05): **character select** in the 0.70 layout (captures 90-v070/01-front): one character in
  the middle of the Athens quay with its name ribbon, Create / Enter / Delete along the bottom, Previous (back to the
  servers) bottom right; the account's other character via the ribbon's arrow ends or Left / Right [assumed]; an empty
  account shows "Please select a character" with Previous / Next on the ship deck. **Map-frame helpers**
  (UI/Panels/AutoPanels070.cs, client side as in UILogic_Main): dlgAutoPlay (Killing Monsters: nearest live monster within
  50 m of the start spot, the "Auto-Attack" lock keeps to the selected monster's kind, defence answers hits; Recovery: the
  AutoRecover.ini rows HP1/HP2/MP1/MP2/BUFF/BUFF2/SHIP/SAILOR with Drug.ini medicines, warning lines and intervals; Pick Up:
  goods on the ground, load limit, heavy goods), dlgAutoPath (NPCs of the scene then of the port; X / Z + Move; routes with
  the playerbot Navigator: A* over the scene's walk grid, the server's scene links between scenes, then talks to the NPC),
  dlgFindBooth (FindSellItem / FindBuyItem + paging; result view 33 rows with StallPlayerName / AmountStall / ShowPrice;
  a row click autotracks to StallPlayerPosX/Z). Route cells take the highest level from any numbered Suspend.ini variant
  of the key (no more "?"). Automation: `-bots N` (playerbots for this run), AgentBridge `autopath <x> <z> | npc <name> |
  scene <id> [x z] | stop` and `autoplay on [attack] [collect] [defence] | off`.
- Final live checks (2026-12-06, VCO/audit AUDIT 101-106): **other players' stalls** - a click on a stall owner opens
  DlgBoothOther ("Stall", UI/Panels/WorkPanels.cs BoothOtherPanel: 6 x 3 articles with "n sold" / red "Sold", amount,
  tooltip with the price, Buy = one article per click as the 0.70 client, Sell mode via the bag, repair label); the stall
  title (StallInfo) in cyan over the name ribbon; player ribbons also while hovered or targeted with the names option off.
  **Character select** camera fitted on the 0.70 captures (World/LoginStage.cs SelectDolly -0.5 / SelectFov 39: half the
  path-2 distance farther back at 39 degrees; AgentBridge `selectcam [dolly [fov]]` sets them live).
- Command Window / bribe box / colonies (2026-12-06, VCO/audit AUDIT 110-112): the Interact / On Land / At Sea rows are
  the install's fun.ini as the 0.70 client builds them (UI/Panels/CommandFunctions.cs: Sea / All flags, skipped entries,
  compose icons by the Skill table, photo + rect icons, Suspend.ini tooltips, funN.command actions with the selection) with
  the enabled states of the original's FunctionState rules (3DCO 6/7/8/9, Team table, map ini maptype, AutoDrive,
  S/SailColor, Type, SceneKind), checked side by side with the original; a server box (MBox / QBox / ShowQBox) replaces
  the server box on screen as the 0.70 dlgMessageBox does and SeaEvent BribeClosed closes the pirates' question (the
  server resolves the bribe on every other path); colony scenes 1701xxx-1704xxx get the camera collision.
- Fix round (2026-12-05): a click on an arena / duel / guild-war / PK opponent starts the server's player auto-attack (the
  ring and target frame follow it); the sailor bar's boat race shows the original wndLongBoat pages (Support: the 8 boats
  on the art's rows, Route / points pickers, Support sends `csGuessWinShip lane points`; Match: LongBoat sprites rowing by
  table 24, the winner's strip and flag); camera collision also on island beaches and landings (scene ids
  1500000-1602999 except Tortue City: Hurricane Island beach, Sicily / Mallorca / Faial / Santa Maria beaches); auto path
  stops when the scene changes under an in-scene goal, fires back (auto fire) when the ship is hit while it sails and then
  resumes; auto play recovery uses any carried medicine of the rule's Drug.ini list; the 0.70 select character stands over
  its ribbon (x 428); attack swings play the strike clips 307/308 by turns, so their .ani sounds (0.70 creature SE such as
  the T-Rex's "t, 363") fire, and each actor sound's first play is logged. AgentBridge: `worldclick x y` (a select click
  through the world picking), `anim <id>`, `autoplay` reports the last recovery and the sea defence.
- Sea combat: SeaBattleFx draws rams / boardings from the server's structured `SeaEvent` lines (object = the NPC ship)
  once a server sends them and keeps the English-line matching as fallback; `SeaEvent Arc <fireAngle> <range>` sets
  the auto-fire bearing (half the fitted arc either side of the beam) and range.

## Layout
- `Assets/OpenVCO/Runtime/Core`      config, main-thread dispatcher
- `Assets/OpenVCO/Runtime/Net`       NetSession (GameClient + local server process)
- `Assets/OpenVCO/Runtime/Game`      Bootstrap, GameFlow (setup/login/char select, dev IMGUI), WorldController
- `Assets/OpenVCO/Runtime/World`     SceneBuilder (scene INI -> GM meshes + COL baked light + walk collider), EntityView
  (entity -> animated model, idle/walk/run, facing, name label), ActorAnimator (runtime .an/.ani clip sampler),
  CharacterPreview (character-select model)
- `Assets/OpenVCO/Runtime/Rendering` VcoAssets (TX -> Texture2D, GM -> Mesh), DXT3->DXT5 transcoder, ActorFactory
  (ini/objects recipe -> skeleton + SkinnedMeshRenderers; rules in the server repo docs/models.md)
- `Assets/OpenVCO/Runtime/World/Sky` WeatherProfile (hourly weather files, fog.ini, Core.INI colmap, vidicon.ini),
  SceneEnvironment (sky, fog, sun, time-of-day tint, ocean per scene; follows the server's Hour/WeatherType/WindLevel), SkyDome
- `Assets/OpenVCO/Runtime/World/Sea`  SeaMap (world map 1000xxx: seabed + additive sea_map ripple sheet with the wave.tsx frames,
  no Sea.dll surface there), Ocean + OceanWaves (Gerstner harmonics shared by shader and CPU), ShipView (waves,
  heel, wake, sinking), CombatFx (server 3Dfd broadsides / 3DA impacts and floating text), SeaBattleFx (NPC sea combat from the server's
  system lines: red sea alert for ambushes / hunters / navy / engagements, ram splinters + camera jolt, grappling lines for
  boarders, salvage popup, Sea Battle EXP float; server rules in vco-server-emulator docs/sea-combat.md), ParticleFx
  (particles.ini systems). NPC ships sail with the same arc smoothing as player ships and are drawn pushed out of the own
  hull; on the world map a click on an NPC ship engages it (the fight moves offshore). AgentBridge `autofire <id>|0`
- `Assets/OpenVCO/Runtime/Rendering/ShipFactory` ships from ini/objects/20xxxxx: hull, masts, yards, sails, rigging
- `Assets/OpenVCO/Runtime/Shaders`   SceneUnlit (texture x baked COL in gamma space x2 = the D3D8 stage modulate2x, in every
  scene; the COL set follows the hour's Core.INI colmap phase and cross-fades; actors take the COL set's light relative
  to noon), Ocean,
  SeaMap (world-map ripple sheet), Sky, Particle, Line
- `Assets/OpenVCO/Runtime/World/Sky/WeatherFx` rain streaks, lightning and thunder, rain / wind loops of the storms at sea and on the world map
  (WeatherSound.ini); the 2007 Weather.dll has no snow. The original 1.21 shows sunny / cloudy / heavy cloud (WeatherType 3/4/5; other values keep the last weather) and
  WindLevel only changes the sea HUD label
- City weather (server docs/city-weather.md): `World/Sky/CityWeather` (values for the town), `CityWeatherFx` + `VcoRain` (rain,
  splashes, wet ground, lightning, roofs), `Audio/CityWeatherSound`; AgentBridge `weather`
- `Assets/OpenVCO/Runtime/Audio` sound from the install: SoundBank (soundconfig.ini classes + soundlist.ini), WavLoader (PCM),
  VcoAudio (voice pool with MaxPlay and 3D roll-off, streamed .ogg music: 1025_1 on the front end, scene SOUNDPEACE /
  SOUNDATTACK in the world, SET SOUND volumes), SceneAmbience (scene sound-model labels, sea bed, seagulls), ActorSounds
  (.ani events: footsteps by ground, swings, hits, emotes), ShipSounds, ItemSounds (viewsound.ini); UI clicks / window
  open-close / system messages; rules in the server repo docs/formats.md "Sound and music"
- Data rules and RE notes for sea/sky/ships/combat: `vco-server-emulator/docs/sea-and-sky.md`

## Original UI (Assets/OpenVCO/Runtime/UI)
The 2007 interface is rebuilt at run time from the install's UI definitions (VcoUi/VcoUiBuilder; formats in the
server repo docs/ui-formats.md). `GameUi` picks the screen for the flow state (login -> server select -> character
select/create -> loading picture -> HUD) and owns the game windows in `UI/Panels` (bag, character, skills, tutor, NPC
dialogue, shops/market, bank, warehouse, ship, logbook, sea chart with fog, trade, team, friends, guild, mail, system).
Textures the install lacks (pirateUI*, nfront*, ndljm*) get generated frames (`UiStyle`).
Hotkeys (as the original, only while the window has focus): Ctrl+C character + bag, Ctrl+A Command Window (actions,
special skills, 18 emotes), Ctrl+Q Control Panel, Ctrl+Z ship, Ctrl+X interaction, Ctrl+F logbook, Ctrl+G help, Ctrl+M
overall map, Alt+X exit, Enter chat, Ctrl+2/3/4/5 chat mode private/cities/guild/team, F1..F12 shortcut bar,
PageUp/PageDown bar page, Esc closes the top window (not the map or shops), F12 / PrintScreen screenshot
(persistentDataPath/ScreenShot), Ctrl+Shift+F12 the old development IMGUI.
Front end: Login.ini 3D stage (ship sailing in over the sea, character select on the main ship's deck at sunset). The
character places and the select / creation cameras come from the Login.dll frames (labels camerapath1..4, rolepos0/1 of
object/ship/login/2011000.GM; see docs/formats.md "Login stage camera frames").
0.70 front end (2026-12-05, shots VCO/audit/screenshots/100-title-screen): the account box docks on the right screen edge,
vertically centred at any aspect (1024x768 ... 3440x1440), its inputs / Save Account box / Login / Cancel / keyboard on
the 0.70 art as the capture shows them (no title art on this screen); the camera rests at the end of camera path 1
(ahead of the bow, looking aft); the moored ship has its full rig: mast GMs are modelled in hull space (foot at deck
height), so ShipFactory keeps them at the hull origin instead of moving them to the step label again (the login rig had
floated 7.5 m over the deck and 11 m aft; world ships' masts were displaced by their step offset), sail texture =
Login.ini Sail (2910001), Flag0..2 drawn on the rig's flag labels.
0.70 front-end order (live check scratch-verify070/shots 00-start, 01-login, 02-charselect, 02c, 61-relogin): the server list
is the **first** screen (the configured server: offline "Localhost"), Enter opens the account box, Login reads the list
server and enters the chosen server at once (same name, else position, else the first: GameFlow.MapChoice) -> character
select; the account box's Cancel, character select's Previous and a lost connection return to the server list, a failed
login stays on the account box (Retry when the local server is not running); `-autologin` presses Enter then Login. Beta
1.21 keeps login -> server list -> character select.
0.70 server list (UI/Screens/ServerSelectScreen.cs Enter070, positions matched on audit/screenshots/91-v070-visual/01-front):
the LoginInServerList.tga frame bkLogin_ServerList centred (113,94 at 1024x768; ribbon, Recommended / New Servers, inner
"Select a Server" panel painted on it), btnServerSel buttons down the left column (45,210 in the frame; spacing of more
servers [assumed]), the btnLastServer check box (openvco.json `RecordServer`) and the bkLastServer field with the last
server entered (`LastServer`; a click selects it), btnRefreshServer (re-reads the list), Enter / Exit (btnSelServer /
btnSelServer_Quit) under the frame at 320,694 / 516,694, the title art Other_00000538 docked top-left (9,0). Beta 1.21
keeps the Other_00000647 chart sheet. AgentBridge `click btnServer0 | btnEnter | btnExit | btnRefreshServer | btnLastServer`.
Character Property (Ctrl+C) is the audited window docked on the bag: Basic / Skill / Society tabs and a 3D paper doll.
Ctrl+M opens the overall map: an orthographic top-down render of the scene with exits, NPCs and players (the open ocean
keeps the sea chart). Loading screens show a switchscene.ini tip line. Captions too wide for their box end in "..".
Automation: `-autologin` on the player command line presses login, the first server and the first character (a new
account gets a character first); `-account NAME` logs in with that account, `-listport N` uses that
list server. Options given on the command line are for that run and never saved in openvco.json: code sets them with
`ClientConfig.ForRun`, checked by `dotnet run` in `tools/ClientChecks`; `-agentbridge` opens a file-drop bridge in
persistentDataPath/agent (write one command to cmd.txt, read reply.txt: status, entities [r], items [view], ui <name>, log,
mouse, height x z, models/toggle <name>, cam [yaw [pitch|auto [distance]]], say/cmd/interact/move, shot <png>, global <shader
float> <value>, hour <h|off>, open/close <PanelType|all>, key <ctrl+c|...>, post 0|1) for scripted QA with real mouse input.
Name plates (second audit section 27): GAME FUNCTIONS "permanently display the player names" gives players the blue
ribbon banner and player ships plain text on a dark band; NPCs / monsters show a white name and red HP bar only while
hovered; a hovered or selected NPC ship shows a dark box with a red hull and a white sail bar.
Windows sit at the original places and cannot be dragged: a drag over a window orbits the camera; the right-hand column
holds one window (Character Property, Command Window, Interact, Control Panel, Logbook, Ship Property, Booth). Interact
(Ctrl+X) has the Make Team / Guild / Friend-making / Special tabs; Trade opens top-left, Skill Tutor and Compose in the
left column, letters on the parchment "Message" scroll (right-click Ordinary letter paper; a new-mail envelope appears
above the ship wheel), the Booth on the right over the bag, "Create a Guild" in the centre; team members get frames
under the status block.
Options (login Settings, saved in openvco.json; defaults = original): DraggableWindows, UiClickVolume (button / tab clicks, 15 of 100: the original's were inaudible).
WeatherEffects (0 off, 1 simple, 2 detailed) and LightningFlashes belong to the city weather and are on by default.
Music (sound-map.md): 1025_1 on the front end, the scene SOUNDPEACE in the world (Athens port/city 1005, offshore 1011,
wild 1006), restarted on every scene change; SOUNDATTACK only while the server flags a battle (script "BattleMusic 1" or
a non-zero BattleState property), which the original never did.
**Before every player build**, and first of all in a fresh checkout: `cd tools/ItemModelCheck && dotnet build -c Release`, then
`bin/Release/net9.0/ItemModelCheck.exe textures ../../Assets/StreamingAssets/ItemModels`. The texture packs are not in git; the first
run takes about 10 minutes, later ones a second. Without them the build stops ("... .textures is missing").
Player build: `unity build . --target StandaloneWindows64 --output Builds/Win64/OpenVCO2007.exe`
(menu OpenVCO/Configure Player Build sets the always-included shaders, fog modes and windowed player).

## Controls
Original mapping (Control Panel > OPERATION remaps it): left click selects / talks, left click on a monster walks up to
it and keeps attacking until it dies or you move elsewhere; at sea a left click on a ship selects it and sends one Interact like the 0.70 client (live
2026-12-06): the server answers with 3DCO and the selection's function list and opens fire on an NPC ship (Command
Window > At Sea: Force Attack is enabled, and left Ctrl over the selected ship shows the red crosshair, only when the list
holds 6 - NPC ships, monsters, players the PvP rules let you attack; "Turn on fire automatically" keeps firing whenever a gunned battery bears,
turning broadside on and taking the next pirate when the target sinks); left drag orbits the camera,
right click walks (at sea: sails); wheel zooms in smooth notches (vidicon.ini limits); Left/Right arrows turn, W/Up S/Down
move the camera. Cursors from MOUSE.INI / MouseShape.ini.
Dev keys (Ctrl+Shift): F5 sail off / come ashore (/sail`), F6 attack the nearest NPC ship, F7 preview the hour +3 (local only).
Automation (script eval): `WorldController.Instance.DevSail()`, `DevSailTo(x, z)`, `DevAttackNearestShip()`,
`DevSetHour(h)`, `DevSetWeather(w)` (3 sunny, 4 cloudy, 5 heavy cloud; the sky only, without the city's weather), `DevStatus()`; `SceneEnvironment.Ensure().HourOverride = h` before login also picks that hour's baked COL set.

## Quick Start (boot straight into a game state)
- **Editor**: menu *OpenVCO > Quick Start*. Pick the preset that Play should use ("Active on Play"; *None* = normal login), edit
  presets (account, scene id with a searchable list from the server's `data/game/generated/scenes.json`, position `x,z` or empty
  for the scene's arrival point, at sea, hour, weather, fighting level, money, playerbots, repair). Stored per user in
  `UserSettings/OpenVCOQuickStart.json`. Built-in presets: Athens Port, Athens Suburb terrain, Offshore sea fight, World map
  sailing, Seward, Hurricane beach, Arena, Colony, plus *Continue where I left off* (the last scene and position, saved to
  `persistentDataPath/quickstart-last.json` on every scene entry and every 30 s; not in a run started with `-account`,
  `-listport`, `-scene`, `-quickstart-file` or another preset's `-quickstart`).
- **Player**: `-quickstart "<preset name>"` (built-in or from `-quickstart-file <json>`, same format as the editor file;
  `-quickstart continue`), or single options `-scene 1024999 -pos 100,21.6 [-sea] -hour 17 -weather 4 -level 30
  -money 1000000` together with `-account` / `-bots N`. No `-autologin` needed.
- How: the login, server choice and character choice run automatically (a missing character is created), then the client sends
  the server's `/devstate scene= pos=x,z sea= hour= weather= level= money= repair=` once (only to the offline server it
  spawned), which applies everything in one scene entry. `/devstate` is a GM command: turn on Control Panel > GAME
  FUNCTIONS > "Enable cheats (local game only)" (openvco.json `EnableCheats`) once, or list the account in the server's
  `Admin` block (`Server/config/emulator.json`, the server's docs/gm-commands.md). With cheats off the server refuses
  it and the client logs a warning.
- Not done: a toolbar dropdown (the menu window replaces it), gear/item kits per preset, client-version switch per preset
  (the install path in openvco.json decides 0.70 / 1.21).

## Auto Navigate (high seas, hotkey Ctrl+N; Control Panel GAME FUNCTIONS, openvco.json `AutoNavigate`)

OpenVCO feature (not in the original). On the high seas (world maps 1000001-1000003; hidden in port, offshore and ashore,
and when the GAME FUNCTIONS option "Auto Navigate (Ctrl+N)" is No) an original btn_custom_1 button "Auto Navigate" sits
under the sail bar. It opens the port picker on the original sheet frame: a search box, recent destinations
(openvco.json `AutoNavigateRecent`), then every chart port (names from the chart marks of ini/window/map/10000nn.ini)
grouped by region with a rough distance and ETA (atlas route, measured ship speed; the high seas sail at 40 %); a row
click selects (a second click or "Set Sail" starts), "World Map" opens the chart in pick mode where a click on a port mark
starts. The ship then sails there with the playerbot route-finder (OpenVCO.Bots `VoyagePilot` over `Navigator`: sea
mask, scene links, go ashore) and stops 2.5 m from the berth's Docker; the button reads "Cancel" and a status line under
it shows destination and ETA ("click to cancel").

Safety: any ambush / attack / bribe box / navy patrol (SeaEvent Ambush, Fight, Aggro, Engaged, Rammed, Boarded,
BattleMoved, any ShowQBox, the sea alert lines), a hull loss, a world click or move order of the player's own, provisions
running low, hull under 30 % or a failed scene change stop the voyage **at once** (the ship stops) and it stays stopped:
the original message boxes (bribe Yes/Cancel) and the fight are left to the player, the button turns into "Resume" +
"Cancel", and nothing resumes by itself. Low provisions and heavy damage also show a message box. Code:
Game/AutoNavigator.cs, UI/Panels/AutoNavigatePanel.cs, HudScreen (button + status), WorldMapPanel.PickPort.
AgentBridge `autonav [state | ports [filter] | picker | select <name> | go <name> | map | mappick <name> | resume | cancel |
primary | option 0|1]`; the server's GM `/encounter` forces an encounter for tests. Headless tests: server repo
AutoNavigateTests. Player-build QA shots: VCO/audit/screenshots/98-auto-navigate.

## Find NPC (land, hotkey Ctrl+J; Control Panel GAME FUNCTIONS, openvco.json `FindNpc`)

OpenVCO feature (not in the original). On land (cities, ports, suburbs, interiors, islands; hidden at sea and when the GAME
FUNCTIONS option "Find NPC (Ctrl+J)" is No) an original btn_custom_1 button "Find NPC" sits in the sail-bar spot (the sail
bar shows only at sea). It opens the picker on the original sheet frame: a search box (name, service, scene, "journal",
"quest"), the recent picks (openvco.json `FindNpcRecent`), "From your journal" (the hand-in / target NPCs of accepted
quests, green, quest name on hover), then **every NPC of the city group** (the scenes sharing the place id: city, port,
suburb, church, tavern, prison ...; the server's NPC data from the atlas, no discovery needed) grouped by service: Shops
(Trader, Smithy, Tailor, Alchemist, Provisions), Bank / Warehouse, Shipyard / Docker, Skill Tutors, Guild / Officials /
Nobility, Quest Givers, Tavern, Others; each row shows the scene ("here", "City", "Church" ...) and the walk distance
along the scene links; givers of a quest not yet taken whose prerequisites are done get a yellow "!" (quest name on
hover). A row click selects (a second click or "Go" starts), "Scene Map" opens the overall map where a click on any NPC
mark starts (the scene map's NPC marks always do while the option is on), "Open dialogue: Yes/No" (openvco.json
`FindNpcTalk`) chooses talk-on-arrival or just walk.

The walk uses the playerbot route-finder (OpenVCO.Bots `NpcFinder` over `Navigator`: walk grid A* inside a scene,
walk-in exits and doors between scenes) and ends 2.5 m from the NPC; with "Open dialogue" the client then clicks him once
the walk has stopped (retried up to 3 times) and the original NPC dialogue opens. The button reads "Cancel" while walking,
a status line under it names the NPC, his scene and the distance left ("click to cancel"); it hides under the NPC dialogue.
Safety: a hit (HP loss or the damage float), a monster swinging within 8 m, a player's attack, a move / select click of the
player's own, a failed scene change, being knocked out or going to sea stop the walk **at once** and it stays stopped: the
button turns into "Resume" + "Cancel" and nothing resumes by itself (a stopped walk to another city's NPC ends when the
player wakes up elsewhere). Without the server data folder (remote server) the picker lists the NPCs in sight only.
Code: Game/NpcFinderController.cs, UI/Panels/FindNpcPanel.cs, HudScreen (button + status), SceneMapPanel (NPC marks),
ControlPanel (option row). AgentBridge `findnpc [state | list [filter] | picker | select <name> | gobutton | go <name> [walk] |
mapnpc <name> | resume | cancel | primary | option 0|1]`. Headless tests: server repo FindNpcTests (Athens Port -> Skill Tutor
in Athens City with the dialogue open; an attack stops it, it stays stopped, Resume finishes; manual stop; just-walk).
Player-build QA shots: VCO/audit/screenshots/99-find-npc.

## Moving items (sticky pick-up as the original; Control Panel GAME FUNCTIONS "Drag and drop items", openvco.json `DragAndDropItems`)

Default (No) = the original's sticky move (audit 101; protocol: the server's hand view 5): a **left click** on an item picks it
up, its 32x32 icon becomes the cursor (top-left at the pointer) and the cell greys; the **next left click** on a cell that
takes it puts it there with the request the drag-and-drop code sends; a click elsewhere in the same container (another bag
cell, the cell itself) puts it back; a click on any other window spot keeps it held; a left click on the 3D world is the
"dropped outside" action (bag: "Throw away ...?", equipment: unequip, shortcut: remove); **right click or Escape** puts it
back. The hold ends cleanly when its window closes (or its skill list is rebuilt), the scene changes, the item changes or
vanishes under it (used, sold, refused), or the option is switched. Bag tabs and shortcut pages can be switched while
holding. Per window:
- bag -> equipment cell: wear (`Select v 2 i`, the server swaps); equipment -> bag: `Unlay`; bag -> another bag cell: back.
- bag item / special skill / emote -> shortcut bar: `AddShortcut`; shortcut bar: a click uses it (as F1..F12, the original),
  a drag gesture picks it up [assumed: the original's way to move one is unknown], a click on another bar cell moves it,
  the world removes it.
- warehouse: bag item -> warehouse cell stores (`Select bag 0 i`, as the bag click did); warehouse item -> bag cell or a
  click with nothing held takes it out (`TakeUp`, amount asked).
- trade: bag item -> one of my cells offers it (`OfferItem`, amount asked); booth: bag item -> booth cell puts it on sale
  (price asked).
- shop: bag / cargo item -> the shelf sells it (asked); Sell mode (mode cursor) and the mail window still act on the bag
  click itself (no cell to drop on); Buy stays a shelf click.
- Command Window: emotes and special skills are picked up, the function icons (no shortcut kind) are not; skill book: a
  click picks the icon up, a right click or the row uses the skill.
Yes = drag and drop as before (drag between cells, out of the windows; the bag click in trade / booth / warehouse acts at
once); the new cell targets above take drops too. Code: UI/ItemPickup.cs (pure click rules), UI/ItemSlot.cs, the panels'
`Accepts` / `Dropped` / `ClickFirst`. AgentBridge: `slot <window> <cell> [left|right|double]` (e.g. `slot dlgRoleGoods
cell0`, `slot hud hot3`, `slot characterSheet RoleEquip2`, `slot dlgDepot cell0`, `slot playerTrade mine0`, `slot dlgBooth
booth0`, `slot dlgBuyGoods cell0`), `held [cancel | outside]`.

## Character packs (alternative player models; openvco.json `CharacterPacksPath`, `MaxPackAvatars`)

To install an optional female model you created or have permission to use, drop a pack folder into `Models/` next to
OpenVCO2007.exe (or list extra folders in `CharacterPacksPath`, ';'-separated). A pack is `model.json` + a rigged glTF-Binary
model + its fits of the stock outfits (format: emulator docs/models.md section 9). Character creation lists **Model**:
Original + the installed packs (women); a pack brings its own face and hair, so those rows lock. The choice is remembered per
character (`CharacterModels`) and sent to the server (`/charmodel <id>`) on entering the world; others see it through the
`CharModel` property, bots draw packs from the server's `CharacterModels` allow-list. A character whose pack is not installed,
or whose worn outfit has no fit in the pack, keeps the native look. Packs load with glTFast and draw with the game's actor
shader (`Rendering/CharacterPacks.cs`, `World/PackAvatar.cs`, retarget `Game/PlayerRigRetarget.cs`). The player build leaves
any local audit models (`Resources/AuditModels`) out. No character pack is part of this repository.

## Frame rate and resolution

Press **Ctrl+Q**, open **SET DISPLAY** and use the arrows beside **FPS limit**.
Choose **Unlimited** (default) or 30, 45, 50, 60, 75, 90, 120, 144, 165, 180 or 240 FPS.
Select **Yes** to apply and save the limit. The setting is a ceiling. Busy scenes can run slower.
Resolution and display mode can be changed independently on the same page.

## Water quality (Control Panel SET DISPLAY, openvco.json `WaterQuality`)

Click "Water:" right of the water heading on the SET DISPLAY page (Yes saves): **Original** (0) = the faithful Sea.dll
look (OpenVCO/Ocean in ports and seas, the SeaMap ripple sheet on the world map, seafoam band + trail behind ships);
**Enhanced** (1, default) and **Enhanced High** (2) = OpenVCO/OceanEnhanced (World/Sea/EnhancedWater.cs, Ocean.cs):

- waves: Gerstner spectrum from the server's WindLevel / WeatherType (cloudy x1.3, heavy cloud / storm x2.2, harbours
  sheltered), 10 / 14 waves, shoaling near the shore; ships ride the same function (OceanWaves.Height inverts the
  horizontal displacement);
- surface: per-pixel wave normals + procedural detail layers, fresnel, GGX sun glint, crest scatter, depth absorption and
  refraction (URP depth / opaque textures), caustics on shallow beds, dusk tint from the low sun;
- reflections: planar reflection camera (half resolution, 1500 m; High: full resolution, 4000 m), sky box when
  "Inverted image on the water" is off;
- shore: a per-scene shore field (coast GMs rasterised, distance transform, `persistentDataPath/shore/*.bin`) drives
  breaker bands rolling in, a swash film with a foam edge and wet sand on beaches / rocks / quays (SceneUnlit), contact
  foam round rocks, piers and hulls, and a soft waterline; offshore coasts use the visible land GMs;
- ships (Shaders/VcoShipHull.hlsl): everything is measured from the hull's waterline outline (ShipModel.ComputeWaterline:
  stem, stern, half beam at 8 stations): bow ridge and white water from the stem, foam hugging the sides and the bow crest
  flaring out at 19.5 deg, soft falloffs; the Kelvin wake (transverse + diverging waves) is laid along each ship's recorded
  stem path in world space (ShipWakes, 12 points 0.4 L apart, speed then, exp(-age / 4.5 s), fade over 3-5 L), so turns
  leave curved wakes that stay put; 4 (High: 8) nearest ships; their foam (stern churn, hull-side shedding, bow crest, cusps) is stamped into a persistent world-space foam field
  (World/Sea/FoamField.cs, shader OpenVCO/FoamField: toroidal 512 m round the camera, 512 / 1024 texels, e-folding 7 s,
  slow spreading), so wakes stay where they were laid after turns and stops and dissolve over ~15-20 s;
- world map: detail normals, reflection, glint, turquoise shallows and a surf line from a shore-field window round the ship,
  fading into the faithful sheet where islands meet it; the sheet also thins out into the bottom by the camera depth
  (soft shore over the last 0.3 units; needs SceneUnlit's DepthNormals pass, see below).

The PC renderer's SSAO (source Depth Normals) makes URP fill the camera depth texture from a DepthNormals prepass:
every shader that must appear in it (SceneUnlit) needs a DepthNormals pass, a DepthOnly pass is not enough.

## Corpses (World/EntityView.cs)

The server keeps a dead land monster as a corpse for its corpse time (Dead = 1, HP 0; 20 s rule, crabs 20 s, Depressed Poet
36 s; vco-server-emulator World.ShowCorpse) and then removes it. The client:
- plays the fall once, then holds the lying pose: ActGroup code 403 is the fall (`die0`/`dieN` per ActionSet) and code 101
  the lying frame (`death0`, a one-frame clip at the fall's last frame). In every .ani of the 0.70 install die0 is the fall
  (crab.ani die0 105-209 with the death cry "t, 139, s_head", death0 209; goat.ani die0 265-332, death0 332), so the
  server's 0x11 action 4 (101) and its later 0x2a placement action 91 (403) only start / keep that pose; no idle, walk,
  wound or emote clip plays on a corpse;
- does not pick a corpse: no attack cursor, no hover name plate, a click on it walks to the ground below (the original
  0.70 client has no land corpse state of its own: its only uses of the Dead property are the ship sinking in GameProj and
  the own death box DlgDead in wn_3dwnd / UILogic_Main);
- shows a corpse that was already dead when it came into view lying at once (no fall);
- dissolves a removed corpse with the 4x4 ordered dither of the camera fade (`_VcoDissolve` in OpenVCO/SceneUnlit, set per
  renderer by a MaterialPropertyBlock; blob shadow fades with it) over 1.5 s [estimate: the stopwatch videos show corpses
  fading out]; a monster removed without a corpse after a recent wound still falls first, then dissolves.
Ships are unchanged (Dead = sinking). QA: AgentBridge `entities` lists `dead` and the view state (`dying`, `corpse`,
clip), `review <id>` rebuilds a view as if it had just come into view.

## Fishing net (World/Sea/ShipFishingNet.cs; OpenVCO addition, not 0.70)

While a ship fishes (server ship property `S/FishNet` = 1, vco-server-emulator docs/protocol.md "Fishing net on the
ship") the 0.70 round net `MODELS/fishnet.gm` hangs over port and starboard into the water, on the own ship and on
every other ship, fading in / out over 0.5 s; always on, no option. 0.70 itself never draws a net (its ship inis keep the
net sections commented out and GameProj.dll does not read the value); those INCLUDEADJ sections stay off. Placement comes
from the hull: its fishnetNN side labels where they sit on the hull's side (2011025, 2011062, 2011063), else a point 15 %
of the length aft of the middle at the gunwale found in the hull mesh, just outboard; the net is scaled so its foot
reaches below the waterline (at most half the hull long). No per-hull table.

## Camera (Camera/OrbitCamera.cs, CameraPatches.cs, CameraSolids.cs)

The follow camera is the original's (vidicon.ini + Core.INI limits, feet orbit, eased zoom notches). Control Panel
OPERATION adds four OpenVCO rows under the mouse roles (openvco.json, applied on Yes):

- **Camera collision** (default Yes). The camera never looks out of a wall in towns: every land scene - cities, ports,
  suburbs, interiors, caves, islands, colonies - gets a *solid set* (CameraSolids): the scene INI models that are drawn
  and are not foliage / grass / water / sky / light halos / particles / sound or locator helpers / alpha-blended
  techniques, plus invisible IsCamPatch models (a scene that has those - the church - uses only them); inside those, GM objects with an alpha-tested texture (> 15 % of texels
  under the cutoff, read from a <= 64 px mip) and small connected parts (footprint < 1.0 m on both horizontal axes: posts,
  lamp posts, barrels, thin columns) are left out. Triangles are picked on a worker thread, both a front and a reversed
  mesh are cooked on a worker thread (Physics.BakeMesh), so thin walls stop the camera from either side; the colliders
  live in their own physics scene (layer CameraBlock) and are cached for the last 6 scenes. Offshore scenes collide with
  their island / coast models only; on the world map it only rises over the land (below). Per frame the camera casts a 0.3 m sphere (interiors 0.5 m)
  from the player's head to its wanted place: a wider look-ahead sphere (+0.4 m) makes it glide in (rate 14/s) before a
  wall reaches it, the real sphere is a hard limit (a wall cutting in pulls it in the same frame, never a frame inside),
  and it eases back out slowly (0.35 s hold, rate 2.5/s, at most 12 m/s). It is lifted above the ground under it and the
  sea (+0.45 m / +0.8 m), keeping its view angle. No = the original: IsCamPatch walls in caves, interiors and the wild only.
- **Fade objects in the way** (Yes): SceneUnlit (Shaders/VcoFade.hlsl) dithers (4x4 ordered) what lies in a tube from the
  camera to the player's chest (0.6 m wide at the lens, 0.9 m at the player, not the ground under it) and anything within
  1 m of the lens - the posts and pillars the collision skips, trees, passers-by; the player himself (0.7 m cylinder) never.
- **Free camera** (Yes; No = the 0.70 limits): pitch -10..85 deg on land (-5 at sea; the ground / sea lift keeps it above
  the surface, so low angles look up at houses and masts), zoom 1.5 m over the shoulder (the feet-orbit flattening fades
  out below the original near limit) to 3x the original far limit on land, 2.5x at sea (max 500 m), interiors 1.2..7 m;
  wheel notches scale with the distance (13 %), W/S speed too; Shift + wheel tilts.
  **World map:** the original view (61 deg at the default distance, 36 deg zoomed in, distance 10..20) stays until the
  player tilts it with the camera button or Shift + wheel; then his own angle (3..85 deg) lasts through zooming, a port
  visit and a restart, and Home brings the original view back (a line says so the first time). Over a near coast that
  would fill the picture or hide the ship the camera rises in 6 deg steps up to 60 deg and sinks again when clear. A
  click never sends the ship farther than 40 units (sky: nothing), so a click near the horizon is a course, not a voyage;
  ships farther than 60 units are only marked by a click, ports there only give the course. The
  glowing port markers shrink when they come nearer than 22 units to the lens and are gone at 3; they stay clickable.
- **Camera follows behind** (No): while the player / ship moves (> 0.8 m/s) the yaw eases behind it (rate 1.6/s), not
  within 1.2 s of a manual orbit.

The last view (yaw, pitch, distance) per context - land, sea, world map - is kept in openvco.json (CameraLand /
CameraSea / CameraMap) and comes back with the context.

Measured (player build, this machine, 1280x800): collider build per scene (pick + cook on workers; main thread):
Athens City 1024001 15.4k tris 11 + 13 ms (0.6 ms); Athens Port 1024002 8.3k 6 + 6 ms (0.3 ms); Istanbul City 1026001
33.7k 28 + 22 ms (1.7 ms); Lisbon City 1011001 18.2k 14 + 14 ms (0.6 ms); Athens Church 1024006 (designer patch only)
24.2k 10 + 15 ms (2.4 ms); Athens Offshore islands 14.5k 11 + 20 ms (0.8 ms); cached re-entry 0.1 ms. Per frame (two
sphere casts, ground ray, bookkeeping) 0.006-0.010 ms mean, 0.2-1.1 ms worst frame (3.7 ms once, a scene's first frame).
Walking at 33 m zoom past Athens City houses (60 Hz trace): glides in ahead of walls (28 -> 13 m over 6 frames), 8-13
hard steps in where a house cuts in, out-steps <= 0.24 m per 1/60 s, 3-5 direction changes in 10 s, no oscillation.
Before / after screenshots and the walk sequence: Screenshots/camera-collision/ (Athens City / Port, Istanbul City,
Lisbon City, the alley at Athens City (40,-55), free-camera extremes in Lisbon and at sea, the Control Panel rows).
AgentBridge: `camcol [reset]` (options, limits, build statistics, per-frame cost), `camopt <collision> [fade] [free]
[follow]`, `camtrace [n] [lines]` (60 Hz trace of wanted / clear / eased / actual distance: steps in, largest out-step,
direction changes).

## Grass (World/GrassField.cs, shader OpenVCO/Grass)

Scene MODEL sections with `grass=n` / `Technic=Grass` (hidden models) load `MODELS/grass/<FILENAME>.grs` (OpenVCO.Formats
GrassFile / GrassIni; format and the original's render recipe in the server repo docs/formats.md "Grass"). One vertical
quad per tuft, GPU-instanced per 24 x 24-cell chunk within 100 m: stored yaw + asin(r) lean over the camera target, six-
phase wind on the top edge (WindLevel / 12 [assumed]), the original's LOD (count >> lod, shrink band 20-100 m, no alpha
fade), 2 x ambient x texel with ambient (0.66, 0.70, 0.42) fitted on the 0.70 Athens Suburb noon capture, alpha test 80.
Four 0.70 scenes without a .grs (1701003, 1702003, 1703002, 1703003; the client grows those from the mesh) have none.

AgentBridge: `water 0|1|2`, `refl 0|1`, `fps [n]`, `res w h`; tuning globals `_VcoEnhFres`, `_VcoEnhDeep`,
`_VcoEnhAbsorb`, `_VcoWakeAmp`, `_VcoWaterDebug 1..4` (reflection / under-water / fresnel / foam).
Measured (player, this machine): ~0.9 ms per frame Enhanced and High at 1920x1080 and 1024x768 (Original 0.7 ms).

## License

The OpenVCO 2007 Unity client is licensed under the GNU General Public License v3.0 (see LICENSE), because it includes code ported from the Storm Engine (https://github.com/storm-devs/storm-engine, GPL-3.0). Ported files carry a header naming their Storm source. Original game assets are not part of this repository; they are read at runtime from the user's own client install.

## Storm Engine ports (2026-12-08)

VCO's engine is a fork of the DX8-era Storm Engine 2.x (VCO/STORM_ENGINE_ANALYSIS.md). Parts of the Unity runtime are
ported from **Storm Engine** (https://github.com/storm-devs/storm-engine, GPL-3.0; this client is GPL-3.0, see LICENSE);
each ported file names its Storm sources in its header. The typed data comes from OpenVCO.Formats (clean-room readers in
the server repo, no Storm code there). Screenshots: VCO/audit/screenshots/107-storm-port.

- **Particles** (World/Sea/ParticleFx.cs, StormParticles.cs; sea_foam seafoam_ps.cpp): particles.ini systems run with
  Storm's ini-particle integration (ms, speed m/ms x key_pspeed, weight x gravity sink, spin/angle/wind curves, implicit
  (0,0) curve start, +-dev/2, one particle per emission interval, nonstopemit); emitters point along the spawn rotation's
  up axis; Particles.sha blends; opaque-alpha textures (watersplash.tga) use brightness as alpha.
- **GM object flags**: objects without the visible bit 0x1 (142 *_nv collision walls in 0.70) are not drawn.
- **.ani playback** (World/ActorAnimator.cs; action_player_imp.cpp): speed, reverse / pingpong / rpingpong, per-pass
  event masks with normal / reverse / always modes (typed AniFile data).
- **Sun glow, flares, overflow** (World/Sky/SunGlow.cs, Shaders/VcoSunGlow.shader; sun_glow.cpp): scene WEATHERINI
  sections + the hour's iSunGlowEnable / fSunGlowSize / SunGlowColor / sSunGlowTexName; occlusion by the camera solids.
- **Rigging** (World/Sea/ShipRigging.cs; rope/vant/sailone/sail/flag.cpp): rigging.ini tube ropes with sag, vants with
  fRopeQuant ropes + vant.tga ratlines, sail cloth flutter, waving flags. No mast breaking: VCO ships no Mast.dll.
- **Ship rocking** (World/Sea/ShipView.cs; SHIP::ShipRocking): 6 x 6 wave samples, no clamps; **ballistic** cannonballs.
- **.sha -> materials** (Rendering/ShaMaterials.cs; technique.cpp): Technic= blocks set cull, alpha test / ref and
  alpha blending with tfactor alpha (alpha1..9 water / glass) on OpenVCO/SceneUnlit. AgentBridge `sha 0|1`.
- **Ball splash** (World/Sea/BallSplash.cs; t_splash.cpp) on misses; **seagulls** as TSeagulls (t_seagulls.cpp).
- **Lamps** (World/SceneLights.cs; location lights.cpp): group_lamp labels -> lights.ini flicker + jmcorona coronas.
- **Weather**: lightning bolt sprites with bitmask flicker and occluded flash power; rain leaning with the wind.
- **Sound**: 3D effects use 1/d roll-off (gain = min / max(d, min), silent past max).
- **HD textures** Yes/No on SET DISPLAY switches live (VcoAssets.ReloadTextures).
- AgentBridge QA: `fx <names>|scale|dist`, `animplay <id> <clip> [1]`, `sun`, `hd [0|1]`, `ballsplash [d]`, `lamps`,
  `bolt`, `sha 0|1`, `town` (where the strays and children are).
- Not ported yet: blade weapon trails (blade.ini typed, trigger event unknown), sink grid / seafoam hull strips (the
  existing SinkFoam / Flotsam / FoamField stay), fish schools, actor projected shadow, grass Y-cull, seabed split,
  locator facing.

### Conversation window

`UI/Panels/ConversationView.cs` draws the window from the server's `NpcPage` (docs/protocol.md in the server repo); `NpcDialogPanel`
owns it and still draws the classic window when `ConversationWindow` is 1 in openvco.json (Control Panel, Game Controls).
`UI/TalkStage.cs` keeps the camera, the centre messages and the target portrait out of its way. Its wood and paper pictures are our
own work (`Resources/OpenVCO/Conversation`).

With `-agentbridge`: `talkkey <1..9|up|down|enter|back|pageup|pagedown|rows>` presses a key in the window or lists its answers,
`setting <field> <value>` changes one openvco.json field for this run only.

A test build shares its settings folder with the game people play on the same machine. Before its first start run
`python tools/isolate-test-player.py <build>_Data [NAME]`; it then has its own openvco.json, log and saved window size.
