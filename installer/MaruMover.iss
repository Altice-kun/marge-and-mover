#define MyAppName "まとめるくんと移すくん"
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#define MyAppExeName "MaruMover.exe"

[Setup]
AppId={{D8D3E08A-2E5B-4B8E-9A8B-1D45B3F5A901}
AppName={#MyAppName}
AppVersion={#AppVersion}
AppPublisher=Altice-kun
DefaultDirName={autopf}\MaruMover
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=..\artifacts
OutputBaseFilename=MaruMover-Setup-win-x64
ArchitecturesInstallIn64BitMode=x64
ArchitecturesAllowed=x64
PrivilegesRequired=admin
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#MyAppExeName}
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"

[Tasks]
Name: "desktopicon"; Description: "デスクトップにショートカットを作成する"; GroupDescription: "追加タスク:"; Flags: unchecked

[Files]
Source: "..\src\MaruMover\bin\Release\net8.0-windows\win-x64\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "アプリを起動する"; Flags: postinstall nowait skipifsilent
