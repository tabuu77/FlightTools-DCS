; Flight Tools for DCS - Windows installer (Inno Setup 6, free).
; Build: tools\build-installer.ps1 (publishes the app, then compiles this script, then writes a SHA-256 checksum).
;
; Why an installer: Flight Tools goes into Program Files, a folder only administrators can change. That stops other
; programs from swapping FlightTools.exe before one of its admin prompts (see SECURITY.md). Windows' "Installed apps"
; then removes it cleanly, including the two small scripts it put into DCS's Saved Games folder.

#define AppName "Flight Tools for DCS"
#define AppExe "FlightTools.exe"
#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\app\FlightTools\bin\Release\net10.0-windows\publish"
#endif
; /DSmallUpdate /DRuntime=10.0.1 builds the SMALL update instead: only Flight Tools' own files (FlightTools.*), for
; PCs that already have Flight Tools on exactly that bundled .NET. It installs over the same copy in Program Files.
; If Flight Tools ever ships other files of its own (it uses no NuGet packages), add them to the small [Files] list.

[Setup]
AppId={{7C3E2B51-9A4D-4F6B-8E21-5D0F4A6C2B93}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=Flight Tools for DCS
DefaultDirName={autopf}\Flight Tools
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=Output
#ifdef SmallUpdate
OutputBaseFilename=FlightTools-Update-{#AppVersion}
DisableDirPage=yes
DisableReadyPage=yes
#else
OutputBaseFilename=FlightTools-Setup-{#AppVersion}
#endif
SetupIconFile=..\app\FlightTools\Assets\FlightTools.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

#ifndef SmallUpdate
[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"
#endif

[Files]
#ifdef SmallUpdate
Source: "{#PublishDir}\FlightTools.*"; DestDir: "{app}"; Flags: ignoreversion
#else
; Includes flighttools-runtime.txt (the bundled .NET version), which the small update checks before installing.
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
#endif
Source: "..\SECURITY.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
#ifndef SmallUpdate
Name: "{autodesktop}\Flight Tools"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon
#endif

[Registry]
; "Start with Windows" (a tick box in the app) adds this per-user entry; uninstalling takes it out again.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "FlightTools"; Flags: dontcreatekey uninsdeletevalue

[Run]
Filename: "{app}\{#AppExe}"; Description: "Start Flight Tools now"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallRun]
; Takes our one line out of Export.lua and our two scripts out of DCS's Saved Games (other tools' lines are left alone).
Filename: "{app}\{#AppExe}"; Parameters: "--remove-dcs-scripts"; Flags: runhidden waituntilterminated; RunOnceId: "RemoveDcsScripts"

[UninstallDelete]
; The admin helpers' records (Cleanup's saved original state, results). Your logbook and settings in
; %LOCALAPPDATA%\FlightTools are yours and are kept.
Type: filesandordirs; Name: "{commonappdata}\FlightTools"

[Code]
#ifdef SmallUpdate
// The small update holds no .NET, so it only installs over a Flight Tools that was installed with exactly the .NET
// it was built for. Anything else: stop and point to the full installer.
function InitializeSetup(): Boolean;
var
  Dir: String;
  Runtime: AnsiString;
begin
  Result := False;
  if not RegQueryStringValue(HKLM64, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{7C3E2B51-9A4D-4F6B-8E21-5D0F4A6C2B93}_is1', 'InstallLocation', Dir) then
  begin
    MsgBox('Flight Tools is not installed on this PC, so this small update can''t be used.' + #13#10 +
           'Please install it with the full installer (FlightTools-Setup).', mbError, MB_OK);
    Exit;
  end;
  if (not LoadStringFromFile(AddBackslash(Dir) + 'flighttools-runtime.txt', Runtime)) or (Trim(String(Runtime)) <> '{#Runtime}') then
  begin
    MsgBox('This small update is for a different version of the .NET that comes with Flight Tools.' + #13#10 +
           'Please use the full installer (FlightTools-Setup) instead.', mbError, MB_OK);
    Exit;
  end;
  Result := True;
end;
#elif defined(SelfContained)
// The .NET runtime is bundled with Flight Tools (self-contained build), so there is nothing to check.
function InitializeSetup(): Boolean;
begin
  Result := True;
end;
#else
// Flight Tools needs the free .NET 10 Desktop Runtime from Microsoft. Check before installing, so nobody ends up
// with an app that will not start.
function HasDesktopRuntime10(): Boolean;
var
  Names: TArrayOfString;
  I: Integer;
begin
  Result := False;
  if RegGetValueNames(HKLM64, 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App', Names) then
    for I := 0 to GetArrayLength(Names) - 1 do
      if Copy(Names[I], 1, 3) = '10.' then Result := True;
end;

function InitializeSetup(): Boolean;
var
  Code: Integer;
begin
  Result := True;
  if not HasDesktopRuntime10() then
  begin
    if MsgBox('Flight Tools needs Microsoft''s free .NET 10 Desktop Runtime, which is not installed yet.' + #13#10#13#10 +
              'Open the Microsoft download page now? Install ".NET Desktop Runtime 10 (x64)", then run this setup again.',
              mbConfirmation, MB_YESNO) = IDYES then
      ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/10.0', '', '', SW_SHOWNORMAL, ewNoWait, Code);
    Result := False;
  end;
end;
#endif

function InitializeUninstall(): Boolean;
begin
  Result := True;
  MsgBox('Tip: if you switched anything off on the Cleanup tab, press "Restore everything" there before uninstalling,' + #13#10 +
         'so those Windows services and startup programs go back to how they were.', mbInformation, MB_OK);
end;
