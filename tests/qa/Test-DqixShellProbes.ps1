# QA probe runner: the -ScaleProbe and -ExportChecks modes that live in v1/04-shell.
# QA calls these modes on the build under test; it does not keep a second copy of the probe code.
# Output goes to temporary files, so a long probe cannot fill a pipe and block.
# Usage: powershell -NoProfile -File tests/qa/Test-DqixShellProbes.ps1 -Exe <exe> -Workspace <ws> -CheckpointPath <file>
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [Parameter(Mandatory = $true)][string]$CheckpointPath,
    [int]$TimeoutSeconds = 600,
    [string]$Label = 'build'
)

$ErrorActionPreference = 'Stop'
$failures = [System.Collections.Generic.List[string]]::new()
$tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('dqix-probe-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null

function Invoke-Probe {
    param([string]$Name, [string[]]$ProbeArgs)
    $outFile = Join-Path $tempRoot ($Name + '.out.txt')
    $errFile = Join-Path $tempRoot ($Name + '.err.txt')
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = $Exe
    # Arguments are quoted here so a path with spaces stays one argument.
    $info.Arguments = ($ProbeArgs | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $process = [System.Diagnostics.Process]::Start($info)
    $out = $process.StandardOutput.ReadToEndAsync()
    $err = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        $process.Kill()
        return @{ Name = $Name; Exit = -1; Out = ''; Err = 'timeout'; TimedOut = $true }
    }
    [System.IO.File]::WriteAllText($outFile, $out.Result)
    [System.IO.File]::WriteAllText($errFile, $err.Result)
    return @{ Name = $Name; Exit = $process.ExitCode; Out = $out.Result; Err = $err.Result; TimedOut = $false }
}

Write-Output "PROBE EXE: $Exe"
Write-Output "PROBE LABEL: $Label"

$scale = Invoke-Probe -Name 'scale' -ProbeArgs @('-ScaleProbe', '-Workspace', $Workspace, '-CheckpointPath', $CheckpointPath)
if ($scale.TimedOut) {
    $failures.Add("scale probe did not finish in $TimeoutSeconds s")
} elseif ($scale.Exit -ne 0) {
    $failures.Add("scale probe exited $($scale.Exit): $($scale.Err.Trim())")
} else {
    Copy-Item (Join-Path $tempRoot 'scale.out.txt') (Join-Path $tempRoot 'scale.keep.txt') -ErrorAction SilentlyContinue
    $pageLines = @($scale.Out -split "`r?`n" | Where-Object { $_ -match '^SCALE 1(\.25|\.5)? ' })
    $faults = @($pageLines | Where-Object { $_ -match 'clipped=[1-9]|outside=[1-9]|overlap=[1-9]' })
    $summary = ($scale.Out -split "`r?`n" | Where-Object { $_ -match '^SCALE CHECKS' }) -join '; '
    Write-Output "scale page lines: $($pageLines.Count), fault lines: $($faults.Count), $summary"
    if ($pageLines.Count -lt 45) { $failures.Add("scale probe printed $($pageLines.Count) page lines, expected 45") }
    if ($faults.Count -gt 0) { $failures.Add("scale probe reported $($faults.Count) fault line(s)") }
    if ($summary -notmatch 'SCALE CHECKS: 0 finding') { $failures.Add("scale summary is not zero: $summary") }
}

$export = Invoke-Probe -Name 'export' -ProbeArgs @('-ExportChecks', '-Workspace', $Workspace, '-Out', (Join-Path $tempRoot 'export'))
if ($export.TimedOut) {
    $failures.Add("export probe did not finish in $TimeoutSeconds s")
} elseif ($export.Exit -ne 0) {
    $failures.Add("export probe exited $($export.Exit): $($export.Err.Trim())")
} else {
    $lines = @($export.Out -split "`r?`n" | Where-Object { $_.Trim().Length -gt 0 })
    if ($lines.Count -gt 0) { Write-Output ('export probe last line: ' + $lines[-1]) } else { $failures.Add('export probe printed nothing') }
    if ($export.Out -match '(?im)^\s*(FAIL|ERROR)\b') { $failures.Add('export probe printed a FAIL or ERROR line') }
}

if ($failures.Count -eq 0) {
    Write-Output "PROBES: PASS ($Label)"
    exit 0
}
foreach ($failure in $failures) { Write-Output "PROBES: FAIL $failure" }
exit 1
