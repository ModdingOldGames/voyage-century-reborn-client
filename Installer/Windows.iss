#ifndef Payload
#error Specify /DPayload and /DVersion
#endif
[Setup]
AppName=Voyage Century Reborn
AppVersion={#Version}
AppId=VoyageCenturyReborn
DefaultDirName={localappdata}\Programs\Voyage Century Reborn
DisableProgramGroupPage=yes
AllowNoIcons=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UsePreviousAppDir=yes
DirExistsWarning=no
CloseApplications=no
RestartApplications=no
DisableDirPage=no
Compression=lzma2/fast
SolidCompression=yes
OutputBaseFilename=Voyage-Century-Reborn-{#Version}-win-x64
WizardStyle=modern
SetupIconFile=reborn.ico
UninstallDisplayIcon={app}\OpenVCO2007.exe
ExtraDiskSpaceRequired=5100000000

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion; Check: not Updating
Source: "{#Payload}\*"; DestDir: "{tmp}\payload"; Flags: recursesubdirs createallsubdirs ignoreversion deleteafterinstall; Check: Updating

[Icons]
Name: "{userprograms}\Voyage Century Reborn"; Filename: "{app}\OpenVCO2007.exe"; WorkingDir: "{app}"; Check: not WizardNoIcons

Name: "{userprograms}\Voyage Century Reborn HD Generator"; Filename: "{app}\Tools\GenerateHD.exe"; WorkingDir: "{app}"; Check: not WizardNoIcons

[Code]
var Sources, HDSource: TInputDirWizardPage;
    InstallMode, Textures: TInputOptionWizardPage;
    ImportFailed: Boolean;

function Updating: Boolean;
begin
  Result := InstallMode.SelectedValueIndex = 1;
end;

procedure InitializeWizard;
begin
  InstallMode := CreateInputOptionPage(wpWelcome, 'Installation type', 'Install a new game or update your existing game.',
    'Close the player, server and HD generator before updating. Select the existing Reborn folder on the next page. Setup backs up characters, bots and settings and reuses the installed textures.', True, False);
  InstallMode.Add('New installation');
  InstallMode.Add('Update an older version');
  InstallMode.SelectedValueIndex := 0;
  if ExpandConstant('{param:UPDATE|0}') = '1' then InstallMode.SelectedValueIndex := 1;
  Sources := CreateInputDirPage(wpSelectDir, 'Import game files', 'Use your own English 0.70 installation.',
    'Select the voyage folder or its parent.',
    False, '');
  Sources.Add('Voyage Century Online 0.70');
  Sources.Values[0] := ExpandConstant('{param:VOYAGE|}');
  Textures := CreateInputOptionPage(Sources.ID, 'Texture quality', 'Choose how to display textures.',
    'You can start or pause generation later in Settings > Generate HD. Local generation can take hours. The game is playable during processing.', True, False);
  Textures.Add('Original textures');
  Textures.Add('Generate HD offline in the background (allow 7 GB extra)');
  Textures.Add('Import an existing OpenVCO-HD pack (about 12 GB extra)');
  Textures.SelectedValueIndex := 0;
  HDSource := CreateInputDirPage(Textures.ID, 'Import HD textures', 'Select your unpacked OpenVCO-HD folder.',
    'This folder must contain hd-manifest.tsv.', False, '');
  HDSource.Add('OpenVCO-HD');
  HDSource.Values[0] := ExpandConstant('{param:HD|}');
  if HDSource.Values[0] <> '' then Textures.SelectedValueIndex := 2
  else if ExpandConstant('{param:GENERATEHD|0}') = '1' then Textures.SelectedValueIndex := 1;
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := ((PageID = HDSource.ID) and (Textures.SelectedValueIndex <> 2)) or
    (Updating and ((PageID = Sources.ID) or (PageID = Textures.ID) or (PageID = HDSource.ID)));
end;

function HDPath: String;
begin
  Result := '';
  if Textures.SelectedValueIndex = 2 then Result := HDSource.Values[0];
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var V, D, H: String;
begin
  V := Sources.Values[0];
  D := WizardDirValue;
  H := HDPath;
  Result := '';
  if Updating then
  begin
    if not (FileExists(D + '\installed.local') and FileExists(D + '\OpenVCO2007.exe') and
       FileExists(D + '\Server\VoyageCentury.Server.exe') and FileExists(D + '\openvco.json') and
       FileExists(D + '\Server\config\emulator.json') and FileExists(D + '\Server\data\game\generated\summary.json') and
       DirExists(D + '\GameData\voyage\resource\animation_new')) then
      Result := 'Choose the existing Voyage Century Reborn folder containing OpenVCO2007.exe and installed.local.';
    exit;
  end;
  if (V = '') or not (DirExists(V + '\resource\animation_new') or DirExists(V + '\voyage\resource\animation_new')) then
    Result := 'Select the original 0.70 voyage folder.';
  if (Textures.SelectedValueIndex = 2) and ((H = '') or not FileExists(H + '\hd-manifest.tsv')) then
    Result := 'Select the unpacked HD pack or choose a different texture option.';
  if FileExists(D + '\installed.local') or DirExists(D + '\Server') or DirExists(D + '\GameData') or FileExists(D + '\openvco.json') or FileExists(D + '\OpenVCO2007.exe') then
    Result := 'Use Update an older version for an existing installation or choose a fresh folder.';
end;

procedure CurStepChanged(Step: TSetupStep);
var Code: Integer; H, Params: String;
begin
  if Step <> ssPostInstall then exit;
  if Updating then
  begin
    WizardForm.StatusLabel.Caption := 'Updating Reborn and rebuilding the world. Please wait...';
    Params := '--update "' + RemoveBackslashUnlessRoot(ExpandConstant('{app}')) + '"';
    if not Exec(ExpandConstant('{tmp}\payload\Tools\ImportAssets.exe'), Params, ExpandConstant('{tmp}\payload'), SW_HIDE, ewWaitUntilTerminated, Code)
       or (Code <> 0) then
    begin
      ImportFailed := True;
      SuppressibleMsgBox('Update failed. Close the game, server and HD generator, check update.log in the existing installation and retry.', mbError, MB_OK, IDOK);
      Abort;
    end;
    exit;
  end;
  WizardForm.StatusLabel.Caption := 'Importing assets and generating your local world. This can take several minutes.';
  H := HDPath;
  if H = '' then H := '-';
  Params := '--source "' + RemoveBackslashUnlessRoot(Sources.Values[0]) + '" --hd "' + RemoveBackslashUnlessRoot(H) + '"';
  if not Exec(ExpandConstant('{app}\Tools\ImportAssets.exe'), Params, ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, Code)
     or (Code <> 0) or not FileExists(ExpandConstant('{app}\installed.local')) then
  begin
    ImportFailed := True;
    SuppressibleMsgBox('Asset import failed. Check import.log in the installation folder before retrying in a new folder.', mbError, MB_OK, IDOK);
  end
  else if Textures.SelectedValueIndex = 1 then
  begin
    if not Exec(ExpandConstant('{app}\Tools\GenerateHD.exe'), '--background', ExpandConstant('{app}'), SW_HIDE, ewNoWait, Code) then
      SuppressibleMsgBox('The game is installed. Start the HD generator manually from Settings.', mbInformation, MB_OK, IDOK);
  end;
end;

function GetCustomSetupExitCode: Integer;
begin
  Result := 0;
  if ImportFailed then Result := 10;
end;
