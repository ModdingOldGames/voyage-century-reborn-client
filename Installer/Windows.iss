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

[Code]
var Sources, HDSource: TInputDirWizardPage;
    UseHD: TNewCheckBox;
    ImportFailed: Boolean;

procedure InitializeWizard;
begin
  Sources := CreateInputDirPage(wpSelectDir, 'Import game files', 'Use your own English 0.70 installation.',
    'Select the voyage folder or its parent. Use the original textures or import an optional HD pack.',
    False, '');
  Sources.Add('Voyage Century Online 0.70');
  Sources.Values[0] := ExpandConstant('{param:VOYAGE|}');
  UseHD := TNewCheckBox.Create(Sources);
  UseHD.Parent := Sources.Surface;
  UseHD.Top := Sources.Edits[0].Top + Sources.Edits[0].Height + ScaleY(16);
  UseHD.Width := Sources.SurfaceWidth;
  UseHD.Caption := 'Import OpenVCO-HD textures (about 12 GB extra)';
  HDSource := CreateInputDirPage(Sources.ID, 'Import HD textures', 'Select your unpacked OpenVCO-HD folder.',
    'This folder must contain hd-manifest.tsv. Go back and clear the HD option to use original textures.', False, '');
  HDSource.Add('OpenVCO-HD');
  HDSource.Values[0] := ExpandConstant('{param:HD|}');
  UseHD.Checked := HDSource.Values[0] <> '';
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := (PageID = HDSource.ID) and not UseHD.Checked;
end;

function HDPath: String;
begin
  Result := '';
  if UseHD.Checked then Result := HDSource.Values[0];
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
  if (H <> '') and not FileExists(H + '\hd-manifest.tsv') then
    Result := 'Select the unpacked HD pack or clear the HD option.';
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
  end;
end;

function GetCustomSetupExitCode: Integer;
begin
  Result := 0;
  if ImportFailed then Result := 10;
end;
