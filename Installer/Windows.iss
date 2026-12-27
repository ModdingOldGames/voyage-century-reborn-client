#ifndef Payload
#error Specify /DPayload and /DVersion
#endif
; AppTitle and AppBaseId only change for installer tests, so a test build never touches a real installation's entries
#ifndef AppTitle
#define AppTitle "Voyage Century Reborn"
#endif
#ifndef AppBaseId
#define AppBaseId "VoyageCenturyReborn"
#endif
[Setup]
AppName={#AppTitle}
AppVersion={#Version}
; one uninstall entry and one set of Start menu shortcuts per installation folder (EntryId): a second
; installation in another folder gets its own entry instead of taking over the first one's
AppId={code:EntryId}
UninstallDisplayName={#AppTitle}{code:EntrySuffix} version {#Version}
DefaultDirName={localappdata}\Programs\Voyage Century Reborn
DisableProgramGroupPage=yes
AllowNoIcons=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UsePreviousAppDir=yes
UsePreviousLanguage=no
DirExistsWarning=no
CloseApplications=no
RestartApplications=no
DisableDirPage=no
; the rooms, models and pictures repeat each other over long distances: a dictionary of 256 MB takes about a fifth off the
; package. Setup needs about 256 MB of memory more while it unpacks.
Compression=lzma2/max
LZMADictionarySize=262144
LZMAUseSeparateProcess=yes
LZMANumBlockThreads=1
SolidCompression=yes
OutputBaseFilename=Voyage-Century-Reborn-{#Version}-win-x64
WizardStyle=modern
SetupIconFile=reborn.ico
UninstallDisplayIcon={app}\OpenVCO2007.exe
ExtraDiskSpaceRequired=5100000000
; Inno Setup 6.7 blocks junctions and symbolic links made without elevation (RedirectionGuard), which rejected a
; 0.70 voyage folder given through a link. This setup never elevates (PrivilegesRequired=lowest) and writes only
; to the user's own folders, so the guard protects nothing here; the folders are resolved to their targets below.
RedirectionGuard=no

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion; Check: not Updating
Source: "{#Payload}\*"; DestDir: "{tmp}\payload"; Flags: recursesubdirs createallsubdirs ignoreversion deleteafterinstall; Check: Updating

[Tasks]
; Start menu entries as a task (default on, also in silent installs and updates): with the Start Menu folder page disabled,
; Inno Setup's "no icons" box defaulted to checked, so "Check: not WizardNoIcons" created no shortcut at all.
Name: "startmenu"; Description: "Create a Start menu entry"
Name: "directplay"; Description: "Also add a ""Play without launcher"" shortcut (starts the game directly, no update check)"; Flags: unchecked

[Icons]
; OpenVCO2007.exe is the launcher (news, Start Game, updates, options). It keeps the player's old file name, so every
; shortcut and taskbar pin made for an older version opens the launcher after an update. The game is "Reborn Game.exe".
Name: "{userprograms}\{#AppTitle}{code:EntrySuffix}"; Filename: "{app}\OpenVCO2007.exe"; WorkingDir: "{app}"; Tasks: startmenu
Name: "{userprograms}\{#AppTitle} - Play without launcher{code:EntrySuffix}"; Filename: "{app}\Reborn Game.exe"; WorkingDir: "{app}"; Tasks: directplay

Name: "{userprograms}\{#AppTitle} HD Generator{code:EntrySuffix}"; Filename: "{app}\Tools\GenerateHD.exe"; WorkingDir: "{app}"; Tasks: startmenu

[Run]
Filename: "{app}\OpenVCO2007.exe"; WorkingDir: "{app}"; Description: "Open the Voyage Century Reborn launcher"; Flags: postinstall nowait skipifsilent; Check: ImportOk

[UninstallDelete]
; files an update added after the first installation (the uninstaller only knows the files of the first setup)
Type: filesandordirs; Name: "{app}\Reborn Game_Data"
Type: files; Name: "{app}\Reborn Game.exe"
Type: files; Name: "{app}\LAUNCHER-NOTICES.txt"
Type: files; Name: "{app}\launcher.json"
Type: filesandordirs; Name: "{app}\OpenVCO2007_Data"

[Code]
var Sources, HDSource: TInputDirWizardPage;
    InstallMode, Textures: TInputOptionWizardPage;
    ImportFailed: Boolean;
    Entry, Suffix, Source, HD, Target: String;

const UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\';

function CreateFileW(Name: String; Access, Share: Cardinal; Security: THandle; Disposition, Flags: Cardinal; Template: THandle): THandle;
  external 'CreateFileW@kernel32.dll stdcall';
function GetFinalPathNameByHandleW(Handle: THandle; Path: String; Size, Flags: Cardinal): Cardinal;
  external 'GetFinalPathNameByHandleW@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): Boolean;
  external 'CloseHandle@kernel32.dll stdcall';

// The real folder behind a path: junctions, symbolic links, subst and mapped drives resolved; '' when it is no folder.
function FinalDir(Path: String): String;
var H: THandle; N: Cardinal;
begin
  Result := '';
  if Trim(Path) = '' then exit;
  // OPEN_EXISTING (3), FILE_FLAG_BACKUP_SEMANTICS opens a folder, share read/write/delete (7)
  H := CreateFileW(RemoveBackslashUnlessRoot(Path), 0, 7, 0, 3, $02000000, 0);
  if (H = 0) or (H = THandle(-1)) then exit;
  SetLength(Result, 32767);
  N := GetFinalPathNameByHandleW(H, Result, 32767, 0);
  CloseHandle(H);
  if (N = 0) or (N >= 32767) then Result := '' else SetLength(Result, N);
  if Copy(Result, 1, 8) = '\\?\UNC\' then Result := '\\' + Copy(Result, 9, Length(Result))
  else if Copy(Result, 1, 4) = '\\?\' then Result := Copy(Result, 5, Length(Result));
  if (Result <> '') and not DirExists(Result) then Result := '';
end;

// FinalDir for a folder that may not exist yet (a fresh installation folder): its nearest existing parent resolved.
function FinalPath(Path: String): String;
var Parent: String;
begin
  Path := RemoveBackslashUnlessRoot(Path);
  Result := FinalDir(Path);
  if Result <> '' then exit;
  Parent := ExtractFileDir(Path);
  if (Parent = '') or (Parent = Path) then Result := Path
  else Result := AddBackslash(FinalPath(Parent)) + ExtractFileName(Path);
end;

// The 0.70 voyage folder (or its parent) given, resolved; '' when it holds no 0.70 resources.
function VoyageDir(Path: String): String;
begin
  Result := FinalDir(Path);
  if (Result <> '') and DirExists(Result + '\resource\animation_new') then exit;
  if Result <> '' then Result := FinalDir(Result + '\voyage');
  if (Result = '') or not DirExists(Result + '\resource\animation_new') then Result := '';
end;

function EntryId(Param: String): String;
begin
  Result := Entry;
  if Result = '' then Result := '{#AppBaseId}';
end;

function EntrySuffix(Param: String): String;
begin
  Result := Suffix;
end;

// The first installation keeps the plain entry ("{#AppBaseId}"); another folder, while that one is still
// installed, gets an entry of its own and shortcuts named after its folder. An update finds its own entry again.
procedure ChooseEntry(Dir: String);
var Own, Previous: String;
begin
  Own := '{#AppBaseId}-' + Copy(GetSHA256OfString(Lowercase(Dir)), 1, 16);
  Entry := '{#AppBaseId}';
  Suffix := '';
  if not RegKeyExists(HKA, UninstallKey + Own + '_is1') then
  begin
    if not RegQueryStringValue(HKA, UninstallKey + Entry + '_is1', 'Inno Setup: App Path', Previous) or (Previous = '')
       or not FileExists(AddBackslash(Previous) + 'installed.local') or (CompareText(FinalPath(Previous), Dir) = 0) then exit;
  end;
  Entry := Own;
  Suffix := ' (' + ExtractFileName(Dir) + ')';
end;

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
  // the folders as given may be junctions or symbolic links (mklink /J, /D) or on subst or mapped drives:
  // validate and import their targets
  V := VoyageDir(Sources.Values[0]);
  D := FinalPath(WizardDirValue);
  H := HDPath;
  if FinalDir(H) <> '' then H := FinalDir(H);
  Source := V;
  HD := H;
  Target := D;
  WizardForm.DirEdit.Text := D;
  ChooseEntry(D);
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
  if V = '' then
    Result := 'Select the original 0.70 voyage folder.';
  if (Textures.SelectedValueIndex = 2) and ((H = '') or not FileExists(H + '\hd-manifest.tsv')) then
    Result := 'Select the unpacked HD pack or choose a different texture option.';
  if FileExists(D + '\installed.local') or DirExists(D + '\Server') or DirExists(D + '\GameData') or FileExists(D + '\openvco.json') or FileExists(D + '\OpenVCO2007.exe') or FileExists(D + '\Reborn Game.exe') then
    Result := 'Use Update an older version for an existing installation or choose a fresh folder.';
end;

function ImportOk: Boolean;
begin
  Result := not ImportFailed;
end;

function JsonText(S: String): String;
begin
  StringChangeEx(S, '\', '\\', True);
  StringChangeEx(S, '"', '\"', True);
  Result := '"' + S + '"';
end;

procedure SaveLauncherSettings;
var F: String;
begin
  F := ExpandConstant('{app}\launcher.json');
  if not FileExists(F) then
    SaveStringToFile(F, '{' + #13#10 + '  "OriginalClientPath": ' + JsonText(RemoveBackslashUnlessRoot(Source)) + #13#10 + '}' + #13#10, False);
end;

procedure CurStepChanged(Step: TSetupStep);
var Code: Integer; H, Params: String;
begin
  if Step <> ssPostInstall then exit;
  if Updating then
  begin
    WizardForm.StatusLabel.Caption := 'Updating Reborn and rebuilding the world. Please wait...';
    Params := '--update "' + RemoveBackslashUnlessRoot(Target) + '"';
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
  H := HD;
  if H = '' then H := '-';
  Params := '--source "' + RemoveBackslashUnlessRoot(Source) + '" --hd "' + RemoveBackslashUnlessRoot(H) + '"';
  if not Exec(ExpandConstant('{app}\Tools\ImportAssets.exe'), Params, ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, Code)
     or (Code <> 0) or not FileExists(ExpandConstant('{app}\installed.local')) then
  begin
    ImportFailed := True;
    SuppressibleMsgBox('Asset import failed. Check import.log in the installation folder before retrying in a new folder.', mbError, MB_OK, IDOK);
  end
  else
    // the launcher shows the 0.70 launcher's pictures from the player's own 0.70 folder
    SaveLauncherSettings;
  if not ImportFailed and (Textures.SelectedValueIndex = 1) then
  begin
    if not Exec(ExpandConstant('{app}\Tools\GenerateHD.exe'), '--background', ExpandConstant('{app}'), SW_HIDE, ewNoWait, Code) then
      SuppressibleMsgBox('The game is installed. Start the HD generator manually from Settings.', mbInformation, MB_OK, IDOK);
  end;
end;

// Uninstall keeps characters, bots, settings, backups and the copied 0.70 files unless the player asks to delete them
// (a question after uninstalling, default No; silent: /DELETEDATA=1).
procedure CurUninstallStepChanged(Step: TUninstallStep);
var Dir: String;
begin
  if Step <> usPostUninstall then exit;
  Dir := ExpandConstant('{app}');
  if not DirExists(Dir) then exit;
  if (ExpandConstant('{param:DELETEDATA|0}') = '1') or (not UninstallSilent and
     (MsgBox('Also delete your characters, bots, settings, backups and the copied 0.70 game files in' + #13#10 + Dir + '?' + #13#10#13#10 +
             'Choose No to keep them for a later installation.', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES)) then
    DelTree(Dir, True, True, True);
end;

function GetCustomSetupExitCode: Integer;
begin
  Result := 0;
  if ImportFailed then Result := 10;
end;
