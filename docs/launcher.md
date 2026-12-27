# The Windows launcher

`OpenVCO2007.exe` in a Windows installation is the **launcher**: news, **Start Game**, **Update**, **Options**, **Exit**.
It keeps the file name the game itself had up to 0.1.0-rc10, so the Start menu entry and every shortcut or taskbar pin
made for an older version open the launcher after an update. The game is now `Reborn Game.exe` (with
`Reborn Game_Data`). The same program is on every release page as **`Voyage-Century-Reborn-Launcher.exe`**, a
single file that installs everything on a computer that has neither Reborn nor 0.70 yet. Linux and macOS are unchanged:
install and update them from the `tar.gz` packages ([setup guide](setup.md)).

Source: [Installer/Launcher](../Installer/Launcher) (C#, .NET 9, Windows Forms, self-contained single file). Tests:
[Installer/Launcher.Tests](../Installer/Launcher.Tests) (`dotnet test Installer/Launcher.Tests`).

## Look

When the launcher finds your own Voyage Century Online 0.70 installation, it shows the original 0.70 launcher's frame,
buttons and progress bar. It reads these pictures at run time from that installation's `voyagecentury.exe` (loaded
as data, never run). Nothing of it is shipped with Reborn. Without it the launcher uses a plain dark look. The 0.70 folder
comes from setup (`launcher.json`) or **Options**. When neither knows it, for example after an update from rc10, the
launcher looks in this order: `ClientPath` in `openvco.json` and in `Server\config\emulator.json` (setup points
both at the copy in `GameData`, which has no launcher pictures and is skipped), a 0.70 folder beside the installation,
the Windows uninstall entry for 0.70, then the usual folders on each fixed drive. If it finds nothing, the news panel
says how to choose the folder.

The original picture for the options button reads "Update Settings"; the launcher writes "Options" on it. The button
"Official Website" opens the releases page on GitHub.

The windows grow with the scaling set in Windows (125 %, 150 %, ...), text and layout together. On a small screen they
stop growing when the screen is full, so every button stays in reach.

The news panel shows the GitHub release notes of the newest release (when it is newer than yours) and of the installed
version.

## Start Game

Starts `Reborn Game.exe` in the installation folder, exactly as the Start menu entry used to start the game. The game
starts the local server itself (`AutoStartLocalServer` in `openvco.json`). The launcher then closes. Setup can also add
a **Play without launcher** shortcut (unticked by default) that starts `Reborn Game.exe` directly.

## Update check (the only network access)

When **Check for updates** is on (default), the launcher asks GitHub once at start:
`GET https://api.github.com/repos/ModdingOldGames/voyage-century-reborn-client/releases`. It sends no account, no
cookies and nothing about you or your computer. The only header of its own is the User-Agent
`VoyageCenturyRebornLauncher/<launcher version>`. GitHub sees your IP address, as for any download from the release page.

- **Which updates:** *Released versions (recommended)*, the default, takes releases that GitHub does not mark as
  pre-release. Every release, release candidates included, is published as *Latest*
  ([releasing](releasing.md#publish-on-github)), so this choice sees them all. *Early test builds too* also takes
  releases marked as pre-release.
- **Installed version:** `Reborn Game_Data/StreamingAssets/version.txt` (`version=...`, written by the release
  build), else the version in the installation's uninstall entry.
- **Turn it off:** **Options**, untick **Check for updates when the launcher starts**. The launcher then never contacts
  the network. You can still update by hand with the setup from the release page. The setting is stored in
  `launcher.json` in the installation folder (`"CheckForUpdates": false`).

## Update

**Update** downloads the release's Windows setup to `%LOCALAPPDATA%\Voyage Century Reborn\Updates\<version>`
and installs it only after both checks pass:

1. `SHA256SUMS.minisig` is a valid [minisign](https://jedisct1.github.io/minisign/) signature (Ed25519, prehashed)
   of `SHA256SUMS` by the **release key built into the launcher** ([Installer/reborn-release.pub](../Installer/reborn-release.pub)).
   The trusted comment is signed too.
2. The setup's SHA-256 is the one `SHA256SUMS` lists for it.

A release without `SHA256SUMS.minisig`, with a bad signature or with a setup whose checksum differs is refused with
a message, and a setup that fails the checksum is deleted. Releases before the launcher (rc10 and older) are not signed
and are never installed by it. **Cancel** stops the download. The next **Update** continues it (HTTP range request), and
a setup already downloaded and checked is not fetched again.

Then the launcher:

- refuses while the game, another launcher or the HD generator runs from this folder (it asks you to close them);
- stops this installation's local server if it runs on its own, the way `Stop-Server.cmd` does (the named event
  `OpenVCO.Server.Stop.<ListPort>`: the server saves, then exits). It does this only for a server started from this folder;
- copies itself to `%TEMP%\VoyageCenturyRebornUpdate-*`, closes, and the copy runs the setup silently in update mode
  (`/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /UPDATE=1 /DIR=<installation>`). As with a manual update, setup keeps
  `Server\data` (accounts, characters, bots, world), `openvco.json`, `launcher.json`, `Server\config\emulator.json`
  (it only gains new settings) and imported textures, and backs them up in `Backups\<date>` first;
- opens the new launcher ("Updated to ..."), and deletes the downloaded setup and the temporary copy.

If setup fails, the installation is rolled back from the backup (see `update.log`) and the old launcher opens again (if there was one).

## Options

- **Check for updates** and **Channel** (above).
- **Language**: the game's language, the same `Language` key of `openvco.json` as the game's own Settings
  (`en`, `de`, `fr`, `es`, `tr`, `zh`).
- **Textures**: original 0.70 textures or HD textures (`GameData\HD`, available once generated or imported;
  `HdTextures` / `HdTexturePath` in `openvco.json`). **HD texture generator...** opens `Tools\GenerateHD.exe`.
- **Profession outfits in shops**: off by default, as in 2007. On, merchants sell the outfits of the five professions for
  silver. It is the key `OutfitVendors` in `openvco.json`, which the local server reads when it starts; while a server
  runs, the window says that a change holds from its next start.
- **0.70 folder**: your own 0.70 installation. It is checked like setup checks it (a junction, symbolic link or subst
  drive is resolved to its target; `resource\ini`, `UI`, `MODELS`, `TEXTURES`, `animation_new` and `sound`
  must exist). The game itself keeps using its copy in `GameData`.

Language, textures and profession outfits are greyed out while the game runs, because the game writes `openvco.json` too.

## The standalone launcher (install from nothing)

`Voyage-Century-Reborn-Launcher.exe` started outside an installation opens **Install Voyage Century Reborn**:

1. **Folder** (default `%USERPROFILE%\Games\Voyage Century Reborn`). Reborn goes to its `Reborn` subfolder and
   downloaded 0.70 files go to `Voyage Century Online 0.70` (setup keeps the 0.70 files and the game apart). The window
   checks free space: about 6.5 GB for Reborn, plus 4.6 GB when the 0.70 files are unpacked, plus the setup download in
   `%LOCALAPPDATA%`.
2. **0.70 game files**, either
   - **an existing English 0.70 installation**, the `voyage` folder or its parent (found automatically when it is
     registered with Windows), or
   - **the original client from ModDB.** ModDB serves
     [Game Client 0.70](https://www.moddb.com/games/voyage-century-online/downloads/game-client-0-70) only through a
     browser (a Cloudflare check, then a mirror page), so the launcher does not download it itself. **Open the ModDB
     download page** opens it in your browser; download `vc_setup_0.70.exe` there. The launcher watches your
     Downloads folder (or use **I have the file...**), checks the file (1,668,340,302 bytes, SHA-256
     `2c8cf3ef9d5b245fe741033ce979fe282ef71b65c1766cbe4ca52b77ad1aee2e`, the same file as ModDB's MD5
     `ad982241b15f6019929b61946ee93a20`) and unpacks its game folder with the built-in
     [innoextract](https://constexpr.org/innoextract/) 1.9 (zlib licence). The old IGG setup is never run and nothing
     is written to the registry. A cancelled or failed unpack leaves no partial folder; your downloaded file is kept.
3. **Download Reborn**: the newest released version's Windows setup, checked with the release signature and checksum as
   for updates (resumable).
4. **Install**: that setup runs silently as a new installation
   (`/VERYSILENT /DIR=<folder>\Reborn /VOYAGE=<0.70 voyage folder>`): the same setup and the same import as a
   manual installation, with Start menu entry and uninstall entry.
5. **Play**: the installed launcher (`Reborn\OpenVCO2007.exe`) opens. From then on it is the launcher described above.

If Reborn is already installed (an uninstall entry, a suggested folder, or the folder you choose), the standalone launcher
offers to open that installation's launcher. **An installation from before the launcher (0.1.0-rc10 and older)** has none:
its `OpenVCO2007.exe` is the game. The standalone launcher offers to **update** it instead: it downloads the newest
release, checks it and runs the setup in update mode as described under [Update](#update), with characters, bots and
settings kept. If that update fails, the old game is unchanged and is not started.

**Cancel** stops a download or the unpack; **Install** again continues where it stopped (an unpacked 0.70 folder and a
checked setup download are reused). The Reborn setup itself cannot be interrupted once it runs.

## Uninstall

Windows **Settings → Apps → Voyage Century Reborn → Uninstall** removes the program files, including those an update
added (`Reborn Game.exe`, `Reborn Game_Data`, the old `OpenVCO2007_Data`, `launcher.json`). It then asks whether to
also delete your characters, bots, settings, backups and the copied 0.70 files (default **No**, keep them for a later
installation). A silent uninstall keeps them unless `/DELETEDATA=1` is given. A 0.70 folder unpacked by the
standalone launcher is outside the Reborn folder and stays; delete it by hand when you no longer need it.

## Release signing

See [releasing](releasing.md#release-signing): the release key, how `build.ps1` signs `SHA256SUMS`, and how to back
the key up.
