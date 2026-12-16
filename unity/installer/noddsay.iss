; noddsay Windows installer (S15P31A206-264). Build it with unity/installer/build-installer.ps1, which passes the defines below.
; Guide: docs/development/client-installer-update.md

#ifndef AppVersion
  #error Pass /DAppVersion=x.y.z (unity/installer/build-installer.ps1 does this).
#endif
#ifndef SourceDir
  #error Pass /DSourceDir=<absolute path of Builds\Windows> (unity/installer/build-installer.ps1 does this).
#endif

[Setup]
; Never change AppId: a new id makes Windows treat the next version as a separate app instead of an update.
AppId={{2DB60740-C0E4-46FE-BAA7-7D56D9189895}
AppName=noddsay
AppVersion={#AppVersion}
AppVerName=noddsay {#AppVersion}
AppPublisher=A206
AppPublisherURL=https://k15a206.p.ssafy.io/
VersionInfoVersion={#AppVersion}
; Per-user install: no administrator prompt, and the game can update itself without one.
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\noddsay
UsePreviousAppDir=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputBaseFilename=noddsay-setup-{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; An update starts while the old game is still quitting; close it rather than fail, and never restart it without arguments.
CloseApplications=force
RestartApplications=no
UninstallDisplayName=noddsay
UninstallDisplayIcon={app}\noddsay.exe

[Languages]
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"

[InstallDelete]
; Replace the Unity data folder as a whole so files from an older build never linger. Player data lives in
; %USERPROFILE%\AppData\LocalLow\A206\noddsay (refresh token, log queues), not here.
Type: filesandordirs; Name: "{app}\noddsay_Data"

[Files]
; ignoreversion: the exe and UnityPlayer.dll carry the Unity version, so without it a reinstall or downgrade would skip them.
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "*_DoNotShip*,*_ButDontShipItWithYourGame*"; Flags: ignoreversion recursesubdirs createallsubdirs

[Registry]
; noddsay:// for the website's 게임 시작. The game also re-registers itself on every start (WebLaunchGate).
Root: HKCU; Subkey: "Software\Classes\noddsay"; ValueType: string; ValueName: ""; ValueData: "URL:noddsay"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\noddsay"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\noddsay\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\noddsay.exe"" ""%1"""

[Icons]
; Start menu only; no desktop shortcut (team decision 2026-11-06).
Name: "{autoprograms}\noddsay"; Filename: "{app}\noddsay.exe"

[Run]
; Interactive install: optional start at the end (no arguments, so the game opens the website and quits).
Filename: "{app}\noddsay.exe"; Description: "{cm:LaunchProgram,noddsay}"; Flags: postinstall skipifsilent nowait
; In-game update (/SILENT /LAUNCH=...): reopen the new game with the website's launch request.
Filename: "{app}\noddsay.exe"; Parameters: """{param:LAUNCH}"""; Flags: nowait skipifnotsilent; Check: HasLaunchParam

[Code]
function HasLaunchParam(): Boolean;
begin
  // Only a website launch address is passed on; anything else is ignored.
  Result := Pos('noddsay://launch?', ExpandConstant('{param:LAUNCH|}')) = 1;
end;
