#define MyAppName "まとめるくんと移すくん"
#ifndef AppVersion
  #define AppVersion "1.0.51"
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
UsePreviousAppDir=yes
UsePreviousGroup=yes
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
Uninstallable=yes

[Languages]
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"

[Tasks]
Name: "desktopicon"; Description: "デスクトップにショートカットを作成する"; GroupDescription: "追加タスク:"; Flags: unchecked

[Files]
Source: "..\src\MaruMover\bin\Release\net8.0-windows10.0.26100.0\win-x64\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "アプリを起動する"; Flags: postinstall nowait skipifsilent

[Code]
procedure InitializeWizard();
var
  ExistingVersion: string;
  UninstallKey: string;
begin
  UninstallKey := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{D8D3E08A-2E5B-4B8E-9A8B-1D45B3F5A901}_is1';
  ExistingVersion := '';
  if RegQueryStringValue(HKLM64, UninstallKey, 'DisplayVersion', ExistingVersion) then
  begin
    WizardForm.WelcomeLabel2.Caption :=
      '既存のインストールを検出しました。' + #13#10 +
      'インストール済みバージョン: ' + ExistingVersion + #13#10 +
      '新しいバージョン: {#AppVersion}' + #13#10#13#10 +
      '既存のインストール先とユーザー設定を維持したまま更新できます。' + #13#10 +
      '同じバージョンを再インストールする場合は、修復インストールとして利用できます。';
  end;
end;

[Registry]
; Windowsのタスクバーでアプリのウィンドウを同じグループとして扱うためのAppUserModelID
Root: HKCU64; Subkey: "Software\Classes\AppUserModelId\Altice.MaruMover"; ValueType: string; ValueName: "DisplayName"; ValueData: "{#MyAppName}"; Flags: uninsdeletekey
Root: HKCU64; Subkey: "Software\Classes\AppUserModelId\Altice.MaruMover"; ValueType: string; ValueName: "IconUri"; ValueData: "{app}\MaruMover.exe"
; アプリケーションの実行パス登録
Root: HKLM64; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\MaruMover.exe"; ValueType: string; ValueName: ""; ValueData: "{app}\MaruMover.exe"; Flags: uninsdeletekey
Root: HKLM64; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\MaruMover.exe"; ValueType: string; ValueName: "Path"; ValueData: "{app}"
