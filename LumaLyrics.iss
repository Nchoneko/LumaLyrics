#ifndef AppVersion
#error Build with build.ps1 -Installer
#endif
#define Package "artifacts\Luma-" + AppVersion + "-win-x64-standard"
[Setup]
AppId=Nchoneko.LumaLyrics
AppName=浮光歌词
AppVersion={#AppVersion}
AppPublisher=Nchoneko
AppPublisherURL=https://github.com/Nchoneko/LumaLyrics
AppUpdatesURL=https://github.com/Nchoneko/LumaLyrics/releases
DefaultDirName={localappdata}\Programs\LumaLyrics
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
WizardStyle=modern
SetupIconFile=assets\Luma.ico
UninstallFilesDir={app}\Support\Uninstall
UninstallDisplayIcon={app}\LumaLyrics.exe
OutputDir=artifacts
OutputBaseFilename=LumaLyrics-Setup-{#AppVersion}-x64
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
[Languages]
Name: "zh"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "快捷方式"
[Files]
Source: "{#Package}\Luma-{#AppVersion}.exe"; DestDir: "{app}"; DestName: "LumaLyrics.exe"; Flags: replacesameversion
Source: "{#Package}\LICENSE"; DestDir: "{app}\Support"
Source: "{#Package}\NOTICE"; DestDir: "{app}\Support"
Source: "{#Package}\CHANGELOG.md"; DestDir: "{app}\Support"
Source: "{#Package}\licenses\*.txt"; DestDir: "{app}\Support\licenses"
[UninstallDelete]
; An identical EXE can be skipped when upgrading to the new uninstall log.
Type: files; Name: "{app}\LumaLyrics.exe"
[Icons]
Name: "{userprograms}\浮光歌词"; Filename: "{app}\LumaLyrics.exe"
Name: "{userdesktop}\浮光歌词"; Filename: "{app}\LumaLyrics.exe"; Tasks: desktopicon
[Run]
Filename: "{app}\LumaLyrics.exe"; Description: "运行浮光歌词"; Flags: nowait postinstall skipifsilent
[Code]
const
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\Nchoneko.LumaLyrics_is1';

var
  LegacyLayout: Boolean;

function RegisteredUninstaller(RelativePath: String): Boolean;
var
  Cmd: String;
begin
  Result := RegQueryStringValue(HKCU, UninstallKey, 'UninstallString', Cmd) and
    (CompareText(RemoveQuotes(Cmd), ExpandConstant('{app}\') + RelativePath) = 0);
end;

procedure RetireDocument(Name: String);
var
  OldPath, NewPath: String;
begin
  OldPath := ExpandConstant('{app}\') + Name;
  NewPath := ExpandConstant('{app}\Support\') + Name;
  if not (FileExists(OldPath) and FileExists(NewPath)) then exit;
  try
    if GetSHA256OfFile(OldPath) = GetSHA256OfFile(NewPath) then
      DeleteFile(OldPath)
    else if not FileExists(NewPath + '.previous') then
      RenameFile(OldPath, NewPath + '.previous');
  except
    Log('Keeping previous document ' + Name);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
    LegacyLayout := RegisteredUninstaller('unins000.exe') and
      FileExists(ExpandConstant('{app}\unins000.dat'));
  if (CurStep <> ssPostInstall) or not LegacyLayout then exit;
  if not RegisteredUninstaller('Support\Uninstall\unins000.exe') or
     not FileExists(ExpandConstant('{app}\Support\Uninstall\unins000.exe')) or
     not FileExists(ExpandConstant('{app}\Support\Uninstall\unins000.dat')) then exit;
  if DeleteFile(ExpandConstant('{app}\unins000.exe')) then
    DeleteFile(ExpandConstant('{app}\unins000.dat'));
  RetireDocument('LICENSE');
  RetireDocument('NOTICE');
  RetireDocument('CHANGELOG.md');
  RetireDocument('licenses\AF-Media-Bar.txt');
  RetireDocument('licenses\LyricsFloat.txt');
  RetireDocument('licenses\ONNX-Runtime.txt');
  RemoveDir(ExpandConstant('{app}\licenses'));
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Cmd: String;
begin
  if (CurUninstallStep = usUninstall) and
     RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'LumaLyrics', Cmd) and
     (CompareText(Cmd, '"' + ExpandConstant('{app}\LumaLyrics.exe') + '"') = 0) then
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'LumaLyrics');
end;
