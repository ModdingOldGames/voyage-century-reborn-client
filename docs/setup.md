# Install and play on a PC

Voyage Century Online: Reborn is a game program and its own small server. Both run on your PC, offline. On Windows the easiest way is the **launcher**: [download Voyage-Century-Reborn-Launcher.exe](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases/latest/download/Voyage-Century-Reborn-Launcher.exe). The other packages are on the [latest release](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases/latest) page (older versions: [all releases](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases)). A video guide for Windows: [How to install and update Voyage Century Online: Reborn on Windows](https://www.youtube.com/watch?v=5_66MqyydO0).

- [What you need](#what-you-need)
- [Windows: with the launcher](#windows-with-the-launcher) (the easy way)
- [Windows: with the setup file](#windows-with-the-setup-file)
- [Update an older version](#update-an-older-version), also from rc10
- [Linux and macOS](#linux-and-macos)

## What you need

- **Windows 10 or 11 (64-bit)**, Linux x64 or macOS.
- **The original game: English Voyage Century Online 0.70.** On Windows, the launcher can unpack it for you from the file on ModDB, so you don't have to install it first. For the setup file, Linux and macOS, [download it from ModDB](https://www.moddb.com/games/voyage-century-online/downloads/game-client-0-70) and install it yourself. Later Bounty Bay Online versions do not work.
- **Free disk space on a fast drive.** These are estimates with some reserve:

| What you do | Free space |
| --- | --- |
| Launcher, and it gets the original game from ModDB | about **15 GB** while installing |
| Launcher, and you already have the original game | about **9 GB** while installing |
| Setup file, original textures | about **6 GB** (without the original game and the downloads) |
| HD textures made on your PC | about **7 GB** more |
| A full HD pack that you import | about **12 GB** more |

You don't need Unity, .NET, an account or a payment.

## Windows: with the launcher

1. Download [Voyage-Century-Reborn-Launcher.exe](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases/latest/download/Voyage-Century-Reborn-Launcher.exe) and start it. If Windows says *Windows protected your PC*: the program is not signed with a paid certificate. Check that it came from our release page, then click **More info** and **Run anyway**. Do not turn off SmartScreen or your antivirus.
2. Choose a folder outside Program Files, or keep the suggested one (`Games\Voyage Century Reborn` in your user folder). The game goes into its `Reborn` subfolder.
3. Give it the original game. Either select the folder of your 0.70 installation (a green **OK** appears), or click **Open the ModDB download page** and download `vc_setup_0.70.exe` with your browser. Don't start that file. The launcher finds it in your Downloads folder.
4. Click **Install** and wait several minutes, until the launcher opens again.
5. Click **Start Game**. From now on, start **Voyage Century Reborn** from the Windows Start menu. Continue with [First voyage](#first-voyage).

The game starts with the original textures. Language and HD textures are in the launcher's **Options**. More: [the launcher](launcher.md).

## Windows: with the setup file

1. Install the original 0.70 game and remember its folder.
2. Download the file ending in `win-x64.exe` from the [latest release](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases/latest). To check it, download `SHA256SUMS` too, run `Get-FileHash .\Voyage-Century-Reborn-*-win-x64.exe` in PowerShell and compare the number with the file's line in `SHA256SUMS`. For the launcher, use `Get-FileHash .\Voyage-Century-Reborn-Launcher.exe`.
3. Start it and choose **New installation**.
4. Choose a new folder in your user account, outside Program Files. The suggested one is `%LOCALAPPDATA%\Programs\Voyage Century Reborn` (the launcher suggests another folder; both work). A second installation in another folder gets its own Start menu entry and uninstall entry, named after its folder.
5. Select the original game's `voyage` folder (the one with `resource/ini`, `resource/UI`, `resource/MODELS` and `resource/animation_new`) or the folder above it. A junction, symbolic link or subst drive also works.
6. **Texture quality:** keep **Original textures**, or choose **Generate HD** (made in the background after setup) or **Import** (needs an unpacked pack).
7. **Additional tasks:** keep *Create a Start menu entry*. *Play without launcher* adds a second shortcut that starts the game directly.
8. Click **Install**. Setup copies the game files and builds your world. It does not start the old game or copy old login data. When it is done, `import.log` in the folder ends with **Ready**. If it fails, read that file before you try again in a new folder.
9. On the last page, leave *Open the Voyage Century Reborn launcher* ticked and click **Finish**. In the launcher, click **Start Game**. `OpenVCO2007.exe` in the folder is the launcher; the game itself is `Reborn Game.exe`.

## Update an older version

**With the launcher.** When there is a new version, the launcher says so. Close the game and click **Update**.

**From 0.1.0-rc10 or older.** These versions have no launcher. Close the game, download the [new launcher](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases/latest/download/Voyage-Century-Reborn-Launcher.exe) and start it. It finds the old version and asks whether to update it: click **Update now**. If it doesn't find it, type or browse to your Reborn folder as the install folder and click **Install**; it then asks the same.

**By hand** (also Linux and macOS):

1. Close the game, the local server and the HD generator. Leave the old installation where it is.
2. Windows: start the new `win-x64.exe`. Linux and macOS: extract the new archive outside the game folder and run the installer as described below.
3. Choose **Update an older version** (option **2** on Linux and macOS). Select the **existing Reborn folder**, the one with `installed.local`, `openvco.json`, `GameData` and `Server`. On Windows it also holds `OpenVCO2007.exe`.
4. Wait until setup has built the world again, then start the game as before and log in with the same account. On Windows the old shortcut now opens the launcher; click **Start Game** there.

Setup keeps accounts, characters, bots, guilds, market data, settings, model packs and installed HD textures. It backs up save files, settings and replaced program files in a dated folder under `Backups`. Keep that folder private. Back up any manual edits to shipped files in `Server/data/game` separately. Those definitions are updated with the server. Your `Server/config/emulator.json` is kept as it is: setup only adds settings introduced by the new version and leaves every existing value unchanged.

You do not need to import 0.70 again. This option is for complete installer-based copies on the same platform. For a development checkout, an incomplete installation or a different platform, use a separate new installation. If an update fails, read `update.log` and keep the backup before retrying.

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

The generator uses [Real-ESRGAN](https://github.com/xinntao/Real-ESRGAN/releases/tag/v0.2.5.0) with Vulkan and saves up to 2× resolution (2048 pixels per side maximum) as compressed DDS files with mipmaps. It keeps transparency separate and skips UI textures. It first tries a tiny picture on the graphics card. If the card fails there or later, or stops responding, the generator switches to conventional Lanczos scaling on the CPU for the rest of the run. Check the engine shown in the panel. Try a preview before starting a large job.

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
