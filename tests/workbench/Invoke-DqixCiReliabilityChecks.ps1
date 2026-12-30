<#
.SYNOPSIS
Focused checks for the v1/18 CI reliability fixes: failed-gate artifacts, compile-cache
mutex timeout and cleanup, and suite-timeout process-tree kill.
#>
[CmdletBinding()]
param([string]$RepoRoot = '')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path
$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('dqix-ci-reliability-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($tempRoot)
$checks = 0
function Assert([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw ('FAIL: ' + $Message) }
    $script:checks++
    Write-Host ('PASS: ' + $Message)
}
function Invoke-ChildPowerShell([string]$ScriptPath, [string[]]$ScriptArguments) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $out = & (Join-Path $PSHOME 'powershell.exe') -NoProfile -STA -ExecutionPolicy Bypass -File $ScriptPath @ScriptArguments 2>&1
        $code = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previous }
    return [pscustomobject]@{ ExitCode = [int]$code; Text = (@($out) | Out-String) }
}
function New-FakeGitRepo([string]$Path, [string]$GateText) {
    [void][IO.Directory]::CreateDirectory((Join-Path $Path 'scripts'))
    [IO.File]::WriteAllText((Join-Path $Path 'scripts\Test-DqixPublicReadiness.ps1'), $GateText, [Text.UTF8Encoding]::new($false))
    & git -C $Path init -q
    & git -C $Path config user.email 'ci-reliability@example.invalid'
    & git -C $Path config user.name 'CI Reliability Check'
    & git -C $Path add -A
    & git -C $Path commit -qm 'fake gate'
    if ($LASTEXITCODE -ne 0) { throw 'fake repo commit failed' }
}
function Test-ProcessExists([int]$ProcessId) {
    try { return $null -ne (Get-Process -Id $ProcessId -ErrorAction Stop) } catch { return $false }
}
function Stop-ChildProcess($Process) {
    if ($null -eq $Process) { return }
    try { if (!$Process.HasExited) { Stop-Process -Id $Process.Id -Force -ErrorAction SilentlyContinue; [void]$Process.WaitForExit(5000) } } catch { }
    try { $Process.Dispose() } catch { }
}
$holderProcess = $null
$lockChild = $null
$timeoutChildId = 0
try {
    # 1. Failed gate with no JUnit: summary and fallback JUnit must both exist.
    $fake1 = Join-Path $tempRoot 'fake1'
    $gate1 = @'
param([string]$JunitPath='')
Write-Output 'GATE-START|TEST'
Write-Output 'GATE-SUITE|Test-DqixFake.ps1|ran|10|0|1'
Write-Output 'ROM-free release gate failed: Test-DqixFake.ps1 (exit 1).'
exit 7
'@
    New-FakeGitRepo $fake1 $gate1
    $result1 = Invoke-ChildPowerShell (Join-Path $RepoRoot 'ci\Run-DqixPipeline.ps1') @('-Stage', 'test', '-RepoRoot', $fake1)
    Assert ($result1.ExitCode -ne 0) 'failed gate stage exits nonzero'
    $summary1Path = Join-Path $fake1 'dist\gate-summary.txt'
    $junit1Path = Join-Path $fake1 'dist\gate-junit.xml'
    Assert (Test-Path -LiteralPath $summary1Path -PathType Leaf) 'failed gate writes gate-summary.txt'
    $summary1 = Get-Content -LiteralPath $summary1Path -Raw
    Assert ($summary1 -match 'gate FAIL: exit 7, 1 suite result\(s\), 1 failed suite\(s\)' -and $summary1 -match 'Test-DqixFake\.ps1') 'failed gate summary names exit and failed suite'
    Assert (Test-Path -LiteralPath $junit1Path -PathType Leaf) 'failed gate writes JUnit'
    [xml]$xml1 = Get-Content -LiteralPath $junit1Path -Raw
    Assert ([int]$xml1.testsuites.testsuite.failures -eq 1 -and [int]$xml1.testsuites.testsuite.tests -eq 1) 'failed gate JUnit records one failure'

    # 2. Gate-written failing JUnit is preserved.
    $fake2 = Join-Path $tempRoot 'fake2'
    $gate2 = @'
param([string]$JunitPath='')
if ($JunitPath) {
    $xml = '<?xml version="1.0" encoding="utf-8"?><testsuites><testsuite name="fake" tests="1" failures="1" errors="0" skipped="0" time="0.100"><testcase classname="Fake" name="CustomGateFailure"><failure message="custom detail">custom detail</failure></testcase></testsuite></testsuites>'
    Set-Content -LiteralPath $JunitPath -Value $xml -Encoding UTF8
}
Write-Output 'GATE-SUITE|Test-DqixFake.ps1|ran|10|0|5'
exit 5
'@
    New-FakeGitRepo $fake2 $gate2
    $result2 = Invoke-ChildPowerShell (Join-Path $RepoRoot 'ci\Run-DqixPipeline.ps1') @('-Stage', 'test', '-RepoRoot', $fake2)
    Assert ($result2.ExitCode -ne 0) 'gate-written failing JUnit stage exits nonzero'
    $summary2 = Get-Content -LiteralPath (Join-Path $fake2 'dist\gate-summary.txt') -Raw
    $junit2 = Get-Content -LiteralPath (Join-Path $fake2 'dist\gate-junit.xml') -Raw
    Assert ($summary2 -match 'gate FAIL: exit 5' -and $junit2 -match 'CustomGateFailure') 'gate-written failing JUnit is preserved'

    # 3. Nonzero gate with an empty JUnit is replaced by a failing fallback JUnit.
    $fake3 = Join-Path $tempRoot 'fake3'
    $gate3 = @'
param([string]$JunitPath='')
if ($JunitPath) {
    $xml = '<?xml version="1.0" encoding="utf-8"?><testsuites><testsuite name="fake" tests="0" failures="0" errors="0" skipped="0" time="0.000"></testsuite></testsuites>'
    Set-Content -LiteralPath $JunitPath -Value $xml -Encoding UTF8
}
exit 6
'@
    New-FakeGitRepo $fake3 $gate3
    $result3 = Invoke-ChildPowerShell (Join-Path $RepoRoot 'ci\Run-DqixPipeline.ps1') @('-Stage', 'test', '-RepoRoot', $fake3)
    [xml]$xml3 = Get-Content -LiteralPath (Join-Path $fake3 'dist\gate-junit.xml') -Raw
    Assert ($result3.ExitCode -ne 0 -and [int]$xml3.testsuites.testsuite.failures -eq 1) 'nonzero empty JUnit is replaced with one failure'

    # 3b. A failed gate names the failed suite from its GATE-SUITE line, not a benign exception from a passing suite.
    $fake3b = Join-Path $tempRoot 'fake3b'
    $gate3b = @'
param([string]$JunitPath='')
Write-Output 'GATE-START|TEST'
Write-Output 'Running Test-DqixFakePassing.ps1'
Write-Output 'Exception calling "Load" with "1" argument(s): "The JSON is not a universal resource inventory (Kind: wrong)."'
Write-Output 'GATE-SUITE|Test-DqixFakePassing.ps1|ran|10|0|0'
Write-Output 'Running Test-DqixFakeFailing.ps1'
Write-Output '60 startup assertions passed: C:\Temp\fake-run'
Write-Output 'GATE-SUITE|Test-DqixFakeFailing.ps1|ran|20|0|2'
Write-Output 'ROM-free release gate failed: Test-DqixFakeFailing.ps1 (exit 2).'
exit 1
'@
    New-FakeGitRepo $fake3b $gate3b
    $result3b = Invoke-ChildPowerShell (Join-Path $RepoRoot 'ci\Run-DqixPipeline.ps1') @('-Stage', 'test', '-RepoRoot', $fake3b)
    $summary3b = Get-Content -LiteralPath (Join-Path $fake3b 'dist\gate-summary.txt') -Raw
    Assert ($result3b.ExitCode -ne 0) 'failed gate with a passing exception line exits nonzero'
    Assert ($result3b.Text -match 'Failed suite: Test-DqixFakeFailing\.ps1 \(exit code 2\)') 'failed gate names the real failed suite and exit code'
    Assert ($result3b.Text -notmatch 'Kind: wrong' -and $result3b.Text -notmatch 'First failing line' -and $summary3b -notmatch 'Kind: wrong') 'failed gate does not quote a benign exception from a passing suite'
    Assert ($summary3b -match 'Failed suite: Test-DqixFakeFailing\.ps1 \(exit code 2\)') 'failed gate summary names the real failed suite'

    # 4. Compile-cache mutex timeout falls back to an in-memory compile and writes no cache file.
    $compileScript = Join-Path $tempRoot 'compile.ps1'
    $holdScript = Join-Path $tempRoot 'hold.ps1'
    [IO.File]::WriteAllText($compileScript, @'
param([string]$Repo,[string]$Cache,[string]$WaitMs='')
$env:DQIX_COMPILE_CACHE=$Cache
if($WaitMs -ne ''){$env:DQIX_COMPILE_CACHE_WAIT_MS=$WaitMs}
. (Join-Path $Repo 'scripts\CompileAll2.ps1')
'@, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($holdScript, @'
param([string]$Name,[string]$Ready)
$m=[Threading.Mutex]::new($false,$Name)
$o=$m.WaitOne()
[IO.File]::WriteAllText($Ready,'ready')
Start-Sleep -Seconds 120
if($o){$m.ReleaseMutex()}
$m.Dispose()
'@, [Text.UTF8Encoding]::new($false))
    $cache = Join-Path $tempRoot 'compile-cache'
    [void][IO.Directory]::CreateDirectory($cache)
    $init = Invoke-ChildPowerShell $compileScript @('-Repo', $RepoRoot, '-Cache', $cache)
    Assert ($init.ExitCode -eq 0) 'compile-cache key seed compiles once'
    $dll = @(Get-ChildItem -LiteralPath $cache -Filter 'dqix-helpers-*.dll' -File)[0]
    $key = $dll.BaseName.Substring('dqix-helpers-'.Length)
    Remove-Item -LiteralPath $dll.FullName -Force
    $ready = Join-Path $tempRoot 'mutex-ready'
    $mutexName = 'Local\DqixCompileCache_' + $key.Substring(0, 24)
    $holderProcess = Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -ArgumentList @('-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass', '-File', $holdScript, '-Name', $mutexName, '-Ready', $ready) -PassThru -WindowStyle Hidden
    for ($i = 0; $i -lt 50 -and !(Test-Path -LiteralPath $ready); $i++) { Start-Sleep -Milliseconds 100 }
    Assert (Test-Path -LiteralPath $ready) 'mutex holder acquired the compile-cache lock'
    $timeoutRun = Invoke-ChildPowerShell $compileScript @('-Repo', $RepoRoot, '-Cache', $cache, '-WaitMs', '50')
    Assert ($timeoutRun.ExitCode -eq 0 -and $timeoutRun.Text -match 'compile ok') 'mutex timeout falls back to an in-memory compile'
    Assert (@(Get-ChildItem -LiteralPath $cache -Filter '*.dll' -File | Where-Object { $_.Name -eq $dll.Name }).Count -eq 0) 'mutex timeout writes no shared cache DLL while lock is held'
    Stop-ChildProcess $holderProcess
    $holderProcess = $null

    # 5. Compile-cache cleanup retries a transient lock and names a permanent lock.
    $parseErrors = $null
    $parseTokens = $null
    $gateAst = [Management.Automation.Language.Parser]::ParseFile((Join-Path $RepoRoot 'scripts\Test-DqixPublicReadiness.ps1'), [ref]$parseTokens, [ref]$parseErrors)
    if ($parseErrors.Count -gt 0) { throw $parseErrors[0].Message }
    $cleanupAst = $gateAst.Find({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Remove-DqixCompileCache' }, $true)
    Assert ($null -ne $cleanupAst) 'Remove-DqixCompileCache function exists in the gate'
    Invoke-Expression $cleanupAst.Extent.Text
    $lockScript = Join-Path $tempRoot 'hold-lock.ps1'
    [IO.File]::WriteAllText($lockScript, @'
param([string]$Path,[int]$Ms)
$fs=[IO.File]::Open($Path,[IO.FileMode]::Open,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
Start-Sleep -Milliseconds $Ms
$fs.Dispose()
'@, [Text.UTF8Encoding]::new($false))
    $cache1 = Join-Path $tempRoot 'cleanup-transient'
    [void][IO.Directory]::CreateDirectory($cache1)
    $lockedFile1 = Join-Path $cache1 'x.tmp.dll'
    [IO.File]::WriteAllText($lockedFile1, 'x')
    $lockChild = Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -ArgumentList @('-NoProfile', '-File', $lockScript, '-Path', $lockedFile1, '-Ms', '350') -PassThru -WindowStyle Hidden
    Start-Sleep -Milliseconds 80
    $cleaned = Remove-DqixCompileCache $cache1
    Assert ($cleaned -and !(Test-Path -LiteralPath $cache1)) 'cleanup retries through a transient lock'
    try { [void]$lockChild.WaitForExit(5000) } catch { }
    Stop-ChildProcess $lockChild
    $lockChild = $null
    $cache2 = Join-Path $tempRoot 'cleanup-permanent'
    [void][IO.Directory]::CreateDirectory($cache2)
    $lockedFile2 = Join-Path $cache2 'y.tmp.dll'
    [IO.File]::WriteAllText($lockedFile2, 'y')
    $stream = [IO.File]::Open($lockedFile2, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    try {
        $cleanupOut = @(Remove-DqixCompileCache $cache2 6>&1)
        $clean2 = @($cleanupOut | Where-Object { $_ -is [bool] })[0]
        $warn2 = (@($cleanupOut | ForEach-Object { [string]$_ }) -join "`n")
    } finally { $stream.Dispose(); Remove-Item -LiteralPath $cache2 -Recurse -Force -ErrorAction SilentlyContinue }
    Assert ($clean2 -eq $false -and $warn2 -match 'GATE-WARNING\|compile_cache_cleanup_failed') 'permanent lock returns failure and prints a named warning'

    # 6. Suite timeout kills the whole child tree and records the timeout in JUnit.
    $timeoutDir = Join-Path $tempRoot 'timeout-gate'
    [void][IO.Directory]::CreateDirectory((Join-Path $timeoutDir 'scripts'))
    [void][IO.Directory]::CreateDirectory((Join-Path $timeoutDir 'ci'))
    [void][IO.Directory]::CreateDirectory((Join-Path $timeoutDir 'tests'))
    $originalGate = [IO.File]::ReadAllText((Join-Path $RepoRoot 'scripts\Test-DqixPublicReadiness.ps1'))
    $patchedGate = [regex]::Replace($originalGate, '(?s)\$script:AllowedSkips = \[ordered\]@\{.*?\}', '$script:AllowedSkips = [ordered]@{}')
    $gateCopy = Join-Path $timeoutDir 'scripts\Test-DqixPublicReadiness.ps1'
    [IO.File]::WriteAllText($gateCopy, $patchedGate, [Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath (Join-Path $RepoRoot 'ci\Get-DqixGateSuites.ps1') -Destination (Join-Path $timeoutDir 'ci\Get-DqixGateSuites.ps1') -Force
    Copy-Item -LiteralPath (Join-Path $RepoRoot 'ci\Invoke-DqixExclusive.ps1') -Destination (Join-Path $timeoutDir 'ci\Invoke-DqixExclusive.ps1') -Force
    $timeoutRegistry = [ordered]@{
        SchemaVersion = 1
        Kind = 'dqix-test-registry'
        Tests = @([pscustomobject]@{ Name = 'fake-timeout.ps1'; Area = 'general'; Classification = 'rom-free'; Gate = $true })
    }
    [IO.File]::WriteAllText((Join-Path $timeoutDir 'tests\registry.json'), ($timeoutRegistry | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText((Join-Path $timeoutDir 'fake-timeout.ps1'), @'
$child = Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -ArgumentList @('-NoProfile','-Command','Start-Sleep -Seconds 300') -PassThru -WindowStyle Hidden
Set-Content -LiteralPath (Join-Path $PSScriptRoot 'child.pid') -Value $child.Id -Encoding ASCII
Start-Sleep -Seconds 300
'@, [Text.UTF8Encoding]::new($false))
    $timeoutJunit = Join-Path $timeoutDir 'gate-junit.xml'
    $timeoutResult = Invoke-ChildPowerShell $gateCopy @('-SuiteTimeoutMinutes', '0.03', '-Workers', '1', '-JunitPath', $timeoutJunit)
    Assert ($timeoutResult.ExitCode -ne 0 -and $timeoutResult.Text -match 'did not finish within') 'timed-out gate exits nonzero with timeout message'
    $childPid = [int](Get-Content -LiteralPath (Join-Path $timeoutDir 'child.pid') -Raw).Trim()
    $timeoutChildId = $childPid
    $alive = Test-ProcessExists $childPid
    if ($alive) { Stop-Process -Id $childPid -Force -ErrorAction SilentlyContinue }
    Assert (!$alive) 'suite timeout kills the descendant process tree'
    Assert (Test-Path -LiteralPath $timeoutJunit -PathType Leaf) 'timed-out gate writes JUnit'
    [xml]$timeoutXml = Get-Content -LiteralPath $timeoutJunit -Raw
    Assert ([int]$timeoutXml.testsuites.testsuite.failures -eq 1 -and [int]$timeoutXml.testsuites.testsuite.tests -eq 1) 'timed-out gate JUnit records one failure'

    Write-Host ('PASS: ' + $checks + ' CI reliability checks; synthetic fixtures removed')
} finally {
    Stop-ChildProcess $holderProcess
    Stop-ChildProcess $lockChild
    if ($timeoutChildId -gt 0 -and (Test-ProcessExists $timeoutChildId)) { Stop-Process -Id $timeoutChildId -Force -ErrorAction SilentlyContinue }
    Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue
}
