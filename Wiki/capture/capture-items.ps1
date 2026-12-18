<#
.SYNOPSIS
Handbook pictures: runs the item capture of a release player (OpenVCO.Game.ItemCapture) on the manifest that
Wiki/Export wrote (items, ships, NPC ships, creatures, skill and stunt icons), then turns the captures into the handbook's WebP pictures and
images.js (package.py).

.DESCRIPTION
The player reads your own 0.70 install (-Voyage) and draws every item the way the game does: in a cell of the bag window
and, for clothes, hats, weapons and tools, worn by a plain character; each skill and stunt icon in its box of the Skill
Tutor or development-route window, and those windows whole. Nothing is copied from the install; the handbook
gets screenshots only. The player opens a 1024 x 768 window for the run (the bag is read from the screen) and closes when
it is done. Pictures already in -Work are kept, so a stopped run continues where it ended; use a fresh -Work for a new
release.

.EXAMPLE
pwsh Wiki/capture/capture-items.ps1 -Player C:\Builds\Reborn-rc8\Win64\OpenVCO2007.exe -Manifest C:\Builds\Reborn-rc8\capture\manifest.tsv -Site C:\Builds\Reborn-rc8\site
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Player,
    [Parameter(Mandatory)][string]$Manifest,
    [Parameter(Mandatory)][string]$Site,
    [string]$Work,
    [string]$Voyage = $env:VCO_CLIENT_PATH,
    [double]$BudgetMB = 150,
    [int]$TimeoutMinutes = 90
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$Player = (Resolve-Path -LiteralPath $Player).Path
$Manifest = (Resolve-Path -LiteralPath $Manifest).Path
if (!$Work) { $Work = Join-Path (Split-Path $Manifest) 'pictures' }
$Work = [IO.Path]::GetFullPath($Work)
if (!$Voyage -or !(Test-Path -LiteralPath "$Voyage/resource")) { throw 'Set VCO_CLIENT_PATH (or -Voyage) to your English 0.70 voyage directory.' }
$Voyage = (Resolve-Path -LiteralPath $Voyage).Path
[void][IO.Directory]::CreateDirectory($Work)
Remove-Item -LiteralPath "$Work/done.txt" -ErrorAction SilentlyContinue
$list = '-itemCapture', $Manifest, $Work, '-itemCaptureClient', $Voyage,
        '-screen-fullscreen', '0', '-screen-width', '1024', '-screen-height', '768', '-logFile', "$Work/player.log"
$line = ($list | ForEach-Object { '"' + $_ + '"' }) -join ' '
$process = Start-Process -FilePath $Player -ArgumentList $line -PassThru
if (!$process.WaitForExit($TimeoutMinutes * 60000)) { $process.Kill(); throw "Item capture did not finish in $TimeoutMinutes minutes; see $Work/player.log" }
$done = if (Test-Path -LiteralPath "$Work/done.txt") { (Get-Content -LiteralPath "$Work/done.txt" -Raw).Trim() } else { '' }
if (!$done -or $done.StartsWith('error')) { throw "Item capture failed ($done); see $Work/player.log" }
Write-Host "Item capture: $done"
python "$PSScriptRoot/package.py" $Work $Site --budget-mb $BudgetMB
if ($LASTEXITCODE) { throw 'Packaging the item pictures failed.' }
if (Select-String -Quiet -Path "$Site/images.js" -Pattern '(?i)[a-z]:[\\/]+users[\\/]+|/home/|/Users/') { throw 'Unexpected private data in images.js' }
