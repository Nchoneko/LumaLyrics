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
Source: "{#Package}\Luma-{#AppVersion}.exe"; DestDir: "{app}"; DestName: "LumaLyrics.exe"
Source: "{#Package}\LICENSE"; DestDir: "{app}"
Source: "{#Package}\NOTICE"; DestDir: "{app}"
Source: "{#Package}\CHANGELOG.md"; DestDir: "{app}"
Source: "{#Package}\licenses\*.txt"; DestDir: "{app}\licenses"
[Icons]
Name: "{userprograms}\浮光歌词"; Filename: "{app}\LumaLyrics.exe"
Name: "{userdesktop}\浮光歌词"; Filename: "{app}\LumaLyrics.exe"; Tasks: desktopicon
[Run]
Filename: "{app}\LumaLyrics.exe"; Description: "运行浮光歌词"; Flags: nowait postinstall skipifsilent
[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Cmd: String;
begin
  if (CurUninstallStep = usUninstall) and
     RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'LumaLyrics', Cmd) and
     (CompareText(Cmd, '"' + ExpandConstant('{app}\LumaLyrics.exe') + '"') = 0) then
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'LumaLyrics');
end;
