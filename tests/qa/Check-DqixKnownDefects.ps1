# Durable regression checks for the known defects (Master Directive QA-02 and QA-06).
# Each check runs the real program and prints DEFECT <id> REPRODUCED or DEFECT <id> ABSENT.
# A defect that is fixed prints ABSENT; the same script then guards against its return.
# This is a QA driver, so it is not named Test-*.ps1 and is not a gate suite.
#
# Example:
#   powershell -NoProfile -File tests/qa/Check-DqixKnownDefects.ps1 `
#     -Exe C:\Users\johnn\Desktop\v1-acceptance\app\DQIXAssetExplorer.exe `
#     -Workspace C:\Users\johnn\AppData\Local\v1-acceptance\ws-clean `
#     -Model  <build>\TEXTURE_2D\pac\d0001098\entry_00013\T00GDS01.nsbmd
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [string]$Model,
    [int]$BoundedSeconds = 90,
    # D-1 only makes sense against the packaged single-file exe. A folder build cannot show the P0.
    [switch]$Artifact,
    # A run that only repeats the P0, the silent self-test and the silent export checks.
    [switch]$SkipWorkspaceChecks
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Continue'
$root = Join-Path ([System.IO.Path]::GetTempPath()) ('dqix-defects-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root | Out-Null
$results = New-Object System.Collections.Generic.List[string]

function Run-Bounded {
    param([string]$Name, [string[]]$Arguments)
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = $Exe
    $info.Arguments = ($Arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $process = [System.Diagnostics.Process]::Start($info)
    $out = $process.StandardOutput.ReadToEndAsync()
    $err = $process.StandardError.ReadToEndAsync()
    $killed = $false
    if (-not $process.WaitForExit($BoundedSeconds * 1000)) {
        try { $process.Kill() } catch { }
        $killed = $true
        $process.WaitForExit(5000) | Out-Null
    }
    return @{ Exit = $(if ($killed) { 'timeout' } else { $process.ExitCode }); Out = $out.Result; Err = $err.Result }
}

function Say {
    param([string]$Id, [string]$Name, [bool]$Reproduced, [string]$Fact)
    $state = if ($Reproduced) { 'REPRODUCED' } else { 'ABSENT' }
    $line = "DEFECT $Id $Name => $state :: $Fact"
    Write-Output $line
    $results.Add($line)
}

function Grant-Write {
    param([string]$Path)
    & icacls $Path /inheritance:r /grant:r "$env:USERDOMAIN\$env:USERNAME:(OI)(CI)F" "SYSTEM:(OI)(CI)F" | Out-Null
}

Write-Output "EXE: $Exe"
if (Test-Path $Exe) {
    $file = Get-Item $Exe
    $sha = (Get-FileHash $Exe -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Output "EXE SIZE: $($file.Length) bytes"
    Write-Output "EXE SHA256: $sha"
}
Write-Output "WORKSPACE: $Workspace"
Write-Output ("BOUND: " + $BoundedSeconds + " s per run")

# D-1 The packaged artefact refuses a workspace its own launcher prepared inside (P0).
if ($Artifact) {
    $run = Run-Bounded -Name 'p0' -Arguments @('-Workspace', $Workspace, '-SelfTest')
    $text = $run.Out + $run.Err
    $p0 = $text -match 'dedicated data workspace|Runtime\\app|Access to the path'
    Say 'D-1' 'packaged exe workspace rejection' $p0 ("exit=$($run.Exit) " + (($text -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 1) -join ''))
} else {
    Write-Output 'DEFECT D-1 packaged exe workspace rejection => SKIPPED :: pass -Artifact to test the packaged exe'
}

# D-2 Unreadable workspace metadata crashes instead of one sentence.
if ($SkipWorkspaceChecks) {
    Write-Output 'DEFECT D-2 unreadable workspace metadata => SKIPPED :: -SkipWorkspaceChecks was given'
} else {
    $pointer = Get-ChildItem -Path $Workspace -Recurse -Filter 'prepared-workspace.json' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($pointer) {
        & icacls $pointer.FullName /deny "$env:USERDOMAIN\$env:USERNAME:(R)" | Out-Null
        $run = Run-Bounded -Name 'metadata' -Arguments @('-Workspace', $Workspace, '-SelfTest')
        & icacls $pointer.FullName /remove:d "$env:USERDOMAIN\$env:USERNAME" | Out-Null
        $text = $run.Out + $run.Err
        Say 'D-2' 'unreadable workspace metadata' ($text -match 'Unhandled exception|UnauthorizedAccessException') ("exit=$($run.Exit) " + (($text -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 1) -join ''))
    } else {
        Say 'D-2' 'unreadable workspace metadata' $true 'SKIP: no prepared-workspace.json in this workspace'
    }
}

# D-3 A read-only export destination crashes with a stack trace.
$denied = Join-Path $root 'readonly'
New-Item -ItemType Directory -Path $denied | Out-Null
$account = "$env:USERDOMAIN\$env:USERNAME"
& icacls $denied /deny "${account}:(OI)(CI)(W)" | Out-Null
$denyRules = @((Get-Acl $denied).Access | Where-Object { $_.AccessControlType -eq 'Deny' }).Count
if ($denyRules -eq 0) {
    Say 'D-3' 'read-only export destination' $false 'SKIP: the deny rule could not be applied in this shell; exact command in the matrix'
} else {
    $run = Run-Bounded -Name 'readonly' -Arguments @('-Workspace', $Workspace, '-Gltf', $Model, '-Out', $denied)
    & icacls $denied /remove:d $account | Out-Null
    $text = $run.Out + $run.Err
    Say 'D-3' 'read-only export destination' ($text -match 'Unhandled exception|UnauthorizedAccessException') ("exit=$($run.Exit) " + (($text -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 1) -join ''))
}

# D-4 A used export destination crashes instead of naming the refusal in one sentence.
if ($SkipWorkspaceChecks) {
    Write-Output 'DEFECT D-4 used export destination => SKIPPED :: -SkipWorkspaceChecks was given'
} else {
    $used = Join-Path $root 'used'
    Run-Bounded -Name 'used1' -Arguments @('-Workspace', $Workspace, '-Gltf', $Model, '-Out', $used) | Out-Null
    $run = Run-Bounded -Name 'used2' -Arguments @('-Workspace', $Workspace, '-Gltf', $Model, '-Out', $used)
    $text = $run.Out + $run.Err
    Say 'D-4' 'used export destination' ($text -match 'Unhandled exception|IOException') ("exit=$($run.Exit) " + (($text -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 1) -join ''))
}

# D-5 A corrupt resource stops the export with a stack trace, and writes no destination.
if ($SkipWorkspaceChecks) {
    Write-Output 'DEFECT D-5 corrupt resource input => SKIPPED :: -SkipWorkspaceChecks was given'
} elseif ($Model -and (Test-Path $Model)) {
    $bad = Join-Path $root 'corrupt.nsbmd'
    Copy-Item $Model $bad
    $bytes = [System.IO.File]::ReadAllBytes($bad)
    for ($i = 32; $i -lt 48 -and $i -lt $bytes.Length; $i++) { $bytes[$i] = 0xDE }
    [System.IO.File]::WriteAllBytes($bad, $bytes)
    $dest = Join-Path $root 'corrupt-out'
    $run = Run-Bounded -Name 'corrupt' -Arguments @('-Workspace', $Workspace, '-Gltf', $bad, '-Out', $dest)
    $text = $run.Out + $run.Err
    $made = Test-Path $dest
    Say 'D-5' 'corrupt resource input' ($text -match 'Unhandled exception|InvalidDataException') ("exit=$($run.Exit) destination_made=$made " + (($text -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 1) -join ''))
}

# D-6 The silent self-test: a bounded run that prints nothing and writes no report.
$diag = Join-Path $Workspace 'Diagnostics\SELFTEST.txt'
if (Test-Path $diag) { Remove-Item $diag -Force }
$run = Run-Bounded -Name 'selftest' -Arguments @('-Workspace', $Workspace, '-SelfTest')
$silent = (-not (Test-Path $diag)) -and (($run.Out + $run.Err).Trim().Length -eq 0)
Say 'D-6' 'silent self-test' $silent ("exit=$($run.Exit) report=$((Test-Path $diag)) output_chars=$(($run.Out + $run.Err).Trim().Length)")

# D-7 The silent export checks: a bounded run that prints nothing.
$run = Run-Bounded -Name 'exportchecks' -Arguments @('-ExportChecks', '-Workspace', $Workspace)
$silent = (($run.Out + $run.Err).Trim().Length -eq 0)
Say 'D-7' 'silent export checks' $silent ("exit=$($run.Exit) output_chars=$(($run.Out + $run.Err).Trim().Length)")

# D-8 The map load timeout in the self-test receipt.
if (Test-Path $diag) {
    $receipt = Get-Content $diag -Raw
    Say 'D-8' 'map load timeout in self-test' ($receipt -match '120000') (($receipt -split "`r?`n" | Where-Object { $_ -match 'Result' } | Select-Object -First 1))
} else {
    Say 'D-8' 'map load timeout in self-test' $true 'SKIP: no SELFTEST.txt (see D-6)'
}

# Manual steps that a script cannot run here: preparation (needs 20 to 40 minutes and 10 GB) and the
# four-minute export-check waits. The exact commands live in docs/release/ACCEPTANCE_MATRIX.md.
Write-Output 'MANUAL F-02 cache permissions: copy a workspace, run -SelfTest, expect "Cache is not private/current-user owned." until icacls gives the cache an explicit owner rule.'
Write-Output 'MANUAL F-06 restart after preparation: prepare a new workspace with a real ROM, watch for "Close and start the viewer again".'

$reproduced = @($results | Where-Object { $_ -match '=> REPRODUCED ' }).Count
Write-Output "SUMMARY: $reproduced of $($results.Count) checks reproduced a defect."
Write-Output "TEMP: $root"
