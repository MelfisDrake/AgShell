#define FixtureSource AddBackslash(SourcePath) + "payload"
[Setup]
AppId=AgShellEventLogUpgradeFixture
AppName=AgShell Event Log Upgrade Fixture
AppVersion=0.0.0
DefaultDirName={tmp}\unused
PrivilegesRequired=lowest
Uninstallable=no
CreateUninstallRegKey=no
DisableWelcomePage=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
CloseApplications=no
OutputBaseFilename=eventlog-upgrade-fixture

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
en.RestoreIncomplete=The previous installation could not be fully restored. Its backup was retained: %1
en.ResourceSecurityFailed=Resource permissions could not be preserved: %1
en.BackupFailed=The previous installation could not be backed up. Setup stopped before changing its files. File or directory: %1

[InstallDelete]
Type: filesandordirs; Name: "{app}\web"
Type: filesandordirs; Name: "{app}\themes"

[Files]
Source: "{#FixtureSource}\early.txt"; DestName: "AgShell.EventLog.dll"; Flags: dontcopy
Source: "{#FixtureSource}\early.txt"; DestDir: "{app}"
Source: "{#FixtureSource}\locked.txt"; DestDir: "{app}"
Source: "{#FixtureSource}\web\*"; DestDir: "{app}\web"
Source: "{#FixtureSource}\themes\*"; DestDir: "{app}\themes"

[Code]
#include "..\..\installer\eventlog-security.iss"
#include "..\..\installer\rollback.iss"

procedure CopyResourceSecurity(Source, Destination: String);
var
  Control: Word;
  Revision, Information, Error: LongWord;
  Owner, Group, Dacl, Sacl, Descriptor: DWORD_PTR;
  Expected: String;
begin
  Expected := ReadResourceSecurity(Source, 7);
  if ReadResourceSecurity(Destination, 3) <> ReadResourceSecurity(Source, 3) then
    RaiseException('Resource owner or group differs; cannot preserve security: ' + Destination);
  if ReadResourceSecurity(Destination, 7) = Expected then
    exit;
  Error := GetResourceSecurity(Source, 1, 7, Owner, Group, Dacl, Sacl, Descriptor);
  if Error <> 0 then
    RaiseException('Cannot read resource DACL (' + IntToStr(Error) + '): ' + Source);
  try
    if not ResourceSecurityControl(Descriptor, Control, Revision) then
      RaiseException('Cannot read resource security control: ' + Source);
    if ((Control and 4) = 0) or (Dacl = 0) then
      RaiseException('Resource has no DACL; cannot preserve security: ' + Source);
    Information := 4;
    if (Control and $1000) <> 0 then
      Information := Information or $80000000
    else
      Information := Information or $20000000;
    Error := SetResourceSecurity(Destination, 1, Information, 0, 0, Dacl, 0);
    if Error <> 0 then
      RaiseException('Cannot restore resource DACL (' + IntToStr(Error) + '): ' + Destination);
    if ReadResourceSecurity(Destination, 7) <> Expected then
      RaiseException('Restored resource security differs: ' + Destination);
  finally
    FreeResourceSecurity(Descriptor);
  end;
end;

procedure CancelButtonClick(CurPageID: Integer; var Cancel, Confirm: Boolean);
begin
  Confirm := False;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  DeniedSource: String;
begin
  if CurStep = ssInstall then
  begin
    SavePreviousFiles;
    InstallEventLogResource;
    DeniedSource := ExpandConstant('{param:DeniedSecuritySource|}');
    if DeniedSource <> '' then
    begin
      CopyResourceSecurity(DeniedSource, ExpandConstant('{app}\AgShell.EventLog.dll'));
      RaiseException('Fixture failure after replacement and access revocation');
    end;
    if ExpandConstant('{param:CancelAfterEarly|0}') = '1' then
      RaiseException('Fixture interruption after replacing resource');
  end;
  if CurStep = ssPostInstall then
    InstallationCommitted := True;
end;
