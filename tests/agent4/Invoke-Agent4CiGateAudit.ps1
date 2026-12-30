<# .SYNOPSIS
Agent 4 audit of Agent 2's CI gate scoping changes (release/v1.0-integration at abed381,
which includes the D1-D6 fixes 76d2d80; expectations were first written at 2e0a6e3).

.DESCRIPTION
Runs against a verbatim copy of the release tree (ReleaseRoot) inside a temp work folder.
It does not edit any repository file and does not run a real GitLab pipeline.

Four proofs:
  A. Static pins and allowlists of the gate and pipeline scripts.
  B. The real gate script (scripts/Test-DqixPublicReadiness.ps1) in a stub repo with one
     stub suite per registry Gate=true entry. Each stub writes PASS or SKIPPED lines; the
     gate code is untouched.
  C. The real pipeline test stage (ci/Run-DqixPipeline.ps1) in a stub repo with a stub gate
     script that prints a chosen GATE-COUNTS line and GATE-SUITE lines.
  D. The real selector (ci/Select-DqixGateSuites.ps1) and gate job chooser
     (ci/Invoke-DqixGateJob.ps1) in a stub git repo, with a stub pipeline and ledger verifier.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$ReleaseRoot,
    [string]$WorkRoot = '',
    [int]$GateWorkers = 12,
    [string]$OutLog = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($WorkRoot)) { $WorkRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-a4-ci-gate-audit-' + [guid]::NewGuid().ToString('N')) }
$ReleaseRoot = (Resolve-Path -LiteralPath $ReleaseRoot).Path
if (!(Test-Path -LiteralPath $WorkRoot)) { New-Item -ItemType Directory -Path $WorkRoot -Force | Out-Null }
$WorkRoot = (Resolve-Path -LiteralPath $WorkRoot).Path
$ps = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$script:Results = New-Object System.Collections.ArrayList
$script:Log = New-Object System.Collections.ArrayList

function Say([string]$Text) { Write-Output $Text; [void]$script:Log.Add([string]$Text) }
function Check([string]$Id, [string]$Desc, [bool]$Ok, [string]$Detail) {
    [void]$script:Results.Add([pscustomobject]@{ Id = $Id; Desc = $Desc; Ok = $Ok; Detail = $Detail })
    $label = if ($Ok) { 'PASS' } else { 'FAIL' }
    Say ($label + ' ' + $Id + ' | ' + $Desc + ' | ' + $Detail)
}
function Invoke-Child([string]$ScriptPath, [string[]]$ScriptArgs, [string]$WorkingDirectory = '') {
    $previous = (Get-Location).Path
    $previousErrorAction = $ErrorActionPreference
    try {
        if ($WorkingDirectory) { Set-Location -LiteralPath $WorkingDirectory }
        # Child stderr must be captured as text, not turned into a terminating error.
        $ErrorActionPreference = 'Continue'
        $out = & $ps -NoProfile -STA -ExecutionPolicy Bypass -File $ScriptPath @ScriptArgs 2>&1
        $code = $LASTEXITCODE
        $text = (@($out | ForEach-Object { [string]$_ }) -join "`n")
        return [pscustomobject]@{ ExitCode = [int]$code; Text = $text }
    } finally { $ErrorActionPreference = $previousErrorAction; Set-Location -LiteralPath $previous }
}
function Get-CompactText([string]$Text) { return ($Text -replace '\s+', '') }
# Console output can wrap a long policy message at the console width. Compare the message with
# all whitespace removed so a wrapped message still matches the suite name it names.
function Test-ContainsCompact([string]$Text, [string]$Needle) {
    if ([string]::IsNullOrEmpty($Needle)) { return $false }
    return ((Get-CompactText $Text).Contains((Get-CompactText $Needle)))
}
function Copy-ReleaseFile([string]$Relative, [string]$DestinationRoot) {
    $source = Join-Path $ReleaseRoot $Relative
    $target = Join-Path $DestinationRoot $Relative
    $dir = Split-Path -Parent $target
    if (!(Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    Copy-Item -LiteralPath $source -Destination $target -Force
}

# ---------------------------------------------------------------- section A: registry-derived plan
Say '== A. Registry-derived plan and allowlists =='
$gatePathSource = Join-Path $ReleaseRoot 'scripts\Test-DqixPublicReadiness.ps1'
$pipeSourcePath = Join-Path $ReleaseRoot 'ci\Run-DqixPipeline.ps1'
$gateSource = Get-Content -LiteralPath $gatePathSource -Raw -Encoding UTF8
$pipeSource = Get-Content -LiteralPath $pipeSourcePath -Raw -Encoding UTF8
$allowEntries = @([regex]::Matches($gateSource, "(?m)^\s+'([^']+\.ps1)'\s*=\s*'([^']+)'") | ForEach-Object { [pscustomobject]@{ Name = $_.Groups[1].Value; Reason = $_.Groups[2].Value } })
$allowNames = @($allowEntries | ForEach-Object { $_.Name })
$registry = Get-Content -LiteralPath (Join-Path $ReleaseRoot 'tests\registry.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$gateRegistryNames = @($registry.Tests | Where-Object { $_.Gate -eq $true } | ForEach-Object { [string]$_.Name })
. (Join-Path $ReleaseRoot 'ci\Get-DqixGateSuites.ps1')
$gatePlan = Get-DqixGateSuitePlan -RepoRoot $ReleaseRoot
$suiteNames = @($gatePlan.Suites | ForEach-Object { [string]$_.File })
$expectedTotal = $suiteNames.Count
$expectedSkip = $allowEntries.Count
$expectedPassed = $expectedTotal - $expectedSkip

Check 'A1' 'gate derives its suite list from tests/registry.json' ($gateSource -match 'Get-DqixGateSuitePlan' -and $suiteNames.Count -eq $gateRegistryNames.Count -and $suiteNames.Count -eq $gatePlan.ExpectedTotal) ('derived=' + $suiteNames.Count + ' registry gate=' + $gateRegistryNames.Count + ' expected=' + $gatePlan.ExpectedTotal)
Check 'A2' 'registry has the same gate suites as the derived plan' (@($gateRegistryNames | Where-Object { $suiteNames -notcontains $_ }).Count -eq 0 -and @($suiteNames | Where-Object { $gateRegistryNames -notcontains $_ }).Count -eq 0) ('registry gate=' + $gateRegistryNames.Count + ', missing in plan=' + @($gateRegistryNames | Where-Object { $suiteNames -notcontains $_ }).Count + ', missing in registry=' + @($suiteNames | Where-Object { $gateRegistryNames -notcontains $_ }).Count)
Check 'A3' 'gate derives totals from the registry and skip allowlist, with no numeric pin' ($gateSource -notmatch 'ExpectedSuiteCount\s*=\s*\d+' -and $gateSource -notmatch 'ExpectedPassedSuites\s*=\s*\d+' -and $gateSource -match 'ExpectedSuiteCount\s*=\s*\[int\]\$gatePlan\.ExpectedTotal' -and $expectedPassed -eq ($expectedTotal - $expectedSkip)) ('total=' + $expectedTotal + ' skip=' + $expectedSkip + ' passed=' + $expectedPassed)
Check 'A4' 'gate allowlist entries each have a reason' ($allowEntries.Count -gt 0 -and @($allowEntries | Where-Object { [string]::IsNullOrWhiteSpace($_.Reason) }).Count -eq 0) ('entries=' + $allowEntries.Count + ', empty reasons=' + @($allowEntries | Where-Object { [string]::IsNullOrWhiteSpace($_.Reason) }).Count)
Check 'A5' 'pipeline derives counts from the registry and skip allowlist, with no numeric pin' ($pipeSource -notmatch 'ExpectedSuiteCount\s*=\s*\d+' -and $pipeSource -notmatch 'ExpectedTotalSuiteCount\s*=\s*\d+' -and $pipeSource -notmatch 'ExpectedSkippedSuiteCount\s*=\s*\d+' -and $pipeSource -match 'function Get-DqixExpectedGateCounts') ('registry gate=' + $expectedTotal + ' skip allowlist=' + $expectedSkip)
$pipeAllowMatch = [regex]::Match($pipeSource, '(?s)\$allowedSkipNames\s*=\s*@\((.*?)\)')
$pipeAllowNames = @([regex]::Matches($pipeAllowMatch.Groups[1].Value, "'([^']+\.ps1)'") | ForEach-Object { $_.Groups[1].Value })
$allowDiff = @($allowNames | Where-Object { $pipeAllowNames -notcontains $_ }).Count + @($pipeAllowNames | Where-Object { $allowNames -notcontains $_ }).Count
Check 'A6' 'pipeline allowlist copy equals the gate allowlist' ($pipeAllowNames.Count -eq $expectedSkip -and $allowDiff -eq 0) ('pipeline=' + $pipeAllowNames.Count + ' gate=' + $expectedSkip + ' differences=' + $allowDiff)
$ciYaml = Get-Content -LiteralPath (Join-Path $ReleaseRoot '.gitlab-ci.yml') -Raw -Encoding UTF8
$needBlock = [regex]::Match($ciYaml, '(?s)test:rom-free-gate:\s*(.*?)\n\s*timeout:')
$needText = $needBlock.Groups[1].Value
$needOptional = ($needText -match 'needs:\s*\n\s*-\s*job:\s*"validate:repository"\s*\n\s*optional:\s*true') -and ($needText -notmatch 'needs:\s*\["validate:repository"\]')
Check 'A7' 'test:rom-free-gate needs validate:repository optionally (D4)' $needOptional ('needs block=' + [regex]::Replace($needText.Trim(), '\s+', ' '))

# ---------------------------------------------------- section B: real gate, stub suites
Say ''
Say ('== B. Real gate script with ' + $expectedTotal + ' stub suites ==')
$gateStub = Join-Path $WorkRoot 'gate-stub'
if (Test-Path -LiteralPath $gateStub) { Remove-Item -LiteralPath $gateStub -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $gateStub 'scripts') -Force | Out-Null
Copy-ReleaseFile 'scripts/Test-DqixPublicReadiness.ps1' $gateStub
Copy-ReleaseFile 'ci/Get-DqixGateSuites.ps1' $gateStub
Copy-ReleaseFile 'ci/Invoke-DqixExclusive.ps1' $gateStub
New-Item -ItemType Directory -Path (Join-Path $gateStub 'tests') -Force | Out-Null
$gateStubRegistry = [ordered]@{
    SchemaVersion = 1
    Kind = 'dqix-test-registry'
    Tests = @($suiteNames | ForEach-Object { [pscustomobject]@{ Name = [string]$_; Area = 'general'; Classification = 'rom-free'; Gate = $true } })
}
Set-Content -LiteralPath (Join-Path $gateStub 'tests\registry.json') -Value ($gateStubRegistry | ConvertTo-Json -Depth 6) -Encoding ASCII
$gateStubPath = Join-Path $gateStub 'scripts\Test-DqixPublicReadiness.ps1'
$allowLookup = @{}
foreach ($entry in $allowEntries) { $allowLookup[$entry.Name] = $entry.Reason }

function Set-GateStubSuites([string]$Root, [hashtable]$Allow, [string[]]$Suites, [string]$OverrideSuite = '', [string]$OverrideBody = '') {
    foreach ($s in $Suites) {
        $p = Join-Path $Root $s
        $dir = Split-Path -Parent $p
        if (!(Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        $body = if ($Allow.ContainsKey($s)) {
            "Write-Output 'PASS stub suite'; Write-Output 'SKIPPED: allowlisted stub skip for $s'; exit 0"
        } else {
            "Write-Output 'PASS stub suite'; exit 0"
        }
        if ($OverrideSuite -and $s -eq $OverrideSuite) { $body = $OverrideBody }
        Set-Content -LiteralPath $p -Value $body -Encoding ASCII
    }
}
function Invoke-GateStub {
    $r = Invoke-Child $gateStubPath @('-Workers', [string]$GateWorkers)
    return $r
}
function Get-GateCounts([string]$Text) {
    $m = [regex]::Match($Text, 'GATE-COUNTS\|passed=(\d+)\|skipped=(\d+)\|failed=(\d+)\|total=(\d+)\|full=(\d+)\|policy=(\w+)')
    if (!$m.Success) { return $null }
    return [pscustomobject]@{ Line = $m.Value; Passed = [int]$m.Groups[1].Value; Skipped = [int]$m.Groups[2].Value; Failed = [int]$m.Groups[3].Value; Total = [int]$m.Groups[4].Value; Full = [int]$m.Groups[5].Value; Policy = $m.Groups[6].Value }
}

# B0 baseline: all allowlisted skips, all other registry gate stubs pass
$passSummary = 'PASS: ' + $expectedPassed + ' passed, ' + $expectedSkip + ' skipped, 0 failed, of ' + $expectedTotal + ' ROM-free readiness suites'
$skipSummary = 'SKIPS: ' + $expectedSkip + ' skip report\(s\) from ' + $expectedSkip + ' suite\(s\)'
Set-GateStubSuites $gateStub $allowLookup $suiteNames
$b0 = Invoke-GateStub
$b0Counts = Get-GateCounts $b0.Text
$b0SuiteLines = @($b0.Text -split "`n" | Where-Object { $_ -match '^GATE-SUITE\|' })
$b0Ran = @($b0SuiteLines | Where-Object { ($_ -split '\|')[2] -eq 'ran' }).Count
$b0Skipped = @($b0SuiteLines | Where-Object { ($_ -split '\|')[2] -eq 'skipped' }).Count
$b0ReasonCount = 0
foreach ($name in $allowNames) {
    if ($b0.Text -match ('(?m)^\s+' + [regex]::Escape($name) + ': SKIPPED:')) { $b0ReasonCount++ }
}
Check 'B0a' ('full stub gate exits 0 and prints policy=PASS counts ' + $expectedPassed + '/' + $expectedSkip + '/0/' + $expectedTotal + ' full=1') ($b0.ExitCode -eq 0 -and $null -ne $b0Counts -and $b0Counts.Passed -eq $expectedPassed -and $b0Counts.Skipped -eq $expectedSkip -and $b0Counts.Failed -eq 0 -and $b0Counts.Total -eq $expectedTotal -and $b0Counts.Full -eq 1 -and $b0Counts.Policy -eq 'PASS') ('exit=' + $b0.ExitCode + ' line=' + $(if ($b0Counts) { $b0Counts.Line } else { '(none)' }))
Check 'B0b' 'full stub gate prints the PASS summary line and the SKIPS line' ($b0.Text -match $passSummary -and $b0.Text -match $skipSummary) ('PASS-line=' + ($b0.Text -match $passSummary) + ' SKIPS-line=' + ($b0.Text -match $skipSummary))
Check 'B0c' ('full stub gate has ' + $expectedTotal + ' GATE-SUITE lines: ' + $expectedPassed + ' ran, ' + $expectedSkip + ' skipped') ($b0SuiteLines.Count -eq $expectedTotal -and $b0Ran -eq $expectedPassed -and $b0Skipped -eq $expectedSkip) ('lines=' + $b0SuiteLines.Count + ' ran=' + $b0Ran + ' skipped=' + $b0Skipped)
Check 'B0d' ('SKIPS list names all ' + $expectedSkip + ' allowlisted suites with a reason') ($b0ReasonCount -eq $expectedSkip) ('named=' + $b0ReasonCount)

# B1: a skip outside the allowlist removes one expected pass and adds one skip
$victimSkip = @($suiteNames | Where-Object { !$allowLookup.ContainsKey($_) })[2]
Set-GateStubSuites $gateStub $allowLookup $suiteNames $victimSkip "Write-Output 'PASS partial'; Write-Output 'SKIPPED: forced skip outside the allowlist'; exit 0"
$b1 = Invoke-GateStub
$b1Counts = Get-GateCounts $b1.Text
$b1Passed = $expectedPassed - 1
$b1Skipped = $expectedSkip + 1
$b1Ok = ($b1.ExitCode -ne 0) -and ($null -ne $b1Counts) -and ($b1Counts.Passed -eq $b1Passed) -and ($b1Counts.Skipped -eq $b1Skipped) -and ($b1Counts.Failed -eq 0) -and ($b1Counts.Total -eq $expectedTotal) -and ($b1Counts.Policy -eq 'FAIL') -and (Test-ContainsCompact $b1.Text ('skipped suites not on the explicit allowlist: ' + $victimSkip)) -and (Test-ContainsCompact $b1.Text ('full gate passed ' + $b1Passed + ' suites')) -and (Test-ContainsCompact $b1.Text ('full gate skipped ' + $b1Skipped + ' suites')) -and ($b1.Text -notmatch ('PASS: ' + $expectedPassed + ' passed'))
$b1Line = @($b1.Text -split "`n" | Where-Object { $_ -match 'ROM-free readiness gate policy failed' }) | Select-Object -First 1
Check 'B1' ('forced skip outside allowlist fails: ' + $b1Passed + ' passed + ' + $b1Skipped + ' skipped cannot pass') $b1Ok ('forced suite=' + $victimSkip + ' exit=' + $b1.ExitCode + ' counts=' + $(if ($b1Counts) { $b1Counts.Line } else { '(none)' }) + ' message=' + ([string]$b1Line).Trim())

# B2: a failed suite
$victimFail = @($suiteNames | Where-Object { !$allowLookup.ContainsKey($_) })[3]
Set-GateStubSuites $gateStub $allowLookup $suiteNames $victimFail "Write-Output 'FAIL forced by harness'; exit 1"
$b2 = Invoke-GateStub
# Expected text changed with the D5 fix (76d2d80): the gate used to throw before printing any
# GATE-COUNTS line, so the old check required no GATE-COUNTS line. Now it prints GATE-COUNTS
# with policy=FAIL before the gate-error exit, and a failed suite is in the failed count.
$b2Counts = Get-GateCounts $b2.Text
$b2CountsOk = ($null -ne $b2Counts) -and ($b2Counts.Policy -eq 'FAIL') -and ($b2Counts.Failed -ge 1) -and ($b2Counts.Total -eq ($b2Counts.Passed + $b2Counts.Skipped + $b2Counts.Failed))
$b2Ok = ($b2.ExitCode -ne 0) -and (Test-ContainsCompact $b2.Text ('ROM-free release gate failed: ' + $victimFail + ' (exit 1)')) -and $b2CountsOk -and ($b2.Text -notmatch ('PASS: ' + $expectedPassed + ' passed'))
$b2Line = @($b2.Text -split "`n" | Where-Object { $_ -match 'ROM-free release gate failed' -or $_ -match '^GATE-COUNTS\|' }) | Select-Object -First 2
Check 'B2' 'forced failed suite fails the run with policy=FAIL GATE-COUNTS and no PASS line (D5)' $b2Ok ('forced suite=' + $victimFail + ' exit=' + $b2.ExitCode + ' counts=' + $(if ($b2Counts) { $b2Counts.Line } else { '(none)' }) + ' line=' + ((@($b2Line) | ForEach-Object { $_.Trim() }) -join ' / '))

# B3: an allowlisted suite that stops skipping breaks the pin
$victimAllowed = $allowNames[0]
Set-GateStubSuites $gateStub $allowLookup $suiteNames $victimAllowed "Write-Output 'PASS stub suite'; exit 0"
$b3 = Invoke-GateStub
$b3Counts = Get-GateCounts $b3.Text
$b3Passed = $expectedPassed + 1
$b3Skipped = $expectedSkip - 1
$b3Ok = ($b3.ExitCode -ne 0) -and ($null -ne $b3Counts) -and ($b3Counts.Passed -eq $b3Passed) -and ($b3Counts.Skipped -eq $b3Skipped) -and ($b3Counts.Policy -eq 'FAIL') -and (Test-ContainsCompact $b3.Text ('allowlisted suites did not report skipped: ' + $victimAllowed))
$b3Line = @($b3.Text -split "`n" | Where-Object { $_ -match 'ROM-free readiness gate policy failed' }) | Select-Object -First 1
Check 'B3' ('allowlisted suite that starts passing breaks the pin (' + $b3Passed + '/' + $b3Skipped + ' fails)') $b3Ok ('forced suite=' + $victimAllowed + ' exit=' + $b3.ExitCode + ' counts=' + $(if ($b3Counts) { $b3Counts.Line } else { '(none)' }) + ' message=' + ([string]$b3Line).Trim())
Set-GateStubSuites $gateStub $allowLookup $suiteNames

# ------------------------------------------------- section C: real pipeline, stub gate
Say ''
Say '== C. Real pipeline test stage with a stub gate =='
$pipeStub = Join-Path $WorkRoot 'pipe-stub'
if (Test-Path -LiteralPath $pipeStub) { Remove-Item -LiteralPath $pipeStub -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $pipeStub 'ci') -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $pipeStub 'scripts') -Force | Out-Null
Copy-ReleaseFile 'ci/Run-DqixPipeline.ps1' $pipeStub
Copy-ReleaseFile 'tests/registry.json' $pipeStub
$fakeGatePath = Join-Path $pipeStub 'scripts\Test-DqixPublicReadiness.ps1'
$fakeGateBody = @'
param([string]$JunitPath = '', [string]$SuiteSelectionFile = '')
Set-StrictMode -Version Latest
$specPath = Join-Path $PSScriptRoot 'fake-gate-spec.json'
$spec = Get-Content -LiteralPath $specPath -Raw -Encoding UTF8 | ConvertFrom-Json
foreach ($line in @($spec.RawLines)) { Write-Output ([string]$line) }
if ([int]$spec.Skipped -gt 0) {
    Write-Output ('SKIPS: ' + [int]$spec.Skipped + ' skip report(s) from ' + [int]$spec.Skipped + ' suite(s). A skip is not a verified case:')
    foreach ($n in @($spec.SkippedNames)) { Write-Output ('  ' + [string]$n + ': SKIPPED: stub skip') }
}
foreach ($line in @($spec.SuiteLines)) { Write-Output ([string]$line) }
if ([bool]$spec.EmitCounts) {
    Write-Output ('GATE-COUNTS|passed=' + [int]$spec.Passed + '|skipped=' + [int]$spec.Skipped + '|failed=' + [int]$spec.Failed + '|total=' + [int]$spec.Total + '|full=' + [int]$spec.Full + '|policy=' + [string]$spec.Policy)
}
if (![string]::IsNullOrWhiteSpace($JunitPath)) {
    $folder = Split-Path -Parent $JunitPath
    if ($folder -and !(Test-Path -LiteralPath $folder)) { New-Item -ItemType Directory -Path $folder -Force | Out-Null }
    $xml = '<testsuites><testsuite name="stub" tests="' + [int]$spec.Total + '" failures="' + [int]$spec.Failed + '" errors="0" skipped="' + [int]$spec.Skipped + '"></testsuite></testsuites>'
    Set-Content -LiteralPath $JunitPath -Value $xml -Encoding UTF8
}
exit [int]$spec.ExitCode
'@
Set-Content -LiteralPath $fakeGatePath -Value $fakeGateBody -Encoding ASCII
$specPath = Join-Path $pipeStub 'scripts\fake-gate-spec.json'

function Get-FullSuiteLines([string]$SkipStatus) {
    $lines = New-Object System.Collections.ArrayList
    foreach ($s in $suiteNames) {
        if ($allowLookup.ContainsKey($s)) { [void]$lines.Add('GATE-SUITE|' + $s + '|' + $SkipStatus + '|5|1|0') }
        else { [void]$lines.Add('GATE-SUITE|' + $s + '|ran|5|0|0') }
    }
    return @($lines)
}
function Invoke-PipeCase([hashtable]$Spec, [string[]]$SelectionSuites = @()) {
    $fullSpec = [ordered]@{
        Passed = 0; Skipped = 0; Failed = 0; Total = 0; Full = 0; Policy = 'PASS'; ExitCode = 0
        EmitCounts = $true; RawLines = @(); SuiteLines = @(); SkippedNames = @()
    }
    foreach ($key in $Spec.Keys) { $fullSpec[$key] = $Spec[$key] }
    Set-Content -LiteralPath $specPath -Value ($fullSpec | ConvertTo-Json -Depth 6) -Encoding ASCII
    $childArgs = @('-Stage', 'test', '-RepoRoot', $pipeStub)
    $selPath = ''
    if ($SelectionSuites.Count -gt 0) {
        $selPath = Join-Path $pipeStub 'dist\selection.txt'
        $selDir = Split-Path -Parent $selPath
        if (!(Test-Path -LiteralPath $selDir)) { New-Item -ItemType Directory -Path $selDir -Force | Out-Null }
        Set-Content -LiteralPath $selPath -Value $SelectionSuites -Encoding ASCII
        $childArgs += @('-SuiteSelectionFile', $selPath)
    }
    $r = Invoke-Child (Join-Path $pipeStub 'ci\Run-DqixPipeline.ps1') $childArgs $pipeStub
    $msgLine = @($r.Text -split "`n" | Where-Object { $_ -match 'PIPELINE FAILED \[test\]:' }) | Select-Object -First 1
    $msgText = ''
    if ($null -ne $msgLine) { $msgText = [string]$msgLine }
    $msgTrimmed = $msgText.Trim()
    return [pscustomobject]@{ ExitCode = $r.ExitCode; Text = $r.Text; Message = $msgTrimmed }
}
function Check-Reject([string]$Id, [string]$Desc, $Run, [string]$ExpectedFragment) {
    $ok = ($Run.ExitCode -eq 1) -and ($Run.Message -like ('*' + $ExpectedFragment + '*'))
    Check $Id $Desc $ok ('exit=' + $Run.ExitCode + ' message=' + $Run.Message)
}

$selThree = @('Test-DqixHelperDrift.ps1', 'Test-DqixTestRegistry.ps1', 'Test-DqixReleaseSafety.ps1')
$wrongPassed = $expectedPassed - 1
$wrongTotal = $expectedTotal - 1
$wrongSkipped = $expectedSkip - 1
$c1 = Invoke-PipeCase @{ Passed = $expectedPassed; Skipped = $expectedSkip; Failed = 0; Total = $expectedTotal; Full = 1; Policy = 'PASS'; ExitCode = 0; SuiteLines = (Get-FullSuiteLines 'skipped'); SkippedNames = $allowNames }
$summaryText = ''
$summaryFile = Join-Path $pipeStub 'dist\gate-summary.txt'
if (Test-Path -LiteralPath $summaryFile) { $summaryText = Get-Content -LiteralPath $summaryFile -Raw }
$summaryPattern = 'gate ' + $expectedPassed + ' passed, ' + $expectedSkip + ' skipped, 0 failed, ' + $expectedTotal + ' total suite\(s\)'
Check 'C1' ('control: full pass ' + $expectedPassed + '/' + $expectedSkip + '/0/' + $expectedTotal + ' passes the pipeline') ($c1.ExitCode -eq 0 -and $c1.Text -match 'STAGE test: PASS' -and $summaryText -match $summaryPattern) ('exit=' + $c1.ExitCode + ' summary=' + ((@($summaryText -split "`r?`n") | Where-Object { $_ -match '^gate ' }) -join ' | '))

$c2 = Invoke-PipeCase @{ Passed = $wrongPassed; Skipped = $expectedSkip; Failed = 0; Total = $expectedTotal; Full = 1; Policy = 'PASS'; ExitCode = 0; SuiteLines = (Get-FullSuiteLines 'skipped'); SkippedNames = $allowNames }
Check-Reject 'C2' ('wrong passed count ' + $wrongPassed + ' is rejected') $c2 ('the full gate passed ' + $wrongPassed + ' suites; tests/registry.json lists ' + $expectedTotal + ' Gate=true suites and the skip allowlist has ' + $expectedSkip + ' entries, so ' + $expectedPassed + ' suites must pass. A skipped suite never counts as passed; restore the passed count or change the registry on purpose.')

$forcedSkipLines = New-Object System.Collections.ArrayList
foreach ($s in $allowNames) { [void]$forcedSkipLines.Add('GATE-SUITE|' + $s + '|skipped|5|1|0') }
[void]$forcedSkipLines.Add('GATE-SUITE|Test-DqixForcedSkip.ps1|skipped|5|1|0')
$si = 0
foreach ($s in $suiteNames) {
    if ($allowLookup.ContainsKey($s)) { continue }
    [void]$forcedSkipLines.Add('GATE-SUITE|' + $s + '|ran|5|0|0')
    $si++
    if ($si -ge $wrongPassed) { break }
}
$c3 = Invoke-PipeCase @{ Passed = $wrongPassed; Skipped = ($expectedSkip + 1); Failed = 0; Total = $expectedTotal; Full = 1; Policy = 'PASS'; ExitCode = 0; SuiteLines = @($forcedSkipLines); SkippedNames = @($allowNames + 'Test-DqixForcedSkip.ps1') }
Check-Reject 'C3' 'skipped suite not on the allowlist is rejected' $c3 'the gate skipped suites that are not on the explicit allowlist: Test-DqixForcedSkip.ps1'

$c4 = Invoke-PipeCase @{ Passed = $expectedPassed; Skipped = $expectedSkip; Failed = 0; Total = $expectedTotal; Full = 1; Policy = 'PASS'; ExitCode = 0; EmitCounts = $false; SuiteLines = (Get-FullSuiteLines 'skipped'); SkippedNames = $allowNames }
Check-Reject 'C4' 'missing GATE-COUNTS line is rejected' $c4 'the gate exited 0 but did not print its GATE-COUNTS line; a green run must say how many suites passed, skipped and failed.'

$c5Lines = @('GATE-SUITE|Test-DqixHelperDrift.ps1|ran|5|0|0', 'GATE-SUITE|Test-DqixTestRegistry.ps1|ran|5|0|0', 'GATE-SUITE|Test-DqixReleaseSafety.ps1|ran|5|0|0')
$c5 = Invoke-PipeCase @{ Passed = 3; Skipped = 0; Failed = 0; Total = 3; Full = 0; Policy = 'PASS'; ExitCode = 0; SuiteLines = $c5Lines } $selThree
Check 'C5' 'control: scoped run with 3 suites matching its selection file passes' ($c5.ExitCode -eq 0 -and $c5.Text -match 'STAGE test: PASS' -and $c5.Text -match 'gate passed 3 suites, skipped 0 allowlisted suite\(s\), failed 0, total 3') ('exit=' + $c5.ExitCode + ' pass-line=' + ((@($c5.Text -split "`n") | Where-Object { $_ -match '^PASS gate passed' }) -join ' | '))

$c6 = Invoke-PipeCase @{ Passed = 4; Skipped = 0; Failed = 0; Total = 4; Full = 0; Policy = 'PASS'; ExitCode = 0; SuiteLines = @($c5Lines + 'GATE-SUITE|Test-DqixExtra.ps1|ran|5|0|0') } $selThree
Check-Reject 'C6' 'scoped run with 4 suites against a 3-suite selection file is rejected' $c6 'the scoped gate ran 4 suites, the selection file names 3.'

$c7 = Invoke-PipeCase @{ Passed = $expectedPassed; Skipped = $expectedSkip; Failed = 0; Total = $expectedTotal; Full = 1; Policy = 'FAIL'; ExitCode = 0; SuiteLines = (Get-FullSuiteLines 'skipped'); SkippedNames = $allowNames }
Check-Reject 'C7' 'policy=FAIL is rejected' $c7 'the gate reported policy=FAIL; a skipped suite is not a pass and every skip must be on the explicit allowlist.'

$c8 = Invoke-PipeCase @{ Passed = $wrongPassed; Skipped = $expectedSkip; Failed = 1; Total = $expectedTotal; Full = 1; Policy = 'FAIL'; ExitCode = 1; EmitCounts = $false; RawLines = @('Running Test-DqixFakeFail.ps1', 'FAIL forced by harness', 'GATE-SUITE|Test-DqixFakeFail.ps1|ran|5|0|1'); SuiteLines = @(); SkippedNames = @() }
Check-Reject 'C8' 'failed suite (gate exit 1) is rejected with its name' $c8 'the gate exited 1. Failed suite: Test-DqixFakeFail.ps1 (exit code 1). Suite output: FAIL forced by harness'

$c9 = Invoke-PipeCase @{ Passed = $wrongPassed; Skipped = $expectedSkip; Failed = 0; Total = $wrongTotal; Full = 1; Policy = 'PASS'; ExitCode = 0; SuiteLines = (Get-FullSuiteLines 'skipped'); SkippedNames = $allowNames }
Check-Reject 'C9' ('full total ' + $wrongTotal + ' is rejected') $c9 ('the full gate ran ' + $wrongTotal + ' suites, tests/registry.json lists ' + $expectedTotal + ' Gate=true suites. A suite left the gate without the registry changing; restore it or change the registry on purpose.')

$c10 = Invoke-PipeCase @{ Passed = $expectedPassed; Skipped = $wrongSkipped; Failed = 0; Total = $expectedTotal; Full = 1; Policy = 'PASS'; ExitCode = 0; SuiteLines = (Get-FullSuiteLines 'skipped'); SkippedNames = $allowNames }
Check-Reject 'C10' ('full skipped count ' + $wrongSkipped + ' is rejected') $c10 ('the full gate skipped ' + $wrongSkipped + ' suites; the skip allowlist has ' + $expectedSkip + ' entries and every allowlisted suite must stay skipped.')

# --------------------------------------- section D: real selector and gate job, stub repo
Say ''
Say '== D. Real selector and gate job chooser in a stub git repo =='
$selStub = Join-Path $WorkRoot 'sel-stub'
if (Test-Path -LiteralPath $selStub) { Remove-Item -LiteralPath $selStub -Recurse -Force }
New-Item -ItemType Directory -Path $selStub -Force | Out-Null
Copy-ReleaseFile 'ci/Select-DqixGateSuites.ps1' $selStub
Copy-ReleaseFile 'ci/suite-selection.json' $selStub
Copy-ReleaseFile 'ci/Invoke-DqixGateJob.ps1' $selStub
Copy-ReleaseFile 'tests/registry.json' $selStub
$stubPipeline = @'
$selection = ''
$i = 0
while ($i -lt $args.Count) {
    if ([string]$args[$i] -eq '-SuiteSelectionFile' -and ($i + 1) -lt $args.Count) { $selection = [string]$args[$i + 1] }
    $i++
}
if (![string]::IsNullOrWhiteSpace($selection)) {
    $names = @(Get-Content -LiteralPath $selection -Encoding UTF8 | ForEach-Object { ([string]$_).Trim() } | Where-Object { $_.Length -gt 0 })
    Write-Output ('STUB-PIPELINE|stage=test|selection=' + $names.Count + '|suites=' + ($names -join ','))
} else {
    Write-Output 'STUB-PIPELINE|stage=test|selection=none'
}
exit 0
'@
Set-Content -LiteralPath (Join-Path $selStub 'ci\Run-DqixPipeline.ps1') -Value $stubPipeline -Encoding ASCII
New-Item -ItemType Directory -Path (Join-Path $selStub 'tests\coverage') -Force | Out-Null
Set-Content -LiteralPath (Join-Path $selStub 'tests\coverage\Verify-DqixCoverageLedger.ps1') -Value "Write-Output 'STUB-LEDGER|run'; exit 0" -Encoding ASCII
Set-Content -LiteralPath (Join-Path $selStub 'tests\coverage\Test-DqixLedgerRoundTrip.ps1') -Value "Write-Output 'STUB-LEDGER-ROUNDTRIP|run'; exit 0" -Encoding ASCII

$selectorPath = Join-Path $selStub 'ci\Select-DqixGateSuites.ps1'
$changedFile = Join-Path $WorkRoot 'changed-paths.txt'
function Invoke-Selector([string[]]$Paths, [switch]$Full) {
    Set-Content -LiteralPath $changedFile -Value @($Paths) -Encoding ASCII
    $outFile = Join-Path $WorkRoot 'selection-out.txt'
    if ($Full) {
        $result = & $selectorPath -RepoRoot $selStub -ChangedPathsFile $changedFile -OutFile $outFile -Full
    } else {
        $result = & $selectorPath -RepoRoot $selStub -ChangedPathsFile $changedFile -OutFile $outFile
    }
    return $result
}
$selCases = @(
    @{ Id = 'S1'; Desc = ('Full switch selects all ' + $expectedTotal + ' suites'); Paths = @('docs/workbench/readme.md'); Full = $true; Mode = 'full'; Count = $expectedTotal; Ledger = $true },
    @{ Id = 'S2'; Desc = 'no changed paths selects the 13 always-run suites (never empty)'; Paths = @(); Full = $false; Mode = 'affected'; Count = 13; Ledger = $false },
    @{ Id = 'S3'; Desc = 'docs-only path selects 13 always-run suites, no ledger'; Paths = @('docs/workbench/readme.md'); Full = $false; Mode = 'affected'; Count = 13; Ledger = $false },
    # Expected values changed with the D1 fix (76d2d80): the Shell area rule (144 suites, no
    # ledger) was replaced by the FullGatePattern src/DqixDesktop/Shell/**. Now full gate + ledger.
    @{ Id = 'S4'; Desc = ('Shell change selects the full ' + $expectedTotal + ' suites and the ledger (D1)'); Paths = @('src/DqixDesktop/Shell/AllFilesPage.cs'); Full = $false; Mode = 'full'; Count = $expectedTotal; Ledger = $true; Reason = 'full-gate path: src/DqixDesktop/Shell/AllFilesPage.cs' },
    @{ Id = 'S5'; Desc = 'changed gate test script selects that suite plus 13 always-run (14)'; Paths = @('scripts/Test-DqixAllFilesPage.ps1'); Full = $false; Mode = 'affected'; Count = 14; Ledger = $false },
    @{ Id = 'S6'; Desc = ('ci path selects all ' + $expectedTotal + ' suites'); Paths = @('ci/Run-DqixPipeline.ps1'); Full = $false; Mode = 'full'; Count = $expectedTotal; Ledger = $true },
    @{ Id = 'S7'; Desc = 'tests/coverage path selects ledger verification'; Paths = @('tests/coverage/Verify-DqixPreviewCompletionManifest.py'); Full = $false; Mode = 'affected'; Count = -1; Ledger = $true },
    @{ Id = 'S8'; Desc = 'manifest path selects ledger verification'; Paths = @('docs/workbench/manifests/example.json'); Full = $false; Mode = 'affected'; Count = 13; Ledger = $true },
    @{ Id = 'S9'; Desc = 'ledger path selects ledger verification'; Paths = @('docs/workbench/coverage-ledger.csv'); Full = $false; Mode = 'affected'; Count = 13; Ledger = $true },
    @{ Id = 'S10'; Desc = ('path that matches no rule selects all ' + $expectedTotal + ' suites'); Paths = @('src/DqixDesktop/UnknownThing/foo.xyz'); Full = $false; Mode = 'full'; Count = $expectedTotal; Ledger = $true }
)
foreach ($case in $selCases) {
    try {
        $res = Invoke-Selector -Paths $case.Paths -Full:([bool]$case.Full)
        $count = @($res.Suites).Count
        $ok = ($res.Mode -eq $case.Mode) -and $count -ge 13 -and ([bool]$res.LedgerVerification -eq $case.Ledger) -and ($case.Count -lt 0 -or $count -eq $case.Count)
        $reason = (@($res.Reasons) -join '; ')
        if ($case.ContainsKey('Reason') -and $case.Reason) { $ok = $ok -and ($reason -like ('*' + $case.Reason + '*')) }
        Check $case.Id $case.Desc $ok ('mode=' + $res.Mode + ' suites=' + $count + ' ledger=' + $res.LedgerVerification + ' reasons=' + $reason)
    } catch {
        Check $case.Id $case.Desc $false ('threw: ' + $_.Exception.Message)
    }
}

# stub git history for the gate job chooser
$gitLog = @()
$savedErrorAction = $ErrorActionPreference
# git writes advisory warnings on stderr; keep them from stopping the harness.
$ErrorActionPreference = 'Continue'
& git -C $selStub init -q 2>&1 | Out-Null
& git -C $selStub config user.email 'agent4@localhost' 2>&1 | Out-Null
& git -C $selStub config user.name 'Agent 4 Audit' 2>&1 | Out-Null
function Add-Commit([string]$Message, [string]$Relative, [string]$Content) {
    if ($Relative) {
        $p = Join-Path $selStub $Relative
        $d = Split-Path -Parent $p
        if (!(Test-Path -LiteralPath $d)) { New-Item -ItemType Directory -Path $d -Force | Out-Null }
        Set-Content -LiteralPath $p -Value $Content -Encoding ASCII
    }
    & git -C $selStub add -A 2>&1 | Out-Null
    & git -C $selStub commit -q -m $Message 2>&1 | Out-Null
    $sha = (& git -C $selStub rev-parse HEAD 2>&1 | Select-Object -First 1).ToString().Trim()
    if ([string]::IsNullOrWhiteSpace($sha)) { throw ('stub git commit failed: ' + $Message) }
    return $sha
}
$script:Commits = @{}
$script:Commits['c1'] = Add-Commit 'base stub' '' ''
$script:Commits['c2'] = Add-Commit 'docs change' 'docs/workbench/readme.md' '# readme stub'
$script:Commits['c3'] = Add-Commit 'coverage file 1' 'tests/coverage/foo.py' '# stub coverage file'
$script:Commits['c4'] = Add-Commit 'coverage file 2' 'tests/coverage/bar.py' '# stub coverage file 2'
$script:Commits['c5'] = Add-Commit 'unmatched file' 'src/DqixDesktop/UnknownThing/foo.xyz' 'stub'
$script:Commits['c6'] = Add-Commit 'shell file' 'src/DqixDesktop/Shell/NewThing.cs' '// stub shell file'
$script:Commits['c7'] = Add-Commit 'manifest file' 'docs/workbench/manifests/example.json' '{}'
$script:Commits['c8'] = Add-Commit 'ledger file' 'docs/workbench/coverage-ledger.csv' 'a,b'
$ErrorActionPreference = $savedErrorAction
Say ('stub git commits: c1=' + $script:Commits['c1'].Substring(0, 8) + ' ... c8=' + $script:Commits['c8'].Substring(0, 8))

$envNames = @('CI_PIPELINE_SOURCE', 'CI_COMMIT_BRANCH', 'CI_COMMIT_TAG', 'CI_DEFAULT_BRANCH', 'CI_COMMIT_REF_NAME', 'CI_MERGE_REQUEST_DIFF_BASE_SHA', 'CI_COMMIT_BEFORE_SHA', 'CI_COMMIT_SHA', 'DQIX_FULL_GATE', 'DQIX_MILESTONE_PIPELINE')
function Invoke-GateJob([hashtable]$EnvValues, [switch]$FullGate) {
    $saved = @{}
    foreach ($name in $envNames) {
        $saved[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
        [Environment]::SetEnvironmentVariable($name, $null, 'Process')
    }
    try {
        foreach ($key in $EnvValues.Keys) { [Environment]::SetEnvironmentVariable([string]$key, [string]$EnvValues[$key], 'Process') }
        $jobArgs = @('-RepoRoot', $selStub)
        if ($FullGate) { $jobArgs += '-FullGate' }
        return Invoke-Child (Join-Path $selStub 'ci\Invoke-DqixGateJob.ps1') $jobArgs
    } finally {
        foreach ($name in $envNames) { [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process') }
    }
}
function Read-GateJob([string]$Text) {
    $scope = [regex]::Match($Text, 'CI-SCOPE\|mode=(\w+)\|suites=(\d+)\|ledger=(\w+)\|changed=(\d+)\|reasons=(.*)')
    $stub = [regex]::Match($Text, 'STUB-PIPELINE\|stage=test\|selection=(\w+)')
    $ledgerLine = @($Text -split "`n" | Where-Object { $_ -match '^LEDGER\|' }) | Select-Object -First 1
    $ledgerText = ''
    if ($null -ne $ledgerLine) { $ledgerText = [string]$ledgerLine }
    $ledgerTrimmed = $ledgerText.Trim()
    return [pscustomobject]@{
        Mode = if ($scope.Success) { $scope.Groups[1].Value } else { '(missing)' }
        ScopeSuites = if ($scope.Success) { [int]$scope.Groups[2].Value } else { -1 }
        Ledger = if ($scope.Success) { $scope.Groups[3].Value } else { '(missing)' }
        Changed = if ($scope.Success) { [int]$scope.Groups[4].Value } else { -1 }
        Reasons = if ($scope.Success) { $scope.Groups[5].Value.Trim() } else { '(missing)' }
        Selection = if ($stub.Success) { $stub.Groups[1].Value } else { '(missing)' }
        LedgerLine = $ledgerTrimmed
    }
}
$c = $script:Commits
$jobCases = @(
    @{ Id = 'J1'; Desc = 'tag pipeline selects full gate'; Env = @{ CI_PIPELINE_SOURCE = 'push'; CI_COMMIT_TAG = 'v1.0-audit' }; Mode = 'full'; Reason = 'tag pipeline'; Selection = 'none'; LedgerLine = 'LEDGER|run'; ScopeSuites = $expectedTotal },
    @{ Id = 'J2'; Desc = 'release branch push selects full gate'; Env = @{ CI_PIPELINE_SOURCE = 'push'; CI_COMMIT_BRANCH = 'release/v1.0-integration'; CI_COMMIT_BEFORE_SHA = $c['c1']; CI_COMMIT_SHA = $c['c2'] }; Mode = 'full'; Reason = 'release branch pipeline'; Selection = 'none'; LedgerLine = 'LEDGER|run'; ScopeSuites = $expectedTotal },
    @{ Id = 'J3'; Desc = 'default branch push selects full gate'; Env = @{ CI_PIPELINE_SOURCE = 'push'; CI_COMMIT_BRANCH = 'main'; CI_DEFAULT_BRANCH = 'main'; CI_COMMIT_BEFORE_SHA = $c['c1']; CI_COMMIT_SHA = $c['c2'] }; Mode = 'full'; Reason = 'default branch pipeline'; Selection = 'none'; LedgerLine = 'LEDGER|run'; ScopeSuites = $expectedTotal },
    @{ Id = 'J4'; Desc = 'milestone pipeline selects full gate'; Env = @{ CI_PIPELINE_SOURCE = 'push'; CI_COMMIT_BRANCH = 'work/milestone-1.0'; CI_DEFAULT_BRANCH = 'main'; CI_COMMIT_BEFORE_SHA = $c['c1']; CI_COMMIT_SHA = $c['c2'] }; Mode = 'full'; Reason = 'milestone pipeline'; Selection = 'none'; LedgerLine = 'LEDGER|run'; ScopeSuites = $expectedTotal },
    @{ Id = 'J5'; Desc = 'manual web run selects full gate'; Env = @{ CI_PIPELINE_SOURCE = 'web'; CI_COMMIT_BRANCH = 'work/foo'; CI_DEFAULT_BRANCH = 'main'; CI_COMMIT_SHA = $c['c2'] }; Mode = 'full'; Reason = 'pipeline source is not push or merge_request_event: web'; Selection = 'none'; LedgerLine = 'LEDGER|run'; ScopeSuites = $expectedTotal },
    @{ Id = 'J6'; Desc = 'merge request with missing diff base selects full gate'; Env = @{ CI_PIPELINE_SOURCE = 'merge_request_event'; CI_COMMIT_BRANCH = 'work/foo'; CI_DEFAULT_BRANCH = 'main'; CI_COMMIT_SHA = $c['c2'] }; Mode = 'full'; Reason = 'merge request diff base is missing'; Selection = 'none'; LedgerLine = 'LEDGER|run'; ScopeSuites = $expectedTotal },
    @{ Id = 'J7'; Desc = 'branch push docs change runs affected 13 suites, no ledger'; Env = @{ CI_PIPELINE_SOURCE = 'push'; CI_COMMIT_BRANCH = 'work/foo'; CI_DEFAULT_BRANCH = 'main'; CI_COMMIT_BEFORE_SHA = $c['c1']; CI_COMMIT_SHA = $c['c2'] }; Mode = 'affected'; Reason = ''; Selection = '13'; LedgerLine = 'LEDGER|skipped' },
    @{ Id = 'J8'; Desc = 'merge request coverage change selects affected suites and runs the ledger verifier'; Env = @{ CI_PIPELINE_SOURCE = 'merge_request_event'; CI_COMMIT_BRANCH = 'work/foo'; CI_DEFAULT_BRANCH = 'main'; CI_MERGE_REQUEST_DIFF_BASE_SHA = $c['c1']; CI_COMMIT_SHA = $c['c4'] }; Mode = 'affected'; Reason = ''; Selection = ''; LedgerLine = 'LEDGER|run' },
    @{ Id = 'J9'; Desc = 'branch push coverage-only change runs the ledger verifier'; Env = @{ CI_PIPELINE_SOURCE = 'push'; CI_COMMIT_BRANCH = 'work/foo'; CI_DEFAULT_BRANCH = 'main'; CI_COMMIT_BEFORE_SHA = $c['c3']; CI_COMMIT_SHA = $c['c4'] }; Mode = 'affected'; Reason = ''; Selection = ''; LedgerLine = 'LEDGER|run' },
    @{ Id = 'J10'; Desc = 'branch push path that matches nothing selects full gate'; Env = @{ CI_PIPELINE_SOURCE = 'push'; CI_COMMIT_BRANCH = 'work/foo'; CI_DEFAULT_BRANCH = 'main'; CI_COMMIT_BEFORE_SHA = $c['c4']; CI_COMMIT_SHA = $c['c5'] }; Mode = 'full'; Reason = 'unmatched path: src/DqixDesktop/UnknownThing/foo.xyz'; Selection = 'none'; LedgerLine = 'LEDGER|run'; ScopeSuites = $expectedTotal },
    # Expected values changed with the D1 fix (76d2d80): was affected 144 suites, no ledger.
    @{ Id = 'J11'; Desc = ('merge request Shell change selects the full ' + $expectedTotal + ' suites and the ledger (D1)'); Env = @{ CI_PIPELINE_SOURCE = 'merge_request_event'; CI_COMMIT_BRANCH = 'work/foo'; CI_DEFAULT_BRANCH = 'main'; CI_MERGE_REQUEST_DIFF_BASE_SHA = $c['c5']; CI_COMMIT_SHA = $c['c6'] }; Mode = 'full'; Reason = 'full-gate path: src/DqixDesktop/Shell/NewThing.cs'; Selection = 'none'; LedgerLine = 'LEDGER|run'; ScopeSuites = $expectedTotal },
    @{ Id = 'J12'; Desc = 'merge request manifest change runs the ledger verifier with 13 suites'; Env = @{ CI_PIPELINE_SOURCE = 'merge_request_event'; CI_COMMIT_BRANCH = 'work/foo'; CI_DEFAULT_BRANCH = 'main'; CI_MERGE_REQUEST_DIFF_BASE_SHA = $c['c6']; CI_COMMIT_SHA = $c['c7'] }; Mode = 'affected'; Reason = ''; Selection = '13'; LedgerLine = 'LEDGER|run' },
    @{ Id = 'J13'; Desc = 'merge request ledger change runs the ledger verifier with 13 suites'; Env = @{ CI_PIPELINE_SOURCE = 'merge_request_event'; CI_COMMIT_BRANCH = 'work/foo'; CI_DEFAULT_BRANCH = 'main'; CI_MERGE_REQUEST_DIFF_BASE_SHA = $c['c7']; CI_COMMIT_SHA = $c['c8'] }; Mode = 'affected'; Reason = ''; Selection = '13'; LedgerLine = 'LEDGER|run' },
    # Expected reason changed with the D3 fix (76d2d80): an empty diff used to report the same
    # text as a real git failure ("git diff failed for merge request"). Now it has its own text.
    @{ Id = 'J14'; Desc = 'merge request with an empty diff fails closed to the full gate with the empty-diff reason (D3)'; Env = @{ CI_PIPELINE_SOURCE = 'merge_request_event'; CI_COMMIT_BRANCH = 'work/foo'; CI_DEFAULT_BRANCH = 'main'; CI_MERGE_REQUEST_DIFF_BASE_SHA = $c['c8']; CI_COMMIT_SHA = $c['c8'] }; Mode = 'full'; Reason = 'empty merge request diff; fail closed to the full gate'; Selection = 'none'; LedgerLine = 'LEDGER|run'; ScopeSuites = $expectedTotal },
    @{ Id = 'J15'; Desc = 'branch push with an empty diff fails closed to the full gate with the empty-diff reason (D3)'; Env = @{ CI_PIPELINE_SOURCE = 'push'; CI_COMMIT_BRANCH = 'work/foo'; CI_DEFAULT_BRANCH = 'main'; CI_COMMIT_BEFORE_SHA = $c['c8']; CI_COMMIT_SHA = $c['c8'] }; Mode = 'full'; Reason = 'empty branch push diff; fail closed to the full gate'; Selection = 'none'; LedgerLine = 'LEDGER|run'; ScopeSuites = $expectedTotal },
    @{ Id = 'J16'; Desc = 'branch push with a diff that git cannot compute still reports git diff failed (D3)'; Env = @{ CI_PIPELINE_SOURCE = 'push'; CI_COMMIT_BRANCH = 'work/foo'; CI_DEFAULT_BRANCH = 'main'; CI_COMMIT_BEFORE_SHA = 'dddddddddddddddddddddddddddddddddddddddd'; CI_COMMIT_SHA = $c['c8'] }; Mode = 'full'; Reason = 'git diff failed for branch push'; Selection = 'none'; LedgerLine = 'LEDGER|run'; ScopeSuites = $expectedTotal }
)
foreach ($case in $jobCases) {
    $run = Invoke-GateJob $case.Env
    $g = Read-GateJob $run.Text
    $selOk = if ($case.Selection -eq '') { $g.Selection -match '^\d+$' -and [int]$g.Selection -ge 13 } else { $g.Selection -eq $case.Selection }
    $ok = ($run.ExitCode -eq 0) -and ($g.Mode -eq $case.Mode) -and ($g.LedgerLine -like ($case.LedgerLine + '*')) -and $selOk -and ($case.Reason -eq '' -or $g.Reasons -like ('*' + $case.Reason + '*'))
    if ($case.ContainsKey('ScopeSuites')) { $ok = $ok -and ($g.ScopeSuites -eq $case.ScopeSuites) }
    $fullNote = if ($case.Mode -eq 'full') { ' (full mode prints CI-SCOPE suites=' + $g.ScopeSuites + ' and passes no selection file; the gate runs its full ' + $expectedTotal + '-suite list)' } else { '' }
    Check $case.Id $case.Desc $ok ('exit=' + $run.ExitCode + ' mode=' + $g.Mode + ' suites=' + $g.ScopeSuites + ' changed=' + $g.Changed + ' ledger=' + $g.Ledger + ' selection=' + $g.Selection + ' ledgerLine=' + $g.LedgerLine + ' reasons=' + $g.Reasons + $fullNote)
}

# J17 (D2): the local FullGate switch prints CI-SCOPE mode=full suites=<registry gate total> ledger=True changed=0
# reasons=FullGate switch. Old behavior at 5cf80e1 printed suites=0 because the full branch
# never asked the selector for the suite list.
$j17 = Invoke-GateJob @{} -FullGate
$g17 = Read-GateJob $j17.Text
$j17Ok = ($j17.ExitCode -eq 0) -and ($g17.Mode -eq 'full') -and ($g17.ScopeSuites -eq $expectedTotal) -and ($g17.Ledger -eq 'True') -and ($g17.Changed -eq 0) -and ($g17.Reasons -eq 'FullGate switch') -and ($g17.Selection -eq 'none') -and ($g17.LedgerLine -like 'LEDGER|run*')
Check 'J17' ('FullGate switch prints CI-SCOPE mode=full suites=' + $expectedTotal + ' ledger=True changed=0 reasons=FullGate switch (D2)') $j17Ok ('exit=' + $j17.ExitCode + ' mode=' + $g17.Mode + ' suites=' + $g17.ScopeSuites + ' changed=' + $g17.Changed + ' ledger=' + $g17.Ledger + ' selection=' + $g17.Selection + ' ledgerLine=' + $g17.LedgerLine + ' reasons=' + $g17.Reasons)

# ------------------------------------------------- section E: D6 allowlist drift check
Say ''
Say '== E. Real validate-stage allowlist block, stub repo =='
# A full validate stage cannot run on this PC: dotnet is 5.0.301, the pin is 10.0.405, and
# tools/ffmpeg/ffmpeg.exe is absent. So this section extracts the allowlist check block from the
# release ci/Run-DqixPipeline.ps1 verbatim and runs it with the same Fail/Passed semantics. It is
# a partial scan of one real check, not a full validate-stage run.
$driftRoot = Join-Path $WorkRoot 'drift-stub'
if (Test-Path -LiteralPath $driftRoot) { Remove-Item -LiteralPath $driftRoot -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $driftRoot 'scripts') -Force | Out-Null
Copy-ReleaseFile 'scripts/Test-DqixPublicReadiness.ps1' $driftRoot
$blockMatch = [regex]::Match($pipeSource, "(?s)Write-Step 'validate: gate skip allowlist matches the pipeline copy'.*?Passed \('the gate skip allowlist and the pipeline copy match[^\r\n]*")
$d6Block = $blockMatch.Value
$pipeListMatch = [regex]::Match($pipeSource, '(?s)\$allowedSkipNames\s*=\s*@\((.*?)\)')
$pipeListNames = @([regex]::Matches($pipeListMatch.Groups[1].Value, "'([^']+\.ps1)'") | ForEach-Object { $_.Groups[1].Value })
$blockHarness = Join-Path $WorkRoot 'validate-allowlist-block.ps1'
$blockWrapper = @'
param([string]$RepoRoot, [string]$NamesFile)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$script:CurrentStage = 'validate'
$script:Checks = 0
$allowedSkipNames = @(Get-Content -LiteralPath $NamesFile -Encoding UTF8 | ForEach-Object { ([string]$_).Trim() } | Where-Object { $_.Length -gt 0 })
function Write-Step([string]$Text) { Write-Host ('-- ' + $Text) }
function Fail([string]$Text) { throw ('PIPELINE FAILED [' + $script:CurrentStage + ']: ' + $Text) }
function Passed([string]$Text) { $script:Checks++; Write-Host ('PASS ' + $Text) }
try {
__BLOCK__
    Write-Host 'VALIDATE-BLOCK: PASS'
    exit 0
} catch {
    Write-Host 'VALIDATE-BLOCK: FAIL'
    Write-Host $_.Exception.Message
    exit 1
}
'@
Set-Content -LiteralPath $blockHarness -Value ($blockWrapper.Replace('__BLOCK__', $d6Block)) -Encoding ASCII
$namesFile = Join-Path $WorkRoot 'pipeline-allowlist-names.txt'
Set-Content -LiteralPath $namesFile -Value $pipeListNames -Encoding ASCII
$eControl = Invoke-Child $blockHarness @('-RepoRoot', $driftRoot, '-NamesFile', $namesFile)
$allowMatchPattern = 'the gate skip allowlist and the pipeline copy match \(' + $expectedSkip + ' suites\)'
Check 'E0' 'extracted allowlist block exists in the release pipeline and control copy matches' ($blockMatch.Success -and $eControl.ExitCode -eq 0 -and $eControl.Text -match $allowMatchPattern) ('blockChars=' + $d6Block.Length + ' exit=' + $eControl.ExitCode + ' text=' + [regex]::Replace($eControl.Text.Trim(), '\s+', ' '))
# Drift 1: the gate adds a name the pipeline copy does not have.
$gateDrift = Join-Path $WorkRoot 'gate-drift1'
if (Test-Path -LiteralPath $gateDrift) { Remove-Item -LiteralPath $gateDrift -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $gateDrift 'scripts') -Force | Out-Null
Copy-ReleaseFile 'scripts/Test-DqixPublicReadiness.ps1' $gateDrift
$gateDriftPath = Join-Path $gateDrift 'scripts\Test-DqixPublicReadiness.ps1'
$gateDriftText = Get-Content -LiteralPath $gateDriftPath -Raw -Encoding UTF8
$gateDriftText = $gateDriftText.Replace("'Test-DqixTextureEvidence.ps1' = 'UNPACKED ani arrow0.spr is absent from this checkout'", "'Test-DqixTextureEvidence.ps1' = 'UNPACKED ani arrow0.spr is absent from this checkout'`r`n    'Test-DqixDriftExtra.ps1' = 'injected drift name for the audit'")
Set-Content -LiteralPath $gateDriftPath -Value $gateDriftText -Encoding UTF8 -NoNewline
$e1 = Invoke-Child $blockHarness @('-RepoRoot', $gateDrift, '-NamesFile', $namesFile)
Check 'E1' 'gate allowlist with an extra name fails the validate check (D6 drift)' ($e1.ExitCode -ne 0 -and (Test-ContainsCompact $e1.Text 'the gate skip allowlist and the pipeline copy differ: only in gate=[Test-DqixDriftExtra.ps1]; only in pipeline=[]') -and $e1.Text -match 'PIPELINE FAILED \[validate\]') ('exit=' + $e1.ExitCode + ' text=' + [regex]::Replace($e1.Text.Trim(), '\s+', ' '))
# Drift 2: the pipeline copy has a name the gate does not have.
$namesDrift = Join-Path $WorkRoot 'pipeline-allowlist-drift.txt'
Set-Content -LiteralPath $namesDrift -Value @($pipeListNames + 'Test-DqixDriftExtra.ps1') -Encoding ASCII
$e2 = Invoke-Child $blockHarness @('-RepoRoot', $driftRoot, '-NamesFile', $namesDrift)
Check 'E2' 'pipeline copy with an extra name fails the validate check (D6 drift)' ($e2.ExitCode -ne 0 -and (Test-ContainsCompact $e2.Text 'the gate skip allowlist and the pipeline copy differ: only in gate=[]; only in pipeline=[Test-DqixDriftExtra.ps1]') -and $e2.Text -match 'PIPELINE FAILED \[validate\]') ('exit=' + $e2.ExitCode + ' text=' + [regex]::Replace($e2.Text.Trim(), '\s+', ' '))
# Drift 3: the gate allowlist is removed entirely; the check must fail closed.
$gateNoList = Join-Path $WorkRoot 'gate-drift3'
if (Test-Path -LiteralPath $gateNoList) { Remove-Item -LiteralPath $gateNoList -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $gateNoList 'scripts') -Force | Out-Null
Copy-ReleaseFile 'scripts/Test-DqixPublicReadiness.ps1' $gateNoList
$gateNoListPath = Join-Path $gateNoList 'scripts\Test-DqixPublicReadiness.ps1'
$gateNoListText = [regex]::Replace((Get-Content -LiteralPath $gateNoListPath -Raw -Encoding UTF8), '(?s)\$script:AllowedSkips = \[ordered\]@\{.*?\}', '$script:AllowedSkips = [ordered]@{}')
Set-Content -LiteralPath $gateNoListPath -Value $gateNoListText -Encoding UTF8 -NoNewline
$e3 = Invoke-Child $blockHarness @('-RepoRoot', $gateNoList, '-NamesFile', $namesFile)
Check 'E3' 'unreadable or empty gate allowlist fails the validate check (D6 fail closed)' ($e3.ExitCode -ne 0 -and $e3.Text -match 'the skip allowlist in scripts/Test-DqixPublicReadiness\.ps1 is empty or unreadable') ('exit=' + $e3.ExitCode + ' text=' + [regex]::Replace($e3.Text.Trim(), '\s+', ' '))

# ------------------------------------------------------------------------- summary
Say ''
$passed = @($script:Results | Where-Object { $_.Ok }).Count
$failed = @($script:Results | Where-Object { !$_.Ok }).Count
Say ('RESULT total=' + $script:Results.Count + ' pass=' + $passed + ' fail=' + $failed + ' workRoot=' + $WorkRoot)
if (![string]::IsNullOrWhiteSpace($OutLog)) { Set-Content -LiteralPath $OutLog -Value $script:Log -Encoding UTF8 }
if ($failed -gt 0) { exit 1 }
exit 0
