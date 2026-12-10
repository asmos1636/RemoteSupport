#define AppName "RemoteSupport Admin"
#define AppVersion GetEnv("APP_VERSION")
#define AppExeName "RemoteSupport.Admin.exe"
#define PublishDir "..\\artifacts\\Admin"

[Setup]
AppId={{B82F4C39-2D51-4B5D-8F70-4A2C91D673E2}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=RemoteSupport
DefaultDirName={autopf}\\RemoteSupport\\Admin
DefaultGroupName=RemoteSupport
OutputDir=..\\artifacts\\Installers
OutputBaseFilename=RemoteSupport-Admin-Setup
UninstallDisplayIcon={app}\\{#AppExeName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
ArchitecturesInstallIn64BitMode=x64
CloseApplications=yes
RestartApplications=no

[Files]
Source: "{#PublishDir}\\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\\RemoteSupport Admin"; Filename: "{app}\\{#AppExeName}"

[Run]
Filename: "{app}\\{#AppExeName}"; Description: "Запустить RemoteSupport Admin"; Flags: postinstall nowait skipifsilent
