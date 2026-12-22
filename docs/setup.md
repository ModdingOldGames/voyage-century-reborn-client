# Install and play on a PC

Voyage Century Reborn runs a Unity player and a separate local server. One machine can host both. Use the package for your operating system from the [latest release](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases/latest) (older builds: [all releases](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases)). Check its SHA-256 against the published checksums. A video guide for Windows: [How to install Voyage Century Online: Reborn on Windows](https://www.youtube.com/watch?v=VDadKLn0xjg).

## Update an older version

1. Close the game, the local server and the HD generator. Keep a separate copy of your saves before testing a release candidate. Leave the existing installation in place.
2. Run the new Windows setup EXE or extract the new Linux or Mac setup archive outside the game folder and run the installer as described below.
3. Choose **Update an older version** (option **2** on Linux and macOS). Select the **existing Reborn installation** containing `installed.local`, `openvco.json`, `GameData` and `Server`. On Windows this is the folder containing `OpenVCO2007.exe`.
4. Wait for setup to rebuild the world tables from the installed game data. Start the game from the same directory and log in with the same account.

Setup keeps accounts, characters, bots, guilds, market data, settings, model packs and installed HD textures. It backs up save files, settings and replaced program files in a dated folder under `Backups`. Keep that folder private. Back up any manual edits to shipped files in `Server/data/game` separately. Those definitions are updated with the server. Your `Server/config/emulator.json` is kept as it is: setup only adds settings introduced by the new version and leaves every existing value unchanged.

You do not need to import 0.70 again. This option is for complete installer-based copies on the same platform. For a development checkout, an incomplete installation or a different platform, use a separate new installation. If an update fails, read `update.log` and keep the backup before retrying.

## What to bring

- **English Voyage Century Online 0.70.** If you don’t already have it, [download the original 0.70 client from ModDB](https://www.moddb.com/games/voyage-century-online/downloads/game-client-0-70) and install it before running Reborn setup. When prompted, select the `voyage` folder containing `resource/animation_new`, `resource/ini`, `resource/UI` and `resource/MODELS`. Later Bounty Bay Online installations are incompatible.
- A fast writable drive. Allow about **6 GB** for Reborn with original textures, **13 GB total** for local HD generation or **18 GB total** with a full imported pack on a typical NTFS volume. These are estimates, excluding the original installation and downloaded installer. Large allocation units can use much more space. Keep the original data and destination in different folders.
- The package for your system and SHA256SUMS from the same [release](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases). No Unity editor or .NET SDK is required to play. These test builds are unsigned. Verify the source and checksum before installing. Do not turn off platform security checks.

## Windows x64

1. In PowerShell, run `Get-FileHash .\Voyage-Century-Reborn-<version>-win-x64.exe` after substituting the downloaded filename. Compare SHA-256 with the published checksum.
2. Run the setup EXE. For a first install, choose **New installation** and a new directory under your user account, outside Program Files. Select the original voyage folder or its parent; a junction, symbolic link or subst drive pointing to it also works. A second installation in another folder gets its own Start menu shortcuts and uninstall entry, named after its folder. On **Texture quality**, choose **Original textures** (default), **Generate HD** or **Import**. Only Import needs an unpacked pack.
3. Wait for setup to copy game resources and shaders, generate server data and finish any pack import. If selected, HD generation starts in the background after a successful import. It does not launch Core.exe or copy the original login information. A successful import ends with **Ready** in `import.log`. If it fails, check that file before retrying in a new directory.
4. Start **Voyage Century Reborn** from Start or open `OpenVCO2007.exe` from the destination.

## Linux and macOS

Use the Linux x64 archive, macOS Apple silicon (osx-arm64) archive or Intel Mac (osx-x64) archive. The Mac player is universal. The server and importer match the chosen architecture. Install the normal platform prerequisites for Unity and a self-contained .NET application, including ICU on Linux. Keep file-name case intact.

From a terminal, verify the SHA-256 with `sha256sum` (Linux) or `shasum -a 256` (macOS), then substitute the actual archive name below.

```sh
tar -xzf "Voyage-Century-Reborn-VERSION-PLATFORM.tar.gz"
cd "Voyage Century Reborn Setup"
# Linux
./Install.sh
# On macOS use ./Install.command instead
```

Type absolute paths at the prompts, without surrounding quotes. For a new installation, select **1**, accept the default destination or enter a new one, then supply the original voyage path. Choose **1** for original textures, **2** to generate HD in the background or **3** to import an unpacked pack. Only option 3 asks for an HD folder. Start `./OpenVCO2007.x86_64` or open `OpenVCO2007.app` in the installed directory. Keep Server, Tools, GameData, installed.local and openvco.json beside the player. A privately built unsigned Mac app may need review in Privacy & Security. Public Mac distributions should be signed and notarized.

## Generate HD textures

Every installer includes the upscaler and model. It works offline on your copy of the game. You don't need Python, a separate model download or an HD pack. Setup leaves your original installation untouched.

1. To try one texture, choose **Original textures** during setup. Open **Settings → Generate HD** at login or **Ctrl+Q → Set Display → Generate HD** in game. If you chose **Generate HD** in setup, the full job is already running. Use this panel to check progress.
2. Click the group name to cycle through all textures, ports and terrain, characters, ships and sails, or other objects and effects. Choose **Preview**, then **View PNG** to compare the original on the left with the result on the right. Preview does not install an override.
3. Choose **Start / Continue**. You can play or close the game while it runs. The job can take hours and uses the GPU. Use **Pause**, **Resume** or **Stop** as needed. Starting again skips completed DDS files and existing PNGs.
4. Restart the game to load the results. After the first successful write, HD is enabled on the next launch. You can disable HD textures in display settings without deleting anything.

The generator uses [Real-ESRGAN](https://github.com/xinntao/Real-ESRGAN/releases/tag/v0.2.5.0) with Vulkan and saves up to 2× resolution (2048 pixels per side maximum) as compressed DDS files with mipmaps. It keeps transparency separate and skips UI textures. If GPU processing fails, it switches to conventional Lanczos scaling on the CPU for the rest of the run. Check the engine shown in the panel. Try a preview before starting a large job.

**Standalone tool.** Open **Voyage Century Reborn HD Generator** from Start or run `Tools\GenerateHD.exe` on Windows. On Linux and macOS run `./Tools/GenerateHD` from the installation directory. The interactive menu supports P to pause, R to resume and Q to stop. For a small test in PowerShell, run

```powershell
.\Tools\GenerateHD.exe --group ports --preview
.\Tools\GenerateHD.exe --group ships --limit 3
```

Groups are `all`, `ports`, `actors`, `ships` and `other`. Add `--cpu` to select Lanczos explicitly. Progress, logs and the last preview are in `GameData/HD-job`. Generated files go in `GameData/HD`. Stop the generator before moving or uninstalling the game.

**Reuse a pack.** If you already have OpenVCO-HD or a previously generated set, choose **Import** and select the unpacked directory containing `hd-manifest.tsv` and `resource/TEXTURES`. No original or upscaled game textures are distributed with Reborn.

## First voyage

Select the local server and **Enter**. In the login box use a new local account name and a unique password. Never use your old IGG credentials. The local emulator creates accounts on first login. Create a captain, choose an appearance, then enter the world. The server starts automatically when needed, and the population fills in after startup. On a slow drive the first load can take a while. Exit the game normally to let its child server save and stop.

### If you want to run the server yourself

1. Close the game. In the installed `openvco.json`, change `AutoStartLocalServer` to false. Keep `OfflineMode` true. Make sure a different server is not using the same ports.
2. In a terminal inside the installation directory run

```powershell
Set-Location Server
.\VoyageCentury.Server.exe --bind 127.0.0.1 --list-port 3000 --game-port 3001 --population 200 --full-bots 20
```

3. Wait for `Ready list=3000 game=3001`. Leave the console open and launch the player. On Unix use `./VoyageCentury.Server` with the same arguments. After leaving the game type `quit` at the console.
4. For a source build or tuning instructions see [the server guide](https://github.com/ModdingOldGames/vco-server-emulator/blob/main/docs/local-server.md).

## Folders and recovery

| File or directory | Purpose |
| --- | --- |
| openvco.json | Local settings, including ClientPath, HdTexturePath, HdTextures, server ports and bot population. Edit only with the game shut down. |
| Server/config/emulator.json | Local server paths and network configuration. |
| Server/data | Back up this directory while offline. It includes local accounts, characters, market and population state. Never share it. |
| Server/data/game/generated | Derived world tables from your own installation. Keep these private. |
| GameData/voyage and GameData/HD | Private imported resources. Keep the install at its original path. |
| Models | Optional [player model packs](custom-player-models.md). No packs ship with the game. |

Uninstallers can leave locally created assets and saves behind. Inspect those folders before reclaiming disk space. Send only a small redacted excerpt from import.log, Server/logs or the Unity player log when reporting issues.

For a **development checkout**, Unity uses the regular persistent settings under `%USERPROFILE%/AppData/LocalLow/DefaultCompany/OpenVCO2007Client` on Windows. The separate installed profile is selected by the installed.local marker.
