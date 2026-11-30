; Inno Setup 6 Script for PC Performance Dashboard
#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif

[Setup]
AppId={{8D4F6A2C-9E3B-4B9E-8F1A-2B7E4F3D1901}
AppName=PC Performance Dashboard
AppVersion={#MyAppVersion}
AppPublisher=KingPlutoRequiem
AppPublisherURL=https://github.com/KingPlutoRequiem
AppSupportURL=https://github.com/KingPlutoRequiem
DefaultDirName={localappdata}\Programs\PcPerfDashboard
DefaultGroupName=PC Performance Dashboard
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\dist
OutputBaseFilename=PcPerfDashboard-v{#MyAppVersion}-win-x64-setup
SetupIconFile=..\src\PcPerfDashboard.App\Assets\app.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\PcPerfDashboard.exe

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\dist\stage\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\PC Performance Dashboard"; Filename: "{app}\PcPerfDashboard.exe"
Name: "{autodesktop}\PC Performance Dashboard"; Filename: "{app}\PcPerfDashboard.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\PcPerfDashboard.exe"; Description: "{cm:LaunchProgram,PC Performance Dashboard}"; Flags: nowait postinstall skipifsilent
