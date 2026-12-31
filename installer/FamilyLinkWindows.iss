; The installer. build.ps1 makes it, and passes these:
;   Version   what Windows shows, such as 0.1.0
;   Program   the folder with the published program
;   Size      how much room that needs, in bytes
#ifndef Version
  #error Use build.ps1 to make the installer.
#endif

; Windows lists the program under this name, and FamilyLinkWindows.exe looks for it when it is uninstalled in a
; terminal. So neither can change between versions. InstallerEntry.cs has the same.
#define AppId "FamilyLinkWindows"
#define Folder "FamilyLinkWindows Installer"
#define Marker "FAMILYLINKWINDOWS_INSTALLER"
; What WindowsReaderUser.cs calls the task that finishes removing the user of the reader after a restart.
#define RemovalTask "FamilyLinkWindows clean-up"

; Always the newest version of .NET 10. The program needs the part for windows.
#define RuntimeUrl "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe"

[Setup]
AppId={#AppId}
AppName=Family Link for Windows
AppVersion={#Version}
AppVerName=Family Link for Windows {#Version}
AppPublisher=ofzza
AppPublisherURL=https://github.com/ofzza/FamilyLinkWindows
VersionInfoVersion={#Version}
UninstallDisplayName=Family Link for Windows
UninstallDisplayIcon={uninstallexe}
; Nothing below [Files] is counted, as the program copies itself.
UninstallDisplaySize={#Size}
; Only the uninstaller is here. The folder of the program is replaced as a whole with each update.
DefaultDirName={commonpf64}\{#Folder}
UsePreviousAppDir=no
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
DisableWelcomePage=no
PrivilegesRequired=admin
; Nobody has tried it on ARM.
SetupArchitecture=x64
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.19041
; The program ends its own services and apps.
CloseApplications=no
SetupMutex=Global\FamilyLinkWindows.Installer
SetupLogging=yes
UninstallLogging=yes
SetupIconFile=..\assets\icon.ico
WizardStyle=modern dynamic
Compression=lzma2
SolidCompression=yes
OutputBaseFilename=FamilyLinkWindows-{#Version}-installer

[Messages]
WelcomeLabel1=Family Link for Windows
WelcomeLabel2=Version {#Version} applies the screen time rules of Google Family Link to this PC.%n%nInstall it from your own Windows account, and not from the one of a child. Nothing is restricted until you enable the rules for an account.%n%nThis is an unofficial and experimental project. It is not affiliated with Google, and can stop working when Google changes something.
FinishedHeadingLabel=Family Link for Windows is installed
FinishedLabelNoIcons=Look for its icon next to the clock. It shows how much time each child has left, and leads to everything else. Windows may hide it behind the arrow there.
FinishedLabel=Look for its icon next to the clock. It shows how much time each child has left, and leads to everything else. Windows may hide it behind the arrow there.
ConfirmUninstall=Remove %1, with its sign-in to Google?

[Files]
; Not copied by the installer, but by the program itself.
Source: "{#Program}\*"; DestDir: "{tmp}\program"; Flags: dontcopy recursesubdirs

[Run]
; With the rights of the installer, so that Windows does not ask again.
Filename: "{commonpf64}\FamilyLinkWindows\parent-app\FamilyLinkWindows.ParentApp.exe"; Parameters: "--manage google"; Description: "Set it up now, beginning with the Google sign-in"; Flags: postinstall nowait skipifsilent runascurrentuser; Check: IsNew

[Code]
const
  Command = 'FamilyLinkWindows.exe';

var
  WasNew: Boolean;
  Working: TOutputMarqueeProgressWizardPage;
  Download: TDownloadWizardPage;
  WaitsForRestart: Boolean;

function SetEnvironmentVariable(Name, Value: String): Boolean;
external 'SetEnvironmentVariableW@kernel32.dll stdcall';

function IsNew: Boolean;
begin
  Result := WasNew;
end;

function Join(Lines: TArrayOfString): String;
var
  I: Integer;
begin
  Result := '';
  for I := 0 to GetArrayLength(Lines) - 1 do
    if Trim(Lines[I]) <> '' then
      Result := Result + Trim(Lines[I]) + #13#10;
  Result := Trim(Result);
end;

{ Runs the program in this folder, and returns what went wrong, or nothing. Nobody can answer it there, so it never asks. }
function RunProgram(Folder, Parameters: String; var Text: String): String;
var
  Code: Integer;
  Output: TExecOutput;
begin
  Result := '';
  Text := '';
  Log('Running ' + Command + ' ' + Parameters);
  try
    if not ExecAndCaptureOutput(AddBackslash(Folder) + Command, Parameters, Folder, SW_SHOWNORMAL, ewWaitUntilTerminated, Code, Output) then
    begin
      Result := 'The program could not be started. ' + SysErrorMessage(Code);
      Exit;
    end;
  except
    Result := 'The program could not be started. ' + GetExceptionMessage;
    Exit;
  end;
  Text := Join(Output.StdOut);
  Log(Format('It has ended with %d.'#13#10'%s'#13#10'%s', [Code, Text, Join(Output.StdErr)]));
  if Code <> 0 then
  begin
    Result := Join(Output.StdErr);
    if Result = '' then
      Result := Text;
    if Result = '' then
      Result := Format('The program has ended with %d.', [Code]);
  end;
end;

{ Looks for the same as the program does before it installs itself. }
function HasRuntime: Boolean;
var
  Found: TFindRec;
begin
  Result := FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\10.*'), Found);
  if Result then
    FindClose(Found);
end;

function AddRuntime: String;
var
  Code: Integer;
begin
  Result := '';
  Log('The .NET Desktop Runtime is missing.');
  Download.Clear;
  Download.Add('{#RuntimeUrl}', 'dotnet-desktop-runtime.exe', '');
  Download.Show;
  try
    try
      Download.Download;
    except
      Result := 'The .NET 10 Desktop Runtime could not be downloaded from Microsoft. ' + GetExceptionMessage + #13#10#13#10 +
        'Try again with a connection to the internet, or install it yourself first:'#13#10'https://dotnet.microsoft.com/download/dotnet/10.0';
    end;
  finally
    Download.Hide;
  end;
  if Result <> '' then
    Exit;
  Working.SetText('Installing the .NET 10 Desktop Runtime...', '');
  Working.Show;
  Working.Animate;
  try
    if not Exec(ExpandConstant('{tmp}\dotnet-desktop-runtime.exe'), '/install /quiet /norestart', '', SW_SHOWNORMAL, ewWaitUntilTerminated, Code) then
      Result := 'The .NET 10 Desktop Runtime could not be installed. ' + SysErrorMessage(Code)
    { 3010 means that it works after a restart, and usually before that too. }
    else if (Code <> 0) and (Code <> 3010) then
      Result := Format('The .NET 10 Desktop Runtime could not be installed. Its installer has ended with %d.', [Code]);
  finally
    Working.Hide;
  end;
end;

procedure InitializeWizard;
begin
  Working := CreateOutputMarqueeProgressPage('Installing', 'This takes a moment.');
  Download := CreateDownloadPage('Getting .NET', 'The program needs the .NET 10 Desktop Runtime from Microsoft, which is missing on this PC.', nil);
  Download.ShowBaseNameInsteadOfUrl := True;
end;

{ Nothing comes between the first page and installing, so its button says that. }
procedure CurPageChanged(Page: Integer);
begin
  if Page = wpWelcome then
    WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
end;

{ Everything happens here and not when files are copied, as only this can show what went wrong and leave nothing behind. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Text: String;
begin
  Result := '';
  { Not whether there are settings, as removing the program can keep those, but never the sign-in to Google. }
  WasNew := not FileExists(ExpandConstant('{commonpf64}\FamilyLinkWindows\') + Command);
  if not HasRuntime then
    Result := AddRuntime;
  if Result <> '' then
    Exit;
  Working.SetText('Installing Family Link for Windows...', '');
  Working.Show;
  Working.Animate;
  try
    ExtractTemporaryFiles('{tmp}\program\*');
    SetEnvironmentVariable('{#Marker}', '1');
    Result := RunProgram(ExpandConstant('{tmp}\program'), '--install', Text);
  finally
    Working.Hide;
  end;
  if Result <> '' then
    Result := 'Family Link for Windows could not be installed.'#13#10#13#10 + Result;
end;

{ Only the files next to it are needed to uninstall, and not the apps or the driver of the browser. }
procedure CopyProgram(Source, Target: String);
var
  Found: TFindRec;
begin
  if not ForceDirectories(Target) then
    RaiseException('A temporary folder could not be created.');
  if FindFirst(AddBackslash(Source) + '*', Found) then
  try
    repeat
      if (Found.Attributes and FILE_ATTRIBUTE_DIRECTORY = 0) and not CopyFile(AddBackslash(Source) + Found.Name, AddBackslash(Target) + Found.Name, False) then
        RaiseException(Found.Name + ' could not be copied.');
    until not FindNext(Found);
  finally
    FindClose(Found);
  end;
end;

procedure RemoveProgram;
var
  Installed, Copy, Parameters, Problem, Text: String;
begin
  Installed := ExpandConstant('{commonpf64}\FamilyLinkWindows');
  if not FileExists(AddBackslash(Installed) + Command) then
  begin
    Log('The program is gone already.');
    Exit;
  end;
  Parameters := '--uninstall';
  if not UninstallSilent and (MsgBox('Delete the settings too, such as which child each Windows account belongs to?'#13#10#13#10'Keep them if you want to install it again.', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES) then
    Parameters := Parameters + ' --purge';
  { From a copy, as it could not delete its own files. }
  Copy := ExpandConstant('{tmp}\program');
  try
    CopyProgram(Installed, Copy);
    SetEnvironmentVariable('{#Marker}', '1');
    Problem := RunProgram(Copy, Parameters, Text);
  except
    Problem := GetExceptionMessage;
  end;
  if Problem <> '' then
  begin
    SuppressibleMsgBox('Family Link for Windows could not be removed.'#13#10#13#10 + Problem, mbCriticalError, MB_OK, IDOK);
    { Keeps the entry, so that it can be tried again. }
    Abort;
  end;
  { The task that deletes the user of the reader is only there when Windows still uses its folder. }
  WaitsForRestart := FileExists(ExpandConstant('{sys}\Tasks\{#RemovalTask}'));
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    RemoveProgram;
end;

function UninstallNeedRestart: Boolean;
begin
  Result := WaitsForRestart;
end;
