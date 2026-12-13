
#define MyAppName "NEXUS Desktop"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Nexillia_"
#define MyAppExeName "NEXUS-Desktop.exe"

[Setup]
AppId={{B1A2C3D4-E5F6-4789-ABCD-123456789012}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\NEXUS Desktop
DefaultGroupName=NEXUS Desktop
UninstallDisplayIcon={app}\{#MyAppExeName}
OutputDir=.\installer
OutputBaseFilename=NEXUS-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=admin
SetupLogging=yes

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[Tasks]
Name: "desktopicon"; Description: "Créer un raccourci sur le bureau"; GroupDescription: "Options supplémentaires :"; Flags: unchecked

[Files]
Source: ".\NEXUS-Desktop\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\NEXUS Desktop"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\NEXUS Desktop"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Lancer NEXUS Desktop"; Flags: postinstall nowait skipifsilent
