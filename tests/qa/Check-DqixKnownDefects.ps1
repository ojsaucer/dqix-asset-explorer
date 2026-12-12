# Durable regression checks for the known defects (Master Directive QA-02 and QA-06).
# Each check runs the real program and prints DEFECT <id> <name> => REPRODUCED | ABSENT | MISNAMED.
#   REPRODUCED  the old fault is still there.
#   ABSENT      the fault is fixed; the same script now guards against its return.
#   MISNAMED    the crash is gone but the sentence does not name the real cause.
# This is a QA driver, so it is not named Test-*.ps1 and is not a gate suite.
#
# The model can come from tests/qa/synthetic, so the export checks need no ROM and no workspace:
#   powershell -NoProfile -File tests/qa/Check-DqixKnownDefects.ps1 `
#     -Exe C:\Users\johnn\Desktop\v1-acceptance\builds\DQIXAssetExplorer-437244b-437244b\DQIXAssetExplorer.exe `
#     -Workspace C:\Users\johnn\AppData\Local\v1-acceptance\ws-clean -Model tests\qa\synthetic\unit.nsbmd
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
# The committed synthetic model is the default, so a defect can be retested with no ROM present.
if ([String]::IsNullOrEmpty($Model)) {
    $candidate = Join-Path $PSScriptRoot 'synthetic\unit.nsbmd'
    if (Test-Path -LiteralPath $candidate) { $Model = $candidate }
}
$root = Join-Path ([System.IO.Path]::GetTempPath()) ('dqix-defects-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root | Out-Null
$results = New-Object System.Collections.Generic.List[string]

function Run-Bounded {
    param([string]$Name, [string[]]$Arguments, [int]$Seconds = 0)
    $limit = if ($Seconds -gt 0) { $Seconds } else { $BoundedSeconds }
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
    if (-not $process.WaitForExit($limit * 1000)) {
        try { $process.Kill() } catch { }
        $killed = $true
        $process.WaitForExit(5000) | Out-Null
    }
    return @{ Exit = $(if ($killed) { 'timeout' } else { $process.ExitCode }); Out = $out.Result; Err = $err.Result }
}

function Say([string]$Id, [string]$Name, [bool]$Reproduced, [string]$Fact) {
    $state = if ($Reproduced) { 'REPRODUCED' } else { 'ABSENT' }
    $line = "DEFECT $Id $Name => $state :: $Fact"
    Write-Output $line
    $results.Add($line)
}

function Say-State([string]$Id, [string]$Name, [string]$State, [string]$Fact) {
    $line = "DEFECT $Id $Name => $State :: $Fact"
    Write-Output $line
    $results.Add($line)
}

function First-Line([string]$Text) {
    return (($Text -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 1) -join '')
}

Write-Output "EXE: $Exe"
if (Test-Path $Exe) {
    $file = Get-Item $Exe
    $sha = (Get-FileHash $Exe -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Output "EXE SIZE: $($file.Length) bytes"
    Write-Output "EXE SHA256: $sha"
}
Write-Output "WORKSPACE: $Workspace"
Write-Output "MODEL: $Model"
Write-Output ("" + "BOUND: " + $BoundedSeconds + " s per run")

# D-1 The packaged artefact refuses a workspace its own launcher prepared inside (P0).
if ($Artifact) {
    $run = Run-Bounded -Name 'p0' -Arguments @('-Workspace', $Workspace, '-SelfTest')
    $text = $run.Out + $run.Err
    $p0 = $text -match 'dedicated data workspace|Runtime\\app|Access to the path'
    Say 'D-1' 'packaged exe workspace rejection' $p0 ("exit=$($run.Exit) " + (First-Line $text))
} else {
    Write-Output 'DEFECT D-1 packaged exe workspace rejection => SKIPPED :: pass -Artifact to test the packaged exe'
}

# D-2 Unreadable workspace metadata crashes instead of one sentence.
if ($SkipWorkspaceChecks) {
    Write-Output 'DEFECT D-2 unreadable workspace metadata => SKIPPED :: -SkipWorkspaceChecks was given'
} else {
    $pointer = Get-ChildItem -Path $Workspace -Recurse -Filter 'prepared-workspace.json' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($pointer) {
        # The braces keep PowerShell from reading "$env:USERNAME:(R)" as a scope-qualified name.
        & icacls $pointer.FullName /deny "${env:USERDOMAIN}\${env:USERNAME}:(R)" | Out-Null
        $run = Run-Bounded -Name 'metadata' -Arguments @('-Workspace', $Workspace, '-SelfTest')
        & icacls $pointer.FullName /remove:d "$env:USERDOMAIN\$env:USERNAME" | Out-Null
        $text = $run.Out + $run.Err
        if ($text -match 'Unhandled exception|UnauthorizedAccessException') {
            Say-State 'D-2' 'unreadable workspace metadata' 'REPRODUCED' ("exit=$($run.Exit) " + (First-Line $text))
        } elseif ($text -match 'Cannot read|denied|not readable') {
            Say-State 'D-2' 'unreadable workspace metadata' 'ABSENT' ("exit=$($run.Exit) " + (First-Line $text))
        } else {
            Say-State 'D-2' 'unreadable workspace metadata' 'MISNAMED' ("exit=$($run.Exit) " + (First-Line $text))
        }
    } else {
        Write-Output 'DEFECT D-2 unreadable workspace metadata => SKIPPED :: no prepared-workspace.json in this workspace'
    }
}

# D-3 A read-only export destination crashes with a stack trace.
$denied = Join-Path $root 'readonly'
New-Item -ItemType Directory -Path $denied | Out-Null
$account = "$env:USERDOMAIN\$env:USERNAME"
& icacls $denied /deny "${account}:(OI)(CI)(W)" | Out-Null
$denyRules = @((Get-Acl $denied).Access | Where-Object { $_.AccessControlType -eq 'Deny' }).Count
if ([String]::IsNullOrEmpty($Model) -or !(Test-Path -LiteralPath $Model)) {
    Write-Output 'DEFECT D-3 read-only export destination => SKIPPED :: pass -Model <model.nsbmd>; tests\qa\synthetic\unit.nsbmd works'
} elseif ($denyRules -eq 0) {
    Write-Output 'DEFECT D-3 read-only export destination => SKIPPED :: the deny rule could not be applied in this shell; exact command in the matrix'
} else {
    $run = Run-Bounded -Name 'readonly' -Arguments @('-Workspace', $Workspace, '-Gltf', $Model, '-Out', $denied)
    & icacls $denied /remove:d $account | Out-Null
    $text = $run.Out + $run.Err
    if ($text -match 'Unhandled exception|UnauthorizedAccessException') {
        Say-State 'D-3' 'read-only export destination' 'REPRODUCED' ("exit=$($run.Exit) " + (First-Line $text))
    } elseif ($text -match 'read-only|Cannot write to') {
        Say-State 'D-3' 'read-only export destination' 'ABSENT' ("exit=$($run.Exit) " + (First-Line $text))
    } else {
        Say-State 'D-3' 'read-only export destination' 'MISNAMED' ("exit=$($run.Exit) " + (First-Line $text))
    }
}

# D-4 A used export destination crashes instead of naming the refusal in one sentence.
if ($SkipWorkspaceChecks) {
    Write-Output 'DEFECT D-4 used export destination => SKIPPED :: -SkipWorkspaceChecks was given'
} elseif ([String]::IsNullOrEmpty($Model) -or !(Test-Path -LiteralPath $Model)) {
    Write-Output 'DEFECT D-4 used export destination => SKIPPED :: pass -Model <model.nsbmd>'
} else {
    $used = Join-Path $root 'used'
    Run-Bounded -Name 'used1' -Arguments @('-Workspace', $Workspace, '-Gltf', $Model, '-Out', $used) | Out-Null
    $run = Run-Bounded -Name 'used2' -Arguments @('-Workspace', $Workspace, '-Gltf', $Model, '-Out', $used)
    $text = $run.Out + $run.Err
    if ($text -match 'Unhandled exception|IOException') {
        Say-State 'D-4' 'used export destination' 'REPRODUCED' ("exit=$($run.Exit) " + (First-Line $text))
    } elseif ($text -match 'already holds files') {
        Say-State 'D-4' 'used export destination' 'ABSENT' ("exit=$($run.Exit) " + (First-Line $text))
    } else {
        Say-State 'D-4' 'used export destination' 'MISNAMED' ("exit=$($run.Exit) " + (First-Line $text))
    }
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
    $fact = "exit=$($run.Exit) destination_made=$made " + (First-Line $text)
    if ($text -match 'Unhandled exception|InvalidDataException') {
        Say-State 'D-5' 'corrupt resource input' 'REPRODUCED' $fact
    } elseif ($made) {
        Say-State 'D-5' 'corrupt resource input' 'REPRODUCED' ("destination was written; " + $fact)
    } elseif ($text -match 'MDL0|declares|InvalidData') {
        Say-State 'D-5' 'corrupt resource input' 'ABSENT' $fact
    } else {
        Say-State 'D-5' 'corrupt resource input' 'MISNAMED' $fact
    }
}

# D-6 The silent self-test: a bounded run that prints nothing and writes no report.
$diag = Join-Path $Workspace 'Diagnostics\SELFTEST.txt'
if (Test-Path $diag) { Remove-Item $diag -Force }
$run = Run-Bounded -Name 'selftest' -Arguments @('-Workspace', $Workspace, '-SelfTest')
$silent = (-not (Test-Path $diag)) -and (($run.Out + $run.Err).Trim().Length -eq 0)
Say 'D-6' 'silent self-test' $silent ("exit=$($run.Exit) report=$((Test-Path $diag)) output_chars=$(($run.Out + $run.Err).Trim().Length)")

# D-7 The silent export checks: a run that prints nothing. The checks have long waits of their own,
# so this one gets 300 s. A run that prints but does not finish is reported as INCOMPLETE, not ABSENT.
$run = Run-Bounded -Name 'exportchecks' -Arguments @('-ExportChecks', '-Workspace', $Workspace) -Seconds 300
$chars = ($run.Out + $run.Err).Trim().Length
if ($chars -eq 0) {
    Say-State 'D-7' 'silent export checks' 'REPRODUCED' ("exit=$($run.Exit) output_chars=0")
} elseif ($run.Exit -eq 0) {
    Say-State 'D-7' 'silent export checks' 'ABSENT' ("exit=0 output_chars=$chars")
} else {
    Say-State 'D-7' 'silent export checks' 'INCOMPLETE' ("exit=$($run.Exit) output_chars=$chars " + (First-Line ($run.Out + $run.Err)))
}

# D-8 The map load timeout in the self-test receipt.
if (Test-Path $diag) {
    $receipt = Get-Content $diag -Raw
    Say 'D-8' 'map load timeout in self-test' ($receipt -match '120000') (($receipt -split "`r?`n" | Where-Object { $_ -match 'Result' } | Select-Object -First 1))
} else {
    Write-Output 'DEFECT D-8 map load timeout in self-test => SKIPPED :: no SELFTEST.txt (see D-6)'
}

# D-9 The refusal rule (F-08): every sentence names the path, the attempt and the reason.
# The five cases live in DqixRefusalCases.ps1, the same file Check-DqixRefusalWording.ps1 uses.
if ($SkipWorkspaceChecks) {
    Write-Output 'DEFECT D-9 refusal wording => SKIPPED :: -SkipWorkspaceChecks was given'
} else {
    . (Join-Path $PSScriptRoot 'DqixRefusalCases.ps1')
    $cases = Invoke-DqixRefusalCases -Exe $Exe -Workspace $Workspace -Model $Model -Seconds $BoundedSeconds
    $wordingFailed = @($cases | Where-Object { !$_.Skipped -and !$_.Pass })
    $wordingRan = @($cases | Where-Object { !$_.Skipped })
    foreach ($case in $cases) {
        $caseState = if ($case.Skipped) { 'SKIPPED' } elseif ($case.Pass) { 'PASS' } else { 'FAIL' }
        Write-Output ("WORDING " + $case.Id + " " + $case.Name + " => " + $caseState + " :: match=" + $case.Matches + " path=" + $case.PathNamed + " attempt=" + $case.AttemptNamed + " reason=" + $case.ReasonNamed)
        Write-Output ("  SEEN:     " + $case.Sentence)
        Write-Output ("  EXPECTED: " + $case.Expected)
        if ($case.Note) { Write-Output ("  NOTE: " + $case.Note) }
    }
    Write-Output ("WORDING: " + ($wordingRan.Count - $wordingFailed.Count) + " of " + $wordingRan.Count + " refusals match the expected sentence.")
    $state9 = if ($wordingFailed.Count -eq 0) { 'ABSENT' } else { 'REPRODUCED' }
    Say-State 'D-9' 'refusal wording' $state9 ($wordingFailed.Count.ToString() + " of " + $wordingRan.Count + " fail: " + (($wordingFailed | ForEach-Object { $_.Id }) -join ', '))
}

# Manual steps that a script cannot run here: preparation (needs 20 to 40 minutes and 10 GB) and the
# four-minute export-check waits. The exact commands live in docs/release/ACCEPTANCE_MATRIX.md.
Write-Output 'MANUAL F-02 cache permissions: copy a workspace, run -SelfTest, expect "Cache is not private/current-user owned." until icacls gives the cache an explicit owner rule.'
Write-Output 'MANUAL F-06 restart after preparation: prepare a new workspace with a real ROM, watch for "Close and start the viewer again".'

$reproduced = @($results | Where-Object { $_ -match '=> REPRODUCED ' }).Count
$misnamed = @($results | Where-Object { $_ -match '=> MISNAMED ' }).Count
Write-Output "SUMMARY: $reproduced of $($results.Count) checks reproduced a defect, $misnamed misnamed."
Write-Output "TEMP: $root"
