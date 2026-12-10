param(
    [Parameter(Mandatory = $true)][string]$Root,
    [Parameter(Mandatory = $true)][ValidateSet('Prepare', 'Run')][string]$Mode,
    [string]$CaseNames = ''
)
$ErrorActionPreference = 'Stop'
$rootPath = [IO.Path]::GetFullPath($Root).TrimEnd('\')
if ($rootPath -eq [IO.Path]::GetPathRoot($rootPath).TrimEnd('\')) { throw 'A dedicated fixture directory is required' }
$cursor = $rootPath
while ($cursor) {
    if ((Test-Path -LiteralPath $cursor) -and ((Get-Item -LiteralPath $cursor).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse points are not allowed' }
    $cursor = [IO.Path]::GetDirectoryName($cursor)
}
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
if (([Security.Principal.WindowsPrincipal]::new($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Run this fixture without elevation' }
$service = [Security.Principal.SecurityIdentifier]::new('S-1-5-80-880578595-1860270145-482643319-2788375705-1540778122')
$other = [Security.Principal.SecurityIdentifier]::new('S-1-5-21-111111111-222222222-333333333-4001')
$ownerRights = [Security.Principal.SecurityIdentifier]::new('S-1-3-4')
function RestoreDeniedFixture([string]$Path, [string]$Sddl) {
    [IO.File]::Delete($Path)
    [IO.File]::WriteAllText($Path, 'old resource')
    $restore = [Security.AccessControl.FileSecurity]::new()
    $restore.SetSecurityDescriptorSddlForm($Sddl, [Security.AccessControl.AccessControlSections]::Access)
    ([IO.FileInfo]::new($Path)).SetAccessControl($restore)
}
function OpenDeniedObservation([string]$Path) {
    if (!('DeniedFileIdentity' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
public static class DeniedFileIdentity {
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, [Out] byte[] info);
    public static string Read(SafeFileHandle handle) {
        byte[] info = new byte[52];
        if (!GetFileInformationByHandle(handle, info)) throw new Win32Exception(Marshal.GetLastWin32Error());
        // Volume serial and file index identify the NTFS file object.
        return BitConverter.ToUInt32(info, 28) + ":" + BitConverter.ToUInt64(info, 44);
    }
}
'@
    }
    return [IO.FileStream]::new($Path, [IO.FileMode]::Open, [Security.AccessControl.FileSystemRights]'ReadData,ReadPermissions', [IO.FileShare]'ReadWrite,Delete', 4096, [IO.FileOptions]::None)
}
function ObserveDeniedFixture([string]$Path, [IO.FileStream]$Held, [string]$ExpectedSddl) {
    $current = [IO.FileStream]::new($Path, [IO.FileMode]::Open, [Security.AccessControl.FileSystemRights]::ReadData, [IO.FileShare]'ReadWrite,Delete', 4096, [IO.FileOptions]::None)
    try {
        $sameFile = [String]::Equals([DeniedFileIdentity]::Read($Held.SafeFileHandle), [DeniedFileIdentity]::Read($current.SafeFileHandle), [StringComparison]::Ordinal)
        $actual = $Held.GetAccessControl().Sddl
        $Held.Position = 0
        $reader = [IO.StreamReader]::new($Held, [Text.Encoding]::UTF8, $true, 4096, $true)
        try { $text = $reader.ReadToEnd() } finally { $reader.Dispose() }
        $denied = $false
        try { $null = (Get-Item -LiteralPath $Path).GetAccessControl() }
        catch [UnauthorizedAccessException] { $denied = $true }
        return [ordered]@{sameFile=$sameFile;resourceSddl=$actual;expectedDeniedSddl=$ExpectedSddl;descriptorPreserved=[String]::Equals($actual,$ExpectedSddl,[StringComparison]::Ordinal);contentPreserved=($text -ceq 'old resource');readControlDenied=$denied;observedBeforeCleanup=$true}
    } finally { $current.Dispose() }
}
function AssertDeniedObservation($Observation) {
    if (!$Observation.sameFile -or !$Observation.descriptorPreserved -or !$Observation.contentPreserved -or !$Observation.readControlDenied) { throw 'Denied preflight changed file identity, content, descriptor or access denial before cleanup' }
}
function AssertSecuritySidecar([string]$Path, [string]$ExpectedSddl) {
    $text = [IO.File]::ReadAllText($Path)
    if ($text.IndexOf([char]0) -ge 0 -or ![String]::Equals($text, ($ExpectedSddl + "`r`n"), [StringComparison]::Ordinal)) { throw 'Retained resource descriptor contains NUL or differs from original SDDL' }
}
function Descriptor([string]$Path) {
    return (Get-Item -LiteralPath $Path).GetAccessControl().Sddl
}
function Hash([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
$manifestPath = Join-Path $rootPath 'fixture-manifest.json'
$exe = Join-Path $rootPath 'compile\eventlog-upgrade-fixture.exe'
if ($Mode -eq 'Prepare') {
    if (Test-Path -LiteralPath $manifestPath) { throw 'Fixture is already prepared' }
    if (!(Test-Path -LiteralPath $exe)) { throw 'Compile eventlog-upgrade-fixture.iss into Root\compile first' }
    $rows = @()
    $specs = @(
        @('success-inherited-read', $false, $true, 'success'),
        @('success-protected-read', $true, $true, 'success'),
        @('success-inherited-no-read', $false, $false, 'success'),
        @('success-protected-no-read', $true, $false, 'success'),
        @('cancel-inherited', $false, $true, 'cancel'),
        @('cancel-protected', $true, $true, 'cancel'),
        @('busy', $false, $true, 'busy'),
        @('denied-preflight', $false, $true, 'denied-preflight'),
        @('denied-restore', $false, $true, 'denied-restore'),
        @('fresh', $false, $false, 'fresh')
    )
    New-Item -ItemType Directory -Path (Join-Path $rootPath 'logs') | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $rootPath 'runtime') | Out-Null
    foreach ($spec in $specs) {
        $dir = Join-Path $rootPath ('cases\' + $spec[0])
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
        $privateAcl = (Get-Item -LiteralPath $dir).GetAccessControl()
        $privateAcl.SetAccessRuleProtection($true, $false)
        foreach ($principal in @($identity.User, [Security.Principal.SecurityIdentifier]::new('S-1-5-18'), [Security.Principal.SecurityIdentifier]::new('S-1-5-32-544'))) {
            $privateAcl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($principal, [Security.AccessControl.FileSystemRights]::FullControl, [Security.AccessControl.InheritanceFlags]'ContainerInherit,ObjectInherit', [Security.AccessControl.PropagationFlags]::None, [Security.AccessControl.AccessControlType]::Allow))
        }
        (Get-Item -LiteralPath $dir).SetAccessControl($privateAcl)
        $dll = Join-Path $dir 'AgShell.EventLog.dll'
        foreach ($name in @('early.txt','locked.txt','neighbor.txt')) { [IO.File]::WriteAllText((Join-Path $dir $name), "old $name") }
        foreach ($name in @('web','themes')) {
            New-Item -ItemType Directory -Path (Join-Path $dir $name) | Out-Null
            [IO.File]::WriteAllText((Join-Path $dir "$name\old.txt"), "old $name")
        }
        if ($spec[3] -ne 'fresh') {
            [IO.File]::WriteAllText($dll, 'old resource')
            $acl = (Get-Item -LiteralPath $dll).GetAccessControl()
            $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($other, [Security.AccessControl.FileSystemRights]::ReadAttributes, [Security.AccessControl.AccessControlType]::Allow))
            $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($other, [Security.AccessControl.FileSystemRights]::WriteData, [Security.AccessControl.AccessControlType]::Deny))
            if ($spec[2]) { $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($service, [Security.AccessControl.FileSystemRights]::Read, [Security.AccessControl.AccessControlType]::Allow)) }
            $acl.SetAccessRuleProtection($spec[1], $true)
            (Get-Item -LiteralPath $dll).SetAccessControl($acl)
        }
        $deniedSource = ''
        if ($spec[3] -eq 'denied-restore') {
            $deniedSource = Join-Path $dir 'denied-security.dll'
            [IO.File]::WriteAllText($deniedSource, 'ordinary fixture file')
            $deny = (Get-Item -LiteralPath $deniedSource).GetAccessControl()
            $deny.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($ownerRights, [Security.AccessControl.FileSystemRights]::ChangePermissions, [Security.AccessControl.AccessControlType]::Deny))
            (Get-Item -LiteralPath $deniedSource).SetAccessControl($deny)
        }
        $rows += [ordered]@{name=$spec[0];directory=$dir;kind=$spec[3];expectedServiceRead=$spec[2];resourceSddl=$(if (Test-Path -LiteralPath $dll) { Descriptor $dll } else { $null });directorySddl=(Descriptor $dir);neighborSddl=(Descriptor (Join-Path $dir 'neighbor.txt'));deniedSource=$deniedSource}
    }
    [ordered]@{exe=$exe;exeSHA256=(Hash $exe);root=$rootPath;identity=$identity.User.Value;cases=$rows;preparedUtc=[DateTime]::UtcNow.ToString('o')} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
    Write-Output 'PREPARED_ONLY; installer has not run'
    exit 0
}
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if ($manifest.root -ne $rootPath -or $manifest.exeSHA256 -ne (Hash $exe) -or $manifest.identity -ne $identity.User.Value) { throw 'Prepared fixture provenance differs' }
$started = [Diagnostics.Stopwatch]::StartNew()
$results = @()
$selected = @($manifest.cases)
if ($CaseNames) {
    $requested = $CaseNames.Split(',')
    $selected = @($manifest.cases | Where-Object { $_.name -in $requested })
    if ($selected.Count -ne $requested.Count) { throw 'Unknown or duplicate selected case names' }
    $savedResults = Join-Path $rootPath 'results.json'
    if (Test-Path -LiteralPath $savedResults) {
        $priorResults = Get-Content -LiteralPath $savedResults -Raw | ConvertFrom-Json
        $results = @($priorResults)
    }
    if (@($results | Where-Object { $_.name -in $requested }).Count) { throw 'A selected case already passed; prepare clean inputs before repeating it' }
}
foreach ($case in $selected) {
    $dir = $case.directory
    $dll = Join-Path $dir 'AgShell.EventLog.dll'
    $deniedHandle = $null
    $deniedObservation = $null
    $deniedSddl = $null
    try {
        $locked = $null
        $process = $null
        $log = Join-Path $rootPath ('logs\' + $case.name + '.log')
        $arguments = @('/SP-', '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/NOCLOSEAPPLICATIONS', ('/DIR="' + $dir + '"'), ('/LOG="' + $log + '"'))
        if ($case.kind -eq 'cancel') { $arguments += '/CancelAfterEarly=1' }
        if ($case.kind -eq 'denied-restore') { $arguments += '/DeniedSecuritySource="' + $case.deniedSource + '"' }
        try {
            if ($case.kind -eq 'busy') { $locked = [IO.File]::Open((Join-Path $dir 'locked.txt'), [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read) }
            if ($case.kind -eq 'denied-preflight') {
                $deniedHandle = OpenDeniedObservation $dll
                $deny = $deniedHandle.GetAccessControl()
                $deny.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($ownerRights, [Security.AccessControl.FileSystemRights]::ReadPermissions, [Security.AccessControl.AccessControlType]::Deny))
                (Get-Item -LiteralPath $dll).SetAccessControl($deny)
                $deniedSddl = $deniedHandle.GetAccessControl().Sddl
            }
            $start = [Diagnostics.ProcessStartInfo]::new($exe, ($arguments -join ' '))
            $start.UseShellExecute = $false
            $start.CreateNoWindow = $true
            $start.EnvironmentVariables['TEMP'] = Join-Path $rootPath 'runtime'
            $start.EnvironmentVariables['TMP'] = Join-Path $rootPath 'runtime'
            $process = [Diagnostics.Process]::Start($start)
            $remaining = [Math]::Max(1, 90000 - [int]$started.ElapsedMilliseconds)
            if (!$process.WaitForExit($remaining)) {
                & "$env:SystemRoot\System32\taskkill.exe" /PID $process.Id /T /F | Out-Null
                throw 'Fixture exceeded its overall 90 second deadline; own process tree terminated'
            }
            $exitCode = $process.ExitCode
        } finally {
            if ($locked) { $locked.Dispose() }
            if ($process) { $process.Dispose() }
            if ($deniedHandle -and $deniedSddl) {
                try { $deniedObservation = ObserveDeniedFixture $dll $deniedHandle $deniedSddl }
                catch {
                    @{observationError=$_.Exception.Message;observedBeforeCleanup=$true} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $rootPath ('logs\' + $case.name + '-before-cleanup.json')) -Encoding UTF8
                    throw
                }
                $deniedObservation | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $rootPath ('logs\' + $case.name + '-before-cleanup.json')) -Encoding UTF8
            }
        }
        $success = $case.kind -in @('success', 'fresh')
        if ($success -ne ($exitCode -eq 0)) { throw "Unexpected installer exit $exitCode for $($case.name)" }
        if ($case.kind -eq 'denied-preflight') { AssertDeniedObservation $deniedObservation }
        $actual = if ($deniedHandle) { $deniedObservation.resourceSddl } else { Descriptor $dll }
        $expectedSddl = if ($deniedHandle) { $deniedSddl } else { $case.resourceSddl }
        if ($case.kind -notin @('fresh','denied-restore') -and $actual -cne $expectedSddl) { throw "Resource security differs for $($case.name)" }
        $expectedText = if ($success) { "new early bytes`n" } else { 'old resource' }
        if ($case.kind -notin @('denied-restore','denied-preflight') -and [IO.File]::ReadAllText($dll).Replace("`r`n", "`n") -ne $expectedText) { throw "Resource content differs for $($case.name)" }
        if ((Descriptor $dir) -ne $case.directorySddl -or (Descriptor (Join-Path $dir 'neighbor.txt')) -ne $case.neighborSddl) { throw 'ACL changed outside resource' }
        if ([IO.File]::ReadAllText((Join-Path $dir 'neighbor.txt')) -ne 'old neighbor.txt') { throw 'Neighbor content changed' }
        $actualAcl = if ($deniedHandle) { $deniedHandle.GetAccessControl() } else { (Get-Item -LiteralPath $dll).GetAccessControl() }
        $rules = @($actualAcl.GetAccessRules($true,$false,[Security.Principal.SecurityIdentifier]) | Where-Object { $_.IdentityReference -eq $service })
        if ($case.kind -ne 'denied-restore' -and [bool]$rules.Count -ne [bool]$case.expectedServiceRead) { throw 'Service access was added or lost' }
        if (!$success) {
            foreach ($name in @('early.txt','locked.txt')) {
                if ([IO.File]::ReadAllText((Join-Path $dir $name)) -ne "old $name") { throw 'Rollback file content differs' }
            }
            foreach ($name in @('web','themes')) {
                if ([IO.File]::ReadAllText((Join-Path $dir "$name\old.txt")) -ne "old $name") { throw 'Rollback directory content differs' }
            }
        }
        $logText = Get-Content -LiteralPath $log -Raw
        if ($case.kind -eq 'denied-restore' -and $logText -notmatch 'Cannot restore resource DACL') { throw 'Restoration failure was not reached' }
        $retainedBackup = $null
        if ($case.kind -eq 'denied-restore') {
            $match = [regex]::Match($logText, 'backup retained at ([^\r\n]+)')
            if (!$match.Success) { throw 'Failed restoration did not retain its backup' }
            $retainedBackup = $match.Groups[1].Value
            if (!$retainedBackup.StartsWith((Join-Path $rootPath 'runtime\'), [StringComparison]::OrdinalIgnoreCase)) { throw 'Backup escaped fixture runtime' }
            $saved = Join-Path $retainedBackup 'AgShell.EventLog.dll'
            AssertSecuritySidecar ($retainedBackup + '-eventlog.sddl') $case.resourceSddl
            if ([IO.File]::ReadAllText($saved) -ne 'old resource') { throw 'Retained resource backup lost original bytes or descriptor' }
        }
        if ($case.kind -eq 'denied-preflight' -and $logText -notmatch 'Cannot preserve resource security|Cannot back up installation file') { throw 'Preflight security failure was not reached' }
        $results += [ordered]@{name=$case.name;exitCode=$exitCode;resourceSddl=$actual;descriptorPreserved=($actual -ceq $expectedSddl);deniedObservation=$deniedObservation;serviceRead=[bool]$rules.Count;unrelatedAclUnchanged=$true;contentAndRollbackVerified=$true;retainedBackup=$retainedBackup}
        $results | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $rootPath 'results.json') -Encoding UTF8
    } finally {
        if ($deniedHandle) {
            $deniedHandle.Dispose()
            RestoreDeniedFixture $dll $case.resourceSddl
        }
    }
}
Write-Output ("PASS cases=" + $results.Count + '; elapsed=' + $started.Elapsed)
