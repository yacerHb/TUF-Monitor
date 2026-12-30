; Installateur par utilisateur : aucun droit administrateur, aucun service, aucun pilote.
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
[Setup]
AppId={{6B0C5F0E-4E0B-4C58-9C5E-2D0C7A1F4B77}
AppName=TUF Monitor
AppVersion={#AppVersion}
AppVerName=TUF Monitor {#AppVersion}
AppPublisher=Yacer HABAB
AppPublisherURL=https://github.com/yacerHb/TUF-Monitor
AppSupportURL=https://github.com/yacerHb/TUF-Monitor/issues
VersionInfoVersion={#AppVersion}
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\TUF Monitor
DefaultGroupName=TUF Monitor
DisableProgramGroupPage=yes
DisableDirPage=auto
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
SetupIconFile=..\src\TufMonitor.App\Assets\tuf-monitor.ico
UninstallDisplayIcon={app}\TUF-Monitor.exe
OutputDir=..\dist
OutputBaseFilename=TUF-Monitor-{#AppVersion}-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Languages]
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "..\src\TufMonitor.App\bin\Release\net48\TUF-Monitor.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\src\TufMonitor.App\bin\Release\net48\TUF-Monitor.exe.config"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist

[Icons]
Name: "{autoprograms}\TUF Monitor"; Filename: "{app}\TUF-Monitor.exe"
Name: "{autodesktop}\TUF Monitor"; Filename: "{app}\TUF-Monitor.exe"; Tasks: desktopicon

[Registry]
; Créée par l'application si l'utilisateur le demande ; seulement retirée à la désinstallation.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "TUF Monitor"; ValueType: none; Flags: uninsdeletevalue

[Run]
Filename: "{app}\TUF-Monitor.exe"; Description: "{cm:LaunchProgram,TUF Monitor}"; Flags: nowait postinstall skipifsilent
