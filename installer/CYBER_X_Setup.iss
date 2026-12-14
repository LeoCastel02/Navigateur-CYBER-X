; CYBER X - Installateur Windows (Inno Setup)
; Généré à partir de la publication autonome .NET win-x64.

#define MyAppName "CYBER X"
#define MyAppVersion "0.9.0"
#define MyAppPublisher "CYBER X"
#define MyAppExeName "CYBER_X.exe"
#define PublishDir "..\\dist\\CYBER_X"

[Setup]
AppId={{D9B6C5B0-2B9B-4A6D-9E9B-0C9D0C0A0900}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\CYBER X
DefaultGroupName=CYBER X
DisableProgramGroupPage=yes
OutputDir=..\dist\installer
OutputBaseFilename=CYBER_X_Setup_{#MyAppVersion}_x64
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=admin
UninstallDisplayIcon={app}\{#MyAppExeName}
SetupIconFile=
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
VersionInfoVersion=0.9.0.0
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription=Installateur de CYBER X
VersionInfoProductName=CYBER X

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[Tasks]
Name: "desktopicon"; Description: "Créer un raccourci sur le bureau"; GroupDescription: "Raccourcis :"; Flags: checkedonce

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\CYBER X"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\CYBER X"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Lancer CYBER X"; Flags: postinstall nowait skipifsilent

[UninstallDelete]
; Ne jamais supprimer %LOCALAPPDATA%\CyberX : favoris, historique et paramètres utilisateur.

