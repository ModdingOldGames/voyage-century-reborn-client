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
UsePreviousAppDir=no
DisableDirPage=no
Compression=lzma2/fast
SolidCompression=yes
OutputBaseFilename=Voyage-Century-Reborn-{#Version}-win-x64
WizardStyle=modern
SetupIconFile=reborn.ico
UninstallDisplayIcon={app}\OpenVCO2007.exe
ExtraDiskSpaceRequired=5100000000

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion

[Icons]
Name: "{userprograms}\Voyage Century Reborn"; Filename: "{app}\OpenVCO2007.exe"; WorkingDir: "{app}"; Check: not WizardNoIcons

Name: "{userprograms}\Voyage Century Reborn HD Generator"; Filename: "{app}\Tools\GenerateHD.exe"; WorkingDir: "{app}"; Check: not WizardNoIcons

[Code]
var Sources, HDSource: TInputDirWizardPage;
    Textures: TInputOptionWizardPage;
    ImportFailed: Boolean;

procedure InitializeWizard;
begin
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
  Result := (PageID = HDSource.ID) and (Textures.SelectedValueIndex <> 2);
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
  if (V = '') or not (DirExists(V + '\resource\animation_new') or DirExists(V + '\voyage\resource\animation_new')) then
    Result := 'Select the original 0.70 voyage folder.';
  if (Textures.SelectedValueIndex = 2) and ((H = '') or not FileExists(H + '\hd-manifest.tsv')) then
    Result := 'Select the unpacked HD pack or choose a different texture option.';
  if FileExists(D + '\installed.local') or DirExists(D + '\Server') or DirExists(D + '\GameData') or FileExists(D + '\openvco.json') then
    Result := 'Install into a fresh folder to preserve your existing game and saves.';
end;

procedure CurStepChanged(Step: TSetupStep);
var Code: Integer; H, Params: String;
begin
  if Step <> ssPostInstall then exit;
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
