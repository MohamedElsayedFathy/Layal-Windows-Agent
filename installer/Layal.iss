; Layal per-user Windows installer.
; Build from the repository root after publishing a self-contained win-x64 folder.
; The app is installed separately from %LOCALAPPDATA%\Layal so upgrades and uninstall
; never delete encrypted user settings, conversations, tasks, memories, or skills.

#ifndef AppVersion
  #define AppVersion "0.5.8"
#endif

#ifndef PublishDir
  #define PublishDir "..\artifacts\publish\win-x64"
#endif

[Setup]
AppId={{9B63EA2A-5AE3-4DD8-9D87-26E10F24E970}
AppName=Layal
AppVersion={#AppVersion}
AppVerName=Layal {#AppVersion}
AppPublisher=Layal Project
DefaultDirName={localappdata}\Programs\Layal
DefaultGroupName=Layal
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UsePreviousAppDir=yes
Uninstallable=yes
UninstallDisplayName=Layal
UninstallDisplayIcon={app}\Layal.exe
CloseApplications=yes
CloseApplicationsFilter=Layal.exe
RestartApplications=no
RestartIfNeededByRun=no
SetupIconFile=..\src\Layal.Desktop\Assets\layal-tray.ico
OutputDir=..\artifacts\distribution
OutputBaseFilename=Layal-Setup-{#AppVersion}-win-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
SetupLogging=yes
VersionInfoCompany=Layal Project
VersionInfoDescription=Layal Windows desktop companion installer
VersionInfoProductName=Layal
VersionInfoProductVersion={#AppVersion}.0
VersionInfoVersion={#AppVersion}.0

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Layal"; Filename: "{app}\Layal.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\Layal"; Filename: "{app}\Layal.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\Layal.exe"; Description: "Launch Layal"; WorkingDir: "{app}"; Flags: postinstall nowait skipifsilent

[Code]
function HasRequiredVcRuntime: Boolean;
var
  Installed: Cardinal;
  Major: Cardinal;
  Minor: Cardinal;
begin
  Result := False;
  if not RegQueryDWordValue(HKLM64, 'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64', 'Installed', Installed) then
    Exit;
  if Installed <> 1 then
    Exit;
  if not RegQueryDWordValue(HKLM64, 'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64', 'Major', Major) then
    Exit;
  if not RegQueryDWordValue(HKLM64, 'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64', 'Minor', Minor) then
    Exit;
  Result := (Major > 14) or ((Major = 14) and (Minor >= 50));
end;

function InitializeSetup: Boolean;
var
  ResultCode: Integer;
begin
  { Missing OCR runtime must never prevent the main Layal application from being installed. }
  Result := True;
  if not HasRequiredVcRuntime then
  begin
    if MsgBox(
      'Layal can still be installed and used normally without this prerequisite.' + #13#10 + #13#10 +
      'Only local OCR (reading text from images and scanned documents) will be unavailable until the Microsoft Visual C++ v14 x64 Redistributable 14.50 or later is installed.' + #13#10 + #13#10 +
      'After installing the x64 runtime from Microsoft, close and restart Layal before using OCR.' + #13#10 + #13#10 +
      'Open the official Microsoft download guidance now? Choose No to continue installing Layal without OCR for now.',
      mbConfirmation, MB_YESNO) = IDYES then
      ShellExec('open',
        'https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist',
        '', '', SW_SHOWNORMAL, ewNoWait, ResultCode);
  end;
end;

[UninstallRun]
; The dispatcher is user-scoped and stores only the executable path/trigger, not reminder data.
; Remove it with the same per-user identity on uninstall so no orphaned task can launch a deleted EXE.
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""\LayalReminderDispatcher"" /F"; Flags: runhidden waituntilterminated skipifdoesntexist; RunOnceId: "RemoveLayalReminderDispatcher"
