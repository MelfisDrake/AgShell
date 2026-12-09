param([string]$Repository = (Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference = 'Stop'
$source = Get-Content -LiteralPath (Join-Path $Repository 'installer\agshell.iss') -Raw
if ($source -notmatch '(?s)function MissingShortcut\(Path: String\): Boolean;\s*begin\s*Result := not FileExists\(ExpandConstant\(Path\)\);\s*end;') {
    throw 'Update the headless evaluator for the actual installer predicate'
}
$icons = [regex]::Match($source, '(?ms)^\[Icons\]\r?\n(.*?)^\[').Groups[1].Value
$entries = @([regex]::Matches($icons, 'Name: "(?<name>[^"]+)"; Filename: "(?<target>[^"]+)";[^\r\n]*Check: MissingShortcut\(''(?<check>[^'']+)''\)'))
if ($entries.Count -ne 2) { throw 'Both installer shortcuts must use the preservation predicate' }
if ($source -notmatch 'Filename: "\{userprograms\}\\AgShell.lnk"; Description: "\{cm:LaunchProgram,AgShell\}"; Flags: shellexec nowait postinstall skipifsilent') {
    throw 'Post-install launch must use the preserved Start Menu shortcut'
}
if ($source -match '(?i)User Pinned|TaskBar|launch-live|agshell-live-agents') { throw 'Installer must not rewrite pinned links or embed a personal route' }
$root = Join-Path ([IO.Path]::GetTempPath()) ('agshell-shortcuts-' + [guid]::NewGuid().ToString('N'))
$shell = New-Object -ComObject WScript.Shell
$roots = @{ userprograms = "$root\start"; userdesktop = "$root\desktop"; app = "$root\install" }
function Expand-Fixture([string]$value) {
    foreach ($key in $roots.Keys) { $value = $value.Replace('{' + $key + '}', $roots[$key]) }
    return $value
}
function Write-Link([string]$path, [string]$target, [string]$arguments = '') {
    $link = $shell.CreateShortcut($path)
    $link.TargetPath = $target
    $link.Arguments = $arguments
    $link.WorkingDirectory = $roots.app
    $link.Save()
}
function Apply-IconPlan {
    foreach ($entry in $entries) {
        $path = Expand-Fixture $entry.Groups['check'].Value
        if ($path -ne ((Expand-Fixture $entry.Groups['name'].Value) + '.lnk')) { throw 'Check and icon destination differ' }
        if (-not [IO.File]::Exists($path)) { Write-Link $path (Expand-Fixture $entry.Groups['target'].Value) }
    }
}
function Require([bool]$condition, [string]$message) { if (-not $condition) { throw $message } }
try {
    foreach ($path in @($roots.Values) + @("$root\pinned", "$root\chosen")) { [void][IO.Directory]::CreateDirectory($path) }
    [IO.File]::WriteAllText("$($roots.app)\agshell.exe", 'inert version 1; never executed')
    Apply-IconPlan
    $start = "$($roots.userprograms)\AgShell.lnk"
    $desktop = "$($roots.userdesktop)\AgShell.lnk"
    Require ($shell.CreateShortcut($start).TargetPath -eq "$($roots.app)\agshell.exe") 'Fresh install route'
    $launcher = "$root\chosen\launch.cmd"
    [IO.File]::WriteAllText($launcher, "@echo off`r`nset AGSHELL_STATE_DIR=$root\chosen`r`nrem Synthetic route, never executed`r`n")
    Write-Link $start $launcher
    Write-Link $desktop $launcher '--synthetic-argument'
    $pin = "$root\pinned\AgShell.lnk"
    Copy-Item -LiteralPath $start -Destination $pin
    $paths = @($start, $desktop, $pin, $launcher)
    $before = @{}
    foreach ($path in $paths) { $before[$path] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
    foreach ($version in 2..3) {
        [IO.File]::WriteAllText("$($roots.app)\agshell.exe", "inert version $version; never executed")
        Apply-IconPlan
        foreach ($path in $paths) { Require ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -eq $before[$path]) "Changed route: $path" }
        Require ($shell.CreateShortcut($start).TargetPath -eq $launcher) 'Start Menu route'
        Require ($shell.CreateShortcut($pin).TargetPath -eq $launcher) 'Pinned route'
        Require (-not [IO.Directory]::Exists("$root\old-profile")) 'Upgrade must not seed the old profile'
    }
    Remove-Item -LiteralPath $desktop
    Apply-IconPlan
    Require ($shell.CreateShortcut($desktop).TargetPath -eq "$($roots.app)\agshell.exe") 'Missing shortcut recreated'
    Write-Output 'PASS: actual temporary .lnk files; fresh install, two upgrades, customized Start Menu/desktop, unchanged pinned link/launcher, missing link recreated.'
    Write-Output 'Scope: source-derived icon plan and COM file readback only; no installer execution, ShellExecute, GUI, or real profile writes.'
} finally {
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell)
    if ([IO.Directory]::Exists($root)) { Remove-Item -LiteralPath $root -Recurse -Force }
}
