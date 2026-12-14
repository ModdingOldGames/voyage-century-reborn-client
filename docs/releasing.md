# Release checklist

The client checkout owns [the workflow](../.github/workflows/release.yml), [the installer](../Installer) and [the handbook](../Wiki). The file [server-revision.txt](../Installer/server-revision.txt) pins the matching server commit. The build always regenerates world data, then loads the server's merged rules and quest book. Only a public table projection goes to Pages. Original files, dialogue text, credentials, raw generated tables and saves stay on the build machine.

## Repeat a build locally

Use a separate, clean client checkout. Unity projects that are already open in another editor session are locked. Clone the [server](https://github.com/ModdingOldGames/vco-server-emulator) beside the client under the folder name vco-server-emulator. Check out the exact pinned revision. For new releases, review the server changes first and update the pin to the full 40-character commit. The server commit must be available to Actions before the client tag is built.

Install Unity 6000.4.3f1 with Windows, Linux and Mac standalone Mono build support and activate it for the build account. Use Windows x64, PowerShell 7.4+, .NET 9 SDK/runtime, Inno Setup 6, Git and Python 3.10+. Use a private, licensed English 0.70 installation with the same casing as the original. It is read locally to generate the wiki. Do not copy it into either checkout. No HD pack is needed to build. Use a fast NTFS volume with at least 40 GB of working space for temporary data, Unity caches and build output. Leave additional system drive space for the page file, especially when building the universal macOS player.

Run in PowerShell from the client root, using an output path that does not exist yet

```powershell
$env:VCO_CLIENT_PATH = 'C:\Games\Voyage Century Online 0.70\voyage'
$env:UNITY_EDITOR = 'C:\Program Files\Unity\Hub\Editor\6000.4.3f1\Editor\Unity.exe'
$env:ISCC = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
./Installer/build.ps1 -Version 0.1.0-rc1 -Output C:\Builds\Reborn-rc1
```

For just the handbook, use the same command with `-WikiOnly` and a fresh output folder. Open site/index.html locally. The tables work without a web server. Compare several quest rewards, monster HP and ship ticks to the server. Export calls GameData.Load, QuestBook.For, ShipCatalog.Load, SkillRules.SailingTick and the level curves. If a new source field is added, expose it explicitly in [Export/Program.cs](../Wiki/Export/Program.cs). Do not hand-edit data.js.

## Verify the outputs

- **dist** must hold one Windows setup EXE, Linux x64 and macOS Intel and Apple silicon tar archives, plus SHA256SUMS. The Mac app is universal with separate native setup and server binaries in the respective archives. The Unix setup scripts and binaries must retain executable bits.
- **site** must hold the static HTML, CSS, JS, logo and generated data.js with the correct release version and server SHA. The site has no dependency on a running emulator. Check mobile layout, search and pagination.
- Publish only dist and site. The intermediate publish folders can contain generated data. The packager takes explicit binaries, tracked config and data inputs. Never upload the working tree, setup test installation, build logs, character packs or private paths.
- Verify that a clean install in a path containing spaces can reach Athens. Test both a populated HD field and original textures. Check missing or invalid sources, a second installation over a previous save, a return login and shutdown. For an unattended local Windows test, use `/VERYSILENT /NORESTART /DIR="fresh destination" /VOYAGE="voyage folder" /HD="HD folder"`. Omit /HD for original textures. Inspect the installer exit code, installed.local and import.log. A preview package should be tested on its target platform.
- Confirm rights for the upstream server and its bundled libraries before distributing binaries. Review the licenses of data inputs and dependencies. Current automation produces unsigned installers. Sign and notarize for public Mac distribution, then regenerate checksums if any package changes.

## GitHub setup

1. Configure a dedicated trusted Windows x64 self-hosted runner labelled **reborn-build** with the tools and environment variables above. Give the runner read access to the private 0.70 folder outside the workspace. Keep this runner isolated from untrusted jobs, pull requests and forks. Limit retained local workspaces to protect local data.
2. In repository settings configure the **reborn-build**, **release** and **github-pages** environments with trusted reviewer gates and branch/tag protection. Only allow approved release tags for publication. Set Pages → Build and deployment → Source to GitHub Actions. Protect the release workflow and the server revision pin.
3. Manual workflow dispatch creates review artifacts only. Review checksums, disclosures, local asset exclusions and test results. A new approved client tag matching vMAJOR.MINOR.PATCH with an optional suffix triggers the same build. The release job creates or refreshes the tag’s release assets. The Pages deployment follows only on successful release. Do not reuse a published version for different content.
4. Verify all four downloads and [the live handbook](https://moddingoldgames.github.io/voyage-century-reborn-client/). Check its version label and link to the server commit. Announce the release only after those checks.

The original installer does not grant rights to the game data. For HD distribution, the preferred publication is a tool or recipe that builds overrides locally from the player’s own textures. A ready-made pack of upscaled commercial textures needs permission. See the [Nexus Mods submission rules](https://help.nexusmods.com/article/28-file-submission-guidelines) and [mod.io terms](https://mod.io/legal/terms). Neither the wiki nor the release bundle includes this pack.
