var
  PreviousEventLogSecuritySaved: Boolean;
  NewEventLogResource, NewEventLogDirectory: Boolean;
  PreviousEventLogDescriptor, PreviousEventLogOwnerGroup, PreviousEventLogSddl: String;

function GetFileSecurity(Name: String; Information: LongWord; Descriptor: String;
  Size: LongWord; var Needed: LongWord): Boolean;
  external 'GetFileSecurityW@advapi32.dll stdcall';
function ResourceSecurityControl(Descriptor: DWORD_PTR; var Control: Word;
  var Revision: LongWord): Boolean;
  external 'GetSecurityDescriptorControl@advapi32.dll stdcall';
function GetResourceSecurity(Name: String; ObjectType, Information: LongWord;
  var Owner, Group, Dacl, Sacl, Descriptor: DWORD_PTR): LongWord;
  external 'GetNamedSecurityInfoW@advapi32.dll stdcall';
function SetResourceSecurity(Name: String; ObjectType, Information: LongWord;
  Owner, Group, Dacl, Sacl: DWORD_PTR): LongWord;
  external 'SetNamedSecurityInfoW@advapi32.dll stdcall';
function FreeResourceSecurity(Descriptor: DWORD_PTR): DWORD_PTR;
  external 'LocalFree@kernel32.dll stdcall';
function ReplaceResourceFile(Replaced, Replacement: String; Backup: DWORD_PTR;
  Flags: LongWord; Exclude, Reserved: DWORD_PTR): Boolean;
  external 'ReplaceFileW@kernel32.dll stdcall';
function CreateResourceTemp(Directory, Prefix: String; Unique: LongWord; Buffer: String): LongWord;
  external 'GetTempFileNameW@kernel32.dll stdcall';
function ResourceSecurityDacl(Descriptor: DWORD_PTR; var Present: Integer;
  var Dacl: DWORD_PTR; var Defaulted: Integer): Boolean;
  external 'GetSecurityDescriptorDacl@advapi32.dll stdcall';
function ResourceSecurityText(Descriptor: DWORD_PTR; Revision, Information: LongWord;
  var Text: DWORD_PTR; var Size: LongWord): Boolean;
  external 'ConvertSecurityDescriptorToStringSecurityDescriptorW@advapi32.dll stdcall';
function ResourceSecurityFromText(Text: String; Revision: LongWord;
  var Descriptor: DWORD_PTR; var Size: LongWord): Boolean;
  external 'ConvertStringSecurityDescriptorToSecurityDescriptorW@advapi32.dll stdcall';
function CopyResourceSecurityText(Destination: String; Source: DWORD_PTR; Size: Integer): DWORD_PTR;
  external 'lstrcpynW@kernel32.dll stdcall';

function ReadResourceSecurity(Name: String; Information: LongWord): String;
var
  Needed: LongWord;
begin
  Needed := 0;
  GetFileSecurity(Name, Information, '', 0, Needed);
  if (Needed = 0) or (Needed > 65536) then
    RaiseException('Cannot read resource security: ' + Name);
  Result := StringOfChar(#0, (Needed + 1) div 2);
  if not GetFileSecurity(Name, Information, Result, Length(Result) * 2, Needed) then
    RaiseException('Cannot read resource security: ' + Name);
end;

procedure SaveEventLogSecurity(Source, Backup: String);
var
  Owner, Group, Dacl, Sacl, Descriptor, Text: DWORD_PTR;
  Size: LongWord;
  Terminator: Integer;
  Lines: TArrayOfString;
begin
  if not FileExists(Source) then
    exit;
  PreviousEventLogDescriptor := ReadResourceSecurity(Source, 7);
  PreviousEventLogOwnerGroup := ReadResourceSecurity(Source, 3);
  if ReadResourceSecurity(Backup, 3) <> PreviousEventLogOwnerGroup then
    RaiseException('Resource owner or group cannot be preserved');
  if GetResourceSecurity(Source, 1, 7, Owner, Group, Dacl, Sacl, Descriptor) <> 0 then
    RaiseException('Cannot read resource security');
  try
    if not ResourceSecurityText(Descriptor, 1, 7, Text, Size) then
      RaiseException('Cannot serialize resource security');
    try
      if (Text = 0) or (Size = 0) or (Size > 65536) then
        RaiseException('Invalid resource security text buffer');
      PreviousEventLogSddl := StringOfChar(#1, Size);
      CopyResourceSecurityText(PreviousEventLogSddl, Text, Size);
      Terminator := Pos(#0, PreviousEventLogSddl);
      if (Terminator = 0) or (Terminator > Length(PreviousEventLogSddl)) then
        RaiseException('Unterminated resource security text');
      SetLength(PreviousEventLogSddl, Terminator - 1);
    finally
      FreeResourceSecurity(Text);
    end;
  finally
    FreeResourceSecurity(Descriptor);
  end;
  { A separate descriptor avoids rebasing inherited ACEs onto the backup directory. }
  Backup := ExtractFileDir(Backup) + '-eventlog.sddl';
  if FileExists(Backup) then
    RaiseException('Resource security backup already exists: ' + Backup);
  SetArrayLength(Lines, 1);
  Lines[0] := PreviousEventLogSddl;
  if not SaveStringsToUTF8File(Backup, Lines, False) then
    RaiseException('Cannot save resource security: ' + Backup);
  PreviousEventLogSecuritySaved := True;
end;

procedure RestoreEventLogSecurity(Backup: String);
var
  Descriptor, Dacl: DWORD_PTR;
  Size, Revision, Information, Error: LongWord;
  Control: Word;
  Present, Defaulted: Integer;
  Resources: String;
begin
  Resources := ExpandConstant('{app}\AgShell.EventLog.dll');
  if PreviousEventLogSecuritySaved then
  begin
    if ReadResourceSecurity(Resources, 3) <> PreviousEventLogOwnerGroup then
      RaiseException('Resource owner or group differs after rollback');
    if ReadResourceSecurity(Resources, 7) = PreviousEventLogDescriptor then
      exit;
    if not ResourceSecurityFromText(PreviousEventLogSddl, 1, Descriptor, Size) then
      RaiseException('Cannot parse resource security backup');
    try
      if not ResourceSecurityControl(Descriptor, Control, Revision) then
        RaiseException('Cannot read resource security control');
      if not ResourceSecurityDacl(Descriptor, Present, Dacl, Defaulted) then
        RaiseException('Cannot read resource DACL');
      if Present = 0 then
        RaiseException('Resource has no DACL');
      Information := 4;
      if (Control and $1000) <> 0 then
        Information := Information or $80000000
      else
        Information := Information or $20000000;
      Error := SetResourceSecurity(Resources, 1, Information, 0, 0, Dacl, 0);
      if Error <> 0 then
        RaiseException('Cannot restore resource DACL (' + IntToStr(Error) + ')');
      if ReadResourceSecurity(Resources, 7) <> PreviousEventLogDescriptor then
        RaiseException('Restored resource security differs');
    finally
      FreeResourceSecurity(Descriptor);
    end;
  end
  else if NewEventLogResource then
  begin
    if FileExists(ExpandConstant('{app}\AgShell.EventLog.dll')) then
      if not DeleteFile(ExpandConstant('{app}\AgShell.EventLog.dll')) then
        RaiseException('Cannot remove new event log resource after rollback');
    if NewEventLogDirectory then
      RemoveDir(ExpandConstant('{app}'));
  end;
end;
