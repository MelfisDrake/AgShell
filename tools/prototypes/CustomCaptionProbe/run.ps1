param(
    [Parameter(Mandatory = $true)][string]$WorkspaceDirectory,
    [switch]$BuildOnly,
    [switch]$Show,
    [switch]$Interactive,
    [switch]$CaptureOwnRect,
    [double]$Left,
    [double]$Top,
    [ValidateRange(640, 800)][int]$Width = 660,
    [ValidateRange(260, 440)][int]$Height = 340,
    [ValidateRange(40, 45)][int]$Seconds = 45,
    [ValidateSet(2)][int]$WindowCount = 2
)
$ErrorActionPreference = 'Stop'
if (($BuildOnly -and ($Show -or $Interactive)) -or ($Show -and $Interactive)) { throw 'BuildOnly, Show and Interactive are mutually exclusive.' }
if ($CaptureOwnRect -and (!$Show -or $Interactive)) { throw 'CaptureOwnRect requires separately authorized Show.' }
if (($Show -or $Interactive) -and (!$PSBoundParameters.ContainsKey('Left') -or !$PSBoundParameters.ContainsKey('Top'))) {
    throw 'Show requires explicit, previously approved Left and Top coordinates.'
}
if (![IO.Path]::IsPathRooted($WorkspaceDirectory)) { throw 'WorkspaceDirectory must be absolute.' }
$workspace = [IO.Path]::GetFullPath($WorkspaceDirectory).TrimEnd('\')
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..')).TrimEnd('\')
if ($workspace.Equals($repository, [StringComparison]::OrdinalIgnoreCase) -or
    $workspace.StartsWith($repository + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Build output, profiles and evidence must be outside the repository.'
}
New-Item -ItemType Directory -Force -Path $workspace | Out-Null
$output = Join-Path $workspace 'bin'
$intermediate = (Join-Path $workspace 'obj') + '\'
$cache = Join-Path $env:USERPROFILE '.nuget\packages'
& dotnet build (Join-Path $PSScriptRoot 'CustomCaptionProbe.csproj') "-p:BaseIntermediateOutputPath=$intermediate" "-p:RestoreSources=$cache" '-p:NuGetAudit=false' -o $output
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
if (!$Show -and !$Interactive) { return }
# Show is a technical gate; prior specific user permission is still required.
$runDirectory = Join-Path $workspace ('run-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $runDirectory | Out-Null
$culture = [Globalization.CultureInfo]::InvariantCulture
$mode = if ($Interactive) { '--interactive' } else { '--show' }
$arguments = @($mode, $runDirectory, $Left.ToString($culture), $Top.ToString($culture),
    $Width.ToString($culture), $Height.ToString($culture), $Seconds.ToString($culture),
    $(if ($CaptureOwnRect) { 'capture' } else { 'no-capture' }))
$start = [Diagnostics.ProcessStartInfo]::new((Join-Path $output 'CustomCaptionProbe.exe'))
$start.UseShellExecute = $false
# ProcessStartInfo.ArgumentList is unavailable in Windows PowerShell 5.1.
if ($runDirectory.Contains('"')) { throw 'Invalid directory.' }
$start.Arguments = '{0} "{1}" {2}' -f $mode, $runDirectory, ($arguments[2..7] -join ' ')
$process = [Diagnostics.Process]::Start($start)
try {
    if (!$process.WaitForExit(47000)) { throw '47 second watchdog expired.' }
    if ($process.ExitCode -ne 0 -or !(Test-Path (Join-Path $runDirectory 'completed.json'))) {
        throw "Probe incomplete; inspect $runDirectory. Do not retry without permission."
    }
} finally {
    if (!$process.HasExited) {
        & taskkill.exe /PID $process.Id /T /F | Out-Null
        $process.WaitForExit(2000) | Out-Null
    }
    $process.Dispose()
}
