#define HubVersion "1.0.0"
#ifndef Payload
  #define Payload AddBackslash(SourcePath) + "bin\AllyHub.exe"
#endif

[Setup]
AppId={{0bf1002b-34ad-43ca-83f5-eee4e7a0f511}
AppName=Ally Hub
AppVersion={#HubVersion}
DefaultDirName={localappdata}\Programs\Ally Hub
AppendDefaultDirName=no
AlwaysShowDirOnReadyPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.22000
DisableProgramGroupPage=yes
AppMutex=Local\AllyHub-Desktop-v1
CloseApplications=no
OutputDir=bin
OutputBaseFilename=AllyHub-{#HubVersion}-Setup
Compression=lzma2
WizardStyle=modern
SetupIconFile=assets\AllyHub.ico
UninstallDisplayIcon={app}\AllyHub.exe
VersionInfoVersion={#HubVersion}.0
VersionInfoDescription=Ally Hub Setup
VersionInfoProductName=Ally Hub

[Languages]
Name: "zhcn"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Files]
Source: "{#Payload}"; DestDir: "{app}"; DestName: "AllyHub.exe"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Ally Hub"; Filename: "{app}\AllyHub.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\Ally Hub"; Filename: "{app}\AllyHub.exe"; WorkingDir: "{app}"

[Run]
Filename: "{app}\AllyHub.exe"; Description: "启动 Ally Hub"; Flags: postinstall nowait skipifsilent unchecked

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  StartupCommand: String;
begin
  if (CurUninstallStep = usPostUninstall) and
    RegQueryStringValue(HKCU, RunKey, 'AllyHub', StartupCommand) then
    if CompareText(StartupCommand, '"' + ExpandConstant('{app}\AllyHub.exe') + '"') = 0 then
      RegDeleteValue(HKCU, RunKey, 'AllyHub');
end;
