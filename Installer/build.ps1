[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$Output,
    [string]$Server = (Join-Path $PSScriptRoot '../../vco-server-emulator'),
    [string]$Voyage = $env:VCO_CLIENT_PATH,
    [string]$Unity = $env:UNITY_EDITOR,
    [string]$Compiler = $env:ISCC,
    [switch]$WikiOnly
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
dotnet run --project "$Client/Wiki/Export" -c Release "-p:ServerRoot=$Server" -- $Server $site $Version $sha
if ($LASTEXITCODE) { throw 'Handbook export failed.' }
Copy-Item "$Client/Wiki/site/*" $site
Copy-Item "$Client/Assets/OpenVCO/Branding/Resources/reborn-logo.png" "$site/logo.png"
if (Select-String -Quiet -Path "$site/data.js" -Pattern '(?i)[a-z]:[\\/]+users[\\/]+|/home/|/Users/|github_pat_|-----BEGIN .*PRIVATE KEY') { throw 'Unexpected private data in wiki' }
if ($WikiOnly) { return }
if (!$Unity -or !(Test-Path $Unity)) { throw 'Set UNITY_EDITOR to the Unity 6000.4.3f1 editor.' }
if (!$Compiler) { $Compiler = "$env:LocalAppData/Programs/Inno Setup 6/ISCC.exe" }
if (!(Test-Path $Compiler)) { throw 'Set ISCC to the Inno Setup 6 compiler.' }
# Refresh the exact four shared libraries, without absolute paths in embedded debug records.
foreach ($lib in 'OpenVCO.Bots','OpenVCO.Formats') {
    dotnet build "$Server/src/$lib" -c Release --artifacts-path "$Output/compiler/shared" --no-incremental -p:DebugType=None -p:DebugSymbols=false -o "$Output/shared"
    if ($LASTEXITCODE) { throw "Library build failed for $lib" }
}
foreach ($lib in 'OpenVCO.Bots','OpenVCO.Client','OpenVCO.Protocol','OpenVCO.Formats') {
    Copy-Item "$Output/shared/$lib.dll" "$Client/Assets/Plugins/OpenVCO/"
}
foreach ($rid in 'win-x64','linux-x64','osx-x64','osx-arm64') {
    $reuse = @()
    if ($rid -eq 'osx-arm64') { $reuse = @('--reuse-player') }
    python "$PSScriptRoot/release.py" $rid --version $Version --out $Output --server $Server --unity $Unity --iscc $Compiler @reuse
    if ($LASTEXITCODE) { throw "Packaging failed for $rid" }
}
$assets = @(Get-ChildItem "$Output/dist/" -File)
if ($assets.Count -ne 4) { throw 'Expected four platform packages.' }
$assets | ForEach-Object { (Get-FileHash $_.FullName).Hash.ToLowerInvariant() + '  ' + $_.Name } | Set-Content "$Output/dist/SHA256SUMS" -Encoding ascii
