; Inno Setup script for V-Edit.
; 1. Run ../publish/publish.ps1
; 2. Install Inno Setup 6
; 3. Compile: ISCC.exe /DMyAppVersion=1.0.0 installer\vedit.iss
;    or open this file in the Inno Setup GUI
; 4. Sign Setup.exe with your Authenticode certificate
; Output lands in artifacts/installer/ as V-Edit-Setup-<version>.exe

#define MyAppName "VEdiT"
#define MyAppExe "CutPro.exe"
; Keep in lockstep with CutPro.Core/AppInfo.cs Version and CutPro.csproj Version.
; website/release.json stays on the last uploaded installer until publish.
; GitHub Actions may override the compiled version with /DMyAppVersion=.
#ifndef MyAppVersion
  #define MyAppVersion "1.0.18"
#endif
#define PublishDir "..\artifacts\publish\win-x64"

[Setup]
AppId={{A7C3E9F1-4B2D-4E8A-9C1F-6D5E8B0A2F31}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=VEdiT
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
InfoBeforeFile=..\NOTICE
OutputDir=..\artifacts\installer
OutputBaseFilename=V-Edit-Setup-{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
; Uncomment after you have a code-signing certificate:
; SignTool=signtool
; SignedUninstaller=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Additional icons:"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; Do not silently merge GPL ffmpeg into this tree without legal review — see FFMPEG.txt in the publish output.

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Classes\.cutpro"; ValueType: string; ValueData: "VEdiT.Project"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\VEdiT.Project"; ValueType: string; ValueData: "VEdiT Project"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\VEdiT.Project\DefaultIcon"; ValueType: string; ValueData: "{app}\{#MyAppExe},0"
Root: HKCU; Subkey: "Software\Classes\VEdiT.Project\shell\open\command"; ValueType: string; ValueData: """{app}\{#MyAppExe}"" ""%1"""

[Run]
Filename: "{app}\{#MyAppExe}"; Description: "Launch {#MyAppName}"; Flags: nowait postinstall skipifsilent
