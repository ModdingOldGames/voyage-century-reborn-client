# Install and play on a PC

Voyage Century Reborn runs a Unity player and a separate local server. One machine can host both. Make a backup of any existing Server/data folder before testing a new release. These instructions assume a fresh installation.

## What to bring

- **English Voyage Century Online 0.70.** If you don’t already have it, [download the original 0.70 client from ModDB](https://www.moddb.com/games/voyage-century-online/downloads/game-client-0-70) and install it before running Reborn setup. When prompted, select the `voyage` folder containing `resource/animation_new`, `resource/ini`, `resource/UI` and `resource/MODELS`. Later Bounty Bay Online installations are incompatible.
- Optional unpacked **OpenVCO-HD**. Select the directory containing both `hd-manifest.tsv` and `resource/TEXTURES`. If you have an archive, extract it first. There are no HD textures in these installers.
- A fast writable drive. Allow 6 GB for the base install or about 18 GB with the full HD set on a typical NTFS volume. Large allocation units can use much more space. The importer copies tens of thousands of small files. Keep the original data and destination in different folders.
- The package for your system and SHA256SUMS from the same [release](https://github.com/ModdingOldGames/voyage-century-reborn-client/releases). No Unity editor or .NET SDK is required to play. These test builds are unsigned. Verify the source and checksum before installing. Do not turn off platform security checks.

## Windows x64

1. In PowerShell, run `Get-FileHash .\Voyage-Century-Reborn-<version>-win-x64.exe` after substituting the downloaded filename. Compare SHA-256 with the published checksum.
2. Run the setup EXE. Choose a new directory under your user account, outside Program Files. Select the original voyage folder or its parent. For original textures, leave **Import OpenVCO-HD textures** unchecked. To use HD, check that box and select the unpacked pack on the next page.
3. Wait for setup to copy game resources and shaders, generate server data and import the textures. It does not launch Core.exe or copy the original login information. A successful import ends with **Ready** in `import.log`. If it fails, check that file before retrying in a new directory.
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

Type absolute paths at the prompts, without surrounding quotes. Enter selects the default destination, then supply the original voyage path and optional HD path. Start `./OpenVCO2007.x86_64` or open `OpenVCO2007.app` in the installed directory. Keep Server, Tools, GameData, installed.local and openvco.json beside the player. A privately built unsigned Mac app may need review in Privacy & Security. Public Mac distributions should be signed and notarized.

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

For a fresh release, install alongside the previous copy. Back up the old data first. Migrate compatible saves only, leaving the new data/game and generated tables intact. Uninstallers can leave locally created assets and saves behind. Inspect those folders before reclaiming disk space. Send only a small redacted excerpt from import.log, Server/logs or the Unity player log when reporting issues.

For a **development checkout**, Unity uses the regular persistent settings under `%USERPROFILE%/AppData/LocalLow/DefaultCompany/OpenVCO2007Client` on Windows. The separate installed profile is selected by the installed.local marker.
