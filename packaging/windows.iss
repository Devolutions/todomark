[Setup]
AppId=Devolutions.Todomark
AppName=Todomark
AppPublisher=Devolutions inc.
AppVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\Todomark
PrivilegesRequired=lowest
ArchitecturesAllowed={#AppArch}
ArchitecturesInstallIn64BitMode={#AppArch}
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
UninstallDisplayIcon={app}\Todomark.exe

[Files]
Source: "{#AppSource}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Todomark"; Filename: "{app}\Todomark.exe"
