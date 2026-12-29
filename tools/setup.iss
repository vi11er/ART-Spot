[Setup]
AppId={{B4E2D9A1-6C7F-4D88-9F3B-4A7C2E1D8091}
AppName=ART Spot
AppVersion=3.1.0
AppPublisher=ART Spot
DefaultDirName={autopf}\ART Spot
DefaultGroupName=ART Spot
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\dist
OutputBaseFilename=ART_Spot_Setup
SetupIconFile=..\ui\app.ico
UninstallDisplayIcon={app}\ui\app.ico
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
Compression=lzma2/fast
SolidCompression=no
DisableProgramGroupPage=yes

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\bin\*"; DestDir: "{app}\bin"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb,libvlc\win-x86\*"
Source: "..\ui\*"; DestDir: "{app}\ui"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\media\*"; DestDir: "{app}\media"; Flags: ignoreversion recursesubdirs createallsubdirs nocompression
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\ART Spot"; Filename: "{app}\bin\DetectorQALab.exe"; WorkingDir: "{app}"; IconFilename: "{app}\ui\app.ico"
Name: "{group}\ART Spot — TUI"; Filename: "{app}\bin\DetectorQALab.Tui.exe"; Parameters: "--tui"; WorkingDir: "{app}"
Name: "{group}\ART Spot — WEB"; Filename: "{app}\bin\DetectorQALab.exe"; Parameters: "--web --lan"; WorkingDir: "{app}"; IconFilename: "{app}\ui\app.ico"
Name: "{group}\{cm:UninstallProgram,ART Spot}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\ART Spot"; Filename: "{app}\bin\DetectorQALab.exe"; WorkingDir: "{app}"; IconFilename: "{app}\ui\app.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\bin\DetectorQALab.exe"; Description: "Запустить ART Spot"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent
