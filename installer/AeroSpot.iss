#ifndef MyAppVersion
  #define MyAppVersion "2.1.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\bin\Release\publish"
#endif
#ifndef OutputDir
  #define OutputDir "..\release"
#endif

[Setup]
AppId={{8E9B3F21-4D7A-4C6B-9E12-7A3C5D8F1042}}
AppName=AeroSpot
AppVersion={#MyAppVersion}
AppVerName=AeroSpot {#MyAppVersion}
AppPublisher=Ritolino
AppPublisherURL=https://github.com/Ritolino/AeroSpot
AppSupportURL=https://github.com/Ritolino/AeroSpot/issues
AppUpdatesURL=https://github.com/Ritolino/AeroSpot/releases
VersionInfoVersion={#MyAppVersion}.0
VersionInfoCompany=Ritolino
VersionInfoDescription=AeroSpot Setup Installer
VersionInfoProductName=AeroSpot
VersionInfoProductVersion={#MyAppVersion}.0
VersionInfoCopyright=Copyright (c) 2026 Ritolino
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DefaultDirName={code:GetDefaultInstallDir}
DisableDirPage=no
UsePreviousAppDir=yes
DirExistsWarning=no
DisableProgramGroupPage=yes
OutputDir={#OutputDir}
OutputBaseFilename=AeroSpot-Setup-v{#MyAppVersion}-win-x64
SetupIconFile=..\assets\app.ico
UninstallDisplayIcon={app}\AeroSpot.exe
UninstallDisplayName=AeroSpot
Compression=lzma2/ultra64
SolidCompression=yes
LZMAUseSeparateProcess=yes
WizardStyle=modern
ShowLanguageDialog=auto
CloseApplications=yes
CloseApplicationsFilter=AeroSpot*.exe
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"

[CustomMessages]
english.TaskStartup=Launch AeroSpot automatically when Windows starts
italian.TaskStartup=Avvia AeroSpot automaticamente all'avvio di Windows
english.TaskDesktop=Create a Desktop shortcut
italian.TaskDesktop=Crea un'icona sul Desktop
english.RunAfterInstall=Launch AeroSpot now
italian.RunAfterInstall=Avvia AeroSpot ora

[Tasks]
Name: "startup"; Description: "{cm:TaskStartup}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "desktopicon"; Description: "{cm:TaskDesktop}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "portable.txt,app\portable.txt,Uninstall.exe,Data\*"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\AeroSpot\AeroSpot"; Filename: "{app}\AeroSpot.exe"; IconFilename: "{app}\AeroSpot.exe"
Name: "{autodesktop}\AeroSpot"; Filename: "{app}\AeroSpot.exe"; IconFilename: "{app}\AeroSpot.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "AeroSpot"; ValueData: """{app}\app\AeroSpot.Host.exe"""; Tasks: startup; Flags: uninsdeletevalue

[Run]
Filename: "{app}\AeroSpot.exe"; Description: "{cm:RunAfterInstall}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\AeroSpot.exe"; Flags: nowait; Check: IsAutoUpdateMode

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\AeroSpot"
Type: filesandordirs; Name: "{app}"

[Code]
function HasCmdSwitch(const SwitchName: string): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
  begin
    if CompareText(ParamStr(I), SwitchName) = 0 then
    begin
      Result := True;
      Exit;
    end;
  end;
end;

function IsAutoUpdateMode: Boolean;
begin
  Result := HasCmdSwitch('/AUTOUPDATE');
end;

function GetDefaultInstallDir(Param: string): string;
var
  RunVal, Candidate: string;
  P: Integer;
begin
  Result := ExpandConstant('{localappdata}\Programs\AeroSpot');
  if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'AeroSpot', RunVal) then
  begin
    StringChangeEx(RunVal, '"', '', True);
    P := Pos('\app\AeroSpot.Host.exe', RunVal);
    if P > 1 then
    begin
      Candidate := Copy(RunVal, 1, P - 1);
      if DirExists(Candidate) and (FileExists(Candidate + '\portable.txt') or FileExists(Candidate + '\app\portable.txt')) then
        Result := Candidate;
    end;
  end;
end;

procedure StopAeroSpotProcesses;
var
  ResultCode: Integer;
begin
  Exec('taskkill.exe', '/F /IM AeroSpot.Tools.exe /IM AeroSpot.Worker.exe /IM AeroSpot.Host.exe /IM AeroSpot.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(500);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopAeroSpotProcesses;
  Result := '';
end;

procedure CopyDirContentsIfMissing(const SrcDir, DestDir: string);
var
  FindRec: TFindRec;
  SrcPath, DestPath: string;
begin
  if not DirExists(SrcDir) then Exit;
  ForceDirectories(DestDir);
  if FindFirst(SrcDir + '\*', FindRec) then
  begin
    try
      repeat
        if (FindRec.Name <> '.') and (FindRec.Name <> '..') then
        begin
          SrcPath := SrcDir + '\' + FindRec.Name;
          DestPath := DestDir + '\' + FindRec.Name;
          if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
            CopyDirContentsIfMissing(SrcPath, DestPath)
          else if not FileExists(DestPath) then
            FileCopy(SrcPath, DestPath, True);
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
end;

procedure MigrateLegacyPortableData(const AppDir: string);
var
  LegacyDataDir, TargetDataDir: string;
begin
  { Remove legacy portable markers and standalone uninstaller if upgrading in-place }
  if FileExists(AppDir + '\portable.txt') then DeleteFile(AppDir + '\portable.txt');
  if FileExists(AppDir + '\app\portable.txt') then DeleteFile(AppDir + '\app\portable.txt');
  if FileExists(AppDir + '\Uninstall.exe') then DeleteFile(AppDir + '\Uninstall.exe');

  LegacyDataDir := AppDir + '\Data';
  if DirExists(LegacyDataDir) then
  begin
    TargetDataDir := ExpandConstant('{localappdata}\AeroSpot');
    ForceDirectories(TargetDataDir);
    if FileExists(LegacyDataDir + '\settings.json') and (not FileExists(TargetDataDir + '\settings.json')) then
      FileCopy(LegacyDataDir + '\settings.json', TargetDataDir + '\settings.json', True);
    if FileExists(LegacyDataDir + '\index.db') and (not FileExists(TargetDataDir + '\index.db')) then
    begin
      FileCopy(LegacyDataDir + '\index.db', TargetDataDir + '\index.db', True);
      if FileExists(LegacyDataDir + '\index.db-wal') then
        FileCopy(LegacyDataDir + '\index.db-wal', TargetDataDir + '\index.db-wal', True);
      if FileExists(LegacyDataDir + '\index.db-shm') then
        FileCopy(LegacyDataDir + '\index.db-shm', TargetDataDir + '\index.db-shm', True);
    end;
    CopyDirContentsIfMissing(LegacyDataDir + '\models', TargetDataDir + '\models');
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    MigrateLegacyPortableData(ExpandConstant('{app}'));
end;

procedure CleanAeroSpotRegistryKeys;
var
  Assocs: array[0..8] of string;
  I: Integer;
begin
  RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'AeroSpot');
  RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run', 'AeroSpot');
  RegDeleteKeyIncludingSubkeys(HKCU, 'Software\AeroSpot');
  Assocs[0] := 'image'; Assocs[1] := 'video'; Assocs[2] := 'audio';
  Assocs[3] := '.pdf';  Assocs[4] := '.docx'; Assocs[5] := '.txt';
  Assocs[6] := '.md';   Assocs[7] := '.rtf';  Assocs[8] := '.odt';
  for I := 0 to GetArrayLength(Assocs) - 1 do
    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\SystemFileAssociations\' + Assocs[I] + '\shell\AeroSpot');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    StopAeroSpotProcesses;
    CleanAeroSpotRegistryKeys;
  end;
end;
