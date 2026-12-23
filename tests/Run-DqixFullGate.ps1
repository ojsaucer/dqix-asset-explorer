<#
.SYNOPSIS
Runs the suites listed in Test-DqixPublicReadiness.ps1, one child process per suite, and logs
each suite's real process exit code. Each child shares this console (-NoNewWindow), because a new
console window takes the activation that the focus tests need, and reads an empty standard input.

.DESCRIPTION
The exit code is read as a number from the child process object. A code of 0 is a pass; any
other number is a failure. A suite that returns no numeric code at all is logged as
"no-code" and counted as a failure, so the summary cannot look clean when a suite did not
report. A suite whose first output line starts with SKIP is counted as a skip.

The last line of the log is:
  SLICE SUMMARY suites=<n> pass=<n> fail=<n> skip=<n> no-code=<n>

  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\tests\Run-DqixFullGate.ps1 -Log C:\path\gate.log
#>
[CmdletBinding()]
param(
    [string]$Log = (Join-Path $env:TEMP 'gate-full.log'),
    [string]$Root = '',
    [string[]]$Only = @(),
    [string[]]$Extra = @()
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$Only = @($Only -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$Extra = @($Extra -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })

$gate = Join-Path $Root 'scripts\Test-DqixPublicReadiness.ps1'
if (-not (Test-Path -LiteralPath $gate -PathType Leaf)) { throw "Gate script not found: $gate" }
$text = Get-Content -LiteralPath $gate -Raw
$found = [regex]::Matches($text, "@\{File='([^']+)';Args=@\(([^)]*)\)\}")

$suites = New-Object System.Collections.ArrayList
foreach ($m in $found) {
    $argText = $m.Groups[2].Value.Trim()
    $argList = @()
    if ($argText) { $argList = @($argText -split ',' | ForEach-Object { $_.Trim().Trim("'") } | Where-Object { $_ }) }
    $file = $m.Groups[1].Value
    # Same lookup as Test-DqixPublicReadiness.ps1: an explicit tests/ or scripts/ path as written,
    # then a flat name at the repository root (held root scripts), then under scripts\.
    $path = if ($file -match '^(tests|scripts)/') { Join-Path $Root $file }
        elseif (Test-Path -LiteralPath (Join-Path $Root $file) -PathType Leaf) { Join-Path $Root $file }
        else { Join-Path $Root ('scripts\' + $file) }
    [void]$suites.Add([pscustomobject]@{
        File = $file
        Args = $argList
        Path = $path
    })
}
if ($Only.Count -gt 0) {
    $pick = New-Object System.Collections.ArrayList
    foreach ($name in $Only) {
        $hit = @($suites | Where-Object { $_.File -eq $name })
        if ($hit.Count -eq 0) { throw "Suite is not in the gate list: $name" }
        [void]$pick.Add($hit[0])
    }
    $suites = $pick
}
foreach ($extraPath in $Extra) {
    if (-not (Test-Path -LiteralPath $extraPath -PathType Leaf)) { throw "Extra suite not found: $extraPath" }
    [void]$suites.Add([pscustomobject]@{
        File = [IO.Path]::GetFileName($extraPath)
        Args = @()
        Path = (Resolve-Path -LiteralPath $extraPath).Path
    })
}
if ($suites.Count -eq 0) { throw 'No suites to run.' }

$outDir = Join-Path $env:TEMP 'dqix-gate-output'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
# Every suite gets an empty, valid standard input. A closed or hidden console made some suites
# read an invalid handle ("The handle is invalid."); an empty file ends such a read at once.
$stdin = Join-Path $outDir 'gate-stdin.txt'
Set-Content -LiteralPath $stdin -Value '' -NoNewline
"FULL GATE start of $($suites.Count) suites at $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" |
    Out-File -LiteralPath $Log -Encoding utf8

$pass = 0
$fail = 0
$skip = 0
$noCode = 0
foreach ($suite in $suites) {
    $stem = [IO.Path]::GetFileNameWithoutExtension($suite.File)
    $out = Join-Path $outDir ($stem + '.out.txt')
    $err = Join-Path $outDir ($stem + '.err.txt')
    $argText = '-NoProfile -STA -ExecutionPolicy Bypass -File "' + $suite.Path + '"'
    foreach ($a in $suite.Args) { $argText += ' ' + $a }

    "START $($suite.File) $(Get-Date -Format 'HH:mm:ss')" | Out-File -LiteralPath $Log -Append -Encoding utf8

    $child = $null
    try {
        $child = Start-Process -FilePath 'powershell.exe' -ArgumentList $argText `
            -WorkingDirectory $Root -RedirectStandardOutput $out -RedirectStandardError $err `
            -RedirectStandardInput $stdin -PassThru -NoNewWindow -Wait -ErrorAction Stop
    } catch {
        $child = $null
    }

    $code = $null
    if ($null -ne $child) {
        try { $child.Refresh() } catch { }
        try {
            if ($child.HasExited) { $code = [int]$child.ExitCode }
        } catch {
            $code = $null
        }
    }

    $first = ''
    if (Test-Path -LiteralPath $out) { $first = [string](Get-Content -LiteralPath $out -TotalCount 1) }

    if ($null -eq $code) {
        $noCode++
        $fail++
        "END $($suite.File) exit no-code $(Get-Date -Format 'HH:mm:ss')" |
            Out-File -LiteralPath $Log -Append -Encoding utf8
        continue
    }
    if ($code -eq 0) {
        if ($first -match '^\s*SKIP') {
            $skip++
            $label = 'skip'
        } else {
            $pass++
            $label = 'pass'
        }
    } else {
        $fail++
        $label = 'fail'
    }
    "END $($suite.File) exit $code $label $(Get-Date -Format 'HH:mm:ss')" |
        Out-File -LiteralPath $Log -Append -Encoding utf8
}

"SLICE SUMMARY suites=$($suites.Count) pass=$pass fail=$fail skip=$skip no-code=$noCode" |
    Out-File -LiteralPath $Log -Append -Encoding utf8
if ($fail -gt 0) { exit 1 }
exit 0
