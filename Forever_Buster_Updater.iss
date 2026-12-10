[Setup]
AppId={{8D6E4E9A-4B2C-4F1D-9A1E-7F8A2B3C4D5E}
AppName=Forever Buster Updater
AppVersion=1.0.0
AppPublisher=CeiCode
DefaultDirName={localappdata}\Forever Buster Updater
DefaultGroupName=Forever Buster Updater
PrivilegesRequired=lowest
OutputDir=dist
OutputBaseFilename=Forever_Buster_Updater_Setup
SetupIconFile=app.ico
UninstallDisplayIcon={app}\Forever_Buster_Updater.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "dist\Forever_Buster_Updater\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Forever Buster Updater"; Filename: "{app}\Forever_Buster_Updater.exe"
Name: "{autodesktop}\Forever Buster Updater"; Filename: "{app}\Forever_Buster_Updater.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Forever_Buster_Updater.exe"; Description: "{cm:LaunchProgram,Forever Buster Updater}"; Flags: nowait postinstall skipifsilent
