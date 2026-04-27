#define AppName      "TabletDisplay"
#define AppVersion   "1.0"
#define AppPublisher "Pablo Gianfortone"
#define AppExe       "TabletDisplayServer.exe"
#define PublishDir   "publish"

[Setup]
AppId={{B3F2A1C4-9D8E-4F7A-B2C1-3E5D6A7B8C9D}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
AppCopyright=Copyright © 2025 Pablo Gianfortone — Todos los derechos reservados
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
OutputDir=installer_output
OutputBaseFilename=TabletDisplay_Setup
SetupIconFile={#PublishDir}\app.ico
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
UninstallDisplayIcon={app}\{#AppExe}
MinVersion=10.0.17763

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon";    Description: "Crear acceso directo en el escritorio"; GroupDescription: "Accesos directos:"; Flags: unchecked
Name: "startupentry";   Description: "Iniciar con Windows";                   GroupDescription: "Opciones:"; Flags: unchecked

[Files]
; App
Source: "{#PublishDir}\{#AppExe}";          DestDir: "{app}"; Flags: ignoreversion
Source: "{#PublishDir}\appsettings.json";    DestDir: "{app}"; Flags: ignoreversion onlyifdoesntexist
Source: "{#PublishDir}\app.ico";             DestDir: "{app}"; Flags: ignoreversion
Source: "{#PublishDir}\*.dll";               DestDir: "{app}"; Flags: ignoreversion recursesubdirs
Source: "{#PublishDir}\*.json";              DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "{#PublishDir}\*.runtimeconfig*";    DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist

; Language folders
Source: "{#PublishDir}\cs\*";   DestDir: "{app}\cs";   Flags: ignoreversion recursesubdirs skipifsourcedoesntexist
Source: "{#PublishDir}\de\*";   DestDir: "{app}\de";   Flags: ignoreversion recursesubdirs skipifsourcedoesntexist
Source: "{#PublishDir}\es\*";   DestDir: "{app}\es";   Flags: ignoreversion recursesubdirs skipifsourcedoesntexist
Source: "{#PublishDir}\fr\*";   DestDir: "{app}\fr";   Flags: ignoreversion recursesubdirs skipifsourcedoesntexist
Source: "{#PublishDir}\it\*";   DestDir: "{app}\it";   Flags: ignoreversion recursesubdirs skipifsourcedoesntexist
Source: "{#PublishDir}\ja\*";   DestDir: "{app}\ja";   Flags: ignoreversion recursesubdirs skipifsourcedoesntexist
Source: "{#PublishDir}\ko\*";   DestDir: "{app}\ko";   Flags: ignoreversion recursesubdirs skipifsourcedoesntexist
Source: "{#PublishDir}\pl\*";   DestDir: "{app}\pl";   Flags: ignoreversion recursesubdirs skipifsourcedoesntexist
Source: "{#PublishDir}\pt-BR\*";DestDir: "{app}\pt-BR";Flags: ignoreversion recursesubdirs skipifsourcedoesntexist
Source: "{#PublishDir}\ru\*";   DestDir: "{app}\ru";   Flags: ignoreversion recursesubdirs skipifsourcedoesntexist
Source: "{#PublishDir}\tr\*";   DestDir: "{app}\tr";   Flags: ignoreversion recursesubdirs skipifsourcedoesntexist
Source: "{#PublishDir}\zh-Hans\*"; DestDir: "{app}\zh-Hans"; Flags: ignoreversion recursesubdirs skipifsourcedoesntexist
Source: "{#PublishDir}\zh-Hant\*"; DestDir: "{app}\zh-Hant"; Flags: ignoreversion recursesubdirs skipifsourcedoesntexist

; ADB tools
Source: "{#PublishDir}\tools\*"; DestDir: "{app}\tools"; Flags: ignoreversion

; Android APK
Source: "{#PublishDir}\TabletDisplay.apk"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist

[Icons]
Name: "{group}\TabletDisplay";           Filename: "{app}\{#AppExe}"; IconFilename: "{app}\app.ico"
Name: "{group}\Desinstalar TabletDisplay"; Filename: "{uninstallexe}"
Name: "{autodesktop}\TabletDisplay";     Filename: "{app}\{#AppExe}"; IconFilename: "{app}\app.ico"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "TabletDisplay"; ValueData: """{app}\{#AppExe}"""; Flags: uninsdeletevalue; Tasks: startupentry

[Run]
Filename: "{app}\{#AppExe}"; Description: "Iniciar TabletDisplay"; Flags: nowait postinstall skipifsilent runascurrentuser

[UninstallDelete]
Type: filesandordirs; Name: "{app}"
