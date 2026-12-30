# Focused check for automated test-registration protection:
# removed/renamed suites fail without an allowlist entry; allowlisted skips pass with
# their reason printed and are never counted as passed.
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
. (Join-Path $repoRoot 'ci\DqixTestRegistration.ps1')
$checks = 0
function Assert([bool]$Ok, [string]$Name) {
    if (!$Ok) { throw ("FAIL: " + $Name) }
    $script:checks++
    Write-Host ("PASS: " + $Name)
}
function Write-Json([string]$Path, $Object) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path))
    $Object | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $Path -Encoding UTF8
}
$root = $null
try {
    $base = if (Test-Path -LiteralPath 'J:\' -PathType Container) { 'J:\dqix-agent4-workspace-2026-12-29' } else { $env:TEMP }
    $root = Join-Path $base ('focused-registration-' + [guid]::NewGuid().ToString('N').Substring(0, 12))
    $fixture = $root
    $registry = [ordered]@{
        SchemaVersion = 1
        Kind = 'dqix-test-registry'
        Tests = @(
            [pscustomobject]@{ Name = 'Test-DqixSample.ps1'; Area = 'general'; Classification = 'rom-free'; Gate = $true },
            [pscustomobject]@{ Name = 'Test-DqixAllowed.ps1'; Area = 'general'; Classification = 'rom-free'; Gate = $true }
        )
    }
    $baseline = [ordered]@{
        SchemaVersion = 1
        Kind = 'dqix-test-registry-baseline'
        ExpectedSuites = @('Test-DqixSample.ps1', 'Test-DqixAllowed.ps1')
        AllowRemovedOrRenamed = [ordered]@{}
    }
    Write-Json (Join-Path $fixture 'tests\registry.json') $registry
    Write-Json (Join-Path $fixture 'tests\registry-baseline.json') $baseline
    $gatePath = Join-Path $fixture 'scripts\Test-DqixPublicReadiness.ps1'
    [void][IO.Directory]::CreateDirectory((Join-Path $fixture 'scripts'))
    @'
$script:AllowedSkips = [ordered]@{
    'Test-DqixAllowed.ps1' = 'synthetic fixture absent'
}
'@ | Set-Content -LiteralPath $gatePath -Encoding UTF8

    # 1. Baseline matches: protection passes.
    $okResult = Test-DqixRegisteredSuiteProtection -RepoRoot $fixture
    Assert ($okResult.Ok -eq $true -and $okResult.ExpectedSuiteCount -eq 2 -and $okResult.AllowedSkipCount -eq 1) 'matching registry and baseline pass the registration protection check'

    # 2. Removal fails without an explicit allowlist entry.
    $removed = [ordered]@{
        SchemaVersion = 1; Kind = 'dqix-test-registry'
        Tests = @([pscustomobject]@{ Name = 'Test-DqixAllowed.ps1'; Area = 'general'; Classification = 'rom-free'; Gate = $true })
    }
    Write-Json (Join-Path $fixture 'tests\registry.json') $removed
    $removedResult = Test-DqixRegisteredSuiteProtection -RepoRoot $fixture
    Assert ($removedResult.Ok -eq $false -and (($removedResult.Failures -join '; ') -match 'removed or renamed.*Test-DqixSample\.ps1')) 'a removed registered suite fails without an allowlist entry'

    # 3. Rename fails without an explicit allowlist entry.
    $renamed = [ordered]@{
        SchemaVersion = 1; Kind = 'dqix-test-registry'
        Tests = @(
            [pscustomobject]@{ Name = 'Test-DqixRenamed.ps1'; Area = 'general'; Classification = 'rom-free'; Gate = $true },
            [pscustomobject]@{ Name = 'Test-DqixAllowed.ps1'; Area = 'general'; Classification = 'rom-free'; Gate = $true }
        )
    }
    Write-Json (Join-Path $fixture 'tests\registry.json') $renamed
    $renameResult = Test-DqixRegisteredSuiteProtection -RepoRoot $fixture
    Assert ($renameResult.Ok -eq $false -and (($renameResult.Failures -join '; ') -match 'removed or renamed.*Test-DqixSample\.ps1')) 'a renamed registered suite fails without an allowlist entry'

    # 4. Explicit allowlist entry lets a removal pass and prints its reason.
    $allowBaseline = [ordered]@{
        SchemaVersion = 1
        Kind = 'dqix-test-registry-baseline'
        ExpectedSuites = @('Test-DqixSample.ps1', 'Test-DqixAllowed.ps1')
        AllowRemovedOrRenamed = [ordered]@{ 'Test-DqixSample.ps1' = 'retired synthetic suite' }
    }
    Write-Json (Join-Path $fixture 'tests\registry-baseline.json') $allowBaseline
    $allowedResult = Test-DqixRegisteredSuiteProtection -RepoRoot $fixture
    Assert ($allowedResult.Ok -eq $true -and (($allowedResult.Messages -join '; ') -match 'ALLOWED REMOVAL: Test-DqixSample\.ps1: retired synthetic suite')) 'an explicit removal allowlist entry passes and prints its reason'
    foreach ($line in $allowedResult.Messages) { Write-Host $line }

    # Restore the two-suite registry for the skip tests.
    Write-Json (Join-Path $fixture 'tests\registry.json') $registry
    Write-Json (Join-Path $fixture 'tests\registry-baseline.json') $baseline
    $allowedSkips = Get-DqixGateSkipAllowlist -RepoRoot $fixture

    # 5. Allowlisted skip passes with its reason printed and is not counted as passed.
    $results = @(
        [pscustomobject]@{ File = 'Test-DqixSample.ps1'; Status = 'ran'; ExitCode = 0 },
        [pscustomobject]@{ File = 'Test-DqixAllowed.ps1'; Status = 'skipped'; ExitCode = 0 }
    )
    $skipResult = Test-DqixSkippedSuiteAllowlist -SuiteResults $results -AllowedSkips $allowedSkips
    foreach ($line in $skipResult.Messages) { Write-Host $line }
    Assert ($skipResult.Ok -eq $true -and $skipResult.Passed -eq 1 -and $skipResult.Skipped -eq 1) 'an allowlisted skip passes and is counted as skipped, not passed'
    Assert (($skipResult.Messages -join '; ') -match 'ALLOWLISTED SKIP: Test-DqixAllowed\.ps1: synthetic fixture absent') 'the allowlisted skip reason is printed'

    # 6. A skipped suite outside the allowlist fails and is not counted as passed.
    $badResults = @(
        [pscustomobject]@{ File = 'Test-DqixSample.ps1'; Status = 'skipped'; ExitCode = 0 },
        [pscustomobject]@{ File = 'Test-DqixAllowed.ps1'; Status = 'skipped'; ExitCode = 0 }
    )
    $badResult = Test-DqixSkippedSuiteAllowlist -SuiteResults $badResults -AllowedSkips $allowedSkips
    Assert ($badResult.Ok -eq $false -and $badResult.Passed -eq 0 -and $badResult.Skipped -eq 2 -and (($badResult.Failures -join '; ') -match 'Test-DqixSample\.ps1')) 'a skipped suite outside the explicit allowlist fails and is not counted as passed'

    Write-Output ("PASS: {0} test-registration protection checks." -f $checks)
} finally {
    if ($null -ne $root -and (Test-Path -LiteralPath $root)) { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue }
}
