[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$Output,
    [string]$Server = (Join-Path $PSScriptRoot '../../vco-server-emulator'),
    [string]$Voyage = $env:VCO_CLIENT_PATH,
    [string]$Unity = $env:UNITY_EDITOR,
    [string]$Compiler = $env:ISCC,
    [switch]$WikiOnly,
    # with -WikiOnly: a release player (OpenVCO2007.exe) for the handbook's item pictures; a full build uses its own
    [string]$CapturePlayer,
    # the guides' in-game screenshots (PNG files named as the guides' shot: links); kept outside git
    [string]$GuideShots = $env:REBORN_GUIDE_SHOTS,
    # minisign-format release key (Installer/sign.py); its password comes from REBORN_SIGNING_PASSWORD or <key>.password.
    # Keep it outside every repository; docs/releasing.md "Release signing".
    [string]$SigningKey = $(if ($env:REBORN_SIGNING_KEY) { $env:REBORN_SIGNING_KEY } else { Join-Path $HOME '.reborn-signing/reborn-release.key' })
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$Client = (Resolve-Path "$PSScriptRoot/..").Path
$Server = (Resolve-Path $Server).Path
$Output = [IO.Path]::GetFullPath($Output)
if ($Version -notmatch '^\d+\.\d+\.\d+(-[a-zA-Z0-9.-]+)?$') { throw 'Invalid version' }
if (!(Test-Path -LiteralPath "$Voyage/resource/animation_new")) { throw 'Set VCO_CLIENT_PATH to your English 0.70 voyage directory.' }
$env:VCO_CLIENT_PATH = (Resolve-Path $Voyage).Path
$expected = (Get-Content "$PSScriptRoot/server-revision.txt" -Raw).Trim()
$sha = git -C $Server rev-parse HEAD
if ($sha -ne $expected -or (git -C $Server status --porcelain --untracked-files=normal)) { throw 'Use the clean server revision in Installer/server-revision.txt.' }
if (Test-Path -LiteralPath $Output) { throw 'Use a fresh output directory.' }
[void][IO.Directory]::CreateDirectory($Output)
& "$Server/tools/build-content.ps1" -ClientPath $env:VCO_CLIENT_PATH
if ($LASTEXITCODE) { throw 'Content generation failed.' }
$site = Join-Path $Output 'site'
$manifest = Join-Path $Output 'capture/manifest.tsv'
# the handbook online (gh-pages), for the export's check that no section shrinks unnoticed (docs/releasing.md "Handbook check")
$online = Join-Path $Output 'online-data.js'
git -C $Client fetch -q origin gh-pages
if ($LASTEXITCODE) { throw 'Could not fetch gh-pages for the handbook check.' }
Start-Process git -ArgumentList '-C', $Client, 'show', 'FETCH_HEAD:data.js' -RedirectStandardOutput $online -NoNewWindow -Wait
if (!(Test-Path -LiteralPath $online) -or (Get-Item -LiteralPath $online).Length -eq 0) { throw 'No data.js on gh-pages for the handbook check.' }
dotnet run --project "$Client/Wiki/Export" -c Release "-p:ServerRoot=$Server" -- $Server $site $Version $sha $manifest --online $online
if ($LASTEXITCODE) { throw 'Handbook export failed.' }
Copy-Item "$Client/Wiki/site/*" $site
Copy-Item "$Client/Assets/OpenVCO/Branding/Resources/reborn-logo.png" "$site/logo.png"
# Guide screenshots (Wiki/capture/guide-shots.py): the guides list them in guide-shots.txt
if ($GuideShots) {
    python "$Client/Wiki/capture/guide-shots.py" $site $GuideShots
    if ($LASTEXITCODE) { throw 'Guide screenshots failed.' }
} else { Write-Warning 'No -GuideShots: the guides have no screenshots.' }
Remove-Item "$site/guide-shots.txt"
if (Select-String -Quiet -Path "$site/data.js" -Pattern '(?i)[a-z]:[\\/]+users[\\/]+|/home/|/Users/|github_pat_|-----BEGIN .*PRIVATE KEY') { throw 'Unexpected private data in wiki' }
# Item pictures (in-game captures, Wiki/capture): made by a release player, so a full build adds them after packaging
function Add-ItemPictures([string]$player) {
    & "$Client/Wiki/capture/capture-items.ps1" -Player $player -Manifest $manifest -Site $site -Voyage $env:VCO_CLIENT_PATH
}
if ($WikiOnly) {
    if ($CapturePlayer) { Add-ItemPictures $CapturePlayer } else { Write-Warning 'No -CapturePlayer: the handbook has no item pictures.' }
    return
}
if (!$Unity -or !(Test-Path $Unity)) { throw 'Set UNITY_EDITOR to the Unity 6000.4.3f1 editor.' }
if (!$Compiler) { $Compiler = "$env:LocalAppData/Programs/Inno Setup 6/ISCC.exe" }
if (!(Test-Path $Compiler)) { throw 'Set ISCC to the Inno Setup 6 compiler.' }
if (!(Test-Path -LiteralPath $SigningKey)) { throw "Release signing key not found ($SigningKey). See docs/releasing.md, Release signing." }
# Refresh the exact four shared libraries, without absolute paths in embedded debug records.
foreach ($lib in 'OpenVCO.Bots','OpenVCO.Formats') {
    dotnet build "$Server/src/$lib" -c Release --artifacts-path "$Output/compiler/shared" --no-incremental -p:DebugType=None -p:DebugSymbols=false -o "$Output/shared"
    if ($LASTEXITCODE) { throw "Library build failed for $lib" }
}
foreach ($lib in 'OpenVCO.Bots','OpenVCO.Client','OpenVCO.Protocol','OpenVCO.Formats') {
    Copy-Item "$Output/shared/$lib.dll" "$Client/Assets/Plugins/OpenVCO/"
}
# The item models' texture packs, made from their PNGs and not in git (docs/item-models.md): the player build stops without them
dotnet run --project "$Client/tools/ItemModelCheck" -c Release -- textures "$Client/Assets/StreamingAssets/ItemModels"
if ($LASTEXITCODE) { throw 'Item model textures failed.' }
# the same for the pictures our own rooms share (Rooms/pictures)
dotnet run --project "$Client/tools/ItemModelCheck" -c Release -- textures "$Client/Assets/StreamingAssets/Rooms"
if ($LASTEXITCODE) { throw 'Room textures failed.' }
foreach ($rid in 'win-x64','linux-x64','osx-x64','osx-arm64') {
    $reuse = @()
    if ($rid -eq 'osx-arm64') { $reuse = @('--reuse-player') }
    python "$PSScriptRoot/release.py" $rid --version $Version --out $Output --server $Server --unity $Unity --iscc $Compiler @reuse
    if ($LASTEXITCODE) { throw "Packaging failed for $rid" }
}
Add-ItemPictures "$Output/Win64/OpenVCO2007.exe"
$assets = @(Get-ChildItem "$Output/dist/" -File)
# four platform packages and the standalone Windows launcher (Voyage-Century-Reborn-Launcher.exe)
if ($assets.Count -ne 5) { throw 'Expected four platform packages and the launcher.' }
# LF line endings (sha256sum -c on Linux and macOS reads a CRLF file's names with a trailing CR)
$sums = ($assets | ForEach-Object { (Get-FileHash $_.FullName).Hash.ToLowerInvariant() + '  ' + $_.Name }) -join "`n"
[IO.File]::WriteAllText("$Output/dist/SHA256SUMS", $sums + "`n", [Text.Encoding]::ASCII)
# SHA256SUMS.minisig: the launcher installs an update only when this signature by the release key checks out
python "$PSScriptRoot/sign.py" sign --key $SigningKey --trusted-comment "Voyage Century Reborn $Version SHA256SUMS" "$Output/dist/SHA256SUMS"
if ($LASTEXITCODE) { throw 'Signing SHA256SUMS failed.' }
python "$PSScriptRoot/sign.py" verify --pub "$PSScriptRoot/reborn-release.pub" "$Output/dist/SHA256SUMS"
if ($LASTEXITCODE) { throw 'SHA256SUMS.minisig does not verify with Installer/reborn-release.pub.' }
