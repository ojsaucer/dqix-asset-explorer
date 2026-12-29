# How far -ExportChecks gets in a given time, on a given build and workspace.
# The mode is started through cmd.exe with its output in a file, so a handle held by a child process
# cannot block this driver. On a timeout the whole tree is killed, and the file is read as it stands.
#   powershell -NoProfile -File tests/qa/Measure-DqixExportChecks.ps1 -Exe <build>\DQIXAssetExplorer.exe -Workspace <ws> -Seconds 900
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [int]$Seconds = 900,
    [string]$Receipt
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'ci\Invoke-DqixExclusive.ps1')
$benchmarkLock = Enter-DqixExclusive -Name 'benchmark' -Operation 'export checks measurement'
try {
$Exe = [IO.Path]::GetFullPath($Exe)
$workspace = [IO.Path]::GetFullPath($Workspace)
if (!(Test-Path -LiteralPath $Exe)) { throw "No executable at $Exe" }
$log = [Collections.Generic.List[string]]::new()
function Say([string]$Line) { Write-Output $Line; $log.Add($Line) }

$outFile = Join-Path ([IO.Path]::GetTempPath()) ('dqix-exportchecks-' + [guid]::NewGuid().ToString('N') + '.txt')
$before = @(Get-ChildItem -LiteralPath ([IO.Path]::GetTempPath()) -Directory -Filter 'v1-04-export-check-*' -ErrorAction SilentlyContinue | ForEach-Object FullName)
Say "EXE: $Exe"
Say ("EXE SHA256: " + (Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash.ToLowerInvariant())
Say "WORKSPACE: $workspace"
Say "BUDGET: $Seconds s"
Say "OUTPUT FILE: $outFile"

$line = '/c ""' + $Exe + '" -ExportChecks -Workspace "' + $workspace + '" > "' + $outFile + '" 2>&1"'
$info = New-Object System.Diagnostics.ProcessStartInfo
$info.FileName = 'cmd.exe'
$info.Arguments = $line
$info.UseShellExecute = $false
$info.CreateNoWindow = $true
$watch = [Diagnostics.Stopwatch]::StartNew()
$process = [Diagnostics.Process]::Start($info)
$finished = $process.WaitForExit($Seconds * 1000)
$watch.Stop()
if (!$finished) {
    # Only the tree started here is killed.
    & taskkill /T /F /PID $process.Id 2>&1 | Out-Null
    $process.WaitForExit(10000) | Out-Null
}
$text = if (Test-Path -LiteralPath $outFile) { [IO.File]::ReadAllText($outFile) } else { '' }
$lines = @($text -split "`r?`n" | Where-Object { $_.Trim().Length -gt 0 })
Say ("FINISHED: " + $finished)
Say ("EXIT: " + $(if ($finished) { $process.ExitCode } else { 'killed at the budget' }))
Say ("ELAPSED: " + [Math]::Round($watch.Elapsed.TotalSeconds, 1) + " s")
Say ("OUTPUT CHARS: " + $text.Length)
Say ("LINES: " + $lines.Count)
if ($lines.Count -gt 0) { Say ("FIRST: " + $lines[0]) }
if ($lines.Count -gt 1) { Say ("LAST: " + $lines[$lines.Count - 1]) }
if ($lines.Count -gt 1) {
    Say 'TAIL:'
    for ($i = [Math]::Max(0, $lines.Count - 15); $i -lt $lines.Count; $i++) { Say ("  " + $lines[$i]) }
}
$after = @(Get-ChildItem -LiteralPath ([IO.Path]::GetTempPath()) -Directory -Filter 'v1-04-export-check-*' -ErrorAction SilentlyContinue | ForEach-Object FullName)
$made = @($after | Where-Object { $before -notcontains $_ })
Say ("SAVE FOLDER MADE: " + $made.Count + $(if ($made.Count) { ' -> ' + ($made -join '; ') } else { '' }))
foreach ($folder in $made) {
    $files = @(Get-ChildItem -LiteralPath $folder -Recurse -File -ErrorAction SilentlyContinue)
    Say ("  " + $folder + ": " + $files.Count + " file(s)")
}
Say "KEPT: $outFile"
if (![String]::IsNullOrEmpty($Receipt)) {
    $header = @("ExportChecks measurement, $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')", '')
    [IO.File]::WriteAllLines([IO.Path]::GetFullPath($Receipt), ($header + $log), (New-Object Text.UTF8Encoding($false)))
    Say "RECEIPT: $([IO.Path]::GetFullPath($Receipt))"
}

} finally {
    Exit-DqixExclusive -Lease $benchmarkLock
}
