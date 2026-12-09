param(
    [Parameter(Mandatory = $true)][string]$WorkspaceDirectory,
    [ValidateSet('alpha', 'redirection')][string]$Mechanism = 'redirection',
    [int]$Left = 1540,
    [int]$Top = 40,
    [ValidateRange(10, 60)][int]$Seconds = 45,
    [switch]$ShowCaptionExperiment,
    [switch]$BuildOnly
)
$ErrorActionPreference = 'Stop'
if ($BuildOnly -and $ShowCaptionExperiment) { throw 'BuildOnly and ShowCaptionExperiment are mutually exclusive.' }
if (![IO.Path]::IsPathRooted($WorkspaceDirectory)) { throw 'WorkspaceDirectory must be absolute.' }
$workspace = [IO.Path]::GetFullPath($WorkspaceDirectory)
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..')).TrimEnd('\')
if ($workspace.Equals($repository, [StringComparison]::OrdinalIgnoreCase) -or
    $workspace.StartsWith($repository + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a workspace outside the repository.'
}
& (Join-Path $PSScriptRoot 'run.ps1') -WorkspaceDirectory $workspace -BuildOnly
if (!$ShowCaptionExperiment) { return }
$evidence = Join-Path $workspace ('caption-' + $Mechanism + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $evidence | Out-Null
$executable = Join-Path $workspace 'bin\TransparencyProbe.exe'
$arguments = '--show-caption-experiment "{0}" {1} {2} {3} {4}' -f $evidence, $Mechanism, $Left, $Top, $Seconds
$process = Start-Process $executable -ArgumentList $arguments -PassThru
try {
    if (!$process.WaitForExit(($Seconds + 2) * 1000)) {
        & taskkill.exe /PID $process.Id /T /F | Out-Null
        $process.WaitForExit()
        throw 'Caption experiment exceeded its deadline; its process tree was terminated.'
    }
    if (Test-Path (Join-Path $evidence 'error.txt')) { throw "Caption experiment failed; inspect $evidence" }
    if (!(Test-Path (Join-Path $evidence 'completed.json'))) { throw "Caption experiment incomplete; inspect $evidence" }
    [PSCustomObject]@{ ProcessId = $process.Id; Exited = $process.HasExited; EvidenceDirectory = $evidence }
} finally {
    if (!$process.HasExited) { & taskkill.exe /PID $process.Id /T /F | Out-Null; $process.WaitForExit() }
    $process.Dispose()
}
