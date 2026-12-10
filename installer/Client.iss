#define AppName "RemoteSupport Client"
#define AppVersion "1.0.0"
#define AppExeName "RemoteSupport.Client.exe"
#define PublishDir "..\\artifacts\\Client"

[Setup]
AppId={{A91E3A21-8B62-4A51-9F32-6D8F3A12C741}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=RemoteSupport
DefaultDirName={autopf}\\RemoteSupport\\Client
DefaultGroupName=RemoteSupport
OutputDir=..\\artifacts\\Installers
OutputBaseFilename=RemoteSupport-Client-Setup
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
Name: "{group}\\RemoteSupport Client"; Filename: "{app}\\{#AppExeName}"

[Run]
Filename: "{app}\\{#AppExeName}"; Description: "Запустить RemoteSupport Client"; Flags: postinstall nowait skipifsilent
