#define AppName "Cintré"
#define AppVersion "1.0.0"
#define AppExe "Cintre.App.exe"

[Setup]
AppId={{B7E4C2A1-5D3F-4E8A-9C6B-1F2A7D9E0C34}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=Groupe KEYCE
SetupArchitecture=x64
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\Cintre
DisableProgramGroupPage=yes
OutputDir=Output
OutputBaseFilename=Cintre-Setup-{#AppVersion}
SetupIconFile=..\Cintre.App\Assets\cintre.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[Tasks]
Name: "desktopicon"; Description: "Créer un raccourci sur le Bureau"

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "Lancer {#AppName}"; Flags: nowait postinstall skipifsilent