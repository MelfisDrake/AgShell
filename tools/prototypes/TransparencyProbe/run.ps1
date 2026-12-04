param(
    [Parameter(Mandatory = $true)][string]$WorkspaceDirectory,
    [ValidateSet('child', 'composition', 'child-layered', 'composition-layered', 'child-layered-chrome')]
    [string]$Renderer = 'child',
    [ValidateSet('alpha', 'none', 'glass-zero', 'blur-api', 'blur-api-region', 'mica', 'acrylic', 'uniform')]
    [string]$Mechanism = 'alpha',
    [switch]$BuildOnly
)
$ErrorActionPreference = 'Stop'
$workspace = [IO.Path]::GetFullPath($WorkspaceDirectory)
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..')).TrimEnd('\')
if ($workspace.Equals($repository, [StringComparison]::OrdinalIgnoreCase) -or
    $workspace.StartsWith($repository + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a workspace outside the repository for output, browser profiles and evidence.'
}
$project = Join-Path $PSScriptRoot 'TransparencyProbe.csproj'
$output = Join-Path $workspace 'bin'
$intermediate = (Join-Path $workspace 'obj') + '\'
$cache = Join-Path $env:USERPROFILE '.nuget\packages'
& dotnet build $project "-p:BaseIntermediateOutputPath=$intermediate" "-p:RestoreSources=$cache" -o $output
if ($LASTEXITCODE -ne 0) { throw 'Probe build failed.' }
if ($BuildOnly) { return }
$evidence = Join-Path $workspace ($Renderer + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $evidence | Out-Null
$process = Start-Process (Join-Path $output 'TransparencyProbe.exe') -ArgumentList ('"{0}" "{1}"' -f $evidence, $Renderer) -PassThru
$ready = Join-Path $evidence 'ready.json'
$deadline = (Get-Date).AddSeconds(20)
while (!(Test-Path $ready)) {
    if ($process.HasExited -or (Get-Date) -gt $deadline) { throw 'Probe did not become ready; inspect its external evidence directory.' }
    Start-Sleep -Milliseconds 100
}
$command = @{ id = [Guid]::NewGuid().ToString(); action = 'configure'; mechanism = $Mechanism;
    mode = 'compact'; alpha = 0.5; light = $false; opaqueReserve = $false }
$pending = Join-Path $evidence 'pending.json'
[IO.File]::WriteAllText($pending, ($command | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
Move-Item $pending (Join-Path $evidence 'command.json')
[PSCustomObject]@{ ProcessId = $process.Id; CommandDirectory = $evidence }
