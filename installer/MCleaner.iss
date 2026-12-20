; MCleaner Windows Installer Script (Inno Setup)
; Made by MachXel Technologies

#define MyAppName "MCleaner"
#define MyAppVersion "1.0.1"
#define MyAppPublisher "MachXel Technologies"
#define MyAppURL "https://github.com/mubasharghazi/MCleaner"
#define MyAppExeName "MCleaner.exe"

[Setup]
AppId={{8D4F6A2E-5C3B-4A1E-9B7D-2F6C8A1E4D90}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
VersionInfoVersion={#MyAppVersion}.0
AppVerName={#MyAppName} {#MyAppVersion} — Made by {#MyAppPublisher}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
LicenseFile=..\LICENSE
InfoAfterFile=..\THIRD-PARTY-NOTICES.md
SetupIconFile=..\src\MCleaner\Assets\AppIcon.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
OutputDir=..\dist
OutputBaseFilename=MCleaner-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Messages]
WelcomeLabel1=Welcome to MCleaner Setup
WelcomeLabel2=This will install MCleaner {#MyAppVersion} on your computer.%n%nMade by MachXel Technologies.%n%nMCleaner is a fast, transparent Windows system cleaner powered by open-source Winapp2.ini rules.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\publish\MCleaner-win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Comment: "MCleaner — Made by MachXel Technologies"
Name: "{group}\Third-Party Open-Source Notices"; Filename: "{app}\THIRD-PARTY-NOTICES.md"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon; Comment: "MCleaner — Made by MachXel Technologies"

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
