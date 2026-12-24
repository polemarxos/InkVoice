; Inno Setup for InkVoice.
; At the start it asks: install only for me (no administrator, in %LOCALAPPDATA%\Programs, the default)
; or for all users (administrator, in Program Files). Command line: /CURRENTUSER or /ALLUSERS.
; The app updates itself by replacing its files in this folder (it downloads the portable release file
; by its exact name, never the Setup), so in an all-users install the folder is made writable for users.
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\dist\app"
#endif

[Setup]
AppId={{9CA1677E-1967-4C86-908F-0891FEA06F38}
AppName=InkVoice
AppVersion={#AppVersion}
AppVerName=InkVoice {#AppVersion}
AppPublisher=polemarxos
AppPublisherURL=https://polemarxos.github.io/app/inkvoice/
AppSupportURL=https://github.com/polemarxos/InkVoice/issues
DefaultDirName={autopf}\InkVoice
DefaultGroupName=InkVoice
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
UsePreviousPrivileges=yes
OutputDir=..\dist
OutputBaseFilename=InkVoice-Setup-{#AppVersion}
SetupIconFile=..\InkVoice\app.ico
UninstallDisplayIcon={app}\InkVoice.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=no

[Languages]
#if FileExists(CompilerPath + "Languages\Unofficial\Greek.isl")
Name: "greek"; MessagesFile: "compiler:Languages\Unofficial\Greek.isl"
#elif FileExists(CompilerPath + "Languages\Greek.isl")
Name: "greek"; MessagesFile: "compiler:Languages\Greek.isl"
#endif
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Dirs]
; Self-update writes here, also in an all-users install.
Name: "{app}"; Permissions: users-modify

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[UninstallDelete]
; Files the app made itself.
Type: files; Name: "{app}\InkVoice*.old*"
Type: files; Name: "{app}\*.old.exe"
Type: filesandordirs; Name: "{app}\tools"
Type: filesandordirs; Name: "{app}\work"

[Icons]
Name: "{group}\InkVoice"; Filename: "{app}\InkVoice.exe"
Name: "{group}\{cm:UninstallProgram,InkVoice}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\InkVoice"; Filename: "{app}\InkVoice.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\InkVoice.exe"; Description: "{cm:LaunchProgram,InkVoice}"; Flags: nowait postinstall skipifsilent
