; Inno Setup script for the DesktopSpark installer version.
; Payload = the self-contained publish output (publish-sc at the repo root, produced by
; `dotnet publish -r win-x64 --self-contained true`), so the installed app needs no
; .NET runtime. Per-user install ({autopf}, PrivilegesRequired=lowest) = no UAC prompt.
; Version / output name derive from the payload exe and the current date, so the nightly
; workflow needs no overrides: it only runs `ISCC installer\DesktopSpark.iss`.
#define AppName "DesktopSpark"
#define Major ""
#define Minor ""
#define Build ""
#define Revision ""
#define AppVersion GetVersionComponents("..\publish-sc\DesktopSpark.App.exe", Major, Minor, Build, Revision)
#define AppPublisher "DesktopSpark"
#define AppExeName "DesktopSpark.App.exe"
#define OutputBase "DesktopSpark-Setup-" + GetDateTimeString("yyyyMMdd", "", "")

[Setup]
AppId={{7E4B9C21-58A3-4D6F-B1E0-2C9D4F8A6B35}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
PrivilegesRequired=lowest
OutputDir=..\installer-out
OutputBaseFilename={#OutputBase}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ChangesAssociations=no

[Files]
Source: "..\publish-sc\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExeName}"

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent